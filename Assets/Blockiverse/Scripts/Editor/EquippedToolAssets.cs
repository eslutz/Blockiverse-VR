using System;
using System.Globalization;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEngine;

namespace Blockiverse.Editor
{
    public static class EquippedToolAssets
    {
        public const string GroupName = "Equipped Tools";

        public static string AssetStem(string id)
        {
            string folder = string.Concat(id.Split('_').Select(CultureInfo.InvariantCulture.TextInfo.ToTitleCase));
            return $"Assets/Blockiverse/Art/Models/Equipped/{folder}/{id}";
        }

        [MenuItem("Blockiverse/Art/Rebuild equipped tool prefabs")]
        public static void Rebuild()
        {
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            var group = settings.FindGroup(GroupName) ?? settings.CreateGroup(GroupName, false, false, false,
                settings.DefaultGroup.Schemas);
            var schema = group.GetSchema<BundledAssetGroupSchema>();
            schema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackSeparately;
            var shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (!shader)
                throw new InvalidOperationException("Equipped tool shader is missing.");

            foreach (var item in ItemRegistry.Default.All.Where(i => i.Kind == ItemKind.Tool))
            {
                string id = item.CanonicalId;
                string stem = AssetStem(id);
                string atlasPath = stem + "_albedo.png";
                var importer = (TextureImporter)AssetImporter.GetAtPath(atlasPath);
                if (!importer)
                    throw new InvalidOperationException($"Missing staged atlas for {id}.");
                var android = importer.GetPlatformTextureSettings("Android");
                if (importer.maxTextureSize != 512 || !importer.mipmapEnabled || !android.overridden ||
                    android.format != TextureImporterFormat.ASTC_6x6 || android.maxTextureSize != 512)
                {
                    importer.maxTextureSize = 512;
                    importer.mipmapEnabled = true;
                    android.maxTextureSize = 512;
                    android.overridden = true;
                    android.format = TextureImporterFormat.ASTC_6x6;
                    importer.SetPlatformTextureSettings(android);
                    importer.SaveAndReimport();
                }

                var material = AssetDatabase.LoadAssetAtPath<Material>(stem + ".mat");
                if (!material)
                {
                    material = new Material(shader);
                    AssetDatabase.CreateAsset(material, stem + ".mat");
                }
                material.shader = shader;
                var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(atlasPath);
                material.SetTexture("_BaseMap", atlas);
                // Match the self-lit detail on handheld block and silhouette meshes.
                // Sample the same albedo so the grip and head keep their markings at dusk.
                float floor = HeldItemGeometry.HandheldLight;
                material.SetTexture("_EmissionMap", atlas);
                material.SetColor("_EmissionColor", new Color(floor, floor, floor));
                // URP checks this flag on import. Direct affects the visible surface only.
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
                material.EnableKeyword("_EMISSION");
                material.SetColor("_SpecColor", Color.black);
                EditorUtility.SetDirty(material);
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(stem + ".obj");
                if (!model)
                    throw new InvalidOperationException($"Missing staged OBJ for {id}.");
                var root = new GameObject(id);
                try
                {
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                    var renderer = instance.GetComponentsInChildren<MeshRenderer>().Single();
                    renderer.sharedMaterial = material;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    string path = stem + ".prefab";
                    PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                    if (!saved)
                        throw new InvalidOperationException($"Failed to save {path}");
                    var entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), group);
                    entry.address = "equipped/" + id;
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            AssetDatabase.SaveAssets();
        }
    }
}
