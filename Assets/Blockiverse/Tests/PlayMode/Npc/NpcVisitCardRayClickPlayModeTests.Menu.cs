using System.Collections;
using Blockiverse.Core;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.Tests.PlayMode
{
    public sealed partial class NpcVisitCardRayClickPlayModeTests
    {
        [UnityTest, Timeout(240000)]
        public IEnumerator LeftControllerAloneOpensAndResumesFromSettings() =>
            WithTrackedHands(false, Role.Left, false, OneControllerMenu, platform: true);

        [UnityTest, Timeout(240000)]
        public IEnumerator RightControllerAloneOpensAndResumesFromSettings() =>
            WithTrackedHands(false, Role.Right, false, OneControllerMenu, platform: true);

        IEnumerator OneControllerMenu(CardVisit player, XRController other)
        {
            Assert.That(other, Is.Null);
            var wrist = Find<HotbarStripController>();
            var menu = Find<PauseScreenController>();
            var settings = Find<ComfortSettingsScreenController>();
            var controls = Find<ControlsScreenController>();
            var rig = player.Rig;
            Assert.That(rig.SingleControllerEnabled, Is.True);
            Assert.That(rig.ActiveTurnHand, Is.EqualTo(player.PressingHand));
            var hand = rig.ActingHand;
            int slot = player.Sync.SelectedHotbarSlotIndex;

            // No face buttons, other stick or system menu are available on this simulated device.
            var click = player.Device.GetChildControl<ButtonControl>("thumbstickClicked");
            Press(click);
            yield return null;
            yield return null;
            Release(click);
            yield return Until(() => wrist.IsWristMenuOpen, () => "centre-click to open the wrist");
            yield return PointAndClick(player, wrist, "bv-tile-2");
            yield return Until(() => menu.AcceptsInput && player.Menu.Router.IsGamePaused, () => "pause menu");
            Assert.That(wrist.IsWristMenuOpen, Is.False);
            Assert.That(player.Ray.raycastMask.value, Is.EqualTo(BlockiverseProject.PanelLayerMask));
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);

            yield return PointAndClick(player, menu, "bv-action-3");
            yield return Until(() => settings.AcceptsInput, () => "settings");
            yield return PointAndClick(player, settings, "bv-setting-sound");
            Assert.That(settings.Root.Q("bv-preferences-sound").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            yield return PointAndClick(player, settings, "bv-setting-play");
            yield return PointAndClick(player, settings, "bv-setting-close");
            yield return Until(() => menu.AcceptsInput, () => "return from settings");
            yield return PointAndClick(player, menu, "bv-action-4");
            yield return Until(() => controls.AcceptsInput, () => "controls diagram");
            yield return PointAndClick(player, controls, "bv-controls-close");
            yield return Until(() => menu.AcceptsInput, () => "return from controls");

            Assert.That(player.Menu.Router.IsGamePaused, Is.True);
            yield return PointAndClick(player, menu, "bv-action-0");
            yield return Until(() => BlockiverseRuntimeState.AllowWorldInput, () => "resume");
            Assert.That(rig.ActingHand, Is.EqualTo(hand));
            Assert.That(player.Sync.SelectedHotbarSlotIndex, Is.EqualTo(slot));
            Assert.That(player.Menu.Router.IsGamePaused, Is.False);
            Assert.That(player.Ray.raycastMask.value, Is.EqualTo(BlockiverseProject.VoxelInteractionRaycastLayerMask));
        }
    }
}
