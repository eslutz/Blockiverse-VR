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
using K = Blockiverse.Npc.NpcKind;
using S = Blockiverse.WorldGen.SettlementFurnishings;

namespace Blockiverse.Tests.EditMode
{
    public sealed class ResidentWorkdayTests : INpcEnvironment
    {
        public int LightAt(BlockPosition p) => 15;

        readonly List<string> events = new();
        readonly List<BlockPosition> thresholds = new();
        NpcSimulation sim;
        NpcNavigation nav;
        WorldSites sites;
        VoxelWorld world;
        NpcActor nell;
        NpcPlayer[] visitors;
        BlockPosition spawn, camp, table, bed;
        string transition;
        int tick;

        void Load(NpcSave save = null)
        {
            sim = new NpcSimulation(world, B.Default, sites, spawn, this, save);
            CommuteTests.EnableDoorPassage(sim, world);
            sim.DutyChanged += (at, actor, reason, goal) =>
            {
                if (actor != K.Nell) return;
                events.Add(reason);
                transition = $"{at} {actor} {reason} {nell.Feet} -> {goal}";
            };
            if (save == null) sim.Advance(0, .95f, Array.Empty<NpcPlayer>());
            nell = sim.Actors.Single(a => a.kind == K.Nell);
        }

        void Dawn(int seed)
        {
            tick = 0;
            events.Clear();
            thresholds.Clear();
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, seed);
            spawn = settings.SpawnPosition;
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            world = preset.GenerateNewWorld();
            nav = new NpcNavigation(world, B.Default);
            sites = preset.Sites;
            Assert.That(sites.TryFind(WorldSites.Shelter, out camp));
            Assert.That(S.WickTable.Locate(sites, out table));
            visitors = new[] { new NpcPlayer("observer", Offset(camp, 0, 0, -5), new Inventory()) };
            Load();
            for (int i = 0; i < WorldConstants.TicksPerDay / 10; i += NpcSimulation.Period)
                Advance((.95f + (float)i / WorldConstants.TicksPerDay) % 1f);
            Assert.That(nell.action, Is.EqualTo(NpcAction.Sleep));
            bed = RestPlace.At(nell.Feet, nell.furniture & 15);
            Until("check_lights");
            Assert.That(nell.Feet, Is.EqualTo(NpcQuestMarkers.Marker(camp, NpcQuest.Sundown, 1)));
        }

        void Advance(float phase = .08f)
        {
            var before = nell.Feet;
            var action = nell.action;
            transition = null;
            sim.Advance(tick += NpcSimulation.Period, phase, visitors);
            if (transition != null) Console.WriteLine($"{transition} {nell.action}");
            else if (action != nell.action) Console.WriteLine($"{tick} Nell {nell.Feet} {nell.action}");
            if (before == nell.Feet) return;
            Assert.That(nav.Step(before, nell.x - before.X, nell.z - before.Z, out var step) && step == nell.Feet,
                Is.True, $"Illegal step {before} -> {nell.Feet}");
            if (sites.IsPublicEntrance(nell.Feet)) thresholds.Add(nell.Feet);
        }

        void Until(string reason, int limit = 900)
        {
            for (int i = 0; i < limit && !events.Contains(reason); i += NpcSimulation.Period) Advance();
            Assert.That(events, Does.Contain(reason), $"Nell stopped at {nell.Feet} with {nell.action}.");
        }

        // A batch takes NpcWorkshop.WorkTicks of work after it starts.
        void Finish(int limit = 900)
        {
            int start = nell.Copy().workshop.completed;
            for (int i = 0; i < limit && nell.Copy().workshop.completed == start; i += NpcSimulation.Period) Advance();
        }

        void BlockDoors(bool all, bool reopen = false)
        {
            for (int x = -4; x <= 4; x++)
            for (int z = -2; z <= 4; z++)
            {
                var p = Offset(camp, x, 0, z);
                if (!sites.IsPublicEntrance(p) || !all && z != -2) continue;
                world.SetBlock(p, reopen ? B.DoorleafOpen : B.Graystone);
                world.SetBlock(Offset(p, 0, 1, 0), reopen ? B.DoorleafUpperOpen : B.Graystone);
            }
        }

        [TestCase(6401)]
        [TestCase(2)]
        [TestCase(4)]
        public void MorningRoundsUseAnotherEntranceAndReachTheTableExactlyOnce(int seed)
        {
            Dawn(seed);
            thresholds.Clear();
            BlockDoors(false);
            Until("work");
            Finish();
            Assert.That(events.Count(e => e == "entrance_blocked"), Is.EqualTo(1));
            Assert.That(events, Does.Contain("alternate_route"));
            Assert.That(thresholds.Count, Is.EqualTo(1));
            Assert.That(thresholds[0].Z, Is.Not.EqualTo(camp.Z - 2));
            Assert.That(Distance2(nell.Feet, table), Is.EqualTo(1));
            Assert.That(nell.Copy().workshop.completed, Is.EqualTo(1));
            Assert.That(events, Does.Contain("greet_kate"));
            Assert.That(sim.Profile("observer").objectives, Is.Zero);
            Load(sim.Save());
            for (int t = 0; t < 480; t += NpcSimulation.Period) Advance();
            Assert.That(nell.Copy().workshop.completed, Is.EqualTo(1));
            Assert.That(events.Count(e => e == "check_lights"), Is.EqualTo(1));
        }

