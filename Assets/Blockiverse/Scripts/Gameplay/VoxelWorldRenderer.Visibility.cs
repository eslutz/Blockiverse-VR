using System.Collections.Generic;
using Blockiverse.Voxel;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Gameplay
{
    // Leaves out of the picture the chunks that no sight line from the head can reach. Only the
    // renderers change: collision, targeting and teleporting work the same in a hidden chunk, and
    // it still casts its shadow.
    public sealed partial class VoxelWorldRenderer
    {
        const float SettleSeconds = .5f;
        // A column this far from the eye's column starts about 96 blocks away. The gap between the two
        // keeps someone walking along a chunk border from flipping it back and forth.
        const int DistantChunks = 7, NearAgainChunks = 6;
        const int SkipDistantChunks = 3;
        // From about 32 blocks a plant's fine parts are a pixel or two wide and are left out.
        const int SparePlantChunks = 3, FullPlantChunks = 2;
        // From about 288 blocks a block is some three pixels wide, so two are drawn as one, without
        // plants. Only the start area is ever that far away: streamed columns stay within view range.
        public const int DefaultCoarseChunks = 18;
        int coarseChunks = DefaultCoarseChunks;

        /// <summary>From how many chunks away two blocks are drawn as one.</summary>
        public int CoarseChunks
        {
            get => coarseChunks;
            set
            {
                coarseChunks = value;
                foreach (var pair in chunkTargets)
                {
                    if (pair.Value != null) pair.Value.Coarse = false;
                    ShowOrHide(pair.Key, pair.Value, force: true);
                }
            }
        }
        static readonly ProfilerMarker VisibilityMarker = new("Blockiverse.VoxelWorldRenderer.Visibility");
        static readonly ProfilerMarker DistantUploadMarker = new("Blockiverse.VoxelWorldRenderer.DistantUpload");
        static readonly ProfilerMarker PendingDistantMarker = new("Blockiverse.VoxelWorldRenderer.PendingDistant");

        readonly Dictionary<ChunkCoordinate, VoxelChunkTarget> chunkTargets = new();
        readonly ChunkWorkQueue pendingDistant = new();
        ChunkSightlines sightlines;
        // Something opened, so a hidden chunk may be in view now. The next frame has to know.
        bool opened;
        // Something closed. Drawing too much is harmless, so this can wait and be batched.
        bool closed;
        bool walked;
        float nextSettle;
        Vector3Int eyeLow, eyeHigh;

        static readonly int HorizonId = Shader.PropertyToID("_TerrainHorizon");
        int horizonRadiusSquared;

        // Streaming retains the whole starting area and a margin behind each player. Retention
        // must not determine how far a given player sees, especially when looking back at camp.
        void ConfigureHorizon(int viewChunks)
        {
            horizonRadiusSquared = 0;
            if (viewer == null || viewChunks <= 2 || world.ChunkSize != 16) return;
            horizonRadiusSquared = viewChunks * viewChunks;
            // Demand is a disc of chunk indices. Two points within the respective columns
            // can be one chunk diagonal closer than their centres. Finish fading before
            // that nearest possible edge, with extra room for both eyes and plant tips.
            float end = (viewChunks - Mathf.Sqrt(2f)) * world.ChunkSize - .5f;
            float start = Mathf.Max(0f, end - 2.5f * world.ChunkSize);
            var fade = new Vector4(start * start, 1f / (end * end - start * start), 0, 0);
            chunkMaterial.SetVector(HorizonId, fade);
            fluidMaterial.SetVector(HorizonId, fade);
            cutoutMaterial.SetVector(HorizonId, fade);
            plantMaterial.SetVector(HorizonId, fade);
            glassMaterial.SetVector(HorizonId, fade);
        }

        bool BeyondHorizon(ChunkCoordinate chunk)
        {
            if (horizonRadiusSquared == 0) return false;
            // At a chunk boundary keep the union of both eyes' ranges, including corners.
            int dx = chunk.X - Mathf.Clamp(chunk.X, eyeLow.x, eyeHigh.x);
            int dz = chunk.Z - Mathf.Clamp(chunk.Z, eyeLow.z, eyeHigh.z);
            return dx * dx + dz * dz > horizonRadiusSquared;
        }

        /// <summary>Whether a chunk is drawn with its cheaper far picture.</summary>
        public bool IsDistant(ChunkCoordinate chunk) => chunkTargets.TryGetValue(chunk, out var target) && target.Distant;
        /// <summary>Whether a chunk is drawn with blocks two wide.</summary>
        public bool IsCoarse(ChunkCoordinate chunk) => chunkTargets.TryGetValue(chunk, out var target) && target.Coarse;
        /// <summary>Whether a chunk's surface is left out of the picture at the moment.</summary>
        public bool IsHidden(ChunkCoordinate chunk) => chunkTargets.TryGetValue(chunk, out var target) && target.SurfaceHidden;

        // Only the idle pump can start a distant-only job. It owns the front of
        // the queue until publication and leaves a worker free for new terrain.
        bool MakingDistant => building.Count != 0 && building.Peek().DistantOnly;

        /// <summary>Chunks awaiting a distant picture, including work on a background thread.</summary>
        public int PendingDistantCount => pendingDistant.Count + (MakingDistant ? 1 : 0);

        void ResetVisibility()
        {
            // Without a local viewer there is nobody to hide anything from.
            sightlines = viewer != null && world.ChunkSize == 16
                ? new ChunkSightlines(world.Bounds.Height, world.ChunkSize)
                : null;
            opened = closed = walked = false;
            pendingDistant.Clear();
        }

        void RecordOpenings(ChunkCoordinate chunk, ulong openings)
        {
            if (sightlines == null) return;
            if (sightlines.Set(chunk, openings)) opened = true;
            else closed = true;
        }

        void ForgetOpenings(int chunkX, int chunkZ)
        {
            sightlines?.ForgetColumn(chunkX, chunkZ);
            opened = true;
        }

        /// <summary>
        /// Brings the hidden chunks up to date with the viewer. Runs just before rendering, after
        /// teleports and tracking have moved the head.
        /// </summary>
        public void UpdateVisibility()
        {
            if (sightlines == null || viewer == null) return;
            Vector3 eye = viewer.position;
            sightlines.EyeChunks(eye, out var low, out var high);
            bool settle = closed && Time.unscaledTime >= nextSettle;
            if (walked && !opened && !settle && low == eyeLow && high == eyeHigh) return;

            using var scope = VisibilityMarker.Auto();
            sightlines.Walk(eye);
            eyeLow = low;
            eyeHigh = high;
            walked = true;
            opened = closed = false;
            nextSettle = Time.unscaledTime + SettleSeconds;
            foreach (var pair in chunkTargets) ShowOrHide(pair.Key, pair.Value, force: false);
        }

        // Force writes the state to renderers that were added since it was last applied.
        void ShowOrHide(ChunkCoordinate chunk, VoxelChunkTarget target, bool force)
        {
            if (!walked || target == null) return;
            bool outside = BeyondHorizon(chunk);
            bool hidden = outside || !sightlines.Reached(chunk);
            // Plants lean up to an eighth of a block into the next cell, so a tip can show in a
            // neighbour while its own chunk stays out of sight.
            bool plantsHidden = outside || hidden &&
                !sightlines.Reached(new ChunkCoordinate(chunk.X + 1, chunk.Y, chunk.Z)) &&
                !sightlines.Reached(new ChunkCoordinate(chunk.X - 1, chunk.Y, chunk.Z)) &&
                !sightlines.Reached(new ChunkCoordinate(chunk.X, chunk.Y, chunk.Z + 1)) &&
                !sightlines.Reached(new ChunkCoordinate(chunk.X, chunk.Y, chunk.Z - 1));
            int limit = target.Distant ? NearAgainChunks : DistantChunks;
            int distance = ChunksAway(chunk, eyeLow);
            bool distant = distance >= limit * limit;
            if (distant && target.DistantStale && !hidden &&
                (!MakingDistant || !building.Peek().Work.Chunk.Equals(chunk))) pendingDistant.Enqueue(chunk);
            distant &= target.DistantReady;
            int coarseLimit = target.Coarse ? coarseChunks - 1 : coarseChunks;
            bool coarse = distant && target.HasCoarse && distance >= coarseLimit * coarseLimit;
            plantsHidden |= coarse;
            // Only Grove models have two levels. Return to the full mesh within
            // two chunks, leaving a small buffer before shedding detail again.
            bool reducedPlants = target.HasFoliageLod && (target.ReducedPlants
                ? distance > FullPlantChunks * FullPlantChunks
                : distance >= SparePlantChunks * SparePlantChunks);
            if ((force || reducedPlants != target.ReducedPlants) && target.FoliageRenderer != null)
                target.FoliageRenderer.forceMeshLod = (short)(reducedPlants ? SparePlants : FullPlants);
            target.ReducedPlants = reducedPlants;
            if ((force || coarse != target.Coarse) && target.DistantRenderer != null)
                target.DistantRenderer.forceMeshLod = (short)(coarse ? DistantChunkMesh.Coarse : DistantChunkMesh.Fine);
            target.Coarse = coarse;
            if (force || hidden != target.SurfaceHidden || distant != target.Distant)
            {
                target.SurfaceHidden = hidden;
                target.Distant = distant;
                bool full = !hidden && !distant;
                if (target.SurfaceRenderer != null)
                    target.SurfaceRenderer.shadowCastingMode = full ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
                if (target.FluidRenderer != null) target.FluidRenderer.forceRenderingOff = !full;
                if (target.DistantRenderer != null) target.DistantRenderer.forceRenderingOff = hidden || !distant;
            }
            if (force || plantsHidden != target.FoliageHidden)
            {
                target.FoliageHidden = plantsHidden;
                if (target.FoliageRenderer != null) target.FoliageRenderer.forceRenderingOff = plantsHidden;
            }
        }

        // Whole columns switch together, so there is no seam between a lake and its bed.
        static int ChunksAway(ChunkCoordinate chunk, Vector3Int eye) =>
            (chunk.X - eye.x) * (chunk.X - eye.x) + (chunk.Z - eye.z) * (chunk.Z - eye.z);

        DistantChunkMesh immediateDistant;

        bool InStartArea(ChunkCoordinate chunk) =>
            (uint)chunk.X < (uint)ChunkCount(world.Bounds.Width) && (uint)chunk.Z < (uint)ChunkCount(world.Bounds.Depth);

        bool NeedsDistantMesh(ChunkCoordinate chunk)
        {
            if (sightlines == null || viewer == null) return false;
            sightlines.EyeChunks(viewer.position, out var eye, out _);
            return ChunksAway(chunk, eye) >= SkipDistantChunks * SkipDistantChunks;
        }

        void UpdateDistantMesh(ChunkCoordinate chunk, VoxelChunkTarget target, VoxelWorld source,
            ChunkMeshData terrain, ChunkMeshData fluid, ChunkMeshWork prepared = null)
        {
            ReleaseDistantMesh(target);
            target.DistantStale = false;
            if (sightlines == null) return;
            // Recheck distance at publication. If the viewer walked away during a near build,
            // ShowOrHide queues the new far view without blocking the current upload.
            if (!NeedsDistantMesh(chunk) || prepared != null && !prepared.PreparedDistant)
            {
                target.DistantStale = true;
                return;
            }
            var distant = prepared?.Distant ?? (immediateDistant ??= new DistantChunkMesh());
            bool ready = prepared != null ? prepared.DistantReady :
                distant.Build(source, registry, chunk, terrain, fluid, InStartArea(chunk));
            if (!ready || distant.Vertices.Count == 0) return;
            using var upload = DistantUploadMarker.Auto();
            var renderer = target.DistantRenderer;
            if (renderer == null)
            {
                var child = new GameObject("Distant");
                child.transform.SetParent(target.transform, false);
                child.AddComponent<MeshFilter>();
                target.DistantRenderer = renderer = child.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.forceRenderingOff = true;
                // Never left to Unity, which would choose by size on the screen.
                renderer.forceMeshLod = DistantChunkMesh.Fine;
            }
            renderer.GetComponent<MeshFilter>().sharedMesh = distant.Upload($"Chunk {chunk} Distant");
            wantedMaterialScratch.Clear();
            if (distant.HasGround) wantedMaterialScratch.Add(distantMaterial);
            if (distant.HasWater) wantedMaterialScratch.Add(distantFluidMaterial);
            renderer.SetSharedMaterials(wantedMaterialScratch);
            target.HasCoarse = distant.HasCoarse;
            target.DistantReady = true;
        }

        // Makes far pictures for columns the viewer has walked away from. Everything else about such a
        // chunk is current, so it needs no new surface and no new collision.
        public void ProcessPendingDistant(int budget)
        {
            if (building.Count > 0 || rebuildQueue?.Count > 0) return;
            using var scope = PendingDistantMarker.Auto();
            BeginFrame();
            for (int i = 0; i < budget && pendingDistant.Count > 0; i++)
            {
                TerrainWorkBudget.Charge charge = default;
                if (TerrainBudget != null && !TerrainBudget.TryBegin(TerrainWorkBudget.Work.Mesh, out charge)) return;
                using var sample = charge;
                var chunk = pendingDistant.Dequeue(null);
                ++meshesUsed;
                // A chunk that was rebuilt or released meanwhile no longer needs this.
                if (!chunkTargets.TryGetValue(chunk, out var target) || !target.DistantStale) continue;
                if (Application.isPlaying)
                {
                    StartBuild(chunk, initial: false, distantOnly: true);
                    return;
                }
                BuildDistantNow(chunk, target);
            }
        }

        void BuildDistantNow(ChunkCoordinate chunk, VoxelChunkTarget target)
        {
            var terrain = ChunkMeshBuilder.Build(world, registry, chunk, out var fluid, out _, skyLight, emitterIndex,
                grovePlants: grovePlants);
            UpdateDistantMesh(chunk, target, world, terrain, fluid);
            ShowOrHide(chunk, target, force: true);
        }

        static void ReleaseDistantMesh(VoxelChunkTarget target)
        {
            if (target == null || !target.DistantReady) return;
            target.DistantReady = false;
            var filter = target.DistantRenderer.GetComponent<MeshFilter>();
            DestroyGeneratedObject(filter.sharedMesh);
            filter.sharedMesh = null;
        }
    }
}
