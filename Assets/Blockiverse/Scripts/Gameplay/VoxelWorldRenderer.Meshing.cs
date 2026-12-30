using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Blockiverse.Core;
using Blockiverse.Voxel;
using Unity.Profiling;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Working out the visible faces of a chunk and their light is the slowest terrain work, so a
    // worker does it. The main thread takes a frozen copy of the blocks and later hands the finished
    // lists to the mesh. Results are handed over in the order they were started, so ground still
    // appears before what stands on it.
    public sealed partial class VoxelWorldRenderer
    {
        // Leaves cores for the frame itself.
        const int MaxBuilds = 2;
        // The player's own edits appear in the frame they are made.
        const int DirectChunks = 2;
        static readonly ProfilerMarker CopyMarker = new("Blockiverse.VoxelWorldRenderer.Copy");
        static readonly ProfilerMarker PublishMarker = new("Blockiverse.VoxelWorldRenderer.Publish");

        sealed class ChunkBuild
        {
            public readonly ChunkMeshWork Work;
            public readonly Action Run;
            public long Revision;
            public bool Initial, Dropped, DistantOnly, LightingOnly;
            public Task Task;

            public ChunkBuild(ChunkMeshWork work)
            {
                Work = work;
                Run = work.Run;
            }
        }

        readonly Queue<ChunkBuild> building = new(MaxBuilds);
        readonly Stack<ChunkBuild> idleBuilds = new(MaxBuilds);
        ChunkBuild preparation;
        ChunkCoordinate foregroundChunk;
        MeshLightReads spareReads;

        /// <summary>Chunks whose surface is being worked out on worker threads right now.</summary>
        public int BuildingChunkCount => building.Count + (preparation == null ? 0 : 1);
        public int PreparedEditCount { get; private set; }

        // Without a head there is no telling what is near.
        bool BuildsInBackground(ChunkCoordinate chunk, ChunkCoordinate? eye, bool allowNewTerrain = false)
        {
            if (!Application.isPlaying || sightlines == null || eye is not ChunkCoordinate near)
                return false;
            // First geometry in a streamed column can cost several milliseconds. Use the
            // existing ordered workers outside the immediate neighbourhood. Never let
            // this rule defer an edit, its support, or a surface already in use.
            bool background = !Within(chunk, near, DirectChunks) || rebuildQueue.IsUnhurried(chunk) ||
                (allowNewTerrain && !Within(chunk, near, 1) && !chunkTargets.ContainsKey(chunk) &&
                 world.IsFrontierColumnLoaded(chunk.X, chunk.Z));
            return background && !world.IsChunkEmpty(chunk);
        }

        /// <summary>
        /// Brackets a tick of the world. What it changes is drawn over the next frames, near the
        /// player too, while the player's own edits stay immediate.
        /// </summary>
        public void SetSimulating(bool simulating)
        {
            if (rebuildQueue != null) rebuildQueue.Simulating = simulating;
        }

        void StartBuild(ChunkCoordinate chunk, bool initial, bool distantOnly = false, bool lighting = false)
        {
            building.Enqueue(ScheduleBuild(chunk, initial, distantOnly, lighting));
        }

        ChunkBuild ScheduleBuild(ChunkCoordinate chunk, bool initial, bool distantOnly, bool lighting,
            MeshLightReads reads = null)
        {
            using var scope = CopyMarker.Auto();
            // Clearing a dirty request transfers it to this worker. Supersede an
            // older picture even though the new surface has not been published yet.
            if (!distantOnly && MakingDistant && building.Peek().Work.Chunk.Equals(chunk))
                building.Peek().Dropped = true;
            var build = idleBuilds.Count > 0 ? idleBuilds.Pop() : new ChunkBuild(new ChunkMeshWork(world, registry, skyLight, emitterIndex));
            build.Work.Take(chunk, NeedsDistantMesh(chunk), InStartArea(chunk), grovePlants);
            build.Work.Reads = reads;
            build.Initial = initial;
            build.Dropped = false;
            build.DistantOnly = distantOnly;
            build.LightingOnly = lighting;
            build.Revision = distantOnly ? rebuildQueue.Revisions(chunk).visual : rebuildQueue.NextRevision();
            build.Task = Task.Run(build.Run);
            return build;
        }

        // A dense edit already used this frame's foreground slot. Prepare one
        // adjacent surface during rendering, without claiming it or delaying
        // the first upload/cook. The regular pump still decides what goes next.
        void LateUpdate()
        {
            if (!foregroundEditBuilt || budgetFrame != Time.frameCount || TerrainBudget == null ||
                rebuildQueue == null || rebuildQueue.Count == 0 || rebuildQueue.HasInitialMeshes ||
                BuildingChunkCount != 0 || sightlines == null || ViewerChunk() is not ChunkCoordinate eye) return;
            var next = rebuildQueue.PeekPending(eye);
            // Only a geometry seam is worth a speculative snapshot. Relighting the
            // floor below an interior edit can otherwise occupy a worker just as
            // the next direct edit arrives, even though the shape never changed.
            if (rebuildQueue.IsLightingOnly(next)) return;
            if (Math.Abs(next.X - foregroundChunk.X) + Math.Abs(next.Y - foregroundChunk.Y) +
                Math.Abs(next.Z - foregroundChunk.Z) != 1 || BuildsInBackground(next, eye) ||
                world.IsChunkEmpty(next) || rebuildQueue.Revisions(next).visual == 0) return;
            if (!TerrainBudget.TryBegin(TerrainWorkBudget.Work.Mesh, out var charge)) return;
            using (charge)
            {
                spareReads ??= new MeshLightReads();
                spareReads.Reset(next.Y * world.ChunkSize - ChunkMeshBuilder.EmitterPadding);
                preparation = ScheduleBuild(next, false, false, false, spareReads);
                rebuildQueue.WatchPreparation(next);
            }
        }

        // No task wait on the edit path. A missed prediction, new request or
        // busy worker leaves the original synchronous path available.
        ChunkBuild TakePreparation(ChunkCoordinate chunk)
        {
            if (preparation == null || preparation.Dropped || !preparation.Task.IsCompleted ||
                rebuildQueue.Preparing is not ChunkCoordinate watched || !watched.Equals(chunk)) return null;
            var result = preparation;
            preparation = null;
            if (Finish(result)) return result;
            ReleaseBuild(result);
            return null;
        }

        void ReleaseBuild(ChunkBuild build)
        {
            build.Work.Release();
            idleBuilds.Push(build);
        }

        void RetirePreparation(bool wait = false)
        {
            if (preparation == null || !wait && !preparation.Task.IsCompleted) return;
            Finish(preparation);
            ReleaseBuild(preparation);
            preparation = null;
        }

        // Hands over what is ready, oldest first, within this frame's share.
        void PublishBuilds()
        {
            while (building.Count > 0 && building.Peek().Task.IsCompleted)
            {
                TerrainWorkBudget.Charge charge = default;
                if (TerrainBudget != null && !TerrainBudget.TryBegin(TerrainWorkBudget.Work.Mesh, out charge)) return;
                using (charge) PublishBuild();
            }
        }

        // Nothing to do until a worker is done, so a turn kept for meshes goes to the other work.
        void YieldMeshTurn()
        {
            if (building.Count == 0 || !building.Peek().Task.IsCompleted) TerrainBudget?.Withdraw(TerrainWorkBudget.Work.Mesh);
        }

        // Waits for the workers. For paths that must be complete on return.
        void PublishAllBuilds()
        {
            while (building.Count > 0) PublishBuild();
        }

        void PublishBuild()
        {
            using var scope = PublishMarker.Auto();
            var build = building.Dequeue();
            var work = build.Work;
            var chunk = work.Chunk;
            bool finished = Finish(build);
            if (build.DistantOnly)
            {
                // Never publish a stale picture over an edit or after a column reload.
                // A failed task uses the normal synchronous recovery, for this LOD only.
                if (!build.Dropped && rebuildQueue.IsCurrentVisual(chunk, build.Revision) &&
                    chunkTargets.TryGetValue(chunk, out var target) && target.DistantStale)
                {
                    if (finished)
                    {
                        UpdateDistantMesh(chunk, target, work.Blocks, work.Terrain, work.Fluid, work);
                        ShowOrHide(chunk, target, force: true);
                    }
                    else BuildDistantNow(chunk, target);
                }
            }
            else if (finished && !build.Dropped)
            {
                ++RebuiltChunks;
                Publish(chunk, work.Blocks, work.Openings, work.Terrain, work.Fluid, work.Foliage, build.Revision, work);
            }
            ReleaseBuild(build);
            if (!finished && !build.Dropped && !build.DistantOnly) RebuildChunk(chunk);
        }

        bool Finish(ChunkBuild build)
        {
            try
            {
                build.Task.GetAwaiter().GetResult();
                return true;
            }
            catch (Exception error)
            {
                BlockiverseLog.Error(BlockiverseLogCategory.Renderer, $"Chunk {build.Work.Chunk} failed on a worker thread: {error}", context: this);
                return false;
            }
        }

        // The chunk is about to be rebuilt from newer blocks, or its column is gone.
        void DropBuilds(ChunkCoordinate chunk)
        {
            if (preparation != null && preparation.Work.Chunk.Equals(chunk)) preparation.Dropped = true;
            foreach (var build in building)
                if (build.Work.Chunk.Equals(chunk)) build.Dropped = true;
        }

        bool IsBuildingNear(ChunkCoordinate chunk)
        {
            foreach (var build in building)
                if (!build.Dropped && !build.DistantOnly && !build.LightingOnly && Within(build.Work.Chunk, chunk, 1)) return true;
            return false;
        }

        bool IsBuildingInitial()
        {
            foreach (var build in building)
                if (build.Initial) return true;
            return false;
        }

        // The workers and their copies belong to one world.
        void DropAllBuilds()
        {
            RetirePreparation(wait: true);
            while (building.Count > 0)
            {
                var build = building.Dequeue();
                Finish(build);
                build.Work.Release();
            }
            idleBuilds.Clear();
        }
    }
}
