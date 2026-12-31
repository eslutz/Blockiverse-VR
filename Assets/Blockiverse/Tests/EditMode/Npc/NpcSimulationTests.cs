using System;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using Unity.Profiling;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Tests.EditMode
{
    public sealed class NpcSimulationTests
    {
        sealed class TestLight : INpcEnvironment
        {
            public Func<BlockPosition, int> Read = _ => 0;
            public int LightAt(BlockPosition feet) => Read(feet);
        }

        // Reproducible host-only comparison. Never make CI depend on the
        // machine's speed. The device gate measures a real settlement separately.
        [TestCase(15)]
        [TestCase(2)]
        public void FixedRouteWithSixtyFourActors(int light)
        {
            const int side = 64, warmup = 40, samples = 160;
            var flat = new VoxelWorld(new WorldBounds(side, 12, side), 16, 6401);
            for (int x = 0; x < side; x++)
            for (int z = 0; z < side; z++)
                flat.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, false);
            var center = new BlockPosition(32, 1, 32);
            var cast = new NpcActor[NpcCatalog.MaxActors];
            for (int i = 0; i < cast.Length; i++)
            {
                var kind = i < 20 ? (NpcKind)i : i < 56 ? NpcKind.Tuftback : NpcKind.Veilpaw;
                var at = new BlockPosition(11 + 6 * (i % 8), 1, 11 + 6 * (i / 8));
                cast[i] = new NpcActor { kind = kind, id = i + 1, Feet = at, Home = at, hp = NpcCatalog.Get(kind).Health };
            }
            int probes = 0;
            var environment = new TestLight { Read = _ => { probes++; return light; } };
            var host = new NpcSimulation(flat, BlockRegistry.Default, new WorldSites(side, new int[side * side]), center,
                environment, new NpcSave { populated = true, nextSpawn = 100000, actors = cast, nextId = cast.Length + 1 });
            var bag = new Inventory();
            var observers = new NpcPlayer[1];
            long[] elapsed = new long[samples];
            using var allocations = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GC.Alloc", 4096,
                ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
            allocations.Stop();
            int decisions = 0, deferred = 0, blocked = 0;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < warmup + samples; i++)
            {
                if (i == warmup) probes = 0;
                int dx = Math.Abs(i % 32 - 16) - 8;
                observers[0] = new NpcPlayer("walker", Offset(center, dx, 0, 0), bag, moving: true);
                if (i == warmup) allocations.Reset();
                if (i >= warmup) allocations.Start();
                long start = timer.ElapsedTicks;
                bool ran = host.Advance(i * NpcSimulation.Period, light == 15 ? .25f : .75f, observers);
                long duration = timer.ElapsedTicks - start;
                if (i >= warmup) allocations.Stop();
                Assert.That(ran && host.Actors.Count == 64, Is.True);
                if (i < warmup) continue;
                elapsed[i - warmup] = duration;
                decisions += host.LastDecision.Decisions;
                deferred += host.LastDecision.DeferredPaths;
                blocked += host.LastDecision.BlockedPaths;
            }
            Array.Sort(elapsed);
            double scale = 1000d / System.Diagnostics.Stopwatch.Frequency;
            Console.WriteLine($"NPC64 light={light} n={samples} p50={elapsed[79] * scale:F4}ms p95={elapsed[151] * scale:F4}ms " +
                $"lightReads={probes} decisions={decisions} deferred={deferred} blocked={blocked} allocEvents={allocations.Count}");
            Assert.That(decisions, Is.GreaterThanOrEqualTo(samples * 56));
            Assert.That(host.Save().TryValidate(flat.Bounds, out var reason), Is.True, reason);
        }

        // The fixed mix isolates simulation cost. A separate test below lets the
        // real population scheduler choose who actually arrives at this shore.
        NpcSimulation Shoreline(int land, int air, int swimmers, bool spawn)
        {
            const int edge = 80;
            var heights = Enumerable.Repeat(2, edge * edge).ToArray();
            sites = new WorldSites(edge, heights);
            world = new VoxelWorld(new WorldBounds(edge, 16, edge), 16, 6401);
            player = new BlockPosition(40, 3, 40);
            for (int z = 0; z < edge; z++)
            for (int x = 0; x < edge; x++)
            {
                if (z >= 30)
                {
                    world.SetBlock(new BlockPosition(x, 2, z), BlockRegistry.MeadowTurf, false);
                    continue;
                }
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.RiverSilt, false);
                for (int y = 1; y <= 2; y++)
                    world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Freshwater, false);
            }
            // Synthetic lake with the same surface records as generated pools.
            var record = typeof(WorldSites).GetMethod("RecordPool",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (int x in new[] { 12, 29, 46, 63 })
                record.Invoke(sites, new object[] { new BlockPosition(x, 3, 24) });
            var gardens = new[] { 29, 51 }.Select(x => new GardenPlot
            {
                x = x, y = 0, z = 17, kind = GardenKind.BrookRibbon, wild = true, stage = GardenCatalog.Mature
            }).ToArray();

            const int residents = 20;
            var cast = new NpcActor[residents + land + air + swimmers];
            int cursor = 0;
            void Place(NpcKind kind, int x, int y, int z)
            {
                var p = new BlockPosition(x, y, z);
                Assert.That(Distance2(player, p), Is.LessThan(NpcCatalog.ViewRadius * NpcCatalog.ViewRadius));
                cast[cursor] = new NpcActor { kind = kind, id = cursor + 1, Feet = p, Home = p, hp = NpcCatalog.Get(kind).Health };
                cursor++;
            }
            for (int i = 0; i < residents; i++) Place((NpcKind)i, 28 + 6 * (i % 5), 3, 44 + 4 * (i / 5));
            for (int i = 0; i < land; i++)
                Place(i % 2 == 0 ? NpcKind.Tuftback : NpcKind.MossbackHare, 20 + 10 * (i % 5), 3, 33 + 4 * (i / 5));
            for (int i = 0; i < air; i++) Place(NpcKind.Reedwing, 20 + 10 * i, 7, 27);
            for (int i = 0; i < swimmers; i++)
                Place(i % 2 == 0 ? NpcKind.Ribbonfin : NpcKind.GlassMinnow, 23 + 5 * i, 1, 23);

            return new NpcSimulation(world, BlockRegistry.Default, sites, player, light,
                new NpcSave { populated = true, nextSpawn = spawn ? 0 : 100000, phase = .18f,
                    actors = cast, nextId = cast.Length + 1, gardens = gardens });
        }

        [TestCase(8, 4, 6)]
        [TestCase(10, 5, 7)]
        public void FixedRouteWithResidentsAndRoamingWildlife(int land, int air, int swimmers)
        {
            const int warmup = 40, samples = 160;
            int wildlife = land + air + swimmers, reads = 0;
            light.Read = _ => { reads++; return 15; };
            var host = Shoreline(land, air, swimmers, false);
            var observers = new NpcPlayer[1];
            long[] elapsed = new long[samples];
            using var allocations = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GC.Alloc", 4096,
                ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
            allocations.Stop();
            int decisions = 0, deferred = 0, blocked = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < warmup + samples; i++)
            {
                if (i == warmup) reads = 0;
                int dx = Math.Abs(i % 32 - 16) - 8;
                observers[0] = new NpcPlayer("walker", Offset(player, dx, 0, 0), bag, moving: true);
                if (i == warmup) allocations.Reset();
                if (i >= warmup) allocations.Start();
                long start = clock.ElapsedTicks;
                bool ran = host.Advance(i * NpcSimulation.Period, .18f, observers);
                long duration = clock.ElapsedTicks - start;
                if (i >= warmup) allocations.Stop();
                Assert.That(ran && host.Actors.Count == wildlife + 20, Is.True);
                if (i < warmup) continue;
                elapsed[i - warmup] = duration;
                decisions += host.LastDecision.Decisions;
                deferred += host.LastDecision.DeferredPaths;
                blocked += host.LastDecision.BlockedPaths;
            }
            Array.Sort(elapsed);
            double scale = 1000d / System.Diagnostics.Stopwatch.Frequency;
            Console.WriteLine($"NPC shore residents=20 land={land} air={air} water={swimmers} n={samples} " +
                $"p50={elapsed[79] * scale:F4}ms p95={elapsed[151] * scale:F4}ms allocEvents={allocations.Count} " +
                $"lightReads={reads} decisions={decisions} deferred={deferred} blocked={blocked}");
            Assert.That(host.Actors.Count(NpcSimulation.CountsTowardWildlifeCap), Is.EqualTo(wildlife));
            Assert.That(decisions, Is.GreaterThanOrEqualTo(samples * wildlife));
            Assert.That(host.Save().TryValidate(world.Bounds, out var reason), Is.True, reason);
        }

        [Test]
        public void MorningShorelineSpawnsTowardTheLocalTarget()
        {
            light.Read = _ => 15;
            var host = Shoreline(0, 0, 0, true);
            var viewers = new NpcPlayer[1];
            int peak = 0, firstTarget = -1, land = 0, air = 0, water = 0;
            // Turn once every five opportunities. No view exclusions are disabled.
            for (int tick = 0; tick < 2400; tick += NpcSimulation.Period)
            {
                int turn = tick / 200 % 4;
                viewers[0] = new NpcPlayer("watcher", player, bag, forwardX: turn == 1 ? 1 : turn == 3 ? -1 : 0,
                    forwardZ: turn == 0 ? 1 : turn == 2 ? -1 : 0);
                host.Advance(tick, .18f, viewers);
                if (tick % 40 != 0) continue;
                land = air = water = 0;
                foreach (var actor in host.Actors)
                {
                    if (!NpcSimulation.CountsTowardWildlifeCap(actor) ||
                        Distance2(player, actor.Feet) >= NpcCatalog.ViewRadius * NpcCatalog.ViewRadius) continue;
                    if (actor.kind.Motion() is NpcMotion.Walk or NpcMotion.Shorebird) land++;
                    else if (actor.kind.Motion() == NpcMotion.Fly) air++;
                    else water++;
                }
                peak = Math.Max(peak, land + air + water);
                if (peak >= NpcSimulation.WildlifeTarget && firstTarget < 0) firstTarget = tick;
            }
            Console.WriteLine($"NPC natural shoreline target={NpcSimulation.WildlifeTarget} firstTargetTick={firstTarget} " +
                $"peak={peak} final={land + air + water} land={land} air={air} water={water}");
            Assert.That(peak, Is.InRange(NpcSimulation.WildlifeTarget, NpcSimulation.WildlifePeak));
            Assert.That(land, Is.Positive);
            Assert.That(air, Is.Positive);
            Assert.That(water, Is.Positive);
            Assert.That(host.Save().TryValidate(world.Bounds, out var reason), Is.True, reason);
        }

        [Test]
        public void OnlyThreeResidentsChangeHairOnTheWorldDay()
        {
            foreach (NpcKind kind in Enum.GetValues(typeof(NpcKind)))
            {
                var actor = new NpcActor { kind = kind, variant = 5 };
                bool rotates = kind == NpcKind.Clara || kind == NpcKind.Kate || kind == NpcKind.Della;
                for (int day = 0; day < 8; day++)
                {
                    int expected = rotates ? day % 4 : 5;
                    Assert.That(new NpcView(actor, "guest", day, 0).Variant, Is.EqualTo(expected), kind.ToString());
                    Assert.That(new NpcView(actor, "host", day, 15).Variant, Is.EqualTo(expected));
                }
                Assert.That(actor.variant, Is.EqualTo(5));
            }
        }

        const string Owner = "gardener";
        TestLight light;
        VoxelWorld world;
        WorldSites sites;
        Inventory bag;
        BlockPosition player;
        NpcSimulation simulation;

        [SetUp]
        public void Setup()
        {
            light = new TestLight();
            world = new VoxelWorld(new WorldBounds(80, 12, 80), 16, 9);
            for (int x = 0; x < 80; x++)
            for (int z = 0; z < 80; z++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, false);
            sites = new WorldSites(80, new int[6400]);
            player = new BlockPosition(40, 1, 40);
            bag = new Inventory();
        }

        NpcActor Actor(NpcKind kind, int dx = 1, int dz = 0) => new()
        {
            Feet = Offset(player, dx, 0, dz), Home = Offset(player, dx, 0, dz),
            kind = kind, hp = NpcCatalog.Get(kind).Health
        };

        void Start(params NpcActor[] actors)
        {
            for (int i = 0; i < actors.Length; i++) actors[i].id = i + 1;
            simulation = new NpcSimulation(world, BlockRegistry.Default, sites, new BlockPosition(2, 1, 2), light,
                new NpcSave
                {
                    players = new[] { new NpcProfile { key = Owner } },
                    actors = actors, populated = true, nextId = actors.Length + 1, nextSpawn = 100000, phase = .3f
                });
        }

        NpcPlayer Local(int emission = 0) => new(Owner, player, bag, 0, light: player, emission: emission, moving: true, adult: true);
        void Tick(int tick, float time = .8f, int emission = 0) => simulation.Advance(tick, time, new[] { Local(emission) });

        [Test]
        public void FullDaylightCapsPlayerLightAndRefreshesAfterDark()
        {
            int probes = 0;
            light.Read = cell =>
            {
                if (cell == player) probes++;
                return 15;
            };
            Start();
            Tick(0, emission: int.MaxValue);
            Assert.That(Local(int.MaxValue).Emission, Is.EqualTo(30));
            Assert.That(simulation.LightAt(player), Is.EqualTo(15));
            Assert.That(simulation.LightAt(player), Is.EqualTo(15));
            Assert.That(probes, Is.EqualTo(1), "Full light must still be cached for this decision.");

            light.Read = _ => 2;
            Tick(NpcSimulation.Period, emission: LightSources.Everlight.Level);
            Assert.That(simulation.LightAt(player), Is.EqualTo(15));
            Assert.That(simulation.LightAt(Offset(player, 1, 0, 0)), Is.EqualTo(15));
            Assert.That(simulation.LightAt(Offset(player, 6, 0, 0)), Is.EqualTo(14));
            Tick(2 * NpcSimulation.Period);
            Assert.That(simulation.LightAt(player), Is.EqualTo(2));
        }

        [Test]
        public void PrivateSpeechNeedsAdultSoloPresenceAndSeriousActionsNeedSeparateConfirmation()
        {
            Start(Actor(NpcKind.Nell));
            Tick(0);
            var state = simulation.Profile(Owner).Feelings(NpcKind.Nell);
            bool Hear(SpokenIntent intent, bool clear = true, bool confirmed = false) =>
                simulation.ApplySpokenTreatment(Local(), 1, NpcKind.Nell, intent, clear, confirmed);
            Assert.That(simulation.CanSpeak(Local(), 1, NpcKind.Nell), Is.True);
            Assert.That(simulation.CanSpeak(Local(), 1, NpcKind.Ben), Is.False);
            Assert.That(simulation.CanSpeak(new NpcPlayer(Owner, player, bag, 0), 1, NpcKind.Nell), Is.False);
            Assert.That(Hear(SpokenIntent.Kindness), Is.True);
            int first = state.affection;
            Assert.That(first, Is.GreaterThan(0));
            Assert.That(Hear(SpokenIntent.Kindness), Is.False);
            Assert.That(Hear(SpokenIntent.Disrespect, false, true), Is.False);
            Assert.That(Hear(SpokenIntent.Disrespect), Is.False);
            Assert.That(Hear(SpokenIntent.BrokenCommitment, true, true), Is.False);
            Assert.That(state.affection, Is.EqualTo(first));
            Assert.That(Hear(SpokenIntent.Disrespect, true, true), Is.True);
            Assert.That(state.affection, Is.LessThan(first));
            Assert.That(Hear(SpokenIntent.Apology), Is.True);
            Assert.That(simulation.Profile(Owner).Feelings(NpcKind.Ben).affection, Is.Zero);
            player = Offset(player, 14, 0, 0);
            Assert.That(Hear(SpokenIntent.Gratitude), Is.False);
            player = Offset(player, -14, 0, 0);
            var guest = new NpcPlayer("guest", player, new Inventory(), 0, adult: true);
            simulation.Advance(8, .8f, new[] { Local(), guest });
            Assert.That(Hear(SpokenIntent.Gratitude), Is.False);
        }

        [TestCase(false, 16)]
        [TestCase(true, 0)]
        public void VaultbackRechecksChamberBoundaryDuringWarning(bool stepOutside, int expectedDamage)
        {
            var guardian = Actor(NpcKind.Vaultback, 0, 1);
            guardian.Home = Offset(player, -9, 0, 0);
            Start(guardian);
            float total = 0;
            simulation.Damage += (_, amount) => total += amount;
            Tick(0);
            var active = simulation.Actors.Single();
            Assert.That(active.action, Is.EqualTo(NpcAction.Telegraph));
            // Stay inside the attack radius in both cases. Only the home
            // boundary changes when stepping one cell beyond the warning.
            if (stepOutside) player = Offset(player, 1, 0, 0);
            Tick(24);
            Assert.That(active.warningEnd, Is.Zero);
            Assert.That(total, Is.EqualTo(expectedDamage));
            if (stepOutside) Assert.That(active.action, Is.EqualTo(NpcAction.Hesitate));
        }

        [TestCase(NpcKind.Veilpaw, 6)]
        [TestCase(NpcKind.Reedcaller, 6)]
        [TestCase(NpcKind.Dunewheel, 10)]
        [TestCase(NpcKind.Hollowbell, 8)]
        [TestCase(NpcKind.Vaultback, 16)]
        public void TelegraphPrecedesDamageAndHeldLightInterrupts(NpcKind kind, int expected)
        {
            Start(Actor(kind));
            float total = 0;
            simulation.Damage += (_, damage) => total += damage;
            for (int t = 0; t < 80 && total == 0; t += 4)
            {
                Tick(t);
                if (t < NpcCatalog.AttackWarning) Assert.That(total, Is.Zero);
            }
            Assert.That(total, Is.EqualTo(expected));
            Start(Actor(kind));
            total = 0;
            simulation.Damage += (_, damage) => total += damage;
            Tick(0);
            Tick(12);
            var actor = simulation.Actors.Single();
            Assert.That(actor.action, Is.EqualTo(NpcAction.Telegraph));
            Tick(16, emission: 9);
            Assert.That(actor.action, Is.EqualTo(NpcAction.Recoil));
            Assert.That(actor.warningEnd, Is.Zero);
            for (int t = 20; t <= 44; t += 4) Tick(t, emission: 9);
            Assert.That(total, Is.Zero);
            Assert.That(actor.hp, Is.EqualTo(NpcCatalog.Get(kind).Health));
            Assert.That(Distance2(actor.Feet, player), Is.GreaterThan(9));
            Assert.That(actor.fleeing, Is.True);
        }

        [Test]
        public void ARecoveredHunterWaitsInShadeUntilThePlayerLeavesTheLight()
        {
            Start(Actor(NpcKind.Veilpaw));
            Tick(0);
            var actor = simulation.Actors.Single();
            Assert.That(actor.action, Is.EqualTo(NpcAction.Telegraph));
            Tick(4, emission: 9);
            Assert.That(actor.action, Is.EqualTo(NpcAction.Recoil));
            for (int t = 8; t <= 160; t += NpcSimulation.Period)
            {
                Tick(t, emission: 9);
                Assert.That(actor.action, Is.Not.EqualTo(NpcAction.Recoil), "Repeated reaction to one steady light.");
                Assert.That(actor.target, Is.Null);
                Assert.That(actor.warningEnd, Is.Zero);
            }
            Assert.That(actor.fleeing, Is.False);
            Assert.That(actor.action, Is.EqualTo(NpcAction.Watch));
            Assert.That(simulation.LightAt(actor.Feet), Is.LessThanOrEqualTo(NpcCatalog.Dark));
            Tick(164);
            Assert.That(actor.target, Is.EqualTo(Owner));
            Assert.That(actor.action, Is.EqualTo(NpcAction.Stalk));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DaylightEscapeRechecksEachStepAfterMiningOrANewShadow(bool buildWall)
        {
            Start(Actor(NpcKind.Veilpaw));
            light.Read = _ => 15;
            Tick(0);
            Tick(4);
            var actor = simulation.Actors.Single();
            var start = actor.Feet;
            Assert.That(start, Is.EqualTo(Offset(player, 2, 0, 0)));
            var predicted = Offset(start, 1, 0, 0);
            var shade = Offset(start, 0, 0, 1);
            if (buildWall)
            {
                world.SetBlock(predicted, BlockRegistry.CutstoneBlock);
                world.SetBlock(Offset(predicted, 0, 1, 0), BlockRegistry.CutstoneBlock);
            }
            else light.Read = p => p == shade ? 1 : 15;
            Tick(8);
            Assert.That(actor.Feet, Is.Not.EqualTo(predicted));
            Assert.That(Distance2(start, actor.Feet), Is.EqualTo(1));
            if (!buildWall) Assert.That(actor.Feet, Is.EqualTo(shade));
            Assert.That(actor.warningEnd, Is.Zero);
            Assert.That(simulation.Save().IsValid(world.Bounds), Is.True);
        }

        [Test]
        public void DawnDrivesMobsAcrossBrightGroundWithoutDamageOrAttacks()
        {
            Start(Actor(NpcKind.Veilpaw));
            var a = simulation.Actors.Single();
            float damage = 0;
            simulation.Damage += (_, amount) => damage += amount;
            Tick(0);
            Assert.That(a.action, Is.EqualTo(NpcAction.Telegraph));
            light.Read = _ => 12;
            Tick(4, .35f);
            Assert.That(a.action, Is.EqualTo(NpcAction.Recoil));
            int distance = Distance2(a.Feet, player);
            for (int t = 8; t <= 32; t += 4)
            {
                Tick(t, .35f);
                Assert.That(a.action, Is.EqualTo(NpcAction.Retreat));
                Assert.That(Distance2(a.Feet, player), Is.GreaterThan(distance));
                distance = Distance2(a.Feet, player);
            }
            Assert.That(damage, Is.Zero);
            Assert.That(a.hp, Is.EqualTo(NpcCatalog.Get(a.kind).Health));
        }

        [Test]
        public void TuftbackLeavesTheFireAndRestsOnTurfAtNight()
        {
            var animal = Actor(NpcKind.Tuftback, 4);
            var fire = Offset(animal.Feet, 0, 0, 1);
            world.SetBlock(fire, BlockRegistry.Campfire, false);
            Start(animal);
            for (int tick = 0; tick < 180; tick += NpcSimulation.Period) Tick(tick);
            var resting = simulation.Actors.Single();
            Assert.That(resting.action, Is.EqualTo(NpcAction.Rest));
            Assert.That(Math.Max(Math.Abs(fire.X - resting.x), Math.Abs(fire.Z - resting.z)), Is.GreaterThan(1));
            Assert.That(world.GetBlock(Offset(resting.Feet, 0, -1, 0)), Is.EqualTo(BlockRegistry.MeadowTurf));
            for (int tick = 180; tick < 240; tick += NpcSimulation.Period) Tick(tick, .3f);
            Assert.That(resting.action, Is.Not.EqualTo(NpcAction.Rest));
        }

        [Test]
        public void ChimehornSoundsTheAlarmAtNightButRestsAfterTheDangerLeaves()
        {
            Start(Actor(NpcKind.Chimehorn, 4), Actor(NpcKind.Veilpaw, 2), Actor(NpcKind.Tuftback, -1));
            Tick(0);
            Assert.That(simulation.Actors[0].action, Is.EqualTo(NpcAction.Warn));
            Assert.That(simulation.Actors[2].action, Is.EqualTo(NpcAction.Retreat));
            Tick(40, emission: 10);
            Assert.That(simulation.Actors[0].action, Is.EqualTo(NpcAction.Rest));
            Assert.That(simulation.Actors[2].action, Is.EqualTo(NpcAction.Rest));
        }

        [Test]
        public void ReachableDarknessBeatsLightBehindWallAndBlockedActorsCower()
        {
            var nav = new NpcNavigation(world, BlockRegistry.Default);
            for (int y = 1; y <= 3; y++)
                world.SetBlock(Offset(player, 1, y - 1, 0), BlockRegistry.Graystone);
            Assert.That(nav.Clear(player, Offset(player, 2, 0, 0), true), Is.False);
            Assert.That(nav.Next(player, default, out var step, light: p => p.X == 42 || p.X == 37 ? 2 : 10), Is.True);
            Assert.That(step, Is.EqualTo(Offset(player, -1, 0, 0)));
            Start(Actor(NpcKind.Veilpaw, -2));
            var actor = simulation.Actors.Single();
            foreach (var d in new[] { (0, 1), (0, -1), (-1, 0), (1, 0) })
            for (int y = 0; y < 2; y++) world.SetBlock(Offset(actor.Feet, d.Item1, y, d.Item2), BlockRegistry.Graystone);
            light.Read = _ => 12;
            Tick(0);
            Tick(4);
            Assert.That(actor.action, Is.EqualTo(NpcAction.Cower));
            light.Read = _ => 4;
            Tick(8);
            Tick(44);
            Assert.That(actor.fleeing, Is.True);
            Tick(48);
            Assert.That(actor.fleeing, Is.False);
        }

        [Test]
        public void TrappedCreatureNoticesANewExitBeforeTheNextLongSearch()
        {
            Start(Actor(NpcKind.Veilpaw, 3));
            var actor = simulation.Actors.Single();
            var exit = Offset(actor.Feet, 1, 0, 0);
            foreach (var (x, z) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1) })
            for (int h = 0; h < 3; h++)
                world.SetBlock(Offset(actor.Feet, x, h, z), BlockRegistry.Graystone);
            light.Read = p => p == exit ? 2 : 12;
            for (int tick = 0; tick <= 12; tick += NpcSimulation.Period) Tick(tick);
            Assert.That(actor.action, Is.EqualTo(NpcAction.Cower));
            for (int h = 0; h < 3; h++) world.SetBlock(Offset(exit, 0, h, 0), BlockRegistry.Air);
            Tick(16);
            Tick(20);
            Assert.That(actor.Feet, Is.EqualTo(exit));
            Assert.That(actor.action, Is.EqualTo(NpcAction.Retreat));
        }

        [Test]
        public void LightFiveHesitatesAndOnlyOneCreatureCanWindUp()
        {
            Start(Actor(NpcKind.Veilpaw), Actor(NpcKind.Veilpaw, -1));
            light.Read = _ => 5;
            Tick(0);
            Assert.That(simulation.Actors.All(a => a.action == NpcAction.Hesitate), Is.True);
            light.Read = _ => 4;
            Tick(4);
            Assert.That(simulation.Actors.Count(a => a.action == NpcAction.Telegraph), Is.EqualTo(1));
            simulation.Protect(Owner);
            Assert.That(simulation.Actors.Any(a => a.warningEnd > 0), Is.False);
        }

        [Test]
        public void NoSurfaceSpawnAtNoonAndNightCrowdsAreBounded()
        {
            simulation = new NpcSimulation(world, BlockRegistry.Default, sites, new BlockPosition(2, 1, 2), light);
            for (int tick = 0; tick < 400; tick += 40) Tick(tick, .25f);
            Assert.That(simulation.Actors.Any(a => a.kind.Hostile()), Is.False);
            for (int tick = 400; tick < 1200; tick += 40) Tick(tick);
            var attackers = simulation.Actors.Where(a => a.kind.Hostile()).ToList();
            Assert.That(attackers.Count, Is.InRange(1, 3));
            Assert.That(attackers.All(a => Distance2(a.Home, player) >= 144 && Distance2(a.Home, player) <= 1024), Is.True);
        }

        [TestCase(false, true)]
        [TestCase(true, true)]
        [TestCase(true, false)]
        public void DawnBirthUsesCurrentPlayerFootprintAndJuvenileScale(bool inCorner, bool playerMovedHome)
        {
            var parent = Actor(NpcKind.Tuftback, 4);
            parent.Home = player;
            parent.owner = Owner;
            parent.feeds = 2;
            parent.dueDay = 1;
            // Two walls meet at the home cell. A calf fits with two clear
            // exits, while an adult cannot turn its whole body in the corner.
            for (int y = 0; inCorner && y < 2; y++)
            {
                world.SetBlock(Offset(player, 1, y, 0), BlockRegistry.Graystone, false);
                world.SetBlock(Offset(player, 0, y, 1), BlockRegistry.Graystone, false);
            }
            Start(parent);
            simulation.Advance(0, .8f, new[] { new NpcPlayer(Owner, Offset(player, -4, 0, 0), bag) });
            if (!playerMovedHome) player = Offset(player, -4, 0, 0);
            Tick(4, .2f);
            var child = simulation.Actors.Single(a => a.young);
            Assert.That(child.Feet, Is.Not.EqualTo(player));
            if (!playerMovedHome) Assert.That(child.Feet, Is.EqualTo(parent.Home));
            Assert.That(child.owner, Is.EqualTo(Owner));
        }

        [Test]
        public void TwoDistinctFeedingDaysOwnershipAndDawnBirthSurviveReload()
        {
            Start(Actor(NpcKind.Tuftback), Actor(NpcKind.Tuftback, -1));
            bag.Add(new ItemStack(ItemId.GrainBundle, 6));
            Tick(0, .3f);
            foreach (int id in new[] { 1, 2 })
            {
                Assert.That(simulation.Request(Local(), id, NpcRequest.Feed).Accepted, Is.True);
                Assert.That(simulation.Request(Local(), id, NpcRequest.Feed).Accepted, Is.False);
                Assert.That(simulation.Request(Local(), id, NpcRequest.Follow).Accepted, Is.False);
            }
            Assert.That(bag.CountOf(ItemId.GrainBundle), Is.EqualTo(4));
            Tick(4);
            Tick(8, .1f);
            foreach (int id in new[] { 1, 2 })
                Assert.That(simulation.Request(Local(), id, NpcRequest.Feed).Accepted, Is.True);
            simulation.Profile("visitor");
            Assert.That(simulation.Request(new NpcPlayer("visitor", player, bag), 1, NpcRequest.Collect).Accepted, Is.False);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Collect).Accepted, Is.True);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Collect).Accepted, Is.False);
            Assert.That(bag.CountOf(ItemId.ReedFiber), Is.EqualTo(3));
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Pair).Accepted, Is.True);
            Assert.That(simulation.Request(Local(), 2, NpcRequest.Pair).Accepted, Is.False);
            Tick(12);
            simulation = new NpcSimulation(world, BlockRegistry.Default, sites, default, light, simulation.Save());
            Tick(16, .2f);
            Assert.That(simulation.Actors.Count(a => a.young && a.owner == Owner), Is.EqualTo(1));
            Assert.That(simulation.Profile(Owner).Achieved(NpcQuest.Home), Is.True);
        }

        [Test]
        public void TradeIsAtomicAndQuestRewardsAreOneTime()
        {
            Start(Actor(NpcKind.Della));
            Tick(0);
            for (int i = 0; i < bag.SlotCount; i++) bag.SetSlot(i, new ItemStack(ItemId.ReedFiber, 8));
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Trade).Accepted, Is.False);
            Assert.That(bag.CountOf(ItemId.ReedFiber), Is.EqualTo(8 * bag.SlotCount));
            bag.Clear();
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Quest).Accepted, Is.True);
            simulation.Profile(Owner).Mark(NpcQuest.Home);
            simulation.Request(Local(), 1, NpcRequest.Quest);
            simulation.Request(Local(), 1, NpcRequest.Quest);
            Assert.That(bag.CountOf(ItemId.GrainBundle), Is.EqualTo(5));
        }

        [TestCase(NpcKind.Nell)]
        [TestCase(NpcKind.Bram)]
        [TestCase(NpcKind.Iri)]
        [TestCase(NpcKind.Della)]
        [TestCase(NpcKind.Clara)]
        [TestCase(NpcKind.Kate)]
        public void ConversationsVaryWithoutIncreasingTrustForRepeatClicks(NpcKind kind)
        {
            Start(Actor(kind));
            var lines = Enumerable.Range(0, 3).Select(i => simulation.Request(Local(), 1, NpcRequest.Talk).Text).ToList();
            Assert.That(lines.Distinct().Count(), Is.EqualTo(3));
            var profile = simulation.Profile(Owner);
            Assert.That(profile.Feelings(kind).trust, Is.Zero);
            profile.accepted = profile.objectives = profile.completed = 1 << (int)kind;
            // Four turns: the fourth closes the cycle, and the next opens with the quest news.
            var after = Enumerable.Range(0, 2).Select(i => simulation.Request(Local(), 1, NpcRequest.Talk).Text).ToList();
            Assert.That(after.Except(lines), Is.Not.Empty);
        }

        [Test]
        public void KateRemembersTheBoundaryWithoutChangingRewards()
        {
            Start(Actor(NpcKind.Kate));
            Tick(0);
            Assert.That(simulation.Request(new NpcPlayer(Owner, player, bag), 1, NpcRequest.Flirt).Accepted, Is.False);
            var state = simulation.Profile(Owner).Feelings(NpcKind.Kate);
            state.trust = state.affection = state.respect = 60;
            state.stage = Courtship.Attraction;
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Flirt).Accepted, Is.True);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Friendly).Accepted, Is.True);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Flirt).Accepted, Is.False);
            Assert.That(state.trust, Is.EqualTo(60));
            var saved = simulation.Save();
            Assert.That(saved.players.Single().Feelings(NpcKind.Kate).friendsOnly, Is.True);
            saved.players[0].relationships[0].trust = 101;
            Assert.That(saved.IsValid(world.Bounds), Is.False);
            Assert.That(simulation.Profile(Owner).relationships[0].trust, Is.Zero);
        }

        [Test]
        public void CatalogCountsAndWireMasksCoverTheFullGuide()
        {
            var kinds = Enum.GetValues(typeof(NpcKind)).Cast<NpcKind>().ToArray();
            Assert.That(kinds.Select(k => NpcCatalog.Get(k).Id).Distinct().Count(), Is.EqualTo(53));
            Assert.That(kinds.Count(k => k.Named()), Is.EqualTo(10));
            Assert.That(kinds.Count(k => k.Worker()), Is.EqualTo(10));
            Assert.That(kinds.Count(k => k.Hostile()), Is.EqualTo(12));
            Assert.That(kinds.Count(k => NpcCatalog.Get(k).Family == NpcFamily.Land), Is.EqualTo(9));
            Assert.That(kinds.Count(k => NpcCatalog.Get(k).Family == NpcFamily.Water), Is.EqualTo(7));
            Assert.That(kinds.Count(k => NpcCatalog.Get(k).Family == NpcFamily.Air), Is.EqualTo(5));
            Assert.That(NpcCatalog.ValidDiscovery(1UL << 52), Is.True);
            Assert.That(NpcCatalog.ValidDiscovery(1UL << 53), Is.False);
        }

        [Test]
        public void DeedsAreDailyAndPersonalAndTheHostPricesWholeBundles()
        {
            Start(Actor(NpcKind.Nell));
            var profile = simulation.Profile(Owner);
            var s = profile.Feelings(NpcKind.Nell);
            NpcResult Ask(NpcRequest request) => simulation.Request(Local(), 1, request);
            bag.Add(new ItemStack(ItemId.ResinKnot, 10));
            Assert.That(Ask(NpcRequest.Gift).Accepted, Is.True);
            var after = s.affection;
            Assert.That(Ask(NpcRequest.Gift).Accepted, Is.False);
            Assert.That(bag.CountOf(ItemId.ResinKnot), Is.EqualTo(9));
            Assert.That(s.affection, Is.EqualTo(after));
            Assert.That(profile.Feelings(NpcKind.Ben).affection, Is.Zero);
            Assert.That(simulation.Profile("visitor").Feelings(NpcKind.Nell).affection, Is.Zero);
            foreach (var expected in new[] { (0, 3), (-20, 2), (60, 4) })
            {
                s.trust = s.respect = 60;
                s.affection = expected.Item1;
                int old = bag.CountOf(ItemId.Glowwick);
                Assert.That(Ask(NpcRequest.Trade).Accepted, Is.True);
                Assert.That(bag.CountOf(ItemId.Glowwick) - old, Is.EqualTo(expected.Item2));
            }
            s.affection = -60;
            Assert.That(Ask(NpcRequest.Trade).Accepted, Is.False);
            Assert.That(Ask(NpcRequest.Quest).Accepted, Is.True);
            Assert.That(Ask(NpcRequest.Apologize).Accepted, Is.True);
            var saved = simulation.Save();
            Assert.That(saved.IsValid(world.Bounds), Is.True);
            simulation = new NpcSimulation(world, BlockRegistry.Default, sites, default, light, saved);
            Assert.That(Ask(NpcRequest.Gift).Accepted, Is.False);
            Assert.That(Ask(NpcRequest.Trade).Accepted, Is.False);
        }

        [Test]
        public void GroupRequiresEveryVoteAndLeavingDoesNotDamageFriendship()
        {
            Start(Actor(NpcKind.Clara), Actor(NpcKind.Della, -1));
            Tick(0);
            var p = simulation.Profile(Owner);
            foreach (var kind in new[] { NpcKind.Della, NpcKind.Clara })
            {
                var s = p.Feelings(kind);
                s.trust = s.affection = s.respect = s.interest = 70;
                s.stage = Courtship.Dating;
            }
            var guest = new NpcPlayer(Owner, player, bag);
            Assert.That(simulation.Request(guest, 1, NpcRequest.ProposeGroup).Accepted, Is.False);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Exclusive).Accepted, Is.False);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.ProposeGroup).Accepted, Is.True);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Consent).Accepted, Is.True);
            Assert.That(p.group, Is.Zero);
            Assert.That(simulation.Request(Local(), 2, NpcRequest.Consent).Accepted, Is.True);
            Assert.That(p.Feelings(NpcKind.Clara).agreement, Is.EqualTo(Agreement.Group));
            Assert.That(p.Feelings(NpcKind.Della).agreement, Is.EqualTo(Agreement.Group));
            Assert.That(simulation.Save().IsValid(world.Bounds), Is.True);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Leave).Accepted, Is.True);
            Assert.That(p.group, Is.Zero);
            Assert.That(p.Feelings(NpcKind.Della).trust, Is.EqualTo(70));
            Assert.That(p.Feelings(NpcKind.Della).agreement, Is.EqualTo(Agreement.None));
        }

        [Test]
        public void TheWornGuardFollowsItsOwnStackInEitherDirectionAndLeavesWithIt()
        {
            Start(Actor(NpcKind.Nell));
            var guard = ItemRegistry.Default.CreateItemStack(ItemId.DeepsteelGuard);
            bag.SetSlot(1, guard);
            bag.SetSlot(43, guard.WithDurability(17));
            Tick(0);
            Assert.That(simulation.Request(Local(), 43, NpcRequest.EquipGuard).Accepted, Is.True);
            var profile = simulation.Profile(Owner);
            int changes = 0;
            simulation.ProfileChanged += key => { if (key == Owner) changes++; };
            simulation.MoveWornGuard(Owner, 2, 7);
            Assert.That(changes, Is.Zero);
            bag.SwapSlots(43, 1);
            simulation.MoveWornGuard(Owner, 43, 1);
            Assert.That(profile.bodySlot, Is.EqualTo(1));
            bag.SwapSlots(43, 1);
            simulation.MoveWornGuard(Owner, 43, 1);
            Assert.That(profile.bodySlot, Is.EqualTo(43));
            bag.SetSlot(43, ItemStack.Empty);
            simulation.MoveWornGuard(Owner, 43);
            Assert.That(profile.bodySlot, Is.EqualTo(-1));
            Assert.That(changes, Is.EqualTo(3));
        }

        [Test]
        public void GearWearGuardAndStrikeCooldownAreAuthoritative()
        {
            Start(Actor(NpcKind.Vaultback));
            bag.SetSlot(0, ItemRegistry.Default.CreateItemStack(ItemId.BronzeStriker));
            bag.SetSlot(1, ItemRegistry.Default.CreateItemStack(ItemId.DeepsteelGuard));
            Tick(0);
            simulation.Request(Local(), 1, NpcRequest.EquipGuard);
            float damage = 0;
            simulation.Damage += (_, d) => damage = d;
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Strike).Accepted, Is.True);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Strike).Accepted, Is.False);
            Assert.That(simulation.Actors.Single().hp, Is.EqualTo(40));
            Tick(24);
            Assert.That(damage, Is.EqualTo(11.2f).Within(.001f));
            Assert.That(bag.GetSlot(1).Durability, Is.EqualTo(479));
            Assert.That(bag.GetSlot(0).Durability, Is.EqualTo(159));
        }
    }
}
