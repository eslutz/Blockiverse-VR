using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Gameplay
{
    // Chunk-bucketed index of every light-emitting block in the world, kept current from block
    // changes. The mesh builder asks it for the emitters within reach of a chunk so the per-face
    // line-of-sight bake only traces toward lights that could actually touch the chunk, instead
    // of scanning the full padded volume on every rebuild. Engine-free, like VoxelSkyLightMap.
    public sealed class VoxelEmitterIndex
    {
        readonly VoxelWorld world;
        readonly BlockRegistry registry;
        readonly HashSet<BlockId> emissiveBlocks = new();
        // The renderer retires a column after its voxels have gone, but before
        // its light buckets are removed. Keep the reach with the source so a
        // departing mineral and a departing long-range fixture stay distinct.
        readonly Dictionary<ChunkCoordinate, List<(BlockPosition position, int radius)>> buckets = new();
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

        public IReadOnlyList<(BlockPosition position, int radius)> InChunk(ChunkCoordinate chunk) =>
            buckets.TryGetValue(chunk, out var bucket) ? bucket : Array.Empty<(BlockPosition, int)>();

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
                    var p = bucket[i].position;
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
            {
                var id = world.GetBlock(position);
                if (Active(world, position, id, world.GetBlockState(position)))
                    Add(position, id);
            }

            scanScratch.Clear();
        }

        // Includes loaded frontier columns when a presentation is rebound.
        public void CollectAll(List<BlockPosition> results)
        {
            if (results == null) throw new ArgumentNullException(nameof(results));
            foreach (var bucket in buckets.Values)
                foreach (var source in bucket) results.Add(source.position);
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
                else Add(wick, BlockRegistry.Glowwick);
            }

            bool wasEmitter = emissiveBlocks.Contains(change.PreviousBlock) &&
                Active(world, change.Position, change.PreviousBlock, change.PreviousState);
            bool isEmitter = emissiveBlocks.Contains(change.NewBlock) &&
                Active(world, change.Position, change.NewBlock, change.NewState);

            if (wasEmitter == isEmitter)
            {
                if (isEmitter && change.PreviousBlock != change.NewBlock)
                    Add(change.Position, change.NewBlock);
                return wickChanged;
            }

            if (isEmitter)
                Add(change.Position, change.NewBlock);
            else
                Remove(change.Position);

            return true;
        }

        public bool Contains(BlockPosition position)
        {
            return world.Contains(position) &&
                   buckets.TryGetValue(world.GetChunkCoordinate(position), out var bucket) &&
                   Find(bucket, position) >= 0;
        }

        // Probe bounds already include any outward steps through a covered face.
        // Keep the sampler's one-cell allowance for offset wicks and surface
        // samples. The final spherical cutoff and occlusion stay in the sampler.
        public int CollectVisualSources(BlockPosition firstProbe, BlockPosition lastProbe, List<BlockPosition> results)
        {
            const int r = VoxelLightSampler.MaxEmitterReachDistance;
            var min = firstProbe + new BlockPosition(-r, -r, -r);
            var max = lastProbe + new BlockPosition(r, r, r);
            Collect(min, max, results, visual: true);
            int stakeReach = r - LightSources.MaxRadius + LightSources.Stake.Radius;
            return AppendVisualStakes(firstProbe + new BlockPosition(-stakeReach, -stakeReach, -stakeReach),
                lastProbe + new BlockPosition(stakeReach, stakeReach, stakeReach), results);
        }

        // Gameplay and inventory queries ask for the whole box regardless of visual reach.
        public void CollectInRange(BlockPosition min, BlockPosition max, List<BlockPosition> results) =>
            Collect(min, max, results, visual: false);

        void Collect(BlockPosition min, BlockPosition max, List<BlockPosition> results, bool visual)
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
                        if (!buckets.TryGetValue(new ChunkCoordinate(cx, cy, cz), out var bucket))
                            continue;

                        for (int i = 0; i < bucket.Count; i++)
                        {
                            var (position, radius) = bucket[i];
                            int trim = visual ? LightSources.MaxRadius - radius : 0;
                            if (position.X >= min.X + trim && position.X <= max.X - trim &&
                                position.Y >= min.Y + trim && position.Y <= max.Y - trim &&
                                position.Z >= min.Z + trim && position.Z <= max.Z - trim)
                            {
                                results.Add(position);
                            }
                        }
                    }
                }
            }
        }

        static int Find(List<(BlockPosition position, int radius)> bucket, BlockPosition position)
        {
            for (int i = 0; i < bucket.Count; i++)
                if (bucket[i].position == position) return i;
            return -1;
        }

        void Add(BlockPosition position, BlockId id)
        {
            ChunkCoordinate chunk = world.GetChunkCoordinate(position);
            if (!buckets.TryGetValue(chunk, out var bucket))
                buckets[chunk] = bucket = new();

            int radius = LightSources.Get(id).Radius;
            if (radius == 0) radius = LightSources.MaxRadius;
            int existing = Find(bucket, position);
            if (existing >= 0)
            {
                bucket[existing] = (position, radius);
                return;
            }
            bucket.Add((position, radius));
            Count++;
        }

        void Remove(BlockPosition position)
        {
            ChunkCoordinate chunk = world.GetChunkCoordinate(position);
            if (!buckets.TryGetValue(chunk, out var bucket))
                return;

            int index = Find(bucket, position);
            if (index < 0) return;
            bucket.RemoveAt(index);
            Count--;
            if (bucket.Count == 0)
                buckets.Remove(chunk);
        }
    }
}
