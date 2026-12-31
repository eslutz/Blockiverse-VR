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

        [Test]
        public void LoadedBlockLookupDistinguishesEmptySectionsFromUnloadedEdits()
        {
            var world = new VoxelWorld(new WorldBounds(32, 32, 32), 16, 1);
            var p = new BlockPosition(-3, 7, 4);
            Assert.That(world.TryGetLoadedBlock(p, out _), Is.False);
            world.LoadFrontierColumn(-1, 0);
            Assert.That(world.TryGetLoadedBlock(p, out var block), Is.True);
            Assert.That(block, Is.EqualTo(BlockRegistry.Air));
            world.SetBlock(p, BlockRegistry.Graystone);
            Assert.That(world.TryGetLoadedBlock(p, out block), Is.True);
            Assert.That(block, Is.EqualTo(world.GetBlock(p)));
            Assert.That(world.TryGetLoadedBlock(new BlockPosition(-3, 32, 4), out _), Is.False);
            Assert.That(world.UnloadFrontierColumn(-1, 0), Is.True);
            Assert.That(world.TryGetKnownBlock(p, out block), Is.True);
            Assert.That(block, Is.EqualTo(BlockRegistry.Graystone));
            Assert.That(world.TryGetLoadedBlock(p, out _), Is.False);
        }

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

        [Test]
        public void FrontierColumnsExtendTheWorldBeyondItsCore()
        {
            var world = new VoxelWorld(new WorldBounds(32, 64, 32), 16, 7);
            var west = new BlockPosition(-5, 10, 3);
            Assert.That(world.Contains(west), Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(() => world.GetBlock(west));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.LoadFrontierColumn(1, 0), "overlaps the core");

            world.LoadFrontierColumn(-1, 0);
            Assert.That(world.Contains(west), Is.True);
            Assert.That(world.Contains(new BlockPosition(-5, 64, 3)), Is.False, "height is still bounded");
            Assert.That(world.Contains(new BlockPosition(-17, 10, 3)), Is.False);
            Assert.That(world.GetBlock(west), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.IsChunkEmpty(new ChunkCoordinate(-1, 0, 0)), Is.True);
            world.SetBlock(west, BlockRegistry.Bedroll);
            Assert.That(world.GetBlock(west), Is.EqualTo(BlockRegistry.Bedroll));
            Assert.That(world.IsChunkEmpty(new ChunkCoordinate(-1, 0, 0)), Is.False);
            Assert.That(world.HasBlockChange(west), Is.True);
            var rests = new List<BlockPosition>();
            var it = world.RestPlaces();
            while (it.MoveNext()) rests.Add(it.Current);
            Assert.That(rests, Does.Contain(west));

            Assert.That(world.UnloadFrontierColumn(-1, 0), Is.True);
            Assert.That(world.Contains(west), Is.False);
            Assert.That(world.HasBlockChange(west), Is.True, "edits outlive the column for saving");
            it = world.RestPlaces();
            while (it.MoveNext()) Assert.That(it.Current, Is.Not.EqualTo(west));

            // A worker builds a column in a scratch world; the live world adopts it whole.
            var scratch = new VoxelWorld(new WorldBounds(1, 64, 1), 16, 7);
            scratch.LoadFrontierColumn(3, -2);
            new FrontierGeneratorProbe().Generate(scratch, 3, -2);
            var deep = new BlockPosition(3 * 16 + 4, 0, -2 * 16 + 4);
            Assert.That(scratch.GetBlock(deep), Is.Not.EqualTo(BlockRegistry.Air));
            world.AdoptFrontierColumn(scratch, 3, -2);
            Assert.That(scratch.IsFrontierColumnLoaded(3, -2), Is.False);
            Assert.That(world.GetBlock(deep), Is.EqualTo(BlockRegistry.Deepmantle));
            Assert.That(world.FrontierColumns(), Is.EquivalentTo(new[] { (3, -2) }));
        }

        // Fills a column with bedrock, standing in for the frontier generator.
        sealed class FrontierGeneratorProbe
        {
            public void Generate(VoxelWorld world, int cx, int cz)
            {
                for (int x = cx * 16; x < cx * 16 + 16; x++)
                for (int z = cz * 16; z < cz * 16 + 16; z++)
                    world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.Deepmantle, false);
            }
        }
    }
}
