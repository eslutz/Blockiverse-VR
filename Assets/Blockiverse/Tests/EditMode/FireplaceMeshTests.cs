using System.IO;
using System.Linq;
using System.Reflection;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    public sealed class FireplaceMeshTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void OnlyFueledHearthHasFireAndNoFlameJoinsTheCollider(bool grove)
        {
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 6401);
            var p = new BlockPosition(3, 2, 3);
            world.SetBlock(p, B.Fireplace);
            var cold = ChunkMeshBuilder.Build(world, B.Default, default, out _, out var empty, grovePlants: grove);
            Assert.That(empty.Vertices, Is.Empty);
            Assert.That(cold.Colors.All(c => c.b == 0), Is.True);
            Assert.That(cold.Uvs.Any(BlockVisualAtlas.GetTileRect(B.FiredBrickBlock, 0).Contains), Is.True);
            Assert.That(cold.Uvs.Any(BlockVisualAtlas.GetTileRect(B.BranchwoodLog, 0).Contains), Is.True);
            Assert.That(cold.Uvs.Any(BlockVisualAtlas.GetTileRect(B.Chimney, ChunkMeshBuilder.TopFaceIndex).Contains), Is.True);
            var vertices = cold.Vertices.ToArray();
            var triangles = cold.Triangles.ToArray();
            world.SetBlockState(p, FireplaceFuel.FullState);
            var hot = ChunkMeshBuilder.Build(world, B.Default, default, out _, out var fire, grovePlants: grove);
            Assert.That(hot.Vertices, Is.EqualTo(vertices));
            Assert.That(hot.Triangles, Is.EqualTo(triangles));
            int flames = fire.Vertices.Count;
            Assert.That(flames, Is.Positive);
            Assert.That(fire.Normals.Count, Is.EqualTo(flames));
            Assert.That(fire.Colors.All(c => c.b > 0), Is.True);
            Assert.That(fire.Vertices.All(v => v.x > p.X + .25f && v.x < p.X + .75f &&
                v.z > p.Z + .25f && v.z < p.Z + .75f && v.y >= p.Y + 4.625f / 16 && v.y < p.Y + 11f / 16), Is.True);
            var combined = ChunkMeshBuilder.Build(world, B.Default, default, out _, out _,
                combineFixtureVisuals: true, grovePlants: grove);
            Assert.That(combined.Vertices.Count, Is.EqualTo(vertices.Length + flames));
            world.SetBlockState(p, FireplaceFuel.EmptyState);
            ChunkMeshBuilder.Build(world, B.Default, default, out _, out var spent, grovePlants: grove);
            Assert.That(spent.Vertices, Is.Empty);
            var buildHeld = typeof(HeldItemGeometry).GetMethod("BuildBlock", BindingFlags.NonPublic | BindingFlags.Static);
            var args = new object[] { B.Fireplace, false, false, grove, false };
            var held = (Mesh)buildHeld.Invoke(null, args);
            try
            {
                Assert.That(args[1], Is.False);
                Assert.That(held.vertexCount, Is.EqualTo(vertices.Length), "Do not carry fire in the inventory.");
            }
            finally { Object.DestroyImmediate(held); }
        }

        [Test]
        public void PlacementMatchesTheCollidablePiersLogBedAndChimneySeat()
        {
            // Use the actual reusable preview without widening the runtime API.
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            var shaped = typeof(ChunkMeshBuilder).GetMethod("HasShapedPreview", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(shaped.Invoke(null, new object[] { B.Fireplace }), Is.True);
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 6401);
            world.SetBlock(new BlockPosition(3, 2, 3), B.Fireplace, false, FireplaceFuel.FullState);
            var solid = ChunkMeshBuilder.Build(world, B.Default, default);
            var type = typeof(ChunkMeshBuilder).GetNestedType("FixturePreview", BindingFlags.NonPublic);
            object preview = System.Activator.CreateInstance(type, nonPublic: true);
            var mesh = (Mesh)type.GetProperty("Mesh", hidden).GetValue(preview);
            var collider = new GameObject("Hearth openings").AddComponent<MeshCollider>();
            try
            {
                type.GetMethod("Update", hidden).Invoke(preview, new object[] { B.Fireplace, default(BlockPosition), true });
                var center = new Vector3(3.5f, 2.5f, 3.5f);
                Assert.That(mesh.vertices, Is.EqualTo(solid.Vertices.Select(v => v - center).ToArray()));
                Assert.That(mesh.triangles, Is.EqualTo(solid.Triangles));
                collider.sharedMesh = mesh;
                Physics.SyncTransforms();
                foreach (var side in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                    Assert.That(collider.Raycast(new Ray(side, -side), out _, 2), Is.False, "Open on every side");
                Assert.That(collider.Raycast(new Ray(new Vector3(.36f, 0, -1), Vector3.forward), out _, 2), Is.True);
                Assert.That(collider.Raycast(new Ray(Vector3.zero, Vector3.down), out var grate, 1), Is.True);
                Assert.That(grate.point.y, Is.LessThan(-.2f));
                Assert.That(collider.Raycast(new Ray(Vector3.up, Vector3.down), out var cap, 1), Is.True);
                Assert.That(cap.point.y, Is.EqualTo(.5f).Within(.001f));
            }
            finally
            {
                Object.DestroyImmediate(collider.gameObject);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void NeighboringChunksRelightOnlyWhenTheHearthIgnitesOrGoesOut()
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), 16, 6401);
            var p = new BlockPosition(12, 4, 5);
            var receiver = new ChunkCoordinate(1, 0, 0);
            world.SetBlock(p, B.Fireplace);
            world.SetBlock(new BlockPosition(17, 4, 5), B.Graystone);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, B.Default), new VoxelEmitterIndex(world, B.Default));
            try
            {
                world.SetBlock(p, B.Fireplace, true, FireplaceFuel.FullState);
                Assert.That(queue.ClearDirty(receiver), Is.True);
                Assert.That(queue.ClearDirty(default), Is.True);
                world.SetBlock(p, B.Fireplace, true, FireplaceFuel.FullState - 2);
                Assert.That(queue.Count, Is.Zero, "Changing only the percentage should not recook either chunk.");
                world.SetBlock(p, B.Fireplace, true, FireplaceFuel.EmptyState);
                Assert.That(queue.ClearDirty(receiver), Is.True);
            }
            finally { queue.Detach(); }
        }

        [TestCase(true, 0)]
        [TestCase(true, 2)]
        [TestCase(false, 0)]
        [TestCase(false, 2)]
        public void CoursesAndEmberBedsMeetAcrossChunkEdges(bool fireplace, int axis)
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 32), 16, 6401);
            var p = axis == 0 ? new BlockPosition(15, 4, 7) : new BlockPosition(7, 4, 15);
            var q = axis == 0 ? new BlockPosition(16, 4, 7) : new BlockPosition(7, 4, 16);
            var id = fireplace ? B.Fireplace : B.Campfire;
            int fuel = fireplace ? FireplaceFuel.FullState : 0;
            world.SetBlock(p, id, false, fuel);
            Vector3[] lone = ChunkMeshBuilder.Build(world, B.Default, default).Vertices.ToArray();
            var queue = new ChunkRebuildQueue(world);
            try
            {
                world.SetBlock(q, id, true, fuel);
                Assert.That(queue.ClearDirty(default), Is.True, "The first half must redraw across the seam.");
                Vector3[] seam = null;
                foreach (var chunk in new[] { default(ChunkCoordinate), world.GetChunkCoordinate(q) })
                {
                    var body = ChunkMeshBuilder.Build(world, B.Default, chunk, out _, out var fire);
                    Assert.That(body.Vertices.Any(v => v[axis] == 16 && v.y == p.Y), Is.True);
                    Assert.That(body.Vertices.Any(v => v[axis] == 16 && v.y > p.Y + .15f), Is.True);
                    if (fireplace)
                        Assert.That(body.Vertices.Any(v => Mathf.Abs(v[axis] - 16) < .25f &&
                            v.y > p.Y + .35f && v.y < p.Y + 11f / 16), Is.False, "No pier between cells.");
                    foreach (var mesh in new[] { body, fire })
                        Assert.That(Enumerable.Range(0, mesh.Vertices.Count / 4).Any(i =>
                            Enumerable.Range(0, 4).All(k => mesh.Vertices[4 * i + k][axis] == 16)), Is.False,
                            "The joint must not have an internal cap.");
                    Assert.That(fire.Normals.All(n => n.sqrMagnitude > .99f), Is.True);
                    var edge = fire.Vertices.Where(v => v[axis] == 16).Distinct().ToArray();
                    Assert.That(edge.Max(v => v.y), Is.GreaterThan(p.Y + (fireplace ? 4.625f : 3.5f) / 16));
                    Assert.That(edge.Max(v => v.y), Is.LessThan(p.Y + (fireplace ? 11f / 16 : 6f / 16)));
                    if (seam != null) CollectionAssert.AreEquivalent(seam, edge);
                    seam = edge;
                }
                world.SetBlock(q, B.Air);
                Assert.That(queue.ClearDirty(default), Is.True);
                Assert.That(ChunkMeshBuilder.Build(world, B.Default, default).Vertices, Is.EqualTo(lone));
            }
            finally { queue.Detach(); }
        }

        [Test]
        public void ColdExtensionOnlyJoinsTheMasonryUntilRefueled()
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), 16, 6401);
            var p = new BlockPosition(15, 4, 7);
            var q = new BlockPosition(16, 4, 7);
            world.SetBlock(p, B.Fireplace, false, FireplaceFuel.FullState);
            world.SetBlock(q, B.Fireplace, false, FireplaceFuel.EmptyState);
            var cold = ChunkMeshBuilder.Build(world, B.Default, world.GetChunkCoordinate(q), out _, out var empty);
            Assert.That(empty.Vertices, Is.Empty);
            Assert.That(cold.Colors.All(c => c.b == 0), Is.True);
            var masonry = cold.Vertices.ToArray();
            ChunkMeshBuilder.Build(world, B.Default, default, out _, out var single);
            Assert.That(single.Vertices.Max(v => v.x), Is.LessThan(16));
            world.SetBlock(q, B.Fireplace, true, FireplaceFuel.FullState);
            var hot = ChunkMeshBuilder.Build(world, B.Default, world.GetChunkCoordinate(q), out _, out var flames);
            Assert.That(hot.Vertices, Is.EqualTo(masonry));
            Assert.That(flames.Vertices.Min(v => v.x), Is.EqualTo(16));
        }

        [Test]
        public void OnlySameKindAndFloorJoinAndOnlyOutsideCornersHavePiers()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var p = new BlockPosition(4, 4, 4);
            var east = new BlockPosition(5, 4, 4);
            var north = new BlockPosition(4, 4, 5);
            var diagonal = new BlockPosition(5, 4, 5);
            world.SetBlock(p, B.Fireplace, false, FireplaceFuel.FullState);
            int PierVertices() => ChunkMeshBuilder.Build(world, B.Default, default).Vertices
                .Count(v => v.y == p.Y + 10f / 16);
            int four = PierVertices();
            Assert.That(four, Is.Positive);
            world.SetBlock(east, B.Campfire);
            world.SetBlock(diagonal, B.Fireplace, false, FireplaceFuel.FullState);
            world.SetBlock(new BlockPosition(4, 5, 5), B.Fireplace, false, FireplaceFuel.FullState);
            Assert.That(PierVertices(), Is.EqualTo(2 * four));
            world.SetBlock(diagonal, B.Air);
            world.SetBlock(east, B.Fireplace, false, FireplaceFuel.FullState);
            world.SetBlock(north, B.Fireplace, false, FireplaceFuel.FullState);
            Assert.That(PierVertices(), Is.EqualTo(four * 5 / 4), "An L has five outer corners.");
            world.SetBlock(diagonal, B.Fireplace, false, FireplaceFuel.FullState);
            Assert.That(PierVertices(), Is.EqualTo(four), "A square has only four corner supports.");
        }

        static void BuildHearth(VoxelWorld world, BlockPosition p, int width, int depth, int rise, int stackX, int stackZ)
        {
            for (int x = 0; x < width; ++x)
            for (int z = 0; z < depth; ++z)
            {
                world.SetBlock(p + new BlockPosition(x, 0, z), B.Fireplace, false, FireplaceFuel.FullState);
                for (int y = 1; y <= rise; ++y)
                    world.SetBlock(p + new BlockPosition(x, y, z), B.Chimney, false);
            }
            if (stackX >= 0) world.SetBlock(p + new BlockPosition(stackX, rise + 1, stackZ), B.Chimney, false);
        }

        [TestCase(3, 1, 1, 1, 0)]
        [TestCase(3, 1, 1, 0, 0)]
        [TestCase(4, 1, 1, 3, 0)]
        [TestCase(3, 1, 3, 1, 0)]
        [TestCase(3, 1, 2, 1, 0)]
        [TestCase(3, 1, 1, -1, -1)]
        [TestCase(2, 2, 1, 0, 0)]
        [TestCase(1, 3, 2, 0, 2)]
        [TestCase(1, 1, 1, 0, 0)]
        public void RaisedHearthHasOneFlueAndAnOpenFirebox(int width, int depth, int rise, int stackX, int stackZ)
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var p = new BlockPosition(5, 2, 5);
            BuildHearth(world, p, width, depth, rise, stackX, stackZ);
            var body = ChunkMeshBuilder.Build(world, B.Default, default, out _, out var flames);
            var tile = BlockVisualAtlas.GetTileRect(B.Chimney, ChunkMeshBuilder.TopFaceIndex);
            // The flue tile also covers the underside. Count upward triangles
            // by their UV centroid, independent of tile-edge rounding.
            var caps = Enumerable.Range(0, body.Triangles.Count / 3).Where(t =>
            {
                int a = body.Triangles[t * 3], b = body.Triangles[t * 3 + 1], c = body.Triangles[t * 3 + 2];
                return tile.Contains((body.Uvs[a] + body.Uvs[b] + body.Uvs[c]) / 3f) &&
                    Vector3.Cross(body.Vertices[b] - body.Vertices[a], body.Vertices[c] - body.Vertices[a]).y > 0;
            }).Select(t => body.Triangles[t * 3]).ToArray();
            Assert.That(caps, Has.Length.EqualTo(2), "A single upward-facing flue quad over the hood.");
            int sx = p.X + (stackX < 0 ? (width - 1) / 2 : stackX);
            int sz = p.Z + (stackZ < 0 ? (depth - 1) / 2 : stackZ);
            var cap = body.Vertices[caps[0]];
            Assert.That(cap.x, Is.InRange((float)sx, sx + 1f));
            Assert.That(cap.z, Is.InRange((float)sz, sz + 1f));
            Assert.That(cap.y, Is.EqualTo(p.Y + rise + (stackX < 0 ? 1 : 2)));
            Assert.That(flames.Vertices.Max(v => v.y), Is.InRange(p.Y + .30f, p.Y + .33f),
                "Only the ember bed should remain in the static mesh.");
            Assert.That(flames.Normals.All(n => n.sqrMagnitude > .99f), Is.True);
            Assert.That(body.Uvs.Count, Is.EqualTo(body.Vertices.Count));
            Assert.That(body.Colors.Count, Is.EqualTo(body.Vertices.Count));
            float area = 0;
            for (int i = 0; i < body.Triangles.Count; i += 3)
            {
                var a = body.Vertices[body.Triangles[i]];
                var b = body.Vertices[body.Triangles[i + 1]];
                var c = body.Vertices[body.Triangles[i + 2]];
                var normal = Vector3.Cross(b - a, c - a);
                Assert.That(normal.sqrMagnitude, Is.GreaterThan(1e-11f), $"Degenerate triangle at {a}");
                if (a.y == b.y && b.y == c.y) continue;
                if (a.y < p.Y + rise + 7.25f / 16 || a.y > p.Y + rise + 1f ||
                    b.y < p.Y + rise + 7.25f / 16 || b.y > p.Y + rise + 1f ||
                    c.y < p.Y + rise + 7.25f / 16 || c.y > p.Y + rise + 1f) continue;
                Assert.That(normal.y, Is.GreaterThanOrEqualTo(0f), "The hood can rise vertically but must never flare out.");
                Assert.That(body.Colors[body.Triangles[i]].r, Is.GreaterThan(.2f),
                    "An exposed hood must receive daylight outside its solid cell.");
                area += normal.y * .5f;
            }
            // The four hips cover the lintel footprint minus one full stack cell.
            float expected = width * depth - 1;
            Assert.That(area, Is.EqualTo(expected).Within(.00002f));
            var mesh = new Mesh();
            var collider = new GameObject("Raised firebox").AddComponent<MeshCollider>();
            try
            {
                mesh.SetVertices(body.Vertices);
                mesh.SetTriangles(body.Triangles, 0);
                collider.sharedMesh = mesh;
                Physics.SyncTransforms();
                var center = new Vector3(p.X + width * .5f + .03125f, p.Y + .8f, p.Z + depth * .5f + .0625f);
                Assert.That(collider.Raycast(new Ray(center - Vector3.forward * depth, Vector3.forward),
                    out _, 2 * depth), Is.False, "No old mantel across the opening.");
                Assert.That(collider.Raycast(new Ray(center - Vector3.right * width, Vector3.right),
                    out _, 2 * width), Is.False, "No partitions between adjoining hearths.");
                Assert.That(collider.Raycast(new Ray(center, Vector3.up), out var lintel, rise + 1), Is.True);
                Assert.That(lintel.point.y, Is.EqualTo(p.Y + rise + 5f / 16).Within(.001f));
            }
            finally
            {
                Object.DestroyImmediate(collider.gameObject);
                Object.DestroyImmediate(mesh);
            }
        }

        [TestCase(0)]
        [TestCase(2)]
        public void OffCenterHoodMeetsAcrossChunkBoundaries(int axis)
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 32), 16, 6401);
            var p = axis == 0 ? new BlockPosition(15, 2, 5) : new BlockPosition(5, 2, 15);
            BuildHearth(world, p, axis == 0 ? 3 : 1, axis == 2 ? 3 : 1, 1, 0, 0);
            Vector3[] Edge(ChunkCoordinate chunk)
            {
                var body = ChunkMeshBuilder.Build(world, B.Default, chunk);
                Assert.That(body.Vertices.All(v => v[axis] >= 16 * (axis == 0 ? chunk.X : chunk.Z) &&
                    v[axis] <= 16 * (1 + (axis == 0 ? chunk.X : chunk.Z))), Is.True);
                // Both courses bridge the chunk seam and stay below the opening.
                float logTop = 2 + (axis == 0 ? 5.25f : 3.625f) / 16;
                Assert.That(body.Vertices.Where(v => v[axis] == 16 && v.y == logTop)
                    .Select(v => v[2 - axis]).Distinct().Count(), Is.GreaterThanOrEqualTo(4));
                return body.Vertices.Where(v => v[axis] == 16 && v.y >= 3 + 7.25f / 16 &&
                    v.y < 3 + 14.25f / 16).Distinct().ToArray();
            }
            var left = Edge(default);
            Assert.That(left.Length, Is.GreaterThanOrEqualTo(2));
            CollectionAssert.AreEquivalent(left, Edge(new ChunkCoordinate(axis == 0 ? 1 : 0, 0, axis == 2 ? 1 : 0)));
        }

        [Test]
        public void SolidWallBehindAChimneyIsVisibleOnlyWhereTheOpeningWasRaised()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var p = new BlockPosition(5, 2, 5);
            BuildHearth(world, p, 1, 1, 1, 0, 0);
            world.SetBlock(new BlockPosition(6, 3, 5), B.Graystone);
            world.SetBlock(new BlockPosition(6, 4, 5), B.Graystone);
            var body = ChunkMeshBuilder.Build(world, B.Default, default);
            int WholeFaces(int y) => Enumerable.Range(0, body.Triangles.Count / 3).Count(i =>
            {
                var a = body.Vertices[body.Triangles[i * 3]];
                var b = body.Vertices[body.Triangles[i * 3 + 1]];
                var c = body.Vertices[body.Triangles[i * 3 + 2]];
                return a.x == 6 && b.x == 6 && c.x == 6 && Mathf.Min(a.y, Mathf.Min(b.y, c.y)) == y &&
                    Mathf.Max(a.y, Mathf.Max(b.y, c.y)) == y + 1;
            });
            Assert.That(WholeFaces(3), Is.EqualTo(2));
            Assert.That(WholeFaces(4), Is.Zero);
        }

        [TestCase(1, 0)]
        [TestCase(3, 1)]
        [TestCase(4, 3)]
        public void FiredBrickStackSitsFlushOnHood(int width, int offset)
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            BuildHearth(world, new BlockPosition(5, 2, 5), width, 1, 1, offset, 0);
            var body = ChunkMeshBuilder.Build(world, B.Default, default);
            var brick = BlockVisualAtlas.GetTileRect(B.FiredBrickBlock);
            var seam = body.Vertices.Where(v => v.y == 4).ToArray();
            Assert.That(seam.Distinct().Count(), Is.EqualTo(4));
            foreach (var corner in seam.Distinct())
            {
                Assert.That(Mathf.Abs(corner.x - 5.5f - offset), Is.EqualTo(.5f));
                Assert.That(Mathf.Abs(corner.z - 5.5f), Is.EqualTo(.5f));
                Assert.That(seam.Count(v => v == corner), Is.GreaterThanOrEqualTo(4), "Two adjoining faces above and below.");
            }
            for (int i = 0; i < body.Triangles.Count; i += 3)
            {
                var a = body.Triangles[i];
                var b = body.Triangles[i + 1];
                var c = body.Triangles[i + 2];
                if (body.Vertices[a].y != 4 && body.Vertices[b].y != 4 && body.Vertices[c].y != 4) continue;
                Assert.That(brick.Contains((body.Uvs[a] + body.Uvs[b] + body.Uvs[c]) / 3), Is.True);
            }
        }

        [Test]
        public void RenderGroveHearthAndChimneyForReview()
        {
            static void Upload(Mesh mesh, ChunkMeshData data)
            {
                mesh.Clear();
                mesh.SetVertices(data.Vertices);
                mesh.SetUVs(0, data.Uvs);
                mesh.SetColors(data.Colors);
                mesh.SetTriangles(data.Triangles, 0);
                if (data.Normals != null && data.Normals.Count == data.Vertices.Count)
                    mesh.SetNormals(data.Normals);
                else mesh.RecalculateNormals();
            }

            string folder = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_MESH_REVIEW");
            if (string.IsNullOrEmpty(folder) || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                return;
            Directory.CreateDirectory(folder);
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var p = new BlockPosition(5, 2, 5);
            for (int x = 3; x <= 7; ++x)
            for (int z = 3; z <= 7; ++z)
                world.SetBlock(new BlockPosition(x, 1, z), B.CutstoneBlock, false);

            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blockiverse/Materials/BlockiverseChunkAtlas.mat");
            var solid = BlockVisualAtlas.CreateMaterial(source, null, "grove");
            var flame = BlockVisualAtlas.CreateCutoutMaterial(source, null, "grove");
            var glass = BlockVisualAtlas.CreateGlassMaterial(source, null, "grove");
            var masonry = new Mesh();
            var fire = new Mesh();
            var capture = new Texture2D(768, 768, TextureFormat.RGB24, false);
            var interior = new Texture2D(1440, 960, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var scene = new PreviewRenderUtility();
            bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                var root = new GameObject("Grove hearth");
                scene.AddSingleGO(root);
                root.AddComponent<MeshFilter>().sharedMesh = masonry;
                var surfaces = root.AddComponent<MeshRenderer>();
                surfaces.sharedMaterial = solid;
                var core = new GameObject("Passable flame");
                core.transform.SetParent(root.transform, false);
                core.AddComponent<MeshFilter>().sharedMesh = fire;
                core.AddComponent<MeshRenderer>().sharedMaterial = flame;
                // Geometry is already in world coordinates. Only the light
                // receives the emitter offset, leaving the flame in the grate.
                var sourceObject = new GameObject("Firelight");
                sourceObject.transform.SetParent(core.transform, false);
                var point = sourceObject.AddComponent<Light>();
                var second = new GameObject("Joined firelight").AddComponent<Light>();
                second.transform.SetParent(core.transform, false);
                scene.camera.orthographic = true;
                scene.camera.nearClipPlane = .05f;
                scene.camera.farClipPlane = 30;
                scene.camera.clearFlags = CameraClearFlags.SolidColor;
                scene.camera.backgroundColor = new Color(.15f, .21f, .26f);
                scene.camera.transform.rotation = Quaternion.Euler(16, -21, 0);
                scene.lights[0].transform.rotation = Quaternion.Euler(55, 28, 0);
                scene.lights[0].intensity = 1;
                scene.lights[1].intensity = .22f;
                scene.ambientColor = Color.gray;
                var particles = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blockiverse/Materials/BlockiverseVfxParticle.mat");
                Assert.That(particles, Is.Not.Null);
                var fx = new GameObject("Fixture flames");
                fx.transform.SetParent(root.transform, false);
                var sprites = fx.AddComponent<FixtureFlames>();
                void Setup(VoxelWorld sourceWorld, BlockPosition start, int w, int d, int rise)
                {
                    sprites.Configure(scene.camera.transform, particles, false);
                    for (int x = 0; x < w; x++)
                    for (int z = 0; z < d; z++)
                    {
                        var pos = start + new BlockPosition(x, 0, z);
                        if (sourceWorld.GetBlock(pos) == B.Fireplace && FireplaceFuel.Lit(sourceWorld.GetBlockState(pos)))
                            sprites.AddHearth(pos, HearthLayout.Connections(sourceWorld, pos, B.Fireplace, true), rise);
                    }
                }
                byte[] SaveStill(string name, Texture2D target = null)
                {
                    if ((name == "installed_common_room" || name == "lantern_detail") &&
                        System.Environment.GetEnvironmentVariable("BLOCKIVERSE_FLAME_VIDEO") == "1")
                    {
                        for (int frame = 0; frame < 180; frame++)
                            Frame(name + frame.ToString("D3"), target, 1.72f + frame / 30f);
                    }
                    return Frame(name, target, 1.72f);
                }
                byte[] Frame(string name, Texture2D target, float seconds)
                {
                    sprites.Sample(seconds);
                    target ??= capture;
                    var rect = new Rect(0, 0, target.width, target.height);
                    scene.BeginPreview(rect, GUIStyle.none);
                    scene.Render(allowScriptableRenderPipeline: true);
                    var rendered = (RenderTexture)scene.EndPreview();
                    RenderTexture.active = rendered;
                    target.ReadPixels(rect, 0, 0);
                    if (!rendered.sRGB && QualitySettings.activeColorSpace == ColorSpace.Linear)
                        target.SetPixels(target.GetPixels().Select(c => c.gamma).ToArray());
                    target.Apply();
                    RenderTexture.active = previous;
                    var png = target.EncodeToPNG();
                    File.WriteAllBytes(Path.Combine(folder, name + ".png"), png);
                    Assert.That(target.GetPixels32().Distinct().Take(32).Count(), Is.EqualTo(32));
                    return png;
                }
                static void PlaceLight(Light lamp, VoxelWorld room, BlockPosition cell, BlockId id)
                {
                    lamp.type = LightType.Point;
                    lamp.color = GlowwickLightManager.LightColorForBlock(id);
                    lamp.range = GlowwickLightManager.GetLightRange(id);
                    lamp.intensity = GlowwickLightManager.GetLightIntensity(id);
                    lamp.transform.position = new Vector3(cell.X, cell.Y, cell.Z) +
                        VoxelLightSampler.EmitterOffset(room, B.Default, cell, id);
                }
                byte[] unlit = null;
                var east = new BlockPosition(p.X + 1, p.Y, p.Z);
                foreach (var (name, id, lit, chimney, join, secondLit) in new[]
                {
                    ("fireplace_unlit", B.Fireplace, false, false, false, false),
                    ("fireplace_lit", B.Fireplace, true, false, false, false),
                    ("fireplace_chimney", B.Fireplace, true, true, false, false),
                    ("fireplace_cold_extension", B.Fireplace, true, false, true, false),
                    ("fireplace_pair", B.Fireplace, true, false, true, true),
                    ("campfire_single", B.Campfire, true, false, false, false),
                    ("campfire_pair", B.Campfire, true, false, true, true)
                })
                {
                    world.SetBlock(new BlockPosition(p.X, p.Y + 1, p.Z), chimney ? B.Chimney : B.Air, false);
                    world.SetBlock(p, id, false, id == B.Campfire ? 0 :
                        lit ? FireplaceFuel.FullState : FireplaceFuel.EmptyState);
                    if (!join) world.SetBlock(east, B.Air, false);
                    if (join)
                        world.SetBlock(east, id, false, id == B.Campfire ? 0 :
                            secondLit ? FireplaceFuel.FullState : FireplaceFuel.EmptyState);
                    var body = ChunkMeshBuilder.Build(world, B.Default, default, out _, out var passable);
                    Upload(masonry, body);
                    core.SetActive(lit);
                    if (lit) Upload(fire, passable);
                    second.enabled = secondLit;
                    PlaceLight(point, world, p, id);
                    PlaceLight(second, world, east, id);
                    scene.camera.orthographicSize = chimney || join ? 1.36f : .91f;
                    scene.camera.transform.position = point.transform.position + Vector3.right * (join ? .5f : 0) +
                        Vector3.up * (chimney ? .5f : 0) - scene.camera.transform.forward * 10;
                    Setup(world, p, join ? 2 : 1, 1, 0);
                    if (name == "campfire_single" && System.Environment.GetEnvironmentVariable("BLOCKIVERSE_CAMP_VIDEO") == "1")
                    {
                        var atm = root.AddComponent<BlockiverseLocalAtmosphere>();
                        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                        var type = atm.GetType();
                        var plume = (ParticleSystem)type.GetMethod("CreateSystem", flags).Invoke(atm,
                            new object[] { "Campfire plume", particles, 48, false });
                        type.GetField("campfire", flags).SetValue(atm, plume);
                        var emit = type.GetMethod("HearthFlames", flags);
                        var tip = new Vector3(p.X + .5f, p.Y + .17f, p.Z + .5f);
                        scene.camera.transform.position = tip + Vector3.up * .32f - scene.camera.transform.forward * 10;
                        for (int tick = 0; tick < 420; tick++)
                        {
                            if (tick % 3 == 0) emit.Invoke(atm, new object[] { tip, tick % 15 == 0 });
                            plume.Simulate(1f / 60f, false, false, false);
                            if (tick >= 60 && tick % 2 == 0)
                            {
                                Assert.That(plume.particleCount, Is.GreaterThan(5));
                                Frame("camp" + ((tick - 60) / 2).ToString("D3"), capture, tick / 60f);
                            }
                        }
                        plume.gameObject.SetActive(false);
                    }
                    var png = SaveStill(name);
                    if (!lit) unlit = png;
                    else if (!chimney) Assert.That(png.SequenceEqual(unlit), Is.False);
                }

                var lamps = new[] { point, second, new GameObject("Third firelight").AddComponent<Light>(),
                    new GameObject("Fourth firelight").AddComponent<Light>() };
                for (int i = 2; i < lamps.Length; ++i) lamps[i].transform.SetParent(core.transform, false);
                var anchor = new BlockPosition(4, 2, 5);
                foreach (var (name, width, depth, rise, stackX, stackZ) in new[]
                {
                    ("fireplace_hood_center", 3, 1, 1, 1, 0),
                    ("fireplace_hood_side", 3, 1, 1, 0, 0),
                    ("fireplace_hood_tall", 3, 1, 2, 1, 0),
                    ("fireplace_hood_default", 3, 1, 1, -1, -1),
                    ("fireplace_hood_square", 2, 2, 1, 0, 0),
                    ("example_cottage", 1, 1, 1, 0, 0),
                    ("example_common_room", 3, 1, 1, 1, 0),
                    ("example_offset", 4, 1, 1, 3, 0),
                    ("example_hall", 3, 1, 3, 1, 0)
                })
                {
                    var room = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
                    for (int x = 0; x < 11; ++x)
                    for (int z = 0; z < 11; ++z)
                        room.SetBlock(new BlockPosition(x, 1, z), x >= 3 && x <= 7 && z >= 4 && z <= 7
                            ? B.CutstoneBlock : B.WorkPlank, false);
                    BuildHearth(room, anchor, width, depth, rise, stackX, stackZ);
                    bool example = name.StartsWith("example_", System.StringComparison.Ordinal);
                    if (example) room.SetBlock(anchor + new BlockPosition(stackX, rise + 2, stackZ), B.Chimney, false);
                    var body = ChunkMeshBuilder.Build(room, B.Default, default, out _, out var passable);
                    Upload(masonry, body);
                    Upload(fire, passable);
                    for (int i = 0; i < lamps.Length; ++i)
                    {
                        lamps[i].enabled = i < width * depth;
                        if (lamps[i].enabled)
                            PlaceLight(lamps[i], room, anchor + new BlockPosition(i % width, 0, i / width), B.Fireplace);
                    }
                    float height = rise + (example ? 3 : stackX < 0 ? 1 : 2);
                    scene.camera.orthographicSize = example ? .6f * height + .18f : rise == 2 ? 2.48f : 2.02f;
                    scene.camera.transform.rotation = Quaternion.Euler(16, -24, 0);
                    var focus = new Vector3(anchor.X + width * .5f, anchor.Y + height * .46f, anchor.Z + depth * .5f);
                    scene.camera.transform.position = focus - scene.camera.transform.forward * 10;
                    Setup(room, anchor, width, depth, rise);
                    SaveStill(name);
                }

                // Walk-up views use the same three submeshes as the game. The fire,
                // windows, wall lamps and foreground furniture all belong to one room.
                surfaces.sharedMaterials = new[] { solid, flame, glass };
                var sconces = new[] { new GameObject("West lantern").AddComponent<Light>(),
                    new GameObject("East lantern").AddComponent<Light>() };
                foreach (var light in sconces) light.transform.SetParent(root.transform, false);
                scene.camera.orthographic = false;
                scene.camera.aspect = (float)interior.width / interior.height;
                scene.camera.backgroundColor = new Color(.49f, .67f, .8f);
                scene.lights[0].transform.rotation = Quaternion.Euler(34, 26, 0);
                scene.lights[0].color = new Color(.93f, .96f, 1f);
                scene.lights[1].transform.rotation = Quaternion.Euler(20, -55, 0);
                scene.ambientColor = new Color(.45f, .49f, .54f);

                foreach (var (name, width, rise, stack, eyeX, range, halfHeight) in new[]
                {
                    ("cottage", 1, 1, 0, .86f, 4.8f, 2.04f),
                    ("common_room", 3, 1, 1, -1.12f, 5.7f, 2.55f),
                    ("offset", 4, 1, 3, 1.36f, 6.18f, 2.89f),
                    ("hall", 3, 3, 1, -1.67f, 7.1f, 3.57f)
                })
                {
                    const int floor = 2, back = 12, grate = back - 1;
                    bool cottage = width == 1, hall = rise > 1, kitchen = width == 4;
                    int start = (16 - width) / 2, end = start + width - 1;
                    int lintel = floor + rise + 2;
                    int west = start - 1, eastWall = end + 1;
                    var room = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
                    void Put(int x, int y, int z, BlockId block) =>
                        room.SetBlock(new BlockPosition(x, y, z), block, false);
                    var baseCell = new BlockPosition(start, floor, grate);
                    BuildHearth(room, baseCell, width, 1, rise, stack, 0);
                    for (int y = floor + rise + 2; y <= lintel + 3; ++y)
                        Put(start + stack, y, grate, B.Chimney);

                    // Stone hearth apron inlaid in the boards. Keep the front open
                    // to the viewpoint and put the fireback one cell behind the grate.
                    for (int x = 0; x < 16; ++x)
                    {
                        int bay = x < start ? start - x : x > end ? x - end : 0;
                        bool timber = bay == 1 || bay == (hall ? 4 : 3);
                        bool window = bay == 2 || (hall && bay == 3);
                        for (int z = 0; z <= back; ++z)
                        {
                            bool apron = bay <= 1 && z >= grate - (hall ? 2 : 1);
                            Put(x, floor - 1, z, !apron ? B.WorkPlank :
                                bay == 1 || z == grate - (hall ? 2 : 1) ? B.DarkSlate : B.CutstoneBlock);
                        }
                        for (int y = floor; y <= lintel + 2; ++y)
                        {
                            BlockId panel = cottage ? B.WorkPlank : hall ? B.CutstoneBlock : B.WhiteLimestone;
                            if (timber) panel = B.BranchwoodLog;
                            else if (y == floor || y == lintel) panel = B.CharredLog;
                            else if (window && y < lintel) panel = B.ClearpaneGlass;
                            if (bay == 0 && y <= floor + rise) panel = kitchen ? B.FiredBrickBlock : B.DarkSlate;
                            Put(x, y, back, panel);
                        }
                        if (x != start + stack) Put(x, lintel, grate, timber ? B.CharredLog : B.SmoothBranchwood);
                        if (timber)
                            for (int z = 1; z < grate; ++z) Put(x, lintel, z, B.BranchwoodLog);

                        // The windows look onto a garden beyond the sill.
                        for (int z = back + 1; z <= 15; ++z) Put(x, floor - 1, z, B.MeadowTurf);
                        if (bay >= 2 && bay <= 4)
                        {
                            Put(x, floor, 15, B.Leafmoss);
                            if (bay == 3) Put(x, floor + 1, 15, B.Leafmoss);
                        }
                    }

                    // Recess the communal fireplaces between shoulders and leave
                    // the small cottage stove proud of the timber wall.
                    for (int i = 0; i < 2; ++i)
                    {
                        int side = i == 0 ? west : eastWall;
                        if (!cottage)
                        {
                            for (int y = floor; y < lintel; ++y)
                                Put(side, y, grate, y > floor + rise ? B.BranchwoodLog :
                                    y == floor ? B.DarkSlate : B.CutstoneBlock);
                        }
                        var lamp = new BlockPosition(side, hall ? 4 : 3, cottage ? grate : grate - 1);
                        room.SetBlock(lamp, B.Lantern, false);
                        PlaceLight(sconces[i], room, lamp, B.Lantern);
                    }
                    if (cottage)
                    {
                        Put(west - 1, floor, grate, B.Shelf);
                        Put(west, floor, grate - 1, B.ReedBasket);
                        Put(eastWall + 1, floor, grate, B.StorageCrate);
                        Put(eastWall + 1, floor + 1, grate, B.PantryJar);
                        Put(eastWall, floor, grate - 2, B.Stool);
                    }
                    else if (kitchen)
                    {
                        // A cutting station, rack and crock on one counter and
                        // pantry storage on the return opposite it.
                        Put(west - 1, floor, grate, B.WorkPlank);
                        Put(west - 1, floor + 1, grate, B.ToolRack);
                        Put(west, floor, grate - 1, B.PrepBoard);
                        Put(west, floor, grate - 2, B.ReedBasket);
                        Put(eastWall + 1, floor, grate, B.StorageCrate);
                        Put(eastWall + 1, floor + 1, grate, B.PantryJar);
                        Put(eastWall, floor, grate - 1, B.BuildTable);
                        Put(eastWall, floor, grate - 2, B.Stool);
                    }
                    else
                    {
                        foreach (int direction in new[] { -1, 1 })
                        {
                            int side = direction == -1 ? west : eastWall;
                            int seat = hall ? side + direction : side;
                            Put(side + direction, floor, grate, hall ? B.ToolRack : B.Shelf);
                            Put(seat, floor, grate - 1, B.Table);
                            Put(seat, floor, grate - 2, hall ? B.Bench : B.Stool);
                            if (!hall) continue;
                            Put(seat + direction, floor, grate - 1, B.Table);
                            Put(seat + direction, floor, grate - 2, B.Bench);
                            Put(seat + direction * 2, floor, grate, B.StorageCrate);
                        }
                    }

                    var body = ChunkMeshBuilder.Build(room, B.Default, default, out _, out var passable,
                        emitters: new VoxelEmitterIndex(room, B.Default));
                    Assert.That(body.GlassTriangleCount, Is.Positive);
                    Assert.That(passable.Triangles.Count, Is.Positive);
                    Upload(masonry, body);
                    masonry.subMeshCount = 3;
                    masonry.SetTriangles(body.CutoutTriangles, 1);
                    masonry.SetTriangles(body.GlassTriangles, 2);
                    Upload(fire, passable);
                    for (int i = 0; i < lamps.Length; ++i)
                    {
                        lamps[i].enabled = i < width;
                        if (lamps[i].enabled)
                            PlaceLight(lamps[i], room, baseCell + new BlockPosition(i, 0, 0), B.Fireplace);
                    }
                    var aim = new Vector3(start + width * .5f, floor + halfHeight * .63f, grate + .25f);
                    var eye = new Vector3(aim.x + eyeX, floor + (hall ? 1.92f : 1.6f), aim.z - range);
                    scene.camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye));
                    scene.camera.fieldOfView = 2 * Mathf.Rad2Deg * Mathf.Atan(halfHeight / Vector3.Distance(eye, aim));
                    Setup(room, baseCell, width, 1, rise);
                    for (int i = 0; i < 2; i++)
                        sprites.AddLantern(room, new BlockPosition(i == 0 ? west : eastWall, hall ? 4 : 3,
                            cottage ? grate : grate - 1), eye);
                    SaveStill("installed_" + name, interior);
                    if (name == "common_room")
                    {
                        var focus = sconces[0].transform.position;
                        var near = focus + new Vector3(.29f, .05f, -.63f);
                        scene.camera.transform.SetPositionAndRotation(near, Quaternion.LookRotation(focus - near));
                        scene.camera.fieldOfView = 42;
                        SaveStill("lantern_detail", interior);
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                ShaderUtil.allowAsyncCompilation = asyncCompilation;
                scene.Cleanup();
                foreach (var asset in new Object[] { masonry, fire, solid, flame, glass, capture, interior })
                    Object.DestroyImmediate(asset);
            }
        }
    }
}
