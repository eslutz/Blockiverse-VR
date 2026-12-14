using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.MetaAvatars;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.VR;
using Oculus.Avatar2;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Unity.XR.CoreUtils;

namespace Blockiverse.Editor
{
    public static partial class BlockiverseProjectBootstrapper
    {
        static void EnsureInteractionMaterials()
        {
            EnsureGeneratedUiControlSprites();
            // The native XRI line stops at its first hit. Draw its tip after
            // UI Toolkit in the same pass so the page never hides the target.
            Material pointer = EnsureMaterial(BlockiverseProject.PointerLineMaterialPath, PointerLineColor, preferUnlit: true);
            ConfigureTransparentUnlit(pointer, priority: 10);
            EditorUtility.SetDirty(pointer);
            EnsureFluidAtlasTiles();
            EnsureBlockItemIcons();
            EnsureBlockTextureMaterial();
        }

        static void EnsureGeneratedUiControlSprites()
        {
            EnsureGeneratedUiSprite("checkbox_check", 32, CheckboxCheckPixel);
            EnsureGeneratedUiSprite("slider_knob", 32, SliderKnobPixel);
        }

        static void EnsureGeneratedUiSprite(string name, int size, Func<int, int, Color32> pixelAt)
        {
            string path = $"Assets/Blockiverse/Art/Sprites/UI/{name}.png";
            bool wrote = false;

            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));

