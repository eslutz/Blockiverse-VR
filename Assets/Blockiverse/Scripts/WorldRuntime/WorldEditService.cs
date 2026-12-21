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
    }

    public sealed class WorldEditService
    {
        readonly List<BlockChange[]> undoHistory = new();
        readonly List<BlockChange[]> redoHistory = new();

        BlockId[] clipboard;
        int clipboardWidth;
        int clipboardHeight;
        int clipboardDepth;

        public bool HasClipboard => clipboard != null;
        public int UndoCount => undoHistory.Count;
        public int RedoCount => redoHistory.Count;

        public void Reset()
        {
            undoHistory.Clear();
            redoHistory.Clear();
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
                changes.Add(new BlockChange(pos, world.GetBlock(pos), Tile(block, min, pos)));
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

                changes.Add(new BlockChange(pos, current, Tile(replacement, min, pos)));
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
            clipboard = new BlockId[volume];

            int idx = 0;
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
            for (int x = min.X; x <= max.X; x++)
                clipboard[idx++] = world.GetBlock(new BlockPosition(x, y, z));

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
                BlockId newBlock = clipboard[idx++];
                var pos = new BlockPosition(origin.X + x, origin.Y + y, origin.Z + z);
                BlockId previous = world.GetBlock(pos);
                if (newBlock == previous) continue;
                changes.Add(new BlockChange(pos, previous, newBlock));
            }

            if (changes.Count == 0)
                return WorldEditResult.Success;

            return ApplyRegion(world, changes);
        }

        public WorldEditResult Undo(VoxelWorld world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            if (undoHistory.Count == 0)
                return WorldEditResult.NothingToUndo;

            BlockChange[] changes = undoHistory[undoHistory.Count - 1];
            if (!AllLoaded(world, changes)) return WorldEditResult.OutOfBounds;
            if (!PreservesPairs(world, changes, undo: true)) return WorldEditResult.IncompleteFixture;
            undoHistory.RemoveAt(undoHistory.Count - 1);

            for (int i = changes.Length - 1; i >= 0; i--)
                world.SetBlock(changes[i].Position, changes[i].PreviousBlock);

            redoHistory.Add(changes);
            return WorldEditResult.Success;
        }

        public WorldEditResult Redo(VoxelWorld world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            if (redoHistory.Count == 0)
                return WorldEditResult.NothingToRedo;

            BlockChange[] changes = redoHistory[redoHistory.Count - 1];
            if (!AllLoaded(world, changes)) return WorldEditResult.OutOfBounds;
            if (!PreservesPairs(world, changes, undo: false)) return WorldEditResult.IncompleteFixture;
            redoHistory.RemoveAt(redoHistory.Count - 1);

            for (int i = 0; i < changes.Length; i++)
                world.SetBlock(changes[i].Position, changes[i].NewBlock);

            if (undoHistory.Count >= GameModeConstants.CreativeUndoHistoryLimit)
                undoHistory.RemoveAt(0);
            undoHistory.Add(changes);
            return WorldEditResult.Success;
        }

        void PushUndo(List<BlockChange> changes)
        {
            if (undoHistory.Count >= GameModeConstants.CreativeUndoHistoryLimit)
                undoHistory.RemoveAt(0);

            undoHistory.Add(changes.ToArray());
            redoHistory.Clear();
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
            if (!PreservesPairs(world, changes, undo: false)) return WorldEditResult.IncompleteFixture;
            foreach (var edit in changes) world.SetBlock(edit.Position, edit.NewBlock);
            PushUndo(changes);
            return WorldEditResult.Success;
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
            Dictionary<BlockPosition, BlockId> pieces = null;
            for (int i = 0; i < changes.Count; i++)
            {
                var edit = changes[i];
                var next = undo ? edit.PreviousBlock : edit.NewBlock;
                if (Furniture.TryPartner(edit.Position, next, out _, out _) ||
                    Furniture.TryPartner(edit.Position, world.GetBlock(edit.Position), out _, out _))
                    (pieces ??= new())[edit.Position] = next;
            }
            if (pieces == null) return true;
            foreach (var edit in pieces)
            {
                var pos = edit.Key;
                BlockId previous = world.GetBlock(pos);
                if (previous == edit.Value) continue;
                if (Furniture.TryPartner(pos, previous, out var oldCell, out var oldHalf) &&
                    world.Contains(oldCell) && After(oldCell) == oldHalf) return false;
                if (Furniture.TryPartner(pos, edit.Value, out var cell, out var half) &&
                    (!world.Contains(cell) || After(cell) != half)) return false;
            }
            return true;

            BlockId After(BlockPosition p) => pieces.TryGetValue(p, out var next) ? next : world.GetBlock(p);
        }

        static int ComputeVolume(BlockPosition min, BlockPosition max)
        {
            return (max.X - min.X + 1) * (max.Y - min.Y + 1) * (max.Z - min.Z + 1);
        }

        // ADR 0013: in a streamed world two loaded corners say nothing about the columns between
        // them, so check one cell in every column the region crosses. Columns are 16 blocks wide.
        static bool ContainedInWorld(VoxelWorld world, BlockPosition min, BlockPosition max)
        {
            if (!world.Contains(min) || !world.Contains(max)) return false;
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
