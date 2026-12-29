using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;
using I = Blockiverse.Survival.ItemId;

namespace Blockiverse.Survival
{
    public enum GardenKind : byte
    {
        None, Copperroot, Brushbean, GoldcapSquash, Loomflax, RimeTurnip, DeeplampCap,
        BrookRibbon, Pebblewort, BrineLace, TideKelp, AnchorCress, ButtonLily, BluewaterMoss,
        GlassleafEelgrass, SaltButtons, MirrorFan, Pearlwort, SiltFan, ColdstreamTassel, Inkroot,
        CaveNeedle, CrownBladderweed, CandleThread, ScarletBrinebrush,
        LakePearl, PottersOchre, RidgeMica, Windglass, PlantingPeg, WaterproofStakeLamp, NetFloat,
        RouteBoard, PearlInlay, MirrorInlay, WindglassInlay, PaintedTile, GlazedTile, CandleTrim,
        TasselTrim, VioletInk, CaveDye, ScarletDye, FrostDye
    }

    public enum GardenGroup : byte { Soil, Cave, Freshwater, Brine, Deposit, Decoration }

    public readonly struct GardenDefinition
    {
        public readonly GardenKind Kind;
        public readonly GardenGroup Group;
        public readonly ItemId Stock, Product;
        public readonly int MinDepth, MaxDepth, MinLight, MaxLight, Height;
        public readonly BlockId Anchor, Alternate;
        public readonly bool Regrows;
        public readonly HarvestToolKind Tool;
        public readonly int Tier;
        public readonly uint Tint;

        public bool Aquatic => Group is GardenGroup.Freshwater or GardenGroup.Brine;
        public bool Plant => Aquatic || Group is GardenGroup.Soil or GardenGroup.Cave;
        public bool Decoration => Group == GardenGroup.Decoration;

        public GardenDefinition(GardenKind kind, GardenGroup group, ItemId stock, ItemId product, uint tint,
            int minLight = 0, int maxLight = 15, BlockId anchor = default, BlockId alternate = default,
            int minDepth = 0, int maxDepth = 0, int height = 1, bool regrows = false,
            HarvestToolKind tool = HarvestToolKind.Hand, int tier = 0)
        {
            Kind = kind;
            Group = group;
            Stock = stock;
            Product = product;
            Tint = tint;
            Anchor = anchor;
            Alternate = alternate;
            MinLight = minLight;
            MaxLight = maxLight;
            MinDepth = minDepth;
            MaxDepth = maxDepth;
            Height = height;
            Regrows = regrows;
            Tool = tool;
            Tier = tier;
        }

        public bool Matches(BlockId floor) => floor == Anchor || Alternate != B.Air && floor == Alternate;
    }

    // The substrate owns the bed. A submerged plant never replaces a water voxel.
    public static class GardenCatalog
    {
        public const int Mature = 3;
        public const int MaxDepth = 7;
        public const int MaxBeds = 1024;
        public const int MaxVisible = 88;
        static readonly Dictionary<GardenKind, GardenDefinition> byKind = new();
        static readonly Dictionary<ItemId, GardenKind> byStock = new();
        static readonly List<GardenDefinition> list = new();
        public static IReadOnlyList<GardenDefinition> All => list;
        public static bool Known(GardenKind kind) => byKind.ContainsKey(kind);
        public static GardenDefinition Get(GardenKind kind) => byKind[kind];
        public static bool TryStock(ItemId id, out GardenKind kind) => byStock.TryGetValue(id, out kind);
        public static bool Special(ItemId id) => id == I.GardenCompost || id == I.GardenKit || byStock.ContainsKey(id);

        static void Register(GardenDefinition def)
        {
            byKind.Add(def.Kind, def);
            list.Add(def);
            if (def.Group != GardenGroup.Deposit) byStock.Add(def.Stock, def.Kind);
        }

