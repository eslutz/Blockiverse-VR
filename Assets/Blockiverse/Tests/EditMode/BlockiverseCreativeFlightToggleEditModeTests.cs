using Blockiverse.VR;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseCreativeFlightToggleEditModeTests
    {
        [TestCase(false, true, false, 2, true, false, false)]
        [TestCase(false, false, false, .149, true, false, false)]
        [TestCase(false, false, false, .151, true, false, true)]
        [TestCase(false, false, false, 5, true, false, true)]
        [TestCase(false, false, false, 5, false, false, false)]
        [TestCase(false, false, true, 5, true, false, false)]
        [TestCase(true, true, false, 0, false, false, true)]
        [TestCase(true, false, false, 5, true, false, true)]
        [TestCase(true, false, false, 5, false, true, true)]
        [TestCase(true, true, false, 0, false, true, false)]
        public void TakeOffRequiresAnAirbornePressAndLandingRequiresDescent(bool flying, bool ground, bool wet,
            double elapsed, bool up, bool down, bool expected)
        {
            Assert.That(BlockiverseCreativeFlightController.FlightRequested(flying, ground, wet, elapsed,
                up, down), Is.EqualTo(expected));
        }

        [Test]
        public void FlightCruisesAtTheLandSprintSpeedAndSprintsFasterStill()
        {
            // Eric's ruling (2026-08-24): "normal speed should be what land sprinting speed is and
            // flying sprint speed should be faster than that."
            //
            // Horizontal flight is the ORDINARY move provider — the flight controller owns only
            // vertical — so before this, flying forward moved at plain walking pace.
            const float baseSpeed = 1.8f;

            float landWalk = BlockiverseInputRig.ResolveHorizontalMoveSpeed(
                baseSpeed, sprintActive: false, flightActive: false);
            float landSprint = BlockiverseInputRig.ResolveHorizontalMoveSpeed(
                baseSpeed, sprintActive: true, flightActive: false);
            float flightCruise = BlockiverseInputRig.ResolveHorizontalMoveSpeed(
                baseSpeed, sprintActive: false, flightActive: true);
            float flightSprint = BlockiverseInputRig.ResolveHorizontalMoveSpeed(
                baseSpeed, sprintActive: true, flightActive: true);

            Assert.That(flightCruise, Is.EqualTo(landSprint).Within(1e-4f),
                "Flight cruise IS land sprint — the literal ruling.");
            Assert.That(flightSprint, Is.GreaterThan(flightCruise),
                "Sprinting in the air must be faster than cruising in the air.");
            Assert.That(flightCruise, Is.GreaterThan(landWalk),
                "Guard against the regression: flying forward used to be plain walking pace.");
        }

        [Test]
        public void GroundMovementIsUnchangedByTheFlightSpeedRule()
        {
            // The flight rule must not leak into walking, which Eric did not ask to change.
            const float baseSpeed = 1.8f;

            Assert.That(
                BlockiverseInputRig.ResolveHorizontalMoveSpeed(baseSpeed, sprintActive: false, flightActive: false),
                Is.EqualTo(baseSpeed).Within(1e-4f));
            Assert.That(
                BlockiverseInputRig.ResolveHorizontalMoveSpeed(baseSpeed, sprintActive: true, flightActive: false),
                Is.EqualTo(BlockiverseInputRig.ResolveSprintMoveSpeed(baseSpeed, sprintActive: true)).Within(1e-4f));
        }

        [TestCase(1.4f, 2.8f)]
        [TestCase(1.8f, 3.96f)]
        [TestCase(2.4f, 4.8f)]
        public void FlightAndVerticalSpeedFollowTheSelectedPace(float walk, float cruise)
        {
            Assert.That(BlockiverseInputRig.ResolveHorizontalMoveSpeed(walk, false, true), Is.EqualTo(cruise));
            Assert.That(BlockiverseInputRig.ResolveHorizontalMoveSpeed(walk, true, true), Is.EqualTo(2 * cruise));
            Assert.That(BlockiverseCreativeFlightController.ResolveVerticalTarget(true, false, false, walk),
                Is.EqualTo(cruise));
            Assert.That(BlockiverseCreativeFlightController.ResolveVerticalTarget(false, true, true, walk),
                Is.EqualTo(-2 * cruise));
        }

    }
}
