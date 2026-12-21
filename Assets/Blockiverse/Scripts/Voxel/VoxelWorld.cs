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
        // ADR 0013 step 1: 16³ storage chunks, each a ushort palette index per
        // cell. A missing chunk is air and a chunk holding one block keeps no
        // cell array, so open sky and solid rock cost almost nothing. Storage
        // chunks are independent of ChunkSize, which callers use for meshing.
        sealed class Chunk
        {
            public BlockId[] Palette = new BlockId[4];
            public int Count;
            public ushort[] Cells; // null while every cell is Palette[0]
            int lastValue = -1;
            ushort lastIndex;

            public Chunk(BlockId fill)
            {
                Palette[0] = fill;
                Count = 1;
            }

            public BlockId Get(int local) => Cells == null ? Palette[0] : Palette[Cells[local]];

            public void Set(int local, BlockId block)
            {
                if (Cells == null) Cells = new ushort[CellsPerChunk];
                Cells[local] = IndexOf(block);
            }

            ushort IndexOf(BlockId block)
            {
                if (block.Value == lastValue) return lastIndex;
                int i = 0;
                while (i < Count && Palette[i] != block) i++;
                if (i == Count)
                {
                    if (Count == Palette.Length) Array.Resize(ref Palette, Count * 2);
                    Palette[Count++] = block;
                }
                lastValue = block.Value;
                lastIndex = (ushort)i;
                return lastIndex;
            }
        }

        const int Shift = 4, Edge = 1 << Shift, Mask = Edge - 1, CellsPerChunk = Edge * Edge * Edge;
        readonly Chunk[] chunks;
        readonly int chunksX, chunksZ;
        // Sparse and derived. No scan of the world when a resident changes shifts.
        readonly HashSet<BlockPosition> restPlaces = new();
        public HashSet<BlockPosition>.Enumerator RestPlaces() => restPlaces.GetEnumerator();
        static bool RestPlace(BlockId id) => Furniture.IsSeat(id) || id == BlockRegistry.Bedroll || id == BlockRegistry.WoodenBed;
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
            chunksX = (bounds.Width + Mask) >> Shift;
            chunksZ = (bounds.Depth + Mask) >> Shift;
            int chunksY = (bounds.Height + Mask) >> Shift;
            chunks = new Chunk[checked(chunksX * chunksY * chunksZ)];
        }

        public WorldBounds Bounds { get; }
        public int ChunkSize { get; }
        public int Seed { get; }
        public TerrainRevision TerrainRevision { get; }

        public event Action<BlockChange> BlockChanged;

        public BlockId GetBlock(BlockPosition position)
        {
            EnsureInBounds(position);
            var chunk = chunks[ChunkIndex(position.X >> Shift, position.Y >> Shift, position.Z >> Shift)];
            return chunk == null ? BlockRegistry.Air : chunk.Get(Local(position.X, position.Y, position.Z));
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
            if (WriteCell(position, block, trackChange, out var change))
                BlockChanged?.Invoke(change);
        }

        // The authority preflights both cells. Apply an ordered edit as one operation so
        // even the first mesh, light or navigation callback sees the entire fixture.
        // Do not use this for snapshot loading or world generation (already per cell).
        public void ApplyPlayerEdit(BlockChange edit, bool trackChange)
        {
            bool paired = Furniture.TryPartner(edit.Position, edit.NewBlock, out var other, out var next);
            if (!paired)
                paired = Furniture.TryPartner(edit.Position, edit.PreviousBlock, out other, out _);
            if (paired) EnsureInBounds(other);
            bool primary = WriteCell(edit.Position, edit.NewBlock, trackChange, out var change);
            BlockChange companion = default;
            bool secondary = paired && WriteCell(other, next, trackChange, out companion);
            if (primary) BlockChanged?.Invoke(change);
            if (secondary) BlockChanged?.Invoke(companion);
        }

        bool WriteCell(BlockPosition position, BlockId block, bool trackChange, out BlockChange change)
        {
            EnsureInBounds(position);

            int index = ChunkIndex(position.X >> Shift, position.Y >> Shift, position.Z >> Shift);
            int local = Local(position.X, position.Y, position.Z);
            var chunk = chunks[index];
            BlockId previous = chunk == null ? BlockRegistry.Air : chunk.Get(local);

            change = new BlockChange(position, previous, block);
            if (previous == block)
                return false;

            if (chunk == null) chunks[index] = chunk = new Chunk(BlockRegistry.Air);
            chunk.Set(local, block);
            if (RestPlace(previous)) restPlaces.Remove(position);
            if (RestPlace(block)) restPlaces.Add(position);

            // The block here changed, so any state the OLD block carried is stale. Without this a
            // player-placed (persistent) leaf that is broken and replaced would hand its exemption
            // to whatever is placed next, and the new block would silently inherit behaviour
            // nobody set on it.
            blockStates.Remove(position);

            if (trackChange)
                RecordChangedBlock(change);
            return true;
        }

        public ChunkCoordinate GetChunkCoordinate(BlockPosition position)
        {
            EnsureInBounds(position);
            return ChunkCoordinate.FromBlockPosition(position, ChunkSize);
        }

        // Visits cells in the same order as the old dense array (y, then z, then x)
        // so every caller sees identical results. Chunks that cannot hold a match
        // are skipped a row at a time; positions are decoded only for matches.
        public void CollectBlockPositions(BlockId block, ICollection<BlockPosition> results)
        {
            if (results == null)
                throw new ArgumentNullException(nameof(results));
            Collect(id => id == block, results);
        }

        public void CollectBlockPositions(ISet<BlockId> targetBlocks, ICollection<BlockPosition> results)
        {
            if (targetBlocks == null)
                throw new ArgumentNullException(nameof(targetBlocks));
            if (results == null)
                throw new ArgumentNullException(nameof(results));
            if (targetBlocks.Count == 0)
                return;
            Collect(targetBlocks.Contains, results);
        }

        void Collect(Func<BlockId, bool> match, ICollection<BlockPosition> results)
        {
            int width = Bounds.Width, depth = Bounds.Depth, height = Bounds.Height;
            bool air = match(BlockRegistry.Air);
            var hits = new bool[8];
            for (int y = 0; y < height; y++)
            for (int z = 0; z < depth; z++)
            for (int cx = 0; cx < chunksX; cx++)
            {
                var chunk = chunks[ChunkIndex(cx, y >> Shift, z >> Shift)];
                int startX = cx << Shift, endX = Math.Min(startX + Edge, width);
                if (chunk == null)
                {
                    if (air)
                        for (int x = startX; x < endX; x++) results.Add(new BlockPosition(x, y, z));
                    continue;
                }
                if (hits.Length < chunk.Count) hits = new bool[chunk.Palette.Length];
                bool any = false;
                for (int i = 0; i < chunk.Count; i++) any |= hits[i] = match(chunk.Palette[i]);
                if (!any) continue;
                if (chunk.Cells == null)
                {
                    for (int x = startX; x < endX; x++) results.Add(new BlockPosition(x, y, z));
                    continue;
                }
                int row = Local(startX, y, z);
                for (int x = startX; x < endX; x++)
                    if (hits[chunk.Cells[row + (x - startX)]]) results.Add(new BlockPosition(x, y, z));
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
            int endX = Math.Min(startX + chunkSize, Bounds.Width);
            int endY = Math.Min(startY + chunkSize, Bounds.Height);
            int endZ = Math.Min(startZ + chunkSize, Bounds.Depth);

            for (int y = startY; y < endY; y++)
            for (int z = startZ; z < endZ; z++)
            for (int x = startX; x < endX; x++)
            {
                var stored = chunks[ChunkIndex(x >> Shift, y >> Shift, z >> Shift)];
                if (stored == null || stored.Cells == null && stored.Palette[0] == BlockRegistry.Air)
                {
                    // Skip the rest of this storage chunk's row.
                    x |= Mask;
                    continue;
                }
                if (stored.Get(Local(x, y, z)) != BlockRegistry.Air)
                    return false;
            }

            return true;
        }

        int ChunkIndex(int cx, int cy, int cz) => cx + chunksX * (cz + chunksZ * cy);

        static int Local(int x, int y, int z) => (x & Mask) | (z & Mask) << Shift | (y & Mask) << (2 * Shift);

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
            var change = new BlockChange(Position, previous, NewBlock);
            world.ApplyPlayerEdit(change, trackChange: true);
            appliedChange = change;
            return appliedChange.Value;
        }

        public void Undo(VoxelWorld world)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            if (!appliedChange.HasValue)
                throw new InvalidOperationException("Cannot undo a block command before it has executed.");

            world.ApplyPlayerEdit(new BlockChange(Position, NewBlock, appliedChange.Value.PreviousBlock), trackChange: true);
        }
    }
}
