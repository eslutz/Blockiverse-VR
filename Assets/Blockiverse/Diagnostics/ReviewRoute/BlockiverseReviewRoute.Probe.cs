#if UNITY_EDITOR || (UNITY_ANDROID && DEBUG && BLOCKIVERSE_REVIEW_ROUTE)
using System;
using System.Collections;
using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.Rendering;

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
            "everything",           // hidden chunks drawn too, all in full detail: the cost before both savings
            "full-detail",          // far chunks drawn in full detail: the cost before the far picture
            "small-view",           // 36 percent of the pixels: a pixel-bound view gets much cheaper
            "far-none",             // without any terrain past 96 blocks: the most the far picture could save
            "far-no-plants",        // without plants past 96 blocks
            "shipped-again",
        };

        // Where the far land costs most, what each way of drawing it costs.
        static readonly string[] LandLooks =
        {
            "shipped",
            "coarse-240",           // two blocks drawn as one from 240 blocks away
            "coarse-192",           // the same from 192 blocks
            "coarse-none",          // never, so only faces turned away are skipped
            "every-face",           // neither saving
            "far-none",
            "shipped-again",
        };

        readonly List<Action> undo = new();
        // Shorter only in the desktop test, whose world is small.
        float farBlocks = 96;

        IEnumerator Probe((string name, Vector2 from, Vector2 to, int warm)[] views)
        {
            foreach (var view in views)
            {
                var warm = Measure(view.name + "-warm", view.from, view.to, view.warm);
                while (warm.MoveNext()) yield return null;
                foreach (string look in view.name is "far" or "return" ? LandLooks : Looks)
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
            if (look.StartsWith("coarse-") || look == "every-face")
            {
                var land = world.GetComponent<BlockiverseWorldPresentation>().Renderer;
                int before = land.CoarseChunks;
                undo.Add(() => land.CoarseChunks = before);
                land.CoarseChunks = look == "coarse-240" ? 15 : look == "coarse-192" ? 12 : 1000;
                if (look != "every-face") return;
                foreach (var target in FindObjectsByType<VoxelChunkTarget>(FindObjectsInactive.Exclude))
                foreach (var part in target.GetComponentsInChildren<MeshRenderer>())
                {
                    if (part.name != "Distant") continue;
                    var (item, lod) = (part, part.forceMeshLod);
                    undo.Add(() => { if (item != null) item.forceMeshLod = lod; });
                    part.forceMeshLod = DistantChunkMesh.Whole;
                }
                return;
            }
            bool everything = look == "everything", full = look == "full-detail", none = look == "far-none", plants = look == "far-no-plants";
            if (!everything && !full && !none && !plants) return;
            var eye = origin.Camera.transform.position;
            foreach (var target in FindObjectsByType<VoxelChunkTarget>(FindObjectsInactive.Exclude))
            {
                if (!TryChunk(target, out var chunk)) continue;
                var box = new Bounds(new Vector3(chunk.X * 16 + 8, chunk.Y * 16 + 8, chunk.Z * 16 + 8), Vector3.one * 16);
                bool far = Mathf.Sqrt(box.SqrDistance(eye)) > farBlocks;
                var parts = target.GetComponentsInChildren<MeshRenderer>();
                bool simple = Array.Exists(parts, part => part.name == "Distant" && !part.forceRenderingOff);
                foreach (var part in parts)
                {
                    bool? draw = null;
                    if (none || plants) draw = far && (none || part.name == "Foliage") ? false : null;
                    else if (everything || simple) draw = part.name != "Distant";
                    if (draw == null) continue;
                    var (item, mode, off) = (part, part.shadowCastingMode, part.forceRenderingOff);
                    undo.Add(() => { if (item != null) (item.shadowCastingMode, item.forceRenderingOff) = (mode, off); });
                    part.forceRenderingOff = !draw.Value;
                    if (draw.Value && mode == ShadowCastingMode.ShadowsOnly) part.shadowCastingMode = ShadowCastingMode.On;
                }
            }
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
                if (!item.enabled || item.forceRenderingOff || item.shadowCastingMode == ShadowCastingMode.ShadowsOnly || !GeometryUtility.TestPlanesAABB(planes, item.bounds)) continue;
                var mesh = item.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || item.GetComponentInParent<VoxelChunkTarget>() == null) continue;
                var materials = item.sharedMaterials;
                chunks++;
                bytes += (long)mesh.vertexCount * mesh.GetVertexBufferStride(0);
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null) continue;
                    int part = Mathf.Min(i, mesh.subMeshCount - 1);
                    uint count = item.forceMeshLod >= 0 && mesh.lodCount > 1 ? mesh.GetLod(part, item.forceMeshLod).indexCount : mesh.GetIndexCount(part);
                    if (count == 0) continue;
                    triangles += count / 3;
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
