using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Survival
{
    public enum HarvestToolKind
    {
        Hand,
        Pickaxe,
        Spade,
        Axe,
        Sickle,
        Mallet,
        Knife,
        Tiller
    }

    public sealed class BlockHarvestRule
    {
        public BlockHarvestRule(
            BlockId blockId,
            ItemStack drop,
            HarvestToolKind effectiveTool,
            BlockHardnessClass hardnessClass,
            int harvestTierMin,
            float hardness,
            DropTable table = null)
        {
            if (drop.IsEmpty)
                throw new ArgumentException("Harvest rules must produce a drop.", nameof(drop));

            BlockId = blockId;
            Drop = drop;
            EffectiveTool = effectiveTool;
            HardnessClass = hardnessClass;
            HarvestTierMin = harvestTierMin;
            Hardness = hardness;
            Table = table;
        }

        public BlockId BlockId { get; }
        public ItemStack Drop { get; }
        public DropTable Table { get; }
        // Max possible primary drop count — used for inventory-capacity checks when a DropTable is present.
        public int MaxDropCount => Table?.PrimaryMaxCount ?? Drop.Count;
        public HarvestToolKind EffectiveTool { get; }
        public BlockHardnessClass HardnessClass { get; }
        public int HarvestTierMin { get; }
        public float Hardness { get; }

        // Mining time in ticks with bare hands.
        public int HandMineTicks => GetMineTicks(HarvestToolKind.Hand, toolTier: 0);

        public int GetMineTicks(HarvestToolKind toolKind) => GetMineTicks(toolKind, toolTier: 1);

        // Mining time in ticks for the given tool (voxel_survival_ruleset §6.1).
        public int GetMineTicks(HarvestToolKind toolKind, int toolTier) =>
            MiningFormula.MineTicks(Hardness, EffectiveTool, HarvestTierMin, toolKind, toolTier);
    }

    public sealed class BlockHarvestRuleSet
    {
        readonly Dictionary<BlockId, BlockHarvestRule> rulesByBlock = new();
        readonly ItemRegistry itemRegistry;
        readonly BlockRegistry blockRegistry;

        public BlockHarvestRuleSet(ItemRegistry itemRegistry = null, BlockRegistry blockRegistry = null)
        {
            this.itemRegistry  = itemRegistry  ?? ItemRegistry.Default;
            this.blockRegistry = blockRegistry ?? BlockRegistry.Default;
        }

        public IReadOnlyCollection<BlockHarvestRule> All => rulesByBlock.Values;

        public static BlockHarvestRuleSet CreateDefault(ItemRegistry itemRegistry = null, BlockRegistry blockRegistry = null)
        {
            itemRegistry  ??= ItemRegistry.Default;
            blockRegistry ??= BlockRegistry.Default;
            var rules = new BlockHarvestRuleSet(itemRegistry, blockRegistry);

            rules.RegisterForBlock(
                BlockRegistry.MeadowTurf,
                new ItemStack(ItemId.LooseLoam, 1),
                HarvestToolKind.Spade,
                new DropTable(
                    new DropTableEntry(ItemId.LooseLoam, 1, 1),
                    new DropTableEntry(ItemId.MeadowSeed, 1, 1, chance: 0.15f)));
            rules.RegisterForBlock(BlockRegistry.LooseLoam,          HarvestToolKind.Spade);
            rules.RegisterForBlock(BlockRegistry.Graystone,          HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.BranchwoodLog,      HarvestToolKind.Axe);
            rules.RegisterForBlock(BlockRegistry.SmoothBranchwood,   HarvestToolKind.Axe);
            rules.RegisterForBlock(
                BlockRegistry.Leafmoss,
                new ItemStack(ItemId.Leafmoss, 1),
                HarvestToolKind.Sickle,
                new DropTable(
                    new DropTableEntry(ItemId.Leafmoss, 1, 1),
                    new DropTableEntry(ItemId.MeadowSeed, 1, 1, chance: 0.2f),
                    new DropTableEntry(ItemId.Sapling, 1, 1, chance: 0.08f)));
            rules.RegisterForBlock(BlockRegistry.LumenQuartzCluster, HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.EmbercoalSeam,      HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.RosycopperBloom,    HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.RustcoreOre,        HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.BuildTable,         HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.Glowwick,           HarvestToolKind.Hand);
            rules.RegisterForBlock(BlockRegistry.Lantern, HarvestToolKind.Hand);
            rules.RegisterForBlock(BlockRegistry.EverlightLantern, HarvestToolKind.Hand);
            rules.RegisterForBlock(BlockRegistry.LumenLamp,          HarvestToolKind.Hand);
            rules.RegisterForBlock(BlockRegistry.SparkFlare,         HarvestToolKind.Hand);
            rules.RegisterForBlock(BlockRegistry.StorageCrate,       HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.PondBasket, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.ReedBasket,         HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.ToolRack,           HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.PantryJar,          HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.DeepLocker,         HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.Bedroll,            HarvestToolKind.Hand);
            rules.RegisterForBlock(BlockRegistry.Doorleaf, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.TrapHatch, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.WoodenBed, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.Stool, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.Bench, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.Table, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.Shelf, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.WoodenBedFoot, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.DoorleafUpper, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.DoorleafOpen, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.DoorleafUpperOpen, HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.TrapHatchOpen, HarvestToolKind.Mallet);

            // ── Additional canonical terrain ─────────────────────────────────
            rules.RegisterForBlock(
                BlockRegistry.DryTurf,
                new ItemStack(ItemId.LooseLoam, 1),
                HarvestToolKind.Spade,
                new DropTable(
                    new DropTableEntry(ItemId.LooseLoam, 1, 1),
                    new DropTableEntry(ItemId.DrygrassSeed, 1, 1, chance: 0.1f)));
            rules.RegisterForBlock(BlockRegistry.SnowcapTurf,        HarvestToolKind.Spade);
            rules.RegisterForBlock(BlockRegistry.Rootsoil,           HarvestToolKind.Spade);
            // Clay sources drop loose clay, not their placeable terrain block item (§2).
            rules.RegisterForBlock(
                BlockRegistry.Claybed,
                new ItemStack(ItemId.ClayLump, 2),
                HarvestToolKind.Spade,
                new DropTable(new DropTableEntry(ItemId.ClayLump, 2, 4)));
            rules.RegisterForBlock(
                BlockRegistry.RiverSilt,
                HarvestToolKind.Spade,
                new DropTable(new DropTableEntry(ItemId.ClayLump, 1, 1, chance: 0.2f)));
            rules.RegisterForBlock(BlockRegistry.PaleSand,           HarvestToolKind.Spade);
            rules.RegisterForBlock(BlockRegistry.ShingleGravel,      HarvestToolKind.Spade);
            rules.RegisterForBlock(BlockRegistry.DarkSlate,          HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.WarmGranite,        HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.WhiteLimestone,     HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.BlackBasalt,        HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.Deepmantle,         HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.Snowpack,           HarvestToolKind.Spade);
            rules.RegisterForBlock(BlockRegistry.Frostglass,         HarvestToolKind.Spade);
            // Tended soil digs back up as loam (drop alias in ItemRegistry).
            rules.RegisterForBlock(BlockRegistry.TendedSoil,         HarvestToolKind.Spade);

            // ── Additional canonical vegetation ──────────────────────────────
            rules.RegisterForBlock(BlockRegistry.Thornbrush,         HarvestToolKind.Sickle);

            // ── Vegetation additions (voxel_biome_vegetation_ruleset §4) ─────────────────────
            // Every row is Sickle / tier 0; drop tables follow the §4 table verbatim.
            rules.RegisterForBlock(BlockRegistry.DrygrassTuft, new ItemStack(ItemId.ReedFiber, 1), HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.ReedFiber, 1, 1), new DropTableEntry(ItemId.DrygrassSeed, 1, 1, chance: 0.15f)));
            rules.RegisterForBlock(BlockRegistry.MeadowTuft, new ItemStack(ItemId.ReedFiber, 1), HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.ReedFiber, 1, 1), new DropTableEntry(ItemId.MeadowSeed, 1, 1, chance: 0.15f)));
            rules.RegisterForBlock(BlockRegistry.WildflowerCluster, new ItemStack(ItemId.MeadowSeed, 1), HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.MeadowSeed, 1, 1, chance: 0.2f)));
            rules.RegisterForBlock(BlockRegistry.DuneSage, new ItemStack(ItemId.ReedFiber, 1), HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.ReedFiber, 1, 1), new DropTableEntry(ItemId.ResinKnot, 1, 1, chance: 0.1f)));
            rules.RegisterForBlock(BlockRegistry.SaltReed, new ItemStack(ItemId.ReedFiber, 1), HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.ReedFiber, 1, 2), new DropTableEntry(ItemId.Brightsalt, 1, 1, chance: 0.08f)));
            rules.RegisterForBlock(BlockRegistry.FrostFern, new ItemStack(ItemId.ReedFiber, 1), HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.ReedFiber, 1, 1), new DropTableEntry(ItemId.FrostShard, 1, 1, chance: 0.05f)));
            rules.RegisterForBlock(BlockRegistry.WindrootShrub, new ItemStack(ItemId.ReedFiber, 1), HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.ReedFiber, 1, 1), new DropTableEntry(ItemId.ResinKnot, 1, 1, chance: 0.15f)));
            rules.RegisterForBlock(BlockRegistry.HangingReed, new ItemStack(ItemId.ReedFiber, 1), HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.ReedFiber, 1, 2)));
            rules.RegisterForBlock(BlockRegistry.MossCarpet, new ItemStack(ItemId.Leafmoss, 1), HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.Leafmoss, 1, 1, chance: 0.6f)));
            rules.RegisterForBlock(BlockRegistry.SnowLichen, new ItemStack(ItemId.Leafmoss, 1), HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.Leafmoss, 1, 1, chance: 0.4f)));
            rules.RegisterForBlock(BlockRegistry.FallenLeaves, new ItemStack(ItemId.Leafmoss, 1), HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.Leafmoss, 1, 1, chance: 0.5f)));
            rules.RegisterForBlock(BlockRegistry.CharredLog,         HarvestToolKind.Axe);
            rules.RegisterForBlock(BlockRegistry.SnowBlock,          HarvestToolKind.Spade);
            rules.RegisterForBlock(BlockRegistry.Sapling,            HarvestToolKind.Sickle);
            rules.RegisterForBlock(BlockRegistry.Sapling_S1,         HarvestToolKind.Sickle);
            rules.RegisterForBlock(BlockRegistry.Sapling_S2,         HarvestToolKind.Sickle);
            // Reedgrass: variable fiber yield (1-3) plus cuttings; Sickle double-roll applies.
            var reedFiberTable = new DropTable(
                new DropTableEntry(ItemId.ReedFiber, 1, 3),
                new DropTableEntry(ItemId.ReedCutting, 1, 1));
            rules.RegisterForBlock(BlockRegistry.Reedgrass,   HarvestToolKind.Sickle, reedFiberTable);
            rules.RegisterForBlock(BlockRegistry.Reedgrass_S1, HarvestToolKind.Sickle, reedFiberTable);
            rules.RegisterForBlock(BlockRegistry.Reedgrass_S2, HarvestToolKind.Sickle, reedFiberTable);
            rules.RegisterForBlock(BlockRegistry.Reedgrass_S3, HarvestToolKind.Sickle, reedFiberTable);

            // ── Additional canonical crafted blocks ──────────────────────────
            rules.RegisterForBlock(BlockRegistry.WorkPlank,          HarvestToolKind.Axe);
            rules.RegisterForBlock(BlockRegistry.CutstoneBlock,      HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.LanternPost, HarvestToolKind.Axe);
            rules.RegisterForBlock(BlockRegistry.WoodenStairs,       HarvestToolKind.Axe);
            rules.RegisterForBlock(BlockRegistry.CutstoneStairs,     HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.FiredBrickBlock,    HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.ClearpaneGlass,     HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.MirrorPane,         HarvestToolKind.Mallet);

            // ── Crafting stations ────────────────────────────────────────────
            rules.RegisterForBlock(BlockRegistry.Campfire,           HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.Fireplace,          HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.Chimney,            HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.ClayKiln,           HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.BellowsForge,       HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.PrepBoard,          HarvestToolKind.Mallet);
            rules.RegisterForBlock(BlockRegistry.MendBench,          HarvestToolKind.Mallet);

            // ── Additional canonical resource nodes ──────────────────────────
            rules.RegisterForBlock(BlockRegistry.SurfacePebbles,     HarvestToolKind.Hand);
            rules.RegisterForBlock(BlockRegistry.FlintyShingle,      HarvestToolKind.Spade);
            rules.RegisterForBlock(BlockRegistry.PaletinThread,      HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.SunmetalFleck,      HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.NiterstonePocket,   HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.BrightsaltCrust,    HarvestToolKind.Spade);
            rules.RegisterForBlock(BlockRegistry.ShellgritBed,       HarvestToolKind.Spade);
            // ResinKnot: Knife gives full yield (1–2); without Knife, only 1 drops (fixed Drop).
            rules.RegisterForBlock(BlockRegistry.ResinKnot, HarvestToolKind.Knife,
                new DropTable(new DropTableEntry(ItemId.ResinKnot, 1, 2)));
            rules.RegisterForBlock(BlockRegistry.Berrybush, new ItemStack(ItemId.BerrySeed, 1), HarvestToolKind.Sickle);
            foreach (var stage in new[] { BlockRegistry.Berrybush_S1, BlockRegistry.Berrybush_S2,
                BlockRegistry.Berrybush_S3, BlockRegistry.Berrybush_S4, BlockRegistry.Berrybush_S5 })
            {
                int berries = BlockState.BerryCount(stage);
                rules.RegisterForBlock(stage, new ItemStack(ItemId.BerryCluster, berries), HarvestToolKind.Sickle,
                    berries == 5 ? new DropTable(new DropTableEntry(ItemId.BerryCluster, 5, 5),
                        new DropTableEntry(ItemId.BerrySeed, 1, 1)) : null);
            }
            rules.RegisterForBlock(
                BlockRegistry.GrainStalk,
                new ItemStack(ItemId.GrainBundle, 1),
                HarvestToolKind.Sickle,
                new DropTable(new DropTableEntry(ItemId.GrainBundle, 1, 2)));
            rules.RegisterForBlock(BlockRegistry.GrainStalk_S1,      HarvestToolKind.Sickle);
            rules.RegisterForBlock(BlockRegistry.GrainStalk_S2,      HarvestToolKind.Sickle);
            rules.RegisterForBlock(BlockRegistry.GrainStalk_S3,      HarvestToolKind.Sickle);
            rules.RegisterForBlock(
                BlockRegistry.GrainStalk_S4,
                new ItemStack(ItemId.GrainBundle, 1),
                HarvestToolKind.Sickle,
                new DropTable(
                    new DropTableEntry(ItemId.GrainBundle, 1, 3),
                    new DropTableEntry(ItemId.MeadowSeed, 1, 1)));
            rules.RegisterForBlock(BlockRegistry.UmbraliteNode,      HarvestToolKind.Pickaxe);
            rules.RegisterForBlock(BlockRegistry.StaropalGeode,      HarvestToolKind.Pickaxe);

            return rules;
        }

        public void Register(BlockHarvestRule rule)
        {
            if (rule == null)
                throw new ArgumentNullException(nameof(rule));

            if (rulesByBlock.ContainsKey(rule.BlockId))
                throw new InvalidOperationException($"A harvest rule is already registered for block: {rule.BlockId}");

            itemRegistry.Get(rule.Drop.ItemId);
            rulesByBlock.Add(rule.BlockId, rule);
        }

        public BlockHarvestRule Get(BlockId blockId)
        {
            if (!rulesByBlock.TryGetValue(blockId, out BlockHarvestRule rule))
                throw new KeyNotFoundException($"No harvest rule is registered for block: {blockId}");

            return rule;
        }

        public bool TryGet(BlockId blockId, out BlockHarvestRule rule)
        {
            return rulesByBlock.TryGetValue(blockId, out rule);
        }

        public HarvestToolKind GetToolKind(ItemStack equippedItem)
        {
            if (equippedItem.IsEmpty)
                return HarvestToolKind.Hand;

            if (itemRegistry.TryGet(equippedItem.ItemId, out ItemDefinition def) && def.ToolClass != HarvestToolKind.Hand)
                return def.ToolClass;

            return HarvestToolKind.Hand;
        }

        public static HarvestToolKind GetToolKind(ItemStack equippedItem, ItemRegistry itemRegistry = null)
        {
            if (equippedItem.IsEmpty)
                return HarvestToolKind.Hand;

            if (itemRegistry != null && itemRegistry.TryGet(equippedItem.ItemId, out ItemDefinition def) && def.ToolClass != HarvestToolKind.Hand)
                return def.ToolClass;

            return HarvestToolKind.Hand;
        }

        void RegisterForBlock(BlockId blockId, HarvestToolKind effectiveTool, DropTable table = null)
        {
            ItemStack drop = itemRegistry.CreateDropForBlock(blockId);
            if (drop.IsEmpty)
                throw new InvalidOperationException($"No item mapping found for block '{blockId}' — add an ItemDefinition with blockId set before registering a harvest rule.");
            RegisterForBlock(blockId, drop, effectiveTool, table);
        }

        void RegisterForBlock(BlockId blockId, ItemStack drop, HarvestToolKind effectiveTool, DropTable table = null)
        {
            if (drop.IsEmpty)
                throw new ArgumentException("Harvest rules must produce a drop.", nameof(drop));
            blockRegistry.TryGet(blockId, out BlockDefinition def);
            Register(new BlockHarvestRule(
                blockId, drop, effectiveTool,
                def?.HardnessClass  ?? BlockHardnessClass.Soft,
                def?.HarvestTierMin ?? 0,
                def != null ? def.Hardness : 1.0f,
                table));
        }
    }
}
