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
            public bool Initial, Dropped;
            public Task Task;

            public ChunkBuild(ChunkMeshWork work)
            {
                Work = work;
                Run = work.Run;
            }
        }

        readonly Queue<ChunkBuild> building = new(MaxBuilds);
        readonly Stack<ChunkBuild> idleBuilds = new(MaxBuilds);

        /// <summary>Chunks whose surface is being worked out on worker threads right now.</summary>
        public int BuildingChunkCount => building.Count;

        // Without a head there is no telling what is near.
        bool BuildsInBackground(ChunkCoordinate chunk, ChunkCoordinate? eye) =>
            Application.isPlaying && sightlines != null && eye is ChunkCoordinate near &&
            (!Within(chunk, near, DirectChunks) || rebuildQueue.IsUnhurried(chunk)) && !world.IsChunkEmpty(chunk);

        /// <summary>
        /// Brackets a tick of the world. What it changes is drawn over the next frames, near the
        /// player too, while the player's own edits stay immediate.
        /// </summary>
        public void SetSimulating(bool simulating)
        {
            if (rebuildQueue != null) rebuildQueue.Simulating = simulating;
        }

        void StartBuild(ChunkCoordinate chunk, bool initial)
        {
            using var scope = CopyMarker.Auto();
            var build = idleBuilds.Count > 0 ? idleBuilds.Pop() : new ChunkBuild(new ChunkMeshWork(world, registry, skyLight, emitterIndex));
            build.Work.Take(chunk);
            build.Initial = initial;
            build.Dropped = false;
            build.Revision = rebuildQueue.NextRevision();
            build.Task = Task.Run(build.Run);
            building.Enqueue(build);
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
            if (finished && !build.Dropped)
            {
                ++RebuiltChunks;
                Publish(chunk, work.Blocks, work.Openings, work.Terrain, work.Fluid, work.Foliage, build.Revision);
            }
            work.Release();
            idleBuilds.Push(build);
            if (!finished && !build.Dropped) RebuildChunk(chunk);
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
            foreach (var build in building)
                if (build.Work.Chunk.Equals(chunk)) build.Dropped = true;
        }

        bool IsBuildingNear(ChunkCoordinate chunk)
        {
            foreach (var build in building)
                if (!build.Dropped && Within(build.Work.Chunk, chunk, 1)) return true;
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
