namespace Blockiverse.Voxel
{
    public enum PathSurface : byte { None, Dirt, Gravel, Stone }

    /// <summary>
    /// Per-block state bits (save schema v1, vegetation ruleset §5).
    ///
    /// Stored as an int so the format has room to grow without another schema bump, but ONLY bits
    /// with a live consumer are declared here. Reserving named bits for features that do not exist
    /// yet produces exactly the trap this project already hit once with an unreachable render
    /// shape: a declaration that reads as supported and silently does nothing.
    ///
    /// The next bits this is expected to carry are `treeVariant` (which species' leaves/wood a
    /// block came from, so a pine forest and an oak meadow read differently rather than sharing one
    /// tile) and `axis` (log orientation, for horizontal beams). Neither is declared until it has
    /// art and a consumer.
    /// </summary>
    public static class BlockState
    {
        /// <summary>No state. What every block has unless something deliberately sets otherwise,
        /// and what every pre-v5 save loads as.</summary>
        public const int Default = 0;

        /// <summary>Player-placed: exempt from leaf decay.
        ///
        /// Leaf decay searches for a nearby log and removes leaves that have none. That is correct
        /// for a felled tree and wrong for a hedge someone built, which today rots for no reason
        /// the player can see. This bit is what separates the two.</summary>
        public const int Persistent = 1 << 0;

        // A bare override persists removal across regeneration of a surfaced road.
        public const int PathMask = 3 << 3;
        public const int ClearedPath = 1 << 5;
        public static PathSurface Surface(int state) => (PathSurface)((state & PathMask) >> 3);
        public static int PathState(PathSurface surface) => surface == PathSurface.None ? ClearedPath : (int)surface << 3;
        public static bool CanSurface(BlockId id) =>
            id == BlockRegistry.MeadowTurf || id == BlockRegistry.SnowcapTurf || id == BlockRegistry.DryTurf ||
            id == BlockRegistry.Rootsoil || id == BlockRegistry.LooseLoam || id == BlockRegistry.Claybed ||
            id == BlockRegistry.RiverSilt || id == BlockRegistry.PaleSand || id == BlockRegistry.ShingleGravel ||
            id == BlockRegistry.Snowpack || id == BlockRegistry.Graystone;
        public static bool ExposedGround(VoxelWorld world, BlockPosition cell)
        {
            var up = cell + new BlockPosition(0, 1, 0);
            return world.Contains(cell) && CanSurface(world.GetBlock(cell)) &&
                world.Contains(up) && world.GetBlock(up) == BlockRegistry.Air;
        }

        // Clockwise quarter turns from +Z. Keep bit zero exclusive to leaf persistence.
        public const int StairMask = 3 << 1;
        public static bool Directional(BlockId block) =>
            IsStair(block) || block == BlockRegistry.LanternPost || Furniture.IsBed(block);
        public static bool IsStair(BlockId block) =>
            block == BlockRegistry.WoodenStairs || block == BlockRegistry.CutstoneStairs;

        public static BlockPosition StairDirection(int state) => (state & StairMask) switch
        {
            2 => new BlockPosition(1, 0, 0),
            4 => new BlockPosition(0, 0, -1),
            6 => new BlockPosition(-1, 0, 0),
            _ => new BlockPosition(0, 0, 1)
        };

        public static int StairFacing(float x, float z, int last) =>
            x * x + z * z < .01f ? last & StairMask :
            System.Math.Abs(x) > System.Math.Abs(z) ? x > 0 ? 2 : 6 : z < 0 ? 4 : 0;

        public static float StairHeight(int state, float localX, float localZ)
        {
            var direction = StairDirection(state);
            float run = direction.X != 0 ? direction.X > 0 ? localX : 1 - localX :
                direction.Z > 0 ? localZ : 1 - localZ;
            return .25f * (1 + System.Math.Clamp((int)(run * 4), 0, 3));
        }

        // Only durable voxel properties transfer. Containers, owners and simulation
        // identities live outside this value and are never part of a clipboard.
        public static int ForPlacement(BlockId block, BlockRegistry registry, int source = Default)
        {
            // Creative catalog placement is supplied. Survival explicitly submits an empty hearth.
            if (block == BlockRegistry.Fireplace) return FireplaceFuel.FullState;
            if (CanSurface(block)) return source == ClearedPath ? ClearedPath : source & PathMask;
            if (Directional(block)) return source & StairMask;
            if (registry.TryGet(block, out var definition) && definition.DecaysWithoutSupport)
                return Persistent;
            return block == BlockRegistry.SparkFlare ? BurnFlare(source, 0, false) : Default;
        }

        // Each productive stage stores its completed growth periods. No random
        // growth rolls or per-frame writes are needed to survive a snapshot.
        public static int BerryCount(BlockId block) =>
            block == BlockRegistry.Berrybush_S5 ? 5 : block == BlockRegistry.Berrybush_S4 ? 4 :
            block == BlockRegistry.Berrybush_S3 ? 3 : block == BlockRegistry.Berrybush_S2 ? 2 :
            block == BlockRegistry.Berrybush_S1 ? 1 : 0;

        public static BlockId AfterHarvest(BlockId block) =>
            BerryCount(block) > 0 ? BlockRegistry.Berrybush : BlockRegistry.Air;

        public static bool ValidForReplay(BlockId block, int state, BlockRegistry registry) =>
            (block == BlockRegistry.Berrybush || BerryCount(block) is > 0 and < 5) &&
                state >= 0 && state < SimulationTime.GrowthPeriodsPerDay ||
            state == Default || state == ForPlacement(block, registry, state) ||
            block == BlockRegistry.Lantern && LanternFuel.IsValid(state) ||
            block == BlockRegistry.Fireplace && FireplaceFuel.IsValid(state) ||
            block == BlockRegistry.LanternPost && (state & ~StairMask) == LightSources.Generated ||
            state == LightSources.Generated && (block == BlockRegistry.LumenLamp || block == BlockRegistry.Glowwick);

        public static bool IsPersistent(int state) => (state & Persistent) != 0;

        // Spark flares store spent fuel in thirds of a simulation tick. This
        // avoids rounding a blizzard's 4/3 burn rate on every one-tick update.
        // Zero in an older save is a fresh flare. Bit zero belongs to leaves.
        public const int FlareLifetimeTicks = 45 * SimulationTime.TicksPerSecond;
        public const int FlareFuel = 3 * FlareLifetimeTicks;

        public static int BurnFlare(int state, int ticks, bool exposedBlizzard)
        {
            long spent = (uint)state >> 1;
            spent += (long)System.Math.Max(0, ticks) * (exposedBlizzard ? 4 : 3);
            return (int)System.Math.Min(spent, FlareFuel) << 1;
        }

        public static bool IsSpentFlare(int state) => ((uint)state >> 1) >= FlareFuel;
    }
}
