using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class WeatherExposureEditModeTests
    {
        static readonly BlockPosition Head = new(8, 3, 8);
        static readonly BlockPosition Roof = new(8, 6, 8);
        VoxelWorld world;

        [SetUp]
        public void CreateWorld()
        {
            var settings = new WorldGenerationSettings(16, 16, 16, 4, 7, 1, Head);
            world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
        }

        WeatherExposure Sample() => WeatherExposure.Sample(world, Head);

        [Test]
        public void HearingUnderEavesDiffersFromAnEnclosedRoom()
        {
            world.SetBlock(Roof, BlockRegistry.WorkPlank);
            Assert.That(Sample().AudibleOpening(world, Head), Is.EqualTo(1f).Within(.001f));
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                if (x != 0 || z != 0)
                    world.SetBlock(new BlockPosition(8 + x, 3, 8 + z), BlockRegistry.Graystone);
            Assert.That(Sample().AudibleOpening(world, Head), Is.Zero);
            world.SetBlock(new BlockPosition(8, 3, 9), BlockRegistry.Air);
            Assert.That(Sample().AudibleOpening(world, Head), Is.InRange(.5f, .9f));
            Assert.That(SpatialSoundObstruction.Barrier(BlockRegistry.Leafmoss),
                Is.LessThan(SpatialSoundObstruction.Barrier(BlockRegistry.Graystone)));
        }

        [TestCase(FluidFamily.Freshwater)]
        [TestCase(FluidFamily.Brine)]
        public void RainMeetsTheLiveSlopeInsteadOfTheTopOfAFlowCell(FluidFamily family)
        {
            var cell = Head;
            var levels = new System.Collections.Generic.Dictionary<BlockPosition, int> { [cell] = 1 };
            world.BindFlowLevels(levels);
            world.SetBlock(cell, FluidBlocks.FlowOf(family));
            world.SetBlock(new BlockPosition(cell.X + 1, cell.Y, cell.Z), FluidBlocks.SourceOf(family));
            var sky = new VoxelSkyLightMap(world, BlockRegistry.Default);
            world.BlockChanged += change => sky.ApplyChange(change, out _, out _);
            float x = cell.X + .1f, z = cell.Z + .5f;
            float surface = FluidSurface.WorldY(world, cell, x, z);
            Assert.That(surface, Is.LessThan(cell.Y + .5f));
            Assert.That(sky.StopsPrecipitation(x, surface + .01f, z), Is.False);
            Assert.That(sky.StopsPrecipitation(x, surface - .01f, z), Is.True);
            Assert.That(sky.StopsPrecipitation(cell.X + .9f, surface + .01f, z), Is.True);
            world.SetBlock(Roof, BlockRegistry.ClearpaneGlass);
            Assert.That(sky.StopsPrecipitation(x, surface + .01f, z), Is.True);
            world.SetBlock(Roof, BlockRegistry.Air);
            Assert.That(sky.StopsPrecipitation(x, surface + .01f, z), Is.False);
            levels[cell] = FluidBlocks.FlowDistance(family) - 1;
            world.NotifyFlowLevelChanged(cell);
            Assert.That(sky.StopsPrecipitation(x, surface + .01f, z), Is.True);
        }

        [Test]
        public void ExposureRespondsToRealCoverAndAnOpenSideOfACave()
        {
            Assert.That(Sample().IsOpen, Is.True);
            foreach (var cover in new[] { BlockRegistry.ClearpaneGlass, BlockRegistry.Frostglass, BlockRegistry.Leafmoss })
            {
                world.SetBlock(Roof, cover);
                Assert.That(Sample().Shelter, Is.EqualTo(WeatherShelter.Canopy));
            }
            var canopy = Sample();
            world.SetBlock(Roof, BlockRegistry.WorkPlank);
            var roof = Sample();
            Assert.That(roof.Shelter, Is.EqualTo(WeatherShelter.Roof));
            Assert.That(roof.IsCave, Is.False);
            Assert.That(roof.OutdoorVolume, Is.InRange(.01f, canopy.OutdoorVolume));
            Assert.That(roof.OutdoorCutoffHz, Is.LessThan(canopy.OutdoorCutoffHz));

            world.SetBlock(new BlockPosition(8, 7, 8), BlockRegistry.Graystone);
            world.SetBlock(new BlockPosition(8, 8, 8), BlockRegistry.Graystone);
            Assert.That(Sample().Shelter, Is.EqualTo(WeatherShelter.CaveMouth));
            Assert.That(Sample().OutdoorVolume, Is.LessThan(roof.OutdoorVolume));

            for (int x = 4; x <= 12; x++)
            for (int z = 4; z <= 12; z++)
                world.SetBlock(new BlockPosition(x, 6, z), BlockRegistry.Graystone);
            Assert.That(Sample().Shelter, Is.EqualTo(WeatherShelter.Underground));
            Assert.That(Sample().IsCave, Is.True);
            Assert.That(Sample().OutdoorVolume, Is.Zero);
            Assert.That(Sample().FogScale, Is.LessThan(.1f));

            world.SetBlock(Roof, BlockRegistry.Air);
            world.SetBlock(new BlockPosition(8, 7, 8), BlockRegistry.Air);
            world.SetBlock(new BlockPosition(8, 8, 8), BlockRegistry.Air);
            Assert.That(Sample().IsOpen, Is.True);
        }

        [Test]
        public void GlassBeneathACeilingDoesNotLeakOutdoorWeatherIntoACellar()
        {
            world.SetBlock(Roof, BlockRegistry.ClearpaneGlass);
            world.SetBlock(new BlockPosition(8, 7, 8), BlockRegistry.Leafmoss);
            Assert.That(Sample().Shelter, Is.EqualTo(WeatherShelter.Canopy));

            var firstSolid = new BlockPosition(8, 9, 8);
            world.SetBlock(firstSolid, BlockRegistry.WorkPlank);
            Assert.That(Sample().Shelter, Is.EqualTo(WeatherShelter.Roof));

            for (int y = 9; y < 12; y++)
            for (int x = 4; x <= 12; x++)
            for (int z = 4; z <= 12; z++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone);
            Assert.That(Sample().Shelter, Is.EqualTo(WeatherShelter.Underground));
            Assert.That(Sample().OutdoorVolume, Is.Zero);

            for (int y = 9; y < 12; y++)
                world.SetBlock(new BlockPosition(8, y, 8), BlockRegistry.Air);
            Assert.That(Sample().Shelter, Is.EqualTo(WeatherShelter.Canopy));
        }

        [Test]
        public void FluidsAtTheHeadSuppressOutdoorLoopsEvenBelowACanopy()
        {
            world.SetBlock(Roof, BlockRegistry.Leafmoss);
            foreach (var family in new[] { FluidFamily.Freshwater, FluidFamily.Brine, FluidFamily.Emberflow })
            foreach (var fluid in new[] { FluidBlocks.SourceOf(family), FluidBlocks.FlowOf(family) })
            {
                world.SetBlock(Head, fluid);
                Assert.That(Sample().IsSubmerged, Is.True);
                Assert.That(Sample().OutdoorVolume, Is.Zero);
            }
        }

        [TestCase(30f, true, PrecipitationKind.None, .1f, ThermalEffect.WarmDust)]
        [TestCase(30f, false, PrecipitationKind.None, .1f, ThermalEffect.None)]
        [TestCase(36f, true, PrecipitationKind.None, .8f, ThermalEffect.None)]
        [TestCase(36f, true, PrecipitationKind.Rain, .1f, ThermalEffect.None)]
        [TestCase(15f, true, PrecipitationKind.None, .3f, ThermalEffect.None)]
        [TestCase(2f, false, PrecipitationKind.None, .2f, ThermalEffect.ColdBreath)]
        [TestCase(-10f, true, PrecipitationKind.Snow, .9f, ThermalEffect.ColdBreath)]
        public void TemperatureCuesTrackAirAndSunlight(float degrees, bool day, PrecipitationKind precip,
            float clouds, ThermalEffect expected)
        {
            var conditions = new EnvironmentState { Temperature = degrees, Precipitation = precip, CloudCoverage = clouds };
            Assert.That(BlockiverseLocalAtmosphere.SelectTemperatureEffect(conditions, Sample(), day), Is.EqualTo(expected));
            world.SetBlock(Roof, BlockRegistry.WorkPlank);
            Assert.That(BlockiverseLocalAtmosphere.SelectTemperatureEffect(conditions, Sample(), day), Is.EqualTo(ThermalEffect.None));
        }

        [Test]
        public void ColdNightsSilenceInsectsAndDryBiomesAreQuieterThanWetlands()
        {
            Assert.That(WeatherFeedbackController.WildlifeLevel(TerrainBiome.Wetland, 2f, false), Is.Zero);
            float wet = WeatherFeedbackController.WildlifeLevel(TerrainBiome.Wetland, 20f, false);
            float dry = WeatherFeedbackController.WildlifeLevel(TerrainBiome.Dunes, 20f, false);
            Assert.That(dry, Is.GreaterThan(0f).And.LessThan(wet / 4f));
            Assert.That(WeatherFeedbackController.WildlifeLevel(TerrainBiome.Meadow, 20f, true),
                Is.GreaterThan(WeatherFeedbackController.WildlifeLevel(TerrainBiome.Tundra, -10f, true)));
        }

        [Test]
        public void StarsFadeBeforeDaylightAndUnderClouds()
        {
            Assert.That(SkyGradientSolver.StarVisibility(.25f, .1f), Is.Zero);
            Assert.That(SkyGradientSolver.StarVisibility(.75f, .1f), Is.EqualTo(1f));
            Assert.That(SkyGradientSolver.StarVisibility(.75f, .45f), Is.InRange(.01f, .5f));
            Assert.That(SkyGradientSolver.StarVisibility(.75f, .55f), Is.Zero);
            Assert.That(SkyGradientSolver.StarVisibility(.75f, 1f), Is.Zero);
            float last = 0f;
            for (int i = 0; i <= 100; i++)
            {
                float now = SkyGradientSolver.StarVisibility(.5f + i * .001f, .1f);
                Assert.That(now - last, Is.InRange(-.0001f, .08f));
                last = now;
            }
        }

        [Test]
        public void CrowdedLightsCannotSilenceExposedSourcesAcrossACellBoundary()
        {
            var host = new GameObject("Crowded fire scene");
            try
            {
                var eye = new Vector3(4.8f, 3f, 4.5f);
                host.transform.position = eye;
                var registry = BlockRegistry.CreateDefault();
                for (int x = 2; x <= 6; x++)
                    for (int z = 2; z <= 6; z++)
                        if (x != 4 || z != 4)
                            world.SetBlock(new BlockPosition(x, 2, z), BlockRegistry.LumenLamp, trackChange: false);

                var camp = new BlockPosition(13, 2, 4);
                var wick = new BlockPosition(8, 2, 4);
                var flow = new BlockPosition(4, 2, 11);
                world.SetBlock(camp, BlockRegistry.Campfire);
                world.SetBlock(wick, BlockRegistry.Glowwick);
                world.SetBlock(flow, BlockRegistry.EmberflowFlow);
                var manager = host.AddComponent<GlowwickLightManager>();
                manager.Configure(world, registry);
                Assert.That(manager.ActiveLightCount, Is.EqualTo(GlowwickLightManager.MaxRuntimePointLights));
                Assert.That(manager.ActiveEmitterCount, Is.EqualTo(27));
                Assert.That(manager.TryGetLight(camp, out _), Is.False,
                    "The fixture needs a fire outside the light budget.");

                manager.FindHeatSources(eye, out var fire, out var torch, out var molten);
                Assert.That(fire, Is.EqualTo(new Vector3(13.5f, 2.17f, 4.5f)));
                Assert.That(torch, Is.EqualTo(new Vector3(8.5f, 2.77f, 4.5f)));
                Assert.That(molten, Is.EqualTo(new Vector3(4.5f, 3.02f, 11.5f)));
                manager.FindHeatSources(new Vector3(.5f, 3f, .5f), out fire, out torch, out molten);
                Assert.That(fire.HasValue || torch.HasValue || molten.HasValue, Is.False,
                    "The cell query must still honor each sound radius.");

                var lid = new BlockPosition(13, 3, 4);
                world.SetBlock(lid, BlockRegistry.Graystone);
                world.SetBlock(wick, BlockRegistry.Air);
                world.SetBlock(flow, BlockRegistry.LumenLamp);
                manager.FindHeatSources(eye, out fire, out torch, out molten);
                Assert.That(fire.HasValue || torch.HasValue || molten.HasValue, Is.False);
                world.SetBlock(lid, BlockRegistry.Air);
                world.SetBlock(wick, BlockRegistry.SparkFlare);
                manager.FindHeatSources(eye, out fire, out torch, out molten);
                Assert.That(fire.HasValue && torch.HasValue && !molten.HasValue, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void OnlyNearbyUncoveredFlamesAreSelectedAndFollowEdits()
        {
            var host = new GameObject("Fire selection");
            try
            {
                var manager = host.AddComponent<GlowwickLightManager>();
                manager.Configure(world, BlockRegistry.CreateDefault());
                var near = new BlockPosition(8, 1, 9);
                var far = new BlockPosition(8, 1, 13);
                var torch = new BlockPosition(6, 1, 8);
                var eye = new Vector3(8.5f, 2.6f, 8.5f);
                world.SetBlock(near, BlockRegistry.Campfire);
                world.SetBlock(far, BlockRegistry.Campfire);
                world.SetBlock(torch, BlockRegistry.Glowwick);
                world.SetBlock(new BlockPosition(8, 1, 8), BlockRegistry.Emberflow);
                manager.FindHeatSources(eye, out var fire, out var wick, out var molten);
                Assert.That(molten.Value, Is.EqualTo(new Vector3(8.5f, 2.02f, 8.5f)));
                world.SetBlock(new BlockPosition(8, 2, 8), BlockRegistry.Graystone);
                Assert.That(fire.Value, Is.EqualTo(new Vector3(8.5f, 1.17f, 9.5f)));
                Assert.That(wick.Value, Is.EqualTo(new Vector3(6.5f, 1.77f, 8.5f)));
                world.SetBlock(new BlockPosition(8, 2, 9), BlockRegistry.Graystone);
                world.SetBlock(torch, BlockRegistry.Air);
                manager.FindHeatSources(eye, out fire, out wick, out molten);
                Assert.That(molten, Is.Null, "Buried molten cells are silent.");
                Assert.That(fire.Value.z, Is.EqualTo(13.5f));
                Assert.That(wick, Is.Null);
                world.SetBlock(far, BlockRegistry.Air);
                manager.FindHeatSources(eye, out fire, out wick, out molten);
                Assert.That(molten, Is.Null, "Buried molten cells are silent.");
                Assert.That(fire, Is.Null);
                Assert.That(wick, Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }
    }
}
