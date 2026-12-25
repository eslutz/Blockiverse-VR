using System.Collections.Generic;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Tests.EditMode
{
    public sealed class DistantChunkMeshEditModeTests
    {
        static readonly BlockRegistry Registry = BlockRegistry.Default;
        readonly List<Object> made = new();

        [TearDown]
        public void CleanUp()
        {
            for (int i = made.Count - 1; i >= 0; i--) if (made[i] != null) Object.DestroyImmediate(made[i]);
            made.Clear();
        }

        [Test]
        public void AFlatFieldBecomesOneFacePerSideThatRepeatsItsTile()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 1);
            Fill(world, Vector3Int.zero, new Vector3Int(15, 3, 15), BlockRegistry.Graystone);
            Build(world, default);
            Assert.That(DistantChunkMesh.SolidIndices.Count, Is.EqualTo(6 * 6));
            Assert.That(DistantChunkMesh.WaterIndices, Is.Empty);
            var top = DistantChunkMesh.Vertices.Where(v => v.Ny > 0).ToArray();
            Assert.That(top.Select(v => Mathf.HalfToFloat(v.U)).Max(), Is.EqualTo(16));
            Assert.That(top.Select(v => Mathf.HalfToFloat(v.V)).Max(), Is.EqualTo(16));
            Assert.That(top.All(v => Mathf.Abs(v.Position.y - 4) < 1e-4f), Is.True);
            foreach (var v in DistantChunkMesh.Vertices)
                Assert.That(v.Position.x is > -.03f and < 16.03f && v.Position.z is > -.03f and < 16.03f, Is.True);
        }

        [Test]
        public void SolidLeavesAndWaterHideWhatTheyTouch()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 1);
            Fill(world, new Vector3Int(4, 4, 4), new Vector3Int(8, 8, 8), BlockRegistry.Leafmoss);
            world.SetBlock(new BlockPosition(6, 6, 6), BlockRegistry.BranchwoodLog);
            var full = Build(world, default);
            Assert.That(full.CutoutTriangleCount, Is.GreaterThan(600), "Setup: the full canopy keeps its inside.");
            Assert.That(Area(DistantChunkMesh.SolidIndices), Is.EqualTo(6 * 25).Within(5), "Only the outside of the canopy is left, plus the overlap.");

            world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 1);
            Fill(world, Vector3Int.zero, new Vector3Int(15, 5, 15), BlockRegistry.PaleSand);
            Fill(world, new Vector3Int(2, 2, 2), new Vector3Int(13, 5, 13), BlockRegistry.Freshwater);
            Build(world, default);
            Assert.That(DistantChunkMesh.WaterIndices.Count, Is.EqualTo(6), "One flat lake.");
            Assert.That(DistantChunkMesh.SolidIndices.Select(i => DistantChunkMesh.Vertices[i]).Where(v => v.Position is { x: > 1.5f and < 14.5f, z: > 1.5f and < 14.5f })
                .All(v => v.Position.y > 5.9f), Is.True, "No bed or bank below the surface.");
        }

        // Near water is clear. The bed of the next, far chunk is gone, so something has to end the view.
        [Test]
        public void ALakeThatCrossesAChunkBorderIsClosedThere()
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), 16, 1);
            Fill(world, Vector3Int.zero, new Vector3Int(31, 5, 15), BlockRegistry.PaleSand);
            Fill(world, new Vector3Int(4, 2, 4), new Vector3Int(27, 5, 11), BlockRegistry.Freshwater);
            foreach (int x in new[] { 0, 1 })
            {
                Build(world, new ChunkCoordinate(x, 0, 0));
                var wall = DistantChunkMesh.WaterIndices.Where(i => DistantChunkMesh.Vertices[i].Family < 0).ToList();
                Assert.That(Area(wall), Is.EqualTo(8 * 4).Within(1));
                foreach (int i in wall)
                {
                    var v = DistantChunkMesh.Vertices[i];
                    Assert.That((v.Position.x, (int)v.Nx), Is.EqualTo((16f, x == 0 ? 127 : -127)));
                }
            }
            // The bank under the border keeps its side, for clear water next to it.
            world.SetBlock(new BlockPosition(16, 4, 6), BlockRegistry.PaleSand);
            Build(world, new ChunkCoordinate(1, 0, 0));
            Assert.That(DistantChunkMesh.SolidIndices.Any(i => DistantChunkMesh.Vertices[i] is { Nx: < 0, Position: { x: 16, y: > 3.9f and < 4.1f } }), Is.True);
        }

        // Real terrain: joining may neither lose nor invent any surface, in any direction or tile.
        [Test]
        public void GeneratedTerrainKeepsEveryVisibleSurface()
        {
            var preset = new SurvivalTerrainPreset(Registry, WorldGenerationSettings.CreateSurvivalTerrain(96, 128, 96, 16, 6401));
            var world = preset.GenerateNewWorld();
            var sky = new VoxelSkyLightMap(world, Registry);
            long before = 0, after = 0;
            for (int y = 2; y < 7; y++) for (int z = 0; z < 6; z++) for (int x = 0; x < 6; x++)
            {
                var chunk = new ChunkCoordinate(x, y, z);
                if (world.IsChunkEmpty(chunk)) continue;
                var full = ChunkMeshBuilder.Build(world, Registry, chunk, out var fluid, out _, sky);
                var expected = new Dictionary<(int, int, int, int), float>();
                Expect(full.Triangles, full, false);
                if (full.CutoutTriangles != null) Expect(full.CutoutTriangles, full, false);
                Expect(fluid.Triangles, fluid, true);
                before += full.TriangleCount + full.CutoutTriangleCount + fluid.TriangleCount;
                Assert.That(DistantChunkMesh.Build(world, Registry, chunk, full, fluid), Is.True);
                after += (DistantChunkMesh.SolidIndices.Count + DistantChunkMesh.WaterIndices.Count) / 3;
                var actual = new Dictionary<(int, int, int, int), float>();
                Actual(DistantChunkMesh.SolidIndices, false);
                Actual(DistantChunkMesh.WaterIndices, true);
                Assert.That(actual.Keys, Is.EquivalentTo(expected.Keys), chunk.ToString());
                foreach (var pair in expected)
                    Assert.That(actual[pair.Key], Is.EqualTo(pair.Value).Within(pair.Value * .09f + .01f), $"{chunk} {pair.Key}");

                void Expect(List<int> triangles, ChunkMeshData data, bool water)
                {
                    for (int i = 0; i < triangles.Count; i += 3)
                    {
                        Vector3 a = data.Vertices[triangles[i]], b = data.Vertices[triangles[i + 1]], c = data.Vertices[triangles[i + 2]];
                        var normal = Vector3.Cross(b - a, c - a);
                        if (!water && Hidden(a, b, c, normal.normalized)) continue;
                        Vector2 uv = (data.Uvs[triangles[i]] + data.Uvs[triangles[i + 1]] + data.Uvs[triangles[i + 2]]) / 3;
                        Add(expected, normal, uv, water);
                    }
                }

                bool Hidden(Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
                {
                    var beside = (a + b + c) / 3 + normal * .5f;
                    // The next column may be drawn in full.
                    if (Mathf.FloorToInt(beside.x / 16) != x || Mathf.FloorToInt(beside.z / 16) != z) return false;
                    var at = new BlockPosition(Mathf.FloorToInt(beside.x), Mathf.FloorToInt(beside.y), Mathf.FloorToInt(beside.z));
                    if (!world.Contains(at)) return false;
                    var block = world.GetBlock(at);
                    return Registry.Get(block).RenderShape == BlockRenderShape.CutoutCube || FluidBlocks.IsSource(block);
                }

                void Actual(IReadOnlyList<ushort> triangles, bool water)
                {
                    var v = DistantChunkMesh.Vertices;
                    for (int i = 0; i < triangles.Count; i += 3)
                    {
                        var a = v[triangles[i]];
                        if (a.Family < 0) continue; // The wall that closes a lake.
                        Add(actual, Vector3.Cross(v[triangles[i + 1]].Position - a.Position, v[triangles[i + 2]].Position - a.Position),
                            new Vector2(a.TileU, a.TileV) / 65535f + new Vector2(.01f, .01f), water);
                    }
                }
            }
            TestContext.WriteLine($"{before} triangles became {after}");
            Assert.That(after, Is.LessThan(before / 3));

            static void Add(Dictionary<(int, int, int, int), float> areas, Vector3 cross, Vector2 uv, bool water)
            {
                var n = Vector3Int.RoundToInt(cross.normalized);
                var key = (n.x + n.y * 3 + n.z * 9, water ? -1 : Mathf.FloorToInt(uv.x * BlockVisualAtlas.Columns), water ? -1 : Mathf.FloorToInt(uv.y * BlockVisualAtlas.Rows), water ? 1 : 0);
                areas[key] = areas.GetValueOrDefault(key) + cross.magnitude / 2;
            }
        }

        [Test]
        public void OnlyFarChunksUseItAndDiggingNearbyDoesNotPayForIt()
        {
            var world = new VoxelWorld(new WorldBounds(256, 16, 16), 16, 1);
            Fill(world, Vector3Int.zero, new Vector3Int(255, 3, 15), BlockRegistry.PaleSand);
            Fill(world, new Vector3Int(200, 3, 2), new Vector3Int(205, 3, 9), BlockRegistry.Freshwater);
            world.SetBlock(new BlockPosition(230, 4, 8), BlockRegistry.ClearpaneGlass);
            var head = Make(new GameObject("Head")).transform;
            head.position = new Vector3(8, 6, 8);
            var terrain = Make(new GameObject("Terrain")).AddComponent<VoxelWorldRenderer>();
            terrain.Configure(world, Registry, Atlas(), -1, localViewer: head);
            terrain.UpdateVisibility();
            for (int x = 0; x < 16; x++)
            {
                bool far = x >= 7 && x != 14;
                Assert.That(terrain.IsDistant(new ChunkCoordinate(x, 0, 0)), Is.EqualTo(far), "Column " + x + ". A window keeps its chunk in full.");
                Check(x, far);
            }
            var lake = Child(12, "Distant").GetComponent<MeshRenderer>();
            Assert.That(lake.sharedMaterials.Length, Is.EqualTo(2));
            Assert.That(lake.sharedMaterials.All(m => m.IsKeywordEnabled(BlockVisualAtlas.DistantShaderKeyword) && m.renderQueue < BlockVisualAtlas.SkyRenderQueue), Is.True);
            Assert.That(lake.sharedMaterials.Any(m => m.GetShaderPassEnabled("SRPDefaultUnlit") || m.GetShaderPassEnabled("ShadowCaster") || m.GetShaderPassEnabled("DepthOnly")), Is.False,
                "Those passes read a full vertex.");
            Assert.That(Child(12, null).GetComponent<MeshCollider>().sharedMesh.vertexCount, Is.GreaterThan(1000), "Collision keeps every face.");

            Assert.That(Child(0, "Distant"), Is.Null);
            world.SetBlock(new BlockPosition(3, 3, 3), BlockRegistry.Air);
            terrain.RebuildDirty();
            Assert.That(Child(0, "Distant"), Is.Null, "A close edit must not build the far picture.");

            head.position = new Vector3(248, 6, 8);
            terrain.UpdateVisibility();
            Check(0, false);
            Assert.That(terrain.PendingDistantCount, Is.EqualTo(3), "The three columns next to the old place.");
            var revisions = terrain.ChunkRevisions(new ChunkCoordinate(0, 0, 0));
            terrain.ProcessPendingDistant(100);
            Assert.That(terrain.PendingVisualRebuildCount + terrain.PendingColliderRebuildCount, Is.Zero);
            Assert.That(terrain.ChunkRevisions(new ChunkCoordinate(0, 0, 0)), Is.EqualTo(revisions), "The surface and its collision were current.");
            Check(0, true);
            Check(12, false);

            // Walking back and forth over one border must not flip a column.
            head.position = new Vector3(6.9f * 16, 6, 8);
            terrain.UpdateVisibility();
            Assert.That(terrain.IsDistant(new ChunkCoordinate(0, 0, 0)), Is.True);
            head.position = new Vector3(5.5f * 16, 6, 8);
            terrain.UpdateVisibility();
            Check(0, false);
            head.position = new Vector3(6.5f * 16, 6, 8);
            terrain.UpdateVisibility();
            Check(0, false);

            // The rig can go away before the world does.
            Object.DestroyImmediate(head.gameObject);
            world.SetBlock(new BlockPosition(250, 3, 3), BlockRegistry.Air);
            terrain.RebuildDirty();
            terrain.UpdateVisibility();
            Assert.That(terrain.PendingVisualRebuildCount, Is.Zero);

            void Check(int x, bool far)
            {
                var distant = Child(x, "Distant");
                Assert.That(distant != null && !distant.GetComponent<MeshRenderer>().forceRenderingOff, Is.EqualTo(far), "Column " + x);
                var surface = Child(x, null).GetComponentsInChildren<MeshRenderer>().Single(r => r.enabled && r.name != "Fluid" && r.name != "Distant" && r.name != "Foliage");
                Assert.That(surface.shadowCastingMode, Is.EqualTo(far ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On), "Column " + x);
                var fluid = Child(x, "Fluid");
                if (fluid != null) Assert.That(fluid.GetComponent<MeshRenderer>().forceRenderingOff, Is.EqualTo(far));
            }

            Transform Child(int x, string name)
            {
                var chunk = terrain.transform.Find($"Chunk {x},0,0");
                return name == null ? chunk : chunk.Find(name);
            }
        }

        static ChunkMeshData Build(VoxelWorld world, ChunkCoordinate chunk)
        {
            var full = ChunkMeshBuilder.Build(world, Registry, chunk, out var fluid, out _);
            Assert.That(DistantChunkMesh.Build(world, Registry, chunk, full, fluid), Is.True);
            return full;
        }

        static float Area(IReadOnlyList<ushort> triangles)
        {
            float area = 0;
            for (int i = 0; i < triangles.Count; i += 3)
            {
                Vector3 a = DistantChunkMesh.Vertices[triangles[i]].Position;
                area += Vector3.Cross(DistantChunkMesh.Vertices[triangles[i + 1]].Position - a, DistantChunkMesh.Vertices[triangles[i + 2]].Position - a).magnitude / 2;
            }
            return area;
        }

        static void Fill(VoxelWorld world, Vector3Int from, Vector3Int to, BlockId block)
        {
            for (int y = from.y; y <= to.y; y++) for (int z = from.z; z <= to.z; z++) for (int x = from.x; x <= to.x; x++)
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
