using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Voxel;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    // ADR 0013 step 1: chunked palette storage must behave exactly like the
    // dense array it replaced, including the order of CollectBlockPositions.
    public sealed class VoxelChunkStorageEditModeTests
    {
        static readonly BlockId[] Palette =
        {
            BlockRegistry.Air, BlockRegistry.Graystone, BlockRegistry.MeadowTurf, BlockRegistry.WorkPlank,
            BlockRegistry.Bedroll, BlockRegistry.ClearpaneGlass
        };

        [TestCase(37, 21, 29, 16)]
        [TestCase(48, 32, 16, 8)]
        [TestCase(5, 3, 7, 4)]
        public void MatchesADenseReferenceForRandomEdits(int width, int height, int depth, int chunkSize)
        {
            var world = new VoxelWorld(new WorldBounds(width, height, depth), chunkSize, 1);
            var reference = new BlockId[width * height * depth];
            var random = new Random(width * 7919 + height);
            int Index(int x, int y, int z) => x + width * (z + depth * y);
            for (int i = 0; i < 6000; i++)
            {
                int x = random.Next(width), y = random.Next(height), z = random.Next(depth);
                // Bias towards a few blocks so some chunks become uniform and some mixed.
                var block = Palette[random.Next(4) == 0 ? random.Next(Palette.Length) : random.Next(2)];
                world.SetBlock(new BlockPosition(x, y, z), block, false);
                reference[Index(x, y, z)] = block;
            }
            // Fill one whole storage chunk with a single block.
            for (int x = 0; x < Math.Min(16, width); x++)
            for (int y = 0; y < Math.Min(16, height); y++)
            for (int z = 0; z < Math.Min(16, depth); z++)
            {
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, false);
                reference[Index(x, y, z)] = BlockRegistry.Graystone;
            }

            for (int y = 0; y < height; y++)
            for (int z = 0; z < depth; z++)
            for (int x = 0; x < width; x++)
                Assert.That(world.GetBlock(new BlockPosition(x, y, z)), Is.EqualTo(reference[Index(x, y, z)]));

            foreach (var target in Palette)
            {
                var expected = new List<BlockPosition>();
                for (int i = 0; i < reference.Length; i++)
                {
                    if (reference[i] != target) continue;
                    int y = i / (width * depth), rest = i - y * width * depth;
                    expected.Add(new BlockPosition(rest % width, y, rest / width));
                }
                var actual = new List<BlockPosition>();
                world.CollectBlockPositions(target, actual);
                Assert.That(actual, Is.EqualTo(expected), $"{target} in dense order");
            }
            var pair = new HashSet<BlockId> { BlockRegistry.WorkPlank, BlockRegistry.Air };
            var both = new List<BlockPosition>();
            world.CollectBlockPositions(pair, both);
            Assert.That(both.Count, Is.EqualTo(reference.Count(pair.Contains)));

            for (int cx = 0; cx * chunkSize < width; cx++)
            for (int cy = 0; cy * chunkSize < height; cy++)
            for (int cz = 0; cz * chunkSize < depth; cz++)
            {
                bool empty = true;
                for (int x = cx * chunkSize; x < Math.Min(width, (cx + 1) * chunkSize); x++)
                for (int y = cy * chunkSize; y < Math.Min(height, (cy + 1) * chunkSize); y++)
                for (int z = cz * chunkSize; z < Math.Min(depth, (cz + 1) * chunkSize); z++)
                    empty &= reference[Index(x, y, z)] == BlockRegistry.Air;
                Assert.That(world.IsChunkEmpty(new ChunkCoordinate(cx, cy, cz)), Is.EqualTo(empty), $"chunk {cx},{cy},{cz}");
            }
        }

        [Test]
        public void ANewWorldIsAirAndOutOfBoundsStillThrows()
        {
            var world = new VoxelWorld(new WorldBounds(20, 20, 20), 16, 1);
            Assert.That(world.GetBlock(new BlockPosition(19, 19, 19)), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.IsChunkEmpty(new ChunkCoordinate(1, 1, 1)), Is.True);
            Assert.Throws<ArgumentOutOfRangeException>(() => world.GetBlock(new BlockPosition(20, 0, 0)));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.SetBlock(new BlockPosition(0, -1, 0), BlockRegistry.Graystone));
            var changes = new List<BlockChange>();
            world.BlockChanged += changes.Add;
            world.SetBlock(new BlockPosition(3, 3, 3), BlockRegistry.Air);
            Assert.That(changes, Is.Empty, "writing air over air is not a change");
            world.SetBlock(new BlockPosition(3, 3, 3), BlockRegistry.Graystone);
            Assert.That(changes.Single().PreviousBlock, Is.EqualTo(BlockRegistry.Air));
        }
    }
}
