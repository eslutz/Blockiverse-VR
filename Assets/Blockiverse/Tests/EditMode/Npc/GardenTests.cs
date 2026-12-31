using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Survival.GardenCatalog;
using B = Blockiverse.Voxel.BlockRegistry;
using K = Blockiverse.Survival.GardenKind;

namespace Blockiverse.Tests.EditMode
{
    public sealed class GardenTests
    {
        sealed class Sky : INpcEnvironment
        {
            public int Level = 15;
            public int? Sun;
            public int LightAt(BlockPosition feet) => Level;
            public int SunlightAt(BlockPosition feet) => Sun ?? Level;
        }

        static IEnumerable<K> Species => All.Where(d => d.Plant).Select(d => d.Kind);

        VoxelWorld world;
        Inventory inventory;
        NpcPlayer player;
        NpcSimulation sim;
        Sky sky;
        WorldSites sites;
        readonly BlockPosition p = new(7, 2, 7);

        [SetUp]
        public void SetUp()
        {
            world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 3101);
            inventory = new Inventory();
            sites = new WorldSites(16, new int[256]);
            sky = new Sky();
            player = new NpcPlayer("gardener", new BlockPosition(7, 3, 6), inventory, 0);
            sim = new NpcSimulation(world, B.Default, sites, player.Feet, sky);
        }

        void Ready(GardenDefinition d)
        {
            world.SetBlock(p, d.Anchor);
            world.SetBlock(new BlockPosition(8, 2, 7), B.TendedSoil);
            world.SetBlock(new BlockPosition(6, 2, 7), B.Freshwater);
            if (d.Aquatic)
                for (int h = 1; h <= d.MinDepth; h++)
                    world.SetBlock(Up(p, h), d.Group == GardenGroup.Brine ? B.Brine : B.Freshwater);
            sky.Level = d.MinLight;
            inventory.SetSlot(0, new ItemStack(d.Stock, 1));
        }

        [TestCaseSource(nameof(Species))]
        public void FullCyclePreservesWaterAndSurvivesReload(K species)
        {
            var d = Get(species);
            Ready(d);
            Assert.That(Suitable(world, p, d, d.MinLight - 1), Is.False);
            Assert.That(Suitable(world, p, d, d.MaxLight + 1), Is.False);
            var result = sim.Tend(player, p);
            Assert.That(result.Accepted, Is.True, result.Text);
            Assert.That(inventory.GetSlot(0).IsEmpty, Is.True);
            Assert.That(sim.Tend(player, p).Accepted, Is.False);
            inventory.SetSlot(0, new ItemStack(ItemId.GardenCompost, 3));
            for (int stage = 1; stage <= Mature; stage++)
            {
                Assert.That(sim.Tend(player, p).Accepted, Is.True);
                Assert.That(sim.Tend(player, p).Accepted, Is.False);
                var save = sim.Save();
                Assert.That(save.IsValid(world.Bounds), Is.True);
                sim = new NpcSimulation(world, B.Default, sites, player.Feet, sky, save.Copy());
                sim.Advance(stage * world.GrowthIntervalTicks, .4f, Array.Empty<NpcPlayer>());
                Assert.That(sim.Gardens.Single().stage, Is.EqualTo(stage));
            }
            if (d.Tool != HarvestToolKind.Hand)
            {
                Assert.That(sim.Tend(player, p).Accepted, Is.False);
                inventory.SetSlot(0, ItemRegistry.Default.CreateItemStack(
                    d.Tool == HarvestToolKind.Sickle ? ItemId.FlintSickle : ItemId.FlintSpade));
            }
            Assert.That(sim.Tend(player, p).Accepted, Is.True);
            Assert.That(inventory.CountOf(d.Product), Is.Positive);
            Assert.That(inventory.CountOf(d.Stock), Is.Positive);
            Assert.That(sim.HasBed(p), Is.EqualTo(d.Regrows));
            Assert.That(world.GetBlock(p), Is.EqualTo(d.Anchor));
            for (int h = 1; h <= d.MinDepth; h++)
                Assert.That(world.GetBlock(Up(p, h)), Is.EqualTo(d.Group == GardenGroup.Brine ? B.Brine : B.Freshwater));
        }

