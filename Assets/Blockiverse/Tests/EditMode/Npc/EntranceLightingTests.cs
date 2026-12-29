using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class EntranceLightingTests
    {
        [TestCase(128, 6401)]
        [TestCase(256, 2718)]
        public void DoorLightingLeavesBothApproachLanesFreeForPassing(int size, int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(size, 128, size, 16, seed);
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = terrain.GenerateNewWorld();
            Assert.That(terrain.Sites.Entrances, Is.Not.Empty);
            foreach (var door in terrain.Sites.Entrances)
            for (int dz = -2; dz <= 2; dz++)
            for (int height = 0; height <= 1; height++)
            {
                var p = door + new BlockPosition(0, height, dz);
                Assert.That(world.GetBlock(p), Is.Not.EqualTo(BlockRegistry.Lantern),
                    $"Ground lamp blocks turning space at {p} by door {door}");
            }
        }
    }
}
