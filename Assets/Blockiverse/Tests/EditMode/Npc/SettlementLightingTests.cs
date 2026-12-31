using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    public sealed class SettlementLightingTests : INpcEnvironment
    {
        public int LightAt(BlockPosition p) => 15;

        [Test]
        public void GeneratedKitchensVentOutsideAndSealTheRoofAgainstRain()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, 6401);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            var fires = new List<BlockPosition>();
            var caps = new List<BlockPosition>();
            var sky = new VoxelSkyLightMap(world, B.Default);
            foreach (var job in new[] { SettlementFurnishings.LodgeFire, SettlementFurnishings.Oven, SettlementFurnishings.Hearth })
            {
                Assert.That(job.Locate(preset.Sites, out var p), Is.True);
                Assert.That(world.GetBlock(p), Is.EqualTo(B.Fireplace));
                Assert.That(FireplaceFuel.Lit(world.GetBlockState(p)), Is.True);
                Assert.That(world.HasBlockChange(p), Is.True, "The new station must replay for a late joiner.");
                fires.Add(p);
                int top = StructureService.FindSurfaceY(world, p.X, p.Z);
                caps.Add(new BlockPosition(p.X, top + 1, p.Z));
                Assert.That(sky.StopsPrecipitation(p.X + .5f, p.Y + .5f, p.Z + .5f), Is.True);
                Assert.That(sky.StopsPrecipitation(p.X + .5f, top + 1.5f, p.Z + .5f), Is.False);
            }
            var smoke = new HearthSmokeVolume();
            for (int i = 0; i < 170; i++) smoke.Step(world, sky, fires);
            Assert.That(Enumerable.Range(0, smoke.OutletCount).Select(smoke.Outlet), Is.EquivalentTo(caps));
            for (int i = 0; i < smoke.Count; i++)
                Assert.That(caps, Does.Contain(smoke.Cell(i)), "An enclosed floor should never receive smoke through the flue.");
        }

        [TestCase(192, 6401)]
        [TestCase(256, 2718)]
        public void MaintainedRoadsAndEntrancesReceiveActualNightLight(int size, int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(size, 128, size, 16, seed);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            var sites = preset.Sites;
            var nav = new NpcNavigation(world, B.Default);
            var harvest = new ResourceHarvestService();
            var bag = new Inventory();
            var sources = new List<(BlockPosition pos, LightSourceDefinition light)>();
            foreach (var site in sites.Towns)
            {
                var p = WorldSites.KeeperPost(site);
                Assert.That(world.GetBlock(p), Is.EqualTo(B.LumenLamp), site.Id);
                Assert.That(world.GetBlockState(p), Is.EqualTo(LightSources.Generated));
                Assert.That(harvest.TryPreviewHarvest(world, bag, p, default).FailureReason,
                    Is.EqualTo(BlockHarvestFailureReason.KeeperFixture));
                var mount = site.Id == WorldSites.Shelter ? Offset(p, 0, 0, 1) : Offset(p, 0, -1, 0);
                Assert.That(harvest.TryPreviewHarvest(world, bag, mount, default).FailureReason,
                    Is.EqualTo(BlockHarvestFailureReason.KeeperFixture));
                sources.Add((p, LightSources.Lumen));
            }
            foreach (var fire in new[] { SettlementFurnishings.LodgeFire, SettlementFurnishings.Oven, SettlementFurnishings.Hearth })
            {
                Assert.That(fire.Locate(sites, out var at), Is.True, fire.Site);
                Assert.That(world.GetBlock(at), Is.EqualTo(B.Fireplace));
                // Safe paths must not depend on the cooking fires staying lit.
                world.SetBlock(at, B.Fireplace, true, FireplaceFuel.EmptyState);
            }
            var lamps = world.Lanterns();
            while (lamps.MoveNext())
            {
                int state = world.GetBlockState(lamps.Current);
                Assert.That(state & LightSources.Generated, Is.Not.Zero);
                Assert.That(LanternFuel.IsLow(state), Is.False);
                sources.Add((lamps.Current, LightSources.Lantern));
            }
            foreach (var (cell, light) in sources)
            {
                if (light.Level != LightSources.Lantern.Level) continue;
                var post = Offset(cell, 0, -1, 0);
                if (world.GetBlock(post) != B.LanternPost) continue;
                var lane = post + BlockState.StairDirection(world.GetBlockState(post));
                Assert.That(sites.OnTrail(lane.X, lane.Z), Is.True);
                Assert.That(sites.OnTrail(post.X, post.Z), Is.False);
                Assert.That(sites.ServiceTown(cell), Is.Not.Null);
            }

            var route = sites.Trails.SelectMany(path => path).Where(p => sites.ServiceTown(p) != null);
            var gaps = new List<BlockPosition>();
            foreach (var p in route.Concat(sites.Entrances).Distinct())
            {
                int level = 0;
                foreach (var (source, light) in sources)
                {
                    int n = light.Gameplay((float)Math.Sqrt(Distance2(p, source)));
                    if (n > level && nav.Clear(source, p, true)) level = n;
                }
                if (level < WorldSites.SafeIllumination) gaps.Add(p);
            }
            Assert.That(gaps, Is.Empty, $"Unprotected on {size}/{seed}: {string.Join(", ", gaps)}");
            var playerLamp = Offset(settings.SpawnPosition, 0, 3, 0);
            world.SetBlock(playerLamp, B.LumenLamp);
            Assert.That(harvest.TryPreviewHarvest(world, bag, playerLamp, default).FailureReason,
                Is.Not.EqualTo(BlockHarvestFailureReason.KeeperFixture));
        }

        [Test]
        public void UnseenTenderCompletesALongWalkWithoutSkippingTheRoute()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, 6401);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            var sites = preset.Sites;
            Assert.That(sites.TryFind(WorldSites.Shelter, out var camp), Is.True);
            // A raised U-shaped boardwalk isolates a 50-step journey from the
            // terrain. The lamp is in the same district but across the gap.
            var home = new BlockPosition(camp.X, 120, camp.Z);
            var lamp = Offset(home, 3, 0, 0);
            int direction = home.Z < 96 ? 1 : -1;
            for (int i = 0; i <= 24; i++)
            {
                world.SetBlock(Offset(home, 0, -1, direction * i), B.WorkPlank);
                world.SetBlock(Offset(lamp, 0, -1, direction * i), B.WorkPlank);
            }
            for (int x = 1; x <= 2; x++)
                world.SetBlock(Offset(home, x, -1, direction * 24), B.WorkPlank);
            world.SetBlock(lamp, B.Lantern, true, LightSources.Generated | LanternFuel.Capacity);
            Assert.That(sites.ServiceTown(lamp), Is.EqualTo(WorldSites.Shelter));

            var worker = new NpcActor { id = 11, kind = NpcKind.Lamptender, Feet = home, Home = home,
                hp = NpcCatalog.Get(NpcKind.Lamptender).Health };
            var save = new NpcSave { actors = new[] { worker }, nextId = 12, nextSpawn = 80000, populated = true };
            var sim = new NpcSimulation(world, B.Default, sites, settings.SpawnPosition, this, save);
            var observer = new[] { new NpcPlayer("observer", new BlockPosition(home.X < 96 ? 190 : 1, 1, home.Z),
                new Inventory()) };
            int steps = 0;
            var previous = home;
            for (int tick = 0; tick < 3600 && LanternFuel.IsEmpty(world.GetBlockState(lamp)); tick += NpcSimulation.Period)
            {
                sim.Advance(tick, .1f, observer);
                var feet = sim.Actors[0].Feet;
                if (feet == previous) continue;
                Assert.That(Distance2(feet, previous), Is.EqualTo(1), "No offscreen relocation");
                previous = feet;
                steps++;
            }
            Assert.That(steps, Is.EqualTo(50));
            Assert.That(previous, Is.EqualTo(Offset(lamp, 0, 0, direction)));
            Assert.That(world.GetBlockState(lamp), Is.EqualTo(LightSources.Generated));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void LocalTenderSpendsOneOilAtTheLampAndRetainsTheirStockOnReload(int height)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, 6401);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            var sites = preset.Sites;
            var sim = new NpcSimulation(world, B.Default, sites, settings.SpawnPosition, this);
            sim.Advance(0, .1f, Array.Empty<NpcPlayer>());
            var tender = sim.Actors.Single(a => a.kind == NpcKind.Lamptender && sites.NearestTown(a.Home) == WorldSites.Village);
            int Stock() => sim.Actors.Single(a => a.id == tender.id).Copy().workshop.stock
                .Where(i => i.item == ItemId.LanternOil.Value).Sum(i => i.count);
            int initial = Stock();
            Assert.That(initial, Is.Positive);
            var lamp = Offset(tender.Feet, 1, height, 0);
            Assert.That(world.GetBlock(lamp), Is.EqualTo(B.Air));
            if (height == 1) world.SetBlock(Offset(lamp, 0, -1, 0), B.LanternPost, true, 6);
            world.SetBlock(lamp, B.Lantern, true, LanternFuel.Capacity);
            var visitors = new[] { new NpcPlayer("observer", Offset(tender.Feet, 2, 0, 1), new Inventory()) };
            long started = -1;
            bool finished = false;
            sim.DutyChanged += (when, kind, reason, goal) =>
            {
                if (kind == NpcKind.Lamptender && reason == DutyReason.Refuel && goal == lamp)
                {
                    Assert.That(started, Is.EqualTo(-1), "A single uninterrupted pour");
                    started = when;
                    Assert.That(Distance2(tender.Feet, lamp), Is.EqualTo(1 + height * height));
                    Assert.That(LanternFuel.IsEmpty(world.GetBlockState(lamp)), Is.True);
                }
            };
            for (int tick = NpcSimulation.Period; tick < 600; tick += NpcSimulation.Period)
            {
                sim.Advance(tick, .1f, visitors);
                if (started < 0) continue;
                var view = new NpcView(tender, "observer", sim.Day, 15);
                long elapsed = tick - started;
                if (elapsed > NpcView.RefuelTicks)
                {
                    Assert.That(view.Refueling, Is.False);
                    Assert.That(view.Flags & 64, Is.Zero);
                    finished = true;
                    continue;
                }
                Assert.That(view.Refueling, Is.True);
                Assert.That(view.RefuelTarget, Is.EqualTo(lamp));
                Assert.That(view.RefuelProgress, Is.EqualTo(elapsed / (float)NpcView.RefuelTicks).Within(.0001f));
                bool poured = elapsed >= NpcView.PourTick;
                Assert.That(Stock(), Is.EqualTo(poured ? initial - 1 : initial));
                Assert.That(LanternFuel.IsEmpty(world.GetBlockState(lamp)), Is.EqualTo(!poured));
            }
            Assert.That(finished, Is.True);
            Assert.That(world.GetBlockState(lamp), Is.Zero);
            Assert.That(Stock(), Is.EqualTo(initial - 1));
            var save = sim.Save().Copy();
            Assert.That(save.IsValid(world.Bounds));
            sim = new NpcSimulation(world, B.Default, sites, settings.SpawnPosition, this, save);
            Assert.That(Stock(), Is.EqualTo(initial - 1));
            Assert.That(visitors[0].Bag.CountOf(ItemId.LanternOil), Is.Zero);
        }

        [Test]
        public void RemovingTheLampDuringApproachCancelsThePourWithoutSpendingOil()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, 6401);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            var sites = preset.Sites;
            var sim = new NpcSimulation(world, B.Default, sites, settings.SpawnPosition, this);
            sim.Advance(0, .1f, Array.Empty<NpcPlayer>());
            var tender = sim.Actors.Single(a => a.kind == NpcKind.Lamptender && sites.NearestTown(a.Home) == WorldSites.Village);
            int Oil() => tender.Copy().workshop.stock.Where(i => i.item == ItemId.LanternOil.Value).Sum(i => i.count);
            int before = Oil();
            var lamp = Offset(tender.Feet, 1, 0, 0);
            world.SetBlock(lamp, B.Lantern, true, LanternFuel.Capacity);
            var visitors = new[] { new NpcPlayer("observer", Offset(tender.Feet, 2, 0, 1), new Inventory()) };
            bool removed = false;
            for (int tick = NpcSimulation.Period; tick < 600; tick += NpcSimulation.Period)
            {
                sim.Advance(tick, .1f, visitors);
                var view = new NpcView(tender, "observer", sim.Day, 15);
                if (removed) Assert.That(view.Refueling, Is.False);
                else if (view.Refueling && view.RefuelProgress >= .3f)
                {
                    world.SetBlock(lamp, B.Air);
                    removed = true;
                }
            }
            Assert.That(removed, Is.True);
            Assert.That(Oil(), Is.EqualTo(before));
        }

        [Test]
        public void RefuelWirePreservesAllHeightsAndCardinalDirectionsAndRejectsInvalidPoses()
        {
            var bounds = new WorldBounds(32, 16, 32);
            var feet = new BlockPosition(8, 1, 8);
            var kind = NpcKind.Lamptender;
            byte hp = (byte)NpcCatalog.Get(kind).Health;
            for (byte height = 0; height <= 2; height++)
            for (byte facing = 0; facing < 8; facing += 2)
            for (byte tick = 0; tick <= NpcView.RefuelTicks; tick++)
            {
                var host = new NpcView(11, kind, feet, NpcAction.Work, facing, 0, hp, 64,
                    refuelHeight: height, refuelTicks: tick);
                Assert.That(NpcView.TryFromWire(bounds, host.Id, host.Kind, host.Feet, host.Action, host.Facing,
                    host.Variant, hp, host.Flags, host.Light, host.ActionDetail, out var guest), Is.True);
                Assert.That(guest.Furniture, Is.Zero);
                Assert.That(guest.Refueling, Is.True);
                Assert.That(guest.RefuelProgress, Is.EqualTo(tick / (float)NpcView.RefuelTicks));
                Assert.That(guest.RefuelTarget, Is.EqualTo(Offset(RestPlace.At(feet, facing / 2 + 1), 0, height, 0)));
            }
            bool Accepts(byte facing, byte detail, NpcAction action = NpcAction.Work) =>
                NpcView.TryFromWire(bounds, 11, kind, feet, action, facing, 0, hp, 64, 15, detail, out _);
            Assert.That(Accepts(1, 12), Is.False);
            Assert.That(Accepts(2, 192), Is.False);
            Assert.That(Accepts(2, 61), Is.False);
            Assert.That(Accepts(2, 1, NpcAction.Walk), Is.False);
            Assert.That(NpcView.TryFromWire(bounds, 11, kind, new BlockPosition(8, 15, 8), NpcAction.Work,
                0, 0, hp, 64, 15, 128, out _), Is.False);
            Assert.That(NpcView.TryFromWire(bounds, 11, kind, feet, NpcAction.Sit, 0, 0, hp, 0, 15, 17, out var seated), Is.True);
            Assert.That(seated.Furniture, Is.EqualTo(17));
            Assert.That(seated.Refueling, Is.False);
        }
    }
}
