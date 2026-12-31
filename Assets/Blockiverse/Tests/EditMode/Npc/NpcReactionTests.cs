using System.Collections.Generic;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Tests.EditMode
{
    // NPC review item 18: specified reactions that had no tests, in the order the
    // report lists them. See docs/planning/proposals/settlements.md and
    // docs/game-design/rulesets/voxel_living_settlements_ruleset.md.
    public sealed class NpcReactionTests
    {
        sealed class Dark : INpcEnvironment
        {
            public int LightAt(BlockPosition feet) => 0;
        }

        const string Key = "traveler";
        const float Noon = .3f;
        // A pinned hostile: Hunt returns at its rest check, so it never moves
        // unless Kate's interrupt shortens the rest.
        const long Pinned = 100000;

        static VoxelWorld Flat(int size, int floorY = 0, int height = 12)
        {
            var w = new VoxelWorld(new WorldBounds(size, height, size), 16, 45);
            for (int x = 0; x < size; x++)
            for (int z = 0; z < size; z++)
            for (int y = 0; y <= floorY; y++)
                w.SetBlock(new BlockPosition(x, y, z), y == floorY ? BlockRegistry.MeadowTurf : BlockRegistry.Graystone, false);
            return w;
        }

        static NpcActor Actor(NpcKind kind, BlockPosition at, int hp = -1) => new()
        {
            kind = kind, Feet = at, Home = at, hp = hp < 0 ? NpcCatalog.Get(kind).Health : hp
        };

        // Ids follow the argument order. The player's profile is already past its
        // entry grace, so hostiles may target it once it leaves every sanctuary.
        static NpcSimulation Sim(VoxelWorld world, WorldSites sites, BlockPosition spawn, float phase, params NpcActor[] actors)
        {
            for (int i = 0; i < actors.Length; i++) actors[i].id = i + 1;
            var save = new NpcSave
            {
                populated = true, actors = actors, nextId = actors.Length + 1, nextSpawn = 999999, phase = phase,
                players = new[] { new NpcProfile { key = Key } }
            };
            Assert.That(save.TryValidate(world.Bounds, out var why), Is.True, why);
            return new NpcSimulation(world, BlockRegistry.Default, sites, spawn, new Dark(), save);
        }

        static NpcSimulation Sim(VoxelWorld world, BlockPosition spawn, float phase, params NpcActor[] actors) =>
            Sim(world, new WorldSites(world.Bounds.Width, new int[world.Bounds.Width * world.Bounds.Depth]), spawn, phase, actors);

        static NpcActor Get(NpcSimulation sim, int id) => sim.Actors.Single(a => a.id == id);

        static NpcPlayer[] At(BlockPosition feet) => new[] { new NpcPlayer(Key, feet, new Inventory()) };

        // ---- Kate's escort interrupt (NpcPeople.cs, Patrol) ---------------------

        // Kate stands on the spawn point, which is where every patrol stop falls
        // back to on an empty WorldSites, so her routine never walks her away.
        // The player stays inside the spawn sanctuary so the hostile never hunts.
        static readonly BlockPosition KateSpawn = new(16, 1, 16);
        static NpcPlayer[] Bystander => At(Offset(KateSpawn, 0, 0, -3));

        static NpcActor PinnedVeilpaw(BlockPosition at, int hp = -1)
        {
            var a = Actor(NpcKind.Veilpaw, at, hp);
            a.restUntil = Pinned;
            return a;
        }

        static void Run(NpcSimulation sim, long from, long to, NpcPlayer[] players, float phase = Noon)
        {
            for (long t = from; t <= to; t += NpcSimulation.Period) sim.Advance(t, phase, players);
        }

        [Test]
        public void KateInterruptsAHostileFourBlocksAwayAndThenWaitsOneHundredTicks()
        {
            var sim = Sim(Flat(32), KateSpawn, Noon, Actor(NpcKind.Kate, KateSpawn), PinnedVeilpaw(Offset(KateSpawn, 4, 0, 0)));
            var kate = Get(sim, 1);
            var veilpaw = Get(sim, 2);
            int health = veilpaw.hp;

            sim.Advance(0, Noon, Bystander);
            Assert.That(veilpaw.hp, Is.EqualTo(health - 4), "exactly four blocks away is in reach");
            Assert.That(veilpaw.restUntil, Is.EqualTo(32), "the interrupt grants breathing space");
            Assert.That(veilpaw.warningEnd, Is.Zero);
            Assert.That(kate.action, Is.EqualTo(NpcAction.Guard));
            Assert.That(kate.nextCall, Is.EqualTo(100), "five seconds at 20 ticks per second");

            Run(sim, NpcSimulation.Period, 96, Bystander);
            Assert.That(veilpaw.hp, Is.EqualTo(health - 4), "no second interrupt inside the cooldown");
            Assert.That(sim.Actors, Has.Member(veilpaw));

            sim.Advance(100, Noon, Bystander);
            Assert.That(veilpaw.hp, Is.EqualTo(health - 8), "the cooldown has elapsed");
            Assert.That(kate.nextCall, Is.EqualTo(200));
        }

        [Test]
        public void KateIgnoresAHostileJustBeyondFourBlocks()
        {
            var sim = Sim(Flat(32), KateSpawn, Noon, Actor(NpcKind.Kate, KateSpawn), PinnedVeilpaw(Offset(KateSpawn, 4, 0, 1)));
            var kate = Get(sim, 1);
            var veilpaw = Get(sim, 2);
            int health = veilpaw.hp;
            Run(sim, 0, 120, Bystander);
            Assert.That(veilpaw.hp, Is.EqualTo(health));
            Assert.That(veilpaw.restUntil, Is.EqualTo(Pinned));
            Assert.That(kate.nextCall, Is.Zero);
        }

        [TestCase(3)]
        [TestCase(1)]
        public void KateLeavesTheHostileAtLeastOneHealthPoint(int hp)
        {
            var sim = Sim(Flat(32), KateSpawn, Noon, Actor(NpcKind.Kate, KateSpawn), PinnedVeilpaw(Offset(KateSpawn, 2, 0, 0), hp));
            var veilpaw = Get(sim, 2);
            sim.Advance(0, Noon, Bystander);
            Assert.That(veilpaw.hp, Is.EqualTo(1));
            Run(sim, NpcSimulation.Period, 100, Bystander);
            Assert.That(veilpaw.hp, Is.EqualTo(1), "a second interrupt does not finish it either");
            Assert.That(sim.Actors, Has.Member(veilpaw), "Kate never removes the encounter");
            Assert.That(sim.Save().TryValidate(new WorldBounds(32, 12, 32), out var why), Is.True, why);
        }

        [Test]
        public void KateWithoutHerKitDoesNotInterrupt()
        {
            var kate = Actor(NpcKind.Kate, KateSpawn);
            // A stocked bench that lacks the Bronze Striker and Guard.
            kate.workshop = new NpcWorkshopState
            {
                stock = new[]
                {
                    new NpcStock { item = ItemId.Glowwick.Value, count = 1, durability = ItemRegistry.Default.Get(ItemId.Glowwick).MaxDurability }
                }
            };
            var sim = Sim(Flat(32), KateSpawn, Noon, kate, PinnedVeilpaw(Offset(KateSpawn, 2, 0, 0)));
            var veilpaw = Get(sim, 2);
            int health = veilpaw.hp;
            Run(sim, 0, 120, Bystander);
            Assert.That(veilpaw.hp, Is.EqualTo(health));
            Assert.That(veilpaw.restUntil, Is.EqualTo(Pinned));
            Assert.That(Get(sim, 1).nextCall, Is.Zero, "the early-out does not start the cooldown");
        }

        [Test]
        public void KateDoesNotInterruptWhileRecoveringAfterAnEscort()
        {
            var kate = Actor(NpcKind.Kate, KateSpawn);
            kate.restUntil = 200;
            var sim = Sim(Flat(32), KateSpawn, Noon, kate, PinnedVeilpaw(Offset(KateSpawn, 2, 0, 0)));
            kate = Get(sim, 1);
            var veilpaw = Get(sim, 2);
            int health = veilpaw.hp;
            Run(sim, 0, 196, Bystander);
            Assert.That(kate.action, Is.EqualTo(NpcAction.Recover));
            Assert.That(veilpaw.hp, Is.EqualTo(health));
            sim.Advance(200, Noon, Bystander);
            Assert.That(veilpaw.hp, Is.EqualTo(health - 4));
        }

        // ---- Trip expiry (NpcPeople.cs, Patrol) ----------------------------------

        NpcActor Escort(long endTrip)
        {
            var kate = Actor(NpcKind.Kate, KateSpawn);
            kate.owner = Key;
            kate.following = true;
            kate.endTrip = endTrip;
            return kate;
        }

        [Test]
        public void ATripEndsAtItsDeadlineAndKateRestsFourHundredTicks()
        {
            var sim = Sim(Flat(32), KateSpawn, Noon, Escort(40));
            var kate = Get(sim, 1);
            var player = Bystander;
            int start = Distance2(kate.Feet, player[0].Feet);
            Run(sim, 0, 36, player);
            Assert.That(kate.owner, Is.EqualTo(Key), "the trip is still running");
            Assert.That(kate.following, Is.True);
            Assert.That(Distance2(kate.Feet, player[0].Feet), Is.LessThan(start), "Kate walks with the player");

            sim.Advance(40, Noon, player);
            Assert.That(kate.owner, Is.Null);
            Assert.That(kate.following, Is.False);
            Assert.That(kate.restUntil, Is.EqualTo(440));
            Assert.That(kate.action, Is.EqualTo(NpcAction.Rest));

            sim.Advance(44, Noon, player);
            Assert.That(kate.action, Is.EqualTo(NpcAction.Recover));
            Assert.That(sim.Save().TryValidate(new WorldBounds(32, 12, 32), out var why), Is.True, why);
        }

        [Test]
        public void ATripEndsWhenItsPlayerDisconnects()
        {
            var sim = Sim(Flat(32), KateSpawn, Noon, Escort(NpcSimulation.ExpeditionTicks));
            var kate = Get(sim, 1);
            // Someone else is still connected, so the simulation keeps running.
            var other = new[] { new NpcPlayer("someone-else", Offset(KateSpawn, 0, 0, -3), new Inventory()) };
            sim.Advance(0, Noon, other);
            Assert.That(kate.owner, Is.Null);
            Assert.That(kate.following, Is.False);
            Assert.That(kate.restUntil, Is.EqualTo(400));
            Assert.That(kate.action, Is.EqualTo(NpcAction.Rest));
        }

        [Test]
        public void AcceptingAnEscortReleasesConversationAndStartsThreeMinutesAtFirstDecision()
        {
            var world = Flat(32);
            var sim = Sim(world, KateSpawn, Noon, Actor(NpcKind.Kate, KateSpawn));
            var players = Bystander;
            var player = players[0];
            var kate = Get(sim, 1);
            var bond = sim.Profile(Key).Feelings(NpcKind.Kate);
            bond.trust = bond.respect = bond.affection = bond.interest = 80;
            bond.met = true;
            kate.nextDecision = 40;
            sim.Advance(0, Noon, players);
            Assert.That(sim.Request(player, kate.id, NpcRequest.Talk).Accepted, Is.True);
            sim.ListenTo(kate.id, player.Feet, Key);
            Assert.That(sim.Request(player, kate.id, NpcRequest.Invite).Accepted, Is.True);
            Assert.That(kate.talkingTo, Is.Null);
            Assert.That(kate.talkUntil, Is.Zero);
            sim.ListenTo(kate.id, player.Feet, Key);
            sim.Advance(4, Noon, players);
            Assert.That(kate.action, Is.EqualTo(NpcAction.Guide));
            Assert.That(kate.endTrip, Is.EqualTo(4 + NpcSimulation.ExpeditionTicks));

            var save = sim.Save();
            Assert.That(save.TryValidate(world.Bounds, out var why), Is.True, why);
            var resumed = new NpcSimulation(world, BlockRegistry.Default, new WorldSites(32, new int[1024]),
                KateSpawn, new Dark(), save);
            resumed.Advance(kate.endTrip - 4, Noon, players);
            Assert.That(Get(resumed, 1).following, Is.True);
            resumed.Advance(kate.endTrip, Noon, players);
            Assert.That(Get(resumed, 1).following, Is.False);
        }

        [Test]
        public void TheExpeditionLastsThreeMinutes()
        {
            Assert.That(NpcSimulation.ExpeditionTicks, Is.EqualTo(3 * 60 * WorldConstants.TicksPerSecond));
        }

        // ---- Sanctuary in Vulnerable (NpcEncounters.cs) -------------------------

        static readonly BlockPosition FlatSpawn = new(8, 1, 8);

        [Test]
        public void PresenceRetainsConversationWithoutGrantingExtraActionReach()
        {
            var world = Flat(32);
            var sim = Sim(world, KateSpawn, Noon, Actor(NpcKind.Nell, KateSpawn));
            var nell = Get(sim, 1);
            nell.nextMove = 200;
            var start = At(Offset(KateSpawn, 3, 0, 0));
            var edge = At(Offset(KateSpawn, 4, 0, 0));
            var away = At(Offset(KateSpawn, 5, 0, 0));
            sim.Advance(0, Noon, start);
            Assert.That(sim.Request(start[0], 1, NpcRequest.Talk).Accepted, Is.True);
            sim.Advance(4, Noon, edge);
            Assert.That(nell.action, Is.EqualTo(NpcAction.Talk));
            Assert.That(sim.Request(edge[0], 1, NpcRequest.Talk).Accepted, Is.False);
            sim.Advance(8, Noon, away);
            Assert.That(nell.talkingTo, Is.Null);
            world.SetBlock(Offset(KateSpawn, 1, 1, 0), BlockRegistry.Graystone);
            Assert.That(sim.Request(start[0], 1, NpcRequest.Talk).Accepted, Is.False);
            Assert.That(NpcReach.CanRemain(world, BlockRegistry.Default, edge[0].Feet, nell.InteractionCell), Is.False);
            world.SetBlock(Offset(KateSpawn, 1, 1, 0), BlockRegistry.Air);
            var threatened = Sim(world, KateSpawn, Noon, Actor(NpcKind.Nell, KateSpawn),
                PinnedVeilpaw(Offset(KateSpawn, -2, 0, 0)));
            Assert.That(threatened.Request(start[0], 1, NpcRequest.Talk).Accepted, Is.False);
        }

        [Test]
        public void AVisibleResidentWaitsForConnectedGroundAfterFloorRemoval()
        {
            var world = Flat(32);
            var at = new BlockPosition(20, 1, 16);
            var sim = Sim(world, KateSpawn, Noon, Actor(NpcKind.Nell, at));
            var players = new[] { At(KateSpawn)[0], new NpcPlayer("witness", Offset(at, 4, 0, 0), new Inventory()) };
            world.SetBlock(Offset(at, 0, -1, 0), BlockRegistry.Air);
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
            for (int y = 0; y < 6; y++)
                if (x != 0 || z != 0) world.SetBlock(Offset(at, x, y, z), BlockRegistry.Graystone);
            var nell = Get(sim, 1);
            nell.nextMove = 99;
            for (int tick = 0; tick <= 48; tick += NpcSimulation.Period)
            {
                sim.Advance(tick, Noon, players);
                Assert.That(nell.Feet, Is.EqualTo(at));
            }
            world.SetBlock(Offset(at, 0, -1, 0), BlockRegistry.MeadowTurf);
            sim.Advance(52, Noon, players);
            Assert.That(nell.Feet, Is.EqualTo(at));
            Assert.That(new NpcNavigation(world, BlockRegistry.Default).Walkable(nell.Feet), Is.True);
        }

        static NpcActor FollowingPet(BlockPosition at)
        {
            var pet = Actor(NpcKind.Tuftback, at);
            pet.owner = Key;
            pet.feeds = 2;
            pet.following = true;
            return pet;
        }

        [Test]
        public void ADeferredPetWaitsForItsTurnAndFollowsWithARealStep()
        {
            var world = Flat(32);
            var at = Offset(KateSpawn, 3, 0, 0);
            var cast = new NpcActor[15];
            cast[0] = FollowingPet(at);
            // Fourteen real paths consume the tick's non-urgent budget.
            for (int i = 1; i < cast.Length; i++)
            {
                cast[i] = Actor(NpcKind.Tuftback, new BlockPosition(i + 2, 1, 4));
                cast[i].Home = Offset(cast[i].Feet, 0, 0, 8);
            }
            var sim = Sim(world, KateSpawn, Noon, cast);
            var players = At(KateSpawn);
            sim.Advance(0, Noon, players);
            var pet = Get(sim, 1);
            Assert.That(pet.Feet, Is.EqualTo(at));
            Assert.That(pet.stuck, Is.Zero);
            Assert.That(sim.LastDecision.DeferredPaths, Is.EqualTo(1));
            Assert.That(sim.LastDecision.BlockedPaths, Is.Zero);
            sim.Advance(NpcSimulation.Period, Noon, players);
            Assert.That(pet.Feet, Is.EqualTo(Offset(at, -1, 0, 0)));
        }

        [Test]
        public void ASecondObserverCanPreventDistantPetCatchUp()
        {
            var world = Flat(48);
            var at = new BlockPosition(3, 1, 4);
            var sim = Sim(world, KateSpawn, Noon, FollowingPet(at));
            var owner = At(new BlockPosition(40, 1, 40));
            var witness = new NpcPlayer("witness", Offset(at, 0, 0, -3), new Inventory());
            var observers = new[] { owner[0], witness };
            var pet = Get(sim, 1);
            for (int tick = 0; tick <= 60; tick += NpcSimulation.Period)
            {
                var before = pet.Feet;
                sim.Advance(tick, Noon, observers);
                Assert.That(Distance2(before, pet.Feet), Is.LessThanOrEqualTo(1));
            }
            for (int tick = 64; tick <= 180; tick += NpcSimulation.Period)
                sim.Advance(tick, Noon, owner);
            Assert.That(Distance2(pet.Feet, owner[0].Feet), Is.LessThanOrEqualTo(12 * 12));
        }

        [TestCase(1, 0)]    // Attack already imminent at bedtime.
        [TestCase(8, 0)]    // A stalker closes the distance during the batch.
        [TestCase(1, 40)]   // Entry protection expires before dawn.
        public void SleepStopsBeforeAWarningCanBeSkipped(int distance, int protection)
        {
            var feet = new BlockPosition(4, 1, 4);
            var sim = Sim(Flat(32), KateSpawn, .75f, Actor(NpcKind.Veilpaw, Offset(feet, 0, 0, distance)));
            var players = At(feet);
            sim.Profile(Key).safeUntil = protection;
            int hits = 0;
            sim.Damage += (_, _) => hits++;
            int tick = 0;
            sim.Advance(tick, .75f, players);
            while (tick < 96 && !sim.SleepThreatened())
                sim.Advance(tick += NpcSimulation.Period, .75f, players);
            Assert.That(sim.SleepThreatened(), Is.True);
            Assert.That(tick, distance == 1 && protection == 0 ? Is.Zero : Is.Positive);
            Assert.That(hits, Is.Zero);
            int wake = tick;
            while (tick < wake + NpcCatalog.AttackWarning - NpcSimulation.Period)
                sim.Advance(tick += NpcSimulation.Period, .75f, players);
            Assert.That(hits, Is.Zero, "Every tick of the warning must run at ordinary speed.");
            for (int n = 0; n < 3 && hits == 0; n++)
                sim.Advance(tick += NpcSimulation.Period, .75f, players);
            Assert.That(hits, Is.EqualTo(1), "Waking must not grant immunity.");
        }

        [Test]
        public void HostilesOutsideASanctuaryDoNotInterruptProtectedSleep()
        {
            var sim = Sim(Flat(32), KateSpawn, .75f, Actor(NpcKind.Veilpaw, Offset(KateSpawn, 9, 0, 0)));
            var players = At(Offset(KateSpawn, 8, 0, 0));
            for (int tick = 0; tick <= 96; tick += NpcSimulation.Period)
            {
                sim.Advance(tick, .75f, players);
                Assert.That(sim.SleepThreatened(), Is.False);
            }
        }

        [TestCase(9, 0, true)]
        [TestCase(7, 6, true)]
        [TestCase(8, 4, false)]
        [TestCase(6, 6, false)]
        [TestCase(0, 0, false)]
        public void HostilesDoNotTargetAPlayerWithinNineBlocksOfSpawn(int dx, int dz, bool targeted)
        {
            var player = Offset(FlatSpawn, dx, 0, dz);
            var sim = Sim(Flat(48), FlatSpawn, .8f, Actor(NpcKind.Veilpaw, Offset(player, 2, 0, 0)));
            var veilpaw = Get(sim, 1);
            sim.Advance(0, .8f, At(player));
            if (targeted)
            {
                Assert.That(veilpaw.target, Is.EqualTo(Key));
                Assert.That(veilpaw.action, Is.EqualTo(NpcAction.Telegraph));
            }
            else
            {
                Assert.That(veilpaw.target, Is.Null);
                Assert.That(veilpaw.warningEnd, Is.Zero);
            }
        }

        [Test]
        public void SteppingIntoTheSpawnSanctuaryCancelsAPendingWarning()
        {
            var outside = Offset(FlatSpawn, 9, 0, 0);
            var sim = Sim(Flat(48), FlatSpawn, .8f, Actor(NpcKind.Veilpaw, Offset(outside, 2, 0, 0)));
            var veilpaw = Get(sim, 1);
            sim.Advance(0, .8f, At(outside));
            Assert.That(veilpaw.warningEnd, Is.GreaterThan(0), "precondition: a telegraphed attack");

            sim.Advance(4, .8f, At(Offset(FlatSpawn, 8, 0, 0)));
            Assert.That(veilpaw.warningEnd, Is.Zero);
            Assert.That(veilpaw.target, Is.Null);
            Assert.That(veilpaw.memoryUntil, Is.Zero, "a protected player is not stalked either");
            Assert.That(veilpaw.action, Is.EqualTo(NpcAction.Hesitate));
        }

        // Settlements only exist on generated worlds: WorldSites.Add is internal.
        [Test]
        public void HostilesDoNotTargetAPlayerInsideASettlement()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, 6401);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = preset.GenerateNewWorld();
            var sites = preset.Sites;
            var spawn = settings.SpawnPosition;
            var nav = new NpcNavigation(world, BlockRegistry.Default);

            var inside = new List<BlockPosition>();
            foreach (var site in sites.Landmarks.Where(s => s.IsSettlement))
                for (int dx = -site.Radius; dx <= site.Radius; dx++)
                for (int dz = -site.Radius; dz <= site.Radius; dz++)
                    inside.Add(Offset(site.Feet, dx, 0, dz));
            var outside = new List<BlockPosition>();
            for (int x = 4; x < 124; x += 3)
            for (int z = 4; z < 124; z += 3)
                outside.Add(new BlockPosition(x, sites.SurfaceY(x, z) + 1, z));

            Assert.That(FindPair(nav, sites, spawn, inside, true, out var town, out var townHostile), Is.True,
                "no clear pair of floors inside a settlement");
            Assert.That(FindPair(nav, sites, spawn, outside, false, out var wild, out var wildHostile), Is.True,
                "no clear pair of floors in the open");

            var control = Encounter(world, sites, spawn, wild, wildHostile);
            Assert.That(control.target, Is.EqualTo(Key), "control: the same encounter outside a settlement is live");

            var sheltered = Encounter(world, sites, spawn, town, townHostile);
            Assert.That(sites.InSettlement(town), Is.True);
            Assert.That(sheltered.target, Is.Null);
            Assert.That(sheltered.warningEnd, Is.Zero);
            Assert.That(sheltered.action, Is.Not.EqualTo(NpcAction.Telegraph));
        }

        static NpcActor Encounter(VoxelWorld world, WorldSites sites, BlockPosition spawn, BlockPosition player, BlockPosition hostile)
        {
            var sim = Sim(world, sites, spawn, .8f, Actor(NpcKind.Veilpaw, hostile));
            Assert.That(sim.LightAt(player), Is.LessThanOrEqualTo(NpcCatalog.Dark));
            sim.Advance(0, .8f, At(player));
            return sim.Actors.Single();
        }

        // A player floor and a hostile floor two cells apart on one level, in clear
        // sight of each other at both head and foot height, well away from spawn.
        static bool FindPair(NpcNavigation nav, WorldSites sites, BlockPosition spawn, IEnumerable<BlockPosition> candidates,
            bool inside, out BlockPosition player, out BlockPosition hostile)
        {
            foreach (var candidate in candidates)
            {
                if (!nav.FindFloor(candidate, 0, out var p) || Distance2(p, spawn) < 16 * 16) continue;
                if (inside ? !sites.InSettlement(p) : sites.InSettlement(p, 8)) continue;
                foreach (var (dx, dz) in new[] { (2, 0), (-2, 0), (0, 2), (0, -2) })
                {
                    var h = Offset(p, dx, 0, dz);
                    if (!nav.Walkable(h) || sites.InSettlement(h) != inside) continue;
                    if (!nav.Clear(Offset(p, 0, 1, 0), Offset(h, 0, 1, 0)) || !nav.Clear(p, h)) continue;
                    player = p;
                    hostile = h;
                    return true;
                }
            }
            player = hostile = default;
            return false;
        }

        // ---- Reedcaller call propagation (NpcEncounters.cs, Hunt) ---------------

        [Test]
        public void AReedcallerAlertsFreeHuntersWithinFourteenBlocksOnly()
        {
            var player = new BlockPosition(16, 1, 32);
            var caller = Offset(player, 6, 0, 0);
            var alerted = Actor(NpcKind.Veilpaw, Offset(caller, 13, 0, 0)); // 19 from the player: cannot see it itself
            var beyond = Actor(NpcKind.Veilpaw, Offset(caller, 15, 0, 0));
            var guardian = Actor(NpcKind.Rootlurker, Offset(caller, 0, 0, 10));
            var fleeing = Actor(NpcKind.Veilpaw, Offset(caller, 0, 0, -8));
            fleeing.fleeing = true;
            // The caller is last, so the reverse hostile loop processes it first.
            var sim = Sim(Flat(64), new BlockPosition(2, 1, 2), .8f,
                alerted, beyond, guardian, fleeing, Actor(NpcKind.Reedcaller, caller));
            sim.Advance(0, .8f, At(player));

            var reed = Get(sim, 5);
            Assert.That(reed.action, Is.EqualTo(NpcAction.Warn));
            Assert.That(reed.nextCall, Is.EqualTo(240));
            Assert.That(reed.restUntil, Is.EqualTo(12));
            Assert.That(sim.Actors.Count, Is.EqualTo(5), "the call creates no additional mobs");

            var heard = Get(sim, 1);
            Assert.That(heard.memoryUntil, Is.EqualTo(80));
            Assert.That(heard.lastSeen, Is.EqualTo(player));
            Assert.That(heard.action, Is.EqualTo(NpcAction.Stalk), "the alerted hunter heads for the player");
            Assert.That(Distance2(heard.Feet, player), Is.LessThan(19 * 19));

            Assert.That(Get(sim, 2).memoryUntil, Is.Zero, "fifteen blocks is out of earshot");
            Assert.That(Get(sim, 3).memoryUntil, Is.Zero, "a guardian holds its post");
            Assert.That(Get(sim, 4).memoryUntil, Is.Zero, "a fleeing creature ignores the call");
        }

        // ---- Resident flee (NpcPeople.cs, Routine / Threatened) -----------------

        static readonly BlockPosition FleeSpawn = new(4, 1, 4);
        static readonly BlockPosition Mara = new(30, 1, 30);

        List<(NpcKind kind, string reason, BlockPosition goal)> FleeStep(VoxelWorld world, NpcKind resident, NpcActor hostile,
            out NpcActor actor)
        {
            var sim = Sim(world, FleeSpawn, .32f, Actor(resident, Mara), hostile);
            var duties = new List<(NpcKind, string, BlockPosition)>();
            sim.DutyChanged += (_, kind, reason, goal) => duties.Add((kind, reason, goal));
            sim.Advance(0, .32f, At(Offset(FleeSpawn, 1, 0, 1)));
            actor = Get(sim, 1);
            return duties;
        }

        [Test]
        public void AResidentWithAHostileInClearViewHeadsForSafety()
        {
            var duties = FleeStep(Flat(48), NpcKind.Mara, PinnedVeilpaw(Offset(Mara, 7, 0, 0)), out var mara);
            // On an empty WorldSites every town falls back to spawn, the nearest safe place.
            Assert.That(duties, Has.Member((NpcKind.Mara, DutyReason.Threat, FleeSpawn)));
            Assert.That(mara.action, Is.EqualTo(NpcAction.Walk));
            Assert.That(Distance2(mara.Feet, FleeSpawn), Is.LessThan(Distance2(Mara, FleeSpawn)));
        }

        [Test]
        public void AResidentIgnoresAHostileEightBlocksAway()
        {
            var duties = FleeStep(Flat(48), NpcKind.Mara, PinnedVeilpaw(Offset(Mara, 8, 0, 0)), out _);
            Assert.That(duties.Select(d => d.reason), Has.No.Member(DutyReason.Threat));
        }

        [Test]
        public void AResidentIgnoresAFleeingHostile()
        {
            var veilpaw = PinnedVeilpaw(Offset(Mara, 4, 0, 0));
            veilpaw.fleeing = true;
            var duties = FleeStep(Flat(48), NpcKind.Mara, veilpaw, out _);
            Assert.That(duties.Select(d => d.reason), Has.No.Member(DutyReason.Threat));
        }

        [Test]
        public void AResidentIgnoresAHostileBehindAWall()
        {
            var world = Flat(48);
            for (int y = 1; y <= 3; y++)
            for (int z = -2; z <= 2; z++)
                world.SetBlock(Offset(Mara, 3, y - 1, z), BlockRegistry.Graystone);
            var duties = FleeStep(world, NpcKind.Mara, PinnedVeilpaw(Offset(Mara, 6, 0, 0)), out _);
            Assert.That(duties.Select(d => d.reason), Has.No.Member(DutyReason.Threat));
        }

        [Test]
        public void KateDoesNotFleeAThreat()
        {
            var duties = FleeStep(Flat(48), NpcKind.Kate, PinnedVeilpaw(Offset(Mara, 7, 0, 0)), out _);
            Assert.That(duties.Select(d => d.reason), Has.No.Member(DutyReason.Threat));
        }

        // ---- Siftfoot Dig (NpcWildlife.cs, Tend) ---------------------------------

        // Floor at y = 5, so a seam can sit four cells below the animal's feet.
        static readonly BlockPosition Sift = new(16, 6, 16);

        // Far enough that the player does not disturb it (Forage's four-block visitor check).
        static NpcPlayer[] Watcher => At(Offset(Sift, 0, 0, 8));

        // One decision from the starting cell. A later random step could bring an
        // out-of-reach seam into reach, so the negative cases look only at this one.
        static NpcSimulation Siftfoot(VoxelWorld world, float phase)
        {
            var sim = Sim(world, new BlockPosition(2, 6, 2), phase, Actor(NpcKind.Siftfoot, Sift));
            sim.Advance(0, phase, Watcher);
            return sim;
        }

        [TestCase(2, -4, 2)]
        [TestCase(-2, -4, -2)]
        [TestCase(-2, -1, 2)]
        [TestCase(0, -1, 0)]
        public void ASiftfootDigsTowardANearbySeamWithoutMiningIt(int dx, int dy, int dz)
        {
            var world = Flat(32, 5, 16);
            var seam = Offset(Sift, dx, dy, dz);
            world.SetBlock(seam, BlockRegistry.RustcoreOre);
            var sim = Siftfoot(world, Noon);
            var siftfoot = sim.Actors.Single();
            Assert.That(siftfoot.action, Is.EqualTo(NpcAction.Dig));
            Assert.That(siftfoot.facing, Is.EqualTo(Facing(Sift, seam)));
            // The dig holds for 60 ticks before the next choice.
            Run(sim, NpcSimulation.Period, 56, Watcher);
            Assert.That(siftfoot.action, Is.EqualTo(NpcAction.Dig));
            Assert.That(siftfoot.Feet, Is.EqualTo(Sift), "it digs in place");
            Assert.That(world.GetBlock(seam), Is.EqualTo(BlockRegistry.RustcoreOre), "the seam is never modified");
        }

        [Test]
        public void EveryMineralSeamDrawsADig()
        {
            foreach (var mineral in new[]
            {
                BlockRegistry.RosycopperBloom, BlockRegistry.RustcoreOre, BlockRegistry.NiterstonePocket,
                BlockRegistry.SunmetalFleck, BlockRegistry.BrightsaltCrust
            })
            {
                var world = Flat(32, 5, 16);
                world.SetBlock(Offset(Sift, 1, -2, 0), mineral);
                Assert.That(Siftfoot(world, Noon).Actors.Single().action, Is.EqualTo(NpcAction.Dig), mineral.ToString());
            }
        }

        [TestCase(3, -1, 0)]
        [TestCase(0, -1, 3)]
        [TestCase(0, -5, 0)]
        public void ASiftfootIgnoresASeamOutsideItsReach(int dx, int dy, int dz)
        {
            var world = Flat(32, 5, 16);
            world.SetBlock(Offset(Sift, dx, dy, dz), BlockRegistry.RustcoreOre);
            Assert.That(Siftfoot(world, Noon).Actors.Single().action, Is.Not.EqualTo(NpcAction.Dig));
        }

        [Test]
        public void ASiftfootRestsInsteadOfDiggingAtNight()
        {
            var world = Flat(32, 5, 16);
            world.SetBlock(Offset(Sift, 1, -1, 0), BlockRegistry.RustcoreOre);
            Assert.That(Siftfoot(world, .8f).Actors.Single().action, Is.EqualTo(NpcAction.Rest));
        }
    }
}
