using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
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

        [UnityTest, Timeout(300000)]
        public IEnumerator EitherControllerCanTakePointerFocusAcrossDeathAndFrontEndMenus() =>
            WithTrackedHands(false, Role.Left, true, FrontEndMenus, platform: true);

        [UnityTest, Timeout(300000)]
        public IEnumerator MirroredFrontEndMenusAcceptBothHandsThroughDeathAndTitle() =>
            WithTrackedHands(false, Role.Right, true, FrontEndMenus, platform: true);

        IEnumerator FrontEndMenus(CardVisit first, XRController other)
        {
            // The two target labels share MiningProgress. Count documents
            // once, but validate both instances of every passive surface.
            var passive = new HashSet<string>();
            var interactive = new HashSet<string>();
            foreach (var screen in Object.FindObjectsByType<UiToolkitScreenController>(FindObjectsInactive.Include))
            {
                var declaration = (UiToolkitScreenAttribute)System.Attribute.GetCustomAttribute(
                    screen.GetType(), typeof(UiToolkitScreenAttribute), false);
                Assert.That(declaration, Is.Not.Null, screen.name);
                var document = screen.GetComponent<UIDocument>().visualTreeAsset;
                Assert.That(document, Is.Not.Null, screen.name);
                string name = document.name;
                Assert.That(name, Is.EqualTo(System.IO.Path.GetFileNameWithoutExtension(declaration.DocumentAssetPath)));
                var colliders = screen.GetComponentsInChildren<Collider>(true);
                if (declaration.NonInteractive)
                {
                    Assert.That(colliders, Is.Empty, name);
                    Assert.That(screen.AcceptsInput, Is.False, name);
                    passive.Add(name);
                }
                else
                {
                    Assert.That(colliders, Has.Length.EqualTo(1), name);
                    Assert.That(1 << colliders[0].gameObject.layer, Is.EqualTo(BlockiverseProject.PanelLayerMask), name);
                    interactive.Add(name);
                }
                RecordInput("ui", declaration.NonInteractive ? "passive" : "panel",
                    $"{{\"document\":\"{name}\",\"colliders\":{colliders.Length}}}");
            }
            Assert.That(passive, Is.EquivalentTo(new[] { "MiningProgress", "StatusToast", "WorldLoadingScreen", "GameplayDebug" }));
            Assert.That(interactive, Has.Count.EqualTo(18), "Verify both hand routes when adding a new UI document.");
            var second = OtherHand(first, other);
            var death = Find<DeathScreenController>();
            var title = Find<TitleScreenController>();
            var create = Find<NewWorldScreenController>();
            var lan = Find<LanMultiplayerScreenController>();
            var runtime = Find<SurvivalVitalsRuntime>();
            var needs = runtime.SurvivalVitals;
            needs.RestoreFrom(1, 1, needs.Max);
            yield return null;
            Assert.That(needs.Hunger, Is.LessThanOrEqualTo(1));
            Assert.That(needs.Thirst, Is.LessThanOrEqualTo(1));
            var health = runtime.Vitals;
            health.ApplyDamage(health.CurrentHealth);
            yield return Until(() => death.AcceptsInput, () => "death menu");
            yield return Choose(death, MenuActions.Death(false), MenuActions.DeathReturnToTitle, first, second);
            yield return Until(() => title.AcceptsInput, () => "title after death");

            var commands = MenuActions.Title(false, false, false);
            var settings = Find<ComfortSettingsScreenController>();
            yield return Choose(title, commands, MenuActions.TitleSettings, first, second);
            yield return Until(() => settings.AcceptsInput, () => "settings from title after low needs");
            yield return PointAt(second, settings, settings.Root.Q<Button>("bv-setting-close"));
            yield return PointAndClick(first, settings, "bv-setting-close");
            yield return Until(() => title.AcceptsInput, () => "title after settings");
            yield return Choose(title, commands, MenuActions.TitleNewWorld, second, first);
            yield return Until(() => create.AcceptsInput, () => "new world from title");
            yield return PointAt(first, create, create.Root.Q<Button>("bv-cancel"));
            yield return PointAndClick(second, create, "bv-cancel");
            yield return Until(() => title.AcceptsInput, () => "title after cancel");

            yield return Choose(title, commands, MenuActions.TitleMultiplayer, first, second);
            yield return Until(() => lan.AcceptsInput, () => "LAN from title");
            yield return PointAt(second, lan, lan.Root.Q<Button>("bv-lan-close"));
            yield return PointAndClick(first, lan, "bv-lan-close");
            yield return Until(() => title.AcceptsInput, () => "title after closing LAN");

            // A saved world can shift every button below Continue. Follow the action's current label.
            IEnumerator Choose(ActionListScreenController panel, IEnumerable<MenuAction> actions,
                string id, CardVisit hover, CardVisit click)
            {
                var label = actions.Single(action => action.ActionId == id).Label;
                var target = panel.Root.Query<Button>().ToList().Single(button => button.text == label);
                yield return PointAt(hover, panel, target);
                yield return PointAndClick(click, panel, target);
            }
        }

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
