using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    public sealed class HearthInvalidationTests
    {
        static VoxelWorld World(int size = 16) => new(new WorldBounds(96, 32, 96), size, 6401);

        static BlockPosition Cell(int x, int y, bool alongZ = false) =>
            alongZ ? new BlockPosition(6, y, x) : new BlockPosition(x, y, 6);

        static void Row(VoxelWorld world, int start, int length, int height, bool alongZ = false)
        {
            for (int i = start; i < start + length; ++i)
            for (int dy = 0; dy <= height; ++dy)
                world.SetBlock(Cell(i, 15 + dy, alongZ), dy == 0 ? B.Fireplace : B.Chimney, false);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CompletingBreakingAndRedirectingTheHoodRebuildsTheFarBaseAndRoof(bool alongZ)
        {
            var world = World();
            Row(world, 6, 60, HearthLayout.MaxRise, alongZ);
            var floor = Cell(65, 15, alongZ);
            var roof = Cell(65, 15 + HearthLayout.MaxRise, alongZ);
            var stack = Cell(6, roof.Y + 1, alongZ);
            var gap = Cell(6, 16, alongZ);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, B.Default));
            try
            {
                void CheckEdit(BlockPosition p, BlockId id)
                {
                    world.SetBlock(p, id);
                    var changed = queue.DrainDirtyChunks();
                    Assert.That(changed, Does.Contain(world.GetChunkCoordinate(floor)));
                    Assert.That(changed, Does.Contain(world.GetChunkCoordinate(roof)));
                    Assert.That(changed, Has.No.Member(new ChunkCoordinate(4, 0, 4)));
                }

                CheckEdit(stack, B.Chimney);
                Assert.That(HearthLayout.Describe(world, roof).Stack, Is.EqualTo(Cell(6, roof.Y, alongZ)));
                CheckEdit(stack, B.Air);
                Assert.That(HearthLayout.Describe(world, roof).Stack, Is.EqualTo(Cell(35, roof.Y, alongZ)));
                CheckEdit(gap, B.Air);
                Assert.That(HearthLayout.Describe(world, floor).Piece, Is.EqualTo(HearthPiece.None));
                CheckEdit(gap, B.Chimney);
                Assert.That(HearthLayout.Describe(world, roof).Piece, Is.EqualTo(HearthPiece.Hood));
            }
            finally { queue.Detach(); }
        }

        [Test]
        public void SplitRejoinAndSizeLimitChangesInvalidateBothFormerAssemblies()
        {
            var world = World();
            Row(world, 4, HearthLayout.MaxSections, 1);
            var bridge = Cell(35, 15);
            var extension = Cell(4 + HearthLayout.MaxSections, 15);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, B.Default));
            try
            {
                void CheckEnds(BlockPosition cell, BlockId block)
                {
                    world.SetBlock(cell, block);
                    var changed = queue.DrainDirtyChunks();
                    foreach (int x in new[] { 4, 67 })
                    foreach (int y in new[] { 15, 16 })
                        Assert.That(changed, Does.Contain(world.GetChunkCoordinate(Cell(x, y))));
                }

                CheckEnds(bridge, B.Air);
                CheckEnds(bridge, B.Fireplace);
                CheckEnds(extension, B.Fireplace);
                Assert.That(HearthLayout.Describe(world, Cell(4, 15)).Piece, Is.EqualTo(HearthPiece.None));
                CheckEnds(extension, B.Air);
                Assert.That(HearthLayout.Describe(world, Cell(4, 15)).Piece, Is.EqualTo(HearthPiece.RaisedBase));
            }
            finally { queue.Detach(); }
        }

        [Test]
        public void RemovingTheBaseAlsoClearsTheDetachedTopAcrossTwoVerticalSeams()
        {
            var world = World(4);
            Row(world, 6, 2, HearthLayout.MaxRise);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, B.Default));
            try
            {
                world.SetBlock(Cell(6, 15), B.Air);
                Assert.That(queue.DrainDirtyChunks(), Does.Contain(world.GetChunkCoordinate(Cell(6, 21))));
            }
            finally { queue.Detach(); }
        }

        [Test]
        public void UnrelatedEditsStandaloneChimneysAndBurnTicksDoNotFloodTheRow()
        {
            var world = World();
            Row(world, 6, 60, 1);
            var p = Cell(6, 15);
            world.SetBlock(p, B.Fireplace, false, FireplaceFuel.FullState);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, B.Default));
            try
            {
                FireplaceFuel.Advance(world, p, world.DayTicks);
                Assert.That(queue.Count, Is.Zero);
                world.SetBlock(Cell(6, 18), B.Chimney); // Gap above the hood.
                world.SetBlock(new BlockPosition(6, 15, 7), B.CutstoneBlock);
                FireplaceFuel.Advance(world, p, int.MaxValue);
                var dirty = queue.DrainDirtyChunks();
                Assert.That(dirty, Does.Contain(world.GetChunkCoordinate(p)));
                Assert.That(dirty, Has.No.Member(world.GetChunkCoordinate(Cell(65, 16))));
            }
            finally { queue.Detach(); }
        }

        [TestCase(0)]
        [TestCase(1)]
        public void WorkerFreezesTheRemoteStackWithoutExpandingUnrelatedColumns(int layer)
        {
            var world = World();
            Row(world, 6, 60, 1);
            world.SetBlock(Cell(65, 17), B.Chimney, false);
            var distant = new BlockPosition(6, 15, 65);
            world.SetBlock(distant, B.Fireplace, false);
            var work = new ChunkMeshWork(world, B.Default, new VoxelSkyLightMap(world, B.Default),
                new VoxelEmitterIndex(world, B.Default));
            work.Take(new ChunkCoordinate(0, layer, 0));
            try
            {
                world.SetBlock(Cell(65, 17), B.Air);
                var section = HearthLayout.Describe(work.Blocks, Cell(6, 15 + layer));
                Assert.That(section.Stack, Is.EqualTo(Cell(65, 16)));
                Assert.That(work.Blocks.GetBlock(distant), Is.EqualTo(B.Air));
            }
            finally { work.Release(); }
        }

        [Test]
        public void OnlyAnOpenExtensionTransmitsLightAndRemoteEditsRelightItsReceivers()
        {
            var world = World();
            for (int x = 5; x <= 64; ++x)
            {
                world.SetBlock(new BlockPosition(x, 15, 15), B.Fireplace, false);
                world.SetBlock(new BlockPosition(x, 16, 15), B.Chimney, false);
                world.SetBlock(new BlockPosition(x, 17, 15), B.Chimney, false);
            }
            var source = new BlockPosition(63, 16, 13);
            var receiver = new BlockPosition(63, 16, 32);
            var extension = new BlockPosition(63, 16, 15);
            var remote = new BlockPosition(5, 17, 15);
            var independent = new BlockPosition(66, 16, 15);
            world.SetBlock(independent, B.Chimney);
            world.SetBlock(source, B.EverlightLantern);
            var sky = new VoxelSkyLightMap(world, B.Default);
            var index = new VoxelEmitterIndex(world, B.Default);
            var queue = new ChunkRebuildQueue(world, sky, index);
            var rays = new VoxelLightSampler.RayCells();
            var emitters = new List<VoxelLightSampler.MeshEmitter>
            {
                new(source, Vector3.one * .5f, LightSources.Everlight)
            };
            void Check(VoxelWorld view, bool open)
            {
                bool Pass(BlockPosition p) => VoxelLightSampler.IsLightPassable(view, p, B.Default.Get(B.Chimney));
                Assert.That(Pass(extension), Is.EqualTo(open));
                Assert.That(Pass(new BlockPosition(63, 17, 15)), Is.False, "Opaque hood or stack.");
                Assert.That(Pass(independent), Is.False, "Opaque freestanding chimney.");
                Assert.That(LightSources.Clear(view, source, receiver), Is.EqualTo(open));
                Assert.That(VoxelLightSampler.SampleEmitterReach(view, B.Default, receiver, default,
                    new[] { source }), Is.EqualTo(open ? 1f : 0f));
                rays.Begin();
                Assert.That(VoxelLightSampler.SampleMeshEmitters(view, B.Default, receiver, default,
                    emitters, out _, rays: rays), Is.EqualTo(open ? 1f : 0f));
            }

            var work = new ChunkMeshWork(world, B.Default, sky, index);
            work.Take(world.GetChunkCoordinate(receiver));
            try
            {
                Check(world, true);
                world.SetBlock(remote, B.Air);
                Assert.That(queue.DrainDirtyChunks(), Does.Contain(world.GetChunkCoordinate(receiver)));
                Check(world, false);
                Check(work.Blocks, true); // This worker cannot see the distant end of the row.
                world.SetBlock(remote, B.Chimney);
                Assert.That(queue.DrainDirtyChunks(), Does.Contain(world.GetChunkCoordinate(receiver)));
                Check(world, true);
            }
            finally
            {
                work.Release();
                queue.Detach();
            }
        }

        [Test]
        public void StreamingAConnectedFrontierColumnUpdatesTheRemoteHood()
        {
            var world = World();
            world.LoadFrontierColumn(-1, 0);
            Row(world, -4, 60, 1);
            var queue = new ChunkRebuildQueue(world);
            try
            {
                void CheckSeam()
                {
                    queue.MarkColumn(-1, 0);
                    var dirty = queue.DrainDirtyChunks();
                    Assert.That(dirty, Does.Contain(world.GetChunkCoordinate(Cell(55, 15))));
                    Assert.That(dirty, Does.Contain(world.GetChunkCoordinate(Cell(55, 16))));
                    Assert.That(dirty, Has.No.Member(new ChunkCoordinate(3, 1, 1)));
                }
                CheckSeam();
                Assert.That(world.UnloadFrontierColumn(-1, 0), Is.True);
                CheckSeam();
            }
            finally { queue.Detach(); }
        }
    }
}
