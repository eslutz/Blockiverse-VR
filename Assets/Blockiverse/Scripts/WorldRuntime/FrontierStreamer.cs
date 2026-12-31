using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Blockiverse.Core;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;

namespace Blockiverse.Gameplay
{
    // ADR 0013 step 3: keeps the frontier loaded around a focus point. Columns
    // generate one at a time on a worker into a scratch world (generation is pure,
    // so it never touches live state) and are adopted on the main thread, where
    // recorded edits are written back and listeners refresh light and meshes.
    // Columns well outside the view are dropped; their edits stay in the change
    // log, so they come back as the player left them.
    public sealed class FrontierStreamer
    {
        /// <summary>The world extends this far from the core's centre on each axis.</summary>
        public const int LimitBlocks = WorldBounds.FrontierLimit;
        public const int DefaultViewChunks = 10;

        // Size the initial working set for one player's view. This is a capacity
        // hint only. Larger worlds and additional players grow normally.
        const int Diameter = 2 * DefaultViewChunks + 1;
        public const int ViewColumns = Diameter * Diameter;
        // Columns stay loaded this many chunks past the view, so walking back and
        // forth across a boundary does not regenerate the same column.
        const int Hysteresis = 2;
        const int Edge = WorldConstants.ChunkSize;

        readonly VoxelWorld world;
        readonly int generationSeed;
        readonly TaskScheduler scheduler;
        ColumnBuilder worker, immediate;
        CancellationTokenSource cancellation;
        bool releaseFirst;
        readonly int centerX, centerZ;
        readonly List<(int x, int z)> scratch = new();
        readonly BlockPosition[] single = new BlockPosition[1];
        Task<VoxelWorld> job;
        int jobX, jobZ;
        readonly List<(int x, int z)> centers = new();
        readonly Dictionary<(int x, int z), int> demand = new();
        readonly List<(int x, int z, int distance)> ordered = new();
        readonly Queue<(int x, int z)> retire = new();
        const int RetirePerUpdate = 2;
        public const float IdleGraceSeconds = 5f;
        float idle;
        int next, previousRadius = -1;
        public int DemandRebuilds { get; private set; }
        static readonly Unity.Profiling.ProfilerMarker DemandMarker = new("Blockiverse.Frontier.Demand");
        static readonly Unity.Profiling.ProfilerMarker AdoptMarker = new("Blockiverse.Frontier.Adopt");
        static readonly Unity.Profiling.ProfilerMarker BuildMarker = new("Blockiverse.Frontier.Generate");
        static readonly Unity.Profiling.ProfilerMarker ReleaseMarker = new("Blockiverse.Frontier.Release");

        public FrontierStreamer(VoxelWorld world, int seed, TaskScheduler scheduler = null)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            this.scheduler = scheduler ?? TaskScheduler.Default;
            if (world.ChunkSize != Edge) throw new ArgumentException("Frontier columns need 16-block chunks.", nameof(world));
            generationSeed = seed;
            centerX = world.Bounds.Width / 2;
            centerZ = world.Bounds.Depth / 2;
        }

        public int ViewChunks { get; set; } = DefaultViewChunks;
        public bool Busy => job != null;
        // A worker can finish between the last cancellation check and returning
        // its scratch column. Even a quick return to the same coordinate must
        // not revive a generation cancelled on the preceding turn.
        public bool AwaitingAdoption => job != null && job.Status == TaskStatus.RanToCompletion &&
            !cancellation.IsCancellationRequested;

        public event Action<int, int> ColumnLoaded;
        public event Action<int, int> ColumnUnloaded;

        /// <summary>Whether a chunk column may hold frontier land: outside the core and inside the limit.</summary>
        public bool Allows(int chunkX, int chunkZ)
        {
            if (!world.IsOutsideCore(chunkX, chunkZ)) return false;
            int x0 = chunkX * Edge, z0 = chunkZ * Edge;
            return x0 >= centerX - LimitBlocks && x0 + Edge <= centerX + LimitBlocks &&
                   z0 >= centerZ - LimitBlocks && z0 + Edge <= centerZ + LimitBlocks;
        }

        /// <summary>Whether a block column lies past the world's edge, where nothing will ever load.</summary>
        public bool PastLimit(int x, int z) => !world.Bounds.WithinLimit(x, z);

        /// <summary>Adopts a finished column, drops distant ones and starts the nearest missing one.
        /// Returns the number of columns loaded this call.</summary>
        public int Update(BlockPosition focus)
        {
            single[0] = focus;
            return Update(single);
        }

