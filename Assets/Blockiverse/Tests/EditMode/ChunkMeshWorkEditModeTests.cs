using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    // A worker makes a chunk from a frozen copy. It has to come out exactly as it does from the live
    // world, whatever happens to the live world meanwhile.
    public sealed class ChunkMeshWorkEditModeTests
    {
        const int Seed = 6401;
        [Test]
        public void EnclosedCubesReopenAroundAnEditAndNeverHideFixtures()
        {
            // Exercise both the compact row mask and rows wider than a machine word.
            foreach (int edge in new[] { 16, 32 })
            {
                world = new VoxelWorld(new WorldBounds(edge, edge, edge), edge, Seed);
                for (int x = 0; x < edge; x++)
                for (int z = 0; z < 5; z++)
                for (int y = 0; y < 5; y++)
                    world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, false);
                int Faces() => ChunkMeshBuilder.Build(world, Registry, default).FaceCount;
                int shell = 2 * (25 + 10 * edge);
                Assert.That(Faces(), Is.EqualTo(shell));
                var center = new BlockPosition(edge - 2, 2, 2);
                world.SetBlock(center, BlockRegistry.Air, false);
                Assert.That(Faces(), Is.EqualTo(shell + 6));
                world.SetBlock(center, BlockRegistry.LumenLamp, false);
                Assert.That(Faces(), Is.GreaterThan(shell + 6));
                world.SetBlock(center, BlockRegistry.Graystone, false);
                Assert.That(Faces(), Is.EqualTo(shell));
            }
        }

        [Test]
        public void RowKeepsAirAndMissingColumnsDistinctAcrossPartialSections()
        {
            world = new VoxelWorld(new WorldBounds(23, 23, 23), 8, Seed);
            world.LoadFrontierColumn(-1, 0);
            world.LoadFrontierColumn(2, 0);
            foreach (int x in new[] { -16, -1, 0, 15, 16, 22, 32, 47 })
                world.SetBlock(new BlockPosition(x, 3, 2), BlockRegistry.BranchwoodLog, false);
            var row = new BlockDefinition[72];
            foreach (int y in new[] { 3, 20, -1, 23 })
            {
                world.ReadRow(new BlockPosition(-20, y, 2), Registry, row);
                for (int i = 0; i < row.Length; i++)
                {
                    var cell = new BlockPosition(i - 20, y, 2);
                    Assert.That(row[i], Is.SameAs(world.Contains(cell) ? Registry.Get(world.GetBlock(cell)) : null));
                }
            }
        }

        [Test]
        public void DiggingAndRefillingExposeThenSealBuriedLight()
        {
            world = new VoxelWorld(new WorldBounds(48, 48, 48), 16, Seed);
            world.SetBlock(new BlockPosition(24, 24, 24), BlockRegistry.LumenQuartzCluster, false);
            world.SetBlock(new BlockPosition(27, 24, 24), BlockRegistry.Graystone, false);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                world.SetBlock(new BlockPosition(24 + sign, 24, 24), BlockRegistry.Graystone, false);
                world.SetBlock(new BlockPosition(24, 24 + sign, 24), BlockRegistry.Graystone, false);
                world.SetBlock(new BlockPosition(24, 24, 24 + sign), BlockRegistry.Graystone, false);
            }
            Index();
            var queue = new ChunkRebuildQueue(world, sky, emitters);
            var plug = new BlockPosition(25, 24, 24);
            foreach (var material in new[] { BlockRegistry.Graystone, BlockRegistry.Air, BlockRegistry.Graystone })
            {
                world.SetBlock(plug, material);
                var data = ChunkMeshBuilder.Build(world, Registry, new ChunkCoordinate(1, 1, 1), sky, emitters);
                Assert.That(data.Colors.Any(c => c.g > 0), Is.EqualTo(material == BlockRegistry.Air));
            }
            queue.Detach();
        }

        static readonly DistantChunkMesh expectedFar = new();
        static readonly BlockRegistry Registry = BlockRegistry.Default;
        VoxelWorld world;
        VoxelSkyLightMap sky;
        VoxelEmitterIndex emitters;
        Dictionary<BlockPosition, int> flows;

        sealed class Surface
        {
            public ulong Openings;
            public readonly List<(string name, Array values)> Lists = new();
        }

        static Surface Keep(ulong openings, ChunkMeshData terrain, ChunkMeshData fluid, ChunkMeshData foliage)
        {
            var kept = new Surface { Openings = openings };
            foreach (var (name, data) in new[] { ("terrain", terrain), ("fluid", fluid), ("foliage", foliage) })
            {
                void Add<T>(string part, List<T> list) => kept.Lists.Add(($"{name} {part}", list?.ToArray() ?? Array.Empty<T>()));
                Add("vertices", data.Vertices);
                Add("triangles", data.Triangles);
                Add("uvs", data.Uvs);
                Add("colors", data.Colors);
                Add("fluid data", data.FluidVertexData);
                Add("water contact", data.WaterContact);
                Add("cutout", data.CutoutTriangles);
                Add("glass", data.GlassTriangles);
                Add("plants", data.PlantTriangles);
                Add("plant detail", data.PlantDetail);
                Add("normals", data.Normals);
                kept.Lists.Add(($"{name} faces", new[] { data.FaceCount }));
            }
            return kept;
        }

        Surface Live(ChunkCoordinate chunk)
        {
            ulong openings = new ChunkSightlines(world.Bounds.Height, 16).Openings(world, Registry, chunk);
            var terrain = ChunkMeshBuilder.Build(world, Registry, chunk, out var fluid, out var foliage, sky, emitters);
            return Keep(openings, terrain, fluid, foliage);
        }

        static Surface Run(ChunkMeshWork work)
        {
            Task.Run(work.Run).GetAwaiter().GetResult();
            return Keep(work.Openings, work.Terrain, work.Fluid, work.Foliage);
        }

        static void AssertSame(Surface want, Surface got, string where)
        {
            Assert.That(got.Openings, Is.EqualTo(want.Openings), where + " openings");
            for (int i = 0; i < want.Lists.Count; i++)
            {
                Array a = want.Lists[i].values, b = got.Lists[i].values;
                Assert.That(b.Length, Is.EqualTo(a.Length), $"{where} {want.Lists[i].name}");
                for (int k = 0; k < a.Length; k++)
                    if (!a.GetValue(k).Equals(b.GetValue(k)))
                        Assert.Fail($"{where} {want.Lists[i].name} {k}: {a.GetValue(k)} became {b.GetValue(k)}");
            }
        }

        void Index()
        {
            sky = new VoxelSkyLightMap(world, Registry);
            emitters = new VoxelEmitterIndex(world, Registry);
        }

        [Test]
        public void RepeatedCampEditsRestoreTheSameLighting()
        {
            var preset = new SurvivalTerrainPreset(Registry,
                WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, Seed));
            world = preset.GenerateNewWorld();
            Index();
            Assert.That(preset.Sites.TryFind(WorldSites.Shelter, out var camp), Is.True);
            var target = camp + new BlockPosition(0, 0, 2);
            var chunk = world.GetChunkCoordinate(target);
            var block = new BlockPosition(target.X, preset.Sites.SurfaceY(target.X, target.Z), target.Z);
            var old = world.GetBlock(block);
            int oldState = world.GetBlockState(block);
            Assert.That(old, Is.Not.EqualTo(BlockRegistry.Air));
            var reads = new MeshLightReads();
            var watch = new Stopwatch();
            var times = new List<double>();
            var queue = new ChunkRebuildQueue(world, sky, emitters);
            var reference = new Color[2][];
            // Exercise repeated surface removal and replacement, including a
            // second bake where clearing the old dependencies is essential.
            bool bench = Environment.GetEnvironmentVariable("BLOCKIVERSE_LAMP_BENCH") == "1";
            for (int i = 0; i < (bench ? 312 : 4); ++i)
            {
                world.SetBlock(block, i % 2 == 0 ? BlockRegistry.Air : old, true, i % 2 == 0 ? 0 : oldState);
                reads.Reset(chunk.Y * world.ChunkSize - VoxelLightSampler.MaxEmitterReachDistance);
                watch.Restart();
                var mesh = ChunkMeshBuilder.Build(world, Registry, chunk, out _, out _, sky, emitters, reads: reads);
                watch.Stop();
                if (i >= 12) times.Add(watch.Elapsed.TotalMilliseconds);
                if (i < 2) reference[i] = mesh.Colors.ToArray();
                else if (i < 4 || i >= 310) CollectionAssert.AreEqual(reference[i % 2], mesh.Colors);
            }
            queue.Detach();
            Assert.That(reference[0].Length, Is.GreaterThan(0));
            Assert.That(reference[1].Any(c => c.g > 0), Is.True);
            if (bench)
            {
                times.Sort();
                int digest = 0;
                foreach (var color in reference.SelectMany(s => s))
                    digest = unchecked(digest * 31 + color.GetHashCode());
                TestContext.WriteLine($"Camp mesh {chunk} at {block}, {reference[1].Length} colors, {digest}, median {times[150]:F3} ms, p95 {times[285]:F3} ms");
            }
        }

        // Compare the lit surface with the same sampler given every lamp in the world,
        // including both warm and cool lamps outside the chunk being meshed.
        [TestCase(8)]
        [TestCase(16)]
        public void EveryFaceMatchesUnfilteredLightSamplingAfterAnEdit(int size)
        {
            world = new VoxelWorld(new WorldBounds(size * 3, size * 3, size * 3), size, Seed);
            var chunk = new ChunkCoordinate(1, 1, 1);
            var solids = new List<BlockPosition>();
            for (int y = size; y < 2 * size; y += 3)
            for (int z = size; z < 2 * size; z += 3)
            for (int x = size; x < 2 * size; x += 3)
            {
                var cell = new BlockPosition(x, y, z);
                solids.Add(cell);
                world.SetBlock(cell, BlockRegistry.Graystone, false);
            }
            var warm = new BlockPosition(size - 3, size + 1, size + 1);
            var cool = new BlockPosition(2 * size + 1, 2 * size - 1, 2 * size - 1);
            world.SetBlock(warm, BlockRegistry.Glowwick, false);
            world.SetBlock(cool, BlockRegistry.LumenQuartzCluster, false);
            Index();
            var queue = new ChunkRebuildQueue(world, sky, emitters);
            var directions = new BlockPosition[]
            {
                new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1)
            };

            void Check(List<BlockPosition> sources)
            {
                var data = ChunkMeshBuilder.Build(world, Registry, chunk, sky, emitters);
                Assert.That(data.FaceCount, Is.EqualTo(solids.Count * 6));
                int vertex = 0;
                foreach (var cell in solids)
                foreach (var normal in directions)
                {
                    var air = cell + normal;
                    float direct = VoxelLightSampler.SampleEmitterReach(world, Registry, air, normal, sources, out float pool);
                    float exposure = VoxelLightSampler.SampleSkyExposure(world, Registry, air, skyLight: sky);
                    var expected = VoxelLightSampler.ToVertexColor(exposure, direct, 0, pool);
                    for (int i = 0; i < 4; i++)
                        Assert.That(data.Colors[vertex++], Is.EqualTo(expected));
                }
            }

            Check(new List<BlockPosition> { warm, cool });
            world.SetBlock(warm, BlockRegistry.Air);
            Check(new List<BlockPosition> { cool });
            world.SetBlock(cool, BlockRegistry.Air);
            Check(new List<BlockPosition>());
            queue.Detach();
        }

        // The edge of a generated core with streamed columns beside it, some of them missing. Lamps,
        // leaves, glass and running water are strewn over it, also under ground.
        void Landscape()
        {
            world = new VoxelWorld(new WorldBounds(64, 128, 64), 16, Seed);
            var streamer = new FrontierStreamer(world, Seed);
            for (int x = 4; x < 8; x++)
            for (int z = -1; z < 5; z++)
                if ((x, z) != (6, 1)) streamer.LoadNow(x, z);
            var random = new System.Random(5);
            for (int x = 0; x < 64; x++)
            for (int z = 0; z < 64; z++)
            {
                int top = 58 + (x * 7 + z * 13) % 5;
                for (int y = 40; y <= top; y++)
                    if (random.Next(9) != 0) world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, false);
            }
            var strewn = new[]
            {
                BlockRegistry.LumenLamp, BlockRegistry.Glowwick, BlockRegistry.Leafmoss, BlockRegistry.ClearpaneGlass, BlockRegistry.Freshwater,
                BlockRegistry.FreshwaterFlow, BlockRegistry.BrineFlow, BlockRegistry.Reedgrass, BlockRegistry.StorageCrate, BlockRegistry.SnowCover,
                BlockRegistry.Campfire, BlockRegistry.Air
            };
            flows = new Dictionary<BlockPosition, int>();
            for (int i = 0; i < 1800; i++)
            {
                var at = new BlockPosition(random.Next(0, 128), random.Next(38, 100), random.Next(-16, 80));
                var block = strewn[random.Next(strewn.Length)];
                for (int dx = 0; dx < 3; dx++)
                for (int dy = 0; dy < 2; dy++)
                {
                    var cell = new BlockPosition(at.X + dx, at.Y + dy, at.Z);
                    if (!world.Contains(cell)) continue;
                    world.SetBlock(cell, block, false);
                    if (FluidBlocks.IsFlow(block)) flows[cell] = random.Next(0, 9);
                }
            }
            world.BindFlowLevels(flows);
            Index();
        }

        IEnumerable<ChunkCoordinate> Chunks()
        {
            for (int x = 0; x < 8; x++)
            for (int z = -1; z < 5; z++)
            for (int y = 2; y < 7; y++)
                if (world.Contains(new BlockPosition(x * 16, 0, z * 16))) yield return new ChunkCoordinate(x, y, z);
        }

        [Test]
        public void AFrozenCopyMakesTheSameSurfaceAsTheLiveWorld()
        {
            Landscape();
            var work = new ChunkMeshWork(world, Registry, sky, emitters);
            int faces = 0, water = 0, plants = 0;
            foreach (var chunk in Chunks())
            {
                var want = Live(chunk);
                work.Take(chunk);
                var got = Run(work);
                faces += work.Terrain.FaceCount;
                water += work.Fluid.FaceCount;
                plants += work.Foliage.FaceCount;
                work.Release();
                AssertSame(want, got, chunk.ToString());
            }
            TestContext.WriteLine($"{faces} terrain, {water} water and {plants} plant faces");
            Assert.That(faces, Is.GreaterThan(20000));
            Assert.That(water, Is.GreaterThan(500));
            Assert.That(plants, Is.GreaterThan(100));
        }

        // Far away the player sees this picture instead of the full surface.
        [TestCase(false)]
        [TestCase(true)]
        public void AFrozenCopyMakesTheSameDistantPicture(bool coarse)
        {
            Landscape();
            var work = new ChunkMeshWork(world, Registry, sky, emitters);
            int corners = 0, lakes = 0;
            foreach (var chunk in Chunks())
            {
                var terrain = ChunkMeshBuilder.Build(world, Registry, chunk, out var fluid, out _, sky, emitters);
                bool made = expectedFar.Build(world, Registry, chunk, terrain, fluid, coarse);
                var vertices = expectedFar.Vertices.ToArray();
                var solid = expectedFar.SolidIndices.ToArray();
                var water = expectedFar.WaterIndices.ToArray();
                work.Take(chunk, prepareDistant: true, coarse: coarse);
                Task.Run(work.Run).GetAwaiter().GetResult();
                Assert.That(work.DistantReady, Is.EqualTo(made), $"{chunk} made");
                var built = work.Distant;
                work.Release();
                if (!made) continue;
                corners += vertices.Length;
                lakes += water.Length;
                Assert.That(MemoryMarshal.AsBytes(built.Vertices.ToArray().AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(vertices.AsSpan())),
                    Is.True, $"{chunk} corners");
                Assert.That(built.CoarseSolidIndices.SequenceEqual(expectedFar.CoarseSolidIndices), Is.True, $"{chunk} coarse ground");
                Assert.That(built.CoarseWaterIndices.SequenceEqual(expectedFar.CoarseWaterIndices), Is.True, $"{chunk} coarse water");
                Assert.That(built.SolidIndices.SequenceEqual(solid), Is.True, $"{chunk} ground");
                Assert.That(built.WaterIndices.SequenceEqual(water), Is.True, $"{chunk} water");
            }
            Assert.That(corners, Is.GreaterThan(5000));
            Assert.That(lakes, Is.GreaterThan(500));
        }

        [Test]
        public void ChangesAfterTheCopyDoNotReachIt()
        {
            Landscape();
            var work = new ChunkMeshWork(world, Registry, sky, emitters);
            var random = new System.Random(9);
            foreach (var chunk in Chunks().Where((_, i) => i % 5 == 0))
            {
                var want = Live(chunk);
                work.Take(chunk);
                var written = new Dictionary<BlockPosition, BlockId>();
                for (int i = 0; i < 400; i++)
                {
                    var at = new BlockPosition(chunk.X * 16 + random.Next(-20, 36), random.Next(chunk.Y * 16 - 4, chunk.Y * 16 + 40), chunk.Z * 16 + random.Next(-20, 36));
                    if (!world.Contains(at)) continue;
                    var block = i % 3 == 0 ? BlockRegistry.Air : i % 3 == 1 ? BlockRegistry.Graystone : BlockRegistry.FreshwaterFlow;
                    var change = new BlockChange(at, world.GetBlock(at), block);
                    world.SetBlock(at, block);
                    emitters.ApplyChange(change);
                    sky.ApplyChangeAndGetLowestAffectedY(change);
                    written[at] = block;
                    if (block == BlockRegistry.FreshwaterFlow) flows[at] = 1; else flows.Remove(at);
                }
                foreach (var cell in flows.Keys.ToArray()) flows[cell] = (flows[cell] + 3) % 9;
                var got = Run(work);
                work.Release();
                AssertSame(want, got, chunk.ToString());
                foreach (var pair in written) Assert.That(world.GetBlock(pair.Key), Is.EqualTo(pair.Value), "The live world keeps every edit.");
                // The same work again sees the edits.
                want = Live(chunk);
                work.Take(chunk);
                got = Run(work);
                work.Release();
                AssertSame(want, got, chunk + " after the edits");
            }
        }

        [Test]
        public void AColumnThatLeavesAfterTheCopyIsStillInIt()
        {
            Landscape();
            var work = new ChunkMeshWork(world, Registry, sky, emitters);
            var chunk = new ChunkCoordinate(5, 4, 2);
            var want = Live(chunk);
            work.Take(chunk);
            for (int x = 4; x < 8; x++)
            {
                world.UnloadFrontierColumn(x, 2);
                emitters.UnloadColumn(x, 2);
                sky.UnloadColumn(x, 2);
            }
            var got = Run(work);
            work.Release();
            AssertSame(want, got, chunk.ToString());
        }

        // The +X leaf face at x=15 samples the first open face at x=19. A
        // source at x=34 is 15.5 blocks away. Its profile, not the numerical
        // light level, determines whether the face receives a contribution.
        [TestCase(33, true, true)]
        [TestCase(34, true, false)]
        [TestCase(34, false, true)]
        [TestCase(42, false, true)]
        [TestCase(43, false, false)]
        public void ALampAtTheEdgeOfTheCopyStillLightsTheLeaves(int sourceX, bool flare, bool reaches)
        {
            world = new VoxelWorld(new WorldBounds(64, 32, 32), 16, 5);
            for (int x = 15; x < 19; x++) world.SetBlock(new BlockPosition(x, 8, 8), BlockRegistry.Leafmoss, false);
            var lamp = flare ? BlockRegistry.SparkFlare : BlockRegistry.EverlightLantern;
            world.SetBlock(new BlockPosition(sourceX, 8, 8), lamp, false);
            Index();
            var chunk = new ChunkCoordinate(0, 0, 0);
            var want = Live(chunk);
            var colors = (Color[])want.Lists.First(l => l.name == "terrain colors").values;
            Assert.That(colors.Max(c => c.g) > 0, Is.EqualTo(reaches),
                $"Expected radius {LightSources.Get(lamp).Radius} from x={sourceX}.");
            var work = new ChunkMeshWork(world, Registry, sky, emitters);
            work.Take(chunk);
            var got = Run(work);
            work.Release();
            AssertSame(want, got, "lamp");
        }

        // The gain rests on the copy costing far less than the work it moves away.
        // In practice little of the world is running water, but both have to be cheap.
        [TestCase(true, 8)]
        [TestCase(false, 12)]
        public void TakingTheCopyIsCheap(bool runningWater, int timesCheaper)
        {
            Landscape();
            if (!runningWater) flows.Clear();
            var work = new ChunkMeshWork(world, Registry, sky, emitters);
            var copy = new List<double>();
            var build = new List<double>();
            foreach (var chunk in Chunks())
            {
                var watch = Stopwatch.StartNew();
                work.Take(chunk);
                copy.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart();
                work.Run();
                build.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart();
                work.Release();
                copy[copy.Count - 1] += watch.Elapsed.TotalMilliseconds;
            }
            copy.Sort();
            build.Sort();
            TestContext.WriteLine($"copy {copy[copy.Count / 2]:F3} ms, worst {copy[copy.Count - 1]:F3}; build {build[build.Count / 2]:F3} ms, worst {build[build.Count - 1]:F3}");
            Assert.That(copy[copy.Count / 2], Is.LessThan(build[build.Count / 2] / timesCheaper));
        }
    }
}
