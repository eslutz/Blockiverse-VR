using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class WorldEditServiceEditModeTests
    {
        VoxelWorld world;
        WorldEditService service;

        [SetUp]
        public void SetUp()
        {
            world = new VoxelWorld(new WorldBounds(16, 8, 16), chunkSize: 16, seed: 1);
            service = new WorldEditService();
        }

        [TestCase(0, 0, 1)]
        [TestCase(2, 1, 0)]
        [TestCase(4, 0, -1)]
        [TestCase(6, -1, 0)]
        public void StairFacingSurvivesClipboardReplayAndWorkerSnapshot(int facing, int dx, int dz)
        {
            var a = new BlockPosition(6, 3, 6);
            var b = a + new BlockPosition(dz, 0, -dx);
            Assert.That(BlockState.StairFacing(dx, dz, 0), Is.EqualTo(facing));
            Assert.That(BlockState.StairFacing(.01f, .01f, facing), Is.EqualTo(facing));
            foreach (var block in new[] { BlockRegistry.WoodenStairs, BlockRegistry.CutstoneStairs })
            {
                Assert.That(EnvironmentDynamicsController.CanHoldSnowLayer(block), Is.False);
                Assert.That(Furniture.CanStandOn(BlockRegistry.Default.Get(block)), Is.False);
                world.SetBlock(a, block, true, facing);
                var treads = FurnitureGeometry.At(world, a, block);
                Assert.That(treads.Length, Is.EqualTo(4));
                for (int i = 0; i < 4; i++)
                {
                    var part = treads[i];
                    Assert.That(part.Height, Is.EqualTo(4 * (i + 1)));
                    var x = (part.X + .5f * part.Width) / 16;
                    var z = (part.Z + .5f * part.Depth) / 16;
                    Assert.That(BlockState.StairHeight(facing, x, z), Is.EqualTo(part.Height / 16f));
                    Assert.That((x - .5f) * dx + (z - .5f) * dz, Is.EqualTo((i - 1.5f) * .25f));
                }
                Assert.That(ChunkMeshBuilder.Build(world, BlockRegistry.Default, default).FaceCount, Is.EqualTo(21));
                Assert.That(service.Copy(world, a, a), Is.EqualTo(WorldEditResult.Success));
                Assert.That(service.Paste(world, b), Is.EqualTo(WorldEditResult.Success));
                var snapshot = new VoxelWorld.Snapshot(world);
                snapshot.Take(0, 0, 15, 15, default, new BlockPosition(15, 7, 15));
                try
                {
                    Assert.That(service.Undo(world), Is.EqualTo(WorldEditResult.Success));
                    Assert.That(world.GetBlock(b), Is.EqualTo(BlockRegistry.Air));
                    Assert.That(snapshot.World.GetBlockState(b), Is.EqualTo(facing));
                    Assert.That(ChunkMeshBuilder.Build(snapshot.World, BlockRegistry.Default, default).FaceCount,
                        Is.EqualTo(34), "The side-by-side flight omits both internal sides.");
                }
                finally { snapshot.Release(); }
                Assert.That(service.Redo(world), Is.EqualTo(WorldEditResult.Success));
                Assert.That(world.GetBlockState(b), Is.EqualTo(facing));
                var host = BlockMutationAuthority.CreateHost(world, BlockRegistry.Default);
                BlockMutationResult Rotate(int state) => host.TryCommit(new BlockMutationRequest(0,
                    new BlockChange(b, block, block, facing, state)));
                Assert.That(Rotate(facing | 1).Accepted, Is.False);
                Assert.That(Rotate(facing | 8).Accepted, Is.False);
                Assert.That(Rotate(facing ^ 2).Accepted, Is.True);
                Assert.That(Rotate(facing).Accepted, Is.False, "Stale rotation");
                Assert.That(service.Undo(world), Is.EqualTo(WorldEditResult.Conflict));
                world.SetBlock(b, BlockRegistry.Air);
            }
        }

        [Test]
        public void StairContactUsesTreadsAndToolRackRailDoesNotOverlapPosts()
        {
            var capsule = new PlayerCapsule(.5f, .65f, .1f, PlayerCapsule.StandingHeight);
            Assert.That(capsule.Intersects(default(BlockPosition)), Is.True);
            Assert.That(capsule.Intersects(default, BlockRegistry.WoodenStairs, 0), Is.False);
            Assert.That(capsule.Intersects(default, BlockRegistry.WoodenStairs, 4), Is.True);
            var rack = FurnitureGeometry.Parts(BlockRegistry.ToolRack, default);
            for (int i = 0; i < rack.Length; i++)
            for (int j = i + 1; j < rack.Length; j++)
            {
                var a = rack[i];
                var b = rack[j];
                if (a.Z != b.Z || a.Depth != b.Depth) continue;
                Assert.That(a.X + a.Width <= b.X || b.X + b.Width <= a.X ||
                    a.Y + a.Height <= b.Y || b.Y + b.Height <= a.Y, Is.True,
                    $"Coplanar front faces on tool rack parts {i} and {j}");
            }
        }

        [Test]
        public void PersistentFoliageSurvivesClipboardDeletionAndReplayAndRejectsStateConflicts()
        {
            var a = new BlockPosition(6, 4, 6);
            var b = new BlockPosition(8, 4, 8);
            world.SetBlock(a, BlockRegistry.Leafmoss);
            world.SetBlockState(a, BlockState.Persistent);
            Assert.That(service.Copy(world, a, a), Is.EqualTo(WorldEditResult.Success));
            Assert.That(service.Paste(world, b), Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlockState(b), Is.EqualTo(BlockState.Persistent));
            Assert.That(service.Delete(world, a, a), Is.EqualTo(WorldEditResult.Success));
            Assert.That(service.Undo(world), Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlockState(a), Is.EqualTo(BlockState.Persistent));
            world.SetBlockState(a, 0);
            Assert.That(service.Redo(world), Is.EqualTo(WorldEditResult.Conflict));
            Assert.That(service.Fill(world, a, a, BlockRegistry.Leafmoss), Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlockState(a), Is.EqualTo(BlockState.Persistent));
            Assert.That(service.Undo(world), Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlockState(a), Is.Zero);
            world.SetBlockState(b, 0);
            Assert.That(service.Undo(world), Is.EqualTo(WorldEditResult.Conflict));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void SpawnsAreSingleUndoableEditsWithAtomicBoundaryAndOccupancyChecks(bool tree)
        {
            var origin = new BlockPosition(6, 1, 5);
            var top = new BlockPosition(6, 7, 5);
            BlockId expected = tree ? BlockRegistry.BranchwoodLog : BlockRegistry.Graystone;
            Assert.That(service.Spawn(world, top, tree), Is.EqualTo(WorldEditResult.OutOfBounds));
            Assert.That(world.GetChangedBlocks(), Is.Empty);
            service.History.Occupied = pos => pos == origin;
            Assert.That(service.Spawn(world, origin, tree), Is.EqualTo(WorldEditResult.Occupied));
            Assert.That(world.GetChangedBlocks(), Is.Empty);
            Assert.That(service.UndoCount, Is.Zero);
            service.History.Occupied = null;
            Assert.That(service.Spawn(world, origin, tree), Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlock(origin), Is.EqualTo(expected));
            Assert.That(service.UndoCount, Is.EqualTo(1));
            Assert.That(service.Undo(world), Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlock(origin), Is.EqualTo(BlockRegistry.Air));
            service.History.Occupied = pos => pos == origin;
            Assert.That(service.Redo(world), Is.EqualTo(WorldEditResult.Occupied));
            Assert.That(world.GetBlock(origin), Is.EqualTo(BlockRegistry.Air));
            service.History.Occupied = null;
            Assert.That(service.Redo(world), Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlock(origin), Is.EqualTo(expected));
        }

        [Test]
        public void RegionEditsRejectSplitFixturesBeforeAnyCellOrHistoryChanges()
        {
            var lower = new BlockPosition(1, 1, 1);
            var upper = new BlockPosition(1, 2, 1);
            Assert.That(service.Fill(world, lower, lower, BlockRegistry.Doorleaf), Is.EqualTo(WorldEditResult.IncompleteFixture));
            Assert.That(world.GetBlock(lower), Is.EqualTo(BlockRegistry.Air));
            Assert.That(service.UndoCount, Is.Zero);
            Assert.That(service.Fill(world, lower, upper, BlockRegistry.Doorleaf), Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlock(upper), Is.EqualTo(BlockRegistry.DoorleafUpper));
            Assert.That(service.Delete(world, upper, upper), Is.EqualTo(WorldEditResult.IncompleteFixture));
            Assert.That(service.Copy(world, lower, lower), Is.EqualTo(WorldEditResult.Success));
            Assert.That(service.Paste(world, new BlockPosition(2, 1, 1)), Is.EqualTo(WorldEditResult.IncompleteFixture));
            Assert.That(service.UndoCount, Is.EqualTo(1));
            Assert.That(service.Delete(world, lower, upper), Is.EqualTo(WorldEditResult.Success));
            Assert.That(service.Undo(world), Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlock(upper), Is.EqualTo(BlockRegistry.DoorleafUpper));
            Assert.That(service.Redo(world), Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlock(upper), Is.EqualTo(BlockRegistry.Air));
        }

        [Test]
        public void FillSetsAllBlocksInRegion()
        {
            var min = new BlockPosition(0, 0, 0);
            var max = new BlockPosition(3, 3, 3);

            WorldEditResult result = service.Fill(world, min, max, BlockRegistry.Graystone);

            Assert.That(result, Is.EqualTo(WorldEditResult.Success));

            for (int y = 0; y <= 3; y++)
            for (int z = 0; z <= 3; z++)
            for (int x = 0; x <= 3; x++)
                Assert.That(world.GetBlock(new BlockPosition(x, y, z)), Is.EqualTo(BlockRegistry.Graystone));
        }

        [Test]
        public void FillRejectsVolumeExceedingLimit()
        {
            var largeWorld = new VoxelWorld(new WorldBounds(64, 64, 64), chunkSize: 16, seed: 1);
            var min = new BlockPosition(0, 0, 0);
            var max = new BlockPosition(32, 32, 31);

            WorldEditResult result = service.Fill(largeWorld, min, max, BlockRegistry.Graystone);

            Assert.That(result, Is.EqualTo(WorldEditResult.VolumeLimitExceeded));
        }

        [Test]
        public void FillRejectsOutOfBoundsRegion()
        {
            var min = new BlockPosition(0, 0, 0);
            var max = new BlockPosition(100, 100, 100);

            WorldEditResult result = service.Fill(world, min, max, BlockRegistry.Graystone);

            Assert.That(result, Is.EqualTo(WorldEditResult.OutOfBounds));
        }

        [Test]
        public void ReplaceSwapsOnlyMatchingBlocks()
        {
            world.SetBlock(new BlockPosition(0, 0, 0), BlockRegistry.Graystone);
            world.SetBlock(new BlockPosition(1, 0, 0), BlockRegistry.LooseLoam);
            world.SetBlock(new BlockPosition(2, 0, 0), BlockRegistry.Graystone);

            var min = new BlockPosition(0, 0, 0);
            var max = new BlockPosition(2, 0, 0);

            WorldEditResult result = service.Replace(world, min, max, BlockRegistry.Graystone, BlockRegistry.BranchwoodLog);

            Assert.That(result, Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlock(new BlockPosition(0, 0, 0)), Is.EqualTo(BlockRegistry.BranchwoodLog));
            Assert.That(world.GetBlock(new BlockPosition(1, 0, 0)), Is.EqualTo(BlockRegistry.LooseLoam));
            Assert.That(world.GetBlock(new BlockPosition(2, 0, 0)), Is.EqualTo(BlockRegistry.BranchwoodLog));
        }

        [Test]
        public void ReplaceWithNoMatchingBlocksReturnsNothingToReplace()
        {
            var min = new BlockPosition(0, 0, 0);
            var max = new BlockPosition(2, 0, 0);

            WorldEditResult result = service.Replace(world, min, max, BlockRegistry.Graystone, BlockRegistry.BranchwoodLog);

            Assert.That(result, Is.EqualTo(WorldEditResult.NothingToReplace));
        }

        [Test]
        public void DeleteClearsRegionToAir()
        {
            service.Fill(world, new BlockPosition(0, 0, 0), new BlockPosition(2, 2, 2), BlockRegistry.Graystone);
            service.Delete(world, new BlockPosition(0, 0, 0), new BlockPosition(2, 2, 2));

            for (int y = 0; y <= 2; y++)
            for (int z = 0; z <= 2; z++)
            for (int x = 0; x <= 2; x++)
                Assert.That(world.GetBlock(new BlockPosition(x, y, z)), Is.EqualTo(BlockRegistry.Air));
        }

        [Test]
        public void CopyPasteRoundTrip()
        {
            world.SetBlock(new BlockPosition(0, 0, 0), BlockRegistry.Graystone);
            world.SetBlock(new BlockPosition(1, 0, 0), BlockRegistry.BranchwoodLog);
            world.SetBlock(new BlockPosition(0, 1, 0), BlockRegistry.LooseLoam);

            WorldEditResult copyResult = service.Copy(world, new BlockPosition(0, 0, 0), new BlockPosition(1, 1, 0));
            Assert.That(copyResult, Is.EqualTo(WorldEditResult.Success));
            Assert.That(service.HasClipboard, Is.True);

            WorldEditResult pasteResult = service.Paste(world, new BlockPosition(4, 0, 0));
            Assert.That(pasteResult, Is.EqualTo(WorldEditResult.Success));

            Assert.That(world.GetBlock(new BlockPosition(4, 0, 0)), Is.EqualTo(BlockRegistry.Graystone));
            Assert.That(world.GetBlock(new BlockPosition(5, 0, 0)), Is.EqualTo(BlockRegistry.BranchwoodLog));
            Assert.That(world.GetBlock(new BlockPosition(4, 1, 0)), Is.EqualTo(BlockRegistry.LooseLoam));
        }

        [Test]
        public void UndoRestoresPreviousState()
        {
            var pos = new BlockPosition(0, 0, 0);
            world.SetBlock(pos, BlockRegistry.Graystone);

            service.Fill(world, pos, pos, BlockRegistry.BranchwoodLog);
            Assert.That(world.GetBlock(pos), Is.EqualTo(BlockRegistry.BranchwoodLog));

            WorldEditResult undoResult = service.Undo(world);
            Assert.That(undoResult, Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlock(pos), Is.EqualTo(BlockRegistry.Graystone));
        }

        [Test]
        public void RedoReappliesAfterUndo()
        {
            var pos = new BlockPosition(0, 0, 0);
            service.Fill(world, pos, pos, BlockRegistry.BranchwoodLog);
            service.Undo(world);

            WorldEditResult redoResult = service.Redo(world);
            Assert.That(redoResult, Is.EqualTo(WorldEditResult.Success));
            Assert.That(world.GetBlock(pos), Is.EqualTo(BlockRegistry.BranchwoodLog));
        }

        [Test]
        public void NewActionClearsRedoHistory()
        {
            var pos = new BlockPosition(0, 0, 0);
            service.Fill(world, pos, pos, BlockRegistry.Graystone);
            service.Undo(world);
            Assert.That(service.RedoCount, Is.EqualTo(1));

            service.Fill(world, pos, pos, BlockRegistry.BranchwoodLog);
            Assert.That(service.RedoCount, Is.EqualTo(0));
        }

        [Test]
        public void UndoHistoryCappedAtLimit()
        {
            var pos = new BlockPosition(0, 0, 0);

            for (int i = 0; i <= GameModeConstants.CreativeUndoHistoryLimit; i++)
                service.Fill(world, pos, pos, i % 2 == 0 ? BlockRegistry.Graystone : BlockRegistry.Air);

            Assert.That(service.UndoCount, Is.EqualTo(GameModeConstants.CreativeUndoHistoryLimit));
        }

        [Test]
        public void UndoOnEmptyHistoryReturnsNothingToUndo()
        {
            WorldEditResult result = service.Undo(world);
            Assert.That(result, Is.EqualTo(WorldEditResult.NothingToUndo));
        }

        [Test]
        public void PasteWithoutClipboardReturnsNoClipboard()
        {
            WorldEditResult result = service.Paste(world, new BlockPosition(0, 0, 0));
            Assert.That(result, Is.EqualTo(WorldEditResult.NoClipboard));
        }

        [Test]
        public void ResetClearsUndoRedoAndClipboard()
        {
            var pos = new BlockPosition(0, 0, 0);
            world.SetBlock(pos, BlockRegistry.Graystone);
            service.Copy(world, pos, pos);
            service.Fill(world, pos, pos, BlockRegistry.BranchwoodLog);
            service.Undo(world);

            Assert.That(service.HasClipboard, Is.True);
            Assert.That(service.UndoCount, Is.EqualTo(0));
            Assert.That(service.RedoCount, Is.EqualTo(1));

            service.Reset();

            Assert.That(service.HasClipboard, Is.False);
            Assert.That(service.UndoCount, Is.EqualTo(0));
            Assert.That(service.RedoCount, Is.EqualTo(0));
            Assert.That(service.Undo(world), Is.EqualTo(WorldEditResult.NothingToUndo));
            Assert.That(service.Redo(world), Is.EqualTo(WorldEditResult.NothingToRedo));
            Assert.That(service.Paste(world, pos), Is.EqualTo(WorldEditResult.NoClipboard));
        }

        [Test]
        public void CopyRejectsVolumeExceedingLimit()
        {
            var hugeWorld = new VoxelWorld(new WorldBounds(64, 64, 64), chunkSize: 16, seed: 1);
            WorldEditResult result = service.Copy(hugeWorld, new BlockPosition(0, 0, 0), new BlockPosition(40, 40, 40));
            Assert.That(result, Is.EqualTo(WorldEditResult.VolumeLimitExceeded));
        }

        [Test]
        public void PasteAppliesAirCellsFromClipboard()
        {
            // Clipboard: Graystone at x=0, Air at x=1.
            world.SetBlock(new BlockPosition(0, 0, 0), BlockRegistry.Graystone);
            service.Copy(world, new BlockPosition(0, 0, 0), new BlockPosition(1, 0, 0));

            // Destination: LooseLoam at x=5 (where the clipboard's Air cell will land).
            world.SetBlock(new BlockPosition(5, 0, 0), BlockRegistry.LooseLoam);
            service.Paste(world, new BlockPosition(4, 0, 0));

            Assert.That(world.GetBlock(new BlockPosition(4, 0, 0)), Is.EqualTo(BlockRegistry.Graystone));
            Assert.That(world.GetBlock(new BlockPosition(5, 0, 0)), Is.EqualTo(BlockRegistry.Air),
                "Air cells in the clipboard must overwrite existing blocks to enable hollow-structure paste.");
        }

        [Test]
        public void PasteAirCellsAreUndoable()
        {
            world.SetBlock(new BlockPosition(0, 0, 0), BlockRegistry.Graystone);
            service.Copy(world, new BlockPosition(0, 0, 0), new BlockPosition(1, 0, 0));
            world.SetBlock(new BlockPosition(5, 0, 0), BlockRegistry.LooseLoam);

            service.Paste(world, new BlockPosition(4, 0, 0));
            Assert.That(world.GetBlock(new BlockPosition(5, 0, 0)), Is.EqualTo(BlockRegistry.Air));

            service.Undo(world);
            Assert.That(world.GetBlock(new BlockPosition(5, 0, 0)), Is.EqualTo(BlockRegistry.LooseLoam));
        }

        [Test]
        public void PasteWithAllAirClipboardDoesNotConsumeUndoSlot()
        {
            // Clipboard of all Air — paste should be a no-op and not push an undo entry.
            service.Copy(world, new BlockPosition(0, 0, 0), new BlockPosition(1, 0, 0));
            int undoBefore = service.UndoCount;

            service.Paste(world, new BlockPosition(4, 0, 0));

            Assert.That(service.UndoCount, Is.EqualTo(undoBefore));
        }

        [Test]
        public void RedoDoesNotGrowUndoHistoryBeyondLimit()
        {
            var pos = new BlockPosition(0, 0, 0);

            // Fill the undo history to the cap.
            for (int i = 0; i <= GameModeConstants.CreativeUndoHistoryLimit; i++)
                service.Fill(world, pos, pos, i % 2 == 0 ? BlockRegistry.Graystone : BlockRegistry.Air);

            Assert.That(service.UndoCount, Is.EqualTo(GameModeConstants.CreativeUndoHistoryLimit));

            // Undo everything, then redo everything — undo history must not exceed the cap.
            for (int i = 0; i < GameModeConstants.CreativeUndoHistoryLimit; i++)
                service.Undo(world);

            for (int i = 0; i < GameModeConstants.CreativeUndoHistoryLimit; i++)
                service.Redo(world);

            Assert.That(service.UndoCount, Is.EqualTo(GameModeConstants.CreativeUndoHistoryLimit));
        }
    }
}