        /// <summary>As <see cref="Update(BlockPosition)"/>, keeping the frontier loaded around every
        /// focus: a host keeps each player's area so it can validate their edits.</summary>
        public int Update(IReadOnlyList<BlockPosition> foci, float elapsed = 0, TerrainWorkBudget budget = null)
        {
            bool empty = foci == null || foci.Count == 0;
            idle = empty ? idle + Math.Max(0, elapsed) : 0;
            if (empty && idle < IdleGraceSeconds)
            {
                budget?.Withdraw(TerrainWorkBudget.Work.Column);
                return 0;
            }
            if (Changed(foci)) RefreshDemand(foci);

            bool ready = false;
            if (job != null)
            {
                bool wanted = demand.ContainsKey((jobX, jobZ)) && !world.IsFrontierColumnLoaded(jobX, jobZ);
                if (!wanted && !job.IsCompleted) cancellation.Cancel();
                if (job.IsCompleted)
                {
                    ready = wanted && AwaitingAdoption;
                    if (!ready)
                    {
                        if (job.IsFaulted)
                            BlockiverseLog.Warning(BlockiverseLogCategory.General,
                                $"Frontier column {jobX},{jobZ} failed: {job.Exception.GetBaseException().Message}");
                        if (wanted) previousRadius = -1;
                        job = null;
                        cancellation.Dispose();
                        cancellation = null;
                    }
                }
            }

            if (!ready && retire.Count == 0) budget?.Withdraw(TerrainWorkBudget.Work.Column);
            int loaded = 0;
            int released = 0;
            while (ready || retire.Count > 0 && released < RetirePerUpdate)
            {
                TerrainWorkBudget.Charge charge = default;
                if (budget != null && !budget.TryBegin(TerrainWorkBudget.Work.Column, out charge)) break;
                using var sample = charge;
                // If a single unit exhausts the frame, alternate admission and retirement.
                if (!ready || releaseFirst && retire.Count > 0 && released < RetirePerUpdate)
                {
                    var column = retire.Dequeue();
                    Drop(column.x, column.z);
                    releaseFirst = false;
                    ++released;
                    continue;
                }
                var done = job;
                job = null;
                cancellation.Dispose();
                cancellation = null;
                Adopt(done.Result, jobX, jobZ);
                ready = false;
                releaseFirst = true;
                ++loaded;
            }
            while (!empty && job == null && next < ordered.Count)
            {
                var (cx, cz, _) = ordered[next++];
                if (world.IsFrontierColumnLoaded(cx, cz)) continue;
                jobX = cx;
                jobZ = cz;
                cancellation = new CancellationTokenSource();
                var token = cancellation.Token;
                var builder = worker ??= new ColumnBuilder(world, generationSeed);
                job = Task.Factory.StartNew(() => builder.Build(cx, cz, token), token,
                    TaskCreationOptions.DenyChildAttach, scheduler);
            }
            return loaded;
        }

        bool Changed(IReadOnlyList<BlockPosition> foci)
        {
            if (ViewChunks != previousRadius || centers.Count != (foci?.Count ?? 0)) return true;
            for (int i = 0; i < centers.Count; i++)
                if (centers[i] != (FloorDiv(foci[i].X, Edge), FloorDiv(foci[i].Z, Edge))) return true;
            return false;
        }

