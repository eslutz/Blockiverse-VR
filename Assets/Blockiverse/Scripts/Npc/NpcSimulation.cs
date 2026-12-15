using System;
using System.Collections.Generic;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    // Owned exclusively by a host, including solo play. The caller supplies fresh
    // player observations, authoritative bags and a renderer-independent light field.
    public sealed partial class NpcSimulation
    {
        public const int Period = 4;
        readonly VoxelWorld world;
        readonly WorldSites sites;
        readonly BlockPosition spawn;
        readonly NpcNavigation nav;
        readonly SurvivalBiomeResolver biomes;
        readonly INpcEnvironment environment;
        readonly List<NpcActor> actors = new(NpcCatalog.MaxActors);
        readonly Dictionary<string, NpcProfile> profiles = new(StringComparer.Ordinal);
        readonly HashSet<BlockPosition> occupied = new();
        readonly Dictionary<BlockPosition, int> lightCache = new(512);
        readonly Dictionary<string, BlockPosition> noise = new(StringComparer.Ordinal);
        readonly Dictionary<string, long> noiseExpiry = new(StringComparer.Ordinal);
        readonly Func<BlockPosition, int> lightProbe;
        IReadOnlyList<NpcPlayer> players = Array.Empty<NpcPlayer>();
        int nextId = 1, day, searches;
        long now, nextSpawn, nextUpdate;
        float phase;
        bool populated;
        readonly BlockPosition camp, village, market, yard, cellar;

        public IReadOnlyList<NpcActor> Actors => actors;
        public int Day => day;
        public BlockPosition Cellar => cellar;
        public BlockPosition Kiln => yard;
        public event Action<NpcPlayer, float> Damage;
        public event Action<string> ProfileChanged;
        public event Action<NpcPlayer, ItemStack, BlockPosition> Drop;
        public Func<NpcPlayer, BlockPosition, bool> RestoreKiln { get; set; }

        public NpcSimulation(VoxelWorld world, BlockRegistry blocks, WorldSites sites, BlockPosition spawn,
            INpcEnvironment environment, NpcSave save = null)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            this.sites = sites ?? throw new ArgumentNullException(nameof(sites));
            this.environment = environment ?? throw new ArgumentNullException(nameof(environment));
            this.spawn = spawn;
            nav = new NpcNavigation(world, blocks ?? throw new ArgumentNullException(nameof(blocks)));
            biomes = new SurvivalBiomeResolver(world.Seed, world.Bounds.Height);
            lightProbe = LightAt;
            camp = Site(WorldSites.Shelter, spawn);
            village = Site(WorldSites.Village, camp);
            market = Site(WorldSites.Market, village);
            yard = Site(WorldSites.Kiln, market);
            cellar = FindCellar();
            if (save == null) return;
            if (!save.IsValid(world.Bounds)) throw new ArgumentException("Invalid NPC snapshot.", nameof(save));
            nextId = save.nextId;
            day = save.day;
            phase = save.phase;
            nextSpawn = save.nextSpawn;
            populated = save.populated;
            foreach (var saved in save.actors)
            {
                var a = saved.Copy();
                a.action = NpcAction.Idle;
                a.target = null;
                a.warningEnd = a.nextMove = a.nextDecision = 0;
                a.darkSince = -1;
                actors.Add(a);
                occupied.Add(a.Feet);
            }
            foreach (var p in save.players) profiles.Add(p.key, p.Copy());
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
                actors = new NpcActor[actors.Count], players = new NpcProfile[profiles.Count],
                nextId = nextId, day = day, phase = phase, nextSpawn = nextSpawn, populated = populated
            };
            for (int i = 0; i < actors.Count; i++) save.actors[i] = actors[i].Copy();
            int index = 0;
            foreach (var p in profiles.Values) save.players[index++] = p.Copy();
            return save;
        }

        public NpcProfile Profile(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > 128) return null;
            if (profiles.TryGetValue(key, out var p)) return p;
            if (profiles.Count >= 128) return null;
            p = new NpcProfile { key = key, safeUntil = now + 200 };
            profiles.Add(key, p);
            return p;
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
            if (!profiles.ContainsKey(key) || !world.Bounds.Contains(at)) return;
            noise[key] = at;
            noiseExpiry[key] = now + 40;
        }

        public bool Advance(long tick, float normalizedTime, IReadOnlyList<NpcPlayer> observations)
        {
            if (tick < nextUpdate) return false;
            now = tick;
            nextUpdate = tick + Period;
            players = observations ?? Array.Empty<NpcPlayer>();
            lightCache.Clear();
            searches = 0;
            bool dawn = populated && WorldConstants.IsNight(phase) && WorldConstants.IsDay(normalizedTime);
            phase = normalizedTime;
            if (!populated)
            {
                Populate();
                populated = true;
            }
            if (dawn) { day++; NewDay(); }
            if (players.Count == 0) return true;
            occupied.Clear();
            foreach (var a in actors) occupied.Add(a.Feet);
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                occupied.Add(player.Feet);
                if (Profile(player.Key) is { } p) Observe(player, p);
            }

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
                if (!NearAny(a.Feet, 56) || (!nav.Walkable(a.Feet) && !Relocate(a, a.Feet, 2)))
                {
                    occupied.Remove(a.Feet);
                    actors.RemoveAt(i);
                    continue;
                }
                Hunt(a);
            }
            for (int i = actors.Count - 1; i >= 0; i--)
            {
                var a = actors[i];
                if (a.kind.Hostile() || now < a.nextDecision) continue;
                bool near = NearAny(a.Feet, 42);
                if (!near && a.kind.Animal() && !a.Tamed && a.feeds == 0 && !sites.InSettlement(a.Home))
                {
                    occupied.Remove(a.Feet);
                    actors.RemoveAt(i);
                    continue;
                }
                // Keep a travelling person on schedule while a player waits at
                // their destination. Sleeping and working actors stay coarse.
                bool travelling = a.kind.Named() && a.action == NpcAction.Walk;
                a.nextDecision = now + (near || travelling ? Period : 40 + a.id % 20);
                if (!nav.Walkable(a.Feet) && !Relocate(a, a.Feet, 3)) continue;
                if (a.kind.Animal()) Tend(a, near);
                else Routine(a, near);
            }
            return true;
        }

        NpcActor Add(NpcKind kind, BlockPosition near, int radius = 3)
        {
            if (actors.Count >= NpcCatalog.MaxActors || !nav.FindFloor(near, radius, out var feet, occupied)) return null;
            var a = new NpcActor
            {
                id = nextId++, kind = kind, Feet = feet, Home = feet, hp = NpcCatalog.Get(kind).Health,
                variant = (byte)(DeterministicHash.Hash(world.Seed, feet.X, feet.Y, feet.Z, 7124) % 6)
            };
            actors.Add(a);
            occupied.Add(feet);
            return a;
        }

        void Populate()
        {
            if (!sites.TryFind(WorldSites.Shelter, out _)) return;
            Add(NpcKind.Nell, camp);
            Add(NpcKind.Bram, Offset(market, -10, 0, 9));
            Add(NpcKind.Iri, Offset(yard, -2, 0, 1));
            Add(NpcKind.Della, Offset(village, 4, 0, 0));
            Add(NpcKind.Clara, Offset(market, 10, 0, -9));
            Add(NpcKind.Kate, Offset(market, 0, 0, 4));
            int villagers = 3 + (int)(DeterministicHash.Hash(world.Seed, 1, 2, 3, 99) % 3);
            int artisans = 5 + (int)(DeterministicHash.Hash(world.Seed, 4, 5, 6, 99) % 4);
            int crew = 1 + (int)(DeterministicHash.Hash(world.Seed, 7, 8, 9, 99) % 3);
            for (int i = 0; i < villagers; i++) Add(NpcKind.Caretaker, Offset(village, i * 2 - 4, 0, -2));
            for (int i = 0; i < artisans; i++) Add(NpcKind.Artisan, Offset(market, i * 3 - 10, 0, 3));
            for (int i = 0; i < crew; i++) Add(NpcKind.Salvager, Offset(yard, i - 1, 0, 3));
            // A pair in Della's care keeps husbandry accessible on island and desert seeds.
            Add(NpcKind.Tuftback, Offset(village, -5, 0, 0));
            Add(NpcKind.Tuftback, Offset(village, -7, 0, 0));
        }

        public int LightAt(BlockPosition cell)
        {
            if (lightCache.TryGetValue(cell, out int light)) return light;
            light = environment.LightAt(cell);
            for (int i = 0; i < players.Count; i++)
            {
                NpcPlayer p = players[i];
                if (p.Emission <= light) continue;
                int value = p.Emission - (int)Math.Ceiling(Math.Sqrt(Distance2(p.Light, cell)));
                if (value > light && nav.Clear(p.Light, cell, true)) light = value;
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
            if (!nav.FindFloor(at, radius, out var p, occupied)) return false;
            occupied.Remove(a.Feet);
            a.Feet = p;
            a.stuck = 0;
            occupied.Add(p);
            return true;
        }

        bool Move(NpcActor a, BlockPosition goal, NpcAction action, int duration, bool escape = false)
        {
            if (now < a.nextMove || (!escape && a.Feet == goal)) return false;
            if (searches >= 14 && !a.kind.Hostile()) return false;
            searches++;
            if (!nav.Next(a.Feet, goal, out var next, occupied, escape ? lightProbe : null, escape ? 144 : 84,
                escape ? a.lastSeen : (BlockPosition?)null))
            {
                a.stuck++;
                a.nextMove = now + 8;
                return false;
            }
            if (a.kind.Hostile() && !escape && LightAt(next) >= NpcCatalog.Repel)
            {
                a.action = NpcAction.Hesitate;
                return false;
            }
            StepTo(a, next, action, duration);
            return true;
        }

        void StepTo(NpcActor a, BlockPosition next, NpcAction action, int duration)
        {
            occupied.Remove(a.Feet);
            occupied.Add(next);
            a.facing = (byte)Facing(a.Feet, next, a.facing);
            a.Feet = next;
            a.action = action;
            a.lastMoved = now;
            a.nextMove = now + duration;
            a.stuck = 0;
        }
    }
}
