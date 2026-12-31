using System.Linq;
using Blockiverse.Core;
using Blockiverse.Editor;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;
using UnityEngine.Rendering;
using Blockiverse.Networking;
using Blockiverse.VR;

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
            Assert.That(items.Length, Is.EqualTo(245));
            CollectionAssert.IsSubsetOf(new[] { ItemId.GravelPath, ItemId.StonePath, ItemId.Lantern, ItemId.LanternOil, ItemId.EverlightLantern }, items.Select(item => item.Id));
            foreach (var item in items)
            {
                Assert.That(item.CanonicalId.Length, Is.LessThanOrEqualTo(40), "Must fit the ground snapshot.");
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
        public void PaletinAndIronrootUseTheirOwnSpritesAndBakedSilhouettes()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Blockiverse/Prefabs/BlockiverseXRRig.prefab");
            var host = new GameObject("Metal bars");
            try
            {
                var library = host.AddComponent<BlockiverseItemIconLibrary>();
                EditorUtility.CopySerialized(source.GetComponent<BlockiverseItemIconLibrary>(), library);
                var tin = library.ResolveArtwork(ItemId.PaletinBar.Value);
                var iron = library.ResolveArtwork(ItemId.IronrootBar.Value);
                Assert.That(AssetDatabase.GetAssetPath(tin.Sprite), Does.EndWith("/paletin_bar.png"));
                Assert.That(tin.Sprite, Is.Not.SameAs(iron.Sprite));
                Assert.That(tin.Tint, Is.EqualTo(Color.white));
                Assert.That(library.TryCreateHeldItem(ItemId.PaletinBar.Value, host.transform, out var first), Is.True);
                Assert.That(library.TryCreateHeldItem(ItemId.IronrootBar.Value, host.transform, out var second), Is.True);
                Assert.That(first.GetComponent<MeshFilter>().sharedMesh, Is.Not.SameAs(second.GetComponent<MeshFilter>().sharedMesh));
                var props = new MaterialPropertyBlock();
                first.GetComponent<MeshRenderer>().GetPropertyBlock(props);
                Assert.That(props.GetTexture("_BaseMap"), Is.SameAs(tin.Sprite.texture));
                Assert.That(props.GetColor("_BaseColor"), Is.EqualTo(Color.white));
                second.GetComponent<MeshRenderer>().GetPropertyBlock(props);
                Assert.That(props.GetColor("_BaseColor"), Is.EqualTo(Color.white));
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void EachNonToolBuildsACachedThreeDimensionalGripWithoutPhysicsOrReadableTextures()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Blockiverse/Prefabs/BlockiverseXRRig.prefab");
            Assert.That(source.GetComponent<BlockiverseGroundItemPresenter>(), Is.Not.Null);
            var host = new GameObject("Held inventory");
            try
            {
                var library = host.AddComponent<BlockiverseItemIconLibrary>();
                EditorUtility.CopySerialized(source.GetComponent<BlockiverseItemIconLibrary>(), library);
                foreach (ItemDefinition item in ItemRegistry.Default.All.Where(i => !i.Id.IsNone && i.Kind != ItemKind.Tool))
                {
                    string id = item.CanonicalId;
                    Assert.That(library.TryCreateHeldItem(id, host.transform, out var first), Is.True, id);
                    Assert.That(library.TryCreateHeldItem(id, host.transform, out var second), Is.True, id);
                    Assert.That(first.GetComponent<Collider>(), Is.Null, id);
                    Assert.That(first.GetComponent<MeshRenderer>(), Is.Not.Null, id);
                    var mesh = first.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(second.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(mesh), id);
                    Assert.That(mesh.isReadable, Is.False, id);
                    Assert.That(mesh.bounds.size.magnitude, Is.InRange(0.025f, 0.32f), id);
                    if (!HeldItemGeometry.UsesBlockGeometry(item))
                    {
                        Assert.That(mesh.bounds.size.z, Is.GreaterThan(0.01f), id);
                        Assert.That(mesh.vertexCount, Is.GreaterThan(8), id);
                    }
                    var renderer = first.GetComponent<MeshRenderer>();
                    Assert.That(renderer.sharedMaterials.Length, Is.EqualTo(mesh.subMeshCount), id);
                    Assert.That(renderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), id);
                }
            }
            finally { Object.DestroyImmediate(host); }
        }

        [TestCase("sapling")]
        [TestCase("thornbrush")]
        public void HeldPlantUsesTheCorrectMeshAndMaterialAfterSwitchingPacks(string id)
        {
            var host = new GameObject("Pack switching");
            try
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);
                var library = host.AddComponent<BlockiverseItemIconLibrary>();
                EditorUtility.CopySerialized(source.GetComponent<BlockiverseItemIconLibrary>(), library);
                var renderer = host.AddComponent<VoxelWorldRenderer>();
                var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AuthoredAtlasPath);
                var enhanced = AssetDatabase.LoadAssetAtPath<Texture2D>(
                    BlockVisualAtlas.AtlasPathForTextureSet(BlockTextureSetIds.Enhanced));
                renderer.Configure(new VoxelWorld(new WorldBounds(4, 4, 4), 4, 1), BlockRegistry.Default,
                    AssetDatabase.LoadAssetAtPath<Material>(BlockiverseProject.ChunkAtlasMaterialPath), -1,
                    selectedAtlas: atlas, deferInitialRebuild: true);

                Mesh Check(bool grove)
                {
                    Assert.That(library.GroveModels, Is.EqualTo(grove));
                    Assert.That(library.TryCreateHeldItem(id, host.transform, out var item), Is.True);
                    var surface = item.GetComponent<MeshRenderer>();
                    var mesh = item.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(surface.sharedMaterial.GetTexture("_BaseMap"), Is.SameAs(grove ? PlantModels.Palette : enhanced));
                    Assert.That(surface.sharedMaterial.IsKeywordEnabled(BlockVisualAtlas.CutoutShaderKeyword), Is.EqualTo(!grove));
                    if (grove)
                    {
                        Assert.That(surface.forceMeshLod, Is.Zero);
                        Assert.That(mesh.vertexCount, Is.EqualTo(PlantModels.All.Single(model => model.Id == id).Vertices.Length));
                    }
                    return mesh;
                }

                Assert.That(BlockiverseItemIconLibrary.HasModelVariants(id), Is.True);
                var plant = Check(true);
                Assert.That(renderer.RebindAtlas(enhanced, BlockTextureSetIds.Enhanced), Is.True);
                var cutout = Check(false);
                Assert.That(cutout.vertexCount, Is.LessThan(plant.vertexCount));
                Assert.That(renderer.RebindAtlas(enhanced, BlockTextureSetIds.Original), Is.True);
                Assert.That(Check(false), Is.SameAs(cutout));
                Assert.That(renderer.RebindAtlas(atlas, BlockTextureSetIds.Grove), Is.True);
                Assert.That(Check(true), Is.SameAs(plant));
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void PickupSelectsThePalmBeforeTheNearestVisibleRayHitAndRespectsHeadReach()
        {
            var ray = new Ray(Vector3.zero, Vector3.forward);
            var items = new[]
            {
                new GroundItemView(1, "work_plank", new Vector3(0, 0, 2f)),
                new GroundItemView(2, "work_plank", new Vector3(0, 0, 1f)),
                new GroundItemView(3, "field_bandage", new Vector3(0.3f, 0, 0)),
            };
            long Find(Vector3 hand, float distance, bool direct) =>
                BlockiverseGroundItemPresenter.FindTarget(items, Vector3.zero, hand, ray, distance, direct).Id;
            Assert.That(Find(Vector3.zero, 2.5f, true), Is.Zero);
            Assert.That(Find(Vector3.zero, 0.5f, false), Is.Zero);
            Assert.That(Find(Vector3.zero, 2.5f, false), Is.EqualTo(2));
            Assert.That(Find(new Vector3(0.25f, 0, 0), 2.5f, false), Is.EqualTo(3));
            Assert.That(Find(new Vector3(0.25f, 0, 0), 2.5f, true), Is.EqualTo(3));
            Assert.That(BlockiverseGroundItemPresenter.FindTarget(items, Vector3.back * 4f,
                Vector3.zero, ray, 10f, false).Id, Is.Zero);
        }

        [Test]
        public void GeometrySpritesReproduceFromTheShippingMesher()
        {
            var solids = ItemRegistry.Default.All.Where(BlockInventoryArt.UsesBlockGeometry).Select(item => item.Id).ToArray();
            Assert.That(solids.Length, Is.EqualTo(59));
            CollectionAssert.IsSubsetOf(new[] { ItemId.Lantern, ItemId.EverlightLantern, ItemId.LanternPost, ItemId.Fireplace, ItemId.Chimney }, solids);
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
                Quaternion grip = HeldItemGeometry.ToolGripRotation(item.CanonicalId);
                var held = points.Select(v => grip * v).ToArray();
                Assert.That(held.Min(v => v.z), Is.InRange(-.16f, -.05f), stem);
                Assert.That(held.Max(v => v.z), Is.InRange(.40f, .60f), stem);
                if (item.ToolClass == HarvestToolKind.Axe || item.ToolClass == HarvestToolKind.Sickle)
                    Assert.That(-held.Min(v => v.y), Is.GreaterThan(held.Max(v => v.y) + .05f), stem);
                if (item.ToolClass == HarvestToolKind.Spade || item.ToolClass == HarvestToolKind.Tiller)
                    Assert.That(held.Max(v => v.x) - held.Min(v => v.x), Is.GreaterThan(.10f), stem);
                var mat = prefab.GetComponentsInChildren<MeshRenderer>().Single().sharedMaterials.Single();
                Assert.That(mat.shader.name, Is.EqualTo("Universal Render Pipeline/Simple Lit"));
                Assert.That(AssetDatabase.GetAssetPath(mat.GetTexture("_BaseMap")), Is.EqualTo(stem + "_albedo.png"));
                Assert.That(mat.IsKeywordEnabled("_EMISSION"), Is.True, stem);
                Assert.That(mat.GetTexture("_EmissionMap"), Is.EqualTo(mat.GetTexture("_BaseMap")), stem);
                float minimum = HeldItemGeometry.HandheldLight;
                Assert.That(mat.GetColor("_EmissionColor"), Is.EqualTo(new Color(minimum, minimum, minimum)), stem);
                Assert.That(mat.globalIlluminationFlags, Is.EqualTo(MaterialGlobalIlluminationFlags.RealtimeDirectEmission), stem);
                var importer = (TextureImporter)AssetImporter.GetAtPath(stem + "_albedo.png");
                Assert.That(importer.GetPlatformTextureSettings("Android").format, Is.EqualTo(TextureImporterFormat.ASTC_6x6));
            }
        }
    }
}
