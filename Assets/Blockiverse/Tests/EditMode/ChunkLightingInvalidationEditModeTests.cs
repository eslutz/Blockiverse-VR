using System.Collections.Generic;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class ChunkLightingInvalidationEditModeTests
    {
        [Test]
        public void AShortLightReplacedInPlaceKeepsTheNewRadiusAndStakeOrder()
        {
            var world = new VoxelWorld(new WorldBounds(64, 64, 64), 16, 17);
            var cell = new BlockPosition(20, 20, 20);
            var source = new BlockPosition(43, 20, 20);
            var stake = new BlockPosition(20, 20, 33);
            world.SetBlock(source, BlockRegistry.StaropalGeode);
            var index = new VoxelEmitterIndex(world, BlockRegistry.Default);
            var queue = new ChunkRebuildQueue(world, null, index);
            index.SetVisualStake(stake, true);
            var sources = new List<BlockPosition>();
            Assert.That(index.CollectVisualSources(cell, cell, sources), Is.EqualTo(1));
            CollectionAssert.AreEqual(new[] { stake }, sources);
            sources.Clear();
            index.CollectInRange(cell, source, sources);
            CollectionAssert.AreEqual(new[] { source }, sources, "Raw queries still include distant minerals");

            world.SetBlock(source, BlockRegistry.EverlightLantern);
            sources.Clear();
            Assert.That(index.CollectVisualSources(cell, cell, sources), Is.EqualTo(1));
            CollectionAssert.AreEqual(new[] { source, stake }, sources, "Visual stakes stay at the tail");
            world.SetBlock(source, BlockRegistry.Glowwick);
            sources.Clear();
            Assert.That(index.CollectVisualSources(cell, cell, sources), Is.EqualTo(1));
            CollectionAssert.AreEqual(new[] { stake }, sources);
            Assert.That(index.Count, Is.EqualTo(1));
            queue.Detach();
        }

        [TestCase(147, 218)]
        [TestCase(-36, -9)]
        public void RelightMasksRejectWrappedColumnsBeyondTheActualProbes(int x, int z)
        {
            var reads = new MeshLightReads();
            var sample = new BlockPosition(x, 64, z);
            var east = new BlockPosition(x + 32, 64, z);
            reads.Reset(19);
            reads.Cell(sample);
            Assert.That(reads.Contains(sample), Is.True);
            foreach (int offset in new[] { -32, 32 })
            {
                Assert.That(reads.Contains(new BlockPosition(x + offset, 64, z)), Is.False);
                Assert.That(reads.Contains(new BlockPosition(x, 67, z + offset), 62), Is.False);
            }

            // A real ray to the far cell must still count, even if the bit was set already.
            reads.Cell(east);
            Assert.That(reads.Contains(east), Is.True);
            Assert.That(reads.Contains(sample), Is.True);
            reads.Reset(19);
            reads.Cell(east);
            Assert.That(reads.Contains(sample), Is.False);
            Assert.That(reads.Contains(new BlockPosition(x + 32, 67, z), 64), Is.True);
        }

        [Test]
        public void RelightMasksIncludeBothEndsAndStayConservativeOutsideTheirHeightRange()
        {
            var reads = new MeshLightReads();
            reads.Reset(20);
            BlockPosition At(int y) => new(-8, y, -17);
            reads.Cell(At(23));
            Assert.That(reads.Contains(At(24)), Is.False, "A single-cell ray test");
            Assert.That(reads.Contains(At(24), 23), Is.True, "The old or new roof");
            Assert.That(reads.Contains(At(23), 0), Is.True, "The changed block");
            Assert.That(reads.Contains(At(120), 24), Is.False, "A probe under an intact roof");
            Assert.That(reads.Contains(At(22), 0), Is.False, "A probe above the changed block");
            reads.Cell(At(1));
            reads.Cell(At(108));
            Assert.That(reads.Contains(At(3), 0), Is.True);
            Assert.That(reads.Contains(At(110), 100), Is.True);
            Assert.That(reads.Contains(At(82), 24), Is.False);
            reads.Reset(0);
            Assert.That(reads.Contains(At(110), 0), Is.False);
        }

        [Test]
        public void OccluderKeepsDiagonalReceiversButExcludesTheOtherSideOfTheSource()
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(64, 64, 64), 16, 17);
            world.SetBlock(new BlockPosition(25, 25, 25), BlockRegistry.SparkFlare);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, registry),
                new VoxelEmitterIndex(world, registry));
            var wall = new BlockPosition(26, 26, 26);
            foreach (var block in new[] { BlockRegistry.Graystone, BlockRegistry.Air })
            {
                world.SetBlock(wall, block);
                var dirty = queue.DrainDirtyChunks();
                Assert.That(dirty, Does.Contain(new ChunkCoordinate(2, 2, 2)), "Far end of a ray through this corner");
                Assert.That(dirty, Has.No.Member(new ChunkCoordinate(0, 0, 0)), "Behind the source");
            }
        }

        [Test]
        public void AnEmitterBeyondOpticalReachDoesNotInvalidateUnrelatedColumns()
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(64, 64, 64), 16, 17);
            world.SetBlock(new BlockPosition(10, 10, 10), BlockRegistry.LumenLamp);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, registry),
                new VoxelEmitterIndex(world, registry));
            world.SetBlock(new BlockPosition(26, 26, 26), BlockRegistry.Graystone);
            Assert.That(queue.DrainDirtyChunks(), Has.No.Member(new ChunkCoordinate(2, 2, 2)));
        }

        [Test]
        public void SurfacePlacementStopsAtOpaqueFloorAndEqualLightSwapStaysLocal()
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(96, 96, 96), 16, 17);
            world.SetBlock(new BlockPosition(56, 71, 56), BlockRegistry.Graystone);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, registry),
                new VoxelEmitterIndex(world, registry));
            var surface = new BlockPosition(56, 72, 56);
            world.SetBlock(surface, BlockRegistry.Graystone);
            var chunks = queue.DrainDirtyChunks();
            Assert.That(chunks.Any(c => c.Y < 3), Is.False, "Sky probes cannot reach bedrock through the floor.");
            Assert.That(chunks.Count, Is.LessThanOrEqualTo(6));
            Assert.That(chunks, Does.Contain(new ChunkCoordinate(3, 3, 3)), "Entrance immediately below the edit.");
            Assert.That(chunks, Does.Contain(new ChunkCoordinate(4, 4, 3)), "Horizontal cave probe.");

            world.SetBlock(surface, BlockRegistry.MeadowTurf);
            CollectionAssert.AreEquivalent(new[] { world.GetChunkCoordinate(surface) }, queue.DrainDirtyChunks());
        }

        // The game applies edits through this queue. Rain cover includes blocks
        // that never change light, so compare with a fresh scan after each edit.
        [Test]
        public void RainSurfaceFollowsEveryCoverEditThroughTheLiveQueue()
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(32, 32, 32), 16, 17);
            for (int x = 0; x < 32; x++)
            for (int z = 0; z < 32; z++)
                world.SetBlock(new BlockPosition(x, 2, z), BlockRegistry.MeadowTurf, false);
            var sky = new VoxelSkyLightMap(world, registry);
            var queue = new ChunkRebuildQueue(world, sky, new VoxelEmitterIndex(world, registry));
            var roof = new BlockPosition(8, 9, 8);
            Assert.That(sky.StopsPrecipitation(8.5f, 6f, 8.5f), Is.False);
            foreach (var cover in new[] { BlockRegistry.ClearpaneGlass, BlockRegistry.MirrorPane, BlockRegistry.LumenLamp,
                BlockRegistry.BuildTable, BlockRegistry.Freshwater, BlockRegistry.Frostglass, BlockRegistry.WorkPlank })
            {
                world.SetBlock(roof, cover);
                Compare(cover + " placed");
                Assert.That(sky.StopsPrecipitation(8.5f, 6f, 8.5f), Is.True, cover + " keeps rain out.");
                world.SetBlock(new BlockPosition(8, 5, 8), BlockRegistry.ClearpaneGlass);
                Compare("Glass below " + cover);
                world.SetBlock(new BlockPosition(8, 5, 8), BlockRegistry.Air);
                world.SetBlock(roof, BlockRegistry.Air);
                Compare(cover + " removed");
                Assert.That(sky.StopsPrecipitation(8.5f, 6f, 8.5f), Is.False, "No invisible cover after " + cover);
            }

            void Compare(string edit)
            {
                queue.DrainDirtyChunks();
                var fresh = new VoxelSkyLightMap(world, registry);
                for (float y = 1.5f; y < 14f; y++)
                    Assert.That(sky.StopsPrecipitation(8.5f, y, 8.5f),
                        Is.EqualTo(fresh.StopsPrecipitation(8.5f, y, 8.5f)), $"{edit} at {y}");
            }
        }

        [Test]
        public void EmitterOcclusionAndWaterWallReachAboveTheEditedChunk()
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(48, 48, 48), 8, 17);
            world.SetBlock(new BlockPosition(12, 13, 12), BlockRegistry.SparkFlare);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, registry),
                new VoxelEmitterIndex(world, registry));

            world.SetBlock(new BlockPosition(15, 15, 15), BlockRegistry.Graystone);
            Assert.That(queue.DrainDirtyChunks(), Does.Contain(new ChunkCoordinate(2, 3, 2)));
            world.SetBlock(new BlockPosition(12, 13, 12), BlockRegistry.Air);
            Assert.That(queue.DrainDirtyChunks(), Does.Contain(new ChunkCoordinate(2, 3, 2)));

            world.SetBlock(new BlockPosition(16, 16, 15), BlockRegistry.Freshwater);
            queue.DrainDirtyChunks();
            world.SetBlock(new BlockPosition(15, 15, 15), BlockRegistry.Freshwater);
            queue.DrainDirtyChunks();
            world.SetBlock(new BlockPosition(15, 15, 15), BlockRegistry.Brine);
            Assert.That(queue.DrainDirtyChunks(), Does.Contain(new ChunkCoordinate(2, 2, 1)),
                "The upper wall UV mask depends on the lower fluid family across the seam.");
        }

        [Test]
        public void FlowLevelAloneInvalidatesASubmergedWallAcrossBothChunkBoundaries()
        {
            var registry = BlockRegistry.Default;
            var world = new VoxelWorld(new WorldBounds(32, 32, 16), 16, 6401);
            var upstream = new BlockPosition(14, 16, 8);
            var rim = new BlockPosition(15, 16, 8);
            var wall = new BlockPosition(16, 15, 8);
            var chunk = world.GetChunkCoordinate(wall);
            var levels = new Dictionary<BlockPosition, int> { [upstream] = 1, [rim] = 1 };
            world.BindFlowLevels(levels);
            world.SetBlock(upstream, BlockRegistry.FreshwaterFlow);
            world.SetBlock(rim, BlockRegistry.FreshwaterFlow);
            world.SetBlock(new BlockPosition(15, 15, 8), BlockRegistry.Freshwater);
            world.SetBlock(wall, BlockRegistry.Graystone);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, registry));
            float Surface() => ChunkMeshBuilder.Build(world, registry, chunk).WaterContact.Max(v => v.x);
            float before = Surface();
            levels[upstream] = 6;
            world.NotifyFlowLevelChanged(upstream);
            Assert.That(queue.DrainDirtyChunks(), Does.Contain(chunk));
            Assert.That(Surface(), Is.GreaterThan(before));
            queue.Detach();
            world.NotifyFlowLevelChanged(upstream);
            Assert.That(queue.Count, Is.Zero);
        }

        [Test]
        public void IncrementalMeshesMatchFullBakesAcrossSkyShaftCanopyFluidAndEmitterEdits()
        {
            var registry = BlockRegistry.CreateDefault();
            // Partial edge chunks, two storeys, an open shaft and a canopy across chunk boundaries.
            var world = new VoxelWorld(new WorldBounds(25, 37, 27), 8, 23);
            for (int x = 0; x < world.Bounds.Width; x++)
            for (int z = 0; z < world.Bounds.Depth; z++)
            {
                world.SetBlock(new BlockPosition(x, 2, z), BlockRegistry.Graystone, false);
                if (x != 15 || z != 15)
                    world.SetBlock(new BlockPosition(x, 22, z), BlockRegistry.Graystone, false);
                if ((3 * x + 7 * z) % 13 == 0)
                    world.SetBlock(new BlockPosition(x, 3, z), BlockRegistry.MeadowTuft, false);
            }
            for (int x = 11; x < 20; x++)
                world.SetBlock(new BlockPosition(x, 25, 15), BlockRegistry.Leafmoss, false);
            world.SetBlock(new BlockPosition(16, 8, 15), BlockRegistry.Freshwater, false);
            world.SetBlock(new BlockPosition(18, 14, 17), BlockRegistry.Leafmoss, false);
            var sky = new VoxelSkyLightMap(world, registry);
            var lights = new VoxelEmitterIndex(world, registry);
            var queue = new ChunkRebuildQueue(world, sky, lights);

            Snapshot[] Bake(ChunkCoordinate c, VoxelSkyLightMap map, VoxelEmitterIndex index)
            {
                var solid = ChunkMeshBuilder.Build(world, registry, c, out var fluid, out var plants, map, index);
                return new[] { new Snapshot(solid), new Snapshot(fluid), new Snapshot(plants) };
            }

            var actual = new Dictionary<ChunkCoordinate, Snapshot[]>();
            for (int x = 0; x * world.ChunkSize < world.Bounds.Width; x++)
            for (int y = 0; y * world.ChunkSize < world.Bounds.Height; y++)
            for (int z = 0; z * world.ChunkSize < world.Bounds.Depth; z++)
            {
                var c = new ChunkCoordinate(x, y, z);
                actual[c] = Bake(c, sky, lights);
            }

            void Edit(int x, int y, int z, BlockId id)
            {
                world.SetBlock(new BlockPosition(x, y, z), id);
                foreach (var c in queue.DrainDirtyChunks())
                    actual[c] = Bake(c, sky, lights);
                var newSky = new VoxelSkyLightMap(world, registry);
                var newLights = new VoxelEmitterIndex(world, registry);
                foreach (var pair in actual)
                {
                    var expected = Bake(pair.Key, newSky, newLights);
                    for (int i = 0; i < expected.Length; i++)
                        if (!pair.Value[i].Matches(expected[i]))
                            Assert.Fail($"Stale mesh {i} in {pair.Key} after edit ({x},{y},{z}) to {id}.");
                }
            }

            Edit(15, 22, 15, BlockRegistry.Leafmoss);
            Edit(15, 23, 15, BlockRegistry.Leafmoss);
            Edit(15, 22, 15, BlockRegistry.Graystone);
            Edit(15, 22, 15, BlockRegistry.ClearpaneGlass);
            Edit(15, 25, 15, BlockRegistry.Air);
            Edit(15, 23, 15, BlockRegistry.Air);
            Edit(15, 7, 15, BlockRegistry.Freshwater);
            Edit(15, 7, 15, BlockRegistry.Brine);
            Edit(14, 6, 14, BlockRegistry.SparkFlare);
            Edit(16, 10, 15, BlockRegistry.Graystone);
            Edit(16, 10, 15, BlockRegistry.Leafmoss);
            Edit(16, 10, 15, BlockRegistry.Air);
            Edit(14, 6, 14, BlockRegistry.Glowwick);
            Edit(14, 6, 14, BlockRegistry.Air);
            // A fluid in the next chunk turns off the wick below. Distant
            // surfaces in reach must match a clean bake on both transitions.
            Edit(14, 7, 14, BlockRegistry.Glowwick);
            Edit(14, 8, 14, BlockRegistry.Freshwater);
            Edit(14, 8, 14, BlockRegistry.Air);
            Edit(14, 7, 14, BlockRegistry.Air);
            Edit(24, 23, 26, BlockRegistry.Emberflow);
            Edit(24, 23, 26, BlockRegistry.Air);
        }

        // The mesher returns pooled views. Retaining them directly would compare
        // each new bake with itself and hide missed invalidations.
        sealed class Snapshot
        {
            readonly Vector3[] vertices;
            readonly int[] triangles;
            readonly int[] cutouts;
            readonly Vector2[] uv;
            readonly Vector2[] fluid;
            readonly Color[] light;

            public Snapshot(ChunkMeshData mesh)
            {
                vertices = mesh.Vertices.ToArray();
                triangles = mesh.Triangles.ToArray();
                cutouts = mesh.CutoutTriangles?.ToArray() ?? System.Array.Empty<int>();
                uv = mesh.Uvs.ToArray();
                fluid = (mesh.FluidVertexData ?? mesh.WaterContact)?.ToArray() ?? System.Array.Empty<Vector2>();
                light = mesh.Colors.ToArray();
            }

            public bool Matches(Snapshot other) =>
                vertices.SequenceEqual(other.vertices) && triangles.SequenceEqual(other.triangles)
                && cutouts.SequenceEqual(other.cutouts) && uv.SequenceEqual(other.uv)
                && fluid.SequenceEqual(other.fluid) && light.SequenceEqual(other.light);
        }
    }
}
