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
        [Test]
        public void AFrozenCopyMakesTheSameDistantPicture()
        {
            Landscape();
            var work = new ChunkMeshWork(world, Registry, sky, emitters);
            int corners = 0, lakes = 0;
            foreach (var chunk in Chunks())
            {
                var terrain = ChunkMeshBuilder.Build(world, Registry, chunk, out var fluid, out _, sky, emitters);
                bool made = DistantChunkMesh.Build(world, Registry, chunk, terrain, fluid);
                var vertices = DistantChunkMesh.Vertices.ToArray();
                var solid = DistantChunkMesh.SolidIndices.ToArray();
                var water = DistantChunkMesh.WaterIndices.ToArray();
                work.Take(chunk);
                Task.Run(work.Run).GetAwaiter().GetResult();
                Assert.That(DistantChunkMesh.Build(work.Blocks, Registry, chunk, work.Terrain, work.Fluid), Is.EqualTo(made), $"{chunk} made");
                work.Release();
                if (!made) continue;
                corners += vertices.Length;
                lakes += water.Length;
                Assert.That(MemoryMarshal.AsBytes(DistantChunkMesh.Vertices.ToArray().AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(vertices.AsSpan())),
                    Is.True, $"{chunk} corners");
                Assert.That(DistantChunkMesh.SolidIndices.SequenceEqual(solid), Is.True, $"{chunk} ground");
                Assert.That(DistantChunkMesh.WaterIndices.SequenceEqual(water), Is.True, $"{chunk} water");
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

        // The farthest a surface looks: a face inside leaves takes its light four cells out, and a
        // lamp reaches that cell from fifteen beyond.
        [Test]
        public void ALampAtTheEdgeOfTheCopyStillLightsTheLeaves()
        {
            world = new VoxelWorld(new WorldBounds(64, 32, 32), 16, 5);
            for (int x = 15; x < 19; x++) world.SetBlock(new BlockPosition(x, 8, 8), BlockRegistry.Leafmoss, false);
            var lamps = Registry.All.Where(d => d.EmissiveLight == 15).ToArray();
            Assert.That(lamps, Is.Not.Empty);
            world.SetBlock(new BlockPosition(34, 8, 8), lamps[0].Id, false);
            Index();
            var chunk = new ChunkCoordinate(0, 0, 0);
            var want = Live(chunk);
            Assert.That(((Color[])want.Lists.First(l => l.name == "terrain colors").values).Max(c => c.g), Is.GreaterThan(0),
                "Setup: the lamp must reach a face of this chunk.");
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
