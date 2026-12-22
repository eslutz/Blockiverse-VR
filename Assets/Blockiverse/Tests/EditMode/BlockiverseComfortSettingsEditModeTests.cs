using System.Collections.Generic;
using Blockiverse.UI;
using Blockiverse.VR;
using Blockiverse.Core;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseComfortSettingsEditModeTests
    {
        readonly List<GameObject> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
                if (target != null)
                    Object.DestroyImmediate(target);
            objectsToDestroy.Clear();
        }

        [Test]
        public void NewProfileStartsWithTeleportAndGripAndSwingTogether()
        {
            var c = CreateSettings();
            Assert.That(c.LocomotionMode, Is.EqualTo(BlockiverseLocomotionMode.Teleport));
            Assert.That(c.SwingEnabled && !c.SingleControllerEnabled && !c.SmoothTurnEnabled);
            Assert.That(c.SnapTurnDegrees, Is.EqualTo(45f));
            Assert.That(c.RealPlayerHeightEnabled, Is.False);
        }

        [TestCase(ComfortShading.Off, 1f)]
        [TestCase(ComfortShading.Light, .88f)]
        [TestCase(ComfortShading.Strong, .70f)]
        public void ShadingHasThreeApertures(ComfortShading shading, float expected)
        {
            var c = CreateSettings();
            c.Shading = shading;
            Assert.That(c.VignetteEnabled, Is.EqualTo(shading != ComfortShading.Off));
            Assert.That(c.VignetteAperture, Is.EqualTo(expected).Within(.001f));
        }

        [TestCase(MovePace.Slow, 1.4f, 2.8f)]
        [TestCase(MovePace.Normal, 1.8f, 3.96f)]
        [TestCase(MovePace.Fast, 2.4f, 4.8f)]
        public void MovementKeepsWalkRunAndFlightTogether(MovePace pace, float walk, float run)
        {
            var c = CreateSettings();
            c.Pace = pace;
            Assert.That(c.ContinuousMoveSpeed, Is.EqualTo(walk));
            Assert.That(BlockiverseComfortSettings.RunSpeed(c.ContinuousMoveSpeed), Is.EqualTo(run));
            Assert.That(Blockiverse.VR.BlockiverseInputRig.ResolveHorizontalMoveSpeed(walk, false, true), Is.EqualTo(run));
            Assert.That(Blockiverse.VR.BlockiverseInputRig.ResolveHorizontalMoveSpeed(walk, true, true), Is.EqualTo(run * 2));
        }

        [TestCase(TurnAmount.Small, 30f, 45f)]
        [TestCase(TurnAmount.Medium, 45f, 60f)]
        [TestCase(TurnAmount.Large, 90f, 120f)]
        public void TurnStepsMapToTheCorrectUnits(TurnAmount amount, float snap, float smooth)
        {
            var c = CreateSettings();
            c.SmoothAmount = c.SnapAmount = amount;
            Assert.That(c.SnapTurnDegrees, Is.EqualTo(snap));
            Assert.That(c.ContinuousTurnSpeed, Is.EqualTo(smooth));
        }

        [Test]
        public void FixedStandingEyeHeightIsAGameConstantNotAUserSetting()
        {
            // The eye-height slider was removed: dialing the view height independently of the
            // collision capsule is what made the player feel too tall. Height is now a single
            // choice between the fixed player size and the player's real height.
            Assert.That(BlockiverseComfortSettings.FixedStandingEyeHeight, Is.EqualTo(1.7f).Within(0.001f));
            Assert.That(
                typeof(BlockiverseComfortSettings).GetProperty("StandingEyeHeight"),
                Is.Null,
                "Eye height must not be a user-adjustable comfort setting.");
        }

        [TestCase("SprintToggleEnabled")]
        [TestCase("CrouchToggleEnabled")]
        [TestCase("SwimPassiveSinkEnabled")]
        [TestCase("SwimVignetteBoost")]
        [TestCase("SwimSpeedFactor")]
        [TestCase("SwimClimbOutEnabled")]
        [TestCase("SnapTurnAroundEnabled")]
        [TestCase("GlideStyle")]
        [TestCase("DominantHand")]
        [TestCase("PlaceModifierToggleEnabled")]
        [TestCase("SurvivalPointerEnabled")]
        [TestCase("ToggleToMineEnabled")]
        [TestCase("MiningMethod")]
        public void RemovedInputModesCannotBeActivatedByAPreference(string name)
        {
            Assert.That(typeof(BlockiverseComfortSettings).GetProperty(name), Is.Null);
        }

        // Was WorldSpacePresenterAppliesComfortUiScale, retargeted at the UI Toolkit panel
        // placement component that inherited the presenter's scale job. Worth keeping rather
        // than dropping: UiScale is the accessibility setting for players who cannot read a
        // 1.0-scale panel, and a placement path that quietly ignores it fails only in a
        // headset. WorldSpaceUiPlacementController had no test reference at all before this.
        [Test]
        public void WorldSpaceUiPlacementAppliesComfortUiScale()
        {
            BlockiverseComfortSettings settings = CreateSettings();
            settings.UiScale = 1.25f;
            Transform head = CreateObject("Head").transform;
            WorldSpaceUiPlacementController placement =
                CreateObject("World Space Panel").AddComponent<WorldSpaceUiPlacementController>();

            placement.Configure(
                head,
                distance: 1.0f,
                horizontalOffset: 0.0f,
                verticalOffset: 0.0f,
                pitch: 0.0f);
            placement.ConfigureComfortSettings(settings);
            placement.OnShown(recenter: true);

            Assert.That(
                placement.transform.localScale.x,
                Is.EqualTo(WorldSpaceUiPlacementController.BasePanelScale * 1.25f).Within(0.00001f));

            // Negative control: with no comfort settings attached the panel must still land on
            // the base scale rather than on zero.
            WorldSpaceUiPlacementController unconfigured =
                CreateObject("Unscaled Panel").AddComponent<WorldSpaceUiPlacementController>();
            unconfigured.Configure(head, 1.0f, 0.0f, 0.0f, 0.0f);
            unconfigured.OnShown(recenter: true);

            Assert.That(
                unconfigured.transform.localScale.x,
                Is.EqualTo(WorldSpaceUiPlacementController.BasePanelScale).Within(0.00001f));
        }

        BlockiverseComfortSettings CreateSettings()
        {
            return CreateObject("Comfort Settings").AddComponent<BlockiverseComfortSettings>();
        }

        GameObject CreateObject(string name)
        {
            GameObject target = new(name);
            objectsToDestroy.Add(target);
            return target;
        }
    }
}
