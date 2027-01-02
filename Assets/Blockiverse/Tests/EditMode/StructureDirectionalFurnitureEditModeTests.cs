using Blockiverse.Voxel;
using NUnit.Framework;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    public sealed class StructureDirectionalFurnitureEditModeTests
    {
        static VoxelWorld World() => new VoxelWorld(new WorldBounds(32, 16, 32), 16, 6401);

        [TestCase(0, 0, 1)]
        [TestCase(2, 1, 0)]
        [TestCase(4, 0, -1)]
        [TestCase(6, -1, 0)]
        public void BedPairAndItsStateTravelAsOneEdit(int state, int dx, int dz)
        {
            var host = World();
            var mirror = World();
            var head = new BlockPosition(dx < 0 ? 16 : 15, 5, dz < 0 ? 16 : 15);
            var foot = head + new BlockPosition(dx, 0, dz);
            var authority = BlockMutationAuthority.CreateHost(host, B.Default);
            var place = authority.TryCommit(new BlockMutationRequest(0,
                new BlockChange(head, B.Air, B.WoodenBed, 0, state)));
            Assert.That(place.Accepted, Is.True, place.Message);
            mirror.ApplyPlayerEdit(place.Change, false);
            foreach (var world in new[] { host, mirror })
            {
                Assert.That(world.GetBlock(head), Is.EqualTo(B.WoodenBed));
                Assert.That(world.GetBlock(foot), Is.EqualTo(B.WoodenBedFoot));
                Assert.That(world.GetBlockState(foot), Is.EqualTo(state));
            }
            var remove = authority.TryCommit(new BlockMutationRequest(0, foot, B.Air, B.WoodenBedFoot));
            Assert.That(remove.Accepted, Is.True, remove.Message);
            mirror.ApplyPlayerEdit(remove.Change, false);
            Assert.That(mirror.GetBlock(head), Is.EqualTo(B.Air));
            Assert.That(mirror.GetBlock(foot), Is.EqualTo(B.Air));
        }

        [Test]
        public void MatUsesRotatedLegClearanceAndUnloadedPairRetainsState()
        {
            var world = World();
            var mat = new BlockPosition(8, 5, 8);
            world.SetBlock(mat, B.Bedroll, false, 2);
            world.SetBlock(mat + new BlockPosition(-1, 0, 0), B.Graystone);
            Assert.That(Furniture.BedrollLegsClear(world, mat), Is.False);
            Assert.That(Furniture.BedrollLegsClear(WorldWithLegacyMat(mat), mat), Is.True);

            var head = new BlockPosition(32, 5, 15);
            var foot = new BlockPosition(33, 5, 15);
            world.RecordUnloadedPlayerEdit(new BlockChange(head, B.Air, B.WoodenBed, 0, 2));
            Assert.That(world.GetBlockState(head), Is.EqualTo(2));
            Assert.That(world.GetBlockState(foot), Is.EqualTo(2));
        }

        static VoxelWorld WorldWithLegacyMat(BlockPosition mat)
        {
            var world = World();
            world.SetBlock(mat, B.Bedroll);
            world.SetBlock(mat + new BlockPosition(-1, 0, 0), B.Graystone);
            return world;
        }
    }
}
