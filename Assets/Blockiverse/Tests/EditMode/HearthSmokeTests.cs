using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    public sealed class HearthSmokeTests
    {
        readonly BlockPosition source = new(5, 1, 5);
        readonly BlockPosition ceiling = new(5, 3, 5);
        readonly BlockPosition floor = new(4, 1, 4);
        readonly BlockPosition wall = new(8, 2, 5);
        readonly BlockPosition roof = new(5, 4, 5);
        readonly List<BlockPosition> fires = new();
        VoxelWorld world;
        VoxelSkyLightMap sky;
        HearthSmokeVolume smoke;

        [SetUp]
        public void ClosedRoom()
        {
            world = new VoxelWorld(new WorldBounds(16, 16, 16), 8, 6401);
            for (int x = 2; x <= 8; ++x)
            for (int z = 2; z <= 8; ++z)
            for (int y = 0; y <= 4; ++y)
                if (x == 2 || z == 2 || x == 8 || z == 8 || y == 0 || y == 4)
                    world.SetBlock(new BlockPosition(x, y, z), B.CutstoneBlock, false);
            world.SetBlock(source, B.Campfire, false);
            sky = new VoxelSkyLightMap(world, B.Default);
            fires.Clear();
            fires.Add(source);
            smoke = new HearthSmokeVolume();
        }

        void Change(BlockPosition p, BlockId id)
        {
            world.SetBlock(p, id, false);
            sky.Rebuild();
            smoke.Invalidate();
        }

        void Poll(int count)
        {
            for (int i = 0; i < count; ++i) smoke.Step(world, sky, fires);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BothHearthsFillFromTheCeilingAndClearWhenTheFireGoesOut(bool fireplace)
        {
            if (fireplace) world.SetBlock(source, B.Fireplace, false, FireplaceFuel.FullState);
            Poll(7);
            Assert.That(smoke.Density(ceiling), Is.Positive);
            Assert.That(smoke.Density(floor), Is.Zero);
            Poll(165);
            Assert.That(smoke.Density(floor), Is.GreaterThan(.5f));
            Assert.That(smoke.Density(new BlockPosition(9, 2, 5)), Is.Zero);
            Assert.That(smoke.OutletCount, Is.Zero);
            fires.Clear();
            Poll(1);
            Assert.That(smoke.Count, Is.Positive);
            Poll(30);
            Assert.That(smoke.Count, Is.Zero);
        }

        [Test]
        public void AnOpeningVentsButGlassAndClosedDoorsDoNot()
        {
            Change(wall, B.ClearpaneGlass);
            Poll(120);
            Assert.That(smoke.Density(floor), Is.Positive);
            Assert.That(smoke.OutletCount, Is.Zero);
            Change(wall, B.Doorleaf);
            Poll(1);
            Assert.That(smoke.OutletCount, Is.Zero);
            Change(wall, B.DoorleafOpen);
            Poll(30);
            Assert.That(smoke.Density(floor), Is.Zero);
            Assert.That(smoke.OutletCount, Is.EqualTo(1));
            Assert.That(smoke.Outlet(0).X, Is.EqualTo(9));
            Change(wall, B.CutstoneBlock);
            Change(roof, B.Air);
            Poll(30);
            Assert.That(smoke.Outlet(0), Is.EqualTo(new BlockPosition(5, 2, 5)), "The air above the fire sees open sky.");
            Assert.That(smoke.Density(floor), Is.Zero);
        }

        [Test]
        public void AContinuousFlueExhaustsAboveTheRoofAndABlockedCapBacksUp()
        {
            for (int y = 2; y <= 5; y++) Change(new BlockPosition(5, y, 5), B.Chimney);
            var cap = new BlockPosition(5, 6, 5);
            Poll(130);
            Assert.That(smoke.Outlet(0), Is.EqualTo(cap));
            Assert.That(smoke.Density(ceiling), Is.Zero);
            Assert.That(smoke.Density(floor), Is.Zero);
            Change(cap, B.CutstoneBlock);
            Poll(145);
            Assert.That(smoke.OutletCount, Is.Zero);
            Assert.That(smoke.Density(floor), Is.Positive);
            Change(cap, B.Air);
            Poll(40);
            Assert.That(smoke.Density(floor), Is.Zero);
            Assert.That(smoke.Outlet(0), Is.EqualTo(cap));
        }

        [Test]
        public void AdjacentHearthsShareOneBoundedVolume()
        {
            var next = new BlockPosition(6, 1, 5);
            world.SetBlock(next, B.Fireplace, false, FireplaceFuel.FullState);
            fires.Add(next);
            Poll(200);
            Assert.That(smoke.Count, Is.EqualTo(73)); // 5 × 5 × 3, minus two hearth cells.
            Assert.That(smoke.Count, Is.LessThanOrEqualTo(HearthSmokeVolume.MaxCells));
            smoke.Clear();
            Assert.That(smoke.Count, Is.Zero);
            Assert.That(smoke.OutletCount, Is.Zero);
        }

        [Test]
        public void TwoFireplacesCanShareADirectFlueAndBackUpTogetherWhenCapped()
        {
            var next = new BlockPosition(6, 1, 5);
            var mouth = new BlockPosition(5, 6, 5);
            world.SetBlock(source, B.Fireplace, false, FireplaceFuel.FullState);
            world.SetBlock(next, B.Fireplace, false, FireplaceFuel.FullState);
            fires.Insert(0, next); // The nearer fire has no chimney of its own.
            for (int y = 2; y <= 5; y++) Change(new BlockPosition(5, y, 5), B.Chimney);
            Poll(150);
            Assert.That(smoke.OutletCount, Is.EqualTo(1));
            Assert.That(smoke.Outlet(0), Is.EqualTo(mouth));
            Assert.That(smoke.OutletLoad(0), Is.EqualTo(2));
            Assert.That(smoke.Density(new BlockPosition(6, 3, 5)), Is.Zero);
            Assert.That(smoke.Density(floor), Is.Zero);

            Change(mouth, B.CutstoneBlock);
            Poll(150);
            Assert.That(smoke.OutletCount, Is.Zero);
            Assert.That(smoke.Density(floor), Is.Positive);
            Change(mouth, B.Air);
            Poll(40);
            Assert.That(smoke.Density(floor), Is.Zero);
            Assert.That(smoke.OutletCount, Is.EqualTo(1));
            Assert.That(smoke.OutletLoad(0), Is.EqualTo(2));
        }

        [Test]
        public void SpentMiddleFireplaceStillConnectsTheFlueUntilRemoved()
        {
            var middle = new BlockPosition(6, 1, 5);
            var far = new BlockPosition(7, 1, 5);
            fires.Add(middle);
            fires.Add(far);
            foreach (var cell in fires) world.SetBlock(cell, B.Fireplace, false, FireplaceFuel.FullState);
            for (int y = 2; y <= 5; y++) Change(new BlockPosition(5, y, 5), B.Chimney);
            Poll(1);
            Assert.That(smoke.OutletCount, Is.EqualTo(1));
            Assert.That(smoke.OutletLoad(0), Is.EqualTo(3));
            Assert.That(smoke.FireScale(0), Is.GreaterThan(1f));

            FireplaceFuel.Advance(world, middle, int.MaxValue);
            fires.Remove(middle);
            Poll(150);
            Assert.That(smoke.FireCount, Is.EqualTo(2));
            Assert.That(smoke.SameHearth(0, 1), Is.True);
            Assert.That(smoke.FireScale(0), Is.EqualTo(1f), "A cold neighbor must not inflate the flame.");
            Assert.That(smoke.FireScale(1), Is.EqualTo(1f));
            Assert.That(smoke.OutletCount, Is.EqualTo(1));
            Assert.That(smoke.OutletLoad(0), Is.EqualTo(2), "The empty hearth carries smoke, but generates none.");
            Assert.That(smoke.Density(floor), Is.Zero);
            Change(middle, B.Air);
            Poll(150);
            Assert.That(smoke.SameHearth(0, 1), Is.False);
            Assert.That(smoke.OutletCount, Is.EqualTo(1));
            Assert.That(smoke.OutletLoad(0), Is.EqualTo(1));
            Assert.That(smoke.Density(floor), Is.Positive, "Removing the shared masonry disconnects the remote fire.");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void JoinedFiresFillTheSameSealedRoomFasterThanOne(bool fireplace)
        {
            // Sample away from the rising plumes so this compares smoke in the room.
            var upper = new BlockPosition(floor.X, ceiling.Y, floor.Z);
            var next = new BlockPosition(6, 1, 5);
            var id = fireplace ? B.Fireplace : B.Campfire;
            int state = fireplace ? FireplaceFuel.FullState : 0;
            world.SetBlock(source, id, false, state);
            sky.Rebuild();
            Poll(10);
            float singleUpper = smoke.Density(upper);
            Poll(55);
            float singleLower = smoke.Density(floor);
            Assert.That(singleUpper, Is.Positive);
            Assert.That(singleLower, Is.Positive);

            smoke.Clear();
            world.SetBlock(next, id, false, state);
            fires.Add(next);
            sky.Rebuild();
            Poll(10);
            Assert.That(smoke.Density(upper), Is.GreaterThan(singleUpper));
            Poll(55);
            Assert.That(smoke.Density(floor), Is.GreaterThan(singleLower));
            Assert.That(smoke.OutletCount, Is.Zero);
        }

        [TestCase(false, false, true)]
        [TestCase(true, false, false)]
        [TestCase(false, true, false)]
        public void OutdoorsOnlyMatchingSideBySideFiresShareALargerFlame(bool mixed, bool diagonal, bool joined)
        {
            var a = new BlockPosition(10, 1, 10);
            var b = new BlockPosition(11, 1, diagonal ? 11 : 10);
            world.SetBlock(a, B.Campfire, false);
            if (mixed) world.SetBlock(b, B.Fireplace, false, FireplaceFuel.FullState);
            else world.SetBlock(b, B.Campfire, false);
            sky.Rebuild();
            fires.Clear();
            fires.Add(a);
            fires.Add(b);
            Poll(1);
            Assert.That(smoke.FireCount, Is.EqualTo(2));
            Assert.That(new[] { smoke.Fire(0), smoke.Fire(1) }, Is.EquivalentTo(fires));
            Assert.That(smoke.SameHearth(0, 1), Is.EqualTo(joined));
            Assert.That(smoke.OutletCount, Is.EqualTo(2));
            for (int i = 0; i < 2; ++i)
            {
                Assert.That(smoke.OutletLoad(i), Is.EqualTo(1));
                if (joined) Assert.That(smoke.FireScale(i), Is.GreaterThan(1f));
                else Assert.That(smoke.FireScale(i), Is.EqualTo(1f));
            }
        }
    }
}