        [Test]
        public void OpenEntranceLeadsToWorkAndDuskCancelsAWaitingSecondShift()
        {
            Dawn(6401);
            thresholds.Clear();
            Until("work");
            Finish();
            Assert.That(events, Does.Contain("to_station"));
            Assert.That(events, Does.Not.Contain("alternate_route"));
            Assert.That(thresholds.Single().Z, Is.EqualTo(camp.Z - 2));
            Assert.That(nell.Copy().workshop.completed, Is.EqualTo(1));
            sim.StationInUse = p => p == table;
            for (int i = 0; i < 200; i += NpcSimulation.Period) Advance(.40f);
            Assert.That(events.Count(e => e == "workstation_occupied"), Is.EqualTo(1));
            Assert.That(nell.action, Is.EqualTo(NpcAction.Guard));
            sim.PlayerUsing = p => p == bed;
            sim.StationInUse = null;
            for (int i = 0; i < 800; i += NpcSimulation.Period)
            {
                Advance(.65f);
                Assert.That(sim.ResidentUsing(bed), Is.False);
            }
            Assert.That(nell.action, Is.EqualTo(NpcAction.Sleep).Or.EqualTo(NpcAction.Rest));
            Assert.That(nell.Copy().workshop.completed, Is.EqualTo(1));
        }

        [Test]
        public void PlayersAtBothEntrancesKeepTheirSpaceAndAnEditedAisleDoesNotBecomeAStair()
        {
            Dawn(6401);
            thresholds.Clear();
            var approach = visitors;
            // Each visitor stands astride the boundary between the two door
            // cells. A reservation for just the floored head would miss a lane.
            NpcPlayer Block(int z) => new($"guest{z}", Offset(camp, 0, 0, z), new Inventory(),
                capsule: new PlayerCapsule(camp.X, camp.Y, camp.Z + z + .5f, PlayerCapsule.StandingHeight));
            visitors = new[] { Block(-2), Block(4) };
            var crate = Offset(camp, 0, 0, 1);
            world.SetBlock(crate, B.StorageCrate);
            for (int t = 0; t < 420; t += NpcSimulation.Period)
            {
                Advance();
                foreach (var visitor in visitors)
                    Assert.That(visitor.Capsule.Intersects(nell.Feet), Is.False, $"Walked through player at {t}");
            }
            Assert.That(nell.Copy().workshop.completed, Is.Zero);
            Assert.That(thresholds, Is.Empty);
            visitors = approach;
            for (int t = 0; t < 1500 && !events.Contains("work"); t += NpcSimulation.Period)
            {
                Advance();
                Assert.That(nell.Feet, Is.Not.EqualTo(Offset(crate, 0, 1, 0)), $"Climbed storage at {t}");
            }
            Assert.That(events, Does.Contain("work"));
        }

        [Test]
        public void LamptenderWaitsOrFindsAnotherApproachWithoutReversingRepeatedly()
        {
            Dawn(42);
            var worker = sim.Actors.Single(a => a.kind == K.Lamptender && sites.NearestTown(a.Home) == WorldSites.Shelter);
            var blocked = Offset(camp, 3, 0, -3);
            visitors = new[] { new NpcPlayer("observer", blocked, new Inventory()) };
            var trace = new List<BlockPosition> { worker.Feet };
            for (int t = 0; t < 480; t += NpcSimulation.Period)
            {
                Advance();
                var p = worker.Feet;
                if (p == trace[^1]) continue;
                Assert.That(p, Is.Not.EqualTo(blocked));
                if (trace.Count >= 3)
                    Assert.That(trace[^2] == p && trace[^3] == trace[^1], Is.False,
                        $"Lamptender reversed at {t} toward {p} on {worker.action}");
                trace.Add(p);
            }
            Assert.That(worker.action, Is.Not.EqualTo(NpcAction.Walk));
        }

        [Test]
        public void SealedLodgeWaitsThenReplansFromSavedWorkAndYieldsToAPlayer()
        {
            Dawn(6401);
            BlockDoors(true);
            for (int t = 0; t < 900 && !events.Contains("route_blocked"); t += NpcSimulation.Period)
            {
                Advance();
                Assert.That(nell.action, Is.Not.EqualTo(NpcAction.Idle));
            }
            Assert.That(events, Does.Contain("route_blocked"));
            var stopped = nell.Feet;
            for (int t = 0; t < 100; t += NpcSimulation.Period) Advance();
            Assert.That(nell.Feet, Is.EqualTo(stopped));
            Assert.That(nell.action, Is.EqualTo(NpcAction.Guard));
            Assert.That(events.Count(e => e == "route_blocked"), Is.EqualTo(1));
            Load(sim.Save().Copy());
            Assert.That(nell.Copy().workshop.checkedPath, Is.True);
            Assert.That(nell.furniture, Is.Zero);
            Assert.That(world.GetBlock(Offset(camp, 0, 0, -2)), Is.EqualTo(B.Graystone));
            BlockDoors(true, true);
            sim.StationInUse = p => p == table;
            Until("workstation_occupied");
            for (int t = 0; t < 100; t += NpcSimulation.Period) Advance();
            Assert.That(events.Count(e => e == "workstation_occupied"), Is.EqualTo(1));
            Assert.That(nell.Copy().workshop.completed, Is.Zero);
            // She now waits beside the occupied station, so speak to her there.
            sim.ListenTo(nell.id, Offset(nell.Feet, 1, 0, 0));
            Advance();
            Assert.That(nell.action, Is.EqualTo(NpcAction.Talk));
            sim.StationInUse = null;
            sim.Storm = true;
            Until("weather_shelter");
            Assert.That(nell.Copy().workshop.completed, Is.Zero);
            sim.Storm = false;
            Until("work");
            Finish();
            Assert.That(nell.Copy().workshop.completed, Is.EqualTo(1));
            Assert.That(events.Count(e => e == "check_lights"), Is.EqualTo(1));
        }
    }
}