                var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false);
                try
                {
                    for (int y = 0; y < size; y++)
                    {
                        for (int x = 0; x < size; x++)
                            texture.SetPixel(x, y, pixelAt(x, y));
                    }

                    texture.Apply();
                    File.WriteAllBytes(path, texture.EncodeToPNG());
                    wrote = true;
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(texture);
                }
            }

            AssetDatabase.ImportAsset(path, wrote ? ImportAssetOptions.ForceUpdate : ImportAssetOptions.Default);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Point;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.alphaIsTransparency = true;
                importer.spritePixelsPerUnit = 16.0f;
                importer.SaveAndReimport();
            }
        }

        static Color32 CheckboxCheckPixel(int x, int y)
        {
            var point = new Vector2(x + 0.5f, y + 0.5f);
            float distance = Mathf.Min(
                DistanceToSegment(point, new Vector2(6.0f, 16.0f), new Vector2(13.0f, 9.0f)),
                DistanceToSegment(point, new Vector2(13.0f, 9.0f), new Vector2(26.0f, 24.0f)));

            return distance <= 2.1f
                ? new Color32(255, 255, 255, 255)
                : new Color32(255, 255, 255, 0);
        }

        static Color32 SliderKnobPixel(int x, int y)
        {
            var point = new Vector2(x + 0.5f, y + 0.5f);
            float distance = Vector2.Distance(point, new Vector2(16.0f, 16.0f));
            if (distance <= 13.5f)
                return new Color32(255, 255, 255, 255);
            if (distance <= 15.5f)
                return new Color32(255, 255, 255, (byte)Mathf.RoundToInt((15.5f - distance) / 2.0f * 255.0f));
            return new Color32(255, 255, 255, 0);
        }

        static float DistanceToSegment(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 segment = end - start;
            float lengthSquared = Vector2.Dot(segment, segment);
            if (lengthSquared <= Mathf.Epsilon)
                return Vector2.Distance(point, start);

            float t = Mathf.Clamp01(Vector2.Dot(point - start, segment) / lengthSquared);
            return Vector2.Distance(point, start + segment * t);
        }

        // Every registered item needs a committed inventory icon. Block-mapped items (terrain,
        // stone, deep rock) that lack an authored icon derive one from their 16×16 block source
        // tile, so a newly registered block doesn't leave an icon gap. Additive: never overwrites
        // an authored icon.
        static void EnsureBlockItemIcons()
        {
            foreach (ItemDefinition item in ItemRegistry.Default.All)
            {
                if (item.Id.IsNone)
                    continue;

                string iconPath = $"Assets/Blockiverse/Art/Textures/Items/{item.Id.Value}.png";
                if (File.Exists(iconPath))
                    continue;

                string sourcePath = $"Assets/Blockiverse/Art/Textures/Blocks/Source/{item.Id.Value}.png";
                if (!File.Exists(sourcePath))
                    continue;

                Directory.CreateDirectory(Path.GetDirectoryName(iconPath));
                File.Copy(sourcePath, iconPath);
                AssetDatabase.ImportAsset(iconPath);
                BlockiverseLog.Info(BlockiverseLogCategory.Bootstrap, $"Derived item icon {item.Id.Value}.png from its block source tile.");
            }
        }

        // Atlas tile indexes assigned to the fluid blocks in BlockVisualAtlas.TileIndexByBlockId.
        const int FreshwaterAtlasTileIndex = 73;
        const int BrineAtlasTileIndex = 74;
        const int EmberflowAtlasTileIndex = 75;

        // Paints the freshwater/brine/emberflow tiles into the authored block atlas. Strictly
        // additive and deterministic: a tile is only painted while it is still blank (fully
        // transparent or one uniform placeholder color), so authored pixels are never touched
        // and reruns are no-ops.
        // Keep this editor fallback aligned with scripts/art/generate-art-assets.py: runtime
        // tiles sit inside duplicated padding so mipmaps cannot bleed neighboring block art.
        static void EnsureFluidAtlasTiles()
        {
            // Source tiles back the atlas tiles (every block needs a committed source PNG); write
            // them from the same pixel functions so source and atlas stay consistent. Flow cells
            // render with their family's source tile, so their source PNGs reuse the family pixels.
            EnsureFluidSourceTile("freshwater", FreshwaterTilePixel);
            EnsureFluidSourceTile("brine", BrineTilePixel);
            EnsureFluidSourceTile("emberflow", EmberflowTilePixel);
            EnsureFluidSourceTile("freshwater_flow", FreshwaterTilePixel);
            EnsureFluidSourceTile("brine_flow", BrineTilePixel);
            EnsureFluidSourceTile("emberflow_flow", EmberflowTilePixel);

            foreach (string textureSetId in BlockTextureSetIds.All)
                EnsureFluidAtlasTiles(BlockVisualAtlas.AtlasPathForTextureSet(textureSetId));
        }

        static void EnsureFluidAtlasTiles(string path)
        {
            if (!File.Exists(path))
                return;

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false);
            try
            {
                if (!texture.LoadImage(File.ReadAllBytes(path)) ||
                    texture.width != BlockVisualAtlas.AtlasWidthPixels ||
                    texture.height != BlockVisualAtlas.AtlasHeightPixels)
                {
                    BlockiverseLog.Warning(
                        BlockiverseLogCategory.Bootstrap,
                        $"Authored block atlas at {path} is missing or not the expected size; fluid tiles were not painted.");
                    return;
                }

                bool painted = TryPaintAtlasTile(texture, FreshwaterAtlasTileIndex, FreshwaterTilePixel);
                painted |= TryPaintAtlasTile(texture, BrineAtlasTileIndex, BrineTilePixel);
                painted |= TryPaintAtlasTile(texture, EmberflowAtlasTileIndex, EmberflowTilePixel);

                if (!painted)
                    return;

                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
                AssetDatabase.ImportAsset(path);
                BlockiverseLog.Info(BlockiverseLogCategory.Bootstrap, "Painted fluid tiles into the authored block atlas.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        // Writes a 16×16 source tile PNG for a fluid block (additive — never overwrites a committed
        // source). The art-asset validation requires one source PNG per renderable block.
        static void EnsureFluidSourceTile(string canonicalId, Func<int, int, Color32> pixelAt)
        {
            string path = $"Assets/Blockiverse/Art/Textures/Blocks/Source/{canonicalId}.png";
            if (File.Exists(path))
                return;

            Directory.CreateDirectory(Path.GetDirectoryName(path));

            int size = BlockVisualAtlas.TilePixels;
            var tile = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false);
            try
            {
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                        tile.SetPixel(x, y, pixelAt(x, y));
                }

                tile.Apply();
                File.WriteAllBytes(path, tile.EncodeToPNG());
                AssetDatabase.ImportAsset(path);
                BlockiverseLog.Info(BlockiverseLogCategory.Bootstrap, $"Wrote fluid source tile {canonicalId}.png.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tile);
            }
        }

        static bool TryPaintAtlasTile(Texture2D atlas, int tileIndex, Func<int, int, Color32> pixelAt)
        {
            int column = tileIndex % BlockVisualAtlas.Columns;
            int row = tileIndex / BlockVisualAtlas.Columns;
            int originX = column * BlockVisualAtlas.TileStridePixels + BlockVisualAtlas.TilePaddingPixels;
            // Tile rows count from the top of the atlas; texture pixel rows from the bottom.
            int originY = (BlockVisualAtlas.Rows - 1 - row) * BlockVisualAtlas.TileStridePixels + BlockVisualAtlas.TilePaddingPixels;

            if (!IsAtlasTileBlank(atlas, originX, originY))
                return false;

            for (int y = -BlockVisualAtlas.TilePaddingPixels; y < BlockVisualAtlas.TilePixels + BlockVisualAtlas.TilePaddingPixels; y++)
            {
                for (int x = -BlockVisualAtlas.TilePaddingPixels; x < BlockVisualAtlas.TilePixels + BlockVisualAtlas.TilePaddingPixels; x++)
                {
                    int sourceX = Mathf.Clamp(x, 0, BlockVisualAtlas.TilePixels - 1);
                    int sourceY = Mathf.Clamp(y, 0, BlockVisualAtlas.TilePixels - 1);
                    atlas.SetPixel(originX + x, originY + y, pixelAt(sourceX, sourceY));
                }
            }

            return true;
        }

        // Blank = fully transparent or one uniform fill. Authored 16px tiles always vary, so this
        // can never overwrite real art.
        static bool IsAtlasTileBlank(Texture2D atlas, int originX, int originY)
        {
            Color32 first = atlas.GetPixel(originX, originY);
            bool allTransparent = true;
            bool allUniform = true;

            for (int y = 0; y < BlockVisualAtlas.TilePixels; y++)
            {
                for (int x = 0; x < BlockVisualAtlas.TilePixels; x++)
                {
                    Color32 pixel = atlas.GetPixel(originX + x, originY + y);
                    allTransparent &= pixel.a == 0;
                    allUniform &= pixel.r == first.r && pixel.g == first.g && pixel.b == first.b && pixel.a == first.a;
                }
            }

            return allTransparent || allUniform;
        }

        // Calm freshwater: blue body with wave crest/trough bands and sparse sparkle pixels.
        static Color32 FreshwaterTilePixel(int x, int y)
        {
            if ((x * 7 + y * 13) % 23 == 0)
                return new Color32(208, 232, 248, 255);

            int band = (y + ((x + y * 3) % 4 == 0 ? 1 : 0)) % 4;
            if (band == 0)
                return new Color32(64, 124, 198, 255);
            if (band == 2)
                return new Color32(34, 76, 148, 255);

            return new Color32(45, 96, 172, 255);
        }

        // Brine: muted teal-green body with pale salt flecks.
        static Color32 BrineTilePixel(int x, int y)
        {
            if ((x * 11 + y * 7) % 19 == 0)
                return new Color32(226, 234, 226, 255);

            int band = (y + ((x + y * 2) % 5 == 0 ? 1 : 0)) % 4;
            if (band == 0)
                return new Color32(72, 138, 134, 255);
            if (band == 2)
                return new Color32(30, 84, 86, 255);

            return new Color32(44, 108, 106, 255);
        }

        // Emberflow: molten red-orange body bands with bright ember streaks and dark crust flecks.
        static Color32 EmberflowTilePixel(int x, int y)
        {
            if ((x * 5 + y * 11) % 29 == 0)
                return new Color32(255, 232, 150, 255);

            if ((x * 13 + y * 3) % 31 == 0)
                return new Color32(96, 28, 16, 255);

            int band = (y + ((x + y * 3) % 4 == 0 ? 1 : 0)) % 4;
            if (band == 0)
                return new Color32(244, 138, 38, 255);
            if (band == 2)
                return new Color32(168, 52, 16, 255);

            return new Color32(212, 88, 24, 255);
        }

        static void EnsureBlockTextureMaterial()
        {
            Material material = EnsureMaterial(BlockiverseProject.ChunkAtlasMaterialPath, Color.white, preferUnlit: false);
            Texture2D authoredAtlas = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AuthoredAtlasPath);

            if (authoredAtlas != null)
            {
                SetMaterialTexture(material, authoredAtlas);
                SetMaterialColor(material, Color.white);
            }
            else
            {
                SetMaterialColor(material, TestBlockColor);
            }

            EditorUtility.SetDirty(material);
        }

        static Texture2D[] LoadBlockTextureSetAtlases()
        {
            string[] setIds = BlockTextureSetIds.All;
            var atlases = new Texture2D[setIds.Length];
            for (int i = 0; i < setIds.Length; i++)
                atlases[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AtlasPathForTextureSet(setIds[i]));
            return atlases;
        }

        static Material EnsureMaterial(string path, Color color, bool preferUnlit)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (material == null)
            {
                material = new Material(FindShader(preferUnlit));
                material.name = Path.GetFileNameWithoutExtension(path);
                AssetDatabase.CreateAsset(material, path);
            }

            SetMaterialColor(material, color);
            EditorUtility.SetDirty(material);
            return material;
        }

        // The URP particle shader, which unlike URP/Unlit declares a COLOR semantic in its vertex
        // Attributes.
        const string ParticleShaderName = "Universal Render Pipeline/Particles/Unlit";

        // The generated sky. Its properties are written every LateUpdate by
        // BlockiverseLightingCycleController, so the authored values here only matter before the
        // first frame -- but they are set to a plausible midday so the material never looks broken
        // in the editor's preview.
        static Material EnsureSkyMaterial()
        {
            Shader shader = Shader.Find("Blockiverse/Sky");

            if (shader == null)
                throw new InvalidOperationException("Blockiverse/Sky shader is missing; the generated sky cannot be built.");

            Material material = AssetDatabase.LoadAssetAtPath<Material>(BlockiverseProject.SkyMaterialPath);

            if (material == null)
            {
                material = new Material(shader) { name = Path.GetFileNameWithoutExtension(BlockiverseProject.SkyMaterialPath) };
                AssetDatabase.CreateAsset(material, BlockiverseProject.SkyMaterialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            // EVERY property the lighting controller writes is reset here, not just the ones that
            // look like configuration. The controller drives all of them every LateUpdate, and
            // anything left unreset is a channel through which a Play-mode session's end state can
            // reach the committed asset -- which is exactly how _CloudCoverage ended up at Clear
            // weather's 0.1 in the repository.
            material.SetColor("_ZenithColor", SkyGradientSolver.DayZenith);
            material.SetColor("_HorizonColor", SkyGradientSolver.DayHorizon);
            material.SetColor("_GroundColor", SkyGradientSolver.DayGround);
            material.SetColor("_SunColor", SkyGradientSolver.DaySunColor);
            material.SetColor("_CloudColor", SkyGradientSolver.DayCloudColor);
            material.SetFloat("_CloudCoverage", 0.0f);
            material.SetVector("_CloudScroll", Vector4.zero);
            material.SetVector("_SunDirection", new Vector4(0.0f, 1.0f, 0.0f, 0.0f));

            EditorUtility.SetDirty(material);
            return material;
        }

        static Material EnsureTransparentVfxParticleMaterial()
        {
            Material material = EnsureMaterial(
                BlockiverseProject.VfxParticleMaterialPath,
                new Color(1.0f, 1.0f, 1.0f, 0.72f),
                preferUnlit: true);

            // BlockiverseVfxPool writes each cue's tint into main.startColor, which lands in the
            // particle VERTEX COLOUR stream. URP/Unlit's vertex input declares only POSITION and
            // TEXCOORD0 -- there is no COLOR semantic -- so that tint has been dropped on the
            // floor for EVERY cue, not just lightning's. Dust, sparks, embers, rain splash and
            // snow have all been rendering as the material's flat white times their sprite.
            //
            // Reassigned explicitly because EnsureMaterial only picks a shader when it CREATES the
            // asset; an existing .mat keeps whatever shader it was authored with.
            Shader particleShader = Shader.Find(ParticleShaderName);
            if (particleShader != null && material.shader != particleShader)
                material.shader = particleShader;

            ConfigureTransparentUnlit(material, priority: 0);
            EditorUtility.SetDirty(material);
            return material;
        }

        // URP validates material queues from the surface and priority on
        // import. An opaque material with an explicit overlay queue falls
        // back to Geometry the next time the editor opens.
        static void ConfigureTransparentUnlit(Material material, int priority)
        {
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent + priority;
            SetMaterialFloatIfPresent(material, "_QueueOffset", priority);

            SetMaterialFloatIfPresent(material, "_Surface", 1.0f);
            SetMaterialFloatIfPresent(material, "_Blend", 0.0f);
            SetMaterialFloatIfPresent(material, "_AlphaClip", 0.0f);
            SetMaterialFloatIfPresent(material, "_SrcBlend", (float)BlendMode.SrcAlpha);
            SetMaterialFloatIfPresent(material, "_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            SetMaterialFloatIfPresent(material, "_SrcBlendAlpha", (float)BlendMode.One);
            SetMaterialFloatIfPresent(material, "_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            SetMaterialFloatIfPresent(material, "_ZWrite", 0.0f);

            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        }

        static Shader FindShader(bool preferUnlit)
        {
            string[] shaderNames = preferUnlit
                ? new[] { "Universal Render Pipeline/Unlit", "Unlit/Color", "Sprites/Default", "Standard" }
                : new[] { "Universal Render Pipeline/Lit", "Standard", "Sprites/Default" };

            foreach (string shaderName in shaderNames)
            {
                Shader shader = Shader.Find(shaderName);

                if (shader != null)
                    return shader;
            }

            throw new InvalidOperationException("Unable to find a built-in shader for Blockiverse material creation.");
        }

        static void SetMaterialColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            else if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            else
                material.color = color;
        }

        static void SetMaterialTexture(Material material, Texture texture)
        {
            if (material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", texture);

            if (material.HasProperty("_MainTex"))
                material.SetTexture("_MainTex", texture);
        }

        static void SetMaterialFloatIfPresent(Material material, string propertyName, float value)
        {
            if (material.HasProperty(propertyName))
                material.SetFloat(propertyName, value);
        }
    }
}
