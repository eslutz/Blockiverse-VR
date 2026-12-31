using System.IO;
using System.Linq;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.UI;
using Blockiverse.VR;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.UI;
using UnityEngine.UI;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseRigPrefabTests
    {
        [Test]
        public void ViewerTracksTypedOriginAndRejectsBrokenBindings()
        {
            var root = new GameObject("Test rig");
            root.SetActive(false);
            try
            {
                var xr = root.AddComponent<XROrigin>();
                var host = root.AddComponent<UiToolkitMenuHost>();
                host.Configure(root.AddComponent<BlockiverseMenuController>());
                var offset = new GameObject("Camera Offset");
                offset.transform.SetParent(root.transform, false);
                xr.CameraFloorOffsetObject = offset;
                Assert.That(host.TryResolveViewer(out _), Is.False);
                var camera = new GameObject("Main Camera").AddComponent<Camera>();
                camera.transform.SetParent(offset.transform, false);
                xr.Camera = camera;
                offset.name = "Tracking space";
                camera.name = "Eyes";
                Assert.That(host.TryResolveViewer(out var viewer), Is.True);
                Assert.That(viewer, Is.SameAs(camera.transform));
                camera.transform.SetParent(root.transform, false);
                Assert.That(host.TryResolveViewer(out _), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }


        [Test]
        public void BootLocomotionAndInventoryShareTheSceneWorld()
        {
            Scene scene = SceneManager.GetSceneByPath(BlockiverseProject.BootScenePath);
            bool opened = !scene.isLoaded;
            if (opened)
                scene = EditorSceneManager.OpenScene(BlockiverseProject.BootScenePath, OpenSceneMode.Additive);
            try
            {
                GameObject[] roots = scene.GetRootGameObjects();
                T Single<T>() where T : Component => roots
                    .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();
                static Object Reference(Component target, string field)
                {
                    using var data = new SerializedObject(target);
                    var property = data.FindProperty(field);
                    Assert.That(property, Is.Not.Null, $"{target.GetType().Name}.{field}");
                    return property.objectReferenceValue;
                }

                var world = Single<CreativeWorldManager>();
                var sync = Single<MultiplayerSurvivalSync>();
                var swim = Single<BlockiverseSwimProvider>();
                var flight = Single<BlockiverseCreativeFlightController>();
                Assert.That(Reference(sync, "worldManagerObject"), Is.EqualTo(world));
                Assert.That(Reference(swim, "worldManager"), Is.EqualTo(world));
                Assert.That(Reference(Single<BlockiverseWorldPresentation>(), "localViewer"),
                    Is.EqualTo(swim.GetComponent<XROrigin>().Camera));
                Assert.That(Reference(swim, "headTransform"), Is.EqualTo(swim.GetComponent<XROrigin>().Camera.transform));
                Assert.That(Reference(flight, "worldManager"), Is.EqualTo(world));
                Assert.That(Reference(flight, "survivalSync"), Is.EqualTo(sync));

                var input = Single<BlockiverseInputRig>();
                var menu = Single<BlockiverseMenuController>();
                var session = Single<BlockiverseWorldSessionController>();
                var network = Single<BlockiverseNetworkSession>();
                var authority = Single<MultiplayerChunkAuthoritySync>();
                var vitals = Single<SurvivalVitalsRuntime>();
                var persistence = Single<MultiplayerWorldPersistence>();
                Assert.That(Reference(menu, "serializedInputRig"), Is.EqualTo(input));
                Assert.That(Reference(menu, "networkSession"), Is.EqualTo(network));
                Assert.That(Reference(session, "serializedInputRig"), Is.EqualTo(input));
                Assert.That(Reference(session, "menuController"), Is.EqualTo(menu));
                Assert.That(Reference(session, "worldManager"), Is.EqualTo(world));
                Assert.That(Reference(session, "survivalSync"), Is.EqualTo(sync));
                Assert.That(Reference(session, "chunkAuthoritySync"), Is.EqualTo(authority));
                Assert.That(Reference(session, "vitalsRuntime"), Is.EqualTo(vitals));
                Assert.That(Reference(vitals, "worldManager"), Is.EqualTo(world));
                Assert.That(Reference(vitals, "characterController"), Is.EqualTo(Single<CharacterController>()));
                Assert.That(Reference(vitals, "survivalSync"), Is.EqualTo(sync));
                Assert.That(Reference(persistence, "survivalSync"), Is.EqualTo(sync));
                Assert.That(Reference(persistence, "chunkAuthoritySync"), Is.EqualTo(authority));
                Assert.That(Reference(persistence, "session"), Is.EqualTo(network));

                var dynamics = Single<EnvironmentDynamicsController>();
                var lighting = Single<BlockiverseLightingCycleController>();
                var water = Single<BlockiverseWaterView>();
                var weather = Single<WeatherFeedbackController>();
                var bridge = Single<SurvivalFeedbackBridge>();
                var gait = Single<BlockiverseGaitCycle>();
                var ui = Single<UiToolkitMenuHost>();
                var xr = Single<XROrigin>();
                Assert.That(ui.TryResolveViewer(out var viewer), Is.True);
                Assert.That(viewer, Is.SameAs(xr.Camera.transform));
                Assert.That(Reference(world, "survivalSyncForLoot"), Is.EqualTo(sync));
                Assert.That(Reference(Single<BlockiverseCreativeInputBridge>(), "survivalSync"), Is.EqualTo(sync));
                Assert.That(Reference(Single<BlockiverseHandLightDriver>(), "worldManager"), Is.EqualTo(world));
                Assert.That(Reference(Single<BlockiverseEquippedToolPresenter>(), "survival"), Is.EqualTo(sync));
                Assert.That(Reference(bridge, "session"), Is.EqualTo(network));
                Assert.That(Reference(bridge, "survivalSync"), Is.EqualTo(sync));
                Assert.That(Reference(bridge, "vitalsRuntime"), Is.EqualTo(vitals));
                Assert.That(Reference(bridge, "audioCuePlayer"), Is.EqualTo(Single<BlockiverseAudioCuePlayer>()));
                Assert.That(Reference(bridge, "vfxCuePlayer"), Is.EqualTo(Single<BlockiverseVfxCuePlayer>()));
                Assert.That(Reference(weather, "worldManager"), Is.EqualTo(world));
                Assert.That(Reference(weather, "environmentDynamics"), Is.EqualTo(dynamics));
                Assert.That(Reference(weather, "lightingCycle"), Is.EqualTo(lighting));
                Assert.That(Reference(lighting, "environmentSource"), Is.EqualTo(world));
                Assert.That(Reference(lighting, "waterView"), Is.EqualTo(water));
                Assert.That(Reference(water, "worldManager"), Is.EqualTo(world));
                Assert.That(Reference(Single<BlockiverseMusicController>(), "worldManager"), Is.EqualTo(world));
                Assert.That(Reference(Single<BlockiverseLocomotionFeedback>(), "gaitCycle"), Is.EqualTo(gait));
                Assert.That(Single<BlockiverseHeightReset>(), Is.Not.Null);
                Assert.That(Reference(ui, "menuController"), Is.EqualTo(menu));
                // Both target labels share one document. The generated hierarchy
                // must wire both hands to the same panel layer on every surface.
                var panels = ui.GetComponentsInChildren<UiToolkitScreenController>(true);
                Assert.That(panels, Has.Length.EqualTo(23));
                Assert.That(panels.Select(panel => panel.GetComponent<UnityEngine.UIElements.UIDocument>()
                    .visualTreeAsset).Distinct().Count(), Is.EqualTo(22));
                foreach (var panel in panels)
                {
                    Assert.That(Reference(panel, "host"), Is.EqualTo(ui), panel.name);
                    var declaration = panel.GetType().GetCustomAttribute<UiToolkitScreenAttribute>();
                    var doc = panel.GetComponent<UnityEngine.UIElements.UIDocument>();
                    Assert.That(AssetDatabase.GetAssetPath(doc.visualTreeAsset),
                        Is.EqualTo(declaration.DocumentAssetPath), panel.name);
                    Assert.That(panel.gameObject.layer, Is.EqualTo(BlockiverseProject.PanelLayerIndex), panel.name);
                    var colliders = panel.GetComponents<Collider>();
                    Assert.That(colliders, Has.Length.EqualTo(declaration.NonInteractive ? 0 : 1), panel.name);
                    if (declaration.NonInteractive) continue;
                    var surface = colliders.Single();
                    Assert.That(Reference(panel, "panelCollider"), Is.EqualTo(surface), panel.name);
                    Assert.That(surface, Is.TypeOf<BoxCollider>(), panel.name);
                    Assert.That(surface.isTrigger, Is.True, panel.name);
                    Assert.That(surface.enabled, Is.False, panel.name);
                }
                var pointers = input.GetComponentsInChildren<XRRayInteractor>(true)
                    .Where(ray => ray.enableUIInteraction).ToArray();
                Assert.That(pointers, Has.Length.EqualTo(2));
                foreach (var ray in pointers)
                    Assert.That(ray.raycastMask.value & (1 << BlockiverseProject.PanelLayerIndex), Is.Not.Zero);
            }
            finally
            {
                if (opened)
                    EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }

        [Test]
        public void AdditiveWorldCannotReconfigureAnotherWorldsSunOrClock()
        {
            Scene first = SceneManager.GetSceneByPath(BlockiverseProject.BootScenePath);
            Scene second = SceneManager.GetSceneByPath(BlockiverseProject.MultiplayerTestScenePath);
            bool openedFirst = !first.isLoaded;
            bool openedSecond = !second.isLoaded;
            try
            {
                if (openedFirst)
                    first = EditorSceneManager.OpenScene(BlockiverseProject.BootScenePath, OpenSceneMode.Additive);
                if (openedSecond)
                    second = EditorSceneManager.OpenScene(BlockiverseProject.MultiplayerTestScenePath, OpenSceneMode.Additive);
                static CreativeWorldManager GetWorld(Scene scene) => scene.GetRootGameObjects()
                    .Select(root => root.GetComponent<CreativeWorldManager>()).Single(world => world != null);

                var a = GetWorld(first);
                var b = GetWorld(second);
                var firstLight = BlockiverseLightingRuntime.EnsureSceneLighting(a);
                var secondLight = BlockiverseLightingRuntime.EnsureSceneLighting(b);
                Assert.That(firstLight.gameObject.scene, Is.EqualTo(first));
                Assert.That(secondLight.gameObject.scene, Is.EqualTo(second));
                Assert.That(secondLight.Clock, Is.Not.SameAs(firstLight.Clock));
                Assert.That(BlockiverseLightingRuntime.EnsureSceneLighting(a), Is.SameAs(firstLight));
            }
            finally
            {
                if (openedSecond && second.isLoaded)
                    EditorSceneManager.CloseScene(second, removeScene: true);
                if (openedFirst && first.isLoaded)
                    EditorSceneManager.CloseScene(first, removeScene: true);
            }
        }

        const string ControllerRayOriginName = "Ray Origin";

        // Action names the asset must not carry. Nothing reads them, so they have no
        // BlockiverseInputActionNames constant.
        const string RetiredJumpAction = "Jump";
        const string RetiredUndoAction = "Undo";

        [Test]
        public void ShortPointerPreservesInteractionReach()
        {
            var hand = new GameObject("Pointer test");
            hand.SetActive(false);
            try
            {
                var ray = hand.AddComponent<XRRayInteractor>();
                var visual = hand.AddComponent<XRInteractorLineVisual>();
                ray.maxRaycastDistance = 5f;
                BlockiverseRayDefaults.StylePointer(ray);
                Assert.That(visual.overrideInteractorLineLength, Is.True);
                Assert.That(visual.lineLength, Is.EqualTo(.18f));
                Assert.That(ray.maxRaycastDistance, Is.EqualTo(5f));
            }
            finally { Object.DestroyImmediate(hand); }
        }

        [Test]
        public void InteractionRaysAreOnMainCameraLayerPath()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);
            Transform cameraOffset = prefab.transform.Find("Camera Offset");
            Transform leftRay = cameraOffset.Find("Left Controller/Interaction Ray");
            Transform rightRay = cameraOffset.Find("Right Controller/Interaction Ray");

            // Pointers and panels share the main camera's late transparent pass. Check the
            // actual culling mask to catch either the camera or the pointer moving off it.
            Camera main = prefab.GetComponent<XROrigin>().Camera;
            Assert.That(main, Is.Not.Null);
            foreach (Transform ray in new[] { leftRay, rightRay })
            {
                Assert.That(ray, Is.Not.Null);
                int layer = 1 << ray.gameObject.layer;
                Assert.That(layer, Is.EqualTo(BlockiverseProject.InteractionLayerMask), ray.parent.name);
                Assert.That(main.cullingMask & layer, Is.Not.Zero, ray.parent.name);
                Assert.That(layer & (BlockiverseProject.CompositionUiLayerMask |
                    BlockiverseProject.XrVisualProjectionLayerMask | BlockiverseProject.MirrorAvatarLayerMask),
                    Is.Zero, "Pointers belong to the main eye path only.");
            }
        }

        [Test]
        public void StartupExecutionOrderCentersRigBeforeMenusRoute()
        {
            DefaultExecutionOrder anchorOrder = typeof(BlockiversePlayerRigAnchor)
                .GetCustomAttribute<DefaultExecutionOrder>();
            DefaultExecutionOrder worldOrder = typeof(CreativeWorldManager)
                .GetCustomAttribute<DefaultExecutionOrder>();
            DefaultExecutionOrder menuOrder = typeof(BlockiverseMenuController)
                .GetCustomAttribute<DefaultExecutionOrder>();

            int resolvedMenuOrder = menuOrder != null ? menuOrder.order : 0;

            Assert.That(anchorOrder, Is.Not.Null,
                "The rig anchor must register before CreativeWorldManager.Awake positions the player at the menu mini-world spawn.");
            Assert.That(worldOrder, Is.Not.Null,
                "The generated default world must initialize before routed menus recenter from the headset pose.");
            Assert.That(anchorOrder.order, Is.LessThan(worldOrder.order),
                "The rig anchor must be available before default-world spawn positioning runs.");
            Assert.That(worldOrder.order, Is.LessThan(resolvedMenuOrder),
                "Default-world spawn positioning must finish before title/settings menus route and recenter.");
        }

        [Test]
        public void XrRigPrefabIsWiredForQuestControllerAnchorsAndHaptics()
{
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.GetComponent<BlockiverseInputRig>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<BlockiverseComfortTransition>(), Is.Not.Null);
            Assert.That(prefab.transform.Find("Camera Offset/Left Controller"), Is.Not.Null);
            Assert.That(prefab.transform.Find("Camera Offset/Right Controller"), Is.Not.Null);

            BlockiverseControllerAnchor[] anchors = prefab
                .GetComponentsInChildren<BlockiverseControllerAnchor>(true);
            BlockiverseControllerHaptics[] haptics = prefab
                .GetComponentsInChildren<BlockiverseControllerHaptics>(true);

            Assert.That(anchors, Has.Length.EqualTo(2));
            Assert.That(haptics, Has.Length.EqualTo(2));
            Assert.That(anchors.Select(anchor => anchor.Role), Is.EquivalentTo(new[]
            {
                BlockiverseControllerRole.Left,
                BlockiverseControllerRole.Right
            }));
            Assert.That(haptics.Select(controllerHaptics => controllerHaptics.Role), Is.EquivalentTo(new[]
            {
                BlockiverseControllerRole.Left,
                BlockiverseControllerRole.Right
            }));

            AssertController(prefab, "Left Controller", BlockiverseControllerRole.Left);
            AssertController(prefab, "Right Controller", BlockiverseControllerRole.Right);
        }

        [Test]
        public void XrRigRuntimeRepairsHeadPoseDriverAndXriLocomotionProviders()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            GameObject instance = Object.Instantiate(prefab);

            try
            {
                BlockiverseInputRig inputRig = instance.GetComponent<BlockiverseInputRig>();
                inputRig?.RepairRuntimeTracking();

                XRBodyTransformer bodyTransformer = instance.GetComponent<XRBodyTransformer>();
                LocomotionMediator mediator = instance.GetComponent<LocomotionMediator>();
                ContinuousMoveProvider continuousMove = instance.GetComponent<ContinuousMoveProvider>();
                SnapTurnProvider snapTurn = instance.GetComponent<SnapTurnProvider>();
                TeleportationProvider teleport = instance.GetComponent<TeleportationProvider>();
                ContinuousTurnProvider continuousTurn = instance.GetComponent<ContinuousTurnProvider>();
                GravityProvider gravityProvider = instance.GetComponent<GravityProvider>();
                JumpProvider jumpProvider = instance.GetComponent<JumpProvider>();
                CharacterController characterController = instance.GetComponent<CharacterController>();
                BlockiverseComfortTransition comfortTransition = instance.GetComponent<BlockiverseComfortTransition>();
                TrackedPoseDriver poseDriver = inputRig?.HeadPoseDriver;
                BlockiverseFoveatedRenderingController foveatedRenderingController =
                    inputRig?.FoveatedRenderingController;

                Assert.That(inputRig, Is.Not.Null);
                Assert.That(bodyTransformer, Is.Not.Null);
                Assert.That(mediator, Is.Not.Null);
                Assert.That(continuousMove, Is.Not.Null);
                Assert.That(snapTurn, Is.Not.Null);
                Assert.That(teleport, Is.TypeOf<BlockiverseTeleportationProvider>());
                Assert.That(instance.GetComponents<TeleportationProvider>(), Has.Length.EqualTo(1));
                Assert.That(inputRig.BodyTransformer, Is.SameAs(bodyTransformer));
                Assert.That(inputRig.LocomotionMediator, Is.SameAs(mediator));
                Assert.That(inputRig.ContinuousMoveProvider, Is.SameAs(continuousMove));
                Assert.That(inputRig.SnapTurnProvider, Is.SameAs(snapTurn));
                Assert.That(inputRig.TeleportationProvider, Is.SameAs(teleport));
                Assert.That(continuousMove.mediator, Is.SameAs(mediator));
                Assert.That(snapTurn.mediator, Is.SameAs(mediator));
                Assert.That(snapTurn.enableTurnAround, Is.True, "Comfort defaults must expose the stick-down 180 degree turn-around option.");
                Assert.That(teleport.mediator, Is.SameAs(mediator));
                Assert.That(continuousTurn, Is.Not.Null);
                Assert.That(inputRig.ContinuousTurnProvider, Is.SameAs(continuousTurn));
                Assert.That(continuousTurn.mediator, Is.SameAs(mediator));
                // Gravity + physics-based jumping: CharacterController gives the player a
                // collision capsule, GravityProvider applies gravity via sphere-cast grounding,
                // and JumpProvider drives kinematic jump arcs with coyote time.
                Assert.That(characterController, Is.Not.Null, "Rig must have a CharacterController for physics-based locomotion.");
                Assert.That(gravityProvider, Is.Not.Null, "Rig must have a GravityProvider for falling off edges.");
                Assert.That(jumpProvider, Is.Not.Null, "Rig must have a JumpProvider for jumping.");
                Assert.That(comfortTransition, Is.Not.Null, "Rig repair must preserve the comfort fade transition for load and respawn jumps.");
                Assert.That(inputRig.CharacterController, Is.SameAs(characterController));
                Assert.That(inputRig.GravityProvider, Is.SameAs(gravityProvider));
                Assert.That(inputRig.JumpProvider, Is.SameAs(jumpProvider));
                Assert.That(foveatedRenderingController, Is.Not.Null, "Rig repair must enable fixed foveated rendering for Quest builds.");
                Assert.That(
                    foveatedRenderingController.FoveatedRenderingLevel,
                    Is.EqualTo(BlockiverseFoveatedRenderingController.DefaultFoveatedRenderingLevel));
                Assert.That(gravityProvider.mediator, Is.SameAs(mediator));
                Assert.That(gravityProvider.enabled, Is.True);
                Assert.That(gravityProvider.useGravity, Is.True);
                Assert.That(gravityProvider.useLocalSpaceGravity, Is.True);
                AssertGravityUsesVoxelTerrainMask(gravityProvider);
                Assert.That(jumpProvider.mediator, Is.SameAs(mediator));
                Assert.That(jumpProvider.disableGravityDuringJump, Is.False);
                Assert.That(jumpProvider.inAirJumpCount, Is.EqualTo(0));
                AssertJumpProviderUsesGatedInput(jumpProvider);
                Assert.That(poseDriver, Is.Not.Null);
                Assert.That(poseDriver.enabled, Is.True);
                Assert.That(poseDriver.updateType, Is.EqualTo(TrackedPoseDriver.UpdateType.UpdateAndBeforeRender));
                Assert.That(poseDriver.trackingType, Is.EqualTo(TrackedPoseDriver.TrackingType.RotationAndPosition));
                AssertBinding(poseDriver.positionInput, "<XRHMD>/centerEyePosition");
                AssertBinding(poseDriver.rotationInput, "<XRHMD>/centerEyeRotation");
                AssertBinding(poseDriver.trackingStateInput, "<XRHMD>/trackingState");

                AssertControllerPoseDriver(instance, "Left Controller", "<XRController>{LeftHand}/devicePosition", "<XRController>{LeftHand}/deviceRotation");
                AssertControllerPoseDriver(instance, "Right Controller", "<XRController>{RightHand}/devicePosition", "<XRController>{RightHand}/deviceRotation");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        // Was XrRigPrefabIsWiredForComfortSettingsMenu. The uGUI Comfort Settings Menu object is
        // no longer generated (ComfortSettingsScreenController owns that screen, and
        // Toolkit/ComfortSettingsScreenEditModeTests covers its controls), but the half of this
        // test that pins the RIG is untouched: the comfort-first defaults it ships with, the
        // eye-height offset, and the rule that hardware Menu carries no persistent listener.
        [Test]
        public void XrRigPrefabShipsComfortFirstDefaultsAndRoutesHardwareMenuAtRuntime()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            BlockiverseInputRig inputRig = prefab.GetComponent<BlockiverseInputRig>();
            XROrigin origin = prefab.GetComponent<XROrigin>();
            BlockiverseComfortSettings settings = prefab.GetComponent<BlockiverseComfortSettings>();
            BlockiverseDominantHandResolver dominantHandResolver = prefab.GetComponent<BlockiverseDominantHandResolver>();

            Assert.That(inputRig, Is.Not.Null);
            Assert.That(origin, Is.Not.Null);
            Assert.That(settings, Is.Not.Null);
            Assert.That(dominantHandResolver, Is.Not.Null);
            Assert.That(settings.VignetteEnabled, Is.True, "Generated rig should ship the comfort-first motion vignette on; it only renders during locomotion so the static title/menu stays readable.");
            Assert.That(settings.Shading, Is.EqualTo(ComfortShading.Light));
            Assert.That(origin.CameraYOffset, Is.EqualTo(BlockiverseComfortSettings.FixedStandingEyeHeight).Within(0.01f));
            Assert.That(inputRig.MenuPressed.GetPersistentEventCount(), Is.EqualTo(0),
                "Hardware Menu is routed by BlockiverseMenuController at runtime; persistent comfort toggles double-handle pause/back.");
        }

        [Test]
        public void XrRigPrefabHasComfortTunnelingVignetteWiredToLocomotion()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            TunnelingVignetteController vignette = prefab.GetComponentInChildren<TunnelingVignetteController>(true);
            MeshRenderer vignetteRenderer = vignette != null ? vignette.GetComponent<MeshRenderer>() : null;

            Assert.That(vignette, Is.Not.Null, "Rig should carry a TunnelingVignetteController for comfort.");
            Assert.That(vignette.GetComponent<MeshFilter>()?.sharedMesh, Is.Not.Null, "Vignette mesh must be imported from the sample.");
            Assert.That(vignetteRenderer?.sharedMaterial, Is.Not.Null, "Vignette material must be assigned.");
            Assert.That(vignetteRenderer.enabled, Is.False, "Disabled comfort vignette must not render over the menu before locomotion.");
            Assert.That(vignette.defaultParameters.apertureSize, Is.EqualTo(1.0f).Within(0.001f), "Startup vignette aperture should be fully open until intentional locomotion.");
            Assert.That(
                vignette.locomotionVignetteProviders,
                Has.All.Matches<LocomotionVignetteProvider>(p => p.enabled && p.locomotionProvider != null),
                "Every vignette provider must be enabled and reference a locomotion provider.");

            var providerTypes = vignette.locomotionVignetteProviders
                .Select(provider => provider.locomotionProvider.GetType())
                .ToList();

            // Continuous motions and teleport mask intentional vection/viewpoint jumps. Snap turn,
            // gravity, and jump are excluded so the vignette does not close while the title/menu rig
            // is idle, settling, or performing a discrete comfort turn.
            Assert.That(providerTypes, Has.Count.GreaterThanOrEqualTo(3));
            Assert.That(providerTypes, Contains.Item(typeof(ContinuousMoveProvider)));
            Assert.That(providerTypes, Contains.Item(typeof(ContinuousTurnProvider)));
            Assert.That(providerTypes, Contains.Item(typeof(BlockiverseTeleportationProvider)));
            Assert.That(providerTypes, Contains.Item(typeof(BlockiverseCreativeFlightController)));
            Assert.That(providerTypes, Has.No.Member(typeof(SnapTurnProvider)));
            Assert.That(providerTypes, Has.No.Member(typeof(GravityProvider)));
            Assert.That(providerTypes, Has.No.Member(typeof(JumpProvider)));
        }

        [Test]
        public void XrRigPrefabShowsFallbackHandsUntilLocalMetaAvatarIsReady()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            GameObject instance = Object.Instantiate(prefab);

            try
            {
                BlockiverseNetworkAvatarRig avatarRig = instance.GetComponent<BlockiverseNetworkAvatarRig>();

                Assert.That(avatarRig, Is.Not.Null);
                Assert.That(avatarRig.FirstPersonFallbackVisualsEnabled, Is.True);

                avatarRig.SetMetaAvatarAvailable(false);
                avatarRig.RefreshAvatarMode();

                Renderer[] renderers = avatarRig.FallbackRoot.GetComponentsInChildren<Renderer>(includeInactive: true);

                Assert.That(renderers, Has.Some.Matches<Renderer>(renderer =>
                    renderer.transform.name == "Fallback Left Hand" && renderer.enabled));
                Assert.That(renderers, Has.Some.Matches<Renderer>(renderer =>
                    renderer.transform.name == "Fallback Right Hand" && renderer.enabled));
                Assert.That(renderers, Has.None.Matches<Renderer>(renderer =>
                    renderer.transform.name == "Fallback Head" && renderer.enabled));
                Assert.That(renderers, Has.None.Matches<Renderer>(renderer =>
                    renderer.transform.name == "Fallback Body" && renderer.enabled));
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void CreativeInputBridgeKeepsWorldSpaceMenuRayAtGameplayLength()
        {
            GameObject root = new("Menu Ray Test");

            try
            {
                BlockiverseRuntimeState.SetRouterState(isGamePaused: true, allowWorldInput: false);

                GameObject rayObject = new("Interaction Ray");
                rayObject.transform.SetParent(root.transform, worldPositionStays: false);
                XRRayInteractor ray = rayObject.AddComponent<XRRayInteractor>();
                LineRenderer lineRenderer = rayObject.AddComponent<LineRenderer>();
                XRInteractorLineVisual lineVisual = rayObject.AddComponent<XRInteractorLineVisual>();
                CreativeInteractionController interactionController = root.AddComponent<CreativeInteractionController>();
                BlockiverseCreativeInputBridge bridge = root.AddComponent<BlockiverseCreativeInputBridge>();

                lineRenderer.enabled = true;
                lineVisual.enabled = true;
                lineVisual.overrideInteractorLineLength = false;
                lineVisual.lineLength = CreativeInteractionController.MaxBlockInteractionReachMeters;

                bridge.Configure(null, ray, interactionController);

                Assert.That(lineRenderer.enabled, Is.True, "Menus need the ray visual even while world input is blocked.");
                Assert.That(lineVisual.enabled, Is.True, "Menus need the XRI line visual even while world input is blocked.");
                Assert.That(lineVisual.overrideInteractorLineLength, Is.False,
                    "World-space XR menus should keep the controller ray at its normal gameplay length.");
                Assert.That(lineVisual.lineLength, Is.EqualTo(CreativeInteractionController.MaxBlockInteractionReachMeters).Within(0.001f));
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void PartialRayRigUsesPresentHandWithoutBorrowingItOrRescanningEveryUpdate()
        {
            var root = new GameObject("Partial Ray Rig");
            root.SetActive(false);
            try
            {
                var rig = root.AddComponent<BlockiverseInputRig>();
                var offHand = AddMediator(root, BlockiverseControllerRole.Left);
                var bridge = root.AddComponent<BlockiverseCreativeInputBridge>();
                bridge.Configure(rig, null, null);
                MethodInfo refresh = RayRefresh();
                int lookups = bridge.InteractionRayDiscoveryCount;
                for (int i = 0; i < 50; i++)
                    refresh.Invoke(bridge, null);

                Assert.That(bridge.InteractionRayDiscoveryCount, Is.EqualTo(lookups));
                Assert.That(bridge.RayFor(BlockiverseControllerRole.Left), Is.SameAs(offHand.InteractionRay));
                Assert.That(bridge.RayFor(BlockiverseControllerRole.Right), Is.Null,
                    "The right trigger must not act through the other controller's ray.");

                var tool = AddMediator(root, BlockiverseControllerRole.Right);
                bridge.InvalidateInteractionRayCache();
                refresh.Invoke(bridge, null);
                Assert.That(bridge.RayFor(BlockiverseControllerRole.Right), Is.SameAs(tool.InteractionRay));
                Assert.That(bridge.InteractionRayDiscoveryCount, Is.EqualTo(lookups + 1));

                Object.DestroyImmediate(tool.gameObject);
                refresh.Invoke(bridge, null);
                Assert.That(bridge.RayFor(BlockiverseControllerRole.Right), Is.Null);
                Assert.That(offHand.InteractionRay, Is.Not.Null);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void InvalidatedRayCacheReplacesAStillLiveRayAndRecoversADestroyedRay()
        {
            var root = new GameObject("Ray Rewire");
            root.SetActive(false);
            try
            {
                var rig = root.AddComponent<BlockiverseInputRig>();
                AddMediator(root, BlockiverseControllerRole.Left);
                var tool = AddMediator(root, BlockiverseControllerRole.Right);
                var bridge = root.AddComponent<BlockiverseCreativeInputBridge>();
                bridge.Configure(rig, null, null);
                MethodInfo refresh = RayRefresh();
                XRRayInteractor original = tool.InteractionRay;
                Assert.That(bridge.RayFor(BlockiverseControllerRole.Right), Is.SameAs(original));

                var replacement = new GameObject("Replacement");
                replacement.transform.SetParent(tool.transform, false);
                var next = replacement.AddComponent<XRRayInteractor>();
                tool.Configure(rig, null, next, null, BlockiverseControllerRole.Right);
                bridge.InvalidateInteractionRayCache();
                refresh.Invoke(bridge, null);
                Assert.That(bridge.RayFor(BlockiverseControllerRole.Right), Is.SameAs(next));

                Object.DestroyImmediate(replacement);
                tool.Configure(rig, null, original, null, BlockiverseControllerRole.Right);
                refresh.Invoke(bridge, null);
                Assert.That(bridge.RayFor(BlockiverseControllerRole.Right), Is.SameAs(original),
                    "Unity destroyed objects compare equal to null but keep a managed reference.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static BlockiverseLocomotionRayMediator AddMediator(GameObject root, BlockiverseControllerRole hand)
        {
            var child = new GameObject(hand.ToString());
            child.transform.SetParent(root.transform, false);
            var ray = child.AddComponent<XRRayInteractor>();
            var mediator = child.AddComponent<BlockiverseLocomotionRayMediator>();
            mediator.Configure(null, null, ray, null, hand);
            return mediator;
        }

        static MethodInfo RayRefresh()
        {
            MethodInfo refresh = typeof(BlockiverseCreativeInputBridge).GetMethod(
                "DiscoverInteractionRays", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(refresh, Is.Not.Null);
            return refresh;
        }

        [Test]
        public void CreativeInputBridgeResolvesInteractionRaysOnceAndCaches()
        {
            GameObject root = new("Interaction Ray Cache Test");

            try
            {
                GameObject leftRayObject = new("Left Interaction Ray");
                leftRayObject.transform.SetParent(root.transform, worldPositionStays: false);
                XRRayInteractor leftRay = leftRayObject.AddComponent<XRRayInteractor>();
                BlockiverseLocomotionRayMediator leftMediator = leftRayObject.AddComponent<BlockiverseLocomotionRayMediator>();

                GameObject rightRayObject = new("Right Interaction Ray");
                rightRayObject.transform.SetParent(root.transform, worldPositionStays: false);
                XRRayInteractor rightRay = rightRayObject.AddComponent<XRRayInteractor>();
                BlockiverseLocomotionRayMediator rightMediator = rightRayObject.AddComponent<BlockiverseLocomotionRayMediator>();

                leftMediator.Configure(null, null, leftRay, null, BlockiverseControllerRole.Left);
                rightMediator.Configure(null, null, rightRay, null, BlockiverseControllerRole.Right);

                BlockiverseCreativeInputBridge bridge = root.AddComponent<BlockiverseCreativeInputBridge>();

                MethodInfo refresh = typeof(BlockiverseCreativeInputBridge).GetMethod(
                    "DiscoverInteractionRays",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(refresh, Is.Not.Null, "The bridge should expose its per-frame ray refresh for testing.");

                refresh.Invoke(bridge, null);

                int afterFirstResolve = bridge.InteractionRayDiscoveryCount;
                Assert.That(afterFirstResolve, Is.EqualTo(1), "The first refresh should resolve the interaction rays exactly once.");
                Assert.That(bridge.RayFor(BlockiverseControllerRole.Left), Is.SameAs(leftRay));
                Assert.That(bridge.RayFor(BlockiverseControllerRole.Right), Is.SameAs(rightRay));

                for (int i = 0; i < 10; i++)
                    refresh.Invoke(bridge, null);

                Assert.That(bridge.InteractionRayDiscoveryCount, Is.EqualTo(afterFirstResolve),
                    "Per-frame refresh must reuse the cached rays without re-running the allocating discovery scan.");

                bridge.InvalidateInteractionRayCache();
                refresh.Invoke(bridge, null);

                Assert.That(bridge.InteractionRayDiscoveryCount, Is.EqualTo(afterFirstResolve + 1),
                    "Invalidating the cache (rig change) should force exactly one more discovery pass.");

                for (int i = 0; i < 5; i++)
                    refresh.Invoke(bridge, null);

                Assert.That(bridge.InteractionRayDiscoveryCount, Is.EqualTo(afterFirstResolve + 1),
                    "After re-resolving, the cache should latch again and stop re-scanning every frame.");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void XrRigBootstrapperLeavesFallAndJumpOutOfVignetteProviders()
        {
            string source = File.ReadAllText("Assets/Blockiverse/Scripts/Editor/BlockiverseProjectBootstrapper.XrRig.cs");

            Assert.That(
                source,
                Does.Not.Contain("AddVignetteProvider(controller, rig.GetComponent<GravityProvider>())"),
                "Gravity can become active during startup grounding, so it must not close the comfort vignette while idle.");
            Assert.That(
                source,
                Does.Not.Contain("AddVignetteProvider(controller, rig.GetComponent<JumpProvider>())"),
                "Jump arcs are discrete gameplay movement and should not be a startup/menu vignette trigger.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ScrollingSuppressesBothTurnProviders(bool smooth)
        {
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath));
            try
            {
                var rig = instance.GetComponent<BlockiverseInputRig>();
                rig.ComfortSettings.SmoothTurnEnabled = smooth;
                rig.ScrollOwnsStick = true;
                rig.RefreshLocomotionProviderState();
                Assert.That(rig.SnapTurnProvider.enabled || rig.ContinuousTurnProvider.enabled, Is.False);
                rig.ScrollOwnsStick = false;
                rig.RefreshLocomotionProviderState();
                Assert.That(rig.SnapTurnProvider.enabled, Is.EqualTo(!smooth));
                Assert.That(rig.ContinuousTurnProvider.enabled, Is.EqualTo(smooth));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void XrRigPrefabHasJumpGravityAndCharacterControllerForCollision()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            JumpProvider jump = prefab.GetComponent<JumpProvider>();
            GravityProvider gravity = prefab.GetComponent<GravityProvider>();
            CharacterController cc = prefab.GetComponentInChildren<CharacterController>(true);

            Assert.That(jump, Is.Not.Null, "Rig should carry a JumpProvider.");
            Assert.That(gravity, Is.Not.Null, "Rig should carry a GravityProvider.");
            Assert.That(cc, Is.Not.Null, "Rig origin should carry a CharacterController for voxel collision.");
            Assert.That(gravity.enabled, Is.True, "Gravity must remain enabled so the player falls after jumping or walking off edges.");
            Assert.That(gravity.useGravity, Is.True, "Gravity must apply to the XR Origin.");
            Assert.That(gravity.useLocalSpaceGravity, Is.True, "Gravity should follow the XR Origin up direction.");
            AssertGravityUsesVoxelTerrainMask(gravity);
            Assert.That(jump.disableGravityDuringJump, Is.False, "Jump must not disable gravity and leave the player floating.");
            Assert.That(jump.inAirJumpCount, Is.EqualTo(0), "Only grounded jumps should be allowed for now.");
        }

        [Test]
        public void GravityGroundCastExcludesTheFluidLayer()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            GravityProvider serializedGravity = prefab.GetComponent<GravityProvider>();

            Assert.That(serializedGravity, Is.Not.Null, "Rig should carry a GravityProvider.");
            Assert.That(serializedGravity.sphereCastLayerMask.value & BlockiverseProject.FluidLayerMask, Is.EqualTo(0),
                "The serialized gravity ground cast must ignore fluid: scene queries bypass Collider.excludeLayers, so a fluid hit reads as solid ground and the player walks on water.");
            Assert.That(serializedGravity.sphereCastLayerMask.value, Is.EqualTo(BlockiverseProject.VoxelGroundLayerMask),
                "The serialized gravity ground cast must test exactly the voxel ground mask.");

            GameObject instance = Object.Instantiate(prefab);

            try
            {
                BlockiverseInputRig inputRig = instance.GetComponent<BlockiverseInputRig>();

                Assert.That(inputRig, Is.Not.Null);
                inputRig.RepairRuntimeTracking();

                GravityProvider repairedGravity = instance.GetComponent<GravityProvider>();

                Assert.That(repairedGravity, Is.Not.Null);
                Assert.That(repairedGravity.sphereCastLayerMask.value & BlockiverseProject.FluidLayerMask, Is.EqualTo(0),
                    "Runtime rig repair must keep the gravity ground cast fluid-free; widening it reintroduces walking on water.");
                Assert.That(repairedGravity.sphereCastLayerMask.value, Is.EqualTo(BlockiverseProject.VoxelGroundLayerMask),
                    "Runtime rig repair must restore the same interaction-only grounding mask the bootstrapper serializes.");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void InteractionRayTargetsBothTerrainAndFluid()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);
            AssertRayTargetsTerrainAndFluid(prefab.transform, "Interaction Ray", includesPassable: true, includesPanels: true);

            GameObject instance = Object.Instantiate(prefab);

            try
            {
                BlockiverseInputRig inputRig = instance.GetComponent<BlockiverseInputRig>();

                Assert.That(inputRig, Is.Not.Null);
                inputRig.RepairRuntimeTracking();
                AssertRayTargetsTerrainAndFluid(instance.transform, "Interaction Ray", includesPassable: true);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void TeleportRayTargetsBothTerrainAndFluid()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);
            AssertRayTargetsTerrainAndFluid(prefab.transform, "Teleport Ray", includesPassable: false);

            GameObject instance = Object.Instantiate(prefab);

            try
            {
                BlockiverseInputRig inputRig = instance.GetComponent<BlockiverseInputRig>();

                Assert.That(inputRig, Is.Not.Null);
                inputRig.RepairRuntimeTracking();
                AssertRayTargetsTerrainAndFluid(instance.transform, "Teleport Ray", includesPassable: false);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void MainCameraCullingMaskIncludesTheFluidLayer()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            Camera mainCamera = prefab.transform.Find("Camera Offset/Main Camera")?.GetComponent<Camera>();

            Assert.That(mainCamera, Is.Not.Null, "The generated rig should carry the main eye camera.");
            Assert.That(mainCamera.cullingMask & BlockiverseProject.FluidLayerMask, Is.Not.EqualTo(0),
                "Water lives on its own physics layer purely for collision; the eye camera must still render it.");
            Assert.That(mainCamera.cullingMask & BlockiverseProject.InteractionLayerMask, Is.Not.EqualTo(0),
                "Voxel terrain and world-space interaction UI must remain visible alongside fluid.");
        }

        [Test]
        public void RigCarriesTheWaterViewWiredToTheEyeCamera()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            BlockiverseWaterView waterView = prefab.GetComponent<BlockiverseWaterView>();
            Camera mainCamera = prefab.transform.Find("Camera Offset/Main Camera")?.GetComponent<Camera>();

            Assert.That(waterView, Is.Not.Null,
                "The rig must carry the underwater view, or submerging changes nothing on the generated rig.");
            Assert.That(mainCamera, Is.Not.Null);

            SerializedObject serialized = new(waterView);

            Assert.That(serialized.FindProperty("headCamera").objectReferenceValue, Is.SameAs(mainCamera),
                "The water view samples the eye it is given; leaving it to a Camera.main lookup makes submersion depend on tag order.");
        }

        [Test]
        public void RigCarriesTheSwimProviderAlongsideGravity()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            BlockiverseSwimProvider swimProvider = prefab.GetComponent<BlockiverseSwimProvider>();
            GravityProvider gravityProvider = prefab.GetComponent<GravityProvider>();

            Assert.That(swimProvider, Is.Not.Null,
                "Without the provider on the generated rig the player sinks under gravity instead of swimming.");
            Assert.That(gravityProvider, Is.Not.Null,
                "The swim provider registers itself against this one; it has to exist on the same rig.");

            // The three swim comfort rows moved to ComfortSettingsScreen.uxml with the rest of
            // the menu; Toolkit/ComfortSettingsScreenEditModeTests binds them there. Passive
            // sink is still the one comfort default that opts INTO motion, so its off switch
            // has to stay reachable — that assertion just no longer lives in the prefab.
        }

        [Test]
        public void XrRigPrefabInputBindingsHaveJumpAndThumbstickUpTeleport()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            BlockiverseInputRig inputRig = prefab.GetComponent<BlockiverseInputRig>();

            Assert.That(inputRig, Is.Not.Null);
            Assert.That(inputRig.InputActions, Is.Not.Null);

            InputActionMap gameplayMap = inputRig.InputActions.FindActionMap(BlockiverseInputActionNames.GameplayMap, throwIfNotFound: false);
            Assert.That(gameplayMap, Is.Not.Null);

            Assert.That(gameplayMap.FindAction(RetiredJumpAction, throwIfNotFound: false), Is.Null,
                "Jump should be resolved from the dominant controller map.");
            Assert.That(gameplayMap.FindAction("Block Editing Toggle", throwIfNotFound: false), Is.Null);
            Assert.That(gameplayMap.FindAction(BlockiverseInputActionNames.Sprint, throwIfNotFound: false), Is.Null,
                "Sprint should be resolved from the support controller map.");
            Assert.That(gameplayMap.FindAction(BlockiverseInputActionNames.Crouch, throwIfNotFound: false), Is.Null,
                "Crouch should be resolved from the dominant controller map.");
            Assert.That(gameplayMap.FindAction(RetiredUndoAction, throwIfNotFound: false), Is.Null,
                "Undo must not have a controller button.");

            // Teleport Mode on both hands must be thumbstick-based, not a hardware button.
            foreach (string mapName in new[] { BlockiverseInputActionNames.LeftHandMap, BlockiverseInputActionNames.RightHandMap })
            {
                InputActionMap map = inputRig.InputActions.FindActionMap(mapName, throwIfNotFound: false);
                Assert.That(map, Is.Not.Null, $"{mapName} must exist.");
                string handUsage = mapName == BlockiverseInputActionNames.LeftHandMap ? "LeftHand" : "RightHand";
                AssertControllerRoleActions(map, handUsage);
                Assert.That(map.FindAction(RetiredJumpAction, throwIfNotFound: false), Is.Null,
                    $"{mapName}/Jump is stale; JumpProvider should read the dominant controller primary button.");
                InputAction teleportMode = map.FindAction(BlockiverseInputActionNames.TeleportMode, throwIfNotFound: false);
                InputAction teleportSelect = map.FindAction(BlockiverseInputActionNames.TeleportSelect, throwIfNotFound: false);
                Assert.That(teleportMode, Is.Not.Null, $"Teleport Mode must exist in {mapName}.");
                Assert.That(teleportSelect, Is.Not.Null, $"Teleport Select must exist in {mapName}.");
                Assert.That(teleportMode.bindings, Has.Some.Matches<InputBinding>(b =>
                    (b.effectivePath ?? b.path ?? "").Contains("thumbstick")),
                    $"Teleport Mode in {mapName} should be bound to thumbstick.");
                Assert.That(teleportSelect.bindings, Has.Some.Matches<InputBinding>(b =>
                    (b.effectivePath ?? b.path ?? "").Contains("thumbstick")),
                    $"Teleport Select in {mapName} should be bound to thumbstick.");
                Assert.That(teleportMode.bindings, Has.None.Matches<InputBinding>(b =>
                    (b.effectivePath ?? b.path ?? "").Contains("primaryButton") ||
                    (b.effectivePath ?? b.path ?? "").Contains("triggerPressed")),
                    $"Teleport Mode in {mapName} must not use trigger or A button.");
                Assert.That(teleportSelect.bindings, Has.None.Matches<InputBinding>(b =>
                    (b.effectivePath ?? b.path ?? "").Contains("primaryButton") ||
                    (b.effectivePath ?? b.path ?? "").Contains("triggerPressed")),
                    $"Teleport Select in {mapName} must not use trigger or A button.");
            }
        }

        [Test]
        public void XrRigRuntimeRepairsEveryRayInteractorInput()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            GameObject instance = Object.Instantiate(prefab);

            try
            {
                BlockiverseInputRig inputRig = instance.GetComponent<BlockiverseInputRig>();

                Assert.That(inputRig, Is.Not.Null);
                inputRig.RepairRuntimeTracking();

                InputAction rightUiPress = inputRig.InputActions
                    .FindActionMap(BlockiverseInputActionNames.RightHandMap)
                    .FindAction(BlockiverseInputActionNames.UiPress);
                InputAction leftUiPress = inputRig.InputActions
                    .FindActionMap(BlockiverseInputActionNames.LeftHandMap)
                    .FindAction(BlockiverseInputActionNames.UiPress);
                InputAction rightTeleportSelect = inputRig.InputActions
                    .FindActionMap(BlockiverseInputActionNames.RightHandMap)
                    .FindAction(BlockiverseInputActionNames.TeleportSelect);
                InputAction leftTeleportSelect = inputRig.InputActions
                    .FindActionMap(BlockiverseInputActionNames.LeftHandMap)
                    .FindAction(BlockiverseInputActionNames.TeleportSelect);

                XRRayInteractor rightInteractionRay = instance.transform
                    .Find("Camera Offset/Right Controller/Interaction Ray")
                    ?.GetComponent<XRRayInteractor>();
                XRRayInteractor rightTeleportRay = instance.transform
                    .Find("Camera Offset/Right Controller/Teleport Ray")
                    ?.GetComponent<XRRayInteractor>();
                XRRayInteractor leftInteractionRay = instance.transform
                    .Find("Camera Offset/Left Controller/Interaction Ray")
                    ?.GetComponent<XRRayInteractor>();
                XRRayInteractor leftTeleportRay = instance.transform
                    .Find("Camera Offset/Left Controller/Teleport Ray")
                    ?.GetComponent<XRRayInteractor>();
                Transform rightController = instance.transform.Find("Camera Offset/Right Controller");
                Transform leftController = instance.transform.Find("Camera Offset/Left Controller");
                Transform rightRayOrigin = instance.transform.Find("Camera Offset/Right Ray Origin");
                Transform leftRayOrigin = instance.transform.Find("Camera Offset/Left Ray Origin");

                XRInteractorLineVisual rightInteractionLineVisual = rightInteractionRay?.GetComponent<XRInteractorLineVisual>();
                XRInteractorLineVisual rightTeleportLineVisual = rightTeleportRay?.GetComponent<XRInteractorLineVisual>();
                XRInteractorLineVisual leftInteractionLineVisual = leftInteractionRay?.GetComponent<XRInteractorLineVisual>();
                XRInteractorLineVisual leftTeleportLineVisual = leftTeleportRay?.GetComponent<XRInteractorLineVisual>();

                Assert.That(rightInteractionRay, Is.Not.Null);
                Assert.That(rightTeleportRay, Is.Not.Null);
                Assert.That(leftInteractionRay, Is.Not.Null);
                Assert.That(leftTeleportRay, Is.Not.Null);
                Assert.That(rightInteractionLineVisual, Is.Not.Null);
                Assert.That(rightTeleportLineVisual, Is.Not.Null);
                Assert.That(leftInteractionLineVisual, Is.Not.Null);
                Assert.That(leftTeleportLineVisual, Is.Not.Null);
                Assert.That(rightController, Is.Not.Null);
                Assert.That(leftController, Is.Not.Null);
                Assert.That(rightRayOrigin, Is.Null,
                    "Runtime repair must remove stale pointer-pose ray origins that can diverge from the visible controller.");
                Assert.That(leftRayOrigin, Is.Null,
                    "Runtime repair must remove stale pointer-pose ray origins that can diverge from the visible controller.");

                rightInteractionLineVisual.overrideInteractorLineOrigin = true;
                rightInteractionLineVisual.lineOriginTransform = null;
                rightTeleportLineVisual.overrideInteractorLineOrigin = true;
                rightTeleportLineVisual.lineOriginTransform = null;
                leftInteractionLineVisual.overrideInteractorLineOrigin = true;
                leftInteractionLineVisual.lineOriginTransform = null;
                leftTeleportLineVisual.overrideInteractorLineOrigin = true;
                leftTeleportLineVisual.lineOriginTransform = null;

                inputRig.RepairRuntimeTracking();

                Transform rightControllerRayOrigin = rightController.Find(ControllerRayOriginName);
                Transform leftControllerRayOrigin = leftController.Find(ControllerRayOriginName);

                AssertControllerRayOrigin(rightController, rightControllerRayOrigin);
                AssertControllerRayOrigin(leftController, leftControllerRayOrigin);
                AssertButtonReaderReferencesAction(rightInteractionRay.uiPressInput, rightUiPress, "Right trigger must click UI through the right UI Press action.");
                AssertButtonReaderReferencesAction(leftInteractionRay.uiPressInput, leftUiPress, "Left trigger must click UI through the left UI Press action.");
                AssertInteractionRayDefaults(rightInteractionRay);
                AssertInteractionRayDefaults(leftInteractionRay);
                AssertButtonReaderReferencesAction(rightTeleportRay.selectInput, rightTeleportSelect, "Right teleport ray must use right thumbstick select.");
                AssertButtonReaderReferencesAction(leftTeleportRay.selectInput, leftTeleportSelect, "Left teleport ray must use left thumbstick select.");
                Assert.That(rightInteractionRay.rayOriginTransform, Is.SameAs(rightControllerRayOrigin));
                Assert.That(leftInteractionRay.rayOriginTransform, Is.SameAs(leftControllerRayOrigin));
                Assert.That(rightTeleportRay.rayOriginTransform, Is.SameAs(rightControllerRayOrigin));
                Assert.That(leftTeleportRay.rayOriginTransform, Is.SameAs(leftControllerRayOrigin));
                Assert.That(rightInteractionLineVisual.overrideInteractorLineOrigin, Is.False,
                    "Runtime repair should leave the ray interactor as the single visual origin source.");
                Assert.That(rightInteractionLineVisual.lineOriginTransform, Is.Null);
                Assert.That(rightTeleportLineVisual.overrideInteractorLineOrigin, Is.False);
                Assert.That(rightTeleportLineVisual.lineOriginTransform, Is.Null);
                Assert.That(leftInteractionLineVisual.overrideInteractorLineOrigin, Is.False);
                Assert.That(leftInteractionLineVisual.lineOriginTransform, Is.Null);
                Assert.That(leftTeleportLineVisual.overrideInteractorLineOrigin, Is.False);
                Assert.That(leftTeleportLineVisual.lineOriginTransform, Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void CreativeFlightControllerStartsGroundedAndTogglesFlightForCreativeWorlds()
        {
            var rigObject = new GameObject("Creative Flight Rig");
            var worldObject = new GameObject("Creative Flight World");

            try
            {
                var inputRig = rigObject.AddComponent<BlockiverseInputRig>();
                var continuousMove = rigObject.AddComponent<ContinuousMoveProvider>();
                var gravity = rigObject.AddComponent<GravityProvider>();
                var jump = rigObject.AddComponent<JumpProvider>();
                var comfort = rigObject.AddComponent<BlockiverseComfortSettings>();
                comfort.LocomotionMode = BlockiverseLocomotionMode.Glide;
                inputRig.ConfigureLocomotion(
                    teleport: null,
                    snapTurn: null,
                    reset: null,
                    continuousMove: continuousMove,
                    settings: comfort,
                    gravity: gravity,
                    jump: jump);

                continuousMove.enabled = true;
                continuousMove.enableFly = false;
                continuousMove.moveSpeed = 1.0f;
                gravity.useGravity = true;
                jump.enabled = true;

                CreativeWorldManager worldManager = worldObject.AddComponent<CreativeWorldManager>();
                worldManager.SetGameMode(WorldGameMode.Creative);
                var flight = rigObject.AddComponent<BlockiverseCreativeFlightController>();
                flight.Configure(inputRig, worldManager);

                flight.ApplyFlightState();

                Assert.That(flight.IsFlightActive, Is.False, "Entering creative mode should not automatically enter flight mode.");
                Assert.That(continuousMove.enableFly, Is.False);
                Assert.That(continuousMove.enabled, Is.True);
                Assert.That(gravity.useGravity, Is.True);
                Assert.That(jump.enabled, Is.True);

                flight.SetFlightActive(true);

                Assert.That(flight.IsFlightActive, Is.True);
                // Inverted deliberately. Flight used to disable the move provider outright and
                // move only along the dominant hand's aim while jump was held -- which meant the
                // stick did nothing while flying, and the motion bypassed the mediator and the
                // CharacterController, so flight had no collision at all.
                //
                // Horizontal is now the ordinary move provider, so a flying player keeps every
                // comfort setting they already have, and flight collides like everything else.
                Assert.That(continuousMove.enabled, Is.True,
                    "Flight moves horizontally on the stick, through the same provider walking uses.");
                Assert.That(continuousMove.enableFly, Is.False,
                    "Vertical is owned by the flight provider, not by the move provider's fly mode.");

                // Gravity is suppressed through the provider LOCK rather than by writing
                // useGravity, which GravityProvider re-asserts on every comfort change.
                Assert.That(flight.GravityLockHeld, Is.True);
                Assert.That(jump.enabled, Is.False, "Jump/A is the ascend verb while flying.");

                flight.SetFlightActive(false);

                Assert.That(flight.IsFlightActive, Is.False);
                Assert.That(continuousMove.enableFly, Is.False);
                Assert.That(flight.GravityLockHeld, Is.False,
                    "Leaving flight must release the lock, or the player hangs in mid-air on the ground.");
                Assert.That(jump.enabled, Is.True);

                flight.SetFlightActive(true);

                Assert.That(flight.IsFlightActive, Is.True);
                Assert.That(continuousMove.enabled, Is.True,
                    "Horizontal flight is the ordinary move provider, so it stays enabled.");
                Assert.That(flight.GravityLockHeld, Is.True);
                Assert.That(jump.enabled, Is.False);

                worldManager.SetGameMode(WorldGameMode.Survival);
                flight.ApplyFlightState();

                Assert.That(flight.IsFlightActive, Is.False);
                Assert.That(continuousMove.enableFly, Is.False);
                Assert.That(flight.GravityLockHeld, Is.False,
                    "Dropping out of creative mode must release the lock like any other exit path.");
                Assert.That(jump.enabled, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(rigObject);
                Object.DestroyImmediate(worldObject);
            }
        }

        [Test]
        public void XrRigPrefabDoesNotDefaultCreativeFlightOn()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            BlockiverseCreativeFlightController flight = prefab.GetComponent<BlockiverseCreativeFlightController>();

            Assert.That(flight, Is.Not.Null);
            Assert.That(flight.FlightEnabledDefault, Is.False, "Creative players should enter grounded locomotion until they explicitly toggle flight.");
        }

        [Test]
        public void SprintRaisesMoveSpeed()
        {
            MethodInfo speedMethod = typeof(BlockiverseInputRig).GetMethod(
                "ResolveSprintMoveSpeed",
                BindingFlags.Public | BindingFlags.Static);

            Assert.That(speedMethod, Is.Not.Null, "Sprint should expose move-speed scaling for tests.");
            Assert.That((float)speedMethod.Invoke(null, new object[] { 1.8f, false }), Is.EqualTo(1.8f).Within(0.001f));
            Assert.That((float)speedMethod.Invoke(null, new object[] { 1.8f, true }), Is.EqualTo(3.96f).Within(0.001f));
        }

        [Test]
        public void CreativeFlightSprintUsesTwiceTheRunSpeed()
        {
            Assert.That(BlockiverseCreativeFlightController.ResolveVerticalTarget(true, false, true),
                Is.EqualTo(7.92f).Within(.001f));
        }

        [Test]
        public void ReconfiguringRigPreservesSerializedTurnAndJumpActions()
        {
            // Exercise both configuration calls used by the full bootstrap.
            // Unload without saving so the test never writes the shipping prefab.
            var root = PrefabUtility.LoadPrefabContents(BlockiverseProject.XrRigPrefabPath);
            try
            {
                var rig = root.GetComponent<BlockiverseInputRig>();
                string[] EmbeddedIds()
                {
                    using var snap = new SerializedObject(rig.SnapTurnProvider);
                    using var smooth = new SerializedObject(rig.ContinuousTurnProvider);
                    using var jump = new SerializedObject(rig.JumpProvider);
                    return new[]
                    {
                        snap.FindProperty("m_LeftHandTurnInput.m_InputAction.m_Id").stringValue,
                        snap.FindProperty("m_RightHandTurnInput.m_InputAction.m_Id").stringValue,
                        smooth.FindProperty("m_LeftHandTurnInput.m_InputAction.m_Id").stringValue,
                        smooth.FindProperty("m_RightHandTurnInput.m_InputAction.m_Id").stringValue,
                        jump.FindProperty("m_JumpInput.m_InputActionPerformed.m_Id").stringValue,
                        jump.FindProperty("m_JumpInput.m_InputActionValue.m_Id").stringValue
                    };
                }

                var authored = EmbeddedIds();
                Assert.That(authored.All(id => System.Guid.TryParse(id, out _)), Is.True);
                for (int pass = 0; pass < 2; ++pass)
                {
                    rig.Configure(rig.InputActions);
                    rig.ConfigureLocomotion(rig.TeleportationProvider, rig.SnapTurnProvider,
                        root.GetComponent<BlockiverseHeightReset>(), rig.ContinuousMoveProvider,
                        rig.LocomotionMediator, rig.BodyTransformer, rig.ComfortSettings, rig.ContinuousTurnProvider,
                        rig.GravityProvider, rig.JumpProvider, rig.CharacterController);
                    Assert.That(EmbeddedIds(), Is.EqualTo(authored));
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        [Test]
        public void XrRigRuntimeRepairReusesInputActionReferences()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            GameObject instance = Object.Instantiate(prefab);

            try
            {
                BlockiverseInputRig inputRig = instance.GetComponent<BlockiverseInputRig>();

                Assert.That(inputRig, Is.Not.Null);
                inputRig.RepairRuntimeTracking();

                XRRayInteractor rightInteractionRay = instance.transform
                    .Find("Camera Offset/Right Controller/Interaction Ray")
                    ?.GetComponent<XRRayInteractor>();
                XRRayInteractor rightTeleportRay = instance.transform
                    .Find("Camera Offset/Right Controller/Teleport Ray")
                    ?.GetComponent<XRRayInteractor>();
                Transform rightController = instance.transform.Find("Camera Offset/Right Controller");
                Transform rightRayOrigin = instance.transform.Find("Camera Offset/Right Ray Origin");
                Transform rightControllerRayOrigin = rightController?.Find(ControllerRayOriginName);

                Assert.That(inputRig.JumpProvider, Is.Not.Null);
                Assert.That(rightController, Is.Not.Null);
                Assert.That(rightRayOrigin, Is.Null,
                    "Runtime repair must remove stale pointer-pose ray origins that can diverge from the visible controller.");
                AssertControllerRayOrigin(rightController, rightControllerRayOrigin);
                Assert.That(rightInteractionRay, Is.Not.Null);
                Assert.That(rightTeleportRay, Is.Not.Null);
                Assert.That(rightInteractionRay.rayOriginTransform, Is.SameAs(rightControllerRayOrigin));
                Assert.That(rightTeleportRay.rayOriginTransform, Is.SameAs(rightControllerRayOrigin));

                bool left = inputRig.ActiveTurnHand == BlockiverseControllerRole.Left;
                var snap = inputRig.SnapTurnProvider;
                var smooth = inputRig.ContinuousTurnProvider;
                var turn = left ? snap.leftHandTurnInput : snap.rightHandTurnInput;
                Assert.That(turn.inputSourceMode, Is.EqualTo(XRInputValueReader.InputSourceMode.ManualValue));
                Assert.That(left ? smooth.leftHandTurnInput : smooth.rightHandTurnInput, Is.SameAs(turn));
                var jump = inputRig.JumpProvider.jumpInput;
                InputActionReference uiPressReference = rightInteractionRay.uiPressInput.inputActionReferencePerformed;
                InputActionReference teleportReference = rightTeleportRay.selectInput.inputActionReferencePerformed;

                Assert.That(jump.inputSourceMode, Is.EqualTo(XRInputButtonReader.InputSourceMode.ManualValue));
                Assert.That(uiPressReference, Is.Not.Null);
                Assert.That(teleportReference, Is.Not.Null);

                inputRig.RepairRuntimeTracking();

                Assert.That(left ? snap.leftHandTurnInput : snap.rightHandTurnInput, Is.SameAs(turn));
                Assert.That(inputRig.JumpProvider.jumpInput, Is.SameAs(jump));
                Assert.That(rightInteractionRay.uiPressInput.inputActionReferencePerformed,
                    Is.SameAs(uiPressReference),
                    "Repeated repair should reuse the UI press InputActionReference instead of allocating a new ScriptableObject.");
                Assert.That(rightTeleportRay.selectInput.inputActionReferencePerformed,
                    Is.SameAs(teleportReference),
                    "Repeated repair should reuse the teleport select InputActionReference instead of allocating a new ScriptableObject.");
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void PersistedXriInputsUseGeneratedAssetOwnedReferences()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            foreach (TrackedPoseDriver poseDriver in prefab.GetComponentsInChildren<TrackedPoseDriver>(true))
            {
                AssertActionPropertyUsesGeneratedReference(poseDriver.positionInput, $"{poseDriver.name} position");
                AssertActionPropertyUsesGeneratedReference(poseDriver.rotationInput, $"{poseDriver.name} rotation");
                AssertActionPropertyUsesGeneratedReference(poseDriver.trackingStateInput, $"{poseDriver.name} tracking state");
            }

            foreach (XRRayInteractor ray in prefab.GetComponentsInChildren<XRRayInteractor>(true))
            {
                AssertButtonReaderUsesGeneratedReference(ray.uiPressInput, $"{ray.name} UI press", allowUnused: true);
                Assert.That(ray.uiScrollInput.inputSourceMode, Is.EqualTo(XRInputValueReader.InputSourceMode.Unused),
                    $"{ray.name} must not inject scroll events in addition to the hovered list's stick reader.");
                AssertButtonReaderUsesGeneratedReference(ray.selectInput, $"{ray.name} select", allowUnused: true);
            }

            BlockiverseInputRig inputRig = prefab.GetComponent<BlockiverseInputRig>();
            Assert.That(inputRig, Is.Not.Null);
            AssertButtonReaderUsesGeneratedReference(inputRig.JumpProvider.jumpInput, "Jump", allowUnused: false);

            ContinuousMoveProvider continuousMove = prefab.GetComponent<ContinuousMoveProvider>();
            SnapTurnProvider snapTurn = prefab.GetComponent<SnapTurnProvider>();
            ContinuousTurnProvider continuousTurn = prefab.GetComponent<ContinuousTurnProvider>();

            Assert.That(continuousMove, Is.Not.Null);
            Assert.That(snapTurn, Is.Not.Null);
            Assert.That(continuousTurn, Is.Not.Null);
            AssertValueReaderUsesGeneratedReference(continuousMove.leftHandMoveInput, "Left hand move", allowUnused: false);
            AssertValueReaderUsesGeneratedReference(continuousMove.rightHandMoveInput, "Right hand move", allowUnused: true);
            AssertValueReaderUsesGeneratedReference(snapTurn.leftHandTurnInput, "Left hand snap turn", allowUnused: true);
            AssertValueReaderUsesGeneratedReference(snapTurn.rightHandTurnInput, "Right hand snap turn", allowUnused: false);
            AssertValueReaderUsesGeneratedReference(continuousTurn.leftHandTurnInput, "Left hand smooth turn", allowUnused: true);
            AssertValueReaderUsesGeneratedReference(continuousTurn.rightHandTurnInput, "Right hand smooth turn", allowUnused: false);
            var rightStick = inputRig.InputActions.FindActionMap(BlockiverseInputActionNames.RightHandMap)
                .FindAction(BlockiverseInputActionNames.Move);
            Assert.That(snapTurn.rightHandTurnInput.inputActionReference.action, Is.SameAs(rightStick));
            Assert.That(continuousTurn.rightHandTurnInput.inputActionReference.action, Is.SameAs(rightStick));

            foreach (var path in new[] { BlockiverseProject.BootScenePath, BlockiverseProject.MultiplayerTestScenePath })
            try
            {
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                XRUIInputModule inputModule = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<XRUIInputModule>(true))
                    .SingleOrDefault();

                Assert.That(inputModule, Is.Not.Null);
                Assert.That(inputModule.leftClickAction, Is.Null);
                Assert.That(inputModule.scrollWheelAction, Is.Null);
                Assert.That(inputModule.navigateAction, Is.Null, path);
                Assert.That(inputModule.submitAction, Is.Null, path);
                Assert.That(inputModule.enableXRInput, Is.True, path);
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        [Test]
        public void GeneratedScenesDoNotStoreSceneLocalInputActionReferences()
        {
            foreach (string scenePath in new[]
                     {
                         BlockiverseProject.BootScenePath,
                         BlockiverseProject.MultiplayerTestScenePath,
                     })
            {
                string yaml = File.ReadAllText(scenePath);
                Assert.That(
                    yaml,
                    Does.Not.Contain("m_EditorClassIdentifier: Unity.InputSystem::UnityEngine.InputSystem.InputActionReference"),
                    $"{scenePath} should reference generated InputActionReference assets instead of storing scene-local reference objects.");
            }
        }

        [Test]
        public void XrRigPrefabIsWiredForNativeInteractorsAndBlockMenu()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);
            var titles = prefab.GetComponentsInChildren<BlockiverseLocalizedText>(true)
                .Where(text => text.LocalizationKey == BlockiverseLocalization.Keys.TitleBlockiverse).ToArray();
            Assert.That(titles, Has.Length.EqualTo(1),
                "The checked-in rig must resolve its title before the build bootstrapper runs.");
            Assert.That(titles[0].FallbackText, Is.EqualTo("Blockiverse"));
            using (var binding = new SerializedObject(titles[0]))
            {
                var target = binding.FindProperty("targetText").objectReferenceValue as Component;
                Assert.That(target, Is.Not.Null);
                Assert.That(target.gameObject, Is.EqualTo(titles[0].gameObject));
            }

            Transform rightController = prefab.transform.Find("Camera Offset/Right Controller");
            Transform rightInteractionRayTransform = rightController?.Find("Interaction Ray");
            Transform teleportRayTransform = rightController?.Find("Teleport Ray");
            Transform rightControllerRayOrigin = rightController?.Find(ControllerRayOriginName);
            Transform leftController = prefab.transform.Find("Camera Offset/Left Controller");
            Transform leftInteractionRayTransform = leftController?.Find("Interaction Ray");
            Transform leftControllerRayOrigin = leftController?.Find(ControllerRayOriginName);
            Transform rightRayOrigin = prefab.transform.Find("Camera Offset/Right Ray Origin");
            Transform leftRayOrigin = prefab.transform.Find("Camera Offset/Left Ray Origin");
            Transform leftTeleportRayTransform = leftController?.Find("Teleport Ray");
            Transform blockMenu = prefab.transform.Find("Camera Offset/Block Menu");
            XRRayInteractor rightInteractionRay = rightInteractionRayTransform?.GetComponent<XRRayInteractor>();
            XRRayInteractor leftInteractionRay = leftInteractionRayTransform?.GetComponent<XRRayInteractor>();
            XRInteractorLineVisual rightInteractionLineVisual = rightInteractionRayTransform?.GetComponent<XRInteractorLineVisual>();
            XRInteractorLineVisual leftInteractionLineVisual = leftInteractionRayTransform?.GetComponent<XRInteractorLineVisual>();
            XRRayInteractor teleportRay = teleportRayTransform?.GetComponent<XRRayInteractor>();
            XRInteractorLineVisual teleportLineVisual = teleportRayTransform?.GetComponent<XRInteractorLineVisual>();
            BlockiverseLocomotionRayMediator mediator = rightController?.GetComponent<BlockiverseLocomotionRayMediator>();
            BlockiverseCreativeInputBridge creativeInputBridge = prefab.GetComponent<BlockiverseCreativeInputBridge>();
            BlockiverseKeyboardHandVisibilityController keyboardHandVisibility =
                prefab.GetComponent<BlockiverseKeyboardHandVisibilityController>();
            CreativeHotbar hotbar = blockMenu?.GetComponent<CreativeHotbar>();
            Canvas blockMenuCanvas = blockMenu?.GetComponent<Canvas>();

            Assert.That(rightController, Is.Not.Null);
            Assert.That(prefab.transform.Find("Camera Offset/Left Controller"), Is.Not.Null);
            Assert.That(rightInteractionRay, Is.Not.Null);
            Assert.That(leftInteractionRay, Is.Not.Null);
            AssertInteractionRayDefaults(rightInteractionRay);
            AssertInteractionRayDefaults(leftInteractionRay);
            Assert.That(prefab.transform.Find("Camera Offset/Right Aim Pose"), Is.Null,
                "Rays must not use a separately tracked aim pose that can diverge from the visible controller.");
            Assert.That(prefab.transform.Find("Camera Offset/Left Aim Pose"), Is.Null,
                "Rays must not use a separately tracked aim pose that can diverge from the visible controller.");
            Assert.That(rightRayOrigin, Is.Null,
                "The interaction ray must not use a separately tracked pointer-pose ray origin that can diverge from the visible controller.");
            Assert.That(leftRayOrigin, Is.Null,
                "The teleport ray must not use a separately tracked pointer-pose ray origin that can diverge from the visible controller.");
            AssertControllerRayOrigin(rightController, rightControllerRayOrigin);
            AssertControllerRayOrigin(leftController, leftControllerRayOrigin);
            Assert.That(rightInteractionRay.rayOriginTransform, Is.SameAs(rightControllerRayOrigin));
            Assert.That(leftInteractionRay.rayOriginTransform, Is.SameAs(leftControllerRayOrigin));
            Assert.That(rightInteractionLineVisual, Is.Not.Null);
            AssertLineVisualDefaults(rightInteractionLineVisual);
            Assert.That(leftInteractionLineVisual, Is.Not.Null);
            AssertLineVisualDefaults(leftInteractionLineVisual);
            Assert.That(teleportRay, Is.Not.Null);
            AssertTeleportRayDefaults(teleportRay);
            Assert.That(teleportRay.rayOriginTransform, Is.SameAs(rightControllerRayOrigin));
            Assert.That(teleportLineVisual, Is.Not.Null);
            AssertLineVisualDefaults(teleportLineVisual);
            Assert.That(teleportRayTransform.gameObject.activeSelf, Is.False);
            Assert.That(mediator, Is.Not.Null);
            // Left controller also carries a teleport ray (either thumbstick can aim in Teleport mode).
            Assert.That(leftTeleportRayTransform, Is.Not.Null, "Left controller must have a Teleport Ray.");
            XRRayInteractor leftTeleportRay = leftTeleportRayTransform.GetComponent<XRRayInteractor>();
            XRInteractorLineVisual leftTeleportLineVisual = leftTeleportRayTransform.GetComponent<XRInteractorLineVisual>();
            Assert.That(leftTeleportRay, Is.Not.Null);
            AssertTeleportRayDefaults(leftTeleportRay);
            Assert.That(leftTeleportRay.rayOriginTransform, Is.SameAs(leftControllerRayOrigin));
            Assert.That(leftTeleportLineVisual, Is.Not.Null);
            AssertLineVisualDefaults(leftTeleportLineVisual);
            Assert.That(leftTeleportRayTransform.gameObject.activeSelf, Is.False);
            Assert.That(creativeInputBridge, Is.Not.Null);
            Assert.That(keyboardHandVisibility, Is.Not.Null,
                "The local XR rig must hide first-person fallback hands while the Quest system keyboard is visible.");
            Assert.That(prefab.transform.Find("Camera Offset/Right Controller/Ray Pointer Line"), Is.Null);
            Assert.That(blockMenu, Is.Not.Null);
            Assert.That(hotbar, Is.Not.Null);
            Assert.That(blockMenuCanvas, Is.Not.Null);
            // The scene hotbar's uGUI canvas is generated disabled and stays that way: it carries
            // gameplay state (CreativeHotbar.SelectedBlockId), not a rendered presenter — the
            // Toolkit catalog screen and wrist menu are what a player actually sees and clicks. A
            // canvas that generated enabled would show blocks over the title menu on first frame.
            // Its open/close cues live on CreativeHotbar itself (BlockiverseAudioCuePlayerEditModeTests).
            Assert.That(blockMenuCanvas.enabled, Is.False);

            Assert.That(prefab.GetComponent<BlockiverseInputRig>(), Is.InstanceOf<IWristInput>());
        }

        [Test]
        public void XrRigPrefabHasFeedbackServicesAndAllAudioCueClipsAssigned()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            BlockiverseFeedbackSettings feedbackSettings = prefab.GetComponent<BlockiverseFeedbackSettings>();
            BlockiverseAudioCuePlayer audioCuePlayer = prefab.GetComponent<BlockiverseAudioCuePlayer>();
            BlockiverseVfxPool vfxPool = prefab.GetComponent<BlockiverseVfxPool>();
            BlockiverseVfxCuePlayer vfxCuePlayer = prefab.GetComponent<BlockiverseVfxCuePlayer>();
            BlockiverseInteractionHaptics interactionHaptics = prefab.GetComponent<BlockiverseInteractionHaptics>();
            BlockiverseInputRig inputRig = prefab.GetComponent<BlockiverseInputRig>();

            Assert.That(feedbackSettings, Is.Not.Null);
            Assert.That(audioCuePlayer, Is.Not.Null);
            Assert.That(vfxPool, Is.Not.Null);
            Assert.That(vfxCuePlayer, Is.Not.Null);
            Assert.That(interactionHaptics, Is.Not.Null);
            Assert.That(inputRig, Is.Not.Null);
            Assert.That(audioCuePlayer.FeedbackSettings, Is.SameAs(feedbackSettings));
            Assert.That(feedbackSettings.ResolveVolume(BlockiverseAudioCategory.Ambience), Is.EqualTo(.3f));
            Assert.That(feedbackSettings.MusicVolume, Is.EqualTo(0.2f));
            Assert.That(vfxCuePlayer.FeedbackSettings, Is.SameAs(feedbackSettings));
            Assert.That(vfxCuePlayer.Pool, Is.SameAs(vfxPool));
            var weather = prefab.GetComponent<WeatherFeedbackController>();
            Assert.That(weather, Is.Not.Null);
            Assert.That(weather.LightningShader, Is.Not.Null, "The player build needs a serialized reference.");
            Assert.That(weather.LightningShader.name, Is.EqualTo(LightningBoltView.ShaderName));
            Assert.That(ShaderUtil.ShaderHasError(weather.LightningShader), Is.False);
            Assert.That(interactionHaptics.FeedbackSettings, Is.SameAs(feedbackSettings));
            Assert.That(interactionHaptics.DominantHandHaptics, Is.Not.Null);
            Assert.That(inputRig.AudioCuePlayer, Is.SameAs(audioCuePlayer));

            foreach (BlockiverseAudioCue cue in System.Enum.GetValues(typeof(BlockiverseAudioCue)))
                Assert.That(audioCuePlayer.HasClipForCue(cue), Is.True, $"{cue} should have an assigned clip.");

            // Flat fallback bank, used when the surface under the player cannot be resolved.
            Assert.That(audioCuePlayer.FootstepClipCount, Is.EqualTo(2));

            // Every material family needs both a break and a place clip, and every
            // walkable surface needs its own footstep bank (ruleset §13, §5). A
            // missing family silently falls back to the generic thud, which is
            // exactly the flatness this pass exists to remove.
            int materialFamilies = System.Enum.GetValues(typeof(BlockiverseMaterialFamily)).Length;
            Assert.That(audioCuePlayer.AssignedMaterialFamilyCount(), Is.EqualTo(materialFamilies),
                "every block material family should have break and place clips assigned.");

            int surfaceFamilies = System.Enum.GetValues(typeof(BlockiverseSurfaceFamily)).Length;
            Assert.That(audioCuePlayer.AssignedFootstepSurfaceCount(), Is.EqualTo(surfaceFamilies),
                "every walkable surface should have a footstep bank assigned.");

            // Water audio is driven off the swim provider's state machine; if either
            // reference is missing the rig swims in silence, which is what it did
            // before this was wired.
            BlockiverseSwimFeedback swimFeedback = prefab.GetComponent<BlockiverseSwimFeedback>();
            Assert.That(swimFeedback, Is.Not.Null, "the rig should carry swim audio feedback.");
            Assert.That(swimFeedback.SwimProvider, Is.Not.Null,
                "swim feedback needs the swim provider to hear state transitions.");
            Assert.That(swimFeedback.AudioCuePlayer, Is.SameAs(audioCuePlayer),
                "swim feedback should share the rig's audio cue player.");
            // The music bed: a controller on the rig with a generated track per context.
            BlockiverseMusicController musicController = prefab.GetComponent<BlockiverseMusicController>();
            Assert.That(musicController, Is.Not.Null);
            foreach (BlockiverseMusicContext context in new[]
            {
                BlockiverseMusicContext.Menu,
                BlockiverseMusicContext.Day,
                BlockiverseMusicContext.Night,
                BlockiverseMusicContext.Cave,
            })
            {
                Assert.That(musicController.ResolveTrackClip(context), Is.Not.Null,
                    $"{context} should have an assigned generated music track.");
            }
        }

        [Test]
        public void XrRigStartupLoadingOverlayUsesPlainLaunchArtwork()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            RawImage artwork = prefab.transform
                .Find("Camera Offset/Startup Loading Overlay/Artwork")
                ?.GetComponent<RawImage>();

            Assert.That(artwork, Is.Not.Null);
            Assert.That(artwork.texture, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(artwork.texture), Is.EqualTo(BlockiverseProject.LaunchArtworkPlainPath),
                "The in-game world loading overlay draws a separate title treatment, so its background art must be the no-title variant.");
        }

        // Was XrRigPrefabShowsControllerMappingPopupAndInteractiveSurvivalHud. The uGUI
        // controller-mapping popup and Survival HUD are no longer generated — the canonical
        // mapping copy is asserted by Toolkit/ControlsScreensEditModeTests, and the HUD by
        // Toolkit/HudFamilyEditModeTests. The startup overlay is NOT a menu: it stays uGUI
        // (WorldLoadingScreenController deliberately did not port the splash or its 2.25 s
        // timer), so the asserts that keep it decorative are still the only ones there are.
        [Test]
        public void XrRigStartupOverlayStaysHiddenAndDecorative()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            Transform startupOverlay = prefab.transform.Find("Camera Offset/Startup Loading Overlay");

            Assert.That(startupOverlay, Is.Not.Null);
            Assert.That(startupOverlay.GetComponent<Canvas>(), Is.Not.Null);
            Assert.That(startupOverlay.GetComponent<Canvas>().enabled, Is.False,
                "The loading artwork must not auto-render over the title menu after the app reaches the menu.");
            Assert.That(startupOverlay.GetComponent<TrackedDeviceGraphicRaycaster>(), Is.Null,
                "Startup artwork is decorative and must not intercept tracked-device UI rays.");

            CanvasGroup startupInputGate = startupOverlay.GetComponent<CanvasGroup>();
            Assert.That(startupInputGate, Is.Not.Null);
            Assert.That(startupInputGate.interactable, Is.False);
            Assert.That(startupInputGate.blocksRaycasts, Is.False);

            foreach (Graphic graphic in startupOverlay.GetComponentsInChildren<Graphic>(includeInactive: true))
                Assert.That(graphic.raycastTarget, Is.False, $"{graphic.name} must not receive UI raycasts.");
        }

        [Test]
        public void XrRigPrefabHasSinglePlayerFallbackAvatarRig()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.XrRigPrefabPath);

            Assert.That(prefab, Is.Not.Null);

            GameObject instance = Object.Instantiate(prefab);

            try
            {
                Component avatarRig = instance.GetComponent("BlockiverseNetworkAvatarRig");

                Assert.That(avatarRig, Is.Not.Null);
                Assert.That(instance.GetComponent("NetworkObject"), Is.Null, "The XR rig is an unspawned local pose proxy; NetworkObject belongs on the network player prefab.");
                avatarRig.GetType().GetMethod("RefreshAvatarMode").Invoke(avatarRig, null);
                Assert.That(GetAvatarProperty<bool>(avatarRig, "FallbackProxyEnabled"), Is.True);
                Assert.That(GetAvatarProperty<bool>(avatarRig, "MetaAvatarAvailable"), Is.False);
                Assert.That(GetAvatarProperty<Transform>(avatarRig, "FallbackRoot"), Is.Not.Null);
                Assert.That(GetAvatarProperty<Transform>(avatarRig, "HeadAnchor"), Is.Not.Null);
                Assert.That(GetAvatarProperty<Transform>(avatarRig, "LeftHandAnchor"), Is.Not.Null);
                Assert.That(GetAvatarProperty<Transform>(avatarRig, "RightHandAnchor"), Is.Not.Null);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        static void AssertController(GameObject prefab, string controllerName, BlockiverseControllerRole expectedRole)
        {
            Transform controller = prefab.transform.Find($"Camera Offset/{controllerName}");

            Assert.That(controller, Is.Not.Null);
            Assert.That(controller.GetComponent<BlockiverseControllerAnchor>()?.Role, Is.EqualTo(expectedRole));
            Assert.That(controller.GetComponent<BlockiverseControllerHaptics>()?.Role, Is.EqualTo(expectedRole));
        }

        static void AssertControllerRayOrigin(Transform controller, Transform rayOrigin)
        {
            Assert.That(rayOrigin, Is.Not.Null, $"{controller?.name} should carry a controller-local ray origin.");
            Assert.That(rayOrigin.parent, Is.SameAs(controller));
            BlockiverseAimPoseRayOrigin aimOrigin = rayOrigin.GetComponent<BlockiverseAimPoseRayOrigin>();
            Assert.That(aimOrigin, Is.Not.Null,
                "The ray origin must follow the OpenXR aim pose so the ray matches Meta's system pointer.");
            BlockiverseControllerAnchor anchor = controller.GetComponent<BlockiverseControllerAnchor>();
            if (anchor != null)
                Assert.That(aimOrigin.Role, Is.EqualTo(anchor.Role), "The aim origin must read the same hand it is mounted on.");

            BlockiverseControllerRole role = aimOrigin.Role;
            Assert.That(
                Vector3.Distance(rayOrigin.localPosition, BlockiverseAimPoseRayOrigin.ResolveFallbackLocalPosition(role)),
                Is.LessThan(0.0001f),
                "The serialized ray origin should sit at the measured grip->aim fallback offset for its hand.");
            Assert.That(
                Quaternion.Angle(rayOrigin.localRotation, BlockiverseAimPoseRayOrigin.ResolveFallbackLocalRotation(role)),
                Is.LessThan(0.01f),
                "The serialized ray origin should carry the measured grip->aim fallback rotation; the live aim pose replaces it at runtime.");
        }

        static void AssertInteractionRayDefaults(XRRayInteractor ray)
        {
            Assert.That(ray, Is.Not.Null);
            Assert.That(ray.lineType, Is.EqualTo(XRRayInteractor.LineType.StraightLine));
            Assert.That(ray.hitDetectionType, Is.EqualTo(XRRayInteractor.HitDetectionType.Raycast));
            Assert.That(ray.hitClosestOnly, Is.True);
            Assert.That(ray.blendVisualLinePoints, Is.True);
            Assert.That(ray.raycastSnapVolumeInteraction, Is.EqualTo(XRRayInteractor.QuerySnapVolumeInteraction.Ignore));
            Assert.That(ray.enableUIInteraction, Is.True);
            Assert.That(ray.blockUIOnInteractableSelection, Is.False,
                "Block targeting must not suppress UI clicks while a menu is visible.");
            Assert.That(ray.interactionLayers.value, Is.EqualTo(BlockiverseRayDefaults.DefaultXriInteractionLayerMask),
                "World-space UI and simple interactables should keep XRI Default overlap; selection inputs stay disabled elsewhere.");
            Assert.That(ray.maxRaycastDistance, Is.EqualTo(CreativeInteractionController.MaxBlockInteractionReachMeters).Within(0.001f));
        }

        static void AssertTeleportRayDefaults(XRRayInteractor ray)
        {
            Assert.That(ray, Is.Not.Null);
            Assert.That(ray.lineType, Is.EqualTo(XRRayInteractor.LineType.ProjectileCurve));
            Assert.That(ray.velocity, Is.EqualTo(BlockiverseRayDefaults.TeleportSpeed));
            Assert.That(ray.acceleration, Is.EqualTo(BlockiverseRayDefaults.TeleportAcceleration));
            Assert.That(ray.sampleFrequency, Is.EqualTo(BlockiverseRayDefaults.TeleportSamples));
            var arc = ray.GetComponent<XRInteractorLineVisual>();
            Assert.That(arc.treatSelectionAsValidState || arc.stopLineAtSelection, Is.False);
            var blocked = arc.blockedReticle;
            Assert.That(blocked, Is.Not.Null);
            Assert.That(blocked.GetComponent<Collider>(), Is.Null);
            Assert.That(blocked.transform.parent, Is.EqualTo(ray.transform));
            Assert.That(blocked.activeSelf, Is.False);
            var cross = blocked.GetComponent<LineRenderer>();
            Assert.That(cross.positionCount, Is.EqualTo(5));
            Assert.That(cross.useWorldSpace || cross.loop, Is.False);
            Assert.That(cross.GetPosition(0), Is.EqualTo(-cross.GetPosition(1)));
            Assert.That(cross.GetPosition(3), Is.EqualTo(-cross.GetPosition(4)));
            Assert.That(ray.selectActionTrigger, Is.EqualTo(XRBaseInputInteractor.InputTriggerType.State));
            Assert.That(ray.keepSelectedTargetValid, Is.False);
            var marker = ray.GetComponent<XRInteractorLineVisual>().reticle;
            Assert.That(marker, Is.Not.Null);
            Assert.That(marker.transform.parent, Is.EqualTo(ray.transform));
            Assert.That(marker.activeSelf, Is.False);
            Assert.That(marker.GetComponent<Collider>(), Is.Null);
            var ring = marker.GetComponent<LineRenderer>();
            Assert.That(ring.useWorldSpace, Is.False);
            Assert.That(ring.loop, Is.True);
            Assert.That(ring.positionCount, Is.EqualTo(32));
            for (int i = 0; i < ring.positionCount; i++)
            {
                var point = ring.GetPosition(i);
                Assert.That(point.y, Is.InRange(.01f, .05f));
                Assert.That(new Vector2(point.x, point.z).magnitude,
                    Is.EqualTo(BlockiverseInputRig.BodyRadiusMeters).Within(.001f));
            }
            Assert.That(ray.hitDetectionType, Is.EqualTo(XRRayInteractor.HitDetectionType.Raycast));
            Assert.That(ray.hitClosestOnly, Is.True);
            Assert.That(ray.blendVisualLinePoints, Is.True);
            Assert.That(ray.raycastSnapVolumeInteraction, Is.EqualTo(XRRayInteractor.QuerySnapVolumeInteraction.Ignore));
            Assert.That(ray.enableUIInteraction, Is.False);
        }

        static void AssertLineVisualDefaults(XRInteractorLineVisual lineVisual)
        {
            Assert.That(lineVisual.lineWidth, Is.EqualTo(0.01f).Within(0.0001f));
            Assert.That(lineVisual.overrideInteractorLineOrigin, Is.False);
            Assert.That(lineVisual.lineOriginTransform, Is.Null);
            Assert.That(lineVisual.overrideInteractorLineLength, Is.False);
            Assert.That(lineVisual.autoAdjustLineLength, Is.True);
            Assert.That(lineVisual.minLineLength, Is.EqualTo(0.75f).Within(0.001f));
            Assert.That(lineVisual.stopLineAtFirstRaycastHit, Is.True);
            Assert.That(lineVisual.smoothMovement, Is.False,
                "Controller-tracked rays should not smooth visual points across startup pose changes.");
        }

        static void AssertBinding(InputActionProperty property, string expectedPath)
        {
            Assert.That(property.action, Is.Not.Null);
            Assert.That(property.action.bindings, Has.Some.Matches<InputBinding>(
                binding => binding.effectivePath == expectedPath || binding.path == expectedPath));
        }

        static void AssertJumpProviderUsesGatedInput(JumpProvider jumpProvider)
        {
            Assert.That(jumpProvider.jumpInput.inputSourceMode,
                Is.EqualTo(XRInputButtonReader.InputSourceMode.ManualValue));
            Assert.That(jumpProvider.jumpInput.manualPerformed, Is.False);
        }

        static void AssertControllerRoleActions(InputActionMap map, string handUsage)
        {
            string controllerPath = $"<XRController>{{{handUsage}}}";
            InputAction primary = map.FindAction(BlockiverseInputActionNames.PrimaryButton, throwIfNotFound: false);
            InputAction secondary = map.FindAction(BlockiverseInputActionNames.SecondaryButton, throwIfNotFound: false);
            InputAction sprint = map.FindAction(BlockiverseInputActionNames.Sprint, throwIfNotFound: false);
            InputAction crouch = map.FindAction(BlockiverseInputActionNames.Crouch, throwIfNotFound: false);

            Assert.That(primary, Is.Not.Null, $"{map.name}/Primary Button should exist.");
            Assert.That(primary.bindings,
                Has.Some.Matches<InputBinding>(b => (b.effectivePath ?? b.path ?? "") == $"{controllerPath}/primaryButton"),
                $"{map.name}/Primary Button should be bound to {controllerPath}/primaryButton.");
            Assert.That(secondary, Is.Not.Null, $"{map.name}/Secondary Button should exist.");
            Assert.That(secondary.bindings,
                Has.Some.Matches<InputBinding>(b => (b.effectivePath ?? b.path ?? "") == $"{controllerPath}/secondaryButton"),
                $"{map.name}/Secondary Button should be bound to {controllerPath}/secondaryButton.");
            Assert.That(sprint, Is.Not.Null, $"{map.name}/Sprint should exist.");
            Assert.That(sprint.bindings,
                Has.Some.Matches<InputBinding>(b => (b.effectivePath ?? b.path ?? "") == $"{controllerPath}/thumbstickClicked"),
                $"{map.name}/Sprint should be bound to {controllerPath}/thumbstickClicked.");
            Assert.That(crouch, Is.Not.Null, $"{map.name}/Crouch should exist.");
            Assert.That(crouch.bindings,
                Has.Some.Matches<InputBinding>(b => (b.effectivePath ?? b.path ?? "") == $"{controllerPath}/secondaryButton"),
                $"{map.name}/Crouch should be bound to {controllerPath}/secondaryButton.");

            // The trap this guards: EnsureButtonAction in the schema-repair path only ever ADDS a
            // missing binding and never removes a stale one, so forgetting the removal would leave
            // crouch firing from BOTH the B button and the stick click after the next regeneration.
            Assert.That(crouch.bindings,
                Has.None.Matches<InputBinding>(b => (b.effectivePath ?? b.path ?? "") == $"{controllerPath}/thumbstickClicked"),
                $"{map.name}/Crouch must not keep its old stick-click binding.");

            Assert.That(map.FindAction("Block Editing Toggle", throwIfNotFound: false), Is.Null);
        }

        static void AssertButtonReaderReferencesAction(XRInputButtonReader reader, InputAction action, string message)
        {
            Assert.That(reader.inputSourceMode,
                Is.EqualTo(XRInputButtonReader.InputSourceMode.InputActionReference),
                message);
            Assert.That(reader.inputActionReferencePerformed?.action,
                Is.SameAs(action),
                message);
        }

        static void AssertActionPropertyUsesGeneratedReference(InputActionProperty property, string context)
        {
            AssertGeneratedReference(property.reference, context);
            Assert.That(property.action, Is.Not.Null, $"{context} should resolve a generated action.");
        }

        static void AssertButtonReaderUsesGeneratedReference(XRInputButtonReader reader, string context, bool allowUnused)
        {
            if (allowUnused && reader.inputSourceMode == XRInputButtonReader.InputSourceMode.Unused)
                return;

            Assert.That(reader.inputSourceMode,
                Is.EqualTo(XRInputButtonReader.InputSourceMode.InputActionReference),
                $"{context} should use InputActionReference mode.");
            AssertGeneratedReference(reader.inputActionReferencePerformed, context);
        }

        static void AssertValueReaderUsesGeneratedReference(XRInputValueReader<Vector2> reader, string context, bool allowUnused)
        {
            if (allowUnused && reader.inputSourceMode == XRInputValueReader.InputSourceMode.Unused)
                return;

            Assert.That(reader.inputSourceMode,
                Is.EqualTo(XRInputValueReader.InputSourceMode.InputActionReference),
                $"{context} should use InputActionReference mode.");
            AssertGeneratedReference(reader.inputActionReference, context);
        }

        static void AssertGeneratedReference(InputActionReference reference, string context)
        {
            Assert.That(reference, Is.Not.Null, $"{context} should use a generated InputActionReference asset.");
            Assert.That(reference.action, Is.Not.Null, $"{context} reference should resolve an action.");

            string path = AssetDatabase.GetAssetPath(reference);

            Assert.That(path, Does.StartWith(BlockiverseProject.InputActionReferencesFolderPath + "/"),
                $"{context} should reference an asset-owned InputActionReference, not a scene-local object.");
        }

        static void AssertControllerPoseDriver(GameObject instance, string controllerName, string positionPath, string rotationPath)
        {
            Transform controller = instance.transform.Find($"Camera Offset/{controllerName}");

            Assert.That(controller, Is.Not.Null);

            TrackedPoseDriver driver = controller.GetComponent<TrackedPoseDriver>();

            Assert.That(driver, Is.Not.Null);
            Assert.That(driver.enabled, Is.True);
            Assert.That(driver.updateType, Is.EqualTo(TrackedPoseDriver.UpdateType.UpdateAndBeforeRender));
            Assert.That(driver.trackingType, Is.EqualTo(TrackedPoseDriver.TrackingType.RotationAndPosition));
            AssertBinding(driver.positionInput, positionPath);
            AssertBinding(driver.rotationInput, rotationPath);
        }

        static void AssertGravityUsesVoxelTerrainMask(GravityProvider gravityProvider)
        {
            Assert.That(gravityProvider.sphereCastLayerMask.value, Is.EqualTo(BlockiverseProject.InteractionLayerMask),
                "Gravity grounding must ignore the player CharacterController and only test voxel terrain.");
            Assert.That(gravityProvider.sphereCastLayerMask.value & BlockiverseProject.FluidLayerMask, Is.EqualTo(0),
                "Gravity grounding must exclude the fluid layer: scene queries ignore excludeLayers, so a fluid collider in this mask reads as solid ground.");
            Assert.That(gravityProvider.sphereCastTriggerInteraction, Is.EqualTo(QueryTriggerInteraction.Ignore));
        }

        // The two rays deliberately want DIFFERENT masks, so this is parameterised by ray rather
        // than asserting one shared value. The interaction ray must reach passable vegetation or
        // no plant can be mined or harvested; the teleport ray must NOT, or an arc aimed across a
        // meadow lands on top of the grass instead of passing through to the ground
        // (vegetation ruleset §4a.4). Asserting a single mask for both is what previously let the
        // interaction ray silently lose vegetation.
        static void AssertRayTargetsTerrainAndFluid(Transform rigRoot, string rayName, bool includesPassable, bool includesPanels = false)
        {
            int expected = includesPassable
                ? includesPanels ? BlockiverseProject.PointerRaycastLayerMask : BlockiverseProject.VoxelInteractionRaycastLayerMask
                : BlockiverseProject.TeleportRaycastLayerMask;

            foreach (string hand in new[] { "Left", "Right" })
            {
                XRRayInteractor ray = rigRoot
                    .Find($"Camera Offset/{hand} Controller/{rayName}")
                    ?.GetComponent<XRRayInteractor>();

                Assert.That(ray, Is.Not.Null, $"{hand} Controller/{rayName} should exist on the generated rig.");
                Assert.That(ray.raycastMask.value & BlockiverseProject.VoxelGroundLayerMask, Is.Not.EqualTo(0),
                    $"{hand} {rayName} must still hit solid voxel terrain.");
                Assert.That(ray.raycastMask.value & BlockiverseProject.FluidLayerMask, Is.Not.EqualTo(0),
                    $"{hand} {rayName} must hit fluid surfaces: block targeting, drink/bucket fill, and teleport landings all stop at the water surface.");

                if (includesPassable)
                {
                    Assert.That(ray.raycastMask.value & BlockiverseProject.PassableLayerMask, Is.Not.EqualTo(0),
                        $"{hand} {rayName} must hit passable vegetation, or plants cannot be targeted, mined or harvested.");
                }
                else
                {
                    Assert.That(ray.raycastMask.value & BlockiverseProject.PassableLayerMask, Is.EqualTo(0),
                        $"{hand} {rayName} must NOT hit passable vegetation: the teleport arc has to pass through grass and land on the ground beneath it.");
                }

                Assert.That(ray.raycastMask.value, Is.EqualTo(expected),
                    $"{hand} {rayName} should target exactly its canonical mask.");
            }
        }

        static T GetAvatarProperty<T>(Component avatarRig, string propertyName)
        {
            return (T)avatarRig.GetType().GetProperty(propertyName).GetValue(avatarRig);
        }
    }
}