        static void Decor(GardenKind kind, ItemId item, uint tint) =>
            Register(new GardenDefinition(kind, GardenGroup.Decoration, item, item, tint));

        static GardenCatalog()
        {
            Register(new(GardenKind.Copperroot, GardenGroup.Soil, I.CopperrootSeed, I.Copperroot, 0xd36835, 8, 15, B.TendedSoil, tool: HarvestToolKind.Spade));
            Register(new(GardenKind.Brushbean, GardenGroup.Soil, I.BrushbeanSeed, I.Brushbean, 0x6a9c43, 10, 15, B.TendedSoil, regrows: true));
            Register(new(GardenKind.GoldcapSquash, GardenGroup.Soil, I.GoldcapSeed, I.GoldcapSquash, 0xf9ad19, 10, 15, B.TendedSoil));
            Register(new(GardenKind.Loomflax, GardenGroup.Soil, I.LoomflaxSeed, I.Loomflax, 0x577cce, 8, 15, B.TendedSoil, tool: HarvestToolKind.Sickle));
            Register(new(GardenKind.RimeTurnip, GardenGroup.Soil, I.RimeTurnipSeed, I.RimeTurnip, 0xc6a2e7, 7, 15, B.TendedSoil, tool: HarvestToolKind.Spade));
            Register(new(GardenKind.DeeplampCap, GardenGroup.Cave, I.CapSporePatch, I.DeeplampCap, 0xf49241, 0, ShadeLimits.DeeplampCap, B.WhiteLimestone, regrows: true));

            Register(new(GardenKind.BrookRibbon, GardenGroup.Freshwater, I.BrookRibbon, I.BrookRibbonReed, 0x409e66,
                7, 15, B.RiverSilt, B.Claybed, 1, 3, 1, regrows: true));
            Register(new(GardenKind.Pebblewort, GardenGroup.Freshwater, I.Pebblewort, I.PebblewortLeaves, 0xc95446,
                6, 15, B.ShingleGravel, default, 1, 3, 1, regrows: false));
            Register(new(GardenKind.BrineLace, GardenGroup.Brine, I.BrineLace, I.BrineLaceFrond, 0xe5a537,
                7, 15, B.PaleSand, default, 1, 3, 1, regrows: true));
            Register(new(GardenKind.TideKelp, GardenGroup.Brine, I.TideKelp, I.TideKelpBlade, 0x739447,
                6, 15, B.PaleSand, B.ShingleGravel, 2, 6, 2, regrows: true));
            Register(new(GardenKind.AnchorCress, GardenGroup.Freshwater, I.AnchorCress, I.AnchorCressClipping, 0xacdb53,
                8, 15, B.ShingleGravel, default, 1, 2, 1, regrows: true));
            Register(new(GardenKind.ButtonLily, GardenGroup.Freshwater, I.ButtonLily, I.ButtonLilyBud, 0xffc351,
                9, 15, B.RiverSilt, default, 1, 2, 1, regrows: true));
            Register(new(GardenKind.BluewaterMoss, GardenGroup.Freshwater, I.BluewaterMoss, I.BluewaterMossMat, 0x2cbea6,
                4, ShadeLimits.BluewaterMoss, B.Graystone, B.WhiteLimestone, 2, 5, 1, regrows: true));
            Register(new(GardenKind.GlassleafEelgrass, GardenGroup.Brine, I.GlassleafEelgrass, I.GlassleafEelgrassLeaf, 0x86d4cd,
                6, 15, B.PaleSand, default, 2, 4, 2, regrows: true));
            Register(new(GardenKind.SaltButtons, GardenGroup.Brine, I.SaltButtons, I.SaltButtonsBeads, 0xffa979,
                8, 15, B.ShingleGravel, default, 1, 2, 1, regrows: true));
            Register(new(GardenKind.MirrorFan, GardenGroup.Brine, I.MirrorFan, I.MirrorFanFrond, 0xb1c8d9,
                5, ShadeLimits.MirrorFan, B.WhiteLimestone, default, 3, 5, 1, regrows: true));
            Register(new(GardenKind.Pearlwort, GardenGroup.Freshwater, I.Pearlwort, I.PearlwortTips, 0xe7daab,
                3, ShadeLimits.Pearlwort, B.WhiteLimestone, default, 1, 4, 1, regrows: true));
            Register(new(GardenKind.SiltFan, GardenGroup.Freshwater, I.SiltFan, I.SiltFanClipping, 0xb28354,
                5, 15, B.RiverSilt, default, 1, 4, 1, regrows: true));
            Register(new(GardenKind.ColdstreamTassel, GardenGroup.Freshwater, I.ColdstreamTassel, I.ColdstreamTasselTrim, 0xd3edf5,
                6, 15, B.RiverSilt, default, 1, 3, 1, regrows: true));
            Register(new(GardenKind.Inkroot, GardenGroup.Freshwater, I.Inkroot, I.InkrootStem, 0x9244b2,
                3, ShadeLimits.Inkroot, B.RiverSilt, default, 2, 5, 1, regrows: true));
            Register(new(GardenKind.CaveNeedle, GardenGroup.Freshwater, I.CaveNeedle, I.CaveNeedleStem, 0x3d855b,
                2, ShadeLimits.CaveNeedle, B.DarkSlate, default, 2, 6, 1, regrows: true));
            Register(new(GardenKind.CrownBladderweed, GardenGroup.Brine, I.CrownBladderweed, I.CrownBladderweedPod, 0xd29c54,
                4, ShadeLimits.CrownBladderweed, B.PaleSand, default, 4, 7, 3, regrows: true));
            Register(new(GardenKind.CandleThread, GardenGroup.Freshwater, I.CandleThread, I.CandleThreadTrim, 0xe5bc44,
                6, ShadeLimits.CandleThread, B.ShingleGravel, default, 1, 3, 1, regrows: true));
            Register(new(GardenKind.ScarletBrinebrush, GardenGroup.Brine, I.ScarletBrinebrush, I.ScarletBrinebrushBranch, 0xc6383a,
                6, ShadeLimits.ScarletBrinebrush, B.Claybed, default, 2, 4, 1, regrows: true));

            Register(new(GardenKind.LakePearl, GardenGroup.Deposit, I.LakePearl, I.LakePearl, 0xe7d4b9, anchor: B.ShingleGravel));
            Register(new(GardenKind.PottersOchre, GardenGroup.Deposit, I.PottersOchre, I.PottersOchre, 0xd66b38, anchor: B.Claybed, tool: HarvestToolKind.Spade));
            Register(new(GardenKind.RidgeMica, GardenGroup.Deposit, I.RidgeMica, I.RidgeMica, 0xb6e0d9, anchor: B.WarmGranite, tool: HarvestToolKind.Pickaxe, tier: 2));
            Register(new(GardenKind.Windglass, GardenGroup.Deposit, I.Windglass, I.Windglass, 0x86d6d1, anchor: B.WarmGranite, alternate: B.Graystone, tool: HarvestToolKind.Pickaxe, tier: 3));
            Decor(GardenKind.PlantingPeg, I.PlantingPeg, 0xb5804d);
            Decor(GardenKind.WaterproofStakeLamp, I.WaterproofStakeLamp, 0xfdd36c);
            Decor(GardenKind.NetFloat, I.NetFloat, 0xdc7951);
            Decor(GardenKind.RouteBoard, I.RouteBoard, 0x9a633b);
            Decor(GardenKind.PearlInlay, I.PearlInlay, 0xe6ddbd);
            Decor(GardenKind.MirrorInlay, I.MirrorInlay, 0xa9cdd5);
            Decor(GardenKind.WindglassInlay, I.WindglassInlay, 0x7bceb9);
            Decor(GardenKind.PaintedTile, I.PaintedTile, 0xc4603d);
            Decor(GardenKind.GlazedTile, I.GlazedTile, 0x4193a8);
            Decor(GardenKind.CandleTrim, I.CandleTrim, 0xfcbe48);
            Decor(GardenKind.TasselTrim, I.TasselTrim, 0xcbe0ea);
            Decor(GardenKind.VioletInk, I.VioletInk, 0x9062a3);
            Decor(GardenKind.CaveDye, I.CaveDye, 0x1d563d);
            Decor(GardenKind.ScarletDye, I.ScarletDye, 0xc4382f);
            Decor(GardenKind.FrostDye, I.FrostDye, 0xc5e4ff);
        }

