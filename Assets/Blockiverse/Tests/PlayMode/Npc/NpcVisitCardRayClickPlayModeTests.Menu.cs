using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.UI;
using Blockiverse.VR;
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
        [UnityTest, Timeout(300000)]
        public IEnumerator AllDocumentLayoutsAtEveryScaleAndTheme() =>
            WithTrackedHands(false, Role.Right, true, MeasureDocuments, platform: true);

        // Keep the generated documents and their real panel sizes. The coverage sweep
        // measures layout without activating a route (or starting LAN discovery).
        // PointAndClick records the interactive geometry of the live routes separately.
        IEnumerator MeasureDocuments(CardVisit player, XRController other)
        {
            var comfort = Find<BlockiverseComfortSettings>();
            var prefs = Find<BlockiverseSettingsPersistence>();
            var host = Find<UiToolkitMenuHost>();
            bool persist = prefs != null && prefs.enabled, original = comfort.DarkJournal;
            float originalScale = comfort.UiScale;
            if (prefs != null) prefs.enabled = false;
            try
            {
                player.Menu.OnMenuPressed();
                yield return Until(() => Find<PauseScreenController>().AcceptsInput, () => "pause before layout sweep");
                var names = new HashSet<string>();
                foreach (var (_, page) in host.Screens)
                {
                    var doc = page.GetComponent<UIDocument>();
                    var name = doc.visualTreeAsset.name;
                    Assert.That(page.IsBound, Is.True, name);
                    var root = page.Root;
                    var display = root.style.display;
                    bool wasActive = page.AcceptsInput;
                    names.Add(name);
                    try
                    {
                        foreach (bool dark in new[] { false, true })
                        foreach (float scale in new[] { BlockiverseComfortSettings.MinUiScale, 1f, BlockiverseComfortSettings.MaxUiScale })
                        {
                            comfort.DarkJournal = dark;
                            comfort.UiScale = scale;
                            root.style.display = DisplayStyle.Flex;
                            yield return null;
                            yield return null;
                            var bounds = PanelLayout.In(page.GetComponent<UIDocument>().rootVisualElement, root);
                            Assert.That(page.AcceptsInput, Is.EqualTo(wasActive), name);
                            Assert.That(root.ClassListContains("journal-dark"), Is.EqualTo(dark), name);
                            Assert.That(bounds.width, Is.GreaterThan(0), name);
                            Assert.That(bounds.height, Is.GreaterThan(0), name);
                            int controls = 0, labels = 0;
                            foreach (var text in root.Query<TextElement>().Build())
                            {
                                if (!(text.layout.width > 0 && text.layout.height > 0)) continue;
                                if (text is Button) controls++;
                                else if (!string.IsNullOrEmpty(text.text)) labels++;
                            }
                            RecordInput("layout", "document",
                                $"{{\"document\":\"{name}\",\"dark\":{(dark ? 1 : 0)},\"scale\":{scale},\"x\":{bounds.x},\"y\":{bounds.y},\"width\":{bounds.width},\"height\":{bounds.height},\"buttons\":{controls},\"text\":{labels}}}");
                        }
                    }
                    finally { root.style.display = display; }
                }
                Assert.That(names.Count, Is.EqualTo(22), "Review every newly registered document in the layout sweep.");
            }
            finally
            {
                comfort.UiScale = originalScale;
                comfort.DarkJournal = original;
                if (prefs != null) prefs.enabled = persist;
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator SettingsKeepBoundsAcrossRayHoverFocusAndPress() =>
            WithTrackedHands(false, Role.Right, true, StableSettings, platform: true);

        IEnumerator StableSettings(CardVisit player, XRController other)
        {
            var comfort = Find<BlockiverseComfortSettings>();
            var prefs = Find<BlockiverseSettingsPersistence>();
            var settings = Find<ComfortSettingsScreenController>();
            bool persist = prefs != null && prefs.enabled, original = comfort.DarkJournal;
            float originalScale = comfort.UiScale;
            if (prefs != null) prefs.enabled = false;
            try
            {
                player.Menu.OnMenuPressed();
                player.Menu.DispatchAction(MenuActions.PauseSettings);
                yield return Until(() => settings.AcceptsInput, () => "Settings in a live tracked session");
                var root = settings.Root;
                var play = root.Q<Button>("bv-setting-play");
                var sound = root.Q<Button>("bv-setting-sound");
                var close = root.Q<Button>("bv-setting-close");
                foreach (bool dark in new[] { false, true })
                foreach (float scale in new[] { BlockiverseComfortSettings.MinUiScale, 1f, BlockiverseComfortSettings.MaxUiScale })
                {
                    comfort.UiScale = scale;
                    comfort.DarkJournal = dark;
                    yield return null;
                    yield return null;
                    Assert.That(root.Q<ToggleButtonGroup>("bv-settings-tabs").isMultipleSelection, Is.False);
                    Assert.That(play.ClassListContains("hs-button--selected"), Is.True);
                    Rect Bounds(VisualElement part) => PanelLayout.In(root, part);
                    Assert.That(Bounds(sound).xMin - Bounds(play).xMax, Is.InRange(-1f, 20f));
                    Assert.That(Bounds(close).xMin, Is.GreaterThan(Bounds(sound).xMax));
                    Assert.That(Bounds(close).xMax, Is.GreaterThan(root.layout.width * .9f), "Close belongs at the far right.");
                    foreach (var key in new[] { "move", "controllers", "height", "pace", "turn" })
                    {
                        var target = root.Q<Button>("bv-setting-" + key);
                        var label = root.Q<Label>("bv-name-" + key);
                        var value = root.Q<Label>("bv-value-" + key);
                        Rect bounds = Bounds(target), title = Bounds(label), detail = Bounds(value);
                        void Check(string phase)
                        {
                            var name = $"[PanelBounds] {target.name} {scale:F2} dark={dark} {phase}";
                            var box = Bounds(target);
                            var text = Bounds(label);
                            var data = Bounds(value);
                            RecordInput("layout", phase,
                                $"{{\"document\":\"ComfortSettingsScreen\",\"control\":\"{key}\",\"dark\":{(dark ? 1 : 0)},\"scale\":{scale},\"target\":[{box.x},{box.y},{box.width},{box.height}],\"label\":[{text.x},{text.y},{text.width},{text.height}],\"value\":[{data.x},{data.y},{data.width},{data.height}]}}");
                            Assert.That(box, Is.EqualTo(bounds), name);
                            Assert.That(text, Is.EqualTo(title), name);
                            Assert.That(data, Is.EqualTo(detail), name);
                            Assert.That(title.xMax, Is.LessThanOrEqualTo(detail.xMin + .5f), name);
                        }

                        // Settings opens with its first row focused and under the ray.
                        yield return PointAt(player, settings, play);
                        (root.panel.focusController.focusedElement as VisualElement)?.Blur();
                        yield return null;
                        Check("rest");
                        Color plain = target.resolvedStyle.borderTopColor;
                        yield return PointAt(player, settings, target);
                        yield return null;
                        Check("hover");
                        target.Focus();
                        yield return null;
                        Check("focus");
                        Assert.That(target.resolvedStyle.borderTopColor, Is.Not.EqualTo(plain), target.name + " shows no highlight.");
                        Press(player.Trigger);
                        yield return null;
                        yield return null;
                        Check("press");
                        // Release away from the original control to preserve settings.
                        yield return PointAt(player, settings, play);
                        Release(player.Trigger);
                        yield return null;
                        yield return null;
                        Check("release");
                    }
                }
            }
            finally
            {
                comfort.UiScale = originalScale;
                comfort.DarkJournal = original;
                if (prefs != null) prefs.enabled = persist;
            }
        }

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
            // Both hands keep their tracked poses when returning from death.
            // Hold them at chest level throughout this route. The close-range
            // wrist pose leaves a 16 cm fallback hand across one eye's view
            // of the title controls, which correctly respect foreground depth.
            first.PanelRayOffset = second.PanelRayOffset = new Vector3(.21f, -.26f, .22f);
            var death = Find<DeathScreenController>();
            var title = Find<TitleScreenController>();
            var create = Find<NewWorldScreenController>();
            var lan = Find<LanMultiplayerScreenController>();
            var runtime = first.Sync.GetComponent<SurvivalVitalsRuntime>();
            var needs = runtime.SurvivalVitals;
            needs.RestoreFrom(1, 1, needs.Max);
            yield return null;
            Assert.That(needs.Hunger, Is.LessThanOrEqualTo(1));
            Assert.That(needs.Thirst, Is.LessThanOrEqualTo(1));
            // Reload an actual second slot with low needs. The synthetic picker rows
            // exercise recycling, but cannot verify restored data or a session exit.
            var sessions = Find<BlockiverseWorldSessionController>();
            string original = sessions.CurrentSavePath;
            var copy = WorldSaveSlotService.AllocateSavePath(System.IO.Path.GetDirectoryName(original), "Low needs");
            var world = Find<CreativeWorldManager>();
            new WorldSaveService().Save(new WorldSaveRequest(copy.path, copy.worldName, world.World)
            {
                Inventory = first.Sync.BuildPersistedInventory(),
                Extras = new WorldSaveExtras
                {
                    PlayerState = runtime.BuildPlayerSaveState(),
                    HasSpawnPosition = true,
                    SpawnPosition = world.SpawnPosition
                }
            });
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

            Assert.That(sessions.LoadSave(copy.path), Is.True);
            Assert.That(sessions.CurrentSavePath, Is.EqualTo(copy.path).And.Not.EqualTo(original));
            Assert.That(runtime.SurvivalVitals.Hunger, Is.LessThanOrEqualTo(1));
            Assert.That(runtime.SurvivalVitals.Thirst, Is.LessThanOrEqualTo(1));
            // The restored pose is applied during the fade, after LoadSave returns.
            var transition = first.Rig.GetComponent<BlockiverseComfortTransition>();
            yield return Until(() => !transition.IsTransitioning && BlockiverseRuntimeState.AllowWorldInput,
                () => "restored slot pose");
            first.Menu.OnMenuPressed();
            var pause = Find<PauseScreenController>();
            yield return Until(() => pause.AcceptsInput, () => "pause after loading a different slot");
            var resume = pause.Root.Query<Button>().ToList().First(button => button.enabledInHierarchy);
            yield return PointAt(first, pause, resume);
            yield return PointAt(second, pause, resume);

            Assert.That(sessions.TrySuspendActiveSessionForMultiplayer(out string reason), Is.True, reason);
            first.Menu.ShowLanMultiplayerScreen();
            yield return Until(() => lan.AcceptsInput, () => "LAN after changing slots");
            var network = lan.Session;
            Assert.That(network.GetComponent<MultiplayerSurvivalSync>(), Is.SameAs(first.Sync));
            const string local = BlockiverseNetworkConfig.DefaultAddress;
            network.Configure(new BlockiverseNetworkConfig(local, local, network.Config.Port));
            ownedLan = lan;
            try
            {
                // Use the production preparation path. Opening a transport
                // alone does not guarantee the new world's meshes are ready.
                lan.StartLanHost();
                Assert.That(first.Menu.IsActiveScreen(MenuActions.WorldLoadingScreen), Is.True);
                var view = network.GetComponent<MultiplayerChunkAuthoritySync>();
                double deadline = Time.realtimeSinceStartupAsDouble + 45;
                while (!network.NetworkManager.IsHost && Time.realtimeSinceStartupAsDouble < deadline)
                    yield return null;
                lan.RefreshStatus();
                Assert.That(network.NetworkManager.IsHost, Is.True, network.LastDisconnectReason);
                while (view.InitialViewPending && network.NetworkManager.IsHost &&
                       Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Assert.That(view.InitialViewPending, Is.False, "LAN host initial mesh did not complete.");
                yield return Until(() => network.NetworkManager.IsHost && first.Menu.IsActiveScreen(MenuActions.GameplayHudScreen),
                    () => $"local host in gameplay, got {first.Menu.Router.ActiveScreen.ScreenId} ({network.CurrentState})");
                runtime.SurvivalVitals.RestoreFrom(1, 1, runtime.SurvivalVitals.Max);
            }
            finally
            {
                lan.StopSession();
            }
            yield return Until(() => !network.NetworkManager.IsListening &&
                !network.NetworkManager.ShutdownInProgress && title.AcceptsInput, () => "title after host disconnect");
            ownedLan = null;
            yield return Until(() => !transition.IsTransitioning, () => "title pose after host disconnect");
            yield return Choose(title, commands, MenuActions.TitleSettings, second, first);
            yield return Until(() => settings.AcceptsInput, () => "settings after host disconnect");
            yield return PointAt(first, settings, settings.Root.Q<Button>("bv-setting-close"));
            yield return PointAndClick(second, settings, "bv-setting-close");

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
            var feedback = rig.GetComponent<BlockiverseInteractionHaptics>();
            int ticks = 0, clicks = 0;
            void Cue(BlockiverseHapticPattern pattern)
            {
                if (pattern.Equals(BlockiverseHapticPattern.UiTick)) ticks++;
                if (pattern.Equals(BlockiverseHapticPattern.UiClick)) clicks++;
            }
            feedback.PatternRequested += Cue;
            try
            {
                yield return PointAt(player, settings, settings.Root.Q("bv-setting-close"));
                yield return null;
                ticks = clicks = 0;
                yield return PointAt(player, settings, settings.Root.Q("bv-setting-sound"));
                yield return null;
                Assert.That(ticks, Is.GreaterThan(0), $"Missing hover feedback for {hand}");
                int crossed = ticks;
                for (int i = 0; i < 8; ++i) yield return null;
                Assert.That(ticks, Is.EqualTo(crossed), "A stationary pointer must be quiet.");
                yield return PointAndClick(player, settings, "bv-setting-sound");
                yield return null;
                Assert.That(clicks, Is.EqualTo(1), $"One click, one pulse for {hand}");
            }
            finally { feedback.PatternRequested -= Cue; }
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
