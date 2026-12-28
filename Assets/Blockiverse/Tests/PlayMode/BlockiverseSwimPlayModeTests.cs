using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using Blockiverse.VR;
using Blockiverse.WorldGen;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Blockiverse.Tests.PlayMode
{
    // Swim locomotion against the real XRI stack. These run on frame timing rather than as pure
    // functions because the load-bearing behaviour is the gravity LOCK: taking it and never
    // releasing it strands the player floating in mid-air, and failing to take it drops them at
    // XRI's terminal velocity instead of letting them swim.
    public sealed class BlockiverseSwimPlayModeTests
    {
        const int SettleFrames = 30;

        GameObject managerObject;
        GameObject rigObject;
        GameObject seabed;

        [UnitySetUp]
        public IEnumerator LoadPoolScene() => BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();

        [SetUp]
        public void SetUp()
        {
            // Batchmode starves wall-clock deltaTime; without pinning it the sink rate assertions
            // below measure the test machine's scheduler rather than the swim speed.
            Time.captureDeltaTime = 1.0f / 60.0f;
            BlockiverseRuntimeState.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0.0f;

            if (seabed != null)
                Object.DestroyImmediate(seabed);

            SwimRigFixture.DestroyRigImmediate(rigObject);

            if (managerObject != null)
                Object.DestroyImmediate(managerObject);

            BlockiverseRuntimeState.Reset();
        }

        [UnityTest]
        public IEnumerator ASubmergedPlayerDescendsSlowlyUntilSupportedAndPausesWithoutDrift()
        {
            BlockiverseSwimProvider swim = CreateSubmergedRig(out XROrigin origin, out GravityProvider gravity);

            AttachVignetteController();
            yield return WaitFrames(SettleFrames);

            Assert.That(swim.IsSwimming, Is.True,
                "A body-submerged player must be swimming; if this is false the sample points or the state machine are wrong.");
            Assert.That(swim.GravityLockHeld, Is.True,
                "Swimming holds a ForcedOff gravity lock. Without it the player falls at XRI's terminal velocity through the water.");

            float startY = origin.transform.position.y;

            yield return WaitFrames(60);

            Assert.That(swim.VignetteEngaged, Is.True);
            Assert.That(origin.transform.position.y, Is.EqualTo(startY - .1f).Within(.02f));
            BlockiverseRuntimeState.SetRouterState(true, false);
            yield return WaitFrames(4);
            float paused = origin.transform.position.y;
            yield return WaitFrames(20);
            Assert.That(origin.transform.position.y, Is.EqualTo(paused).Within(.005f));
            Assert.That(swim.GravityLockHeld, Is.True);
            BlockiverseRuntimeState.SetRouterState(false, true);

            origin.transform.position = new Vector3(4.5f, 1.12f, 4.5f);
            Physics.SyncTransforms();
            yield return WaitFrames(120);

            Assert.That(origin.transform.position.y, Is.InRange(.94f, 1.13f),
                "The constrained XR body must stop at the floor.");

            // Mining the block underfoot must not leave the swimmer hanging above the hole.
            float rested = origin.transform.position.y;
            seabed.transform.position += Vector3.down * .4f;
            Physics.SyncTransforms();
            yield return WaitFrames(240);
            Assert.That(origin.transform.position.y, Is.EqualTo(rested - .4f).Within(.05f),
                "Sinking resumes when the floor is removed, then stops at the next one.");
        }

        [UnityTest]
        public IEnumerator LeavingTheWaterReleasesTheGravityLockAndGravityResumes()
        {
            // The failure this guards is invisible until it strands someone: a lock taken on entry
            // and never released leaves the player hanging in the air on dry land.
            BlockiverseSwimProvider swim = CreateSubmergedRig(out XROrigin origin, out GravityProvider gravity);

            yield return WaitFrames(SettleFrames);

            Assert.That(swim.GravityLockHeld, Is.True);

            // Out of the water entirely, over the dry half of the world.
            rigObject.transform.position = new Vector3(12.5f, 8.0f, 12.5f);
            Physics.SyncTransforms();

            yield return WaitFrames(SettleFrames);

            Assert.That(swim.IsSwimming, Is.False);
            Assert.That(swim.GravityLockHeld, Is.False,
                "The lock must be handed back the moment the player is no longer swimming.");

            float startY = origin.transform.position.y;

            yield return WaitFrames(30);

            Assert.That(origin.transform.position.y, Is.LessThan(startY - 0.5f),
                "Gravity must actually resume: half a second of falling covers well over half a metre.");
        }

        [UnityTest]
        public IEnumerator LosingTheWorldWhileSwimmingReleasesTheGravityLock()
        {
            // Boot.unity never unloads, so Return to Title swaps the world out from under the
            // provider without disabling it. A lock left held there follows the player into the
            // next world.
            BlockiverseSwimProvider swim = CreateSubmergedRig(out XROrigin origin, out GravityProvider gravity);

            yield return WaitFrames(SettleFrames);

            Assert.That(swim.GravityLockHeld, Is.True);

            Object.DestroyImmediate(managerObject);
            managerObject = null;

            yield return WaitFrames(SettleFrames);

            Assert.That(swim.IsSwimming, Is.False,
                "No world means no fluid; the provider must not keep swimming against a world that is gone.");
            Assert.That(swim.GravityLockHeld, Is.False);
        }

        [UnityTest]
        public IEnumerator DisablingTheProviderReleasesTheGravityLock()
        {
            BlockiverseSwimProvider swim = CreateSubmergedRig(out XROrigin origin, out GravityProvider gravity);

            yield return WaitFrames(SettleFrames);

            Assert.That(swim.GravityLockHeld, Is.True);

            swim.enabled = false;

            yield return null;

            Assert.That(swim.GravityLockHeld, Is.False,
                "A disabled provider that still holds the lock would leave gravity off with nothing left to release it.");
        }

        [UnityTest]
        public IEnumerator TeleportModeKeepsTheJumpProviderOffButStillLetsTheSwimmerRise()
        {
            // The softlock this exists to prevent: jump is gated by locomotion mode, so a
            // teleport-mode player who ended up submerged could swim DOWN (crouch is not
            // mode-gated) and not up, while passive sink pulled them deeper. The swim provider
            // therefore reads the jump ACTION directly rather than the jump provider's enabled
            // state, which stays off underwater in both modes.
            BlockiverseSwimProvider swim = CreateSubmergedRig(out XROrigin origin, out GravityProvider gravity);
            BlockiverseInputRig inputRig = rigObject.GetComponent<BlockiverseInputRig>();
            inputRig.ComfortSettings.LocomotionMode = BlockiverseLocomotionMode.Teleport;

            yield return WaitFrames(SettleFrames);

            Assert.That(swim.IsSwimming, Is.True,
                "Teleport mode must not stop the swim state machine; the player is still in water.");
            Assert.That(inputRig.JumpProvider.enabled, Is.False,
                "Jumping underwater stays meaningless in either locomotion mode.");
            Assert.That(swim.GravityLockHeld, Is.True,
                "Gravity is locked off in teleport mode too, or a teleport-mode swimmer would sink at falling speed.");

            // The rise input cannot be pressed from a test without a device, and this harness wires
            // no InputActionAsset, so the action itself resolves to null here. What matters is that
            // the provider does not depend on the jump PROVIDER, which is off above -- that
            // dependency is what the source-text guard in BlockiverseSwimMotionEditModeTests pins.
        }

        [UnityTest]
        public IEnumerator AHeadHeldAtTheWaterLineDoesNotStrobeBetweenSwimmingAndSurfaced()
        {
            // Drive the real provider through the physical eye sample.
            BlockiverseSwimProvider swim = CreateSubmergedRig(out XROrigin origin, out GravityProvider gravity);
            BlockiverseInputRig inputRig = rigObject.GetComponent<BlockiverseInputRig>();

            yield return WaitFrames(SettleFrames);

            // Park the eye within the hysteresis band of the surface -- the pool fills cells
            // y = 1..8, so the water line is the top face of cell 8.
            const float waterLineY = 9.0f;
            Transform head = origin.Camera != null ? origin.Camera.transform : null;
            Assert.That(head, Is.Not.Null, "the fixture rig must have a camera to sample the head from");

            float offset = head.position.y - origin.transform.position.y;
            origin.transform.position = new Vector3(
                origin.transform.position.x,
                waterLineY - offset - BlockiverseSwimMotion.SubmersionHysteresisMeters * 0.25f,
                origin.transform.position.z);
            Physics.SyncTransforms();

            yield return WaitFrames(SettleFrames);

            SwimState settled = swim.State;
            int changes = 0;

            for (int frame = 0; frame < 120; frame++)
            {
                // Alternate across the raw cell edge while staying inside
                // the physical hysteresis band, compensating for passive drift.
                float goal = waterLineY + (frame % 2 == 0 ? .015f : -.015f);
                origin.transform.position += Vector3.up * (goal - head.position.y);
                Physics.SyncTransforms();
                yield return null;

                if (swim.State != settled)
                {
                    changes++;
                    settled = swim.State;
                }
            }

            Assert.That(swim.IsSwimming, Is.True,
                "a head at the water line is still in the water whichever side of the band it sits");
            Assert.That(changes, Is.LessThanOrEqualTo(1),
                $"two seconds at the water line produced {changes} state changes; the head sample is " +
                "not going through the eye probe, so Swimming/Surfaced is strobing again");
        }

        [UnityTest]
        public IEnumerator LeaningOutOfTheSideOfAColumnClearsHeadImmersionWithoutLeavingTheWater()
        {
            var swim = CreateSubmergedRig(out var origin, out _);
            origin.transform.position = new Vector3(5.8f, 4f, 4.5f);
            Physics.SyncTransforms();
            yield return WaitFrames(SettleFrames);
            // The simulator rewrites the tracking camera before rendering.
            // Feed the provider a child eye pose so the lean survives that update.
            var head = new GameObject("Leaning eye").transform;
            head.SetParent(origin.Camera.transform, false);
            var world = managerObject.GetComponent<CreativeWorldManager>();
            swim.Configure(rigObject.GetComponent<BlockiverseInputRig>(), world, null, null, head);
            Assert.That(swim.Submersion.HeadSubmerged, Is.True);
            var start = head.position;
            head.localPosition = Vector3.right * .4f;
            Assert.That(world.TryGetFluidFamilyAt(head.position, out _), Is.False, "Eye must be outside the column.");
            yield return WaitFrames(2);
            var exitProbe = head.position - Vector3.up * FluidSubmersion.EyeHysteresisMeters;
            Assert.That(world.TryGetFluidFamilyAt(exitProbe, out _), Is.False,
                $"Exit sample {exitProbe} must stay in air. Eye moved from {start} to {head.position}.");
            Assert.That(swim.Submersion.BodySubmerged, Is.True);
            Assert.That(swim.Submersion.HeadSubmerged, Is.False,
                $"The dry eye at {head.position} must not use the torso surface at {swim.Submersion.SurfaceY}.");
            Assert.That(swim.IsSwimming, Is.True);
            head.localPosition = Vector3.zero;
            yield return WaitFrames(2);
            Assert.That(swim.Submersion.HeadSubmerged, Is.True);
        }

        [UnityTest]
        public IEnumerator StandingInOneBlockOfWaterWadesAndKeepsGravity()
        {
            // The integration case the suite never had: every other swim test drops the player in
            // an eight-deep pool. With the state resolved from where a capsule fraction landed
            // rather than from water depth, this read Surfaced at the default 1.8 m capsule --
            // which pauses gravity, so the player could hold jump and float out of a puddle.
            managerObject = new GameObject("Wade World Manager");
            SwimRigFixture.CreateWorldWithAShallowPuddle(managerObject);

            seabed = GameObject.CreatePrimitive(PrimitiveType.Cube);
            seabed.name = "Wade Ground";
            seabed.layer = BlockiverseProject.InteractionLayerIndex;
            seabed.transform.localScale = new Vector3(40.0f, 1.0f, 40.0f);
            seabed.transform.position = new Vector3(8.0f, 0.5f, 8.0f);

            rigObject = SwimRigFixture.CreateGravityRig(managerObject.GetComponent<CreativeWorldManager>(), out XROrigin origin, out GravityProvider gravity);
            rigObject.transform.position = new Vector3(4.5f, 1.05f, 4.5f);
            Physics.SyncTransforms();

            BlockiverseSwimProvider swim = rigObject.GetComponent<BlockiverseSwimProvider>();
            Assert.That(swim, Is.Not.Null);

            yield return WaitFrames(SettleFrames);

            Assert.That(swim.Submersion.FeetSubmerged, Is.True,
                "the fixture must actually put the player's feet in the puddle, or this proves nothing");
            Assert.That(swim.State, Is.EqualTo(SwimState.Wading),
                "one block of water is walked through, whatever the player's height");
            Assert.That(swim.IsSwimming, Is.False);
            Assert.That(swim.GravityLockHeld, Is.False,
                "gravity must stay on in shallow water; pausing it lets the player swim up out of a puddle");
        }

        BlockiverseSwimProvider CreateSubmergedRig(out XROrigin origin, out GravityProvider gravity)
        {
            managerObject = new GameObject("Swim World Manager");
            SwimRigFixture.CreateWorldWithADeepPool(managerObject);

            // A floor under the pool so a sinking player has somewhere to come to rest rather than
            // falling out of the world if anything about the lock goes wrong.
            seabed = GameObject.CreatePrimitive(PrimitiveType.Cube);
            seabed.name = "Swim Seabed";
            seabed.layer = BlockiverseProject.InteractionLayerIndex;
            seabed.transform.localScale = new Vector3(40.0f, 1.0f, 40.0f);
            seabed.transform.position = new Vector3(8.0f, 0.55f, 8.0f);

            rigObject = SwimRigFixture.CreateGravityRig(managerObject.GetComponent<CreativeWorldManager>(), out origin, out gravity);

            // Chest-deep inside the pool, which fills cells y = 1..8 at (4, z = 4).
            rigObject.transform.position = new Vector3(4.5f, 4.0f, 4.5f);
            Physics.SyncTransforms();

            BlockiverseSwimProvider swim = rigObject.GetComponent<BlockiverseSwimProvider>();

            Assert.That(swim, Is.Not.Null,
                "BlockiverseInputRig must auto-provision the swim provider, exactly as it does the gravity provider.");

            return swim;
        }

        // The rig prefab carries a vignette controller under the head camera; this bare fixture
        // builds its own so the provider has something to drive.
        TunnelingVignetteController AttachVignetteController()
        {
            var vignetteObject = new GameObject("Tunneling Vignette");
            vignetteObject.transform.SetParent(rigObject.transform, false);
            TunnelingVignetteController controller = vignetteObject.AddComponent<TunnelingVignetteController>();
            rigObject.GetComponent<BlockiverseSwimProvider>().ConfigureVignette(controller);
            return controller;
        }

        static IEnumerator WaitFrames(int frames)
        {
            for (int frame = 0; frame < frames; frame++)
                yield return null;
        }
    }

    // Swim locomotion driven by real input actions. Separate from the fixture above because it
    // needs InputTestFixture as a base class: rise and sink are the primary verbs of the feature,
    // and asserting on the provider's internal state instead of on real button presses would leave
    // the whole input path -- action resolution, the mode gate, the crouch suppression -- unproven.
    public sealed class BlockiverseSwimInputPlayModeTests : BlockiverseInputPlayModeFixture
    {
        const int SettleFrames = 30;
        const int DriveFrames = 60;

        GameObject managerObject;
        GameObject rigObject;
        GameObject seabed;
        InputActionAsset actions;

        [UnitySetUp]
        public IEnumerator LoadPoolScene() => BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();

        [SetUp]
        public override void Setup()
        {
            base.Setup();
            Time.captureDeltaTime = 1.0f / 60.0f;
        }

        [TearDown]
        public override void TearDown()
        {
            Time.captureDeltaTime = 0.0f;

            if (seabed != null)
                Object.DestroyImmediate(seabed);

            SwimRigFixture.DestroyRigImmediate(rigObject);

            if (managerObject != null)
                Object.DestroyImmediate(managerObject);

            if (actions != null)
                Object.DestroyImmediate(actions);

            base.TearDown();
        }

        [UnityTest]
        public IEnumerator HeldRiseDuringPanelDismissalWaitsForReleaseBeforeSwimmingUp()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            var swim = CreateSubmergedRig(out XROrigin origin);
            yield return WaitFrames(SettleFrames);
            Assert.That(swim.IsSwimming, Is.True);

            BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: false);
            float depth = origin.transform.position.y;
            Press(gamepad.buttonSouth);
            yield return WaitFrames(SettleFrames);
            Assert.That(origin.transform.position.y, Is.InRange(depth - .06f, depth + .01f));
            BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
            yield return WaitFrames(SettleFrames);
            Assert.That(origin.transform.position.y, Is.InRange(depth - .11f, depth + .01f),
                "A press from the closed panel must not start a swim gesture.");

            Release(gamepad.buttonSouth);
            yield return null;
            Press(gamepad.buttonSouth);
            yield return WaitFrames(DriveFrames);
            Assert.That(origin.transform.position.y - depth, Is.GreaterThan(.3f));
            Release(gamepad.buttonSouth);
        }

        [UnityTest]
        public IEnumerator SwimSprintFollowsTheMoveHandOnlyWhileHeld()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            var swim = CreateSubmergedRig(out _);
            var rig = rigObject.GetComponent<BlockiverseInputRig>();
            var movement = rigObject.GetComponent<ContinuousMoveProvider>();
            rig.ComfortSettings.LocomotionMode = BlockiverseLocomotionMode.Glide;
            foreach (bool swap in new[] { false, true })
            {
                rig.ComfortSettings.SwapSticks = swap;
                yield return WaitFrames(SettleFrames);
                Assert.That(swim.IsSwimming, Is.True);
                var stick = swap ? pad.rightStick : pad.leftStick;
                var sprint = swap ? pad.rightStickButton : pad.leftStickButton;
                Set(stick, Vector2.up);
                yield return WaitFrames(3);
                float speed = movement.moveSpeed;
                Press(sprint);
                yield return WaitFrames(3);
                Assert.That(movement.moveSpeed, Is.EqualTo(speed * 1.8f).Within(.001f));
                Release(sprint);
                yield return WaitFrames(3);
                Assert.That(movement.moveSpeed, Is.EqualTo(speed).Within(.001f));
                Set(stick, Vector2.zero);
            }
        }

        [UnityTest]
        public IEnumerator SwimOntoWaterlineDeckFromEitherFamilyWithoutJumping()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            var swim = CreateSubmergedRig(out var origin);
            var rig = rigObject.GetComponent<BlockiverseInputRig>();
            rig.ComfortSettings.LocomotionMode = BlockiverseLocomotionMode.Glide;
            var world = managerObject.GetComponent<CreativeWorldManager>().World;
            // Long edge on the right, end of a two-lane crossing ahead.
            foreach (var (fluid, stick) in new[] { (BlockRegistry.Freshwater, Vector2.up),
                (BlockRegistry.Brine, Vector2.right) })
            {
                bool side = stick == Vector2.right;
                for (int x = 3; x <= 10; x++)
                for (int z = 3; z <= 10; z++)
                {
                    for (int y = 1; y <= 7; y++)
                        world.SetBlock(new BlockPosition(x, y, z), fluid, false);
                    bool plank = side ? x >= 6 && x < 8 : z >= 6 && x < 5;
                    world.SetBlock(new BlockPosition(x, 8, z), plank ? BlockRegistry.WorkPlank : fluid, false);
                }
                var deck = managerObject.AddComponent<BoxCollider>();
                managerObject.layer = BlockiverseProject.InteractionLayerIndex;
                deck.center = side ? new Vector3(7, 8.5f, 7) : new Vector3(4, 8.5f, 8.5f);
                deck.size = side ? new Vector3(2, 1, 8) : new Vector3(2, 1, 5);
                rigObject.transform.position = new Vector3(4.5f, 7.65f, 4.5f);
                Physics.SyncTransforms();
                yield return WaitFrames(SettleFrames);
                Assert.That(swim.IsSwimming, Is.True);
                Set(pad.leftStick, stick);
                for (int i = 0; i < 180; ++i)
                {
                    yield return null;
                    Vector3 p = origin.transform.position;
                    if ((side ? p.x : p.z) > 6.55f) break;
                }
                Set(pad.leftStick, Vector2.zero);
                yield return WaitFrames(SettleFrames);
                var arrived = origin.transform.position;
                Assert.That(side ? arrived.x : arrived.z, Is.GreaterThan(6.5f),
                    $"Swim stalled at {arrived}, side approach = {side}");
                Assert.That(arrived.y, Is.EqualTo(9f).Within(.08f));
                Assert.That(swim.IsSwimming || swim.GravityLockHeld, Is.False);
                Object.DestroyImmediate(deck);
            }
        }

        [UnityTest]
        public IEnumerator SwimSprintCoversMoreDistanceAndReturnsToCruisingOnRelease()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            var swim = CreateSubmergedRig(out var origin);
            var rig = rigObject.GetComponent<BlockiverseInputRig>();
            rig.ComfortSettings.LocomotionMode = BlockiverseLocomotionMode.Glide;
            // Extend the normal swim fixture into one unobstructed, level lane.
            var world = managerObject.GetComponent<CreativeWorldManager>().World;
            for (int z = 6; z <= 14; z++)
            for (int x = 3; x <= 5; x++)
            for (int y = 1; y <= 8; y++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Freshwater, trackChange: false);
            yield return WaitFrames(SettleFrames);
            Set(pad.leftStick, Vector2.up);
            // XRI smooths movement from rest when the body is ungrounded.
            // At 60 Hz and its default 0.5 air-control modifier, the initial
            // velocity error decays by 11/12 per frame. Allow a 1.2 s run-up
            // before timing three steady, equal 0.4 s intervals.
            yield return WaitFrames(72);
            float cruise = rig.ContinuousMoveProvider.moveSpeed;
            var distance = new float[3];
            for (int leg = 0; leg < 3; leg++)
            {
                if (leg == 1) Press(pad.leftStickButton);
                if (leg == 2) Release(pad.leftStickButton);
                yield return WaitFrames(4);
                float start = origin.transform.position.z;
                yield return WaitFrames(24);
                distance[leg] = origin.transform.position.z - start;
                Assert.That(swim.IsSwimming);
            }
            Assert.That(distance[0], Is.Positive);
            Assert.That(distance[0], Is.EqualTo(cruise * .4f).Within(.015f));
            Assert.That(distance[1] / distance[0], Is.EqualTo(1.8f).Within(.06f));
            Assert.That(distance[2], Is.EqualTo(distance[0]).Within(.02f));
        }

        // A56-63: a held sprint must not outlast the swim or the player's control.
        [UnityTest]
        public IEnumerator HeldSwimSprintClearsOnPauseOnLosingTheStickAndOnLand()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            var swim = CreateSubmergedRig(out _);
            var rig = rigObject.GetComponent<BlockiverseInputRig>();
            rig.ComfortSettings.LocomotionMode = BlockiverseLocomotionMode.Glide;
            yield return WaitFrames(SettleFrames);
            Set(pad.leftStick, Vector2.up);
            Press(pad.leftStickButton);
            yield return WaitFrames(3);
            Assert.That(swim.IsSwimming && rig.SprintActive, Is.True);
            BlockiverseRuntimeState.SetRouterState(isGamePaused: true, allowWorldInput: false);
            yield return WaitFrames(3);
            Assert.That(rig.SprintActive, Is.False, "Paused.");
            BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
            Set(pad.leftStick, Vector2.zero);
            yield return WaitFrames(3);
            Assert.That(rig.SprintActive, Is.False, "No stick.");
            Set(pad.leftStick, Vector2.up);
            yield return WaitFrames(3);
            Assert.That(swim.IsSwimming && rig.SprintActive, Is.True, "Swimming again with the button still held.");
            rigObject.transform.position = new Vector3(12.5f, 3.2f, 12.5f);
            Physics.SyncTransforms();
            yield return WaitFrames(6);
            Assert.That(swim.IsSwimming, Is.False, "Fixture precondition: out of the pool.");
            Assert.That(rig.SprintActive, Is.False, "The held button must not carry a sprint onto land.");
        }

        [UnityTest]
        public IEnumerator DivingCancelsSurfaceArrivalAndReleasesIntoGentleDescent()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            var swim = CreateSubmergedRig(out var origin);
            origin.transform.position = new Vector3(4.5f, 7.8f, 4.5f);
            Physics.SyncTransforms();
            yield return WaitFrames(SettleFrames);
            Assert.That(swim.State, Is.EqualTo(SwimState.Surfaced));
            Assert.That(swim.VerticalVelocity, Is.Zero.Within(.01f));
            float landed = origin.transform.position.y;
            Press(pad.buttonEast);
            yield return WaitFrames(12);
            Assert.That(origin.transform.position.y, Is.LessThan(landed - .04f));
            Release(pad.buttonEast);
            yield return WaitFrames(20);
            Assert.That(swim.VerticalVelocity, Is.EqualTo(-.10f).Within(.01f));
        }

        [UnityTest]
        public IEnumerator HoldingJumpRisesAndHoldingCrouchSinksFasterThanTheDrift()
        {
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            BlockiverseSwimProvider swim = CreateSubmergedRig(out XROrigin origin);

            yield return WaitFrames(SettleFrames);

            Assert.That(swim.IsSwimming, Is.True, "Fixture precondition: the rig must be submerged.");

            // Rise. This is the verb the whole feature turns on: without it a sinking player has no
            // way back to the surface.
            float beforeRise = origin.transform.position.y;
            Press(gamepad.buttonSouth);

            yield return WaitFrames(DriveFrames);

            float risen = origin.transform.position.y - beforeRise;

            Assert.That(risen, Is.GreaterThan(0.3f),
                "Holding the jump input must lift the player against the passive sink, not merely slow it.");

            Release(gamepad.buttonSouth);

            yield return WaitFrames(5);
            float beforeSink = origin.transform.position.y;
            Press(gamepad.buttonEast);

            yield return WaitFrames(DriveFrames);

            float sunk = beforeSink - origin.transform.position.y;

            Assert.That(sunk, Is.GreaterThan(.35f), "Held Down should descend deliberately.");

            Release(gamepad.buttonEast);
        }

        [UnityTest]
        public IEnumerator HoldingCrouchWhileSwimmingDoesNotShrinkTheCapsule()
        {
            // Crouch's only meaning underwater is "descend". Letting it also shrink the capsule and
            // drop the camera would move the view for an input meant to move the body.
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            BlockiverseSwimProvider swim = CreateSubmergedRig(out XROrigin origin);
            CharacterController controller = rigObject.GetComponent<CharacterController>();

            yield return WaitFrames(SettleFrames);

            Assert.That(swim.IsSwimming, Is.True);

            float standingHeight = controller.height;
            Press(gamepad.buttonEast);

            yield return WaitFrames(SettleFrames);

            Assert.That(controller.height, Is.EqualTo(standingHeight).Within(0.01f),
                "The swimmer's capsule must stay full height while crouch is held as a descend input.");

            Release(gamepad.buttonEast);
        }

        [UnityTest]
        public IEnumerator ATeleportModeSwimmerCanStillRise()
        {
            // The softlock, proven end to end rather than by source inspection: jump is gated by
            // locomotion mode, so a teleport-mode player who ended up submerged could swim down
            // (crouch is not mode-gated) and not up, while passive sink pulled them deeper.
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            BlockiverseSwimProvider swim = CreateSubmergedRig(out XROrigin origin);
            BlockiverseInputRig inputRig = rigObject.GetComponent<BlockiverseInputRig>();
            inputRig.ComfortSettings.LocomotionMode = BlockiverseLocomotionMode.Teleport;

            yield return WaitFrames(SettleFrames);

            Assert.That(swim.IsSwimming, Is.True);
            Assert.That(inputRig.JumpProvider.enabled, Is.False,
                "Fixture precondition: the jump provider is off in teleport mode, which is exactly why the swim provider cannot depend on it.");

            float before = origin.transform.position.y;
            Press(gamepad.buttonSouth);

            yield return WaitFrames(DriveFrames);

            Assert.That(origin.transform.position.y - before, Is.GreaterThan(0.3f),
                "A teleport-mode swimmer must be able to rise, or passive sink makes the water inescapable in the comfort locomotion mode.");

            Release(gamepad.buttonSouth);
        }

        BlockiverseSwimProvider CreateSubmergedRig(out XROrigin origin)
        {
            managerObject = new GameObject("Swim Input World Manager");
            SwimRigFixture.CreateWorldWithADeepPool(managerObject);

            seabed = GameObject.CreatePrimitive(PrimitiveType.Cube);
            seabed.name = "Swim Input Seabed";
            seabed.layer = BlockiverseProject.InteractionLayerIndex;
            seabed.transform.localScale = new Vector3(40.0f, 1.0f, 40.0f);
            seabed.transform.position = new Vector3(8.0f, 0.55f, 8.0f);

            actions = CreateSwimActions();
            rigObject = SwimRigFixture.CreateGravityRig(managerObject.GetComponent<CreativeWorldManager>(), out origin, out GravityProvider _, actions);
            rigObject.transform.position = new Vector3(4.5f, 4.0f, 4.5f);
            Physics.SyncTransforms();

            // The isolated pool has no menu router to enter gameplay after load.
            // Face buttons are intentionally blocked until this transition.
            BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
            return rigObject.GetComponent<BlockiverseSwimProvider>();
        }

        // Only the two maps and the handful of actions the swim inputs resolve through. Anything
        // the rig looks up and does not find simply stays null, which is the same state a rig has
        // before its asset is assigned.
        static InputActionAsset CreateSwimActions()
        {
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();

            InputActionMap leftHand = asset.AddActionMap(BlockiverseInputActionNames.LeftHandMap);
            leftHand.AddAction(BlockiverseInputActionNames.Sprint, InputActionType.Button, "<Gamepad>/leftStickPress");
            leftHand.AddAction(
                BlockiverseInputActionNames.Move,
                InputActionType.PassThrough,
                "<Gamepad>/leftStick",
                expectedControlLayout: "Vector2");

            // The dominant hand defaults to Right, so this is the map both swim inputs resolve
            // through: rise on Primary Button, descend on Crouch.
            InputActionMap rightHand = asset.AddActionMap(BlockiverseInputActionNames.RightHandMap);
            rightHand.AddAction(BlockiverseInputActionNames.Sprint, InputActionType.Button, "<Gamepad>/rightStickPress");
            rightHand.AddAction(
                BlockiverseInputActionNames.Move,
                InputActionType.PassThrough,
                "<Gamepad>/rightStick",
                expectedControlLayout: "Vector2");
            rightHand.AddAction(BlockiverseInputActionNames.PrimaryButton, InputActionType.Button, "<Gamepad>/buttonSouth");
            // Mirrors the shipped mapping: swim-down is the dominant SECONDARY button. It used to
            // be the stick click, which also deflects the Turn binding past its deadzone -- so
            // pressing to descend snap-turned the player instead.
            rightHand.AddAction(BlockiverseInputActionNames.Crouch, InputActionType.Button, "<Gamepad>/buttonEast");

            return asset;
        }

        static IEnumerator WaitFrames(int frames)
        {
            for (int frame = 0; frame < frames; frame++)
                yield return null;
        }
    }

    // Shared by both swim fixtures below: the plain one that drives state directly, and the
    // input-driven one that needs InputTestFixture as its base class and so cannot inherit these.
    static class SwimRigFixture
    {
        internal static void CreateWorldWithADeepPool(GameObject managerObject)
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(
                16, 16, 16, chunkSize: 4, seed: 87, groundHeight: 1, spawnPosition: new BlockPosition(8, 2, 8));
            var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);

            for (int z = 0; z < settings.Bounds.Depth; z++)
            for (int x = 0; x < settings.Bounds.Width; x++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, trackChange: false);

            // A pool deep and wide enough to submerge the body wherever the capsule ends up, and
            // far from the dry corner the exit test walks to.
            for (int y = 1; y <= 8; y++)
            for (int z = 3; z <= 5; z++)
            for (int x = 3; x <= 5; x++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Freshwater, trackChange: false);

            CreativeWorldManager manager = managerObject.AddComponent<CreativeWorldManager>();
            manager.InitializeGeneratedWorld(
                new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
        }

        internal static void CreateWorldWithAShallowPuddle(GameObject managerObject)
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(
                16, 16, 16, chunkSize: 4, seed: 88, groundHeight: 1, spawnPosition: new BlockPosition(8, 2, 8));
            var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);

            for (int z = 0; z < settings.Bounds.Depth; z++)
            for (int x = 0; x < settings.Bounds.Width; x++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, trackChange: false);

            // Exactly one cell deep. Every other swim fixture builds an eight-deep pool, which is
            // why nothing caught a player swimming in ankle-deep water.
            for (int z = 3; z <= 5; z++)
            for (int x = 3; x <= 5; x++)
                world.SetBlock(new BlockPosition(x, 1, z), BlockRegistry.Freshwater, trackChange: false);

            CreativeWorldManager manager = managerObject.AddComponent<CreativeWorldManager>();
            manager.InitializeGeneratedWorld(
                new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
        }

        internal static GameObject CreateGravityRig(
            CreativeWorldManager world,
            out XROrigin origin,
            out GravityProvider gravity,
            InputActionAsset actions = null)
        {
            GameObject rigObject = SwimRigFixture.CreateXrOrigin(out origin);
            CharacterController characterController = rigObject.AddComponent<CharacterController>();
            BlockiverseInputRig.ConfigureCharacterController(characterController);

            XRBodyTransformer bodyTransformer = rigObject.AddComponent<XRBodyTransformer>();
            bodyTransformer.xrOrigin = origin;

            LocomotionMediator mediator = rigObject.AddComponent<LocomotionMediator>();
            mediator.xrOrigin = origin;

            TeleportationProvider teleport = rigObject.AddComponent<TeleportationProvider>();
            teleport.mediator = mediator;
            teleport.delayTime = 0.0f;

            ContinuousMoveProvider continuousMove = rigObject.AddComponent<ContinuousMoveProvider>();
            continuousMove.mediator = mediator;
            continuousMove.forwardSource = origin.Camera.transform;
            continuousMove.leftHandMoveInput = SwimRigFixture.CreateUnusedVector2Reader("Left Hand Move");
            continuousMove.rightHandMoveInput = SwimRigFixture.CreateUnusedVector2Reader("Right Hand Move");

            SnapTurnProvider snapTurn = rigObject.AddComponent<SnapTurnProvider>();
            snapTurn.mediator = mediator;
            snapTurn.delayTime = 0.0f;
            snapTurn.leftHandTurnInput = SwimRigFixture.CreateUnusedVector2Reader("Left Hand Snap Turn");
            snapTurn.rightHandTurnInput = SwimRigFixture.CreateUnusedVector2Reader("Right Hand Snap Turn");

            // The real rig component: its own provisioning is what is under test, so a
            // hand-configured swim provider would prove nothing.
            var inputRig = rigObject.AddComponent<BlockiverseInputRig>();

            // Wired before ConfigureLocomotion so the rig's action cache is populated on its first
            // refresh; without an asset the jump and crouch lookups resolve to null and the swim
            // inputs are unreachable.
            if (actions != null)
                inputRig.Configure(actions);

            inputRig.ConfigureLocomotion(teleport, snapTurn, null, continuousMove, mediator, bodyTransformer);

            gravity = inputRig.GravityProvider;

            Assert.That(gravity, Is.Not.Null);
            inputRig.SwimProvider.Configure(inputRig, world, gravity, null, origin.Camera.transform);
            return rigObject;
        }

        internal static GameObject CreateXrOrigin(out XROrigin origin)
        {
            GameObject rigObject = new("Swim Test XR Origin");
            rigObject.SetActive(false);

            GameObject cameraOffset = new("Camera Offset");
            cameraOffset.transform.SetParent(rigObject.transform, false);

            GameObject cameraObject = new("Main Camera");
            cameraObject.transform.SetParent(cameraOffset.transform, false);
            // Without a tracked HMD the head would sit at y = 0, and GravityProvider derives its
            // grounding cast length from the head height -- a negative length can never report
            // ground, so nothing would ever land.
            cameraObject.transform.localPosition =
                new Vector3(0.0f, BlockiverseComfortSettings.FixedStandingEyeHeight, 0.0f);
            cameraObject.AddComponent<Camera>();
            // The fixture sets eye height directly. Do not let the live
            // XR runtime replace it with a tracked position during the test.
            cameraObject.AddComponent<TrackedPoseDriver>().enabled = false;

            origin = rigObject.AddComponent<XROrigin>();
            origin.CameraFloorOffsetObject = cameraOffset;
            origin.Camera = cameraObject.GetComponent<Camera>();
            rigObject.SetActive(true);

            return rigObject;
        }

        internal static void DestroyRigImmediate(GameObject rig)
        {
            if (rig == null)
                return;

            foreach (TrackedPoseDriver driver in rig.GetComponentsInChildren<TrackedPoseDriver>(true))
                driver.enabled = false;

            Object.DestroyImmediate(rig);
        }

        internal static XRInputValueReader<Vector2> CreateUnusedVector2Reader(string name) =>
            new(name, XRInputValueReader.InputSourceMode.Unused);
    }
}
