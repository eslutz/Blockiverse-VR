using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Gameplay
{
    // Chunk-bucketed index of every light-emitting block in the world, kept current from block
    // changes. The mesh builder asks it for the emitters within reach of a chunk so the per-face
    // line-of-sight bake only traces toward lights that could actually touch the chunk, instead
    // of scanning a padded 48^3 volume on every rebuild. Engine-free, like VoxelSkyLightMap.
    public sealed class VoxelEmitterIndex
    {
        readonly VoxelWorld world;
        readonly BlockRegistry registry;
        readonly HashSet<BlockId> emissiveBlocks = new();
        readonly Dictionary<ChunkCoordinate, List<BlockPosition>> buckets = new();
        readonly List<BlockPosition> scanScratch = new();

        public VoxelEmitterIndex(VoxelWorld world, BlockRegistry registry)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            this.registry = registry ?? throw new ArgumentNullException(nameof(registry));

            foreach (BlockDefinition definition in registry.All)
            {
                if (definition.EmissiveLight > 0)
                    emissiveBlocks.Add(definition.Id);
            }

            Rebuild();
        }

        public int Count { get; private set; }

        // Garden lamps are not voxel blocks. Keep the small, replicated visual
        // set separate from authoritative grid and column queries. A mesh job
        // copies the nearby tail on the main thread before it leaves the queue.
        readonly HashSet<BlockPosition> visualStakes = new();
        public int VisualStakeCount => visualStakes.Count;
        public bool SetVisualStake(BlockPosition p, bool on) =>
            on ? visualStakes.Add(p) : visualStakes.Remove(p);

        public int AppendVisualStakes(BlockPosition min, BlockPosition max, List<BlockPosition> results)
        {
            int start = results.Count;
            foreach (var p in visualStakes)
                if (p.X >= min.X && p.Y >= min.Y && p.Z >= min.Z &&
                    p.X <= max.X && p.Y <= max.Y && p.Z <= max.Z)
                    results.Add(p);
            return results.Count - start;
        }

        /// <summary>Chunk buckets currently allocated; for tests that unloading frees them.</summary>
        public int BucketCount => buckets.Count;

        /// <summary>ADR 0013: indexes the emitters of a newly loaded frontier column.</summary>
        public void LoadColumn(int chunkX, int chunkZ)
        {
            UnloadColumn(chunkX, chunkZ);
            ScanColumn(chunkX, chunkZ);
        }

        void ScanColumn(int chunkX, int chunkZ)
        {
            // Skip entire chunks whose palettes contain no emissive blocks.
            world.CollectColumnBlockPositions(chunkX, chunkZ, emissiveBlocks, scanScratch);
            IndexCollected();
        }

        /// <summary>ADR 0013: forgets the emitters of a frontier column that was dropped.</summary>
        public void UnloadColumn(int chunkX, int chunkZ)
        {
            // Visit only the buckets the column covers, and drop emptied ones, so the index
            // follows loaded terrain rather than everything ever explored.
            int x0 = chunkX * 16, z0 = chunkZ * 16;
            // The column may already be gone, so compute keys without the world's bounds check.
            ChunkCoordinate low = ChunkCoordinate.FromBlockPosition(new BlockPosition(x0, 0, z0), world.ChunkSize);
            ChunkCoordinate high = ChunkCoordinate.FromBlockPosition(
                new BlockPosition(x0 + 15, world.Bounds.Height - 1, z0 + 15), world.ChunkSize);
            for (int cy = low.Y; cy <= high.Y; cy++)
            for (int cz = low.Z; cz <= high.Z; cz++)
            for (int cx = low.X; cx <= high.X; cx++)
            {
                var key = new ChunkCoordinate(cx, cy, cz);
                if (!buckets.TryGetValue(key, out var bucket)) continue;
                for (int i = bucket.Count - 1; i >= 0; --i)
                {
                    var p = bucket[i];
                    if (p.X < x0 || p.X >= x0 + 16 || p.Z < z0 || p.Z >= z0 + 16) continue;
                    bucket.RemoveAt(i);
                    Count--;
                }
                if (bucket.Count == 0) buckets.Remove(key);
            }
        }

        public void Rebuild()
        {
            buckets.Clear();
            Count = 0;

            scanScratch.Clear();
            // One flat pass over the block array — far cheaper than a nested x/y/z loop with a
            // registry lookup per cell.
            world.CollectBlockPositions(emissiveBlocks, scanScratch);
            IndexCollected();
            // A server can first request lighting after a player has entered the
            // frontier. The core palette scan above excludes those columns.
            if (world.HasFrontier)
                foreach (var (x, z) in world.FrontierColumns()) ScanColumn(x, z);
        }

        void IndexCollected()
        {
            foreach (BlockPosition position in scanScratch)
                if (Active(world, position, world.GetBlock(position), world.GetBlockState(position)))
                    Add(position);

            scanScratch.Clear();
        }

        // Includes loaded frontier columns when a presentation is rebound.
        public void CollectAll(List<BlockPosition> results)
        {
            if (results == null) throw new ArgumentNullException(nameof(results));
            foreach (var bucket in buckets.Values) results.AddRange(bucket);
        }

        // A placed light occupies its voxel. Fluid directly over a wick covers
        // it, but rain, adjacent water and roofs do not. Derive this on load
        // and on both peers rather than storing a second state for the item.
        public static bool Active(VoxelWorld world, BlockPosition cell, BlockId id, int state) =>
            !(id == BlockRegistry.Lantern && LanternFuel.IsEmpty(state)) && !WickUnderFluid(world, cell, id);

        public static bool WickUnderFluid(VoxelWorld world, BlockPosition cell, BlockId id) =>
            id == BlockRegistry.Glowwick && cell.Y + 1 < world.Bounds.Height &&
            FluidBlocks.IsFluid(world.GetBlock(new BlockPosition(cell.X, cell.Y + 1, cell.Z)));

        public static bool ChangesWickBelow(VoxelWorld world, BlockChange change, out BlockPosition wick)
        {
            BlockPosition p = change.Position;
            wick = new BlockPosition(p.X, p.Y - 1, p.Z);
            return p.Y > 0 && FluidBlocks.IsFluid(change.PreviousBlock) != FluidBlocks.IsFluid(change.NewBlock) &&
                   world.GetBlock(wick) == BlockRegistry.Glowwick;
        }

        // Returns true when the set of emitters changed.
        public bool ApplyChange(BlockChange change)
        {
            bool wickChanged = ChangesWickBelow(world, change, out BlockPosition wick);
            if (wickChanged)
            {
                if (FluidBlocks.IsFluid(change.NewBlock)) Remove(wick);
                else Add(wick);
            }

            bool wasEmitter = emissiveBlocks.Contains(change.PreviousBlock) &&
                Active(world, change.Position, change.PreviousBlock, change.PreviousState);
            bool isEmitter = emissiveBlocks.Contains(change.NewBlock) &&
                Active(world, change.Position, change.NewBlock, change.NewState);

            if (wasEmitter == isEmitter)
                return wickChanged;

            if (isEmitter)
                Add(change.Position);
            else
                Remove(change.Position);

            return true;
        }

        public bool Contains(BlockPosition position)
        {
            return world.Contains(position) &&
                   buckets.TryGetValue(world.GetChunkCoordinate(position), out List<BlockPosition> bucket) &&
                   bucket.Contains(position);
        }

        // Appends every emitter whose block position lies inside [min, max] (inclusive).
        public void CollectInRange(BlockPosition min, BlockPosition max, List<BlockPosition> results)
        {
            if (results == null)
                throw new ArgumentNullException(nameof(results));

            if (buckets.Count == 0)
                return;

            int chunkSize = world.ChunkSize;
            ChunkCoordinate minChunk = ChunkCoordinate.FromBlockPosition(min, chunkSize);
            ChunkCoordinate maxChunk = ChunkCoordinate.FromBlockPosition(max, chunkSize);

            for (int cy = minChunk.Y; cy <= maxChunk.Y; cy++)
            {
                for (int cz = minChunk.Z; cz <= maxChunk.Z; cz++)
                {
                    for (int cx = minChunk.X; cx <= maxChunk.X; cx++)
                    {
                        if (!buckets.TryGetValue(new ChunkCoordinate(cx, cy, cz), out List<BlockPosition> bucket))
                            continue;

                        for (int i = 0; i < bucket.Count; i++)
                        {
                            BlockPosition position = bucket[i];
                            if (position.X >= min.X && position.X <= max.X &&
                                position.Y >= min.Y && position.Y <= max.Y &&
                                position.Z >= min.Z && position.Z <= max.Z)
                            {
                                results.Add(position);
                            }
                        }
                    }
                }
            }
        }

        void Add(BlockPosition position)
        {
            ChunkCoordinate chunk = world.GetChunkCoordinate(position);
            if (!buckets.TryGetValue(chunk, out List<BlockPosition> bucket))
            {
                bucket = new List<BlockPosition>();
                buckets[chunk] = bucket;
            }

            if (bucket.Contains(position))
                return;

            bucket.Add(position);
            Count++;
        }

        void Remove(BlockPosition position)
        {
            ChunkCoordinate chunk = world.GetChunkCoordinate(position);
            if (!buckets.TryGetValue(chunk, out List<BlockPosition> bucket))
                return;

            if (!bucket.Remove(position))
                return;

            Count--;
            if (bucket.Count == 0)
                buckets.Remove(chunk);
        }
    }
}
