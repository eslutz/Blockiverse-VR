using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Gameplay
{
    // Canonical item-id → icon sprite lookup for inventory/crafting UI. The bootstrapper
    // populates the parallel arrays from Assets/Blockiverse/Art/Textures/Items at editor time
    // (one sprite per canonical id, file name = id); lookups build a dictionary lazily.
    [DisallowMultipleComponent]
    public sealed class BlockiverseItemIconLibrary : MonoBehaviour
    {
        [SerializeField] string[] itemIds = Array.Empty<string>();
        [SerializeField] Sprite[] sprites = Array.Empty<Sprite>();
        [SerializeField] Material atlasMaterial;
        [SerializeField] Silhouette[] silhouettes = Array.Empty<Silhouette>();

        Dictionary<string, Sprite> lookup;
        readonly Dictionary<(string id, bool grove, bool empty), (Mesh mesh, bool cutout, bool plant)> heldMeshes = new();
        VoxelWorldRenderer worldRenderer;
        Material fallbackSolid;
        Material fallbackCutout, fallbackPlant;
        Material fallbackGlass;
        Material iconMaterial;
        MaterialPropertyBlock properties;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public readonly struct Artwork
        {
            public readonly Sprite Sprite;
            public readonly Color Tint;
            internal readonly string SourceId;

            internal Artwork(string id, Sprite sprite, Color tint)
            {
                SourceId = id;
                Sprite = sprite;
                Tint = tint;
            }
        }

        [Serializable]
        public struct Silhouette
        {
            public string Id;
            public byte[] Mask;
        }

        public int Count => itemIds != null ? itemIds.Length : 0;

        public void Configure(string[] ids, Sprite[] icons)
        {
            if (ids == null || icons == null || ids.Length != icons.Length)
                throw new ArgumentException("Icon library requires matching id/sprite arrays.");

            itemIds = ids;
            sprites = icons;
            lookup = null;
        }

        public bool TryGetIcon(ItemId itemId, out Sprite sprite)
            => TryGetIconById(itemId.Value, out sprite);

        public bool TryGetIconById(string id, out Sprite sprite)
        {
            sprite = null;
            if (string.IsNullOrEmpty(id))
                return false;

            EnsureLookup();
            return lookup.TryGetValue(id, out sprite) && sprite != null;
        }

        public Artwork ResolveArtwork(string id)
        {
            return TryGetIconById(id, out Sprite sprite) ? new Artwork(id, sprite, Color.white) : default;
        }

        public void ConfigureHeldItems(Material atlas, Silhouette[] masks)
        {
            atlasMaterial = atlas;
            silhouettes = masks;
        }

        public static bool IsTool(string id) =>
            ItemRegistry.Default.TryGetByCanonicalId(id, out ItemDefinition item) && item.Kind == ItemKind.Tool;

        public static bool IsHeldBlock(string id) =>
            ItemRegistry.Default.TryGetByCanonicalId(id, out ItemDefinition item) && HeldItemGeometry.UsesBlockGeometry(item);

        public static bool HasModelVariants(string id) =>
            ItemRegistry.Default.TryGetByCanonicalId(id, out var item) && HeldItemGeometry.UsesBlockGeometry(item) &&
            HasModelVariants(item.BlockId.Value);

        static bool HasModelVariants(BlockId id) =>
            ChunkMeshBuilder.PortableLight(id) || PlantModels.IsPlant(BlockRegistry.Default.Get(id));

        public bool GroveModels
        {
            get
            {
                if (worldRenderer == null) worldRenderer = FindAnyObjectByType<VoxelWorldRenderer>();
                return worldRenderer == null || worldRenderer.GroveModels;
            }
        }

        public bool TryCreateHeldItem(string id, Transform grip, out GameObject instance, bool empty = false)
        {
            instance = null;
            Artwork art = ResolveArtwork(id);
            Sprite sprite = art.Sprite;
            if (sprite == null || !ItemRegistry.Default.TryGetByCanonicalId(id, out ItemDefinition item))
                return false;

            bool block = HeldItemGeometry.UsesBlockGeometry(item);
            bool useGrove = !block || !HasModelVariants(item.BlockId.Value) || GroveModels;
            var key = (art.SourceId, useGrove, empty && item.BlockId == BlockRegistry.Lantern);
            if (!heldMeshes.TryGetValue(key, out var held))
            {
                if (block)
                    held.mesh = HeldItemGeometry.BuildCatalogBlock(item.BlockId.Value, out held.cutout, out held.plant,
                        grove: useGrove, empty: empty);
                else
                {
                    foreach (Silhouette shape in silhouettes)
                    {
                        if (shape.Id != art.SourceId || shape.Mask?.Length != HeldItemGeometry.MaskBytes)
                            continue;
                        held.mesh = HeldItemGeometry.BuildIcon(shape.Mask);
                        break;
                    }
                }

                if (held.mesh != null)
                {
                    held.mesh.name = "Held " + art.SourceId;
                    held.mesh.UploadMeshData(true);
                    heldMeshes[key] = held;
                }
            }

            instance = new GameObject(id);
            instance.transform.SetParent(grip, false);
            if (held.mesh == null || atlasMaterial == null)
            {
                // A custom catalog can supply an icon without a matching baked mesh.
                var fallback = instance.AddComponent<SpriteRenderer>();
                fallback.sprite = sprite;
                fallback.color = art.Tint;
                fallback.transform.localScale = Vector3.one * (0.18f / sprite.bounds.size.x);
                return true;
            }

            instance.AddComponent<MeshFilter>().sharedMesh = held.mesh;
            var renderer = instance.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (block)
            {
                if (worldRenderer == null)
                    worldRenderer = FindAnyObjectByType<VoxelWorldRenderer>();
                Material solid = worldRenderer != null ? worldRenderer.SolidMaterial : null;
                if (solid == null)
                    solid = fallbackSolid ??= BlockVisualAtlas.CreateMaterial(atlasMaterial);
                if (item.BlockId.Value == BlockRegistry.ClearpaneGlass || item.BlockId.Value == BlockRegistry.Lantern)
                {
                    var glass = worldRenderer != null ? worldRenderer.GlassMaterial : null;
                    if (glass == null) glass = fallbackGlass ??= BlockVisualAtlas.CreateGlassMaterial(atlasMaterial, null, null);
                    renderer.sharedMaterials = new[] { solid, glass };
                }
                else if (held.plant)
                {
                    Material plants = worldRenderer != null ? worldRenderer.PlantMaterial : null;
                    if (plants == null) plants = fallbackPlant ??= BlockVisualAtlas.CreatePlantMaterial(atlasMaterial);
                    renderer.sharedMaterial = plants;
                    renderer.forceMeshLod = VoxelWorldRenderer.FullPlants;
                }
                else if (held.cutout)
                {
                    Material cutout = worldRenderer != null ? worldRenderer.CutoutMaterial : null;
                    if (cutout == null)
                        cutout = fallbackCutout ??= NewCutout();
                    renderer.sharedMaterials = held.mesh.subMeshCount == 2
                        ? new[] { solid, cutout } : new[] { cutout };
                }
                else
                    renderer.sharedMaterial = solid;
            }
            else
            {
                if (iconMaterial == null)
                {
                    iconMaterial = NewCutout();
                    iconMaterial.SetFloat("_Cull", (float)CullMode.Back);
                }
                renderer.sharedMaterial = iconMaterial;
                properties ??= new MaterialPropertyBlock();
                properties.SetTexture(BaseMap, sprite.texture);
                properties.SetColor(BaseColor, art.Tint);
                renderer.SetPropertyBlock(properties);
            }
            return true;
        }

        Material NewCutout() => BlockVisualAtlas.CreateCutoutMaterial(atlasMaterial, null, BlockTextureSetIds.Default);

        void OnDestroy()
        {
            foreach (var held in heldMeshes.Values)
                Release(held.mesh);
            Release(fallbackSolid);
            Release(fallbackCutout);
            Release(fallbackPlant);
            Release(fallbackGlass);
            Release(iconMaterial);
        }

        static void Release(UnityEngine.Object asset)
        {
            if (asset == null)
                return;
            if (Application.isPlaying)
                Destroy(asset);
            else
                DestroyImmediate(asset);
        }

        void EnsureLookup()
        {
            if (lookup != null)
                return;

            lookup = new Dictionary<string, Sprite>(itemIds.Length, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < itemIds.Length && i < sprites.Length; i++)
            {
                if (!string.IsNullOrEmpty(itemIds[i]) && !lookup.ContainsKey(itemIds[i]))
                    lookup.Add(itemIds[i], sprites[i]);
            }
        }
    }
}
