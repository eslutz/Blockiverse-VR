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
        static readonly DistantChunkMesh distant = new();
        static readonly BlockRegistry Registry = BlockRegistry.Default;
        readonly List<Object> made = new();

        [TearDown]
        public void CleanUp()
        {
            for (int i = made.Count - 1; i >= 0; i--) if (made[i] != null) Object.DestroyImmediate(made[i]);
            made.Clear();
        }

        [TestCase(4, 0, 0)]
        [TestCase(0, 1, 0)]
        [TestCase(0, 0, 4)]
        public void PartialEdgesKeepTheFullMesh(int x, int y, int z)
        {
            var world = new VoxelWorld(new WorldBounds(65, 17, 65), 16, 1);
            var chunk = new ChunkCoordinate(x, y, z);
            world.SetBlock(new BlockPosition(x * 16, y * 16, z * 16), BlockRegistry.Graystone);
            var full = ChunkMeshBuilder.Build(world, Registry, chunk, out var fluid, out _);
            Assert.That(full.FaceCount, Is.Positive);
            Assert.That(distant.Build(world, Registry, chunk, full, fluid), Is.False);
            Assert.That(distant.Build(world, Registry, chunk, full, fluid, coarse: true), Is.False);
        }

        [TestCase(-1)]
        [TestCase(5)]
        public void CompleteFrontierSectionsUseTheFarMeshOnlyWhileLoaded(int x)
        {
            var world = new VoxelWorld(new WorldBounds(65, 17, 65), 16, 1);
            var chunk = new ChunkCoordinate(x, 0, 0);
            world.LoadFrontierColumn(x, 0);
            world.SetBlock(new BlockPosition(x * 16, 2, 2), BlockRegistry.Graystone);
            var full = ChunkMeshBuilder.Build(world, Registry, chunk, out var fluid, out _);
            Assert.That(distant.Build(world, Registry, chunk, full, fluid), Is.True);
            Assert.That(distant.SolidIndices, Is.Not.Empty);
            world.UnloadFrontierColumn(x, 0);
            Assert.That(distant.Build(world, Registry, chunk, full, fluid), Is.False);
        }

        [Test]
        public void AFlatFieldBecomesOneFacePerSideThatRepeatsItsTile()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 1);
            Fill(world, Vector3Int.zero, new Vector3Int(15, 3, 15), BlockRegistry.Graystone);
            Build(world, default);
            Assert.That(distant.SolidIndices.Count, Is.EqualTo(6 * 6));
            Assert.That(distant.WaterIndices, Is.Empty);
            var top = distant.Vertices.Where(v => v.Ny > 0).ToArray();
            Assert.That(top.Select(v => Mathf.HalfToFloat(v.U)).Max(), Is.EqualTo(16));
            Assert.That(top.Select(v => Mathf.HalfToFloat(v.V)).Max(), Is.EqualTo(16));
            Assert.That(top.All(v => Mathf.Abs(v.Position.y - 4) < 1e-4f), Is.True);
            foreach (var v in distant.Vertices)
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
            Assert.That(Area(distant.SolidIndices), Is.EqualTo(6 * 25).Within(5), "Only the outside of the canopy is left, plus the overlap.");

            world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 1);
            Fill(world, Vector3Int.zero, new Vector3Int(15, 5, 15), BlockRegistry.PaleSand);
            Fill(world, new Vector3Int(2, 2, 2), new Vector3Int(13, 5, 13), BlockRegistry.Freshwater);
            Build(world, default);
            Assert.That(distant.WaterIndices.Count, Is.EqualTo(6), "One flat lake.");
            Assert.That(distant.SolidIndices.Select(i => distant.Vertices[i]).Where(v => v.Position is { x: > 1.5f and < 14.5f, z: > 1.5f and < 14.5f })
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
                var wall = distant.WaterIndices.Where(i => distant.Vertices[i].Family < 0).ToList();
                Assert.That(Area(wall), Is.EqualTo(8 * 4).Within(1));
                foreach (int i in wall)
                {
                    var v = distant.Vertices[i];
                    Assert.That((v.Position.x, (int)v.Nx), Is.EqualTo((16f, x == 0 ? 127 : -127)));
                }
            }
            // The bank under the border keeps its side, for clear water next to it.
            world.SetBlock(new BlockPosition(16, 4, 6), BlockRegistry.PaleSand);
            Build(world, new ChunkCoordinate(1, 0, 0));
            Assert.That(distant.SolidIndices.Any(i => distant.Vertices[i] is { Nx: < 0, Position: { x: 16, y: > 3.9f and < 4.1f } }), Is.True);
        }

        // Real terrain: joining may neither lose nor invent any surface, in any direction or tile.
        [Test]
        public void PathSurfacesCoarsenToASingleCoverWithoutFineStrips()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var cell = new BlockPosition(4, 5, 6);
            world.SetBlock(cell, BlockRegistry.MeadowTurf, false, BlockState.PathState(PathSurface.Gravel));
            var full = ChunkMeshBuilder.Build(world, Registry, default, out var fluid, out _);
            Assert.That(distant.Build(world, Registry, default, full, fluid, coarse: true), Is.True);
            Assert.That(distant.HasCoarse, Is.True);
            Assert.That(distant.CoarseSolidIndices.Count, Is.EqualTo(6 * 6), "One solid cube at coarse detail.");
            Assert.That(distant.SolidIndices.Count, Is.GreaterThan(6 * 6), "Retain the bordered top at fine detail.");
        }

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
                Assert.That(distant.Build(world, Registry, chunk, full, fluid), Is.True);
                after += (distant.SolidIndices.Count + distant.WaterIndices.Count) / 3;
                var actual = new Dictionary<(int, int, int, int), float>();
                Actual(distant.SolidIndices, false);
                Actual(distant.WaterIndices, true);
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
                    var v = distant.Vertices;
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

        // No sight line may slip between a coarse chunk and the fine one beside it.
        [Test]
        public void TheCoarsePictureCoversEveryBlockOfTheFineOne()
        {
            var world = new SurvivalTerrainPreset(Registry, WorldGenerationSettings.CreateSurvivalTerrain(64, 128, 64, 16, 2718)).GenerateNewWorld();
            var sky = new VoxelSkyLightMap(world, Registry);
            // The seed has neither here.
            world.SetBlock(new BlockPosition(20, 100, 20), BlockRegistry.Glowwick);
            world.SetBlock(new BlockPosition(23, 100, 20), BlockRegistry.StorageCrate);
            int fine = 0, coarse = 0, kept = 0;
            var strewn = new HashSet<string>();
            for (int y = 2; y < 7; y++) for (int z = 0; z < 4; z++) for (int x = 0; x < 4; x++)
            {
                var chunk = new ChunkCoordinate(x, y, z);
                if (world.IsChunkEmpty(chunk)) continue;
                var full = ChunkMeshBuilder.Build(world, Registry, chunk, out var fluid, out _, sky);
                distant.Build(world, Registry, chunk, full, fluid, coarse: true);
                if (distant.HasCoarse)
                {
                    var mesh = Make(distant.Upload("Test"));
                    Assert.That(mesh.lodCount, Is.EqualTo(2));
                    long inFine = 0, inCoarse = 0;
                    for (int part = 0; part < mesh.subMeshCount; part++)
                    {
                        inFine += mesh.GetLod(part, DistantChunkMesh.Fine).indexCount;
                        inCoarse += mesh.GetLod(part, DistantChunkMesh.Coarse).indexCount;
                    }
                    Assert.That(inFine, Is.EqualTo(distant.SolidIndices.Count + distant.WaterIndices.Count));
                    Assert.That(inCoarse, Is.EqualTo(distant.CoarseSolidIndices.Count + distant.CoarseWaterIndices.Count));
                }
                fine += (distant.SolidIndices.Count + distant.WaterIndices.Count) / 3;
                // Areas of the coarse surface by plane, as cells of two blocks.
                var shown = new HashSet<(int, int, int, int)>();
                var shaped = new HashSet<(int, int, int)>();
                foreach (bool wet in new[] { false, true })
                {
                    var list = wet ? distant.CoarseWaterIndices : distant.CoarseSolidIndices;
                    coarse += list.Count / 3;
                    int firstCoarse = distant.SolidIndices.Concat(distant.WaterIndices).Select(i => i + 1).DefaultIfEmpty(0).Max();
                    for (int i = 0; i < list.Count; i += 6)
                    {
                        if (list[i] < firstCoarse) { shaped.Add((list[i], list[i + 1], list[i + 2])); i -= 3; continue; }
                        var turned = distant.Vertices[list[i]];
                        int face = turned.Nx > 0 ? 0 : turned.Nx < 0 ? 1 : turned.Ny > 0 ? 2 : turned.Ny < 0 ? 3 : turned.Nz > 0 ? 4 : 5;
                        Vector3 low = Vector3.one * 1e9f, high = -low;
                        for (int k = i; k < i + 6; k++) { low = Vector3.Min(low, distant.Vertices[list[k]].Position); high = Vector3.Max(high, distant.Vertices[list[k]].Position); }
                        var a = Vector3Int.RoundToInt((low - new Vector3(x, y, z) * 16) / 2);
                        var b = Vector3Int.RoundToInt((high - new Vector3(x, y, z) * 16) / 2);
                        for (int p = a.x; p < Mathf.Max(b.x, a.x + 1); p++) for (int q = a.y; q < Mathf.Max(b.y, a.y + 1); q++) for (int r = a.z; r < Mathf.Max(b.z, a.z + 1); r++)
                            Assert.That(shown.Add((face, p, q, r)), Is.True, $"{chunk} face twice");
                    }
                }
                // Whatever the fine picture draws is still there: as it was, or inside a coarse block.
                foreach (var list in new[] { distant.SolidIndices, distant.WaterIndices })
                for (int i = 0; i < list.Count; i += 3)
                {
                    if (shaped.Contains((list[i], list[i + 1], list[i + 2]))) { kept++; continue; }
                    var v = distant.Vertices;
                    Vector3 p = v[list[i]].Position, q = v[list[i + 1]].Position, r = v[list[i + 2]].Position;
                    Vector3 behind = Vector3.Cross(q - p, r - p).normalized * -.5f;
                    // Pebbles, shells and crusts strewn on the ground are left out, like plants.
                    var inside = Vector3Int.FloorToInt((p + q + r) / 3 + behind * .04f);
                    var kind = world.Contains(new BlockPosition(inside.x, inside.y, inside.z)) ? Registry.Get(world.GetBlock(new BlockPosition(inside.x, inside.y, inside.z))) : null;
                    if (kind is { IsSolid: false, EmissiveLight: 0, Category: not BlockCategory.Fluid } && kind.RenderShape != BlockRenderShape.CutoutCube) { strewn.Add(kind.CanonicalId); continue; }
                    foreach (var at in new[] { (p + q + r) / 3, p * .8f + (q + r) * .1f, q * .8f + (p + r) * .1f, r * .8f + (p + q) * .1f })
                    {
                        var cell = Vector3Int.FloorToInt((at + behind - new Vector3(x, y, z) * 16) / 2);
                        Assert.That(Any(cell.x, cell.y, cell.z), Is.True, $"{chunk} loses {at}");
                    }
                }
                for (int cy = 0; cy < 8; cy++) for (int cz = 0; cz < 8; cz++) for (int cx = 0; cx < 8; cx++)
                {
                    if (!Any(cx, cy, cz)) continue;
                    for (int face = 0; face < 6; face++)
                    {
                        var d = new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) }[face];
                        var (nx, ny, nz) = (cx + d.Item1, cy + d.Item2, cz + d.Item3);
                        bool inside = nx is >= 0 and < 8 && ny is >= 0 and < 8 && nz is >= 0 and < 8;
                        bool open;
                        if (inside) open = !Any(nx, ny, nz);
                        else
                        {
                            // The fine chunk there closes the view only with blocks over the whole face.
                            open = false;
                            for (int i = 0; i < 4; i++)
                            {
                                int s = i & 1, t = i >> 1;
                                var at = d.Item1 != 0 ? (d.Item1 > 0 ? 2 : -1, s, t) : d.Item2 != 0 ? (s, d.Item2 > 0 ? 2 : -1, t) : (s, t, d.Item3 > 0 ? 2 : -1);
                                open |= !Full(x * 16 + cx * 2 + at.Item1, y * 16 + cy * 2 + at.Item2, z * 16 + cz * 2 + at.Item3);
                            }
                        }
                        Assert.That(shown.Contains((face, cx + (face == 0 ? 1 : 0), cy + (face == 2 ? 1 : 0), cz + (face == 4 ? 1 : 0))), Is.EqualTo(open), $"{chunk} cell {cx},{cy},{cz} face {face}");
                    }
                }

                bool Any(int cx, int cy, int cz)
                {
                    for (int i = 0; i < 8; i++) if (Full(x * 16 + cx * 2 + (i & 1), y * 16 + cy * 2 + (i >> 1 & 1), z * 16 + cz * 2 + (i >> 2))) return true;
                    return false;
                }
            }
            TestContext.WriteLine($"{fine} fine triangles, {coarse} coarse, {kept} of them shaped, without " + string.Join(" ", strewn));
            Assert.That(kept, Is.GreaterThan(0), "Setup: shaped parts");
            Assert.That(coarse, Is.LessThan(fine / 3));

            bool Full(int bx, int by, int bz)
            {
                var at = new BlockPosition(bx, by, bz);
                if (!world.Contains(at)) return false;
                var block = world.GetBlock(at);
                if (block == BlockRegistry.Air) return false;
                if (FluidBlocks.IsFluid(block)) return FluidBlocks.IsSource(block);
                return Registry.Get(block).OccludesFaces || Registry.Get(block).RenderShape == BlockRenderShape.CutoutCube;
            }
        }

        [Test]
        public void StreamedHorizonFadesBeforeHidingRetainedLandAndReturnsOnApproach()
        {
            var world = new VoxelWorld(new WorldBounds(384, 16, 16), 16, 1);
            Fill(world, Vector3Int.zero, new Vector3Int(383, 3, 15), BlockRegistry.PaleSand);
            var plant = new BlockPosition(184, 4, 8);
            world.SetBlock(plant, BlockRegistry.Reedgrass);
            var head = Make(new GameObject("Head")).transform;
            head.position = new Vector3(8, 6, 8);
            var terrain = Make(new GameObject("Terrain")).AddComponent<VoxelWorldRenderer>();
            var source = Atlas();
            terrain.Configure(world, Registry, source, -1, localViewer: head, viewChunks: 10);
            terrain.UpdateVisibility();
            var far = terrain.transform.Find("Chunk 11,0,0/Distant").GetComponent<MeshRenderer>();
            var plants = terrain.transform.Find("Chunk 11,0,0/Foliage").GetComponent<MeshRenderer>();
            var fade = far.sharedMaterial.GetVector("_TerrainHorizon");
            Assert.That(fade.x, Is.GreaterThan(96f * 96f), "Nearby colour stays unchanged.");
            Assert.That(Mathf.Sqrt(fade.x + 1f / fade.y), Is.LessThan((10f - Mathf.Sqrt(2f)) * 16));
            Assert.That(plants.sharedMaterial.GetVector("_TerrainHorizon"), Is.EqualTo(fade));
            Assert.That(source.GetVector("_TerrainHorizon"), Is.EqualTo(Vector4.zero));
            Assert.That(terrain.IsHidden(new ChunkCoordinate(10, 0, 0)), Is.False);
            Assert.That(far.forceRenderingOff && plants.forceRenderingOff, Is.True);
            Assert.That(world.GetBlock(plant), Is.EqualTo(BlockRegistry.Reedgrass));
            head.position = new Vector3(16, 6, 8);
            terrain.UpdateVisibility();
            Assert.That(far.forceRenderingOff, Is.False, "Use both sides of the eye boundary.");
            head.position = new Vector3(184, 6, 8);
            terrain.UpdateVisibility();
            Assert.That(plants.forceRenderingOff, Is.False);
            Assert.That(terrain.IsHidden(new ChunkCoordinate(0, 0, 0)), Is.True, "Same distance behind.");
            Assert.That(terrain.IsHidden(new ChunkCoordinate(22, 0, 0)), Is.True, "Same distance ahead.");
            terrain.Configure(world, Registry, source, -1, localViewer: head);
            terrain.UpdateVisibility();
            Assert.That(terrain.IsHidden(new ChunkCoordinate(0, 0, 0)), Is.False, "Unstreamed worlds keep their view.");
        }

        [Test]
        public void CoarseLandStartsAtEighteenChunksAndNeverFlickers()
        {
            var world = new VoxelWorld(new WorldBounds(384, 16, 16), 16, 1);
            Fill(world, Vector3Int.zero, new Vector3Int(383, 3, 15), BlockRegistry.PaleSand);
            world.SetBlock(new BlockPosition(376, 4, 8), BlockRegistry.Reedgrass);
            var head = Make(new GameObject("Head")).transform;
            head.position = new Vector3(8, 6, 8);
            var terrain = Make(new GameObject("Terrain")).AddComponent<VoxelWorldRenderer>();
            terrain.Configure(world, Registry, Atlas(), -1, localViewer: head);
            terrain.UpdateVisibility();
            for (int x = 0; x < 24; x++) Assert.That(terrain.IsCoarse(new ChunkCoordinate(x, 0, 0)), Is.EqualTo(x >= 18), "Column " + x);
            Pictures();
            var plants = terrain.transform.Find("Chunk 23,0,0/Foliage").GetComponent<MeshRenderer>();
            Assert.That(plants.forceRenderingOff, Is.True, "A coarse block may cover them.");
            Move(1.5f);
            Assert.That(terrain.IsCoarse(new ChunkCoordinate(18, 0, 0)), Is.True, "One step back is not enough.");
            Assert.That(terrain.IsCoarse(new ChunkCoordinate(19, 0, 0)), Is.True);
            Move(2.5f);
            Assert.That(terrain.IsCoarse(new ChunkCoordinate(18, 0, 0)), Is.False);
            Move(1.5f);
            Assert.That(terrain.IsCoarse(new ChunkCoordinate(18, 0, 0)), Is.False);
            Move(8.5f);
            Assert.That(terrain.IsCoarse(new ChunkCoordinate(23, 0, 0)), Is.False);
            Assert.That(plants.forceRenderingOff, Is.False);
            foreach (int from in new[] { 12, 15, 18 })
            {
                terrain.CoarseChunks = from;
                Assert.That(terrain.IsCoarse(new ChunkCoordinate(8 + from, 0, 0)), Is.EqualTo(8 + from < 24), "From " + from);
                Assert.That(terrain.IsCoarse(new ChunkCoordinate(7 + from, 0, 0)), Is.False, "From " + from);
                Pictures();
            }

            void Move(float chunks)
            {
                head.position = new Vector3(chunks * 16, 6, 8);
                terrain.UpdateVisibility();
                Pictures();
            }

            // Every far mesh shows the picture its chunk asks for. It is never left to Unity.
            void Pictures()
            {
                foreach (var far in terrain.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Distant"))
                {
                    int x = int.Parse(far.transform.parent.name.Substring(6).Split(',')[0]);
                    Assert.That((int)far.forceMeshLod, Is.EqualTo(terrain.IsCoarse(new ChunkCoordinate(x, 0, 0)) ? DistantChunkMesh.Coarse : DistantChunkMesh.Fine), "Picture " + x);
                }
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
            Assert.That(distant.Build(world, Registry, chunk, full, fluid), Is.True);
            return full;
        }

        static float Area(IReadOnlyList<ushort> triangles)
        {
            float area = 0;
            for (int i = 0; i < triangles.Count; i += 3)
            {
                Vector3 a = distant.Vertices[triangles[i]].Position;
                area += Vector3.Cross(distant.Vertices[triangles[i + 1]].Position - a, distant.Vertices[triangles[i + 2]].Position - a).magnitude / 2;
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
