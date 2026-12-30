using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    // Surfaces are worked out on worker threads while the game goes on changing the same chunks.
    public sealed class TerrainMeshingPlayModeTests
    {
        const int Width = 192, Depth = 64, Ground = 13;
        static readonly BlockRegistry Registry = BlockRegistry.Default;
        readonly List<Object> made = new();
        VoxelWorld world;
        VoxelWorldRenderer terrain;
        BlockiversePlayerRigAnchor rig;

        T Make<T>(T item) where T : Object { made.Add(item); return item; }

        [TearDown]
        public void CleanUp()
        {
            for (int i = made.Count - 1; i >= 0; i--) if (made[i] != null) Object.DestroyImmediate(made[i]);
            made.Clear();
        }

        // Hills across a chunk border in height, with trees, grass, a pond and lamps. The player is at
        // the west end, so most of it is far away.
        void Build(bool spawn = true)
        {
            world = new VoxelWorld(new WorldBounds(Width, 48, Depth), 16, 5);
            for (int x = 0; x < Width; x++)
            for (int z = 0; z < Depth; z++)
            {
                int top = Ground + (x * 5 + z * 3) % 7 / 2;
                for (int y = 0; y <= top; y++) world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, false);
                if (x % 9 == 4 && z % 11 == 5)
                {
                    for (int y = top + 1; y < top + 7; y++) world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.BranchwoodLog, false);
                    for (int dx = -2; dx <= 2; dx++)
                    for (int dz = -2; dz <= 2; dz++)
                    for (int y = top + 7; y < top + 10; y++)
                        if (x + dx < Width && z + dz >= 0 && z + dz < Depth) world.SetBlock(new BlockPosition(x + dx, y, z + dz), BlockRegistry.Leafmoss, false);
                }
                else if (x % 13 == 2 && z % 5 == 1) world.SetBlock(new BlockPosition(x, top + 1, z), BlockRegistry.LumenLamp, false);
                else if (x / 8 % 5 == 3) world.SetBlock(new BlockPosition(x, top, z), BlockRegistry.Freshwater, false);
                else if ((x + z) % 3 == 0) world.SetBlock(new BlockPosition(x, top + 1, z), BlockRegistry.Reedgrass, false);
            }
            rig = Make(new GameObject("Rig")).AddComponent<BlockiversePlayerRigAnchor>();
            var head = new GameObject("Head").transform;
            head.SetParent(rig.transform, false);
            rig.transform.position = new Vector3(8, 20, 32);
            var atlas = Make(new Texture2D(BlockVisualAtlas.AtlasWidthPixels, BlockVisualAtlas.AtlasHeightPixels,
                TextureFormat.RGBA32, false) { name = BlockVisualAtlas.AuthoredAtlasName });
            var material = Make(new Material(Shader.Find("Sprites/Default")) { mainTexture = atlas });
            terrain = BlockiversePlayModeSceneTestUtility.AddTestRenderer(Make(new GameObject("Terrain")));
            terrain.Configure(world, Registry, material, -1, deferInitialRebuild: true, localViewer: head);
            if (spawn) terrain.RebuildSpawnRegion(new BlockPosition(8, 20, 32));
        }

        bool Pending => terrain.PendingVisualRebuildCount + terrain.PendingColliderRebuildCount > 0;

        IEnumerator Settle()
        {
            for (int frame = 0; Pending && frame < 3000; frame++) yield return null;
            Assert.That(Pending, Is.False, "Terrain never finished.");
        }

        GameObject Chunk(ChunkCoordinate c)
        {
            var found = terrain.transform.Find($"Chunk {c.X},{c.Y},{c.Z}");
            return found != null ? found.gameObject : null;
        }

        IEnumerable<ChunkCoordinate> Chunks()
        {
            for (int y = 0; y < 3; y++)
            for (int z = 0; z < Depth / 16; z++)
            for (int x = 0; x < Width / 16; x++) yield return new ChunkCoordinate(x, y, z);
        }

        // Against a fresh look at the blocks as they are now.
        void AssertCurrent(string when)
        {
            var sky = new VoxelSkyLightMap(world, Registry);
            var emitters = new VoxelEmitterIndex(world, Registry);
            foreach (var c in Chunks())
            {
                var data = ChunkMeshBuilder.Build(world, Registry, c, out var fluid, out var plants, sky, emitters);
                Same(c, "", data, when);
                Same(c, "Fluid", fluid, when);
                Same(c, "Foliage", plants, when);
            }
        }

        void Same(ChunkCoordinate c, string child, ChunkMeshData want, string when)
        {
            var chunk = Chunk(c);
            var part = chunk == null ? null : child == "" ? chunk.transform : chunk.transform.Find(child);
            var mesh = part == null ? null : part.GetComponent<MeshFilter>().sharedMesh;
            string where = $"{when}: {c} {child}";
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

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator FarTerrainMadeInTheBackgroundIsExact()
        {
            Build();
            Assert.That(terrain.InitialViewReady, Is.False);
            int seen = 0;
            for (int frame = 0; Pending && frame < 3000; frame++)
            {
                yield return null;
                seen = Mathf.Max(seen, terrain.BuildingChunkCount);
                Assert.That(terrain.BuildingChunkCount, Is.LessThanOrEqualTo(2), "Workers are shared with rendering.");
                if (terrain.BuildingChunkCount > 0)
                    Assert.That(terrain.InitialViewReady, Is.False, "The loading screen may not lift while part of the view is on a worker.");
            }
            Assert.That(seen, Is.GreaterThan(0), "Nothing was made in the background.");
            Assert.That(terrain.InitialViewReady, Is.True);
            AssertCurrent("After loading");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator GroundAppearsBeforeWhatStandsOnIt()
        {
            Build();
            var shown = new HashSet<ChunkCoordinate>();
            int checkedCrowns = 0;
            for (int frame = 0; Pending && frame < 3000; frame++)
            {
                yield return null;
                foreach (var c in Chunks())
                {
                    if (c.Y == 0 || shown.Contains(c) || terrain.ChunkRevisions(c).visual == 0) continue;
                    shown.Add(c);
                    if (!world.ChunkPaletteMatches(c, id => id == BlockRegistry.Leafmoss)) continue;
                    checkedCrowns++;
                    // Every tree here is rooted in the layer below, also those next door.
                    for (int z = c.Z - 1; z <= c.Z + 1; z++)
                    for (int x = c.X - 1; x <= c.X + 1; x++)
                        if (x >= 0 && z >= 0 && x < Width / 16 && z < Depth / 16)
                            Assert.That(terrain.ChunkRevisions(new ChunkCoordinate(x, 0, z)).visual, Is.Not.Zero, $"{c} showed before the ground at {x},{z}.");
                }
            }
            Assert.That(checkedCrowns, Is.GreaterThan(20));
        }

        // The crown is close enough to be made at once, its trunk just too far.
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator ACrownNearbyWaitsForItsTrunkOnAWorker()
        {
            Build();
            yield return Settle();
            var trunk = new ChunkCoordinate(3, 1, 0);
            var crown = new ChunkCoordinate(2, 1, 0);
            int caught = 0;
            for (int round = 0; round < 10; round++)
            {
                long trunkWas = terrain.ChunkRevisions(trunk).visual, crownWas = terrain.ChunkRevisions(crown).visual;
                var wood = round % 2 == 0 ? BlockRegistry.BranchwoodLog : BlockRegistry.Graystone;
                for (int y = 26; y < 30; y++) world.SetBlock(new BlockPosition(48, y, 8), wood);
                for (int x = 45; x < 48; x++) world.SetBlock(new BlockPosition(x, 29, 8), round % 2 == 0 ? BlockRegistry.Leafmoss : BlockRegistry.Air);
                for (int frame = 0; Pending && frame < 200; frame++)
                {
                    yield return null;
                    bool trunkShown = terrain.ChunkRevisions(trunk).visual != trunkWas;
                    if (!trunkShown && terrain.BuildingChunkCount > 0) caught++;
                    if (terrain.ChunkRevisions(crown).visual != crownWas) Assert.That(trunkShown, Is.True, "Round " + round);
                }
            }
            Assert.That(caught, Is.GreaterThan(3), "Setup: the trunk must be on a worker.");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator LeavingNearbyChunksBuildsOnlyTheDistantPictureOnAWorker()
        {
            // Pre-cook both ends so the journey cannot legitimately add new landing collision.
            Build(spawn: false);
            terrain.RebuildAll();
            terrain.UpdateVisibility();
            var west = Chunks().Where(c => c.X < 3 && Chunk(c) != null).ToArray();
            var before = west.Select(terrain.ChunkRevisions).ToArray();
            int cooked = terrain.CookedColliders;
            rig.transform.position = new Vector3(Width - 8, 28, 32);
            terrain.UpdateVisibility();
            int requested = terrain.PendingDistantCount;
            Assert.That(requested, Is.Positive);
            terrain.ProcessPendingDistant(1);
            Assert.That(terrain.BuildingChunkCount, Is.EqualTo(1));
            Assert.That(terrain.PendingDistantCount, Is.EqualTo(requested), "Include the in-flight picture.");
            for (int frame = 0; frame < 600 && terrain.PendingDistantCount > 0; frame++) yield return null;
            Assert.That(terrain.PendingDistantCount, Is.Zero);
            Assert.That(west.Any(terrain.IsDistant), Is.True);
            Assert.That(west.Select(terrain.ChunkRevisions), Is.EqualTo(before));
            Assert.That(terrain.CookedColliders, Is.EqualTo(cooked));

            // Make a new near surface and invalidate its far picture while a worker owns it.
            var top = new BlockPosition(Width - 7, 40, 40);
            var east = world.GetChunkCoordinate(top);
            world.SetBlock(top, BlockRegistry.Graystone);
            yield return Settle();
            Assert.That(Chunk(east), Is.Not.Null);
            rig.transform.position = new Vector3(8, 28, 32);
            terrain.UpdateVisibility();
            terrain.ProcessPendingDistant(1);
            Assert.That(terrain.BuildingChunkCount, Is.EqualTo(1));
            world.SetBlock(top, BlockRegistry.Air);
            yield return Settle();
            Assert.That(Chunk(east), Is.Null, "An obsolete distant job must not resurrect an empty chunk.");
            AssertCurrent("return after an edit");
        }

        // The trunk is changed again while its first change is on a worker. The older result may not
        // stand in for the newer one.
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator ACrownNearbyWaitsForTheNewestTrunk()
        {
            Build();
            yield return Settle();
            // Above the other trees: a crown with a trunk of its own does not wait for the next one.
            var trunk = new ChunkCoordinate(3, 2, 0);
            var inside = new BlockPosition(56, 40, 8);
            world.SetBlock(inside, BlockRegistry.Graystone);
            int caught = 0;
            for (int round = 0; round < 24; round++)
            {
                BlockPosition second = new(48, 42, 8), leaf = new(47, 42, 8);
                world.SetBlock(second, BlockRegistry.Air);
                world.SetBlock(leaf, BlockRegistry.Air);
                yield return Settle();
                long was = terrain.ChunkRevisions(trunk).visual;
                // Deep in the trunk's chunk and as dark as before, so the crown is not made again yet.
                world.SetBlock(inside, round % 2 == 0 ? BlockRegistry.BranchwoodLog : BlockRegistry.Graystone);
                for (int frame = 0; frame <= round % 4; frame++) yield return null;
                if (terrain.BuildingChunkCount > 0 && terrain.ChunkRevisions(trunk).visual == was) caught++;
                // The crown asks first, so only the rule about trunks can hold it back.
                world.SetBlock(leaf, BlockRegistry.Leafmoss);
                world.SetBlock(second, BlockRegistry.BranchwoodLog);
                for (int frame = 0; Pending && frame < 200; frame++)
                {
                    yield return null;
                    if (Shows(leaf)) Assert.That(Shows(second), Is.True, "Round " + round);
                }
                Assert.That(Shows(leaf), Is.True, "Round " + round);
            }
            Assert.That(caught, Is.GreaterThan(3), "Setup: the trunk must be on a worker.");
        }

        [UnityTest]
        public IEnumerator SecondRingArrivalUsesOrderedWorkersAndKeepsTheLatestGeometry()
        {
            Build();
            yield return Settle();
            // The viewer is in column 0,2. A new column two away is inside the
            // normal immediate edit radius but outside the contact neighbourhood.
            Arrive(-2, 2);
            bool working = false;
            for (int i = 0; i < 90 && Pending; i++)
            {
                yield return null;
                if (terrain.BuildingChunkCount > 0)
                {
                    working = true;
                    break;
                }
            }
            Assert.That(working, Is.True);
            var edited = new BlockPosition(-24, 20, 40);
            world.SetBlock(edited, BlockRegistry.Graystone);
            terrain.RebuildDirty();
            yield return Settle();
            AssertColumn(-2, 2, "Streamed outer ring after edit");
        }

        // As on a walk into new land: the next columns arrive while their neighbours are being made.
        [UnityTest]
        [Timeout(120000)]
        public IEnumerator ColumnsThatArriveNextToRunningWorkEndExact()
        {
            Build();
            yield return Settle();
            int caught = 0;
            for (int x = 12; x < 21; x++)
            for (int z = -2; z < 6; z++)
            {
                if (terrain.BuildingChunkCount > 0) caught++;
                Arrive(x, z);
                yield return null;
            }
            Assert.That(caught, Is.GreaterThan(30), "Setup: columns must arrive during the work.");
            yield return Settle();
            // From afar, wherever everything around has arrived.
            for (int x = 14; x < 19; x++)
            for (int z = 0; z < 4; z++) AssertColumn(x, z, "From afar");
            rig.transform.position = new Vector3(16 * 16, 40, 32);
            yield return null;
            yield return Settle();
            for (int x = 10; x < 21; x++)
            for (int z = x < 12 ? 0 : -2; z < (x < 12 ? 4 : 6); z++) AssertColumn(x, z, "Close by");
        }

        void Arrive(int x, int z)
        {
            world.LoadFrontierColumn(x, z);
            for (int cx = 0; cx < 16; cx++)
            for (int cz = 0; cz < 16; cz++)
            {
                int top = Ground + (cx * 5 + cz * 3 + x) % 7 / 2;
                for (int y = 0; y <= top; y++) world.SetBlock(new BlockPosition(x * 16 + cx, y, z * 16 + cz), BlockRegistry.Graystone, false);
                if (cz < 3) world.SetBlock(new BlockPosition(x * 16 + cx, top + 5, z * 16 + cz), BlockRegistry.Leafmoss, false);
                if (cx > 12) world.SetBlock(new BlockPosition(x * 16 + cx, top, z * 16 + cz), BlockRegistry.Freshwater, false);
            }
            // Its light reaches two columns out.
            if ((x + z) % 3 == 0) world.SetBlock(new BlockPosition(x * 16 + 1, 20, z * 16 + 1), BlockRegistry.LumenLamp, false);
            terrain.SkyLight.LoadColumn(x, z);
            terrain.EmitterIndex.LoadColumn(x, z);
            terrain.FrontierColumnLoaded(x, z);
        }

        void AssertColumn(int x, int z, string when)
        {
            for (int y = 0; y < 3; y++)
            {
                var c = new ChunkCoordinate(x, y, z);
                var data = ChunkMeshBuilder.Build(world, Registry, c, out var fluid, out var plants, terrain.SkyLight, terrain.EmitterIndex);
                Same(c, "", data, when);
                Same(c, "Fluid", fluid, when);
                Same(c, "Foliage", plants, when);
            }
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator AChunkChangedWhileItIsMadeEndsWithItsNewestShape()
        {
            Build();
            yield return Settle();
            int caught = 0;
            for (int round = 0; round < 40; round++)
            {
                int x = 70 + round * 3 % 120, z = round * 7 % Depth;
                world.SetBlock(new BlockPosition(x, 25, z), round % 2 == 0 ? BlockRegistry.LumenLamp : BlockRegistry.Graystone);
                yield return null;
                if (terrain.BuildingChunkCount == 0) continue;
                caught++;
                world.SetBlock(new BlockPosition(x, 26, z), BlockRegistry.Graystone);
                world.SetBlock(new BlockPosition(x, 25, z), BlockRegistry.Air);
            }
            Assert.That(caught, Is.GreaterThan(10), "Setup: changes must meet running work.");
            yield return Settle();
            AssertCurrent("After changes in flight");
        }

        bool Shows(BlockPosition at)
        {
            var chunk = Chunk(new ChunkCoordinate(at.X / 16, at.Y / 16, at.Z / 16));
            var mesh = chunk == null ? null : chunk.GetComponent<MeshFilter>().sharedMesh;
            return mesh != null && mesh.vertices.Contains(new Vector3(at.X, at.Y + 1, at.Z));
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator DistantLightingUsesWorkersWithoutDelayingTheNextEdit()
        {
            Build();
            yield return Settle();
            var lamp = new BlockPosition(31, 27, 36);
            world.SetBlock(lamp, BlockRegistry.LumenLamp);
            terrain.RebuildDirty();
            for (int frame = 0; Pending && terrain.BuildingChunkCount == 0 && frame < 60; frame++)
                yield return null;
            Assert.That(terrain.BuildingChunkCount, Is.Positive, "Distant light must be prepared off-thread.");
            var next = new BlockPosition(20, 27, 36);
            world.SetBlock(next, BlockRegistry.Graystone);
            terrain.RebuildDirty();
            for (int frame = 0; !Shows(next) && frame < 8; frame++) yield return null;
            Assert.That(Shows(next), Is.True, "A light update must yield to an edit in its footprint.");
            yield return Settle();
            AssertCurrent("Light followed by an edit");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator OnlyCookedTerrainAndWaterRegisterForTeleport()
        {
            Build();
            yield return Settle();
            // The pond strip at x=184..191 crosses the easternmost chunk.
            var east = new ChunkCoordinate(11, 0, 2);
            var ground = Chunk(east);
            Assert.That(ground, Is.Not.Null);
            var fluid = ground.transform.Find("Fluid");
            Assert.That(fluid, Is.Not.Null);
            var water = fluid.gameObject;
            var manager = terrain.GetComponentsInChildren<VoxelTeleportationArea>().First().interactionManager;
            Assert.That(terrain.IsCollisionDeferred(east), Is.True);
            foreach (var surface in new[] { ground, water })
            {
                var collider = surface.GetComponent<MeshCollider>();
                Assert.That(collider.sharedMesh, Is.Null);
                Assert.That(surface.GetComponent<VoxelTeleportationArea>(), Is.Null);
                Assert.That(manager.TryGetInteractableForCollider(collider, out _), Is.False);
            }

            rig.transform.position = new Vector3(184, 20, 32);
            yield return null;
            yield return Settle();
            foreach (var surface in new[] { ground, water })
            {
                var collider = surface.GetComponent<MeshCollider>();
                Assert.That(collider.sharedMesh, Is.Not.Null);
                Assert.That(manager.TryGetInteractableForCollider(collider, out var mapped), Is.True);
                Assert.That(mapped, Is.TypeOf<VoxelTeleportationArea>());
                var area = (VoxelTeleportationArea)mapped;
                // Check the whole group's membership against independently enumerated cooked
                // meshes. No uncooked, wrong-height, vegetation or cross-medium entries.
                var expected = new List<Collider>();
                for (int x = 8; x < 12; x++)
                for (int z = 0; z < 4; z++)
                {
                    var owner = Chunk(new ChunkCoordinate(x, 0, z));
                    var part = surface == water ? owner.transform.Find("Fluid") : owner.transform;
                    if (part == null) continue;
                    var other = part.GetComponent<MeshCollider>();
                    if (other.sharedMesh != null) expected.Add(other);
                }
                Assert.That(area.colliders, Is.EquivalentTo(expected));
                Assert.That(expected.Count, Is.GreaterThan(1));
                foreach (var other in expected)
                {
                    Assert.That(manager.TryGetInteractableForCollider(other, out var target), Is.True);
                    Assert.That(target, Is.SameAs(area));
                }
                var plants = ground.transform.Find("Foliage");
                if (plants != null)
                    Assert.That(manager.TryGetInteractableForCollider(plants.GetComponent<MeshCollider>(), out _), Is.False);
            }

            var oldGround = ground.GetComponent<MeshCollider>();
            var oldWater = water.GetComponent<MeshCollider>();
            var neighbor = Chunk(new ChunkCoordinate(10, 0, 2)).GetComponent<MeshCollider>();
            Assert.That(manager.TryGetInteractableForCollider(neighbor, out var original), Is.True);
            terrain.FrontierColumnUnloaded(east.X, east.Z);
            Assert.That(manager.TryGetInteractableForCollider(oldGround, out _), Is.False);
            Assert.That(manager.TryGetInteractableForCollider(oldWater, out _), Is.False);
            Assert.That(manager.TryGetInteractableForCollider(neighbor, out var remaining), Is.True);
            Assert.That(remaining, Is.SameAs(original));
            yield return null;
            terrain.FrontierColumnLoaded(east.X, east.Z);
            yield return Settle();
            var returned = Chunk(east);
            Assert.That(manager.TryGetInteractableForCollider(returned.GetComponent<MeshCollider>(), out var restored), Is.True);
            Assert.That(restored, Is.SameAs(original));
            Assert.That(manager.TryGetInteractableForCollider(
                returned.transform.Find("Fluid").GetComponent<MeshCollider>(), out var restoredWater), Is.True);
            Assert.That(restoredWater, Is.Not.SameAs(restored));
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator DrainingAndRefillingWaterReleasesOnlyItsOwnTeleportTarget()
        {
            Build();
            yield return Settle();
            var pool = new BlockPosition(9, 38, 35);
            world.SetBlock(new BlockPosition(9, 37, 35), BlockRegistry.Graystone);
            world.SetBlock(pool, BlockRegistry.Freshwater);
            yield return Settle();
            var chunk = Chunk(world.GetChunkCoordinate(pool));
            var solid = chunk.GetComponent<MeshCollider>();
            var water = chunk.transform.Find("Fluid").GetComponent<MeshCollider>();
            var manager = terrain.GetComponentsInChildren<VoxelTeleportationArea>().First().interactionManager;
            Assert.That(manager.TryGetInteractableForCollider(solid, out var ground), Is.True);
            for (int cycle = 0; cycle < 2; cycle++)
            {
                Assert.That(manager.TryGetInteractableForCollider(water, out var target), Is.True);
                var area = (VoxelTeleportationArea)target;
                Assert.That(area.colliders, Is.EqualTo(new[] { water }));
                world.SetBlock(pool, BlockRegistry.Air);
                yield return Settle();
                Assert.That(manager.TryGetInteractableForCollider(water, out _), Is.False);
                Assert.That(manager.TryGetInteractableForCollider(solid, out var current), Is.True);
                Assert.That(current, Is.SameAs(ground));
                yield return null;
                Assert.That(area == null, Is.True, "The empty group must be retired.");
                world.SetBlock(pool, BlockRegistry.Freshwater);
                yield return Settle();
            }
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator MovingTheWickUpdatesSurfacesAcrossTheSeamEvenBehindTheEdit()
        {
            Build();
            yield return Settle();
            var face = new BlockPosition(17, 37, 36);
            var lamp = new BlockPosition(10, 37, 36);
            var support = new BlockPosition(9, 37, 36);
            world.SetBlock(face, BlockRegistry.Graystone);
            world.SetBlock(lamp, BlockRegistry.Lantern);
            yield return Settle();
            var chunk = world.GetChunkCoordinate(face);
            Color[] Colors() => Chunk(chunk).GetComponent<MeshFilter>().sharedMesh.colors;
            var initial = Colors();
            world.SetBlock(support, BlockRegistry.Graystone);
            yield return Settle();
            Assert.That(Colors(), Is.Not.EqualTo(initial));
            AssertCurrent("Recessed wick after adding side support");
            world.SetBlock(support, BlockRegistry.Air);
            yield return Settle();
            Assert.That(Colors(), Is.EqualTo(initial));
            AssertCurrent("Repositioned wick after removing side support");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator RepeatedDiggingSkipsUnrelatedRelightsButStillTracksBlockedAndOpenRays()
        {
            Build();
            yield return Settle();
            // An isolated receiver in the next chunk, above the generated trees.
            var face = new BlockPosition(17, 37, 36);
            var receiver = world.GetChunkCoordinate(face);
            var lamp = new BlockPosition(10, 37, 36);
            var wall = new BlockPosition(13, 37, 36);
            var offRay = new BlockPosition(13, 40, 40);
            world.SetBlock(face, BlockRegistry.Graystone);
            yield return Settle();
            world.SetBlock(lamp, BlockRegistry.LumenLamp);
            yield return Settle();
            var lit = terrain.ChunkRevisions(receiver);
            var colors = Chunk(receiver).GetComponent<MeshFilter>().sharedMesh.colors;
            foreach (var id in new[] { BlockRegistry.Graystone, BlockRegistry.Air })
            {
                world.SetBlock(offRay, id);
                yield return Settle();
                Assert.That(terrain.ChunkRevisions(receiver), Is.EqualTo(lit),
                    "An edit off the ray and outside the sky column must leave the mesh untouched.");
            }
            world.SetBlock(wall, BlockRegistry.Graystone);
            yield return Settle();
            Assert.That(Chunk(receiver).GetComponent<MeshFilter>().sharedMesh.colors, Is.Not.EqualTo(colors));
            AssertCurrent("Lamp blocked");
            world.SetBlock(wall, BlockRegistry.Air);
            yield return Settle();
            Assert.That(Chunk(receiver).GetComponent<MeshFilter>().sharedMesh.colors, Is.EqualTo(colors));
            world.SetBlock(lamp, BlockRegistry.Air);
            yield return Settle();
            AssertCurrent("Lamp removed after relighting");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator DiggingAboveAnIntactRoofSkipsBuriedProbesUntilTheShaftOpens()
        {
            Build();
            yield return Settle();
            var floor = new BlockPosition(8, 26, 35);
            var receiver = world.GetChunkCoordinate(floor);
            var roof = new BlockPosition(8, 33, 35);
            var cap = new BlockPosition(8, 34, 35);
            world.SetBlock(floor, BlockRegistry.Graystone);
            yield return Settle();
            Color[] Colors() => Chunk(receiver).GetComponent<MeshFilter>().sharedMesh.colors;
            var sunny = Colors();
            world.SetBlock(roof, BlockRegistry.Graystone);
            yield return Settle();
            Assert.That(Colors(), Is.Not.EqualTo(sunny));
            var shaded = terrain.ChunkRevisions(receiver);
            foreach (var id in new[] { BlockRegistry.Graystone, BlockRegistry.Air })
            {
                world.SetBlock(cap, id);
                yield return Settle();
                Assert.That(terrain.ChunkRevisions(receiver), Is.EqualTo(shaded),
                    "An opaque roof still separates the edit from every probe on this layer.");
                AssertCurrent("Intact roof");
            }
            var roofChunk = world.GetChunkCoordinate(roof);
            var roofObject = Chunk(roofChunk);
            Assert.That(roofObject != null, Is.True);
            var coveredRevision = terrain.ChunkRevisions(roofChunk);
            world.SetBlock(roof, BlockRegistry.Air);
            yield return Settle();
            Assert.That(Colors(), Is.EqualTo(sunny));
            Assert.That(terrain.ChunkRevisions(roofChunk).visual, Is.GreaterThan(coveredRevision.visual));
            // The last block retired its whole chunk. Unity completes Destroy
            // after Update, even when the terrain queues are already empty.
            yield return null;
            Assert.That(roofObject == null && Chunk(roofChunk) == null, Is.True);
            AssertCurrent("Shaft open again");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator BoundaryEditShowsOwnerFirstAndRelightingPreservesCollision()
        {
            Build();
            yield return Settle();
            yield return null;
            var at = new BlockPosition(15, 8, 35);
            var owner = world.GetChunkCoordinate(at);
            var seam = new ChunkCoordinate(1, 0, 2);
            long before = terrain.ChunkRevisions(owner).visual;
            long beside = terrain.ChunkRevisions(seam).visual;
            world.SetBlock(at, BlockRegistry.Air);
            terrain.RebuildDirty();
            Assert.That(terrain.ChunkRevisions(owner).visual, Is.GreaterThan(before));
            Assert.That(terrain.ChunkRevisions(seam).visual, Is.EqualTo(beside));
            yield return Settle();
            Assert.That(terrain.ChunkRevisions(seam).visual, Is.GreaterThan(beside));
            AssertCurrent("Excavated boundary");

            // A lamp inside its chunk lights the neighbouring terrain. Only
            // the owner's three possible collision layers need new geometry.
            var receiver = new ChunkCoordinate(1, 1, 2);
            var previous = terrain.ChunkRevisions(receiver);
            int cooks = terrain.CookedColliders;
            world.SetBlock(new BlockPosition(14, 26, 35), BlockRegistry.LumenLamp);
            terrain.RebuildDirty();
            yield return Settle();
            var after = terrain.ChunkRevisions(receiver);
            Assert.That(after.visual, Is.GreaterThan(previous.visual));
            Assert.That(after.solid, Is.EqualTo(after.visual));
            Assert.That(terrain.CookedColliders - cooks, Is.LessThanOrEqualTo(3));
            AssertCurrent("Relit neighbour");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator PreparedSeamHonoursTheNextFrameAndRejectsAnInterveningEdit()
        {
            Build();
            yield return Settle();
            // Leave the optional preparation lane available independently of
            // machine speed. The one-foreground-edit limit still applies.
            typeof(VoxelWorldRenderer).GetProperty(nameof(VoxelWorldRenderer.TerrainBudget))
                .SetValue(terrain, new TerrainWorkBudget(timestamp: () => 0));
            var at = new BlockPosition(8, 16, 35);
            var upper = world.GetChunkCoordinate(at);
            var lower = new ChunkCoordinate(upper.X, upper.Y - 1, upper.Z);
            var original = world.GetBlock(at);
            var other = original == BlockRegistry.Graystone ? BlockRegistry.Air : BlockRegistry.Graystone;
            foreach (bool invalidate in new[] { false, true })
            {
                yield return null;
                var floor = terrain.ChunkRevisions(lower);
                var initial = terrain.ChunkRevisions(upper);
                int hits = terrain.PreparedEditCount;
                world.SetBlock(at, invalidate ? original : other);
                terrain.RebuildDirty();
                Assert.That(terrain.ChunkRevisions(lower).visual, Is.GreaterThan(floor.visual));
                terrain.SendMessage("LateUpdate");
                Assert.That(terrain.BuildingChunkCount, Is.EqualTo(1));
                Assert.That(terrain.ChunkRevisions(upper).visual, Is.EqualTo(initial.visual));
                // Hold back the normal pump while the snapshot runs. A new
                // request can coalesce into the existing dirty entry.
                terrain.enabled = false;
                if (invalidate) world.SetBlock(new BlockPosition(8, 19, 35), BlockRegistry.LumenLamp);
                yield return new WaitForSecondsRealtime(.1f);
                terrain.enabled = true;
                terrain.RebuildDirty();
                Assert.That(terrain.ChunkRevisions(upper).visual, Is.GreaterThan(initial.visual));
                Assert.That(terrain.PreparedEditCount - hits, Is.EqualTo(invalidate ? 0 : 1));
                yield return Settle();
                var final = terrain.ChunkRevisions(upper);
                Assert.That(final.solid, Is.EqualTo(final.visual));
                AssertCurrent(invalidate ? "Changed prepared seam" : "Prepared seam");
            }
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator VerticalSeamPublishesSupportAndOwnerOnSeparateFrames()
        {
            Build();
            yield return Settle();
            // The layer above the ground includes live vegetation. Its floor
            // must update first, even with room for both in the visual budget.
            var at = new BlockPosition(8, 16, 35);
            var upper = world.GetChunkCoordinate(at);
            var below = new ChunkCoordinate(upper.X, upper.Y - 1, upper.Z);
            var initial = terrain.ChunkRevisions(upper);
            var floor = terrain.ChunkRevisions(below);
            yield return null;
            world.SetBlock(at, world.GetBlock(at) == BlockRegistry.Graystone ? BlockRegistry.Air : BlockRegistry.Graystone);
            terrain.RebuildDirty();
            Assert.That(terrain.ChunkRevisions(below).visual, Is.GreaterThan(floor.visual));
            terrain.RebuildDirty();
            Assert.That(terrain.ChunkRevisions(upper).visual, Is.EqualTo(initial.visual));
            for (int i = 0; i < 4 && terrain.ChunkRevisions(upper).visual == initial.visual; i++)
                yield return null;
            Assert.That(terrain.ChunkRevisions(upper).visual, Is.GreaterThan(initial.visual));
            yield return Settle();
            AssertCurrent("Vertical seam");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator TransparentBoundaryEditKeepsPriorityWithoutLightingWork()
        {
            Build();
            yield return Settle();
            rig.transform.position = new Vector3(15, 26, 35);
            yield return null;
            yield return Settle();
            yield return null;
            var at = new BlockPosition(16, 26, 35);
            var owner = world.GetChunkCoordinate(at);
            var beside = new ChunkCoordinate(0, 1, 2);
            var old = terrain.ChunkRevisions(owner);
            var near = terrain.ChunkRevisions(beside);
            terrain.VisualRebuildBudget = 1;
            world.SetBlock(at, BlockRegistry.ClearpaneGlass);
            Assert.That(terrain.PendingVisualRebuildCount, Is.EqualTo(2), "Only the owner and seam should be dirty.");
            terrain.RebuildDirty();
            Assert.That(terrain.ChunkRevisions(owner).visual, Is.GreaterThan(old.visual));
            Assert.That(terrain.ChunkRevisions(beside).visual, Is.EqualTo(near.visual));
            yield return Settle();
            Assert.That(terrain.ChunkRevisions(beside).visual, Is.GreaterThan(near.visual));
            AssertCurrent("Glass seam");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator DirectEditPublishesGeometryBeforeSecondaryLighting()
        {
            Build();
            yield return Settle();
            // An empty upper layer makes the first mesh cheap enough to leave time for more work.
            var at = new BlockPosition(8, 37, 36);
            foreach (var block in new[] { BlockRegistry.LumenLamp, BlockRegistry.Air, BlockRegistry.Graystone })
            {
                yield return null;
                var owner = world.GetChunkCoordinate(at);
                var prior = terrain.ChunkRevisions(owner).visual;
                int count = terrain.RebuiltChunks;
                world.SetBlock(at, block);
                Assert.That(terrain.PendingVisualRebuildCount, Is.GreaterThan(1), "Setup needs lighting neighbours.");
                terrain.RebuildDirty();
                Assert.That(terrain.ChunkRevisions(owner).visual, Is.GreaterThan(prior), "Edit was delayed.");
                Assert.That(terrain.RebuiltChunks - count, Is.EqualTo(1), "Secondary work ran inside the edit.");
                Assert.That(terrain.BuildingChunkCount, Is.Zero, "An edit started a secondary worker.");
                yield return Settle();
                AssertCurrent("After the light settled");
                var shown = terrain.ChunkRevisions(owner);
                Assert.That(shown.solid, Is.EqualTo(shown.visual));
            }
        }

        [UnityTest]
        public IEnumerator InteriorEditLeavesLightingRefreshQueuedEvenWithTimeForPreparation()
        {
            Build();
            yield return Settle();
            typeof(VoxelWorldRenderer).GetProperty(nameof(VoxelWorldRenderer.TerrainBudget))
                .SetValue(terrain, new TerrainWorkBudget(timestamp: () => 0));
            yield return null;
            var at = new BlockPosition(12, 26, 36);
            world.SetBlock(at, BlockRegistry.Graystone);
            terrain.RebuildDirty();
            Assert.That(Shows(at), Is.True);
            Assert.That(terrain.PendingVisualRebuildCount, Is.Positive, "The light below must change.");
            terrain.SendMessage("LateUpdate");
            Assert.That(terrain.BuildingChunkCount, Is.Zero);
            yield return Settle();
            AssertColumn(0, 2, "Interior edit with skylight refresh");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator ThePlayersOwnEditNeverWaitsForAWorker()
        {
            Build();
            yield return Settle();
            for (int round = 0; round < 6; round++)
            {
                var at = new BlockPosition(12, 26 + round, 36);
                world.SetBlock(at, BlockRegistry.Graystone);
                // As the hand does it. The ground below can take the rest of this frame's time.
                terrain.RebuildDirty();
                int waited = 0;
                while (!Shows(at) && waited++ < 8)
                {
                    Assert.That(terrain.BuildingChunkCount, Is.Zero, "Round " + round);
                    yield return null;
                }
                Assert.That(Shows(at), Is.True, "Round " + round);
                // Other chunks may now update their lighting on workers. The edited
                // surface must already be final, with no delayed replacement.
                var owner = world.GetChunkCoordinate(at);
                var shown = terrain.ChunkRevisions(owner).visual;
                Assert.That(shown, Is.Positive);
                while (Pending)
                {
                    Assert.That(terrain.BuildingChunkCount, Is.Zero, "Round " + round);
                    Assert.That(terrain.ChunkRevisions(owner).visual, Is.EqualTo(shown));
                    yield return null;
                }
                Assert.That(terrain.ChunkRevisions(owner).solid, Is.EqualTo(shown));
                Assert.That(Shows(at), Is.True);
                yield return null;
            }
        }

        // Plants grow all around the player in one tick of the world.
        void Grow(int round)
        {
            terrain.SetSimulating(true);
            for (int x = 1; x < 48; x += 4)
            for (int z = 1; z < Depth; z += 4)
                world.SetBlock(new BlockPosition(x, 27, z), round % 2 == 0 ? BlockRegistry.Berrybush : BlockRegistry.Berrybush_S1);
            terrain.SetSimulating(false);
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator GrowthAroundThePlayerIsMadeOnWorkersAndEndsExact()
        {
            Build();
            yield return Settle();
            for (int round = 0; round < 4; round++)
            {
                Grow(round);
                int queued = terrain.PendingVisualRebuildCount, made = 0;
                Assert.That(queued, Is.GreaterThan(8));
                for (int frame = 0; Pending && frame < 3000; frame++)
                {
                    yield return null;
                    if (terrain.BuildingChunkCount > 0) made++;
                }
                Assert.That(made, Is.GreaterThan(3), "Round " + round);
                AssertCurrent("Round " + round);
            }
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator ThePlayersEditGoesAheadOfGrowth()
        {
            Build();
            yield return Settle();
            // How long the same edit takes with nothing else to do.
            int alone = 0;
            for (int round = -2; round < 6; round++)
            {
                if (round >= 0)
                {
                    Grow(round);
                    for (int frame = 0; frame < round % 3; frame++) yield return null;
                    Assert.That(terrain.PendingVisualRebuildCount, Is.GreaterThan(5), "Setup, round " + round);
                }
                // Two columns away, above plants that grew.
                var at = new BlockPosition(36, 34 + round, 36);
                world.SetBlock(at, BlockRegistry.Graystone);
                terrain.RebuildDirty();
                int frames = 0;
                while (!Shows(at) && frames++ < 200) yield return null;
                Assert.That(Shows(at), Is.True, "Round " + round);
                TestContext.WriteLine($"Round {round}: {frames} frames, {terrain.PendingVisualRebuildCount} chunks still waiting");
                if (round < 0) alone = Mathf.Max(alone, frames);
                else Assert.That(frames, Is.LessThanOrEqualTo(alone + 2), "Round " + round);
                yield return Settle();
                AssertCurrent("Round " + round);
            }
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator ALandingInTerrainThatIsStillBeingMadeIsSolid()
        {
            Build();
            yield return Settle();
            int caught = 0;
            for (int round = 0; round < 12; round++)
            {
                // Change a patch away from the player, wait until its last chunks are on a worker, then
                // land on one of those.
                int first = round % 2 == 0 ? 9 : 0, y = 30 + round / 2;
                var changed = new Dictionary<ChunkCoordinate, long>();
                for (int cx = first; cx < first + 3; cx++)
                for (int cz = 0; cz < Depth / 16; cz++)
                {
                    var chunk = new ChunkCoordinate(cx, y / 16, cz);
                    changed[chunk] = terrain.ChunkRevisions(chunk).visual;
                    world.SetBlock(new BlockPosition(cx * 16 + 8, y, cz * 16 + 8), BlockRegistry.Graystone);
                }
                while (terrain.PendingVisualRebuildCount > terrain.BuildingChunkCount) yield return null;
                var making = changed.Where(c => terrain.ChunkRevisions(c.Key).visual == c.Value).Select(c => c.Key).ToArray();
                if (making.Length > 0)
                {
                    caught++;
                    float x = making[0].X * 16 + 8.5f, z = making[0].Z * 16 + 8.5f;
                    rig.transform.position = new Vector3(x, y + 3, z);
                    rig.NotifyRelocation();
                    Physics.SyncTransforms();
                    Assert.That(Physics.RaycastAll(new Vector3(x, y + 1.5f, z), Vector3.down, 1).Any(hit =>
                        hit.collider.transform.IsChildOf(terrain.transform) && Mathf.Abs(hit.point.y - (y + 1)) < .01f), Is.True, "Round " + round);
                }
                else rig.transform.position = new Vector3(first * 16 + 24, y + 3, 32);
                yield return Settle();
            }
            yield return Settle();
            Assert.That(caught, Is.GreaterThan(3), "Setup: the landing must meet running work.");
            AssertCurrent("After landing");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator AColumnThatLeavesWhileItIsMadeStaysGone()
        {
            Build();
            yield return Settle();
            int caught = 0;
            for (int x = 14; x < 34; x++)
            {
                world.LoadFrontierColumn(x, 1);
                for (int cx = 0; cx < 16; cx++)
                for (int cz = 0; cz < 16; cz++) world.SetBlock(new BlockPosition(x * 16 + cx, 5 + cx % 4, 16 + cz), BlockRegistry.Graystone, false);
                terrain.SkyLight.LoadColumn(x, 1);
                terrain.EmitterIndex.LoadColumn(x, 1);
                terrain.FrontierColumnLoaded(x, 1);
                for (int frame = 0; terrain.BuildingChunkCount == 0 && terrain.PendingVisualRebuildCount > 0 && frame < 50; frame++) yield return null;
                if (terrain.BuildingChunkCount > 0) caught++;
                world.UnloadFrontierColumn(x, 1);
                terrain.FrontierColumnUnloaded(x, 1);
                terrain.EmitterIndex.UnloadColumn(x, 1);
                terrain.SkyLight.UnloadColumn(x, 1);
                yield return Settle();
                yield return null;
                for (int y = 0; y < 3; y++) Assert.That(Chunk(new ChunkCoordinate(x, y, 1)), Is.Null, $"Column {x} came back.");
            }
            Assert.That(caught, Is.GreaterThan(5), "Setup: the column must leave during the work.");
        }

        [UnityTest]
        [Timeout(120000)]
        public IEnumerator RemovingOrReplacingTheWorldWhileItIsMadeIsSafe()
        {
            Build();
            for (int frame = 0; terrain.BuildingChunkCount == 0 && frame < 200; frame++) yield return null;
            Assert.That(terrain.BuildingChunkCount, Is.GreaterThan(0));
            foreach (var c in Chunks()) world.SetBlock(new BlockPosition(c.X * 16 + 7, c.Y * 16 + 14, c.Z * 16 + 7), BlockRegistry.LumenLamp);
            Assert.That(terrain.BuildingChunkCount, Is.GreaterThan(0));
            terrain.RebuildAll();
            AssertCurrent("Right after a full rebuild");
            yield return Settle();
            AssertCurrent("After the old work was handed in");
            world.SetBlock(new BlockPosition(150, 28, 20), BlockRegistry.Graystone);
            for (int frame = 0; terrain.BuildingChunkCount == 0 && frame < 200; frame++) yield return null;
            Assert.That(terrain.BuildingChunkCount, Is.GreaterThan(0));
            Object.Destroy(terrain.gameObject);
            yield return null;
            yield return null;
            // Any logged error fails the test.
        }
    }
}
