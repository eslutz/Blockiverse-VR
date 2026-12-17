using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;
using static Blockiverse.Survival.GardenCatalog;
using B = Blockiverse.Voxel.BlockRegistry;
using K = Blockiverse.Survival.GardenKind;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        // Seed once with the population, before any player modifications. A picked
        // mineral cannot reappear when a pond streams in or a player rejoins.
        void WildGardens()
        {
            if (sites.TryFind(WorldSites.Landing, out BlockPosition pier))
            {
                var corner = Offset(pier, -2, 0, 1);
                SetInPool(corner, 0, 0, K.Pebblewort);
                SetInPool(corner, 0, 2, K.AnchorCress);
                SetInPool(corner, 0, 3, K.LakePearl);
                SetInPool(corner, 0, 4, K.CandleThread);
                SetInPool(corner, 1, 0, K.BrookRibbon);
                SetInPool(corner, 2, 2, K.ButtonLily);
                SetInPool(corner, 3, 1, K.SiltFan);
                SetInPool(corner, 3, 3, K.Inkroot);
                SetInPool(corner, 1, 4, K.ColdstreamTassel);
                SetInPool(corner, 4, 4, K.CaveNeedle);
                SetInPool(corner, 4, 3, K.BluewaterMoss);
                SetInPool(corner, 5, 2, K.Pearlwort);
                // The bank beside the first cutting is left bare for Tess's lesson.
            }
            if (sites.TryFind(WorldSites.Dock, out BlockPosition wharf))
            {
                var corner = Offset(wharf, 1, 0, -2);
                SetInPool(corner, 0, 0, K.SaltButtons);
                SetInPool(corner, 0, 1, K.BrineLace);
                SetInPool(corner, 1, 1, K.ScarletBrinebrush);
                SetInPool(corner, 1, 2, K.GlassleafEelgrass);
                SetInPool(corner, 2, 1, K.MirrorFan);
                SetInPool(corner, 2, 2, K.TideKelp);
                SetInPool(corner, 3, 3, K.CrownBladderweed);
            }

            foreach (var c in sites.Pools)
            {
                bool salt = At(world, Up(c, -1)) == B.Brine;
                if (salt)
                {
                    SowWild(Offset(c, -5, -1, -1), K.Brushbean);
                    SetInPool(c, 4, 0, K.SaltButtons);
                    SetInPool(c, 0, -4, K.BrineLace);
                    SetInPool(c, -2, 2, K.ScarletBrinebrush);
                    SetInPool(c, 2, 0, K.GlassleafEelgrass);
                    SetInPool(c, -2, -2, K.MirrorFan);
                    SetInPool(c, 1, -2, K.TideKelp);
                    SetInPool(c, 1, 0, K.CrownBladderweed);
                    SetInPool(c, 0, 2, K.TideKelp);
                }
                else
                {
                    SetInPool(c, 4, 1, K.Pebblewort);
                    SetInPool(c, 3, 2, K.AnchorCress);
                    SetInPool(c, 2, 2, K.LakePearl);
                    SetInPool(c, 2, 3, K.CandleThread);
                    SetInPool(c, -1, 4, K.BrookRibbon);
                    SetInPool(c, -2, 3, K.ButtonLily);
                    SetInPool(c, 1, 3, K.SiltFan);
                    SetInPool(c, -1, -2, K.Inkroot);
                    SetInPool(c, -3, 1, K.ColdstreamTassel);
                    SetInPool(c, 0, -2, K.CaveNeedle);
                    SetInPool(c, -2, -2, K.BluewaterMoss);
                    SetInPool(c, -3, -2, K.Pearlwort);
                    SowWild(Offset(c, 0, -1, -5), K.DeeplampCap);
                    SowWild(Offset(c, -5, -1, 0), K.RidgeMica);
                    SowWild(Offset(c, -5, -1, 1), K.Windglass);
                    SowWild(Offset(c, -4, -1, -4), K.RimeTurnip);
                    SowWild(Offset(c, 5, -1, -1), K.Loomflax);
                    SowWild(Offset(c, 5, -1, 0), K.Copperroot);
                    SowWild(Offset(c, 5, -1, 1), K.GoldcapSquash);
                }
                SowWild(Offset(c, -1, -1, 5), K.PottersOchre);
            }

            // Natural stock is scattered outside the teaching beds. Sample
            // terrain columns once, rather than scanning while a player walks.
            if (!sites.TryFind(WorldSites.Village, out _)) return;
            int[] copies = new int[256];
            for (int i = 0; i < 6000 && beds.Count < 360; i++)
            {
                int x = (int)(DeterministicHash.Hash(world.Seed, i, 0, 0, 1568) % world.Bounds.Width);
                int z = (int)(DeterministicHash.Hash(world.Seed, i, 0, 0, 1569) % world.Bounds.Depth);
                var floor = new BlockPosition(x, sites.SurfaceY(x, z), z);
                if (!world.Bounds.Contains(Up(floor)) || sites.InSettlement(floor, 3) || Distance2(floor, spawn) < 100) continue;
                var biome = (TerrainBiome)biomes.BiomeIndexAt(x, z);
                var block = At(world, floor);
                var water = At(world, Up(floor));
                K candidate = K.None;
                if (water == B.Freshwater)
                {
                    if (block == B.ShingleGravel) candidate = i % 3 == 0 ? K.LakePearl : K.AnchorCress;
                    if (block == B.RiverSilt || block == B.Claybed)
                        candidate = biome == TerrainBiome.Tundra ? K.ColdstreamTassel : i % 2 == 0 ? K.BrookRibbon : K.SiltFan;
                }
                if (water == B.Brine && block == B.PaleSand) candidate = i % 3 == 0 ? K.GlassleafEelgrass : K.BrineLace;
                if (water == B.Air)
                {
                    if (block == B.Claybed && biome is TerrainBiome.Wetland or TerrainBiome.Drybrush)
                        candidate = K.PottersOchre;
                    else if (block == B.WarmGranite && biome == TerrainBiome.Highlands)
                        candidate = i % 3 == 0 ? K.Windglass : K.RidgeMica;
                    else if (block == B.Graystone && biome is TerrainBiome.Drybrush or TerrainBiome.Highlands)
                        candidate = K.Windglass;
                    else if (NaturalSoil(block))
                        candidate = biome switch
                        {
                            TerrainBiome.Meadow => i % 3 == 0 ? K.Loomflax : K.Copperroot,
                            TerrainBiome.Wetland => K.GoldcapSquash,
                            TerrainBiome.Pinewild => K.Loomflax,
                            TerrainBiome.Tundra or TerrainBiome.Highlands => K.RimeTurnip,
                            TerrainBiome.Drybrush => K.Brushbean,
                            _ => K.None
                        };
                }
                if (candidate == K.None || copies[(int)candidate] >= 16 || !SowWild(floor, candidate)) continue;
                copies[(int)candidate]++;
            }

            void SetInPool(BlockPosition top, int dx, int dz, K kind)
            {
                var p = Offset(top, dx, -1, dz);
                for (int n = 0; n < MaxDepth && FluidBlocks.IsFluid(At(world, p)); n++) p = Up(p, -1);
                SowWild(p, kind);
            }
        }

        bool SowWild(BlockPosition floor, K kind)
        {
            if (beds.ContainsKey(floor)) return false;
            var d = Get(kind);
            // The stand is already mature when first encountered. New growth
            // checks use actual light at the next interval, including the clock.
            if (!Suitable(world, floor, d, d.MinLight, true)) return false;
            Insert(new GardenPlot { x = floor.X, y = floor.Y, z = floor.Z, kind = kind, wild = true, stage = Mature });
            return true;
        }
    }
}
