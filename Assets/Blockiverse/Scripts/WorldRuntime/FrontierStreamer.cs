using System;
using System.Collections.Generic;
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
        // Columns stay loaded this many chunks past the view, so walking back and
        // forth across a boundary does not regenerate the same column.
        const int Hysteresis = 2;
        const int Edge = WorldConstants.ChunkSize;

        readonly VoxelWorld world;
        readonly FrontierGenerator generator;
        readonly int centerX, centerZ;
        readonly List<(int x, int z)> scratch = new();
        readonly BlockPosition[] single = new BlockPosition[1];
        Task<VoxelWorld> job;
        int jobX, jobZ;

        public FrontierStreamer(VoxelWorld world, int seed)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            if (world.ChunkSize != Edge) throw new ArgumentException("Frontier columns need 16-block chunks.", nameof(world));
            generator = new FrontierGenerator(seed, world.Bounds.Height);
            centerX = world.Bounds.Width / 2;
            centerZ = world.Bounds.Depth / 2;
        }

        public int ViewChunks { get; set; } = DefaultViewChunks;
        public bool Busy => job != null;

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
        public int Update(IReadOnlyList<BlockPosition> foci)
        {
            int loaded = 0;
            if (job != null && job.IsCompleted)
            {
                var done = job;
                job = null;
                if (done.Status == TaskStatus.RanToCompletion) { Adopt(done.Result, jobX, jobZ); loaded++; }
                else BlockiverseLog.Warning(BlockiverseLogCategory.General, $"Frontier column {jobX},{jobZ} failed: {done.Exception?.GetBaseException().Message}");
            }
            if (foci == null || foci.Count == 0) return loaded;

            Unload(foci, ViewChunks + Hysteresis);

            if (job == null && Nearest(foci, out int cx, out int cz))
            {
                jobX = cx;
                jobZ = cz;
                job = Task.Run(() => Build(cx, cz));
            }
            return loaded;
        }

        /// <summary>Loads a column on the calling thread. For tests and arrival points.</summary>
        public void LoadNow(int chunkX, int chunkZ)
        {
            if (!Allows(chunkX, chunkZ) || world.IsFrontierColumnLoaded(chunkX, chunkZ)) return;
            if (job != null && jobX == chunkX && jobZ == chunkZ) job.Wait();
            Adopt(Build(chunkX, chunkZ), chunkX, chunkZ);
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
            job?.Wait();
            job = null;
            scratch.Clear();
            foreach (var column in world.FrontierColumns()) scratch.Add(column);
            foreach (var (x, z) in scratch) Drop(x, z);
            scratch.Clear();
        }

        VoxelWorld Build(int chunkX, int chunkZ)
        {
            var column = new VoxelWorld(new WorldBounds(1, world.Bounds.Height, 1), Edge, world.Seed, world.TerrainRevision);
            column.LoadFrontierColumn(chunkX, chunkZ);
            generator.Generate(column, chunkX, chunkZ);
            return column;
        }

        void Adopt(VoxelWorld column, int chunkX, int chunkZ)
        {
            if (world.IsFrontierColumnLoaded(chunkX, chunkZ)) return;
            world.AdoptFrontierColumn(column, chunkX, chunkZ);
            world.ReapplyChanges(chunkX, chunkZ);
            ColumnLoaded?.Invoke(chunkX, chunkZ);
        }

        void Drop(int chunkX, int chunkZ)
        {
            if (world.UnloadFrontierColumn(chunkX, chunkZ)) ColumnUnloaded?.Invoke(chunkX, chunkZ);
        }

        void Unload(IReadOnlyList<BlockPosition> foci, int keep)
        {
            if (!world.HasFrontier) return;
            scratch.Clear();
            foreach (var (x, z) in world.FrontierColumns())
            {
                bool near = false;
                foreach (var focus in foci)
                    near |= Math.Abs(x - FloorDiv(focus.X, Edge)) <= keep && Math.Abs(z - FloorDiv(focus.Z, Edge)) <= keep;
                if (!near) scratch.Add((x, z));
            }
            foreach (var (x, z) in scratch) Drop(x, z);
            scratch.Clear();
        }

        // The missing column nearest to any focus, in a round view.
        bool Nearest(IReadOnlyList<BlockPosition> foci, out int bestX, out int bestZ)
        {
            int r = ViewChunks, best = int.MaxValue;
            bestX = bestZ = 0;
            foreach (var focus in foci)
            {
                int fx = FloorDiv(focus.X, Edge), fz = FloorDiv(focus.Z, Edge);
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int d = dx * dx + dz * dz;
                    if (d >= best || d > r * r) continue;
                    int x = fx + dx, z = fz + dz;
                    if (!Allows(x, z) || world.IsFrontierColumnLoaded(x, z)) continue;
                    best = d;
                    bestX = x;
                    bestZ = z;
                }
            }
            return best != int.MaxValue;
        }

        static int FloorDiv(int value, int size) => value >= 0 ? value / size : -((-value + size - 1) / size);
    }
}
