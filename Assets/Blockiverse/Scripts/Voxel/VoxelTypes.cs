using System;
using System.Collections.Generic;

namespace Blockiverse.Voxel
{
    public readonly struct BlockId : IEquatable<BlockId>
    {
        public BlockId(int value)
        {
            if (value < 0)
                throw new ArgumentOutOfRangeException(nameof(value), "Block IDs must be non-negative.");

            Value = value;
        }

        public int Value { get; }

        public bool Equals(BlockId other)
        {
            return Value == other.Value;
        }

        public override bool Equals(object obj)
        {
            return obj is BlockId other && Equals(other);
        }

        public override int GetHashCode()
        {
            return Value;
        }

        public override string ToString()
        {
            return Value.ToString();
        }

        public static bool operator ==(BlockId left, BlockId right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(BlockId left, BlockId right)
        {
            return !left.Equals(right);
        }
    }

    public enum BlockCategory
    {
        Air,
        Terrain,
        Organic,
        Crafted,
        Resource,
        Station,
        Fluid
    }

    public enum BlockHardnessClass
    {
        Soft     = 0,
        Medium   = 1,
        Hard     = 2,
        VeryHard = 3
    }

    // How the chunk mesher emits a block's geometry (vegetation ruleset Â§4a.2). Plain enum with
    // no UnityEngine dependency: this assembly is engine-free so world generation can run off the
    // main thread and be tested with plain NUnit.
    public enum BlockRenderShape
    {
        // Six full faces sampling an opaque tile. Terrain, logs, built blocks.
        Cube = 0,
        // Six full faces sampling an alpha-cut tile, drawn two-sided. Leaf canopies.
        CutoutCube = 1,
        // Two intersecting vertical quads, alpha-cut. Grasses, flowers, shrubs, reeds, saplings.
        Cross = 2,

        // A single quad laid just above the cell floor, for flat groundcover that reads as ground
        // texture rather than silhouette (moss, lichen, leaf litter).
        //
        // These draw through the same alpha-tested foliage material as Cross. Â§4a.2 asks for an
        // opaque, un-clipped path, and the difference is real but purely a cost one: a decal tile
        // is fully opaque, so clip(1 - 0.5) never discards and the output is already correct. The
        // waste is the alpha test disabling early-Z for geometry that never needed it, which a
        // second non-clipping submesh on the foliage mesh would recover. Deferred deliberately â€”
        // it is an optimisation, not a correctness fix.
        Decal = 3,
    }

    public sealed class BlockDefinition
    {
        public BlockDefinition(
            BlockId id,
            string canonicalId,
            string name,
            BlockCategory category,
            bool isSolid,
            bool isRenderable,
            int emissiveLight = 0,
            BlockHardnessClass hardnessClass = BlockHardnessClass.Soft,
            int harvestTierMin = 0,
            float hardness = -1f,
            BlockRenderShape renderShape = BlockRenderShape.Cube,
            bool isPassable = false,
            // Both null mean "same as isSolid", which is what every block wanted before cutout
            // leaves existed. They are SEPARATE parameters because leaves are the first block that
            // needs different answers: hide no faces, but still block light.
            bool? occludesFaces = null,
            bool? blocksLight = null,
            bool decaysWithoutSupport = false,
            float lightTransmission = 0.0f)
        {
            if (string.IsNullOrWhiteSpace(canonicalId))
                throw new ArgumentException("Block canonical IDs must be non-empty.", nameof(canonicalId));

            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Block names must be non-empty.", nameof(name));

            if (emissiveLight < 0 || emissiveLight > LightSources.Maximum)
                throw new ArgumentOutOfRangeException(nameof(emissiveLight), "Emissive light must be 0 to 30.");

            if (harvestTierMin < 0)
                throw new ArgumentOutOfRangeException(nameof(harvestTierMin), "Harvest tier min must be non-negative.");

            Id = id;
            CanonicalId = canonicalId;
            Name = name;
            Category = category;
            IsSolid = isSolid;
            IsRenderable = isRenderable;
            OccludesFaces = occludesFaces ?? isSolid;
            BlocksLight = blocksLight ?? isSolid;
            EmissiveLight = emissiveLight;
            HardnessClass = hardnessClass;
            HarvestTierMin = harvestTierMin;
            RenderShape = renderShape;
            IsPassable = isPassable;
            DecaysWithoutSupport = decaysWithoutSupport;
            SupportsWalking = Furniture.ClassifyWalkingSupport(this);
            LightTransmission = lightTransmission < 0f ? 0f : (lightTransmission > 1f ? 1f : lightTransmission);
            // Canonical mining hardness (voxel_survival_ruleset Â§2/Â§3). When not specified
            // explicitly, derive a representative value from the hardness class.
            Hardness = hardness >= 0f ? hardness : HardnessFromClass(hardnessClass);
        }

        static float HardnessFromClass(BlockHardnessClass hardnessClass)
        {
            return hardnessClass switch
            {
                BlockHardnessClass.Soft     => 0.5f,
                BlockHardnessClass.Medium   => 2.0f,
                BlockHardnessClass.Hard     => 3.5f,
                BlockHardnessClass.VeryHard => 6.0f,
                _                           => 1.0f,
            };
        }

        public BlockId Id { get; }
        public string CanonicalId { get; }
        public string DisplayKey => $"block.{CanonicalId}.name";
        public string Name { get; }
        public BlockCategory Category { get; }
        public bool SupportsWalking { get; }
        // Properties that used to be one flag, and must not be re-conflated (Â§4a.1). Each is read
        // only by the system that means it:
        //
        //   IsSolid       â€” the general "substantial block" flag; the default the others inherit.
        //   OccludesFaces â€” hides a neighbour's face. Read ONLY by the mesher.
        //   BlocksLight   â€” stops skylight and emitter line-of-sight. Read ONLY by the lighting.
        //   IsPassable    â€” whether an entity is stopped. None of the above implies it; collision
        //                   is the physics layer the renderer assigns, not a flag.
        //
        // Leaves are why the middle two are separate, and are the only block that differs today:
        // a canopy must hide NO faces (so the alpha gaps reveal its own interior and it reads as
        // volume rather than a hollow shell) while still blocking light (so the forest floor stays
        // shaded and Pinewild keeps the dense, shaded identity Â§13.2 gives it, and so a torch does
        // not shine through a tree). One flag cannot answer both; conflating them is the same
        // mistake IsSolid made, one level up.
        public bool IsSolid { get; }
        public bool OccludesFaces { get; }
        public bool BlocksLight { get; }
        public bool IsRenderable { get; }
        // Geometry emitted for this block (Â§4a.2).
        public BlockRenderShape RenderShape { get; }
        // Rendered but never obstructs movement (Â§4a.4). Enforced by putting the block's geometry
        // on a dedicated physics layer, because scene queries used for grounding ignore
        // per-collider exclusion lists.
        public bool IsPassable { get; }

        // Match the ground mesh emitted by ChunkMeshBuilder. Glass and mirrors let light
        // through but still stop a capsule or a hand. Plants and water have separate meshes.
        public bool HasGroundCollider => IsRenderable && !IsPassable && Category != BlockCategory.Fluid &&
            (RenderShape == BlockRenderShape.Cube || RenderShape == BlockRenderShape.CutoutCube);

        /// <summary>This block is removed by a support/decay sweep when it loses whatever holds it
        /// up. Only leafmoss does today, but the mutation gate needs to ask the question without
        /// naming a species: it is what decides whether a player placement is worth recording
        /// BlockState.Persistent for, and recording it for every block would turn a deliberately
        /// sparse map into one entry per placed block.</summary>
        public bool DecaysWithoutSupport { get; }

        /// <summary>How much skylight passes THROUGH this block, 0..1, when it blocks light at all.
        ///
        /// BlocksLight is binary, and binary is why a forest floor was pitch black: a canopy zeroed
        /// the column, the sideways light probe hit more leaves and gave up, and the only thing
        /// left under a tree was ambient. Real canopies are gappy. A leaf layer at 0.45 still
        /// shades the ground properly while letting enough through to see by.
        ///
        /// 0 means a true opaque blocker (stone, a roof) â€” light stops dead.</summary>
        public float LightTransmission { get; }
        public int EmissiveLight { get; }
        public BlockHardnessClass HardnessClass { get; }
        public int HarvestTierMin { get; }
        public float Hardness { get; }
    }

    public sealed class BlockRegistry
    {
        readonly Dictionary<BlockId, BlockDefinition> definitionsById = new();
        readonly Dictionary<string, BlockDefinition> definitionsByCanonicalId = new(StringComparer.OrdinalIgnoreCase);
        private BlockDefinition[] cachedArray = new BlockDefinition[128];

        public BlockDefinition[] CachedDefinitions => cachedArray;

        public static readonly BlockId Air                 = new(0);
        public static readonly BlockId MeadowTurf          = new(1);
        public static readonly BlockId LooseLoam            = new(2);
        public static readonly BlockId Graystone            = new(3);
        public static readonly BlockId BranchwoodLog        = new(4);
        public static readonly BlockId Leafmoss             = new(5);
        public static readonly BlockId LumenQuartzCluster   = new(6);
        public static readonly BlockId EmbercoalSeam        = new(7);
        public static readonly BlockId RosycopperBloom      = new(8);
        public static readonly BlockId RustcoreOre          = new(9);
        public static readonly BlockId BuildTable           = new(10);
        public static readonly BlockId Glowwick             = new(11);
        public static readonly BlockId StorageCrate         = new(12);

        // â”€â”€ Canonical terrain blocks â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        public static readonly BlockId Worldroot            = new(13);
        public static readonly BlockId Deepmantle           = new(14);
        public static readonly BlockId DarkSlate            = new(15);
        public static readonly BlockId WarmGranite          = new(16);
        public static readonly BlockId WhiteLimestone       = new(17);
        public static readonly BlockId BlackBasalt          = new(18);

        // â”€â”€ Canonical soil/surface blocks â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        public static readonly BlockId DryTurf              = new(19);
        public static readonly BlockId SnowcapTurf          = new(20);
        public static readonly BlockId Rootsoil             = new(21);
        public static readonly BlockId Claybed              = new(22);
        public static readonly BlockId RiverSilt            = new(23);
        public static readonly BlockId PaleSand             = new(24);
        public static readonly BlockId ShingleGravel        = new(25);
        public static readonly BlockId Snowpack             = new(26);
        public static readonly BlockId Frostglass           = new(27);

        // â”€â”€ Canonical vegetation blocks â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        public static readonly BlockId Thornbrush           = new(28);
        public static readonly BlockId Reedgrass            = new(29);

        // â”€â”€ Canonical crafted blocks â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        public static readonly BlockId WorkPlank            = new(30);
        public static readonly BlockId CutstoneBlock        = new(31);
        public static readonly BlockId FiredBrickBlock      = new(32);
        public static readonly BlockId ClearpaneGlass       = new(33);

        // â”€â”€ Canonical resource nodes â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        public static readonly BlockId SurfacePebbles       = new(34);
        public static readonly BlockId FlintyShingle        = new(35);
        public static readonly BlockId PaletinThread        = new(36);
        public static readonly BlockId SunmetalFleck        = new(37);
        public static readonly BlockId NiterstonePocket     = new(38);
        public static readonly BlockId BrightsaltCrust      = new(39);
        public static readonly BlockId ShellgritBed         = new(40);
        public static readonly BlockId ResinKnot            = new(41);
        public static readonly BlockId Berrybush            = new(42);
        public static readonly BlockId GrainStalk           = new(43);
        public static readonly BlockId UmbraliteNode        = new(44);
        public static readonly BlockId StaropalGeode        = new(45);

        // â”€â”€ Canonical station blocks â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        public static readonly BlockId Campfire             = new(46);
        public static readonly BlockId ClayKiln             = new(47);
        public static readonly BlockId BellowsForge         = new(48);
        public static readonly BlockId PrepBoard            = new(49);
        public static readonly BlockId MendBench            = new(50);

        // â”€â”€ Light-emitting crafted blocks â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        public static readonly BlockId LumenLamp            = new(51);
        public static readonly BlockId SparkFlare           = new(52);

        // â”€â”€ Farming / tilling blocks â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        public static readonly BlockId TendedSoil            = new(53);

        // â”€â”€ Crop growth stages (S0 = existing GrainStalk/Berrybush/Reedgrass)
        public static readonly BlockId GrainStalk_S1        = new(54);
        public static readonly BlockId GrainStalk_S2        = new(55);
        public static readonly BlockId Berrybush_S1         = new(56);
        public static readonly BlockId Berrybush_S2         = new(57);
        public static readonly BlockId Reedgrass_S1         = new(58);

        // â”€â”€ Sapling growth stages (S2 triggers full-tree placement) â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        public static readonly BlockId Sapling              = new(59);
        public static readonly BlockId Sapling_S1           = new(60);
        public static readonly BlockId Sapling_S2           = new(61);

        // â”€â”€ Additional crop growth stages (full canonical stage counts, Â§11.2) â”€
        public static readonly BlockId GrainStalk_S3        = new(62);
        public static readonly BlockId GrainStalk_S4        = new(63);
        public static readonly BlockId Berrybush_S3         = new(64);
        public static readonly BlockId Berrybush_S4         = new(65);
        public static readonly BlockId Berrybush_S5         = new(66);
        public static readonly BlockId Reedgrass_S2         = new(67);
        public static readonly BlockId Reedgrass_S3         = new(68);

        // â”€â”€ Crafted/decorative blocks needed by M6-F containers and axe strip-log output â”€
        public static readonly BlockId SmoothBranchwood     = new(69);
        public static readonly BlockId ReedBasket           = new(70);
        public static readonly BlockId ToolRack             = new(71);
        public static readonly BlockId PantryJar            = new(72);
        public static readonly BlockId DeepLocker           = new(73);

        // â”€â”€ Fluids (Â§5.4): permanent sources plus the flowing cells the flow simulation
        // spreads from them (FluidFlowService). Flow cells render with the source's tile.
        public static readonly BlockId Freshwater           = new(74);
        public static readonly BlockId Brine                = new(75);
        public static readonly BlockId Emberflow            = new(76);
        public static readonly BlockId FreshwaterFlow       = new(77);
        public static readonly BlockId BrineFlow            = new(78);
        public static readonly BlockId EmberflowFlow        = new(79);
        public static readonly BlockId Bedroll              = new(80);
        // Silvered glass pane; its surface is presented by the mirror companion system
        // (issue #340), the chunk mesh renders the frame tile like any other block.
        public static readonly BlockId MirrorPane           = new(81);

        // â”€â”€ Canonical vegetation additions (voxel_biome_vegetation_ruleset Â§4) â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        public static readonly BlockId DrygrassTuft         = new(82);
        public static readonly BlockId MeadowTuft           = new(83);
        public static readonly BlockId WildflowerCluster    = new(84);
        public static readonly BlockId DuneSage             = new(85);
        public static readonly BlockId SaltReed             = new(86);
        public static readonly BlockId FrostFern            = new(87);
        public static readonly BlockId WindrootShrub        = new(88);
        public static readonly BlockId HangingReed          = new(89);
        public static readonly BlockId MossCarpet           = new(90);
        public static readonly BlockId SnowLichen           = new(91);
        public static readonly BlockId FallenLeaves         = new(92);
        // Â§3 lists these two as already-defined Survival blocks. They were not; they are added here.
        public static readonly BlockId CharredLog           = new(93);
        public static readonly BlockId SnowBlock            = new(94);
        // A surface deposit occupies one replaceable cell regardless of depth.
        // Preserve legacy solid Snowpack (terrain, builds and existing saves).
        public static readonly BlockId SnowDust = new(95);
        public static readonly BlockId SnowCover = new(96);
        public static readonly BlockId SnowDrift = new(97);
        public static readonly BlockId PondBasket = new(98);
        public static readonly BlockId Doorleaf = new(99);
        public static readonly BlockId TrapHatch = new(100);
        public static readonly BlockId WoodenBed = new(101);
        public static readonly BlockId Stool = new(102);
        public static readonly BlockId Bench = new(103);
        public static readonly BlockId Table = new(104);
        public static readonly BlockId Shelf = new(105);
        public static readonly BlockId WoodenBedFoot = new(106);
        public static readonly BlockId DoorleafUpper = new(107);
        public static readonly BlockId DoorleafOpen = new(108);
        public static readonly BlockId DoorleafUpperOpen = new(109);
        public static readonly BlockId TrapHatchOpen = new(110);
        public static readonly BlockId WoodenStairs = new(111);
        public static readonly BlockId CutstoneStairs = new(112);

        public static readonly BlockId Lantern = new(113);
        public static readonly BlockId EverlightLantern = new(114);
        public static readonly BlockId LanternPost = new(115);
        public static readonly BlockId Fireplace = new(116);
        public static readonly BlockId Chimney = new(117);
        public static int SnowDepth(BlockId block) =>
            block == SnowDust ? 1 : block == SnowCover ? 2 : block == SnowDrift ? 3 : 0;

        public IReadOnlyCollection<BlockDefinition> All => definitionsById.Values;
        public static BlockRegistry Default { get; } = CreateDefault();

        public static BlockRegistry CreateDefault()
        {
            var registry = new BlockRegistry();

            // â”€â”€ Preserved blocks (atlas tiles exist, IsRenderable: true) â”€â”€â”€â”€â”€
            registry.Register(new BlockDefinition(Air,                "air",                "Air",                  BlockCategory.Air,      isSolid: false, isRenderable: false));
            registry.Register(new BlockDefinition(MeadowTurf,         "meadow_turf",        "Meadow Turf",          BlockCategory.Terrain,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(LooseLoam,           "loose_loam",         "Loose Loam",           BlockCategory.Terrain,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(Graystone,           "graystone",          "Graystone",            BlockCategory.Terrain,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Medium, harvestTierMin: 1));
            registry.Register(new BlockDefinition(BranchwoodLog,       "branchwood_log",     "Branchwood Log",       BlockCategory.Organic,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Medium, hardness: 1.6f));
            registry.Register(new BlockDefinition(SmoothBranchwood,    "smooth_branchwood",  "Smooth Branchwood",    BlockCategory.Organic,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Medium));
            // Leaves need all three answers to differ: solid (you do not fall through a canopy),
            // cutout-cube geometry, and non-occluding so the alpha gaps reveal the canopy's own
            // interior faces instead of a hollow shell.
            registry.Register(new BlockDefinition(Leafmoss,            "leafmoss",           "Leafmoss",             BlockCategory.Organic,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.CutoutCube, occludesFaces: false, decaysWithoutSupport: true, lightTransmission: 0.45f));
            // Natural cave light, emissive 7 (voxel_world_environment_effects.md Â§5.3, voxel_survival_ruleset.md Â§12.1).
            registry.Register(new BlockDefinition(LumenQuartzCluster,  "lumen_quartz_cluster","Lumen Quartz Cluster", BlockCategory.Resource, isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Hard,   harvestTierMin: 3, emissiveLight: LightSources.Quartz.Level));
            registry.Register(new BlockDefinition(EmbercoalSeam,       "embercoal_seam",     "Embercoal Seam",       BlockCategory.Resource, isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Hard,   harvestTierMin: 2));
            registry.Register(new BlockDefinition(RosycopperBloom,     "rosycopper_bloom",   "Rosycopper Bloom",     BlockCategory.Resource, isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Hard,   harvestTierMin: 2));
            registry.Register(new BlockDefinition(RustcoreOre,         "rustcore_ore",       "Rustcore Ore",         BlockCategory.Resource, isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Hard,   harvestTierMin: 3));
            registry.Register(new BlockDefinition(BuildTable,          "build_table",        "Build Table",          BlockCategory.Station,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Medium, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(Glowwick,            "glowwick",           "Glowwick",             BlockCategory.Crafted,  isSolid: false, isRenderable: true,  emissiveLight: LightSources.Torch.Level));
            registry.Register(new BlockDefinition(StorageCrate,        "storage_crate",      "Storage Crate",        BlockCategory.Crafted,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Medium));
            registry.Register(new BlockDefinition(PondBasket, "pond_basket", "Pond Basket", BlockCategory.Crafted, isSolid: true, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(ReedBasket,          "reed_basket",        "Reed Basket",          BlockCategory.Crafted,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Soft, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(ToolRack,            "tool_rack",          "Tool Rack",            BlockCategory.Crafted,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Medium, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(PantryJar,           "pantry_jar",         "Pantry Jar",           BlockCategory.Crafted,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Soft, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(DeepLocker,          "deep_locker",        "Deep Locker",          BlockCategory.Crafted,  isSolid: true,  isRenderable: true,  hardnessClass: BlockHardnessClass.Hard, harvestTierMin: 5));
            registry.Register(new BlockDefinition(Bedroll,             "bedroll",            "Bedroll",              BlockCategory.Crafted,  isSolid: false, isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(Doorleaf, "doorleaf", "Doorleaf", BlockCategory.Crafted,
                isSolid: true, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false));
            registry.Register(new BlockDefinition(TrapHatch, "trap_hatch", "Trap Hatch", BlockCategory.Crafted,
                isSolid: true, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false));
            registry.Register(new BlockDefinition(WoodenBed, "wooden_bed", "Wooden Bed", BlockCategory.Crafted,
                isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false));
            registry.Register(new BlockDefinition(Stool, "stool", "Stool", BlockCategory.Crafted,
                isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false));
            registry.Register(new BlockDefinition(Bench, "bench", "Bench", BlockCategory.Crafted,
                isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false));
            registry.Register(new BlockDefinition(Table, "table", "Table", BlockCategory.Crafted,
                isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false));
            registry.Register(new BlockDefinition(Shelf, "shelf", "Shelf", BlockCategory.Crafted,
                isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false));
            registry.Register(new BlockDefinition(WoodenBedFoot, "wooden_bed_foot", "Wooden Bed", BlockCategory.Crafted,
                isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false));
            registry.Register(new BlockDefinition(DoorleafUpper, "doorleaf_upper", "Doorleaf", BlockCategory.Crafted,
                isSolid: true, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false));
            registry.Register(new BlockDefinition(DoorleafOpen, "doorleaf_open", "Open Doorleaf", BlockCategory.Crafted,
                isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, isPassable: true, occludesFaces: false));
            registry.Register(new BlockDefinition(DoorleafUpperOpen, "doorleaf_upper_open", "Open Doorleaf", BlockCategory.Crafted,
                isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, isPassable: true, occludesFaces: false));
            registry.Register(new BlockDefinition(TrapHatchOpen, "trap_hatch_open", "Open Trap Hatch", BlockCategory.Crafted,
                isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, isPassable: true, occludesFaces: false));

            // â”€â”€ Additional canonical terrain (atlas tiles generated) â”€â”€â”€â”€â”€â”€â”€â”€â”€
            registry.Register(new BlockDefinition(Worldroot,    "worldroot",     "Worldroot",     BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.VeryHard, harvestTierMin: int.MaxValue, hardness: float.PositiveInfinity));
            registry.Register(new BlockDefinition(Deepmantle,   "deepmantle",    "Deepmantle",    BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.VeryHard, harvestTierMin: 5));
            registry.Register(new BlockDefinition(DarkSlate,    "dark_slate",    "Dark Slate",    BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Medium,   harvestTierMin: 1));
            registry.Register(new BlockDefinition(WarmGranite,  "warm_granite",  "Warm Granite",  BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Medium,   harvestTierMin: 2));
            registry.Register(new BlockDefinition(WhiteLimestone,"white_limestone","White Limestone",BlockCategory.Terrain, isSolid: true, isRenderable: true, hardnessClass: BlockHardnessClass.Medium,  harvestTierMin: 1));
            registry.Register(new BlockDefinition(BlackBasalt,  "black_basalt",  "Black Basalt",  BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Hard,     harvestTierMin: 3));

            // â”€â”€ Additional canonical soil/surface (atlas tiles generated) â”€â”€â”€â”€
            registry.Register(new BlockDefinition(DryTurf,       "dry_turf",       "Dry Turf",       BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(SnowcapTurf,   "snowcap_turf",   "Snowcap Turf",   BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(Rootsoil,      "rootsoil",       "Rootsoil",       BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(Claybed,       "claybed",        "Claybed",        BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(RiverSilt,     "river_silt",     "River Silt",     BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(PaleSand,      "pale_sand",      "Pale Sand",      BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(ShingleGravel, "shingle_gravel", "Shingle Gravel", BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(Snowpack,      "snowpack",       "Snowpack",       BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(Frostglass,    "frostglass",     "Frostglass",     BlockCategory.Terrain, isSolid: true, isRenderable: true,  hardnessClass: BlockHardnessClass.Soft));

            // â”€â”€ Additional canonical vegetation (atlas tiles generated) â”€â”€â”€â”€â”€â”€
            registry.Register(new BlockDefinition(Thornbrush, "thornbrush", "Thornbrush", BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(Reedgrass,  "reedgrass",  "Reedgrass",  BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true, hardness: 0.1f));

            // â”€â”€ Additional canonical crafted (atlas tiles generated) â”€â”€â”€â”€â”€â”€â”€â”€â”€
            registry.Register(new BlockDefinition(WorkPlank,     "work_plank",     "Work Plank",     BlockCategory.Crafted, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Medium));
            registry.Register(new BlockDefinition(CutstoneBlock, "cutstone_block", "Cutstone Block", BlockCategory.Crafted, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Medium));
            registry.Register(new BlockDefinition(WoodenStairs, "wooden_stairs", "Wooden Stairs", BlockCategory.Crafted, isSolid: true, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(CutstoneStairs, "cutstone_stairs", "Cutstone Stairs", BlockCategory.Crafted, isSolid: true, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(FiredBrickBlock, "fired_brick_block", "Fired Brick Block", BlockCategory.Crafted, isSolid: true, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, harvestTierMin: 1, hardness: 2.6f));
            registry.Register(new BlockDefinition(ClearpaneGlass,"clearpane_glass","Clearpane Glass",BlockCategory.Crafted, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft,  harvestTierMin: 1));
            registry.Register(new BlockDefinition(MirrorPane,    "mirror_pane",    "Mirror Pane",    BlockCategory.Crafted, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft,  harvestTierMin: 1, hardness: 0.4f));

            // â”€â”€ Additional canonical resource nodes (atlas tiles generated) â”€â”€
            registry.Register(new BlockDefinition(SurfacePebbles,   "surface_pebbles",   "Surface Pebbles",   BlockCategory.Resource, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(FlintyShingle,    "flinty_shingle",    "Flinty Shingle",    BlockCategory.Resource, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(PaletinThread,    "paletin_thread",    "Paletin Thread",    BlockCategory.Resource, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Hard, harvestTierMin: 2));
            registry.Register(new BlockDefinition(SunmetalFleck,    "sunmetal_fleck",    "Sunmetal Fleck",    BlockCategory.Resource, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Hard, harvestTierMin: 4));
            registry.Register(new BlockDefinition(NiterstonePocket, "niterstone_pocket", "Niterstone Pocket", BlockCategory.Resource, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Hard, harvestTierMin: 2));
            registry.Register(new BlockDefinition(BrightsaltCrust,  "brightsalt_crust",  "Brightsalt Crust",  BlockCategory.Resource, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(ShellgritBed,     "shellgrit_bed",     "Shellgrit Bed",     BlockCategory.Resource, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(ResinKnot,        "resin_knot",        "Resin Knot",        BlockCategory.Resource, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft));
            registry.Register(new BlockDefinition(Berrybush,        "berrybush",         "Berrybush",         BlockCategory.Organic,  isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(GrainStalk,       "grain_stalk",       "Grain Stalk",       BlockCategory.Organic,  isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(UmbraliteNode,    "umbralite_node",    "Umbralite Node",    BlockCategory.Resource, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Hard, harvestTierMin: 5));
            // Faint natural deep light, emissive 5 (Â§5.3 / Â§12.1).
            registry.Register(new BlockDefinition(StaropalGeode,    "staropal_geode",    "Staropal Geode",    BlockCategory.Resource, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Hard, harvestTierMin: 6, emissiveLight: LightSources.Staropal.Level));

            // â”€â”€ Additional canonical stations (atlas tiles generated) â”€â”€â”€â”€â”€â”€â”€â”€
            registry.Register(new BlockDefinition(Campfire,     "campfire",      "Campfire",      BlockCategory.Station, isSolid: false, isRenderable: true, emissiveLight: LightSources.Fire.Level));
            registry.Register(new BlockDefinition(Fireplace, "fireplace", "Fireplace", BlockCategory.Station, isSolid: true, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, emissiveLight: LightSources.Fire.Level, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(Chimney, "chimney", "Chimney", BlockCategory.Crafted, isSolid: true, isRenderable: true, hardnessClass: BlockHardnessClass.Medium));
            registry.Register(new BlockDefinition(ClayKiln,     "clay_kiln",     "Clay Kiln",     BlockCategory.Station, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Medium));
            registry.Register(new BlockDefinition(BellowsForge, "bellows_forge", "Bellows Forge", BlockCategory.Station, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(PrepBoard,    "prep_board",    "Prep Board",    BlockCategory.Station, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(MendBench,    "mend_bench",    "Mend Bench",    BlockCategory.Station, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false, blocksLight: false));

            // â”€â”€ Light-emitting crafted blocks â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
            registry.Register(new BlockDefinition(LanternPost, "lantern_post", "Lantern Post", BlockCategory.Crafted, isSolid: true, isRenderable: true, hardnessClass: BlockHardnessClass.Medium, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(Lantern, "lantern", "Lantern", BlockCategory.Crafted, isSolid: false, isRenderable: true, emissiveLight: LightSources.Lantern.Level, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(EverlightLantern, "everlight_lantern", "Everlight Lantern", BlockCategory.Crafted, isSolid: false, isRenderable: true, emissiveLight: LightSources.Everlight.Level, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(LumenLamp,  "lumen_lamp",   "Lumen Lantern",  BlockCategory.Crafted, isSolid: true,  isRenderable: true, emissiveLight: LightSources.Lumen.Level, occludesFaces: false, blocksLight: false));
            registry.Register(new BlockDefinition(SparkFlare, "spark_flare",  "Spark Flare", BlockCategory.Crafted, isSolid: false, isRenderable: true, emissiveLight: LightSources.Flare.Level));

            // â”€â”€ Farming / tilling blocks â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
            registry.Register(new BlockDefinition(TendedSoil,     "tended_soil",    "Tended Soil",    BlockCategory.Terrain, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Soft));

            // â”€â”€ Crop growth stages (stage 0 = existing GrainStalk/Berrybush/Reedgrass) â”€
            registry.Register(new BlockDefinition(GrainStalk_S1, "grain_stalk_s1", "Grain Stalk S1", BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(GrainStalk_S2, "grain_stalk_s2", "Grain Stalk S2", BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(GrainStalk_S3, "grain_stalk_s3", "Grain Stalk S3", BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(GrainStalk_S4, "grain_stalk_s4", "Grain Stalk S4", BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(Berrybush_S1,  "berrybush_s1",   "Berrybush S1",   BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(Berrybush_S2,  "berrybush_s2",   "Berrybush S2",   BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(Berrybush_S3,  "berrybush_s3",   "Berrybush S3",   BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(Berrybush_S4,  "berrybush_s4",   "Berrybush S4",   BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(Berrybush_S5,  "berrybush_s5",   "Berrybush S5",   BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(Reedgrass_S1,  "reedgrass_s1",   "Reedgrass S1",   BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true, hardness: 0.1f));
            registry.Register(new BlockDefinition(Reedgrass_S2,  "reedgrass_s2",   "Reedgrass S2",   BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true, hardness: 0.1f));
            registry.Register(new BlockDefinition(Reedgrass_S3,  "reedgrass_s3",   "Reedgrass S3",   BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true, hardness: 0.1f));

            // â”€â”€ Sapling growth stages â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
            registry.Register(new BlockDefinition(Sapling,    "sapling",    "Sapling",    BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(Sapling_S1, "sapling_s1", "Sapling S1", BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(Sapling_S2, "sapling_s2", "Sapling S2", BlockCategory.Organic, isSolid: false, isRenderable: true, hardnessClass: BlockHardnessClass.Soft, renderShape: BlockRenderShape.Cross, isPassable: true));

            // â”€â”€ Fluids (Â§5.4): non-solid, light-passable, not harvestable. Sources are
            // permanent; flow cells are spread/retracted by the flow simulation. Emberflow glows.
            registry.Register(new BlockDefinition(Freshwater,     "freshwater",      "Freshwater",      BlockCategory.Fluid, isSolid: false, isRenderable: true));
            registry.Register(new BlockDefinition(Brine,          "brine",           "Brine",           BlockCategory.Fluid, isSolid: false, isRenderable: true));
            registry.Register(new BlockDefinition(Emberflow,      "emberflow",       "Emberflow",       BlockCategory.Fluid, isSolid: false, isRenderable: true, emissiveLight: LightSources.Ember.Level));
            registry.Register(new BlockDefinition(FreshwaterFlow, "freshwater_flow", "Flowing Freshwater", BlockCategory.Fluid, isSolid: false, isRenderable: true));
            registry.Register(new BlockDefinition(BrineFlow,      "brine_flow",      "Flowing Brine",   BlockCategory.Fluid, isSolid: false, isRenderable: true));
            registry.Register(new BlockDefinition(EmberflowFlow,  "emberflow_flow",  "Flowing Emberflow", BlockCategory.Fluid, isSolid: false, isRenderable: true, emissiveLight: LightSources.Flow.Level));

            // â”€â”€ Canonical vegetation additions (voxel_biome_vegetation_ruleset Â§4/Â§4a) â”€â”€â”€â”€â”€â”€â”€â”€
            // Cross-quad plants: rendered, walked through, harvested with a Sickle.
            registry.Register(new BlockDefinition(DrygrassTuft,      "drygrass_tuft",      "Drygrass Tuft",      BlockCategory.Organic, isSolid: false, isRenderable: true, hardness: 0.1f, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(MeadowTuft,        "meadow_tuft",        "Meadow Tuft",        BlockCategory.Organic, isSolid: false, isRenderable: true, hardness: 0.1f, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(WildflowerCluster, "wildflower_cluster", "Wildflower Cluster", BlockCategory.Organic, isSolid: false, isRenderable: true, hardness: 0.1f, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(DuneSage,          "dune_sage",          "Dune Sage",          BlockCategory.Organic, isSolid: false, isRenderable: true, hardness: 0.2f, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(SaltReed,          "salt_reed",          "Salt Reed",          BlockCategory.Organic, isSolid: false, isRenderable: true, hardness: 0.1f, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(FrostFern,         "frost_fern",         "Frost Fern",         BlockCategory.Organic, isSolid: false, isRenderable: true, hardness: 0.1f, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(WindrootShrub,     "windroot_shrub",     "Windroot Shrub",     BlockCategory.Organic, isSolid: false, isRenderable: true, hardness: 0.2f, renderShape: BlockRenderShape.Cross, isPassable: true));
            registry.Register(new BlockDefinition(HangingReed,       "hanging_reed",       "Hanging Reed",       BlockCategory.Organic, isSolid: false, isRenderable: true, hardness: 0.1f, renderShape: BlockRenderShape.Cross, isPassable: true));

            // Flat groundcover: a single quad on the ground, not blades. Passable like the rest.
            registry.Register(new BlockDefinition(MossCarpet,        "moss_carpet",        "Moss Carpet",        BlockCategory.Organic, isSolid: false, isRenderable: true, hardness: 0.1f, renderShape: BlockRenderShape.Decal, isPassable: true));
            registry.Register(new BlockDefinition(SnowLichen,        "snow_lichen",        "Snow Lichen",        BlockCategory.Organic, isSolid: false, isRenderable: true, hardness: 0.1f, renderShape: BlockRenderShape.Decal, isPassable: true));
            registry.Register(new BlockDefinition(FallenLeaves,      "fallen_leaves",      "Fallen Leaves",      BlockCategory.Organic, isSolid: false, isRenderable: true, hardness: 0.1f, renderShape: BlockRenderShape.Decal, isPassable: true));

            // Ordinary solid cubes; no render-shape or passability override.
            registry.Register(new BlockDefinition(CharredLog,        "charred_log",        "Charred Log",        BlockCategory.Organic, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Medium));
            registry.Register(new BlockDefinition(SnowDust, "snow_dust", "Snow Dust", BlockCategory.Terrain, isSolid: false, isRenderable: true, isPassable: true));
            registry.Register(new BlockDefinition(SnowCover, "snow_cover", "Snow Cover", BlockCategory.Terrain, isSolid: false, isRenderable: true, isPassable: true));
            registry.Register(new BlockDefinition(SnowDrift, "snow_drift", "Snow Drift", BlockCategory.Terrain, isSolid: false, isRenderable: true, isPassable: true));
            registry.Register(new BlockDefinition(SnowBlock,         "snow_block",         "Snow Block",         BlockCategory.Terrain, isSolid: true,  isRenderable: true, hardnessClass: BlockHardnessClass.Soft));


            return registry;
        }

        public void Register(BlockDefinition definition)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));

            if (definitionsById.ContainsKey(definition.Id))
                throw new InvalidOperationException($"Block ID is already registered: {definition.Id}");

            if (definitionsByCanonicalId.ContainsKey(definition.CanonicalId))
                throw new InvalidOperationException($"Block canonical ID is already registered: {definition.CanonicalId}");

            definitionsById.Add(definition.Id, definition);
            definitionsByCanonicalId.Add(definition.CanonicalId, definition);

            if (definition.Id.Value >= cachedArray.Length)
            {
                int newSize = Math.Max(cachedArray.Length * 2, definition.Id.Value + 1);
                var newArray = new BlockDefinition[newSize];
                Array.Copy(cachedArray, newArray, cachedArray.Length);
                cachedArray = newArray;
            }
            cachedArray[definition.Id.Value] = definition;
        }

        public BlockDefinition Get(BlockId id)
        {
            int val = id.Value;
            if (val >= 0 && val < cachedArray.Length)
            {
                BlockDefinition def = cachedArray[val];
                if (def != null)
                    return def;
            }

            if (!definitionsById.TryGetValue(id, out BlockDefinition definition))
                throw new KeyNotFoundException($"Block ID is not registered: {id}");

            return definition;
        }

        public bool TryGet(BlockId id, out BlockDefinition definition)
        {
            int val = id.Value;
            if (val >= 0 && val < cachedArray.Length)
            {
                definition = cachedArray[val];
                if (definition != null)
                    return true;
            }
            return definitionsById.TryGetValue(id, out definition);
        }

        public bool TryGetByCanonicalId(string canonicalId, out BlockDefinition definition)
        {
            if (string.IsNullOrWhiteSpace(canonicalId))
            {
                definition = null;
                return false;
            }

            return definitionsByCanonicalId.TryGetValue(canonicalId, out definition);
        }
    }

    public readonly struct BlockPosition : IEquatable<BlockPosition>
    {
        public BlockPosition(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public int X { get; }
        public int Y { get; }
        public int Z { get; }

        public bool Equals(BlockPosition other)
        {
            return X == other.X && Y == other.Y && Z == other.Z;
        }

        public override bool Equals(object obj)
        {
            return obj is BlockPosition other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = X;
                hash = (hash * 397) ^ Y;
                hash = (hash * 397) ^ Z;
                return hash;
            }
        }

        public override string ToString()
        {
            return $"({X}, {Y}, {Z})";
        }

        public static BlockPosition operator +(BlockPosition left, BlockPosition right)
        {
            return new BlockPosition(left.X + right.X, left.Y + right.Y, left.Z + right.Z);
        }

        public static bool operator ==(BlockPosition left, BlockPosition right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(BlockPosition left, BlockPosition right)
        {
            return !left.Equals(right);
        }
    }

    public readonly struct ChunkCoordinate : IEquatable<ChunkCoordinate>
    {
        public ChunkCoordinate(int x, int y, int z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public int X { get; }
        public int Y { get; }
        public int Z { get; }

        public static ChunkCoordinate FromBlockPosition(BlockPosition position, int chunkSize)
        {
            ValidateChunkSize(chunkSize);
            return new ChunkCoordinate(
                FloorDiv(position.X, chunkSize),
                FloorDiv(position.Y, chunkSize),
                FloorDiv(position.Z, chunkSize));
        }

        public static BlockPosition LocalPositionFromBlockPosition(BlockPosition position, int chunkSize)
        {
            ValidateChunkSize(chunkSize);
            return new BlockPosition(
                FloorMod(position.X, chunkSize),
                FloorMod(position.Y, chunkSize),
                FloorMod(position.Z, chunkSize));
        }

        public bool Equals(ChunkCoordinate other)
        {
            return X == other.X && Y == other.Y && Z == other.Z;
        }

        public override bool Equals(object obj)
        {
            return obj is ChunkCoordinate other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = X;
                hash = (hash * 397) ^ Y;
                hash = (hash * 397) ^ Z;
                return hash;
            }
        }

        public override string ToString()
        {
            return $"({X}, {Y}, {Z})";
        }

        public static bool operator ==(ChunkCoordinate left, ChunkCoordinate right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(ChunkCoordinate left, ChunkCoordinate right)
        {
            return !left.Equals(right);
        }

        static void ValidateChunkSize(int chunkSize)
        {
            if (chunkSize <= 0)
                throw new ArgumentOutOfRangeException(nameof(chunkSize), "Chunk size must be positive.");
        }

        static int FloorDiv(int value, int divisor)
        {
            int quotient = value / divisor;
            int remainder = value % divisor;
            return remainder < 0 ? quotient - 1 : quotient;
        }

        static int FloorMod(int value, int divisor)
        {
            int result = value % divisor;
            return result < 0 ? result + divisor : result;
        }
    }

    public readonly struct WorldBounds : IEquatable<WorldBounds>
    {
        // Imported saves and network snapshots must fit the live dense block array.
        // The largest Quest preset is 512 x 128 x 512. Allow taller, narrower worlds
        // within the same cell budget without multiplying untrusted dimensions first.
        public static bool FitsRuntimeBudget(int width, int height, int depth) =>
            width > 0 && width <= 512 && depth > 0 && depth <= 512 &&
            height > 0 && height <= 256 && width * height * depth <= 512 * 128 * 512;

        public WorldBounds(int width, int height, int depth)
        {
            if (width <= 0)
                throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0)
                throw new ArgumentOutOfRangeException(nameof(height));
            if (depth <= 0)
                throw new ArgumentOutOfRangeException(nameof(depth));

            Width = width;
            Height = height;
            Depth = depth;
        }

        public int Width { get; }
        public int Height { get; }
        public int Depth { get; }

        /// <summary>ADR 0013: the world extends this far from the core's centre on each axis.</summary>
        public const int FrontierLimit = 8192;

        /// <summary>Whether a position is inside the streamed world's limit: the core plus the
        /// frontier around it. Saves and the wire accept positions here, loaded or not.</summary>
        public bool WithinLimit(BlockPosition position) =>
            position.Y >= 0 && position.Y < Height && WithinLimit(position.X, position.Z);

        public bool WithinLimit(int x, int z)
        {
            int cx = Width / 2, cz = Depth / 2;
            return x >= cx - FrontierLimit && x < cx + FrontierLimit && z >= cz - FrontierLimit && z < cz + FrontierLimit;
        }

        public bool Contains(BlockPosition position)
        {
            return position.X >= 0 && position.X < Width &&
                   position.Y >= 0 && position.Y < Height &&
                   position.Z >= 0 && position.Z < Depth;
        }

        public bool Equals(WorldBounds other)
        {
            return Width == other.Width && Height == other.Height && Depth == other.Depth;
        }

        public override bool Equals(object obj)
        {
            return obj is WorldBounds other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Width;
                hash = (hash * 397) ^ Height;
                hash = (hash * 397) ^ Depth;
                return hash;
            }
        }

        public static bool operator ==(WorldBounds left, WorldBounds right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(WorldBounds left, WorldBounds right)
        {
            return !left.Equals(right);
        }
    }
}
