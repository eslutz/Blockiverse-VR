using System.Collections.Generic;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    // Terrain far from the player skips collision and repeated edge rebuilds. Nothing the player can
    // touch or see up close may differ from doing all of it.
    public sealed class TerrainStreamingWorkEditModeTests
    {
        const int Seed = 6401;
        static readonly BlockRegistry Registry = BlockRegistry.Default;
        readonly List<Object> made = new();
        VoxelWorld world;
        VoxelSkyLightMap sky;
        VoxelEmitterIndex emitters;
        VoxelWorldRenderer terrain;
        BlockiversePlayerRigAnchor rig;

        [TearDown]
        public void CleanUp()
        {
            for (int i = made.Count - 1; i >= 0; i--) if (made[i] != null) Object.DestroyImmediate(made[i]);
            made.Clear();
        }

        T Make<T>(T item) where T : Object { made.Add(item); return item; }

        void Configure(VoxelWorld next, Vector3 head, bool deferred = false)
        {
            world = next;
            sky = new VoxelSkyLightMap(world, Registry);
            emitters = new VoxelEmitterIndex(world, Registry);
            rig = Make(new GameObject("Rig")).AddComponent<BlockiversePlayerRigAnchor>();
            var camera = new GameObject("Head").transform;
            camera.SetParent(rig.transform, false);
            rig.transform.position = head;
            var atlas = Make(new Texture2D(BlockVisualAtlas.AtlasWidthPixels, BlockVisualAtlas.AtlasHeightPixels,
                TextureFormat.RGBA32, false) { name = BlockVisualAtlas.AuthoredAtlasName });
            var material = Make(new Material(Shader.Find("Sprites/Default")) { mainTexture = atlas });
            terrain = Make(new GameObject("Terrain")).AddComponent<VoxelWorldRenderer>();
            terrain.Configure(world, Registry, material, -1, deferInitialRebuild: deferred, sharedSkyLight: sky,
                sharedEmitters: emitters, localViewer: camera);
        }

        void Drain()
        {
            while (terrain.PendingVisualRebuildCount + terrain.PendingColliderRebuildCount > 0)
            {
                terrain.RebuildDirty();
                terrain.ProcessPendingColliderRebuilds(64);
            }
        }

        GameObject Chunk(ChunkCoordinate c)
        {
            var found = terrain.transform.Find($"Chunk {c.X},{c.Y},{c.Z}");
            return found != null ? found.gameObject : null;
        }

        // What a ray or a foot meets, rather than which mesh is assigned.
        bool Touches(int x, int y, int z)
        {
            Physics.SyncTransforms();
            return Physics.Raycast(new Vector3(x + .5f, y + 1.5f, z + .5f), Vector3.down, out var hit, 1f) &&
                Mathf.Abs(hit.point.y - (y + 1)) < .01f;
        }

        void Strip()
        {
            var strip = new VoxelWorld(new WorldBounds(320, 32, 16), 16, 5);
            Configure(strip, new Vector3(8, 17, 8));
            for (int x = 0; x < 320; x++) strip.SetBlock(new BlockPosition(x, 15, 8), BlockRegistry.Graystone);
            for (int x = 8; x < 320; x += 16)
            {
                strip.SetBlock(new BlockPosition(x, 16, 8), BlockRegistry.Reedgrass);
                strip.SetBlock(new BlockPosition(x, 15, 10), BlockRegistry.Freshwater);
            }
            Drain();
        }

        [Test]
        public void WalkingNeverReachesGroundThatIsNotSolid()
        {
            Strip();
            Assert.That(terrain.IsCollisionDeferred(new ChunkCoordinate(12, 0, 0)), Is.True, "Nobody is near.");
            Assert.That(Touches(200, 15, 8), Is.False);
            for (int x = 8; x < 312; x += 4)
            {
                rig.transform.position = new Vector3(x, 17, 8);
                terrain.ProcessPendingColliderRebuilds(4);
                for (int reach = -42; reach <= 42; reach += 6)
                {
                    int at = x + reach;
                    if (at >= 0 && at < 320) Assert.That(Touches(at, 15, 8), Is.True, $"At {x}, looking at {at}.");
                }
            }
            var visited = Chunk(new ChunkCoordinate(12, 0, 0)).GetComponentsInChildren<MeshCollider>();
            Assert.That(visited, Has.Length.EqualTo(2));
            Assert.That(visited.All(c => c.sharedMesh != null), Is.True, "Water is a target too.");
            Assert.That(Chunk(new ChunkCoordinate(12, 1, 0)).GetComponentsInChildren<MeshCollider>().Any(c => c.sharedMesh != null),
                Is.True, "So are plants.");
        }

        [Test]
        public void ALandingFarAwayIsSolidBeforeAnythingCanFall()
        {
            Strip();
            rig.transform.position = new Vector3(280, 17, 8);
            rig.NotifyRelocation();
            Assert.That(Touches(280, 15, 8), Is.True);
            Assert.That(Touches(264, 15, 8) && Touches(300, 15, 8), Is.True);
        }

        [Test]
        public void ALandingAreaIsSolidBeforeThePlayerArrives()
        {
            Strip();
            terrain.RebuildSpawnRegion(new BlockPosition(280, 16, 8));
            Assert.That(Touches(280, 15, 8), Is.True);
            Assert.That(terrain.IsCollisionDeferred(new ChunkCoordinate(12, 0, 0)), Is.True, "The rest still waits.");
        }

        [Test]
        public void AFarEditIsSolidInItsNewShapeOnArrival()
        {
            Strip();
            world.SetBlock(new BlockPosition(200, 15, 8), BlockRegistry.Air);
            world.SetBlock(new BlockPosition(201, 16, 8), BlockRegistry.Graystone);
            Drain();
            rig.transform.position = new Vector3(203, 17, 8);
            rig.NotifyRelocation();
            Assert.That(Touches(201, 16, 8), Is.True);
            Assert.That(Touches(200, 15, 8), Is.False, "The dug block may not leave collision behind.");
        }

        void Load(int x, int z)
        {
            streamer.LoadNow(x, z);
        }

        FrontierStreamer streamer;

        void Stream(Vector3 head)
        {
            Configure(new VoxelWorld(new WorldBounds(64, 128, 64), 16, Seed), head, deferred: true);
            streamer = new FrontierStreamer(world, Seed);
            streamer.ColumnLoaded += (x, z) =>
            {
                sky.LoadColumn(x, z);
                // A lamp near one corner reaches two columns out.
                if ((x * 3 + z) % 4 == 0)
                    world.SetBlock(new BlockPosition(x * 16 + 1, new FrontierGenerator(Seed, 128).SurfaceY(x * 16 + 1, z * 16 + 1) + 1, z * 16 + 1),
                        BlockRegistry.LumenLamp, false);
                emitters.LoadColumn(x, z);
                terrain.FrontierColumnLoaded(x, z);
            };
            streamer.ColumnUnloaded += (x, z) =>
            {
                terrain.FrontierColumnUnloaded(x, z);
                emitters.UnloadColumn(x, z);
                sky.UnloadColumn(x, z);
            };
        }

        void AssertExact(int cx, int cz)
        {
            for (int y = 0; y < 8; y++)
            {
                var c = new ChunkCoordinate(cx, y, cz);
                var data = ChunkMeshBuilder.Build(world, Registry, c, out var fluid, out var plants, sky, emitters);
                Same(c, "", data);
                Same(c, "Fluid", fluid);
                Same(c, "Foliage", plants);
            }
        }

        void Same(ChunkCoordinate c, string child, ChunkMeshData want)
        {
            var chunk = Chunk(c);
            var part = chunk == null ? null : child == "" ? chunk.transform : chunk.transform.Find(child);
            var mesh = part == null ? null : part.GetComponent<MeshFilter>().sharedMesh;
            string where = $"{c} {child}";
            if (want.Vertices.Count == 0)
            {
                Assert.That(mesh == null || mesh.vertexCount == 0, Is.True, where);
                return;
            }
            Assert.That(mesh, Is.Not.Null, where);
            Assert.That(mesh.vertices.SequenceEqual(want.Vertices), Is.True, where + " shape");
            Assert.That(mesh.colors.Zip(want.Colors, (a, b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) +
                Mathf.Abs(a.b - b.b) + Mathf.Abs(a.a - b.a) < .02f).All(ok => ok), Is.True, where + " light");
        }

        [Test]
        public void FarColumnsEndWithTheSameMeshesFromFewerRebuilds()
        {
            // The viewer is far to the west. Load a block of columns as walking would, nearest first.
            Stream(new Vector3(-400, 90, 40));
            Drain();
            int before = terrain.RebuiltChunks;
            for (int x = 4; x < 11; x++)
            for (int z = -1; z < 6; z++)
            {
                Load(x, z);
                Drain();
            }
            int rebuilt = terrain.RebuiltChunks - before;
            TestContext.WriteLine($"{rebuilt} rebuilds for 49 columns, {terrain.WaitingSeamCount} still waiting");
            Assert.That(rebuilt, Is.LessThan(49 * 8 * 2 + 1), "Once on arrival and at most once more.");
            for (int x = 6; x < 9; x++)
            for (int z = 1; z < 4; z++) AssertExact(x, z);

            // Come close. Everything near has to be exact, also where nothing more will load.
            rig.transform.position = new Vector3(7 * 16, 100, 2 * 16);
            terrain.ProcessPendingColliderRebuilds(0);
            Drain();
            for (int x = 4; x < 11; x++)
            for (int z = -1; z < 6; z++) AssertExact(x, z);
        }

        [Test]
        public void ReleasingColumnsBehindThePlayerRebuildsOnlyWhatCanBeSeen()
        {
            Stream(new Vector3(-400, 90, 40));
            for (int x = 4; x < 9; x++)
            for (int z = -1; z < 6; z++) Load(x, z);
            Drain();
            int before = terrain.RebuiltChunks;
            for (int z = -1; z < 6; z++) Unload(8, z);
            Drain();
            Assert.That(terrain.RebuiltChunks, Is.EqualTo(before), "Their neighbours' open sides face away.");

            // From the far side the same neighbours show those sides.
            rig.transform.position = new Vector3(40 * 16, 90, 40);
            terrain.ProcessPendingColliderRebuilds(0);
            Drain();
            Assert.That(terrain.RebuiltChunks, Is.GreaterThan(before));
            for (int z = 0; z < 5; z++) AssertExact(7, z);

            // Walking back brings the column again.
            for (int z = -1; z < 6; z++) Load(8, z);
            rig.transform.position = new Vector3(7 * 16, 100, 2 * 16);
            terrain.ProcessPendingColliderRebuilds(0);
            Drain();
            for (int x = 6; x < 9; x++)
            for (int z = 0; z < 5; z++) AssertExact(x, z);
        }

        void Unload(int x, int z)
        {
            world.UnloadFrontierColumn(x, z);
            terrain.FrontierColumnUnloaded(x, z);
            emitters.UnloadColumn(x, z);
            sky.UnloadColumn(x, z);
        }
    }
}
