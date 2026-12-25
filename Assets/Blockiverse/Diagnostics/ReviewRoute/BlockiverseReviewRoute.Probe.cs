#if UNITY_EDITOR || (UNITY_ANDROID && DEBUG && BLOCKIVERSE_REVIEW_ROUTE)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Blockiverse.UI
{
    // Frame cost probe. Holds a fixed view and removes one part of the picture at a time, so the
    // headset runtime's GPU time shows what each part costs. Some looks are deliberately wrong
    // pictures. See scripts/diagnostics/README.md.
    public sealed partial class BlockiverseReviewRoute
    {
        const int LookSeconds = 9;
        const float SmallScale = .6f;
        static readonly string[] Looks =
        {
            "shipped",              // as built
            "small",                // 36 percent of the pixels: a pixel-bound view gets much cheaper
            "small-view",           // the same through the viewport, if the runtime ignores the size request
            "reached",              // without chunks no sight line can reach
            "far-none",             // without any terrain past 96 blocks
            "far-no-leaves",        // without far leaves and plants
            "far-no-water",         // without far water surfaces
            "far-no-wet",           // without far faces under water
            "reached-far-dry",      // reached, and only dry solid faces past 96 blocks
            "shipped-again",
        };
        static readonly string[] Passes = { "UniversalForward", "SRPDefaultUnlit", "ShadowCaster", "DepthOnly" };

        readonly List<Action> undo = new();
        ChunkSightlines sight;
        Material blank;
        // Shorter only in the desktop test, whose world is small.
        float farBlocks = 96;

        IEnumerator Probe((string name, Vector2 from, Vector2 to, int warm)[] views)
        {
            foreach (var view in views)
            {
                var warm = Measure(view.name + "-warm", view.from, view.to, view.warm);
                while (warm.MoveNext()) yield return null;
                var link = Link(view.name, view.from);
                while (link.MoveNext()) yield return null;
                foreach (string look in Looks)
                {
                    Look(look);
                    var part = Measure(view.name + "/" + look, view.from, view.to, LookSeconds);
                    int frame = 0;
                    try
                    {
                        while (part.MoveNext())
                        {
                            // The eye size can change a frame or two after it was requested.
                            if (++frame == 30) Census(view.name + "/" + look);
                            yield return null;
                        }
                    }
                    finally { Restore(); }
                }
            }
        }

        // Spread over frames, so the runtime does not see the app hang.
        IEnumerator Link(string view, Vector2 at)
        {
            var chunks = new List<ChunkCoordinate>();
            foreach (var target in FindObjectsByType<VoxelChunkTarget>(FindObjectsInactive.Exclude))
                if (TryChunk(target, out var chunk)) chunks.Add(chunk);
            sight = new ChunkSightlines(world.World.Bounds.Height, world.World.ChunkSize);
            var watch = new Stopwatch();
            var columns = new HashSet<(int, int)>();
            foreach (var chunk in chunks) columns.Add((chunk.X, chunk.Z));
            int count = 0;
            foreach (var (x, z) in columns)
                for (int y = 0; y < world.World.Bounds.Height / world.World.ChunkSize; y++)
                {
                    var chunk = new ChunkCoordinate(x, y, z);
                    watch.Start();
                    sight.Set(chunk, sight.Openings(world.World, BlockRegistry.Default, chunk));
                    watch.Stop();
                    if (++count % 24 != 0) continue;
                    if (Blocked() is { } reason) throw new InvalidOperationException("Probe interrupted: " + reason);
                    Position(at);
                    yield return null;
                }
            double openings = watch.Elapsed.TotalMilliseconds;
            for (int i = 0; i < 5; i++)
            {
                watch.Restart();
                sight.Walk(origin.Camera.transform.position);
                Debug.Log($"[ReviewRoute] map {view} openings {count} chunks {openings:F0} ms, walk {watch.Elapsed.TotalMilliseconds:F2} ms");
                yield return null;
            }
        }

        static bool TryChunk(VoxelChunkTarget target, out ChunkCoordinate chunk)
        {
            chunk = default;
            string text = target.name;
            var parts = text.StartsWith("Chunk ") ? text.Substring(6).Split(',') : Array.Empty<string>();
            if (parts.Length != 3 || !int.TryParse(parts[0], out int x) || !int.TryParse(parts[1], out int y) ||
                !int.TryParse(parts[2], out int z)) return false;
            chunk = new ChunkCoordinate(x, y, z);
            return true;
        }

        void Restore()
        {
            for (int i = undo.Count - 1; i >= 0; i--) undo[i]();
            undo.Clear();
        }

        void Look(string look)
        {
            Restore();
            if (look == "small-view" && display != null)
            {
                float before = display.scaleOfAllViewports;
                display.scaleOfAllViewports = SmallScale;
                undo.Add(() => display.scaleOfAllViewports = before);
            }
            if (look == "small" && display != null)
            {
                float before = display.scaleOfAllRenderTargets;
                display.scaleOfAllRenderTargets = SmallScale;
                undo.Add(() => display.scaleOfAllRenderTargets = before);
            }
            bool reached = look.StartsWith("reached");
            string far = look.StartsWith("far-") ? look.Substring(4) : look == "reached-far-dry" ? "dry" : null;
            if (!reached && far == null) return;
            var eye = origin.Camera.transform.position;
            sight.Walk(eye);
            foreach (var target in FindObjectsByType<VoxelChunkTarget>(FindObjectsInactive.Exclude))
            {
                if (!TryChunk(target, out var chunk)) continue;
                var box = new Bounds(new Vector3(chunk.X * 16 + 8, chunk.Y * 16 + 8, chunk.Z * 16 + 8), Vector3.one * 16);
                float distance = Mathf.Sqrt(box.SqrDistance(eye));
                foreach (var item in target.GetComponentsInChildren<MeshRenderer>())
                {
                    // Chunks inside shadow range stay, because a hidden one can still cast into view.
                    if (reached && distance > 48 && !sight.Reached(chunk) || far == "none" && distance > farBlocks)
                    {
                        if (item.forceRenderingOff) continue;
                        var hidden = item;
                        item.forceRenderingOff = true;
                        undo.Add(() => { if (hidden != null) hidden.forceRenderingOff = false; });
                        continue;
                    }
                    if (far == null || distance <= farBlocks) continue;
                    var before = item.sharedMaterials;
                    var after = (Material[])before.Clone();
                    bool changed = false;
                    for (int i = 0; i < after.Length; i++)
                    {
                        if (after[i] == null || !Hidden(after[i], far)) continue;
                        after[i] = Blank(after[i]);
                        changed = true;
                    }
                    if (!changed) continue;
                    var swapped = item;
                    item.sharedMaterials = after;
                    undo.Add(() => { if (swapped != null) swapped.sharedMaterials = before; });
                }
            }
        }

        static bool Hidden(Material material, string far)
        {
            bool leaves = material.IsKeywordEnabled("_BLOCKIVERSE_CUTOUT");
            bool water = material.IsKeywordEnabled("_BLOCKIVERSE_WATER");
            bool wet = material.IsKeywordEnabled("_BLOCKIVERSE_SUBMERGED");
            return far switch
            {
                "no-leaves" => leaves,
                "no-water" => water,
                "no-wet" => wet,
                "dry" => leaves || water || wet,
                _ => false
            };
        }

        // Every pass off, so the slot stays in place and draws nothing.
        Material Blank(Material source)
        {
            if (blank != null) return blank;
            blank = new Material(source) { name = "Probe blank" };
            foreach (string pass in Passes) blank.SetShaderPassEnabled(pass, false);
            return blank;
        }

        // What the camera submits, read back from the renderers, so a look that did nothing shows.
        void Census(string view)
        {
            var eye = origin.Camera;
            var planes = GeometryUtility.CalculateFrustumPlanes(eye);
            long triangles = 0, bytes = 0;
            int draws = 0, chunks = 0;
            foreach (var item in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!item.enabled || item.forceRenderingOff || !GeometryUtility.TestPlanesAABB(planes, item.bounds)) continue;
                var mesh = item.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || item.GetComponentInParent<VoxelChunkTarget>() == null) continue;
                var materials = item.sharedMaterials;
                chunks++;
                bytes += (long)mesh.vertexCount * mesh.GetVertexBufferStride(0);
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || materials[i] == blank) continue;
                    triangles += mesh.GetIndexCount(Mathf.Min(i, mesh.subMeshCount - 1)) / 3;
                    draws++;
                }
            }
            string target = "none";
            if (display != null && display.GetRenderPassCount() > 0)
            {
                display.GetRenderPass(0, out var pass);
                target = $"{pass.renderTargetDesc.width}x{pass.renderTargetDesc.height} viewport {display.appliedViewportScale:F2}";
            }
            Debug.Log($"[ReviewRoute] map {view} terrain renderers {chunks} draws {draws} triangles {triangles} " +
                $"vertex MB {bytes / 1048576f:F1} eye target {target}");
        }
    }
}
#endif
