using System.Collections.Generic;
using Blockiverse.Voxel;
using Unity.Jobs;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Preparing a collision mesh is the slow part of making a chunk solid, and Unity allows it on a
    // worker thread. The main thread then only hands the finished result to the collider. A mesh may
    // not change while it is being read, so a rebuild or release first takes its bake back.
    public sealed partial class VoxelWorldRenderer
    {
        // Leaves workers free for the jobs a frame waits on.
        const int MaxBakes = 2;

        struct BakeJob : IJob
        {
            public EntityId Mesh;
            public MeshColliderCookingOptions Options;
            public void Execute() => Physics.BakeMesh(Mesh, false, Options);
        }

        readonly struct Bake
        {
            public readonly ChunkCoordinate Chunk;
            public readonly CollisionLayers Layer;
            // A null handle means the mesh is ready but still awaits its publication turn.
            public readonly JobHandle? Handle;
            public Bake(ChunkCoordinate chunk, CollisionLayers layer, JobHandle? handle) => (Chunk, Layer, Handle) = (chunk, layer, handle);
        }

        readonly List<Bake> baking = new(MaxBakes);

        /// <summary>Collision meshes being prepared on worker threads right now.</summary>
        public int BakingColliderCount
        {
            get
            {
                int count = 0;
                foreach (var bake in baking)
                    if (bake.Handle.HasValue) count++;
                return count;
            }
        }

        // Return worker ownership independently of the collider budget. Keep the result in
        // its original slot so edits, landing and teardown still find the right mesh.
        void ReleaseBakeHandles(bool wait)
        {
            for (int i = 0; i < baking.Count; i++)
            {
                var bake = baking[i];
                if (bake.Handle is not JobHandle handle || (!wait && !handle.IsCompleted)) continue;
                handle.Complete();
                baking[i] = new Bake(bake.Chunk, bake.Layer, null);
            }
        }

        int QueuedColliders => pendingColliderRebuilds.Count + pendingFluidColliderRebuilds.Count + pendingFoliageColliderRebuilds.Count;

        // False if there is nothing to prepare, such as a mesh that became empty.
        bool TryStartBake(ChunkCoordinate chunk, CollisionLayers layer)
        {
            if (!TryGetCollision(chunk, layer, out var collider, out var mesh) || mesh == null || mesh.vertexCount == 0) return false;
            // The result is only reused if the collider asks for the same options.
            var job = new BakeJob { Mesh = mesh.GetEntityId(), Options = collider.cookingOptions };
            baking.Add(new Bake(chunk, layer, job.Schedule()));
            JobHandle.ScheduleBatchedJobs();
            return true;
        }

        // Hands over what is ready, oldest first, within this frame's share.
        void PublishBakes()
        {
            for (int i = 0; i < baking.Count;)
            {
                if (baking[i].Handle is { IsCompleted: false }) { i++; continue; }
                TerrainWorkBudget.Charge charge = default;
                if (TerrainBudget != null && !TerrainBudget.TryBegin(TerrainWorkBudget.Work.Collider, out charge)) return;
                using (charge) PublishBake(i);
            }
        }

        void PublishBake(int index)
        {
            var bake = baking[index];
            baking.RemoveAt(index);
            bake.Handle?.Complete();
            Cook(bake.Chunk, bake.Layer);
        }

        void PublishAllBakes()
        {
            while (baking.Count > 0) PublishBake(0);
        }

        void PublishBakeNow(ChunkCoordinate chunk, CollisionLayers layer)
        {
            for (int i = baking.Count - 1; i >= 0; i--)
                if (baking[i].Layer == layer && baking[i].Chunk.Equals(chunk)) PublishBake(i);
        }

        // The mesh is about to change or go. The caller asks for new collision if there is to be any.
        CollisionLayers DropBakes(ChunkCoordinate chunk)
        {
            CollisionLayers dropped = CollisionLayers.None;
            for (int i = baking.Count - 1; i >= 0; i--)
            {
                if (!baking[i].Chunk.Equals(chunk)) continue;
                dropped |= baking[i].Layer;
                baking[i].Handle?.Complete();
                baking.RemoveAt(i);
            }
            return dropped;
        }

        void DropAllBakes()
        {
            foreach (var bake in baking) bake.Handle?.Complete();
            baking.Clear();
        }
    }
}
