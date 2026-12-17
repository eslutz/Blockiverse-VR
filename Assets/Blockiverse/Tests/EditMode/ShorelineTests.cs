using System;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class ShorelineTests
    {
        [Test]
        public void GradingASettlementBesideDeepWaterKeepsTheShoreSubmerged()
        {
            const int sea = WorldConstants.SeaLevel;
            int shores = 0;
            foreach (int seed in new[] { 6401, 6402, 8675309, 54782, -1762919493, 613287549, 12, 671 })
            {
                var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, seed);
                var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
                var world = terrain.GenerateNewWorld();
                foreach (var site in terrain.Sites.Landmarks)
                {
                    if (site.Underground || site.Feet.Y != sea + 1 ||
                        !(site.IsSettlement || site.Id == WorldSites.Kiln)) continue;
                    int ring = site.Radius + 2;
                    for (int dx = -ring; dx <= ring; dx++)
                    for (int dz = -ring; dz <= ring; dz++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
                        int x = site.Feet.X + dx, z = site.Feet.Z + dz;
                        if (terrain.Sites.SurfaceY(x, z) >= sea - 2) continue;
                        var top = new BlockPosition(x, sea - 1, z);
                        // The trail may replace water with a bridge support.
                        // Clearing it to air creates an open slit to the bed.
                        Assert.That(world.GetBlock(top), Is.Not.EqualTo(BlockRegistry.Air),
                            $"Seed {seed} left a dry patch beside {site.Id} at {top}");
                        if (FluidBlocks.IsFluid(world.GetBlock(top))) shores++;
                    }
                }
            }
            Assert.That(shores, Is.GreaterThan(0), "The seeds must exercise submerged settlement edges.");
        }
    }
}
