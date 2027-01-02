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

        // Bedrolls face the opposite direction to the two-block wooden bed.
        // Use the same footprint for clearance, lighting and occupancy.
        public static BlockPosition SleepFoot(BlockPosition head, BlockId id, int state = BlockState.Default)
        {
            var axis = BlockState.StairDirection(state);
            return id == B.Bedroll ? head + new BlockPosition(-axis.X, 0, -axis.Z) : head + axis;
        }

        // A rolled mat occupies one block, but a sleeper extends past its
        // short edge opposite the pillow. Edits can obstruct either cell.
        public static bool BedrollLegsClear(VoxelWorld world, BlockPosition mat)
        {
            var leg = SleepFoot(mat, B.Bedroll, world.GetBlockState(mat));
            var above = leg + new BlockPosition(0, 1, 0);
            return world.Contains(leg) && world.Contains(above) &&
                world.GetBlock(leg) == B.Air && world.GetBlock(above) == B.Air;
        }

        public static bool TryUsableWoodenBed(VoxelWorld world, BlockPosition head, out BlockPosition foot)
        {
            foot = default;
            if (!world.Contains(head) || world.GetBlock(head) != B.WoodenBed) return false;
            var up = new BlockPosition(0, 1, 0);
            int state = world.GetBlockState(head);
            foot = SleepFoot(head, B.WoodenBed, state);
            return world.Contains(head + up) && world.Contains(foot + up) &&
                world.GetBlock(foot) == B.WoodenBedFoot && world.GetBlockState(foot) == state &&
                world.GetBlock(head + up) == B.Air && world.GetBlock(foot + up) == B.Air;
        }

        public static bool IsSurface(BlockId id) => id == B.Table || id == B.Shelf;
        public static bool IsHatch(BlockId id) => id == B.TrapHatch || id == B.TrapHatchOpen;
        public static bool IsUpper(BlockId id) => id == B.DoorleafUpper || id == B.DoorleafUpperOpen;
        public static bool IsDoor(BlockId id) =>
            id == B.Doorleaf || id == B.DoorleafOpen || IsUpper(id) || IsHatch(id);
        public static bool IsOpen(BlockId id) =>
            id == B.DoorleafOpen || id == B.DoorleafUpperOpen || id == B.TrapHatchOpen;

        public static bool IsWoodwork(BlockId id) =>
            IsDoor(id) || IsSeat(id) || IsSurface(id) || id == B.WoodenBed || id == B.WoodenBedFoot;

        // Unit vector from the lower cell toward its hinge. Adjacent leaves
        // define the wall axis before jambs do, even when just one is open.
        // Interior leaves in a longer run break ties on a fixed coordinate
        // parity so one edit cannot rehinge distant doors in another chunk.
        public static BlockPosition DoorHinge(VoxelWorld world, BlockRegistry registry, BlockPosition lower)
        {
            var mount = world.DoorFrame(lower);
            if (mount.X != 0) return new BlockPosition(mount.X, 0, 0);
            BlockId Neighbor(int x, int z)
            {
                var cell = lower + new BlockPosition(x, 0, z);
                return world.Contains(cell) ? world.GetBlock(cell) : B.Air;
            }

            static int Leaf(BlockId id) => id == B.Doorleaf || id == B.DoorleafOpen ? 1 : 0;
            int Jamb(BlockId id) => registry.Get(id).IsSolid && registry.Get(id).HasGroundCollider &&
                !IsWoodwork(id) ? 1 : 0;
            BlockId west = Neighbor(-1, 0), east = Neighbor(1, 0);
            BlockId south = Neighbor(0, -1), north = Neighbor(0, 1);
            int x = Leaf(west) + Leaf(east), z = Leaf(south) + Leaf(north);
            bool alongZ = z != x ? z > x : Jamb(south) + Jamb(north) > Jamb(west) + Jamb(east);
            BlockId low = alongZ ? south : west, high = alongZ ? north : east;
            int sign = (Leaf(low) + Leaf(high)) switch
            {
                1 => Leaf(low) == 1 ? 1 : -1,
                2 => ((alongZ ? lower.Z : lower.X) & 1) == 0 ? 1 : -1,
                _ => Jamb(high) > Jamb(low) ? 1 : -1
            };
            return alongZ ? new BlockPosition(0, 0, sign) : new BlockPosition(sign, 0, 0);
        }

        // Signed face axis of the timber panel. Magnitude 1/2/3 denotes X/Y/Z,
        // sign denotes the low or high edge. Both mesh rails and baked rays use this frame.
        public const float DoorStileInset = .75f;
        public const float DoorStileDepth = 2f;

        public static BlockPosition DoorMount(VoxelWorld world, BlockRegistry registry, BlockPosition cell, BlockId leaf)
        {
            if (IsHatch(leaf)) return default;
            var lower = Anchor(cell, leaf);
            var frame = world.DoorFrame(lower);
            return frame.X == 0 ? DoorHinge(world, registry, lower) : frame;
        }

        public static sbyte PanelAxis(BlockId leaf, BlockPosition hinge)
        {
            bool open = IsOpen(leaf);
            if (IsHatch(leaf) && !open) return 2;
            int axis = (hinge.Z != 0) != open ? 1 : 3;
            bool high = open ? hinge.X > 0 || hinge.Z > 0 : hinge.Y > 0;
            return (sbyte)(high ? axis : -axis);
        }

        // Block definitions are immutable. Classify once when the registry
        // is constructed instead of walking every fixture list on every step.
        internal static bool ClassifyWalkingSupport(BlockDefinition floor) =>
            floor.HasGroundCollider && floor.IsSolid && !floor.DecaysWithoutSupport &&
            floor.Category != BlockCategory.Station && !IsWoodwork(floor.Id) && !IsBed(floor.Id) &&
            floor.Id != B.StorageCrate && floor.Id != B.PantryJar && floor.Id != B.ReedBasket &&
            floor.Id != B.PondBasket && floor.Id != B.ToolRack;

        // A seat exit needs flat footing. Walkers can also use individual treads.
        public static bool CanStandOn(BlockDefinition floor) => floor.SupportsWalking && !BlockState.IsStair(floor.Id);

        public static BlockId Toggle(BlockId id)
        {
            if (IsUpper(id)) return IsOpen(id) ? B.DoorleafUpper : B.DoorleafUpperOpen;
            if (IsHatch(id)) return IsOpen(id) ? B.TrapHatch : B.TrapHatchOpen;
            if (id == B.Doorleaf) return B.DoorleafOpen;
            return id == B.DoorleafOpen ? B.Doorleaf : id;
        }

        public static BlockPosition Anchor(BlockPosition position, BlockId id, int state = BlockState.Default) =>
            (id == B.WoodenBedFoot || IsUpper(id)) && TryPartner(position, id, out var anchor, out _, state)
                ? anchor : position;

        public static bool TryPartner(BlockPosition cell, BlockId id, out BlockPosition partner, out BlockId block,
            int state = BlockState.Default)
        {
            if (id == B.WoodenBed || id == B.WoodenBedFoot)
            {
                bool head = id == B.WoodenBed;
                var axis = BlockState.StairDirection(state);
                partner = head ? cell + axis : cell + new BlockPosition(-axis.X, 0, -axis.Z);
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
            bool oldPair = TryPartner(edit.Position, edit.PreviousBlock, out var oldCell, out var before, edit.PreviousState);
            bool newPair = TryPartner(edit.Position, edit.NewBlock, out var newCell, out _, edit.NewState);
            if (!oldPair && !newPair) return true;
            if (oldPair && newPair && oldCell != newCell) return false;
            var cell = newPair ? newCell : oldCell;
            // Never displace another block in the unseen second cell. A single inventory
            // slot and one undo record represent the whole placement.
            return world.Contains(cell) && world.GetBlock(cell) == before &&
                (!oldPair || !IsBed(before) || world.GetBlockState(cell) == edit.PreviousState);
        }
    }
}