        [Test]
        public void ABedInAnUnloadedFrontierColumnIsPausedNotUprooted()
        {
            // ADR 0013: a frontier bed whose column unloads reads as air until it returns.
            var d = Get(K.BrookRibbon);
            Ready(d);
            Assert.That(sim.Tend(player, p).Accepted, Is.True);
            var saved = sim.Save();
            var far = new BlockPosition(-9, 2, 7);
            world.LoadFrontierColumn(-1, 0);
            world.SetBlock(far, d.Anchor);
            var plot = saved.gardens.Single();
            plot.x = far.X; plot.y = far.Y; plot.z = far.Z;
            sim = new NpcSimulation(world, B.Default, sites, player.Feet, sky, saved);
            Assert.That(sim.HasBed(far), Is.True);

            world.UnloadFrontierColumn(-1, 0);
            sim.Advance(4 * world.GrowthIntervalTicks, .4f, Array.Empty<NpcPlayer>());
            Assert.That(sim.HasBed(far), Is.True, "out of range, not destroyed");

            world.LoadFrontierColumn(-1, 0);
            world.ReapplyChanges(-1, 0);
            Assert.That(world.GetBlock(far), Is.EqualTo(d.Anchor));
            sim.Advance(5 * world.GrowthIntervalTicks, .4f, Array.Empty<NpcPlayer>());
            Assert.That(sim.HasBed(far), Is.True);
        }

        [Test]
        public void OnlyThePlanterGetsCreditForTrimmingTheirOwnRibbon()
        {
            Ready(Get(K.BrookRibbon));
            Assert.That(sim.Tend(player, p).Accepted, Is.True);
            var saved = sim.Save();
            saved.gardens.Single().stage = Mature;
            var other = new NpcPlayer("neighbor", player.Feet, new Inventory(), 0);
            sim = new NpcSimulation(world, B.Default, sites, player.Feet, sky, saved);
            sim.Profile(other.Key).gardenProgress = 2;
            Assert.That(sim.Tend(other, p).Accepted, Is.True);
            Assert.That(sim.Profile(other.Key).gardenProgress, Is.EqualTo(2));
            Assert.That(sim.Profile(player.Key).gardenProgress, Is.EqualTo(2));

            saved.gardens.Single().plantedBy = "not-in-this-world";
            Assert.That(saved.IsValid(world.Bounds), Is.False);
        }

        [Test]
        public void ASecondSeedCannotAccidentallyHarvestAMatureHandPickedPlant()
        {
            Ready(Get(K.BrookRibbon));
            Assert.That(sim.Tend(player, p).Accepted, Is.True);
            var saved = sim.Save();
            saved.gardens.Single().stage = Mature;
            sim = new NpcSimulation(world, B.Default, sites, player.Feet, sky, saved);
            inventory.SetSlot(0, new ItemStack(ItemId.BrookRibbon, 1));
            Assert.That(sim.Tend(player, p).Accepted, Is.False);
            Assert.That(inventory.CountOf(ItemId.BrookRibbon), Is.EqualTo(1));
            Assert.That(sim.Gardens.Single().stage, Is.EqualTo(Mature));
        }

        [TestCase(WorldCalendar.Legacy, 1200)]
        [TestCase(WorldCalendar.Dawn, 1920)]
        public void GardenCheckpointsUseTheWorldCalendarAcrossReload(WorldCalendar calendar, int interval)
        {
            world.Calendar = calendar;
            Ready(Get(K.BrookRibbon));
            Assert.That(sim.Tend(player, p).Accepted, Is.True);
            inventory.SetSlot(0, new ItemStack(ItemId.GardenCompost, 1));
            Assert.That(sim.Tend(player, p).Accepted, Is.True);
            Assert.That(sim.Gardens.Single().nextCheck, Is.EqualTo(interval));
            sim.Advance(interval - WorldConstants.TicksPerSecond, .4f, Array.Empty<NpcPlayer>());
            Assert.That(sim.Gardens.Single().stage, Is.Zero);
            sim = new NpcSimulation(world, B.Default, sites, player.Feet, sky, sim.Save().Copy());
            sim.Advance(interval, .4f, Array.Empty<NpcPlayer>());
            var plot = sim.Gardens.Single();
            Assert.That(plot.stage, Is.EqualTo(1));
            Assert.That(plot.compost, Is.False);
            Assert.That(plot.nextCheck, Is.EqualTo(2 * interval));
        }

