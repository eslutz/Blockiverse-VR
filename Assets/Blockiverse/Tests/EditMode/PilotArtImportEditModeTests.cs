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
    public sealed class PilotArtImportEditModeTests
    {
        const string Art = "Assets/Blockiverse/Art/";
        const string Fern = Art + "Textures/Environment/frost_fern.png";
        const string ReferenceFern = Art + "Textures/Blocks/Source/frost_fern.png";
        const string Pickaxe = Art + "Models/Equipped/FlintPickaxe/flint_pickaxe";
        const string Rig = "Assets/Blockiverse/Prefabs/BlockiverseXRRig.prefab";

        [TestCase("flint_pickaxe", "274f19a8274f19a8274f19a8274f19a8")]
        [TestCase("raw_rosycopper", "03d1b26303d1b26303d1b26303d1b263")]
        public void InventoryUsesApprovedSpriteAtExistingGuid(string id, string guid)
        {
            var path = Art + $"Textures/Items/{id}.png";
            var expected = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            Assert.That(expected, Is.Not.Null);
            Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            Assert.That(importer.alphaIsTransparency, Is.True);
            Assert.That(importer.GetPlatformTextureSettings("Android").maxTextureSize, Is.EqualTo(64));

            var library = AssetDatabase.LoadAssetAtPath<GameObject>(Rig).GetComponent<BlockiverseItemIconLibrary>();
            Assert.That(library, Is.Not.Null);
            Assert.That(library.TryGetIcon(new ItemId(id), out Sprite sprite), Is.True);
            Assert.That(sprite, Is.SameAs(expected));
            Assert.That(ItemRegistry.Default.TryGet(new ItemId("flint_pickaxe"), out ItemDefinition pickaxe), Is.True);
            Assert.That(pickaxe.Name, Is.EqualTo("Flint Pickaxe"));
        }

        [Test]
        public void FernImportsAsAnAndroidCutoutTexture()
        {
            var fern = AssetDatabase.LoadAssetAtPath<Texture2D>(Fern);
            Assert.That(fern, Is.Not.Null);
            Assert.That((fern.width, fern.height), Is.EqualTo((128, 128)));
            var importer = (TextureImporter)AssetImporter.GetAtPath(Fern);
            Assert.That(importer.alphaIsTransparency && importer.mipmapEnabled && importer.mipMapsPreserveCoverage, Is.True);
            Assert.That(importer.GetPlatformTextureSettings("Android").maxTextureSize, Is.EqualTo(128));
        }

        [Test]
        public void PickaxeImportsAtMeterScaleWithGripAtTheModelOrigin()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Pickaxe + ".obj");
            Assert.That(model, Is.Not.Null);
            var filter = model.GetComponentInChildren<MeshFilter>();
            Assert.That(filter, Is.Not.Null);
            var mesh = filter.sharedMesh;
            Assert.That(mesh.triangles.Length / 3, Is.EqualTo(364));
            Assert.That(mesh.subMeshCount, Is.EqualTo(1));

            var grip = new GameObject("Controller grip");
            try
            {
                grip.transform.SetPositionAndRotation(new Vector3(1f, 1.2f, 0.4f), Quaternion.Euler(22f, 65f, 0f));
                var instance = Object.Instantiate(model, grip.transform, false);
                var importedFilter = instance.GetComponentInChildren<MeshFilter>();
                var inGripSpace = grip.transform.worldToLocalMatrix * importedFilter.transform.localToWorldMatrix;
                var vertices = mesh.vertices.Select(inGripSpace.MultiplyPoint3x4).ToArray();
                Assert.That(vertices.Min(v => v.y), Is.EqualTo(-0.113f).Within(0.002f));
                Assert.That(vertices.Max(v => v.y), Is.EqualTo(0.434f).Within(0.002f));
                Assert.That(vertices.Max(v => v.x) - vertices.Min(v => v.x), Is.EqualTo(0.409f).Within(0.002f));
                Assert.That(vertices.Any(v => v.y < 0f && Mathf.Abs(v.x) < 0.03f && Mathf.Abs(v.z) < 0.03f), Is.True);
                Assert.That(vertices.Any(v => v.y > 0f && v.y < 0.08f && Mathf.Abs(v.x) < 0.03f && Mathf.Abs(v.z) < 0.03f), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(grip);
            }
        }

        [Test]
        public void RenderPilotReviewWithUnityGraphics()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphics-enabled editor.");

            var preview = new PreviewRenderUtility();
            // Compare the authored albedo and alpha directly. The active scene can be
            // mid-lightning, underwater or using a different sky when the suite runs.
            var albedo = Shader.Find("Universal Render Pipeline/Unlit");
            Assert.That(albedo, Is.Not.Null);
            var toolMaterial = new Material(albedo) { mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Pickaxe + "_albedo.png") };
            var oldFern = NewCutout(albedo, ReferenceFern);
            var newFern = NewCutout(albedo, Fern);
            bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
            try
            {
                // This test reads the very first rendered frame, including on a cold shader cache.
                ShaderUtil.allowAsyncCompilation = false;
                AddFern(preview, oldFern, -1f);
                AddFern(preview, newFern, 0f);
                var tool = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Pickaxe + ".obj"));
                tool.transform.SetPositionAndRotation(new Vector3(0.95f, 0.30f, 0f), Quaternion.Euler(0f, 20f, -24f));
                tool.transform.localScale = Vector3.one * 1.55f;
                tool.GetComponentInChildren<MeshRenderer>().sharedMaterial = toolMaterial;
                preview.AddSingleGO(tool);

                preview.camera.transform.SetPositionAndRotation(new Vector3(0.0f, 0.85f, -4f), Quaternion.Euler(5f, 0f, 0f));
                preview.camera.orthographic = true;
                preview.camera.orthographicSize = 0.69f;
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = new Color(0.16f, 0.20f, 0.24f);
                var area = new Rect(0, 0, 1200, 540);
                preview.BeginPreview(area, GUIStyle.none);
                preview.Render(allowScriptableRenderPipeline: true);
                var rendered = (RenderTexture)preview.EndPreview();
                SavePreview(rendered, "PilotArtUnityPreview.png");
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = asyncCompilation;
                preview.Cleanup();
                Object.DestroyImmediate(toolMaterial);
                Object.DestroyImmediate(oldFern);
                Object.DestroyImmediate(newFern);
            }
        }

        static Material NewCutout(Shader shader, string path)
        {
            var material = new Material(shader) { mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path) };
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", 0.5f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.EnableKeyword("_ALPHATEST_ON");
            material.renderQueue = (int)RenderQueue.AlphaTest;
            return material;
        }

        static void AddFern(PreviewRenderUtility preview, Material material, float x)
        {
            for (int plane = 0; plane < 3; plane++)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.transform.SetPositionAndRotation(new Vector3(x, 0.43f, 0f), Quaternion.Euler(0f, 20f + plane * 60f, 0f));
                quad.transform.localScale = new Vector3(0.70f, 0.86f, 1f);
                quad.GetComponent<MeshRenderer>().sharedMaterial = material;
                preview.AddSingleGO(quad);
            }
        }

        [Test]
        public void RenderHeldInventoryWithUnityGraphics()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphics-enabled editor.");

            // Use the shipped meshes, atlas, item property blocks and tool materials.
            string[] ids =
            {
                "meadow_turf", "work_plank", "storage_crate", "leafmoss", "graystone",
                "raw_rosycopper", "field_bandage", "clean_water_flask", "berry_cluster", "frost_shard",
                "flint_pickaxe", "ironroot_tiller", "ironroot_spade", "ironroot_mallet", "ironroot_axe"
            };
            RenderInventoryPage(ids, "HeldInventoryUnityPreview.png");
            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("BLOCKIVERSE_MESH_REVIEW")))
                return;
            string[] all = ItemRegistry.Default.All.Where(i => !i.Id.IsNone).Select(i => i.CanonicalId)
                .OrderBy(id => id, System.StringComparer.Ordinal).ToArray();
            for (int start = 0; start < all.Length; start += 15)
                RenderInventoryPage(all.Skip(start).Take(15).ToArray(), $"Catalog-{start / 15:D2}.png");
        }

        static void RenderInventoryPage(string[] ids, string output)
        {
            var preview = new PreviewRenderUtility();
            bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                var root = new GameObject("Held items");
                preview.AddSingleGO(root);
                var library = root.AddComponent<BlockiverseItemIconLibrary>();
                EditorUtility.CopySerialized(AssetDatabase.LoadAssetAtPath<GameObject>(Rig)
                    .GetComponent<BlockiverseItemIconLibrary>(), library);
                for (int i = 0; i < ids.Length; i++)
                {
                    string id = ids[i];
                    bool tool = BlockiverseItemIconLibrary.IsTool(id);
                    GameObject item;
                    if (tool)
                    {
                        string path = EquippedToolAssets.AssetStem(id) + ".prefab";
                        item = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path), root.transform);
                    }
                    else
                        Assert.That(library.TryCreateHeldItem(id, root.transform, out item), Is.True, id);

                    item.transform.rotation = tool
                        ? Quaternion.Euler(0, 23, -36)
                        : Quaternion.Euler(-24, -30, 0);
                    Renderer renderer = item.GetComponentInChildren<Renderer>();
                    Bounds bounds = renderer.bounds;
                    item.transform.localScale *= 0.78f / Mathf.Max(bounds.size.x, bounds.size.y);
                    item.transform.position += new Vector3(i % 5 - 2, 1 - i / 5, 0) - renderer.bounds.center;
                }

                preview.camera.transform.SetPositionAndRotation(new Vector3(0, 0, -5), Quaternion.identity);
                preview.camera.orthographic = true;
                preview.camera.orthographicSize = 1.5f;
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = new Color(0.22f, 0.29f, 0.36f);
                preview.lights[0].intensity = 1.0f;
                preview.lights[0].transform.rotation = Quaternion.Euler(36, -28, 0);
                preview.lights[1].intensity = 0.4f;
                preview.ambientColor = Color.gray;
                RenderTexture DrawPage()
                {
                    preview.BeginPreview(new Rect(0, 0, 1200, 720), GUIStyle.none);
                    preview.Render(allowScriptableRenderPipeline: true);
                    return (RenderTexture)preview.EndPreview();
                }

                // A cold editor can draw some atlas meshes as black silhouettes on the
                // first URP preview pass, even with synchronous shader compilation.
                // Prime the exact materials and lights, then check every tile in the
                // next frame without changing the scene or selecting a passing image.
                DrawPage();
                SavePreview(DrawPage(), output, ids);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = asyncCompilation;
                preview.Cleanup();
            }
        }

        static void SavePreview(RenderTexture rendered, string file, string[] grid = null)
        {
            var previous = RenderTexture.active;
            var png = new Texture2D(rendered.width, rendered.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = rendered;
                png.ReadPixels(new Rect(0, 0, rendered.width, rendered.height), 0, 0);
                if (!rendered.sRGB && QualitySettings.activeColorSpace == ColorSpace.Linear)
                    png.SetPixels(png.GetPixels().Select(pixel => pixel.gamma).ToArray());
                png.Apply();
                const string folder = "TestResults/Unity";
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, file), png.EncodeToPNG());
                Assert.That(png.GetPixels32().Select(pixel => (pixel.r, pixel.g, pixel.b)).Distinct().Take(32).Count(),
                    Is.EqualTo(32), "The rendered frame should contain more than a flat background.");
                if (grid != null)
                {
                    int cell = png.width / 5;
                    for (int i = 0; i < grid.Length; i++)
                    {
                        int x = i % 5 * cell;
                        int y = png.height - (i / 5 + 1) * cell;
                        var colors = png.GetPixels(x, y, cell, cell);
                        if (file.StartsWith("Catalog-", System.StringComparison.Ordinal))
                        {
                            var directory = Path.Combine(folder, "GroveHeld");
                            Directory.CreateDirectory(directory);
                            var capture = new Texture2D(cell, cell, TextureFormat.RGB24, false);
                            try
                            {
                                capture.SetPixels(colors);
                                capture.Apply();
                                File.WriteAllBytes(Path.Combine(directory, grid[i] + ".png"), capture.EncodeToPNG());
                            }
                            finally { Object.DestroyImmediate(capture); }
                        }
                        Assert.That(colors.Select(pixel => (Color32)pixel).Distinct().Take(8).Count(),
                            Is.EqualTo(8), $"{grid[i]} should have a visible, textured surface.");
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(png);
            }
        }
    }
}
