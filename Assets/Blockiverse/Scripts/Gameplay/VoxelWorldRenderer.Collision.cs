using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Makes collision only where something can use it. Rays, teleports, footing and the checks for
    // muffled sound all start at the local player and end within 42 blocks. A chunk farther away
    // waits, and is made solid long before a walking player gets there. A teleport or respawn makes
    // its landing area solid before anything can fall.
    public sealed partial class VoxelWorldRenderer
    {
        // Five whole columns past the player's own, so at least 80 blocks.
        internal const int CollisionChunks = 5;

        [Flags]
        internal enum CollisionLayers { None = 0, Solid = 1, Fluid = 2, Foliage = 4 }

        // Every cooked surface keeps its own ray hit and XRI collider mapping. Share the
        // interactable and its event lists across at most 4x4 chunks at a single height.
        // Water has its own targets. Signed shifts also group negative frontier coordinates.
        readonly Dictionary<(ChunkCoordinate, CollisionLayers), VoxelTeleportationArea> teleportAreas = new();

        void SetTeleportSurface(ChunkCoordinate chunk, CollisionLayers layer, MeshCollider surface, bool ready)
        {
            if (!Application.isPlaying || layer == CollisionLayers.Foliage || surface == null) return;
            var key = (new ChunkCoordinate(chunk.X >> 2, chunk.Y, chunk.Z >> 2), layer);
            if (!teleportAreas.TryGetValue(key, out var area))
            {
                if (!ready) return;
                // A separate owner survives unloading the first chunk. Keep its hierarchy
                // free of colliders so XRI never discovers uncooked or foliage children.
                var owner = new GameObject("Terrain teleport area") { layer = surface.gameObject.layer };
                owner.transform.SetParent(transform, false);
                area = owner.AddComponent<VoxelTeleportationArea>();
                teleportAreas.Add(key, area);
            }

            if (ready)
                area.RegisterCollider(surface);
            else if (area.UnregisterCollider(surface) && area.colliders.Count == 0)
            {
                teleportAreas.Remove(key);
                area.enabled = false;
                DestroyGeneratedObject(area.gameObject);
            }
        }

        void ClearTeleportAreas()
        {
            foreach (var area in teleportAreas.Values)
            {
                if (area == null) continue;
                // Destroy runs at frame end. Unregister now when swapping worlds.
                area.enabled = false;
                DestroyGeneratedObject(area.gameObject);
            }
            teleportAreas.Clear();
        }

        // Set while a landing area or a whole world is made on purpose, wherever the player is.
        bool cookEverywhere;
        ChunkCoordinate? collisionCenter;
        BlockiversePlayerRigAnchor collisionAnchor;

        /// <summary>Whether a chunk's collision is left for later because nobody is near it.</summary>
        public bool IsCollisionDeferred(ChunkCoordinate chunk) =>
            chunkTargets.TryGetValue(chunk, out var target) && target.DeferredCollision != CollisionLayers.None;

        void ResetCollision()
        {
            collisionCenter = null;
            var anchor = viewer != null ? viewer.GetComponentInParent<BlockiversePlayerRigAnchor>() : null;
            if (anchor == collisionAnchor) return;
            if (collisionAnchor != null) collisionAnchor.Relocated -= SolidifyLanding;
            collisionAnchor = anchor;
            if (collisionAnchor != null) collisionAnchor.Relocated += SolidifyLanding;
        }

        static bool Within(ChunkCoordinate chunk, ChunkCoordinate eye, int chunks) =>
            Math.Abs(chunk.X - eye.X) <= chunks && Math.Abs(chunk.Z - eye.Z) <= chunks;

        ChunkWorkQueue QueueOf(CollisionLayers layer) => layer switch
        {
            CollisionLayers.Fluid => pendingFluidColliderRebuilds,
            CollisionLayers.Foliage => pendingFoliageColliderRebuilds,
            _ => pendingColliderRebuilds
        };

        void RequestCook(ChunkCoordinate chunk, CollisionLayers layer)
        {
            if (!chunkTargets.TryGetValue(chunk, out var target)) return;
            if (cookEverywhere || ViewerChunk() is not ChunkCoordinate eye || Within(chunk, eye, CollisionChunks))
            {
                target.DeferredCollision &= ~layer;
                QueueOf(layer).Enqueue(chunk);
                return;
            }
            QueueOf(layer).Remove(chunk);
            target.DeferredCollision |= layer;
        }

        // An edit to solid ground can leave a separate surface in the same
        // chunk untouched. Compare the actual triangles, including winding.
        // The pooled Mesh instance alone cannot identify PhysX's last copy.
        readonly List<Vector3> collisionVertices = new();
        readonly List<int> collisionIndices = new();

        bool HasCurrentShape(ChunkCoordinate chunk, CollisionLayers layer, CollisionLayers dropped,
            Mesh mesh, IReadOnlyList<Vector3> vertices, IReadOnlyList<int> indices)
        {
            if ((dropped & layer) != 0 || mesh == null || !mesh.isReadable ||
                vertices.Count == 0 || mesh.vertexCount != vertices.Count ||
                mesh.subMeshCount != 1 || mesh.GetIndexCount(0) != indices.Count ||
                QueueOf(layer).Contains(chunk) || !chunkTargets.TryGetValue(chunk, out var target) ||
                (target.DeferredCollision & layer) != 0 ||
                !TryGetCollision(chunk, layer, out var collider, out _) ||
                collider == null || collider.sharedMesh != mesh) return false;

            mesh.GetVertices(collisionVertices);
            for (int i = 0; i < collisionVertices.Count; ++i)
                if (!collisionVertices[i].Equals(vertices[i])) return false;
            mesh.GetTriangles(collisionIndices, 0);
            for (int i = 0; i < collisionIndices.Count; ++i)
                if (collisionIndices[i] != indices[i]) return false;
            return true;
        }

        void ForgetCook(ChunkCoordinate chunk, CollisionLayers layer)
        {
            QueueOf(layer).Remove(chunk);
            if (chunkTargets.TryGetValue(chunk, out var target)) target.DeferredCollision &= ~layer;
        }

        // The player walked on after this was queued.
        bool NoLongerNeeded(ChunkCoordinate chunk, CollisionLayers layer)
        {
            if (cookEverywhere || ViewerChunk() is not ChunkCoordinate eye || Within(chunk, eye, CollisionChunks) ||
                !chunkTargets.TryGetValue(chunk, out var target)) return false;
            target.DeferredCollision |= layer;
            return true;
        }

        // Queues what the player came close to. If the ground right here was still waiting, the player
        // did not walk here, so it cannot wait for a turn.
        void FollowViewer()
        {
            if (ViewerChunk() is not ChunkCoordinate eye) return;
            if (collisionCenter is ChunkCoordinate last && last.X == eye.X && last.Z == eye.Z) return;
            collisionCenter = eye;
            bool landing = false;
            int layers = ChunkCount(world.Bounds.Height);
            for (int z = eye.Z - CollisionChunks; z <= eye.Z + CollisionChunks; z++)
            for (int x = eye.X - CollisionChunks; x <= eye.X + CollisionChunks; x++)
            for (int y = 0; y < layers; y++)
            {
                var chunk = new ChunkCoordinate(x, y, z);
                if (Requeue(chunk) && Within(chunk, eye, 1)) landing = true;
            }
            if (landing) CookAround(eye);
            CloseSeams(eye);
        }

        bool Requeue(ChunkCoordinate chunk)
        {
            if (!chunkTargets.TryGetValue(chunk, out var target) || target == null ||
                target.DeferredCollision == CollisionLayers.None) return false;
            var waiting = target.DeferredCollision;
            target.DeferredCollision = CollisionLayers.None;
            if ((waiting & CollisionLayers.Solid) != 0) pendingColliderRebuilds.Enqueue(chunk);
            if ((waiting & CollisionLayers.Fluid) != 0) pendingFluidColliderRebuilds.Enqueue(chunk);
            if ((waiting & CollisionLayers.Foliage) != 0) pendingFoliageColliderRebuilds.Enqueue(chunk);
            return true;
        }

        void SolidifyLanding()
        {
            if (world == null || this == null) return;
            FollowViewer();
            // Also what was queued or on a worker already.
            if (ViewerChunk() is ChunkCoordinate eye) CookAround(eye);
        }

        void CookAround(ChunkCoordinate eye)
        {
            using var scope = CookMarker.Auto();
            if (IsBuildingNear(eye)) PublishAllBuilds();
            int layers = ChunkCount(world.Bounds.Height);
            for (int z = eye.Z - 1; z <= eye.Z + 1; z++)
            for (int x = eye.X - 1; x <= eye.X + 1; x++)
            for (int y = 0; y < layers; y++)
            {
                var chunk = new ChunkCoordinate(x, y, z);
                PublishBakeNow(chunk, CollisionLayers.Solid);
                if (pendingColliderRebuilds.Remove(chunk)) Cook(chunk, CollisionLayers.Solid);
            }
        }
    }
}
