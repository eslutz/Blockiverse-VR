using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Survival
{
    // The set of crafting stations within reach of a player, packed as a bitmask. A recipe with
    // RequiredStation == None is always craftable, so Contains(None) is always true.
    public readonly struct CraftingStationSet : System.IEquatable<CraftingStationSet>
    {
        readonly int mask;

        CraftingStationSet(int mask) => this.mask = mask;

        public bool Equals(CraftingStationSet other) => mask == other.mask;

        public override bool Equals(object obj) => obj is CraftingStationSet other && Equals(other);

        public override int GetHashCode() => mask;

        public static CraftingStationSet None => default;

        public static CraftingStationSet Of(CraftingStation station) =>
            station == CraftingStation.None ? None : new CraftingStationSet(1 << (int)station);

        public CraftingStationSet With(CraftingStation station) =>
            station == CraftingStation.None ? this : new CraftingStationSet(mask | (1 << (int)station));

        public bool Contains(CraftingStation station) =>
            station == CraftingStation.None || (mask & (1 << (int)station)) != 0;

        public bool IsEmpty => mask == 0;
    }

    // Maps placed station blocks to the CraftingStation they provide and scans the world around a
    // player for stations in reach (voxel_survival_ruleset §8: crafting requires proximity to the
    // station). Used by the crafting UI to gate recipes and by the host to validate craft requests.
    public static class StationProximity
    {
        // Station interaction reach in blocks (cube radius around the player's feet/head position).
        public const int DefaultRadius = 4;

        static readonly Dictionary<BlockId, CraftingStation> StationForBlock = new()
        {
            { BlockRegistry.BuildTable,   CraftingStation.BuildTable },
            { BlockRegistry.ClayKiln,     CraftingStation.ClayKiln },
            { BlockRegistry.BellowsForge, CraftingStation.BellowsForge },
            { BlockRegistry.PrepBoard,    CraftingStation.PrepBoard },
            { BlockRegistry.MendBench,    CraftingStation.MendBench },
            { BlockRegistry.Campfire,     CraftingStation.Campfire },
            { BlockRegistry.Fireplace,    CraftingStation.Campfire },
        };

        public static bool TryGetStationForBlock(BlockId block, out CraftingStation station) =>
            StationForBlock.TryGetValue(block, out station);

        // Station identity alone cannot authorize cooking. Check live fuel even
        // when the menu was opened before the last tick of burn time.
        public static bool TryGetActiveStation(VoxelWorld world, BlockPosition cell, out CraftingStation station)
        {
            station = CraftingStation.None;
            if (world == null || !world.Contains(cell)) return false;
            var block = world.GetBlock(cell);
            if (block == BlockRegistry.Fireplace && !FireplaceFuel.Lit(world.GetBlockState(cell))) return false;
            return TryGetStationForBlock(block, out station);
        }

        // Scans the cube of `radius` blocks around `center` and returns every station found.
        // A visit is tied to a specific block. A recipe only needs a station of the given
        // type nearby, but that test alone could authorize a different kiln across the room.
        public static bool IsWithinRadius(BlockPosition center, BlockPosition target, int radius = DefaultRadius) =>
            System.Math.Abs((long)center.X - target.X) <= radius &&
            System.Math.Abs((long)center.Y - target.Y) <= radius &&
            System.Math.Abs((long)center.Z - target.Z) <= radius;

        public static CraftingStationSet ScanNearby(VoxelWorld world, BlockPosition center, int radius = DefaultRadius)
        {
            CraftingStationSet found = CraftingStationSet.None;
            if (world == null || radius < 0)
                return found;

            // ADR 0013: a station out in the frontier counts, so the box is not clamped to the
            // core; any cell that is not loaded is simply skipped. This is a player's reach, not a
            // lockstep simulation, so it may look across the core/frontier seam.
            WorldBounds bounds = world.Bounds;
            int minY = System.Math.Max(0, center.Y - radius);
            int maxY = System.Math.Min(bounds.Height - 1, center.Y + radius);

            for (int y = minY; y <= maxY; y++)
            for (int z = center.Z - radius; z <= center.Z + radius; z++)
            for (int x = center.X - radius; x <= center.X + radius; x++)
            {
                var cell = new BlockPosition(x, y, z);
                if (TryGetActiveStation(world, cell, out CraftingStation station))
                    found = found.With(station);
            }

            return found;
        }

        // True when `claimed` is None or actually present near `center` — the host-side check for
        // client craft/repair requests so a client cannot claim a station it is not standing at.
        public static bool ValidateClaim(VoxelWorld world, BlockPosition center, CraftingStation claimed, int radius = DefaultRadius)
        {
            if (claimed == CraftingStation.None)
                return true;
            return ScanNearby(world, center, radius).Contains(claimed);
        }
    }
}
