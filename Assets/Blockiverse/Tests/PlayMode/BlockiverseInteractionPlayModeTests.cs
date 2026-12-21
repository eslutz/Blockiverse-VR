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
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class BlockiverseInteractionPlayModeTests : InputTestFixture
    {
        static readonly MethodInfo CreativeInputBridgeUpdateMethod =
            typeof(BlockiverseCreativeInputBridge).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);

        [SetUp]
        public override void Setup()
        {
            base.Setup();
            BlockiverseRuntimeState.Reset();
        }

        [TearDown]
        public override void TearDown()
        {
            BlockiverseRuntimeState.Reset();
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator ConversationRayIgnoresSpeakerAndRestoresWorldHits()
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
                var buttons = Target(BlockiverseProject.ConversationLayerIndex, .86f);
                Physics.SyncTransforms();
                rig.InConversation = true;
                yield return null;
                yield return null;
                Assert.That(ray.TryGetCurrent3DRaycastHit(out var hit), Is.True);
                Assert.That(hit.collider, Is.SameAs(buttons));
                rig.InConversation = false;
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
            var panel = new GameObject("Hotbar panel");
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
            controller.SetBlockEditingEnabled(true);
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
            sceneBridge.Configure(rig, sceneBridge.InteractionRay, controller);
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
        public IEnumerator MenuDotSurvivesAnXriRendererResetOnEitherHand()
        {
            var rigObject = new GameObject("Pointer rig");
            var panel = new GameObject("Pointer surface");
            try
            {
                var rig = rigObject.AddComponent<BlockiverseInputRig>();
                var bridge = rigObject.AddComponent<BlockiverseCreativeInputBridge>();
                BlockiverseRuntimeState.SetRouterState(isGamePaused: true, allowWorldInput: false);
                panel.transform.position = new Vector3(10, 170, 11);
                panel.AddComponent<BoxCollider>().size = new Vector3(2, 2, .02f);
                XRRayInteractor Hand(float x)
                {
                    var obj = new GameObject("Hand");
                    obj.transform.SetParent(rigObject.transform);
                    obj.transform.position = new Vector3(x, 170, 10);
                    var ray = BlockiversePlayModeSceneTestUtility.AddTestRay(obj);
                    obj.AddComponent<LineRenderer>();
                    obj.AddComponent<XRInteractorLineVisual>();
                    obj.SetActive(false);
                    return ray;
                }
                var right = Hand(10.2f);
                var left = Hand(9.8f);
                foreach (var ray in new[] { right, left, right })
                {
                    ray.gameObject.SetActive(true);
                    var line = ray.GetComponent<LineRenderer>();
                    line.enabled = false; // XRInteractorLineVisual.OnDisable has just run.
                    bridge.Configure(rig, ray, null);
                    Physics.SyncTransforms();
                    yield return null;
                    yield return null;
                    Assert.That(ray.TryGetHitInfo(out _, out _, out _, out _), Is.True);
                    line.enabled = false; // Simulate XRI updating the renderer after the bridge.
                    typeof(BlockiverseCreativeInputBridge).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(bridge, null);
                    var dot = Dependency<Transform>(bridge, "pointerDot");
                    Assert.That(dot != null && dot.gameObject.activeSelf, Is.True);
                    Assert.That(dot.position.x, Is.EqualTo(ray.transform.position.x).Within(.01f));
                    ray.gameObject.SetActive(false);
                    yield return null;
                    Assert.That(dot.gameObject.activeSelf, Is.False);
                }
            }
            finally
            {
                Object.DestroyImmediate(rigObject);
                Object.DestroyImmediate(panel);
            }
        }

        [UnityTest]
        public IEnumerator TheResidentShoulderHitSetsTheDotBeforeTheWallForBothPointerSettings()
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
                var comfort = rigObject.AddComponent<BlockiverseComfortSettings>();
                comfort.DominantHand = BlockiverseControllerRole.Right;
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
                controller.SetBlockEditingEnabled(true);
                bridge.Configure(rig, ray, controller, sync);
                foreach (bool enabled in new[] { true, false })
                {
                    comfort.SurvivalPointerEnabled = enabled;
                    yield return null;
                    yield return null;
                    Assert.That(bridge.InteractionRay, Is.SameAs(ray));
                    Assert.That(ray.isActiveAndEnabled, Is.True);
                    Assert.That(rig.CanUseToolHand && controller.BlockEditingEnabled && BlockiverseRuntimeState.AllowWorldInput, Is.True,
                        $"tool={rig.CanUseToolHand} edit={controller.BlockEditingEnabled} world={BlockiverseRuntimeState.AllowWorldInput}");
                    Assert.That(actors, Has.Count.EqualTo(1));
                    Assert.That(ray.TryGetCurrent3DRaycastHit(out var hit), Is.True);
                    Assert.That(hit.collider.gameObject, Is.SameAs(wall));
                    Assert.That(bridge.PointedNpc?.Id, Is.EqualTo(7));
                    Assert.That(visual.enabled, Is.True);
                    var dot = Dependency<Transform>(bridge, "pointerDot");
                    Assert.That(dot != null && dot.gameObject.activeSelf, Is.True);
                    Assert.That(dot.position.z, Is.EqualTo(2.17f).Within(.03f));
                }
                wall.transform.position = new Vector3(2.81f, 161, 1.5f);
                Physics.SyncTransforms();
                yield return null;
                yield return null;
                Assert.That(bridge.PointedNpc, Is.Null);
                Assert.That(visual.enabled, Is.False);
                Assert.That(Dependency<Transform>(bridge, "pointerDot").gameObject.activeSelf, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(rigObject);
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(session);
            }
        }

        [UnityTest]
        public IEnumerator BlockEditingToggleHidesAndRestoresTheInteractionRayVisual()
        {
            var bridgeObject = new GameObject("Creative Input Bridge");
            var rayObject = new GameObject("Interaction Ray");
            var controllerObject = new GameObject("Creative Controller");

            try
            {
                rayObject.transform.SetParent(bridgeObject.transform);
                XRRayInteractor ray = BlockiversePlayModeSceneTestUtility.AddTestRay(rayObject);
                LineRenderer lineRenderer = rayObject.AddComponent<LineRenderer>();
                XRInteractorLineVisual lineVisual = rayObject.AddComponent<XRInteractorLineVisual>();
                CreativeInteractionController controller = controllerObject.AddComponent<CreativeInteractionController>();
                BlockiverseInputRig rig = bridgeObject.AddComponent<BlockiverseInputRig>();
                BlockiverseCreativeInputBridge bridge = bridgeObject.AddComponent<BlockiverseCreativeInputBridge>();

                lineRenderer.enabled = true;
                lineVisual.enabled = true;
                bridge.Configure(rig, ray, controller);

                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
                controller.SetBlockEditingEnabled(false);
                CreativeInputBridgeUpdateMethod.Invoke(bridge, null);

                Assert.That(lineRenderer.enabled, Is.False);
                Assert.That(lineVisual.enabled, Is.False);

                controller.SetBlockEditingEnabled(true);
                CreativeInputBridgeUpdateMethod.Invoke(bridge, null);

                Assert.That(lineRenderer.enabled, Is.True);
                Assert.That(lineVisual.enabled, Is.True);

                yield return null;
            }
            finally
            {
                Object.DestroyImmediate(bridgeObject);
                Object.DestroyImmediate(controllerObject);
            }
        }

        [UnityTest]
        public IEnumerator MenuModeKeepsInteractionRayVisualAtDefaultLengthWhenUiIsMissed()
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
                lineVisual.overrideInteractorLineLength = false;
                lineVisual.lineLength = 10.0f;

                BlockiverseRuntimeState.SetRouterState(isGamePaused: true, allowWorldInput: false);
                bridge.Configure(rig, ray, null);
                CreativeInputBridgeUpdateMethod.Invoke(bridge, null);
                yield return null;

                Assert.That(lineRenderer.enabled, Is.True);
                Assert.That(lineVisual.enabled, Is.True);
                Assert.That(lineVisual.overrideInteractorLineLength, Is.False,
                    "A menu-mode ray with no UI hit should keep the normal XRI line length; shortening it hides ray/menu alignment defects.");
                Assert.That(lineVisual.lineLength, Is.EqualTo(10.0f).Within(0.001f));

                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
                CreativeInputBridgeUpdateMethod.Invoke(bridge, null);

                Assert.That(lineVisual.overrideInteractorLineLength, Is.False,
                    "World/block interaction mode should restore the normal XRI line visual length behavior.");
                Assert.That(lineVisual.lineLength, Is.EqualTo(10.0f).Within(0.001f));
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

    public sealed class BlockiverseInteractionInputPlayModeTests : InputTestFixture
    {
        [SetUp]
        public override void Setup()
        {
            base.Setup();
            BlockiverseRuntimeState.Reset();
        }

        [TearDown]
        public override void TearDown()
        {
            BlockiverseRuntimeState.Reset();
            base.TearDown();
        }

        // The subject is BlockiverseInputRig, not either menu: support-grip (ScreensPressed) and
        // the menu button (MenuPressed) must reach two INDEPENDENT targets — the bug this guards
        // was one press toggling both. The fixture used to be the uGUI comfort menu and the
        // quick-menu presenter; plain toggles assert the same routing without pinning a VR input
        // regression test to whichever menu backend happens to be current.
        [UnityTest]
        public IEnumerator LeftActivateTogglesScreensHubWithoutTogglingComfortMenu()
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
                bool screensHubVisible = false;
                inputRig.MenuPressed.AddListener(() => comfortMenuVisible = !comfortMenuVisible);
                inputRig.ScreensPressed.AddListener(() => screensHubVisible = !screensHubVisible);

                Press(gamepad.leftShoulder);
                yield return null;

                Assert.That(screensHubVisible, Is.True);
                Assert.That(comfortMenuVisible, Is.False);

                Release(gamepad.leftShoulder);
                yield return null;
                Press(gamepad.startButton);
                yield return null;

                Assert.That(screensHubVisible, Is.True);
                Assert.That(comfortMenuVisible, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rigObject);
                UnityEngine.Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator RightSelectAndRightActivateRaiseCreativeEvents()
        {
            GameObject rigObject = new("Test Input Rig");
            InputActionAsset actions = CreateCreativeBindingActions();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            int breakPresses = 0;
            int placePresses = 0;

            try
            {
                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                inputRig.Configure(actions);
                // Place events are gated behind the menu router's world-input grant
                // since the M8.5 menu gate; simulate an active world session. The
                // sibling suppressed-state test keeps covering the gated behavior.
                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
                inputRig.BreakPressed.AddListener(() => breakPresses++);
                inputRig.PlacePressed.AddListener(() => placePresses++);

                Press(gamepad.rightTrigger);
                yield return null;
                Release(gamepad.rightTrigger);
                yield return null;

                Press(gamepad.rightShoulder);
                yield return null;
                Release(gamepad.rightShoulder);
                yield return null;

                Assert.That(breakPresses, Is.EqualTo(1));
                Assert.That(placePresses, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator RightSelectStillRaisesBreakEventWhileWorldInputIsSuppressed()
        {
            GameObject rigObject = new("Test Input Rig");
            InputActionAsset actions = CreateCreativeBindingActions();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            int breakPresses = 0;
            int breakReleases = 0;
            int placePresses = 0;

            try
            {
                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                inputRig.Configure(actions);
                inputRig.BreakPressed.AddListener(() => breakPresses++);
                inputRig.BreakReleased.AddListener(() => breakReleases++);
                inputRig.PlacePressed.AddListener(() => placePresses++);

                BlockiverseRuntimeState.SetRouterState(isGamePaused: true, allowWorldInput: false);

                Press(gamepad.rightTrigger);
                yield return null;
                Release(gamepad.rightTrigger);
                yield return null;

                Press(gamepad.rightShoulder);
                yield return null;

                Assert.That(breakPresses, Is.EqualTo(1),
                    "Menu-specific trigger fallbacks need the dominant trigger event even while world editing is suppressed.");
                Assert.That(breakReleases, Is.EqualTo(1));
                Assert.That(placePresses, Is.EqualTo(0),
                    "World edit/use actions should remain suppressed while routed menus are active.");
            }
            finally
            {
                Object.DestroyImmediate(rigObject);
                Object.DestroyImmediate(actions);
            }
        }

        [UnityTest]
        public IEnumerator SurvivalRayKeepsBareTriggerMiningAndCancelsOnLostAimOrSelection()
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
                sync.SetMode(PlayerModeState.Survival);
                controller.SetBlockEditingEnabled(true);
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
                settings.ToggleToMineEnabled = false;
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

                Assert.That(settings.MiningMethod, Is.EqualTo(SurvivalMiningMethod.Swing));
                Press(gamepad.rightTrigger);
                yield return null;
                yield return null;
                Assert.That(progress, Is.Zero, "A distant trigger press must not mine in Swing mode.");
                Release(gamepad.rightTrigger);
                yield return null;
                settings.MiningMethod = SurvivalMiningMethod.Trigger;
                Press(gamepad.rightTrigger);
                yield return null;
                yield return null;
                Assert.That(progress, Is.GreaterThan(0), "Plain trigger must mine with placement preview hidden.");
                rayObject.transform.rotation = Quaternion.Euler(0, 90, 0);
                yield return null;
                yield return null;
                Assert.That(bridge.HarvestTarget.HasValue, Is.False);
                Assert.That(clears, Is.EqualTo(1));
                Release(gamepad.rightTrigger);
                rayObject.transform.rotation = Quaternion.identity;
                yield return null;
                yield return null;
                Press(gamepad.rightTrigger);
                yield return null;
                sync.SetSelectedHotbarSlot(1);
                yield return null;
                Assert.That(clears, Is.EqualTo(2));
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.BranchwoodLog));
                Release(gamepad.rightTrigger);

                // A rejected use at full health cannot spill through into mining.
                var health = Object.FindAnyObjectByType<SurvivalVitalsRuntime>().Vitals;
                Press(gamepad.rightShoulder);
                yield return null;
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
                Release(gamepad.rightShoulder);
                yield return null;

                sync.SetSelectedHotbarSlot(0);
                Press(gamepad.rightTrigger);
                float limit = Time.realtimeSinceStartup + 8f;
                while (world.GetBlock(position) != BlockRegistry.Air && Time.realtimeSinceStartup < limit)
                    yield return null;
                Release(gamepad.rightTrigger);
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.Air));
                Assert.That(sync.LocalInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(logs + 1));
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
                sync.SetMode(PlayerModeState.Survival);
                controller.SetBlockEditingEnabled(true);
                world.SetBlock(position, BlockRegistry.BranchwoodLog);
                root.transform.position = new Vector3(3.5f, 3.5f, 3.5f);
                var settings = root.AddComponent<BlockiverseComfortSettings>();
                settings.MiningMethod = SurvivalMiningMethod.Swing;
                var rig = root.AddComponent<BlockiverseInputRig>();
                rig.Configure(actions);
                var head = new GameObject("Tracked head");
                head.transform.SetParent(root.transform, false);
                rig.ConfigureHeadPoseDriver(head.AddComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>());
                var pointer = new GameObject("Swing ray");
                pointer.transform.SetParent(root.transform, false);
                var ray = BlockiversePlayModeSceneTestUtility.AddTestRay(pointer);
                ray.raycastMask = 1 << 2;
                ray.enableUIInteraction = false;
                var bridge = root.AddComponent<BlockiverseCreativeInputBridge>();
                bridge.Configure(rig, ray, controller, sync);
                int clears = 0;
                bridge.MiningProgressCleared += () => clears++;
                var panel = new GameObject("Hotbar") { layer = 2 };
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
                Assert.That(type.GetProperty("WorldActionAllowed", flags).GetValue(bridge), Is.False);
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

            InputActionMap rightHand = actions.AddActionMap(BlockiverseInputActionNames.RightHandMap);
            rightHand.AddAction(BlockiverseInputActionNames.Select, InputActionType.Button, "<Gamepad>/rightTrigger");
            rightHand.AddAction(BlockiverseInputActionNames.Activate, InputActionType.Button, "<Gamepad>/rightShoulder");

            return actions;
        }
    }
}
