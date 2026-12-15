// Opt-in EditMode fixture. Install in an isolated Tests/EditMode copy only.
// Capture the imported tools and the held fixtures with their real materials.
using System.IO;
using System.Linq;
using Blockiverse.Editor;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseFacetReview
    {
        const int Size = 480;
        const string Rig = "Assets/Blockiverse/Prefabs/BlockiverseXRRig.prefab";

        [Test]
        public void ImportedFaces()
        {
            string folder = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_FACE_REVIEW");
            if (string.IsNullOrEmpty(folder)) Assert.Ignore("Supply a review folder.");
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null));
            Directory.CreateDirectory(folder);
            bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
            var preview = new PreviewRenderUtility();
            var png = new Texture2D(Size, Size, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                var root = new GameObject("Bench");
                preview.AddSingleGO(root);
                var library = root.AddComponent<BlockiverseItemIconLibrary>();
                EditorUtility.CopySerialized(AssetDatabase.LoadAssetAtPath<GameObject>(Rig)
                    .GetComponent<BlockiverseItemIconLibrary>(), library);
                var ids = ItemRegistry.Default.All.Select(i => i.CanonicalId)
                    .Where(id => !string.IsNullOrEmpty(id) && BlockiverseItemIconLibrary.IsTool(id)).ToArray();
                Assert.That(ids.Length, Is.EqualTo(49));
                var cam = preview.camera;
                cam.orthographic = true;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(.22f, .29f, .36f);
                cam.nearClipPlane = .01f;
                cam.farClipPlane = 5f;
                preview.ambientColor = Color.gray;
                preview.lights[0].intensity = 1.0f;
                preview.lights[1].intensity = .44f;
                foreach (var id in ids.Concat(new[] { "glowwick", "lumen_lamp", "spark_flare", "campfire", "pantry_jar", "reed_basket" }))
                {
                    GameObject item;
                    bool tool = BlockiverseItemIconLibrary.IsTool(id);
                    if (tool)
                    {
                        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(EquippedToolAssets.AssetStem(id) + ".prefab");
                        item = Object.Instantiate(prefab, root.transform);
                    }
                    else Assert.That(library.TryCreateHeldItem(id, root.transform, out item), Is.True, id);

                    var filter = item.GetComponentInChildren<MeshFilter>();
                    var points = filter.sharedMesh.vertices.Select(filter.transform.TransformPoint).ToArray();
                    var head = tool ? points.Where(p => p.y >= .256f).ToArray() :
                        id == "glowwick" ? points.Where(p => p.y >= .007f).ToArray() : points;
                    Assert.That(head.Length, Is.GreaterThan(3), id);
                    Shoot("whole", new Vector3(.38f, .28f, -1), points);
                    Shoot("crown", new Vector3(.49f, 1.0f, -.62f), head);
                    Shoot("side", new Vector3(-.18f, .19f, -1), head);
                    Shoot("end", new Vector3(-1, .27f, -.34f), head);
                    Shoot("back", new Vector3(1, -.42f, .39f), head);
                    Shoot("grip", new Vector3(-.52f, -.95f, 1), tool ? points.Where(p => p.y < .09f).ToArray() : points);
                    Object.DestroyImmediate(item);

                    void Shoot(string angle, Vector3 eye, Vector3[] sample)
                    {
                        var rotation = Quaternion.LookRotation(-eye, Vector3.up);
                        var view = Quaternion.Inverse(rotation);
                        var box = new Bounds(view * sample[0], Vector3.zero);
                        foreach (var point in sample) box.Encapsulate(view * point);
                        cam.transform.SetPositionAndRotation(rotation * (box.center - Vector3.forward * 2), rotation);
                        cam.orthographicSize = .59f * Mathf.Max(box.size.x, box.size.y);
                        preview.lights[0].transform.rotation = rotation * Quaternion.Euler(36, -28, 0);
                        preview.lights[1].transform.rotation = rotation * Quaternion.Euler(-18, 125, 0);
                        preview.BeginPreview(new Rect(0, 0, Size, Size), GUIStyle.none);
                        preview.Render(allowScriptableRenderPipeline: true);
                        var target = (RenderTexture)preview.EndPreview();
                        Assert.That(target.width, Is.EqualTo(Size));
                        RenderTexture.active = target;
                        png.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                        if (!target.sRGB && QualitySettings.activeColorSpace == ColorSpace.Linear)
                            png.SetPixels(png.GetPixels().Select(pixel => pixel.gamma).ToArray());
                        png.Apply();
                        RenderTexture.active = previous;
                        File.WriteAllBytes(Path.Combine(folder, id + "-" + angle + ".png"), png.EncodeToPNG());
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                ShaderUtil.allowAsyncCompilation = asyncCompilation;
                Object.DestroyImmediate(png);
                preview.Cleanup();
            }
        }
    }
}
