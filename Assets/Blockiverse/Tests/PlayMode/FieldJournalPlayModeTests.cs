using System;
using System.Collections;
using System.IO;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.MetaPlatform;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.VR;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class FieldJournalPlayModeTests : BootScenePlayModeFixture
    {
        static T Find<T>() where T : Object =>
            Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);

        sealed class TestWrists : IWristInput
        {
            public bool WristUnavailable { get; set; }
            public bool OneController { get; set; }
            public BlockiverseControllerRole TurnHand { get; set; } = BlockiverseControllerRole.Right;
            public bool Click;
            public bool WristClick
            {
                get
                {
                    bool pressed = Click;
                    Click = false;
                    return pressed;
                }
            }
            public bool LeftReady, RightReady, Working;
            public Ray Aim = new(Vector3.zero, Vector3.up);
            public int Ticks;
            public WristHand ReadWrist(BlockiverseControllerRole role) =>
                OneController && role != TurnHand ? default : new WristHand(Pose.identity, Aim, Working, Working);
            public void SetWorldPanelAccess(bool left, bool right, Collider surface = null)
            {
                LeftReady = left;
                RightReady = right;
            }
            public void SignalWrist(BlockiverseControllerRole hand) => Ticks++;
            public void SetWristPointer(BlockiverseControllerRole? hand) { }
        }

        static void AssertComfortChoices(VisualElement pageRoot)
        {
            Assert.That(pageRoot.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), pageRoot.name);
            foreach (var button in pageRoot.Query<Button>(className: "pref-choice").ToList())
            {
                Assert.That(button.layout.width, Is.GreaterThanOrEqualTo(64f), button.name);
                Assert.That(button.layout.height, Is.GreaterThanOrEqualTo(64f), button.name);
                foreach (var label in button.Query<Label>().ToList())
                    Assert.That(label.text, Is.Not.Empty, label.name);
            }
        }

        [UnityTest]
        public IEnumerator JournalTracksRigHeightThroughSwimmingFlightAndNestedMenus()
        {
            var rig = new GameObject("Test rig", typeof(BlockiversePlayerRigAnchor));
            var head = new GameObject("Head").transform;
            head.SetParent(rig.transform, false);
            head.localPosition = Vector3.up * 1.7f;
            var menu = new GameObject("Pause").AddComponent<WorldSpaceUiPlacementController>();
            var child = new GameObject("Settings").AddComponent<WorldSpaceUiPlacementController>();
            try
            {
                foreach (var panel in new[] { menu, child })
                {
                    panel.Configure(head, .95f, 0f, -.38f, 10f);
                    panel.SetPlacementMode(BlockiversePanelPlacementMode.LazyFollow);
                }
                menu.OnShown(true);
                var initial = menu.transform.position;
                rig.transform.position = Vector3.down * 5f;
                yield return null;
                Assert.That(menu.transform.position.y, Is.EqualTo(initial.y - 5f).Within(.001f));
                Assert.That(menu.IsFollowGliding, Is.False);
                head.localPosition += Vector3.up * .055f;
                head.localRotation = Quaternion.Euler(18f, 9f, 0f);
                child.ApplyPlacementFrom(menu);
                child.OnShown(false);
                rig.transform.position = Vector3.up * 6f;
                yield return null;
                Assert.That(child.transform.position.y, Is.EqualTo(initial.y + 6f).Within(.001f));
                Assert.That(child.transform.position, Is.EqualTo(menu.transform.position));
                Assert.That(child.IsFollowGliding, Is.False, "Small physical head motions should leave the target alone.");

                var fixture = new Pose(Vector3.one, Quaternion.identity);
                child.SetPlacementMode(BlockiversePanelPlacementMode.WorldFixed);
                child.SetWorldFixedPose(fixture);
                child.OnShown(true);
                rig.transform.position = Vector3.zero;
                yield return null;
                Assert.That(child.transform.position, Is.EqualTo(fixture.position));
            }
            finally
            {
                Object.Destroy(child.gameObject);
                Object.Destroy(menu.gameObject);
                Object.Destroy(rig);
            }
        }

        [UnityTest]
        public IEnumerator TitleReportsAccessFailureWithoutHidingSaveErrorsOrBlockingLocalPlay()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var title = Find<TitleScreenController>();
            var notice = typeof(BlockiverseMetaPlatformRuntime).GetMethod("SetAccessError",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.That(notice, Is.Not.Null);
            void Report(bool unavailable) => notice.Invoke(null, new object[] { unavailable });
            try
            {
                var stamp = new DateTime(2026, 12, 13, 18, 0, 0, DateTimeKind.Utc);
                menu.SetSaveList(new[] { new WorldSaveSummary("Foxglove Meadow", "42", "survival",
                    "normal", 105, stamp, stamp) });
                menu.SetSaveAvailability(true, true);
                menu.ShowTitleScreen();
                menu.SetTitleStatus(string.Empty);
                yield return null;
                yield return null;
                var first = title.Root.Q<Button>("bv-action-0");
                var before = PanelLayout.In(title.Root, first).center;
                var label = title.Root.Q<Label>("bv-status");
                Assert.That(label.text, Is.Empty);
                Report(true);
                yield return null;
                yield return null;
                const string message = "Quest access unverified.\nLocal play is available.";
                Assert.That(label.text, Is.EqualTo(message));
                Assert.That(label.layout.yMax, Is.LessThanOrEqualTo(title.Root.Q("bv-header").contentRect.yMax + 1f));
                Assert.That(first.enabledInHierarchy, Is.True);
                Assert.That(Vector2.Distance(before, PanelLayout.In(title.Root, first).center), Is.LessThan(1f));
                menu.SetTitleStatus("Save failed");
                Report(false);
                Report(true);
                Assert.That(label.text, Is.EqualTo("Save failed"));
                menu.SetTitleStatus(string.Empty);
                Assert.That(label.text, Is.EqualTo(message));
                Report(false);
                Assert.That(label.text, Is.Empty);
                Report(true);
                menu.EnterGameplay();
                Assert.That(menu.Router.AllowWorldInput, Is.True);
                Assert.That(BlockiverseMetaPlatformRuntime.CanUseProfile, Is.False);
                Report(false);
                menu.ShowTitleScreen();
                yield return null;
                Assert.That(title.Root.Q<Label>("bv-status").text, Is.Empty);
            }
            finally
            {
                Report(false);
                menu.ShowTitleScreen();
            }
        }

        [UnityTest]
        public IEnumerator JournalKeepsTheWorldNameSeparateFromTheDayAndShowsSaveStatusAtBodySize()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var title = Find<TitleScreenController>();
            var pause = Find<PauseScreenController>();
            var comfort = Find<BlockiverseComfortSettings>();
            var prefs = Find<BlockiverseSettingsPersistence>();
            bool previousTone = comfort.DarkJournal;
            bool persist = prefs != null && prefs.enabled;
            if (prefs != null)
                prefs.enabled = false;
            try
            {
                var stamp = new DateTime(2026, 12, 13, 18, 0, 0, DateTimeKind.Utc);
                var save = new WorldSaveSummary("Foxglove Meadow", "42", "survival", "normal", 105, stamp, stamp);
                menu.SetSaveList(new[] { save });
                menu.SetSaveAvailability(true, true);
                foreach (bool dark in new[] { false, true })
                {
                    string tone = dark ? "Dark" : "Light";
                    comfort.DarkJournal = dark;
                    menu.ShowTitleScreen();
                    yield return null;
                    yield return null;
                    var label = title.Root.Q<Label>("bv-summary");
                    Assert.That(label.text, Is.EqualTo("Foxglove Meadow\nSurvival · Day 105"));
                    var header = title.Root.Q("bv-header");
                    Assert.That(label.layout.xMin, Is.GreaterThanOrEqualTo(header.contentRect.xMin - 1f));
                    Assert.That(label.layout.xMax, Is.LessThanOrEqualTo(header.contentRect.xMax + 1f));
                    Assert.That(label.layout.height, Is.InRange(2f * label.resolvedStyle.fontSize,
                        2.9f * label.resolvedStyle.fontSize), "The mode and day must fit together on the second line.");
                    CapturePanel(tone + "-Continue", title);

                    menu.EnterGameplay();
                    menu.OnMenuPressed();
                    menu.SetPauseStatus(string.Empty);
                    yield return null;
                    yield return null;
                    var resume = pause.Root.Q<Button>("bv-action-0");
                    var target = PanelLayout.In(pause.Root, resume).center;
                    menu.SetPauseStatus("Game saved.");
                    yield return null;
                    yield return null;
                    var status = pause.Root.Q<Label>("bv-status");
                    Assert.That(pause.IsVisible, Is.True);
                    Assert.That(status.text, Is.EqualTo("Game saved."));
                    Assert.That(Vector2.Distance(target, PanelLayout.In(pause.Root, resume).center), Is.LessThan(1f),
                        "Save confirmation must not move the live pointer targets.");
                    Assert.That(status.resolvedStyle.fontSize,
                        Is.GreaterThanOrEqualTo(pause.Root.Q<Label>("bv-summary").resolvedStyle.fontSize));
                    Assert.That(status.layout.yMax, Is.LessThanOrEqualTo(pause.Root.Q("bv-header").contentRect.yMax));
                    CapturePanel(tone + "-Saved", pause);
                }
            }
            finally
            {
                menu.SetPauseStatus(string.Empty);
                menu.ShowTitleScreen();
                comfort.DarkJournal = previousTone;
                if (prefs != null)
                    prefs.enabled = persist;
            }
        }

        // A real Boot UIDocument on the same panel, XR configuration and router as the game.
        // The only fixture is the contents of the offline inventory.
        [UnityTest]
        public IEnumerator JournalUsesLiveDataAndClearsNamesAcrossRaysFocusAndRoutes()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var sync = Find<MultiplayerSurvivalSync>();
            var prefs = Find<BlockiverseSettingsPersistence>();
            var comfort = Find<BlockiverseComfortSettings>();
            Assert.That(comfort, Is.Not.Null);

            int pointers = 0;
            foreach (var line in Find<BlockiverseInputRig>().GetComponentsInChildren<LineRenderer>(true))
            {
                if (line.name != "Interaction Ray")
                    continue;
                pointers++;
                Assert.That(line.sharedMaterial.renderQueue, Is.GreaterThan((int)UnityEngine.Rendering.RenderQueue.Transparent),
                    "The panel would hide the tip of the pointer at the hovered control.");
            }
            Assert.That(pointers, Is.EqualTo(2));
            bool dark = comfort.DarkJournal;
            float scale = comfort.UiScale;
            bool persist = prefs != null && prefs.enabled;
            if (prefs != null)
                prefs.enabled = false;

            try
            {
                Find<CreativeWorldManager>().SetGameMode(WorldGameMode.Survival);
                sync.AcceptWorldMode();
                SeedSlots(sync.LocalInventory);
                sync.SetSelectedHotbarSlot(0);
                var hud = Find<HotbarStripController>();
                var wristInput = new TestWrists();
                hud.ConfigureWrist(Camera.main.transform, comfort, wristInput);
                var title = Find<TitleScreenController>();
                var bag = Find<InventoryScreenController>();
                var crafting = Find<CraftingScreenController>();
                Assert.That(hud.GetComponent<Collider>(), Is.Not.Null);

                foreach (bool useDark in new[] { false, true })
                {
                    comfort.DarkJournal = useDark;
                    comfort.UiScale = 1f;
                    string theme = useDark ? "Dark" : "Light";
                    menu.ShowTitleScreen();
                    yield return null;
                    yield return null;
                    Assert.That(title.Root.ClassListContains("journal-dark"), Is.EqualTo(useDark));
                    CapturePanel(theme + "-Title", title);
                    sync.RecipePin.Pin(ItemId.Glowwick);
                    menu.EnterGameplay();
                    Assert.That(hud.GetComponent<Collider>().enabled, Is.False);
                    wristInput.Click = true;
                    yield return null;
                    yield return null;
                    Assert.That(hud.Root.ClassListContains("journal-dark"), Is.EqualTo(useDark));
                    Assert.That(hud.GetComponent<Collider>().enabled, Is.True);
                    Assert.That(hud.Root.Q<Label>("bv-pin").text, Is.Not.Empty);
                    Assert.That(hud.Root.Q("bv-vitals").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                    Assert.That(hud.Root.Q<Label>("bv-value-0").text, Is.Not.Empty);
                    VisualElement slot = hud.Root.Q("bv-hotbar-slot-0");
                    Label tip = hud.Root.Q<Label>("bv-slot-name");
                    Assert.That(tip.text, Is.Empty);
                    Assert.That(slot.ClassListContains("hb-slot--selected"), Is.True);
                    Vector2 rest = PanelLayout.In(hud.Root, slot).center;
                    var mining = Find<MiningProgressController>();
                    Assert.That(mining.GetComponent<Collider>(), Is.Null);
                    Assert.That(mining.IsShowingTarget, Is.False, "No aim must leave the view clear.");
                    Assert.That(Find<LeftTargetLabelController>().GetComponent<Collider>(), Is.Null);
                    CapturePanel(theme + "-Wrist", hud);
                    PlayModePreview.FromEye(theme + "-Wrist-Eye", Camera.main.transform);

                    Dispatch(slot, PointerEnterEvent.GetPooled());
                    Assert.That(tip.text, Is.EqualTo(ItemRegistry.Default.Get(ItemId.FlintPickaxe).Name));
                    yield return null;
                    Assert.That(Vector2.Distance(PanelLayout.In(hud.Root, slot).center, rest), Is.LessThan(0.25f));
                    Assert.That(hud.GetComponent<UIDocument>().pivotReferenceSize, Is.EqualTo(PivotReferenceSize.Layout));
                    var bounds = PanelLayout.In(hud.Root, tip);
                    Assert.That(bounds.height, Is.GreaterThan(0));
                    Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(PanelLayout.In(hud.Root, hud.Root.Q("bv-tiles")).yMax));
                    Assert.That(bounds.yMax, Is.LessThanOrEqualTo(PanelLayout.In(hud.Root, slot).yMin));
                    CapturePanel(theme + "-Hover", hud);
                    var secondSlot = hud.Root.Q("bv-hotbar-slot-1");
                    Dispatch(secondSlot, PointerEnterEvent.GetPooled(), 2);
                    Assert.That(tip.text, Is.EqualTo(ItemRegistry.Default.Get(ItemId.FlintSpade).Name));
                    Dispatch(secondSlot, PointerCancelEvent.GetPooled(), 2);
                    Assert.That(tip.text, Is.EqualTo(ItemRegistry.Default.Get(ItemId.FlintPickaxe).Name),
                        "Cancelling a second ray lost the first ray's live hover.");
                    Dispatch(secondSlot, PointerEnterEvent.GetPooled(), 2);
                    Dispatch(secondSlot, PointerLeaveEvent.GetPooled(), 2);
                    Assert.That(tip.text, Is.EqualTo(ItemRegistry.Default.Get(ItemId.FlintPickaxe).Name));
                    Assert.That(mining.Root.Q("bv-target").style.display.value, Is.EqualTo(DisplayStyle.None));
                    Dispatch(slot, PointerLeaveEvent.GetPooled());
                    Assert.That(tip.text, Is.Empty);
                    Assert.That(slot.ClassListContains("hb-slot--selected"), Is.True);
                    slot.Focus();
                    yield return null;
                    Assert.That(tip.text, Is.Not.Empty);
                    slot.Blur();
                    yield return null;
                    Assert.That(tip.text, Is.Empty);
                    Dispatch(slot, PointerEnterEvent.GetPooled());
                    menu.OpenInventoryScreen();
                    yield return null;
                    yield return null;
                    Assert.That(hud.GetComponent<Collider>().enabled, Is.False);
                    Assert.That(tip.text, Is.Empty);
                    Assert.That(bag.Root.ClassListContains("journal-dark"), Is.EqualTo(useDark));
                    Assert.That(bag.Root.Q<Label>("bv-slot-name").text, Is.Empty);
                    var idleRim = bag.Root.Q("bv-slot-5").resolvedStyle.borderTopColor;
                    Assert.That(bag.Root.Q("bv-slot-6").resolvedStyle.borderTopColor, Is.EqualTo(idleRim),
                        "The belt retained the closed menu's ray highlight.");
                    var wear = bag.Root.Q<Label>("bv-item-count");
                    Assert.That(wear.text, Is.EqualTo("Durability 90 / 90"));
                Assert.That(PanelLayout.In(bag.Root, wear).Overlaps(PanelLayout.In(bag.Root, bag.Root.Q("bv-drop"))), Is.False);
                VerifyPackGrid(bag.Root, "bv-slot-");
                    CapturePanel(theme + "-Inventory", bag);
                    bag.ClickSlot(Inventory.DefaultHotbarSlotCount + 4); // Branchwood Log, four pieces
                    foreach (bool split in new[] { true, false })
                    {
                        if (split) bag.BeginSplit();
                        else bag.BeginDrop();
                        yield return null;
                        yield return null;
                        var itemLabel = bag.Root.Q<Label>("bv-item-name");
                        var minus = bag.Root.Q<Button>("bv-less");
                        Assert.That(bag.Root.Q("bv-slot-1").ClassListContains("hs-button--selected"), Is.False,
                            "A backpack selection must clear the belt selection ring.");
                        Assert.That(itemLabel.text, Does.Contain(ItemRegistry.Default.Get(ItemId.BranchwoodLog).Name));
                        Assert.That(PanelLayout.In(bag.Root, itemLabel).Overlaps(PanelLayout.In(bag.Root, minus)), Is.False);
                        if (split) Assert.That(bag.Root.Q<Button>("bv-confirm-transfer").text, Is.EqualTo("Split 2"));
                        CapturePanel(theme + (split ? "-Split" : "-Drop"), bag);
                        bag.CancelTransfer();
                    }
                bag.ClickSlot(Inventory.DefaultHotbarSlotCount);
                    var source = bag.Root.Q("bv-pack-slot-1");
                    Dispatch(source, PointerEnterEvent.GetPooled());
                Assert.That(bag.Root.Q<Label>("bv-slot-name").text, Does.StartWith(ItemRegistry.Default.Get(ItemId.StoutPole).Name));
                Assert.That(bag.Root.Q<Label>("bv-slot-name").text, Does.Contain("Select"));
                    yield return null;
                CapturePanel(theme + "-PackSelect", bag);
                    Dispatch(source, PointerLeaveEvent.GetPooled());
                    var belt = bag.Root.Q("bv-slot-6");
                    Dispatch(belt, PointerEnterEvent.GetPooled());
                    yield return null;
                    Assert.That(belt.resolvedStyle.borderTopColor, Is.Not.EqualTo(idleRim),
                        "A ray over an unselected slot should show its focus ring.");
                    var nameBounds = PanelLayout.In(bag.Root, bag.Root.Q("bv-slot-name"));
                    Assert.That(nameBounds.width, Is.GreaterThan(0f));
                    Assert.That(nameBounds.Overlaps(PanelLayout.In(bag.Root, bag.Root.Q("bv-hotbar-label"))), Is.False);
                    Assert.That(nameBounds.Overlaps(PanelLayout.In(bag.Root, bag.Root.Q("bv-tab-craft"))), Is.False);
                    Dispatch(belt, PointerCancelEvent.GetPooled());
                    yield return null;
                    Assert.That(bag.Root.Q<Label>("bv-slot-name").text, Is.Empty);
                    Assert.That(belt.resolvedStyle.borderTopColor, Is.EqualTo(idleRim),
                        "Cancel must clear the ring along with the slot name.");
                    Dispatch(belt, PointerEnterEvent.GetPooled());
                    menu.CloseInventoryScreen();
                    Assert.That(bag.Root.Q<Label>("bv-slot-name").text, Is.Empty);

                    SeedSlots(sync.SharedCrateInventory);
                    menu.Router.PushScreen(new ScreenRoute(MenuActions.StationCrateScreen));
                    yield return null;
                    yield return null;
                    var crate = Find<CrateScreenController>();
                    Assert.That(crate.IsVisible, Is.True);
                    CapturePanel(theme + "-Crate", crate);
                    menu.CloseStationCrateScreen();
                    menu.OpenCraftingScreen();
                crafting.Filter(null, false);
                for (int frame = 0; frame < 12 && crafting.Root.Q("bv-pin-" + ItemId.Glowwick.Value) == null; ++frame)
                    yield return null;
                    yield return null;
                    yield return null;
                    Assert.That(crafting.Root.ClassListContains("journal-dark"), Is.EqualTo(useDark));
                Assert.That(crafting.Root.Q<Button>("bv-pin-" + ItemId.Glowwick.Value).text, Is.EqualTo("Unpin"));
                Assert.That(crafting.Root.Q("bv-recipe-" + ItemId.Glowwick.Value).Query<Label>().ToList()
                    .Any(label => label.text.Contains(ItemRegistry.Default.Get(ItemId.Glowwick).Name)), Is.True);
                    CapturePanel(theme + "-Crafting", crafting);
                    menu.CloseCraftingScreen();
                    menu.OnMenuPressed();
                    yield return null;
                    yield return null;
                    var pause = Find<PauseScreenController>();
                    Assert.That(pause.IsVisible, Is.True);
                    CapturePanel(theme + "-Pause", pause);
                    menu.DispatchAction(MenuActions.PauseSettings);
                    yield return null;
                    yield return null;
                    var options = Find<ComfortSettingsScreenController>();
                    Assert.That(options.IsVisible, Is.True);
                    Assert.That(options.Root.Q<Label>("bv-value-dark").text, Is.EqualTo(useDark ? "On" : "Off"));
                    CapturePanel(theme + "-Play", options);
                    AssertComfortChoices(options.Root.Q("bv-preferences-play"));
                    var mode = options.Root.Q<Button>("bv-setting-dark");
                    Dispatch(mode, ClickEvent.GetPooled());
                    yield return null;
                    Assert.That(comfort.DarkJournal, Is.EqualTo(!useDark));
                    Assert.That(options.Root.ClassListContains("journal-dark"), Is.EqualTo(!useDark));
                    Dispatch(mode, ClickEvent.GetPooled());
                    yield return null;
                    Assert.That(comfort.DarkJournal, Is.EqualTo(useDark));
                    Dispatch(options.Root.Q<Button>("bv-setting-sound"), ClickEvent.GetPooled());
                    yield return null;
                    yield return null;
                    AssertComfortChoices(options.Root.Q("bv-preferences-sound"));
                    CapturePanel(theme + "-Sound", options);
                    foreach (var label in options.Root.Query<TextElement>().ToList())
                        Assert.That(label.text ?? string.Empty, Does.Not.StartWith("ui."), label.name);
                    Assert.That(options.Root.Q("bv-arrange"), Is.Null);
                }

                menu.EnterGameplay();
                foreach (float next in new[] { 0.85f, 1f, 1.35f })
                {
                    comfort.UiScale = next;
                    if (hud.IsWristMenuOpen)
                    {
                        wristInput.Click = true;
                        yield return null;
                    }
                    wristInput.Click = true;
                    yield return null;
                    yield return null;
                    Assert.That(hud.IsWristMenuOpen, Is.True);
                    Assert.That(hud.transform.localScale.x, Is.EqualTo(.1f * next).Within(.0002f));
                    for (int i = 0; i < 10; i++)
                    {
                        var tile = hud.Root.Q("bv-hotbar-slot-" + i);
                        Assert.That(tile.resolvedStyle.width, Is.GreaterThanOrEqualTo(64));
                        Assert.That(tile.resolvedStyle.height, Is.GreaterThanOrEqualTo(64));
                        Assert.That(PanelLayout.In(hud.Root, tile).yMax, Is.LessThanOrEqualTo(hud.Root.contentRect.yMax + 1f));
                    }
                    foreach (ItemId output in new[] { ItemId.WorkPlank, ItemId.Glowwick, ItemId.BellowsForge })
                    {
                        sync.RecipePin.Pin(output);
                        yield return null;
                        Assert.That(hud.Root.Q<Label>("bv-pin").text, Is.Not.Empty);
                    }
                    CapturePanel("Wrist-" + Mathf.RoundToInt(next * 100f), hud);
                }

                sync.RecipePin.Clear();
                sync.LocalInventory.SetSlot(5, new ItemStack(ItemId.WorkPlank, 4));
                sync.RecipePin.Pin(ItemId.BuildTable);
                sync.RecipePin.Pin(ItemId.StorageCrate);
                yield return null;
                var show = hud.Root.Q<Button>("bv-pins-show");
                Assert.That(show.text, Is.EqualTo("Pins (2)"));
                Assert.That(hud.Root.Q<Label>("bv-pin").text, Does.Contain("16 "));
                Dispatch(show, NavigationSubmitEvent.GetPooled());
                var list = hud.Root.Q<ListView>("bv-pins-list");
                for (int i = 0; i < 8 && list.resolvedStyle.height < 1f; ++i) yield return null;
                Assert.That(list.resolvedStyle.height, Is.GreaterThan(0));
                list.ScrollToItem(-1);
                yield return null;
                yield return null;
                CapturePanel("Wrist-Pins", hud);
                var remove = list.Q<Button>("bv-unpin-" + ItemId.StorageCrate.Value);
                Assert.That(remove, Is.Not.Null);
                Dispatch(remove, NavigationSubmitEvent.GetPooled());
                yield return null;
                Assert.That(sync.RecipePin.Outputs, Is.EqualTo(new[] { ItemId.BuildTable }));
                Assert.That(show.text, Is.EqualTo("Pins (1)"));
            }
            finally
            {
                comfort.UiScale = scale;
                comfort.DarkJournal = dark;
                if (prefs != null)
                    prefs.enabled = persist;
                sync.RecipePin.Clear();
                menu.ShowTitleScreen();
            }
        }

        // A56-53: neighbouring tabs, one of them selected, and Close at the far right.
        static void AssertTabRow(VisualElement root, string close)
        {
            var row = root.Q<ToggleButtonGroup>("bv-pack-tabs");
            var tabs = row.Query<Button>().ToList();
            Assert.That(tabs, Has.Count.GreaterThan(1));
            Assert.That(tabs.Count(tab => tab.ClassListContains("hs-button--selected")), Is.EqualTo(1));
            for (int i = 1; i < tabs.Count; i++)
                Assert.That(PanelLayout.In(root, tabs[i]).xMin - PanelLayout.In(root, tabs[i - 1]).xMax, Is.InRange(-1f, 20f), tabs[i].name);
            var end = PanelLayout.In(root, root.Q<Button>(close));
            Assert.That(end.xMin, Is.GreaterThan(PanelLayout.In(root, tabs[^1]).xMax));
            Assert.That(end.xMax, Is.GreaterThan(root.layout.width * .9f), close);
        }

        // A56-38: the drops themselves, not only their sound.
        [UnityTest]
        public IEnumerator RainKeepsFallingWhileThePackOpensAndCloses()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var world = Find<CreativeWorldManager>();
            // The world behind the title has no weather, so start one.
            menu.ShowTitleScreen();
            menu.DispatchAction(MenuActions.TitleNewWorld);
            yield return null;
            var root = Find<NewWorldScreenController>().Root;
            root.Q<TextField>("bv-name-field").value = "Rain and pack";
            root.Q<TextField>("bv-seed-field").value = "2718";
            menu.DispatchAction(MenuActions.NewWorldCreate);
            double deadline = Time.realtimeSinceStartupAsDouble + 60d;
            while ((!BlockiverseRuntimeState.AllowWorldInput || BlockiverseRuntimeState.InTitleWorld) &&
                   Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            Assert.That(BlockiverseRuntimeState.InTitleWorld, Is.False);
            BlockiverseWeatherVolume sky = null;
            for (int half = 0; half < 20; half++)
            {
                // The world moves on to its own weather, so hold the rain.
                world.SetWeather(Blockiverse.WorldGen.WeatherState.HeavyRain);
                yield return new WaitForSeconds(.5f);
                sky = Find<BlockiverseWeatherVolume>();
                if (half > 8 && sky != null && sky.CurrentEmissionRate > 0) break;
            }
            Assert.That(sky, Is.Not.Null);
            var drops = sky.GetComponentsInChildren<ParticleSystem>().OrderByDescending(system => system.particleCount).First();
            int before = drops.particleCount;
            Assert.That(before, Is.GreaterThan(20), "Fixture precondition: it is raining here.");
            for (int turn = 0; turn < 4; turn++)
            {
                menu.OnMenuPressed();
                if (turn % 2 == 0) menu.DispatchAction(MenuActions.MenuPack);
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.EqualTo(turn % 2 == 1));
                for (int frame = 0; frame < 30; frame++)
                {
                    yield return null;
                    Assert.That(sky.CurrentEmissionRate, Is.GreaterThan(0));
                    Assert.That(drops.particleCount, Is.GreaterThan(before / 2), $"Dry sky, turn {turn} frame {frame}.");
                }
            }
        }

        [UnityTest]
        public IEnumerator PackTabsPreservePlacementAndSharedNeverBecomesTheDefault()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var sync = Find<MultiplayerSurvivalSync>();
            Find<CreativeWorldManager>().SetGameMode(WorldGameMode.Survival);
            sync.AcceptWorldMode();
            menu.EnterGameplay();
            menu.OnMenuPressed();
            menu.DispatchAction(MenuActions.MenuPack);
            yield return null;
            var items = Find<InventoryScreenController>();
            var craft = Find<CraftingScreenController>();
            var shared = Find<CrateScreenController>();
            Assert.That(items.IsVisible && items.AcceptsInput, Is.True);
            AssertTabRow(items.Root, "bv-close");
            Assert.That(items.Root.Q("bv-move"), Is.Null);
            var packTitle = items.Root.Q<Label>(className: "pack-title");
            var at = items.transform.position;
            var size = items.Root.layout.size;
            Rect tabs = PanelLayout.In(items.Root, items.Root.Q<Button>("bv-tab-craft"));
            void SameFrame(VisualElement root)
            {
                var heading = root.Q<Label>(className: "pack-title");
                Assert.That(heading.text, Is.EqualTo("Pack"));
                Assert.That(heading.resolvedStyle.fontSize, Is.EqualTo(packTitle.resolvedStyle.fontSize));
                Assert.That(heading.resolvedStyle.color, Is.EqualTo(packTitle.resolvedStyle.color));
                Assert.That(PanelLayout.In(root, heading).xMax, Is.LessThan(PanelLayout.In(root, root.Q("bv-tab-items")).xMin));
                Assert.That(root.layout.size, Is.EqualTo(size));
                Assert.That(Vector2.Distance(PanelLayout.In(root, root.Q<Button>("bv-tab-craft")).position,
                    tabs.position), Is.LessThan(.5f));
            }
            Dispatch(items.Root.Q<Button>("bv-tab-craft"), NavigationSubmitEvent.GetPooled());
            yield return null;
            Assert.That(craft.IsVisible && craft.AcceptsInput, Is.True);
            Assert.That(craft.transform.position, Is.EqualTo(at));
            SameFrame(craft.Root);
            AssertTabRow(craft.Root, "bv-crafting-close");
            sync.RecipePin.Clear();
            craft.Filter(CraftingStation.MendBench, true);
            yield return null;
            Assert.That(craft.Root.Q("bv-craft-help").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Dispatch(craft.Root.Q<Button>("bv-show-all"), NavigationSubmitEvent.GetPooled());
            yield return null;
            yield return null;
            Assert.That(craft.VisibleRecipes, Has.Count.EqualTo(CraftingRecipeBook.Default.All.Count));
            Assert.That(craft.Root.Q("bv-craft-help").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            var scroller = craft.Root.Q<ListView>("bv-recipes").Q<ScrollView>().verticalScroller;
            scroller.value = 170;
            yield return null;
            yield return null;
            float reading = scroller.value;
            Assert.That(reading, Is.GreaterThan(100));
            Dispatch(craft.Root.Q<Button>("bv-tab-shared"), NavigationSubmitEvent.GetPooled());
            yield return null;
            Assert.That(shared.IsVisible && shared.AcceptsInput, Is.True);
            Assert.That(shared.transform.position, Is.EqualTo(at));
            SameFrame(shared.Root);
            AssertTabRow(shared.Root, "bv-close");
            Dispatch(shared.Root.Q<Button>("bv-tab-craft"), NavigationSubmitEvent.GetPooled());
            yield return null;
            yield return null;
            Assert.That(craft.Root.Q("bv-tab-craft").ClassListContains("hs-button--selected"), Is.True);
            Assert.That(craft.VisibleRecipes, Has.Count.EqualTo(CraftingRecipeBook.Default.All.Count));
            Assert.That(scroller.value, Is.EqualTo(reading).Within(1));
            Dispatch(craft.Root.Q<Button>("bv-tab-shared"), NavigationSubmitEvent.GetPooled());
            yield return null;
            Assert.That(menu.Router.ScreenDepth, Is.EqualTo(2));
            menu.OnMenuPressed();
            Assert.That(menu.Router.AllowWorldInput, Is.True);
            menu.OnMenuPressed();
            menu.DispatchAction(MenuActions.MenuPack);
            Assert.That(items.IsVisible && !shared.IsVisible, Is.True);
            menu.ShowTitleScreen();
        }

        [UnityTest]
        public IEnumerator MarkedGroupsMoveTheInputPlaneWithTheirLayout()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var wrist = Find<HotbarStripController>();
            var box = wrist.GetComponent<BoxCollider>();
            var input = new TestWrists { OneController = true };
            wrist.ConfigureWrist(Camera.main.transform, Find<BlockiverseComfortSettings>(), input);
            menu.EnterGameplay();
            yield return null;
            input.Click = true;
            yield return null;
            yield return null;
            Assert.That(wrist.IsWristMenuOpen && box.enabled, Is.True);
            var groups = wrist.Root.Query<VisualElement>(className: "bv-input-surface").ToList();
            Assert.That(groups.Count, Is.GreaterThan(1));
            var originalSize = box.size;
            var originalCenter = box.center;
            var head = Camera.main.transform;
            var through = new Ray(head.position, box.transform.TransformPoint(box.center) - head.position);
            input.Aim = through;
            input.Working = true;
            yield return null;
            yield return null;
            Assert.That(input.RightReady, Is.False, "Starting work must release the panel.");
            input.Working = false;
            yield return null;
            yield return null;
            Assert.That(input.RightReady, Is.True,
                "The first free sample must target the visible panel without a detour off its edge.");
            var status = wrist.Root.Q("bv-status-band");
            var at = status.worldTransform.MultiplyPoint3x4(status.contentRect.center);
            input.Aim = new Ray(head.position, wrist.transform.TransformPoint(at) - head.position);
            yield return null;
            yield return null;
            Assert.That(input.RightReady, Is.True, "The passive band cannot disarm the eligible hand.");
            input.Aim = through;
            yield return null;
            yield return null;
            Assert.That(input.RightReady, Is.True, "Deliberately entering a control after clearing it must work.");

            foreach (var group in groups) group.style.display = DisplayStyle.None;
            yield return null;
            yield return null;
            Assert.That(box.enabled || input.RightReady, Is.False,
                "When every group is hidden no invisible plane may catch a ray.");

            var first = groups[0];
            first.style.display = DisplayStyle.Flex;
            first.style.width = 370;
            first.style.marginLeft = 20;
            yield return null;
            yield return null;
            Assert.That(box.enabled, Is.True);
            Assert.That(box.size.x, Is.EqualTo(3.7f).Within(.015f));
            Assert.That(box.size.y, Is.LessThan(originalSize.y));
            var before = box.center.x;
            first.style.marginLeft = 42;
            yield return null;
            yield return null;
            Assert.That(box.center.x - before, Is.EqualTo(.22f).Within(.015f));

            first.style.marginLeft = first.style.width = StyleKeyword.Null;
            foreach (var group in groups) group.style.display = StyleKeyword.Null;
            yield return null;
            yield return null;
            Assert.That(Vector3.Distance(originalSize, box.size), Is.LessThan(.015f));
            Assert.That(Vector3.Distance(originalCenter, box.center), Is.LessThan(.015f));
            menu.ShowTitleScreen();
            Assert.That(box.enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator EitherTurnStickCanLaunchWithoutWearingAPanel()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var wrist = Find<HotbarStripController>();
            var collider = wrist.GetComponent<BoxCollider>();
            var head = Camera.main.transform;
            var input = new TestWrists { OneController = true };
            wrist.ConfigureWrist(head, Find<BlockiverseComfortSettings>(), input);
            foreach (var side in new[] { BlockiverseControllerRole.Left, BlockiverseControllerRole.Right })
            {
                input.TurnHand = side;
                menu.EnterGameplay();
                yield return null;
                Assert.That(collider.enabled, Is.False);
                input.Click = true;
                yield return null;
                yield return null;
                Assert.That(wrist.IsWristMenuOpen, Is.True);
                Assert.That(collider.enabled, Is.True);
                Assert.That(Vector3.Distance(wrist.transform.position, head.position), Is.EqualTo(1f).Within(.005f));
                Assert.That(input.LeftReady, Is.EqualTo(side == BlockiverseControllerRole.Left));
                Assert.That(input.RightReady, Is.EqualTo(side == BlockiverseControllerRole.Right));
                var pose = wrist.transform.position;
                yield return null;
                Assert.That(wrist.transform.position, Is.EqualTo(pose));
                input.WristUnavailable = true;
                yield return null;
                Assert.That(wrist.IsWristMenuOpen || collider.enabled || input.LeftReady || input.RightReady, Is.False);
                input.WristUnavailable = false;
            }
            Assert.That(input.Ticks, Is.EqualTo(2));
            menu.ShowTitleScreen();
        }

        [UnityTest]
        public IEnumerator ShelterAndMusicFollowTheXrRigEvenWhenASpectatorIsMain()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var manager = Find<CreativeWorldManager>();
            var rig = Find<BlockiverseInputRig>();
            var origin = rig.GetComponent<Unity.XR.CoreUtils.XROrigin>();
            var weather = rig.GetComponent<WeatherFeedbackController>();
            var music = rig.GetComponent<BlockiverseMusicController>();
            var spectator = new GameObject("Spectator outside the cave");
            string cameraTag = origin.Camera.tag;
            bool movement = rig.CharacterController.enabled;
            try
            {
                menu.ShowTitleScreen();
                menu.DispatchAction(MenuActions.TitleNewWorld);
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.NewWorldScreen), Is.True);
                var root = Find<NewWorldScreenController>().Root;
                root.Q<TextField>("bv-name-field").value = "Cave camera";
                root.Q<TextField>("bv-seed-field").value = "101652131";
                menu.DispatchAction(MenuActions.NewWorldCreate);
                double deadline = Time.realtimeSinceStartupAsDouble + 60d;
                while ((!BlockiverseRuntimeState.AllowWorldInput || rig.LocomotionSuppressed) &&
                       Time.realtimeSinceStartupAsDouble < deadline)
                    yield return null;
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
                Assert.That(BlockiverseRuntimeState.InTitleWorld, Is.False);
                var comfortTransition = rig.GetComponent<BlockiverseComfortTransition>();
                while (comfortTransition != null && comfortTransition.IsTransitioning &&
                       Time.realtimeSinceStartupAsDouble < deadline)
                    yield return null;
                rig.CharacterController.enabled = false;
                int y = manager.World.Bounds.Height - 10;
                origin.MoveCameraToWorldLocation(new Vector3(8.5f, y + .5f, 8.5f));
                BlockiverseRigPlacement.NotifyRelocation(rig.transform);
                origin.Camera.tag = "Untagged";
                spectator.transform.position = new Vector3(13.5f, y + .5f, 8.5f);
                spectator.tag = "MainCamera";
                var camera = spectator.AddComponent<Camera>();
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.cullingMask = 0;

                for (int i = 2; i <= 4; i++)
                    manager.World.SetBlock(new BlockPosition(8, y + i, 8), BlockRegistry.Graystone);
                yield return new WaitForSeconds(1.25f);
                Assert.That(Camera.main, Is.SameAs(camera));
                Assert.That(WeatherExposure.Sample(manager.World, new BlockPosition(13, y, 8)).IsOpen, Is.True);
                Assert.That(WeatherExposure.Sample(manager.World, CreativeInteractionController.ToBlockPosition(
                    origin.Camera.transform.position)).IsCave, Is.True, $"Expected cave at 8.5 {y + .5f} 8.5. Actual {origin.Camera.transform.position}.");
                Assert.That((weather.Exposure.IsCave, music.CurrentContext),
                    Is.EqualTo((true, BlockiverseMusicContext.Cave)));

                origin.MoveCameraToWorldLocation(spectator.transform.position);
                spectator.transform.position = new Vector3(8.5f, y + .5f, 8.5f);
                yield return new WaitForSeconds(1.25f);
                Assert.That(weather.Exposure.IsOpen, Is.True);
                Assert.That(music.CurrentContext, Is.EqualTo(BlockiverseMusicContext.Day).Or.EqualTo(BlockiverseMusicContext.Night));
            }
            finally
            {
                spectator.tag = "Untagged";
                Object.Destroy(spectator);
                origin.Camera.tag = cameraTag;
                rig.CharacterController.enabled = movement;
                menu.ShowTitleScreen();
            }
        }

        [UnityTest]
        public IEnumerator FacingAMirrorUsesTheBoundHeadAndDoesNotCreateAnUntargetedLabel()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var manager = Find<CreativeWorldManager>();
            var mining = Find<MiningProgressController>();
            var comfort = Find<BlockiverseComfortSettings>();
            var prefs = Find<BlockiverseSettingsPersistence>();
            bool persist = prefs != null && prefs.enabled;
            float scale = comfort.UiScale;
            var rig = Find<BlockiverseInputRig>();
            var origin = rig.GetComponent<Unity.XR.CoreUtils.XROrigin>();
            Camera head = origin.Camera;
            string headTag = head.tag;
            var viewer = new GameObject("Unrelated spectator");
            bool movement = rig.CharacterController.enabled;
            if (prefs != null)
                prefs.enabled = false;
            try
            {
                comfort.UiScale = 1f;
                menu.EnterGameplay();
                yield return null;
                Assert.That(mining.IsVisible, Is.True);

                // Look at an unobstructed face high above the generated terrain.
                var pane = new BlockPosition(8, manager.World.Bounds.Height - 4, 10);
                // A spectator can own the MainCamera tag. The mirror must still follow the XR eyes.
                rig.CharacterController.enabled = false;
                origin.MatchOriginUpCameraForward(Vector3.up, Vector3.forward);
                origin.MoveCameraToWorldLocation(new Vector3(8.5f, pane.Y + .5f, 8.5f));
                BlockiverseRigPlacement.NotifyRelocation(rig.transform);
                viewer.transform.SetPositionAndRotation(head.transform.position, Quaternion.Euler(0f, 180f, 0f));
                head.tag = "Untagged";
                viewer.tag = "MainCamera";
                var camera = viewer.AddComponent<Camera>();
                camera.cullingMask = 0;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                manager.World.SetBlock(pane, BlockRegistry.MirrorPane);
                yield return null;
                yield return null;
                var mirrors = Find<BlockiverseMirrorSurfaceManager>();
                Assert.That(Camera.main, Is.SameAs(camera));
                Assert.That(mirrors.HasActiveMirror, Is.True, "The bound XR viewer faces the pane. The spectator faces away.");
                Assert.That(mining.IsShowingTarget, Is.False);
                Assert.That(mining.GetComponent<Collider>(), Is.Null);
                comfort.UiScale = 1.35f;
                yield return null;
                Assert.That(mining.IsShowingTarget, Is.False);
                manager.World.SetBlock(pane, BlockRegistry.Air);
                comfort.UiScale = 1f;
                yield return null;
                yield return null;
                Assert.That(mirrors.HasActiveMirror, Is.False);
                Assert.That(mining.IsShowingTarget, Is.False);
            }
            finally
            {
                viewer.tag = "Untagged";
                Object.Destroy(viewer);
                head.tag = headTag;
                rig.CharacterController.enabled = movement;
                comfort.UiScale = scale;
                if (prefs != null)
                    prefs.enabled = persist;
                menu.ShowTitleScreen();
            }
        }

        [UnityTest]
        public IEnumerator BootUsesTheControllerRayMaskAndPreservesUnneededBandages()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            Assert.That(Find<PanelInputConfiguration>().interactionLayers.value,
                Is.EqualTo(BlockiverseProject.PanelLayerMask));
            Find<BlockiverseMenuController>().EnterGameplay();
            Find<CreativeWorldManager>().SetGameMode(WorldGameMode.Survival);
            var sync = Find<MultiplayerSurvivalSync>();
            sync.AcceptWorldMode();
            var runtime = Find<SurvivalVitalsRuntime>();
            runtime.ResetVitalsToFull();
            var supplies = new Inventory(ItemRegistry.Default);
            supplies.SetSlot(2, new ItemStack(ItemId.FieldBandage, 2));
            sync.RestoreLocalInventory(supplies, 2);

            var full = sync.TrySubmitUseConsumable(out bool sent);
            Assert.That(sent, Is.False);
            Assert.That(full.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.NoConsumableBenefit));
            Assert.That(sync.LocalInventory.GetSlot(2).Count, Is.EqualTo(2));
            SavedPlayerState injured = runtime.BuildPlayerSaveState();
            injured.Health = 85;
            runtime.RestorePlayerSaveState(injured);
            Assert.That(sync.TrySubmitUseConsumable(out _).Accepted, Is.True);
            Assert.That(runtime.HealthView.CurrentHealth, Is.EqualTo(100));
            Assert.That(sync.TrySubmitUseConsumable(out _).Accepted, Is.False);
            Assert.That(sync.LocalInventory.GetSlot(2).Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator HandcraftReceiptsStayWithTheWorldThatProducedThem()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var sync = Find<MultiplayerSurvivalSync>();
            var journal = Find<CraftingScreenController>();
            try
            {
                menu.EnterGameplay();
                Find<CreativeWorldManager>().SetGameMode(WorldGameMode.Survival);
                sync.AcceptWorldMode();
                var supplies = new Inventory(ItemRegistry.Default);
                supplies.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));
                sync.RestoreLocalInventory(supplies, 0);
                Inventory sharedInstance = sync.LocalInventory;
                menu.OpenCraftingScreen();
                yield return null;
                Assert.That(journal.TryCraftByOutput(ItemId.WorkPlank).Succeeded, Is.True);
                var message = journal.Root.Q<Label>("bv-crafting-status");
                Assert.That(message.ClassListContains("hs-status--confirmed"), Is.True);
                Assert.That(sharedInstance.CountOf(ItemId.WorkPlank), Is.EqualTo(6));
                menu.CloseCraftingScreen();
                sync.ResetForNewWorld();
                Assert.That(sync.LocalInventory, Is.SameAs(sharedInstance));
                Assert.That(sharedInstance.CountOf(ItemId.WorkPlank), Is.Zero);
                menu.OpenCraftingScreen();
                yield return null;
                Assert.That(journal.IsVisible && journal.AcceptsInput, Is.True);
                Assert.That(message.text, Is.Empty, "The new world has not crafted anything.");
                Assert.That(message.ClassListContains("hs-status--confirmed"), Is.False);
                Assert.That(message.style.visibility.value, Is.EqualTo(Visibility.Hidden));
                Assert.That(journal.TryCraftByOutput(ItemId.WorkPlank).Succeeded, Is.False);
                Assert.That(message.ClassListContains("hs-status--refused"), Is.True);
                menu.CloseCraftingScreen();
                menu.OpenCraftingScreen();
                yield return null;
                Assert.That(message.text, Is.Empty);
                Assert.That(message.ClassListContains("hs-status--refused"), Is.False);
            }
            finally
            {
                menu.ShowTitleScreen();
            }
        }

        [UnityTest]
        public IEnumerator PathSurfacesConsumeOnlySuccessfulEditsAndRecoverOnePiece()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var manager = Find<CreativeWorldManager>();
            var sync = Find<MultiplayerSurvivalSync>();
            var head = new GameObject("Path builder");
            try
            {
                menu.EnterGameplay();
                manager.SetGameMode(WorldGameMode.Survival);
                sync.AcceptWorldMode();
                var bag = new Inventory(ItemRegistry.Default);
                var spade = ItemRegistry.Default.CreateItemStack(ItemId.ReedwoodSpade);
                bag.SetSlot(0, spade);
                bag.SetSlot(1, new ItemStack(ItemId.StonePath, 2));
                bag.SetSlot(2, new ItemStack(ItemId.GravelPath, 2));
                sync.RestoreLocalInventory(bag, 0);
                var floor = new BlockPosition(4, manager.World.Bounds.Height - 4, 5);
                var air = floor + new BlockPosition(0, 1, 0);
                manager.World.SetBlock(floor, BlockRegistry.MeadowTurf);
                manager.World.SetBlock(air, BlockRegistry.Air);
                head.transform.position = new Vector3(4, floor.Y + 2, 4);
                sync.ConfigureLocalTrackedHead(head.transform);
                sync.SetSelectedHotbarSlot(0);
                Assert.That(sync.TrySubmitUse(floor, air, out _).Accepted, Is.True);
                Assert.That(BlockState.Surface(manager.World.GetBlockState(floor)), Is.EqualTo(PathSurface.Dirt));
                Assert.That(sync.EquippedItem.Durability, Is.EqualTo(spade.Durability - 1));
                sync.SetSelectedHotbarSlot(1);
                Assert.That(sync.TrySubmitUse(floor, air, out _).Accepted, Is.True);
                Assert.That(sync.TrySubmitUse(floor, air, out _).Accepted, Is.False);
                Assert.That(sync.LocalInventory.CountOf(ItemId.StonePath), Is.EqualTo(1));
                Assert.That(BlockState.Surface(manager.World.GetBlockState(floor)), Is.EqualTo(PathSurface.Stone));
                sync.SetSelectedHotbarSlot(2);
                Assert.That(sync.TrySubmitUse(floor, air, out _).Accepted, Is.True);
                Assert.That(sync.LocalInventory.CountOf(ItemId.StonePath), Is.EqualTo(2));
                Assert.That(sync.LocalInventory.CountOf(ItemId.GravelPath), Is.EqualTo(1));
                Assert.That(BlockState.Surface(manager.World.GetBlockState(floor)), Is.EqualTo(PathSurface.Gravel));
                sync.SetSelectedHotbarSlot(0);
                for (int i = 2; i < sync.LocalInventory.SlotCount; i++)
                    sync.LocalInventory.SetSlot(i, new ItemStack(ItemId.WorkPlank, 1));
                Assert.That(sync.TrySubmitUse(floor, air, out _).FailureReason, Is.EqualTo(SurvivalCommandFailureReason.InventoryFull));
                Assert.That(sync.EquippedItem.Durability, Is.EqualTo(spade.Durability - 1));
                Assert.That(BlockState.Surface(manager.World.GetBlockState(floor)), Is.EqualTo(PathSurface.Gravel));
                sync.LocalInventory.SetSlot(2, ItemStack.Empty);
                Assert.That(sync.TrySubmitUse(floor, air, out _).Accepted, Is.True);
                Assert.That(sync.LocalInventory.CountOf(ItemId.StonePath), Is.EqualTo(2));
                Assert.That(sync.LocalInventory.CountOf(ItemId.GravelPath), Is.EqualTo(1));
                Assert.That(manager.World.GetBlock(floor), Is.EqualTo(BlockRegistry.MeadowTurf));
                Assert.That(BlockState.Surface(manager.World.GetBlockState(floor)), Is.EqualTo(PathSurface.None));
                manager.World.SetBlock(air, BlockRegistry.WorkPlank);
                Assert.That(sync.TrySubmitUse(floor, air, out _).Accepted, Is.False);
                Assert.That(sync.EquippedItem.Durability, Is.EqualTo(spade.Durability - 2));
            }
            finally
            {
                menu.ShowTitleScreen();
                Object.Destroy(head);
            }
        }

        [UnityTest]
        public IEnumerator UseOnAWorkTableFocusesItsRecipesWithoutGrantingPermanentAccess()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var manager = Find<CreativeWorldManager>();
            var sync = Find<MultiplayerSurvivalSync>();
            var journal = Find<CraftingScreenController>();
            var head = new GameObject("Local journal user");
            try
            {
                menu.EnterGameplay();
                manager.SetGameMode(WorldGameMode.Survival);
                sync.AcceptWorldMode();
                var supplies = new Inventory(ItemRegistry.Default);
                supplies.SetSlot(1, new ItemStack(ItemId.WorkPlank, 12));
                supplies.SetSlot(2, new ItemStack(ItemId.StoutPole, 2));
                sync.RestoreLocalInventory(supplies, 0);
                var table = new BlockPosition(4, manager.World.Bounds.Height - 3, 5);
                var adjacent = new BlockPosition(5, table.Y, 5);
                manager.World.SetBlock(table, BlockRegistry.BuildTable);
                head.transform.position = new Vector3(4, table.Y + 1, 15);
                sync.ConfigureLocalTrackedHead(head.transform);
                var tooFar = sync.TrySubmitUse(table, adjacent, out _);
                Assert.That(tooFar.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.OutOfReach));
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
                head.transform.position = new Vector3(4, table.Y + 1, 4);
                sync.SetSelectedHotbarSlot(1);
                Assert.That(sync.UseOpensStorageOrStation(table), Is.True, "The station wins even when holding a block.");
                Assert.That(sync.TrySubmitUse(table, adjacent, out bool sent).Accepted, Is.True);
                Assert.That(sent, Is.False);
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.CraftingScreen), Is.True);
                Assert.That(journal.IsVisible && journal.AcceptsInput && !BlockiverseRuntimeState.AllowWorldInput, Is.True);
                var title = journal.Root.Q<Label>("bv-crafting-title");
                Assert.That(title.text, Is.EqualTo(BlockiverseLocalization.DisplayName(CraftingStation.BuildTable)));
                string id = ItemId.StorageCrate.Value;
                for (int frame = 0; frame < 12 && journal.Root.Q("bv-pin-" + id) == null; ++frame) yield return null;
                Dispatch(journal.Root.Q<Button>("bv-pin-" + id), NavigationSubmitEvent.GetPooled());
                Assert.That(sync.RecipePin.Contains(ItemId.StorageCrate), Is.True);
                manager.World.SetBlock(table, BlockRegistry.Air);
                var stale = sync.TrySubmitCraft(ItemId.StorageCrate, CraftingStation.BuildTable, out _);
                Assert.That(stale.Accepted, Is.False);
                Assert.That(stale.CraftingFailureReason, Is.EqualTo(CraftingFailureReason.MissingStation));
                Assert.That(sync.LocalInventory.CountOf(ItemId.WorkPlank), Is.EqualTo(12));
                yield return new WaitForSecondsRealtime(0.65f);
                Assert.That(title.text, Is.EqualTo("Pack"));
                Assert.That(journal.Root.Q<Button>("bv-craft-" + id).style.display.value, Is.EqualTo(DisplayStyle.None));
                manager.World.SetBlock(table, BlockRegistry.BuildTable);
                yield return new WaitForSecondsRealtime(0.65f);
                var make = journal.Root.Q<Button>("bv-craft-" + id);
                Assert.That(make.enabledSelf, Is.True);
                Dispatch(make, NavigationSubmitEvent.GetPooled());
                yield return null;
                Assert.That(sync.RecipePin.Contains(ItemId.StorageCrate), Is.True);
                Assert.That(sync.LocalInventory.CountOf(ItemId.StorageCrate), Is.EqualTo(1));
                menu.CloseCraftingScreen();
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
            }
            finally
            {
                sync.ConfigureLocalTrackedHead(null);
                Object.Destroy(head);
                menu.ShowTitleScreen();
            }
        }

        [UnityTest]
        public IEnumerator BootEquipsLightsAndTransfersEachLastLightToTheWorld()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var manager = Find<CreativeWorldManager>();
            var presenter = Find<BlockiverseEquippedToolPresenter>();
            var sync = Find<MultiplayerSurvivalSync>();
            var rig = Find<BlockiverseInputRig>();
            var lights = Find<GlowwickLightManager>();
            var hand = presenter.ToolHand;
            var driver = hand.GetComponent<TrackedPoseDriver>();
            var previousTracking = driver.trackingStateInput;
            var device = InputSystem.AddDevice<XRController>();
            InputSystem.SetDeviceUsage(device, "BlockiverseTest");
            var action = new InputAction("Fixture tracking", InputActionType.PassThrough,
                binding: "<XRController>{BlockiverseTest}/trackingState", expectedControlType: "Integer");
            var head = new GameObject("Stationary player by the lantern shelf");
            try
            {
                menu.EnterGameplay();
                manager.SetGameMode(WorldGameMode.Survival);
                sync.AcceptWorldMode();
                // Both the held and the placed lantern require darkness to emit.
                manager.WorldTimeClock.SetNormalizedTime(.75f);
                driver.trackingStateInput = new InputActionProperty(action);
                action.Enable();
                InputSystem.QueueDeltaStateEvent(device.trackingState, 3);
                var supplies = new Inventory(ItemRegistry.Default);
                supplies.SetSlot(0, new ItemStack(ItemId.Glowwick, 1));
                supplies.SetSlot(1, new ItemStack(ItemId.Lantern, 1));
                sync.RestoreLocalInventory(supplies, 0);
                yield return null;
                yield return null;
                Assert.That(rig.CanUseHand(rig.ActingHand), Is.True);
                var wick = hand.transform.Find("glowwick");
                Assert.That(wick, Is.Not.Null);
                Assert.That(Vector3.Dot(wick.up, hand.transform.forward), Is.GreaterThan(.99f));
                Assert.That(sync.EquippedItem.Count, Is.EqualTo(1), "Holding a torch costs nothing.");
                InputSystem.QueueDeltaStateEvent(device.trackingState, 0);
                yield return null;
                yield return null;
                Assert.That(hand.transform.Find("glowwick"), Is.SameAs(wick));
                Assert.That(wick.gameObject.activeSelf, Is.False);
                Assert.That(lights.CarriedLight, Is.Null);
                InputSystem.QueueDeltaStateEvent(device.trackingState, 3);
                yield return null;
                yield return null;
                Assert.That(hand.transform.Find("glowwick"), Is.SameAs(wick));
                Assert.That(wick.gameObject.activeInHierarchy, Is.True);
                sync.SetSelectedHotbarSlot(1);
                yield return null;
                yield return null;
                Assert.That(hand.transform.Find("glowwick"), Is.Null);
                var lantern = hand.transform.Find("lantern");
                Assert.That(lantern, Is.Not.Null);
                var belt = Find<HotbarStripController>().Root;
                Assert.That(belt.Query(className: "hb-slot--selected").ToList().Count, Is.EqualTo(1));
                Assert.That(belt.Q("bv-hotbar-slot-1").ClassListContains("hb-slot--selected"), Is.True);
                Assert.That(Vector3.Dot(lantern.up, Vector3.up), Is.GreaterThan(.99f));
                Assert.That(Vector3.Dot(lantern.forward, hand.transform.right), Is.GreaterThan(.99f),
                    "The lantern handle should turn a quarter turn across the grip.");
                Assert.That(Vector3.Distance(lantern.position + lantern.up * HeldItemGeometry.LanternHandleHeight,
                    hand.transform.position), Is.LessThan(.01f));
                var shelf = new BlockPosition(4, manager.World.Bounds.Height - 5, 5);
                var placed = shelf + new BlockPosition(0, 1, 0);
                manager.World.SetBlock(shelf, BlockRegistry.WorkPlank);
                manager.World.SetBlock(placed, BlockRegistry.Air);
                Assert.That(manager.LanternDaylight(placed), Is.LessThanOrEqualTo(6));
                head.transform.position = new Vector3(4.5f, placed.Y + .6f, 4f);
                sync.ConfigureLocalTrackedHead(head.transform);
                var use = sync.TrySubmitUse(shelf, placed, out bool sent);
                Assert.That(sent, Is.False);
                Assert.That(use.Accepted, Is.True, use.FailureReason.ToString());
                yield return null;
                yield return null;
                Assert.That(manager.World.GetBlock(placed), Is.EqualTo(BlockRegistry.Lantern));
                Assert.That(lights.IsTrackingEmitter(placed), Is.True);
                Assert.That(hand.transform.Find("lantern"), Is.Null);
                Assert.That(sync.EquippedItem.IsEmpty, Is.True);
                Assert.That(lights.CarriedLight, Is.Null);

                // Keep the first lamp lit while transferring the final torch.
                sync.SetSelectedHotbarSlot(0);
                yield return null;
                yield return null;
                Assert.That(belt.Query(className: "hb-slot--selected").ToList().Count, Is.EqualTo(1));
                Assert.That(belt.Q("bv-hotbar-slot-0").ClassListContains("hb-slot--selected"), Is.True);
                Assert.That(hand.transform.Find("glowwick"), Is.Not.Null);
                var secondShelf = shelf + new BlockPosition(1, 0, 0);
                var torchPosition = placed + new BlockPosition(1, 0, 0);
                manager.World.SetBlock(secondShelf, BlockRegistry.WorkPlank);
                manager.World.SetBlock(torchPosition, BlockRegistry.Air);
                head.transform.position = new Vector3(5.5f, torchPosition.Y + .6f, 4f);
                var placeTorch = sync.TrySubmitUse(secondShelf, torchPosition, out bool sentTorch);
                Assert.That(sentTorch, Is.False);
                Assert.That(placeTorch.Accepted, Is.True, placeTorch.FailureReason.ToString());
                yield return null;
                yield return null;
                Assert.That(manager.World.GetBlock(torchPosition), Is.EqualTo(BlockRegistry.Glowwick));
                Assert.That(lights.IsTrackingEmitter(torchPosition), Is.True);
                Assert.That(lights.IsTrackingEmitter(placed), Is.True);
                Assert.That(hand.transform.Find("glowwick"), Is.Null);
                Assert.That(lights.CarriedLight, Is.Null);
                Assert.That(sync.EquippedItem.IsEmpty, Is.True);

                manager.SetGameMode(WorldGameMode.Creative);
                sync.AcceptWorldMode();
                var creative = Find<CreativeHotbar>();
                Assert.That(creative.SelectBlock(BlockRegistry.Glowwick), Is.True);
                yield return null;
                yield return null;
                Assert.That(hand.transform.Find("glowwick"), Is.Not.Null);
                Assert.That(sync.LocalEquippedItemId, Is.EqualTo("glowwick"));
                Assert.That(creative.SelectBlock(BlockRegistry.Lantern), Is.True);
                yield return null;
                yield return null;
                Assert.That(hand.transform.Find("lantern"), Is.Not.Null);
                Assert.That(sync.LocalEquippedItemId, Is.EqualTo("lantern"));
                Assert.That(creative.SelectBlock(BlockRegistry.Graystone), Is.True);
                yield return null;
                yield return null;
                Assert.That(sync.LocalEquippedItemId, Is.Null);
                Assert.That(hand.transform.Find("lantern"), Is.Null);
                manager.SetGameMode(WorldGameMode.Survival);
                sync.AcceptWorldMode();
                Assert.That(sync.EquippedItem.IsEmpty, Is.True, "Creative light must not enter the backpack.");
            }
            finally
            {
                sync.ConfigureLocalTrackedHead(null);
                driver.trackingStateInput = previousTracking;
                action.Dispose();
                InputSystem.RemoveDevice(device);
                Object.Destroy(head);
                menu.ShowTitleScreen();
            }
        }

        [UnityTest]
        public IEnumerator DualPurposeStacksGoOnlyToTheChosenWellAtTheChosenAmount()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var manager = Find<CreativeWorldManager>();
            var sync = Find<MultiplayerSurvivalSync>();
            var panel = Find<StationScreenController>();
            var head = new GameObject("Station user");
            try
            {
                menu.EnterGameplay();
                manager.SetGameMode(WorldGameMode.Survival);
                sync.AcceptWorldMode();
                sync.ConfigureLocalTrackedHead(head.transform);
                int x = 4;
                foreach (var (block, station, item) in new[]
                {
                    (BlockRegistry.ClayKiln, CraftingStation.ClayKiln, ItemId.ResinKnot),
                    (BlockRegistry.BellowsForge, CraftingStation.BellowsForge, ItemId.Embercoal)
                })
                {
                    var at = new BlockPosition(x++, manager.World.Bounds.Height - 3, 5);
                    manager.World.SetBlock(at, block);
                    head.transform.position = new Vector3(at.X + .5f, at.Y + 1, 4);
                    var inventory = new Inventory();
                    inventory.SetSlot(0, new ItemStack(item, 15));
                    inventory.SetSlot(43, new ItemStack(item, 15));
                    sync.RestoreLocalInventory(inventory, 0);
                    Assert.That(sync.TrySubmitUse(at, default, out _).Accepted, Is.True);
                    yield return null;
                    yield return null;
                    var model = sync.GetOrCreateStationModel(at, station);
                    var root = panel.Root;
                    var source = root.Q("bv-pack-slot-34");
                    var fuel = root.Q("bv-station-fuel");
                    var input = root.Q("bv-station-input-1");
                    Assert.That(root.Q("bv-amount-all").ClassListContains("hs-button--selected"), Is.True);
                    Dispatch(source, ClickEvent.GetPooled());
                    Assert.That(model.GetInput(0).IsEmpty && model.Fuel.IsEmpty, Is.True);
                    Assert.That(input.ClassListContains("pack-slot--destination"), Is.True);
                    Assert.That(fuel.ClassListContains("pack-slot--destination"), Is.True);
                    yield return null;
                    CapturePanel("Choice-" + station, panel);
                    Dispatch(root.Q("bv-station-title"), ClickEvent.GetPooled());
                    Assert.That(input.ClassListContains("pack-slot--destination"), Is.False);
                    Dispatch(root.Q("bv-amount-ten"), NavigationSubmitEvent.GetPooled());
                    Dispatch(source, ClickEvent.GetPooled());
                    Dispatch(fuel, ClickEvent.GetPooled());
                    Assert.That(model.Fuel.Count, Is.EqualTo(10));
                    Assert.That(sync.LocalInventory.GetSlot(43).Count, Is.EqualTo(5));
                    Assert.That(sync.EquippedItem.Count, Is.EqualTo(15));
                    Dispatch(root.Q("bv-amount-one"), NavigationSubmitEvent.GetPooled());
                    Dispatch(source, ClickEvent.GetPooled());
                    Dispatch(input, ClickEvent.GetPooled());
                    Assert.That(model.GetInput(0), Is.EqualTo(new ItemStack(item, 1)));
                    Assert.That(sync.LocalInventory.GetSlot(43).Count, Is.EqualTo(4));
                    Dispatch(input, ClickEvent.GetPooled());
                    Dispatch(fuel, ClickEvent.GetPooled());
                    Assert.That(model.GetInput(0).IsEmpty && model.Fuel.IsEmpty, Is.True);
                    Assert.That(sync.LocalInventory.CountOf(item), Is.EqualTo(30));
                    menu.CloseStationCrateScreen();
                    yield return null;
                }
            }
            finally
            {
                menu.ShowTitleScreen();
                sync.ConfigureLocalTrackedHead(null);
                Object.Destroy(head);
            }
        }

        static void VerifyPackGrid(VisualElement root, string belt)
        {
            var first = PanelLayout.In(root, root.Q("bv-pack-slot-1"));
            var next = PanelLayout.In(root, root.Q("bv-pack-slot-2"));
            var last = PanelLayout.In(root, root.Q("bv-pack-slot-34"));
            var beltFirst = PanelLayout.In(root, root.Q(belt + "1"));
            var beltLast = PanelLayout.In(root, root.Q(belt + "10"));
            Assert.That(first.width, Is.EqualTo(84f).Within(1));
            Assert.That(first.height, Is.EqualTo(84f).Within(1));
            Assert.That(next.xMin - first.xMax, Is.EqualTo(12f).Within(1));
            Assert.That(last.yMin - first.yMin, Is.EqualTo(288f).Within(1));
            Assert.That(last.yMax, Is.LessThan(beltFirst.yMin));
            Assert.That(beltLast.xMax, Is.LessThanOrEqualTo(root.layout.width));
            Assert.That(beltLast.yMax, Is.LessThan(root.layout.height));
            Assert.That(beltLast.xMin - beltFirst.xMin, Is.EqualTo(9 * 96f).Within(1));
        }

        [UnityTest]
        public IEnumerator UsingWorldStorageRoutesTheLiveScreenAndReleasesItsModel()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var manager = Find<CreativeWorldManager>();
            var sync = Find<MultiplayerSurvivalSync>();
            var crate = Find<CrateScreenController>();
            var station = Find<StationScreenController>();
            var tracked = new GameObject("Local test player at the storage blocks");
            var comfort = Find<BlockiverseComfortSettings>();
            var prefs = Find<BlockiverseSettingsPersistence>();
            bool persist = prefs != null && prefs.enabled;
            bool original = comfort.DarkJournal;
            if (prefs != null)
                prefs.enabled = false;
            try
            {
                menu.EnterGameplay();
                manager.SetGameMode(WorldGameMode.Survival);
                sync.AcceptWorldMode();
                sync.RestoreLocalInventory(new Inventory(ItemRegistry.Default), 0);
                sync.SetSelectedHotbarSlot(0);
                var target = new BlockPosition(4, manager.World.Bounds.Height - 3, 5);
                var other = new BlockPosition(5, target.Y, 5);
                var closeToBoth = new Vector3(target.X + 1, target.Y + 1, target.Z - 1);
                tracked.transform.position = closeToBoth;
                sync.ConfigureLocalTrackedHead(tracked.transform);
                manager.World.SetBlock(target, BlockRegistry.StorageCrate);
                manager.World.SetBlock(other, BlockRegistry.ClayKiln);
            var cache = new Inventory(ItemRegistry.Default, ContainerInventoryStore.DefaultContainerSlotCount, 0);
                manager.GetOrCreateContainerStore().Set(target, cache);
                var held = new ItemStack(ItemId.ClayLump, 2);
                var last = ItemRegistry.Default.CreateItemStack(ItemId.FlintAxe).WithDurability(2);
                foreach (bool dark in new[] { false, true })
                {
                    comfort.DarkJournal = dark;
                    string theme = dark ? "Dark" : "Light";
                    cache.SetSlot(cache.SlotCount - 1, last);
                    var supplies = new Inventory(ItemRegistry.Default);
                    supplies.SetSlot(43, held);
                    supplies.SetSlot(2, new ItemStack(ItemId.Embercoal, 2));
                    sync.RestoreLocalInventory(supplies, 2);
                    SurvivalCommandResult opened = sync.TrySubmitUse(target, other, out _);
                    Assert.That(opened.Accepted, Is.True,
                        $"{theme} {manager.name} {sync.name} {manager.World.GetBlock(target)} " +
                        $"known={sync.UseOpensStorageOrStation(target)} {opened.CommandKind} {opened.FailureReason} " +
                        $"worlds={Object.FindObjectsByType<CreativeWorldManager>(FindObjectsInactive.Include).Length} " +
                        $"syncs={Object.FindObjectsByType<MultiplayerSurvivalSync>(FindObjectsInactive.Include).Length}");
                    yield return null;
                    yield return null;
                    Assert.That(menu.IsActiveScreen(MenuActions.StationCrateScreen) && crate.IsOpenAt(target), Is.True);
                    Assert.That(crate.IsVisible && crate.AcceptsInput && !BlockiverseRuntimeState.AllowWorldInput, Is.True);
                    Assert.That(crate.Root.Q<Label>("bv-title").text, Is.EqualTo("Move Items"));
                    Assert.That(crate.Root.Q<Label>("bv-take").text, Is.EqualTo(BlockRegistry.Default.Get(BlockRegistry.StorageCrate).Name));
                    Assert.That(crate.Root.Q<Label>("bv-store").text, Is.EqualTo("Backpack"));
                    Assert.That(crate.Root.Q<Label>("bv-belt-heading").text, Is.EqualTo("Belt"));
                    Assert.That(crate.Root.Q<Label>("bv-belt-index").text, Is.EqualTo("Slot 3 selected"));
                    Dispatch(crate.Root.Q("bv-pack-slot-34"), PointerEnterEvent.GetPooled());
                    Assert.That(crate.Root.Q<Label>("bv-slot-name").text, Does.StartWith($"Store {held.Count} × "));
                    Dispatch(crate.Root.Q("bv-pack-slot-34"), PointerLeaveEvent.GetPooled());
                    Assert.That(crate.Root.Q("bv-page-row"), Is.Null);
                    Assert.That(crate.Root.Q("bv-transfer-slot-3").ClassListContains("hs-button--selected"), Is.True);
                    VerifyPackGrid(crate.Root, "bv-transfer-slot-");
                    Dispatch(crate.Root.Q("bv-pack-slot-34"), ClickEvent.GetPooled());
                    Assert.That(sync.LocalInventory.GetSlot(43).IsEmpty, Is.True);
                    Assert.That(cache.GetSlot(0), Is.EqualTo(held));
                    Assert.That(sync.SelectedHotbarSlotIndex, Is.EqualTo(2));
                    Assert.That(sync.EquippedItem.ItemId, Is.EqualTo(ItemId.Embercoal));
                    Assert.That(sync.SharedCrateInventory.GetSlot(0).IsEmpty, Is.True);
                    Dispatch(crate.Root.Q("bv-crate-slot-1"), PointerEnterEvent.GetPooled());
                    Assert.That(crate.Root.Q<Label>("bv-slot-name").text, Does.StartWith($"Take {held.Count} × "));
                    Dispatch(crate.Root.Q("bv-crate-slot-1"), PointerLeaveEvent.GetPooled());
                    yield return null;
                    var lastBox = PanelLayout.In(crate.Root, crate.Root.Q("bv-crate-slot-24"));
                    Assert.That(lastBox.yMax, Is.LessThanOrEqualTo(PanelLayout.In(crate.Root, crate.Root.Q("bv-store")).yMin));
                    Assert.That(crate.Root.Q<ScrollView>("bv-storage-list").verticalScroller.highValue, Is.LessThanOrEqualTo(1f));
                    CapturePanel(theme + "-Storage", crate);
                    Dispatch(crate.Root.Q("bv-crate-slot-24"), ClickEvent.GetPooled());
                    Assert.That(cache.GetSlot(cache.SlotCount - 1).IsEmpty, Is.True);
                    Assert.That(sync.LocalInventory.GetSlot(0), Is.EqualTo(last));
                    Dispatch(crate.Root.Q("bv-close"), ClickEvent.GetPooled());
                    Assert.That(crate.IsOpenAt(target), Is.False);
                    Assert.That(sync.TrySubmitContainerWithdraw(target, 0, held, out _).Accepted, Is.False);
                    Assert.That(cache.GetSlot(0), Is.EqualTo(held));

                    menu.Router.PushScreen(new ScreenRoute(MenuActions.StationCrateScreen));
                    yield return null;
                    Assert.That(crate.Root.Q<Label>("bv-title").text, Is.EqualTo("Pack"));
                    Assert.That(crate.Root.Q<Label>("bv-take").text, Is.EqualTo("Shared Crate"));
                    Assert.That(crate.Root.Q("bv-crate-slot-13").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                    menu.CloseStationCrateScreen();

                    sync.LocalInventory.SetSlot(0, ItemStack.Empty);
                    sync.SetSelectedHotbarSlot(0);
                    Assert.That(sync.TrySubmitUse(target, other, out _).Accepted, Is.True);
                    Dispatch(crate.Root.Q("bv-crate-slot-1"), ClickEvent.GetPooled());
                    Assert.That(sync.EquippedItem, Is.EqualTo(held));
                    menu.CloseStationCrateScreen();
                    Assert.That(sync.TrySubmitUse(other, target, out _).Accepted, Is.True);
                    yield return null;
                    Assert.That(station.IsVisible && station.IsOpenAt(other) && station.AcceptsInput, Is.True);
                    VerifyPackGrid(station.Root, "bv-transfer-slot-");
                    Dispatch(station.Root.Q("bv-transfer-slot-1"), ClickEvent.GetPooled());
                    Assert.That(sync.EquippedItem.IsEmpty, Is.True, "Default amount transfers the whole stack.");
                    Dispatch(station.Root.Q("bv-station-input-1"), ClickEvent.GetPooled());
                    Assert.That(sync.EquippedItem, Is.EqualTo(held));
                    // Identical IDs with distinct contents must respect the pointed input slot.
                    var tagged = new Inventory();
                    tagged.SetSlot(0, new ItemStack(ItemId.ClayLump, 1, ItemId.WorkPlank));
                    tagged.SetSlot(1, new ItemStack(ItemId.ClayLump, 1, ItemId.StoneRubble));
                    sync.RestoreLocalInventory(tagged, 0);
                    Dispatch(station.Root.Q("bv-transfer-slot-2"), ClickEvent.GetPooled());
                    Assert.That(sync.EquippedItem, Is.EqualTo(tagged.GetSlot(0)), "Same item, different stack.");
                    Dispatch(station.Root.Q("bv-transfer-slot-1"), ClickEvent.GetPooled());
                    Dispatch(station.Root.Q("bv-station-input-1"), ClickEvent.GetPooled());
                    Assert.That(sync.LocalInventory.GetSlot(0), Is.EqualTo(tagged.GetSlot(1)));
                    Dispatch(station.Root.Q("bv-station-input-2"), ClickEvent.GetPooled());
                    Assert.That(sync.LocalInventory.GetSlot(1), Is.EqualTo(tagged.GetSlot(0)));
                    SeedSlots(supplies);
                    supplies.SetSlot(0, new ItemStack(ItemId.ClearpaneGlass, 2));
                    supplies.SetSlot(1, new ItemStack(ItemId.PaletinBar, 3));
                    supplies.SetSlot(2, new ItemStack(ItemId.Embercoal, 2));
                    sync.RestoreLocalInventory(supplies, 0);
                    Dispatch(station.Root.Q("bv-amount-one"), NavigationSubmitEvent.GetPooled());
                    Assert.That(station.Root.Q("bv-amount-one").ClassListContains("hs-button--selected"), Is.True);
                    for (int slot = 1; slot <= 3; slot++)
                    {
                        var button = station.Root.Q<Button>("bv-transfer-slot-" + slot);
                        Dispatch(button, PointerEnterEvent.GetPooled());
                        Assert.That(station.Root.Q<Label>("bv-slot-name").text,
                            Does.StartWith(ItemRegistry.Default.Get(supplies.GetSlot(slot - 1).ItemId).Name));
                        Dispatch(button, ClickEvent.GetPooled());
                        Dispatch(button, PointerLeaveEvent.GetPooled());
                        Assert.That(button.ClassListContains("hs-button--selected"), Is.EqualTo(slot == 1));
                        Assert.That(station.Root.Q<Label>("bv-slot-name").text, Is.Empty);
                        Assert.That(sync.SelectedHotbarSlotIndex, Is.Zero);
                        Assert.That(sync.LocalInventory.GetSlot(slot - 1).Count, Is.EqualTo(supplies.GetSlot(slot - 1).Count - 1));
                        if (slot == 2)
                        {
                            Dispatch(station.Root.Q("bv-station-input-2"), ClickEvent.GetPooled());
                            Assert.That(sync.LocalInventory.GetSlot(1).Count, Is.EqualTo(3));
                            Dispatch(button, ClickEvent.GetPooled());
                        }
                    }
                    sync.TickStations(SmeltingModel.TicksPerSecond * 5);
                    yield return null;
                    yield return null;
                    Assert.That(station.Root.Q("bv-station-input-3").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                    Assert.That(station.Root.Q<Button>("bv-station-pin").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                    Dispatch(station.Root.Q("bv-station-pin"), NavigationSubmitEvent.GetPooled());
                    yield return null;
                    yield return null;
                    Assert.That(sync.RecipePin.Contains(ItemId.MirrorPane), Is.True);
                    Assert.That(station.Root.Q("bv-station-progress").style.width.value.value, Is.InRange(40f, 69f));
                    Assert.That(station.Root.Q<Label>("bv-station-progress-label").text, Does.Contain("Smelting"));
                    Assert.That(station.Root.Q<Button>("bv-station-output").enabledSelf, Is.False);
                    CapturePanel(theme + "-MirrorPane", station);
                    sync.TickStations(12 * SmeltingModel.TicksPerSecond);
                    yield return null;
                    Assert.That(station.Root.Q("bv-station-progress").style.width.value.value, Is.EqualTo(100));
                    Assert.That(station.Root.Q<Button>("bv-station-output").enabledSelf, Is.True);
                    Dispatch(station.Root.Q("bv-station-output"), PointerEnterEvent.GetPooled());
                    Assert.That(station.Root.Q<Label>("bv-slot-name").text, Does.StartWith("Mirror Pane"));
                    Dispatch(station.Root.Q("bv-station-output"), ClickEvent.GetPooled());
                    Assert.That(sync.LocalInventory.CountOf(ItemId.MirrorPane), Is.EqualTo(1));
                    Assert.That(sync.RecipePin.Contains(ItemId.MirrorPane), Is.True);
                    sync.RecipePin.Unpin(ItemId.MirrorPane);
                    Assert.That(station.Root.Q<Label>("bv-slot-name").text, Is.Empty);
                    Dispatch(station.Root.Q("bv-transfer-slot-2"), PointerEnterEvent.GetPooled());
                    Assert.That(station.Root.Q<Label>("bv-slot-name").text, Is.Not.Empty);
                    Dispatch(station.Root.Q("bv-station-close"), ClickEvent.GetPooled());
                    Assert.That(station.Root.Q<Label>("bv-slot-name").text, Is.Empty);
                    Assert.That(station.IsOpen, Is.False);
                    Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
                }

                sync.TrySubmitUse(other, target, out _);
                tracked.transform.position = closeToBoth + Vector3.right * 20;
                yield return null;
                Assert.That(station.IsOpen, Is.False, "A player who walked away still had an open station.");
                tracked.transform.position = closeToBoth;
                sync.TrySubmitUse(target, other, out _);
                tracked.transform.position = closeToBoth + Vector3.right * 20;
                yield return null;
                Assert.That(crate.IsOpenAt(target), Is.False, "The crate remained open outside reach.");
                tracked.transform.position = closeToBoth;
                sync.TrySubmitUse(other, target, out _);
                manager.World.SetBlock(other, BlockRegistry.Air);
                sync.TickStations(1);
                Assert.That(station.IsOpen, Is.False);
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
                sync.TrySubmitUse(target, other, out _);
                manager.World.SetBlock(target, BlockRegistry.Air);
                yield return null;
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
                Assert.That(crate.IsOpenAt(target), Is.False);
            }
            finally
            {
                sync.ConfigureLocalTrackedHead(null);
                Object.Destroy(tracked);
                comfort.DarkJournal = original;
                if (prefs != null)
                    prefs.enabled = persist;
                menu.ShowTitleScreen();
            }
        }

        [UnityTest]
        public IEnumerator PlayAndSoundTabsRestoreValuesAfterReopeningBoot()
        {
            Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var initial = Find<BlockiverseFeedbackSettings>();
            var initialComfort = Find<BlockiverseComfortSettings>();
            bool smooth = initialComfort.SmoothTurnEnabled;
            bool swing = initialComfort.SwingEnabled;
            bool reduced = initial.ReduceEffects;
            float master = initial.MasterVolume;
            float world = initial.WorldVolume;
            float music = initial.MusicVolume;

            try
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1)
                    {
                        yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
                        yield return null;
                        Assert.That(initial == null, Is.True, "The original settings instance survived a fresh scene.");
                    }
                    var menu = Find<BlockiverseMenuController>();
                    menu.ShowTitleScreen();
                    menu.DispatchAction(MenuActions.TitleSettings);
                    yield return null;
                    var comfort = Find<ComfortSettingsScreenController>();
                    Assert.That(comfort.IsVisible && comfort.AcceptsInput, Is.True);
                    var root = comfort.Root;
                    void Click(string setting) => Dispatch(root.Q<Button>("bv-setting-" + setting), ClickEvent.GetPooled());
                    if (pass == 0)
                    {
                        Click("turn");
                        Click("swing");
                    }
                    yield return null;
                    var settings = Find<BlockiverseComfortSettings>();
                    Assert.That(settings.SmoothTurnEnabled, Is.EqualTo(!smooth));
                    Assert.That(settings.SwingEnabled, Is.EqualTo(!swing));
                    Assert.That(root.Q<Label>("bv-value-turn").text, Is.EqualTo(smooth ? "Snap" : "Smooth"));
                    Click("sound");
                    yield return null;
                    Assert.That(root.Q("bv-preferences-sound").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                    var main = root.Q<Slider>("bv-setting-master");
                    var effects = root.Q<Slider>("bv-setting-world");
                    var musicSlider = root.Q<Slider>("bv-setting-music");
                    if (pass == 0)
                    {
                        Click("reduce");
                        effects.value = 0f;
                        musicSlider.value = .37f;
                        main.value = .09f;
                    }
                    yield return null;
                    var active = Find<BlockiverseFeedbackSettings>();
                    Assert.That(active.ReduceEffects, Is.EqualTo(!reduced));
                    Assert.That(root.Q<Label>("bv-value-reduce").text, Is.EqualTo(reduced ? "Off" : "On"));
                    Assert.That(active.WorldVolume, Is.Zero);
                    Assert.That(effects.value, Is.Zero);
                    Assert.That(active.MusicVolume, Is.EqualTo(.37f).Within(.001f));
                    Assert.That(musicSlider.value, Is.EqualTo(.37f).Within(.001f));
                    Assert.That(active.MasterVolume, Is.EqualTo(.09f).Within(.001f));
                    Assert.That(main.value, Is.EqualTo(.09f).Within(.001f));
                    if (pass == 0)
                        Find<BlockiverseSettingsPersistence>().SendMessage("OnApplicationPause", true);
                }
            }
            finally
            {
                var active = Find<BlockiverseFeedbackSettings>();
                if (active != null)
                {
                    var settings = Find<BlockiverseComfortSettings>();
                    settings.SmoothTurnEnabled = smooth;
                    settings.SwingEnabled = swing;
                    active.ReduceEffects = reduced;
                    active.WorldVolume = world;
                    active.MusicVolume = music;
                    active.MasterVolume = master;
                    Find<BlockiverseSettingsPersistence>()?.SendMessage("OnApplicationPause", true);
                }
            }
        }

        [UnityTest]
        public IEnumerator EverlightToggleUpdatesFreshLanWorldChoiceAndSurvivesReopening()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            menu.ShowTitleScreen();
            menu.DispatchAction(MenuActions.TitleMultiplayer);
            yield return null;
            var lan = Find<LanMultiplayerScreenController>();
            var persistence = lan.Session.GetComponent<MultiplayerWorldPersistence>();
            var toggle = lan.Root.Q<Toggle>("bv-lan-everlight");
            Assert.That(toggle, Is.Not.Null);
            Assert.That(toggle.value, Is.False, "Fresh LAN worlds default to a shared reward.");
            toggle.value = true;
            Assert.That(persistence.NewWorldPersonalEverlight, Is.True);
            menu.ShowTitleScreen();
            menu.DispatchAction(MenuActions.TitleMultiplayer);
            yield return null;
            toggle = lan.Root.Q<Toggle>("bv-lan-everlight");
            Assert.That(toggle.value, Is.True);
            toggle.value = false;
            Assert.That(persistence.NewWorldPersonalEverlight, Is.False);
            menu.ShowTitleScreen();
        }

        [UnityTest]
        public IEnumerator RoomPasswordSettingConfirmsRemovalAndPersistsAcrossBoots()
        {
            Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));
            string path = Path.Combine(BlockiversePlayerStorage.Root, BlockiverseServerBookmarkStore.FileName);
            byte[] original = File.Exists(path) ? File.ReadAllBytes(path) : null;
            bool enabled = BlockiverseServerBookmarkStore.RememberPasswords;
            try
            {
                File.Delete(path);
                Assert.That(BlockiverseServerBookmarkStore.TrySetRememberPasswords(true), Is.True);
                BlockiverseServerBookmarkStore.Remember("garden.local", secret: "fixture", useTls: true);
                yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
                yield return null;
                var menu = Find<BlockiverseMenuController>();
                menu.ShowTitleScreen();
                menu.DispatchAction(MenuActions.TitleMultiplayer);
                yield return null;
                var lan = Find<LanMultiplayerScreenController>();
                var toggle = lan.Root.Q<Toggle>("bv-lan-remember-passwords");
                var field = lan.Root.Q<TextField>("bv-lan-secret");
                Assert.That(toggle, Is.Not.Null);
                Assert.That(toggle.value, Is.True);
                Assert.That(toggle.label, Does.Contain("plain text"));
                field.value = "private";
                toggle.value = false;
                yield return null;
                Assert.That(toggle.value, Is.True);
                menu.DispatchAction(MenuActions.ConfirmCancel);
                yield return null;
                Assert.That(BlockiverseServerBookmarkStore.Find("garden.local").secret, Is.EqualTo("fixture"));
                Assert.That(toggle.value, Is.True);

                toggle.value = false;
                yield return null;
                menu.DispatchAction(MenuActions.ConfirmAccept);
                yield return null;
                Assert.That(toggle.value, Is.False);
                Assert.That(field.value, Is.Empty);
                var retained = BlockiverseServerBookmarkStore.Find("garden.local");
                Assert.That(retained.useTls, Is.True);
                Assert.That(retained.secret, Is.Empty);
                Assert.That(File.ReadAllText(path), Does.Not.Contain("fixture"));

                yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
                yield return null;
                menu = Find<BlockiverseMenuController>();
                menu.ShowTitleScreen();
                menu.DispatchAction(MenuActions.TitleMultiplayer);
                yield return null;
                toggle = Find<LanMultiplayerScreenController>().Root.Q<Toggle>("bv-lan-remember-passwords");
                Assert.That(toggle.value, Is.False);
                toggle.value = true;
                Assert.That(BlockiverseServerBookmarkStore.RememberPasswords, Is.True);
                Assert.That(BlockiverseServerBookmarkStore.Find("garden.local").secret, Is.Empty);
                menu.ShowTitleScreen();
            }
            finally
            {
                BlockiverseServerBookmarkStore.TrySetRememberPasswords(enabled);
                if (original == null)
                    File.Delete(path);
                else
                    File.WriteAllBytes(path, original);
            }
        }

        [UnityTest]
        public IEnumerator RelatedMenusRetainBothThemesAndRouterInput()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var prefs = Find<BlockiverseSettingsPersistence>();
            var comfort = Find<BlockiverseComfortSettings>();
            bool original = comfort.DarkJournal;
            bool persist = prefs != null && prefs.enabled;
            float scale = comfort.UiScale;
            if (prefs != null)
                prefs.enabled = false;
            try
            {
                comfort.UiScale = 1f;
                var registry = ItemRegistry.Default;
                var kiln = new SmeltingStationModel(CraftingStation.ClayKiln, 2,
                    CraftingRecipeBook.CreateDefault(registry), registry);
                Assert.That(kiln.TryDepositInput(new ItemStack(ItemId.ClayLump, 2)), Is.True);
                var screens = Object.FindObjectsByType<UiToolkitScreenController>(FindObjectsInactive.Include);
                foreach (string id in new[]
                {
                    MenuActions.SettingsScreen, MenuActions.ControlsScreen,
                    MenuActions.NewWorldScreen, MenuActions.LoadWorldScreen,
                    MenuActions.WorldLoadingScreen, MenuActions.LanMultiplayerScreen,
                    MenuActions.CreativeToolsScreen, MenuActions.CatalogScreen, MenuActions.StationMenuScreen,
                    MenuActions.DeathScreen, MenuActions.ConfirmModal, MenuActions.ErrorModal
                })
                {
                    var page = Array.Find(screens, candidate => candidate.ScreenId == id);
                    Assert.That(page, Is.Not.Null, id);
                    menu.ShowTitleScreen();
                    switch (id)
                    {
                        case MenuActions.NewWorldScreen:
                            menu.DispatchAction(MenuActions.TitleNewWorld);
                            break;
                        case MenuActions.LoadWorldScreen:
                            menu.DispatchAction(MenuActions.TitleLoadWorld);
                            // Other PlayMode tests may have created saves in the isolated run.
                            ((LoadWorldScreenController)page).SetSaves(Array.Empty<WorldSaveSummary>());
                            break;
                        case MenuActions.DeathScreen:
                            Find<DeathScreenController>().SetActionMenu(
                                BlockiverseLocalization.Text(BlockiverseLocalization.Keys.TitleDeath), MenuActions.Death(true));
                            menu.Router.PushScreen(new ScreenRoute(id, pauseGame: true));
                            break;
                        case MenuActions.ConfirmModal:
                            menu.RequestConfirm("Return to the title screen?", "Return", "Cancel", _ => { });
                            break;
                        case MenuActions.ErrorModal:
                            menu.ShowError("Could not open the selected world.");
                            break;
                        default:
                            if (id == MenuActions.StationMenuScreen)
                            {
                                var station = Find<StationScreenController>();
                                var sync = Find<MultiplayerSurvivalSync>();
                                SeedSlots(sync.LocalInventory);
                                station.ConfigureSurvivalSync(sync);
                                station.Open(kiln, new BlockPosition(2, 1, 2), "Clay Kiln");
                            }
                            menu.Router.PushScreen(new ScreenRoute(id, pauseGame: true));
                            break;
                    }
                    foreach (bool dark in new[] { false, true })
                    {
                        comfort.DarkJournal = dark;
                        yield return null;
                        yield return null;
                        Assert.That(page.IsVisible && page.IsBound, Is.True, id);
                        Assert.That(page.AcceptsInput, Is.EqualTo(id != MenuActions.WorldLoadingScreen), id);
                        Assert.That(page.Root.ClassListContains("journal-dark"), Is.EqualTo(dark), id);
                        CapturePanel((dark ? "Dark-" : "Light-") + id, page);
                        if (page is NewWorldScreenController creation)
                        {
                            var previous = comfort.UiScale;
                            comfort.UiScale = BlockiverseComfortSettings.MaxUiScale;
                            var more = creation.Root.Q<Button>("bv-more");
                            var choices = creation.Root.Q("bv-options");
                            var label = creation.Root.Q<Label>("bv-game-mode-value");
                            string originalLabel = label.text;
                            label.text = "Longer localized game mode selection";
                            Dispatch(more, NavigationSubmitEvent.GetPooled());
                            yield return null;
                            yield return null;
                            Assert.That(choices.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                            var row = creation.Root.Q("bv-row-game-mode");
                            Assert.That(row.layout.width, Is.LessThanOrEqualTo(832.5f));
                            Assert.That(more.parent.ClassListContains("hs-screen__header"), Is.True);
                            Assert.That(creation.Root.Q("bv-size"), Is.Null);
                            Assert.That(more.layout.width, Is.LessThan(row.layout.width));
                            Assert.That(creation.Root.Q("bv-name-label").parent, Is.SameAs(creation.Root.Q("bv-name-field").parent));
                            Assert.That(creation.Root.Q("bv-seed-label").parent, Is.SameAs(creation.Root.Q("bv-seed-field").parent));
                            var back = row.Q<Button>("bv-game-mode-back");
                            var next = row.Q<Button>("bv-game-mode-next");
                            Rect Bounds(VisualElement part) => PanelLayout.In(row, part);
                            Assert.That(Bounds(back).xMax, Is.LessThanOrEqualTo(Bounds(label).xMin + .5f));
                            Assert.That(Bounds(next).xMin, Is.GreaterThanOrEqualTo(Bounds(label).xMax - .5f));
                            Assert.That(next.layout.width, Is.GreaterThanOrEqualTo(64f));
                            Assert.That(back.layout.width, Is.GreaterThanOrEqualTo(64f));
                            Assert.That(Bounds(next).xMax, Is.LessThanOrEqualTo(row.layout.width + .5f));
                            label.text = originalLabel;
                            Dispatch(more, NavigationSubmitEvent.GetPooled());
                            comfort.UiScale = previous;
                            yield return null;
                        }
                        if (page is LoadWorldScreenController worlds)
                        {
                            var art = page.Root.Q("bv-empty-art");
                            Assert.That(art.resolvedStyle.backgroundImage.sprite, Is.Not.Null);
                            Assert.That(page.Root.Q("bv-status").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                        var samples = new WorldSaveSummary[7];
                            string[] names = { "Riverbend", "West Bank", "Wildflower Valley", "Pine Forest",
                                "Crystal Cavern", "Willow Ridge", "Old Mill" };
                            for (int i = 0; i < samples.Length; i++)
                            {
                                var played = new DateTime(2026, 12, 12 - i, 12, 0, 0, DateTimeKind.Utc);
                                samples[i] = new WorldSaveSummary(names[i], i.ToString(), i % 2 == 0 ? "survival" : "creative",
                                    "normal", 3 + i, lastPlayedUtc: played, createdUtc: played);
                            }
                            worlds.SetSaves(samples);
                            yield return null;
                            yield return null;
                            var saves = page.Root.Q<ListView>("bv-save-list");
                            Assert.That(saves.itemsSource.Count, Is.EqualTo(7));
                            Assert.That(page.Root.Q("bv-no-worlds").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                    var cancelRect = PanelLayout.In(page.Root, page.Root.Q("bv-cancel"));
                    foreach (var action in new[] { "bv-load", "bv-duplicate", "bv-delete" })
                    {
                        Rect rect = PanelLayout.In(page.Root, page.Root.Q(action));
                        Assert.That(rect.height, Is.GreaterThanOrEqualTo(60));
                        Assert.That(rect.yMax, Is.LessThanOrEqualTo(cancelRect.yMin), action);
                    }
                            CapturePanel((dark ? "Dark-" : "Light-") + "saved_worlds", worlds);
                            saves.ScrollToItem(6);
                            yield return null;
                            yield return null;
                            Dispatch(saves.Q<Button>("bv-save-7"), ClickEvent.GetPooled());
                            Assert.That(worlds.SelectedSave?.Name, Is.EqualTo("Old Mill"));
                            worlds.SetSaves(Array.Empty<WorldSaveSummary>());
                            yield return null;
                            if (dark)
                            {
                                Dispatch(page.Root.Q<Button>("bv-first-world"), NavigationSubmitEvent.GetPooled());
                                yield return null;
                                Assert.That(Array.Find(screens, c => c.ScreenId == MenuActions.NewWorldScreen).IsVisible, Is.True);
                            }
                        }
                        if (id == MenuActions.LanMultiplayerScreen)
                        {
                            var address = page.Root.Q<TextField>("bv-lan-address");
                            var secret = page.Root.Q<TextField>("bv-lan-secret");
                            Assert.That(secret.isPasswordField, Is.True);
                            address.value = "first.local";
                            secret.value = "fixture";
                            address.value = "second.local";
                            Assert.That(secret.value, Is.Empty, "A password followed a change of destination.");
                            var encryption = page.Root.Q<Toggle>("bv-lan-encryption");
                            encryption.value = true;
                            secret.value = "fixture";
                            encryption.value = false;
                            Assert.That(secret.value, Is.Empty, "A protected password followed a transport downgrade.");
                            address.value = string.Empty;
                        }
                    }
                }
            }
            finally
            {
                menu.ShowTitleScreen();
                comfort.DarkJournal = original;
                comfort.UiScale = scale;
                if (prefs != null)
                    prefs.enabled = persist;
            }
        }

        // Keep layout tolerances in panel pixels. Projecting to a world-axis-aligned
        // rectangle first loses depth when a world-space document is tilted.
        static float OuterEdge(UiToolkitScreenController panel, int side)
        {
            UIDocument doc = panel.GetComponent<UIDocument>();
            return panel.transform.localPosition.x + side * doc.worldSpaceSize.x *
                panel.transform.localScale.x / (2f * doc.panelSettings.referenceSpritePixelsPerUnit);
        }

        static void SeedSlots(Inventory inventory)
        {
            ItemId[] ids =
            {
                ItemId.FlintPickaxe, ItemId.FlintSpade, ItemId.FlintAxe, ItemId.Glowwick,
                ItemId.BerryCluster, ItemId.WorkPlank, ItemId.Graystone, ItemId.WaterFlask,
                ItemId.FieldBandage, ItemId.MeadowTurf, ItemId.StoutPole, ItemId.Embercoal,
                ItemId.FiberCord, ItemId.ReedFiber, ItemId.BranchwoodLog, ItemId.RawRosycopper,
                ItemId.ClayLump, ItemId.Bedroll, ItemId.Flatbread, ItemId.Sapling
            };
            int[] counts = { 1, 1, 1, 6, 8, 24, 16, 1, 3, 12, 3, 2, 1, 6, 4, 2, 5, 1, 3, 2 };
            for (int i = 0; i < ids.Length && i < inventory.SlotCount; i++)
            {
                int count = Mathf.Min(counts[i], ItemRegistry.Default.Get(ids[i]).MaxStackSize);
                inventory.SetSlot(i, ItemRegistry.Default.CreateItemStack(ids[i]).WithCount(count));
            }
        }

        static void Dispatch(VisualElement slot, EventBase evt, int? pointer = null)
        {
            using (evt)
            {
                if (pointer.HasValue)
                {
                    // Pooled synthetic events default to one mouse pointer.
                    var id = evt.GetType().GetProperty(nameof(IPointerEvent.pointerId));
                    Assert.That(id?.CanWrite, Is.True);
                    id.SetValue(evt, pointer.Value);
                }
                evt.target = slot;
                slot.SendEvent(evt);
            }
        }

        internal static void CapturePanel(string name, UiToolkitScreenController screen)
        {
            if (!PlayModePreview.Enabled) return;
            if (screen.TryMeasureContentFit(out float overflow, out bool scrolls))
                Debug.Log($"[JournalFit] {name} delta={overflow:0.0} scroll={scrolls}");
            UIDocument doc = screen.GetComponent<UIDocument>();
            Vector2 size = doc.worldSpaceSize * screen.transform.localScale.x / doc.panelSettings.referenceSpritePixelsPerUnit;
            PlayModePreview.Panel(name, screen.transform, size + new Vector2(0.06f, 0.06f));
        }
    }
}
