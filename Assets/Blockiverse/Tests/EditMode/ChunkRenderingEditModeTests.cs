using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Blockiverse.Tests.EditMode
{
    public sealed class ChunkRenderingEditModeTests
    {
        [Test]
        public void PathSurfacesRefreshTheOtherEndOfStepsAtIntersectingChunkSeams()
        {
            var world = new VoxelWorld(new WorldBounds(32, 32, 32), 16, 6401);
            var p = new BlockPosition(15, 15, 15);
            var id = BlockRegistry.MeadowTurf;
            world.SetBlock(p, id, false);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, BlockRegistry.Default));
            foreach (var surface in new[] { PathSurface.Gravel, PathSurface.None })
            {
                world.SetBlock(p, id, true, BlockState.PathState(surface));
                var dirty = queue.DrainDirtyChunks();
                Assert.That(dirty, Does.Contain(new ChunkCoordinate(1, 1, 0)));
                Assert.That(dirty, Does.Contain(new ChunkCoordinate(0, 1, 1)));
            }
            queue.Detach();
        }

        [TestCase(PathSurface.Dirt)]
        [TestCase(PathSurface.Gravel)]
        [TestCase(PathSurface.Stone)]
        public void PathSurfacesUseOneFlushTopAndPersistOnWorkerSnapshots(PathSurface finish)
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), 16, 6401);
            var p = new BlockPosition(15, 2, 4);
            var neighbor = new BlockPosition(16, 2, 4);
            var id = BlockRegistry.SnowcapTurf;
            world.SetBlock(p, id, false);
            var host = BlockMutationAuthority.CreateHost(world, BlockRegistry.Default);
            int state = BlockState.PathState(finish);
            var request = new BlockMutationRequest(0, new BlockChange(p, id, id, 0, state));
            Assert.That(host.TryCommit(request).Accepted, Is.True);
            Assert.That(host.TryCommit(request).Accepted, Is.False, "Reject delayed duplicate edits.");
            Assert.That(world.GetBlock(p), Is.EqualTo(id));
            Assert.That(world.SnapshotChanges().Single().Position, Is.EqualTo(p));
            var single = ChunkMeshBuilder.Build(world, BlockRegistry.Default, default);
            Assert.That(single.FaceCount, Is.EqualTo(10), "Five unmodified faces and five flush top patches.");
            float area = 0;
            for (int i = 0; i < single.Triangles.Count; i += 3)
            {
                var a = single.Vertices[single.Triangles[i]];
                var b = single.Vertices[single.Triangles[i + 1]];
                var c = single.Vertices[single.Triangles[i + 2]];
                if (a.y == 3 && b.y == 3 && c.y == 3) area += Vector3.Cross(b - a, c - a).y * .5f;
            }
            Assert.That(area, Is.EqualTo(1f).Within(.0001f));
            world.SetBlock(neighbor, BlockRegistry.MeadowTurf, false, BlockState.PathState(PathSurface.Dirt));
            var snapshot = new VoxelWorld.Snapshot(world);
            snapshot.Take(0, 0, 31, 15, default, default);
            try
            {
                var clear = new BlockMutationRequest(0, new BlockChange(p, id, id, state, BlockState.ClearedPath));
                Assert.That(host.TryCommit(clear).Accepted, Is.True);
                Assert.That(world.GetBlockState(p), Is.EqualTo(BlockState.ClearedPath));
                Assert.That(snapshot.World.GetBlockState(p), Is.EqualTo(state));
                Assert.That(ChunkMeshBuilder.Build(snapshot.World, BlockRegistry.Default, default).FaceCount, Is.EqualTo(8),
                    "Shared edge omits a side face and one border strip across the chunk seam.");
            }
            finally { snapshot.Release(); }
            world.SetBlock(p + new BlockPosition(0, 1, 0), BlockRegistry.WorkPlank);
            Assert.That(host.TryCommit(new BlockMutationRequest(0,
                new BlockChange(p, id, id, BlockState.ClearedPath, state))).Accepted, Is.False);
            Assert.That(BlockState.ValidForReplay(id, state | BlockState.Persistent, BlockRegistry.Default), Is.False);
        }

        [Test]
        public void ClearingAndRequeueingWorkCannotStealAnOlderChunksTurn()
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), 16, 6401);
            var queue = new ChunkRebuildQueue(world);
            var retired = new ChunkCoordinate(0, 0, 0);
            var older = new ChunkCoordinate(1, 0, 0);
            queue.MarkDirty(retired);
            queue.MarkDirty(older);
            for (int i = 0; i < 100; i++)
            {
                Assert.That(queue.ClearDirty(retired), Is.True);
                queue.MarkDirty(retired);
            }
            CollectionAssert.AreEqual(new[] { older }, queue.DrainDirtyChunks(1));
            CollectionAssert.AreEqual(new[] { retired }, queue.DrainDirtyChunks(1));
            queue.Detach();
        }

        [Test]
        public void NearbyMeshesReceiveCollisionBeforeTheBacklogWhileOlderMeshesStillAdvance()
        {
            var world = new VoxelWorld(new WorldBounds(96, 16, 16), 16, 5);
            var root = new GameObject("Streaming backlog");
            var viewer = new GameObject("Local viewer");
            var material = CreateBlockAtlasMaterial(out var atlas);
            try
            {
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                renderer.VisualRebuildBudget = renderer.ColliderRebuildBudget = 1;
                viewer.transform.position = new Vector3(88, 8, 8);
                renderer.Configure(world, BlockRegistry.Default, material, -1, localViewer: viewer.transform);
                var near = new BlockPosition(88, 8, 8);
                world.SetBlock(new BlockPosition(8, 8, 8), BlockRegistry.Graystone);
                world.SetBlock(near, BlockRegistry.Graystone);
                renderer.RebuildDirty();
                var first = root.GetComponentsInChildren<MeshCollider>().Single();
                Assert.That(first.sharedMesh, Is.Not.Null);
                Assert.That(first.sharedMesh.bounds.center.x, Is.GreaterThan(80f));
                for (int i = 0; i < 3; i++)
                {
                    world.SetBlock(near, i % 2 == 0 ? BlockRegistry.MeadowTurf : BlockRegistry.Graystone);
                    renderer.RebuildDirty();
                }
                Assert.That(root.GetComponentsInChildren<MeshCollider>().Any(c =>
                    c.sharedMesh != null && c.sharedMesh.bounds.center.x < 16f), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(viewer);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(atlas);
            }
        }

        [Test]
        public void QueuedCollisionFollowsTheNewFootingWhenTheViewerMovesBeforeCooking()
        {
            var world = new VoxelWorld(new WorldBounds(96, 32, 16), 16, 5);
            var root = new GameObject("Pending collision after relocation");
            var viewer = new GameObject("Local viewer");
            var material = CreateBlockAtlasMaterial(out var atlas);
            try
            {
                viewer.transform.position = new Vector3(8, 16.5f, 8);
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                renderer.ColliderRebuildBudget = 0;
                renderer.VisualRebuildBudget = 12;
                renderer.Configure(world, BlockRegistry.Default, material, -1, localViewer: viewer.transform);
                foreach (int x in new[] { 8, 72, 88 })
                    world.SetBlock(new BlockPosition(x, 15, 8), BlockRegistry.Graystone);
                renderer.RebuildDirty();
                Assert.That(renderer.PendingColliderRebuildCount, Is.EqualTo(3));
                viewer.transform.position = new Vector3(88, 16.5f, 8);
                renderer.ProcessPendingColliderRebuilds(1);
                var first = root.GetComponentsInChildren<MeshCollider>().Single(c => c.sharedMesh != null);
                Assert.That(first.sharedMesh.bounds.center.x, Is.GreaterThan(80f),
                    "The floor beneath the current head must beat both the old focus and the adjacent column.");
                renderer.ProcessPendingColliderRebuilds(2);
                Assert.That(renderer.PendingColliderRebuildCount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(viewer);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(atlas);
            }
        }

        [Test]
        public void NearbyCollisionTakesPriorityWithoutStarvingOlderDistantWork()
        {
            var world = new VoxelWorld(new WorldBounds(80, 16, 16), 16, 5);
            var root = new GameObject("Moving collision backlog");
            var material = CreateBlockAtlasMaterial(out var atlas);
            try
            {
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                renderer.ColliderRebuildBudget = 1;
                renderer.Configure(world, BlockRegistry.Default, material, -1, localViewer: root.transform);
                var near = new BlockPosition(3, 3, 3);
                world.SetBlock(new BlockPosition(74, 3, 3), BlockRegistry.Graystone);
                world.SetBlock(near, BlockRegistry.Graystone);
                renderer.RebuildDirty();

                var colliders = root.GetComponentsInChildren<MeshCollider>();
                Assert.That(colliders, Has.Length.EqualTo(2));
                var first = colliders.Single(c => c.sharedMesh != null);
                Assert.That(first.sharedMesh.bounds.center.x, Is.LessThan(16f));
                for (int frame = 0; frame < 8; ++frame)
                {
                    world.SetBlock(near, frame % 2 == 0 ? BlockRegistry.MeadowTurf : BlockRegistry.Graystone);
                    renderer.RebuildDirty();
                }
                Assert.That(colliders.All(c => c.sharedMesh != null), Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(atlas);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FrontierUnloadCancelsQueuedCooksBeforeTheSameColumnReturns(bool nearby)
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 5);
            var root = new GameObject("Returning frontier column");
            var material = CreateBlockAtlasMaterial(out var atlas);
            try
            {
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                renderer.ColliderRebuildBudget = 0;
                renderer.Configure(world, BlockRegistry.Default, material, -1,
                    localViewer: nearby ? root.transform : null);
                for (int visit = 0; visit < 2; visit++)
                {
                    world.LoadFrontierColumn(-1, 0);
                    world.SetBlock(new BlockPosition(-8, 1, 4), BlockRegistry.Graystone, trackChange: false);
                    world.SetBlock(new BlockPosition(-8, 2, 4), BlockRegistry.Reedgrass, trackChange: false);
                    world.SetBlock(new BlockPosition(-3, 1, 4), BlockRegistry.Freshwater, trackChange: false);
                    renderer.FrontierColumnLoaded(-1, 0);
                    renderer.RebuildDirty();
                    Assert.That(renderer.PendingColliderRebuildCount, Is.EqualTo(3));
                    if (visit == 0)
                    {
                        world.UnloadFrontierColumn(-1, 0);
                        renderer.FrontierColumnUnloaded(-1, 0);
                        Assert.That(renderer.PendingColliderRebuildCount, Is.Zero);
                    }
                }
                renderer.ProcessPendingColliderRebuilds(3);
                Assert.That(renderer.PendingColliderRebuildCount, Is.Zero);
                Assert.That(root.GetComponentsInChildren<MeshCollider>().Count(item => item.sharedMesh != null), Is.EqualTo(3));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(atlas);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GlassRespectsSceneDepthAndKeepsOneSolidTargetAcrossEdits(bool startsWithGlass)
        {
            var root = new GameObject("Glass depth check");
            var material = CreateBlockAtlasMaterial(out var atlas);
            try
            {
                var cell = new BlockPosition(4, 2, 4);
                var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 6401);
                world.SetBlock(cell, startsWithGlass ? BlockRegistry.ClearpaneGlass : BlockRegistry.Graystone);
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, BlockRegistry.CreateDefault(), material, BlockiverseProject.InteractionLayerIndex);
                var target = root.GetComponentInChildren<VoxelChunkTarget>();
                var contact = target.GetComponent<MeshCollider>();
                var geometry = contact.sharedMesh;
                MeshRenderer Active() => root.GetComponentsInChildren<MeshRenderer>().Single(r => r.enabled);
                if (!startsWithGlass)
                    Assert.That(Active().gameObject, Is.SameAs(target.gameObject), "Plain chunks need no extra visual.");

                MeshRenderer first = null;
                foreach (var block in new[] { BlockRegistry.ClearpaneGlass, BlockRegistry.Graystone, BlockRegistry.ClearpaneGlass })
                {
                    world.SetBlock(cell, block);
                    renderer.RebuildDirty();
                    var visual = Active();
                    if (first == null) first = visual;
                    Assert.That(visual, Is.SameAs(first));
                    Assert.That(visual.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(geometry));
                    Assert.That(visual.gameObject.layer, Is.Not.EqualTo(BlockiverseProject.InteractionLayerIndex),
                        "The HUD's always-visible transparent pass would show windows through walls.");
                    Assert.That(visual.sharedMaterials.Length, Is.EqualTo(block == BlockRegistry.ClearpaneGlass ? 2 : 1));
                    Assert.That(contact.gameObject.layer, Is.EqualTo(BlockiverseProject.InteractionLayerIndex));
                    Assert.That(contact.sharedMesh, Is.SameAs(geometry));
                    Assert.That(contact.Raycast(new Ray(new Vector3(4.5f, 2.5f, 2), Vector3.forward), out var hit, 3), Is.True);
                    Assert.That(target.TryGetHitBlock(hit, out var selected), Is.True);
                    Assert.That(selected, Is.EqualTo(cell));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(atlas);
            }
        }

        [Test]
        public void InsetFixturesKeepTheSupportingWallVisibleAcrossAChunkBoundary()
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), chunkSize: 16, seed: 1);
            var wall = new BlockPosition(15, 4, 4);
            var neighbor = new BlockPosition(16, 4, 4);
            world.SetBlock(wall, BlockRegistry.Graystone, trackChange: false);

            foreach (var id in new[] { BlockRegistry.Graystone, BlockRegistry.ReedBasket,
                BlockRegistry.PantryJar, BlockRegistry.LumenLamp })
            {
                world.SetBlock(neighbor, id, trackChange: false);
                var mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0));
                Assert.That(mesh.FaceCount, Is.EqualTo(id == BlockRegistry.Graystone ? 5 : 6),
                    $"Wrong visible wall face count beside {id}.");
            }
        }

        // Cutout leaves alone use different values for face and light occlusion. Exercise
        // both consumers to detect an accidental swap at either call site.
        [Test]
        public void CutoutLeavesEmitTheirInteriorFacesInsteadOfAHollowShell()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 1);

            // A 2x2x2 canopy exposes 24 outer faces and 12 shared interior planes.
            for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
                world.SetBlock(new BlockPosition(1 + x, 1 + y, 1 + z), BlockRegistry.Leafmoss, trackChange: false);

            ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0));

            // 24 exterior faces (each side of the 2x2x2 is four quads) + 12 interior boundaries
            // (3 axes x 4 pairs), each emitted ONCE. A hollow shell would be 24; emitting every
            // interior boundary from both sides would be 48.
            Assert.That(mesh.CutoutTriangleCount, Is.EqualTo(36 * 2),
                "Leaves must emit interior faces — a canopy read through its alpha gaps is a hollow " +
                "shell otherwise (24). Emitting each shared plane twice (48) z-fights instead.");
            Assert.That(mesh.TriangleCount, Is.EqualTo(0),
                "Leaf geometry belongs to the cutout submesh, never the opaque one.");
        }

        [Test]
        public void CanopyInteriorEmitsEachSharedPlaneOnlyOnce()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 1);

            for (int x = 0; x < 3; x++)
            for (int y = 0; y < 3; y++)
            for (int z = 0; z < 3; z++)
                world.SetBlock(new BlockPosition(2 + x, 2 + y, 2 + z), BlockRegistry.Leafmoss, trackChange: false);

            ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0));

            // Two coincident coplanar quads at equal depth, both writing depth, both two-sided, and
            // carrying different baked light (each walks outward the opposite way) do not merely
            // waste fill — they z-fight and flicker per eye. This is the same defect the fluid
            // same-family merge above ShouldRenderFace exists to prevent in lakes.
            var centroids = new HashSet<Vector3>();
            var duplicates = new List<Vector3>();

            for (int i = 0; i + 5 < mesh.CutoutTriangles.Count; i += 6)
            {
                Vector3 centroid = Vector3.zero;
                // A quad is two triangles over four unique vertices; indices 0,1,2 cover three of
                // them and index 5 the fourth.
                foreach (int corner in new[] { i, i + 1, i + 2, i + 5 })
                    centroid += mesh.Vertices[mesh.CutoutTriangles[corner]];

                centroid /= 4.0f;
                if (!centroids.Add(centroid))
                    duplicates.Add(centroid);
            }

            Assert.That(duplicates, Is.Empty,
                $"{duplicates.Count} cutout quads are coincident with another; each shared plane " +
                "between two leaf cells must be emitted exactly once or they z-fight.");
        }

        [Test]
        public void CutoutLeavesStillShadeTheGroundBeneathThem()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 1);
            var canopy = new BlockPosition(4, 10, 4);
            world.SetBlock(canopy, BlockRegistry.Leafmoss, trackChange: false);

            var skyLight = new VoxelSkyLightMap(world, registry);

            // Directly beneath the canopy is shaded; an adjacent open column is not. Reading
            // OccludesFaces here (false for leaves) would let full sky through and both would match.
            Assert.That(
                VoxelLightSampler.SampleSkyExposure(world, registry, new BlockPosition(4, 9, 4), skyLight: skyLight),
                Is.LessThan(1.0f),
                "A canopy must shade the ground beneath it (Pinewild §13.2), even though it hides no faces.");
            Assert.That(
                VoxelLightSampler.SampleSkyExposure(world, registry, new BlockPosition(6, 9, 6), skyLight: skyLight),
                Is.EqualTo(1.0f),
                "An open column beside the tree must still see full sky, or the fixture proves nothing.");
        }

        [Test]
        public void InteriorLeafFacesAreDimmedRatherThanBlack()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 1);

            for (int x = 0; x < 3; x++)
            for (int y = 0; y < 3; y++)
            for (int z = 0; z < 3; z++)
                world.SetBlock(new BlockPosition(2 + x, 2 + y, 2 + z), BlockRegistry.Leafmoss, trackChange: false);

            ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0));

            // Leaves stopped occluding faces but still block light, so an interior face looks into
            // another leaf cell. Sampling light there returns cave darkness and paints the whole
            // canopy interior pure black — the mesher must walk out to a lit cell instead.
            //
            // Count vertices baked to ZERO sky, not the brightest vertex. The canopy's EXTERIOR
            // faces sample air and always bake full sky, so a max-brightness assertion reads 1.0
            // whether or not every interior face is black — it cannot fail. (Established by
            // mutation: removing the outward light walk left that version of this test green.)
            int blackVertices = 0;
            foreach (Color c in mesh.Colors)
            {
                if (c.r <= 0.0f)
                    blackVertices++;
            }

            Assert.That(mesh.Colors, Is.Not.Empty);
            Assert.That(blackVertices, Is.EqualTo(0),
                $"{blackVertices} of {mesh.Colors.Count} canopy vertices baked to zero sky light: interior " +
                "faces are sampling inside a light-blocking leaf cell instead of walking out to one " +
                "that transmits light.");
        }

        [Test]
        public void ThickCanopyInteriorIsStillDimmedRatherThanBlack()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(24, 24, 24), chunkSize: 24, seed: 1);

            // Deliberately THICKER than the mesher's outward light-search budget. The 3x3x3 fixture
            // used by the sibling test sits inside that budget, so it cannot reach this case — and
            // real canopies do: PlaceCanopyRound uses radius 3 (seven cells across) and adjacent
            // trees overlap into thicker masses still. Measuring against the convenient fixture
            // rather than what the world generates is exactly how this stayed hidden.
            const int size = 11;
            for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
            for (int z = 0; z < size; z++)
                world.SetBlock(new BlockPosition(6 + x, 6 + y, 6 + z), BlockRegistry.Leafmoss, trackChange: false);

            ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0));

            int blackVertices = 0;
            foreach (Color c in mesh.Colors)
            {
                if (c.r <= 0.0f)
                    blackVertices++;
            }

            Assert.That(mesh.Colors, Is.Not.Empty);
            Assert.That(blackVertices, Is.EqualTo(0),
                $"{blackVertices} of {mesh.Colors.Count} vertices baked to zero sky light. A face buried " +
                "deeper than the outward light search can reach must fall back to the depth falloff, " +
                "not multiply it by a cave-dark sample and collapse to black.");
        }

        [Test]
        public void TurfSamplesGrassOnTopDirtOnTheSidesAndLoamUnderneath()
        {
            // The reason the world reads uniformly green: without per-face tiles a turf block
            // samples one tile on all six faces, so a hillside is the same colour from every angle.
            Rect top = BlockVisualAtlas.GetTileRect(BlockRegistry.MeadowTurf, ChunkMeshBuilder.TopFaceIndex);
            Rect bottom = BlockVisualAtlas.GetTileRect(BlockRegistry.MeadowTurf, ChunkMeshBuilder.BottomFaceIndex);
            Rect side = BlockVisualAtlas.GetTileRect(BlockRegistry.MeadowTurf, 0);

            Assert.That(top, Is.EqualTo(BlockVisualAtlas.GetTileRect(BlockRegistry.MeadowTurf)),
                "Top keeps the block's own grass tile.");
            Assert.That(side, Is.Not.EqualTo(top), "Sides must use the dirt-with-fringe tile.");
            Assert.That(bottom, Is.Not.EqualTo(top), "The underside must not be grass.");
            Assert.That(bottom, Is.EqualTo(BlockVisualAtlas.GetTileRect(BlockRegistry.LooseLoam)),
                "The underside reuses loose_loam rather than authoring a fourth tile.");
        }

        [Test]
        public void LogsShowEndGrainOnBothCapsAndBarkAroundTheSides()
        {
            Rect top = BlockVisualAtlas.GetTileRect(BlockRegistry.BranchwoodLog, ChunkMeshBuilder.TopFaceIndex);
            Rect bottom = BlockVisualAtlas.GetTileRect(BlockRegistry.BranchwoodLog, ChunkMeshBuilder.BottomFaceIndex);
            Rect side = BlockVisualAtlas.GetTileRect(BlockRegistry.BranchwoodLog, 0);

            // Both cut ends are end grain — unlike turf, whose top is its own tile.
            Assert.That(top, Is.EqualTo(bottom), "Both log caps show end grain.");
            Assert.That(side, Is.Not.EqualTo(top), "The sides are bark, not end grain.");
            Assert.That(side, Is.EqualTo(BlockVisualAtlas.GetTileRect(BlockRegistry.BranchwoodLog)),
                "Bark is the block's own tile.");
        }

        [Test]
        public void BlocksWithoutFaceOverridesSampleOneTileOnEveryFace()
        {
            // The fallback that keeps all ~90 other blocks unaffected.
            Rect plain = BlockVisualAtlas.GetTileRect(BlockRegistry.Graystone);

            for (int face = 0; face < 6; face++)
            {
                Assert.That(BlockVisualAtlas.GetTileRect(BlockRegistry.Graystone, face), Is.EqualTo(plain),
                    $"Graystone declares no face overrides, so face {face} must fall back to its single tile.");
            }
        }

        [Test]
        public void MeshBuilderEmitsOnlyExteriorFacesForSingleSolidBlock()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 1);
            world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.Graystone, trackChange: false);

            ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0));

            Assert.That(mesh.FaceCount, Is.EqualTo(6));
            Assert.That(mesh.Vertices, Has.Count.EqualTo(24));
            Assert.That(mesh.Triangles, Has.Count.EqualTo(36));
            Assert.That(mesh.Uvs, Has.Count.EqualTo(24));
            Assert.That(mesh.Colors, Has.Count.EqualTo(24));
        }

        [Test]
        public void MeshBuilderReusesSolidAndFluidOutputLists()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 1);
            world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.Graystone, trackChange: false);
            world.SetBlock(new BlockPosition(2, 1, 1), BlockRegistry.Freshwater, trackChange: false);

            ChunkMeshData firstSolid = ChunkMeshBuilder.Build(
                world,
                registry,
                new ChunkCoordinate(0, 0, 0),
                out ChunkMeshData firstFluid);
            List<Vector3> solidVertices = firstSolid.Vertices;
            List<int> solidTriangles = firstSolid.Triangles;
            List<Vector2> solidUvs = firstSolid.Uvs;
            List<Color> solidColors = firstSolid.Colors;
            List<Vector3> fluidVertices = firstFluid.Vertices;
            List<int> fluidTriangles = firstFluid.Triangles;
            List<Vector2> fluidUvs = firstFluid.Uvs;
            List<Color> fluidColors = firstFluid.Colors;

            Assert.That(firstSolid.FaceCount, Is.GreaterThan(0));
            Assert.That(firstFluid.FaceCount, Is.GreaterThan(0));

            ChunkMeshData secondSolid = ChunkMeshBuilder.Build(
                world,
                registry,
                new ChunkCoordinate(0, 0, 0),
                out ChunkMeshData secondFluid);

            Assert.That(secondSolid.Vertices, Is.SameAs(solidVertices));
            Assert.That(secondSolid.Triangles, Is.SameAs(solidTriangles));
            Assert.That(secondSolid.Uvs, Is.SameAs(solidUvs));
            Assert.That(secondSolid.Colors, Is.SameAs(solidColors));
            Assert.That(secondFluid.Vertices, Is.SameAs(fluidVertices));
            Assert.That(secondFluid.Triangles, Is.SameAs(fluidTriangles));
            Assert.That(secondFluid.Uvs, Is.SameAs(fluidUvs));
            Assert.That(secondFluid.Colors, Is.SameAs(fluidColors));
        }

        [Test]
        public void MeshBuilderRemovesInternalFacesBetweenAdjacentSolidBlocks()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 1);
            world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.Graystone, trackChange: false);
            world.SetBlock(new BlockPosition(2, 1, 1), BlockRegistry.LooseLoam, trackChange: false);

            ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0));

            Assert.That(mesh.FaceCount, Is.EqualTo(10));
            Assert.That(mesh.Triangles, Has.Count.EqualTo(60));
        }

        [Test]
        public void DirtyChunkQueueDoesNotMarkNeighborChunksOutsideLightProbeRange()
        {
            // The invalidation halo is max(DefaultProbeDistance 12, MaxEmitterReachDistance 16) + 1
            // = 17 cells: an edit can occlude or reveal an emitter's line of sight up to the full
            // emitter reach away, so a change at x = 1 legitimately dirties cells through x = 18 —
            // into the second chunk. What must stay bounded is the halo itself: the third chunk
            // (x >= 32) is beyond any light interaction with this edit and must never be marked.
            // (This expectation once pinned the pre-emitter padding of 13 and a single dirty
            // chunk; the emitter rework widened the reach deliberately and this test was not
            // updated with it — it arrived red from the night-lighting merge.)
            var world = new VoxelWorld(new WorldBounds(48, 16, 16), chunkSize: 16, seed: 1);
            var queue = new ChunkRebuildQueue(world);

            world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.Graystone);

            CollectionAssert.AreEquivalent(
                new[] { new ChunkCoordinate(0, 0, 0), new ChunkCoordinate(1, 0, 0) },
                queue.DrainDirtyChunks().ToArray());
        }

        [Test]
        public void DirtyChunkQueueMarksLightProbeAffectedNeighborChunks()
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), chunkSize: 16, seed: 1);
            var queue = new ChunkRebuildQueue(world);

            world.SetBlock(new BlockPosition(4, 1, 4), BlockRegistry.Graystone);

            CollectionAssert.AreEquivalent(
                new[] { new ChunkCoordinate(0, 0, 0), new ChunkCoordinate(1, 0, 0) },
                queue.DrainDirtyChunks().ToArray());
        }

        [Test]
        public void DirtyChunkQueueMarksLowerChunksWhenSkyColumnChanges()
        {
            var world = new VoxelWorld(new WorldBounds(16, 48, 16), chunkSize: 16, seed: 1);
            var queue = new ChunkRebuildQueue(world);

            world.SetBlock(new BlockPosition(1, 34, 1), BlockRegistry.Graystone);

            CollectionAssert.AreEquivalent(
                new[]
                {
                    new ChunkCoordinate(0, 0, 0),
                    new ChunkCoordinate(0, 1, 0),
                    new ChunkCoordinate(0, 2, 0)
                },
                queue.DrainDirtyChunks().ToArray());
        }

        [Test]
        public void DirtyChunkQueueMarksNeighborChunkWhenBorderBlockChanges()
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), chunkSize: 16, seed: 1);
            var queue = new ChunkRebuildQueue(world);

            world.SetBlock(new BlockPosition(15, 1, 4), BlockRegistry.Graystone);

            CollectionAssert.AreEquivalent(
                new[] { new ChunkCoordinate(0, 0, 0), new ChunkCoordinate(1, 0, 0) },
                queue.DrainDirtyChunks().ToArray());
        }

        [Test]
        public void DirtyChunkQueueCanDrainAPartialBudget()
        {
            var world = new VoxelWorld(new WorldBounds(48, 16, 16), chunkSize: 16, seed: 1);
            var queue = new ChunkRebuildQueue(world);

            queue.MarkDirty(new ChunkCoordinate(0, 0, 0));
            queue.MarkDirty(new ChunkCoordinate(1, 0, 0));
            queue.MarkDirty(new ChunkCoordinate(2, 0, 0));

            IReadOnlyCollection<ChunkCoordinate> firstDrain = queue.DrainDirtyChunks(maxCount: 2);

            Assert.That(firstDrain, Has.Count.EqualTo(2));
            Assert.That(queue.Count, Is.EqualTo(1));
            Assert.That(queue.DrainDirtyChunks(), Has.Count.EqualTo(1));
            Assert.That(queue.Count, Is.Zero);
        }

        [Test]
        public void DirtyChunkQueueConvenienceDrainReusesSnapshotCollection()
        {
            var world = new VoxelWorld(new WorldBounds(48, 16, 16), chunkSize: 16, seed: 1);
            var queue = new ChunkRebuildQueue(world);

            queue.MarkDirty(new ChunkCoordinate(0, 0, 0));
            IReadOnlyCollection<ChunkCoordinate> firstDrain = queue.DrainDirtyChunks();

            queue.MarkDirty(new ChunkCoordinate(1, 0, 0));
            IReadOnlyCollection<ChunkCoordinate> secondDrain = queue.DrainDirtyChunks();

            Assert.That(secondDrain, Is.SameAs(firstDrain),
                "The convenience drain should reuse its per-queue snapshot list instead of allocating per tick.");
            Assert.That(secondDrain, Is.EquivalentTo(new[] { new ChunkCoordinate(1, 0, 0) }));
        }

        [Test]
        public void DirtyChunkQueueCanDrainIntoReusableScratchList()
        {
            var world = new VoxelWorld(new WorldBounds(48, 16, 16), chunkSize: 16, seed: 1);
            var queue = new ChunkRebuildQueue(world);
            var scratch = new List<ChunkCoordinate>
            {
                new(99, 99, 99)
            };

            queue.MarkDirty(new ChunkCoordinate(0, 0, 0));
            queue.MarkDirty(new ChunkCoordinate(1, 0, 0));

            int drained = queue.DrainDirtyChunks(scratch, maxCount: 1);

            Assert.That(drained, Is.EqualTo(1));
            Assert.That(scratch, Has.Count.EqualTo(1));
            Assert.That(scratch[0], Is.Not.EqualTo(new ChunkCoordinate(99, 99, 99)));
            Assert.That(queue.Count, Is.EqualTo(1));

            drained = queue.DrainDirtyChunks(scratch, maxCount: 8);

            Assert.That(drained, Is.EqualTo(1));
            Assert.That(scratch, Has.Count.EqualTo(1));
            Assert.That(queue.Count, Is.Zero);
        }

        [Test]
        public void RenderStatsReportChunkTriangleAndQueueCounts()
        {
            var stats = new VoxelRenderStats(chunkCount: 4, triangleCount: 120, queuedRebuildCount: 2);

            Assert.That(stats.ChunkCount, Is.EqualTo(4));
            Assert.That(stats.TriangleCount, Is.EqualTo(120));
            Assert.That(stats.QueuedRebuildCount, Is.EqualTo(2));
        }

        [Test]
        public void VisualAtlasTextureSetManifestIsCompleteAndValid()
        {
            foreach (string setId in BlockTextureSetIds.All)
            {
                string path = BlockVisualAtlas.AtlasPathForTextureSet(setId);
                Texture2D atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(path);

                Assert.That(atlas, Is.Not.Null, $"Atlas texture for set '{setId}' must exist at {path}");
                Assert.That(atlas.width, Is.EqualTo(BlockVisualAtlas.AtlasWidthPixels), $"Atlas '{setId}' width mismatch.");
                Assert.That(atlas.height, Is.EqualTo(BlockVisualAtlas.AtlasHeightPixels), $"Atlas '{setId}' height mismatch.");
                Assert.That(atlas.filterMode, Is.EqualTo(FilterMode.Trilinear), $"Atlas '{setId}' must blend adjacent mip levels.");

                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                Assert.That(importer, Is.Not.Null);

                // Repo policy check: uncompressed RGB24 for pixel-art clarity.
                Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed),
                    $"Atlas '{setId}' should be uncompressed to match repo pixel-art policy.");

                // Ensure no ASTC overrides for Android.
                TextureImporterPlatformSettings androidSettings = importer.GetPlatformTextureSettings("Android");
                if (androidSettings.overridden)
                {
                    Assert.That(androidSettings.format, Is.Not.EqualTo(TextureImporterFormat.ASTC_4x4)
                        .And.Not.EqualTo(TextureImporterFormat.ASTC_5x5)
                        .And.Not.EqualTo(TextureImporterFormat.ASTC_6x6)
                        .And.Not.EqualTo(TextureImporterFormat.ASTC_8x8)
                        .And.Not.EqualTo(TextureImporterFormat.ASTC_10x10)
                        .And.Not.EqualTo(TextureImporterFormat.ASTC_12x12),
                        $"Atlas '{setId}' should not use ASTC compression on Android.");
                }
            }
        }

        [Test]
        public void VisualRebuildBudgetDrainIsPersistentAcrossMultipleCalls()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(48, 16, 16), chunkSize: 16, seed: 5);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);
                renderer.VisualRebuildBudget = 1;

                // Mark 3 chunks dirty (each in a different 16x16 chunk).
                world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.Graystone);
                world.SetBlock(new BlockPosition(17, 1, 1), BlockRegistry.Graystone);
                world.SetBlock(new BlockPosition(33, 1, 1), BlockRegistry.Graystone);

                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(3));

                renderer.RebuildDirty();
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(2));

                renderer.RebuildDirty();
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(1));

                renderer.RebuildDirty();
                Assert.That(renderer.PendingVisualRebuildCount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void FluidColliderThrottlingIsSeparateFromVisualRebuild()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 5);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);
                
                renderer.VisualRebuildBudget = 1;
                renderer.ColliderRebuildBudget = 0;

                world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.Freshwater);
                renderer.RebuildDirty();

                // Visual should be done (1 chunk rebuilt).
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(0));
                // Fluid collider should be pending (budget was 0).
                Assert.That(renderer.PendingColliderRebuildCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void DrainingAColumnClearsWaterContactFromThePooledSolidMesh()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var liquid = new BlockPosition(4, 2, 4);
            world.SetBlock(new BlockPosition(4, 1, 4), BlockRegistry.Graystone);
            var root = new GameObject("Changing waterline");
            var material = CreateBlockAtlasMaterial(out var atlas);
            try
            {
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, BlockRegistry.Default, material, -1);
                var filter = root.GetComponentInChildren<MeshFilter>();
                var solid = filter.sharedMesh;
                Assert.That(solid.uv2, Is.Empty);
                world.SetBlock(liquid, BlockRegistry.Freshwater);
                renderer.RebuildDirty();
                Assert.That(solid.uv2.Count(c => c.y > 0f), Is.EqualTo(4));
                world.SetBlock(liquid, BlockRegistry.Air);
                renderer.RebuildDirty();
                Assert.That(filter.sharedMesh, Is.SameAs(solid));
                Assert.That(solid.uv2, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(atlas);
            }
        }

        [Test]
        public void RendererReusesThePooledChunkMeshAcrossDirtyRebuilds()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            var editedPosition = new BlockPosition(1, 0, 1);
            // A second block keeps the chunk non-empty across the edit, so it retains its render
            // object (empty chunks are released — see RendererReleasesChunkObjectWhenEditedToEmpty)
            // and the pooled-mesh-reuse invariant remains observable.
            world.SetBlock(editedPosition, BlockRegistry.MeadowTurf, trackChange: false);
            world.SetBlock(new BlockPosition(3, 0, 3), BlockRegistry.MeadowTurf, trackChange: false);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);

                MeshFilter filter = worldObject.GetComponentInChildren<MeshFilter>();
                Mesh firstMesh = filter.sharedMesh;
                Assert.That(firstMesh, Is.Not.Null);
                Assert.That(firstMesh.vertexCount, Is.GreaterThan(0));

                // Edit the chunk (remove one of its two blocks) while it stays non-empty.
                world.SetBlock(editedPosition, BlockRegistry.Air);
                renderer.RebuildDirty();

                // One pooled Mesh per chunk: rebuilds refill the same instance (no allocation
                // churn), and the refilled geometry reflects the edit (one block remains).
                Assert.That(filter.sharedMesh, Is.SameAs(firstMesh));
                Assert.That(firstMesh.vertexCount, Is.GreaterThan(0), "Expected the pooled mesh to be refilled with the post-edit geometry.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void RendererSkipsObjectsForAllAirChunks()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            // Three 16-wide chunks; put a solid block only in the middle chunk so the outer two
            // are entirely air.
            var world = new VoxelWorld(new WorldBounds(48, 16, 16), chunkSize: 16, seed: 5);
            world.SetBlock(new BlockPosition(20, 1, 1), BlockRegistry.Graystone, trackChange: false);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);

                // Only the one non-empty chunk creates a GameObject/MeshFilter/MeshCollider; the
                // two all-air chunks create nothing.
                Assert.That(worldObject.GetComponentsInChildren<MeshFilter>().Length, Is.EqualTo(1));
                Assert.That(worldObject.GetComponentsInChildren<MeshCollider>().Length, Is.EqualTo(1));
                Assert.That(worldObject.GetComponentsInChildren<VoxelChunkTarget>().Length, Is.EqualTo(1));
                Assert.That(renderer.Stats.ChunkCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void RendererReleasesChunkObjectWhenEditedToEmpty()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 5);
            var only = new BlockPosition(1, 0, 1);
            world.SetBlock(only, BlockRegistry.MeadowTurf, trackChange: false);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);

                Assert.That(worldObject.GetComponentsInChildren<MeshFilter>().Length, Is.EqualTo(1));
                Assert.That(renderer.Stats.ChunkCount, Is.EqualTo(1));

                // Mining out the chunk's only block makes it all-air: its object is released.
                world.SetBlock(only, BlockRegistry.Air);
                renderer.RebuildDirty();

                Assert.That(worldObject.GetComponentsInChildren<MeshFilter>().Length, Is.Zero,
                    "An edited-to-empty chunk should release its render object.");
                Assert.That(worldObject.GetComponentsInChildren<MeshCollider>().Length, Is.Zero);
                Assert.That(renderer.Stats.ChunkCount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void ColliderRebuildsAreThrottledAndDrainViaPump()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            var editedPosition = new BlockPosition(1, 0, 1);
            world.SetBlock(editedPosition, BlockRegistry.MeadowTurf, trackChange: false);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);

                // The initial bake flushes every collider so a fresh world has full collision.
                Assert.That(renderer.PendingColliderRebuildCount, Is.EqualTo(0));

                MeshFilter filter = worldObject.GetComponentInChildren<MeshFilter>();
                MeshCollider collider = worldObject.GetComponentInChildren<MeshCollider>();

                // Add a second block so the chunk stays non-empty (its pooled mesh keeps vertices,
                // so the collider holds a real mesh throughout). With a zero budget the edit
                // refills the visual mesh immediately but defers the collider rebake.
                renderer.ColliderRebuildBudget = 0;
                world.SetBlock(new BlockPosition(2, 0, 2), BlockRegistry.MeadowTurf);
                renderer.RebuildDirty();

                // The throttle is observable through the pending count (meshes are pooled, so the
                // filter and collider share the same instance regardless of bake timing).
                Assert.That(renderer.PendingColliderRebuildCount, Is.GreaterThan(0), "Collider rebakes should be throttled by the budget.");

                // Draining the backlog recooks the collider from the refilled non-empty mesh.
                renderer.ProcessPendingColliderRebuilds(int.MaxValue);

                Assert.That(renderer.PendingColliderRebuildCount, Is.EqualTo(0));
                Assert.That(collider.sharedMesh, Is.SameAs(filter.sharedMesh));
                Assert.That(collider.sharedMesh.vertexCount, Is.GreaterThan(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void FluidColliderRebuildsUseTheColliderBudget()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            world.SetBlock(new BlockPosition(1, 0, 1), BlockRegistry.Freshwater, trackChange: false);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);

                Assert.That(renderer.PendingColliderRebuildCount, Is.EqualTo(0));

                MeshFilter fluidFilter = worldObject
                    .GetComponentsInChildren<MeshFilter>()
                    .Single(filter => filter.gameObject.name == "Fluid");
                MeshCollider fluidCollider = fluidFilter.GetComponent<MeshCollider>();
                Assert.That(fluidCollider.sharedMesh, Is.SameAs(fluidFilter.sharedMesh));

                renderer.ColliderRebuildBudget = 0;
                world.SetBlock(new BlockPosition(2, 0, 1), BlockRegistry.FreshwaterFlow);
                renderer.RebuildDirty();

                Assert.That(renderer.PendingColliderRebuildCount, Is.GreaterThan(0),
                    "Fluid collider recooks should be throttled by the same budget as solid colliders.");

                renderer.ProcessPendingColliderRebuilds(int.MaxValue);

                Assert.That(renderer.PendingColliderRebuildCount, Is.EqualTo(0));
                Assert.That(fluidCollider.sharedMesh, Is.SameAs(fluidFilter.sharedMesh));
                Assert.That(fluidCollider.sharedMesh.vertexCount, Is.GreaterThan(0));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void DirtyVisualRebuildsAreBudgetedAcrossCalls()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), chunkSize: 16, seed: 5);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);
                renderer.VisualRebuildBudget = 1;

                world.SetBlock(new BlockPosition(15, 1, 4), BlockRegistry.Graystone);
                renderer.RebuildDirty();

                Assert.That(renderer.Stats.QueuedRebuildCount, Is.GreaterThanOrEqualTo(1));

                renderer.RebuildDirty();

                Assert.That(renderer.Stats.QueuedRebuildCount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void DeferredInitialRebuildQueuesChunksAndHonorsBudgets()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), chunkSize: 16, seed: 5);
            world.SetBlock(new BlockPosition(1, 0, 1), BlockRegistry.MeadowTurf, trackChange: false);
            world.SetBlock(new BlockPosition(20, 0, 1), BlockRegistry.Graystone, trackChange: false);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.VisualRebuildBudget = 1;
                renderer.ColliderRebuildBudget = 0;

                renderer.Configure(world, registry, blockMaterial, -1, deferInitialRebuild: true);

                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(2));
                Assert.That(renderer.Stats.QueuedRebuildCount, Is.EqualTo(2));
                Assert.That(worldObject.GetComponentsInChildren<MeshFilter>().Length, Is.Zero);

                renderer.RebuildDirty();

                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(1));
                Assert.That(worldObject.GetComponentsInChildren<MeshFilter>().Length, Is.EqualTo(1));
                Assert.That(renderer.PendingColliderRebuildCount, Is.GreaterThan(0));

                renderer.RebuildDirty();

                Assert.That(renderer.PendingVisualRebuildCount, Is.Zero);
                Assert.That(worldObject.GetComponentsInChildren<MeshFilter>().Length, Is.EqualTo(2));
                Assert.That(renderer.PendingColliderRebuildCount, Is.GreaterThan(0));

                renderer.ProcessPendingColliderRebuilds(int.MaxValue);

                Assert.That(renderer.PendingColliderRebuildCount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void InitialMeshesFinishUnderBudgetEvenWithRepeatedEditsAndResetOnWorldChange()
        {
            var owner = new GameObject("Initial render test");
            Material material = CreateBlockAtlasMaterial(out var atlas);
            try
            {
                var renderer = owner.AddComponent<VoxelWorldRenderer>();
                var registry = BlockRegistry.CreateDefault();
                var world = new VoxelWorld(new WorldBounds(80, 16, 80), 16, 9);
                var center = new BlockPosition(40, 1, 40);
                // Include a structure beyond the collidable spawn region, across a chunk border.
                world.SetBlock(new BlockPosition(40, 2, 75), BlockRegistry.WorkPlank);
                renderer.Configure(world, registry, material, -1, deferInitialRebuild: true);
                renderer.VisualRebuildBudget = 1;
                renderer.RebuildSpawnRegion(center);
                Assert.That(renderer.SpawnRegionReady, Is.True);
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(16));
                for (int i = 0; i < 16; i++)
                {
                    Assert.That(renderer.InitialViewReady, Is.False);
                    world.SetBlock(center, i % 2 == 0 ? BlockRegistry.Graystone : BlockRegistry.Air);
                    renderer.RebuildDirty();
                }
                Assert.That(renderer.InitialViewReady, Is.True);
                Assert.That(owner.transform.Find("Chunk 2,0,4"), Is.Not.Null);
                Assert.That(renderer.PendingVisualRebuildCount, Is.GreaterThan(0));
                renderer.RebuildAll();
                Assert.That(renderer.PendingVisualRebuildCount, Is.Zero);
                renderer.QueueFullRebuild();
                Assert.That(renderer.InitialViewReady, Is.True, "Redrawing an existing view cannot re-enter loading.");
                renderer.Configure(world, registry, material, -1, deferInitialRebuild: true);
                Assert.That(renderer.InitialViewReady || renderer.SpawnRegionReady, Is.False);
                renderer.RebuildAll();
                Assert.That(renderer.InitialViewReady, Is.True);
                Assert.That(renderer.PendingVisualRebuildCount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(atlas);
            }
        }

        [Test]
        public void RebuildSpawnRegionBakesOnlyTheSpawnNeighbourhoodAndLeavesTheRestQueued()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            // 5x1x5 = 25 chunks; a full ground layer makes every chunk carry geometry so the
            // queued count is the whole world and a bounded spawn bake is clearly a subset.
            var world = new VoxelWorld(new WorldBounds(80, 16, 80), chunkSize: 16, seed: 5);
            for (int x = 0; x < world.Bounds.Width; x++)
            {
                for (int z = 0; z < world.Bounds.Depth; z++)
                    world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.Graystone, trackChange: false);
            }

            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1, deferInitialRebuild: true);

                // Deferred Configure only queues; nothing is meshed or ready yet.
                Assert.That(renderer.SpawnRegionReady, Is.False);
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(25));
                Assert.That(worldObject.GetComponentsInChildren<MeshFilter>().Length, Is.Zero);

                // Spawn at the centre chunk (2,0,2); radius 1 => a 3x1x3 = 9 chunk neighbourhood.
                renderer.RebuildSpawnRegion(new BlockPosition(40, 1, 40));

                Assert.That(renderer.SpawnRegionReady, Is.True, "Spawn-region bake must lift the world-ready gate.");
                // Only the 9 spawn chunks were meshed — the other 16 are still queued. This is the
                // behavioural proof the deferred path never performs an unbounded world-wide bake.
                Assert.That(worldObject.GetComponentsInChildren<MeshFilter>().Length, Is.EqualTo(9));
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(16));
                // Spawn colliders are baked within their bounded budget; no world-wide flush leaves
                // the rest of the world's colliders unbaked (they have no GameObject yet).
                Assert.That(renderer.PendingColliderRebuildCount, Is.Zero);

                MeshCollider spawnCollider = null;
                foreach (MeshCollider collider in worldObject.GetComponentsInChildren<MeshCollider>())
                {
                    if (collider.gameObject.name == "Chunk 2,0,2")
                        spawnCollider = collider;
                }

                Assert.That(spawnCollider, Is.Not.Null, "The spawn chunk must have a render object with a collider.");
                Assert.That(spawnCollider.sharedMesh, Is.Not.Null);
                Assert.That(spawnCollider.sharedMesh.vertexCount, Is.GreaterThan(0),
                    "The spawn chunk's collider must be baked so the player lands on solid ground.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void RendererConfigureLogsOneDevelopmentRebuildSummary()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            world.SetBlock(new BlockPosition(1, 0, 1), BlockRegistry.MeadowTurf, trackChange: false);
            var worldObject = new GameObject("Chunk Renderer");
            var sink = new CapturingLogSink();
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                BlockiverseLog.SetSinkForTesting(sink);
                BlockiverseLog.DevelopmentInfoEnabled = true;
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);

                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);

                BlockiverseLogEntry entry = sink.Entries.Single(log =>
                    log.Category == BlockiverseLogCategory.Renderer &&
                    log.Level == LogType.Log &&
                    log.Message.Contains("Rebuilt all chunks"));
                Assert.That(entry.Message, Does.Contain("chunks=1"));
                Assert.That(entry.Message, Does.Contain("triangles=12"));
                Assert.That(entry.Message, Does.Contain("queuedRebuilds=0"));
            }
            finally
            {
                BlockiverseLog.ResetSinkForTesting();
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void RendererStatsRefreshDoesNotReadMeshTriangleArray()
        {
            MethodInfo refreshStats = typeof(VoxelWorldRenderer).GetMethod(
                "RefreshStats",
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.That(refreshStats, Is.Not.Null);
            Assert.That(CallsMethod(refreshStats, typeof(Mesh), "get_triangles"), Is.False);
        }

        [Test]
        public void VisualAtlasContainsDistinctTilesForEveryRenderableBlock()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            BlockDefinition[] renderableBlocks = registry.All
                .Where(block => block.IsRenderable)
                .ToArray();

            Assert.That(
                renderableBlocks.All(block =>
                {
                    Rect rect = BlockVisualAtlas.GetTileRect(block.Id);
                    return rect.width > 0.0f && rect.height > 0.0f;
                }),
                Is.True,
                "Every renderable block must map to a positive-area atlas tile.");

            // Flow cells intentionally render with their family's source tile (flowing water
            // reads as water). Deposits share snowpack, composite furniture uses
            // pack-specific wood and bedding. Other blocks still own distinct tiles.
            BlockDefinition[] nonFlowBlocks = renderableBlocks
                .Where(block => !FluidBlocks.IsFlow(block.Id) && BlockRegistry.SnowDepth(block.Id) == 0 &&
                    !Furniture.IsWoodwork(block.Id))
                .ToArray();
            foreach (var piece in renderableBlocks.Where(block => Furniture.IsWoodwork(block.Id)))
                Assert.That(BlockVisualAtlas.GetTileRect(piece.Id), Is.EqualTo(BlockVisualAtlas.GetTileRect(
                    Furniture.IsBed(piece.Id) ? BlockRegistry.Bedroll : BlockRegistry.WorkPlank)), piece.Name);
            Rect[] nonFlowRects = nonFlowBlocks
                .Select(block => BlockVisualAtlas.GetTileRect(block.Id))
                .ToArray();
            Assert.That(nonFlowRects.Distinct().Count(), Is.EqualTo(nonFlowBlocks.Length),
                "Non-flow renderable blocks must each have a distinct atlas tile.");

            foreach (BlockDefinition block in renderableBlocks.Where(b => FluidBlocks.IsFlow(b.Id)))
            {
                Assert.That(FluidBlocks.TryGetFamily(block.Id, out FluidFamily family), Is.True);
                Assert.That(
                    BlockVisualAtlas.GetTileRect(block.Id),
                    Is.EqualTo(BlockVisualAtlas.GetTileRect(FluidBlocks.SourceOf(family))),
                    $"{block.Name} should share its family source's atlas tile.");
            }
        }

        [Test]
        public void VisualAtlasRejectsRenderableBlocksWithoutTileMapping()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            registry.Register(new BlockDefinition(new BlockId(999), "test_missing_tile", "Missing Tile", BlockCategory.Crafted, isSolid: true, isRenderable: true));

            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
                BlockVisualAtlas.ValidateRenderableBlockCoverage(registry));

            Assert.That(exception.Message, Does.Contain("Missing Tile"));
        }

        [Test]
        public void MeshBuilderUsesBlockSpecificAtlasUvs()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), chunkSize: 16, seed: 1);
            world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.MeadowTurf, trackChange: false);
            world.SetBlock(new BlockPosition(5, 1, 1), BlockRegistry.Graystone, trackChange: false);

            ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0));

            Rect meadowRect = BlockVisualAtlas.GetTileRect(BlockRegistry.MeadowTurf);
            Rect slateRect = BlockVisualAtlas.GetTileRect(BlockRegistry.Graystone);

            Assert.That(mesh.Uvs.Any(uv => IsInside(uv, meadowRect)), Is.True);
            Assert.That(mesh.Uvs.Any(uv => IsInside(uv, slateRect)), Is.True);
        }

        [Test]
        public void MeshBuilderAppliesDarkerVertexColorsInsideTunnel()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), chunkSize: 8, seed: 1);

            for (int x = 0; x < world.Bounds.Width; x++)
            {
                for (int y = 0; y < world.Bounds.Height; y++)
                {
                    for (int z = 0; z < world.Bounds.Depth; z++)
                        world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);
                }
            }

            for (int x = 0; x < 6; x++)
                world.SetBlock(new BlockPosition(x, 3, 3), BlockRegistry.Air, trackChange: false);

            ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0));

            // Vertex colour channels are now distinct bakes (R = sky exposure, G = emitter reach,
            // B = self-emission), so sky darkening is read from R rather than grayscale.
            float brightest = mesh.Colors.Max(color => color.r);
            float darkest = mesh.Colors.Min(color => color.r);

            Assert.That(mesh.Colors, Has.Count.EqualTo(mesh.Vertices.Count));
            Assert.That(brightest, Is.GreaterThan(darkest));
            Assert.That(darkest, Is.LessThan(0.55f));
        }

        [Test]
        public void MeshBuilderBakesSealedCaveFacesToNoSkyLight()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), chunkSize: 8, seed: 3);

            for (int x = 0; x < world.Bounds.Width; x++)
            for (int y = 0; y < world.Bounds.Height; y++)
            for (int z = 0; z < world.Bounds.Depth; z++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);

            // A 2x2x2 pocket with no route to the sky.
            for (int x = 3; x <= 4; x++)
            for (int y = 3; y <= 4; y++)
            for (int z = 3; z <= 4; z++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Air, trackChange: false);

            ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0));

            // Every rendered face in this world faces into the pocket (the outer faces face out of
            // bounds and are treated as sky-lit), so the interior must bake to zero sky and the
            // boundary faces to full.
            Assert.That(mesh.Colors.Min(color => color.r), Is.EqualTo(0.0f).Within(0.0001f),
                "A room with no window must receive no sky light at all.");
        }

        [Test]
        public void MeshBuilderBakesEmitterReachOnlyWhereLineOfSightExists()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 8, 8), chunkSize: 16, seed: 5);

            // Floor slab at y=0; open air above; a one-block wall across x=8 from the floor up.
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 8; z++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.Graystone, trackChange: false);

            for (int y = 1; y < 8; y++)
            for (int z = 0; z < 8; z++)
                world.SetBlock(new BlockPosition(8, y, z), BlockRegistry.Graystone, trackChange: false);

            // Glowwick (level 9) on the floor at x=4: it reaches x in [-5, 13] by range, so x=12
            // is inside range but behind the wall, x=3 is inside range with clear sight.
            world.SetBlock(new BlockPosition(4, 1, 4), BlockRegistry.Glowwick, trackChange: false);

            var emitters = new VoxelEmitterIndex(world, registry);
            ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), skyLight: null, emitters: emitters);

            // Up-facing floor vertices at a given block column: y == 1 exactly, and x within the block.
            float ReachAt(int blockX)
            {
                var reach = new List<float>();
                for (int i = 0; i < mesh.Vertices.Count; i++)
                {
                    Vector3 v = mesh.Vertices[i];
                    if (Mathf.Approximately(v.y, 1.0f) && v.x >= blockX && v.x <= blockX + 1 && v.z >= 4 && v.z <= 5)
                        reach.Add(mesh.Colors[i].g);
                }
                Assert.That(reach, Is.Not.Empty, $"expected floor vertices at x={blockX}");
                return reach.Max();
            }

            Assert.That(ReachAt(3), Is.EqualTo(1.0f).Within(0.0001f),
                "Floor beside the glowwick has clear line of sight and must be reachable.");
            Assert.That(ReachAt(12), Is.EqualTo(0.0f).Within(0.0001f),
                "Floor on the far side of the wall is in range but occluded: the realtime light must not reach it.");

            // Knock the wall down and the far floor becomes reachable.
            for (int y = 1; y < 8; y++)
            for (int z = 0; z < 8; z++)
                world.SetBlock(new BlockPosition(8, y, z), BlockRegistry.Air, trackChange: false);

            mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), skyLight: null, emitters: emitters);
            Assert.That(ReachAt(12), Is.EqualTo(1.0f).Within(0.0001f));
        }

        [Test]
        public void MeshBuilderBakesEmitterBlocksAsSelfEmissive()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 4, seed: 8);
            world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.LumenLamp, trackChange: false);
            world.SetBlock(new BlockPosition(2, 1, 1), BlockRegistry.Graystone, trackChange: false);

            ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0));

            float lampEmission = mesh.Colors.Max(color => color.b);
            float stoneEmission = mesh.Colors.Min(color => color.b);

            Assert.That(lampEmission, Is.EqualTo(.8f * .75f).Within(0.001f),
                "Lamp faces retain a reduced emission floor while the light keeps full reach.");
            Assert.That(stoneEmission, Is.EqualTo(0.0f).Within(0.0001f));
        }

        [Test]
        public void MeshBuilderDoesNotAllocateUvArraysPerFace()
        {
            MethodInfo addFace = typeof(ChunkMeshBuilder).GetMethod(
                "AddFace",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.That(addFace, Is.Not.Null);
            Assert.That(ContainsNewArrayInstructionFor(addFace, typeof(Vector2)), Is.False);
        }

        static bool IsInside(Vector2 uv, Rect rect)
        {
            return uv.x >= rect.xMin &&
                   uv.x <= rect.xMax &&
                   uv.y >= rect.yMin &&
                   uv.y <= rect.yMax;
        }

        static bool ContainsNewArrayInstructionFor(MethodInfo method, Type elementType)
        {
            byte[] il = method.GetMethodBody()?.GetILAsByteArray() ?? Array.Empty<byte>();

            for (int i = 0; i <= il.Length - 5; i++)
            {
                if (il[i] != 0x8D)
                    continue;

                int metadataToken = BitConverter.ToInt32(il, i + 1);

                try
                {
                    if (method.Module.ResolveType(metadataToken) == elementType)
                        return true;
                }
                catch (ArgumentException)
                {
                    // Operand bytes can look like opcodes when scanning raw IL.
                }
            }

            return false;
        }

        static bool CallsMethod(MethodInfo method, Type declaringType, string methodName)
        {
            byte[] il = method.GetMethodBody()?.GetILAsByteArray() ?? Array.Empty<byte>();

            for (int i = 0; i <= il.Length - 5; i++)
            {
                if (il[i] != 0x28 && il[i] != 0x6F)
                    continue;

                int metadataToken = BitConverter.ToInt32(il, i + 1);

                try
                {
                    MethodBase calledMethod = method.Module.ResolveMethod(metadataToken);
                    if (calledMethod.DeclaringType == declaringType && calledMethod.Name == methodName)
                        return true;
                }
                catch (ArgumentException)
                {
                    // Operand bytes can look like opcodes when scanning raw IL.
                }
            }

            return false;
        }

        [Test]
        public void VisualRebuildBudgetClampedToAtLeastOne()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(48, 16, 16), chunkSize: 16, seed: 5);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);
                
                // Set budget to 0 or negative
                renderer.VisualRebuildBudget = 0;

                // Mark 3 chunks dirty
                world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.Graystone);
                world.SetBlock(new BlockPosition(17, 1, 1), BlockRegistry.Graystone);
                world.SetBlock(new BlockPosition(33, 1, 1), BlockRegistry.Graystone);

                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(3));

                // Should rebuild exactly 1 chunk even with 0 budget (clamped to 1)
                renderer.RebuildDirty();
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(2));

                renderer.VisualRebuildBudget = -5;
                // Should rebuild exactly 1 chunk even with negative budget
                renderer.RebuildDirty();
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void VisualRebuildBudgetDrainWithDynamicBudgets()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(64, 16, 16), chunkSize: 16, seed: 5);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);
                
                // Mark 4 chunks dirty
                world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.Graystone);
                world.SetBlock(new BlockPosition(17, 1, 1), BlockRegistry.Graystone);
                world.SetBlock(new BlockPosition(33, 1, 1), BlockRegistry.Graystone);
                world.SetBlock(new BlockPosition(49, 1, 1), BlockRegistry.Graystone);

                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(4));

                // Call with budget 1
                renderer.VisualRebuildBudget = 1;
                renderer.RebuildDirty();
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(3));

                // Change budget dynamically to 2
                renderer.VisualRebuildBudget = 2;
                renderer.RebuildDirty();
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(1));

                // Change budget dynamically to 5
                renderer.VisualRebuildBudget = 5;
                renderer.RebuildDirty();
                Assert.That(renderer.PendingVisualRebuildCount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [TestCase(BlockTextureSetIds.Grove)]
        [TestCase(BlockTextureSetIds.Enhanced)]
        public void PlantTargetsAcceptEveryApproachWithoutBlockingMovement(string pack)
        {
            var world = new VoxelWorld(new WorldBounds(112, 80, 112), chunkSize: 16, seed: 101652131);
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var reed = new BlockPosition(99, 65, 99);
            var soil = new BlockPosition(99, 64, 99);
            world.SetBlock(reed, BlockRegistry.SaltReed, trackChange: false);
            world.SetBlock(soil, BlockRegistry.MeadowTurf, trackChange: false);
            var root = new GameObject("Harvest targeting");
            Texture2D atlas = null;
            Material material = null;
            try
            {
                material = CreateBlockAtlasMaterial(out atlas);
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, material, -1, textureSetId: pack, deferInitialRebuild: true);
                renderer.RebuildSpawnRegion(reed, radiusChunks: 0);
                Physics.SyncTransforms();
                var plant = root.GetComponentsInChildren<MeshCollider>().Single(c => c.name == "Foliage");
                var target = plant.GetComponentInParent<VoxelChunkTarget>();
                var visual = plant.GetComponent<MeshFilter>().sharedMesh;
                int expectedVertices = pack == BlockTextureSetIds.Grove
                    ? PlantModels.For(BlockRegistry.SaltReed).Vertices.Length
                    : 4 * ChunkMeshBuilder.CrossQuadsPerBlock;
                Assert.That(visual.vertexCount, Is.EqualTo(expectedVertices));
                Assert.That(plant.sharedMesh, Is.Not.SameAs(visual));
                Assert.That(plant.gameObject.layer, Is.EqualTo(BlockiverseProject.PassableLayerIndex));
                Assert.That(plant.excludeLayers.value, Is.EqualTo(~0));
                Assert.That(plant.GetComponent<TeleportationArea>(), Is.Null);
                int mask = 1 << plant.gameObject.layer;
                Assert.That(mask & BlockiverseProject.VoxelGroundLayerMask, Is.Zero);
                Assert.That(mask & BlockiverseProject.TeleportRaycastLayerMask, Is.Zero);
                Assert.That(mask & BlockiverseProject.VoxelInteractionRaycastLayerMask, Is.Not.Zero);

                void CheckRay(Ray ray)
                {
                    Assert.That(plant.Raycast(ray, out RaycastHit hit, 6), Is.True, ray.ToString());
                    Assert.That(target.TryGetHitBlock(hit, out BlockPosition cell), Is.True);
                    Assert.That(cell, Is.EqualTo(reed));
                }

                // Actual simulator ray that hit all three back faces in the initial Survival run.
                CheckRay(new Ray(new Vector3(98.464f, 66.470f, 96.462f), new Vector3(0.308f, -0.303f, 0.902f)));
                var centre = new Vector3(99.5f, 65.35f, 99.5f);
                for (int yaw = 0; yaw < 360; yaw += 15)
                {
                    Vector3 direction = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                    CheckRay(new Ray(centre - 2 * direction, direction));
                }
                CheckRay(new Ray(centre + Vector3.up * 2, Vector3.down));
                CheckRay(new Ray(centre - Vector3.up * 2, Vector3.up));
                var interaction = root.AddComponent<CreativeInteractionController>();
                interaction.Configure(world, registry, null, null, null);
                Assert.That(interaction.ResolvePlacementPosition(reed, Vector3.right), Is.EqualTo(reed));
                Assert.That(interaction.ResolvePlacementPosition(soil, Vector3.up), Is.EqualTo(reed));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(atlas);
            }
        }

        [TestCase(BlockTextureSetIds.Grove)]
        [TestCase(BlockTextureSetIds.Enhanced)]
        public void PlantTargetsFollowRemeshAndReleaseTheirNativeMeshes(string pack)
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 1);
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var reed = new BlockPosition(3, 2, 3);
            var moss = new BlockPosition(5, 2, 3);
            world.SetBlock(reed, BlockRegistry.Reedgrass, trackChange: false);
            world.SetBlock(moss, BlockRegistry.MossCarpet, trackChange: false);
            var root = new GameObject("Foliage remesh");
            Texture2D atlas = null;
            Material material = null;
            try
            {
                bool grove = pack == BlockTextureSetIds.Grove;
                ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out _, out ChunkMeshData data,
                    grovePlants: grove);
                if (grove)
                {
                    Assert.That(data.FaceCount, Is.EqualTo(2), "One per model.");
                    Assert.That(data.TriangleCount, Is.Zero, "Only snow and flames use the Grove block atlas here.");
                    Assert.That(data.PlantTriangleCount, Is.EqualTo(
                        (PlantModels.For(BlockRegistry.Reedgrass).Indices.Length +
                         PlantModels.For(BlockRegistry.MossCarpet).Indices.Length) / 3));
                }
                else
                {
                    Assert.That(data.FaceCount, Is.EqualTo(4), "Three reed quads and one carpet.");
                    Assert.That(data.TriangleCount, Is.EqualTo(2 * data.FaceCount));
                    Assert.That(data.PlantTriangleCount, Is.Zero);
                }
                material = CreateBlockAtlasMaterial(out atlas);
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, material, -1, textureSetId: pack);
                MeshCollider Plant() => root.GetComponentsInChildren<MeshCollider>().Single(c => c.name == "Foliage");
                void Refresh()
                {
                    renderer.RebuildDirty();
                    renderer.ProcessPendingColliderRebuilds(int.MaxValue);
                    Physics.SyncTransforms();
                }

                MeshCollider plant = Plant();
                Mesh mesh = plant.sharedMesh;
                var fromAbove = new Ray(new Vector3(5.5f, 4, 3.5f), Vector3.down);
                Assert.That(plant.Raycast(fromAbove, out RaycastHit hit, 4), Is.True);
                Assert.That(hit.point.y, Is.EqualTo(2 + ChunkMeshBuilder.DecalGroundOffset).Within(0.0001f));
                world.SetBlock(reed, BlockRegistry.Air);
                Refresh();
                Assert.That(plant.sharedMesh, Is.SameAs(mesh));
                Assert.That(plant.Raycast(new Ray(new Vector3(3.5f, 4, 3.5f), Vector3.down), out _, 4), Is.False);
                Assert.That(plant.Raycast(fromAbove, out _, 4), Is.True);
                world.SetBlock(moss, BlockRegistry.Graystone);
                Refresh();
                Assert.That(plant.sharedMesh, Is.Null);
                world.SetBlock(moss, BlockRegistry.Reedgrass);
                Refresh();
                Assert.That(plant.sharedMesh, Is.SameAs(mesh));
                Assert.That(plant.Raycast(fromAbove, out _, 4), Is.True);
                world.SetBlock(moss, BlockRegistry.Air);
                Refresh();
                Assert.That(mesh == null, Is.True, "Unloading an empty chunk releases the targeting mesh.");
                world.SetBlock(reed, BlockRegistry.Reedgrass);
                Refresh();
                mesh = Plant().sharedMesh;
                renderer.Configure(world, registry, material, -1);
                Assert.That(mesh == null, Is.True, "Changing worlds releases the targeting mesh.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(atlas);
            }
        }

        [Test]
        public void FluidColliderThrottlingDrainsStepByStepUnderPositiveBudget()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(48, 16, 16), chunkSize: 16, seed: 5);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, -1);

                // Clear initial bakes
                renderer.ProcessPendingColliderRebuilds(int.MaxValue);
                Assert.That(renderer.PendingColliderRebuildCount, Is.EqualTo(0));

                // Set collider budget to 1, visual budget to 3 (so visual updates happen all at once, but colliders are step-by-step)
                renderer.VisualRebuildBudget = 3;
                renderer.ColliderRebuildBudget = 1;

                // Edit blocks in 3 chunks to have fluid
                world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.Freshwater);
                world.SetBlock(new BlockPosition(17, 1, 1), BlockRegistry.Freshwater);
                world.SetBlock(new BlockPosition(33, 1, 1), BlockRegistry.Freshwater);

                // This rebuilds all 3 visuals, but only bakes 1 fluid collider due to budget=1
                renderer.RebuildDirty();
                
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(0));
                Assert.That(renderer.PendingColliderRebuildCount, Is.EqualTo(2), "Should have processed 1 and left 2 pending.");

                // RebuildDirty when nothing is visually dirty still pumps colliders
                renderer.RebuildDirty();
                Assert.That(renderer.PendingColliderRebuildCount, Is.EqualTo(1), "Should have processed 1 more and left 1 pending.");

                renderer.RebuildDirty();
                Assert.That(renderer.PendingColliderRebuildCount, Is.EqualTo(0), "Should have processed the last pending collider.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void FluidChildIsOnTheDedicatedFluidLayerAndSolidChunksAreNot()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 5);
            world.SetBlock(new BlockPosition(1, 0, 1), BlockRegistry.MeadowTurf, trackChange: false);
            world.SetBlock(new BlockPosition(2, 0, 1), BlockRegistry.Freshwater, trackChange: false);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, BlockiverseProject.InteractionLayerIndex);

                GameObject fluidObject = worldObject.GetComponentsInChildren<MeshFilter>()
                    .Single(filter => filter.gameObject.name == "Fluid")
                    .gameObject;
                GameObject chunkObject = fluidObject.transform.parent.gameObject;

                Assert.That(renderer.FluidLayer, Is.EqualTo(BlockiverseProject.FluidLayerIndex),
                    "The renderer must resolve the canonical fluid layer index so the rig's gravity-mask exclusion addresses the same layer.");
                Assert.That(fluidObject.layer, Is.EqualTo(renderer.FluidLayer),
                    "The fluid child must sit on the layer the renderer reports through FluidLayer.");
                Assert.That(fluidObject.layer, Is.EqualTo(BlockiverseProject.FluidLayerIndex),
                    "Fluid geometry must live on the dedicated fluid layer so gravity's ground cast and the cleared physics-matrix row ignore it.");
                Assert.That(chunkObject.layer, Is.EqualTo(BlockiverseProject.InteractionLayerIndex),
                    "Solid chunk geometry must stay on the interaction layer so it remains walkable ground.");

                MeshCollider fluidCollider = fluidObject.GetComponent<MeshCollider>();

                Assert.That(fluidCollider, Is.Not.Null,
                    "The fluid child keeps a MeshCollider so rays can stop at the water surface.");
                Assert.That(fluidCollider.excludeLayers.value, Is.EqualTo(~0),
                    "excludeLayers stays fully set as contact-pair defence in depth on top of the cleared collision-matrix row.");
                Assert.That(fluidObject.GetComponent<TeleportationArea>(), Is.Null,
                    "TeleportationArea wiring is guarded by Application.isPlaying; edit mode must not spawn XRI runtime components.");
                Assert.That(worldObject.GetComponentsInChildren<TeleportationArea>(true), Is.Empty,
                    "Edit mode must also leave the renderer free of shared teleport targets.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worldObject);
                UnityEngine.Object.DestroyImmediate(blockMaterial);
                UnityEngine.Object.DestroyImmediate(atlasTexture);
            }
        }

        internal static Material CreateBlockAtlasMaterial(out Texture2D atlasTexture)
        {
            atlasTexture = new Texture2D(
                BlockVisualAtlas.AtlasWidthPixels,
                BlockVisualAtlas.AtlasHeightPixels,
                TextureFormat.RGBA32,
                mipChain: false)
            {
                name = BlockVisualAtlas.AuthoredAtlasName
            };

            Material material = new(Shader.Find("Sprites/Default"));
            material.mainTexture = atlasTexture;
            return material;
        }

        sealed class CapturingLogSink : IBlockiverseLogSink
        {
            public readonly List<BlockiverseLogEntry> Entries = new();

            public void Log(BlockiverseLogEntry entry)
            {
                Entries.Add(entry);
            }
        }
    }
}
