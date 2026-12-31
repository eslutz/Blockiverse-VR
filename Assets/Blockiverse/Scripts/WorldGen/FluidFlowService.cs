using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    // Deterministic fluid flow simulation (voxel_survival_ruleset §5.4 fluid behavior table):
    // sources spread flowing cells downward (fall first, horizontal distance resets) and outward
    // (distance decrements) on each family's tick cadence; flowing cells retract when they lose
    // their support gradient. Freshwater quenches emberflow sources into black basalt; emberflow
    // burns adjacent wood/foliage away.
    //
    // Everything here is a pure function of the synced world state, the synced world clock, and
    // the world seed — the host and every client (including late joiners, who reconstruct the
    // same world) simulate identical flow in lockstep with no flow traffic on the wire, the same
    // pattern as deterministic crop growth.
    public sealed class FluidFlowService
    {
        // Chance per emberflow step that each adjacent flammable block burns away.
        public const int IgnitionChancePercent = 25;

        static readonly BlockPosition Down = new(0, -1, 0);
        static readonly BlockPosition Up = new(0, 1, 0);
        static readonly BlockPosition[] HorizontalOffsets =
        {
            new(1, 0, 0),
            new(-1, 0, 0),
            new(0, 0, 1),
            new(0, 0, -1),
        };

        // The six orthogonal neighbors, for the all-direction reaction scans (ignite/quench and
        // neighbor re-activation). Sharing one array avoids a per-call enumerator allocation.
        static readonly BlockPosition[] SixNeighbors =
        {
            new(0, 1, 0),
            new(0, -1, 0),
            new(1, 0, 0),
            new(-1, 0, 0),
            new(0, 0, 1),
            new(0, 0, -1),
        };

        static readonly Comparison<BlockPosition> PositionComparison = ComparePositions;

        // Horizontal flow budget per flowing cell; sources implicitly carry the family maximum.
        Dictionary<BlockPosition, int> flowLevels = new();
        // Cells that may act on their family's next step (spread, retract, ignite, quench),
        // partitioned by family so a step only walks its own family's cells.
        readonly HashSet<BlockPosition>[] active;
        readonly List<BlockPosition> processScratch = new();
        readonly List<BlockPosition> idleScratch = new();
        readonly Queue<BlockPosition> levelRefreshQueue = new();
        readonly List<BlockPosition> lostSupport = new();

        int worldSeed;
        // The absolute world tick the simulation has advanced to. Families step at absolute-tick
        // multiples of their cadence, so peers configured at different times (late joiners whose
        // clocks restore to the host's position) still step at the same world ticks.
        long lastWorldTick;

        public FluidFlowService()
        {
            active = new HashSet<BlockPosition>[FluidBlocks.FamilyCount];
            for (int i = 0; i < active.Length; i++)
                active[i] = new HashSet<BlockPosition>();
        }

        public int ActiveCellCount
        {
            get
            {
                int total = 0;
                foreach (HashSet<BlockPosition> set in active)
                    total += set.Count;
                return total;
            }
        }

        // Resumes the simulation from an externally restored absolute tick (save load, late-join
        // clock restore) WITHOUT replaying the elapsed ticks: the restored world is already the
        // post-tick state, so the next Tick advances only from here. Without this, a clock that
        // jumps forward after Configure would make the next Tick walk every elapsed tick.
        public void SyncToWorldTick(long worldTick)
        {
            lastWorldTick = worldTick;
        }

        // Full rebuild from the world: recompute flowing-cell levels by a multi-source BFS from
        // every source, then activate each fluid cell that can still act and every orphaned
        // flowing cell (no support path) so it retracts. `worldTick` is the synced clock's
        // current absolute tick (the simulation resumes from there).
        public void Configure(VoxelWorld world, int seed, long worldTick = 0, int flowCapacity = 0)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));

            worldSeed = seed;
            lastWorldTick = worldTick;
            // A detached world must never sample the replacement world's levels.
            flowLevels = new Dictionary<BlockPosition, int>(flowCapacity);
            frontierCells.Clear();
            foreach (HashSet<BlockPosition> set in active)
                set.Clear();

            var sources = new List<BlockPosition>();
            var flowCells = new List<BlockPosition>();
            var frontier = new Queue<BlockPosition>();

            WorldBounds bounds = world.Bounds;
            for (int y = 0; y < bounds.Height; y++)
            {
                for (int z = 0; z < bounds.Depth; z++)
                {
                    for (int x = 0; x < bounds.Width; x++)
                    {
                        var position = new BlockPosition(x, y, z);
                        BlockId block = world.GetBlock(position);

                        if (FluidBlocks.IsSource(block))
                        {
                            sources.Add(position);
                            frontier.Enqueue(position);
                        }
                        else if (FluidBlocks.IsFlow(block))
                        {
                            flowCells.Add(position);
                        }
                    }
                }
            }

            Reconstruct(world, sources, flowCells, frontier);
            // Presentation may already have built the spawn region.
            world.BindFlowLevels(flowLevels);
            foreach (BlockPosition cell in flowCells)
                world.NotifyFlowLevelChanged(cell);
        }

        static readonly HashSet<BlockId> FluidIds = new()
        {
            FluidBlocks.SourceOf(FluidFamily.Freshwater), FluidBlocks.FlowOf(FluidFamily.Freshwater),
            FluidBlocks.SourceOf(FluidFamily.Brine), FluidBlocks.FlowOf(FluidFamily.Brine),
            FluidBlocks.SourceOf(FluidFamily.Emberflow), FluidBlocks.FlowOf(FluidFamily.Emberflow),
        };

        // One reusable set per simulation. Never retain more than one section
        // per buffer after a very deep lake or a long connected stream.
        const int ScratchLimit = 16 * 16 * 16;
        sealed class ColumnScan
        {
            public readonly List<BlockPosition> Sources = new(), Flows = new();
            public readonly Queue<BlockPosition> Feeders = new();

            public void Clear()
            {
                Sources.Clear();
                Flows.Clear();
                bool oversized = Feeders.Count > ScratchLimit;
                Feeders.Clear();
                if (oversized) Feeders.TrimExcess();
                if (Sources.Capacity > ScratchLimit) Sources.Capacity = 0;
                if (Flows.Capacity > ScratchLimit) Flows.Capacity = 0;
            }
        }

        ColumnScan spareScan;

        /// <summary>
        /// ADR 0013: rebuilds flow levels and active cells for a frontier column that just loaded.
        /// Configure scans only the core and a loaded column's saved edits arrive without change
        /// events, so without this a restored stream sits frozen until something nearby is edited.
        /// </summary>
        public void TrackFrontierColumn(VoxelWorld world, int chunkX, int chunkZ)
        {
            // Notifications may start another load. Only return the scan after the last callback.
            var scan = spareScan ?? new ColumnScan();
            spareScan = null;
            try
            {
                var sources = scan.Sources;
                var queue = scan.Feeders;
                world.CollectColumnBlockPositions(chunkX, chunkZ, FluidIds, sources);
                // Support may have changed while this column was unloaded. Keep incoming
                // border feeders ahead of local sources, in the same order as the world scan.
                UntrackFrontierColumn(chunkX, chunkZ);
                WakeFrontierBorder(world, chunkX, chunkZ, queue);
                if (sources.Count == 0) return;
                Span<BlockId> neighbors = stackalloc BlockId[6];
                int kept = 0;
                for (int i = 0; i < sources.Count; i++)
                {
                    var cell = sources[i];
                    var id = world.GetBlock(cell);
                    if (FluidBlocks.IsSource(id))
                    {
                        if (id != BlockRegistry.Emberflow && world.TryGetSectionNeighbors(cell, neighbors) &&
                            RestingWater(neighbors)) continue;
                        sources[kept++] = cell;
                        queue.Enqueue(cell);
                    }
                    else scan.Flows.Add(cell);
                }
                sources.RemoveRange(kept, sources.Count - kept);
                Reconstruct(world, sources, scan.Flows, queue);
                foreach (var cell in scan.Flows)
                    world.NotifyFlowLevelChanged(cell);
            }
            finally
            {
                scan.Clear();
                spareScan = scan;
            }
        }

        // A permanent water source can only feed a stream below or beside
        // it. Also retain all possible reactions, including heat from above.
        // Live edits wake the neighbours through the normal OnBlockChanged path.
        static bool RestingWater(ReadOnlySpan<BlockId> neighbors)
        {
            if (neighbors[0] == BlockRegistry.Emberflow) return false;
            for (int i = 1; i < neighbors.Length; i++)
            {
                var id = neighbors[i];
                if (id == BlockRegistry.Emberflow || IsOpening(id) || FluidBlocks.IsFlow(id)) return false;
            }
            return true;
        }

        // Keep release work local to the departing column. Its saved blocks are authoritative,
        // so the transient levels and simulation work can be reconstructed on return.
        readonly Dictionary<(int x, int z), HashSet<BlockPosition>> frontierCells = new();

        void RememberFrontierCell(VoxelWorld world, BlockPosition cell)
        {
            if (world.Bounds.Contains(cell)) return;
            var key = (cell.X >> 4, cell.Z >> 4);
            if (!frontierCells.TryGetValue(key, out var cells))
                frontierCells.Add(key, cells = new HashSet<BlockPosition>());
            cells.Add(cell);
        }

        public void UntrackFrontierColumn(int chunkX, int chunkZ)
        {
            if (!frontierCells.Remove((chunkX, chunkZ), out var cells)) return;
            foreach (var cell in cells)
            {
                flowLevels.Remove(cell);
                RemoveActiveAllFamilies(cell);
            }
        }

        void QueueActive(VoxelWorld world, FluidFamily family, BlockPosition cell)
        {
            if (world.Simulates(cell) && active[(int)family].Add(cell))
                RememberFrontierCell(world, cell);
        }

        // Reopen facing edges on arrival. Core cells stay asleep across the seam.
        void WakeFrontierBorder(VoxelWorld world, int chunkX, int chunkZ, Queue<BlockPosition> feeders)
        {
            const int Edge = 16;
            int x0 = chunkX * Edge, z0 = chunkZ * Edge;
            bool west = world.IsFrontierColumnLoaded(chunkX - 1, chunkZ);
            bool east = world.IsFrontierColumnLoaded(chunkX + 1, chunkZ);
            bool south = world.IsFrontierColumnLoaded(chunkX, chunkZ - 1);
            bool north = world.IsFrontierColumnLoaded(chunkX, chunkZ + 1);
            if (!west && !east && !south && !north) return;
            // Read contiguous runs per neighbour without alternating the world's
            // column cache on every cell. Retain the exact feeder traversal order.
            const int height = VoxelWorld.StorageSectionHeight;
            Span<BlockId> w = stackalloc BlockId[height];
            Span<BlockId> e = stackalloc BlockId[height];
            Span<BlockId> s = stackalloc BlockId[height];
            Span<BlockId> n = stackalloc BlockId[height];
            for (int i = 0; i < Edge; i++)
            for (int section = 0; section * height < world.Bounds.Height; section++)
            {
                int wc = west ? world.ReadVerticalSection(x0 - 1, section, z0 + i, w) : 0;
                int ec = east ? world.ReadVerticalSection(x0 + Edge, section, z0 + i, e) : 0;
                int sc = south ? world.ReadVerticalSection(x0 + i, section, z0 - 1, s) : 0;
                int nc = north ? world.ReadVerticalSection(x0 + i, section, z0 + Edge, n) : 0;
                int count = Math.Max(Math.Max(wc, ec), Math.Max(sc, nc));
                for (int j = 0; j < count; j++)
                {
                    int y = section * height + j;
                    if (j < wc) WakeBorderCell(world, new BlockPosition(x0 - 1, y, z0 + i), w[j], feeders);
                    if (j < ec) WakeBorderCell(world, new BlockPosition(x0 + Edge, y, z0 + i), e[j], feeders);
                    if (j < sc) WakeBorderCell(world, new BlockPosition(x0 + i, y, z0 - 1), s[j], feeders);
                    if (j < nc) WakeBorderCell(world, new BlockPosition(x0 + i, y, z0 + Edge), n[j], feeders);
                }
            }
        }

        void WakeBorderCell(VoxelWorld world, BlockPosition cell, BlockId block, Queue<BlockPosition> feeders)
        {
            if (!FluidBlocks.TryGetFamily(block, out var family)) return;
            QueueActive(world, family, cell);
            if (FluidBlocks.IsSource(block) || (FluidBlocks.IsFlow(block) && flowLevels.ContainsKey(cell)))
                feeders.Enqueue(cell);
        }

        void Reconstruct(VoxelWorld world, List<BlockPosition> sources, List<BlockPosition> flowCells,
            Queue<BlockPosition> frontier)
        {
            // Multi-source BFS over existing fluid cells: a flowing cell's level is the best
            // budget any source path grants it (falling resets the budget, horizontal steps
            // decrement it).
            bool oversized = false;
            while (frontier.Count > 0)
            {
                oversized |= frontier.Count > ScratchLimit;
                BlockPosition cell = frontier.Dequeue();
                BlockId block = world.GetBlock(cell);
                if (!FluidBlocks.TryGetFamily(block, out FluidFamily family))
                    continue;
                SimulateFrom(world, cell);

                int level = FluidBlocks.IsSource(block)
                    ? FluidBlocks.FlowDistance(family)
                    : (flowLevels.TryGetValue(cell, out int known) ? known : 0);

                BlockPosition below = cell + Down;
                if (TryImproveLevel(world, family, below, FluidBlocks.FlowDistance(family), notify: false))
                    frontier.Enqueue(below);

                if (level >= 2)
                {
                    foreach (BlockPosition offset in HorizontalOffsets)
                    {
                        BlockPosition next = cell + offset;
                        if (TryImproveLevel(world, family, next, level - 1, notify: false))
                            frontier.Enqueue(next);
                    }
                }
            }

            if (oversized) frontier.TrimExcess();

            foreach (BlockPosition cell in flowCells)
            {
                FluidBlocks.TryGetFamily(world.GetBlock(cell), out FluidFamily family);

                // Orphans have no path from any source. Drain from exposed edges.
                if (!flowLevels.ContainsKey(cell))
                    QueueActive(world, family, cell);
                else
                    ActivateIfActionable(world, family, cell);
            }

            // Activate the sources that still have something to do, reusing the source list from
            // the scan above instead of re-walking the whole world.
            foreach (BlockPosition source in sources)
            {
                FluidBlocks.TryGetFamily(world.GetBlock(source), out FluidFamily family);
                ActivateIfActionable(world, family, source);
            }
        }

        bool TryImproveLevel(VoxelWorld world, FluidFamily family, BlockPosition cell, int candidate, bool notify = true)
        {
            if (!Reach(world, cell) || candidate < 1)
                return false;

            BlockId block = world.GetBlock(cell);
            if (!FluidBlocks.IsFlow(block) ||
                !FluidBlocks.TryGetFamily(block, out FluidFamily cellFamily) ||
                cellFamily != family)
            {
                return false;
            }

            if (flowLevels.TryGetValue(cell, out int existing) && existing >= candidate)
                return false;

            flowLevels[cell] = candidate;
            RememberFrontierCell(world, cell);
            // A new source can improve an existing stream across a chunk
            // boundary without changing the block ID at the downstream cell.
            // Reopening a source before its orphaned film has drained is a
            // real height change too. Configure publishes once after binding.
            if (notify) world.NotifyFlowLevelChanged(cell);
            return true;
        }

        // Activates a fluid cell during Configure if processing it would do anything: fall or
        // spread into open air, emberflow re-rolling ignition on a flammable in contact, or
        // freshwater quenching an emberflow source in contact. This must mirror the conditions
        // ProcessCell uses to KEEP a cell active, or a rebuilt sim (load/late-join) would leave a
        // walled-in emberflow/freshwater cell dormant that the continuous host keeps acting on.
        void ActivateIfActionable(VoxelWorld world, FluidFamily family, BlockPosition cell)
        {
            if (world.Simulates(cell) && IsActionable(world, family, cell))
                QueueActive(world, family, cell);
        }

        bool IsActionable(VoxelWorld world, FluidFamily family, BlockPosition cell)
        {
            SimulateFrom(world, cell);
            if (CanAdvance(world, family, cell))
                return true;

            if (family == FluidFamily.Brine) return false;
            foreach (BlockPosition offset in SixNeighbors)
            {
                var next = cell + offset;
                if (!Reach(world, next)) continue;
                var id = world.GetBlock(next);
                if (family == FluidFamily.Emberflow ? IsFlammable(id) : id == BlockRegistry.Emberflow)
                    return true;
            }
            return false;
        }

        // At the start of a step, a visible edge is not enough. A tail with
        // no budget, a falling column, or a channel already feeding a lower
        // outlet cannot spread into an adjacent air cell yet.
        bool CanAdvance(VoxelWorld world, FluidFamily family, BlockPosition cell)
        {
            BlockPosition below = cell + Down;
            if (CanEnter(world, below)) return true;
            if (FeedsFall(world, family, cell, below)) return false;
            if (flowLevels.TryGetValue(cell, out int level) && level < 2)
                return false;

            return SpreadMask(world, family, cell) != 0;
        }

        // A column of permanent lake cells is a reservoir, not a chute.
        // Opening its bank at any depth must wake a feeder at that height.
        // A midair source over its own falling flow still pours straight
        // down. Reconstructing a save and processing a live edit agree.
        bool FeedsFall(VoxelWorld world, FluidFamily family, BlockPosition cell, BlockPosition below)
        {
            if (!Reach(world, below)) return false;
            var lower = world.GetBlock(below);
            if (lower == FluidBlocks.FlowOf(family)) return true;
            var source = FluidBlocks.SourceOf(family);
            return lower == source && (!FluidBlocks.IsWater(family) || world.GetBlock(cell) != source);
        }

        // Keeps the simulation state in step with world edits (player edits, replicated deltas,
        // retraction/spreading from this service itself routes through here too via the world's
        // change event — re-activating a just-written cell is a harmless no-op).
        public void OnBlockChanged(VoxelWorld world, BlockChange change)
        {
            BlockPosition cell = change.Position;
            SimulateFrom(world, cell);

            bool wasSupported = flowLevels.Remove(cell) || FluidBlocks.IsSource(change.PreviousBlock);
            RemoveActiveAllFamilies(cell);
            if (wasSupported && FluidBlocks.TryGetFamily(change.PreviousBlock, out var previous))
                ReconnectDownstream(world, previous, cell);

            if (FluidBlocks.TryGetFamily(change.NewBlock, out FluidFamily family))
            {
                QueueActive(world, family, cell);
                RefreshFlowLevelsFrom(world, family, cell);
            }

            ActivateFluidNeighbors(world, cell);
            // The edited floor can open or seal a spillway one step away.
            foreach (BlockPosition offset in HorizontalOffsets)
                Activate(world, cell + Up + offset);
        }

        // A stream may still be fed from a second spring. Drop only the
        // gradients which depended on the removed path, then refill from
        // surviving edges. Orphans stay visible until the next family step,
        // matching a snapshot reconstructed during that interval.
        void ReconnectDownstream(VoxelWorld world, FluidFamily family, BlockPosition origin)
        {
            SimulateFrom(world, origin);
            lostSupport.Clear();
            lostSupport.Add(origin);
            for (int i = 0; i < lostSupport.Count; i++)
            {
                var cell = lostSupport[i];
                TryDetach(cell + Down);
                foreach (var offset in HorizontalOffsets)
                    TryDetach(cell + offset);
            }

            // Seed all surviving edges before flooding the gap. A weak path
            // around the obstruction can reach a cell before a nearer spring.
            // Being reached once must never prevent that better feed.
            levelRefreshQueue.Clear();
            for (int i = 1; i < lostSupport.Count; i++)
            {
                var cell = lostSupport[i];
                if (TryImproveFlowLevelFromExistingSupport(world, family, cell))
                    levelRefreshQueue.Enqueue(cell);
            }
            PropagateLevels(world, family);

            // Reconnected cells already published their new level.
            for (int i = 1; i < lostSupport.Count; i++)
                if (!flowLevels.ContainsKey(lostSupport[i]))
                    world.NotifyFlowLevelChanged(lostSupport[i]);

            void TryDetach(BlockPosition next)
            {
                if (!flowLevels.TryGetValue(next, out int level) || !Reach(world, next) ||
                    world.GetBlock(next) != FluidBlocks.FlowOf(family) ||
                    HasSupport(world, family, next, level)) return;
                flowLevels.Remove(next);
                lostSupport.Add(next);
                QueueActive(world, family, next);
            }
        }

        void RefreshFlowLevelsFrom(VoxelWorld world, FluidFamily family, BlockPosition origin)
        {
            SimulateFrom(world, origin);
            if (!Reach(world, origin) ||
                !FluidBlocks.TryGetFamily(world.GetBlock(origin), out FluidFamily originFamily) ||
                originFamily != family)
            {
                return;
            }

            if (!FluidBlocks.IsSource(world.GetBlock(origin)))
            {
                TryImproveFlowLevelFromExistingSupport(world, family, origin);
                if (!flowLevels.ContainsKey(origin)) return;
            }

            levelRefreshQueue.Clear();
            levelRefreshQueue.Enqueue(origin);
            PropagateLevels(world, family);
        }

        void PropagateLevels(VoxelWorld world, FluidFamily family)
        {
            while (levelRefreshQueue.Count > 0)
            {
                BlockPosition cell = levelRefreshQueue.Dequeue();
                BlockId block = world.GetBlock(cell);
                SimulateFrom(world, cell);
                if (!FluidBlocks.TryGetFamily(block, out FluidFamily cellFamily) || cellFamily != family)
                    continue;

                int level = FluidBlocks.IsSource(block)
                    ? FluidBlocks.FlowDistance(family)
                    : (flowLevels.TryGetValue(cell, out int known) ? known : 0);

                BlockPosition below = cell + Down;
                if (TryImproveLevel(world, family, below, FluidBlocks.FlowDistance(family)))
                {
                    QueueActive(world, family, below);
                    levelRefreshQueue.Enqueue(below);
                }

                if (level < 2)
                    continue;

                foreach (BlockPosition offset in HorizontalOffsets)
                {
                    BlockPosition next = cell + offset;
                    if (TryImproveLevel(world, family, next, level - 1))
                    {
                        QueueActive(world, family, next);
                        levelRefreshQueue.Enqueue(next);
                    }
                }
            }
        }

        bool TryImproveFlowLevelFromExistingSupport(VoxelWorld world, FluidFamily family, BlockPosition cell)
        {
            SimulateFrom(world, cell);
            int bestLevel = 0;
            BlockPosition above = cell + Up;
            if (Reach(world, above) &&
                FluidBlocks.TryGetFamily(world.GetBlock(above), out FluidFamily aboveFamily) &&
                aboveFamily == family &&
                (FluidBlocks.IsSource(world.GetBlock(above)) || flowLevels.ContainsKey(above)))
            {
                bestLevel = FluidBlocks.FlowDistance(family);
            }

            foreach (BlockPosition offset in HorizontalOffsets)
            {
                BlockPosition next = cell + offset;
                if (!Reach(world, next))
                    continue;

                BlockId neighbor = world.GetBlock(next);
                if (!FluidBlocks.TryGetFamily(neighbor, out FluidFamily neighborFamily) ||
                    neighborFamily != family)
                {
                    continue;
                }

                int neighborLevel = FluidBlocks.IsSource(neighbor)
                    ? FluidBlocks.FlowDistance(family)
                    : (flowLevels.TryGetValue(next, out int known) ? known : 0);

                if (neighborLevel >= 2)
                    bestLevel = Math.Max(bestLevel, neighborLevel - 1);
            }

            if (bestLevel <= 0 || !TryImproveLevel(world, family, cell, bestLevel)) return false;
            QueueActive(world, family, cell);
            return true;
        }

        void ActivateFluidNeighbors(VoxelWorld world, BlockPosition cell)
        {
            foreach (BlockPosition offset in SixNeighbors)
                Activate(world, cell + offset);
        }

        void Activate(VoxelWorld world, BlockPosition cell)
        {
            if (world.Contains(cell) &&
                FluidBlocks.TryGetFamily(world.GetBlock(cell), out FluidFamily family))
            {
                QueueActive(world, family, cell);
            }
        }

        void RemoveActiveAllFamilies(BlockPosition cell)
        {
            foreach (HashSet<BlockPosition> set in active)
                set.Remove(cell);
        }

        // Advances the simulation to the synced clock's absolute world tick (same contract as
        // FarmingService.TickGrowth). Ticks are walked one at a time so the family step
        // interleaving is a pure function of the absolute tick — peers that receive the same
        // ticks in different batch sizes (frame hitches, catch-up bursts) still run the exact
        // same step sequence, which keeps cross-family interactions (quench vs ignite)
        // identical everywhere.
        public void Tick(VoxelWorld world, long worldTick)
        {
            if (world == null || worldTick <= lastWorldTick)
                return;

            for (long tick = lastWorldTick + 1; tick <= worldTick; tick++)
            {
                for (int familyIndex = 0; familyIndex < FluidBlocks.FamilyCount; familyIndex++)
                {
                    var family = (FluidFamily)familyIndex;
                    if (tick % FluidBlocks.TickCadence(family) == 0)
                        StepFamily(world, family, tick);
                }
            }

            lastWorldTick = worldTick;
        }

        void StepFamily(VoxelWorld world, FluidFamily family, long tick)
        {
            HashSet<BlockPosition> familyActive = active[(int)family];
            if (familyActive.Count == 0)
                return;

            // The continuous host has recently disturbed cells in its worklist
            // that a restored peer may not. Resolve eligibility before the first
            // mutation. Otherwise a newly strengthened tail can spread a tick
            // early on just one peer. A later edit reactivates dormant cells.
            processScratch.Clear();
            idleScratch.Clear();
            foreach (var cell in familyActive)
            {
                // A joining peer can lose authority after the first column was loaded.
                if (!world.Simulates(cell))
                {
                    idleScratch.Add(cell);
                    continue;
                }
                SimulateFrom(world, cell);
                // Choose the entire draining rim before the first edit.
                // Otherwise ordering can empty a whole row on one side
                // while only a single cell recedes on the other.
                if (world.GetBlock(cell) == FluidBlocks.FlowOf(family) && !flowLevels.ContainsKey(cell))
                {
                    if (CanDrain(world, family, cell)) processScratch.Add(cell);
                }
                else if (IsActionable(world, family, cell))
                    processScratch.Add(cell);
                else
                    idleScratch.Add(cell);
            }
            foreach (var cell in idleScratch)
                familyActive.Remove(cell);
            processScratch.Sort(PositionComparison);

            foreach (BlockPosition cell in processScratch)
            {
                SimulateFrom(world, cell);
                ProcessCell(world, family, cell, tick);
            }
        }

        bool CanDrain(VoxelWorld world, FluidFamily family, BlockPosition cell)
        {
            SimulateFrom(world, cell);
            bool SameFamily(BlockPosition p) => Reach(world, p) &&
                FluidBlocks.TryGetFamily(world.GetBlock(p), out var other) && other == family;
            // Let the remaining column fall in cadence, keeping its base
            // until the cell above it has gone. A pool peels back one exposed
            // edge per step. Both rules reconstruct directly from a save.
            if (SameFamily(cell + Up)) return false;
            if (SameFamily(cell + Down)) return true;
            foreach (var offset in HorizontalOffsets)
            {
                var neighbor = cell + offset;
                if (!SameFamily(neighbor) || flowLevels.ContainsKey(neighbor)) return true;
            }
            return false;
        }

        static int ComparePositions(BlockPosition a, BlockPosition b)
        {
            int compare = a.Y.CompareTo(b.Y);
            if (compare != 0) return compare;
            compare = a.Z.CompareTo(b.Z);
            if (compare != 0) return compare;
            return a.X.CompareTo(b.X);
        }

        void ProcessCell(VoxelWorld world, FluidFamily family, BlockPosition cell, long tick)
        {
            SimulateFrom(world, cell);
            HashSet<BlockPosition> familyActive = active[(int)family];
            BlockId block = world.GetBlock(cell);
            if (!FluidBlocks.TryGetFamily(block, out FluidFamily cellFamily) || cellFamily != family)
            {
                familyActive.Remove(cell);
                return;
            }

            bool isSource = FluidBlocks.IsSource(block);
            int level = isSource
                ? FluidBlocks.FlowDistance(family)
                : (flowLevels.TryGetValue(cell, out int known) ? known : 0);

            // Retraction: a flowing cell needs a support gradient — fluid of its family directly
            // above (falling column) or a neighbor with a larger budget (path back to a source).
            if (!isSource && (level <= 0 || !HasSupport(world, family, cell, level)))
            {
                world.SetBlock(cell, BlockRegistry.Air);
                flowLevels.Remove(cell);
                familyActive.Remove(cell);
                ActivateFluidNeighbors(world, cell);
                return;
            }

            bool acted = false;

            if (family == FluidFamily.Emberflow)
                acted |= TryIgniteNeighbors(world, cell, tick);
            else if (family == FluidFamily.Freshwater)
                acted |= TryQuenchAdjacentEmberflow(world, cell);

            // Fall first: pouring down resets the horizontal budget (§5.4 distances are
            // horizontal); the cell stays active to keep feeding the column.
            BlockPosition belowCell = cell + Down;
            if (CanEnter(world, belowCell))
            {
                world.SetBlock(belowCell, FluidBlocks.FlowOf(family));
                TryImproveLevel(world, family, belowCell, FluidBlocks.FlowDistance(family));
                QueueActive(world, family, belowCell);
                return;
            }

            if (FeedsFall(world, family, cell, belowCell))
            {
                if (!acted)
                    familyActive.Remove(cell);
                return;
            }

            if (level >= 2)
            {
                int spread = SpreadMask(world, family, cell);
                for (int i = 0; i < HorizontalOffsets.Length; i++)
                {
                    if ((spread & (1 << i)) == 0) continue;
                    BlockPosition next = cell + HorizontalOffsets[i];
                    world.SetBlock(next, FluidBlocks.FlowOf(family));
                    TryImproveLevel(world, family, next, level - 1);
                    QueueActive(world, family, next);
                    acted = true;
                }
            }

            if (!acted)
                familyActive.Remove(cell);
        }

        // ADR 0013: the seam between the core and the frontier is a wall for fluids. Every peer
        // simulates the core in lockstep, but each loads different frontier columns, so a core
        // cell that read frontier neighbours would decide differently per peer with no delta to
        // repair it. The host alone simulates the frontier and broadcasts only frontier changes,
        // so a frontier cell must not write into the core either. Set from the cell being decided.
        bool simInCore;

        void SimulateFrom(VoxelWorld world, BlockPosition cell) => simInCore = world.Bounds.Contains(cell);

        bool Reach(VoxelWorld world, BlockPosition p) => world.Contains(p) && world.Bounds.Contains(p) == simInCore;

        static bool IsOpening(BlockId id) => id == BlockRegistry.Air || BlockRegistry.SnowDepth(id) > 0;

        bool CanEnter(VoxelWorld world, BlockPosition cell) =>
            Reach(world, cell) && IsOpening(world.GetBlock(cell));

        // One bit per horizontal neighbor. Prefer all equally near drops.
        // A fed chute counts as a drain, even if there is no room for new
        // flow there. The same predicate schedules cells and commits spread.
        int SpreadMask(VoxelWorld world, FluidFamily family, BlockPosition cell)
        {
            int openings = 0;
            int drops = 0;
            var flow = FluidBlocks.FlowOf(family);
            var source = FluidBlocks.SourceOf(family);
            for (int i = 0; i < HorizontalOffsets.Length; i++)
            {
                var next = cell + HorizontalOffsets[i];
                if (!Reach(world, next)) continue;
                var id = world.GetBlock(next);
                if (IsOpening(id)) openings |= 1 << i;
                else if (id != flow) continue;

                var below = next + Down;
                if (!Reach(world, below)) continue;
                var lower = world.GetBlock(below);
                if (IsOpening(lower) || lower == flow || lower == source) drops |= 1 << i;
            }
            return drops == 0 ? openings : openings & drops;
        }

        bool HasSupport(VoxelWorld world, FluidFamily family, BlockPosition cell, int level)
        {
            SimulateFrom(world, cell);
            BlockPosition above = cell + Up;
            if (Reach(world, above) &&
                FluidBlocks.TryGetFamily(world.GetBlock(above), out FluidFamily aboveFamily) &&
                aboveFamily == family &&
                (FluidBlocks.IsSource(world.GetBlock(above)) || flowLevels.ContainsKey(above)))
            {
                return true;
            }

            foreach (BlockPosition offset in HorizontalOffsets)
            {
                BlockPosition next = cell + offset;
                if (!Reach(world, next))
                    continue;

                BlockId neighbor = world.GetBlock(next);
                if (!FluidBlocks.TryGetFamily(neighbor, out FluidFamily neighborFamily) ||
                    neighborFamily != family)
                {
                    continue;
                }

                int neighborLevel = FluidBlocks.IsSource(neighbor)
                    ? FluidBlocks.FlowDistance(family)
                    : (flowLevels.TryGetValue(next, out int known) ? known : 0);

                if (neighborLevel > level)
                    return true;
            }

            return false;
        }

        // Freshwater quenches adjacent emberflow sources into black basalt (§5.4). The dead
        // source's flows lose their support and retract over the following emberflow steps.
        bool TryQuenchAdjacentEmberflow(VoxelWorld world, BlockPosition cell)
        {
            bool quenched = false;

            foreach (BlockPosition offset in SixNeighbors)
            {
                BlockPosition next = cell + offset;
                if (!Reach(world, next) || world.GetBlock(next) != BlockRegistry.Emberflow)
                    continue;

                world.SetBlock(next, BlockRegistry.BlackBasalt);
                flowLevels.Remove(next);
                RemoveActiveAllFamilies(next);
                ActivateFluidNeighbors(world, next);
                quenched = true;
            }

            return quenched;
        }

        // Emberflow burns adjacent wood/foliage away (§5.4): each flammable neighbor rolls a
        // deterministic per-step chance seeded by (world seed, position, absolute tick), so
        // peers burn the same blocks at the same world ticks.
        bool TryIgniteNeighbors(VoxelWorld world, BlockPosition cell, long tick)
        {
            bool anyFlammable = false;

            foreach (BlockPosition offset in SixNeighbors)
            {
                BlockPosition next = cell + offset;
                if (!Reach(world, next) || !IsFlammable(world.GetBlock(next)))
                    continue;

                anyFlammable = true;

                int salt = unchecked(7333 + (int)(tick & 0x3fffffff));
                if (DeterministicHash.Hash(worldSeed, next.X, next.Y, next.Z, salt) % 100u < IgnitionChancePercent)
                    world.SetBlock(next, BlockRegistry.Air);
            }

            // Stay active while flammables remain in contact so the burn keeps rolling.
            return anyFlammable;
        }

        static bool IsFlammable(BlockId block) =>
            block == BlockRegistry.BranchwoodLog ||
            block == BlockRegistry.SmoothBranchwood ||
            block == BlockRegistry.WorkPlank ||
            block == BlockRegistry.Leafmoss ||
            block == BlockRegistry.Thornbrush;
    }
}
