using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using NUnit.Framework;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    public sealed class FurnitureTests
    {
        static VoxelWorld World() => new(new WorldBounds(8, 8, 8), 4, 6401);

        [TestCase(true)]
        [TestCase(false)]
        public void PairedFixtureCommitsAndReplaysAsOneEditAcrossChunks(bool door)
        {
            var host = World();
            var mirror = World();
            var authority = BlockMutationAuthority.CreateHost(host, B.Default);
            var log = new ChunkDeltaLog();
            var anchor = new BlockPosition(3, 3, 3);
            var first = door ? B.Doorleaf : B.WoodenBed;
            var second = door ? B.DoorleafUpper : B.WoodenBedFoot;
            var other = door ? new BlockPosition(3, 4, 3) : new BlockPosition(3, 3, 4);
            Assert.That(Furniture.Anchor(other, second), Is.EqualTo(anchor));
            int notifications = 0;
            host.BlockChanged += change =>
            {
                notifications++;
                bool placing = change.NewBlock != B.Air;
                Assert.That(host.GetBlock(anchor), Is.EqualTo(placing ? first : B.Air));
                Assert.That(host.GetBlock(other), Is.EqualTo(placing ? second : B.Air));
            };
            var placed = authority.TryCommit(new BlockMutationRequest(0, anchor, first, B.Air));
            Assert.That(placed.Accepted, Is.True);
            Assert.That(notifications, Is.EqualTo(2));
            Assert.That(host.GetChangedBlocks().Count, Is.EqualTo(2));
            log.Record(placed.Change, host.ChunkSize);
            ChunkDeltaLog.Replay(mirror, log.Deltas);
            Assert.That(mirror.GetBlock(anchor), Is.EqualTo(first));
            Assert.That(mirror.GetBlock(other), Is.EqualTo(second));

            var removed = authority.TryCommit(new BlockMutationRequest(0, other, B.Air, second));
            Assert.That(removed.Accepted, Is.True);
            Assert.That(host.GetChangedBlocks(), Is.Empty);
            Assert.That(notifications, Is.EqualTo(4));
            Assert.That(authority.TryCommit(new BlockMutationRequest(0, anchor, B.Air, first)).Accepted, Is.False);
            var delta = log.Record(removed.Change, host.ChunkSize);
            ChunkDeltaLog.Replay(mirror, new[] { delta });
            Assert.That(mirror.GetBlock(anchor), Is.EqualTo(B.Air));
            Assert.That(mirror.GetBlock(other), Is.EqualTo(B.Air));
            var rules = BlockHarvestRuleSet.CreateDefault();
            Assert.That(rules.Get(second).Drop, Is.EqualTo(rules.Get(first).Drop));
            Assert.That(rules.Get(second).Drop.Count, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void InvalidSecondCellCannotDestroyOrPartiallyPlace(bool door)
        {
            var world = World();
            var authority = BlockMutationAuthority.CreateHost(world, B.Default);
            var anchor = new BlockPosition(2, 2, 2);
            var id = door ? B.Doorleaf : B.WoodenBed;
            var other = door ? new BlockPosition(2, 3, 2) : new BlockPosition(2, 2, 3);
            world.SetBlock(other, B.StorageCrate, false);
            Assert.That(authority.TryCommit(new BlockMutationRequest(0, anchor, id)).Accepted, Is.False);
            Assert.That(world.GetBlock(anchor), Is.EqualTo(B.Air));
            Assert.That(world.GetBlock(other), Is.EqualTo(B.StorageCrate));
            Assert.That(authority.TryCommit(new BlockMutationRequest(0, new BlockPosition(7, 7, 7), id)).Accepted, Is.False);
            Assert.That(world.GetChangedBlocks(), Is.Empty);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OpeningReleasesPathAndLightAndLeavesASelectableHinge(bool hatch)
        {
            var world = World();
            var authority = BlockMutationAuthority.CreateHost(world, B.Default);
            var anchor = new BlockPosition(1, 1, 1);
            var other = hatch ? anchor : new BlockPosition(1, 2, 1);
            var id = hatch ? B.TrapHatch : B.Doorleaf;
            Assert.That(authority.TryCommit(new BlockMutationRequest(0, anchor, id)).Accepted, Is.True);
            var closed = world.GetBlock(other);
            Assert.That(B.Default.Get(closed).HasGroundCollider && B.Default.Get(closed).BlocksLight, Is.True);
            var request = new BlockMutationRequest(1, other, Furniture.Toggle(closed), closed);
            Assert.That(authority.TryCommit(request).Accepted, Is.True);
            Assert.That(authority.TryCommit(request).Accepted, Is.False, "Concurrent opening must not close the panel.");
            var open = world.GetBlock(anchor);
            Assert.That(B.Default.Get(open).HasGroundCollider || B.Default.Get(open).BlocksLight, Is.False);
            Assert.That(BlockPlacement.IsReplaceable(open, B.Default), Is.False);
            var mesh = ChunkMeshBuilder.Build(world, B.Default, default);
            Assert.That(mesh.TriangleCount, Is.GreaterThan(12));
            Assert.That(mesh.Vertices.Max(v => v.x), Is.LessThan(1.25f), "Clear the doorway centre and keep the panel along the hinge.");
            Assert.That(authority.TryCommit(new BlockMutationRequest(0, anchor, id, open)).Accepted, Is.True);
            Assert.That(world.GetBlock(other), Is.EqualTo(closed));
        }

        [Test]
        public void EveryWoodworkMeshFitsItsOwnCellAndHasAMappedDrop()
        {
            var world = World();
            var cell = new BlockPosition(2, 2, 2);
            var rules = BlockHarvestRuleSet.CreateDefault();
            foreach (var def in B.Default.All.Where(def => Furniture.IsWoodwork(def.Id)))
            {
                world.SetBlock(cell, def.Id, false);
                var mesh = ChunkMeshBuilder.Build(world, B.Default, default);
                Assert.That(mesh.TriangleCount, Is.GreaterThan(12), def.Name);
                Assert.That(mesh.Vertices.All(p => p.x >= 2 && p.x <= 3 && p.y >= 2 && p.y <= 3 &&
                    p.z >= 2 && p.z <= 3), Is.True, def.Name);
                var drop = rules.Get(def.Id).Drop;
                Assert.That(drop.Count, Is.EqualTo(1), def.Name);
                Assert.That(ItemRegistry.Default.Get(drop.ItemId).Kind, Is.EqualTo(ItemKind.Placeable), def.Name);
            }
        }
    }
}
