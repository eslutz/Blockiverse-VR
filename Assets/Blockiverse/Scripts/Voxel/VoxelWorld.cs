using System;
using System.Collections.Generic;

namespace Blockiverse.Voxel
{
    public readonly struct BlockChange
    {
        public BlockChange(BlockPosition position, BlockId previousBlock, BlockId newBlock)
        {
            Position = position;
            PreviousBlock = previousBlock;
            NewBlock = newBlock;
        }

        public BlockPosition Position { get; }
        public BlockId PreviousBlock { get; }
        public BlockId NewBlock { get; }
    }

    // Region files contain edits only. Missing revision fields identify pre-revision worlds.
    public enum TerrainRevision
    {
        Original = 0,
        SpacedVegetation = 1
    }

    public sealed class VoxelWorld
    {
        readonly BlockId[] blocks;
        readonly Dictionary<BlockPosition, BlockChange> changedBlocks = new();

        // Per-block state (save schema v1). SPARSE on purpose: the overwhelming majority of blocks
        // carry BlockState.Default, and a parallel array over the whole world would cost one int
        // per cell to record almost nothing. Entries are removed when a block changes, so state can
        // never outlive the block that owned it and re-attach to whatever is placed next.
        readonly Dictionary<BlockPosition, int> blockStates = new();

        // Read-only view of the simulation's sparse flow gradients. This is
        // derived from the cells on load, never serialized or replicated.
        IReadOnlyDictionary<BlockPosition, int> levels;
        public event Action<BlockPosition> FlowLevelChanged;
        public void BindFlowLevels(IReadOnlyDictionary<BlockPosition, int> field) => levels = field;
        public void NotifyFlowLevelChanged(BlockPosition position) => FlowLevelChanged?.Invoke(position);
        public bool HasFlowField => levels != null;
        public bool HasSupportedFlows => levels != null && levels.Count > 0;
        public int FlowLevel(BlockPosition cell) =>
            levels != null && levels.TryGetValue(cell, out int value) ? value : 0;

        public VoxelWorld(WorldBounds bounds, int chunkSize, int seed,
            TerrainRevision terrainRevision = TerrainRevision.Original)
        {
            if (chunkSize <= 0)
                throw new ArgumentOutOfRangeException(nameof(chunkSize));

            if (terrainRevision != TerrainRevision.Original && terrainRevision != TerrainRevision.SpacedVegetation)
                throw new ArgumentOutOfRangeException(nameof(terrainRevision));

            TerrainRevision = terrainRevision;
            Bounds = bounds;
            ChunkSize = chunkSize;
            Seed = seed;
            blocks = new BlockId[checked(bounds.Width * bounds.Height * bounds.Depth)];
        }

        public WorldBounds Bounds { get; }
        public int ChunkSize { get; }
        public int Seed { get; }
        public TerrainRevision TerrainRevision { get; }

        public event Action<BlockChange> BlockChanged;

        public BlockId GetBlock(BlockPosition position)
        {
            EnsureInBounds(position);
            return blocks[ToIndex(position)];
        }

        /// <summary>Per-block state bits (save schema v1), or BlockState.Default.</summary>
        public int GetBlockState(BlockPosition position)
        {
            return blockStates.TryGetValue(position, out int state) ? state : BlockState.Default;
        }

        /// <summary>Sets per-block state. Storing Default removes the entry rather than recording a
        /// zero, so the sparse map only ever holds blocks that actually differ.</summary>
        public void SetBlockState(BlockPosition position, int state)
        {
            if (state == BlockState.Default)
                blockStates.Remove(position);
            else
                blockStates[position] = state;
        }

        /// <summary>Every block position carrying non-default state. Persistence enumerates this.</summary>
        public IReadOnlyDictionary<BlockPosition, int> BlockStates => blockStates;

        public void SetBlock(BlockPosition position, BlockId block)
        {
            SetBlock(position, block, trackChange: true);
        }

        public void SetBlock(BlockPosition position, BlockId block, bool trackChange)
        {
            EnsureInBounds(position);

            int index = ToIndex(position);
            BlockId previous = blocks[index];

            if (previous == block)
                return;

            blocks[index] = block;

            // The block here changed, so any state the OLD block carried is stale. Without this a
            // player-placed (persistent) leaf that is broken and replaced would hand its exemption
            // to whatever is placed next, and the new block would silently inherit behaviour
            // nobody set on it.
            blockStates.Remove(position);

            var change = new BlockChange(position, previous, block);

            if (trackChange)
                RecordChangedBlock(change);

            BlockChanged?.Invoke(change);
        }

        public ChunkCoordinate GetChunkCoordinate(BlockPosition position)
        {
            EnsureInBounds(position);
            return ChunkCoordinate.FromBlockPosition(position, ChunkSize);
        }

