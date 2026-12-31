using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.VR;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.TestTools;
using InputTrackingState = UnityEngine.XR.InputTrackingState;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class BlockiverseLocomotionPlayModeTests
    {
        [UnityTest]
        public IEnumerator TeleportationProviderMovesBodyToRequestedWorldPosition()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);

            try
            {
                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out _,
                    out _,
                    out TeleportationProvider teleport,
                    out _,
                    out _);

                Assert.That(teleport.QueueTeleportRequest(new TeleportRequest
                {
                    destinationPosition = new Vector3(2.0f, 0.0f, 3.0f),
                    destinationRotation = Quaternion.identity,
                    matchOrientation = MatchOrientation.None
                }), Is.True);

                yield return null;

                Assert.That(Vector3.Distance(origin.transform.position, new Vector3(2.0f, 0.0f, 3.0f)), Is.LessThan(0.01f));
            }
            finally
            {
                DestroyRigImmediate(rigObject);
            }
        }

        [UnityTest]
        public IEnumerator TeleportationProviderPreservesOffsetCameraWhenMovingBody()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);

            try
            {
                // Eliminate the device tracking origin's implicit 1.1176 m lift.
                // Model a standing player with a real tracked eye height instead.
                origin.CameraYOffset = 0f;
                Vector3 cameraOffset = new(0.75f, 1.6f, -0.25f);
                Vector3 destination = new(2.0f, 0.0f, 3.0f);

                origin.Camera.transform.localPosition = cameraOffset;
                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out _,
                    out _,
                    out TeleportationProvider teleport,
                    out _,
                    out _);

                Assert.That(teleport.QueueTeleportRequest(new TeleportRequest
                {
                    destinationPosition = destination,
                    destinationRotation = Quaternion.identity,
                    matchOrientation = MatchOrientation.None
                }), Is.True);

                yield return null;

                Assert.That(origin.Camera.transform.localPosition, Is.EqualTo(cameraOffset));
                Vector3 eyes = destination + Vector3.up * cameraOffset.y;
                Assert.That(Vector3.Distance(origin.Camera.transform.position, eyes), Is.LessThan(0.01f));
                Assert.That(Vector3.Distance(origin.transform.position, eyes - cameraOffset), Is.LessThan(0.01f));
            }
            finally
            {
                DestroyRigImmediate(rigObject);
            }
        }

        [UnityTest]
        public IEnumerator SnapTurnProviderRotatesXrOriginByConfiguredDegrees()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);

            try
            {
                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out _,
                    out _,
                    out _,
                    out _,
                    out SnapTurnProvider snapTurn);
                snapTurn.turnAmount = 45.0f;
                snapTurn.rightHandTurnInput = CreateManualVector2Reader("Right Hand Snap Turn", Vector2.right);

                yield return null;

                Assert.That(Mathf.DeltaAngle(origin.transform.eulerAngles.y, 45.0f), Is.EqualTo(0.0f).Within(0.1f));
            }
            finally
            {
                DestroyRigImmediate(rigObject);
            }
        }

        [UnityTest]
        public IEnumerator SnapTurnProviderRotatesAroundOffsetCameraPosition()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);

            try
            {
                origin.Camera.transform.localPosition = new Vector3(0.5f, 0.0f, 1.0f);
                Vector3 cameraPosition = origin.Camera.transform.position;
                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out _,
                    out _,
                    out _,
                    out _,
                    out SnapTurnProvider snapTurn);
                snapTurn.turnAmount = 60.0f;
                snapTurn.rightHandTurnInput = CreateManualVector2Reader("Right Hand Snap Turn", Vector2.right);

                yield return null;

                Assert.That(Vector3.Distance(origin.Camera.transform.position, cameraPosition), Is.LessThan(0.01f));
                Assert.That(Mathf.DeltaAngle(origin.Camera.transform.eulerAngles.y, 60.0f), Is.EqualTo(0.0f).Within(0.1f));
            }
            finally
            {
                DestroyRigImmediate(rigObject);
            }
        }

        [UnityTest]
        public IEnumerator ContinuousMoveProviderTranslatesOriginRelativeToHeadYaw()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);

            try
            {
                origin.CameraYOffset = 1.6f;
                origin.Camera.transform.localRotation = Quaternion.Euler(0.0f, 90.0f, 0.0f);
                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out _,
                    out _,
                    out _,
                    out ContinuousMoveProvider continuousMove,
                    out _);
                continuousMove.moveSpeed = 2.0f;

                yield return null;

                Vector3 expectedMoveDirection = Vector3.ProjectOnPlane(origin.Camera.transform.forward, origin.transform.up).normalized;
                continuousMove.leftHandMoveInput = CreateManualVector2Reader("Left Hand Move", new Vector2(0.0f, 1.0f));

                // Let the body transformer consume the new input, then measure planar travel.
                yield return null;
                Vector3 positionAfterFirstFrame = origin.transform.position;
                yield return null;
                Vector3 delta = Vector3.ProjectOnPlane(origin.transform.position - positionAfterFirstFrame,
                    origin.transform.up);

                Assert.That(delta.magnitude, Is.GreaterThan(0.0f));
                Assert.That(Vector3.Dot(delta.normalized, expectedMoveDirection), Is.GreaterThan(0.95f));
            }
            finally
            {
                DestroyRigImmediate(rigObject);
            }
        }

        [UnityTest]
        public IEnumerator InputRigDisablesContinuousMoveProviderWhenComfortToggleIsOff()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);

            try
            {
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.LocomotionMode = BlockiverseLocomotionMode.Teleport;
                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out XRBodyTransformer bodyTransformer,
                    out LocomotionMediator mediator,
                    out TeleportationProvider teleport,
                    out ContinuousMoveProvider continuousMove,
                    out SnapTurnProvider snapTurn);

                var heightReset = rigObject.AddComponent<BlockiverseHeightReset>();
                heightReset.Configure(origin, settings);

                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                inputRig.ConfigureLocomotion(teleport, snapTurn, heightReset, continuousMove, mediator, bodyTransformer, settings);

                yield return null;

                Vector3 disabledPosition = origin.transform.position;
                continuousMove.leftHandMoveInput = CreateManualVector2Reader("Left Hand Move", new Vector2(0.0f, 1.0f));

                yield return null;

                Assert.That(continuousMove.enabled, Is.False);
                // Teleport suppresses stick movement. Gravity still acts on this floorless rig.
                for (int i = 0; i < 3; i++)
                {
                    Vector3 delta = origin.transform.position - disabledPosition;
                    Assert.That(Vector3.ProjectOnPlane(delta, Vector3.up).magnitude, Is.LessThan(.001f),
                        $"Unexpected stick movement {delta:F6} while teleport was selected.");
                    Assert.That(delta.y, Is.LessThanOrEqualTo(.001f), "No input should lift the capsule.");
                    yield return null;
                }
            }
            finally
            {
                DestroyRigImmediate(rigObject);
            }
        }

        [Test]
        public void HeightResetRestoresStandingEyeHeight()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);

            try
            {
                origin.CameraYOffset = 1.2f;

                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                var heightReset = rigObject.AddComponent<BlockiverseHeightReset>();
                heightReset.Configure(origin, settings);

                heightReset.ResetHeight();
                Assert.That(origin.CameraYOffset, Is.EqualTo(BlockiverseComfortSettings.FixedStandingEyeHeight).Within(0.01f));
            }
            finally
            {
                DestroyRigImmediate(rigObject);
            }
        }

        [TestCase(0.8f)]
        [TestCase(1.1f)]
        [TestCase(1.7f)]
        [TestCase(2.1f)]
        public void ResetAndPostureChangesDoNotAccumulateOffsets(float trackedHeight)
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            try
            {
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                var reset = rigObject.AddComponent<BlockiverseHeightReset>();
                reset.Configure(origin, settings);
                origin.Camera.transform.localPosition = Vector3.zero;
                reset.ResetHeight();
                origin.Camera.transform.localPosition = Vector3.up * trackedHeight;
                foreach (bool real in new[] { true, false })
                {
                    settings.RealPlayerHeightEnabled = real;
                    Assert.That(reset.Recovery, Is.EqualTo(real ? HeightRecovery.None : HeightRecovery.Recalibrate));
                    float standing = real ? trackedHeight : BlockiverseComfortSettings.FixedStandingEyeHeight;
                    for (int i = 0; i < 8; i++)
                    {
                        reset.UpdateStance(false, false, false, 1f);
                        Assert.That(origin.CameraInOriginSpaceHeight, Is.EqualTo(standing).Within(.001f));
                        reset.UpdateStance(true, false, false, 1f);
                        reset.ResetHeight();
                        Assert.That(origin.CameraInOriginSpaceHeight, Is.EqualTo(Mathf.Min(.8f, standing)).Within(.001f));
                        reset.UpdateStance(false, true, false, 1f);
                        reset.ResetHeight();
                        Assert.That(origin.CameraInOriginSpaceHeight, Is.EqualTo(Mathf.Min(.82f, standing)).Within(.001f));
                        reset.UpdateStance(true, false, true, 1f);
                        Assert.That(origin.CameraInOriginSpaceHeight, Is.EqualTo(standing).Within(.001f));
                    }
                }
            }
            finally
            {
                DestroyRigImmediate(rigObject);
            }
        }

        [Test]
        public void HeightActionFollowsOriginAcrossPhysicalPostureAndFloorOffsetRestoration()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            try
            {
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                var reset = rigObject.AddComponent<BlockiverseHeightReset>();
                reset.Configure(origin, settings);
                settings.RealPlayerHeightEnabled = false;
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                foreach (float height in new[] { 1.1f, 1.72f, 1.1f })
                {
                    origin.Camera.transform.localPosition = Vector3.up * height;
                    for (int repeat = 0; repeat < 3; repeat++)
                    {
                        reset.ResetHeight();
                        Assert.That(reset.Recovery, Is.EqualTo(HeightRecovery.Recalibrate));
                        Assert.That(origin.CameraInOriginSpaceHeight,
                            Is.EqualTo(BlockiverseComfortSettings.FixedStandingEyeHeight).Within(.001f));
                    }
                    // Simulate an origin offset being reset during recenter or
                    // resume. The following stance step reuses the calibration.
                    origin.CameraFloorOffsetObject.transform.localPosition = Vector3.zero;
                    reset.UpdateStance(false, false, false, 0f);
                    Assert.That(origin.CameraInOriginSpaceHeight,
                        Is.EqualTo(BlockiverseComfortSettings.FixedStandingEyeHeight).Within(.001f));
                }
                settings.RealPlayerHeightEnabled = true;
                reset.UpdateStance(false, false, false, 0f);
                Assert.That(reset.Recovery, Is.EqualTo(HeightRecovery.None));
                Assert.That(origin.CameraInOriginSpaceHeight, Is.EqualTo(1.1f).Within(.001f));
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
                origin.Camera.transform.localPosition = Vector3.zero;
                reset.ApplyStandingEyeHeight(1.2f);
                Assert.That(reset.Recovery, Is.EqualTo(HeightRecovery.RestoreOffset));
                reset.ResetHeight();
                Assert.That(origin.CameraInOriginSpaceHeight,
                    Is.EqualTo(BlockiverseComfortSettings.FixedStandingEyeHeight).Within(.001f));
            }
            finally { DestroyRigImmediate(rigObject); }
        }

        [Test]
        public void HeightResetCalibratesCameraOffsetForFloorOrigin()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);

            try
            {
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                origin.Camera.transform.localPosition = new Vector3(0.0f, 1.05f, 0.0f);

                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                var heightReset = rigObject.AddComponent<BlockiverseHeightReset>();
                heightReset.Configure(origin, settings);

                heightReset.ResetHeight();

                // Fixed mode normalizes the view to the eye-height constant regardless of the
                // tracked camera height (1.05 here).
                Assert.That(
                    origin.CameraFloorOffsetObject.transform.localPosition.y,
                    Is.EqualTo(BlockiverseComfortSettings.FixedStandingEyeHeight - 1.05f).Within(0.01f));
            }
            finally
            {
                DestroyRigImmediate(rigObject);
            }
        }

        // Retargeted from the uGUI comfort menu at the uGUI cutover. What survives is the part
        // no EditMode test can cover: that the GENERATED Boot scene actually contains a comfort
        // screen which found its named elements. A screen that generates but never binds renders
        // as a healthy blank panel, so IsBound is the assertion that matters here.
        //
        // Initial visibility is deliberately not asserted: the first-run comfort route makes it
        // depend on a PlayerPrefs flag, where the uGUI menu was only ever toggled by input.
        //
        // The configure-after-Awake callback-registration guard that used to sit alongside this
        // is now ComfortSettingsScreenEditModeTests' Attach/Reattach pair.
        [UnityTest]
        public IEnumerator BootSceneContainsComfortSettingsScreen()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");

            ComfortSettingsScreenController screen =
                Object.FindAnyObjectByType<ComfortSettingsScreenController>(FindObjectsInactive.Include);
            Assert.That(screen, Is.Not.Null);
            Assert.That(screen.IsBound, Is.True,
                "The generated comfort screen did not find its elements — the UXML did not load, " +
                "or its element names drifted from the controller.");

            screen.SetVisible(true, true);
            Assert.That(screen.IsVisible, Is.True);

            screen.SetVisible(false, false);
            Assert.That(screen.IsVisible, Is.False);

            Scene cleanupScene = SceneManager.CreateScene("LocomotionTestCleanup");
            SceneManager.SetActiveScene(cleanupScene);
            AsyncOperation unload = SceneManager.UnloadSceneAsync("Boot");

            if (unload != null)
                yield return unload;
        }

        [UnityTest]
        public IEnumerator GeneratedInnStairsWalkBothWaysWithoutJumpOrTeleport()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, 6401);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = preset.GenerateNewWorld();
            Assert.That(preset.Sites.TryFind(WorldSites.Market, out var market));
            Assert.That(preset.Sites.TryFind(WorldSites.Village, out var village));
            Assert.That(preset.Sites.TryFind(WorldSites.Kiln, out var kiln));
            yield return WalkFlights(world, true,
                (market + new BlockPosition(3, 0, 9), 4),
                (market + new BlockPosition(3, -4, 9), 4),
                (village + new BlockPosition(-4, 0, 5), 4),
                (market + new BlockPosition(12, 0, 9), 4),
                (kiln + new BlockPosition(4, -8, -2), 8));
        }

        [UnityTest]
        public IEnumerator GeneratedStreetsCarryThePlayerCapsuleBothWaysWithoutJump()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            foreach (var (width, seed) in new[] { (128, 6401), (128, 1804345571), (192, 2718), (384, 6401) })
            {
                var settings = WorldGenerationSettings.CreateSurvivalTerrain(width, 128, width, 16, seed);
                var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
                var world = preset.GenerateNewWorld();
                var room = new GameObject("Street collider test");
                var player = new GameObject("Walking capsule");
                var meshes = new List<Mesh>();
                try
                {
                    var controller = player.AddComponent<CharacterController>();
                    BlockiverseInputRig.ConfigureCharacterController(controller);
                    controller.center += Vector3.up * controller.skinWidth;
                    controller.enabled = false;
                    var built = new HashSet<ChunkCoordinate>();
                    Assert.That(preset.Sites.Trails.Count, Is.GreaterThanOrEqualTo(3));
                    // Streets continue through occupied buildings. Open their
                    // real entrance leaves before baking the static collision mesh.
                    var host = BlockMutationAuthority.CreateHost(world, BlockRegistry.Default);
                    foreach (var route in preset.Sites.Trails)
                    foreach (var p in route)
                    {
                        if (world.GetBlock(p) != BlockRegistry.Doorleaf) continue;
                        Assert.That(preset.Sites.IsPublicEntrance(p), Is.True);
                        Assert.That(host.TryCommit(new BlockMutationRequest(0, p,
                            BlockRegistry.DoorleafOpen, BlockRegistry.Doorleaf)).Accepted, Is.True);
                    }
                    foreach (var route in preset.Sites.Trails)
                    foreach (var p in route)
                    for (int y = -1; y <= 2; y++)
                    {
                        var chunk = world.GetChunkCoordinate(p + new BlockPosition(0, y, 0));
                        if (!built.Add(chunk)) continue;
                        var data = ChunkMeshBuilder.Build(world, BlockRegistry.Default, chunk);
                        if (data.Triangles.Count == 0) continue;
                        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                        meshes.Add(mesh);
                        mesh.SetVertices(data.Vertices);
                        mesh.SetTriangles(data.Triangles, 0);
                        room.AddComponent<MeshCollider>().sharedMesh = mesh;
                    }
                    Physics.SyncTransforms();
                    // Drive the same constrained capsule at 2 m/s without waiting for
                    // thousands of rendered frames. The XRI flight test covers bindings.
                    foreach (var route in preset.Sites.Trails)
                    foreach (int stride in new[] { 1, -1 })
                    {
                        int first = stride > 0 ? 0 : route.Length - 1;
                        var a = route[first];
                        controller.enabled = false;
                        player.transform.position = new Vector3(a.X + .5f, a.Y, a.Z + .5f);
                        controller.enabled = true;
                        Physics.SyncTransforms();
                        controller.Move(Vector3.down * .04f);
                        for (int i = first + stride; i >= 0 && i < route.Length; i += stride)
                        {
                            var b = route[i];
                            var target = new Vector3(b.X + .5f, 0, b.Z + .5f);
                            for (int frame = 0; frame < 80; frame++)
                            {
                                Vector3 delta = target - player.transform.position;
                                delta.y = 0;
                                if (delta.sqrMagnitude < .0004f) break;
                                controller.Move(Vector3.ClampMagnitude(delta, 2f / 72f) + Vector3.down * .03f);
                            }
                            var actual = player.transform.position;
                            target.y = actual.y;
                            Assert.That(Vector3.Distance(actual, target), Is.LessThan(.04f),
                                $"Blocked on {width}/{seed} at {a} to {b}, stopped {actual}");
                            Assert.That(actual.y, Is.InRange(b.Y - 1.05f, b.Y + .15f),
                                $"Lost support on {width}/{seed} at {a} to {b}, height {actual.y}");
                            a = b;
                        }
                    }
                }
                finally
                {
                    Object.DestroyImmediate(player);
                    Object.DestroyImmediate(room);
                    foreach (var mesh in meshes) Object.DestroyImmediate(mesh);
                }
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator BuiltStairsCrossChunkSeamBothWaysAtWalkAndSprint()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            var settings = new WorldGenerationSettings(32, 16, 32, 16, 6401, 1);
            var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
            var wood = new BlockPosition(4, 2, 14);
            var stone = new BlockPosition(8, 2, 14);
            var builder = new GameObject("Stair builders");
            bool paused = BlockiverseRuntimeState.IsGamePaused, allowed = BlockiverseRuntimeState.AllowWorldInput;
            bool title = BlockiverseRuntimeState.InTitleWorld;
            try
            {
                BlockiverseRuntimeState.SetRouterState(false, true);
                var hotbar = builder.AddComponent<CreativeHotbar>();
                var lumber = new List<BlockId>();
                foreach (var entry in CreativeCatalog.CreateDefault().InCategory(CreativeCatalogCategory.Crafted))
                    if (entry.BlockId == BlockRegistry.WoodenStairs) lumber.Add(entry.BlockId);
                Assert.That(lumber.Count, Is.EqualTo(1));
                hotbar.Configure(BlockRegistry.Default, lumber, null);
                var edit = builder.AddComponent<CreativeInteractionController>();
                edit.Configure(world, BlockRegistry.Default, hotbar, null, null);
                world.SetBlock(wood + new BlockPosition(0, -1, 0), BlockRegistry.WorkPlank);
                var first = wood + new BlockPosition(0, 0, 1);
                Assert.That(edit.TryPlaceAt(first, 0));
                for (int i = 0; i < 3; i++)
                    Assert.That(edit.TryPlaceBlock(first + new BlockPosition(0, i, i), Vector3.up));
                var middle = first + new BlockPosition(0, 1, 1);
                Assert.That(edit.TryBreakBlock(middle));
                Assert.That(world.GetBlock(middle), Is.EqualTo(BlockRegistry.Air));
                Assert.That(edit.UndoLast());
                Assert.That(edit.RedoLast());
                Assert.That(edit.TryPlaceBlock(first + new BlockPosition(0, 2, 2), Vector3.back));
                Assert.That(world.GetBlock(middle), Is.EqualTo(BlockRegistry.WoodenStairs));

                var manager = builder.AddComponent<CreativeWorldManager>();
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                    world, CreativeWorldGenerationPreset.FlatCreative));
                manager.SetGameMode(WorldGameMode.Survival);
                var chunks = builder.AddComponent<MultiplayerChunkAuthoritySync>();
                chunks.Configure(null, manager);
                var sync = builder.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, chunks, manager);
                world.SetBlock(stone + new BlockPosition(0, -1, 0), BlockRegistry.CutstoneBlock);
                sync.LocalInventory.SetSlot(0, new ItemStack(ItemId.CutstoneStairs, 4));
                for (int i = 0; i < 4; i++)
                {
                    var placed = sync.TrySubmitPlace(stone + new BlockPosition(0, i, i + 1), out _, 0, 0);
                    Assert.That(placed.Accepted, Is.True, placed.FailureReason.ToString());
                }
                Assert.That(sync.LocalInventory.GetSlot(0).IsEmpty);
            }
            finally
            {
                Object.DestroyImmediate(builder);
                BlockiverseRuntimeState.SetRouterState(paused, allowed, title);
            }
            yield return WalkFlights(world, false, (wood, 4), (stone, 4));
        }

        static IEnumerator WalkFlights(VoxelWorld world, bool generated,
            params (BlockPosition landing, int rise)[] routes)
        {
            var rig = CreateXrOrigin(out var origin);
            var body = ScriptableObject.CreateInstance<BlockiversePlayerBodyManipulator>();
            var meshes = new List<Mesh>();
            var room = new GameObject("Stair collider test");
            float priorStep = Time.captureDeltaTime;
            try
            {
                Time.captureDeltaTime = 1f / 72f;
                var built = new HashSet<ChunkCoordinate>();
                foreach (var (landing, rise) in routes)
                for (int i = 0; i <= rise; i++)
                for (int y = -1; y <= 2; y++)
                for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                {
                    var chunk = world.GetChunkCoordinate(landing + new BlockPosition(x, i + y, i + z));
                    if (!built.Add(chunk)) continue;
                    var data = ChunkMeshBuilder.Build(world, BlockRegistry.Default, chunk);
                    var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    meshes.Add(mesh);
                    mesh.SetVertices(data.Vertices);
                    mesh.SetTriangles(data.Triangles, 0);
                    room.AddComponent<MeshCollider>().sharedMesh = mesh;
                }
                origin.CameraYOffset = 1.7f;
                ConfigureXriLocomotionStack(rig, origin, out var transformer, out _, out var teleport,
                    out var move, out _);
                transformer.constrainedBodyManipulator = body;
                teleport.enabled = false;
                move.moveSpeed = 2f;
                var controller = rig.GetComponent<CharacterController>();
                bool checkWall = generated;
                foreach (var (landing, rise) in routes)
                foreach (float speed in generated ? new[] { 2f } : new[] { 2f, 4f })
                {
                    move.moveSpeed = speed;
                    var start = new Vector3(landing.X + (generated ? .5f : .32f), landing.Y, landing.Z + .5f);
                    controller.enabled = false;
                    rig.transform.position = start;
                    controller.enabled = true;
                    Physics.SyncTransforms();
                    yield return null;
                    if (checkWall)
                    {
                        checkWall = false;
                        // Same approach and walk input, with the first tread filled to a full block.
                        var cube = room.AddComponent<BoxCollider>();
                        cube.center = start + new Vector3(0f, .5f, 1f);
                        Physics.SyncTransforms();
                        move.leftHandMoveInput = CreateManualVector2Reader("Walk", Vector2.up);
                        yield return new WaitForSeconds(.8f);
                        move.leftHandMoveInput = CreateUnusedVector2Reader("Stop");
                        var stopped = rig.transform.position - start;
                        Assert.That(stopped.z, Is.InRange(.01f, .45f), "Walk must stop at a full block.");
                        Assert.That(stopped.y, Is.EqualTo(0f).Within(.12f));
                        Object.DestroyImmediate(cube);
                        controller.enabled = false;
                        rig.transform.position = start;
                        controller.enabled = true;
                        Physics.SyncTransforms();
                        yield return null;
                    }
                    foreach (int direction in new[] { 1, -1 })
                    {
                        float end = direction == 1 ? rise + .14f : 0f;
                        float limit = Time.time + rise + 2f;
                        // Built runs start close to one side, cross the chunk
                        // boundary at an angle and finish near the other side.
                        var input = new Vector2(generated ? 0f : .08f, 1f).normalized;
                        move.leftHandMoveInput = CreateManualVector2Reader("Walk", input * direction);
                        while ((end - (rig.transform.position.z - start.z)) * direction > .05f && Time.time < limit)
                            yield return null;
                        move.leftHandMoveInput = CreateUnusedVector2Reader("Stop");
                        yield return new WaitForSeconds(.4f);
                        Vector3 displacement = rig.transform.position - start;
                        Assert.That(displacement.z, Is.EqualTo(end).Within(.28f), $"landing {landing} speed {speed}, travel {displacement}");
                        Assert.That(displacement.y, Is.EqualTo(direction == 1 ? rise : 0).Within(.12f), $"landing {landing} speed {speed}, travel {displacement}");
                    }
                }
            }
            finally
            {
                Time.captureDeltaTime = priorStep;
                DestroyRigImmediate(rig);
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(room);
                foreach (var mesh in meshes) Object.DestroyImmediate(mesh);
            }
        }

        static GameObject CreateXrOrigin(out XROrigin origin)
        {
            GameObject rigObject = new("Test XR Origin");
            rigObject.SetActive(false);

            GameObject cameraOffset = new("Camera Offset");
            cameraOffset.transform.SetParent(rigObject.transform, false);

            GameObject cameraObject = new("Main Camera");
            cameraObject.transform.SetParent(cameraOffset.transform, false);
            Camera camera = cameraObject.AddComponent<Camera>();

            origin = rigObject.AddComponent<XROrigin>();
            origin.CameraFloorOffsetObject = cameraOffset;
            origin.Camera = camera;
            rigObject.SetActive(true);

            return rigObject;
        }

        static void ConfigureXriLocomotionStack(
            GameObject rigObject,
            XROrigin origin,
            out XRBodyTransformer bodyTransformer,
            out LocomotionMediator mediator,
            out TeleportationProvider teleport,
            out ContinuousMoveProvider continuousMove,
            out SnapTurnProvider snapTurn)
        {
            CharacterController characterController = rigObject.GetComponent<CharacterController>();

            if (characterController == null)
                characterController = rigObject.AddComponent<CharacterController>();

            BlockiverseInputRig.ConfigureCharacterController(characterController);

            bodyTransformer = rigObject.AddComponent<XRBodyTransformer>();
            bodyTransformer.xrOrigin = origin;

            mediator = rigObject.AddComponent<LocomotionMediator>();
            mediator.xrOrigin = origin;

            teleport = rigObject.AddComponent<TeleportationProvider>();
            teleport.mediator = mediator;
            teleport.delayTime = 0.0f;

            continuousMove = rigObject.AddComponent<ContinuousMoveProvider>();
            continuousMove.mediator = mediator;
            continuousMove.forwardSource = origin.Camera.transform;
            continuousMove.enableStrafe = true;
            continuousMove.enableFly = false;
            continuousMove.leftHandMoveInput = CreateUnusedVector2Reader("Left Hand Move");
            continuousMove.rightHandMoveInput = CreateUnusedVector2Reader("Right Hand Move");

            snapTurn = rigObject.AddComponent<SnapTurnProvider>();
            snapTurn.mediator = mediator;
            snapTurn.enableTurnLeftRight = true;
            snapTurn.enableTurnAround = true;
            snapTurn.delayTime = 0.0f;
            snapTurn.leftHandTurnInput = CreateUnusedVector2Reader("Left Hand Snap Turn");
            snapTurn.rightHandTurnInput = CreateUnusedVector2Reader("Right Hand Snap Turn");
        }

        static void DestroyRigImmediate(GameObject rigObject)
        {
            if (rigObject == null)
                return;

            foreach (TrackedPoseDriver driver in rigObject.GetComponentsInChildren<TrackedPoseDriver>(true))
                driver.enabled = false;

            Object.DestroyImmediate(rigObject);
        }

        static XRInputValueReader<Vector2> CreateManualVector2Reader(string name, Vector2 value)
        {
            return new XRInputValueReader<Vector2>(name, XRInputValueReader.InputSourceMode.ManualValue)
            {
                manualValue = value
            };
        }

        static XRInputValueReader<Vector2> CreateUnusedVector2Reader(string name)
        {
            return new XRInputValueReader<Vector2>(name, XRInputValueReader.InputSourceMode.Unused);
        }

        [UnityTearDown]
        public IEnumerator CleanupTrackedPoseDriversAfterTest()
        {
            yield return BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
        }
    }

    public sealed class BlockiverseInputRigActionPlayModeTests : BlockiverseInputPlayModeFixture
    {
        [System.Serializable]
        struct MotionSample
        {
            public Vector3 origin;
            public float yaw, dt, degreesPerSecond, walkStick, turnStick;
            public bool single, eligible, triggerHeld, teleportHeld, arcVisible;
            public int tracking;
        }

        void RecordMotion(string stage, BlockiverseInputRig rig, Gamepad pad,
            XRController controller = null, XRRayInteractor arc = null)
        {
            var sample = new MotionSample
            {
                origin = rig.transform.position,
                yaw = rig.transform.eulerAngles.y,
                dt = Time.deltaTime,
                degreesPerSecond = rig.ComfortSettings.ContinuousTurnSpeed,
                walkStick = pad.leftStick.ReadValue().y,
                turnStick = pad.rightStick.ReadValue().x,
                single = rig.SingleControllerEnabled,
                eligible = rig.CanUseHand(rig.ActiveMoveHand),
                triggerHeld = pad.leftTrigger.isPressed,
                teleportHeld = pad.leftShoulder.isPressed,
                arcVisible = arc != null && arc.isActiveAndEnabled,
                tracking = controller != null ? controller.trackingState.ReadValue() : -1
            };
            RecordInput("locomotion", stage, $"{JsonUtility.ToJson(sample)}");
        }

        [DefaultExecutionOrder(32000)]
        sealed class SeatFrameProbe : MonoBehaviour
        {
            public System.Action Sample;
            void LateUpdate() => Sample?.Invoke();
        }

        [System.Serializable]
        struct SeatSample
        {
            public Vector3 eye, origin;
            public float trackedHeight, capsuleHeight, rotationDelta, move;
            public bool realHeight, bench, stick, claimed;
        }

        [UnityTest]
        public IEnumerator SeatExitsPlaceTheStandingBodyBesideFurnitureInOneFrameAndConsumeTheGesture()
        {
            var root = CreateXrOrigin(out var origin);
            var actions = CreateTestActions();
            var pad = InputSystem.AddDevice<Gamepad>();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var home = new GameObject("Seat exit fixture");
            home.SetActive(false);
            try
            {
                floor.layer = BlockiverseProject.InteractionLayerIndex;
                floor.transform.localScale = new Vector3(16, 1, 16);
                floor.transform.position = new Vector3(8, 2.5f, 8);
                Physics.SyncTransforms();
                home.AddComponent<WorldTimeClock>();
                var world = home.AddComponent<CreativeWorldManager>();
                var generation = new WorldGenerationSettings(16, 8, 16, 4, 6401, 3);
                world.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, generation,
                    new FlatBuilderPreset(BlockRegistry.Default, generation).Generate(), CreativeWorldGenerationPreset.FlatCreative));
                world.SetGameMode(WorldGameMode.Survival);
                var seat = new BlockPosition(5, 3, 6);
                var chunk = root.AddComponent<MultiplayerChunkAuthoritySync>();
                chunk.Configure(null, world);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, chunk, world);
                var settings = root.AddComponent<BlockiverseComfortSettings>();
                settings.LocomotionMode = BlockiverseLocomotionMode.Glide;
                settings.SingleControllerEnabled = false;
                var rig = root.AddComponent<BlockiverseInputRig>();
                rig.Configure(actions);
                rig.RepairRuntimeTracking();
                var eye = origin.Camera.transform;
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                root.transform.position = new Vector3(5.35f, 3f, 5.5f);
                eye.localPosition = new Vector3(.15f, 1.1f, 0f);
                sync.ConfigureLocalTrackedHead(eye);
                var seats = home.AddComponent<CreativeInteractionController>();
                seats.Configure(world.World, BlockRegistry.Default, null, null, null);
                root.AddComponent<BlockiverseCreativeInputBridge>().Configure(rig, null, seats, sync);
                var probe = root.AddComponent<SeatFrameProbe>();
                BlockiverseRuntimeState.SetRouterState(false, true);
                yield return null;
                yield return null;
                // Start repairs and re-enables pose drivers. Take control
                // afterwards so a missing HMD cannot restore its startup pose.
                rig.HeadPoseDriver.enabled = false;
                foreach (float tracked in new[] { .8f, 1.1f, 1.7f, 2.1f })
                foreach (bool real in new[] { false, true })
                foreach (bool bench in new[] { false, true })
                foreach (bool stick in new[] { false, true })
                {
                    world.World.SetBlock(seat, bench ? BlockRegistry.Bench : BlockRegistry.Stool);
                    eye.localPosition = new Vector3(.15f, tracked, 0f);
                    settings.RealPlayerHeightEnabled = real;
                    var reset = root.GetComponent<BlockiverseHeightReset>();
                    reset.ResetHeight();
                    reset.UpdateStance(true, false, false, 1f);
                    var rotation = eye.rotation;
                    float height = real ? tracked : BlockiverseComfortSettings.FixedStandingEyeHeight;
                    float low = float.MaxValue;
                    int lateSamples = 0;
                    void Record(string stage)
                    {
                        low = Mathf.Min(low, eye.position.y);
                        var sample = new SeatSample
                        {
                            eye = eye.position, origin = root.transform.position,
                            trackedHeight = tracked, capsuleHeight = rig.CharacterController.height,
                            rotationDelta = Quaternion.Angle(eye.rotation, rotation), move = rig.MoveInputMagnitude,
                            realHeight = real, bench = bench, stick = stick, claimed = sync.LocalSeat.HasValue
                        };
                        RecordInput("seat", stage, $"{JsonUtility.ToJson(sample)}");
                    }
                    Assert.That(sync.TrySubmitUse(seat, default, out _).Accepted, Is.True);
                    yield return null;
                    Assert.That(rig.CrouchActive, Is.True);
                    Assert.That(eye.position.z, Is.EqualTo(6.5f).Within(.01f));
                    float lowerEndpoint = Mathf.Min(eye.position.y, 3f + height);
                    Record("seated");
                    probe.Sample = () => { Record("late"); lateSamples++; };
                    if (stick) Set(pad.leftStick, Vector2.up);
                    else Press(pad.buttonNorth);
                    for (int frame = 0; frame < 4; frame++)
                    {
                        yield return null;
                        Record("held");
                        Assert.That(eye.localPosition.y, Is.EqualTo(tracked).Within(.001f),
                            "The synthetic head must maintain its supplied floor-relative pose.");
                        Assert.That(sync.LocalSeat, Is.Null);
                        Assert.That(rig.CrouchActive, Is.False);
                        Assert.That(rig.MoveInputMagnitude, Is.Zero);
                        Assert.That(eye.position.x, Is.EqualTo(5.5f).Within(.02f));
                        Assert.That(eye.position.z, Is.EqualTo(5.5f).Within(.02f));
                        Assert.That(eye.position.y, Is.EqualTo(3f + height).Within(.04f), $"frame {frame}");
                        Assert.That(rig.CharacterController.height, Is.EqualTo(real ? tracked : PlayerCapsule.StandingHeight).Within(.02f));
                        Assert.That(Quaternion.Angle(eye.rotation, rotation), Is.LessThan(.01f));
                    }
                    if (stick) Set(pad.leftStick, Vector2.zero);
                    else Release(pad.buttonNorth);
                    yield return null;
                    probe.Sample = null;
                    Record("released");
                    Assert.That(lateSamples, Is.GreaterThanOrEqualTo(4));
                    Assert.That(low, Is.GreaterThanOrEqualTo(lowerEndpoint - .04f), "LateUpdate dipped below both endpoints.");
                    Assert.That(eye.position.y, Is.EqualTo(3f + height).Within(.04f));
                    Assert.That(eye.position.z, Is.EqualTo(5.5f).Within(.02f));
                    Assert.That(rig.MoveInputMagnitude, Is.Zero);
                }

                // A known table changes the entry heading once. Subsequent head
                // motion must remain independent, even when the stool is held.
                world.World.SetBlock(new BlockPosition(6, 3, 6), BlockRegistry.Table);
                Assert.That(sync.TrySubmitUse(seat, default, out _).Accepted, Is.True);
                yield return null;
                Assert.That(Vector3.Angle(Vector3.ProjectOnPlane(eye.forward, Vector3.up), Vector3.right),
                    Is.LessThan(.1f), "Face the adjacent table on entry.");
                eye.localRotation = Quaternion.Euler(0f, 30f, 0f);
                var lookingAway = eye.rotation;
                yield return null;
                Assert.That(Quaternion.Angle(eye.rotation, lookingAway), Is.LessThan(.01f));
            }
            finally
            {
                DestroyRigImmediate(root);
                Object.DestroyImmediate(actions);
                Object.DestroyImmediate(home);
                Object.DestroyImmediate(floor);
            }
        }

        [UnityTest]
        public IEnumerator ConfiguredInputActionsDriveLocomotionAndMenuToggle()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            InputActionAsset actions = CreateTestActions();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();

            try
            {
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.SnapAmount = TurnAmount.Medium;

                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out XRBodyTransformer bodyTransformer,
                    out LocomotionMediator mediator,
                    out TeleportationProvider teleport,
                    out ContinuousMoveProvider continuousMove,
                    out SnapTurnProvider snapTurn);

                var heightReset = rigObject.AddComponent<BlockiverseHeightReset>();
                heightReset.Configure(origin, settings);

                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                inputRig.Configure(actions);
                inputRig.ConfigureLocomotion(teleport, snapTurn, heightReset, continuousMove, mediator, bodyTransformer, settings);

                // The tail of this test is about MenuPressed edges, not about a menu: one press
                // toggles once, holding does not re-toggle, and release-then-press toggles back.
                // A plain flag is the whole contract; it used to be the uGUI comfort menu's
                // ToggleVisible, which pinned an input test to a menu backend.
                bool menuVisible = false;
                inputRig.MenuPressed.AddListener(() => menuVisible = !menuVisible);

                Set(gamepad.rightStick, Vector2.right);
                yield return null;
                yield return null;
                Assert.That(Mathf.DeltaAngle(origin.transform.eulerAngles.y, 45.0f), Is.EqualTo(0.0f).Within(0.1f));

                Set(gamepad.rightStick, Vector2.zero);
                yield return null;
                yield return null;

                // Teleport is now native target-based (held Teleport Mode enables the teleport ray,
                // which selects a TeleportationArea). Holding the mode alone must not move the rig.
                Vector3 positionBeforeTeleportMode = origin.transform.position;
                Press(gamepad.leftShoulder);
                yield return null;
                Vector3 teleportModeDelta = origin.transform.position - positionBeforeTeleportMode;
                Assert.That(Vector3.ProjectOnPlane(teleportModeDelta, origin.transform.up).magnitude, Is.LessThan(0.01f));
                Release(gamepad.leftShoulder);
                yield return null;

                Assert.That(menuVisible, Is.False);
                Press(gamepad.startButton);
                yield return null;
                Assert.That(menuVisible, Is.True);

                yield return null;
                Assert.That(menuVisible, Is.True);

                Release(gamepad.startButton);
                yield return null;
                Press(gamepad.startButton);
                yield return null;
                Assert.That(menuVisible, Is.False);
            }
            finally
            {
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator MoveActionDrivesContinuousLocomotion()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            InputActionAsset actions = CreateTestActions();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            GameObject floor = null;

            try
            {
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.LocomotionMode = BlockiverseLocomotionMode.Glide;

                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out XRBodyTransformer bodyTransformer,
                    out LocomotionMediator mediator,
                    out TeleportationProvider teleport,
                    out ContinuousMoveProvider continuousMove,
                    out SnapTurnProvider snapTurn);

                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                inputRig.Configure(actions);
                inputRig.ConfigureLocomotion(teleport, snapTurn, null, continuousMove, mediator, bodyTransformer, settings);

                // Ground the rig: the rig auto-adds a GravityProvider, and without a floor
                // the origin falls during the measured frame — XRI 3.5's in-air control
                // damping then dilutes the horizontal move direction below the threshold.
                floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "Move Test Floor";
                floor.layer = BlockiverseProject.InteractionLayerIndex;
                floor.transform.localScale = new Vector3(20.0f, 1.0f, 20.0f);
                floor.transform.position = new Vector3(0.0f, -0.5f, 0.0f);

                yield return null;

                Vector3 expectedMoveDirection = Vector3.ProjectOnPlane(origin.Camera.transform.forward, origin.transform.up).normalized;
                Set(gamepad.leftStick, new Vector2(0.0f, 1.0f));

                // Measure the second frame only (sibling-test pattern): the first frame
                // after input absorbs gravity snap-down/CharacterController settling from
                // scene state leaked by earlier tests in the same play session.
                yield return null;
                Vector3 positionAfterFirstFrame = origin.transform.position;
                yield return null;

                Vector3 movement = origin.transform.position - positionAfterFirstFrame;
                Assert.That(movement.magnitude, Is.GreaterThan(0.0f));
                Assert.That(Vector3.Dot(movement.normalized, expectedMoveDirection), Is.GreaterThan(0.95f));

                Set(gamepad.leftStick, Vector2.zero);
                yield return null;
            }
            finally
            {
                if (floor != null)
                    Object.DestroyImmediate(floor);
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator CentreRearmsStepsAndTurnsAndAListOnlyScrolls()
        {
            // A step uses real ground and clearance queries. Do not inherit
            // collision geometry from the previous multiplayer scene.
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            var player = CreateXrOrigin(out var origin);
            origin.Camera.transform.localPosition = Vector3.up * 1.7f;
            var actions = CreateTestActions();
            var pad = InputSystem.AddDevice<Gamepad>();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = BlockiverseProject.InteractionLayerIndex;
            floor.transform.localScale = new Vector3(20, 1, 20);
            floor.transform.position = Vector3.down * .5f;
            try
            {
                var comfort = player.AddComponent<BlockiverseComfortSettings>();
                comfort.LocomotionMode = BlockiverseLocomotionMode.Teleport;
                comfort.SnapAmount = TurnAmount.Medium;
                ConfigureXriLocomotionStack(player, origin, out var transformer, out var mediator,
                    out var teleport, out var move, out var turn);
                var rig = player.AddComponent<BlockiverseInputRig>();
                rig.Configure(actions);
                rig.ConfigureLocomotion(teleport, turn, null, move, mediator, transformer, comfort);
                BlockiverseRuntimeState.SetRouterState(false, true);
                yield return null;
                yield return null;
                Assert.That(rig.GravityProvider.isGrounded, Is.True);
                Assert.That(rig.JumpProvider.enabled, Is.True, "Jump is available on land in Teleport.");
                var start = origin.transform.position;
                Assert.That(VoxelTeleportationArea.TryStep(rig.CharacterController, Vector2.right, null, out var landing),
                    Is.True, "The test floor must provide a clear destination.");
                Assert.That(landing.x - start.x, Is.EqualTo(.8f).Within(.02f));
                Set(pad.leftStick, Vector2.right);
                for (int i = 0; i < 6; ++i) yield return null;
                Assert.That(origin.transform.position.x - start.x, Is.EqualTo(.8f).Within(.02f));
                Set(pad.leftStick, Vector2.down);
                yield return null;
                yield return null;
                Assert.That(origin.transform.position.z - start.z, Is.EqualTo(0f).Within(.02f));
                Set(pad.leftStick, Vector2.zero);
                yield return null;
                Set(pad.leftStick, Vector2.down);
                for (int i = 0; i < 4; ++i) yield return null;
                Assert.That(origin.transform.position.z - start.z, Is.EqualTo(-.8f).Within(.02f));
                rig.ScrollOwnsStick = true;
                Set(pad.rightStick, Vector2.left);
                yield return null;
                rig.ScrollOwnsStick = false;
                yield return null;
                yield return null;
                Assert.That(Mathf.DeltaAngle(origin.transform.eulerAngles.y, 0), Is.EqualTo(0f).Within(.1f));
                Set(pad.rightStick, Vector2.zero);
                yield return null;
                Set(pad.rightStick, Vector2.down);
                for (int i = 0; i < 6; ++i) yield return null;
                Assert.That(Mathf.DeltaAngle(origin.transform.eulerAngles.y, 180f), Is.EqualTo(0f).Within(.1f));
            }
            finally
            {
                Object.DestroyImmediate(floor);
                DestroyRigImmediate(player);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator SwapSticksExchangesMoveTurnAndFaceButtonsWhileKeepingBothHandsUsable()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            InputActionAsset actions = CreateTestActions();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = BlockiverseProject.InteractionLayerIndex;
            floor.transform.localScale = new Vector3(20, 1, 20);
            floor.transform.position = Vector3.down * .5f;
            origin.Camera.transform.localPosition = Vector3.up * 1.7f;

            try
            {
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.SwapSticks = true;
                settings.LocomotionMode = BlockiverseLocomotionMode.Glide;
                settings.SnapAmount = TurnAmount.Medium;

                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out XRBodyTransformer bodyTransformer,
                    out LocomotionMediator mediator,
                    out TeleportationProvider teleport,
                    out ContinuousMoveProvider continuousMove,
                    out SnapTurnProvider snapTurn);

                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                inputRig.Configure(actions);
                inputRig.ConfigureLocomotion(teleport, snapTurn, null, continuousMove, mediator, bodyTransformer, settings);
                // Sprint/crouch input is gated behind the menu router's world-input grant
                // since the M8.5 menu gate; simulate an active world session.
                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);

                yield return null;
                Assert.That(inputRig.ActiveMoveHand, Is.EqualTo(BlockiverseControllerRole.Right));
                Assert.That(inputRig.ActiveTurnHand, Is.EqualTo(BlockiverseControllerRole.Left));
                Assert.That(inputRig.CanUseHand(BlockiverseControllerRole.Left) &&
                    inputRig.CanUseHand(BlockiverseControllerRole.Right), Is.True);

                InputAction leftPrimary = actions
                    .FindActionMap(BlockiverseInputActionNames.LeftHandMap)
                    .FindAction(BlockiverseInputActionNames.PrimaryButton);
                Assert.That(inputRig.ResolveJumpActionForCurrentControls(), Is.SameAs(leftPrimary));
                Press(gamepad.buttonWest);
                yield return null;
                Assert.That(inputRig.JumpProvider.jumpInput.ReadIsPerformed(), Is.True);
                Release(gamepad.buttonWest);

                Vector3 startPosition = origin.transform.position;
                Set(gamepad.rightStick, new Vector2(0.0f, 1.0f));
                yield return null;

                Assert.That((origin.transform.position - startPosition).magnitude, Is.GreaterThan(0.0f));

                Press(gamepad.rightStickButton);
                yield return null;
                Assert.That(inputRig.SprintActive, Is.True);
                Release(gamepad.rightStickButton);
                yield return null;
                Assert.That(inputRig.SprintActive, Is.True);
                Set(gamepad.rightStick, Vector2.zero);
                yield return null;
                Assert.That(inputRig.SprintActive, Is.False);

                float deadline = Time.unscaledTime + 3;
                // At high Editor frame rates XRI's ground probe can still reach
                // the floor on takeoff. Wait for the jump and the return to land
                // before testing the two separate grounded crouch presses.
                while ((inputRig.JumpProvider.isJumping || !inputRig.GravityProvider.isGrounded) &&
                       Time.unscaledTime < deadline)
                    yield return null;
                Assert.That(inputRig.JumpProvider.isJumping, Is.False, "Jump must finish before crouching.");
                Assert.That(inputRig.GravityProvider.isGrounded, Is.True, "Crouch needs ground.");
                Press(gamepad.selectButton);
                yield return null;
                Assert.That(inputRig.CrouchActive, Is.True);
                Release(gamepad.selectButton);
                yield return null;
                Assert.That(inputRig.CrouchActive, Is.True);
                Press(gamepad.selectButton);
                yield return null;
                Assert.That(inputRig.CrouchActive, Is.False);
                Release(gamepad.selectButton);

                Set(gamepad.leftStick, Vector2.right);
                yield return null;
                yield return null;

                Assert.That(Mathf.DeltaAngle(origin.transform.eulerAngles.y, 45.0f), Is.EqualTo(0.0f).Within(0.1f));

                Set(gamepad.leftStick, Vector2.zero);
                yield return null;

                // Both shoulders share one button bitfield. Queue a single state
                // so neither partial event can overwrite its neighbour.
                InputSystem.QueueStateEvent(gamepad, new GamepadState()
                    .WithButton(GamepadButton.LeftShoulder).WithButton(GamepadButton.RightShoulder));
                InputSystem.Update();
                yield return null;
                Assert.That(gamepad.leftShoulder.isPressed && gamepad.rightShoulder.isPressed, Is.True);
                Assert.That(inputRig.TakeHeld(BlockiverseControllerRole.Left), Is.True);
                Assert.That(inputRig.TakeHeld(BlockiverseControllerRole.Right), Is.True);
                InputSystem.QueueStateEvent(gamepad, new GamepadState());
                InputSystem.Update();
                yield return null;
                Press(gamepad.leftStickButton);
                yield return null;
                Assert.That(inputRig.WristClick, Is.False);
                Release(gamepad.leftStickButton);
                yield return null;
            }
            finally
            {
                Object.DestroyImmediate(floor);
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator OneLeftControllerCanMoveTurnAndAccessEveryShortcut() =>
            ExerciseSingleController(BlockiverseControllerRole.Left);

        [UnityTest]
        public IEnumerator OneRightControllerCanMoveTurnAndAccessEveryShortcut() =>
            ExerciseSingleController(BlockiverseControllerRole.Right);

        IEnumerator ExerciseSingleController(BlockiverseControllerRole hand)
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            InputActionAsset actions = CreateTestActions();
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            bool left = hand == BlockiverseControllerRole.Left;
            var grip = left ? pad.leftShoulder : pad.rightShoulder;
            var primary = left ? pad.buttonWest : pad.buttonNorth;
            var secondary = left ? pad.selectButton : pad.buttonEast;
            var click = left ? pad.leftStickButton : pad.rightStickButton;
            var stick = left ? pad.leftStick : pad.rightStick;
            var otherStick = left ? pad.rightStick : pad.leftStick;
            var otherGrip = left ? pad.rightShoulder : pad.leftShoulder;
            var trigger = left ? pad.leftTrigger : pad.rightTrigger;
            var otherTrigger = left ? pad.rightTrigger : pad.leftTrigger;
            try
            {
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.SingleControllerEnabled = true;
                settings.SingleControllerHand = hand;
                settings.SnapAmount = TurnAmount.Medium;
                settings.LocomotionMode = BlockiverseLocomotionMode.Glide;
                ConfigureXriLocomotionStack(rigObject, origin, out var transformer, out var mediator,
                    out var teleport, out var move, out var turn);
                var rig = rigObject.AddComponent<BlockiverseInputRig>();
                rig.Configure(actions);
                rig.ConfigureLocomotion(teleport, turn, null, move, mediator, transformer, settings);
                BlockiverseRuntimeState.SetRouterState(false, true);
                int menu = 0, cycle = 0;
                rig.MenuPressed.AddListener(() => menu++);
                rig.HotbarNextPressed.AddListener(() => cycle++);
                rig.HotbarPreviousPressed.AddListener(() => cycle--);
                yield return null;
                Assert.That(rig.ActiveMoveHand, Is.EqualTo(hand));
                Assert.That(rig.ActingHand, Is.EqualTo(hand));
                Assert.That(rig.ActiveTurnHand, Is.EqualTo(hand));
                Assert.That(rig.AllowsTeleport(hand), Is.False, "Neutral is not a move push.");
                Assert.That(rig.AllowsTeleport(left ? BlockiverseControllerRole.Right : BlockiverseControllerRole.Left), Is.False);
                // The fixture queues deltas. Two packed button edits in the same frame can
                // restore the old bit on the second edit, so advance between button changes.
                Press(otherGrip);
                Press(otherTrigger);
                Set(otherStick, Vector2.up);
                yield return null;
                Assert.That(rig.IsUiPressHeld, Is.False, "An unused controller cannot block the journal");
                Assert.That(rig.TakeHeld(ControllerScheme.Opposite(hand)), Is.False);
                Assert.That(rig.MoveInput, Is.EqualTo(Vector2.zero));
                Release(otherGrip);
                yield return null;
                Release(otherTrigger);
                Set(otherStick, Vector2.zero);

                Set(stick, Vector2.up);
                Press(click);
                yield return null;
                Assert.That(rig.MoveInput.y, Is.GreaterThan(0.9f));
                Assert.That(rig.SprintActive, Is.True);
                Assert.That(rig.WristClick, Is.False);
                Assert.That(menu, Is.Zero);
                Release(click);
                Set(stick, Vector2.zero);
                Press(primary);
                yield return null;
                Assert.That(rig.JumpProvider.jumpInput.ReadIsPerformed(), Is.True);
                Assert.That(rig.ResolveJumpActionForCurrentControls().IsPressed(), Is.True);
                Release(primary);
                yield return null;
                Assert.That(rig.JumpProvider.jumpInput.ReadIsPerformed(), Is.False);
                Press(secondary);
                yield return null;
                Assert.That(rig.CrouchHeldRaw, Is.True);
                Release(secondary);
                yield return null;
                Press(trigger);
                yield return null;
                Assert.That(rig.IsUiPressHeld, Is.True);
                Release(trigger);
                yield return null;
                Assert.That(rig.IsUiPressHeld, Is.False);
                Press(grip);
                yield return null;
                Assert.That(rig.TakeHeld(hand), Is.True);

                Set(stick, Vector2.right);
                yield return null;
                yield return null;
                Assert.That(Mathf.DeltaAngle(origin.transform.eulerAngles.y, 45f), Is.EqualTo(0f).Within(0.1f));
                Assert.That(rig.MoveInput, Is.EqualTo(Vector2.zero));
                Set(stick, Vector2.zero);
                yield return null;
                Set(stick, Vector2.up);
                yield return null;
                Assert.That(rig.MoveInput.y, Is.GreaterThan(.9f), "Grip cannot remap the stick.");
                Assert.That(cycle, Is.Zero);
                Release(grip);
                Set(stick, new Vector2(.98f, .1f));
                yield return null;
                Assert.That(rig.MoveInput.x, Is.Zero);
                Assert.That(rig.SprintActive, Is.False);
                Assert.That(rig.MoveInput.y, Is.GreaterThan(.05f), "Move intent is locked until centre.");
                Assert.That(rig.AllowsTeleport(hand), Is.False, "Walking cannot roll into an arc.");
                Set(stick, Vector2.zero);
                yield return null;
                Press(click);
                yield return null;
                Assert.That(rig.WristClick, Is.True);
                Assert.That(menu, Is.Zero);
                Release(click);
                yield return null;
                settings.SingleControllerEnabled = false;
                yield return null;
                Assert.That(rig.ActiveMoveHand, Is.EqualTo(BlockiverseControllerRole.Left));
                Assert.That(move.leftHandMoveInput.inputActionReference, Is.Not.Null);
            }
            finally
            {
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator DeferredFeedbackKeepsTheOriginatingHandAndExpiresOnInterruption()
        {
            var root = CreateXrOrigin(out _);
            try
            {
                BlockiverseRuntimeState.SetRouterState(false, true);
                var rig = root.AddComponent<BlockiverseInputRig>();
                var settings = root.AddComponent<BlockiverseFeedbackSettings>();
                settings.HapticIntensity = .5f;
                var impulses = new List<BlockiverseControllerRole>();
                var completion = BlockiverseHapticPattern.BlockBreak.Scale(settings.HapticIntensity);
                foreach (var hand in new[] { BlockiverseControllerRole.Left, BlockiverseControllerRole.Right })
                {
                    var child = new GameObject(hand.ToString());
                    child.transform.SetParent(root.transform, false);
                    var haptic = child.AddComponent<BlockiverseControllerHaptics>();
                    haptic.Configure(hand);
                    haptic.ImpulseRequested += pattern =>
                    {
                        if (Mathf.Approximately(pattern.Amplitude, completion.Amplitude) &&
                            Mathf.Approximately(pattern.DurationSeconds, completion.DurationSeconds))
                            impulses.Add(hand);
                    };
                }
                var ui = root.AddComponent<BlockiverseInteractionHaptics>();
                ui.ConfigureFeedbackSettings(settings);
                yield return null;
                InvokePrivate(rig, "ResolveControllerHaptics");
                rig.SetPreviewHand(BlockiverseControllerRole.Right);
                InvokePrivate(ui, "RememberEdit", 1u);
                rig.SetPreviewHand(BlockiverseControllerRole.Left);
                InvokePrivate(ui, "RememberEdit", 2u);
                ui.PlayUiClick();
                var broken = new Blockiverse.Voxel.BlockChange(default, Blockiverse.Voxel.BlockRegistry.LooseLoam,
                    Blockiverse.Voxel.BlockRegistry.Air);
                InvokePrivate(ui, "OnEditFeedback", 2u, true, broken);
                InvokePrivate(ui, "OnEditFeedback", 1u, true, broken);
                InvokePrivate(ui, "OnEditFeedback", 1u, true, broken);
                InvokePrivate(ui, "RememberEdit", 3u);
                InvokePrivate(ui, "OnEditFeedback", 3u, false, broken);
                InvokePrivate(ui, "RememberEdit", 4u);
                rig.SetSessionAvailability(true, false, true);
                rig.SetSessionAvailability(true, true, true);
                yield return null;
                yield return null;
                Assert.That(rig.InputSuspended, Is.False);
                InvokePrivate(ui, "OnEditFeedback", 4u, true, broken);
                Assert.That(impulses, Is.EqualTo(new[] { BlockiverseControllerRole.Left, BlockiverseControllerRole.Right }));
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                DestroyRigImmediate(root);
            }
        }

        [UnityTest]
        public IEnumerator DelayedCraftAndRepairFeedbackFollowTheSubmittingTrackedHand()
        {
            var root = CreateXrOrigin(out _);
            var actions = CreateTestActions();
            var pad = InputSystem.AddDevice<Gamepad>();
            var left = InputSystem.AddDevice<XRController>();
            var right = InputSystem.AddDevice<XRController>();
            try
            {
                InputSystem.SetDeviceUsage(left, CommonUsages.LeftHand);
                InputSystem.SetDeviceUsage(right, CommonUsages.RightHand);
                BlockiverseRuntimeState.SetRouterState(false, false);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.enabled = false;
                var impulses = new List<(BlockiverseControllerRole, BlockiverseHapticPattern)>();
                foreach (var hand in new[] { BlockiverseControllerRole.Left, BlockiverseControllerRole.Right })
                {
                    var child = new GameObject(hand.ToString());
                    child.transform.SetParent(root.transform, false);
                    child.AddComponent<BlockiverseControllerAnchor>().Configure(hand);
                    var haptic = child.AddComponent<BlockiverseControllerHaptics>();
                    haptic.Configure(hand);
                    haptic.ImpulseRequested += pattern => impulses.Add((hand, pattern));
                }

                var rig = root.AddComponent<BlockiverseInputRig>();
                rig.Configure(actions);
                var ui = root.AddComponent<BlockiverseInteractionHaptics>();
                sync.CommandFeedback += (result, _) => ui.PlayCraftResult(result.Accepted);
                Press(left.isTracked);
                Press(right.isTracked);
                Set(left.trackingState, 3);
                Set(right.trackingState, 3);
                yield return null;
                yield return null;

                Press(pad.leftTrigger);
                yield return null;
                Assert.That(rig.UiFeedbackHand, Is.EqualTo(BlockiverseControllerRole.Left));
                InvokePrivate(ui, "RememberCommand", 1u, SurvivalCommandKind.CraftRecipe);
                InvokePrivate(ui, "RememberCommand", 3u, SurvivalCommandKind.CraftRecipe);
                Release(pad.leftTrigger);
                Press(pad.rightTrigger);
                yield return null;
                Assert.That(rig.UiFeedbackHand, Is.EqualTo(BlockiverseControllerRole.Right));
                InvokePrivate(ui, "RememberCommand", 2u, SurvivalCommandKind.RepairTool);
                Release(pad.rightTrigger);
                yield return null;
                impulses.Clear();
                void Reply(SurvivalCommandResult result) =>
                    InvokePrivate(sync, "RaiseCommandFeedback", result, default(Blockiverse.Voxel.BlockPosition));
                Reply(SurvivalCommandResult.Reject(SurvivalCommandKind.RepairTool,
                    SurvivalCommandFailureReason.RepairRejected, 2));
                Reply(SurvivalCommandResult.Accept(SurvivalCommandKind.CraftRecipe, 1));
                Assert.That(sync.FeedbackRequestId, Is.Zero);
                Set(left.trackingState, 2);
                yield return null;
                Set(left.trackingState, 3);
                yield return null;
                Assert.That(rig.CanUseHand(BlockiverseControllerRole.Left), Is.True);
                Reply(SurvivalCommandResult.Accept(SurvivalCommandKind.CraftRecipe, 3));
                ui.PlayUiTick();
                Assert.That(impulses, Is.EqualTo(new[]
                {
                    (BlockiverseControllerRole.Right, BlockiverseHapticPattern.CraftFail),
                    (BlockiverseControllerRole.Left, BlockiverseHapticPattern.CraftSuccess),
                    (BlockiverseControllerRole.Right, BlockiverseHapticPattern.UiTick)
                }));
            }
            finally
            {
                DestroyRigImmediate(root);
                Object.DestroyImmediate(actions);
                InputSystem.RemoveDevice(pad);
                InputSystem.RemoveDevice(left);
                InputSystem.RemoveDevice(right);
                BlockiverseRuntimeState.Reset();
            }
        }

        [UnityTest]
        public IEnumerator ToolkitContactCoalescesCrossingsAndPrioritizesOneActivationOnTheCorrectHand()
        {
            GameObject root = CreateXrOrigin(out _);
            var actions = CreateTestActions();
            try
            {
                var settings = root.AddComponent<BlockiverseFeedbackSettings>();
                settings.HapticIntensity = 1;
                var recorded = new List<(BlockiverseControllerRole, BlockiverseHapticPattern)>();
                foreach (var hand in new[] { BlockiverseControllerRole.Left, BlockiverseControllerRole.Right })
                {
                    var child = new GameObject(hand.ToString());
                    child.transform.SetParent(root.transform, false);
                    var driver = child.AddComponent<BlockiverseControllerHaptics>();
                    driver.Configure(hand);
                    driver.ImpulseRequested += pattern => recorded.Add((hand, pattern));
                }
                var rig = root.AddComponent<BlockiverseInputRig>();
                rig.Configure(actions);
                var ui = root.AddComponent<BlockiverseInteractionHaptics>();
                BlockiverseRuntimeState.SetRouterState(false, false);
                yield return null;
                foreach (var hand in new[] { BlockiverseControllerRole.Left, BlockiverseControllerRole.Right })
                {
#if UNITY_EDITOR
                    rig.SetPreviewHand(hand);
#endif
                    recorded.Clear();
                    ui.QueueUiContact(false);
                    ui.QueueUiContact(false);
                    yield return null;
                    yield return null;
                    yield return null;
                    Assert.That(recorded, Is.EqualTo(new[] { (hand, BlockiverseHapticPattern.UiTick) }));
                    recorded.Clear();
                    ui.QueueUiContact(false);
                    ui.QueueUiContact(true);
                    ui.PlayUiClick();
                    ui.PlayUiClick();
                    ui.QueueUiContact(false);
                    yield return null;
                    Assert.That(recorded, Is.EqualTo(new[] { (hand, BlockiverseHapticPattern.UiClick) }));
                    recorded.Clear();
                    settings.HapticIntensity = 0;
                    ui.QueueUiContact(false);
                    yield return null;
                    ui.QueueUiContact(true);
                    yield return null;
                    Assert.That(recorded, Is.Empty);
                    settings.HapticIntensity = 1;
                }
                ui.QueueUiContact(false);
                rig.SetSessionAvailability(false, true, true);
                yield return null;
                Assert.That(recorded, Is.Empty, "Cancelled generation");
            }
            finally
            {
                DestroyRigImmediate(root);
                Object.DestroyImmediate(actions);
                BlockiverseRuntimeState.Reset();
            }
        }

        [UnityTest]
        public IEnumerator TeleportSnapAndUiRespectOneHapticIntensityAndOnlyTheChosenController()
        {
            // Previous network tests may leave a live Boot rig and its locomotion
            // mediator in the scene. This test must own the one active XR Origin.
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            InputActionAsset actions = CreateTestActions();
            try
            {
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.LocomotionMode = BlockiverseLocomotionMode.Teleport;
                var feedback = rigObject.AddComponent<BlockiverseFeedbackSettings>();
                feedback.HapticIntensity = 0.25f;
                ConfigureXriLocomotionStack(rigObject, origin, out var transformer, out var mediator,
                    out var teleport, out var move, out var turn);
                var rig = rigObject.AddComponent<BlockiverseInputRig>();
                var left = Controller(BlockiverseControllerRole.Left);
                var right = Controller(BlockiverseControllerRole.Right);
                var impulses = new List<(BlockiverseControllerRole hand, float amplitude)>();
                left.ImpulseRequested += p => impulses.Add((left.Role, p.Amplitude));
                right.ImpulseRequested += p => impulses.Add((right.Role, p.Amplitude));
                rig.Configure(actions);
                rig.ConfigureLocomotion(teleport, turn, null, move, mediator, transformer, settings);
                rig.ConfigureTeleportFeedback(null);
                var ui = rigObject.AddComponent<BlockiverseInteractionHaptics>();
                ui.ConfigureFeedbackSettings(feedback);
                BlockiverseRuntimeState.SetRouterState(false, true);
                yield return null;
                Assert.That(rig.LocomotionSuppressed, Is.False);
                Assert.That(teleport.isActiveAndEnabled, Is.True);

                Assert.That(teleport.QueueTeleportRequest(new TeleportRequest
                {
                    destinationPosition = Vector3.right,
                    destinationRotation = Quaternion.identity,
                    matchOrientation = MatchOrientation.None
                }), Is.True);
                yield return null;
                yield return null;
                Assert.That(impulses, Is.EqualTo(new[]
                {
                    (left.Role, BlockiverseHapticPattern.TeleportLand.Amplitude * 0.25f)
                }));

                settings.SingleControllerHand = left.Role;
                settings.SingleControllerEnabled = true;
                yield return null;
                impulses.Clear();
                PlayAll();
                Assert.That(impulses, Is.EqualTo(new[]
                {
                    (left.Role, BlockiverseHapticPattern.SnapTurn.Amplitude * 0.25f),
                    (left.Role, BlockiverseHapticPattern.TeleportLand.Amplitude * 0.25f),
                    (left.Role, BlockiverseHapticPattern.UiClick.Amplitude * 0.25f)
                }));
                impulses.Clear();
                feedback.HapticIntensity = 0f;
                PlayAll();
                feedback.HapticIntensity = 1f;
                rig.SetSessionAvailability(false, true, true);
                PlayAll();
                Assert.That(impulses, Is.Empty);

                void PlayAll()
                {
                    InvokePrivate(rig, "PlaySnapTurnHaptic");
                    InvokePrivate(rig, "PlayTeleportCue");
                    ui.PlayUiClick();
                }

                BlockiverseControllerHaptics Controller(BlockiverseControllerRole role)
                {
                    var child = new GameObject(role.ToString());
                    child.transform.SetParent(rigObject.transform, false);
                    var controller = child.AddComponent<BlockiverseControllerHaptics>();
                    controller.Configure(role);
                    return controller;
                }
            }
            finally
            {
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator HeldTeleportCanAcquireAndChangeTerrainThenLandOnRelease()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            InputActionAsset actions = CreateTestActions();
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            GameObject terrain = new("Teleport test terrain");
            try
            {
                // Keep both the rig and the slabs above any streamed world colliders.
                terrain.transform.position = origin.transform.position = Vector3.up * 256f;
                // RepairRuntimeTracking installs real gravity. Stand on a solid
                // starting block while aiming at the separate destination slabs.
                terrain.layer = BlockiverseProject.InteractionLayerIndex;
                var platform = terrain.AddComponent<BoxCollider>();
                platform.center = new Vector3(0f, -.5f, -.5f);
                platform.size = new Vector3(3f, 1f, 2f);
                Physics.SyncTransforms();

                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.SingleControllerEnabled = false;
                settings.LocomotionMode = BlockiverseLocomotionMode.Teleport;
                ConfigureXriLocomotionStack(rigObject, origin, out var transformer, out var mediator,
                    out var teleport, out var move, out var turn);
                var rig = rigObject.AddComponent<BlockiverseInputRig>();
                // On the real controller the same stick deflection enables the ray
                // and selects a destination. Selection may begin several frames later.
                actions.FindActionMap(BlockiverseInputActionNames.LeftHandMap)
                    .FindAction(BlockiverseInputActionNames.TeleportSelect).ApplyBindingOverride("<Gamepad>/leftShoulder");
                rig.Configure(actions);
                rig.ConfigureLocomotion(teleport, turn, null, move, mediator, transformer, settings);
                var rays = CreateRayMediator(rigObject, "Left Controller", BlockiverseControllerRole.Left,
                    rig, settings, out _, out _);
                var arc = rays.TeleportRay;
                arc.gameObject.AddComponent<LineRenderer>();
                var guide = arc.gameObject.AddComponent<XRInteractorLineVisual>();
                var rejection = new GameObject("Blocked surface");
                rejection.transform.SetParent(arc.transform, false);
                guide.blockedReticle = rejection;
                rig.RepairRuntimeTracking();
                int landings = 0;
                teleport.locomotionEnded += _ => landings++;
                BlockiverseRuntimeState.SetRouterState(false, true);
                yield return null;
                yield return null;

                var start = origin.transform.position;
                // This fixture drives both poses. With no simulated HMD the
                // Input System can write the default rotation on button release.
                rig.HeadPoseDriver.enabled = false;
                origin.Camera.transform.position = start + Vector3.up * 1.6f;
                origin.Camera.fieldOfView = 95f;
                var aim = arc.rayOriginTransform;
                aim.GetComponent<BlockiverseAimPoseRayOrigin>().enabled = false;
                aim.SetPositionAndRotation(start + new Vector3(-1, 1.2f, 0), Quaternion.Euler(20f, 0f, 0f));
                Press(pad.leftShoulder);
                yield return null;
                yield return null;
                Assert.That(arc.isActiveAndEnabled, Is.True);
                Assert.That(arc.hasSelection, Is.False);

                TeleportationArea Surface(float x)
                {
                    var slab = new GameObject("Chunk") { layer = BlockiverseProject.InteractionLayerIndex };
                    slab.transform.SetParent(terrain.transform, false);
                    slab.transform.position = start + new Vector3(x, -.5f, 6f);
                    slab.AddComponent<BoxCollider>().size = new Vector3(3.9f, 1f, 12f);
                    return slab.AddComponent<VoxelTeleportationArea>();
                }

                var first = Surface(-2);
                var next = Surface(2);
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                Assert.That(arc.TryGetCurrent3DRaycastHit(out var hit), Is.True, "The projectile must hit the slab.");
                Assert.That(hit.collider.gameObject, Is.EqualTo(first.gameObject));
                Assert.That(arc.IsSelecting(first), Is.True, "A held stick needs to acquire the target after activation.");
                aim.position += 2f * Vector3.right;
                yield return null;
                yield return null;
                Assert.That(arc.TryGetCurrent3DRaycastHit(out hit), Is.True);
                Assert.That(hit.collider.gameObject, Is.EqualTo(next.gameObject));
                Assert.That(arc.IsSelecting(next), Is.True, "Aim must follow the current chunk.");

                // Keep the ray clear beneath an overhang too low for the player.
                var roof = new GameObject("Overhang") { layer = BlockiverseProject.InteractionLayerIndex };
                roof.transform.SetParent(terrain.transform, false);
                roof.transform.position = hit.point + Vector3.up * 1.35f;
                roof.AddComponent<BoxCollider>().size = new Vector3(1f, .1f, 1f);
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                Assert.That(arc.TryGetCurrent3DRaycastHit(out hit), Is.True);
                Assert.That(hit.collider.gameObject, Is.EqualTo(next.gameObject));
                Assert.That(arc.IsHovering(next), Is.False, "Do not advertise an obstructed landing.");
                Assert.That(arc.hasSelection, Is.False, "Insufficient headroom.");
                Assert.That(rejection.activeInHierarchy, Is.True, "A blocked marker is needed even without a hover.");
                Assert.That(guide.widthCurve.Evaluate(.55f), Is.Zero.Within(.001f));
                Assert.That(landings, Is.Zero, "Losing a valid target is not a release.");
                roof.SetActive(false);
                yield return null;
                yield return null;
                Assert.That(arc.IsSelecting(next), Is.True, "A cleared destination can be selected again.");
                Assert.That(rejection.activeSelf, Is.False);
                Assert.That(guide.widthCurve.Evaluate(.55f), Is.GreaterThan(0));

                var wall = new GameObject("Vertical voxel face") { layer = BlockiverseProject.InteractionLayerIndex };
                wall.transform.SetParent(terrain.transform, false);
                wall.transform.position = start + new Vector3(1f, 1f, 1.5f);
                wall.AddComponent<BoxCollider>().size = new Vector3(1f, 2f, 1f);
                var side = wall.AddComponent<VoxelTeleportationArea>();
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                Assert.That(arc.TryGetCurrent3DRaycastHit(out hit), Is.True);
                Assert.That(hit.collider.gameObject, Is.EqualTo(wall));
                Assert.That(arc.IsHovering(side) || arc.hasSelection, Is.False, "Cannot stand on a wall.");
                Assert.That(rejection.activeInHierarchy, Is.True);
                Release(pad.leftShoulder);
                yield return null;
                yield return null;
                wall.SetActive(false);
                Press(pad.leftShoulder);
                yield return null;
                yield return null;
                Assert.That(arc.IsSelecting(next), Is.True);
                Assert.That(arc.TryGetCurrent3DRaycastHit(out hit), Is.True);
                Assert.That(landings, Is.Zero);
                Assert.That(Vector3.Distance(origin.transform.position, start), Is.LessThan(.01f));

                var visible = aim.position;
                RecordMotion("preview", rig, pad, arc: arc);
                aim.position -= Vector3.forward * .6f;
                yield return null;
                RecordMotion("behind", rig, pad, arc: arc);
                Assert.That(arc.isActiveAndEnabled, Is.False, "A tracked hand behind the player cancels the arc.");
                aim.position = visible;
                yield return null;
                RecordMotion("returned_held", rig, pad, arc: arc);
                Assert.That(arc.isActiveAndEnabled, Is.False, "Returning to view cannot rearm a held stick.");
                Release(pad.leftShoulder);
                yield return null;
                RecordMotion("cancelled_release", rig, pad, arc: arc);
                Assert.That(landings, Is.Zero);

                Press(pad.leftShoulder);
                yield return null;
                yield return null;
                Assert.That(arc.IsSelecting(next), Is.True);
                origin.Camera.transform.rotation = Quaternion.Euler(0, 180, 0);
                Release(pad.leftShoulder);
                yield return null;
                Assert.That(origin.Camera.WorldToViewportPoint(hit.point).z, Is.LessThan(0f),
                    "The previously previewed destination must be behind the viewer on release.");
                yield return null;
                RecordMotion("outside_view", rig, pad, arc: arc);
                Assert.That(landings, Is.Zero, "A release outside the view cannot confirm a stale landing.");
                origin.Camera.transform.rotation = Quaternion.identity;

                Press(pad.leftShoulder);
                yield return null;
                yield return null;
                Assert.That(arc.IsSelecting(next), Is.True);
                Release(pad.leftShoulder);
                yield return null;
                roof.SetActive(true);
                Physics.SyncTransforms();
                yield return null;
                RecordMotion("headroom_lost", rig, pad, arc: arc);
                Assert.That(landings, Is.Zero, "Recheck clearance between selection exit and XRI motion.");
                Assert.That(Vector3.Distance(origin.transform.position, start), Is.LessThan(.01f));
                roof.SetActive(false);
                Physics.SyncTransforms();
                Press(pad.leftShoulder);
                yield return null;
                yield return null;
                Assert.That(arc.IsSelecting(next), Is.True);
                Assert.That(arc.TryGetCurrent3DRaycastHit(out hit), Is.True);
                // A second collider streams into the selected area. Crossing within it must
                // land at the final ray hit even though the selected interactable is unchanged.
                var adjacent = first.GetComponent<BoxCollider>();
                Assert.That(first.UnregisterCollider(adjacent), Is.True);
                Assert.That(next.RegisterCollider(adjacent), Is.True);
                aim.position -= 2f * Vector3.right;
                yield return null;
                yield return null;
                Assert.That(arc.IsSelecting(next), Is.True);
                Assert.That(arc.TryGetCurrent3DRaycastHit(out hit), Is.True);
                Assert.That(hit.collider, Is.SameAs(adjacent));
                Assert.That(landings, Is.Zero);
                Release(pad.leftShoulder);
                yield return null;
                yield return null;
                yield return null;
                Assert.That(landings, Is.EqualTo(1));
                Assert.That(Vector3.Distance(origin.transform.position, hit.point), Is.LessThan(.06f));
                Assert.That(arc.isActiveAndEnabled, Is.False);
                RecordMotion("landed", rig, pad, arc: arc);
            }
            finally
            {
                Object.DestroyImmediate(terrain);
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator DeepWaterTeleportArrivesTreadingWithoutAnInvoluntaryDive()
        {
            float previousInterval = Time.captureDeltaTime;
            GameObject rigObject = SwimRigFixture.CreateXrOrigin(out XROrigin origin);
            InputActionAsset actions = CreateTestActions();
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            GameObject terrain = new("Pool rim") { layer = BlockiverseProject.InteractionLayerIndex };
            try
            {
                Time.captureDeltaTime = 1f / 72f;
                SwimRigFixture.CreateWorldWithADeepPool(terrain);
                var world = terrain.GetComponent<CreativeWorldManager>();
                terrain.AddComponent<VoxelChunkTarget>().Configure(world.World);
                var platform = terrain.AddComponent<BoxCollider>();
                platform.center = new Vector3(4.5f, 8.5f, 1.5f);
                platform.size = new Vector3(2f, 1f, 1.5f);
                origin.transform.position = new Vector3(4.5f, 9.02f, 1.5f);
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.SingleControllerEnabled = false;
                settings.LocomotionMode = BlockiverseLocomotionMode.Teleport;
                ConfigureXriLocomotionStack(rigObject, origin, out var transformer, out var mediator,
                    out var teleport, out var move, out var turn);
                var rig = rigObject.AddComponent<BlockiverseInputRig>();
                actions.FindActionMap(BlockiverseInputActionNames.LeftHandMap)
                    .FindAction(BlockiverseInputActionNames.TeleportSelect).ApplyBindingOverride("<Gamepad>/leftShoulder");
                rig.Configure(actions);
                rig.ConfigureLocomotion(teleport, turn, null, move, mediator, transformer, settings);
                var rays = CreateRayMediator(rigObject, "Left Controller", BlockiverseControllerRole.Left,
                    rig, settings, out _, out _);
                rig.RepairRuntimeTracking();
                rig.SwimProvider.Configure(rig, world, rig.GravityProvider, null, origin.Camera.transform);
                var water = new GameObject("Deep water") { layer = BlockiverseProject.FluidLayerIndex };
                water.transform.SetParent(terrain.transform, false);
                water.transform.position = new Vector3(4.5f, 8.5f, 4.5f);
                water.AddComponent<BoxCollider>().size = new Vector3(3, 1, 3);
                var area = water.AddComponent<VoxelTeleportationArea>();
                int landings = 0;
                teleport.locomotionEnded += _ => landings++;
                BlockiverseRuntimeState.SetRouterState(false, true);
                Physics.SyncTransforms();
                yield return null;
                yield return null;

                var start = origin.transform.position;
                // With no simulated HMD the pose driver would overwrite the pose set here.
                rig.HeadPoseDriver.enabled = false;
                origin.Camera.transform.position = start + Vector3.up * 1.6f;
                origin.Camera.fieldOfView = 95f;
                var aim = rays.TeleportRay.rayOriginTransform;
                aim.GetComponent<BlockiverseAimPoseRayOrigin>().enabled = false;
                aim.SetPositionAndRotation(start + Vector3.up * 1.2f, Quaternion.Euler(20f, 0f, 0f));
                Press(pad.leftShoulder);
                yield return null;
                yield return null;
                Assert.That(rays.TeleportRay.IsSelecting(area), Is.True);
                Assert.That(rig.SwimProvider.State, Is.EqualTo(SwimState.Dry));
                Release(pad.leftShoulder);
                yield return null;
                yield return null;
                yield return null;
                Assert.That(landings, Is.EqualTo(1));
                float landingHeight = origin.transform.position.y;
                for (float t = 0; t < 1.2f; t += Time.deltaTime)
                {
                    Assert.That(rig.SwimProvider.State, Is.EqualTo(SwimState.Surfaced));
                    Assert.That(rig.SwimProvider.Submersion.BodySubmerged, Is.True, "Enter directly at treading depth.");
                    Assert.That(rig.SwimProvider.GravityLockHeld, Is.True);
                    Assert.That(origin.Camera.transform.position.y, Is.GreaterThan(9.1f));
                    Assert.That(origin.transform.position.y, Is.EqualTo(landingHeight).Within(.05f));
                    yield return null;
                }
                Assert.That(rig.SwimProvider.VerticalVelocity, Is.Zero.Within(.01f));
                // A comfortable landing must not leave the swimmer suspended
                // forever. After settling, a second of idle drift is 10 cm.
                for (int i = 0; i < 36; i++) yield return null;
                float settledHeight = origin.transform.position.y;
                for (int i = 0; i < 72; i++) yield return null;
                Assert.That(rig.SwimProvider.VerticalVelocity, Is.EqualTo(-.10f).Within(.01f));
                Assert.That(origin.transform.position.y, Is.EqualTo(settledHeight - .10f).Within(.015f));
                Assert.That(rig.SwimProvider.State, Is.EqualTo(SwimState.Surfaced));
            }
            finally
            {
                Time.captureDeltaTime = previousInterval;
                Object.DestroyImmediate(terrain);
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator OverlayCancelsTeleportAndRearmsOnlyAfterActiveControlsAreReleased()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            InputActionAsset actions = CreateTestActions();
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.LocomotionMode = BlockiverseLocomotionMode.Teleport;
                ConfigureXriLocomotionStack(rigObject, origin, out var transformer, out var mediator,
                    out var teleport, out var move, out var turn);
                var rig = rigObject.AddComponent<BlockiverseInputRig>();
                rig.Configure(actions);
                rig.ConfigureLocomotion(teleport, turn, null, move, mediator, transformer, settings);
                BlockiverseRuntimeState.SetRouterState(false, true);
                yield return null;
                CreateRayMediator(rigObject, "Left Controller", BlockiverseControllerRole.Left, rig,
                    settings, out var interaction, out var arc);
                Press(pad.leftShoulder);
                yield return null;
                Assert.That(arc.activeSelf, Is.True);
                var start = origin.transform.position;
                Assert.That(teleport.QueueTeleportRequest(new TeleportRequest
                {
                    destinationPosition = start + 3f * Vector3.right,
                    destinationRotation = Quaternion.identity,
                    matchOrientation = MatchOrientation.None
                }), Is.True);
                rig.SetSessionAvailability(true, false, true);
                Assert.That(arc.activeSelf, Is.False, "An interruption must not submit a teleport on release.");
                Assert.That(interaction.activeSelf, Is.False);
                Assert.That(turn.enabled, Is.False);
                Assert.That(teleport.QueueTeleportRequest(new TeleportRequest
                {
                    destinationPosition = start + Vector3.right,
                    matchOrientation = MatchOrientation.None
                }), Is.False, "Requests from a stale pointer must be rejected.");
                Release(pad.leftShoulder);
                Press(pad.rightTrigger);
                Press(pad.buttonNorth);
                Set(pad.rightStick, Vector2.up);
                yield return null;
                rig.SetSessionAvailability(true, true, true);
                yield return null;
                yield return null;
                Assert.That(rig.InputSuspended, Is.True);
                Assert.That(rig.CanUseHand(BlockiverseControllerRole.Right), Is.False);
                Assert.That(origin.transform.position.x, Is.EqualTo(start.x).Within(0.01f),
                    "A queued destination survived the interruption.");
                Assert.That(rig.ResolveJumpActionForCurrentControls(), Is.Null);
                Assert.That(rig.AllowsTeleport(BlockiverseControllerRole.Left), Is.False);
                Assert.That(interaction.activeSelf || arc.activeSelf, Is.False);
                Release(pad.buttonNorth);
                Set(pad.rightStick, Vector2.zero);
                yield return null;
                Assert.That(rig.InputSuspended, Is.True, "The trigger is still held.");
                Release(pad.rightTrigger);
                yield return null;
                Assert.That(rig.InputSuspended, Is.False);
                Assert.That(interaction.activeSelf, Is.False, "The movement ray cannot steal right pointer focus.");
                Assert.That(arc.activeSelf, Is.False);
                Assert.That(origin.transform.position.x, Is.EqualTo(start.x).Within(0.01f));
                Assert.That(rig.IsUiPressHeld, Is.False);
                Press(pad.rightTrigger);
                yield return null;
                Assert.That(rig.IsUiPressHeld, Is.True);
                Release(pad.rightTrigger);
                var destination = new TeleportRequest
                {
                    destinationPosition = start + 2f * Vector3.right,
                    destinationRotation = Quaternion.identity,
                    matchOrientation = MatchOrientation.None
                };
                Assert.That(teleport.QueueTeleportRequest(destination), Is.True);
                rig.LocomotionSuppressed = true;
                rig.LocomotionSuppressed = false;
                yield return null;
                Assert.That(origin.transform.position.x, Is.EqualTo(start.x).Within(0.01f));
                int arrivals = 0;
                teleport.locomotionEnded += _ =>
                {
                    arrivals++;
                    // Gravity may queue a constrained move immediately after
                    // XRI places the origin, with no physics tick in between.
                    transformer.QueueTransformation(new XROriginMovement { motion = Vector3.down * .01f });
                };
                Assert.That(teleport.QueueTeleportRequest(destination), Is.True);
                // The provider queues a transformation which XRI's body transformer
                // applies in its own update. Check both delivery and absence of drift.
                for (int i = 0; i < 2; ++i)
                    yield return null;
                Assert.That(arrivals, Is.EqualTo(1));
                Assert.That(teleport.positionTransformation.targetPosition, Is.EqualTo(destination.destinationPosition));
                Assert.That(origin.transform.position.x, Is.EqualTo(start.x + 2f).Within(0.01f),
                    $"provider={teleport.locomotionState}, move={rig.CanUseHand(rig.ActiveMoveHand)}, " +
                    $"suspended={rig.InputSuspended}, suppressed={rig.LocomotionSuppressed}");

                settings.SingleControllerHand = BlockiverseControllerRole.Right;
                settings.SingleControllerEnabled = true;
                rig.LocomotionSuppressed = true;
                rig.SetSessionAvailability(true, true, false);
                Set(pad.leftStick, Vector2.up);
                Set(pad.rightStick, Vector2.up);
                rig.SetSessionAvailability(true, true, true);
                yield return null;
                yield return null;
                Assert.That(rig.InputSuspended, Is.True);
                Set(pad.rightStick, Vector2.zero);
                yield return null;
                Assert.That(rig.InputSuspended, Is.False, "An unused controller must not prevent recovery.");
                Assert.That(rig.LocomotionSuppressed, Is.True, "World loading still owns its gate.");
                rig.LocomotionSuppressed = false;
                Assert.That(rig.LocomotionSuppressed, Is.False);
            }
            finally
            {
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator ClickRunsToStickCentreAndUpperFaceTogglesCrouch()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            InputActionAsset actions = CreateTestActions();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = BlockiverseProject.InteractionLayerIndex;
            floor.transform.localScale = new Vector3(20, 1, 20);
            floor.transform.position = Vector3.down * .5f;
            origin.Camera.transform.localPosition = Vector3.up * 1.7f;

            try
            {
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.LocomotionMode = BlockiverseLocomotionMode.Glide;

                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out XRBodyTransformer bodyTransformer,
                    out LocomotionMediator mediator,
                    out TeleportationProvider teleport,
                    out ContinuousMoveProvider continuousMove,
                    out SnapTurnProvider snapTurn);

                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                inputRig.Configure(actions);
                inputRig.ConfigureLocomotion(teleport, snapTurn, null, continuousMove, mediator, bodyTransformer, settings);
                // Sprint/crouch input is gated behind the menu router's world-input grant
                // since the M8.5 menu gate; simulate an active world session.
                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);

                yield return null;

                Set(gamepad.leftStick, Vector2.up);
                Press(gamepad.leftStickButton);
                yield return null;
                Assert.That(inputRig.SprintActive, Is.True);
                Assert.That(inputRig.CrouchActive, Is.False);
                Release(gamepad.leftStickButton);
                yield return null;
                Assert.That(inputRig.SprintActive, Is.True);
                Set(gamepad.leftStick, Vector2.zero);
                yield return null;
                Assert.That(inputRig.SprintActive, Is.False);
                float deadline = Time.unscaledTime + 3;
                while (!inputRig.GravityProvider.isGrounded && Time.unscaledTime < deadline)
                    yield return null;
                Assert.That(inputRig.GravityProvider.isGrounded, Is.True);
                Press(gamepad.buttonEast);
                yield return null;
                Assert.That(inputRig.CrouchActive, Is.True);
                Release(gamepad.buttonEast);
                yield return null;
                Assert.That(inputRig.CrouchActive, Is.True);
                Press(gamepad.buttonNorth);
                yield return null;
                Assert.That(inputRig.CrouchActive, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(floor);
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator SwapSticksPreservesTheActivePointerAndSingleControllerChoosesOne()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            InputActionAsset actions = CreateTestActions();

            try
            {
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();

                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out XRBodyTransformer bodyTransformer,
                    out LocomotionMediator mediator,
                    out TeleportationProvider teleport,
                    out ContinuousMoveProvider continuousMove,
                    out SnapTurnProvider snapTurn);

                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                inputRig.Configure(actions);
                inputRig.ConfigureLocomotion(teleport, snapTurn, null, continuousMove, mediator, bodyTransformer, settings);

                BlockiverseLocomotionRayMediator leftMediator = CreateRayMediator(
                    rigObject,
                    "Left Controller",
                    BlockiverseControllerRole.Left,
                    inputRig,
                    settings,
                    out GameObject leftInteractionObject,
                    out _);
                BlockiverseLocomotionRayMediator rightMediator = CreateRayMediator(
                    rigObject,
                    "Right Controller",
                    BlockiverseControllerRole.Right,
                    inputRig,
                    settings,
                    out GameObject rightInteractionObject,
                    out _);

                yield return null;

                InvokePrivate(leftMediator, "Update");
                InvokePrivate(rightMediator, "Update");

                Assert.That(leftInteractionObject.activeSelf, Is.False);
                Assert.That(rightInteractionObject.activeSelf, Is.True);

                settings.SwapSticks = true;
                yield return null;

                InvokePrivate(leftMediator, "Update");
                InvokePrivate(rightMediator, "Update");

                Assert.That(leftInteractionObject.activeSelf, Is.False);
                Assert.That(rightInteractionObject.activeSelf, Is.True);
                settings.SingleControllerHand = BlockiverseControllerRole.Left;
                settings.SingleControllerEnabled = true;
                yield return null;
                Assert.That(leftInteractionObject.activeSelf, Is.True);
                Assert.That(rightInteractionObject.activeSelf, Is.False);
            }
            finally
            {
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator ConfiguredHeadPoseDriverAppliesTrackedHmdPoseDuringBeforeRenderInputUpdate()
        {
            GameObject cameraObject = new("Head Camera");

            InputSystem.RegisterLayout(@"
            {
                ""name"": ""BlockiverseBeforeRenderHMD"",
                ""extend"": ""XRHMD"",
                ""beforeRender"": ""Update""
            }");
            var hmd = (XRHMD)InputSystem.AddDevice("BlockiverseBeforeRenderHMD");
            TrackedPoseDriver poseDriver = cameraObject.AddComponent<TrackedPoseDriver>();
            BlockiverseInputRig.ConfigureHeadPoseDriverActions(poseDriver);
            Vector3 trackedPosition = new(0.2f, 1.62f, 0.35f);
            Quaternion trackedRotation = Quaternion.Euler(6.0f, 42.0f, 0.0f);

            Assert.That(poseDriver.enabled, Is.True);
            Assert.That(poseDriver.updateType, Is.EqualTo(TrackedPoseDriver.UpdateType.UpdateAndBeforeRender));
            Assert.That(hmd.updateBeforeRender, Is.True);

            Set(hmd.trackingState, 3, queueEventOnly: true);
            Set(hmd.centerEyePosition, trackedPosition, queueEventOnly: true);
            Set(hmd.centerEyeRotation, trackedRotation, queueEventOnly: true);

            RunInputSystemUpdate(InputUpdateType.BeforeRender);

            Assert.That(Vector3.Distance(cameraObject.transform.localPosition, trackedPosition), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Dot(cameraObject.transform.localRotation, trackedRotation), Is.GreaterThan(0.9999f));

            InputSystem.RemoveDevice(hmd);
            poseDriver.enabled = false;
            Object.DestroyImmediate(cameraObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator LosingTrackingDisarmsXriMoveUntilStickAndTriggerAreReleased()
        {
            var rigObject = CreateXrOrigin(out XROrigin origin);
            var actions = CreateTestActions();
            var pad = InputSystem.AddDevice<Gamepad>();
            var controller = InputSystem.AddDevice<XRController>();
            try
            {
                InputSystem.SetDeviceUsage(controller, CommonUsages.LeftHand);
                var left = new GameObject("Move controller");
                left.transform.SetParent(rigObject.transform, false);
                left.AddComponent<BlockiverseControllerAnchor>().Configure(BlockiverseControllerRole.Left);
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.LocomotionMode = BlockiverseLocomotionMode.Glide;
                ConfigureXriLocomotionStack(rigObject, origin, out var transformer, out var mediator,
                    out var teleport, out var move, out var turn);
                var rig = rigObject.AddComponent<BlockiverseInputRig>();
                rig.Configure(actions);
                rig.ConfigureLocomotion(teleport, turn, null, move, mediator, transformer, settings);
                BlockiverseRuntimeState.SetRouterState(false, true);
                Press(controller.isTracked);
                Set(controller.trackingState, 3);
                yield return null;
                yield return null;
                foreach (bool single in new[] { false, true })
                {
                    settings.SingleControllerHand = BlockiverseControllerRole.Left;
                    settings.SingleControllerEnabled = single;
                    Set(pad.leftStick, Vector2.zero);
                    yield return null;
                    Set(pad.leftStick, Vector2.up);
                    yield return null;
                    Assert.That(move.leftHandMoveInput.ReadValue().y, Is.GreaterThan(.8f));
                    Press(pad.leftTrigger);
                    RecordMotion("tracked", rig, pad, controller);
                    Set(controller.trackingState, 2);
                    yield return null;
                    RecordMotion("position_lost", rig, pad, controller);
                    Assert.That(move.leftHandMoveInput.ReadValue(), Is.EqualTo(Vector2.zero));
                    Set(controller.trackingState, 3);
                    yield return null;
                    RecordMotion("restored_held", rig, pad, controller);
                    Assert.That(rig.MoveInput, Is.EqualTo(Vector2.zero));
                    Set(pad.leftStick, Vector2.zero);
                    yield return null;
                    Set(pad.leftStick, Vector2.up);
                    yield return null;
                    Assert.That(move.leftHandMoveInput.ReadValue(), Is.EqualTo(Vector2.zero));
                    Release(pad.leftTrigger);
                    Set(pad.leftStick, Vector2.zero);
                    yield return null;
                    Set(pad.leftStick, Vector2.up);
                    yield return null;
                    Assert.That(move.leftHandMoveInput.ReadValue().y, Is.GreaterThan(.8f));

                    // The move hand disappears and reports zero only while the
                    // session is suspended. Reconnect on the first gameplay frame.
                    rig.SetSessionAvailability(true, false, true);
                    Set(controller.trackingState, 0);
                    Set(pad.leftStick, Vector2.zero);
                    yield return null;
                    rig.SetSessionAvailability(true, true, true);
                    yield return null;
                    Assert.That(rig.InputSuspended, Is.False);
                    if (!single)
                        Assert.That(rig.CanUseHand(BlockiverseControllerRole.Right), Is.True);
                    Set(pad.leftStick, Vector2.up);
                    Set(controller.trackingState, 3);
                    yield return null;
                    Assert.That(rig.CanUseHand(BlockiverseControllerRole.Left), Is.False);
                    Assert.That(move.leftHandMoveInput.ReadValue(), Is.EqualTo(Vector2.zero));
                    Set(pad.leftStick, Vector2.zero);
                    yield return null;
                    Set(pad.leftStick, Vector2.up);
                    yield return null;
                    Assert.That(move.leftHandMoveInput.ReadValue().y, Is.GreaterThan(.8f));

                    rig.LocomotionSuppressed = true;
                    yield return null;
                    rig.LocomotionSuppressed = false;
                    yield return null;
                    RecordMotion("world_restored_held", rig, pad, controller);
                    Assert.That(move.leftHandMoveInput.ReadValue(), Is.EqualTo(Vector2.zero),
                        "Releasing a loading gate cannot resume held movement.");
                    Set(pad.leftStick, Vector2.zero);
                    yield return null;
                    Set(pad.leftStick, Vector2.up);
                    yield return null;
                    Assert.That(move.leftHandMoveInput.ReadValue().y, Is.GreaterThan(.8f));

                    // Respawn replaces the Death root without toggling LocomotionSuppressed.
                    // A held input must not cross BeginWorld even on the very first frame.
                    BlockiverseRuntimeState.SetRouterState(true, false);
                    if (!single) Set(pad.rightStick, Vector2.right);
                    yield return null;
                    rig.BeginWorld();
                    BlockiverseRuntimeState.SetRouterState(false, true);
                    yield return null;
                    Assert.That(move.leftHandMoveInput.ReadValue(), Is.EqualTo(Vector2.zero),
                        "Respawn must not inherit movement from the previous life.");
                    if (!single)
                    {
                        Assert.That(turn.rightHandTurnInput.ReadValue(), Is.EqualTo(Vector2.zero),
                            "Respawn must not inherit a held turn.");
                        Set(pad.rightStick, Vector2.zero);
                    }
                    Set(pad.leftStick, Vector2.zero);
                    yield return null;
                    Set(pad.leftStick, Vector2.up);
                    if (!single) Set(pad.rightStick, Vector2.right);
                    yield return null;
                    Assert.That(move.leftHandMoveInput.ReadValue().y, Is.GreaterThan(.8f));
                    if (!single)
                    {
                        Assert.That(turn.rightHandTurnInput.ReadValue().x, Is.GreaterThan(.8f));
                        Set(pad.rightStick, Vector2.zero);
                    }

                    settings.LocomotionMode = BlockiverseLocomotionMode.Teleport;
                    yield return null;
                    Assert.That(rig.AllowsTeleport(BlockiverseControllerRole.Left), Is.False,
                        "Walking cannot become a teleport without a new push.");
                    Set(pad.leftStick, Vector2.zero);
                    yield return null;
                    var start = origin.transform.position;
                    Assert.That(teleport.QueueTeleportRequest(new TeleportRequest
                    {
                        destinationPosition = start + 4f * Vector3.right,
                        matchOrientation = MatchOrientation.None
                    }), Is.True);
                    Set(controller.trackingState, (int)InputTrackingState.Rotation);
                    yield return null;
                    Set(controller.trackingState, (int)(InputTrackingState.Position | InputTrackingState.Rotation));
                    yield return null;
                    RecordMotion("pending_cancelled", rig, pad, controller);
                    Assert.That(origin.transform.position.x, Is.EqualTo(start.x).Within(.01f),
                        "A pending landing cannot survive position loss or tracking recovery.");
                    settings.LocomotionMode = BlockiverseLocomotionMode.Glide;
                }
            }
            finally
            {
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
                InputSystem.RemoveDevice(pad);
                InputSystem.RemoveDevice(controller);
                BlockiverseRuntimeState.Reset();
            }
        }

        [UnityTest]
        public IEnumerator ControllerPoseDriverAppliesTrackedPose()
        {
            GameObject controllerObject = new("Left Controller");
            controllerObject.SetActive(false);
            XRController controller = InputSystem.AddDevice<XRController>();

            try
            {
                InputSystem.SetDeviceUsage(controller, CommonUsages.LeftHand);

                // Native controller tracking: the TrackedPoseDriver configured by the rig drives
                // the controller transform from the XRController device pose. Configure while the
                // object is inactive so OnEnable binds and enables the pose actions in one pass.
                TrackedPoseDriver poseDriver = controllerObject.AddComponent<TrackedPoseDriver>();
                BlockiverseInputRig.ConfigureControllerPoseDriverActions(poseDriver, BlockiverseControllerRole.Left);

                BlockiverseControllerAnchor anchor = controllerObject.AddComponent<BlockiverseControllerAnchor>();
                anchor.Configure(BlockiverseControllerRole.Left, poseDriver);

                controllerObject.SetActive(true);

                Vector3 trackedPosition = new(0.25f, 1.1f, 0.4f);
                Quaternion trackedRotation = Quaternion.Euler(10.0f, 20.0f, 30.0f);

                // TrackedPoseDriver respects tracking state (ignoreTrackingState = false), so the
                // device must report Position|Rotation tracked (3) for the pose to be applied.
                Press(controller.isTracked);
                Set(controller.trackingState, 3);
                Set(controller.devicePosition, trackedPosition);
                Set(controller.deviceRotation, trackedRotation);
                yield return null;
                yield return null;

                Assert.That(anchor.Role, Is.EqualTo(BlockiverseControllerRole.Left));
                Assert.That(anchor.IsTracked, Is.True);
                Assert.That(Vector3.Distance(controllerObject.transform.localPosition, trackedPosition), Is.LessThan(0.001f));
                Assert.That(Quaternion.Dot(controllerObject.transform.localRotation, trackedRotation), Is.GreaterThan(0.999f));
            }
            finally
            {
                if (controller != null)
                InputSystem.RemoveDevice(controller);

                Object.DestroyImmediate(controllerObject);
            }
        }

        [UnityTest]
        public IEnumerator InteractionRayStaysHiddenUntilControllerHasPositionAndRotationTracking()
        {
            GameObject controllerObject = new("Right Controller");
            controllerObject.SetActive(false);
            XRController controller = InputSystem.AddDevice<XRController>();

            try
            {
                InputSystem.SetDeviceUsage(controller, CommonUsages.RightHand);

                TrackedPoseDriver poseDriver = controllerObject.AddComponent<TrackedPoseDriver>();
                BlockiverseInputRig.ConfigureControllerPoseDriverActions(poseDriver, BlockiverseControllerRole.Right);

                BlockiverseControllerAnchor anchor = controllerObject.AddComponent<BlockiverseControllerAnchor>();
                anchor.Configure(BlockiverseControllerRole.Right, poseDriver);

                GameObject interactionObject = new("Interaction Ray");
                GameObject teleportObject = new("Teleport Ray");
                interactionObject.transform.SetParent(controllerObject.transform, false);
                teleportObject.transform.SetParent(controllerObject.transform, false);

                XRRayInteractor interactionRay = BlockiversePlayModeSceneTestUtility.AddTestRay(interactionObject);
                XRRayInteractor teleportRay = BlockiversePlayModeSceneTestUtility.AddTestRay(teleportObject);
                controllerObject.SetActive(true);

                BlockiverseLocomotionRayMediator mediator = controllerObject.AddComponent<BlockiverseLocomotionRayMediator>();
                mediator.Configure(
                    rig: null,
                    settings: null,
                    interaction: interactionRay,
                    teleport: teleportRay,
                    controllerRole: BlockiverseControllerRole.Right);

                Press(controller.isTracked);
                Set(controller.trackingState, (int)InputTrackingState.Rotation);
                Set(controller.deviceRotation, Quaternion.Euler(10.0f, 20.0f, 30.0f));
                yield return null;

                Assert.That(anchor.IsTracked, Is.False,
                    "Rotation-only tracking should not count as a usable pointer pose because the ray origin position is stale.");
                Assert.That(interactionObject.activeSelf, Is.False,
                    "The interaction ray should stay hidden while the controller has no tracked position.");

                Set(controller.trackingState, (int)(InputTrackingState.Position | InputTrackingState.Rotation));
                Set(controller.devicePosition, new Vector3(0.25f, 1.1f, 0.4f));
                Set(controller.deviceRotation, Quaternion.Euler(10.0f, 20.0f, 30.0f));
                yield return null;

                Assert.That(anchor.IsTracked, Is.True);
                Assert.That(interactionObject.activeSelf, Is.True);
                anchor.enabled = false;
                yield return null;
                Assert.That(anchor.IsTracked, Is.False);
                Assert.That(interactionObject.activeSelf, Is.False);
                anchor.enabled = true;
                yield return null;
                Assert.That(interactionObject.activeSelf, Is.True);
            }
            finally
            {
                if (controller != null)
                    InputSystem.RemoveDevice(controller);

                Object.DestroyImmediate(controllerObject);
            }
        }

        [UnityTest]
        public IEnumerator SmoothTurnComfortTogglesBetweenSnapAndContinuousTurn()
        {
            GameObject rigObject = CreateXrOrigin(out XROrigin origin);
            InputActionAsset actions = CreateTestActions();
            var pad = InputSystem.AddDevice<Gamepad>();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            float previousInterval = Time.captureDeltaTime;

            try
            {
                // XRI applies separate airborne movement. Replay ordinary
                // grounded walking at the target interval, even in batch mode.
                Time.captureDeltaTime = 1f / 72f;
                origin.transform.position = Vector3.up * 256f;
                origin.Camera.transform.localPosition = Vector3.up * 1.7f;
                floor.layer = BlockiverseProject.InteractionLayerIndex;
                floor.transform.position = origin.transform.position - Vector3.up * .5f;
                floor.transform.localScale = new Vector3(12f, 1f, 12f);
                Physics.SyncTransforms();
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();

                ConfigureXriLocomotionStack(
                    rigObject,
                    origin,
                    out XRBodyTransformer bodyTransformer,
                    out LocomotionMediator mediator,
                    out TeleportationProvider teleport,
                    out ContinuousMoveProvider continuousMove,
                    out SnapTurnProvider snapTurn);

                ContinuousTurnProvider continuousTurn = rigObject.AddComponent<ContinuousTurnProvider>();
                continuousTurn.mediator = mediator;

                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                inputRig.Configure(actions);
                inputRig.ConfigureLocomotion(teleport, snapTurn, null, continuousMove, mediator, bodyTransformer, settings, continuousTurn);

                settings.LocomotionMode = BlockiverseLocomotionMode.Glide;
                BlockiverseRuntimeState.SetRouterState(false, true);
                settings.SmoothTurnEnabled = false;
                yield return null;
                Assert.That(snapTurn.enabled, Is.True);
                Assert.That(continuousTurn.enabled, Is.False);

                settings.SmoothTurnEnabled = true;
                yield return null;
                Assert.That(snapTurn.enabled, Is.False);
                Assert.That(continuousTurn.enabled, Is.True);
                Assert.That(inputRig.GravityProvider.isGrounded, Is.True);
                foreach (var amount in new[] { TurnAmount.Small, TurnAmount.Medium, TurnAmount.Large })
                foreach (bool walking in new[] { false, true })
                {
                    settings.SmoothAmount = amount;
                    yield return null;
                    var start = origin.transform.position;
                    Set(pad.leftStick, walking ? Vector2.up : Vector2.zero);
                    Set(pad.rightStick, Vector2.right);
                    RecordMotion("start_turn", inputRig, pad);
                    var before = rigObject.transform.eulerAngles.y;
                    for (int frame = 0; frame < 4; ++frame)
                    {
                        yield return null;
                        float yaw = rigObject.transform.eulerAngles.y;
                        RecordMotion("turn", inputRig, pad);
                        Assert.That(Mathf.DeltaAngle(before, yaw),
                            Is.EqualTo(settings.ContinuousTurnSpeed * Time.deltaTime).Within(.01f),
                            "Only one provider may integrate the analog turn per frame.");
                        before = yaw;
                    }
                    float travel = Vector3.ProjectOnPlane(origin.transform.position - start, Vector3.up).magnitude;
                    Assert.That(travel > .001f, Is.EqualTo(walking),
                        "Turning preserves the requested horizontal movement.");
                    Set(pad.leftStick, Vector2.zero);
                    Set(pad.rightStick, Vector2.zero);
                    yield return null;
                    RecordMotion("released", inputRig, pad);
                    Assert.That(Mathf.DeltaAngle(before, rigObject.transform.eulerAngles.y), Is.Zero.Within(.01f));
                }
                // With a centered camera rotating around the wrong pivot also passes.
                // Simulate leaning over a table, then turn in both directions.
                origin.Camera.transform.localPosition += new Vector3(.26f, 0, .18f);
                yield return null;
                foreach (var amount in new[] { TurnAmount.Small, TurnAmount.Medium, TurnAmount.Large })
                foreach (float sign in new[] { -1f, 1f })
                {
                    settings.SmoothAmount = amount;
                    yield return null;
                    var eye = origin.Camera.transform.position;
                    Set(pad.rightStick, Vector2.right * sign);
                    for (int frame = 0; frame < 6; ++frame)
                    {
                        yield return null;
                        var offset = origin.Camera.transform.position - eye;
                        Assert.That(Vector3.ProjectOnPlane(offset, Vector3.up).magnitude, Is.LessThan(.001f),
                            "Turning while leaning must pivot around the tracked head.");
                    }
                    Set(pad.rightStick, Vector2.zero);
                    yield return null;
                }
            }
            finally
            {
                Time.captureDeltaTime = previousInterval;
                Object.DestroyImmediate(floor);
                DestroyRigImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator TeleportRayRemainsActiveForReleaseFrame()
        {
            GameObject controllerObject = new("Teleport Mediator");
            GameObject interactionObject = new("Interaction Ray");
            GameObject teleportObject = new("Teleport Ray");

            try
            {
                interactionObject.transform.SetParent(controllerObject.transform, false);
                teleportObject.transform.SetParent(controllerObject.transform, false);
                XRRayInteractor interactionRay = BlockiversePlayModeSceneTestUtility.AddTestRay(interactionObject);
                XRRayInteractor teleportRay = BlockiversePlayModeSceneTestUtility.AddTestRay(teleportObject);
                BlockiverseLocomotionRayMediator mediator = controllerObject.AddComponent<BlockiverseLocomotionRayMediator>();

                mediator.Configure(
                    rig: null,
                    settings: null,
                    interaction: interactionRay,
                    teleport: teleportRay,
                    controllerRole: BlockiverseControllerRole.Right);

                InvokePrivate(mediator, "SetTeleportActive", true);

                Assert.That(teleportObject.activeSelf, Is.True);
                Assert.That(interactionObject.activeSelf, Is.False);

                InvokePrivate(mediator, "SetTeleportActive", false);

                Assert.That(teleportObject.activeSelf, Is.True,
                    "Thumbstick release must leave the teleport interactor alive for one frame so XRI can process select exit.");
                Assert.That(interactionObject.activeSelf, Is.False,
                    "The regular interaction ray should not re-enable until the teleport release frame has drained.");

                yield return null;

                Assert.That(teleportObject.activeSelf, Is.False);
                Assert.That(interactionObject.activeSelf, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(controllerObject);
            }
        }

        [UnityTest]
        public IEnumerator TeleportRayStaysHiddenWhileWorldInputIsSuppressed()
        {
            GameObject rigObject = new("Menu-Suppressed Teleport Rig");
            GameObject controllerObject = new("Left Controller");
            GameObject interactionObject = new("Interaction Ray");
            GameObject teleportObject = new("Teleport Ray");
            InputActionAsset actions = CreateTestActions();
            InputAction teleportModeAction = new("Held Teleport Mode", InputActionType.Button, "<Gamepad>/leftShoulder");
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();

            try
            {
                controllerObject.transform.SetParent(rigObject.transform, false);
                interactionObject.transform.SetParent(controllerObject.transform, false);
                teleportObject.transform.SetParent(controllerObject.transform, false);

                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.LocomotionMode = BlockiverseLocomotionMode.Teleport;

                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                inputRig.Configure(actions);
                inputRig.ConfigureLocomotion(null, null, null, settings: settings);
                inputRig.SetPreviewHand(BlockiverseControllerRole.Left);

                XRRayInteractor interactionRay = BlockiversePlayModeSceneTestUtility.AddTestRay(interactionObject);
                XRRayInteractor teleportRay = BlockiversePlayModeSceneTestUtility.AddTestRay(teleportObject);
                teleportObject.SetActive(false);
                BlockiverseLocomotionRayMediator mediator = controllerObject.AddComponent<BlockiverseLocomotionRayMediator>();
                mediator.Configure(
                    inputRig,
                    settings,
                    interactionRay,
                    teleportRay,
                    BlockiverseControllerRole.Left);
                SetPrivateField(mediator, "teleportModeAction", teleportModeAction);

                actions.Enable();
                teleportModeAction.Enable();
                BlockiverseRuntimeState.SetRouterState(isGamePaused: true, allowWorldInput: false);

                Press(gamepad.leftShoulder);
                InputSystem.Update();
                Assert.That(teleportModeAction.IsPressed(), Is.True,
                    "The test must hold teleport mode so a hidden teleport ray proves menu suppression, not missing input.");
                InvokePrivate(mediator, "Update");

                Assert.That(teleportObject.activeSelf, Is.False,
                    "The teleport arc should not appear while title/menu routing suppresses world input.");
                Assert.That(interactionObject.activeSelf, Is.True,
                    "The UI interaction ray should remain available for menu selection.");

                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
                InvokePrivate(mediator, "Update");

                Assert.That(teleportObject.activeSelf, Is.False,
                    "Leaving the menu cannot turn a held control into a new gesture.");
                Release(gamepad.leftShoulder);
                InputSystem.Update();
                InvokePrivate(mediator, "Update");
                Press(gamepad.leftShoulder);
                InputSystem.Update();
                InvokePrivate(mediator, "Update");
                Assert.That(teleportObject.activeSelf, Is.True, "A fresh push can start aiming.");
                Assert.That(interactionObject.activeSelf, Is.False);

                yield return null;
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Release(gamepad.leftShoulder);
                InputSystem.RemoveDevice(gamepad);
                teleportModeAction.Dispose();
                Object.DestroyImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        static void ConfigureXriLocomotionStack(
            GameObject rigObject,
            XROrigin origin,
            out XRBodyTransformer bodyTransformer,
            out LocomotionMediator mediator,
            out TeleportationProvider teleport,
            out ContinuousMoveProvider continuousMove,
            out SnapTurnProvider snapTurn)
        {
            CharacterController characterController = rigObject.GetComponent<CharacterController>();

            if (characterController == null)
                characterController = rigObject.AddComponent<CharacterController>();

            BlockiverseInputRig.ConfigureCharacterController(characterController);

            bodyTransformer = rigObject.AddComponent<XRBodyTransformer>();
            bodyTransformer.xrOrigin = origin;

            mediator = rigObject.AddComponent<LocomotionMediator>();
            mediator.xrOrigin = origin;

            teleport = rigObject.AddComponent<BlockiverseTeleportationProvider>();
            teleport.mediator = mediator;
            teleport.delayTime = 0.0f;

            continuousMove = rigObject.AddComponent<ContinuousMoveProvider>();
            continuousMove.mediator = mediator;
            continuousMove.forwardSource = origin.Camera.transform;
            continuousMove.enableStrafe = true;
            continuousMove.enableFly = false;

            snapTurn = rigObject.AddComponent<SnapTurnProvider>();
            snapTurn.mediator = mediator;
            snapTurn.enableTurnLeftRight = true;
            snapTurn.enableTurnAround = true;
            snapTurn.delayTime = 0.0f;
        }

        static GameObject CreateXrOrigin(out XROrigin origin)
        {
            GameObject rigObject = new("Test Action XR Origin");
            rigObject.SetActive(false);

            GameObject cameraOffset = new("Camera Offset");
            cameraOffset.transform.SetParent(rigObject.transform, false);

            GameObject cameraObject = new("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(cameraOffset.transform, false);
            Camera camera = cameraObject.AddComponent<Camera>();

            origin = rigObject.AddComponent<XROrigin>();
            origin.CameraFloorOffsetObject = cameraOffset;
            origin.Camera = camera;
            rigObject.SetActive(true);

            return rigObject;
        }

        static BlockiverseLocomotionRayMediator CreateRayMediator(
            GameObject rigObject,
            string controllerName,
            BlockiverseControllerRole hand,
            BlockiverseInputRig inputRig,
            BlockiverseComfortSettings settings,
            out GameObject interactionObject,
            out GameObject teleportObject)
        {
            GameObject controllerObject = new(controllerName);
            controllerObject.transform.SetParent(rigObject.transform, false);

            interactionObject = new("Interaction Ray");
            interactionObject.transform.SetParent(controllerObject.transform, false);
            XRRayInteractor interactionRay = BlockiversePlayModeSceneTestUtility.AddTestRay(interactionObject);

            teleportObject = new("Teleport Ray");
            teleportObject.transform.SetParent(controllerObject.transform, false);
            XRRayInteractor teleportRay = BlockiversePlayModeSceneTestUtility.AddTestRay(teleportObject);

            BlockiverseLocomotionRayMediator mediator = controllerObject.AddComponent<BlockiverseLocomotionRayMediator>();
            mediator.Configure(inputRig, settings, interactionRay, teleportRay, hand);
            return mediator;
        }

        static InputActionAsset CreateTestActions()
        {
            var actions = ScriptableObject.CreateInstance<InputActionAsset>();

            InputActionMap leftHand = actions.AddActionMap(BlockiverseInputActionNames.LeftHandMap);
            leftHand.AddAction(
                BlockiverseInputActionNames.Move,
                InputActionType.PassThrough,
                "<Gamepad>/leftStick",
                expectedControlLayout: "Vector2");
            leftHand.AddAction(BlockiverseInputActionNames.Select, InputActionType.Button, "<Gamepad>/leftTrigger");
            leftHand.AddAction(BlockiverseInputActionNames.UiPress, InputActionType.Button, "<Gamepad>/leftTrigger");
            leftHand.AddAction(BlockiverseInputActionNames.Activate, InputActionType.Button, "<Gamepad>/leftShoulder");
            leftHand.AddAction(BlockiverseInputActionNames.PrimaryButton, InputActionType.Button, "<Gamepad>/buttonWest");
            leftHand.AddAction(BlockiverseInputActionNames.SecondaryButton, InputActionType.Button, "<Gamepad>/select");
            leftHand.AddAction(BlockiverseInputActionNames.Sprint, InputActionType.Button, "<Gamepad>/leftStickPress");
            leftHand.AddAction(BlockiverseInputActionNames.Crouch, InputActionType.Button, "<Gamepad>/select");
            leftHand.AddAction(BlockiverseInputActionNames.TeleportMode, InputActionType.Button, "<Gamepad>/leftShoulder");
            leftHand.AddAction(BlockiverseInputActionNames.TeleportSelect, InputActionType.Button, "<Gamepad>/buttonSouth");

            InputActionMap rightHand = actions.AddActionMap(BlockiverseInputActionNames.RightHandMap);
            rightHand.AddAction(
                BlockiverseInputActionNames.Move,
                InputActionType.PassThrough,
                "<Gamepad>/rightStick",
                expectedControlLayout: "Vector2");
            rightHand.AddAction(BlockiverseInputActionNames.Select, InputActionType.Button, "<Gamepad>/rightTrigger");
            rightHand.AddAction(BlockiverseInputActionNames.UiPress, InputActionType.Button, "<Gamepad>/rightTrigger");
            rightHand.AddAction(BlockiverseInputActionNames.Activate, InputActionType.Button, "<Gamepad>/rightShoulder");
            rightHand.AddAction(BlockiverseInputActionNames.PrimaryButton, InputActionType.Button, "<Gamepad>/buttonNorth");
            rightHand.AddAction(BlockiverseInputActionNames.SecondaryButton, InputActionType.Button, "<Gamepad>/buttonEast");
            rightHand.AddAction(BlockiverseInputActionNames.Sprint, InputActionType.Button, "<Gamepad>/rightStickPress");
            rightHand.AddAction(BlockiverseInputActionNames.Crouch, InputActionType.Button, "<Gamepad>/buttonEast");
            rightHand.AddAction(BlockiverseInputActionNames.TeleportMode, InputActionType.Button, "<Gamepad>/leftShoulder");
            rightHand.AddAction(BlockiverseInputActionNames.TeleportSelect, InputActionType.Button, "<Gamepad>/buttonSouth");

            InputActionMap gameplay = actions.AddActionMap(BlockiverseInputActionNames.GameplayMap);
            gameplay.AddAction(BlockiverseInputActionNames.Menu, InputActionType.Button, "<Gamepad>/start");

            return actions;
        }

        static void DestroyRigImmediate(GameObject rigObject)
        {
            if (rigObject == null)
                return;

            foreach (TrackedPoseDriver driver in rigObject.GetComponentsInChildren<TrackedPoseDriver>(true))
                driver.enabled = false;

            Object.DestroyImmediate(rigObject);
        }

        [UnityTearDown]
        public IEnumerator CleanupTrackedPoseDriversAfterTest()
        {
            yield return BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
        }

        static void RunInputSystemUpdate(InputUpdateType updateType)
        {
            MethodInfo updateMethod = typeof(InputSystem).GetMethod(
                "Update",
                BindingFlags.Static | BindingFlags.NonPublic,
                null,
                new[] { typeof(InputUpdateType) },
                null);

            Assert.That(updateMethod, Is.Not.Null);
            updateMethod.Invoke(null, new object[] { updateType });
        }

        static object InvokePrivate(object target, string methodName, params object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, $"{methodName} should exist.");
            return method.Invoke(target, args);
        }

        static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"{fieldName} should exist.");
            field.SetValue(target, value);
        }
    }
}
