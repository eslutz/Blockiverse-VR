using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    public sealed partial class HabitatTests
    {
        sealed class Sun : INpcEnvironment
        {
            public int light;
            public Action<BlockPosition> Probe;
            public int LightAt(BlockPosition p)
            {
                Probe?.Invoke(p);
                return light;
            }
        }

        static IEnumerable<NpcKind> Enemies => Enum.GetValues(typeof(NpcKind)).Cast<NpcKind>().Where(k => k.Hostile());
        static IEnumerable<NpcKind> Wildlife => Enum.GetValues(typeof(NpcKind)).Cast<NpcKind>().Where(k => k.Animal());

        VoxelWorld world;
        WorldSites sites;
        NpcNavigation nav;
        Sun sun;
        readonly BlockPosition origin = new(20, 2, 20);
        NpcActor creature;
        NpcSimulation sim;
        NpcPlayer player;
        float total;

        [SetUp]
        public void Ready()
        {
            world = new VoxelWorld(new WorldBounds(48, 16, 48), 16, 6401);
            sites = new WorldSites(48, new int[48 * 48]);
            nav = new NpcNavigation(world, B.Default);
            sun = new Sun();
            for (int x = 0; x < 48; x++)
            for (int z = 0; z < 48; z++)
                world.SetBlock(new BlockPosition(x, 1, z), B.MeadowTurf, false);
        }

        [Test]
        public void SpawnChecksSampleLightOnlyNearTheObserver()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, 6401);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            world = preset.GenerateNewWorld();
            sites = preset.Sites;
            // Stand at a sampled pool. Daylight rejects hostile spawns, so the host
            // will also consider other pools, including ones well beyond spawn range.
            var pool = sites.Pools[(int)(DeterministicHash.Hash(world.Seed, 0, 2, 0, 805) % sites.Pools.Count)];
            Assert.That(sites.Pools.Any(p => Distance2(p, pool) > 40 * 40), Is.True);
            player = new NpcPlayer("walker", pool, new Inventory());
            sim = new NpcSimulation(world, B.Default, sites, settings.SpawnPosition, sun, new NpcSave
            {
                populated = true, phase = .25f, players = new[] { new NpcProfile { key = player.Key } }
            });
            int probes = 0;
            sun.light = 15;
            sun.Probe = p =>
            {
                probes++;
                Assert.That(Distance2(pool, p), Is.LessThanOrEqualTo(32 * 32));
            };
            sim.Advance(0, .25f, new[] { player });
            Assert.That(probes, Is.Positive);
        }

        void Load(NpcKind kind, int distance = 1)
        {
            bool swimming = kind.Motion() is NpcMotion.Ray or NpcMotion.Brine or NpcMotion.BrineBank or
                NpcMotion.FreshBank or NpcMotion.Fresh;
            bool salt = kind.Motion() is NpcMotion.Ray or NpcMotion.Brine or NpcMotion.BrineBank;
            if (swimming)
                for (int x = -3; x <= 5; x++)
                for (int y = 0; y <= 1; y++)
                for (int z = -3; z <= 3; z++)
                    world.SetBlock(Offset(origin, x, y, z), salt ? B.Brine : B.Freshwater, false);
            var a = new NpcActor { id = 1, kind = kind, hp = NpcCatalog.Get(kind).Health, Feet = origin, Home = origin };
            player = new NpcPlayer("test", Offset(origin, distance, 0, 0), new Inventory(), moving: true);
            total = 0;
            sim = new NpcSimulation(world, B.Default, sites, new BlockPosition(2, 2, 2), sun, new NpcSave
            {
                populated = true, nextId = 2, nextSpawn = 100000, actors = new[] { a },
                players = new[] { new NpcProfile { key = player.Key } }
            });
            creature = sim.Actors.Single();
            sim.Damage += (_, damage) => total += damage;
        }

        void Tick(int t, float time = .72f) => sim.Advance(t, time, new[] { player });

        [TestCase(NpcKind.Tuftback)]
        [TestCase(NpcKind.Windcrest)]
        [TestCase(NpcKind.Ribbonfin)]
        public void ARealImpactStartlesNearbyWildlifeOnceAndThenTheySettle(NpcKind kind)
        {
            Load(kind, 8);
            var hit = Offset(origin, 2, 0, 0);
            sim.Heard(player.Key, hit);
            Tick(0, .1f);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Retreat));
            Assert.That(nav.Passable(creature.Feet, kind.Motion()), Is.True);
            Assert.That(Distance2(creature.Feet, hit), Is.GreaterThan(Distance2(origin, hit)));
            sim.Heard(player.Key, hit);
            Tick(24, .1f);
            Assert.That(creature.action, Is.Not.EqualTo(NpcAction.Retreat));
        }

        [TestCase(1)]
        [TestCase(4)]
        public void WarnedGlideTouchesTheTargetWithoutEnteringThePlayerBody(int distance)
        {
            Load(NpcKind.RiftSkimmer, distance);
            sun.light = 3;
            Tick(0);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Telegraph));
            var warnedUntil = creature.warningEnd;
            for (int tick = NpcSimulation.Period; tick <= warnedUntil; tick += NpcSimulation.Period)
            {
                Tick(tick);
                Assert.That(player.Capsule.Intersects(creature.Feet), Is.False);
            }
            Assert.That(total, Is.EqualTo(NpcCatalog.Get(creature.kind).Damage));
        }

        // The host reserves every cell that a player's body crosses. Leaning over
        // an edge cannot turn that reservation into a shield.
        [TestCase(NpcKind.Dunewheel, 2)]
        [TestCase(NpcKind.Dunewheel, 4)]
        [TestCase(NpcKind.Shadehorn, 2)]
        [TestCase(NpcKind.SlateRattler, 2)]
        [TestCase(NpcKind.Siltmaw, 2)]
        [TestCase(NpcKind.RimeProwler, 2)]
        [TestCase(NpcKind.Veilpaw, 2)]
        [TestCase(NpcKind.RiftSkimmer, 4)]
        public void AWarnedStrikeReachesAPlayerWhoLeansTowardsIt(NpcKind kind, int distance)
        {
            Load(kind, distance);
            sun.light = 3;
            Lean(player.Feet, .1f, .5f);
            Tick(0);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Telegraph));
            var warnedUntil = creature.warningEnd;
            for (int tick = NpcSimulation.Period; tick <= warnedUntil; tick += NpcSimulation.Period)
            {
                Tick(tick);
                Assert.That(player.Capsule.Intersects(creature.Feet), Is.False);
            }
            Assert.That(total, Is.EqualTo(NpcCatalog.Get(kind).Damage));
        }

        [TestCase(NpcKind.Dunewheel)]
        [TestCase(NpcKind.Shadehorn)]
        [TestCase(NpcKind.Veilpaw)]
        public void SteppingOutOfTheWarnedCellAvoidsTheStrikeEvenIfAShoulderRemains(NpcKind kind)
        {
            Load(kind, 2);
            sun.light = 3;
            Tick(0);
            var warnedUntil = creature.warningEnd;
            Assert.That(warnedUntil, Is.Positive);
            Lean(Offset(player.Feet, 0, 0, 1), .5f, .1f);
            for (int tick = NpcSimulation.Period; tick <= warnedUntil; tick += NpcSimulation.Period) Tick(tick);
            Assert.That(total, Is.Zero);
        }

        void Lean(BlockPosition feet, float x, float z) => player = new NpcPlayer(player.Key, feet, player.Bag, moving: true,
            capsule: new PlayerCapsule(feet.X + x, feet.Y, feet.Z + z, PlayerCapsule.StandingHeight));

        [TestCase(NpcKind.Rootlurker, 5)]
        [TestCase(NpcKind.Vaultback, 9)]
        public void BackingOutOfGuardTerritoryCancelsTheWarningAndGivesTimeToLeave(NpcKind kind, int range)
        {
            Load(kind);
            creature.Home = Offset(origin, 1 - range, 0, 0);
            Tick(0);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Telegraph));
            player = new NpcPlayer(player.Key, Offset(origin, 2, 0, 0), player.Bag);
            Tick(4);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Hesitate));
            Assert.That(creature.warningEnd, Is.Zero);
            Assert.That(creature.facing, Is.EqualTo(Facing(origin, creature.Home)));
            player = new NpcPlayer(player.Key, Offset(origin, 1, 0, 0), player.Bag);
            Tick(8);
            Assert.That(creature.target, Is.Null);
            Assert.That(creature.warningEnd, Is.Zero);
            Assert.That(total, Is.Zero);
            Tick(24);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Telegraph));
            Assert.That(creature.warningEnd, Is.GreaterThan(24));
        }

        [TestCaseSource(nameof(Enemies))]
        public void EveryHostileWarnsBeforeDamageAndCancelsWithLight(NpcKind kind)
        {
            Load(kind);
            sun.light = 4;
            for (int tick = 0; tick <= 80 && total == 0; tick += 4)
            {
                Tick(tick);
                if (tick < NpcCatalog.AttackWarning) Assert.That(total, Is.Zero);
            }
            Assert.That(total, Is.EqualTo(NpcCatalog.Get(kind).Damage));
            foreach (int brightness in new[] { 5, 6, 15 })
            {
                Load(kind);
                sun.light = 0;
                for (int tick = 0; tick <= 12; tick += 4) Tick(tick);
                Assert.That(creature.action, Is.EqualTo(NpcAction.Telegraph));
                sun.light = brightness;
                Tick(16);
                Assert.That(creature.warningEnd, Is.Zero);
                Assert.That(creature.action, Is.EqualTo(brightness == 5 ? NpcAction.Hesitate : NpcAction.Recoil));
                for (int tick = 20; tick <= 44; tick += 4)
                {
                    Tick(tick);
                    Assert.That(nav.Passable(creature.Feet, kind.Motion()), Is.True);
                }
                Assert.That(creature.hp, Is.EqualTo(NpcCatalog.Get(kind).Health));
                Assert.That(total, Is.Zero);
            }
        }

        [TestCaseSource(nameof(Enemies))]
        public void RetreatPausesAtFiveAndStillNeedsContinuousDarkness(NpcKind kind)
        {
            Load(kind);
            sun.light = 9;
            Tick(0);
            Tick(4);
            var at = creature.Feet;
            for (int t = 8; t <= 88; t += NpcSimulation.Period)
            {
                sun.light = t is >= 24 and <= 44 ? 3 : 5;
                Tick(t);
                if (sun.light < 5) { at = creature.Feet; continue; }
                Assert.That(creature.action, Is.EqualTo(NpcAction.Hesitate));
                Assert.That(creature.Feet, Is.EqualTo(at));
                Assert.That(creature.warningEnd, Is.Zero);
                Assert.That(creature.fleeing, Is.True);
            }
            sun.light = 4;
            for (int t = 92; t < 92 + NpcCatalog.DarkRecovery; t += NpcSimulation.Period)
            {
                Tick(t);
                Assert.That(creature.fleeing, Is.True);
            }
            Tick(92 + NpcCatalog.DarkRecovery);
            Assert.That(creature.fleeing, Is.False);
            Assert.That(creature.hp, Is.EqualTo(NpcCatalog.Get(kind).Health));
            Assert.That(total, Is.Zero);
        }

        [Test]
        public void DaylightShorelineReversalsStopAndDarknessRestoresPursuit() => ShorelineReversals(null);

        void ShorelineReversals(Action<int> sample)
        {
            Load(NpcKind.Veilpaw, 5);
            var adjacent = Offset(origin, 0, 0, 1);
            for (int x = -2; x <= 2; ++x)
            for (int z = -2; z <= 3; ++z)
            {
                var at = Offset(origin, x, 0, z);
                if (at != origin && at != adjacent) world.SetBlock(at, B.Freshwater);
            }
            int turns = 0, searches = 0, samples = 0;
            sim.EncounterTrace += (id, position, light, goal, eligible, action, nodes, reversals) =>
            {
                samples++;
                searches += nodes;
            };
            // Repeatedly move the only shade to the adjacent block, then
            // approach in rain. Merely choosing the dimmer neighbour loops.
            int moved = 0;
            for (int t = 0; t < 60; t += NpcSimulation.Period)
            {
                var before = creature.Feet;
                sim.Wet = t >= 8;
                if (t == 16) player = new NpcPlayer("test", Offset(origin, 3, 0, 0), new Inventory(), moving: true);
                sun.Probe = p => sun.light = p == before ? 12 : 3;
                Tick(t, .28f);
                sample?.Invoke(t);
                turns += sim.LastDecision.HostileReversals;
                if (before != creature.Feet) moved++;
            }
            Assert.That(turns, Is.Positive);
            Assert.That(moved, Is.EqualTo(2));
            Assert.That(samples, Is.Positive);
            Assert.That(searches, Is.Positive);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Cower));
            Assert.That(total, Is.Zero);
            sun.Probe = null;
            sun.light = 0;
            world.SetBlock(Offset(origin, 1, 0, 0), B.Air);
            world.SetBlock(Offset(origin, 2, 0, 0), B.Air);
            for (int t = 60; t < 180 + NpcCatalog.DarkRecovery; t += NpcSimulation.Period)
            {
                Tick(t);
                sample?.Invoke(t);
            }
            Assert.That(creature.fleeing, Is.False);
            Assert.That(total, Is.Positive);
        }

        [TestCase(NpcKind.Tuftback)]
        [TestCase(NpcKind.Sailbill)]
        [TestCase(NpcKind.MossbackHare)]
        [TestCase(NpcKind.Windcrest)]
        public void DiurnalSpeciesSettleAwayFromRaisedLamps(NpcKind kind)
        {
            world.SetBlock(Offset(origin, 1, 2, 0), B.LumenLamp);
            Load(kind, 8);
            sun.Probe = p => sun.light = Distance2(p, origin) <= 1 ? 12 : 1;
            for (int t = 0; t < 360; t += NpcSimulation.Period) Tick(t);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Rest));
            Assert.That(Distance2(creature.Feet, origin), Is.GreaterThan(1));
            Assert.That(nav.Passable(creature.Feet, kind.Motion()));
        }

        [Test]
        public void PerchedBirdIgnoresPassingFeetButNotANewImpact()
        {
            Load(NpcKind.Windcrest, 8);
            Tick(0);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Rest));
            player = new NpcPlayer("test", Offset(origin, 3, 0, 0), new Inventory(), moving: true);
            Tick(24);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Rest));
            player = new NpcPlayer("test", Offset(origin, 8, 0, 0), new Inventory());
            sim.Heard(player.Key, Offset(origin, 2, 0, 0));
            Tick(48);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Retreat));
            Assert.That(creature.Feet, Is.Not.EqualTo(origin));
            for (int t = 52; t <= 200; t += NpcSimulation.Period) Tick(t);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Rest));
        }

        [TestCaseSource(nameof(Wildlife))]
        public void WildlifeKeepToTheirHabitatAcrossWeatherChanges(NpcKind kind)
        {
            Load(kind, 7);
            sun.light = 10;
            for (int t = 0; t < 400; t += 4)
            {
                sim.Wet = t >= 140;
                sim.Storm = t >= 240;
                Tick(t, .12f);
                Assert.That(sim.Actors.Count, Is.EqualTo(1));
                Assert.That(nav.Passable(creature.Feet, kind.Motion()), Is.True);
                Assert.That(creature.Feet, Is.Not.EqualTo(player.Feet));
            }
            Assert.That(total, Is.Zero);
            Assert.That(sim.Save().IsValid(world.Bounds), Is.True);
        }

        [Test]
        public void AChimehornRingsOncePerSightingAndCannotSeeThroughAWall()
        {
            Load(NpcKind.Chimehorn, 6);
            var save = sim.Save();
            var enemy = Offset(origin, -4, 0, 0);
            save.actors = new[]
            {
                save.actors[0], new NpcActor
                {
                    id = save.nextId++, kind = NpcKind.Veilpaw, Feet = enemy, Home = enemy,
                    hp = NpcCatalog.Get(NpcKind.Veilpaw).Health, restUntil = 200
                }
            };
            sim = new NpcSimulation(world, B.Default, sites, new BlockPosition(2, 2, 2), sun, save);
            var horn = sim.Actors.Single(a => a.kind == NpcKind.Chimehorn);
            var wall = Offset(origin, -2, 0, 0);
            world.SetBlock(wall, B.Graystone);
            Tick(0);
            Assert.That(horn.action, Is.EqualTo(NpcAction.Rest));
            world.SetBlock(wall, B.Air);
            Tick(4);
            Assert.That(horn.action, Is.EqualTo(NpcAction.Warn));
            Tick(28);
            Assert.That(horn.action, Is.EqualTo(NpcAction.Watch));
            world.SetBlock(wall, B.Graystone);
            Tick(40);
            Assert.That(horn.action, Is.EqualTo(NpcAction.Rest));
        }

        [Test]
        public void SailbillEscapesOntoTheSurfaceAndGoesBackToTheNestAtNight()
        {
            Load(NpcKind.Sailbill, 6);
            var save = sim.Save();
            var enemy = Offset(origin, -4, 0, 0);
            save.actors = new[]
            {
                save.actors[0], new NpcActor
                {
                    id = save.nextId++, kind = NpcKind.Veilpaw, Feet = enemy, Home = enemy,
                    hp = NpcCatalog.Get(NpcKind.Veilpaw).Health, restUntil = 200
                }
            };
            sim = new NpcSimulation(world, B.Default, sites, new BlockPosition(2, 2, 2), sun, save);
            var bird = sim.Actors.Single(a => a.kind == NpcKind.Sailbill);
            var water = Offset(origin, 1, 0, 0);
            world.SetBlock(water, B.Freshwater);
            Tick(0, .1f);
            Assert.That(bird.Feet, Is.EqualTo(water));
            Assert.That(bird.action, Is.EqualTo(NpcAction.Retreat));
            world.SetBlock(Offset(origin, -2, 0, 0), B.Graystone);
            Tick(12);
            Assert.That(bird.Feet, Is.EqualTo(origin));
            Tick(32);
            Assert.That(bird.action, Is.EqualTo(NpcAction.Rest));
            world.SetBlock(Offset(water, 0, 1, 0), B.Graystone);
            Assert.That(nav.Neighbor(origin, 1, bird.kind.Motion(), out _), Is.False);
            world.SetBlock(Offset(water, 0, 1, 0), B.Air);
            world.SetBlock(water, B.Brine);
            Assert.That(nav.Neighbor(origin, 1, bird.kind.Motion(), out _), Is.False);
        }

        [TestCase(NpcKind.Veilpaw)]
        [TestCase(NpcKind.Dunewheel)]
        [TestCase(NpcKind.Shadehorn)]
        [TestCase(NpcKind.SlateRattler)]
        [TestCase(NpcKind.RimeProwler)]
        public void LosingSightCancelsTheWindupEvenIfThePathReopens(NpcKind kind)
        {
            Load(kind, 2);
            Tick(0);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Telegraph));
            var wall = Offset(origin, 1, 0, 0);
            world.SetBlock(wall, B.Graystone);
            Tick(4);
            Assert.That(creature.warningEnd, Is.Zero);
            Assert.That(creature.target, Is.Null);
            world.SetBlock(wall, B.Air);
            Tick(20);
            Assert.That(creature.action, Is.EqualTo(NpcAction.Telegraph));
            Assert.That(creature.warningEnd, Is.GreaterThan(20));
            Assert.That(total, Is.Zero);
        }

        [Test]
        public void VeilpawPouncesAtTheWarnedCellAndCannotRedirectToASidestep()
        {
            Load(NpcKind.Veilpaw, 2);
            Tick(0);
            player = new NpcPlayer(player.Key, Offset(origin, 1, 0, 1), player.Bag);
            Tick(16);
            Assert.That(creature.Feet, Is.EqualTo(Offset(origin, 1, 0, 0)));
            Assert.That(total, Is.Zero);
        }

        [Test]
        public void HollowbellInvestigatesTheSoundInsteadOfFollowingAHiddenPlayer()
        {
            Load(NpcKind.Hollowbell, 8);
            world.SetBlock(Offset(origin, 5, 1, 0), B.Graystone);
            Tick(0);
            var noise = Offset(origin, 0, 0, 4);
            sim.Heard(player.Key, noise);
            Tick(4);
            Assert.That(creature.target, Is.Null);
            Assert.That(creature.lastSeen, Is.EqualTo(noise));
            Assert.That(creature.Feet, Is.EqualTo(Offset(origin, 0, 0, 1)));
            Tick(48);
            Assert.That(creature.Feet, Is.EqualTo(origin));
            Assert.That(total, Is.Zero);
        }

        [Test]
        public void SnailRetractsInsteadOfSprintingAwayFromAnEnemy()
        {
            Load(NpcKind.GloamSnail, 6);
            var save = sim.Save();
            var enemy = Offset(origin, -4, 0, 0);
            save.actors = new[]
            {
                save.actors[0], new NpcActor
                {
                    id = save.nextId++, kind = NpcKind.Veilpaw, Feet = enemy, Home = enemy,
                    hp = NpcCatalog.Get(NpcKind.Veilpaw).Health
                }
            };
            sim = new NpcSimulation(world, B.Default, sites, new BlockPosition(2, 2, 2), sun, save);
            Tick(4);
            var snail = sim.Actors.Single(a => a.kind == NpcKind.GloamSnail);
            Assert.That(snail.action, Is.EqualTo(NpcAction.Cower));
            Assert.That(snail.Feet, Is.EqualTo(origin));
        }

        [Test]
        public void WideEnemiesNeedClearanceBeyondTheirStandingCell()
        {
            var side = Offset(origin, 1, 0, 0);
            var broad = new[] { NpcKind.SlateRattler, NpcKind.Rootlurker, NpcKind.Vaultback };
            foreach (var kind in broad) Assert.That(nav.SpawnClearance(origin, kind), Is.True);
            world.SetBlock(side, B.DarkSlate, false);
            Assert.That(nav.Walkable(origin), Is.True);
            foreach (var kind in broad) Assert.That(nav.SpawnClearance(origin, kind), Is.False);
            world.SetBlock(side, B.Air, false);
            world.SetBlock(Offset(side, 0, 1, 0), B.DarkSlate, false);
            Assert.That(nav.SpawnClearance(origin, NpcKind.SlateRattler), Is.True);
            Assert.That(nav.SpawnClearance(origin, NpcKind.Vaultback), Is.False);
            Assert.That(nav.SpawnClearance(origin, NpcKind.Saltclaw), Is.False);
        }

        [Test]
        public void RattlerCanClimbToALedgeButCannotSpawnThroughAWall()
        {
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (Math.Abs(dx) + Math.Abs(dz) != 1) continue;
                world.SetBlock(Offset(origin, dx, 0, dz), B.DarkSlate, false);
                world.SetBlock(Offset(origin, dx, 1, dz), B.DarkSlate, false);
            }
            Assert.That(nav.Walkable(origin), Is.True);
            Assert.That(nav.FindRattlerFloor(origin, out _), Is.False);
            world.SetBlock(Offset(origin, 1, 1, 0), B.Air, false);
            Assert.That(nav.FindRattlerFloor(origin, out var ledge), Is.True);
            Assert.That(ledge, Is.EqualTo(Offset(origin, 1, 1, 0)));
            Assert.That(nav.SpawnClearance(ledge, NpcKind.SlateRattler), Is.True);
        }

        [Test]
        public void DisconnectedWaterAndBlockedAirNeverActAsPaths()
        {
            world.SetBlock(origin, B.Freshwater);
            var across = Offset(origin, 2, 0, 0);
            world.SetBlock(across, B.Freshwater);
            var gap = Offset(origin, 1, 0, 0);
            foreach (var divider in new[] { B.Graystone, B.Brine, B.FreshwaterFlow, B.Air })
            {
                world.SetBlock(gap, divider);
                Assert.That(nav.Volume(origin, NpcMotion.Fresh, 99), Is.EqualTo(1));
                Assert.That(nav.Next(origin, across, out _, motion: NpcMotion.Fresh), Is.False);
            }
            world.SetBlock(gap, B.Freshwater);
            Assert.That(nav.Volume(origin, NpcMotion.Fresh, 99), Is.EqualTo(3));
            Assert.That(nav.Next(origin, across, out var step, motion: NpcMotion.Fresh), Is.True);
            Assert.That(step, Is.EqualTo(gap));
            Assert.That(nav.Next(origin, origin, out step, light: p => p == across ? 1 : 8, motion: NpcMotion.Fresh), Is.True);
            Assert.That(step, Is.EqualTo(gap));
            Assert.That(nav.Passable(origin, NpcMotion.Fly), Is.False);
            Assert.That(nav.Passable(origin, NpcMotion.Ray), Is.False);
        }

        [Test]
        public void TerrapinCanClimbOneBankButCannotTunnelThroughIt()
        {
            world.SetBlock(origin, B.Freshwater);
            var rise = Offset(origin, 1, 0, 0);
            world.SetBlock(rise, B.Claybed);
            Assert.That(nav.Neighbor(origin, 1, NpcMotion.FreshBank, out var dry), Is.True);
            Assert.That(dry, Is.EqualTo(Offset(rise, 0, 1, 0)));
            Assert.That(nav.Neighbor(dry, 3, NpcMotion.FreshBank, out var wet), Is.True);
            Assert.That(wet, Is.EqualTo(origin));
            world.SetBlock(Offset(origin, 0, 1, 0), B.WorkPlank);
            Assert.That(nav.Neighbor(origin, 1, NpcMotion.FreshBank, out _), Is.False);
            Assert.That(nav.Neighbor(origin, 1, NpcMotion.Fresh, out _), Is.False);
        }

        [Test]
        public void EveryActorCanCoexistWithinTheBudgetAndTheDiscoveryMask()
        {
            var all = Enum.GetValues(typeof(NpcKind)).Cast<NpcKind>().ToArray();
            Assert.That(all.Length, Is.EqualTo(53));
            Assert.That(NpcCatalog.MaxActors, Is.EqualTo(64));
            Assert.That(all.Select(k => NpcCatalog.Get(k).Id).Distinct().Count(), Is.EqualTo(53));
            var seen = all.Aggregate(0UL, (bits, kind) => bits | (1UL << (int)kind));
            Assert.That(NpcCatalog.ValidDiscovery(seen), Is.True);
            Assert.That(NpcCatalog.ValidDiscovery(seen | 1UL << 53), Is.False);
        }
    }
}
