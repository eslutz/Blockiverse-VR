using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class CreativeInteractionPlayModeTests
    {
        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator EditingAndSimulationShareOneFrameBudget()
        {
            var go = new GameObject("Frame budget test");
            var material = CreateBlockAtlasMaterial(out var atlas);
            try
            {
                var renderer = go.AddComponent<VoxelWorldRenderer>();
                var world = new VoxelWorld(new WorldBounds(48, 16, 16), 16, 5);
                renderer.Configure(world, BlockRegistry.Default, material, -1);
                renderer.VisualRebuildBudget = 1;
                renderer.ColliderRebuildBudget = 1;
                for (int i = 0; i < 3; i++)
                    world.SetBlock(new BlockPosition(16 * i + 2, 2, 2), BlockRegistry.Graystone);
                for (int i = 0; i < 6; i++) renderer.RebuildDirty();
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(2));
                yield return null;
                renderer.RebuildDirty();
                Assert.That(renderer.PendingVisualRebuildCount, Is.EqualTo(1));
                yield return null;
                renderer.RebuildDirty();
                Assert.That(renderer.PendingVisualRebuildCount, Is.Zero);
            }
            finally
            {
                Object.Destroy(go);
                Object.Destroy(material);
                Object.Destroy(atlas);
            }
        }

        [SetUp]
        public void SetUp()
        {
            BlockiverseRuntimeState.Reset();
            // Since the M8.5 menu gate, world input starts blocked until the menu
            // router grants it; simulate the active-session grant the way the
            // runtime does (BlockiverseMenuController.ApplyRouterState).
            BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
        }

        [TearDown]
        public void TearDown()
        {
            BlockiverseRuntimeState.Reset();
        }

        [Test]
        public void RecentBlocksReloadFromTheIsolatedPlayerProfile()
        {
            const string key = "Blockiverse.Creative.Recent.v1";
            Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));
            bool hadValue = BlockiversePlayerStorage.HasKey(key);
            string previous = BlockiversePlayerStorage.GetString(key);
            var first = new GameObject("Creative Belt");
            var second = new GameObject("Reopened Belt");
            try
            {
                BlockiversePlayerStorage.DeleteKey(key);
                var belt = first.AddComponent<CreativeHotbar>();
                Assert.That(belt.SelectedBlockId, Is.EqualTo(BlockRegistry.MeadowTurf));
                Assert.That(belt.SelectBlock(BlockRegistry.Graystone), Is.True);
                Assert.That(BlockiversePlayerStorage.GetString(key), Is.EqualTo(belt.SaveRecent()));
                var reloaded = second.AddComponent<CreativeHotbar>();
                Assert.That(reloaded.SelectedBlockId, Is.EqualTo(BlockRegistry.Graystone));
                Assert.That(reloaded.Recent, Is.EqualTo(belt.Recent));
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
                if (hadValue) BlockiversePlayerStorage.SetString(key, previous);
                else BlockiversePlayerStorage.DeleteKey(key);
            }
        }

        [Test]
        public void FaceNormalPlacementChoosesAdjacentCoordinate()
        {
            Assert.That(
                CreativeInteractionController.ComputePlacementPosition(new BlockPosition(1, 1, 1), Vector3.right),
                Is.EqualTo(new BlockPosition(2, 1, 1)));
            Assert.That(
                CreativeInteractionController.ComputePlacementPosition(new BlockPosition(1, 1, 1), Vector3.down),
                Is.EqualTo(new BlockPosition(1, 0, 1)));
            Assert.That(
                CreativeInteractionController.ComputePlacementPosition(new BlockPosition(1, 1, 1), Vector3.back),
                Is.EqualTo(new BlockPosition(1, 1, 0)));
        }

        [Test]
        public void FakeTargetCanBreakAndPlaceExpectedBlocks()
        {
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            world.SetBlock(new BlockPosition(1, 0, 1), BlockRegistry.MeadowTurf, trackChange: false);

            var controllerObject = new GameObject("Creative Controller");
            var hotbarObject = new GameObject("Hotbar");

            try
            {
                CreativeHotbar hotbar = hotbarObject.AddComponent<CreativeHotbar>();
                hotbar.Configure(BlockRegistry.CreateDefault(), new[] { BlockRegistry.LooseLoam, BlockRegistry.LumenQuartzCluster }, null);
                hotbar.SelectIndex(1);

                CreativeInteractionController controller = controllerObject.AddComponent<CreativeInteractionController>();
                controller.Configure(world, BlockRegistry.CreateDefault(), hotbar, null, null);

                Assert.That(controller.TryPlaceBlock(new BlockPosition(1, 0, 1), Vector3.up), Is.True);
                Assert.That(world.GetBlock(new BlockPosition(1, 1, 1)), Is.EqualTo(BlockRegistry.LumenQuartzCluster));

                Assert.That(controller.TryBreakBlock(new BlockPosition(1, 1, 1)), Is.True);
                Assert.That(world.GetBlock(new BlockPosition(1, 1, 1)), Is.EqualTo(BlockRegistry.Air));

                Assert.That(controller.UndoLast(), Is.True);
                Assert.That(world.GetBlock(new BlockPosition(1, 1, 1)), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
            }
            finally
            {
                Object.DestroyImmediate(controllerObject);
                Object.DestroyImmediate(hotbarObject);
            }
        }

        [Test]
        public void BlockedWorldInputRejectsBreakPlaceAndUndoWithoutMutatingWorld()
        {
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            var breakPosition = new BlockPosition(1, 1, 1);
            var placePosition = new BlockPosition(2, 1, 1);
            world.SetBlock(breakPosition, BlockRegistry.MeadowTurf, trackChange: false);
            world.SetBlock(new BlockPosition(2, 0, 1), BlockRegistry.MeadowTurf, trackChange: false);

            var controllerObject = new GameObject("Creative Controller");
            var hotbarObject = new GameObject("Hotbar");

            try
            {
                CreativeHotbar hotbar = hotbarObject.AddComponent<CreativeHotbar>();
                hotbar.Configure(BlockRegistry.CreateDefault(), new[] { BlockRegistry.LooseLoam }, null);

                CreativeInteractionController controller = controllerObject.AddComponent<CreativeInteractionController>();
                controller.Configure(world, BlockRegistry.CreateDefault(), hotbar, null, null);
                Assert.That(controller.TryBreakBlock(breakPosition), Is.True);
                Assert.That(controller.UndoLast(), Is.True);

                BlockiverseRuntimeState.SetRouterState(isGamePaused: true, allowWorldInput: false);

                Assert.That(controller.TryBreakBlock(breakPosition), Is.False);
                Assert.That(controller.LastMutationResult.RejectionReason, Is.EqualTo(BlockMutationRejectionReason.WorldInputBlocked));
                Assert.That(world.GetBlock(breakPosition), Is.EqualTo(BlockRegistry.MeadowTurf));

                Assert.That(controller.TryPlaceAt(placePosition), Is.False);
                Assert.That(controller.LastMutationResult.RejectionReason, Is.EqualTo(BlockMutationRejectionReason.WorldInputBlocked));
                Assert.That(world.GetBlock(placePosition), Is.EqualTo(BlockRegistry.Air));

                Assert.That(controller.UndoLast(), Is.False);
                Assert.That(controller.LastMutationResult.RejectionReason, Is.EqualTo(BlockMutationRejectionReason.WorldInputBlocked));
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.DestroyImmediate(controllerObject);
                Object.DestroyImmediate(hotbarObject);
            }
        }

        [Test]
        public void BlockingWorldInputHidesAnExistingPlacementPreview()
        {
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            world.SetBlock(new BlockPosition(1, 0, 1), BlockRegistry.MeadowTurf, trackChange: false);

            var controllerObject = new GameObject("Creative Controller");
            var hotbarObject = new GameObject("Hotbar");
            var previewObject = GameObject.CreatePrimitive(PrimitiveType.Cube);

            try
            {
                PlacementPreview preview = previewObject.AddComponent<PlacementPreview>();
                preview.Configure(previewObject.GetComponent<MeshRenderer>());

                CreativeHotbar hotbar = hotbarObject.AddComponent<CreativeHotbar>();
                hotbar.Configure(BlockRegistry.CreateDefault(), new[] { BlockRegistry.LooseLoam }, null);

                CreativeInteractionController controller = controllerObject.AddComponent<CreativeInteractionController>();
                controller.Configure(world, BlockRegistry.CreateDefault(), hotbar, preview, null);

                controller.UpdatePreview(new BlockPosition(1, 0, 1), Vector3.up);
                Assert.That(preview.IsVisible, Is.True);

                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: false);
                controller.UpdatePreview(new BlockPosition(1, 0, 1), Vector3.up);

                Assert.That(preview.IsVisible, Is.False);
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.DestroyImmediate(controllerObject);
                Object.DestroyImmediate(hotbarObject);
                Object.DestroyImmediate(previewObject);
            }
        }

        [Test]
        public void BlockMutationsRaiseAppliedEventForFeedbackSystems()
        {
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            world.SetBlock(new BlockPosition(1, 0, 1), BlockRegistry.MeadowTurf, trackChange: false);

            var controllerObject = new GameObject("Creative Controller");
            var hotbarObject = new GameObject("Hotbar");

            try
            {
                CreativeHotbar hotbar = hotbarObject.AddComponent<CreativeHotbar>();
                hotbar.Configure(BlockRegistry.CreateDefault(), new[] { BlockRegistry.LumenQuartzCluster }, null);

                CreativeInteractionController controller = controllerObject.AddComponent<CreativeInteractionController>();
                controller.Configure(world, BlockRegistry.CreateDefault(), hotbar, null, null);

                var observed = new System.Collections.Generic.List<BlockChange>();
                controller.BlockMutationApplied += change => observed.Add(change);

                Assert.That(controller.TryPlaceBlock(new BlockPosition(1, 0, 1), Vector3.up), Is.True);
                Assert.That(controller.TryBreakBlock(new BlockPosition(1, 1, 1)), Is.True);
                Assert.That(controller.UndoLast(), Is.True);

                Assert.That(observed, Has.Count.EqualTo(3));
                Assert.That(observed[0].NewBlock, Is.EqualTo(BlockRegistry.LumenQuartzCluster));
                Assert.That(observed[1].NewBlock, Is.EqualTo(BlockRegistry.Air));
                Assert.That(observed[2].NewBlock, Is.EqualTo(BlockRegistry.LumenQuartzCluster));
            }
            finally
            {
                Object.DestroyImmediate(controllerObject);
                Object.DestroyImmediate(hotbarObject);
            }
        }

        [Test]
        public void BlockMutationsRebuildDirtyChunkMeshes()
        {
            var registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            BlockPosition editedPosition = new(1, 0, 1);
            world.SetBlock(editedPosition, BlockRegistry.MeadowTurf, trackChange: false);

            var worldObject = new GameObject("Creative World");
            var hotbarObject = new GameObject("Hotbar");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = BlockiversePlayModeSceneTestUtility.AddTestRenderer(worldObject);
                renderer.Configure(world, registry, blockMaterial, -1);

                CreativeHotbar hotbar = hotbarObject.AddComponent<CreativeHotbar>();
                hotbar.Configure(registry, new[] { BlockRegistry.LooseLoam }, null);

                CreativeInteractionController controller = worldObject.AddComponent<CreativeInteractionController>();
                controller.Configure(world, registry, hotbar, null, null, renderer);

                Assert.That(renderer.Stats.TriangleCount, Is.GreaterThan(0));

                Assert.That(controller.TryBreakBlock(editedPosition), Is.True);
                Assert.That(renderer.Stats.TriangleCount, Is.EqualTo(0));

                Assert.That(controller.UndoLast(), Is.True);
                Assert.That(renderer.Stats.TriangleCount, Is.GreaterThan(0));
            }
            finally
            {
                Object.DestroyImmediate(worldObject);
                Object.DestroyImmediate(hotbarObject);
                Object.DestroyImmediate(blockMaterial);
                Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void PlacementRejectsOutsideWorldBoundsAndPlayerCollision()
        {
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            world.SetBlock(new BlockPosition(3, 1, 1), BlockRegistry.Graystone, trackChange: false);
            world.SetBlock(new BlockPosition(1, 0, 1), BlockRegistry.Graystone, trackChange: false);

            var controllerObject = new GameObject("Creative Controller");
            var hotbarObject = new GameObject("Hotbar");

            try
            {
                CreativeHotbar hotbar = hotbarObject.AddComponent<CreativeHotbar>();
                hotbar.Configure(BlockRegistry.CreateDefault(), new[] { BlockRegistry.LooseLoam }, null);

                CreativeInteractionController controller = controllerObject.AddComponent<CreativeInteractionController>();
                controller.Configure(
                    world,
                    BlockRegistry.CreateDefault(),
                    hotbar,
                    null,
                    null);
                controller.ConfigurePlayerOccupancy(new PlayerCapsule(1.5f, 1f, 1.5f, 1.8f).Intersects);

                Assert.That(controller.TryPlaceBlock(new BlockPosition(3, 1, 1), Vector3.right), Is.False);
                Assert.That(controller.TryPlaceBlock(new BlockPosition(1, 0, 1), Vector3.up), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(controllerObject);
                Object.DestroyImmediate(hotbarObject);
            }
        }

        [Test]
        public void StairPlacementAndReplayCheckTheFacingBeingApplied()
        {
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            var go = new GameObject("Stair occupancy");
            try
            {
                var stairs = BlockRegistry.WoodenStairs;
                var cell = new BlockPosition(1, 1, 1);
                var bar = go.AddComponent<CreativeHotbar>();
                bar.Configure(BlockRegistry.Default, new[] { stairs }, null);
                var controller = go.AddComponent<CreativeInteractionController>();
                controller.Configure(world, BlockRegistry.Default, bar, null, null);
                var body = new PlayerCapsule(1.5f, 1.65f, 1.1f, PlayerCapsule.StandingHeight);
                controller.ConfigurePlayerOccupancy(p => body.Intersects(p),
                    (p, block, state) => body.Intersects(p, block, state));

                Assert.That(controller.CanPlaceBlock(cell, BlockRegistry.Graystone), Is.False);
                Assert.That(controller.CanPlaceBlock(cell, stairs, 0), Is.True);
                Assert.That(controller.CanPlaceBlock(cell, stairs, 4), Is.False);
                Assert.That(controller.TryPlaceAt(cell, 4), Is.False);
                Assert.That(controller.TryPlaceAt(cell, 0), Is.True);
                Assert.That(controller.UndoLast(), Is.True);
                body = new PlayerCapsule(1.5f, 1.65f, 1.9f, PlayerCapsule.StandingHeight);
                Assert.That(controller.Replay(false), Is.EqualTo(WorldEditResult.Occupied));
                Assert.That(world.GetBlock(cell), Is.EqualTo(BlockRegistry.Air));
                body = new PlayerCapsule(1.5f, 1.65f, 1.1f, PlayerCapsule.StandingHeight);
                Assert.That(controller.RedoLast(), Is.True);
                Assert.That(world.GetBlock(cell), Is.EqualTo(stairs));

                // A paste can rotate an existing stair without changing the block ID.
                var source = new BlockPosition(3, 1, 1);
                world.SetBlock(source, stairs, true, 4);
                var edits = controller.Edits;
                Assert.That(edits.Copy(world, source, source), Is.EqualTo(WorldEditResult.Success));
                Assert.That(edits.Paste(world, cell), Is.EqualTo(WorldEditResult.Occupied));
                Assert.That(world.GetBlockState(cell), Is.Zero);
                body = new PlayerCapsule(1.5f, 1.65f, 1.9f, PlayerCapsule.StandingHeight);
                Assert.That(edits.Paste(world, cell), Is.EqualTo(WorldEditResult.Success));
                Assert.That(world.GetBlockState(cell), Is.EqualTo(4));
                Assert.That(controller.Replay(true), Is.EqualTo(WorldEditResult.Occupied));
                Assert.That(world.GetBlockState(cell), Is.EqualTo(4));
                body = new PlayerCapsule(1.5f, 1.65f, 1.1f, PlayerCapsule.StandingHeight);
                Assert.That(controller.UndoLast(), Is.True);
                Assert.That(world.GetBlockState(cell), Is.Zero);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void CapsuleProtectsPartialCellsWithoutBlockingClearCornersOrSupportingFloor()
        {
            var body = new PlayerCapsule(-.25f, 0f, .25f, 2.1f);
            Assert.That(body.Intersects(new BlockPosition(0, 0, 0)), Is.True, "side overlap");
            Assert.That(body.Intersects(new BlockPosition(0, 0, -1)), Is.False, "clear diagonal");
            Assert.That(body.Intersects(new BlockPosition(-1, 2, 0)), Is.True, "tall eye");
            Assert.That(body.Intersects(new BlockPosition(-1, -1, 0)), Is.False, "support");
            Assert.That(body.Intersects(new BlockPosition(0, 2, 0)), Is.False, "rounded top");
            var crouched = new PlayerCapsule(.5f, 0f, .5f, .9f);
            Assert.That(crouched.Intersects(new BlockPosition(0, 0, 0)), Is.True);
            Assert.That(crouched.Intersects(new BlockPosition(0, 1, 0)), Is.False);
        }

        [Test]
        public void PlacementRejectsOnlyCurrentPlayerOccupiedCells()
        {
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 5);
            var controllerObject = new GameObject("Creative Controller");
            var hotbarObject = new GameObject("Hotbar");

            try
            {
                CreativeHotbar hotbar = hotbarObject.AddComponent<CreativeHotbar>();
                hotbar.Configure(BlockRegistry.CreateDefault(), new[] { BlockRegistry.LooseLoam }, null);

                CreativeInteractionController controller = controllerObject.AddComponent<CreativeInteractionController>();
                controller.Configure(world, BlockRegistry.CreateDefault(), hotbar, null, null);

                controller.ConfigurePlayerOccupancy(new PlayerCapsule(1.5f, 1f, 1.5f, 1.8f).Intersects);

                Assert.That(controller.CanPlaceBlock(new BlockPosition(1, 1, 1)), Is.False);
                Assert.That(controller.CanPlaceBlock(new BlockPosition(1, 2, 1)), Is.False);
                Assert.That(controller.CanPlaceBlock(new BlockPosition(2, 1, 1)), Is.True);

                controller.ConfigurePlayerOccupancy(new PlayerCapsule(1.5f, 1f, 1.5f, .9f).Intersects);

                Assert.That(controller.CanPlaceBlock(new BlockPosition(1, 1, 1)), Is.False);
                Assert.That(controller.CanPlaceBlock(new BlockPosition(1, 2, 1)), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(controllerObject);
                Object.DestroyImmediate(hotbarObject);
            }
        }

        [Test]
        public void ClientProxyInteractionCannotCommitAuthoritativeMutation()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 6);
            var breakPosition = new BlockPosition(1, 1, 1);
            var placePosition = new BlockPosition(2, 1, 1);
            world.SetBlock(breakPosition, BlockRegistry.Graystone, trackChange: false);

            var controllerObject = new GameObject("Creative Controller");
            var hotbarObject = new GameObject("Hotbar");

            try
            {
                CreativeHotbar hotbar = hotbarObject.AddComponent<CreativeHotbar>();
                hotbar.Configure(registry, new[] { BlockRegistry.LooseLoam }, null);

                BlockMutationAuthority clientAuthority = BlockMutationAuthority.CreateClientProxy(
                    world,
                    registry,
                    localClientId: 7);
                CreativeInteractionController controller = controllerObject.AddComponent<CreativeInteractionController>();
                controller.Configure(world, registry, hotbar, null, null, authority: clientAuthority);

                Assert.That(controller.TryBreakBlock(breakPosition), Is.False);
                Assert.That(controller.LastMutationResult.RejectionReason, Is.EqualTo(BlockMutationRejectionReason.ClientCannotCommitAuthoritativeState));
                Assert.That(world.GetBlock(breakPosition), Is.EqualTo(BlockRegistry.Graystone));

                Assert.That(controller.TryPlaceAt(placePosition), Is.False);
                Assert.That(controller.LastMutationResult.RejectionReason, Is.EqualTo(BlockMutationRejectionReason.ClientCannotCommitAuthoritativeState));
                Assert.That(world.GetBlock(placePosition), Is.EqualTo(BlockRegistry.Air));
            }
            finally
            {
                Object.DestroyImmediate(controllerObject);
                Object.DestroyImmediate(hotbarObject);
            }
        }

        [Test]
        public void ClientProxyInteractionCannotUndoAuthoritativeMutationHistory()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 7);
            var position = new BlockPosition(1, 1, 1);
            world.SetBlock(position, BlockRegistry.Graystone, trackChange: false);

            var controllerObject = new GameObject("Creative Controller");

            try
            {
                CreativeInteractionController controller = controllerObject.AddComponent<CreativeInteractionController>();
                controller.Configure(world, registry, null, null, null);

                Assert.That(controller.TryBreakBlock(position), Is.True);
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.Air));

                BlockMutationAuthority clientAuthority = BlockMutationAuthority.CreateClientProxy(
                    world,
                    registry,
                    localClientId: 7);
                controller.Configure(world, registry, null, null, null, authority: clientAuthority);

                Assert.That(controller.UndoLast(), Is.False);
                Assert.That(controller.LastMutationResult.RejectionReason, Is.EqualTo(BlockMutationRejectionReason.ClientCannotCommitAuthoritativeState));
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.Air));
            }
            finally
            {
                Object.DestroyImmediate(controllerObject);
            }
        }

        [Test]
        public void HotbarSelectionUpdatesSelectedBlockLabel()
        {
            var hotbarObject = new GameObject("Hotbar");
            var labelObject = new GameObject("Selected Label");

            try
            {
                TextMeshProUGUI label = labelObject.AddComponent<TextMeshProUGUI>();
                CreativeHotbar hotbar = hotbarObject.AddComponent<CreativeHotbar>();
                hotbar.Configure(BlockRegistry.CreateDefault(), new[] { BlockRegistry.LooseLoam, BlockRegistry.LumenQuartzCluster }, label);

                hotbar.SelectNext();

                Assert.That(hotbar.SelectedBlockId, Is.EqualTo(BlockRegistry.LumenQuartzCluster));
                Assert.That(label.text, Does.Contain("Lumen Quartz Cluster"));
            }
            finally
            {
                Object.DestroyImmediate(labelObject);
                Object.DestroyImmediate(hotbarObject);
            }
        }

        [Test]
        public void PlacementGhostFollowsEquippedShapeAndReusesItsMeshAcrossAimChanges()
        {
            var host = new GameObject("Ghost selection");
            var shape = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var registry = BlockRegistry.CreateDefault();
                var world = new VoxelWorld(new WorldBounds(8, 8, 8), chunkSize: 4, seed: 37);
                var bench = new BlockPosition(3, 2, 3);
                var wall = new BlockPosition(4, 3, 3);
                world.SetBlock(bench, BlockRegistry.WorkPlank);
                world.SetBlock(wall, BlockRegistry.Graystone);
                var preview = shape.AddComponent<PlacementPreview>();
                var filter = shape.GetComponent<MeshFilter>();
                var cube = filter.sharedMesh;
                preview.Configure(shape.GetComponent<MeshRenderer>());
                var hotbar = host.AddComponent<CreativeHotbar>();
                hotbar.Configure(registry, new[] { BlockRegistry.Glowwick, BlockRegistry.Graystone }, null);
                var controller = host.AddComponent<CreativeInteractionController>();
                controller.Configure(world, registry, hotbar, preview, null);

                controller.UpdatePreview(bench, Vector3.up);
                var ghost = filter.sharedMesh;
                Assert.That(ghost, Is.Not.SameAs(cube));
                // The default Grove ghost must match the revised slender mesh.
                Assert.That(ghost.bounds.size.x, Is.EqualTo(.065f).Within(.0001f));
                Assert.That(ghost.bounds.min.y, Is.EqualTo(-.5f));
                Assert.That(ghost.bounds.size.y, Is.EqualTo(.6f).Within(.0001f));
                world.SetBlock(bench, BlockRegistry.Air);
                controller.UpdatePreview(wall, Vector3.left);
                Assert.That(filter.sharedMesh, Is.SameAs(ghost));
                Assert.That(ghost.bounds.max.x, Is.EqualTo(.5f), "Bracket must touch the wall.");
                world.SetBlock(bench, BlockRegistry.WorkPlank);
                controller.UpdatePreview(bench, Vector3.up, BlockRegistry.LumenLamp);
                Assert.That(filter.sharedMesh, Is.SameAs(ghost));
                Assert.That(ghost.bounds.size.x, Is.EqualTo(.35f).Within(.0001f));
                Assert.That(ghost.bounds.size.y, Is.EqualTo(.65f).Within(.0001f));
                foreach (var lamp in new[] { BlockRegistry.Lantern, BlockRegistry.EverlightLantern })
                {
                    controller.UpdatePreview(bench, Vector3.up, lamp);
                    Assert.That(filter.sharedMesh, Is.SameAs(ghost));
                    Assert.That(ghost.bounds.size.y, Is.EqualTo(.32f).Within(.0001f));
                    Assert.That(ghost.bounds.min.y, Is.EqualTo(-.5f).Within(.0001f));
                }
                Assert.That(world.GetBlock(preview.CurrentPosition), Is.EqualTo(BlockRegistry.Air));
                hotbar.SelectNext();
                controller.UpdatePreview(bench, Vector3.up);
                Assert.That(filter.sharedMesh, Is.SameAs(cube));
                controller.UpdatePreview(bench, Vector3.up, BlockRegistry.ReedBasket);
                Assert.That(filter.sharedMesh, Is.SameAs(ghost));
                controller.UpdatePreviewAtTarget(bench);
                var outline = filter.sharedMesh;
                Assert.That(outline, Is.Not.SameAs(cube).And.Not.SameAs(ghost));
                Assert.That(outline.name, Is.EqualTo("Block edges"));
                controller.UpdatePreviewAtTarget(wall);
                Assert.That(filter.sharedMesh, Is.SameAs(outline));
                Assert.That(shape.transform.localScale.x, Is.GreaterThan(1), "Keep the highlight outside the target.");
            }
            finally
            {
                Object.DestroyImmediate(shape);
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void PlacementPreviewCanShowAndHideGhostBlock()
        {
            var previewObject = GameObject.CreatePrimitive(PrimitiveType.Cube);

            try
            {
                PlacementPreview preview = previewObject.AddComponent<PlacementPreview>();
                preview.Configure(previewObject.GetComponent<MeshRenderer>());

                preview.ShowAt(new BlockPosition(2, 3, 4), canPlace: true);

                Assert.That(preview.IsVisible, Is.True);
                Assert.That(preview.CurrentPosition, Is.EqualTo(new BlockPosition(2, 3, 4)));
                Assert.That(previewObject.transform.position, Is.EqualTo(new Vector3(2.5f, 3.5f, 4.5f)));

                preview.Hide();

                Assert.That(preview.IsVisible, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(previewObject);
            }
        }

        [Test]
        public void PlacementPreviewUsesPropertyBlockWithoutInstantiatingMaterials()
        {
            var previewObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Material previewMaterial = null;

            try
            {
                previewMaterial = new Material(Shader.Find("Sprites/Default"));
                MeshRenderer renderer = previewObject.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = previewMaterial;
                Material originalSharedMaterial = renderer.sharedMaterial;
                PlacementPreview preview = previewObject.AddComponent<PlacementPreview>();
                preview.Configure(renderer);

                preview.ShowAt(new BlockPosition(1, 1, 1), canPlace: false);

                var properties = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);

                Assert.That(renderer.sharedMaterial, Is.SameAs(originalSharedMaterial));
                Assert.That(properties.GetColor("_Color").r, Is.EqualTo(0.95f).Within(0.001f));
                Assert.That(properties.GetColor("_Color").g, Is.EqualTo(0.25f).Within(0.001f));
                Assert.That(properties.GetColor("_Color").b, Is.EqualTo(0.20f).Within(0.001f));
                Assert.That(properties.GetColor("_Color").a, Is.EqualTo(0.42f).Within(0.001f));
            }
            finally
            {
                Object.DestroyImmediate(previewObject);
                Object.DestroyImmediate(previewMaterial);
            }
        }

        static Material CreateBlockAtlasMaterial(out Texture2D atlasTexture)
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
    }
}
