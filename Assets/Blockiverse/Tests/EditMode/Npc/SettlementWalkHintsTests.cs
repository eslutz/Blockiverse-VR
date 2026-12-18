using Blockiverse.Networking;
using Blockiverse.Voxel;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Tests.EditMode
{
    public sealed class SettlementWalkHintsTests
    {
        [Test]
        public void CampAndInnHaveBoundedIndependentSurfacesThatRetireOnEdits()
        {
            var world = new VoxelWorld(new WorldBounds(48, 8, 32), 8, 6401);
            var camp = new BlockPosition(10, 2, 12);
            var inn = new BlockPosition(32, 2, 12);
            for (int x = 0; x < 48; x++)
            for (int z = 0; z < 32; z++)
                world.SetBlock(new BlockPosition(x, 1, z), BlockRegistry.MeadowTurf, false);
            using var hints = new SettlementWalkHints(world, BlockRegistry.Default, camp, inn);
            var east = Offset(camp, 4, 0, 0);
            var north = Offset(inn, 0, 0, 4);
            Assert.That(hints.TryStep(0, camp, inn, out _), Is.False);
            Assert.That(hints.TryStep(0, camp, Offset(camp, 8, 0, 0), out _), Is.False);
            Assert.That(hints.TryStep(0, camp, east, out var a), Is.True);
            Assert.That(a, Is.EqualTo(Offset(camp, 1, 0, 0)));
            Assert.That(hints.TryStep(0, inn, north, out var b), Is.True);
            Assert.That(b, Is.EqualTo(Offset(inn, 0, 0, 1)));
            Assert.That(hints.TryStep(0, inn, north, out _), Is.False, "Two path queries per tick.");
            world.SetBlock(Offset(camp, -1, 1, 0), BlockRegistry.Graystone);
            Assert.That(hints.TryStep(4, camp, east, out _), Is.False);
            Assert.That(hints.TryStep(4, inn, north, out _), Is.True);
            world.SetBlock(Offset(inn, 1, -1, 0), BlockRegistry.Air);
            Assert.That(hints.TryStep(8, inn, north, out _), Is.False);
        }
    }
}
