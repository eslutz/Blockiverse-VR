using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    // Collision is prepared on worker threads while the game goes on changing the same chunks.
    public sealed class TerrainBakingPlayModeTests
    {
        const int Side = 64;
        readonly List<Object> made = new();
        VoxelWorld world;
        VoxelWorldRenderer terrain;
        int[,] top;

        T Make<T>(T item) where T : Object { made.Add(item); return item; }

        [TearDown]
        public void CleanUp()
        {
            for (int i = made.Count - 1; i >= 0; i--) if (made[i] != null) Object.DestroyImmediate(made[i]);
            made.Clear();
        }

        void Build(Transform viewer = null)
        {
            world = new VoxelWorld(new WorldBounds(Side, 32, Side), 16, 5);
            top = new int[Side, Side];
            for (int x = 0; x < Side; x++)
            for (int z = 0; z < Side; z++)
            {
                top[x, z] = 3 + (x * 7 + z * 13 + x * z) % 9;
                for (int y = 0; y <= top[x, z]; y++) world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, false);
            }
            Configure(viewer, true);
        }

        void Configure(Transform viewer, bool defer)
        {
            var atlas = Make(new Texture2D(BlockVisualAtlas.AtlasWidthPixels, BlockVisualAtlas.AtlasHeightPixels,
                TextureFormat.RGBA32, false) { name = BlockVisualAtlas.AuthoredAtlasName });
            var material = Make(new Material(Shader.Find("Sprites/Default")) { mainTexture = atlas });
            var root = Make(new GameObject("Terrain"));
            terrain = BlockiversePlayModeSceneTestUtility.AddTestRenderer(root);
            terrain.Configure(world, BlockRegistry.Default, material, -1, deferInitialRebuild: defer, localViewer: viewer);
        }

        bool Pending => terrain.PendingVisualRebuildCount + terrain.PendingColliderRebuildCount > 0;

        [UnityTest]
        public IEnumerator ASharedChunkRecooksOnlyChangedShapesAndKeepsPendingChanges()
        {
            world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 5);
            var water = new BlockPosition(4, 4, 4);
            var grass = new BlockPosition(10, 4, 4);
            var dig = new BlockPosition(4, 4, 11);
            for (int x = 2; x <= 13; ++x)
            for (int z = 2; z <= 13; ++z)
                world.SetBlock(new BlockPosition(x, 3, z), BlockRegistry.Graystone, false);
            world.SetBlock(water, BlockRegistry.Freshwater, false);
            world.SetBlock(grass, BlockRegistry.Reedgrass, false);
            world.SetBlock(dig, BlockRegistry.Graystone, false);
            Configure(null, false);
            var colliders = terrain.GetComponentsInChildren<MeshCollider>();
            var fluid = colliders.Single(c => c.name == "Fluid");
            var plants = colliders.Single(c => c.name == "Foliage");
            static bool Hit(MeshCollider target, BlockPosition p) =>
                target.Raycast(new Ray(new Vector3(p.X + .5f, 10, p.Z + .5f), Vector3.down), out _, 12);
            Physics.SyncTransforms();
            Assert.That(Hit(fluid, water) && Hit(plants, grass), Is.True);
            int before = terrain.CookedColliders;
            world.SetBlock(dig, BlockRegistry.Air);
            for (int i = 0; Pending && i < 50; ++i) yield return null;
            Assert.That(Pending, Is.False);
            Assert.That(terrain.CookedColliders - before, Is.EqualTo(1), "Only the ground changed.");
            Assert.That(Hit(fluid, water) && Hit(plants, grass), Is.True);

            // The fluid shape can stay identical while both material channels
            // need an update. Compare with a clean build of the new family.
            var freshMedium = fluid.sharedMesh.uv2;
            before = terrain.CookedColliders;
            world.SetBlock(water, BlockRegistry.Brine);
            for (int i = 0; Pending && i < 50; ++i) yield return null;
            Assert.That(Pending, Is.False);
            ChunkMeshBuilder.Build(world, BlockRegistry.Default, new ChunkCoordinate(0, 0, 0), out var brine);
            Assert.That(fluid.sharedMesh.uv2, Is.Not.EqualTo(freshMedium));
            Assert.That(fluid.sharedMesh.uv2, Is.EqualTo(brine.FluidVertexData));
            Assert.That(fluid.sharedMesh.uv, Is.EqualTo(brine.Uvs));
            Assert.That(terrain.CookedColliders - before, Is.EqualTo(1));
            Assert.That(Hit(fluid, water) && Hit(plants, grass), Is.True);

            // Each replacement has the same vertex and index counts. Pause
            // publication and issue a second edit while both targets are stale.
            int budget = terrain.ColliderRebuildBudget;
            terrain.ColliderRebuildBudget = 0;
            var newWater = new BlockPosition(water.X + 1, water.Y, water.Z);
            var newGrass = new BlockPosition(grass.X + 1, grass.Y, grass.Z);
            world.SetBlock(water, BlockRegistry.Air);
            world.SetBlock(newWater, BlockRegistry.Brine);
            world.SetBlock(grass, BlockRegistry.Air);
            world.SetBlock(newGrass, BlockRegistry.Reedgrass);
            for (int i = 0; terrain.PendingVisualRebuildCount != 0 && i < 50; ++i) yield return null;
            Assert.That(terrain.PendingVisualRebuildCount, Is.Zero);
            Assert.That(terrain.PendingColliderRebuildCount, Is.EqualTo(3));
            world.SetBlock(dig, BlockRegistry.Graystone);
            for (int i = 0; terrain.PendingVisualRebuildCount != 0 && i < 50; ++i) yield return null;
            Assert.That(terrain.PendingColliderRebuildCount, Is.EqualTo(3));
            terrain.ColliderRebuildBudget = budget;
            for (int i = 0; Pending && i < 50; ++i) yield return null;
            Assert.That(Pending, Is.False);
            Assert.That(Hit(fluid, water) || Hit(plants, grass), Is.False);
            Assert.That(Hit(fluid, newWater) && Hit(plants, newGrass), Is.True);
        }

        // Where a ray from above lands in every column.
        void AssertSolid(string when)
        {
            Physics.SyncTransforms();
            for (int x = 0; x < Side; x++)
            for (int z = 0; z < Side; z++)
            {
                // Other suites may leave scene objects behind. Only this terrain counts.
                float found = float.MinValue;
                foreach (var at in Physics.RaycastAll(new Vector3(x + .5f, 31, z + .5f), Vector3.down, 40))
                    if (at.collider.transform.IsChildOf(terrain.transform)) found = Mathf.Max(found, at.point.y);
                if (Mathf.Abs(found - (top[x, z] + 1)) > .01f)
                    Assert.Fail($"{when}: column {x},{z} should end at {top[x, z] + 1}, found {found}");
            }
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator CollisionBakedInTheBackgroundMatchesTheBlocks()
        {
            Build();
            int seen = 0;
            for (int frame = 0; Pending && frame < 1000; frame++)
            {
                yield return null;
                seen = Mathf.Max(seen, terrain.BakingColliderCount);
                Assert.That(terrain.BakingColliderCount, Is.LessThanOrEqualTo(2), "Workers are shared with rendering.");
            }
            Assert.That(seen, Is.GreaterThan(0), "Nothing was prepared in the background.");
            Assert.That(Pending, Is.False);
            AssertSolid("After loading");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator AChunkChangedWhileItBakesEndsWithItsNewestShape()
        {
            Build();
            terrain.VisualRebuildBudget = 64;
            int changedInFlight = 0;
            for (int round = 0; round < 60; round++)
            {
                int x = round * 11 % Side, z = round * 5 % Side;
                world.SetBlock(new BlockPosition(x, top[x, z]--, z), BlockRegistry.Air);
                yield return null;
                if (terrain.BakingColliderCount == 0) continue;
                // Change every chunk, so also the ones on a worker, and rebuild them right now.
                for (int cx = 8; cx < Side; cx += 16)
                for (int cz = 8; cz < Side; cz += 16)
                    if (top[cx, cz] < 20) world.SetBlock(new BlockPosition(cx, ++top[cx, cz], cz), BlockRegistry.Graystone);
                int before = terrain.BakingColliderCount;
                terrain.RebuildDirty();
                if (before > 0) changedInFlight++;
            }
            Assert.That(changedInFlight, Is.GreaterThan(5), "Setup: changes must meet running bakes.");
            for (int frame = 0; Pending && frame < 1000; frame++) yield return null;
            AssertSolid("After changing chunks in flight");
        }

        // A worker reads the mesh, so it may not be refilled underneath it. The final shape would
        // come out right either way, so look at the bakes themselves.
        [UnityTest]
        [Timeout(60000)]
        public IEnumerator AMeshIsTakenBackFromTheWorkerBeforeItChanges()
        {
            Build();
            for (int frame = 0; Pending && frame < 1000; frame++) yield return null;
            // A frame that spent its time on meshes starts no bake, so try until one runs.
            for (int frame = 0; terrain.BakingColliderCount == 0 && frame < 200; frame++)
            {
                if (!Pending) world.SetBlock(new BlockPosition(24, top[24, 24] += top[24, 24] < 28 ? 1 : 0, 24),
                    top[24, 24] % 2 == 0 ? BlockRegistry.Graystone : BlockRegistry.PaleSand);
                yield return null;
            }
            Assert.That(terrain.BakingColliderCount, Is.GreaterThan(0), "Setup: a bake must be running.");
            // Start and publish nothing from here on.
            int budget = terrain.ColliderRebuildBudget;
            terrain.ColliderRebuildBudget = 0;
            for (int cx = 8; cx < Side; cx += 16)
            for (int cz = 8; cz < Side; cz += 16) world.SetBlock(new BlockPosition(cx, ++top[cx, cz], cz), BlockRegistry.Graystone);
            for (int frame = 0; terrain.PendingVisualRebuildCount > 0 && frame < 100; frame++) yield return null;
            Assert.That(terrain.BakingColliderCount, Is.Zero, "Every chunk was refilled, so no bake may still hold one.");
            terrain.ColliderRebuildBudget = budget;
            for (int frame = 0; Pending && frame < 1000; frame++) yield return null;
            AssertSolid("After the taken-back bakes were made again");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator ALandingIsSolidAlthoughItsGroundIsStillOnAWorker()
        {
            var rig = Make(new GameObject("Rig")).AddComponent<BlockiversePlayerRigAnchor>();
            var head = new GameObject("Head").transform;
            head.SetParent(rig.transform, false);
            rig.transform.position = new Vector3(8, 20, 8);
            Build(head);
            for (int frame = 0; Pending && frame < 1000; frame++) yield return null;
            int caught = 0;
            for (int round = 0; round < 20; round++)
            {
                // Hold the actual landing surface until its visuals are ready.
                // Neighbouring lighting no longer queues unrelated collision jobs.
                int budget = terrain.ColliderRebuildBudget;
                terrain.ColliderRebuildBudget = 0;
                world.SetBlock(new BlockPosition(20, ++top[20, 20], 20), BlockRegistry.Graystone);
                for (int frame = 0; terrain.PendingVisualRebuildCount > 0 && frame < 50; frame++) yield return null;
                Assert.That(terrain.PendingVisualRebuildCount, Is.Zero);
                Assert.That(terrain.PendingColliderRebuildCount, Is.Positive);
                yield return null;
                terrain.ColliderRebuildBudget = budget;
                terrain.ProcessPendingColliderRebuilds(budget);
                if (terrain.BakingColliderCount > 0) caught++;
                rig.NotifyRelocation();
                AssertSolid("Right after landing");
                for (int frame = 0; Pending && frame < 100; frame++) yield return null;
                if (top[20, 20] > 26) break;
            }
            Assert.That(caught, Is.GreaterThan(3), "Setup: the landing must meet running bakes.");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator PausedPublicationReleasesFinishedBakeHandles() => PauseDuringBake(false);

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator DisabledRendererReturnsBakeHandlesBeforeResume() => PauseDuringBake(true);

        IEnumerator PauseDuringBake(bool disable)
        {
            Build();
            int budget = terrain.ColliderRebuildBudget;
            terrain.ColliderRebuildBudget = 0;
            for (int frame = 0; terrain.PendingVisualRebuildCount > 0 && frame < 500; frame++)
                yield return null;
            Assert.That(terrain.PendingVisualRebuildCount, Is.Zero);
            terrain.ColliderRebuildBudget = budget;
            for (int frame = 0; terrain.BakingColliderCount == 0 && frame < 100; frame++)
                yield return null;
            Assert.That(terrain.BakingColliderCount, Is.Positive, "Expected an outstanding collision bake.");
            int pending = terrain.PendingColliderRebuildCount, cooked = terrain.CookedColliders;
            if (disable) terrain.enabled = false;
            else terrain.ColliderRebuildBudget = 0;

            // Leave colliders unpublished past the temporary allocator's four-frame limit.
            for (int frame = 0; frame < 60 && (frame < 8 || terrain.BakingColliderCount != 0); frame++)
                yield return null;
            Assert.That(terrain.BakingColliderCount, Is.Zero, "Paused publication retained worker handles.");
            Assert.That(terrain.PendingColliderRebuildCount, Is.EqualTo(pending));
            Assert.That(terrain.CookedColliders, Is.EqualTo(cooked), "Publication must respect the pause.");

            terrain.ColliderRebuildBudget = budget;
            terrain.enabled = true;
            for (int frame = 0; Pending && frame < 500; frame++) yield return null;
            Assert.That(Pending, Is.False);
            AssertSolid("After resuming publication");
        }

        [UnityTest]
        [Timeout(60000)]
        public IEnumerator RemovingTheWorldWhileItBakesIsSafe()
        {
            Build();
            for (int frame = 0; terrain.BakingColliderCount == 0 && frame < 200; frame++) yield return null;
            Assert.That(terrain.BakingColliderCount, Is.GreaterThan(0));
            Object.Destroy(terrain.gameObject);
            yield return null;
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }

        struct BakeJob : IJob
        {
            public EntityId Mesh;
            public MeshColliderCookingOptions Options;
            public void Execute() => Physics.BakeMesh(Mesh, false, Options);
        }

        // The gain rests on Unity reusing the prepared result. If it did not, everything above would
        // still pass, with the cost back on the main thread.
        [Test]
        public void HandingOverAPreparedMeshIsCheap()
        {
            const MeshColliderCookingOptions options = MeshColliderCookingOptions.UseFastMidphase |
                MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.CookForFasterSimulation;
            var mesh = Make(new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 });
            var collider = Make(new GameObject("Collider")).AddComponent<MeshCollider>();
            collider.cookingOptions = options;
            var prepared = new List<double>();
            var direct = new List<double>();
            for (int round = 0; round < 12; round++)
            {
                Fill(mesh, round);
                bool ahead = round % 2 == 0;
                if (ahead) new BakeJob { Mesh = mesh.GetEntityId(), Options = options }.Schedule().Complete();
                var watch = Stopwatch.StartNew();
                collider.sharedMesh = null;
                collider.sharedMesh = mesh;
                (ahead ? prepared : direct).Add(watch.Elapsed.TotalMilliseconds);
                Physics.SyncTransforms();
                Assert.That(Physics.Raycast(new Vector3(20.3f, 50, 20.3f), Vector3.down, out var hit, 100), Is.True);
                Assert.That(hit.point.y, Is.EqualTo(round).Within(.01f), "The collider must have the newest shape.");
            }
            double a = prepared.OrderBy(v => v).ElementAt(3), b = direct.OrderBy(v => v).ElementAt(3);
            TestContext.WriteLine($"prepared {a:F3} ms, direct {b:F3} ms");
            Assert.That(a, Is.LessThan(b / 3));
        }

        static void Fill(Mesh mesh, float height)
        {
            const int n = 100;
            var points = new List<Vector3>();
            var triangles = new List<int>();
            for (int x = 0; x <= n; x++)
            for (int z = 0; z <= n; z++) points.Add(new Vector3(x, x == 20 || x == 21 ? height : height + (x + z) % 3 * .1f, z));
            for (int x = 0; x < n; x++)
            for (int z = 0; z < n; z++)
            {
                int v = x * (n + 1) + z;
                triangles.AddRange(new[] { v, v + 1, v + n + 2, v, v + n + 2, v + n + 1 });
            }
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetTriangles(triangles, 0);
        }
    }
}