        public static BlockPosition Up(BlockPosition p, int h = 1) => new(p.X, p.Y + h, p.Z);
        public static BlockId At(VoxelWorld w, BlockPosition p) => w.Contains(p) ? w.GetBlock(p) : B.Air;

        // Require an unbroken column of one still water type. Do not treat falling
        // water, a salinity boundary, or a frozen lid as the surface of a shallow pool.
        public static int Depth(VoxelWorld w, BlockPosition p, BlockId water)
        {
            if (water != B.Freshwater && water != B.Brine) return 0;
            for (int i = 1; i <= MaxDepth + 1; i++)
            {
                BlockId v = At(w, Up(p, i));
                if (v == water) continue;
                return FluidBlocks.IsFluid(v) || v == B.Frostglass ? 0 : i - 1;
            }
            return MaxDepth + 1;
        }

        public static bool Suitable(VoxelWorld w, BlockPosition p, GardenDefinition d, int light, bool wild = false)
        {
            if (!w.Contains(p) || !w.Contains(Up(p)) || light < d.MinLight || light > d.MaxLight) return false;
            BlockId floor = w.GetBlock(p);
            BlockId above = w.GetBlock(Up(p));
            if (floor == B.Air || FluidBlocks.IsFluid(floor)) return false;
            if (d.Decoration)
            {
                if (!B.Default.TryGet(floor, out var material) || !material.IsSolid) return false;
                if (d.Kind == GardenKind.NetFloat)
                {
                    int depth = Depth(w, p, B.Brine);
                    return depth > 0 && depth <= MaxDepth && At(w, Up(p, depth + 1)) == B.Air;
                }
                return above == B.Air || d.Kind is GardenKind.WaterproofStakeLamp or GardenKind.PlantingPeg &&
                    (above == B.Brine || above == B.Freshwater);
            }
            if (d.Group == GardenGroup.Soil)
            {
                if (above != B.Air || !(wild ? NaturalSoil(floor) : d.Matches(floor))) return false;
                return wild || d.Kind == GardenKind.Brushbean || FarmingService.HasFreshwaterNearby(w, p);
            }
            if (!d.Matches(floor)) return false;
            if (d.Group == GardenGroup.Cave)
                return above == B.Air && FarmingService.HasFreshwaterNearby(w, p);
            if (d.Group == GardenGroup.Deposit)
                return d.Kind == GardenKind.LakePearl ? Depth(w, p, B.Freshwater) > 0 :
                    above == B.Air || d.Kind == GardenKind.PottersOchre && above == B.Freshwater;
            BlockId water = d.Group == GardenGroup.Freshwater ? B.Freshwater : B.Brine;
            int height = Depth(w, p, water);
            return height >= d.MinDepth && height >= d.Height && height <= d.MaxDepth &&
                (d.Kind != GardenKind.ButtonLily || At(w, Up(p, height + 1)) == B.Air);
        }

        public static bool NaturalSoil(BlockId floor) => floor == B.MeadowTurf || floor == B.DryTurf ||
            floor == B.LooseLoam || floor == B.Rootsoil || floor == B.SnowcapTurf || floor == B.RiverSilt;
    }
}
