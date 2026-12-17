using System;
using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.WorldGen
{
    // Small seed-owned pools where deep brine, spring heads and rock overhangs
    // can exist even in a compact world. No player edits or save-time regrading.
    static class PondLayout
    {
        internal struct BankVeins
        {
            public ResourceVeinTuning? Copper, Niter;
        }

        public static void Place(VoxelWorld world, WorldGenerationSettings settings, WorldSites sites,
            TerrainBiome[] biomes, BankVeins veins)
        {
            int width = world.Bounds.Width, depth = world.Bounds.Depth;
            if (Math.Min(width, depth) < 128 || world.Bounds.Height < WorldConstants.SeaLevel + 10) return;

            int count = Math.Clamp(width * depth / 12288, 3, 12);
            for (int n = 0; n < count; n++)
            {
                bool salt = n % 3 == 1, alpine = n % 3 == 2;
                int bestScore = int.MaxValue;
                BlockPosition chosen = default;
                // Probe a sparse grid, preferring the intended biome, level banks
                // and existing water. Sites cannot overlap roads, spawn or ruins.
                for (int z = 8 + n % 4; z < depth - 8; z += 6)
                for (int x = 8 + n * 3 % 4; x < width - 8; x += 6)
                {
                    if (Math.Abs(x - settings.SpawnPosition.X) < 23 && Math.Abs(z - settings.SpawnPosition.Z) < 23) continue;
                    int y = Math.Max(WorldConstants.SeaLevel, sites.SurfaceY(x, z) + 1);
                    if (y + 6 >= world.Bounds.Height || y < 12) continue;
                    var biome = biomes[x + z * width];
                    int score = salt ? (biome == TerrainBiome.Dunes ? 0 : biome == TerrainBiome.Drybrush ? 48 : 128) :
                        alpine ? (biome == TerrainBiome.Tundra ? 0 : biome == TerrainBiome.Highlands ? 48 : 128) :
                        (biome == TerrainBiome.Wetland ? 0 : biome == TerrainBiome.Meadow ? 48 : 128);
                    score += (int)(DeterministicHash.Hash(world.Seed, x, n, z, 8132) % 29);
                    if (score >= bestScore) continue;
                    bool blocked = false;
                    foreach (var site in sites.Landmarks)
                        if ((!site.Underground || site.Feet.Y >= y - 10) && site.Contains(x, z, 7)) { blocked = true; break; }
                    if (blocked) continue;
                    foreach (var pool in sites.Pools)
                        if (Math.Abs(x - pool.X) < 17 && Math.Abs(z - pool.Z) < 17) { blocked = true; break; }
                    if (blocked) continue;
                    for (int i = -6; i <= 6 && !blocked; i++)
                    for (int j = -6; j <= 6; j++)
                    {
                        if (sites.OnTrail(x + i, z + j)) { blocked = true; break; }
                        int surface = Math.Max(WorldConstants.SeaLevel - 1, sites.SurfaceY(x + i, z + j));
                        if (i % 3 != 0 || j % 3 != 0) continue;
                        score += Math.Abs(y - 1 - surface);
                        if (score >= bestScore) { blocked = true; break; }
                    }
                    if (blocked) continue;
                    bestScore = score;
                    chosen = new BlockPosition(x, y, z);
                }
                if (bestScore == int.MaxValue) continue;
                sites.RecordPool(chosen);
                Shape(world, sites, chosen, salt, alpine, veins);
            }
        }

        static void Shape(VoxelWorld w, WorldSites sites, BlockPosition c, bool salt, bool alpine,
            BankVeins veins)
        {
            BlockId bank = salt ? B.PaleSand : alpine ? B.SnowcapTurf : B.LooseLoam;
            for (int i = -6; i <= 6; i++)
            for (int j = -6; j <= 6; j++)
            {
                int x = c.X + i, z = c.Z + j;
                int radius = i * i + j * j;
                int roll = (int)(DeterministicHash.Hash(w.Seed, x, c.Y, z, 8134) % 7);
                if (radius > 36 + roll) continue;
                void Put(int dy, BlockId b)
                {
                    var p = new BlockPosition(x, c.Y + dy, z);
                    if (w.Bounds.Contains(p)) w.SetBlock(p, b, trackChange: false);
                }

                int surface = sites.SurfaceY(x, z);
                int top = Math.Min(w.Bounds.Height - c.Y - 1, Math.Max(5, surface - c.Y + 6));
                for (int h = 0; h <= top; h++) Put(h, B.Air);
                if (radius >= 25 || radius > 21 + roll)
                {
                    for (int h = -7; h < -1; h++) Put(h, alpine ? B.WarmGranite : B.Graystone);
                    // The natural rock below sea level may end below the ore
                    // band. A low island can still support a seam in this bank.
                    var deposit = i >= 2 ? veins.Copper : salt && i <= -2 ? veins.Niter : null;
                    if (deposit is ResourceVeinTuning vein)
                    {
                        int seam = roll < 3 ? -5 : -6;
                        if (c.Y + seam >= vein.MinY && c.Y + seam <= vein.MaxY)
                            Put(seam, vein.ResourceBlock);
                    }
                    Put(-1, bank);
                    if (salt && i == -5 && j == -1) Put(-1, B.DryTurf);
                    if (i < -3 && alpine) Put(-1, B.WarmGranite);
                    if (j == 5 && !alpine) Put(-1, B.Claybed);
                    // Some compact seeds have no wetland or meadow. Leave a
                    // short gravel strand on the open bank of each pool, clear
                    // of the stock beds, and washed-up material across the water.
                    if (i >= 3 && Math.Abs(j) >= 2 && (radius <= 29 || roll == 0))
                    {
                        Put(-1, B.ShingleGravel);
                        Put(0, B.FlintyShingle);
                    }
                    if (i == 2 && Math.Abs(j) == 5 || i == 6 && j == 0)
                        Put(0, B.SurfacePebbles);
                    if (!alpine && !salt && i == -5 && (j == -2 || j == -3))
                        Put(0, B.Berrybush_S5);
                    if (i <= -3 && j >= 2 && radius <= 36)
                    {
                        if (alpine) Put(-1, B.Snowpack);
                        else Put(0, salt ? B.ShellgritBed : B.ResinKnot);
                    }
                    if (j < -3 && i >= -3 && i <= 1 && !salt)
                    {
                        Put(-1, B.WhiteLimestone);
                        if (i <= -2 || i == 1)
                            for (int h = 0; h < 3; h++) Put(h, B.WhiteLimestone);
                    }
                    continue;
                }

                int depth = radius >= 16 ? 1 : radius >= 9 ? 2 : radius >= 5 ? 3 : radius >= 2 ? 4 : salt ? 5 : 3;
                BlockId floor = salt ? radius >= 16 && i > 0 ? B.ShingleGravel :
                    i < -1 && j < 0 ? B.WhiteLimestone : i < -1 && j >= 1 ? B.Claybed : B.PaleSand :
                    i < -1 && j < 0 ? B.WhiteLimestone : j < -1 && i >= 0 ? B.DarkSlate :
                    i > 1 && j > 0 ? B.ShingleGravel : i > 0 && j < 0 ? B.Graystone : B.RiverSilt;
                for (int h = -7; h < -1 - depth; h++) Put(h, B.Graystone);
                Put(-1 - depth, floor);
                for (int h = -depth; h < 0; h++) Put(h, salt ? B.Brine : B.Freshwater);
            }

            // A lip of stone gives the shaded plants a real place to grow.
            for (int i = -3; i <= 1; i++)
            for (int j = -5; j <= -2; j++)
            {
                if (j == -2 && i == 1) continue;
                var p = new BlockPosition(c.X + i, c.Y + 3, c.Z + j);
                w.SetBlock(p, salt ? B.WarmGranite : B.WhiteLimestone, trackChange: false);
                if (j == -5 && (i == -2 || i == 1))
                    for (int h = 0; h < 3; h++)
                        w.SetBlock(new BlockPosition(p.X, c.Y + h, p.Z), salt ? B.WarmGranite : B.WhiteLimestone, trackChange: false);
            }
        }
    }
}