        void RefreshDemand(IReadOnlyList<BlockPosition> foci)
        {
            using var scope = DemandMarker.Auto();
            DemandRebuilds++;
            previousRadius = ViewChunks;
            centers.Clear();
            demand.Clear();
            ordered.Clear();
            retire.Clear();
            next = 0;
            int r = ViewChunks;
            for (int i = 0; i < (foci?.Count ?? 0); i++)
            {
                int fx = FloorDiv(foci[i].X, Edge), fz = FloorDiv(foci[i].Z, Edge);
                centers.Add((fx, fz));
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int d = dx * dx + dz * dz;
                    if (d > r * r || !Allows(fx + dx, fz + dz)) continue;
                    var key = (fx + dx, fz + dz);
                    if (!demand.TryGetValue(key, out int old) || old > d) demand[key] = d;
                }
            }
            foreach (var pair in demand)
                if (!world.IsFrontierColumnLoaded(pair.Key.x, pair.Key.z))
                    ordered.Add((pair.Key.x, pair.Key.z, pair.Value));
            ordered.Sort((a, b) => a.distance.CompareTo(b.distance));
            foreach (var (x, z) in world.FrontierColumns())
            {
                bool near = false;
                foreach (var focus in centers)
                    if (Math.Abs(x - focus.x) <= r + Hysteresis && Math.Abs(z - focus.z) <= r + Hysteresis)
                    {
                        near = true;
                        break;
                    }
                if (!near) retire.Enqueue((x, z));
            }
        }

        /// <summary>Loads a column on the calling thread. For tests and arrival points.</summary>
        public void LoadNow(int chunkX, int chunkZ)
        {
            if (!Allows(chunkX, chunkZ) || world.IsFrontierColumnLoaded(chunkX, chunkZ)) return;
            previousRadius = -1;
            if (jobX == chunkX && jobZ == chunkZ && AwaitingAdoption)
            {
                var active = job;
                job = null;
                cancellation.Dispose();
                cancellation = null;
                Adopt(active.Result, chunkX, chunkZ);
                return;
            }
            // The generator owns vegetation scratch state. A synchronous landing must never
            // run concurrently on the worker's generator or wait for an unrelated column.
            immediate ??= new ColumnBuilder(world, generationSeed);
            Adopt(immediate.Build(chunkX, chunkZ, CancellationToken.None), chunkX, chunkZ);
        }

        /// <summary>Loads every allowed column within <paramref name="radiusChunks"/> of a point, now.</summary>
        public void LoadAround(BlockPosition focus, int radiusChunks)
        {
            int fx = FloorDiv(focus.X, Edge), fz = FloorDiv(focus.Z, Edge);
            for (int dz = -radiusChunks; dz <= radiusChunks; dz++)
            for (int dx = -radiusChunks; dx <= radiusChunks; dx++)
                LoadNow(fx + dx, fz + dz);
        }

        public void UnloadAll()
        {
            previousRadius = -1;
            if (job != null)
            {
                cancellation.Cancel();
                _ = ObserveDiscarded(job, cancellation);
                worker = null;
                job = null;
                cancellation = null;
            }
            retire.Clear();
            demand.Clear();
            ordered.Clear();
            scratch.Clear();
            foreach (var column in world.FrontierColumns()) scratch.Add(column);
            foreach (var (x, z) in scratch) Drop(x, z);
            scratch.Clear();
        }

        static async Task ObserveDiscarded(Task<VoxelWorld> pending, CancellationTokenSource lifetime)
        {
            try { await pending; }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception exception)
            {
                BlockiverseLog.Warning(BlockiverseLogCategory.General,
                    $"Discarded frontier generation failed: {exception.GetBaseException().Message}");
            }
            finally { lifetime.Dispose(); }
        }

        // Captures only seed and geometry. Even a retiring worker has no live world reference.
        sealed class ColumnBuilder
        {
            readonly int height, worldSeed;
            readonly TerrainRevision revision;
            readonly FrontierGenerator generator;

            public ColumnBuilder(VoxelWorld source, int seed)
            {
                height = source.Bounds.Height;
                worldSeed = source.Seed;
                revision = source.TerrainRevision;
                generator = new FrontierGenerator(seed, height);
            }

            public VoxelWorld Build(int chunkX, int chunkZ, CancellationToken token)
            {
                using var scope = BuildMarker.Auto();
                var column = new VoxelWorld(new WorldBounds(1, height, 1), Edge, worldSeed, revision);
                column.LoadFrontierColumn(chunkX, chunkZ);
                generator.Generate(column, chunkX, chunkZ, token);
                return column;
            }
        }

        void Adopt(VoxelWorld column, int chunkX, int chunkZ)
        {
            using var scope = AdoptMarker.Auto();
            if (world.IsFrontierColumnLoaded(chunkX, chunkZ)) return;
            world.AdoptFrontierColumn(column, chunkX, chunkZ);
            world.ReapplyChanges(chunkX, chunkZ);
            ColumnLoaded?.Invoke(chunkX, chunkZ);
        }

        void Drop(int chunkX, int chunkZ)
        {
            using var scope = ReleaseMarker.Auto();
            if (world.UnloadFrontierColumn(chunkX, chunkZ)) ColumnUnloaded?.Invoke(chunkX, chunkZ);
        }

        static int FloorDiv(int value, int size) => value >= 0 ? value / size : -((-value + size - 1) / size);
    }
}
