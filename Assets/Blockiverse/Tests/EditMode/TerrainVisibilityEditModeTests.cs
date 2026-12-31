using System.Collections.Generic;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Tests.EditMode
{
    // The renderer side of ChunkSightlines: what is hidden, when it comes back, and what stays.
    public sealed class TerrainVisibilityEditModeTests
    {
        static readonly ChunkCoordinate Cave = new(3, 0, 1);
        static readonly Vector3 Above = new(8, 40, 24);
        readonly List<Object> made = new();
        VoxelWorld world;
        VoxelWorldRenderer terrain;
        Transform head;

        [SetUp]
        public void BuildACaveUnderRock()
        {
            world = new VoxelWorld(new WorldBounds(80, 64, 48), 16, 6401);
            Fill(new Vector3Int(0, 0, 0), new Vector3Int(79, 31, 47), BlockRegistry.Graystone);
            Fill(new Vector3Int(50, 4, 18), new Vector3Int(60, 10, 28), BlockRegistry.Air);
            Fill(new Vector3Int(50, 4, 18), new Vector3Int(60, 4, 28), BlockRegistry.Freshwater);
            world.SetBlock(new BlockPosition(55, 5, 28), BlockRegistry.ClearpaneGlass);
            head = Make(new GameObject("Head")).transform;
            head.position = Above;
            var root = Make(new GameObject("Terrain"));
            terrain = root.AddComponent<VoxelWorldRenderer>();
            terrain.Configure(world, BlockRegistry.Default, Atlas(), -1, localViewer: head);
        }

        [TearDown]
        public void CleanUp()
        {
            for (int i = made.Count - 1; i >= 0; i--) if (made[i] != null) Object.DestroyImmediate(made[i]);
            made.Clear();
        }

        [Test]
        public void AHiddenCaveKeepsItsShadowAndCollisionAndReturnsWhenDugOpen()
        {
            terrain.UpdateVisibility();
            Assert.That(terrain.IsHidden(Cave), Is.True);
            Assert.That(terrain.IsHidden(new ChunkCoordinate(3, 1, 1)), Is.False, "The surface is in view.");
            var chunk = Chunk(Cave);
            Assert.That(Surface(chunk).shadowCastingMode, Is.EqualTo(ShadowCastingMode.ShadowsOnly));
            Assert.That(chunk.Find("Fluid").GetComponent<MeshRenderer>().forceRenderingOff, Is.True);
            Assert.That(chunk.gameObject.activeInHierarchy, Is.True);
            Assert.That(chunk.GetComponentsInChildren<MeshCollider>().All(c => c.enabled && c.sharedMesh != null), Is.True);

            Fill(new Vector3Int(55, 11, 20), new Vector3Int(55, 31, 20), BlockRegistry.Air);
            while (terrain.PendingVisualRebuildCount > 0) terrain.RebuildDirty();
            terrain.UpdateVisibility();
            Assert.That(terrain.IsHidden(Cave), Is.False, "Must not wait for the settle interval.");
            AssertShown(Chunk(Cave));
        }

        [Test]
        public void MovingTheHeadUpdatesTheSameFrame()
        {
            terrain.UpdateVisibility();
            head.position = new Vector3(55, 8, 24);
            terrain.UpdateVisibility();
            Assert.That(terrain.IsHidden(Cave), Is.False);
            AssertShown(Chunk(Cave));
            head.position = Above;
            terrain.UpdateVisibility();
            Assert.That(terrain.IsHidden(Cave), Is.True);
        }

        [Test]
        public void ARebuiltHiddenChunkStaysHiddenIncludingNewRenderers()
        {
            terrain.UpdateVisibility();
            world.SetBlock(new BlockPosition(52, 5, 20), BlockRegistry.Graystone);
            world.SetBlock(new BlockPosition(53, 11, 20), BlockRegistry.MeadowTuft);
            while (terrain.PendingVisualRebuildCount > 0) terrain.RebuildDirty();
            terrain.UpdateVisibility();
            Assert.That(terrain.IsHidden(Cave), Is.True);
            foreach (var renderer in Chunk(Cave).GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled))
                Assert.That(renderer.forceRenderingOff || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly, Is.True, renderer.name);
        }

        [Test]
        public void WithoutALocalViewerNothingIsHidden()
        {
            terrain.Configure(world, BlockRegistry.Default, Atlas(), -1);
            terrain.UpdateVisibility();
            Assert.That(terrain.IsHidden(Cave), Is.False);
            AssertShown(Chunk(Cave));
        }

        static void AssertShown(Transform chunk)
        {
            Assert.That(Surface(chunk).shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
            Assert.That(chunk.GetComponentsInChildren<MeshRenderer>().Any(r => r.forceRenderingOff), Is.False);
        }

        static MeshRenderer Surface(Transform chunk) => chunk.GetComponentsInChildren<MeshRenderer>()
            .Single(r => r.enabled && r.name != "Fluid" && r.name != "Foliage");

        Transform Chunk(ChunkCoordinate at) => terrain.transform.Find($"Chunk {at.X},{at.Y},{at.Z}");

        void Fill(Vector3Int from, Vector3Int to, BlockId block)
        {
            for (int y = from.y; y <= to.y; y++)
            for (int z = from.z; z <= to.z; z++)
            for (int x = from.x; x <= to.x; x++)
                world.SetBlock(new BlockPosition(x, y, z), block);
        }

        Material Atlas()
        {
            var atlas = Make(new Texture2D(BlockVisualAtlas.AtlasWidthPixels, BlockVisualAtlas.AtlasHeightPixels, TextureFormat.RGBA32, false));
            atlas.name = BlockVisualAtlas.AuthoredAtlasName;
            var material = Make(new Material(Shader.Find("Blockiverse/Voxel Lit")));
            material.SetTexture("_BaseMap", atlas);
            return material;
        }

        T Make<T>(T item) where T : Object
        {
            made.Add(item);
            return item;
        }
    }
}
