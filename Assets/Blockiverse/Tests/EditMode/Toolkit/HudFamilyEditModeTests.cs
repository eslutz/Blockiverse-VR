using System;
using System.Collections.Generic;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.EditMode
{
    // The gameplay root owns only opt-in or transient displays.
    public sealed class HudFamilyEditModeTests
    {
        readonly List<GameObject> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
            {
                if (target != null)
                    UnityEngine.Object.DestroyImmediate(target);
            }

            objectsToDestroy.Clear();
        }

        TController CreateScreen<TController>() where TController : UiToolkitScreenController
        {
            var gameObject = new GameObject(typeof(TController).Name);
            objectsToDestroy.Add(gameObject);
            return gameObject.AddComponent<TController>();
        }

        static VisualElement AttachFreshTree(UiToolkitScreenController controller)
        {
            var attribute = (UiToolkitScreenAttribute)Attribute.GetCustomAttribute(
                controller.GetType(), typeof(UiToolkitScreenAttribute));
            Assert.That(attribute, Is.Not.Null, $"{controller.GetType().Name} has no [UiToolkitScreen] attribute.");

            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(attribute.DocumentAssetPath);
            Assert.That(tree, Is.Not.Null, $"UXML document missing at {attribute.DocumentAssetPath}.");

            VisualElement root = tree.Instantiate();
            controller.AttachForTest(root);
            return root;
        }

        static DisplayStyle DisplayOf(VisualElement element) => element.style.display.value;

        static float FillPercentOf(VisualElement fill)
        {
            StyleLength width = fill.style.width;
            Assert.That(width.value.unit, Is.EqualTo(LengthUnit.Percent), "fill width must be a percentage");
            return width.value.value;
        }

        [TestCase(typeof(GameplayDebugController), 520, 360, 0.100f)]
        [TestCase(typeof(MiningProgressController), 400, 112, -0.246f)]
        public void HudFamilyDeclaresTheSharedScreenIdAndHudProfile(Type controllerType, int width, int height, float hudLocalY)
        {
            var attribute = (UiToolkitScreenAttribute)Attribute.GetCustomAttribute(
                controllerType, typeof(UiToolkitScreenAttribute));

            Assert.That(attribute, Is.Not.Null);
            Assert.That(attribute.ScreenId, Is.EqualTo(MenuActions.GameplayHudScreen));
            Assert.That(attribute.WidthPixels, Is.EqualTo(width));
            Assert.That(attribute.HeightPixels, Is.EqualTo(height));
            Assert.That(attribute.PlacementProfile, Is.EqualTo(UiToolkitPlacementProfile.Hud));
            Assert.That(attribute.HudLocalY, Is.EqualTo(hudLocalY).Within(0.001f));

            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(attribute.DocumentAssetPath);
            Assert.That(tree, Is.Not.Null, $"UXML document missing at {attribute.DocumentAssetPath}.");
        }

        [TestCase(typeof(HotbarStripController), UiToolkitPlacementProfile.Wrist, false)]
        [TestCase(typeof(StatusToastController), UiToolkitPlacementProfile.Caption, true)]
        public void NoPersistentBeltOrToast(Type controllerType, UiToolkitPlacementProfile profile, bool passive)
        {
            var attribute = (UiToolkitScreenAttribute)Attribute.GetCustomAttribute(
                controllerType, typeof(UiToolkitScreenAttribute));
            Assert.That(attribute.ScreenId, Is.EqualTo(MenuActions.GameplayHudScreen));
            Assert.That(attribute.PlacementProfile, Is.EqualTo(profile));
            Assert.That(attribute.NonInteractive, Is.EqualTo(passive));
        }

        [Test]
        public void ThresholdsAnnounceOnlyDownwardCrossings()
        {
            VitalWarnings values = default;
            Assert.That(values.Sample(2, 8, 100, 100, 100, 100).Any, Is.False);
            Assert.That(values.Low, Is.EqualTo(Vital.Health));
            var half = values.Sample(8, 8, 50, 50, 51, 100);
            Assert.That(half.Half, Is.EqualTo(Vital.Food | Vital.Water));
            Assert.That(values.Low, Is.EqualTo(Vital.None));
            Assert.That(values.Sample(8, 8, 49, 48, 100, 100).Any, Is.False);
            var quarter = values.Sample(2, 8, 25, 26, 0, 100);
            Assert.That(quarter.Quarter, Is.EqualTo(Vital.Health | Vital.Food | Vital.Stamina));
            Assert.That(quarter.Half, Is.EqualTo(Vital.None));
            Assert.That(values.Sample(1, 8, 23, 27, 0, 100).Any, Is.False);
            Assert.That(values.Sample(1, 8, 27, 27, 0, 100).Any, Is.False);
            Assert.That(values.Sample(1, 8, 23, 27, 0, 100).Quarter, Is.EqualTo(Vital.Food));
        }

        [Test]
        public void MiningProgressShowsPercentTextAndFillThenClears()
        {
            MiningProgressController controller = CreateScreen<MiningProgressController>();
            VisualElement root = AttachFreshTree(controller);
            Assert.That(controller.IsBound, Is.True);

            VisualElement body = root.Q<VisualElement>("bv-mining-body");
            Assert.That(DisplayOf(body), Is.EqualTo(DisplayStyle.None), "must start hidden");

            controller.OnMiningProgressChanged(new BlockPosition(1, 2, 3), 0.5f, 1.0f);

            Assert.That(DisplayOf(body), Is.EqualTo(DisplayStyle.Flex));
            Assert.That(root.Q<Label>("bv-mining-label").text, Is.EqualTo("Mining 50%"));
            Assert.That(FillPercentOf(root.Q<VisualElement>("bv-mining-fill")), Is.EqualTo(50f).Within(0.01f));

            controller.OnMiningProgressCleared();

            Assert.That(DisplayOf(body), Is.EqualTo(DisplayStyle.None));
            Assert.That(controller.IsShowingMiningProgress, Is.False);
        }

        [Test]
        public void MiningProgressHidesOnlyOnFinalHarvestRejection()
        {
            MiningProgressController controller = CreateScreen<MiningProgressController>();
            VisualElement root = AttachFreshTree(controller);
            VisualElement body = root.Q<VisualElement>("bv-mining-body");
            var position = new BlockPosition(1, 2, 3);

            controller.OnMiningProgressChanged(position, 0.5f, 1.0f);
            Assert.That(DisplayOf(body), Is.EqualTo(DisplayStyle.Flex), "positive control: bar is showing");

            // None of these are FINAL harvest rejections; the bar must survive each.
            controller.OnHarvestCommandFeedback(
                SurvivalCommandResult.Accept(SurvivalCommandKind.HarvestResource, 1), position);
            Assert.That(DisplayOf(body), Is.EqualTo(DisplayStyle.Flex), "accepted must not hide");

            controller.OnHarvestCommandFeedback(
                SurvivalCommandResult.RequestSent(SurvivalCommandKind.HarvestResource, 2), position);
            Assert.That(DisplayOf(body), Is.EqualTo(DisplayStyle.Flex), "pending must not hide");

            controller.OnHarvestCommandFeedback(
                SurvivalCommandResult.DuplicateResult(SurvivalCommandKind.HarvestResource, 3), position);
            Assert.That(DisplayOf(body), Is.EqualTo(DisplayStyle.Flex), "duplicate must not hide");

            controller.OnHarvestCommandFeedback(
                SurvivalCommandResult.Reject(SurvivalCommandKind.CraftRecipe, SurvivalCommandFailureReason.CraftingRejected),
                position);
            Assert.That(DisplayOf(body), Is.EqualTo(DisplayStyle.Flex), "non-harvest rejection must not hide");

            controller.OnHarvestCommandFeedback(
                SurvivalCommandResult.Reject(SurvivalCommandKind.HarvestResource, SurvivalCommandFailureReason.HarvestRejected),
                position);
            Assert.That(DisplayOf(body), Is.EqualTo(DisplayStyle.None), "final harvest rejection hides the bar");
        }

        [Test]
        public void StatusToastShowsTimedHarvestRejectionMessages()
        {
            StatusToastController controller = CreateScreen<StatusToastController>();
            VisualElement root = AttachFreshTree(controller);
            Assert.That(controller.IsBound, Is.True);

            Label label = root.Q<Label>("bv-toast-label");
            Assert.That(DisplayOf(label), Is.EqualTo(DisplayStyle.None), "must start hidden");

            var position = new BlockPosition(1, 2, 3);

            controller.OnCommandFeedback(
                SurvivalCommandResult.Reject(
                    SurvivalCommandKind.HarvestResource,
                    SurvivalCommandFailureReason.HarvestRejected,
                    harvestFailureReason: BlockHarvestFailureReason.InventoryFull),
                position);
            Assert.That(DisplayOf(label), Is.EqualTo(DisplayStyle.Flex));
            Assert.That(label.text, Is.EqualTo("Inventory full"));

            controller.OnCommandFeedback(
                SurvivalCommandResult.Reject(
                    SurvivalCommandKind.HarvestResource,
                    SurvivalCommandFailureReason.HarvestRejected,
                    harvestFailureReason: BlockHarvestFailureReason.InsufficientTool),
                position);
            Assert.That(label.text, Is.EqualTo("Tool is not strong enough"));

            // The command-level InventoryFull reason maps to the same message even without a
            // harvest-level reason (uGUI's `_ when` arm).
            controller.OnCommandFeedback(
                SurvivalCommandResult.Reject(
                    SurvivalCommandKind.HarvestResource,
                    SurvivalCommandFailureReason.InventoryFull),
                position);
            Assert.That(label.text, Is.EqualTo("Inventory full"));

            controller.OnCommandFeedback(
                SurvivalCommandResult.Reject(
                    SurvivalCommandKind.HarvestResource,
                    SurvivalCommandFailureReason.HarvestRejected),
                position);
            Assert.That(label.text, Is.EqualTo("Cannot harvest this block"));
        }

        [Test]
        public void StatusToastIgnoresNonFinalOrNonHarvestFeedback()
        {
            StatusToastController controller = CreateScreen<StatusToastController>();
            VisualElement root = AttachFreshTree(controller);
            Label label = root.Q<Label>("bv-toast-label");
            var position = new BlockPosition(1, 2, 3);

            controller.OnCommandFeedback(
                SurvivalCommandResult.Accept(SurvivalCommandKind.HarvestResource, 1), position);
            controller.OnCommandFeedback(
                SurvivalCommandResult.RequestSent(SurvivalCommandKind.HarvestResource, 2), position);
            controller.OnCommandFeedback(
                SurvivalCommandResult.DuplicateResult(SurvivalCommandKind.HarvestResource, 3), position);
            controller.OnCommandFeedback(
                SurvivalCommandResult.Reject(SurvivalCommandKind.CraftRecipe, SurvivalCommandFailureReason.CraftingRejected),
                position);

            Assert.That(controller.CurrentStatusText, Is.Empty);
            Assert.That(DisplayOf(label), Is.EqualTo(DisplayStyle.None));

            // Positive control: the same seam CAN show a toast, so the silence above is the
            // filter working rather than a dead code path.
            controller.OnCommandFeedback(
                SurvivalCommandResult.Reject(SurvivalCommandKind.HarvestResource, SurvivalCommandFailureReason.HarvestRejected),
                position);
            Assert.That(DisplayOf(label), Is.EqualTo(DisplayStyle.Flex));
        }

        [Test]
        public void StatusToastSetStatusTextHidesWhenEmpty()
        {
            StatusToastController controller = CreateScreen<StatusToastController>();
            VisualElement root = AttachFreshTree(controller);
            Label label = root.Q<Label>("bv-toast-label");

            controller.SetStatusText("Testing");
            Assert.That(label.text, Is.EqualTo("Testing"));
            Assert.That(DisplayOf(label), Is.EqualTo(DisplayStyle.Flex));

            controller.SetStatusText(string.Empty);
            Assert.That(DisplayOf(label), Is.EqualTo(DisplayStyle.None));

            controller.SetStatusText("Testing");
            controller.SetStatusText(null);
            Assert.That(controller.CurrentStatusText, Is.Empty);
            Assert.That(DisplayOf(label), Is.EqualTo(DisplayStyle.None));
        }

        // Asserts the class lands ON THE ELEMENT, not that ClassFor() returns the right string.
        //
        // The severity stripe shipped half-built exactly once: ClassFor and the SeverityClasses
        // array both existed and were both public, but ApplyDisplay never called either, so every
        // toast rendered with the neutral border and nothing failed. A test written against
        // ClassFor would have been green throughout. The runtime path is the only thing worth
        // asserting here.
        [Test]
        public void StatusToastPaintsTheSeverityStripeOnTheLabel()
        {
            StatusToastController controller = CreateScreen<StatusToastController>();
            VisualElement root = AttachFreshTree(controller);
            Label label = root.Q<Label>("bv-toast-label");

            controller.ShowTimedStatus("Saved", StatusToastController.StatusSeverity.Confirmed);
            Assert.That(label.ClassListContains("hs-status--confirmed"), Is.True,
                "confirmed message must carry the moss stripe");

            // Escalating swaps the stripe rather than accumulating one.
            controller.ShowTimedStatus("Denied", StatusToastController.StatusSeverity.Rejected);
            Assert.That(label.ClassListContains("hs-status--rejected"), Is.True);
            Assert.That(label.ClassListContains("hs-status--confirmed"), Is.False,
                "the previous stripe must be removed, not layered under the new one");

            // Info spends none of the four scarce signal colours. Cleared first: while the
            // rejection is still showing, the priority gate would drop this call outright and the
            // red stripe staying put would be correct behaviour, not the absence being asserted.
            controller.SetStatusText(string.Empty);
            controller.ShowTimedStatus("Note", StatusToastController.StatusSeverity.Info);
            Assert.That(label.text, Is.EqualTo("Note"), "gate must not have suppressed this");
            Assert.That(label.ClassListContains("hs-status--rejected"), Is.False);

            // Clearing the text clears the stripe: an empty plate must not keep a coloured edge.
            controller.ShowTimedStatus("Denied", StatusToastController.StatusSeverity.Rejected);
            controller.SetStatusText(string.Empty);
            Assert.That(label.ClassListContains("hs-status--rejected"), Is.False,
                "a hidden toast must not keep its stripe for the next message to inherit");
        }

        [Test]
        public void StatusToastDropsLowerSeverityWhileHeavierMessageShows()
        {
            StatusToastController controller = CreateScreen<StatusToastController>();
            AttachFreshTree(controller);

            controller.ShowTimedStatus("Drowning", StatusToastController.StatusSeverity.Critical);
            controller.ShowTimedStatus("Inventory full", StatusToastController.StatusSeverity.Refused);
            Assert.That(controller.CurrentStatusText, Is.EqualTo("Drowning"),
                "a refusal must not erase a critical message that is still on screen");

            // Equal weight replaces: the newest message of the same severity is the relevant one.
            controller.ShowTimedStatus("Freezing", StatusToastController.StatusSeverity.Critical);
            Assert.That(controller.CurrentStatusText, Is.EqualTo("Freezing"));

            // Positive control: with nothing showing, the same low-severity call DOES land — so the
            // suppression above is the priority gate working, not a dead path.
            controller.SetStatusText(string.Empty);
            controller.ShowTimedStatus("Inventory full", StatusToastController.StatusSeverity.Refused);
            Assert.That(controller.CurrentStatusText, Is.EqualTo("Inventory full"));
        }

    }
}
