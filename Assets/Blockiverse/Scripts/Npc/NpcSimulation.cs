using System;
using System.Collections.Generic;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    // Observations of one host update. Never serialized and never an input
    // to gameplay. The same sample is available to the headless fixture.
    public struct NpcDecisionSample
    {
        public int Decisions, LateTicks, DeferredPaths, BlockedPaths, FailedPaths, QueuedPaths;
        public int IdleWorkers, Batches, Handoffs, UnassignedJobs;
        public int LocalSearches, LocalNodes, HostileReversals, ProlongedIdle, BlockedResidents, ActiveJobs;
    }

    // Owned exclusively by a host, including solo play. The caller supplies fresh
    // player observations, authoritative bags and a renderer-independent light field.
    public sealed partial class NpcSimulation
    {
        public const int Period = 4;
        readonly VoxelWorld world;
        readonly WorldSites sites;
        readonly BlockPosition spawn;
        readonly NpcNavigation nav, residentNav;
        readonly SurvivalBiomeResolver biomes;
        readonly INpcEnvironment environment;
        readonly List<NpcActor> actors = new(NpcCatalog.MaxActors);
        readonly Dictionary<string, NpcProfile> profiles = new(StringComparer.Ordinal);
        readonly HashSet<BlockPosition> occupied = new();
        readonly HashSet<BlockPosition> reservedBodies = new();
        readonly Dictionary<BlockPosition, int> lightCache = new(640);
        readonly Dictionary<string, BlockPosition> noise = new(StringComparer.Ordinal);
        readonly Dictionary<string, long> noiseExpiry = new(StringComparer.Ordinal);
        readonly Func<BlockPosition, int> lightProbe;
        IReadOnlyList<NpcPlayer> players = Array.Empty<NpcPlayer>();
        int nextId = 1, day, searches;
        const int MaxSearches = 14;
        NpcActor firstDeferred;
        NpcDecisionSample sample;
        public NpcDecisionSample LastDecision => sample;
        // Optional per-decision trace for reproducing a daylight escape or a missed strike.
        public event Action<int, BlockPosition, int, BlockPosition, bool, NpcAction, int, int> EncounterTrace;
        long now, nextSpawn, nextUpdate;
        float phase;
        bool populated;
        readonly BlockPosition camp, village, market, yard, cellar, inn, landing, dock, pack, reedwater;
        // Medium and larger worlds have a harbour town. Tess, Ben and the
        // Pondkeeper live there; on small worlds they keep Mossroot's pier.
        readonly bool harbour;
        public bool Wet { get; set; }
        public bool Storm { get; set; }
        readonly Dictionary<BlockPosition, int> reservations = new();

        public IReadOnlyList<NpcActor> Actors => actors;
        public int Day => day;
        public BlockPosition Cellar => cellar;
        public BlockPosition Kiln => yard;
        public event Action<NpcPlayer, float> Damage;
        public event Action<string> ProfileChanged;
        public event Action<NpcPlayer, ItemStack, BlockPosition> Drop;
        // Optional host hooks (RestoreKiln, OpenEntrance, PlayerUsing, StationInUse) live in NpcSimulation.Hooks.cs.

        public NpcSimulation(VoxelWorld world, BlockRegistry blocks, WorldSites sites, BlockPosition spawn,
            INpcEnvironment environment, NpcSave save = null)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            this.sites = sites ?? throw new ArgumentNullException(nameof(sites));
            this.environment = environment ?? throw new ArgumentNullException(nameof(environment));
            this.spawn = spawn;
            nav = new NpcNavigation(world, blocks ?? throw new ArgumentNullException(nameof(blocks)));
            residentNav = new NpcNavigation(world, blocks) { CanOpenEntrance = CanOpenEntrance };
            biomes = new SurvivalBiomeResolver(world.Seed, world.Bounds.Height, spawn, world.CreationOptions.Biome);
            lightProbe = LightAt;
            camp = Site(WorldSites.Shelter, spawn);
            village = Site(WorldSites.Village, camp);
            market = Site(WorldSites.Market, village);
            yard = Site(WorldSites.Kiln, market);
            inn = Site(WorldSites.Inn, market);
            landing = Site(WorldSites.Landing, village);
            dock = Site(WorldSites.Dock, market);
            pack = Site(WorldSites.LostPack, market);
            harbour = sites.TryFind(WorldSites.Reedwater, out reedwater);
            if (!harbour) reedwater = village;
            cellar = FindCellar();
            if (save == null) return;
            if (!save.IsValid(world.Bounds)) throw new ArgumentException("Invalid NPC snapshot.", nameof(save));
            EverlightPerPlayer = save.everlightPerPlayer;
            foreach (var door in save.pendingDoors)
                if (sites.IsPublicEntrance(door.Position) && OpenPair(door.Position))
                    thresholds.Add(door.Position, door.due);
            foreach (var plot in save.gardens) Insert(plot.Copy());
            nextId = save.nextId;
            day = save.day;
            phase = save.phase;
            nextSpawn = save.nextSpawn;
            populated = save.populated;
            foreach (var saved in save.actors)
            {
                if (!world.CreationOptions.StoryEnabled && saved.kind.Named()) continue;
                var a = saved.Copy();
                InitializeWork(a);
                if (a.furniture == 0 || a.action is not (NpcAction.Sleep or NpcAction.Sit) ||
                    !RestPlace.Usable(world, RestPlace.At(a.Feet, a.furniture & 15), a.action == NpcAction.Sleep) ||
                    ResidentUsing(RestPlace.At(a.Feet, a.furniture & 15)))
                {
                    a.furniture = 0;
                    a.action = NpcAction.Idle;
                }
                if (a.furniture >= 16)
                {
                    var surface = RestPlace.At(a.Feet, a.furniture >> 4);
                    if (!world.Contains(surface) || !Furniture.IsSurface(world.GetBlock(surface)) || ResidentUsing(surface))
                        a.furniture &= 15;
                }
                a.target = null;
                a.warningEnd = a.nextMove = a.nextDecision = 0;
                a.darkSince = -1;
                if (a.kind.Animal() && world.Contains(a.Feet))
                    nav.TryFace(a.Feet, a.kind, a.facing, out a.facing, occupied, a.young);
                actors.Add(a);
                occupied.Add(a.Feet);
            }
            foreach (var p in save.players) profiles.Add(p.key, p.Copy());
            foreach (var p in profiles.Values) ReserveStoryAward(p);
        }

        BlockPosition Site(string id, BlockPosition fallback) => sites.TryFind(id, out var feet) ? feet : fallback;

        BlockPosition FindCellar()
        {
            if (sites.TryFind(WorldSites.SurveyCellar, out var stairwell)) return stairwell;
            int closest = int.MaxValue;
            BlockPosition result = default;
            foreach (var site in sites.Landmarks)
            {
                if (!site.Underground || (site.Id == "cave_shrine" && closest < int.MaxValue) ||
                    !nav.FindFloor(site.Feet, 3, out var p)) continue;
                int d = Distance2(yard, p);
                if (d < closest) { result = p; closest = d; }
            }
            if (closest != int.MaxValue) return result;
            foreach (var p in sites.CaveFloors)
            {
                int d = Distance2(yard, p);
                if (d >= closest || !nav.Walkable(p)) continue;
                closest = d;
                result = p;
            }
            return result;
        }

        public NpcSave Save()
        {
            var save = new NpcSave
            {
                gardens = ExportBeds(), everlightPerPlayer = EverlightPerPlayer,
                pendingDoors = PendingDoors(),
                actors = new NpcActor[actors.Count], players = new NpcProfile[profiles.Count],
                nextId = nextId, day = day, phase = phase, nextSpawn = nextSpawn, populated = populated
            };
            for (int i = 0; i < actors.Count; i++) save.actors[i] = actors[i].Copy();
            int index = 0;
            foreach (var p in profiles.Values) save.players[index++] = p.Copy();
            return save;
        }

        public const int MaxProfiles = 128;
        bool profileCapReported;

        // Raised once when a new player cannot get a profile because every one of the
        // MaxProfiles records is connected or holds an Everlight. The argument is
        // the refused key. The simulation is engine-free, so the host logs it.
        // It is raised again only after a slot has been freed in between.
        public event Action<string> ProfileRefused;

        // Admission outlives an individual tracking sample. Resolve it only on the rare
        // eviction path so stale poses never become fake positions in the simulation.
        public Func<string, bool> IsConnected { get; set; }

        public NpcProfile ExistingProfile(string key) =>
            key != null && profiles.TryGetValue(key, out var p) ? p : null;

        public NpcProfile Profile(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > 128) return null;
            if (profiles.TryGetValue(key, out var p)) return p;
            if (profiles.Count >= MaxProfiles && !EvictStaleProfile())
            {
                if (!profileCapReported)
                {
                    profileCapReported = true;
                    ProfileRefused?.Invoke(key);
                }
                return null;
            }
            p = new NpcProfile { key = key, safeUntil = now + 200, lastSeenTick = now };
            profiles.Add(key, p);
            return p;
        }

        // At the cap, drop the profile seen least recently among players who are
        // neither observed nor connected and hold no Everlight. Ties go to the ordinally smallest key,
        // so the choice never depends on dictionary order.
        bool EvictStaleProfile()
        {
            NpcProfile oldest = null;
            foreach (var p in profiles.Values)
            {
                if (HoldsEverlight(p) || FindPlayer(p.key, out _) || IsConnected?.Invoke(p.key) == true) continue;
                if (oldest == null || p.lastSeenTick < oldest.lastSeenTick ||
                    p.lastSeenTick == oldest.lastSeenTick && string.CompareOrdinal(p.key, oldest.key) < 0)
                    oldest = p;
            }
            return oldest != null && Forget(oldest.key);
        }

        // Drops a player's profile and every reference the simulation holds to
        // that key, so the next Save() still validates. Animals in the player's
        // care are released to the wild, an escort ends, hostiles lose the
        // target, visits and conversations end, and a Brook Ribbon bed keeps
        // growing with no planter on record.
        public bool Forget(string key)
        {
            if (key == null || !profiles.TryGetValue(key, out var profile) || HoldsEverlight(profile)) return false;
            CancelVisit(profile);
            if (visitor == key) visitor = null;
            profiles.Remove(key);
            noise.Remove(key);
            noiseExpiry.Remove(key);
            foreach (var a in actors)
            {
                if (a.owner == key && a.kind == NpcKind.Kate)
                    EndEscort(a, DutyReason.Interrupted, recover: true);
                else if (a.owner == key)
                {
                    a.owner = null;
                    a.following = false;
                    a.stay = false;
                    // An unowned actor has no feeds, and an untamed animal
                    // cannot be young or expecting (NpcSave.TryValidate).
                    a.feeds = 0;
                    a.young = false;
                    a.dueDay = -1;
                }
                if (a.target == key)
                {
                    a.target = null;
                    a.warningEnd = 0;
                }
                if (a.activityPlayer == key) EndVisit(a, DutyReason.Interrupted);
                if (a.talkingTo == key) ChangeDuty(a, DutyReason.Interrupted, a.Home);
            }
            foreach (var bed in beds.Values)
                if (bed.plantedBy == key) bed.plantedBy = null;
            profileCapReported = false;
            return true;
        }

        public void Protect(string key)
        {
            var p = Profile(key);
            if (p == null) return;
            p.safeUntil = now + 300;
            p.bodySlot = -1;
            foreach (var a in actors)
            {
                if (a.target != key) continue;
                a.target = null;
                a.warningEnd = 0;
                a.restUntil = now + 40;
            }
            ProfileChanged?.Invoke(key);
        }

        public void Heard(string key, BlockPosition at)
        {
            if (!profiles.ContainsKey(key) || !world.Contains(at)) return;
            noise[key] = at;
            noiseExpiry[key] = now + 40;
        }

        void RefreshOccupied()
        {
            occupied.Clear();
            foreach (var cell in reservedBodies) occupied.Add(cell);
            foreach (var actor in actors)
            {
                occupied.Add(actor.Feet);
                if (TrySleeperFoot(actor, out var foot)) occupied.Add(foot);
            }
        }

        public bool Advance(long tick, float normalizedTime, IReadOnlyList<NpcPlayer> observations)
        {
            if (tick < nextUpdate) return false;
            sample = default;
            now = tick;
            nextUpdate = tick + Period;
            players = observations ?? Array.Empty<NpcPlayer>();
            reservedBodies.Clear();
            for (int i = 0; i < players.Count; i++)
            {
                reservedBodies.Add(players[i].Feet);
                players[i].Capsule.ReserveForWalking(reservedBodies);
            }
            lightCache.Clear();
            searches = 0;
            bool dawn = populated && WorldConstants.IsNight(phase) && WorldConstants.IsDay(normalizedTime);
            phase = normalizedTime;
            // Both population and dawn births can add actors before our
            // regular movement pass. Use this tick's observer positions.
            if (!populated || dawn) RefreshOccupied();
            if (!populated)
            {
                Populate();
                populated = true;
            }
            if (dawn)
            {
                day++;
                NewDay();
                foreach (var person in actors) person.workbench?.NewDay(day);
            }
            GrowBeds();
            CheckVisit();
            if (players.Count == 0) return true;
            // Release roaming animals before allocating the next group, even
            // when a pond or a flyway overlaps a settlement. Only the original
            // pasture pair and animals in a player's care stay active far away.
            if (now >= nextSpawn)
            {
                for (int i = actors.Count - 1; i >= 0; i--)
                {
                    var animal = actors[i];
                    if (animal.kind.Animal() && !animal.pasture && animal.feeds == 0 && !NearAny(animal.Feet, NpcCatalog.UnseenRadius))
                        actors.RemoveAt(i);
                }
            }
            RefreshOccupied();
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                if (Profile(player.Key) is { } p)
                {
                    p.lastSeenTick = now;
                    Observe(player, p);
                }
            }

            CloseUnusedEntrances();
            roads?.BeginRoadTick(now, occupied);
            if (now >= nextSpawn)
            {
                nextSpawn = now + 40;
                var player = players[(int)(now / 40 % players.Count)];
                SpawnWildlife(player);
                SpawnHostile(player);
            }

            // Light interruption and warning deadlines take priority over work
            // schedules. Distant named people advance between daily destinations.
            for (int i = actors.Count - 1; i >= 0; i--)
            {
                var a = actors[i];
                if (!a.kind.Hostile()) continue;
                // ADR 0013: an actor in an unloaded frontier column waits there until it loads.
                if (!world.Contains(a.Feet) && NearAny(a.Feet, 56)) continue;
                if (!NearAny(a.Feet, 56) || (!nav.Passable(a.Feet, a.kind.Motion()) &&
                    (a.kind.Motion() != NpcMotion.Walk || !Relocate(a, a.Feet, 2))))
                {
                    occupied.Remove(a.Feet);
                    actors.RemoveAt(i);
                    continue;
                }
                sample.Decisions++;
                int before = sample.LocalNodes;
                Hunt(a);
                if (EncounterTrace != null)
                {
                    bool eligible = FindPlayer(a.target, out var target) && Vulnerable(a, target) &&
                        LightAt(target.Feet) <= NpcCatalog.Dark && CanSeeTarget(a, target);
                    EncounterTrace(a.id, a.Feet, LightAt(a.Feet), a.refuge, eligible,
                        a.action, sample.LocalNodes - before, a.reversals);
                }
            }
            // Rotate only after a saturated tick. Remember the actor rather
            // than an index because spawns and removals can change the order.
            int first = firstDeferred == null ? -1 : actors.IndexOf(firstDeferred);
            if (first < 0) first = actors.Count - 1;
            firstDeferred = null;
            for (int turn = 0, count = actors.Count; turn < count; turn++)
            {
                int i = first - turn;
                if (i < 0) i += actors.Count;
                var a = actors[i];
                if (a.kind.Hostile()) continue;
                // When a player comes into view during a distant refill, catch up
                // before publishing it. Unobserved workers retain their slow cadence.
                bool refueling = a.kind == NpcKind.Lamptender && a.workVisual != 0;
                if (now < a.nextDecision && !(refueling && NearAny(a.Feet, NpcCatalog.UnseenRadius))) continue;
                // ADR 0013: frozen while its frontier column is not loaded; nothing to stand on.
                if (!world.Contains(a.Feet))
                {
                    if (refueling) StopRefueling(a);
                    a.nextDecision = now + 40;
                    continue;
                }
                bool near = NearAny(a.Feet, NpcCatalog.UnseenRadius);
                sample.Decisions++;
                if (a.nextDecision > 0)
                    sample.LateTicks = Math.Max(sample.LateTicks, (int)Math.Min(int.MaxValue, now - a.nextDecision));
                // Keep a travelling person on schedule while a player waits at
                // their destination. Sleeping and working actors stay coarse.
                bool travelling = a.kind.Named() && (a.action == NpcAction.Walk || a.activityPlayer != null) ||
                    a.Tamed && a.following;
                a.nextDecision = now + (near || travelling ? Period : 40 + a.id % 20);
                if (a.kind.Motion() is not (NpcMotion.Walk or NpcMotion.Shorebird))
                {
                    // Never jump a sealed wall or move a stranded fish to another pond.
                    if (!nav.Passable(a.Feet, a.kind.Motion()))
                    {
                        occupied.Remove(a.Feet);
                        actors.RemoveAt(i);
                    }
                    else if (near) Steer(a);
                    continue;
                }
                if (!nav.Passable(a.Feet, a.kind.Motion()))
                {
                    if (refueling) StopRefueling(a);
                    if (!Relocate(a, a.Feet, 3)) continue;
                }
                if (a.kind.Animal())
                {
                    Tend(a, near);
                    nav.TryFace(a.Feet, a.kind, a.facing, out a.facing, occupied, a.young,
                        from: now < a.nextMove ? a.lastCell : null);
                }
                else
                {
                    Routine(a, near);
                    if (a.action is NpcAction.Work or NpcAction.Sweep or NpcAction.Fish) sample.ActiveJobs++;
                    else if (now - a.lastMoved > 30 * SimulationTime.TicksPerSecond &&
                             a.action is NpcAction.Idle or NpcAction.Watch or NpcAction.Guard)
                    {
                        if (a.stuck > 0 || a.workbench?.WorkerBlocker == DutyReason.RouteBlocked) sample.BlockedResidents++;
                        else if (a.workbench?.WorkerBlocker != null) sample.UnassignedJobs++;
                        else sample.ProlongedIdle++;
                    }
                    // Talk, flight or a meal can supersede the workshop entirely.
                    if (refueling && (a.action != NpcAction.Work || a.activityPlayer != null ||
                        a.Feet != a.workbench.ServiceStand)) StopRefueling(a);
                }
            }
            sample.QueuedPaths = roads?.QueueDepth ?? 0;
            return true;
        }

        NpcActor Add(NpcKind kind, BlockPosition near, int radius = 3, bool pasture = false, bool young = false)
        {
            if (actors.Count >= NpcCatalog.MaxActors) return null;
            BlockPosition feet = near;
            if (kind.Motion() == NpcMotion.Walk || kind == NpcKind.Sailbill && radius > 0)
            {
                if (!nav.FindFloor(near, radius, out feet, occupied)) return null;
            }
            else if (occupied.Contains(feet) || !nav.Passable(feet, kind.Motion())) return null;
            var a = new NpcActor
            {
                id = nextId++, kind = kind, Feet = feet, Home = feet, pasture = pasture, young = young,
                hp = NpcCatalog.Get(kind).Health,
                variant = (byte)(DeterministicHash.Hash(world.Seed, feet.X, feet.Y, feet.Z, 7124) % kind.AppearanceCount())
            };
            if (kind.Worker()) a.variant = LocalAppearance(a, a.variant);
            InitializeWork(a);
            if (kind.Animal() || kind.Hostile()) a.facing = InitialHeading(kind, feet);
            if (kind.Animal() && !nav.TryFace(feet, kind, a.facing, out a.facing, occupied, a.young)) return null;
            actors.Add(a);
            occupied.Add(feet);
            return a;
        }

        // Give nearby school members the same preferred direction. A creature
        // at the bank or a cave wall turns towards open space before its first step.
        byte InitialHeading(NpcKind kind, BlockPosition feet)
        {
            var motion = kind.Motion();
            int shift = motion is NpcMotion.Fresh or NpcMotion.Brine ? 3 : 0;
            int first = (int)(DeterministicHash.Hash(world.Seed, feet.X >> shift, (int)kind, feet.Z >> shift, 7201) & 3);
            int best = first, score = -1;
            for (int i = 0; i < 4; i++)
            {
                int direction = (first + i) % 4;
                int dx = HeadingX[direction * 2], dz = HeadingZ[direction * 2];
                var ahead = Offset(feet, dx, 0, dz);
                if (!nav.Passable(ahead, motion)) continue;
                int room = nav.Passable(Offset(ahead, dx, 0, dz), motion) ? 2 : 1;
                if (motion is NpcMotion.Ray or NpcMotion.Glide &&
                    nav.Passable(Offset(feet, dz, 0, -dx), motion) && nav.Passable(Offset(feet, -dz, 0, dx), motion))
                    room += 2;
                if (room <= score) continue;
                best = direction;
                score = room;
                if (room == 4 || room == 2 && motion is not (NpcMotion.Ray or NpcMotion.Glide)) break;
            }
            return (byte)(best * 2);
        }

        void InitializeWork(NpcActor actor)
        {
            if (!actor.kind.Named() && !actor.kind.Worker()) return;
            actor.workbench = new NpcWorkshop(actor.kind, day, actor.workshop);
            actor.commute = new NpcNavigation.WalkRoute();
            if (actor.kind != NpcKind.Lamptender) return;
            string home = sites.NearestTown(actor.Home);
            foreach (var district in sites.Towns)
                if (district.Id == home) actor.workbench.District = district;
            actor.workbench.NextInspection = now + actor.id * 7 % 100;
        }

        void Populate()
        {
            WildGardens();
            if (!sites.TryFind(WorldSites.Shelter, out _)) return;
            if (world.CreationOptions.StoryEnabled)
            {
                Add(NpcKind.Nell, camp);
                Add(NpcKind.Bram, Offset(market, -10, 0, 10));
                Add(NpcKind.Iri, Offset(yard, -2, 0, 1));
                Add(NpcKind.Della, Offset(village, 4, 0, 0));
                Add(NpcKind.Clara, Offset(market, 10, 0, -9));
                Add(NpcKind.Kate, Offset(market, 0, 0, 4));
                Add(NpcKind.Mara, Offset(inn, 1, 0, 3));
                Add(NpcKind.Owen, Offset(inn, -1, 0, 5));
                Add(NpcKind.Tess, landing);
                Add(NpcKind.Ben, harbour ? Offset(landing, 2, 0, -1) : dock);
            }
            // The first Lamptender serves Wickkeeper Camp. The landing, dock and kiln have their own
            // duties so the main street is never populated by a row of clones.
            Add(NpcKind.Lamptender, Offset(camp, 3, 0, -3));
            Add(NpcKind.Caretaker, Offset(village, 6, 0, 0));
            Add(NpcKind.Baker, Offset(village, -6, 0, -6));
            Add(NpcKind.Pondkeeper, Offset(landing, -2, 0, 0));
            Add(NpcKind.Porter, Offset(market, -7, 0, 0));
            Add(NpcKind.Artisan, Offset(market, 7, 0, 0));
            Add(NpcKind.Netmender, Offset(dock, 0, 0, -1));
            Add(NpcKind.Mason, Offset(yard, -2, 0, -1));
            Add(NpcKind.Archivist, Offset(yard, 2, 0, 3));
            Add(NpcKind.Salvager, Offset(yard, 1, 0, -1));

            foreach (var town in sites.Towns)
                if (town.Id != WorldSites.Shelter)
                    Add(NpcKind.Lamptender, Offset(WorldSites.KeeperPost(town), 1, -2, 0));

            Add(NpcKind.Tuftback, Offset(village, -5, 0, 0), pasture: true);
            Add(NpcKind.Tuftback, Offset(village, -7, 0, 0), pasture: true);
        }

        public int LightAt(BlockPosition cell)
        {
            if (lightCache.TryGetValue(cell, out int light)) return light;
            light = environment.LightAt(cell);
            if (light < NpcCatalog.MaxLight)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    NpcPlayer p = players[i];
                    if (p.Emission <= light) continue;
                    int value = Math.Min(NpcCatalog.MaxLight, p.Emission - (int)Math.Ceiling(Math.Sqrt(Distance2(p.Light, cell))));
                    if (value > light && nav.Clear(p.Light, cell, true)) light = value;
                }
            }
            lightCache[cell] = light;
            return light;
        }

        bool NearAny(BlockPosition place, int radius)
        {
            for (int i = 0; i < players.Count; i++)
                if (Distance2(players[i].Feet, place) <= radius * radius) return true;
            return false;
        }

        bool FindPlayer(string key, out NpcPlayer player)
        {
            for (int i = 0; i < players.Count; i++)
                if (key == players[i].Key) { player = players[i]; return true; }
            player = default;
            return false;
        }

        bool Relocate(NpcActor a, BlockPosition at, int radius)
        {
            // An enclosed resident stays put until the player repairs the
            // floor or opens a route. Check the actual landing cell too.
            BlockPosition p = default;
            bool animal = a.kind.Animal();
            bool connected = a.Feet == at && (animal && nav.FindConnectedFloor(a.Feet, out p, occupied, a) ||
                nav.FindConnectedFloor(a.Feet, out p, occupied));
            if (!connected && (NearAny(a.Feet, NpcCatalog.UnseenRadius) || !nav.FindFloor(at, radius, out p, occupied) ||
                !OutsideEveryView(p)) || reservedBodies.Contains(p)) return false;
            // With no roomier floor in reach, falling beats hanging in the air.
            if (animal && !nav.TryFace(p, a.kind, a.facing, out a.facing, occupied, a.young, a.Feet) && !connected)
                return false;
            a.furniture = 0;
            occupied.Remove(a.Feet);
            a.Feet = p;
            a.stuck = 0;
            occupied.Add(p);
            return true;
        }

        bool ContinueRetreat(NpcActor a, int duration)
        {
            var next = a.retreat.next;
            if (next == default || a.action != NpcAction.Retreat || occupied.Contains(next) ||
                LightAt(a.Feet) != a.retreat.light) return false;
            var motion = a.kind.Motion();
            bool open = false;
            for (int n = 0; n < (motion == NpcMotion.Walk ? 4 : 6); n++)
            {
                // Recheck after a wall, water, a moving light or another
                // creature changes the route. Any new shade gets a fresh search.
                if (!nav.Neighbor(a.Feet, n, motion, out var at) || occupied.Contains(at)) continue;
                if (LightAt(at) != a.retreat.light) return false;
                if (at == next) open = true;
            }
            if (!open) return false;
            if (!StepTo(a, next, NpcAction.Retreat, duration)) return false;
            a.retreat.Consume();
            return true;
        }

        bool Move(NpcActor a, BlockPosition goal, NpcAction action, int duration, bool escape = false, bool urgent = false) =>
            TryMove(a, goal, action, duration, escape, urgent) == NpcNavigation.RouteResult.Step;

        NpcNavigation.RouteResult TryMove(NpcActor a, BlockPosition goal, NpcAction action,
            int duration, bool escape = false, bool urgent = false)
        {
            if (now < a.nextMove || (!escape && a.Feet == goal)) return NpcNavigation.RouteResult.Waiting;
            if (escape && ContinueRetreat(a, duration)) return NpcNavigation.RouteResult.Step;
            a.retreat = default;
            // Hostiles have their own cap and always search. Everyone else shares
            // MaxSearches per step, except a person fleeing a threat. A refused
            // search retries on the next step instead of idling.
            if (!a.kind.Hostile() && !urgent)
            {
                if (searches >= MaxSearches)
                {
                    firstDeferred ??= a;
                    sample.DeferredPaths++;
                    a.nextDecision = now + Period;
                    return NpcNavigation.RouteResult.Deferred;
                }
                searches++;
            }
            // A trapped creature still tests nearby openings on every attempt.
            // Stagger the larger searches until one finds a way out. Checking
            // the light on the creature itself is never throttled.
            bool waiting = escape && a.action == NpcAction.Cower && a.stuck > 0;
            int budget = !escape ? 84 : waiting && ((a.stuck + a.id) & 3) != 0 ? 18 : 144;
            var walk = a.kind.Named() || a.kind.Worker() ? residentNav : nav;
            bool found = walk.Next(a.Feet, goal, out var next, occupied, escape ? lightProbe : null, budget,
                escape ? a.lastSeen : (BlockPosition?)null, a.kind.Motion(),
                a.kind.Hostile() && a.avoidUntil > now ? a.avoidStep : null);
            sample.LocalSearches++;
            sample.LocalNodes += walk.Expanded;
            if (!found)
            {
                a.stuck++;
                sample.BlockedPaths++;
                a.nextMove = now + 8;
                return NpcNavigation.RouteResult.Obstructed;
            }
            if (a.kind.Hostile() && !escape && LightAt(next) > NpcCatalog.Dark)
            {
                a.action = NpcAction.Hesitate;
                return NpcNavigation.RouteResult.Waiting;
            }
            if (!escape && (a.kind.Worker() || a.kind.Named()) && RepeatingApproach(a, goal, next))
                return NpcNavigation.RouteResult.Obstructed;
            if (escape) a.retreat = nav.Continuation;
            return StepTo(a, next, action, duration) ? NpcNavigation.RouteResult.Step : NpcNavigation.RouteResult.Obstructed;
        }

        // Both local walks and sliced commutes can lose the same approach
        // when a fixture or another occupant blocks a planned step. A single
        // reversal can be legitimate. A second one at the same goal must wait.
        bool RepeatingApproach(NpcActor actor, BlockPosition goal, BlockPosition next)
        {
            bool returning = actor.routeGoal == goal && actor.lastCell == next && now - actor.lastMoved <= 60;
            actor.routeGoal = goal;
            if (actor.reversing && returning)
            {
                actor.action = NpcAction.Watch;
                actor.stuck++;
                actor.nextMove = now + 32;
                sample.BlockedPaths++;
                RecordDuty(actor, DutyReason.Obstructed, next);
                if (actor.commute is { } route)
                {
                    route.left = 0;
                    route.avoid = next;
                    route.retry = actor.nextMove;
                }
                return true;
            }
            actor.reversing = returning;
            return false;
        }

        // A planned step can still fail on the live body, stance or door.
        // Yielding must also leave the former cell clear for the next walker.
        bool StepTo(NpcActor a, BlockPosition next, NpcAction action, int duration, bool yielding = false)
        {
            byte facing = (byte)Facing(a.Feet, next, a.facing);
            bool blocked = occupied.Contains(next) || reservedBodies.Contains(next);
            if (blocked || a.kind.Animal() && !nav.TryFace(next, a.kind, facing, out facing, occupied, a.young,
                yielding ? null : a.Feet, yielding ? null : a.Feet))
            {
                // Search ignores body length. Count a corner that this animal
                // cannot take, or a pet waits there instead of rejoining its owner.
                if (!blocked) a.stuck++;
                a.action = NpcAction.Watch;
                a.nextMove = now + Period;
                return false;
            }
            // Search never mutates the world. Open both panels through the
            // host only at the threshold and verify the live result before entry.
            if (a.kind.Named() || a.kind.Worker())
            {
                long due = now + duration + SimulationTime.TicksPerSecond;
                if (world.GetBlock(next) == BlockRegistry.Doorleaf)
                {
                    bool opened = Distance2(a.Feet, next) == 1 && CanOpenEntrance(next) && OpenEntrance(next);
                    if (opened && CloseEntrance != null) thresholds[next] = due;
                    if (!opened || !nav.Walkable(next))
                    {
                        a.action = NpcAction.Watch;
                        a.nextMove = now + duration;
                        return false;
                    }
                }
                // Followers extend an existing obligation. Passing through a
                // player-opened door never creates one, including after reload.
                else if (thresholds.ContainsKey(next)) thresholds[next] = due;
                if (thresholds.ContainsKey(a.Feet)) thresholds[a.Feet] = due;
            }
            // Guard the actual step, including cached paths, direct shade moves and
            // ordinary pursuit. One reversal can be a legitimate escape from light.
            if (a.kind.Hostile())
            {
                bool back = next == a.lastCell && now - a.lastMoved <= 60;
                if (back && a.reversals > 0 || next == a.avoidStep && now < a.avoidUntil)
                {
                    a.retreat = default;
                    a.refuge = default;
                    a.avoidStep = next;
                    a.avoidUntil = now + 60;
                    a.action = NpcAction.Cower;
                    a.nextMove = now + 12;
                    a.stuck++;
                    sample.HostileReversals++;
                    return false;
                }
                a.reversals = back ? a.reversals + 1 : 0;
            }
            a.furniture = 0;
            a.lastCell = a.Feet;
            occupied.Remove(a.Feet);
            occupied.Add(next);
            a.facing = facing;
            a.Feet = next;
            a.action = action;
            a.lastMoved = now;
            a.nextMove = now + duration;
            a.stuck = 0;
            return true;
        }
    }
}
