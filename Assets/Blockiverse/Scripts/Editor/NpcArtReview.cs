using System;
using System.IO;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Blockiverse.Editor
{
    // Reproducible review of runtime geometry and field materials. Runs locally without
    // changing Boot, assets, import settings or a player's saved worlds.
    public static class NpcArtReview
    {
        public static void RenderAll()
        {
            Capture();
            CaptureHair();
            ExportGuideArt();
        }

        public static void Capture() => Render(false);

        // Export with the game's shader and rig, without adding scene cameras.
        // Review the PNGs in TestResults before copying them into UI/Resources.
        public static void ExportGuideArt() => Render(true);

        public static void CaptureHair() => Render(false, true);

        static void Render(bool guide, bool hair = false)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Use a graphics-capable Unity editor for this review.");
            string folder = Path.GetFullPath(guide ? "TestResults/Unity/Bestiary" : "TestResults/Unity/Population");
            if (hair) folder = Path.Combine(folder, "Hairstyles");
            Directory.CreateDirectory(folder);
            var scene = EditorSceneManager.NewPreviewScene();
            var original = RenderTexture.active;
            int width = guide ? 512 : 600, height = guide ? 512 : 800;
            if (hair) width = height = 320;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var output = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var posed = new Mesh();
            var properties = new MaterialPropertyBlock();
            var sheet = guide ? null : new Texture2D(width * (hair ? 4 : 3), height, TextureFormat.RGB24, false);
            try
            {
                var group = new GameObject("Preview");
                SceneManager.MoveGameObjectToScene(group, scene);
                var camera = group.AddComponent<Camera>();
                camera.scene = scene;
                camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = guide ? Color.clear : new Color(.16f, .25f, .29f);
                camera.orthographic = true;
                camera.nearClipPlane = .02f;
                camera.farClipPlane = 30;
                var sun = new GameObject("Sun").AddComponent<Light>();
                SceneManager.MoveGameObjectToScene(sun.gameObject, scene);
                sun.type = LightType.Directional;
                sun.intensity = 1.0f;
                sun.transform.rotation = Quaternion.Euler(35, 205, 0);
                for (int i = 0; i < NpcCatalog.SpeciesCount; i++)
                {
                    if (guide && ((NpcKind)i).Named()) continue;
                    if (hair && !((NpcKind)i).ChangesHair()) continue;
                    var rig = new NpcRig(null);
                    SceneManager.MoveGameObjectToScene(rig.Root.gameObject, scene);
                    rig.SetLight(1);
                    // Swap hairstyles without waiting for another player frame.
                    // A skinned renderer can otherwise retain the old vertex buffer.
                    rig.Skin.enabled = false;
                    var preview = new GameObject("Sample");
                    SceneManager.MoveGameObjectToScene(preview, scene);
                    preview.transform.SetParent(rig.Root, false);
                    var surface = preview.AddComponent<MeshRenderer>();
                    preview.AddComponent<MeshFilter>().sharedMesh = posed;
                    var kind = (NpcKind)i;
                    var spec = NpcCatalog.Get(kind);
                    var model = new NpcRigArt(kind, kind.Worker() ? i % kind.AppearanceCount() : 0, 0);
                    try
                    {
                        var shader = model.Surface.shader;
                        if (!shader.isSupported || ShaderUtil.ShaderHasError(shader))
                            throw new InvalidOperationException($"Could not render {kind} with {shader.name}.");
                        rig.SetModel(model);
                        for (int j = guide ? 2 : 0; j < (hair ? kind.AppearanceCount() : 3); j++)
                        {
                            if (hair && j > 0)
                            {
                                model = new NpcRigArt(kind, j, 0);
                                rig.SetModel(model);
                            }
                            bool portrait = hair || j == 2 && kind.Named();
                            float h = spec.Height;
                            float y = h * (portrait ? .78f : .5f);
                            camera.orthographicSize = h * (portrait ? .26f : kind.Named() || kind.Worker() ? .56f : j == 1 ? 1.27f : .92f);
                            if (guide) camera.orthographicSize = h * (kind.Worker() ? .56f : .73f);
                            Vector3 center = Vector3.up * y;
                            camera.transform.position = center + new Vector3(j == 0 ? 0 : j == 1 ? 2.7f : -1.1f, .28f, 4f);
                            camera.transform.LookAt(center);
                            rig.Root.rotation = Quaternion.Euler(0, guide ? 16 : j == 1 ? -56 : 0, 0);
                            if (hair)
                            {
                                center = Vector3.up * (h * .85f);
                                camera.orthographicSize = h * .18f;
                                camera.transform.position = center + new Vector3(-2.5f, .3f, 4);
                                camera.transform.LookAt(center);
                                rig.Root.rotation = Quaternion.identity;
                            }
                            rig.Pose(kind, j == 2 && kind.Hostile() && !(guide && kind == NpcKind.Saltclaw)
                                ? NpcAction.Telegraph : NpcAction.Idle, 2.4f, .4f, false);
                            rig.Skin.BakeMesh(posed);
                            posed.RecalculateBounds();
                            if (!kind.Named() && !kind.Worker())
                            {
                                var bounds = posed.bounds;
                                var size = bounds.size;
                                float span = Mathf.Max(size.x, size.y, size.z);
                                Vector3 targetPoint = rig.Root.TransformPoint(bounds.center);
                                bool overhead = kind is NpcKind.KelpbackRay or NpcKind.Saltclaw or NpcKind.SaltfanShrimp
                                    or NpcKind.QuartzwingMoth or NpcKind.RiftSkimmer or NpcKind.Snowkite;
                                Vector3 angle = guide ? new Vector3(kind == NpcKind.Saltclaw ? -.9f : -2.7f,
                                    overhead ? 3.56f : 1.16f, 4) : camera.transform.position - center;
                                camera.transform.position = targetPoint + angle;
                                camera.transform.LookAt(targetPoint);
                                camera.orthographicSize = span * (guide ? .58f : .78f);
                            }
                            surface.sharedMaterial = rig.Skin.sharedMaterial;
                            rig.Skin.GetPropertyBlock(properties);
                            surface.SetPropertyBlock(properties);
                            camera.Render();
                            RenderTexture.active = target;
                            output.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                            var pixels = output.GetPixels();
                            int coverage = 0;
                            for (int k = 0; k < pixels.Length; k += 53)
                                if (pixels[k] != pixels[0]) coverage++;
                            if (coverage < 100) throw new InvalidOperationException("Empty render for " + spec.Id);
                            if (guide)
                            {
                                // Some URP backends resolve camera alpha as opaque.
                                // The isolated preview has a uniform clear colour.
                                Color background = pixels[0];
                                for (int k = 0; k < pixels.Length; k++)
                                    if (pixels[k] == background) pixels[k] = Color.clear;
                                output.SetPixels(pixels);
                            }
                            else sheet.SetPixels(j * width, 0, width, height, pixels);
                        }
                        var result = guide ? output : sheet;
                        result.Apply(false);
                        File.WriteAllBytes(Path.Combine(folder, spec.Id + ".png"), result.EncodeToPNG());
                        Debug.Log("Population " + spec.Id + " triangles " + model.Mesh.triangles.Length / 3);
                    }
                    finally
                    {
                        Object.DestroyImmediate(rig.Root.gameObject);
                    }
                }
            }
            finally
            {
                RenderTexture.active = original;
                EditorSceneManager.ClosePreviewScene(scene);
                target.Release();
                Object.DestroyImmediate(output);
                Object.DestroyImmediate(posed);
                if (sheet != null) Object.DestroyImmediate(sheet);
                Object.DestroyImmediate(target);
            }
        }
    }
}
