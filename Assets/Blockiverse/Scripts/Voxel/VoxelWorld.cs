using System;
using System.Collections.Generic;

namespace Blockiverse.Voxel
{
    public enum WorldDifficulty { Normal = 0, Easy = 1, Hard = 2 }

    public readonly struct BlockChange
    {
        public BlockChange(BlockPosition position, BlockId previousBlock, BlockId newBlock,
            int previousState = BlockState.Default, int newState = BlockState.Default)
        {
            Position = position;
            PreviousBlock = previousBlock;
            PreviousState = previousState;
            NewState = newState;
            NewBlock = newBlock;
        }

        public BlockPosition Position { get; }
        public int PreviousState { get; }
        public int NewState { get; }
        public BlockChange Reverse() => new(Position, NewBlock, PreviousBlock, NewState, PreviousState);
        public BlockId PreviousBlock { get; }
        public BlockId NewBlock { get; }
    }

    // Region files contain edits only. Missing revision fields identify pre-revision worlds.
    public enum TerrainRevision
    {
        Original = 0,
        SpacedVegetation = 1,
        GradedSettlements = 2,
        StructurePilot = 3
    }

    public sealed partial class VoxelWorld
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
            // Snapshots that share this piece. While there are any, a write goes to a copy.
            public int Readers;

            public Chunk(BlockId fill)
            {
                Palette[0] = fill;
                Count = 1;
            }

