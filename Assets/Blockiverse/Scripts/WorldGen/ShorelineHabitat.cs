using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.WorldGen
{
    // Only natural banks use this pass. Player crops, gardens and built settlement ponds
    // retain their own planting and substrate rules.
    public static class ShorelineHabitat
    {
        static readonly BlockPosition Up = new(0, 1, 0);
        static readonly BlockPosition[] Directions =
        {
            new(1, 0, 0), new(0, 0, 1), new(-1, 0, 0), new(0, 0, -1)
        };

        // Measure from the support, not the plant. Reject underground water, steep banks
        // and diagonals blocked on both sides. A connected second step can turn a corner.
        public static bool Connected(VoxelWorld world, BlockPosition bank, BlockId water, bool streamed = false)
        {
            foreach (var step in Directions)
            {
                var mid = bank + step;
                if (!InBounds(mid)) continue;
                if (AtWater(mid)) return true;
                if (!SpawnVegetation.Natural(world.GetBlock(mid)) || !Open(mid + Up)) continue;
                foreach (var next in Directions)
                {
                    var end = mid + next;
                    if (end != bank && InBounds(end) && AtWater(end)) return true;
                }
            }
            return false;

            // Never depend on a neighbour column being loaded first in the streaming worker.
            bool InBounds(BlockPosition at) =>
                (!streamed || (at.X >> 4) == (bank.X >> 4) && (at.Z >> 4) == (bank.Z >> 4)) &&
                world.Contains(at) && at.Y > 0 && at.Y + 1 < world.Bounds.Height;
            bool Open(BlockPosition at)
            {
                var block = world.GetBlock(at);
                return block == B.Air || block == B.Reedgrass || block == B.SaltReed ||
                    block == B.MossCarpet || block == B.MeadowTuft || block == B.DrygrassTuft;
            }
            bool AtWater(BlockPosition at) =>
                world.GetBlock(at) == water && Open(at + Up) ||
                world.GetBlock(at) == B.Air && world.GetBlock(new BlockPosition(at.X, at.Y - 1, at.Z)) == water;
        }

        // One local maximum per neighbourhood, in seeded bands along the shore.
        // No ordering or neighbour reads are needed to reproduce spacing across seams.
        internal static bool ReedSite(int seed, int x, int z)
        {
            if (DeterministicHash.Hash(seed, x >> 3, 0, z >> 3, 5129) % 4u == 0) return false;
            uint rank = DeterministicHash.Hash(seed, x, 0, z, 5147);
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
                if ((i != 0 || j != 0) && rank <= DeterministicHash.Hash(seed, x + i, 0, z + j, 5147))
                    return false;
            return true;
        }

        internal static void Populate(VoxelWorld world, TerrainBiome biome, BlockPosition bank, bool streamed,
            bool afterSpawnChanges = false)
        {
            if (biome is not (TerrainBiome.Wetland or TerrainBiome.Dunes)) return;
            BlockId ground = world.GetBlock(bank);
            bool freshBank = biome == TerrainBiome.Wetland &&
                (ground == B.Rootsoil || ground == B.Claybed || afterSpawnChanges && ground == B.RiverSilt);
            if ((!freshBank && ground != B.PaleSand) || world.GetBlockState(bank) != BlockState.Default) return;
            var feet = bank + Up;
            if (!world.Contains(feet)) return;
            BlockId cover = world.GetBlock(feet);
            bool silt = freshBank && ground != B.Claybed;
            bool existingReed = afterSpawnChanges && (cover == B.Reedgrass || cover == B.SaltReed);
            bool reed = existingReed || cover == B.Air && ReedSite(world.Seed, bank.X, bank.Z);
            if (!silt && !reed) return;
            bool fresh = freshBank && (cover == B.Freshwater || Connected(world, bank, B.Freshwater, streamed));
            if (silt && fresh != (ground == B.RiverSilt))
                world.SetBlock(bank, fresh ? B.RiverSilt : B.Rootsoil, trackChange: afterSpawnChanges);
            if (!reed) return;
            // Preserve the counted hand-harvestable fibre if a new island cuts off a former bank.
            BlockId plant = fresh ? B.Reedgrass :
                Connected(world, bank, B.Brine, streamed) ? B.SaltReed :
                !existingReed ? B.Air : freshBank ? B.MeadowTuft : B.DrygrassTuft;
            if (plant != cover) world.SetBlock(feet, plant, trackChange: afterSpawnChanges);
        }
    }
}
