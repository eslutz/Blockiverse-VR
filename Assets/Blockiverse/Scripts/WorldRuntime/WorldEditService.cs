using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Gameplay
{
    public enum WorldEditResult
    {
        Success,
        VolumeLimitExceeded,
        OutOfBounds,
        NoClipboard,
        NothingToUndo,
        NothingToRedo,
        NothingToReplace,
        IncompleteFixture,
        Pending,
        Unavailable,
        Conflict,
        Occupied,
    }

    public sealed class WorldEditService
    {
        public CreativeEditHistory History { get; } = new();

        (BlockId Block, int State)[] clipboard;

        static BlockChange Plan(VoxelWorld world, BlockPosition pos, BlockId block) =>
            new(pos, world.GetBlock(pos), block, world.GetBlockState(pos),
                BlockState.ForPlacement(block, BlockRegistry.Default));
        int clipboardWidth;
        int clipboardHeight;
        int clipboardDepth;

        public bool HasClipboard => clipboard != null;
        public int UndoCount => History.UndoCount;
        public int RedoCount => History.RedoCount;

        public void Reset()
        {
            History.Clear();
            clipboard = null;
            clipboardWidth = 0;
            clipboardHeight = 0;
            clipboardDepth = 0;
        }

        public WorldEditResult Fill(VoxelWorld world, BlockPosition min, BlockPosition max, BlockId block)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            if (!ContainedInWorld(world, min, max))
                return WorldEditResult.OutOfBounds;

            int volume = ComputeVolume(min, max);

            if (volume > GameModeConstants.CreativeMaxFillVolume)
                return WorldEditResult.VolumeLimitExceeded;

            var changes = new List<BlockChange>(volume);
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
            for (int x = min.X; x <= max.X; x++)
            {
                var pos = new BlockPosition(x, y, z);
                changes.Add(Plan(world, pos, Tile(block, min, pos)));
            }
            return ApplyRegion(world, changes);
        }

        public WorldEditResult Replace(VoxelWorld world, BlockPosition min, BlockPosition max, BlockId target, BlockId replacement)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            if (!ContainedInWorld(world, min, max))
                return WorldEditResult.OutOfBounds;

            int volume = ComputeVolume(min, max);

            if (volume > GameModeConstants.CreativeMaxReplaceVolume)
                return WorldEditResult.VolumeLimitExceeded;

            var changes = new List<BlockChange>();

            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
            for (int x = min.X; x <= max.X; x++)
            {
                var pos = new BlockPosition(x, y, z);
                BlockId current = world.GetBlock(pos);

                if (current != target)
                    continue;

                changes.Add(Plan(world, pos, Tile(replacement, min, pos)));
            }

            if (changes.Count == 0)
                return WorldEditResult.NothingToReplace;

            return ApplyRegion(world, changes);
        }

        public WorldEditResult Delete(VoxelWorld world, BlockPosition min, BlockPosition max)
        {
            return Fill(world, min, max, BlockRegistry.Air);
        }

        public WorldEditResult Copy(VoxelWorld world, BlockPosition min, BlockPosition max)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            if (!ContainedInWorld(world, min, max))
                return WorldEditResult.OutOfBounds;

            int volume = ComputeVolume(min, max);

            if (volume > GameModeConstants.CreativeMaxCopyVolume)
                return WorldEditResult.VolumeLimitExceeded;

            clipboardWidth  = max.X - min.X + 1;
            clipboardHeight = max.Y - min.Y + 1;
            clipboardDepth  = max.Z - min.Z + 1;
            clipboard = new (BlockId, int)[volume];

            int idx = 0;
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
            for (int x = min.X; x <= max.X; x++)
            {
                var pos = new BlockPosition(x, y, z);
                var block = world.GetBlock(pos);
                clipboard[idx++] = (block, BlockState.ForPlacement(block, BlockRegistry.Default, world.GetBlockState(pos)));
            }

            return WorldEditResult.Success;
        }

        public WorldEditResult Paste(VoxelWorld world, BlockPosition origin)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            if (clipboard == null)
                return WorldEditResult.NoClipboard;

            var max = new BlockPosition(
                origin.X + clipboardWidth - 1,
                origin.Y + clipboardHeight - 1,
                origin.Z + clipboardDepth - 1);

            if (!ContainedInWorld(world, origin, max))
                return WorldEditResult.OutOfBounds;

            var changes = new List<BlockChange>(clipboard.Length);

            int idx = 0;
            for (int y = 0; y < clipboardHeight; y++)
            for (int z = 0; z < clipboardDepth; z++)
            for (int x = 0; x < clipboardWidth; x++)
            {
                var (newBlock, state) = clipboard[idx++];
                var pos = new BlockPosition(origin.X + x, origin.Y + y, origin.Z + z);
                BlockId previous = world.GetBlock(pos);
                changes.Add(new BlockChange(pos, previous, newBlock, world.GetBlockState(pos), state));
            }

            if (changes.Count == 0)
                return WorldEditResult.Success;

            return ApplyRegion(world, changes);
        }

        // Generate a single structure in an empty chunk first. The same generators used
        // by the terrain supply its cells. Check the entire footprint before committing
        // anything, so a clipped spawn or a split fixture cannot leave a partial edit.
        public WorldEditResult Spawn(VoxelWorld world, BlockPosition origin, bool tree)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            var stamp = new VoxelWorld(new WorldBounds(16, 16, 16), 16, world.Seed);
            var anchor = new BlockPosition(8, 0, 8);
            if (tree)
                new Blockiverse.WorldGen.VegetationService().PlaceCrownbranchTree(stamp, anchor, trackChange: true);
            else
                Blockiverse.WorldGen.StructureService.PlaceStructureAt(stamp, anchor.X, anchor.Y, anchor.Z,
                    world.Seed, trackChange: true);

            var changes = new List<BlockChange>();
            foreach (var cell in stamp.GetChangedBlocks())
            {
                var pos = origin + new BlockPosition(cell.Position.X - anchor.X, cell.Position.Y,
                    cell.Position.Z - anchor.Z);
                if (!world.Contains(pos)) return WorldEditResult.OutOfBounds;
                BlockId before = world.GetBlock(pos);
                if (tree && before != BlockRegistry.Air)
                {
                    if (cell.NewBlock == BlockRegistry.Leafmoss) continue;
                    return WorldEditResult.Occupied;
                }
                if (before != cell.NewBlock) changes.Add(new BlockChange(pos, before, cell.NewBlock, world.GetBlockState(pos), stamp.GetBlockState(cell.Position)));
            }
            return ApplyRegion(world, changes);
        }

        public WorldEditResult Undo(VoxelWorld world) => History.Replay(world, true, null, true);
        public WorldEditResult Redo(VoxelWorld world) => History.Replay(world, false, null, true);

        internal static WorldEditResult ReplayRegion(VoxelWorld world, BlockChange[] changes, bool undo,
            CreativeEditHistory history)
        {
            if (!AllLoaded(world, changes)) return WorldEditResult.OutOfBounds;
            if (!PreservesPairs(world, changes, undo)) return WorldEditResult.IncompleteFixture;
            // Check every cell first, so a conflict cannot leave a half-applied selection.
            if (WouldEnclosePlayer(changes, undo, history)) return WorldEditResult.Occupied;

            foreach (var change in changes)
                if (world.GetBlock(change.Position) != (undo ? change.NewBlock : change.PreviousBlock) ||
                    world.GetBlockState(change.Position) != (undo ? change.NewState : change.PreviousState))
                    return WorldEditResult.Conflict;
            for (int i = 0; i < changes.Length; ++i)
            {
                var edit = changes[undo ? changes.Length - 1 - i : i];
                world.ApplyCell(undo ? edit.Reverse() : edit);
            }
            return WorldEditResult.Success;
        }

        // In offline Creative the region editor writes raw cells. Plan the entire
        // selection first so a partial copy, overwrite or undo cannot split a fixture.
        static BlockId Tile(BlockId block, BlockPosition min, BlockPosition cell)
        {
            if (block == BlockRegistry.Doorleaf && ((cell.Y - min.Y) & 1) != 0) return BlockRegistry.DoorleafUpper;
            if (block == BlockRegistry.WoodenBed && ((cell.Z - min.Z) & 1) != 0) return BlockRegistry.WoodenBedFoot;
            return block;
        }

        WorldEditResult ApplyRegion(VoxelWorld world, List<BlockChange> changes)
        {
            if (History.Waiting) return WorldEditResult.Pending;
            if (!PreservesPairs(world, changes, undo: false)) return WorldEditResult.IncompleteFixture;
            if (WouldEnclosePlayer(changes, false, History)) return WorldEditResult.Occupied;
            changes.RemoveAll(change => change.PreviousBlock == change.NewBlock && change.PreviousState == change.NewState);
            if (changes.Count == 0) return WorldEditResult.Success;
            foreach (var edit in changes) world.ApplyCell(edit);
            History.RecordRegion(changes.ToArray());
            return WorldEditResult.Success;
        }

        static bool WouldEnclosePlayer(IReadOnlyList<BlockChange> changes, bool undo,
            CreativeEditHistory history)
        {
            if (history.Occupied == null && history.StairOccupied == null) return false;
            for (int i = 0; i < changes.Count; ++i)
            {
                var cell = changes[i];
                if (history.WouldEnclosePlayer(undo ? cell.Reverse() : cell)) return true;
            }
            return false;
        }

        // ADR 0013: history can outlive a frontier column. Refuse to replay until every edited
        // cell is loaded again, and keep the entry so the player can try once they return.
        static bool AllLoaded(VoxelWorld world, BlockChange[] changes)
        {
            foreach (var change in changes)
                if (!world.Contains(change.Position)) return false;
            return true;
        }

        static bool PreservesPairs(VoxelWorld world, IReadOnlyList<BlockChange> changes, bool undo)
        {
            Dictionary<BlockPosition, (BlockId block, int state)> pieces = null;
            for (int i = 0; i < changes.Count; i++)
            {
                var edit = changes[i];
                var next = undo ? edit.PreviousBlock : edit.NewBlock;
                int state = undo ? edit.PreviousState : edit.NewState;
                if (Furniture.TryPartner(edit.Position, next, out _, out _, state) ||
                    Furniture.TryPartner(edit.Position, world.GetBlock(edit.Position), out _, out _, world.GetBlockState(edit.Position)))
                    (pieces ??= new())[edit.Position] = (next, state);
            }
            if (pieces == null) return true;
            foreach (var edit in pieces)
            {
                var pos = edit.Key;
                BlockId previous = world.GetBlock(pos);
                int previousState = world.GetBlockState(pos);
                var (next, state) = edit.Value;
                if (previous == next && previousState == state) continue;
                if (Furniture.TryPartner(pos, previous, out var oldCell, out var oldHalf, previousState) &&
                    (!Furniture.TryPartner(pos, next, out var newCell, out _, state) || oldCell != newCell) &&
                    world.Contains(oldCell) && Matches(oldCell, oldHalf, previousState)) return false;
                if (Furniture.TryPartner(pos, next, out var cell, out var half, state) &&
                    (!world.Contains(cell) || !Matches(cell, half, state))) return false;
            }
            return true;

            bool Matches(BlockPosition p, BlockId expected, int state)
            {
                var candidate = pieces.TryGetValue(p, out var next) ? next : (world.GetBlock(p), world.GetBlockState(p));
                return candidate.Item1 == expected && (!Furniture.IsBed(expected) || candidate.Item2 == state);
            }
        }

        static int ComputeVolume(BlockPosition min, BlockPosition max)
        {
            // Live selections can span distant streamed columns. Reject a large
            // volume before multiplying the dimensions as 32-bit integers.
            long width = (long)max.X - min.X + 1, height = (long)max.Y - min.Y + 1, depth = (long)max.Z - min.Z + 1;
            if (width <= 0 || height <= 0 || depth <= 0 || width > int.MaxValue / height ||
                width * height > int.MaxValue / depth) return int.MaxValue;
            return (int)(width * height * depth);
        }

        // ADR 0013: in a streamed world two loaded corners say nothing about the columns between
        // them, so check one cell in every column the region crosses. Columns are 16 blocks wide.
        static bool ContainedInWorld(VoxelWorld world, BlockPosition min, BlockPosition max)
        {
            if (ComputeVolume(min, max) == int.MaxValue || !world.Contains(min) || !world.Contains(max)) return false;
            for (int cz = min.Z >> 4; cz <= max.Z >> 4; cz++)
            for (int cx = min.X >> 4; cx <= max.X >> 4; cx++)
            {
                var probe = new BlockPosition(Math.Max(min.X, cx << 4), min.Y, Math.Max(min.Z, cz << 4));
                if (!world.Contains(probe)) return false;
            }
            return true;
        }
    }
}
