using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Gameplay
{
    /// <summary>A bounded timeline shared by offline regions and individual block edits.</summary>
    public sealed class CreativeEditHistory
    {
        readonly struct Edit
        {
            public readonly BlockChange Block;
            public readonly BlockChange[] Region;

            public Edit(BlockChange block, BlockChange[] region) { Block = block; Region = region; }
        }

        readonly List<Edit> undo = new();
        readonly List<Edit> redo = new();
        bool? pendingUndo;
        public int UndoCount => undo.Count;
        public int RedoCount => redo.Count;
        public bool Waiting => pendingUndo.HasValue;
        public bool LastReplayAccepted { get; private set; }
        public Func<BlockPosition, bool> Occupied { get; set; }

        public void Clear()
        {
            undo.Clear();
            redo.Clear();
            pendingUndo = null;
            LastReplayAccepted = false;
        }

        public void RecordBlock(BlockChange change) => Add(new Edit(change, null));
        internal void RecordRegion(BlockChange[] changes) => Add(new Edit(default, changes));

        void Add(Edit entry)
        {
            if (Waiting) throw new InvalidOperationException("Wait for the host to finish the previous edit.");
            if (undo.Count >= GameModeConstants.CreativeUndoHistoryLimit) undo.RemoveAt(0);
            undo.Add(entry);
            redo.Clear();
        }

        public WorldEditResult Replay(VoxelWorld world, bool reverse, Func<BlockChange, WorldEditResult> submit,
            bool allowRegions)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (Waiting) return WorldEditResult.Pending;
            var stack = reverse ? undo : redo;
            if (stack.Count == 0) return reverse ? WorldEditResult.NothingToUndo : WorldEditResult.NothingToRedo;
            var entry = stack[^1];
            WorldEditResult result;
            if (entry.Region != null)
            {
                if (!allowRegions) return WorldEditResult.Unavailable;
                result = WorldEditService.ReplayRegion(world, entry.Region, reverse, Occupied);
            }
            else
            {
                if (submit == null) return WorldEditResult.Unavailable;
                var change = entry.Block;
                // Even an undo is a normal conditional mutation. A stale
                // expectation never overwrites another player's intervening edit.
                result = submit(reverse
                    ? new BlockChange(change.Position, change.NewBlock, change.PreviousBlock)
                    : change);
            }
            if (result == WorldEditResult.Pending) pendingUndo = reverse;
            else if (result == WorldEditResult.Success) Complete(reverse);
            return result;
        }

        public void Acknowledge(bool accepted)
        {
            if (pendingUndo is not bool reverse) return;
            LastReplayAccepted = accepted;
            pendingUndo = null;
            if (accepted) Complete(reverse);
        }

        void Complete(bool reverse)
        {
            var from = reverse ? undo : redo;
            var to = reverse ? redo : undo;
            to.Add(from[^1]);
            from.RemoveAt(from.Count - 1);
        }
    }
}
