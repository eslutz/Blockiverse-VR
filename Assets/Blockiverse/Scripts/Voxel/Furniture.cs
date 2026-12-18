using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Voxel
{
    // The two halves are ordinary registered blocks in a save or late-join snapshot.
    // A live edit of either half describes both cells, including across a chunk edge.
    public static class Furniture
    {
        public static bool IsSeat(BlockId id) => id == B.Stool || id == B.Bench;
        public static bool IsBed(BlockId id) =>
            id == B.Bedroll || id == B.WoodenBed || id == B.WoodenBedFoot;
        public static bool IsSurface(BlockId id) => id == B.Table || id == B.Shelf;
        public static bool IsHatch(BlockId id) => id == B.TrapHatch || id == B.TrapHatchOpen;
        public static bool IsUpper(BlockId id) => id == B.DoorleafUpper || id == B.DoorleafUpperOpen;
        public static bool IsDoor(BlockId id) =>
            id == B.Doorleaf || id == B.DoorleafOpen || IsUpper(id) || IsHatch(id);
        public static bool IsOpen(BlockId id) =>
            id == B.DoorleafOpen || id == B.DoorleafUpperOpen || id == B.TrapHatchOpen;

        public static bool IsWoodwork(BlockId id) =>
            IsDoor(id) || IsSeat(id) || IsSurface(id) || id == B.WoodenBed || id == B.WoodenBedFoot;

        public static BlockId Toggle(BlockId id)
        {
            if (IsUpper(id)) return IsOpen(id) ? B.DoorleafUpper : B.DoorleafUpperOpen;
            if (IsHatch(id)) return IsOpen(id) ? B.TrapHatch : B.TrapHatchOpen;
            if (id == B.Doorleaf) return B.DoorleafOpen;
            return id == B.DoorleafOpen ? B.Doorleaf : id;
        }

        public static BlockPosition Anchor(BlockPosition position, BlockId id) =>
            id == B.WoodenBedFoot ? position + new BlockPosition(0, 0, -1) :
            IsUpper(id) ? position + new BlockPosition(0, -1, 0) : position;

        public static bool TryPartner(BlockPosition cell, BlockId id, out BlockPosition partner, out BlockId block)
        {
            if (id == B.WoodenBed || id == B.WoodenBedFoot)
            {
                bool head = id == B.WoodenBed;
                partner = cell + new BlockPosition(0, 0, head ? 1 : -1);
                block = head ? B.WoodenBedFoot : B.WoodenBed;
                return true;
            }
            if (IsDoor(id) && !IsHatch(id))
            {
                bool upper = IsUpper(id);
                partner = cell + new BlockPosition(0, upper ? -1 : 1, 0);
                block = upper ? (IsOpen(id) ? B.DoorleafOpen : B.Doorleaf)
                    : (IsOpen(id) ? B.DoorleafUpperOpen : B.DoorleafUpper);
                return true;
            }
            partner = default;
            block = B.Air;
            return false;
        }

        internal static bool ValidFootprint(VoxelWorld world, BlockChange edit)
        {
            bool oldPair = TryPartner(edit.Position, edit.PreviousBlock, out var oldCell, out var before);
            bool newPair = TryPartner(edit.Position, edit.NewBlock, out var newCell, out _);
            if (!oldPair && !newPair) return true;
            if (oldPair && newPair && oldCell != newCell) return false;
            var cell = newPair ? newCell : oldCell;
            // Never displace another block in the unseen second cell. A single inventory
            // slot and one undo record represent the whole placement.
            return world.Bounds.Contains(cell) && world.GetBlock(cell) == before;
        }
    }
}
