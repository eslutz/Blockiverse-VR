using System.Linq;
using Blockiverse.Editor;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class CatalogArtEditModeTests
    {
        [Test]
        public void AllInventoryEntriesResolveAsPreparedSprites()
        {
            var library = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Blockiverse/Prefabs/BlockiverseXRRig.prefab")
                .GetComponent<BlockiverseItemIconLibrary>();
            var items = ItemRegistry.Default.All.Where(i => !i.Id.IsNone).ToArray();
            Assert.That(items.Length, Is.EqualTo(141));
            foreach (var item in items)
            {
                string path = $"Assets/Blockiverse/Art/Textures/Items/{item.CanonicalId}.png";
                Assert.That(library.TryGetIcon(item.Id, out var icon), Is.True, path);
                Assert.That(AssetDatabase.GetAssetPath(icon), Is.EqualTo(path));
                Assert.That(icon.rect.size, Is.EqualTo(new Vector2(64, 64)), path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.That(importer.alphaIsTransparency, Is.True, path);
                Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite), path);
                Assert.That(importer.GetPlatformTextureSettings("Android").maxTextureSize, Is.GreaterThanOrEqualTo(64), path);
            }
        }

        [Test]
        public void GeometrySpritesReproduceFromTheShippingMesher()
        {
            Assert.That(ItemRegistry.Default.All.Count(BlockInventoryArt.UsesBlockGeometry), Is.EqualTo(44));
            BlockInventoryArt.Verify();
        }

        [Test]
        public void EachToolLoadsOneTexturedMeshAtItsGrip()
        {
            var group = AddressableAssetSettingsDefaultObject.Settings.FindGroup(EquippedToolAssets.GroupName);
            Assert.That(group.entries.Count, Is.EqualTo(49));
            Assert.That(group.GetSchema<BundledAssetGroupSchema>().BundleMode,
                Is.EqualTo(BundledAssetGroupSchema.BundlePackingMode.PackSeparately));
            foreach (var item in ItemRegistry.Default.All.Where(i => i.Kind == ItemKind.Tool))
            {
                var entry = group.entries.Single(e => e.address == "equipped/" + item.CanonicalId);
                string stem = EquippedToolAssets.AssetStem(item.CanonicalId);
                Assert.That(entry.AssetPath, Is.EqualTo(stem + ".prefab"));
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.AssetPath);
                Assert.That(prefab.transform.localPosition, Is.EqualTo(Vector3.zero));
                Assert.That(prefab.transform.localRotation, Is.EqualTo(Quaternion.identity));
                var filter = prefab.GetComponentsInChildren<MeshFilter>().Single();
                var mesh = filter.sharedMesh;
                Assert.That(mesh.subMeshCount, Is.EqualTo(1));
                var points = mesh.vertices.Select(v => prefab.transform.InverseTransformPoint(filter.transform.TransformPoint(v))).ToArray();
                Assert.That(points.Min(v => v.y), Is.InRange(-.16f, -.05f), stem);
                Assert.That(points.Max(v => v.y), Is.InRange(.20f, .65f), stem);
                var mat = prefab.GetComponentsInChildren<MeshRenderer>().Single().sharedMaterials.Single();
                Assert.That(mat.shader.name, Is.EqualTo("Universal Render Pipeline/Simple Lit"));
                Assert.That(AssetDatabase.GetAssetPath(mat.GetTexture("_BaseMap")), Is.EqualTo(stem + "_albedo.png"));
                var importer = (TextureImporter)AssetImporter.GetAtPath(stem + "_albedo.png");
                Assert.That(importer.GetPlatformTextureSettings("Android").format, Is.EqualTo(TextureImporterFormat.ASTC_6x6));
            }
        }
    }
}
