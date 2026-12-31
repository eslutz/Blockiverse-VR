using System.Collections;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.UI;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class BlockiverseInteractionPlayModeTests : BlockiverseInputPlayModeFixture
    {
        static readonly MethodInfo CreativeInputBridgeUpdateMethod =
            typeof(BlockiverseCreativeInputBridge).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);

        [UnityTest]
        public IEnumerator ActivePanelOwnsTheRayThroughNearerObjectsThenRestoresWorldHits()
        {
            var pointer = new GameObject("Visit ray");
            var rigObject = new GameObject("Visit input");
            rigObject.SetActive(false);
            try
            {
                var rig = rigObject.AddComponent<BlockiverseInputRig>();
                var ray = BlockiversePlayModeSceneTestUtility.AddTestRay(pointer);
                typeof(BlockiverseInputRig).GetField("rightInteractionRay", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(rig, ray);
                pointer.transform.position = new Vector3(11, 145, 10);
                BoxCollider Target(int layer, float distance)
                {
                    var target = new GameObject("Target") { layer = layer };
                    target.transform.SetParent(pointer.transform, false);
                    target.transform.localPosition = Vector3.forward * distance;
                    var collider = target.AddComponent<BoxCollider>();
                    collider.size = new Vector3(1, 1, .02f);
                    return collider;
                }
                var speaker = Target(BlockiverseProject.InteractionLayerIndex, .6f);
                var buttons = Target(BlockiverseProject.PanelLayerIndex, .86f);
                Physics.SyncTransforms();
                rig.PanelOwnsInput = true;
                yield return null;
                yield return null;
                Assert.That(ray.TryGetCurrent3DRaycastHit(out var hit), Is.True);
                Assert.That(hit.collider, Is.SameAs(buttons));
                rig.PanelOwnsInput = false;
                yield return null;
                yield return null;
                Assert.That(ray.TryGetCurrent3DRaycastHit(out hit), Is.True);
                Assert.That(hit.collider, Is.SameAs(speaker));
            }
            finally
            {
                Object.Destroy(pointer);
                Object.Destroy(rigObject);
            }
        }

        [UnityTest]
        public IEnumerator NativeWorldSpaceDocumentOwnsTheRayBeforeGameplay()
        {
            var pointer = new GameObject("Journal ray");
            var panel = new GameObject("Interactive panel") { layer = BlockiverseProject.PanelLayerIndex };
            var world = new GameObject("Voxel behind panel");
            try
            {
                // Native XRI checks the world-space hit for a UIDocument. No canvas or
                // separate EventSystem raycast is involved in this test.
                pointer.transform.position = new Vector3(10f, 135f, 10f);
                panel.SetActive(false);
                panel.transform.position = pointer.transform.position + Vector3.forward;
                panel.AddComponent<UnityEngine.UIElements.UIDocument>().enabled = false;
                var ui = panel.AddComponent<BoxCollider>();
                ui.size = new Vector3(1f, 1f, 0.02f);
                panel.SetActive(true);
                var behind = world.AddComponent<BoxCollider>();
                world.transform.position = pointer.transform.position + Vector3.forward * 3f;
                var ray = BlockiversePlayModeSceneTestUtility.AddTestRay(pointer);
                ray.lineType = XRRayInteractor.LineType.StraightLine;
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                Assert.That(ray.TryGetCurrent3DRaycastHit(out var hit), Is.True);
                Assert.That(hit.collider, Is.SameAs(ui));
                Assert.That(BlockiverseInputRig.RayTargetsUi(ray), Is.True,
                    "A 3D hit on a UI Toolkit slot must block pickup, placement, item use and turn.");

                ui.enabled = false;
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                Assert.That(ray.TryGetCurrent3DRaycastHit(out hit), Is.True);
                Assert.That(hit.collider, Is.SameAs(behind));
                Assert.That(BlockiverseInputRig.RayTargetsUi(ray), Is.False, "The world must regain input on exit.");
            }
            finally
            {
                Object.Destroy(pointer);
                Object.Destroy(panel);
                Object.Destroy(world);
            }
        }

        static T Dependency<T>(Component owner, string name) where T : class =>
            (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);

        [UnityTest]
        public IEnumerator DetachedEquipmentAndInputCannotClaimAnotherSession()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            var oldSession = new GameObject("Local session");
            var other = new GameObject("Other session");
            var owner = new GameObject("Local rig");
            try
            {
                var first = oldSession.AddComponent<MultiplayerSurvivalSync>();
                var rig = owner.AddComponent<BlockiverseInputRig>();
                var controller = oldSession.AddComponent<CreativeInteractionController>();
                var bridge = owner.AddComponent<BlockiverseCreativeInputBridge>();
                bridge.Configure(rig, null, controller);
                var tools = owner.AddComponent<BlockiverseEquippedToolPresenter>();
                var menu = owner.AddComponent<BlockiverseMenuController>();
                yield return null;
                Assert.That(Dependency<MultiplayerSurvivalSync>(bridge, "survivalSync"), Is.SameAs(first));
                Assert.That(Dependency<MultiplayerSurvivalSync>(tools, "survival"), Is.SameAs(first));
                Assert.That(Dependency<MultiplayerSurvivalSync>(menu, "survivalSync"), Is.SameAs(first));
                menu.enabled = false;
                menu.enabled = true;
                Assert.That(Dependency<MultiplayerSurvivalSync>(menu, "survivalSync"), Is.SameAs(first));

                var second = other.AddComponent<MultiplayerSurvivalSync>();
                other.AddComponent<CreativeInteractionController>();
                Object.Destroy(oldSession);
                yield return null;
                bridge.enabled = false;
                bridge.enabled = true;
                menu.enabled = false;
                menu.enabled = true;
                yield return new WaitForSecondsRealtime(1.1f);
                Assert.That(Dependency<MultiplayerSurvivalSync>(bridge, "survivalSync") == null, Is.True);
                Assert.That(Dependency<CreativeInteractionController>(bridge, "interactionController") == null, Is.True);
                Assert.That(Dependency<MultiplayerSurvivalSync>(tools, "survival") == null, Is.True);
                Assert.That(Dependency<MultiplayerSurvivalSync>(menu, "survivalSync") == null, Is.True);
                Assert.That(Dependency<System.Func<bool>>(second, "localCrouchStateProvider"), Is.Null);
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(other);
                if (oldSession != null)
                    Object.Destroy(oldSession);
            }
        }

        [UnityTest]
        public IEnumerator DisabledWorldFeedbackStaysQuietUntilItsOwnRigResumes()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var rig = Object.FindAnyObjectByType<BlockiverseInputRig>();
            var audio = rig.GetComponent<BlockiverseAudioCuePlayer>();
            var vfx = rig.GetComponent<BlockiverseVfxCuePlayer>();
            var haptics = rig.GetComponent<BlockiverseInteractionHaptics>();
            var controller = Object.FindAnyObjectByType<CreativeInteractionController>();
            var manager = Object.FindAnyObjectByType<CreativeWorldManager>();
            Object.FindAnyObjectByType<BlockiverseMenuController>().EnterGameplay();
            manager.SetGameMode(WorldGameMode.Creative);
            yield return null;

            int sounds = 0, dust = 0, pulses = 0;
            audio.CuePlayed += (cue, _) => { if (cue == BlockiverseAudioCue.BlockBreak) sounds++; };
            vfx.CuePlayed += (cue, _) => { if (cue == BlockiverseVfxCue.BlockBreakDust) dust++; };
            haptics.PatternRequested += pattern => { if (pattern.Equals(BlockiverseHapticPattern.BlockBreak)) pulses++; };
            var cell = new BlockPosition(3, 3, 5);
            void BreakLog()
            {
                manager.World.SetBlock(cell, BlockRegistry.BranchwoodLog);
                Assert.That(controller.TryBreakBlock(cell), Is.True);
            }

            BreakLog();
            Assert.That((sounds, dust, pulses), Is.EqualTo((1, 1, 1)));
            audio.enabled = vfx.enabled = haptics.enabled = false;
            audio.Configure(controller);
            vfx.Configure(controller, vfx.Pool, vfx.FeedbackSettings);
            haptics.Configure(controller, haptics.DominantHandHaptics);
            BreakLog();
            Assert.That((sounds, dust, pulses), Is.EqualTo((1, 1, 1)), "Disabled feedback must stay quiet.");

            audio.enabled = vfx.enabled = haptics.enabled = true;
            BreakLog();
            Assert.That((sounds, dust, pulses), Is.EqualTo((2, 2, 2)), "Each effect must resume exactly once.");

            int steps = 0;
            audio.CuePlayed += (cue, _) => { if (cue == BlockiverseAudioCue.Footstep) steps++; };
            Assert.That(rig.LocomotionSuppressed, Is.False);
            rig.GetComponent<BlockiverseLocomotionFeedback>().enabled = false;
            typeof(BlockiverseInputRig).GetMethod("PlayTeleportCue", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(rig, null);
            Assert.That(steps, Is.Zero, "Teleport must respect disabled contact feedback.");
        }

        [UnityTest]
        public IEnumerator DisablingAnInputBridgeReleasesOnlyItsOwnBindings()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var sceneBridge = Object.FindAnyObjectByType<BlockiverseCreativeInputBridge>();
            var rig = sceneBridge.GetComponent<BlockiverseInputRig>();
            var sync = Dependency<MultiplayerSurvivalSync>(sceneBridge, "survivalSync");
            var controller = Dependency<CreativeInteractionController>(sceneBridge, "interactionController");
            Assert.That(Dependency<Transform>(sync, "localTrackedHead"), Is.EqualTo(rig.HeadPoseDriver.transform));
            sceneBridge.enabled = false;
            Assert.That(Dependency<Transform>(sync, "localTrackedHead"), Is.Null);
            Assert.That(Dependency<System.Func<bool>>(sync, "localCrouchStateProvider"), Is.Null);
            Assert.That(Dependency<System.Func<BlockPosition, bool>>(controller, "playerOccupancyPredicate"), Is.Null);
            sceneBridge.Configure(rig, sceneBridge.RayFor(BlockiverseControllerRole.Right), controller);
            Assert.That(Dependency<Transform>(sync, "localTrackedHead"), Is.Null, "Configuring a disabled rig must stay inert.");
            sceneBridge.enabled = true;
            Assert.That(Dependency<Transform>(sync, "localTrackedHead"), Is.EqualTo(rig.HeadPoseDriver.transform));

            // A replacement can already own the same session when the old bridge is disabled.
            var replacement = new GameObject("Replacement head");
            try
            {
                System.Func<bool> crouch = () => true;
                System.Func<BlockPosition, bool> occupied = _ => true;
                sync.ConfigureLocalTrackedHead(replacement.transform);
                sync.ConfigureLocalCrouchStateProvider(crouch);
                controller.ConfigurePlayerOccupancy(occupied);
                sceneBridge.enabled = false;
                Assert.That(Dependency<Transform>(sync, "localTrackedHead"), Is.SameAs(replacement.transform));
                Assert.That(Dependency<System.Func<bool>>(sync, "localCrouchStateProvider"), Is.SameAs(crouch));
                Assert.That(Dependency<System.Func<BlockPosition, bool>>(controller, "playerOccupancyPredicate"), Is.SameAs(occupied));
            }
            finally
            {
                Object.Destroy(replacement);
                sceneBridge.enabled = true;
            }
        }

        [UnityTest]
        public IEnumerator OnlyFocusedReticleFollowsTheSameSampleThroughPanelWorldAndMiss()
        {
            var root = new GameObject("Pointer rig");
            var panel = new GameObject("Panel") { layer = BlockiverseProject.PanelLayerIndex };
            var world = new GameObject("World") { layer = BlockiverseProject.InteractionLayerIndex };
            try
            {
                root.transform.position = new Vector3(10, 170, 10);
                var rig = root.AddComponent<BlockiverseInputRig>();
                yield return null; // Install the two fixture rays after the rig repairs its prefab bindings.
                panel.transform.position = root.transform.position + Vector3.forward;
                world.transform.position = root.transform.position + Vector3.forward * 2f;
                panel.AddComponent<BoxCollider>().size = world.AddComponent<BoxCollider>().size =
                    new Vector3(2, 2, .02f);
                XRRayInteractor Hand(bool left)
                {
                    var obj = new GameObject("Hand");
                    obj.transform.SetParent(root.transform, false);
                    obj.transform.localPosition = Vector3.right * (left ? -.2f : .2f);
                    var ray = BlockiversePlayModeSceneTestUtility.AddTestRay(obj);
                    obj.AddComponent<LineRenderer>();
                    obj.AddComponent<XRInteractorLineVisual>();
                    typeof(BlockiverseInputRig).GetField(left ? "leftInteractionRay" : "rightInteractionRay",
                        BindingFlags.Instance | BindingFlags.NonPublic).SetValue(rig, ray);
                    return ray;
                }
                var left = Hand(true);
                var right = Hand(false);
                var bridge = root.AddComponent<BlockiverseCreativeInputBridge>();
                bridge.Configure(rig, null, null);
                Physics.SyncTransforms();
                GameObject leftDot = null, rightDot = null;
                foreach (var (exclusive, leftTarget, rightTarget) in new[]
                {
                    (true, panel, panel), (false, world, world),
                    (false, world, panel), (false, panel, world),
                    (true, panel, panel), (false, world, world)
                })
                {
                    BlockiverseRuntimeState.SetRouterState(false, !exclusive);
                    rig.PanelOwnsInput = exclusive;
                    if (leftTarget != rightTarget)
                        rig.SetWorldPanelAccess(leftTarget == panel, rightTarget == panel);
                    else if (exclusive)
                        rig.SetWorldPanelAccess(true, false); // A late update from the previous panel must not survive dismissal.
                    yield return null;
                    yield return null;
                    foreach (var role in new[] { BlockiverseControllerRole.Left, BlockiverseControllerRole.Right })
                    {
                        rig.SetPreviewHand(role);
                        yield return null;
                        yield return null;
                        var peer = role == BlockiverseControllerRole.Left ? rightDot : leftDot;
                        if (peer != null) Assert.That(peer.activeSelf, Is.False, "Inactive hand left a duplicate mark");
                        var ray = role == BlockiverseControllerRole.Left ? left : right;
                        var surface = role == BlockiverseControllerRole.Left ? leftTarget : rightTarget;
                        bool inPanel = surface == panel;
                        Assert.That(ray.TryGetCurrent3DRaycastHit(out var hit), Is.True);
                        Assert.That(hit.collider.gameObject, Is.SameAs(surface), $"{role}, exclusive={exclusive}");
                        var aim = bridge.ReadAim(role);
                        Assert.That(aim.Context.OverUi, Is.EqualTo(inPanel), $"{role} on {surface.name}, " +
                            $"registered = {bridge.RayFor(role) == ray}, available = {rig.CanUseHand(role)}");
                        Assert.That(aim.HitPoint, Is.EqualTo(hit.point));
                        ray.GetComponent<LineRenderer>().enabled = false;
                        var dot = GameObject.Find(role + " pointer hit");
                        PointerRendering.AssertVisible(root.transform, dot, hit.point);
                        var previous = role == BlockiverseControllerRole.Left ? leftDot : rightDot;
                        if (previous != null) Assert.That(dot, Is.SameAs(previous));
                        if (role == BlockiverseControllerRole.Left) leftDot = dot;
                        else rightDot = dot;
                    }
                }
                Assert.That(leftDot, Is.Not.SameAs(rightDot));
                world.SetActive(false);
                yield return null;
                yield return null;
                Assert.That(leftDot.activeSelf || rightDot.activeSelf, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(panel);
                Object.DestroyImmediate(world);
            }
        }

        [UnityTest]
        public IEnumerator ResidentContactAndNearerWallUseTheSameReticle()
        {
            var rigObject = new GameObject("Resident pointer");
            var wall = new GameObject("Back wall");
            var session = new GameObject("Resident session");
            try
            {
                session.SetActive(false);
                var sync = session.AddComponent<MultiplayerSurvivalSync>();
                Assert.That(sync.CurrentMode, Is.EqualTo(PlayerModeState.Survival));
                var actors = (System.Collections.Generic.List<NpcView>)sync.VisibleNpcs;
                actors.Add(new NpcView(7, NpcKind.Nell, new BlockPosition(2, 160, 2), NpcAction.Idle, 0, 0, 1, 0));
                var rig = rigObject.AddComponent<BlockiverseInputRig>();
                var hand = new GameObject("Right ray");
                hand.transform.SetParent(rigObject.transform);
                hand.transform.position = new Vector3(2.81f, 161, .5f);
                var ray = BlockiversePlayModeSceneTestUtility.AddTestRay(hand);
                hand.AddComponent<LineRenderer>();
                var visual = hand.AddComponent<XRInteractorLineVisual>();
                wall.transform.position = new Vector3(2.81f, 161, 5);
                wall.AddComponent<BoxCollider>();
                Physics.SyncTransforms();
                var controller = rigObject.AddComponent<CreativeInteractionController>();
                var bridge = rigObject.AddComponent<BlockiverseCreativeInputBridge>();
                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
                bridge.Configure(rig, ray, controller, sync);
                    yield return null;
                    yield return null;
                Assert.That(bridge.RayFor(BlockiverseControllerRole.Right), Is.SameAs(ray));
                    Assert.That(ray.isActiveAndEnabled, Is.True);
                    Assert.That(actors, Has.Count.EqualTo(1));
                    Assert.That(ray.TryGetCurrent3DRaycastHit(out var hit), Is.True);
                    Assert.That(hit.collider.gameObject, Is.SameAs(wall));
                    Assert.That(bridge.ReadAim(BlockiverseControllerRole.Right).Context.Actor?.Id, Is.EqualTo(7));
                    Assert.That(visual.enabled, Is.True);
                var dot = GameObject.Find("Right pointer hit").transform;
                Assert.That(dot != null && dot.gameObject.activeSelf, Is.True);
                Assert.That(dot.position.z, Is.EqualTo(2.17f).Within(.03f));
                wall.transform.position = new Vector3(2.81f, 161, 1.5f);
                Physics.SyncTransforms();
                yield return null;
                var wallAim = bridge.ReadAim(BlockiverseControllerRole.Right);
                Assert.That(wallAim.Context.Actor, Is.Null);
                Assert.That(wallAim.HitPoint, Is.Not.Null);
                Assert.That(dot.position, Is.EqualTo(wallAim.HitPoint.Value),
                    "The first sample on the nearer wall must also move the dot.");
                Assert.That(visual.enabled, Is.True);
                Assert.That(dot.gameObject.activeSelf, Is.True);
                Assert.That(dot.position.z, Is.EqualTo(1f).Within(.01f));
            }
            finally
            {
                Object.DestroyImmediate(rigObject);
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(session);
            }
        }

        [UnityTest]
        public IEnumerator GuideLengthAndReachStayTheSameAcrossWorldAndMenuMisses()
        {
            var bridgeObject = new GameObject("Creative Input Bridge");
            var rayObject = new GameObject("Interaction Ray");

            try
            {
                rayObject.transform.SetParent(bridgeObject.transform);
                XRRayInteractor ray = BlockiversePlayModeSceneTestUtility.AddTestRay(rayObject);
                LineRenderer lineRenderer = rayObject.AddComponent<LineRenderer>();
                XRInteractorLineVisual lineVisual = rayObject.AddComponent<XRInteractorLineVisual>();
                BlockiverseInputRig rig = bridgeObject.AddComponent<BlockiverseInputRig>();
                BlockiverseCreativeInputBridge bridge = bridgeObject.AddComponent<BlockiverseCreativeInputBridge>();

                lineRenderer.enabled = true;
                lineVisual.enabled = true;
                BlockiverseRayDefaults.ConfigureInteractionRay(ray, ray.transform, 0);
                BlockiverseRayDefaults.StylePointer(ray);

                BlockiverseRuntimeState.SetRouterState(isGamePaused: true, allowWorldInput: false);
                bridge.Configure(rig, ray, null);
                CreativeInputBridgeUpdateMethod.Invoke(bridge, null);
                yield return null;

                AssertGuideAndReach();

                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
                CreativeInputBridgeUpdateMethod.Invoke(bridge, null);

                AssertGuideAndReach();

                void AssertGuideAndReach()
                {
                    Assert.That(lineRenderer.enabled && lineVisual.enabled, Is.True);
                    Assert.That(lineVisual.overrideInteractorLineLength, Is.True);
                    Assert.That(lineVisual.lineLength, Is.EqualTo(BlockiverseRayDefaults.PointerLength).Within(.001f));
                    Assert.That(ray.maxRaycastDistance, Is.EqualTo(CreativeInteractionController.MaxBlockInteractionReachMeters));
                    Assert.That(ray.TryGetCurrent3DRaycastHit(out _), Is.False);
                }
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.DestroyImmediate(bridgeObject);
            }
        }

        [UnityTest]
        public IEnumerator BootSceneGeneratesTitleMiniWorldWithoutActiveSession()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");

            yield return null;

            GameObject worldObject = GameObject.Find("Creative World");
            int interactionLayer = BlockiverseProject.InteractionLayerIndex;

            Assert.That(worldObject, Is.Not.Null);
            Assert.That(interactionLayer, Is.GreaterThanOrEqualTo(0));

            CreativeWorldManager manager = worldObject.GetComponent<CreativeWorldManager>();
            VoxelWorldRenderer renderer = worldObject.GetComponent<VoxelWorldRenderer>();
            BlockiverseCreativeInputBridge[] bridges = Object.FindObjectsByType<BlockiverseCreativeInputBridge>(FindObjectsInactive.Include);
            int activeSceneBridgeCount = 0;

            foreach (BlockiverseCreativeInputBridge bridge in bridges)
            {
                if (bridge.gameObject.scene == SceneManager.GetActiveScene())
                    activeSceneBridgeCount++;
            }

            Assert.That(manager, Is.Not.Null);
            Assert.That(worldObject.GetComponent<BlockiverseCreativeInputBridge>(), Is.Null);
            Assert.That(activeSceneBridgeCount, Is.EqualTo(1));
            // Since the M8.5 menu gate, Boot deliberately generates the explorable
            // title mini-world at startup (InitializeDefaultWorldOnAwake). The
            // session stays inactive: world input remains blocked until the menu
            // router grants it after Create/Load/Join.
            Assert.That(manager.World, Is.Not.Null);
            Assert.That(renderer, Is.Not.Null);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);
            Assert.That(GameObject.Find("Interaction Test Block"), Is.Null);
        }

        [UnityTearDown]
        public IEnumerator CleanupTrackedPoseDriversAfterTest()
        {
            BlockiverseRuntimeState.Reset();
            yield return BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
        }
    }

    public sealed class BlockiverseInteractionInputPlayModeTests : BlockiverseInputPlayModeFixture
    {
        [UnityTest]
        public IEnumerator LeftGripIsTakeAndNeverOpensAMenu()
        {
            GameObject rigObject = new("Test Input Rig");
            InputActionAsset actions = CreateTestActions();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();

            try
            {
                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                inputRig.Configure(actions);
                rigObject.AddComponent<BlockiverseComfortSettings>();

                bool comfortMenuVisible = false;
                inputRig.MenuPressed.AddListener(() => comfortMenuVisible = !comfortMenuVisible);

                Press(gamepad.leftShoulder);
                yield return null;

                Assert.That(inputRig.TakeHeld(BlockiverseControllerRole.Left), Is.True);
                Assert.That(inputRig.WristClick, Is.False);
                Assert.That(comfortMenuVisible, Is.False);

                Release(gamepad.leftShoulder);
                yield return null;
                Press(gamepad.startButton);
                yield return null;

                Assert.That(inputRig.TakeHeld(BlockiverseControllerRole.Left), Is.False);
                Assert.That(comfortMenuVisible, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rigObject);
                UnityEngine.Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator BothControllersPlaceAndBreakUsingTheirOwnRayAndPanelInputSuppressesBoth()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            var actions = CreateCreativeBindingActions();
            var pad = InputSystem.AddDevice<Gamepad>();
            var root = new GameObject("Building rig");
            var world = new VoxelWorld(new WorldBounds(8, 8, 8), 8, 5);
            try
            {
                var rig = root.AddComponent<BlockiverseInputRig>();
                rig.Configure(actions);
                yield return null; // Use the fixture origins, without the runtime controller pose offset.
                var hotbar = root.AddComponent<CreativeHotbar>();
                var registry = BlockRegistry.CreateDefault();
                hotbar.Configure(registry, new[] { BlockRegistry.LooseLoam }, null);
                var controller = root.AddComponent<CreativeInteractionController>();
                controller.Configure(world, registry, hotbar, null, null);
                root.transform.position = new Vector3(3, 3.5f, 2.5f);
                BlockPosition AddRay(bool left)
                {
                    int x = left ? 2 : 4;
                    var obj = new GameObject(left ? "Left" : "Right");
                    obj.transform.SetParent(root.transform, false);
                    obj.transform.position = new Vector3(x + .5f, 3.5f, 2.5f);
                    // Match the generated rig. Its mediator stays enabled when focus
                    // hides the child interactor, so it can enable it again.
                    var child = new GameObject("Interaction ray");
                    child.transform.SetParent(obj.transform, false);
                    var ray = BlockiversePlayModeSceneTestUtility.AddTestRay(child);
                    ray.raycastMask = BlockiverseProject.InteractionLayerMask;
                    obj.AddComponent<BlockiverseLocomotionRayMediator>().Configure(rig, null, ray, null,
                        left ? BlockiverseControllerRole.Left : BlockiverseControllerRole.Right);
                    var block = new GameObject("Cell") { layer = BlockiverseProject.InteractionLayerIndex };
                    block.transform.SetParent(root.transform, false);
                    block.transform.position = new Vector3(x + .5f, 3.5f, 5.5f);
                    block.AddComponent<BoxCollider>();
                    block.AddComponent<VoxelChunkTarget>().Configure(world);
                    var cell = new BlockPosition(x, 3, 5);
                    world.SetBlock(cell, BlockRegistry.MeadowTurf);
                    return cell;
                }
                var l = AddRay(true);
                var r = AddRay(false);
                var leftPlaced = new BlockPosition(l.X, l.Y, l.Z - 1);
                var rightPlaced = new BlockPosition(r.X, r.Y, r.Z - 1);
                var bridge = root.AddComponent<BlockiverseCreativeInputBridge>();
                bridge.Configure(rig, null, controller);
                BlockiverseRuntimeState.SetRouterState(false, true);
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                foreach (var role in new[] { BlockiverseControllerRole.Left, BlockiverseControllerRole.Right })
                {
                    rig.SetPreviewHand(role);
                    yield return null;
                    yield return null;
                    var ray = bridge.RayFor(role);
                    Assert.That(ray, Is.Not.Null, role.ToString());
                    Assert.That(ray.TryGetCurrent3DRaycastHit(out var sample), Is.True, role.ToString());
                    Assert.That(bridge.ReadAim(role).Outline, Is.EqualTo(role == BlockiverseControllerRole.Left ? l : r),
                        $"{role} on {sample.collider}, at {sample.point}, direction {ray.transform.forward}");
                }
                Press(pad.leftTrigger);
                yield return null;
                Assert.That(rig.ActingHand, Is.EqualTo(BlockiverseControllerRole.Left));
                Assert.That(world.GetBlock(leftPlaced), Is.EqualTo(BlockRegistry.Air));
                Release(pad.leftTrigger);
                yield return null;
                yield return null;
                Press(pad.leftTrigger);
                yield return null;
                Release(pad.leftTrigger);
                Assert.That(world.GetBlock(leftPlaced), Is.EqualTo(BlockRegistry.LooseLoam));
                Assert.That(world.GetBlock(rightPlaced), Is.EqualTo(BlockRegistry.Air));
                Assert.That(rig.ActingHand, Is.EqualTo(BlockiverseControllerRole.Left));
                Press(pad.rightTrigger);
                yield return null;
                Release(pad.rightTrigger);
                Assert.That(world.GetBlock(rightPlaced), Is.EqualTo(BlockRegistry.Air));
                yield return null;
                yield return null;
                Press(pad.rightTrigger);
                yield return null;
                Release(pad.rightTrigger);
                Assert.That(world.GetBlock(rightPlaced), Is.EqualTo(BlockRegistry.LooseLoam));
                Assert.That(rig.ActingHand, Is.EqualTo(BlockiverseControllerRole.Right));
                rig.PanelOwnsInput = true;
                // Both shoulders share a state byte. Queue them atomically for the
                // next player-loop input update so WasPressedThisFrame sees the edge.
                InputSystem.QueueStateEvent(pad, new GamepadState()
                    .WithButton(GamepadButton.LeftShoulder).WithButton(GamepadButton.RightShoulder));
                yield return null;
                rig.PanelOwnsInput = false;
                yield return null;
                Assert.That(world.GetBlock(l), Is.EqualTo(BlockRegistry.MeadowTurf));
                Assert.That(world.GetBlock(r), Is.EqualTo(BlockRegistry.MeadowTurf));
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return null;
                InputSystem.QueueStateEvent(pad, new GamepadState()
                    .WithButton(GamepadButton.LeftShoulder).WithButton(GamepadButton.RightShoulder));
                yield return null;
                Assert.That(world.GetBlock(l), Is.EqualTo(BlockRegistry.MeadowTurf), "Existing focus wins a tie");
                const BlockiverseControllerRole owner = BlockiverseControllerRole.Right;
                var resolved = bridge.ReadAim(owner);
                Assert.That(rig.PointerHand, Is.EqualTo(owner), "A simultaneous press cannot steal focus.");
                Assert.That(rig.CanPoint(owner), Is.True, "The neutral sample after closing UI rearms the pointer.");
                Assert.That(rig.TakeHeld(owner), Is.True, "Both Grip bindings receive the same physical frame.");
                Assert.That(resolved.Context.TakeTarget, Is.EqualTo(r),
                    $"Contact {resolved.HitPoint}, action {resolved.Decision.Grip}, focused {rig.PointerHand}");
                Assert.That(resolved.Decision.Grip, Is.EqualTo(TakeVerb.Break));
                Assert.That(world.GetBlock(r), Is.EqualTo(BlockRegistry.Air),
                    $"Action edge {actions.FindActionMap(BlockiverseInputActionNames.RightHandMap).FindAction(BlockiverseInputActionNames.Activate).WasPressedThisFrame()}, accepted {controller.LastMutationResult.Accepted}");
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return null;
                Press(pad.leftShoulder);
                yield return null;
                Release(pad.leftShoulder);
                Assert.That(world.GetBlock(l), Is.EqualTo(BlockRegistry.MeadowTurf), "Grip transfer cannot mine");
                yield return null;
                yield return null;
                Press(pad.leftShoulder);
                yield return null;
                Assert.That(world.GetBlock(l), Is.EqualTo(BlockRegistry.Air));
                Assert.That(rig.ActingHand, Is.EqualTo(BlockiverseControllerRole.Left));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator GripStartsMiningWithSwingEnabledAndCancelsAfterAimGraceOrSlotChange()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Object.FindAnyObjectByType<BlockiverseMenuController>();
            var sync = Object.FindAnyObjectByType<MultiplayerSurvivalSync>();
            var manager = Object.FindAnyObjectByType<CreativeWorldManager>();
            var controller = Object.FindAnyObjectByType<CreativeInteractionController>();
            var sceneBridge = Object.FindAnyObjectByType<BlockiverseCreativeInputBridge>();
            var actions = CreateCreativeBindingActions();
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var rigObject = new GameObject("Mining test rig");
            var cell = new GameObject("Mining test cell");
            var position = new BlockPosition(3, 3, 5);
            var world = manager.World;
            var original = world.GetBlock(position);
            try
            {
                sceneBridge.enabled = false;
                menu.EnterGameplay();
                manager.SetGameMode(WorldGameMode.Survival);
                sync.AcceptWorldMode();
                world.SetBlock(position, BlockRegistry.BranchwoodLog);
                sync.LocalInventory.SetSlot(0, ItemRegistry.Default.CreateItemStack(ItemId.FlintAxe));
                sync.LocalInventory.SetSlot(1, new ItemStack(ItemId.FieldBandage, 2));
                sync.SetSelectedHotbarSlot(0);
                int logs = sync.LocalInventory.CountOf(ItemId.BranchwoodLog);

                // The real XRI ray and Input System run against an isolated physics layer.
                cell.layer = 2;
                cell.transform.position = new Vector3(3.5f, 3.5f, 5.5f);
                cell.AddComponent<BoxCollider>();
                cell.AddComponent<VoxelChunkTarget>().Configure(world);
                rigObject.transform.position = new Vector3(3.5f, 3.5f, 3.5f);
                var settings = rigObject.AddComponent<BlockiverseComfortSettings>();
                settings.SwingEnabled = true;
                var handNode = new GameObject("Mining hand");
                handNode.transform.SetParent(rigObject.transform, false);
                var haptics = handNode.AddComponent<BlockiverseControllerHaptics>();
                haptics.Configure(BlockiverseControllerRole.Right);
                var impacts = new System.Collections.Generic.List<float>();
                haptics.ImpulseRequested += pulse =>
                {
                    if (pulse.Equals(BlockiverseHapticPattern.MiningImpact)) impacts.Add(Time.time);
                };
                var rig = rigObject.AddComponent<BlockiverseInputRig>();
                rig.Configure(actions);
                var rayObject = new GameObject("Mining test ray");
                rayObject.transform.SetParent(rigObject.transform, false);
                var ray = BlockiversePlayModeSceneTestUtility.AddTestRay(rayObject);
                ray.raycastMask = 1 << cell.layer;
                ray.enableUIInteraction = false;
                var bridge = rigObject.AddComponent<BlockiverseCreativeInputBridge>();
                // The network root moves to DontDestroyOnLoad. Bind it just as Boot does
                // instead of making a temporary rig search unrelated scenes.
                bridge.Configure(rig, ray, controller, sync);
                Assert.That(bridge.CurrentMode, Is.EqualTo(PlayerModeState.Survival));
                float progress = 0;
                int clears = 0;
                bridge.MiningProgressChanged += (_, elapsed, _) => progress = elapsed;
                bridge.MiningProgressCleared += () => clears++;
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                Assert.That(bridge.HarvestTarget, Is.EqualTo(position));

                Press(gamepad.rightTrigger);
                yield return null;
                yield return null;
                Assert.That(progress, Is.Zero, "Trigger is Use and must not start mining.");
                Release(gamepad.rightTrigger);
                yield return null;
                Press(gamepad.rightShoulder);
                yield return null;
                yield return null;
                Assert.That(progress, Is.GreaterThan(0));
                Assert.That(impacts.Count, Is.EqualTo(1), "First progress earns one impact.");
                Release(gamepad.rightShoulder);
                rayObject.transform.rotation = Quaternion.Euler(0, 90, 0);
                yield return null;
                yield return null;
                yield return new WaitForSeconds(.26f);
                Assert.That(bridge.HarvestTarget.HasValue, Is.False);
                Assert.That(clears, Is.EqualTo(1));
                Assert.That(impacts.Count, Is.EqualTo(1), "No extra impact after losing the target.");
                rayObject.transform.rotation = Quaternion.identity;
                yield return null;
                yield return null;
                Press(gamepad.rightShoulder);
                yield return null;
                sync.SetSelectedHotbarSlot(1);
                yield return null;
                Assert.That(clears, Is.EqualTo(2));
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.BranchwoodLog));
                Release(gamepad.rightShoulder);
                yield return null;
                var health = Object.FindAnyObjectByType<SurvivalVitalsRuntime>().Vitals;
                Press(gamepad.rightTrigger);
                yield return null;
                Assert.That(sync.EquippedItem.Count, Is.EqualTo(2));
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.BranchwoodLog));
                Release(gamepad.rightTrigger);
                yield return null;

                // With a real deficit the same chord heals without damaging the aimed cell.
                health.ApplyDamage(35);
                int before = health.CurrentHealth;
                Press(gamepad.rightTrigger);
                yield return null;
                Assert.That(health.CurrentHealth, Is.GreaterThan(before));
                Assert.That(sync.EquippedItem.Count, Is.EqualTo(1));
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.BranchwoodLog));
                Release(gamepad.rightTrigger);
                yield return null;

                sync.SetSelectedHotbarSlot(0);
                impacts.Clear();
                Press(gamepad.rightShoulder);
                float limit = Time.realtimeSinceStartup + 8f;
                while (world.GetBlock(position) != BlockRegistry.Air && Time.realtimeSinceStartup < limit)
                    yield return null;
                Release(gamepad.rightShoulder);
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.Air));
                Assert.That(sync.LocalInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(logs + 1));
                Assert.That(impacts, Is.Not.Empty);
                for (int i = 1; i < impacts.Count; i++)
                    Assert.That(impacts[i] - impacts[i - 1], Is.GreaterThanOrEqualTo(.395f));
            }
            finally
            {
                Object.DestroyImmediate(rigObject);
                Object.DestroyImmediate(actions);
                Object.DestroyImmediate(cell);
                world.SetBlock(position, original);
                sceneBridge.enabled = true;
                menu.ShowTitleScreen();
            }
            yield return BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
        }

        [UnityTest]
        public IEnumerator SwingFollowThroughAcrossHotbarKeepsWorkButDoesNotExtendTheDeadline()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Object.FindAnyObjectByType<BlockiverseMenuController>();
            var sync = Object.FindAnyObjectByType<MultiplayerSurvivalSync>();
            var manager = Object.FindAnyObjectByType<CreativeWorldManager>();
            var controller = Object.FindAnyObjectByType<CreativeInteractionController>();
            var sceneBridge = Object.FindAnyObjectByType<BlockiverseCreativeInputBridge>();
            var actions = CreateCreativeBindingActions();
            var root = new GameObject("Swing through hotbar");
            var position = new BlockPosition(3, 3, 5);
            var world = manager.World;
            var original = world.GetBlock(position);
            try
            {
                sceneBridge.enabled = false;
                menu.EnterGameplay();
                manager.SetGameMode(WorldGameMode.Survival);
                sync.AcceptWorldMode();
                world.SetBlock(position, BlockRegistry.BranchwoodLog);
                root.transform.position = new Vector3(3.5f, 3.5f, 3.5f);
                var settings = root.AddComponent<BlockiverseComfortSettings>();
                settings.SwingEnabled = true;
                var rig = root.AddComponent<BlockiverseInputRig>();
                rig.Configure(actions);
                var head = new GameObject("Tracked head");
                head.transform.SetParent(root.transform, false);
                rig.ConfigureHeadPoseDriver(head.AddComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>());
                var pointer = new GameObject("Swing ray");
                pointer.transform.SetParent(root.transform, false);
                var ray = BlockiversePlayModeSceneTestUtility.AddTestRay(pointer);
                ray.raycastMask = BlockiverseProject.PanelLayerMask;
                ray.enableUIInteraction = false;
                var bridge = root.AddComponent<BlockiverseCreativeInputBridge>();
                bridge.Configure(rig, ray, controller, sync);
                int clears = 0;
                bridge.MiningProgressCleared += () => clears++;
                var panel = new GameObject("Wrist") { layer = BlockiverseProject.PanelLayerIndex };
                panel.SetActive(false);
                panel.transform.SetParent(root.transform, false);
                panel.transform.localPosition = Vector3.forward;
                panel.AddComponent<UnityEngine.UIElements.UIDocument>().enabled = false;
                var collider = panel.AddComponent<BoxCollider>();
                collider.size = new Vector3(1, 1, .02f);
                panel.SetActive(true);
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                Assert.That(BlockiverseInputRig.RayTargetsUi(ray), Is.True);

                // Seed just the already-confirmed contact. Use the real XRI ray and
                // Update loop rather than depending on frame rate to time a stroke.
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(BlockiverseCreativeInputBridge);
                var updateBridge = type.GetMethod("Update", flags);
                type.GetField("swingCell", flags).SetValue(bridge, position);
                type.GetField("swingBlock", flags).SetValue(bridge, BlockRegistry.BranchwoodLog);
                var expiry = type.GetField("swingExpiry", flags);
                double deadline = Time.unscaledTimeAsDouble + 1.25;
                expiry.SetValue(bridge, deadline);
                updateBridge.Invoke(bridge, null);
                Assert.That(bridge.ReadAim(BlockiverseControllerRole.Right).Context.OverUi, Is.True);
                Assert.That(bridge.HarvestTarget, Is.EqualTo(position));
                Assert.That(clears, Is.Zero);
                Assert.That((double)expiry.GetValue(bridge), Is.EqualTo(deadline));
                expiry.SetValue(bridge, Time.unscaledTimeAsDouble);
                updateBridge.Invoke(bridge, null);
                Assert.That(clears, Is.EqualTo(1));
                Assert.That(bridge.HarvestTarget, Is.Null);
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.BranchwoodLog));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(actions);
                world.SetBlock(position, original);
                sceneBridge.enabled = true;
                menu.ShowTitleScreen();
            }
            yield return BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
        }

        static InputActionAsset CreateTestActions()
        {
            var actions = ScriptableObject.CreateInstance<InputActionAsset>();

            InputActionMap leftHand = actions.AddActionMap(BlockiverseInputActionNames.LeftHandMap);
            leftHand.AddAction(BlockiverseInputActionNames.Activate, InputActionType.Button, "<Gamepad>/leftShoulder");

            InputActionMap gameplay = actions.AddActionMap(BlockiverseInputActionNames.GameplayMap);
            gameplay.AddAction(BlockiverseInputActionNames.Menu, InputActionType.Button, "<Gamepad>/start");

            return actions;
        }

        static InputActionAsset CreateCreativeBindingActions()
        {
            var actions = ScriptableObject.CreateInstance<InputActionAsset>();

            InputActionMap leftHand = actions.AddActionMap(BlockiverseInputActionNames.LeftHandMap);
            leftHand.AddAction(BlockiverseInputActionNames.Select, InputActionType.Button, "<Gamepad>/leftTrigger");
            leftHand.AddAction(BlockiverseInputActionNames.Activate, InputActionType.Button, "<Gamepad>/leftShoulder");
            InputActionMap rightHand = actions.AddActionMap(BlockiverseInputActionNames.RightHandMap);
            rightHand.AddAction(BlockiverseInputActionNames.Select, InputActionType.Button, "<Gamepad>/rightTrigger");
            rightHand.AddAction(BlockiverseInputActionNames.Activate, InputActionType.Button, "<Gamepad>/rightShoulder");

            return actions;
        }
    }
}
