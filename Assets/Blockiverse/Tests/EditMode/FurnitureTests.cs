using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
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
        public void BedCannotExtendAcrossAChunkBoundaryIntoAnEmptyLanternHook(bool headFirst)
        {
            var world = World();
            var host = BlockMutationAuthority.CreateHost(world, B.Default);
            var head = new BlockPosition(3, 3, 3);
            var foot = new BlockPosition(3, 3, 4);
            var anchor = headFirst ? head : foot;
            var bed = headFirst ? B.WoodenBed : B.WoodenBedFoot;
            var hook = headFirst ? foot : head;
            var post = hook + new BlockPosition(0, -1, 0);
            world.SetBlock(post + new BlockPosition(0, -1, 0), B.WorkPlank, false);
            Assert.That(host.TryCommit(new BlockMutationRequest(0, post, B.LanternPost)).Accepted);
            var placement = new BlockMutationRequest(0, anchor, bed, B.Air);
            Assert.That(LightSources.ValidPostEdit(world, B.Default, anchor, bed), Is.False);
            Assert.That(host.TryCommit(placement).Accepted, Is.False);
            Assert.That(world.GetBlock(anchor), Is.EqualTo(B.Air));
            Assert.That(world.GetBlock(hook), Is.EqualTo(B.Air));
            Assert.That(host.TryCommit(new BlockMutationRequest(0, post, B.Air)).Accepted);
            Assert.That(LightSources.ValidPostEdit(world, B.Default, anchor, bed), Is.True);
            Assert.That(host.TryCommit(placement).Accepted);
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
        public void ThreeLeavesKeepOutsideHingesAndRepairAfterRemovingOne()
        {
            var world = World();
            var a = new BlockPosition(2, 1, 2);
            var b = new BlockPosition(3, 1, 2);
            var c = new BlockPosition(4, 1, 2);
            var host = BlockMutationAuthority.CreateHost(world, B.Default);
            foreach (var p in new[] { a, b, c })
                Assert.That(host.TryCommit(new BlockMutationRequest(0, p, B.DoorleafOpen)).Accepted);
            Assert.That(Furniture.DoorHinge(world, B.Default, a).X, Is.EqualTo(-1));
            Assert.That(Furniture.DoorHinge(world, B.Default, c).X, Is.EqualTo(1));
            Assert.That(host.TryCommit(new BlockMutationRequest(0, a, B.Air)).Accepted);
            Assert.That(Furniture.DoorHinge(world, B.Default, b).X, Is.EqualTo(-1));
            Assert.That(Furniture.DoorHinge(world, B.Default, c).X, Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void PairedLeavesFoldToOuterJambsAndKeepTheAisleClear(bool alongZ)
        {
            var world = World();
            var a = new BlockPosition(1, 1, 1);
            var b = a + new BlockPosition(alongZ ? 0 : 1, 0, alongZ ? 1 : 0);
            var host = BlockMutationAuthority.CreateHost(world, B.Default);
            foreach (var p in new[] { a, b })
                Assert.That(host.TryCommit(new BlockMutationRequest(0, p, B.Doorleaf)).Accepted);
            foreach (var p in new[] { a, b })
                Assert.That(host.TryCommit(new BlockMutationRequest(0, p, B.DoorleafOpen, B.Doorleaf)).Accepted);
            var mesh = ChunkMeshBuilder.Build(world, B.Default, default);
            var edges = mesh.Vertices.Select(p => alongZ ? p.z : p.x).ToArray();
            Assert.That(edges, Has.Some.LessThan(1.25f));
            Assert.That(edges, Has.Some.GreaterThan(2.75f));
            Assert.That(edges.All(edge => edge < 1.25f || edge > 2.75f), Is.True);
        }

        [Test]
        public void WoodworkNeverPaintsTheSameOutwardAreaTwice()
        {
            var world = World();
            var cell = new BlockPosition(2, 2, 2);
            foreach (var def in B.Default.All.Where(def => Furniture.IsWoodwork(def.Id)))
            {
                world.SetBlock(cell, def.Id, false);
                var v = ChunkMeshBuilder.Build(world, B.Default, default).Vertices;
                Assert.That(v.Count % 4, Is.Zero);
                // The six axis-aligned faces of each timber are emitted as
                // quads. Adjacent edges and opposite-facing joins are legal.
                for (int a = 0; a < v.Count; a += 4)
                for (int b = 0; b < a; b += 4)
                {
                    if (Vector3.Dot(Normal(a), Normal(b)) < .999f) continue;
                    var min = Vector3.Max(Vector3.Min(v[a], v[a + 2]), Vector3.Min(v[b], v[b + 2]));
                    var max = Vector3.Min(Vector3.Max(v[a], v[a + 2]), Vector3.Max(v[b], v[b + 2]));
                    var size = max - min;
                    const float epsilon = .00001f;
                    int widths = 0;
                    for (int axis = 0; axis < 3; axis++)
                        if (size[axis] > epsilon) widths++;
                        else if (size[axis] < -epsilon) { widths = -1; break; }
                    if (widths == 2)
                        Assert.Fail($"{def.Name} faces {a / 4} and {b / 4} overlap at {min} to {max}.");
                }
                Vector3 Normal(int i) => Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]).normalized;
            }
        }

        [Test]
        public void BedFabricHasOneDyeAcrossTheSeamAndAnUncoveredFoot()
        {
            var world = World();
            var head = new BlockPosition(1, 1, 1);
            var foot = new BlockPosition(1, 1, 2);
            world.SetBlock(head, B.WoodenBed, false);
            world.SetBlock(foot, B.WoodenBedFoot, false);
            var mesh = ChunkMeshBuilder.Build(world, B.Default, default);
            var mattress = 1 + FurnitureGeometry.MattressTop / 16;
            var top = Enumerable.Range(0, mesh.Vertices.Count)
                .Where(i => Mathf.Abs(mesh.Vertices[i].y - mattress) < .0001f && mesh.Vertices[i].z >= 1.99f)
                .Select(i => mesh.Uvs[i]);
            var cloth = BlockVisualAtlas.BedFabric(world.Seed, head, B.WoodenBed);
            Assert.That(top.Count(), Is.GreaterThan(8));
            Assert.That(top.All(uv => uv.x >= cloth.xMin - .0001f && uv.x <= cloth.xMax + .0001f &&
                uv.y >= cloth.yMin - .0001f && uv.y <= cloth.yMax + .0001f));
            Assert.That(mesh.Vertices.Where(v => v.z >= 2).Max(v => v.y), Is.EqualTo(mattress).Within(.0001f));
            Assert.That(Enumerable.Range(1, 32).Select(seed => BlockVisualAtlas.BedFabric(seed, head, B.WoodenBed))
                .Distinct().Count(), Is.EqualTo(3));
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
