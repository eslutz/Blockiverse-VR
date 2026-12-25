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
        static readonly ProfilerMarker VisibilityMarker = new("Blockiverse.VoxelWorldRenderer.Visibility");

        readonly Dictionary<ChunkCoordinate, VoxelChunkTarget> chunkTargets = new();
        ChunkSightlines sightlines;
        // Something opened, so a hidden chunk may be in view now. The next frame has to know.
        bool opened;
        // Something closed. Drawing too much is harmless, so this can wait and be batched.
        bool closed;
        bool walked;
        float nextSettle;
        Vector3Int eyeLow, eyeHigh;

        /// <summary>Whether a chunk's surface is left out of the picture at the moment.</summary>
        public bool IsHidden(ChunkCoordinate chunk) => chunkTargets.TryGetValue(chunk, out var target) && target.SurfaceHidden;

        void OnEnable() => Application.onBeforeRender += UpdateVisibility;
        void OnDisable() => Application.onBeforeRender -= UpdateVisibility;

        void ResetVisibility()
        {
            // Without a local viewer there is nobody to hide anything from.
            sightlines = viewer != null && world.ChunkSize == 16
                ? new ChunkSightlines(world.Bounds.Height, world.ChunkSize)
                : null;
            opened = closed = walked = false;
        }

        void RecordOpenings(ChunkCoordinate chunk)
        {
            if (sightlines == null) return;
            if (sightlines.Set(chunk, sightlines.Openings(world, registry, chunk))) opened = true;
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
            bool hidden = !sightlines.Reached(chunk);
            // Plants lean up to an eighth of a block into the next cell, so a tip can show in a
            // neighbour while its own chunk stays out of sight.
            bool plantsHidden = hidden &&
                !sightlines.Reached(new ChunkCoordinate(chunk.X + 1, chunk.Y, chunk.Z)) &&
                !sightlines.Reached(new ChunkCoordinate(chunk.X - 1, chunk.Y, chunk.Z)) &&
                !sightlines.Reached(new ChunkCoordinate(chunk.X, chunk.Y, chunk.Z + 1)) &&
                !sightlines.Reached(new ChunkCoordinate(chunk.X, chunk.Y, chunk.Z - 1));
            if (force || hidden != target.SurfaceHidden)
            {
                target.SurfaceHidden = hidden;
                if (target.SurfaceRenderer != null)
                    target.SurfaceRenderer.shadowCastingMode = hidden ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                if (target.FluidRenderer != null) target.FluidRenderer.forceRenderingOff = hidden;
            }
            if (force || plantsHidden != target.FoliageHidden)
            {
                target.FoliageHidden = plantsHidden;
                if (target.FoliageRenderer != null) target.FoliageRenderer.forceRenderingOff = plantsHidden;
            }
        }
    }
}
