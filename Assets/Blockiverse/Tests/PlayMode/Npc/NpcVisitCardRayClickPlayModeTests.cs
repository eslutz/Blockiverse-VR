using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.UI;
using Blockiverse.VR;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Tests.PlayMode
{
    // Real presses travel through Input System, XRI and UI Toolkit. All panels share the
    // same layer. Exercise both exclusive panels and the wrist with world input still live.
    public sealed partial class NpcVisitCardRayClickPlayModeTests : BlockiverseInputPlayModeFixture
    {
        const string ControllerLayout = "BlockiverseVisitCardController";
        const string TargetLabel = "Leave";
        const int VisitLayers = BlockiverseProject.PanelLayerMask;

        sealed class CardVisit
        {
            public BlockiverseMenuController Menu;
            public MultiplayerSurvivalSync Sync;
            public BlockiverseInputRig Rig;
            public NpcJournalController Journal;
            public PanelInputConfiguration PanelInput;
            public BoxCollider Card;
            public Role PressingHand;
            public XRRayInteractor Ray;
            public Transform Hand;
            public Transform Head;
            public Vector3 PanelRayOffset = new(.09f, -.12f, .11f);
            public XRController Device;
            public ButtonControl Trigger;
            public GameObject Cursor;
            public NpcView Resident;
            public bool Occluded;
            public GameObject Occluder;
            public readonly List<Collider> Cleared = new();

            public string OpenFailure;
            public Button Target;
            public int Moves, Downs, Ups, Clicks, PanelLayers;
            public string LastDown = "none";
            public bool PressRead, PressHeld;

            public bool Clicked, Left, Definite;
            public string Report = "";
        }

        // The test runner abandons a test coroutine without disposing it when a nested coroutine
        // throws, so the finally block in ClickLeave does not run on those paths. TearDown runs
        // on every path and must put back the process-wide focus gate for the tests that follow.
        Action restore;
        LanMultiplayerScreenController ownedLan;

        static T Find<T>() where T : Object => Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);

        [TearDown]
        public override void TearDown()
        {
            try
            {
                Restore();
            }
            finally
            {
                base.TearDown();
            }
        }

        void Restore()
        {
            Action pending = restore;
            restore = null;
            pending?.Invoke();
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator TriggerOnVisitCardLeaveButtonClosesTheVisitWhileTheVisitRayMaskIsActive() =>
            ClickLeave(false);

        [UnityTest, Timeout(300000)]
        public IEnumerator TriggerOnVisitCardLeaveButtonClosesTheVisitThroughAResidentContactBody() =>
            ClickLeave(true);

        [UnityTest, Timeout(300000)]
        public IEnumerator LeftTriggerClicksThroughNellWithBothControllersTracked() =>
            ClickLeave(true, Role.Left, true);

        [UnityTest, Timeout(300000)]
        public IEnumerator RightTriggerClicksThroughNellWithBothControllersTracked() =>
            ClickLeave(true, Role.Right, true);

        IEnumerator ClickLeave(bool occluded, Role pressing = Role.Right, bool dual = false) =>
            WithTrackedHands(occluded, pressing, dual);

        IEnumerator WithTrackedHands(bool occluded, Role pressing, bool dual,
            Func<CardVisit, XRController, IEnumerator> exercise = null, bool creative = false, bool platform = false)
        {
            // Use the production action bindings, including the measured grip-to-aim fallback
            // for a controller that does not report an explicit pointer pose.
            InputSystem.RegisterLayout(@"{
                ""name"": """ + ControllerLayout + @""", ""extend"": ""XRController"",
                ""controls"": [
                    {""name"":""triggerPressed"", ""layout"":""Button""},
                    {""name"":""menuButton"", ""layout"":""Button""},
                    {""name"":""thumbstickClicked"", ""layout"":""Button""},
                    {""name"":""thumbstick"", ""layout"":""Stick""},
                    {""name"":""gripPressed"", ""layout"":""Button""}
                ]
            }");
            var device = (XRController)InputSystem.AddDevice(ControllerLayout);
            InputSystem.SetDeviceUsage(device, pressing == Role.Right ? CommonUsages.RightHand : CommonUsages.LeftHand);
            XRController other = null;
            if (dual)
            {
                other = (XRController)InputSystem.AddDevice(ControllerLayout);
                InputSystem.SetDeviceUsage(other, pressing == Role.Right ? CommonUsages.LeftHand : CommonUsages.RightHand);
            }

            // With no headset the starter logs an error ten seconds into the session, which
            // would fail whichever case happens to be running. It has no part in this test, and
            // it has to go before the scene load, which can itself outlast those ten seconds.
            var xrStarter = GameObject.Find("XR Starter Helper");
            if (xrStarter != null) Object.Destroy(xrStarter);
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;

            var menu = Find<BlockiverseMenuController>();
            var world = Find<CreativeWorldManager>();
            var sync = world.SurvivalSession;
            Assert.That(sync, Is.Not.Null, "Boot must bind its own inventory and population to the loaded terrain.");
            var rig = Find<BlockiverseInputRig>();
            var journal = Find<NpcJournalController>();
            var panelInput = Find<PanelInputConfiguration>();
            Assert.That(journal, Is.Not.Null, "Setup: Boot has no resident journal panel.");
            Assert.That(panelInput, Is.Not.Null, "Setup: Boot has no PanelInputConfiguration.");
            var origin = rig.GetComponent<XROrigin>();
            var settings = rig.ComfortSettings;
            var persistence = rig.GetComponent<BlockiverseSettingsPersistence>();
            var anchor = rig.GetComponentsInChildren<BlockiverseControllerAnchor>(true)
                .Single(candidate => candidate.Role == pressing);
            var driver = anchor.GetComponent<TrackedPoseDriver>();
            var alternate = rig.GetComponentsInChildren<BlockiverseControllerAnchor>(true)
                .Single(candidate => candidate.Role != pressing);
            var second = alternate.GetComponent<TrackedPoseDriver>();
            var previous = (second.positionInput, second.rotationInput, second.trackingStateInput);
            InputAction secondPosition = dual ? previous.positionInput.action.Clone() : null;
            InputAction secondRotation = dual ? previous.rotationInput.action.Clone() : null;
            InputAction secondTracking = dual ? previous.trackingStateInput.action.Clone() : null;
            InputActionProperty originalPosition = driver.positionInput;
            InputActionProperty originalRotation = driver.rotationInput;
            InputActionProperty originalTracking = driver.trackingStateInput;
            InputActionAsset originalActions = rig.InputActions;
            // The shared Boot asset can retain controls resolved by an earlier InputSystem.
            // Clone its authored bindings into this fixture's input runtime. The real pose
            // driver, ray origin, UI Press reader and XRI ray still run.
            InputActionAsset actions = InputActionAsset.FromJson(originalActions.ToJson());
            InputAction position = originalPosition.action.Clone();
            InputAction rotation = originalRotation.action.Clone();
            InputAction tracking = originalTracking.action.Clone();
            bool persisting = persistence != null && persistence.enabled;
            bool single = settings.SingleControllerEnabled;
            Role singleHand = settings.SingleControllerHand;
            bool body = rig.CharacterController.enabled;
            int shippedLayers = panelInput.interactionLayers.value;

            // XRI makes this same substitution whenever an XR display is active
            // (XRUIToolkitHandler.UpdateEventSystem). Without a headset, a desktop editor that
            // is not the focused application drops every UI Toolkit input event on every layer.
            FieldInfo focusGate = typeof(UIDocument).Assembly
                .GetType("UnityEngine.UIElements.DefaultEventSystem")
                ?.GetField("IsEditorRemoteConnected", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (focusGate != null && focusGate.FieldType != typeof(Func<bool>))
                focusGate = null;
            object shippedFocusGate = focusGate?.GetValue(null);

            var visit = new CardVisit
            {
                Menu = menu,
                Sync = sync,
                Rig = rig,
                Journal = journal,
                PanelInput = panelInput,
                Card = journal.GetComponent<BoxCollider>(),
                PressingHand = pressing,
                Ray = pressing == Role.Right ? rig.RightInteractionRay : rig.LeftInteractionRay,
                Hand = anchor.transform,
                Head = origin.Camera.transform,
                Device = device,
                Trigger = device.GetChildControl<ButtonControl>("triggerPressed"),
                Occluded = occluded
            };
            Assert.That(visit.Card, Is.Not.Null, "Setup: the resident journal panel has no box collider.");
            Assert.That(visit.Ray, Is.Not.Null, "Setup: the rig has no interaction ray for this hand.");

            VisualElement panelRoot = null;
            EventCallback<PointerMoveEvent> onMove = _ => visit.Moves++;
            EventCallback<PointerDownEvent> onDown = evt =>
            {
                visit.Downs++;
                visit.LastDown = Describe(evt.target as VisualElement);
            };
            EventCallback<PointerUpEvent> onUp = _ => visit.Ups++;
            EventCallback<ClickEvent> onClick = evt =>
            {
                if (IsTarget(journal, evt.target as VisualElement))
                    visit.Clicks++;
            };

            restore = () =>
            {
                focusGate?.SetValue(null, shippedFocusGate);
                if (panelRoot != null)
                {
                    panelRoot.UnregisterCallback(onMove, TrickleDown.TrickleDown);
                    panelRoot.UnregisterCallback(onDown, TrickleDown.TrickleDown);
                    panelRoot.UnregisterCallback(onUp, TrickleDown.TrickleDown);
                    panelRoot.UnregisterCallback(onClick, TrickleDown.TrickleDown);
                }
                if (visit.Occluder != null)
                    Object.Destroy(visit.Occluder);
                foreach (Collider cleared in visit.Cleared)
                {
                    if (cleared != null)
                        cleared.enabled = true;
                }
                menu.ClosePeopleScreen();
                // Restore the fixture baseline even after an assertion failure.
                if (panelInput != null)
                    panelInput.interactionLayers = shippedLayers;
                driver.positionInput = originalPosition;
                driver.rotationInput = originalRotation;
                driver.trackingStateInput = originalTracking;
                if (dual)
                {
                    second.positionInput = previous.positionInput;
                    second.rotationInput = previous.rotationInput;
                    second.trackingStateInput = previous.trackingStateInput;
                    secondPosition.Dispose();
                    secondRotation.Dispose();
                    secondTracking.Dispose();
                }
                rig.Configure(originalActions);
                rig.RepairRuntimeTracking();
                actions.Disable();
                Object.Destroy(actions);
                settings.SingleControllerEnabled = single;
                settings.SingleControllerHand = singleHand;
                rig.CharacterController.enabled = body;
                if (persistence != null)
                    persistence.enabled = persisting;
                InputSystem.RemoveDevice(device);
                if (other != null) InputSystem.RemoveDevice(other);
                position.Dispose();
                rotation.Dispose();
                tracking.Dispose();
            };

            try
            {
                focusGate?.SetValue(null, (Func<bool>)(() => true));

                menu.ShowTitleScreen();
                menu.DispatchAction(MenuActions.TitleNewWorld);
                yield return null;
                var create = Find<NewWorldScreenController>().Root;
                if (creative) Find<NewWorldScreenController>().CycleSelector(0, true);
                create.Q<TextField>("bv-name-field").value = creative ? "Creative ray" : "Visit card ray";
                create.Q<TextField>("bv-seed-field").value = "6401";
                menu.DispatchAction(MenuActions.NewWorldCreate);
                double deadline = Time.realtimeSinceStartupAsDouble + 60;
                while ((!BlockiverseRuntimeState.AllowWorldInput || rig.LocomotionSuppressed) &&
                       Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True,
                    "Setup: the new world did not reach gameplay.");
                Assert.That(world.GameMode == WorldGameMode.Creative, Is.EqualTo(creative));
                var transition = rig.GetComponent<BlockiverseComfortTransition>();
                while (transition != null && transition.IsTransitioning &&
                       Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                rig.CharacterController.enabled = false;
                if (creative || platform)
                {
                    var bounds = world.World.Bounds;
                    // The fixture exercises Fly on and off. Stand on solid ground while
                    // measuring the world-space ray so gravity cannot carry the rig away.
                    int x = bounds.Width / 2, z = bounds.Depth / 2, floor = bounds.Height - 7;
                    var floorCell = new BlockPosition(x, floor, z);
                    world.World.SetBlock(floorCell, BlockRegistry.Graystone);
                    world.Presentation.RebuildSpawnRegion(floorCell);
                    Physics.SyncTransforms();
                    Assert.That(Physics.Raycast(new Vector3(x + .5f, floor + 2, z + .5f), Vector3.down,
                        1.2f, BlockiverseProject.InteractionLayerMask), Is.True, "The test platform needs a cooked collider.");
                    origin.MoveCameraToWorldLocation(new Vector3(x + .5f,
                        floor + 1.01f + origin.CameraInOriginSpaceHeight, z + .5f));
                    rig.CharacterController.enabled = true;
                    yield return Until(() => rig.GravityProvider.isGrounded,
                        () => $"a supported player at {floorCell}, head {origin.Camera.transform.position}");
                }
                else
                {
                    Assert.That(world.Sites, Is.Not.Null, "Setup: the new world has no sites.");
                    Assert.That(world.Sites.TryFind(WorldSites.Shelter, out var camp), Is.True,
                        "Setup: the new world has no shelter site.");
                    origin.MoveCameraToWorldLocation(new Vector3(camp.X + .5f, camp.Y + 1.6f, camp.Z + .5f));
                }
                BlockiverseRigPlacement.NotifyRelocation(rig.transform);

                if (persistence != null)
                    persistence.enabled = false;
                settings.SingleControllerHand = pressing;
                settings.SingleControllerEnabled = !dual;
                rig.Configure(actions);
                // Configure rewires the locomotion providers only. The ray's UI Press reader
                // would keep pointing at the shared asset without this.
                rig.RepairRuntimeTracking();
                // Give the pose driver a valid rotation before it binds; the device default
                // is a zero quaternion.
                InputState.Change(device.deviceRotation, Quaternion.identity);
                InputState.Change(device.devicePosition, visit.Hand.parent.InverseTransformPoint(
                    visit.Head.position + visit.Head.forward * .3f - visit.Head.up * .3f));
                driver.positionInput = new InputActionProperty(position);
                driver.rotationInput = new InputActionProperty(rotation);
                driver.trackingStateInput = new InputActionProperty(tracking);
                Press(device.isTracked);
                InputState.Change(device.trackingState, 3);
                if (other != null)
                {
                    InputState.Change(other.deviceRotation, Quaternion.Euler(0, 180, 0));
                    InputState.Change(other.devicePosition, visit.Hand.parent.InverseTransformPoint(
                        visit.Head.position - visit.Head.forward * .25f - visit.Head.up * .35f));
                    second.positionInput = new InputActionProperty(secondPosition);
                    second.rotationInput = new InputActionProperty(secondRotation);
                    second.trackingStateInput = new InputActionProperty(secondTracking);
                    Press(other.isTracked);
                    InputState.Change(other.trackingState, 3);
                }
                yield return Until(() => anchor.IsTracked && rig.CanUseHand(pressing) &&
                    (!dual || alternate.IsTracked && rig.CanUseHand(alternate.Role)),
                    () => $"a tracked {pressing} ray (tracked={anchor.IsTracked}, dual={dual}, " +
                        $"other tracked={alternate.IsTracked}, left={rig.LeftInteractionRay.isActiveAndEnabled}, " +
                        $"right={rig.RightInteractionRay.isActiveAndEnabled}, single={rig.SingleControllerEnabled})");
                yield return AcquirePointer(visit);
                InputActionReference press = visit.Ray.uiPressInput.inputActionReferencePerformed;
                Assert.That(press != null && press.action != null && press.action.actionMap.asset == actions, Is.True,
                    "Setup: the controller ray's UI Press reader is not bound to this fixture's actions.");

                if (exercise != null)
                {
                    yield return exercise(visit, other);
                    yield break;
                }

                deadline = Time.realtimeSinceStartupAsDouble + 8;
                while ((!sync.VisibleNpcs.Any(n => n.Kind == NpcKind.Nell) || Find<NpcWorldPresenter>().VisibleCount == 0) &&
                       Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                visit.Resident = sync.VisibleNpcs.FirstOrDefault(n => n.Kind == NpcKind.Nell);
                Assert.That(visit.Resident.Id, Is.Positive,
                    $"Setup: the host should publish a nearby wickkeeper. Visible={sync.VisibleNpcs.Count}, " +
                    $"head={visit.Head.position}, seed={world.World.Seed}, mode={sync.CurrentMode}, " +
                    $"screen={menu.Router.ActiveScreen.ScreenId}, running={BlockiverseRuntimeState.WorldRunning}.");

                yield return OpenVisit(visit);
                Assert.That(visit.OpenFailure, Is.Null, "Visit precondition failed: " + visit.OpenFailure + ".");
                Assert.That(visit.Ray.isActiveAndEnabled, Is.True);
                if (dual)
                {
                    Assert.That(rig.LeftInteractionRay.raycastMask.value, Is.EqualTo(VisitLayers));
                    Assert.That(rig.RightInteractionRay.raycastMask.value, Is.EqualTo(VisitLayers));
                }
                Assert.That(menu.Router.IsGamePaused, Is.False, "Setup: a visit must not pause the world.");

                panelRoot = journal.Root.panel.visualTree;
                panelRoot.RegisterCallback(onMove, TrickleDown.TrickleDown);
                panelRoot.RegisterCallback(onDown, TrickleDown.TrickleDown);
                panelRoot.RegisterCallback(onUp, TrickleDown.TrickleDown);
                panelRoot.RegisterCallback(onClick, TrickleDown.TrickleDown);

                string scene = occluded
                    ? "with a resident contact body between the controller and the card"
                    : "with a clear line from the controller to the card";
                string context =
                    $"Shipped panel input layers={shippedLayers} ({Layers(shippedLayers)}), visit card layer=" +
                    $"{BlockiverseProject.PanelLayerIndex}, controller ray mask during the visit={VisitLayers}. " +
                    $"Application.isFocused={Application.isFocused}, editor focus gate bypassed={focusGate != null}.";

                yield return Attempt(visit);
                if (!visit.Definite)
                    Assert.Fail("INCONCLUSIVE: no stable trigger click could be made on the visit card " +
                        scene + ". " + visit.Report + " " + context);
                // The report names the panel input layers at the press. Anything but the visit
                // layer alone means the visit did not narrow them; the visit layer alone with no
                // click means the harness or the panel event system lost the press.
                if (!visit.Clicked)
                    Assert.Fail("NOT DELIVERED: a real trigger press and release aimed at the visit card's Leave button " +
                        scene + " did not reach the button while the visit ray mask was active. The XRI ray hit the card " +
                        "and read the press, so the loss is in UI Toolkit's own panel raycast. " + visit.Report + " " +
                        context);
                Assert.That(visit.Left, Is.True,
                    "DELIVERED WITHOUT EFFECT: the Leave button received the click " + scene +
                    " but the visit stayed open. " + visit.Report + " " + context);
                Assert.That(rig.PanelOwnsInput, Is.False, "Leave must restore world interaction.");
                Assert.That(visit.Ray.raycastMask.value, Is.EqualTo(BlockiverseProject.VoxelInteractionRaycastLayerMask));
                Assert.That(panelInput.interactionLayers.value, Is.EqualTo(shippedLayers));
                Assert.That(shippedLayers, Is.EqualTo(BlockiverseProject.PanelLayerMask));
            }
            finally
            {
                Restore();
            }
        }

        IEnumerator OpenVisit(CardVisit visit)
        {
            visit.Sync.InspectNpc(visit.Resident.Id);
            yield return null;
            yield return null;
            if (visit.Journal.AcceptsInput)
                yield return AcquirePointer(visit);
            VisualElement root = visit.Journal.Root;
            visit.OpenFailure =
                !visit.Menu.IsActiveScreen(MenuActions.PeopleScreen)
                    ? "inspecting the resident did not open the People screen"
                : root == null || !root.ClassListContains("npc-meeting")
                    ? "the People screen did not open as a visit card"
                : !visit.Journal.AcceptsInput
                    ? "the visit card does not accept input"
                : !visit.Rig.PanelOwnsInput
                    ? "the player panel does not own input"
                : visit.Ray.raycastMask.value != VisitLayers
                    ? $"the controller ray mask is {visit.Ray.raycastMask.value}, not the visit mask {VisitLayers}"
                : visit.Journal.gameObject.layer != BlockiverseProject.PanelLayerIndex
                    ? $"the visit card is on layer {visit.Journal.gameObject.layer}, not the panel layer"
                : !visit.Ray.gameObject.activeInHierarchy
                    ? "the controller interaction ray is not active"
                : null;
        }

        // The card redraws its buttons whenever the resident's state changes, and it is placed
        // again when its size changes. Aim only at a button and a pose that have stopped moving.
        static IEnumerator Settle(CardVisit visit)
        {
            visit.Target = null;
            Button last = null;
            Vector3 lastPosition = default;
            Quaternion lastRotation = Quaternion.identity;
            int steady = 0;
            double deadline = Time.realtimeSinceStartupAsDouble + 6;
            while (steady < 6 && Time.realtimeSinceStartupAsDouble < deadline)
            {
                yield return null;
                Button now = FindTarget(visit.Journal);
                Transform card = visit.Journal.transform;
                bool ready = now != null && now.panel != null && visit.Journal.AcceptsInput && visit.Card.enabled &&
                    now.layout.width > 1f && now.layout.height > 1f;
                bool still = ReferenceEquals(now, last) && (card.position - lastPosition).sqrMagnitude < 1e-8f &&
                    Quaternion.Angle(card.rotation, lastRotation) < .01f;
                steady = ready && still ? steady + 1 : 0;
                last = now;
                lastPosition = card.position;
                lastRotation = card.rotation;
            }
            visit.Target = steady >= 6 ? last : null;
        }

        IEnumerator Attempt(CardVisit visit)
        {
            visit.Clicked = visit.Left = visit.Definite = false;
            visit.PanelLayers = 0;
            string outcome = "not attempted";
            int rounds = 0;
            while (rounds < 4 && !visit.Definite)
            {
                rounds++;
                if (!visit.Menu.IsActiveScreen(MenuActions.PeopleScreen))
                {
                    yield return OpenVisit(visit);
                    if (visit.OpenFailure != null)
                    {
                        outcome = "the visit would not reopen (" + visit.OpenFailure + ")";
                        continue;
                    }
                }
                yield return Settle(visit);
                Button target = visit.Target;
                if (target == null)
                {
                    outcome = "the visit card did not settle with a " + TargetLabel + " button";
                    continue;
                }

                Vector3 point = CentreInWorld(visit.Journal, target);
                Assert.That(Vector3.Distance(visit.Card.ClosestPoint(point), point), Is.LessThan(.01f),
                    $"Setup: the {TargetLabel} button's computed world position {point} is not on the visit card collider " +
                    $"({visit.Card.bounds}).");
                Vector3 normal = visit.Journal.transform.forward;
                if (Vector3.Dot(normal, visit.Head.position - point) < 0f)
                    normal = -normal;

                float standoff = 0f;
                CapsuleCollider capsule = null;
                if (visit.Occluded)
                {
                    if (visit.Occluder == null)
                    {
                        visit.Occluder = new GameObject("Resident between controller and card");
                        NpcContactBody.Attach(visit.Occluder.transform).Bind(visit.Resident);
                    }
                    capsule = visit.Occluder.GetComponentInChildren<CapsuleCollider>();
                    // The body stands upright while the ray leaves the tilted card along its
                    // normal, so the chord through the capsule is longer than its diameter.
                    float halfChord = capsule.radius / Mathf.Max(.35f, new Vector2(normal.x, normal.z).magnitude);
                    standoff = 2f * halfChord + .14f;
                    visit.Occluder.transform.position = point + normal * (halfChord + .07f) - capsule.center;
                    Physics.SyncTransforms();
                }
                else
                {
                    Collider blocker = null;
                    // This case is the unobstructed one. In the headless scene the visited
                    // resident can stand inside the card's approach, or around the controller
                    // itself, so a contact body found there is switched off until the test ends
                    // rather than failing setup.
                    for (int clearing = 0; clearing < 4 && standoff <= 0f; clearing++)
                    {
                        Collider body = null;
                        foreach (float candidate in new[] { .45f, .3f, .18f })
                        {
                            blocker = Blocker(point + normal * candidate, -normal, candidate - .005f);
                            if (blocker == null)
                            {
                                standoff = candidate;
                                break;
                            }
                            if (IsResidentBody(blocker))
                                body = blocker;
                        }
                        if (standoff > 0f || body == null)
                            break;
                        body.enabled = false;
                        visit.Cleared.Add(body);
                        Physics.SyncTransforms();
                    }
                    if (standoff <= 0f)
                        Assert.Fail("Setup: no clear line to the visit card within 0.45 m of its " + TargetLabel +
                            " button; " + blocker.name + " on layer " + blocker.gameObject.layer + " is in the way.");
                }

                Vector3 aimFrom = point + normal * standoff;
                yield return Aim(visit, aimFrom, -normal);
                if (target.panel == null || !visit.Menu.IsActiveScreen(MenuActions.PeopleScreen) ||
                    Vector3.Distance(CentreInWorld(visit.Journal, target), point) > .003f)
                {
                    outcome = "the visit card changed while the controller was aiming";
                    continue;
                }

                Assert.That(visit.Rig.TryGetInteractionRayPose(visit.PressingHand, out Vector3 rayOrigin, out Vector3 rayDirection), Is.True,
                    "Setup: the rig reports no controller interaction ray pose.");
                Assert.That(Vector3.Distance(rayOrigin, aimFrom), Is.LessThan(.01f),
                    $"Setup: the controller ray starts at {rayOrigin}, not at the aimed position {aimFrom}.");
                Assert.That(Vector3.Angle(rayDirection, -normal), Is.LessThan(1f),
                    $"Setup: the controller ray points along {rayDirection}, not at the card along {-normal}.");
                Assert.That(visit.Ray.raycastMask.value, Is.EqualTo(VisitLayers),
                    "The visit ray mask is no longer active on the controller ray at the moment of the press.");
                Assert.That(visit.Ray.TryGetCurrent3DRaycastHit(out RaycastHit seen), Is.True,
                    "The XRI controller ray reports no hit while aimed at the visit card under the visit mask.");
                Assert.That(seen.collider, Is.SameAs(visit.Card),
                    $"The XRI controller ray hit {(seen.collider != null ? seen.collider.name : "nothing")} instead of the visit card.");
                Assert.That(Vector3.Distance(seen.point, point), Is.LessThan(.01f),
                    $"The XRI controller ray hit the card at {seen.point}, not on the {TargetLabel} button at {point}.");
            var dot = GameObject.Find(visit.PressingHand + " pointer hit");
                PointerRendering.AssertVisible(visit.Head, dot, seen.point, "Visit-" + TargetLabel, visit.Journal.transform);
                if (capsule != null)
                {
                    Assert.That(capsule.Raycast(new Ray(aimFrom, -normal), out RaycastHit body, standoff), Is.True,
                        "Setup: the resident contact body is not on the line from the controller to the card.");
                    Assert.That(body.distance, Is.InRange(.01f, standoff - .01f),
                        "Setup: the resident contact body is not strictly between the controller and the card.");
                    Assert.That(capsule.gameObject.layer, Is.EqualTo(BlockiverseProject.InteractionLayerIndex),
                        "Setup: resident contact bodies are expected on the interaction layer.");
                }

                visit.Moves = visit.Downs = visit.Ups = visit.Clicks = 0;
                visit.LastDown = "none";
                visit.PanelLayers = visit.PanelInput.interactionLayers.value;
                // One button edit per input update; the rig and XRI read the press on the
                // frames in between.
                Press(visit.Trigger);
                yield return null;
                yield return null;
                yield return null;
                visit.PressRead = visit.Ray.uiPressInput.ReadIsPerformed();
                visit.PressHeld = visit.Rig.IsUiPressHeld;
                Release(visit.Trigger);
                yield return null;
                yield return null;
                yield return null;
                if (!visit.PressRead)
                    Assert.Fail("INCONCLUSIVE: the trigger press never reached the XRI ray's UI Press input " +
                        $"(rig press held={visit.PressHeld}), so no pointer press was sent.");

                if (visit.Clicks > 0)
                {
                    double deadline = Time.realtimeSinceStartupAsDouble + 2;
                    while (visit.Menu.IsActiveScreen(MenuActions.PeopleScreen) &&
                           Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                    visit.Clicked = visit.Definite = true;
                    visit.Left = !visit.Menu.IsActiveScreen(MenuActions.PeopleScreen);
                    outcome = visit.Left ? "CLICKED and the visit closed" : "CLICKED but the visit stayed open";
                }
                else if (!visit.Menu.IsActiveScreen(MenuActions.PeopleScreen))
                    outcome = "the visit ended on its own before any click";
                else if (target.panel == null)
                    outcome = "the card redrew its buttons during the press";
                else
                {
                    visit.Definite = true;
                    outcome = "NOT DELIVERED";
                }
            }
            visit.Report =
                $"[{outcome} after {rounds} round(s); clicks on {TargetLabel}={visit.Clicks}, " +
                $"pointer downs in the panel={visit.Downs} (last target {visit.LastDown}), ups={visit.Ups}, " +
                $"moves={visit.Moves}, XRI UI Press performed={visit.PressRead}, rig press held={visit.PressHeld}, " +
                $"panel input layers at the press={visit.PanelLayers} ({Layers(visit.PanelLayers)})]";
        }

        // What keeps a controller at this position from a clear line to the card: a collider it
        // would be inside, a resident body before any other, or else the first one along the ray.
        static Collider Blocker(Vector3 start, Vector3 direction, float reach)
        {
            Collider[] around = Physics.OverlapSphere(start, .01f,
                BlockiverseProject.VoxelInteractionRaycastLayerMask, QueryTriggerInteraction.Collide);
            if (around.Length > 0)
                return around.FirstOrDefault(IsResidentBody) ?? around[0];
            return Physics.Raycast(start, direction, out RaycastHit hit, reach,
                BlockiverseProject.VoxelInteractionRaycastLayerMask, QueryTriggerInteraction.Collide)
                ? hit.collider
                : null;
        }

        static bool IsResidentBody(Collider collider) => collider.GetComponentInParent<NpcContactBody>() != null;

        // Use the production input route, including the press that transfers
        // focus. The next press is the first one allowed to interact.
        IEnumerator AcquirePointer(CardVisit visit)
        {
            var rig = visit.Rig;
            var other = visit.PressingHand == Role.Left ? rig.RightInteractionRay : rig.LeftInteractionRay;
            if (rig.PointerHand != visit.PressingHand)
            {
                Assert.That(rig.SingleControllerEnabled, Is.False);
                Press(visit.Trigger);
                yield return null;
                yield return null;
                Assert.That(rig.PointerHand, Is.EqualTo(visit.PressingHand));
                Assert.That(visit.Ray.isActiveAndEnabled || other.isActiveAndEnabled, Is.False,
                    "Neither interactor may deliver a held handoff press.");
                Assert.That(rig.TryReadUiPress(visit.PressingHand, out _), Is.False);
                Release(visit.Trigger);
                yield return null;
            }
            yield return Until(() => visit.Ray.isActiveAndEnabled && !other.isActiveAndEnabled,
                () => $"only the {visit.PressingHand} ray to be enabled (focus {rig.PointerHand})");
        }

        // Places the grip so that the ray origin, not the controller, sits at the requested pose.
        // The first pass measures the rigid grip-to-ray offset the rig applies.
        IEnumerator Aim(CardVisit visit, Vector3 origin, Vector3 direction, bool dualEquip = false)
        {
            Quaternion look = Quaternion.LookRotation(direction, Vector3.up);
            SetGripPose(visit, origin, look);
            if (dualEquip)
            {
                Assert.That(visit.Rig.LeftInteractionRay.isActiveAndEnabled, Is.True);
                Assert.That(visit.Rig.RightInteractionRay.isActiveAndEnabled, Is.True);
            }
            else yield return AcquirePointer(visit);
            yield return null;
            yield return null;
            Transform pivot = visit.Ray.rayOriginTransform != null ? visit.Ray.rayOriginTransform : visit.Ray.transform;
            Quaternion toHand = Quaternion.Inverse(visit.Hand.rotation);
            Quaternion offsetRotation = toHand * pivot.rotation;
            Vector3 offsetPosition = toHand * (pivot.position - visit.Hand.position);
            Quaternion grip = look * Quaternion.Inverse(offsetRotation);
            SetGripPose(visit, origin - grip * offsetPosition, grip);
            yield return null;
            yield return null;
            PointerRendering.CheckGuide(visit.Ray);
        }

        static void SetGripPose(CardVisit visit, Vector3 position, Quaternion rotation)
        {
            Transform space = visit.Hand.parent;
            InputState.Change(visit.Device.devicePosition, space.InverseTransformPoint(position));
            InputState.Change(visit.Device.deviceRotation, Quaternion.Inverse(space.rotation) * rotation);
        }

        static Button FindTarget(NpcJournalController journal)
        {
            VisualElement actions = journal.Root != null ? journal.Root.Q("bv-visit-actions") : null;
            return actions?.Query<Button>().ToList().FirstOrDefault(button => button.text == TargetLabel);
        }

        static bool IsTarget(NpcJournalController journal, VisualElement element)
        {
            VisualElement root = journal.Root;
            for (; element != null; element = element.parent)
            {
                if (element is Button button && button.text == TargetLabel)
                    return root != null && root.Contains(button);
            }
            return false;
        }

        // UI Toolkit maps a world-space element through its own world transform and then the
        // document's GameObject transform (WorldSpaceInput.LocalPointToGameObjectWorldSpace).
        static Vector3 CentreInWorld(Component document, VisualElement element)
        {
            Rect box = element.layout;
            return document.transform.TransformPoint(
                element.worldTransform.MultiplyPoint3x4(new Vector3(box.width * .5f, box.height * .5f, 0f)));
        }

        static string Describe(VisualElement element) =>
            element == null ? "none"
            : element.GetType().Name + "#" + element.name + (element is TextElement text ? " \"" + text.text + "\"" : "");

        static string Layers(int mask) =>
            string.Join(", ", Enumerable.Range(0, 32).Where(layer => (mask & (1 << layer)) != 0));

        static IEnumerator Until(Func<bool> ready, Func<string> expected)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 15;
            while (!ready() && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            Assert.That(ready(), Is.True, "Setup: expected " + expected() + ".");
        }

        [UnityTearDown]
        public IEnumerator CleanUpPoseDrivers()
        {
            // A nested coroutine assertion can abandon FrontEndMenus without
            // entering its finally. A live NGO host survives a single-scene load.
            var lan = ownedLan;
            ownedLan = null;
            if (lan != null && lan.Session != null)
            {
                var manager = lan.Session.NetworkManager;
                if (manager != null && !manager.ShutdownInProgress) lan.StopSession();
                yield return Until(() => manager == null || !manager.IsListening && !manager.ShutdownInProgress,
                    () => "the visit fixture's LAN host to drain before the next Boot");
            }
            yield return BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
        }
    }
}