        [TestCaseSource(nameof(Underwater))]
        public void WaterAndLightRequirementsPauseGrowthWithoutConsumingCompost(K kind)
        {
            var d = Get(kind);
            Ready(d);
            var fresh = d.Group == GardenGroup.Freshwater;
            var v = fresh ? B.Freshwater : B.Brine;
            world.SetBlock(Up(p), fresh ? B.Brine : B.Freshwater);
            Assert.That(sim.Tend(player, p).Accepted, Is.False);
            world.SetBlock(Up(p), v);
            world.SetBlock(p, B.WorkPlank);
            Assert.That(sim.Tend(player, p).Accepted, Is.False);
            world.SetBlock(p, d.Anchor);
            for (int i = d.MinDepth + 1; i <= d.MaxDepth + 1; i++) world.SetBlock(Up(p, i), v);
            Assert.That(sim.Tend(player, p).Accepted, Is.False);
            for (int i = d.MinDepth + 1; i <= d.MaxDepth + 1; i++) world.SetBlock(Up(p, i), B.Air);
            Assert.That(sim.Tend(player, p).Accepted, Is.True);
            inventory.SetSlot(0, new ItemStack(ItemId.GardenCompost, 1));
            Assert.That(sim.Tend(player, p).Accepted, Is.True);
            int t = 0;
            void Check() => sim.Advance(t += world.GrowthIntervalTicks, .4f, Array.Empty<NpcPlayer>());
            foreach (var block in new[] { B.Air, B.FreshwaterFlow, B.BrineFlow, fresh ? B.Brine : B.Freshwater })
            {
                world.SetBlock(Up(p), block);
                Check();
                Assert.That(sim.Gardens.Single().stage, Is.Zero);
            }
            world.SetBlock(Up(p), v);
            world.SetBlock(Up(p, d.MinDepth + 1), B.Frostglass);
            Check();
            world.SetBlock(Up(p, d.MinDepth + 1), B.Air);
            sky.Level = 0;
            Check();
            Assert.That(sim.Gardens.Single().compost, Is.True);
            sky.Level = d.MinLight;
            Check();
            Assert.That(sim.Gardens.Single().stage, Is.EqualTo(1));
            Assert.That(sim.Gardens.Single().compost, Is.False);
        }

        [TestCase(6401)]
        [TestCase(1)]
        [TestCase(-626627309)]
        [TestCase(55)]
        [TestCase(20261222)]
        public void AuditSurvivalWorldOffersEveryRecipePath(int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(384, 128, 384, 16, seed);
            var terrain = new SurvivalTerrainPreset(B.Default, settings);
            var world = terrain.GenerateNewWorld();
            var simulation = new NpcSimulation(world, B.Default, terrain.Sites, settings.SpawnPosition, sky);
            simulation.Advance(4, .4f, Array.Empty<NpcPlayer>());
            Assert.That(SurvivalRecipePaths.Blocked(world, simulation), Is.Empty);
        }

        static IEnumerable<K> Underwater => All.Where(d => d.Aquatic).Select(d => d.Kind);

