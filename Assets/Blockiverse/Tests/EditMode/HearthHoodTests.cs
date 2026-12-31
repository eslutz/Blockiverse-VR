using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    public sealed class HearthHoodTests
    {
        static BlockPosition At(int x, int y, int z = 7) => new(x, y, z);
        static readonly BlockPosition Up = new(0, 1, 0);

        static VoxelWorld Fireplace(int width, int rows, int depth = 1)
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 32), 8, 6401);
            for (int z = 7; z < 7 + depth; ++z)
            for (int x = 6; x < 6 + width; ++x)
            {
                world.SetBlock(At(x, 1, z), B.Fireplace, false, FireplaceFuel.FullState);
                for (int y = 2; y < 2 + rows; ++y) world.SetBlock(At(x, y, z), B.Chimney, false);
            }
            return world;
        }

        [TestCase(1, 1, 4, 1)]
        [TestCase(2, 1, 1, 1)]
        [TestCase(3, 1, 2, 2)]
        [TestCase(4, 2, 3, 3)]
        [TestCase(3, 3, 6, 6)]
        public void CompleteRowsRaiseOneOpeningAndCapAtTheCentre(int width, int depth, int rows, int rise)
        {
            var world = Fireplace(width, rows, depth);
            for (int z = 7; z < 7 + depth; ++z)
            for (int x = 6; x < 6 + width; ++x)
            for (int y = 1; y <= rise + 1; ++y)
            {
                var part = HearthLayout.Describe(world, At(x, y, z));
                Assert.That(part.Piece, Is.EqualTo(y == 1 ? HearthPiece.RaisedBase :
                    y == rise + 1 ? HearthPiece.Hood : HearthPiece.Extension));
                Assert.That(part.Base, Is.EqualTo(At(x, 1, z)));
                Assert.That(part.Stack, Is.EqualTo(At(6 + (width - 1) / 2, 1 + rise, 7 + (depth - 1) / 2)));
                Assert.That(part.WestSpan + part.EastSpan + 1, Is.EqualTo(width));
                Assert.That(part.SouthSpan + part.NorthSpan + 1, Is.EqualTo(depth));
            }
            Assert.That(HearthLayout.Describe(world, At(6, rise + 2)).Piece, Is.EqualTo(HearthPiece.None));
        }

        [Test]
        public void AnOffsetStackCollectsTheEntireFireAndACapCannotLeakThroughTheShoulders()
        {
            var world = Fireplace(3, 2);
            var fires = new List<BlockPosition> { At(6, 1), At(7, 1), At(8, 1) };
            for (int y = 4; y <= 7; ++y) world.SetBlock(At(8, y), B.Chimney, false);
            for (int y = 0; y <= 6; ++y)
            for (int x = 4; x <= 10; ++x)
            for (int z = 4; z <= 10; ++z)
                if ((x == 4 || x == 10 || z == 4 || z == 10 || y == 0 || y == 6) && At(x,y,z) != At(8,6))
                    world.SetBlock(At(x, y, z), B.CutstoneBlock, false);

            var sky = new VoxelSkyLightMap(world, B.Default);
            var smoke = new HearthSmokeVolume();
            void Poll()
            {
                sky.Rebuild();
                smoke.Invalidate();
                for (int i = 0; i < 130; i++) smoke.Step(world, sky, fires);
            }
            Poll();
            Assert.That(smoke.OutletCount, Is.EqualTo(1));
            Assert.That(smoke.Outlet(0), Is.EqualTo(At(8, 8)));
            Assert.That(smoke.OutletLoad(0), Is.EqualTo(3));
            Assert.That(smoke.FireRise(1), Is.EqualTo(2));
            Assert.That(smoke.Density(At(6, 5)), Is.Zero);
            world.SetBlock(At(8, 8), B.WorkPlank);
            Poll();
            Assert.That(smoke.OutletCount, Is.Zero);
            Assert.That(smoke.Density(At(6, 5)), Is.Positive);
            world.SetBlock(At(8, 8), B.Air);
            world.SetBlock(At(7, 1), B.Fireplace, true, FireplaceFuel.EmptyState);
            fires.RemoveAt(1);
            Poll();
            Assert.That(smoke.OutletCount, Is.EqualTo(1));
            Assert.That(smoke.OutletLoad(0), Is.EqualTo(2));
            Assert.That(smoke.Density(At(6, 5)), Is.Zero);
            Assert.That(world.GetBlockState(At(6, 1)), Is.EqualTo(FireplaceFuel.FullState));
        }

        [Test]
        public void CappedHoodCanSpillFromAColdPerimeterAboveALowSurround()
        {
            var world = Fireplace(3, 2, 3);
            var center = At(7, 1, 8);
            for (int y = 0; y <= 5; ++y)
            for (int x = 4; x <= 10; ++x)
            for (int z = 5; z <= 11; ++z)
            {
                var cell = At(x, y, z);
                if (x == 4 || x == 10 || z == 5 || z == 11 || y == 0 || y == 5 ||
                    (y == 1 && (x == 5 || x == 9 || z == 6 || z == 10)))
                    world.SetBlock(cell, B.CutstoneBlock, false);
                else if (y == 1 && cell != center)
                    world.SetBlock(cell, B.Fireplace, false, FireplaceFuel.EmptyState);
            }
            world.SetBlock(At(7, 4, 8), B.WorkPlank);
            var smoke = new HearthSmokeVolume();
            var sky = new VoxelSkyLightMap(world, B.Default);
            var fires = new List<BlockPosition> { center };
            sky.Rebuild();
            for (int i = 0; i < 130; ++i) smoke.Step(world, sky, fires);
            Assert.That(smoke.OutletCount, Is.Zero);
            Assert.That(smoke.Density(At(5, 4, 7)), Is.Positive);
            Assert.That(smoke.Density(At(7, 4, 8)), Is.Zero);
        }

        [Test]
        public void OversizedRowsKeepLocalVentsWhenTheViewerMoves()
        {
            var world = new VoxelWorld(new WorldBounds(96, 16, 32), 8, 6401);
            for (int x = 1; x <= 65; ++x)
                world.SetBlock(At(x, 1), B.Fireplace, false, x == 17 || x == 49
                    ? FireplaceFuel.FullState : FireplaceFuel.EmptyState);
            world.SetBlock(At(1, 2), B.Chimney);
            var sky = new VoxelSkyLightMap(world, B.Default);
            sky.Rebuild();
            var smoke = new HearthSmokeVolume();
            var fires = new List<BlockPosition> { At(17, 1), At(49, 1) };
            for (int order = 0; order < 2; ++order)
            {
                smoke.Clear();
                fires.Reverse();
                smoke.Step(world, sky, fires);
                Assert.That(smoke.OutletCount, Is.EqualTo(2));
                Assert.That(smoke.Outlet(0), Is.EqualTo(fires[0] + Up));
                Assert.That(smoke.Outlet(1), Is.EqualTo(fires[1] + Up));
            }
        }

        [Test]
        public void PartialCoursesSelectOneThroatAndRevertCleanlyOnRemoval()
        {
            var world = Fireplace(3, 1);
            var floor = At(6, 1);
            world.SetBlock(At(8, 3), B.Chimney);
            Assert.That(HearthLayout.Describe(world, floor).Stack, Is.EqualTo(At(8, 2)));
            world.SetBlock(At(6, 3), B.Chimney);
            Assert.That(HearthLayout.Describe(world, At(8, 1)).Stack, Is.EqualTo(At(6, 2)));
            world.SetBlock(At(7, 3), B.Chimney);
            Assert.That(HearthLayout.Describe(world, floor).Stack, Is.EqualTo(At(7, 3)));
            world.SetBlock(At(7, 2), B.Air);
            Assert.That(HearthLayout.Describe(world, floor).Piece, Is.EqualTo(HearthPiece.None));
            world.SetBlock(At(7, 2), B.Chimney);
            world.SetBlock(At(8, 1, 8), B.Fireplace);
            Assert.That(HearthLayout.Describe(world, floor + Up).Piece, Is.EqualTo(HearthPiece.None),
                "Do not raise an incomplete L-shaped base.");
            world.SetBlock(At(8, 1, 8), B.Air);
            Assert.That(HearthLayout.Describe(world, floor + Up).Piece, Is.EqualTo(HearthPiece.Extension));
            world.SetBlock(floor, B.Campfire);
            Assert.That(HearthLayout.Describe(world, floor + Up).Piece, Is.EqualTo(HearthPiece.None));
        }
    }
}
