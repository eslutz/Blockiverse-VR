using System.IO;
using System.Linq;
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
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            Assert.That(lit, Is.Not.Null);
            var toolMaterial = new Material(lit) { mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Pickaxe + "_albedo.png") };
            var oldFern = NewCutout(lit, ReferenceFern);
            var newFern = NewCutout(lit, Fern);
            try
            {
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
                preview.lights[0].intensity = 1.4f;
                preview.lights[0].transform.rotation = Quaternion.Euler(28f, 28f, 0f);
                preview.lights[1].intensity = 0.65f;
                preview.ambientColor = new Color(0.46f, 0.46f, 0.46f);
                var area = new Rect(0, 0, 1200, 540);
                preview.BeginPreview(area, GUIStyle.none);
                preview.Render(allowScriptableRenderPipeline: true);
                var rendered = (RenderTexture)preview.EndPreview();
                SavePreview(rendered);
            }
            finally
            {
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

        static void SavePreview(RenderTexture rendered)
        {
            var previous = RenderTexture.active;
            var png = new Texture2D(rendered.width, rendered.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = rendered;
                png.ReadPixels(new Rect(0, 0, rendered.width, rendered.height), 0, 0);
                png.Apply();
                Assert.That(png.GetPixels32().Select(pixel => (pixel.r, pixel.g, pixel.b)).Distinct().Take(32).Count(),
                    Is.EqualTo(32), "The rendered frame should contain more than a flat background.");
                const string folder = "TestResults/Unity";
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "PilotArtUnityPreview.png"), png.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(png);
            }
        }
    }
}