        // Linear scan over the backing array — decodes a BlockPosition only for matches. Full-world
        // sweeps (e.g. leaf-decay seeding) must use this instead of per-position GetBlock, which pays
        // a bounds check and index computation on every block.
        public void CollectBlockPositions(BlockId block, ICollection<BlockPosition> results)
        {
            if (results == null)
                throw new ArgumentNullException(nameof(results));

            int width = Bounds.Width;
            int layer = width * Bounds.Depth;
            for (int i = 0; i < blocks.Length; i++)
            {
                if (blocks[i] != block)
                    continue;

                int y = i / layer;
                int remainder = i - y * layer;
                results.Add(new BlockPosition(remainder % width, y, remainder / width));
            }
        }

        public void CollectBlockPositions(ISet<BlockId> targetBlocks, ICollection<BlockPosition> results)
        {
            if (targetBlocks == null)
                throw new ArgumentNullException(nameof(targetBlocks));
            if (results == null)
                throw new ArgumentNullException(nameof(results));
            if (targetBlocks.Count == 0)
                return;

            int width = Bounds.Width;
            int layer = width * Bounds.Depth;
            for (int i = 0; i < blocks.Length; i++)
            {
                if (!targetBlocks.Contains(blocks[i]))
                    continue;

                int y = i / layer;
                int remainder = i - y * layer;
                results.Add(new BlockPosition(remainder % width, y, remainder / width));
            }
        }

        public IReadOnlyCollection<BlockChange> GetChangedBlocks()
        {
            return changedBlocks.Values;
        }

        public bool HasBlockChange(BlockPosition position) => changedBlocks.ContainsKey(position);

        public void ClearChangedBlocks()
        {
            changedBlocks.Clear();
        }

        void RecordChangedBlock(BlockChange change)
        {
            if (change.PreviousBlock == change.NewBlock)
                return;

            if (changedBlocks.TryGetValue(change.Position, out BlockChange existingChange))
            {
                if (existingChange.PreviousBlock == change.NewBlock)
                {
                    changedBlocks.Remove(change.Position);
                    return;
                }

                changedBlocks[change.Position] = new BlockChange(
                    change.Position,
                    existingChange.PreviousBlock,
                    change.NewBlock);
                return;
            }

            changedBlocks[change.Position] = change;
        }

        public bool IsChunkEmpty(ChunkCoordinate chunk)
        {
            int chunkSize = ChunkSize;
            int startX = chunk.X * chunkSize;
            int startY = chunk.Y * chunkSize;
            int startZ = chunk.Z * chunkSize;

            int width = Bounds.Width;
            int depth = Bounds.Depth;
            int height = Bounds.Height;

            int endX = Math.Min(startX + chunkSize, width);
            int endY = Math.Min(startY + chunkSize, height);
            int endZ = Math.Min(startZ + chunkSize, depth);

            BlockId air = BlockRegistry.Air;

            for (int y = startY; y < endY; y++)
            {
                int yOffset = y * depth * width;
                for (int z = startZ; z < endZ; z++)
                {
                    int index = startX + width * z + yOffset;
                    for (int x = startX; x < endX; x++)
                    {
                        if (blocks[index++] != air)
                            return false;
                    }
                }
            }

            return true;
        }

        int ToIndex(BlockPosition position)
        {
            return position.X + Bounds.Width * (position.Z + Bounds.Depth * position.Y);
        }

        void EnsureInBounds(BlockPosition position)
        {
            if (!Bounds.Contains(position))
                throw new ArgumentOutOfRangeException(nameof(position), $"Block position is outside world bounds: {position}");
        }
    }

    public sealed class SetBlockCommand
    {
        BlockChange? appliedChange;

        public SetBlockCommand(BlockPosition position, BlockId newBlock)
        {
            Position = position;
            NewBlock = newBlock;
        }

        public BlockPosition Position { get; }
        public BlockId NewBlock { get; }
        public bool HasAppliedChange => appliedChange.HasValue;
        public BlockChange AppliedChange => appliedChange ?? throw new InvalidOperationException("Block command has not executed.");

        public BlockChange Execute(VoxelWorld world)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));

            BlockId previous = world.GetBlock(Position);
            world.SetBlock(Position, NewBlock);
            appliedChange = new BlockChange(Position, previous, NewBlock);
            return appliedChange.Value;
        }

        public void Undo(VoxelWorld world)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            if (!appliedChange.HasValue)
                throw new InvalidOperationException("Cannot undo a block command before it has executed.");

            world.SetBlock(Position, appliedChange.Value.PreviousBlock);
        }
    }
}
