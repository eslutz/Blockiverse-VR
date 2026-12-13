using System.Collections;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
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
        public IEnumerator BlockEditingToggleHidesAndRestoresTheInteractionRayVisual()
        {
            var bridgeObject = new GameObject("Creative Input Bridge");
            var rayObject = new GameObject("Interaction Ray");
            var controllerObject = new GameObject("Creative Controller");

            try
            {
                rayObject.transform.SetParent(bridgeObject.transform);
                XRRayInteractor ray = rayObject.AddComponent<XRRayInteractor>();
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
                XRRayInteractor ray = rayObject.AddComponent<XRRayInteractor>();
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
            BlockiverseCreativeInputBridge[] bridges = Object.FindObjectsByType<BlockiverseCreativeInputBridge>(FindObjectsInactive.Include, FindObjectsSortMode.None);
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
