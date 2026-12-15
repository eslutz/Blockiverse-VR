using System.Collections.Generic;
using Blockiverse.VR;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseGlideBobControllerEditModeTests
    {
        const float FrameSeconds = 1f / 60f;
        // 1.8 m/s, the default glide speed.
        const float MetersPerFrame = 0.03f;
        // Frames for the amplitude follower to reach full travel speed, with margin.
        const int SettleFrames = 60;

        readonly List<GameObject> objectsToDestroy = new();

        [SetUp]
        public void SetUp()
        {
            BlockiverseRuntimeState.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
                if (target != null)
                    Object.DestroyImmediate(target);
            objectsToDestroy.Clear();
            BlockiverseRuntimeState.Reset();
        }

        [Test]
        public void StationaryReturnsZeroBobOffset()
        {
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);

            for (int frame = 0; frame < 5; frame++)
                stack.RunFrame();

            Assert.That(stack.CameraOffsetY, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void BobbingIsZeroWhenStyleIsSmooth()
        {
            TestStack stack = CreateTestStack(GlideStyle.Smooth);

            stack.Walk(SettleFrames);

            Assert.That(stack.CameraOffsetY, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void BobbingAppliesVerticalOffsetWhenMovingAndEnabled()
        {
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);

            stack.Walk(SettleFrames);

            Assert.That(stack.CameraOffsetY, Is.Not.EqualTo(0f));
            Assert.That(Mathf.Abs(stack.CameraOffsetY), Is.LessThanOrEqualTo(1.8f * stack.Bob.Amplitude + 0.001f));
        }

        [Test]
        public void BobbingDoesNotApplyWhileAirborne()
        {
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);
            stack.Grounded = false;

            stack.Walk(SettleFrames);

            Assert.That(stack.CameraOffsetY, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void BobbingStillAppliesWhileWorldInputIsBlocked()
        {
            // Inverted deliberately. This controller carried its OWN copy of the world-input gate
            // independently of BlockiverseGaitCycle, so fixing the cycle alone would have left the
            // bob dead in the title mini-world with a green test suite.
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);
            BlockiverseRuntimeState.SetRouterState(isGamePaused: true, allowWorldInput: false);

            stack.Walk(SettleFrames);

            Assert.That(stack.CameraOffsetY, Is.Not.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void BobbingOffsetDecaysToZeroWhenStopping()
        {
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);

            stack.Walk(SettleFrames);
            Assert.That(stack.CameraOffsetY, Is.Not.EqualTo(0f));

            for (int frame = 0; frame < SettleFrames; frame++)
                stack.RunFrame();

            Assert.That(stack.CameraOffsetY, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void SmoothOrSuppressionClearsAnExistingOffsetInTheSameFrame()
        {
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);
            stack.Walk(SettleFrames);
            Assert.That(Mathf.Abs(stack.CameraOffsetY), Is.GreaterThan(0f));
            var settings = stack.Bob.GetComponent<BlockiverseComfortSettings>();
            settings.GlideStyle = GlideStyle.Smooth;
            stack.Walk(1);
            Assert.That(stack.CameraOffsetY, Is.EqualTo(0f).Within(1e-5f));
            settings.GlideStyle = GlideStyle.Bobbing;
            stack.Walk(SettleFrames);
            stack.Gait.ExternallySuppressed = true;
            stack.Walk(1);
            Assert.That(stack.CameraOffsetY, Is.EqualTo(0f).Within(1e-5f));
        }

        [Test]
        public void SprintOffsetIsBoundedAndDisableReturnsTheCurrentBaseHeight()
        {
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);
            stack.CameraOffset.localPosition += Vector3.up * 1.42f;
            for (int i = 0; i < 180; i++)
            {
                stack.Gait.transform.position += Vector3.forward * (8.8f * FrameSeconds);
                stack.RunFrame();
                Assert.That(Mathf.Abs(stack.CameraOffsetY - 1.42f),
                    Is.LessThanOrEqualTo(BlockiverseGlideBobController.MaximumOffsetMeters + 1e-5f));
            }

            Assert.That(stack.CameraOffsetY, Is.Not.EqualTo(1.42f).Within(1e-5f));
            var disable = typeof(BlockiverseGlideBobController).GetMethod(
                "OnDisable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.That(disable, Is.Not.Null);
            disable.Invoke(stack.Bob, null);
            Assert.That(stack.CameraOffsetY, Is.EqualTo(1.42f).Within(1e-5f));
        }

        [TestCase(60, 3.96f, .015f)]
        [TestCase(72, 3.96f, .015f)]
        [TestCase(90, 3.96f, .015f)]
        [TestCase(120, 3.96f, .015f)]
        [TestCase(90, 8.8f, .006f)]
        public void ReleasingSprintSettlesImmediatelyAndReturnsToBaseWithinPointTwoSeconds(
            int hz, float speed, float amplitude)
        {
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);
            stack.Bob.Amplitude = amplitude;
            float dt = 1f / hz;
            for (int i = 0; i < 2 * hz + 1; i++)
            {
                stack.Gait.transform.position += Vector3.forward * (speed * dt);
                stack.RunFrame(dt);
            }

            float peak = Mathf.Abs(stack.CameraOffsetY);
            Assert.That(peak, Is.GreaterThan(1e-5f));
            stack.RunFrame(dt);
            Assert.That(Mathf.Abs(stack.CameraOffsetY), Is.LessThan(peak));
            for (int i = 1; i < Mathf.CeilToInt(.2f * hz); i++)
                stack.RunFrame(dt);
            Assert.That(stack.CameraOffsetY, Is.Zero.Within(1e-5f));
        }

        [Test]
        public void BobTroughLandsOnGaitPhaseZero()
        {
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);
            stack.Walk(SettleFrames);

            // Sample a full step and find where the view actually bottoms out.
            int frames = Mathf.CeilToInt(BlockiverseGaitCycle.DefaultStepLengthMeters / MetersPerFrame);
            float lowestOffset = float.MaxValue;
            float phaseAtLowest = -1f;
            for (int frame = 0; frame < frames; frame++)
            {
                stack.Walk(1);
                if (stack.CameraOffsetY < lowestOffset)
                {
                    lowestOffset = stack.CameraOffsetY;
                    phaseAtLowest = stack.Gait.BobPhase01;
                }
            }

            // Phase 0 is the trough, so the sampled minimum must sit within one frame of the wrap.
            float phasePerFrame = MetersPerFrame / BlockiverseGaitCycle.DefaultStepLengthMeters;
            float distanceFromZero = Mathf.Min(phaseAtLowest, 1f - phaseAtLowest);
            Assert.That(lowestOffset, Is.LessThan(0f));
            Assert.That(distanceFromZero, Is.LessThanOrEqualTo(phasePerFrame + 0.0001f));
        }

        [Test]
        public void FootfallFiresWhileTheViewIsStillDroppingToTheTrough()
        {
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);
            stack.Walk(SettleFrames);

            float offsetAtFootfall = float.NaN;
            stack.Gait.Footfall += () => offsetAtFootfall = stack.CameraOffsetY;

            // Walk a step, capturing the offset still showing when the cue fires, and the one that
            // follows a lead's worth of travel later.
            int leadFrames = Mathf.CeilToInt(
                BlockiverseGaitCycle.DefaultFootfallLeadPhase * BlockiverseGaitCycle.DefaultStepLengthMeters / MetersPerFrame);
            int frames = Mathf.CeilToInt(BlockiverseGaitCycle.DefaultStepLengthMeters / MetersPerFrame);
            for (int frame = 0; frame < frames && float.IsNaN(offsetAtFootfall); frame++)
                stack.Walk(1);

            Assert.That(float.IsNaN(offsetAtFootfall), Is.False, "no footfall fired during a full step");

            stack.Walk(leadFrames);

            // The cue leads the trough, so the view is still on its way down when the step sounds.
            Assert.That(stack.CameraOffsetY, Is.LessThan(offsetAtFootfall));
        }

        [Test]
        public void AbsoluteHeightWriteFollowedByClearAppliedOffsetKeepsBaseHeight()
        {
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);

            stack.Walk(SettleFrames);
            Assert.That(stack.CameraOffsetY, Is.Not.EqualTo(0f));

            // Height reset writes an absolute base height and tells the bob to forget its offset.
            stack.CameraOffset.localPosition = new Vector3(0f, 1.6f, 0f);
            stack.Bob.ClearAppliedOffset();

            // Stop and let the bob settle: the base must land exactly on the written height.
            for (int frame = 0; frame < SettleFrames; frame++)
                stack.RunFrame();

            Assert.That(stack.CameraOffsetY, Is.EqualTo(1.6f).Within(0.001f));
        }

        [Test]
        public void AdditiveExternalHeightWritesDoNotDriftTheBaseHeight()
        {
            TestStack stack = CreateTestStack(GlideStyle.Bobbing);
            stack.Walk(SettleFrames);

            // Crouch easing nudges the same Y by a delta every frame while the bob is running. The
            // bob must not fold its own offset into that base, or the view sinks a little per frame.
            const float crouchStep = -0.01f;
            const int crouchFrames = 40;
            for (int frame = 0; frame < crouchFrames; frame++)
            {
                stack.Walk(1);
                Vector3 localPosition = stack.CameraOffset.localPosition;
                localPosition.y += crouchStep;
                stack.CameraOffset.localPosition = localPosition;
            }

            // Let the bob decay so only the crouch delta remains.
            for (int frame = 0; frame < SettleFrames; frame++)
                stack.RunFrame();

            Assert.That(stack.CameraOffsetY, Is.EqualTo(crouchStep * crouchFrames).Within(0.001f));
        }

        TestStack CreateTestStack(GlideStyle glideStyle)
        {
            GameObject rig = new("Test Rig");
            objectsToDestroy.Add(rig);

            BlockiverseComfortSettings settings = rig.AddComponent<BlockiverseComfortSettings>();
            settings.LocomotionMode = BlockiverseLocomotionMode.Glide;
            settings.GlideStyle = glideStyle;

            XROrigin origin = rig.AddComponent<XROrigin>();
            GameObject cameraOffset = new("Camera Offset");
            objectsToDestroy.Add(cameraOffset);
            cameraOffset.transform.SetParent(rig.transform, false);
            origin.CameraFloorOffsetObject = cameraOffset;

            // Added before the bob so the bob's Awake binds it.
            BlockiverseGaitCycle gait = rig.AddComponent<BlockiverseGaitCycle>();
            BlockiverseGlideBobController bob = rig.AddComponent<BlockiverseGlideBobController>();

            var awake = typeof(BlockiverseGlideBobController).GetMethod(
                "Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.That(awake, Is.Not.Null, "Awake method not found via reflection.");
            awake.Invoke(bob, null);

            BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);

            var stack = new TestStack(rig, gait, bob, cameraOffset.transform);
            stack.RunFrame();
            return stack;
        }

        sealed class TestStack
        {
            readonly GameObject rig;

            public TestStack(GameObject rig, BlockiverseGaitCycle gait, BlockiverseGlideBobController bob, Transform cameraOffset)
            {
                this.rig = rig;
                Gait = gait;
                Bob = bob;
                CameraOffset = cameraOffset;
                Grounded = true;
                gait.GroundedOverride = () => Grounded;
            }

            public BlockiverseGaitCycle Gait { get; }
            public BlockiverseGlideBobController Bob { get; }
            public Transform CameraOffset { get; }
            public bool Grounded { get; set; }
            public float CameraOffsetY => CameraOffset.localPosition.y;

            public void RunFrame(float seconds = FrameSeconds)
            {
                Gait.Advance(seconds);
                Bob.Advance(seconds);
            }

            public void Walk(int frames)
            {
                for (int frame = 0; frame < frames; frame++)
                {
                    rig.transform.position += new Vector3(0f, 0f, MetersPerFrame);
                    RunFrame();
                }
            }
        }
    }
}
