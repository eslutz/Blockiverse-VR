using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Blockiverse.Editor
{
    // In-memory review fixture for a fresh Boot Play session. It never saves a scene or world.
    public static class CatalogSimulatorReview
    {
        public const string Evidence = "TestResults/Unity/Rollout/";
        static GameObject patch;
        static Material material;
        static Texture2D baseline;
        static readonly List<float> frameMs = new();
        static readonly List<int> draws = new();
        static string sampling;
        static int frame;
        static int warmup;

        static T Find<T>() where T : Object => Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);

        public static string Select(string id, bool left)
        {
            if (!EditorApplication.isPlaying) throw new System.InvalidOperationException("Enter Boot Play mode.");
            var sync = Find<MultiplayerSurvivalSync>();
            if (Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening)
                throw new System.InvalidOperationException("Use an offline simulator review session.");
            Find<BlockiverseMenuController>().EnterGameplay();
            var input = Find<BlockiverseInputRig>();
            if (input.TryGetComponent<BlockiverseSettingsPersistence>(out var persistence))
                persistence.enabled = false;
            input.SetPreviewHand(left ? BlockiverseControllerRole.Left : BlockiverseControllerRole.Right);
            sync.LocalInventory.SetSlot(0, ItemRegistry.Default.CreateItemStack(new ItemId(id)));
            sync.LocalInventory.SetSlot(1, new ItemStack(ItemId.RawRosycopper, 6));
            sync.LocalInventory.SetSlot(2, new ItemStack(ItemId.BranchwoodLog, 8));
            sync.SetSelectedHotbarSlot(0);
            return sync.LocalEquippedItemId;
        }

        public static string Panels(string panel)
        {
            var menu = Find<BlockiverseMenuController>();
            menu.EnterGameplay();
            var inventory = Find<MultiplayerSurvivalSync>().LocalInventory;
            if (panel == "inventory")
            {
                menu.OpenInventoryScreen();
                Find<InventoryScreenController>().Bind(inventory);
            }
            else if (panel == "crafting")
            {
                menu.OpenCraftingScreen();
                Find<CraftingScreenController>().Bind(CraftingRecipeBook.Default, inventory);
            }
            else Find<HotbarStripController>().BindForTest(inventory);
            return menu.Router.ActiveScreen.ScreenId;
        }

        public static string Foliage(bool original, bool sampleFrames = true)
        {
            if (!EditorApplication.isPlaying) throw new System.InvalidOperationException("Enter Boot Play mode.");
            if (patch == null)
            {
                var world = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 42);
                BlockId[] plants = { BlockRegistry.FrostFern, BlockRegistry.WildflowerCluster, BlockRegistry.MeadowTuft };
                for (int z = 0; z < 8; z++)
                for (int x = 0; x < 8; x++)
                    world.SetBlock(new BlockPosition(x, 0, z), plants[(x+z)%plants.Length], false);
                // This comparison swaps two Enhanced atlases. Grove geometry uses
                // palette coordinates that cannot sample either of those atlases.
                ChunkMeshBuilder.Build(world, BlockRegistry.Default, default, out _, out var data, grovePlants: false);
                var mesh = new Mesh();
                mesh.SetVertices(data.Vertices);
                mesh.SetTriangles(data.Triangles, 0);
                mesh.SetNormals(data.Normals);
                mesh.SetColors(data.Colors);
                mesh.SetUVs(0, data.Uvs);
                var camera = Camera.main.transform;
                patch = new GameObject("Catalog review foliage");
                patch.transform.rotation = Quaternion.Euler(0, camera.eulerAngles.y, 0);
                patch.transform.position = camera.position + patch.transform.rotation * new Vector3(-2.8f, -.78f, 1.45f);
                patch.transform.localScale = Vector3.one * .7f;
                patch.AddComponent<MeshFilter>().sharedMesh = mesh;
                material = BlockVisualAtlas.CreateCutoutMaterial(null, CurrentAtlas(), BlockTextureSetIds.Enhanced);
                patch.AddComponent<MeshRenderer>().sharedMaterial = material;
            }
            if (original && baseline == null)
            {
                // Copy the importer's actual mip and coverage settings by loading the baseline
                // as a temporary editor asset before Play, alongside the current atlas.
                baseline = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/CatalogReviewBaseline.png");
                if (!baseline) throw new FileNotFoundException("Import the baseline with the same texture settings first.");
            }
            var atlas = original ? baseline : CurrentAtlas();
            material.SetTexture("_BaseMap", atlas);
            if (!sampleFrames) return atlas.name;
            frameMs.Clear();
            draws.Clear();
            warmup = 30;
            sampling = original ? "Baseline" : "Enhanced";
            EditorApplication.update -= Sample;
            EditorApplication.update += Sample;
            return sampling;
        }

        static Texture2D CurrentAtlas() => AssetDatabase.LoadAssetAtPath<Texture2D>(
            BlockVisualAtlas.AtlasPathForTextureSet(BlockTextureSetIds.Enhanced));

        static void Sample()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Sample; return; }
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            if (warmup-- > 0) return;
            frameMs.Add(Time.unscaledDeltaTime * 1000);
            draws.Add(UnityStats.drawCalls);
            if (frameMs.Count < 180) return;
            EditorApplication.update -= Sample;
            Directory.CreateDirectory(Evidence);
            File.WriteAllLines(Evidence + sampling + "Frames.csv",
                new[] { "frame_ms,draw_calls" }.Concat(frameMs.Select((ms, i) =>
                    System.FormattableString.Invariant($"{ms:F3},{draws[i]}"))));
        }

    }
}
