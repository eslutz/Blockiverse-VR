using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class CreativeEditHistoryTests
    {
        readonly BlockPosition a = new(1, 2, 3), b = new(1, 2, 4);
        VoxelWorld world;
        WorldEditService edits;

        [SetUp]
        public void Setup()
        {
            world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 1);
            edits = new WorldEditService();
        }

        void Write(BlockPosition cell, BlockId id)
        {
            var change = new BlockChange(cell, world.GetBlock(cell), id);
            world.SetBlock(cell, id);
            edits.History.RecordBlock(change);
        }

        WorldEditResult Apply(BlockChange change)
        {
            if (world.GetBlock(change.Position) != change.PreviousBlock) return WorldEditResult.Conflict;
            world.SetBlock(change.Position, change.NewBlock);
            return WorldEditResult.Success;
        }

        [Test]
        public void OneTimelineReplaysBlockThenRegionThenBlockInBothDirections()
        {
            Write(a, BlockRegistry.Graystone);
            Assert.That(edits.Fill(world, a, b, BlockRegistry.LooseLoam), Is.EqualTo(WorldEditResult.Success));
            Write(b, BlockRegistry.Air);
            Assert.That(edits.UndoCount, Is.EqualTo(3));
            void Replay(bool reverse) => Assert.That(edits.History.Replay(world, reverse, Apply, true),
                Is.EqualTo(WorldEditResult.Success));
            Replay(true);
            Assert.That(world.GetBlock(b), Is.EqualTo(BlockRegistry.LooseLoam));
            Replay(true);
            Assert.That(world.GetBlock(a), Is.EqualTo(BlockRegistry.Graystone));
            Assert.That(world.GetBlock(b), Is.EqualTo(BlockRegistry.Air));
            Replay(true);
            Assert.That(world.GetBlock(a), Is.EqualTo(BlockRegistry.Air));
            Replay(false);
            Replay(false);
            Replay(false);
            Assert.That(world.GetBlock(a), Is.EqualTo(BlockRegistry.LooseLoam));
            Assert.That(world.GetBlock(b), Is.EqualTo(BlockRegistry.Air));
            Replay(true);
            Write(a, BlockRegistry.Rootsoil);
            Assert.That(edits.RedoCount, Is.Zero);
        }

        [Test]
        public void AConflictingCellNeverUndoesPartOfARegionOrConsumesHistory()
        {
            Assert.That(edits.Fill(world, a, b, BlockRegistry.Graystone), Is.EqualTo(WorldEditResult.Success));
            world.SetBlock(b, BlockRegistry.Rootsoil);
            Assert.That(edits.History.Replay(world, true, Apply, false), Is.EqualTo(WorldEditResult.Unavailable));
            Assert.That(edits.Undo(world), Is.EqualTo(WorldEditResult.Conflict));
            Assert.That(world.GetBlock(a), Is.EqualTo(BlockRegistry.Graystone));
            Assert.That(world.GetBlock(b), Is.EqualTo(BlockRegistry.Rootsoil));
            Assert.That(edits.UndoCount, Is.EqualTo(1));
            Assert.That(edits.RedoCount, Is.Zero);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OnlyHostAcceptanceCanAdvanceTheCursor(bool accepted)
        {
            Write(a, BlockRegistry.Rootsoil);
            int submissions = 0;
            WorldEditResult Send(BlockChange change)
            {
                submissions++;
                Assert.That(change.PreviousBlock, Is.EqualTo(BlockRegistry.Rootsoil));
                Assert.That(change.NewBlock, Is.EqualTo(BlockRegistry.Air));
                return WorldEditResult.Pending;
            }
            Assert.That(edits.History.Replay(world, true, Send, false), Is.EqualTo(WorldEditResult.Pending));
            Assert.That(edits.History.Replay(world, true, Send, false), Is.EqualTo(WorldEditResult.Pending));
            Assert.That(edits.UndoCount, Is.EqualTo(1));
            Assert.That(submissions, Is.EqualTo(1));
            Assert.That(world.GetBlock(a), Is.EqualTo(BlockRegistry.Rootsoil));
            edits.History.Acknowledge(accepted);
            edits.History.Acknowledge(!accepted);
            Assert.That(edits.UndoCount, Is.EqualTo(accepted ? 0 : 1));
            Assert.That(edits.RedoCount, Is.EqualTo(accepted ? 1 : 0));
        }
    }
}