            public Chunk Copy()
            {
                var copy = new Chunk(Palette[0]) { Palette = (BlockId[])Palette.Clone(), Count = Count };
                if (Cells != null) copy.Cells = (ushort[])Cells.Clone();
                return copy;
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
        readonly int chunksX, chunksY, chunksZ;

        // ADR 0013 step 3: chunk columns beyond the generated core, keyed by chunk
        // column. Only loaded columns exist; everything else is outside the world.
        readonly Dictionary<long, Chunk[]> frontier = new();
        long lastKey = long.MinValue;
        Chunk[] lastColumn;

        static long ColumnKey(int cx, int cz) => (long)cx << 32 | (uint)cz;
        // Immutable once terrain generation completes. Rebuilt from the same plan
        // during save replay and late join, independent of current door state.
        Dictionary<BlockPosition, BlockPosition> doorFrames;
        public void RegisterDoorFrame(BlockPosition lower, bool right, bool positiveZ)
        {
            doorFrames ??= new Dictionary<BlockPosition, BlockPosition>();
            doorFrames[lower] = new BlockPosition(right ? 1 : -1, positiveZ ? 1 : 0, 0);
        }
        public BlockPosition DoorFrame(BlockPosition lower) =>
            doorFrames != null && doorFrames.TryGetValue(lower, out var mount) ? mount : default;

        // Sparse and derived. No scan of the world when a resident changes shifts.
        readonly HashSet<BlockPosition> lanterns = new();
        public HashSet<BlockPosition>.Enumerator Lanterns() => lanterns.GetEnumerator();
        // Keep cooking hearths out of Wickkeeper routes and settlement lighting checks.
        readonly HashSet<BlockPosition> fireplaces = new();
        public HashSet<BlockPosition>.Enumerator Fireplaces() => fireplaces.GetEnumerator();

        // Immutable once published. Workers share the exact result even when
        // an emitter ray touches a hood that extends beyond the snapshot.
        public sealed class HearthOpenings
        {
            static readonly HashSet<BlockPosition> Empty = new();
            readonly HashSet<BlockPosition> cells;
            public bool Contains(BlockPosition p) => cells.Contains(p);
            public HashSet<BlockPosition>.Enumerator GetEnumerator() => cells.GetEnumerator();

            internal HearthOpenings(VoxelWorld world)
            {
                HashSet<BlockPosition> openings = null;
                foreach (var p in world.fireplaces)
                {
                    // Only the southwest corner of a rectangle needs to resolve
                    // the complete layout. Short and unshaped flues stay opaque.
                    if (!world.TryGetLoadedBlock(new BlockPosition(p.X, p.Y + 2, p.Z), out var id) ||
                        id != BlockRegistry.Chimney ||
                        world.fireplaces.Contains(new BlockPosition(p.X - 1, p.Y, p.Z)) ||
                        world.fireplaces.Contains(new BlockPosition(p.X, p.Y, p.Z - 1))) continue;
                    var shape = HearthLayout.Describe(world, p);
                    if (shape.Rise <= 1) continue;
                    openings ??= new HashSet<BlockPosition>();
                    for (int x = p.X; x <= shape.Stack.X + shape.EastSpan; ++x)
                    for (int z = p.Z; z <= shape.Stack.Z + shape.NorthSpan; ++z)
                    for (int y = p.Y + 1; y < shape.Stack.Y; ++y)
                        openings.Add(new BlockPosition(x, y, z));
                }
                cells = openings ?? Empty;
            }
        }

        HearthOpenings hearthOpenings;
        public HearthOpenings Openings => hearthOpenings ??= new HearthOpenings(this);

        void InvalidateHearth(BlockId before, BlockId after)
        {
            if (hearthOpenings != null && (before == BlockRegistry.Chimney || after == BlockRegistry.Chimney ||
                before == BlockRegistry.Fireplace || after == BlockRegistry.Fireplace)) hearthOpenings = null;
        }

        readonly HashSet<BlockPosition> restPlaces = new();
        public HashSet<BlockPosition>.Enumerator RestPlaces() => restPlaces.GetEnumerator();
        static bool RestPlace(BlockId id) => Furniture.IsSeat(id) || id == BlockRegistry.Bedroll || id == BlockRegistry.WoodenBed;
        readonly Dictionary<BlockPosition, BlockChange> changedBlocks = new();
        readonly Dictionary<long, HashSet<BlockPosition>> editsByColumn = new();
        readonly Dictionary<long, HashSet<BlockPosition>> statesByColumn = new();

        void Index(Dictionary<long, HashSet<BlockPosition>> index, BlockPosition cell, bool add)
        {
            // The worker snapshot also needs core columns of sparse state (stairs and paths).
            if (ReferenceEquals(index, editsByColumn) && InCoreColumn(cell.X, cell.Z)) return;
            long key = ColumnKey(cell.X >> Shift, cell.Z >> Shift);
            if (!index.TryGetValue(key, out var cells))
            {
                if (!add) return;
                index.Add(key, cells = new HashSet<BlockPosition>());
            }
            if (add) cells.Add(cell);
            else if (cells.Remove(cell) && cells.Count == 0) index.Remove(key);
        }

        void StoreChange(BlockChange change)
        {
            changedBlocks[change.Position] = change;
            Index(editsByColumn, change.Position, true);
        }

        void ForgetChange(BlockPosition cell)
        {
            if (changedBlocks.Remove(cell)) Index(editsByColumn, cell, false);
        }

        // Per-block state (save schema v1). SPARSE on purpose: the overwhelming majority of blocks
        // carry BlockState.Default, and a parallel array over the whole world would cost one int
        // per cell to record almost nothing. Entries are removed when a block changes, so state can
        // never outlive the block that owned it and re-attach to whatever is placed next.
        readonly Dictionary<BlockPosition, int> blockStates = new();

        // Read-only view of the simulation's sparse flow gradients. This is
        // derived from the cells on load, never serialized or replicated.
        IReadOnlyDictionary<BlockPosition, int> levels;
        public event Action<BlockPosition> FlowLevelChanged;
        // Changes whenever loaded blocks or flow heights can differ from the last
        // read. Column streaming fires no BlockChanged, so a consumer that caches
        // a terrain query compares this instead of rescanning every frame.
        public uint ContentStamp { get; private set; }
        public void BindFlowLevels(IReadOnlyDictionary<BlockPosition, int> field)
        {
            levels = field;
            ContentStamp++;
        }
        public void NotifyFlowLevelChanged(BlockPosition position)
        {
            ContentStamp++;
            FlowLevelChanged?.Invoke(position);
        }
        public bool HasFlowField => levels != null;
        public bool HasSupportedFlows => levels != null && levels.Count > 0;
        public int FlowLevel(BlockPosition cell) =>
            levels != null && levels.TryGetValue(cell, out int value) ? value : 0;

        public VoxelWorld(WorldBounds bounds, int chunkSize, int seed,
            TerrainRevision terrainRevision = TerrainRevision.Original)
        {
            if (chunkSize <= 0)
                throw new ArgumentOutOfRangeException(nameof(chunkSize));

            if (terrainRevision is not (TerrainRevision.Original or TerrainRevision.SpacedVegetation or
                TerrainRevision.GradedSettlements or TerrainRevision.StructurePilot))
                throw new ArgumentOutOfRangeException(nameof(terrainRevision));

            TerrainRevision = terrainRevision;
            Bounds = bounds;
            ChunkSize = chunkSize;
            Seed = seed;
            chunksX = (bounds.Width + Mask) >> Shift;
            chunksZ = (bounds.Depth + Mask) >> Shift;
            chunksY = (bounds.Height + Mask) >> Shift;
            chunks = new Chunk[checked(chunksX * chunksY * chunksZ)];
        }

        public WorldBounds Bounds { get; }
        public int ChunkSize { get; }
        public WorldCalendar Calendar { get; set; } = WorldCalendar.Dawn;
        public WorldCreationOptions CreationOptions { get; set; }
        // The server owns the grant ledger. It survives empty inventories and stash eviction.
        // Clients choose their identities and the manifest that stores these is capped at 1 MiB,
        // so the oldest entry leaves first. That player can only ever receive a second kit.
        public const int MaxStarterRecipients = 4096;
        readonly List<string> starterRecipients = new();
        public IReadOnlyList<string> StarterRecipients => starterRecipients;
        public bool HasStarterRecipient(string identity) => starterRecipients.Contains(identity);

        public void AddStarterRecipient(string identity)
        {
            if (string.IsNullOrEmpty(identity) || starterRecipients.Contains(identity)) return;
            if (starterRecipients.Count >= MaxStarterRecipients) starterRecipients.RemoveAt(0);
            starterRecipients.Add(identity);
        }

        public void ForgetStarterRecipient(string identity) => starterRecipients.Remove(identity);

        public void RestoreStarterRecipients(IEnumerable<string> saved)
        {
            starterRecipients.Clear();
            if (saved == null) return;
            var seen = new HashSet<string>();
            foreach (string identity in saved)
                if (!string.IsNullOrEmpty(identity) && seen.Add(identity)) starterRecipients.Add(identity);
            int excess = starterRecipients.Count - MaxStarterRecipients;
            if (excess > 0) starterRecipients.RemoveRange(0, excess);
        }
        public WorldDifficulty Difficulty { get; set; }
        public int DayTicks => SimulationTime.DayTicks(Calendar);
        public int GrowthIntervalTicks => DayTicks / SimulationTime.GrowthPeriodsPerDay;
        public int Seed { get; }
        public TerrainRevision TerrainRevision { get; }

        public event Action<BlockChange> BlockChanged;

        public BlockId GetBlock(BlockPosition position)
        {
            var store = Store(position, out int index);
            var chunk = store[index];
            return chunk == null ? BlockRegistry.Air : chunk.Get(Local(position.X, position.Y, position.Z));
        }

        // A loaded empty section is air. An absent column ends a ray, even
        // when a saved change for that column exists in the world journal.
        public bool TryGetLoadedBlock(BlockPosition position, out BlockId block)
        {
            var store = FindStore(position, out int index);
            var chunk = store?[index];
            block = chunk == null ? BlockRegistry.Air : chunk.Get(Local(position.X, position.Y, position.Z));
            return store != null;
        }

        // Read a contiguous X row, resolving storage only once per section. A
        // missing frontier section is outside the map, distinct from loaded air.
        public void ReadRow(BlockPosition start, BlockRegistry registry, Span<BlockDefinition> result)
        {
            int x = start.X;
            while (!result.IsEmpty)
            {
                int count = Math.Min(Edge - (x & Mask), result.Length);
                if (x >= 0 && x < Bounds.Width) count = Math.Min(count, Bounds.Width - x);
                var storage = FindStore(new BlockPosition(x, start.Y, start.Z), out int index);
                var section = storage?[index];
                if (section?.Cells == null)
                {
                    var fill = storage == null ? null : registry.Get(section == null ? BlockRegistry.Air : section.Palette[0]);
                    result.Slice(0, count).Fill(fill);
                }
                else
                {
                    int local = Local(x, start.Y, start.Z);
                    for (int i = 0; i < count; i++) result[i] = registry.Get(section.Get(local + i));
                }
                x += count;
                result = result.Slice(count);
            }
        }

        public const int StorageSectionHeight = Edge;

        // Read one vertical run, resolving the core or frontier store once. Only
        // the returned prefix is valid. Missing and uniform air sections have
        // no work for sky or fluid scans and leave the scratch buffer untouched.
        public int ReadVerticalSection(int x, int sectionY, int z, Span<BlockId> result)
        {
            if ((uint)sectionY >= (uint)chunksY) return 0;
            int y = sectionY << Shift;
            var store = FindStore(new BlockPosition(x, y, z), out int index);
            var section = store?[index];
            if (section == null) return 0;
            int count = Math.Min(Edge, Bounds.Height - y);
            if (section.Cells == null)
            {
                if (section.Palette[0] == BlockRegistry.Air) return 0;
                result.Slice(0, count).Fill(section.Palette[0]);
            }
            else
            {
                int local = Local(x, 0, z);
                for (int i = 0; i < count; i++, local += Edge * Edge)
                    result[i] = section.Palette[section.Cells[local]];
            }
            return count;
        }

        // Read one column on demand. The common case resolves the live storage
        // chunk once, while the top and bottom cells may span a chunk seam.
        public bool TryGetVerticalSpan(BlockPosition at, out BlockId below, out BlockId center, out BlockId above)
        {
            below = center = above = BlockRegistry.Air;
            if (at.Y < 1 || at.Y >= Bounds.Height - 1) return false;
            var store = FindStore(at, out int index);
            if (store == null) return false;
            var chunk = store[index];
            int y = at.Y & Mask;
            int local = Local(at.X, at.Y, at.Z);
            const int row = 1 << (Shift * 2);
            if (chunk != null)
            {
                center = chunk.Get(local);
                if (y > 0) below = chunk.Get(local - row);
                if (y < Mask) above = chunk.Get(local + row);
            }
            if (y == 0) below = GetBlock(new BlockPosition(at.X, at.Y - 1, at.Z));
            if (y == Mask) above = GetBlock(new BlockPosition(at.X, at.Y + 1, at.Z));
            return true;
        }

        /// <summary>Whether a position is part of the live world: inside the generated core, or in
        /// a loaded frontier column. Use this, not <see cref="Bounds"/>, to validate a position.</summary>
        public bool Contains(BlockPosition position)
        {
            if (Bounds.Contains(position)) return true;
            if (frontier.Count == 0 || position.Y < 0 || position.Y >= Bounds.Height) return false;
            return Column(position.X >> Shift, position.Z >> Shift) != null;
        }

        public bool HasFrontier => frontier.Count > 0;

        /// <summary>ADR 0013: whether this peer runs the environment simulation in frontier columns.
        /// A client does not; the host simulates them and broadcasts what changed, because peers
        /// load different columns at different times and could not stay in lockstep there.</summary>
        public bool SimulatesFrontier { get; set; } = true;

        /// <summary>Whether the environment simulation should act on a position on this peer.</summary>
        public bool Simulates(BlockPosition position) =>
            Bounds.Contains(position) || SimulatesFrontier && Contains(position);
        public int FrontierColumnCount => frontier.Count;

        public bool IsFrontierColumnLoaded(int chunkX, int chunkZ) => Column(chunkX, chunkZ) != null;

        /// <summary>Loaded frontier columns as chunk coordinates (x, z).</summary>
        public IEnumerable<(int x, int z)> FrontierColumns()
        {
            foreach (long key in frontier.Keys) yield return ((int)(key >> 32), (int)key);
        }

        /// <summary>Whether a chunk column lies wholly outside the core, so it can be a frontier column.</summary>
        public bool IsOutsideCore(int chunkX, int chunkZ)
        {
            int x0 = chunkX << Shift, z0 = chunkZ << Shift;
            return x0 + Edge <= 0 || z0 + Edge <= 0 || x0 >= Bounds.Width || z0 >= Bounds.Depth;
        }

        /// <summary>Adds an empty (all air) frontier column, ready to be generated into.</summary>
        public void LoadFrontierColumn(int chunkX, int chunkZ)
        {
            if (!IsOutsideCore(chunkX, chunkZ))
                throw new ArgumentOutOfRangeException(nameof(chunkX), "A frontier column cannot overlap the core.");
            long key = ColumnKey(chunkX, chunkZ);
            if (!frontier.ContainsKey(key)) frontier[key] = new Chunk[chunksY];
            lastKey = long.MinValue;
            ContentStamp++;
        }

        /// <summary>Moves a generated column out of <paramref name="source"/> (usually a scratch world
        /// built on a worker thread) into this world, replacing any column already loaded there.
        /// No change events fire; callers refresh meshes, light and navigation for the column.</summary>
        public void AdoptFrontierColumn(VoxelWorld source, int chunkX, int chunkZ)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.Bounds.Height != Bounds.Height) throw new ArgumentException("Heights differ.", nameof(source));
            if (!IsOutsideCore(chunkX, chunkZ))
                throw new ArgumentOutOfRangeException(nameof(chunkX), "A frontier column cannot overlap the core.");
            long key = ColumnKey(chunkX, chunkZ);
            if (!source.frontier.Remove(key, out var column))
                throw new ArgumentException("The source has no such column.", nameof(source));
            source.lastKey = long.MinValue;
            source.ContentStamp++;
            UnloadFrontierColumn(chunkX, chunkZ);
            frontier[key] = column;
            lastKey = long.MinValue;
            ContentStamp++;
            int x0 = chunkX << Shift, z0 = chunkZ << Shift;
            for (int cy = 0; cy < column.Length; cy++)
            {
                var chunk = column[cy];
                if (chunk == null) continue;
                bool any = false;
                for (int i = 0; i < chunk.Count; i++) any |= RestPlace(chunk.Palette[i]) ||
                    chunk.Palette[i] == BlockRegistry.Lantern || chunk.Palette[i] == BlockRegistry.Fireplace;
                if (!any) continue;
                for (int local = 0; local < CellsPerChunk; local++)
                {
                    var block = chunk.Get(local);
                    if (!RestPlace(block) && block != BlockRegistry.Lantern && block != BlockRegistry.Fireplace) continue;
                    var at = new BlockPosition(x0 + (local & Mask), (cy << Shift) + (local >> (2 * Shift)), z0 + (local >> Shift & Mask));
                    if (block == BlockRegistry.Lantern) lanterns.Add(at);
                    else if (block == BlockRegistry.Fireplace)
                    {
                        fireplaces.Add(at);
                        hearthOpenings = null;
                        // A fresh generated column may already contain fuel. Preserve a
                        // previously simulated or replicated state when this is a reload.
                        if (!blockStates.ContainsKey(at) && !changedBlocks.ContainsKey(at))
                            SetBlockState(at, source.GetBlockState(at));
                    }
                    else restPlaces.Add(at);
                }
            }
        }

        /// <summary>Drops a frontier column's blocks. Edits stay in the changed-block set and
        /// per-block state stays recorded, so a save still has them and they can be reapplied.</summary>
        public bool UnloadFrontierColumn(int chunkX, int chunkZ)
        {
            long key = ColumnKey(chunkX, chunkZ);
            if (!frontier.ContainsKey(key)) return false;
            int x0 = chunkX << Shift, z0 = chunkZ << Shift;
            // A cell can carry state with no changed-block entry: a player who breaks a generated
            // leaf and places one back reverts the delta but keeps BlockState.Persistent. A save
            // writes such state on a delta of the block that is there, which an unloaded cell can
            // no longer tell it. Keep the identity as a no-op change (previous == new): the same
            // redundant delta the save writes for state-only cells, and a no-op when reapplied.
            if (statesByColumn.TryGetValue(key, out var stateCells))
                foreach (var p in stateCells)
                {
                    if (changedBlocks.ContainsKey(p)) continue;
                    BlockId block = GetBlock(p);
                    StoreChange(new BlockChange(p, block, block));
                }
            frontier.Remove(key);
            lastKey = long.MinValue;
            ContentStamp++;
            lanterns.RemoveWhere(p => p.X >= x0 && p.X < x0 + Edge && p.Z >= z0 && p.Z < z0 + Edge);
            if (fireplaces.RemoveWhere(p => p.X >= x0 && p.X < x0 + Edge && p.Z >= z0 && p.Z < z0 + Edge) != 0)
                hearthOpenings = null;
            restPlaces.RemoveWhere(p => p.X >= x0 && p.X < x0 + Edge && p.Z >= z0 && p.Z < z0 + Edge);
            return true;
        }

        /// <summary>Writes the recorded edits inside a loaded frontier column back over its freshly
        /// generated blocks, without events and without touching the change log or block state.
        /// A column regenerates exactly, so this restores it as the player left it.</summary>
        public int ReapplyChanges(int chunkX, int chunkZ)
        {
            var column = Column(chunkX, chunkZ);
            if (column == null || !editsByColumn.TryGetValue(ColumnKey(chunkX, chunkZ), out var edits)) return 0;
            int applied = 0;
            List<BlockChange> corrected = null;
            foreach (var p in edits)
            {
                var change = changedBlocks[p];
                ref var chunk = ref column[p.Y >> Shift];
                int local = Local(p.X, p.Y, p.Z);
                BlockId generated = chunk == null ? BlockRegistry.Air : chunk.Get(local);
                // An edit loaded from a save or the wire before its column existed carries a
                // placeholder previous block. The regenerated terrain is the true one.
                if (change.PreviousBlock != generated)
                    (corrected ??= new List<BlockChange>()).Add(new BlockChange(p, generated, change.NewBlock));
                if (generated == change.NewBlock) continue;
                chunk ??= new Chunk(BlockRegistry.Air);
                if (chunk.Readers > 0) chunk = chunk.Copy();
                chunk.Set(local, change.NewBlock);
                InvalidateHearth(generated, change.NewBlock);
                if (change.NewBlock == BlockRegistry.Lantern) lanterns.Add(p); else lanterns.Remove(p);
                if (change.NewBlock == BlockRegistry.Fireplace) fireplaces.Add(p); else fireplaces.Remove(p);
                if (RestPlace(change.NewBlock)) restPlaces.Add(p); else restPlaces.Remove(p);
                applied++;
            }
            if (applied > 0) ContentStamp++;
            if (corrected != null)
                foreach (var change in corrected)
                {
                    if (change.PreviousBlock == change.NewBlock) ForgetChange(change.Position);
                    else changedBlocks[change.Position] = change;
                }
            return applied;
        }

        /// <summary>Records an edit for a frontier position whose column is not loaded (a saved or
        /// replicated edit). It is applied when the column loads.</summary>
        public void RecordUnloadedChange(BlockPosition position, BlockId block, int state = BlockState.Default)
        {
            if (Contains(position) || !Bounds.WithinLimit(position))
                throw new ArgumentOutOfRangeException(nameof(position), "Only for unloaded frontier positions.");
            // The previous block is unknown until the column generates; the sentinel never
            // matches a real block, so no merge can mistake the edit for a no-op.
            if (changedBlocks.TryGetValue(position, out var existing))
                changedBlocks[position] = new BlockChange(position, existing.PreviousBlock, block);
            else
                StoreChange(new BlockChange(position, UnknownBlock, block));
            SetBlockState(position, state);
        }

        /// <summary>
        /// A player edit whose cell lies in an unloaded frontier column. A door or bed is two
        /// cells but travels as one edit, so pair it exactly as <see cref="ApplyPlayerEdit"/> does
        /// and record (or, if its column is loaded, write) the companion too; otherwise the column
        /// regenerates with half a fixture.
        /// </summary>
        public void RecordUnloadedPlayerEdit(BlockChange edit)
        {
            bool paired = TryCompanion(edit, out var other, out var next, out int state);
            RecordUnloadedChange(edit.Position, edit.NewBlock, edit.NewState);
            if (!paired || !Bounds.WithinLimit(other)) return;
            if (!Contains(other))
                RecordUnloadedChange(other, next, state);
            else if (WriteCell(other, next, true, out var companion, state))
                BlockChanged?.Invoke(companion);
        }

        static bool TryCompanion(BlockChange edit, out BlockPosition cell, out BlockId block, out int state)
        {
            state = BlockState.Default;
            if (Furniture.TryPartner(edit.Position, edit.NewBlock, out cell, out block, edit.NewState))
            {
                if (Furniture.IsBed(block)) state = edit.NewState;
                return true;
            }
            return Furniture.TryPartner(edit.Position, edit.PreviousBlock, out cell, out _, edit.PreviousState);
        }

        /// <summary>
        /// Whether a simulation deciding at <paramref name="from"/> may read or write
        /// <paramref name="to"/>: loaded, and on the same side of the seam between the core and
        /// the frontier. Every peer simulates the core in lockstep but loads different frontier
        /// columns, and the host broadcasts only frontier changes, so no sim may cross the seam.
        /// </summary>
        public bool SimSees(BlockPosition from, BlockPosition to) =>
            Contains(to) && InCoreColumn(from.X, from.Z) == InCoreColumn(to.X, to.Z);

        bool InCoreColumn(int x, int z) => x >= 0 && z >= 0 && x < Bounds.Width && z < Bounds.Depth;

        /// <summary>Stands in for the previous block of an edit whose column has not generated.</summary>
        public static readonly BlockId UnknownBlock = new(int.MaxValue);

        Chunk[] Column(int cx, int cz)
        {
            long key = ColumnKey(cx, cz);
            if (key == lastKey) return lastColumn;
            frontier.TryGetValue(key, out var column);
            lastKey = key;
            lastColumn = column;
            return column;
        }

        // Resolve a frontier column only once even for a probe that can fail.
        Chunk[] Store(BlockPosition position, out int index) => FindStore(position, out index) ??
            throw new ArgumentOutOfRangeException(nameof(position), $"Block position is outside the world: {position}");

        Chunk[] FindStore(BlockPosition position, out int index)
        {
            if (Bounds.Contains(position))
            {
                index = ChunkIndex(position.X >> Shift, position.Y >> Shift, position.Z >> Shift);
                return chunks;
            }
            if (position.Y >= 0 && position.Y < Bounds.Height && frontier.Count > 0)
            {
                var column = Column(position.X >> Shift, position.Z >> Shift);
                if (column != null)
                {
                    index = position.Y >> Shift;
                    return column;
                }
            }
            index = -1;
            return null;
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
            {
                if (blockStates.Remove(position)) Index(statesByColumn, position, false);
            }
            else
            {
                // Ongoing burn updates do not change column membership.
                if (blockStates.TryAdd(position, state)) Index(statesByColumn, position, true);
                else blockStates[position] = state;
            }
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

        public void SetBlock(BlockPosition position, BlockId block, bool trackChange, int state)
        {
            if (WriteCell(position, block, trackChange, out var change, state))
                BlockChanged?.Invoke(change);
        }

        public void ApplyCell(BlockChange edit)
        {
            if (WriteCell(edit.Position, edit.NewBlock, true, out _, edit.NewState))
                BlockChanged?.Invoke(edit);
        }

        // The authority preflights both cells. Apply an ordered edit as one operation so
        // even the first mesh, light or navigation callback sees the entire fixture.
        // Do not use this for snapshot loading or world generation (already per cell).
        public void ApplyPlayerEdit(BlockChange edit, bool trackChange)
        {
            bool paired = TryCompanion(edit, out var other, out var next, out int state);
            // ADR 0013: a bed can straddle two frontier columns, and a peer may have loaded only
            // the primary's. The companion then waits in the change log for its column, exactly
            // as RecordUnloadedPlayerEdit does for the reverse arrangement.
            if (paired && !Contains(other) && Bounds.WithinLimit(other))
            {
                bool written = WriteCell(edit.Position, edit.NewBlock, true, out var only, edit.NewState);
                RecordUnloadedChange(other, next, state);
                if (written) BlockChanged?.Invoke(only);
                return;
            }
            if (paired) EnsureInBounds(other);
            // Clients can skip logging core edits, but each loaded frontier cell
            // needs its own record to survive regeneration, even across the seam.
            bool primary = WriteCell(edit.Position, edit.NewBlock, trackChange || !Bounds.Contains(edit.Position), out var change, edit.NewState);
            BlockChange companion = default;
            bool secondary = paired && WriteCell(other, next, trackChange || !Bounds.Contains(other), out companion, state);
            if (primary) BlockChanged?.Invoke(change);
            if (secondary) BlockChanged?.Invoke(companion);
        }

        bool WriteCell(BlockPosition position, BlockId block, bool trackChange, out BlockChange change, int? requestedState = null)
        {
            var store = Store(position, out int index);
            int local = Local(position.X, position.Y, position.Z);
            var chunk = store[index];
            BlockId previous = chunk == null ? BlockRegistry.Air : chunk.Get(local);

            int state = requestedState ?? BlockState.Default;
            if (previous == block && !requestedState.HasValue)
            {
                change = default;
                return false;
            }
            int previousState = blockStates.Count == 0 ? BlockState.Default : GetBlockState(position);
            change = new BlockChange(position, previous, block, previousState, state);
            if (previous == block)
            {
                if (previousState == state) return false;
                SetBlockState(position, state);
                if (BlockState.IsStair(block) || BlockState.CanSurface(block)) ContentStamp++;
                return true;
            }

            if (chunk == null) store[index] = chunk = new Chunk(BlockRegistry.Air);
            else if (chunk.Readers > 0) store[index] = chunk = chunk.Copy();
            chunk.Set(local, block);
            InvalidateHearth(previous, block);
            ContentStamp++;
            if (previous == BlockRegistry.Lantern) lanterns.Remove(position);
            if (block == BlockRegistry.Lantern) lanterns.Add(position);
            if (previous == BlockRegistry.Fireplace) fireplaces.Remove(position);
            if (block == BlockRegistry.Fireplace) fireplaces.Add(position);
            if (RestPlace(previous)) restPlaces.Remove(position);
            if (RestPlace(block)) restPlaces.Add(position);

            // The block here changed, so any state the OLD block carried is stale. Without this a
            // player-placed (persistent) leaf that is broken and replaced would hand its exemption
            // to whatever is placed next, and the new block would silently inherit behaviour
            // nobody set on it.
            SetBlockState(position, state);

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

        /// <summary>
        /// Positions in one loaded frontier column holding any of <paramref name="targets"/> (air
        /// excluded). The core scans above never see frontier columns, so a service that tracks
        /// blocks (crops, saplings) calls this when a column loads.
        /// </summary>
        public void CollectColumnBlockPositions(int chunkX, int chunkZ, ISet<BlockId> targets,
            ICollection<BlockPosition> results)
        {
            if (targets == null) throw new ArgumentNullException(nameof(targets));
            if (results == null) throw new ArgumentNullException(nameof(results));
            if (!frontier.TryGetValue(ColumnKey(chunkX, chunkZ), out var column)) return;
            for (int cy = 0; cy < column.Length; cy++)
                CollectStored(column[cy], chunkX, cy, chunkZ, targets, results);
        }

        /// <summary>
        /// Positions in one 16-block section of the live world holding any of
        /// <paramref name="targets"/> (air excluded), in the core or a loaded frontier column.
        /// A section that is not loaded has none. Its cost does not grow with the world.
        /// </summary>
        public void CollectSectionBlockPositions(int sectionX, int sectionY, int sectionZ, ISet<BlockId> targets,
            ICollection<BlockPosition> results)
        {
            if (targets == null) throw new ArgumentNullException(nameof(targets));
            if (results == null) throw new ArgumentNullException(nameof(results));
            if (sectionY < 0 || sectionY >= chunksY) return;
            bool core = sectionX >= 0 && sectionX < chunksX && sectionZ >= 0 && sectionZ < chunksZ;
            var stored = core ? chunks[ChunkIndex(sectionX, sectionY, sectionZ)] : Column(sectionX, sectionZ)?[sectionY];
            CollectStored(stored, sectionX, sectionY, sectionZ, targets, results);
        }

        /// <summary>
        /// Check freshwater in a box with the same visibility as SimSees. Frontier columns
        /// cannot overlap the core, so each storage section needs just one visibility check.
        /// </summary>
        public bool SimulationHasFreshwater(BlockPosition center, int horizontalReach, int verticalReach)
        {
            bool core = InCoreColumn(center.X, center.Z);
            int x0 = center.X - horizontalReach, x1 = center.X + horizontalReach;
            int z0 = center.Z - horizontalReach, z1 = center.Z + horizontalReach;
            int y0 = Math.Max(0, center.Y - verticalReach), y1 = Math.Min(Bounds.Height - 1, center.Y + verticalReach);
            if (core)
            {
                x0 = Math.Max(0, x0);
                x1 = Math.Min(Bounds.Width - 1, x1);
                z0 = Math.Max(0, z0);
                z1 = Math.Min(Bounds.Depth - 1, z1);
            }

            for (int cz = z0 >> Shift; cz <= z1 >> Shift; cz++)
            for (int cx = x0 >> Shift; cx <= x1 >> Shift; cx++)
            {
                var column = core ? null : Column(cx, cz);
                if (!core && column == null) continue;
                for (int cy = y0 >> Shift; cy <= y1 >> Shift; cy++)
                {
                    var stored = core ? chunks[ChunkIndex(cx, cy, cz)] : column[cy];
                    if (stored == null) continue;
                    // A palette can retain kinds removed from the live cells. Its absence is
                    // conclusive, but a hit must still be checked within the clipped rows.
                    int i = 0;
                    while (i < stored.Count && !FluidBlocks.IsFreshwater(stored.Palette[i])) i++;
                    if (i == stored.Count) continue;
                    int startX = Math.Max(x0, cx << Shift);
                    int width = Math.Min(x1, (cx << Shift) + Mask) - startX + 1;
                    int endY = Math.Min(y1, (cy << Shift) + Mask);
                    int endZ = Math.Min(z1, (cz << Shift) + Mask);
                    for (int y = Math.Max(y0, cy << Shift); y <= endY; y++)
                    for (int z = Math.Max(z0, cz << Shift); z <= endZ; z++)
                    {
                        int first = Local(startX, y, z);
                        for (int cell = first; cell < first + width; cell++)
                            if (FluidBlocks.IsFreshwater(stored.Get(cell))) return true;
                    }
                }
            }
            return false;
        }

        // One read of a loaded section for the common interior case. If a face
        // crosses a section boundary, let the caller use ordinary world queries.
        // The order is up, down, +X, -X, +Z, -Z.
        public bool TryGetSectionNeighbors(BlockPosition p, Span<BlockId> neighbors)
        {
            if (neighbors.Length < 6) throw new ArgumentException("Six neighbor slots required.", nameof(neighbors));
            int x = p.X & Mask, y = p.Y & Mask, z = p.Z & Mask;
            if (x == 0 || x == Mask || y == 0 || y == Mask || z == 0 || z == Mask ||
                p.Y < 1 || p.Y >= Bounds.Height - 1) return false;
            var store = FindStore(p, out int index);
            var section = store?[index];
            if (section == null) return false;
            int cell = Local(x, y, z);
            neighbors[0] = section.Get(cell + Edge * Edge);
            neighbors[1] = section.Get(cell - Edge * Edge);
            neighbors[2] = section.Get(cell + 1);
            neighbors[3] = section.Get(cell - 1);
            neighbors[4] = section.Get(cell + Edge);
            neighbors[5] = section.Get(cell - Edge);
            return true;
        }

        void CollectStored(Chunk chunk, int cx, int cy, int cz, ISet<BlockId> targets, ICollection<BlockPosition> results)
        {
            if (chunk == null) return;
            // Test the palette once instead of hashing every block in a matching section.
            // Very diverse edited palettes keep the unbounded set lookup.
            const int limit = 64;
            ulong selected = 0;
            if (chunk.Count <= limit)
            {
                for (int i = 0; i < chunk.Count; i++)
                    if (targets.Contains(chunk.Palette[i])) selected |= 1UL << i;
                if (selected == 0) return;
            }
            int x0 = cx << Shift, y0 = cy << Shift, z0 = cz << Shift, yEnd = Math.Min(y0 + Edge, Bounds.Height);
            for (int y = y0; y < yEnd; y++)
            for (int z = z0; z < z0 + Edge; z++)
            for (int x = x0; x < x0 + Edge; x++)
            {
                int index = chunk.Cells == null ? 0 : chunk.Cells[Local(x, y, z)];
                if (chunk.Count <= limit ? (selected & (1UL << index)) != 0 : targets.Contains(chunk.Palette[index]))
                    results.Add(new BlockPosition(x, y, z));
            }
        }

        // Reserve outside the play loop. The same dictionary owns every edit,
        // including changes already restored from disk.
        public void ReserveChanges(int capacity) => changedBlocks.EnsureCapacity(capacity);

        public IReadOnlyCollection<BlockChange> GetChangedBlocks()
        {
            return changedBlocks.Values;
        }

        public bool HasBlockChange(BlockPosition position) => changedBlocks.ContainsKey(position);

        // Saves and join snapshots need the same set of cells. Restoring a generated
        // block removes the delta, but the replacement can have state (a persistent
        // leaf, for example). Include that block exactly once to carry its state.
        public IEnumerable<BlockChange> SnapshotChanges()
        {
            foreach (var change in changedBlocks.Values) yield return change;
            foreach (var cell in SnapshotStateOnlyCells())
                yield return new BlockChange(cell.Position, cell.Block, cell.Block);
        }

        // The tail shared by persistence and late join. Reading the value
        // alongside its key saves a second lookup per generated stateful cell.
        public IEnumerable<(BlockPosition Position, BlockId Block, int State)> SnapshotStateOnlyCells()
        {
            foreach (var pair in blockStates)
            {
                if (changedBlocks.ContainsKey(pair.Key)) continue;
                // UnloadFrontierColumn retains an explicit delta for unloaded cells.
                yield return (pair.Key, GetBlock(pair.Key), pair.Value);
            }
        }

        /// <summary>The block a position holds as far as this world knows without loading it: the
        /// live block when loaded, otherwise its recorded edit. False for an unloaded cell nobody
        /// edited (ADR 0013), whose block only regeneration can tell.</summary>
        public bool TryGetKnownBlock(BlockPosition position, out BlockId block)
        {
            if (Contains(position))
            {
                block = GetBlock(position);
                return true;
            }
            if (changedBlocks.TryGetValue(position, out var change) && change.NewBlock != UnknownBlock)
            {
                block = change.NewBlock;
                return true;
            }
            block = BlockRegistry.Air;
            return false;
        }

        public void ClearChangedBlocks()
        {
            changedBlocks.Clear();
            editsByColumn.Clear();
        }

        void RecordChangedBlock(BlockChange change)
        {
            if (change.PreviousBlock == change.NewBlock)
                return;

            if (changedBlocks.TryGetValue(change.Position, out BlockChange existingChange))
            {
                if (existingChange.PreviousBlock == change.NewBlock)
                {
                    ForgetChange(change.Position);
                    return;
                }

                changedBlocks[change.Position] = new BlockChange(
                    change.Position,
                    existingChange.PreviousBlock,
                    change.NewBlock);
                return;
            }

            StoreChange(change);
        }

        // Conservative hints for scheduling. A removed block may still have a
        // palette entry. Never use this in place of an authoritative cell read.
        // Meshing and storage edges need not match (including small test worlds).
        public bool ChunkPaletteMatches(ChunkCoordinate chunk, Predicate<BlockId> match)
        {
            int x0 = chunk.X * ChunkSize, y0 = chunk.Y * ChunkSize, z0 = chunk.Z * ChunkSize;
            for (int y = Math.Max(0, y0 >> Shift); y <= (y0 + ChunkSize - 1) >> Shift && y < chunksY; y++)
            for (int z = z0 >> Shift; z <= (z0 + ChunkSize - 1) >> Shift; z++)
            for (int x = x0 >> Shift; x <= (x0 + ChunkSize - 1) >> Shift; x++)
            {
                var stored = x >= 0 && x < chunksX && z >= 0 && z < chunksZ
                    ? chunks[ChunkIndex(x, y, z)]
                    : Column(x, z)?[y];
                if (stored == null) continue;
                for (int i = 0; i < stored.Count; i++)
                    if (match(stored.Palette[i])) return true;
            }
            return false;
        }

        public bool IsChunkEmpty(ChunkCoordinate chunk)
        {
            int chunkSize = ChunkSize;
            int startX = chunk.X * chunkSize;
            int startY = Math.Max(0, chunk.Y * chunkSize);
            int startZ = chunk.Z * chunkSize;
            int endY = Math.Min(chunk.Y * chunkSize + chunkSize, Bounds.Height);

            for (int y = startY; y < endY; y++)
            for (int z = startZ; z < startZ + chunkSize; z++)
            for (int x = startX; x < startX + chunkSize; x++)
            {
                Chunk stored = null;
                var cell = new BlockPosition(x, y, z);
                if (Bounds.Contains(cell))
                    stored = chunks[ChunkIndex(x >> Shift, y >> Shift, z >> Shift)];
                else if (frontier.Count > 0)
                    stored = Column(x >> Shift, z >> Shift)?[y >> Shift];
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
            if (!Contains(position))
                throw new ArgumentOutOfRangeException(nameof(position), $"Block position is outside the world: {position}");
        }
    }

    public sealed class SetBlockCommand
    {
        BlockChange? appliedChange;

        readonly int state;

        public SetBlockCommand(BlockPosition position, BlockId newBlock, int? newState = null)
        {
            state = newState ?? BlockState.ForPlacement(newBlock, BlockRegistry.Default);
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
            var change = new BlockChange(Position, previous, NewBlock, world.GetBlockState(Position), state);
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

            world.ApplyPlayerEdit(appliedChange.Value.Reverse(), trackChange: true);
        }
    }
}
