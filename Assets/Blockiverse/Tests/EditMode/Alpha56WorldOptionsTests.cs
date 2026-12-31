using System.Linq;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class Alpha56WorldOptionsTests
    {
        sealed class Daylight : INpcEnvironment
        {
            public int LightAt(BlockPosition feet) => 15;
        }

        [TestCase(StartingTime.Sunrise, 340)]
        [TestCase(StartingTime.Morning, 540)]
        [TestCase(StartingTime.Midday, 720)]
        [TestCase(StartingTime.Sunset, 1060)]
        [TestCase(StartingTime.Night, 1260)]
        public void InitialCalendarOffsetAdvancesNoSimulationTicks(StartingTime time, int minutes)
        {
            var root = new GameObject("Creation calendar");
            try
            {
                var clock = root.AddComponent<WorldTimeClock>();
                clock.ResetForWorld(0);
                clock.SetNormalizedTime(new WorldCreationOptions(time: time).InitialPhase);
                Assert.That(clock.TotalElapsedTicks, Is.Zero);
                Assert.That(WorldTimeClock.ClockMinutes(clock.NormalizedTime), Is.EqualTo(minutes));
                clock.RestoreCalendar(clock.CaptureCalendar(), 0);
                Assert.That(WorldTimeClock.ClockMinutes(clock.NormalizedTime), Is.EqualTo(minutes));
                Assert.That(clock.TotalElapsedTicks, Is.Zero);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void CreationRulesRoundTripAndRejectUnknownFlags()
        {
            var defaults = default(WorldCreationOptions);
            Assert.That(defaults.StoryEnabled && defaults.HungerAndThirstEnabled);
            Assert.That(defaults.Time, Is.EqualTo(StartingTime.Morning));
            Assert.That(defaults.Biome, Is.EqualTo(StartingBiome.Automatic));
            for (int value = -1; value <= 256; value++)
            {
                bool supported = value >= 0 && value <= 255 && (value >> 3 & 7) < 5;
                Assert.That(WorldCreationOptions.TryDecode(value, out var restored), Is.EqualTo(supported));
                if (supported) Assert.That(restored.Packed, Is.EqualTo(value));
            }
        }

        [Test]
        public void HungerAndThirstStayFullDuringOrdinaryTimeAndSleep()
        {
            var vitals = new SurvivalVitals();
            vitals.RestoreFrom(0, 0, 10, default);
            foreach (bool sleep in new[] { false, true })
            {
                Assert.That(vitals.Tick(100000, SurvivalDifficultyProfile.Normal, sleep, false), Is.Zero);
                Assert.That(vitals.Hunger, Is.EqualTo(vitals.Max));
                Assert.That(vitals.Thirst, Is.EqualTo(vitals.Max));
                Assert.That(vitals.Stamina, Is.EqualTo(vitals.Max));
            }
            var health = new PlayerVitals();
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.BerryCluster, health, vitals), Is.False);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.BerryCluster, health, vitals, false));
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.CleanWaterFlask, health, vitals, false));
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.FieldBandage, health, vitals, false), Is.False);
            vitals.Tick(7200);
            Assert.That(vitals.Hunger, Is.LessThan(vitals.Max));
            Assert.That(vitals.Thirst, Is.LessThan(vitals.Max));
        }

        [Test]
        public void BiomeSelectionKeepsTheSeedSpawnAndOuterTerrain()
        {
            var automatic = WorldGenerationSettings.CreateSurvivalTerrain(384, 128, 384, 16, 6401);
            var original = new SurvivalBiomeResolver(6401, 128);
            var at = automatic.SpawnPosition;
            foreach (StartingBiome biome in System.Enum.GetValues(typeof(StartingBiome)))
            {
                var settings = WorldGenerationSettings.CreateSurvivalTerrain(384, 128, 384, 16, 6401,
                    options: new WorldCreationOptions(biome));
                Assert.That(settings.SpawnPosition, Is.EqualTo(at));
                Assert.That(settings.Seed, Is.EqualTo(6401));
                var resolver = new SurvivalBiomeResolver(6401, 128, at, biome);
                int expected = biome == StartingBiome.Automatic ? original.BiomeIndexAt(at.X, at.Z) : (int)biome - 1;
                Assert.That(resolver.BiomeIndexAt(at.X, at.Z), Is.EqualTo(expected));
                Assert.That(resolver.BiomeIndexAt(at.X + 128, at.Z), Is.EqualTo(original.BiomeIndexAt(at.X + 128, at.Z)));
            }
        }

        [TestCase(StartingBiome.Meadow)]
        [TestCase(StartingBiome.Pinewild)]
        [TestCase(StartingBiome.Wetland)]
        [TestCase(StartingBiome.Drybrush)]
        [TestCase(StartingBiome.Dunes)]
        [TestCase(StartingBiome.Tundra)]
        [TestCase(StartingBiome.Highlands)]
        public void ChosenBiomeHasASafeSpawnFreshWaterAndNearbyResources(StartingBiome biome)
        {
            const int seed = 6401;
            var options = new WorldCreationOptions(biome, StartingTime.Sunrise, false, true);
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, seed, options: options);
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = terrain.GenerateNewWorld();
            var p = settings.SpawnPosition;
            Assert.That(world.CreationOptions.Packed, Is.EqualTo(options.Packed));
            Assert.That(world.GetBlock(p + new BlockPosition(0, -1, 0)), Is.Not.EqualTo(BlockRegistry.Air));
            Assert.That(world.GetBlock(p), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.GetBlock(p + new BlockPosition(0, 1, 0)), Is.EqualTo(BlockRegistry.Air));
            var rules = BlockHarvestRuleSet.CreateDefault();
            int logs = 0, fiber = 0, water = 0;
            for (int x = 0; x < world.Bounds.Width; x++)
            for (int z = 0; z < world.Bounds.Depth; z++)
            {
                int dx = x - p.X, dz = z - p.Z;
                if (dx * dx + dz * dz > 96 * 96) continue;
                for (int y = 40; y < world.Bounds.Height; y++)
                {
                    var block = world.GetBlock(new BlockPosition(x, y, z));
                    if (block == BlockRegistry.Freshwater) water++;
                    if (dx * dx + dz * dz > 16 * 16 || block == BlockRegistry.Air) continue;
                    if (block == BlockRegistry.BranchwoodLog) logs++;
                    if (rules.TryGet(block, out var rule) && rule.Drop.ItemId == ItemId.ReedFiber)
                        fiber += rule.Drop.Count;
                }
            }
            Assert.That(water, Is.Positive);
            Assert.That(logs, Is.GreaterThanOrEqualTo(16));
            Assert.That(fiber, Is.GreaterThanOrEqualTo(12));
        }

        [Test]
        public void DisablingStoryLeavesWorkersAndWildlifeOnDuty()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, 6401,
                options: new WorldCreationOptions(StartingBiome.Pinewild, storyEnabled: false));
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = terrain.GenerateNewWorld();
            var sim = new NpcSimulation(world, BlockRegistry.Default, terrain.Sites, settings.SpawnPosition, new Daylight());
            sim.Advance(0, .125f, System.Array.Empty<NpcPlayer>());
            Assert.That(sim.Actors.Any(a => a.kind.Named()), Is.False);
            Assert.That(sim.Actors.Any(a => a.kind == NpcKind.Lamptender));
            Assert.That(sim.Actors.Any(a => a.kind.Worker() && a.kind != NpcKind.Lamptender));
            Assert.That(sim.Actors.Any(a => a.kind.Animal()));
        }
    }
}