        [TestCase(6401)]
        [TestCase(8675309)]
        [TestCase(54782)]
        [TestCase(-1088844715)] // All natural Rosycopper rolls miss the island.
        [TestCase(458308500)] // Both Rosycopper and Niterstone miss the island.
        [TestCase(-626627309)] // No open ground with pebbles outside the pool banks.
        [TestCase(1788458060)] // No berries in the dunes at spawn.
        public void SurvivalSeedsIncludeStockAndMineralSources(int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, seed);
            var terrain = new SurvivalTerrainPreset(B.Default, settings);
            var w = terrain.GenerateNewWorld();
            var s = new NpcSimulation(w, B.Default, terrain.Sites, settings.SpawnPosition, sky);
            s.Advance(4, .4f, Array.Empty<NpcPlayer>());
            Assert.That(terrain.Sites.Pools.Count, Is.GreaterThanOrEqualTo(3));
            Assert.That(Underwater.Count(), Is.EqualTo(18));
            Assert.That(Species.Count(), Is.EqualTo(24));
            var missing = All.Where(d => !d.Decoration && !s.Gardens.Any(g => g.kind == d.Kind && g.wild));
            Assert.That(missing.Select(d => d.Kind).ToList(), Is.Empty, "Missing sources at " + seed);
            Assert.That(SurvivalRecipePaths.Blocked(w, s), Is.Empty, $"Unreachable recipes for seed {seed}");
            var save = s.Save();
            Assert.That(save.IsValid(w.Bounds), Is.True);
            var bad = save.Copy();
            bad.gardens[1] = bad.gardens[0];
            Assert.That(bad.IsValid(w.Bounds), Is.False);
            Assert.That(save.IsValid(w.Bounds), Is.True);
        }

        [Test]
        public void FullPackAndBadReachCannotClaimAPearl()
        {
            world.SetBlock(p, B.ShingleGravel);
            world.SetBlock(Up(p), B.Freshwater);
            var saved = new NpcSave { populated = true, gardens = new[]
                { new GardenPlot { x = p.X, y = p.Y, z = p.Z, kind = K.LakePearl, wild = true, stage = 3 } } };
            sim = new NpcSimulation(world, B.Default, sites, player.Feet, sky, saved);
            Assert.That(sim.Tend(new NpcPlayer("far", new BlockPosition(0, 3, 0), inventory, 0), p).Accepted, Is.False);
            for (int i = 0; i < inventory.SlotCount; i++) inventory.SetSlot(i, new ItemStack(ItemId.WorkPlank, 1));
            Assert.That(sim.Tend(player, p).Accepted, Is.False);
            inventory.ClearSlot(0);
            Assert.That(sim.Tend(player, p).Accepted, Is.True);
            Assert.That(sim.Tend(player, p).Accepted, Is.False);
            Assert.That(inventory.CountOf(ItemId.LakePearl), Is.EqualTo(1));
            Assert.That(sim.Save().gardens, Is.Empty);
        }

        [TestCase(K.Loomflax, false)]
        [TestCase(K.Pearlwort, true)]
        public void LampsGrowWaterPlantsButNotSoilCrops(K species, bool grows)
        {
            var d = Get(species);
            Ready(d);
            sky.Sun = 0;
            Assert.That(sim.Tend(player, p).Accepted, Is.EqualTo(grows));
            sky.Sun = null;
            if (!grows) Assert.That(sim.Tend(player, p).Accepted, Is.True, "Control: the same level of sunlight suits it.");
            inventory.SetSlot(0, new ItemStack(ItemId.GardenCompost, 1));
            Assert.That(sim.Tend(player, p).Accepted, Is.True);
            sky.Sun = 0;
            sim.Advance(world.GrowthIntervalTicks, .4f, Array.Empty<NpcPlayer>());
            Assert.That(sim.Gardens.Single().stage, Is.EqualTo(grows ? 1 : 0));
        }

        [Test]
        public void NonEmissivePostDoesNotChangeGardenLight()
        {
            world.SetBlock(p, B.Graystone);
            sky.Level = 1;
            world.SetBlock(Up(p), B.LanternPost);
            Assert.That(sim.LightAt(Up(p)), Is.EqualTo(1));
        }

        [Test]
        public void LeafmossDropsSaplingsAndSickleImprovesTheOdds()
        {
            double Frequency(HarvestToolKind tool)
            {
                var service = new ResourceHarvestService(rngSeed: 234);
                int count = 0;
                for (int i = 0; i < 12000; i++)
                    if (service.RollHarvestDrops(B.Leafmoss, tool).Any(s => s.ItemId == ItemId.Sapling)) count++;
                return count / 12000d;
            }
            Assert.That(Frequency(HarvestToolKind.Hand), Is.EqualTo(.05).Within(.008));
            Assert.That(Frequency(HarvestToolKind.Sickle), Is.EqualTo(.08).Within(.008));
        }
    }
}
