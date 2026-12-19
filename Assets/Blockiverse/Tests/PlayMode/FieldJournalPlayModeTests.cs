using System;
using System.Collections;
using System.IO;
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

        sealed class HudPointer : IHudGrabSource
        {
            public Pose Aim;
            public bool Held;

            public bool TryGetHudPointer(out Pose aim, out bool gripping)
            {
                aim = Aim;
                gripping = Held;
                return true;
            }
        }

        static IEnumerator CheckLayoutTools(string theme, ComfortSettingsScreenController options,
            JournalClockController clock, HudLayout layout)
        {
            void Press(string name) =>
                Dispatch(options.Root.Q<Button>(name), ClickEvent.GetPooled());
            var head = clock.transform.parent;
            var before = new Pose(clock.transform.localPosition, clock.transform.localRotation);
            Press("bv-arrange");
            yield return null;
            yield return null;
            Assert.That(options.Root.ClassListContains("hud-arranging"), Is.True);
            Assert.That(options.Root.Q("bv-layout-save").layout.width, Is.GreaterThan(64f));
            int count = 0;
            foreach (var panel in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Include))
            {
                var handle = panel.rootVisualElement?.Q<Label>(className: "hud-grab");
                if (handle == null) continue;
                Assert.That(handle.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(handle.resolvedStyle.backgroundColor.a, Is.GreaterThan(.5f), handle.text);
                Assert.That(handle.layout.width, Is.GreaterThan(60f), handle.text);
                count++;
            }
            Assert.That(count, Is.EqualTo(HudLayout.PanelCount));
            CaptureHud(theme + "-Arrange");
            var editor = typeof(ComfortSettingsScreenController).GetField("layoutEditor",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(options);
            var controller = new HudPointer
            {
                Aim = new Pose(head.position, Quaternion.LookRotation(clock.transform.position - head.position, head.up))
            };
            void UpdateGrip() => editor.GetType().GetMethod("Update").Invoke(editor, new object[] { controller });
            UpdateGrip();
            controller.Held = true;
            UpdateGrip();
            controller.Aim.position += head.right * .11f;
            controller.Aim.rotation *= Quaternion.Euler(0, 0, 18f);
            UpdateGrip();
            Assert.That(Vector3.Distance(clock.transform.localPosition, before.position), Is.GreaterThan(.08f));
            Assert.That(Quaternion.Angle(clock.transform.localRotation, before.rotation), Is.GreaterThan(15f));
            controller.Held = false;
            UpdateGrip();
            var moved = clock.transform.localPosition;
            Press("bv-layout-save");
            yield return null;
            Assert.That(layout[HudPanel.Clock], Is.Not.Null);
            Assert.That(Vector3.Distance(clock.transform.localPosition, moved), Is.LessThan(.001f));
            Assert.That(clock.Root.parent.Q(className: "hud-grab"), Is.Null);
            Press("bv-arrange");
            Press("bv-layout-reset");
            Press("bv-layout-cancel");
            Assert.That(Vector3.Distance(clock.transform.localPosition, moved), Is.LessThan(.001f));
            Press("bv-arrange");
            Press("bv-layout-reset");
            Press("bv-layout-save");
            Assert.That(layout[HudPanel.Clock], Is.Null);
            Assert.That(Vector3.Distance(clock.transform.localPosition, before.position), Is.LessThan(.001f));
        }

        static void AssertComfortChoices(VisualElement pageRoot)
        {
            Assert.That(pageRoot.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex), pageRoot.name);
            foreach (var choice in pageRoot.Query<JournalChoice>().ToList())
            {
                if (choice.resolvedStyle.display == DisplayStyle.None)
                    continue;
                foreach (var action in choice.Query<Button>().ToList())
                {
                    Assert.That(action.layout.width, Is.GreaterThanOrEqualTo(64f),
                        choice.name + " " + action.name + " width " + action.layout + " parent " + action.parent.layout);
                    Assert.That(action.layout.height, Is.GreaterThanOrEqualTo(64f), choice.name);
                    Assert.That(action.text, Is.Not.Empty, choice.name);
                }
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
                var before = InPanel(first, title.Root).center;
                var label = title.Root.Q<Label>("bv-status");
                Assert.That(label.text, Is.Empty);
                Report(true);
                yield return null;
                yield return null;
                const string message = "Quest access unverified.\nLocal play is available.";
                Assert.That(label.text, Is.EqualTo(message));
                Assert.That(label.layout.yMax, Is.LessThanOrEqualTo(title.Root.Q("bv-header").contentRect.yMax + 1f));
                Assert.That(first.enabledInHierarchy, Is.True);
                Assert.That(Vector2.Distance(before, InPanel(first, title.Root).center), Is.LessThan(1f));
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
                    var target = InPanel(resume, pause.Root).center;
                    menu.SetPauseStatus("Game saved.");
                    yield return null;
                    yield return null;
                    var status = pause.Root.Q<Label>("bv-status");
                    Assert.That(pause.IsVisible, Is.True);
                    Assert.That(status.text, Is.EqualTo("Game saved."));
                    Assert.That(Vector2.Distance(target, InPanel(resume, pause.Root).center), Is.LessThan(1f),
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
                sync.SetMode(PlayerModeState.Survival);
                SeedSlots(sync.LocalInventory);
                sync.SetSelectedHotbarSlot(0);
                var hud = Find<HotbarStripController>();
                var pin = Find<JournalPinController>();
                var stats = Find<GameplayStatsController>();
                var clock = Find<JournalClockController>();
                var title = Find<TitleScreenController>();
                var bag = Find<InventoryScreenController>();
                var crafting = Find<CraftingScreenController>();
                Assert.That(pin.GetComponent<Collider>(), Is.Null);
                Assert.That(clock.GetComponent<Collider>(), Is.Null);
                Assert.That(stats.GetComponent<Collider>(), Is.Null);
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
                    sync.RecipePin.Pin(ItemId.Glowwick, RecipePinSource.Crafting);
                    menu.EnterGameplay();
                    yield return null;
                    yield return null;
                    Assert.That(hud.Root.ClassListContains("journal-dark"), Is.EqualTo(useDark));
                    Assert.That(hud.GetComponent<Collider>().enabled, Is.True);
                    Assert.That(pin.Root.Q("bv-pin").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                    VisualElement slot = hud.Root.Q("bv-hotbar-slot-0");
                    Label tip = hud.Root.Q<Label>("bv-slot-name");
                    Assert.That(tip.text, Is.Empty);
                    Assert.That(slot.ClassListContains("hb-slot--selected"), Is.True);
                    Vector2 rest = InPanel(slot, hud.Root).center;
                    var mining = Find<MiningProgressController>();
                    Assert.That(mining.GetComponent<Collider>(), Is.Null);
                    Assert.That(mining.GetComponentInParent<IBlockiverseCreativeInputBridge>(true), Is.Not.Null);
                    var ore = BlockHarvestRuleSet.CreateDefault().Get(BlockRegistry.RosycopperBloom);
                    mining.ShowTarget(BlockHarvestResult.SuccessNoDrops(ore, HarvestToolKind.Hand, 0));
                    Assert.That(mining.Root.Q<Label>("bv-target-action").text, Does.Contain("pickaxe"));
                    mining.ShowTarget(BlockHarvestResult.Success(ore, HarvestToolKind.Pickaxe, 2));
                    Assert.That(mining.Root.Q<Label>("bv-target-name").text, Is.EqualTo("Rosycopper Bloom"));
                    Assert.That(mining.Root.Q<Label>("bv-target-action").text, Does.StartWith("Mine"));
                    yield return null;
                    yield return null;
                    CaptureHud(theme + "-HUD");

                    Dispatch(slot, PointerEnterEvent.GetPooled());
                    Assert.That(tip.text, Is.EqualTo(ItemRegistry.Default.Get(ItemId.FlintPickaxe).Name));
                    yield return null;
                    Assert.That(Vector2.Distance(InPanel(slot, hud.Root).center, rest), Is.LessThan(0.25f));
                    Assert.That(hud.GetComponent<UIDocument>().pivotReferenceSize, Is.EqualTo(PivotReferenceSize.Layout));
                    CaptureHud(theme + "-Hover");
                    var secondSlot = hud.Root.Q("bv-hotbar-slot-1");
                    Dispatch(secondSlot, PointerEnterEvent.GetPooled(), 2);
                    Assert.That(tip.text, Is.EqualTo(ItemRegistry.Default.Get(ItemId.FlintSpade).Name));
                    Dispatch(secondSlot, PointerCancelEvent.GetPooled(), 2);
                    Assert.That(tip.text, Is.EqualTo(ItemRegistry.Default.Get(ItemId.FlintPickaxe).Name),
                        "Cancelling a second ray lost the first ray's live hover.");
                    Dispatch(secondSlot, PointerEnterEvent.GetPooled(), 2);
                    Dispatch(secondSlot, PointerLeaveEvent.GetPooled(), 2);
                    Assert.That(tip.text, Is.EqualTo(ItemRegistry.Default.Get(ItemId.FlintPickaxe).Name));
                    mining.OnMiningProgressChanged(default, 1f, 2f);
                    yield return null;
                    CaptureHud(theme + "-Mining");
                    mining.OnMiningProgressCleared();
                    mining.ClearTarget();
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
                    Assert.That(InPanel(wear, bag.Root).Overlaps(InPanel(bag.Root.Q("bv-hold-use"), bag.Root)), Is.False);
                    CapturePanel(theme + "-Inventory", bag);
                    bag.ClickSlot(InventoryScreenController.SlotElementCount);
                    var source = bag.Root.Q("bv-pack-slot-1");
                    Dispatch(source, PointerEnterEvent.GetPooled());
                    Assert.That(bag.Root.Q<Label>("bv-slot-name").text, Is.EqualTo(ItemRegistry.Default.Get(ItemId.StoutPole).Name));
                    yield return null;
                    CapturePanel(theme + "-Swap", bag);
                    Dispatch(source, PointerLeaveEvent.GetPooled());
                    var belt = bag.Root.Q("bv-slot-6");
                    Dispatch(belt, PointerEnterEvent.GetPooled());
                    yield return null;
                    Assert.That(belt.resolvedStyle.borderTopColor, Is.Not.EqualTo(idleRim),
                        "A ray over an unselected slot should show its focus ring.");
                    var nameBounds = InPanel(bag.Root.Q("bv-slot-name"), bag.Root);
                    Assert.That(nameBounds.width, Is.GreaterThan(0f));
                    Assert.That(nameBounds.Overlaps(InPanel(bag.Root.Q("bv-hotbar-label"), bag.Root)), Is.False);
                    Assert.That(nameBounds.Overlaps(InPanel(bag.Root.Q("bv-handcraft"), bag.Root)), Is.False);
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
                    crafting.SelectRecipe(4);
                    yield return null;
                    yield return null;
                    Assert.That(crafting.Root.ClassListContains("journal-dark"), Is.EqualTo(useDark));
                    Assert.That(crafting.Root.Q<Label>("bv-output-title").text, Is.EqualTo(ItemRegistry.Default.Get(ItemId.Glowwick).Name));
                    CapturePanel(theme + "-Crafting", crafting);
                    menu.CloseCraftingScreen();
                    menu.OnMenuPressed();
                    yield return null;
                    yield return null;
                    var pause = Find<PauseScreenController>();
                    Assert.That(pause.IsVisible, Is.True);
                    CapturePanel(theme + "-Pause", pause);
                    menu.DispatchAction(MenuActions.PauseSettings);
                    menu.DispatchAction(MenuActions.SettingsOpenComfort);
                    yield return null;
                    yield return null;
                    var options = Find<ComfortSettingsScreenController>();
                    Assert.That(options.IsVisible, Is.True);
                    Assert.That(options.Root.Q<JournalChoice>("bv-comfort-dark-journal").value, Is.EqualTo(useDark));
                    CapturePanel(theme + "-Comfort", options);
                    AssertComfortChoices(options.Root.Q<VisualElement>("bv-comfort-page-0"));

                    var mode = options.Root.Q<JournalChoice>("bv-comfort-dark-journal");
                    Dispatch(mode.Q<Button>(useDark ? "first" : "second"), NavigationSubmitEvent.GetPooled());
                    yield return null;
                    Assert.That(comfort.DarkJournal, Is.EqualTo(!useDark));
                    Assert.That(options.Root.ClassListContains("journal-dark"), Is.EqualTo(!useDark));
                    Dispatch(mode.Q<Button>(useDark ? "second" : "first"), NavigationSubmitEvent.GetPooled());
                    yield return null;
                    Assert.That(comfort.DarkJournal, Is.EqualTo(useDark));
                    for (int page = 1; page < 3; page++)
                    {
                        options.SelectPage(page);
                        yield return null;
                        yield return null;
                        var pageRoot = options.Root.Q<VisualElement>("bv-comfort-page-" + page);
                        if (page == 2)
                            Assert.That(pageRoot.Q<JournalChoice>("bv-comfort-mining").resolvedStyle.display,
                                Is.EqualTo(DisplayStyle.Flex));
                        AssertComfortChoices(pageRoot);
                        CapturePanel(theme + "-Comfort-" + page, options);
                    }
                    foreach (var label in options.Root.Query<TextElement>().ToList())
                        Assert.That(label.text ?? string.Empty, Does.Not.StartWith("ui."), label.name);
                    yield return CheckLayoutTools(theme, options, clock, comfort.HudLayout);
                }

                menu.EnterGameplay();
                foreach (float next in new[] { 0.85f, 1f, 1.35f })
                {
                    comfort.UiScale = next;
                    yield return null;
                    yield return null;
                    Assert.That(clock.transform.localPosition.x, Is.EqualTo(-.378f * next).Within(.0002f));
                    Assert.That(clock.transform.localPosition.y, Is.EqualTo(.374f * next).Within(.0002f));
                    Assert.That(OuterEdge(pin, 1), Is.EqualTo(.774f * next).Within(.0002f));
                    Assert.That(stats.transform.localPosition.y, Is.EqualTo(hud.transform.localPosition.y + .04f * next).Within(.0002f));
                    float gap = OuterEdge(hud, -1) - OuterEdge(stats, 1);
                    Assert.That(gap / next, Is.InRange(.01f, .03f));
                    float right = float.NaN;
                    foreach (ItemId output in new[] { ItemId.WorkPlank, ItemId.Glowwick, ItemId.BellowsForge })
                    {
                        sync.RecipePin.Pin(output, RecipePinSource.Crafting);
                        yield return null;
                        yield return null;
                        VisualElement paper = pin.Root.Q("bv-pin");
                        Rect note = InPanel(paper, pin.Root);
                        float margin = pin.Root.contentRect.xMax - note.xMax;
                        Assert.That(margin, Is.EqualTo(0f).Within(.25f), "Pin must reach the outside edge.");
                        if (float.IsFinite(right))
                            Assert.That(margin, Is.EqualTo(right).Within(0.25f));
                        right = margin;
                        Assert.That(note.yMax, Is.LessThanOrEqualTo(pin.Root.contentRect.yMax + 1f));
                    }
                    CaptureHud("HUD-" + Mathf.RoundToInt(next * 100f));
                }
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

        [UnityTest]
        public IEnumerator WristShortcutsFollowTheSupportHandAndNeverCoverASingleController()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var rig = Find<BlockiverseInputRig>();
            var settings = rig.ComfortSettings;
            var persistence = Find<BlockiverseSettingsPersistence>();
            var menu = Find<BlockiverseMenuController>();
            var wrist = Find<GameplayHudController>();
            var panel = wrist.GetComponent<BoxCollider>();
            var stats = Find<GameplayStatsController>();
            var eye = new GameObject("Looking at wrist");
            var preview = new GameObject("Unrelated preview rig");
            bool persist = persistence.enabled;
            bool one = settings.SingleControllerEnabled;
            var choice = settings.SingleControllerHand;
            var dominant = settings.DominantHand;
            persistence.enabled = false;
            try
            {
                settings.SingleControllerEnabled = false;
                settings.DominantHand = BlockiverseControllerRole.Right;
                menu.EnterGameplay();
                yield return null;
                var left = rig.transform.Find("Camera Offset/Left Controller");
                var right = rig.transform.Find("Camera Offset/Right Controller");
                Assert.That(wrist.transform.parent, Is.SameAs(left));

                // An additive preview becoming the latest global rig cannot steal
                // a reattachment from the menu's own input rig.
                preview.AddComponent<BlockiversePlayerRigAnchor>();
                var offset = new GameObject("Camera Offset").transform;
                offset.SetParent(preview.transform);
                new GameObject("Right Controller").transform.SetParent(offset);

                settings.SingleControllerHand = BlockiverseControllerRole.Left;
                settings.SingleControllerEnabled = true;
                CheckClosed();
                settings.SingleControllerHand = BlockiverseControllerRole.Right;
                CheckClosed();
                settings.SingleControllerEnabled = false;
                Assert.That(wrist.transform.parent, Is.SameAs(left));
                settings.DominantHand = BlockiverseControllerRole.Left;
                Assert.That(wrist.transform.parent, Is.SameAs(right));
                var anchor = right.GetComponent<BlockiverseControllerAnchor>();
                Assert.That(anchor, Is.Not.Null);
                LookAtWrist();
                if (anchor.IsTracked)
                    Assert.That(wrist.IsWristMenuOpen && panel.enabled, Is.True);
                anchor.enabled = false;
                CheckClosed();
                anchor.enabled = true;
                yield return null;
                LookAtWrist();
                Assert.That(wrist.IsWristMenuOpen, Is.EqualTo(anchor.IsTracked));
                Assert.That(panel.enabled, Is.EqualTo(anchor.IsTracked));
                settings.DominantHand = BlockiverseControllerRole.Right;
                Assert.That(wrist.transform.parent, Is.SameAs(left));
            }
            finally
            {
                Object.Destroy(eye);
                Object.Destroy(preview);
                settings.DominantHand = dominant;
                settings.SingleControllerHand = choice;
                settings.SingleControllerEnabled = one;
                persistence.enabled = persist;
                menu.ShowTitleScreen();
            }

            void LookAtWrist()
            {
                eye.transform.position = wrist.transform.position - wrist.transform.forward * .4f;
                wrist.ConfigureHeadAnchor(eye.transform);
            }

            void CheckClosed()
            {
                LookAtWrist();
                Assert.That(wrist.IsWristMenuOpen, Is.False);
                Assert.That(panel.enabled, Is.False, "The hidden wrist must not intercept the tool ray.");
                Assert.That(stats.IsVisible, Is.True);
            }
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
        public IEnumerator MiningPromptLeavesTheMirrorClearAndReturnsWhenItCloses()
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
                Vector3 home = mining.transform.localPosition;
                Quaternion rotation = mining.transform.localRotation;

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
                Assert.That(mining.Root.ClassListContains("mp-mirror"), Is.True);
                Vector3 moved = mining.transform.localPosition;
                Assert.That(moved.x, Is.LessThan(home.x));
                Assert.That(moved.y, Is.GreaterThan(home.y));

                comfort.UiScale = 1.35f;
                yield return null;
                Assert.That(mining.transform.localPosition.x, Is.EqualTo(moved.x * 1.35f).Within(.001f));
                mining.SetVisible(false, false);
                Assert.That(mining.Root.ClassListContains("mp-mirror"), Is.False);
                Assert.That(mining.transform.localPosition.x, Is.EqualTo(home.x * 1.35f).Within(.001f));
                mining.SetVisible(true, false);
                yield return null;
                Assert.That(mining.Root.ClassListContains("mp-mirror"), Is.True);
                manager.World.SetBlock(pane, BlockRegistry.Air);
                comfort.UiScale = 1f;
                yield return null;
                yield return null;
                Assert.That(mirrors.HasActiveMirror, Is.False);
                Assert.That(mining.Root.ClassListContains("mp-mirror"), Is.False);
                Assert.That(Vector3.Distance(mining.transform.localPosition, home), Is.LessThan(.001f));
                Assert.That(Quaternion.Angle(mining.transform.localRotation, rotation), Is.LessThan(.01f));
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
                Is.EqualTo(BlockiverseProject.VoxelInteractionRaycastLayerMask));
            Find<BlockiverseMenuController>().EnterGameplay();
            Find<CreativeWorldManager>().SetGameMode(WorldGameMode.Survival);
            var sync = Find<MultiplayerSurvivalSync>();
            sync.SetMode(PlayerModeState.Survival);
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
                sync.SetMode(PlayerModeState.Survival);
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
                sync.SetMode(PlayerModeState.Survival);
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
                Assert.That(sync.UseOpensStorageOrStation(table), Is.False, "Placing beside a table must stay possible");
                sync.SetSelectedHotbarSlot(0);
                Assert.That(sync.TrySubmitUse(table, adjacent, out bool sent).Accepted, Is.True);
                Assert.That(sent, Is.False);
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.CraftingScreen), Is.True);
                Assert.That(journal.IsVisible && journal.AcceptsInput && !BlockiverseRuntimeState.AllowWorldInput, Is.True);
                var title = journal.Root.Q<Label>("bv-crafting-title");
                Assert.That(title.text, Is.EqualTo(BlockiverseLocalization.DisplayName(CraftingStation.BuildTable)));
                journal.TogglePin();
                Assert.That(sync.RecipePin.PinnedOutputId, Is.EqualTo(ItemId.StorageCrate));
                manager.World.SetBlock(table, BlockRegistry.Air);
                var stale = sync.TrySubmitCraft(ItemId.StorageCrate, CraftingStation.BuildTable, out _);
                Assert.That(stale.Accepted, Is.False);
                Assert.That(stale.CraftingFailureReason, Is.EqualTo(CraftingFailureReason.MissingStation));
                Assert.That(sync.LocalInventory.CountOf(ItemId.WorkPlank), Is.EqualTo(12));
                yield return new WaitForSecondsRealtime(0.65f);
                Assert.That(title.text, Is.EqualTo(BlockiverseLocalization.DisplayName(CraftingStation.None)));
                Assert.That(journal.Root.Q<Button>("bv-craft").enabledSelf, Is.False);
                manager.World.SetBlock(table, BlockRegistry.BuildTable);
                yield return new WaitForSecondsRealtime(0.65f);
                Assert.That(journal.TryCraftByOutput(ItemId.StorageCrate).Succeeded, Is.True);
                Assert.That(sync.RecipePin.HasPin, Is.False);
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
                sync.SetMode(PlayerModeState.Survival);
                driver.trackingStateInput = new InputActionProperty(action);
                action.Enable();
                InputSystem.QueueDeltaStateEvent(device.trackingState, 3);
                var supplies = new Inventory(ItemRegistry.Default);
                supplies.SetSlot(0, new ItemStack(ItemId.Glowwick, 1));
                supplies.SetSlot(1, new ItemStack(ItemId.LumenLamp, 1));
                sync.RestoreLocalInventory(supplies, 0);
                yield return null;
                yield return null;
                Assert.That(rig.CanUseToolHand, Is.True);
                var wick = hand.transform.Find("glowwick");
                Assert.That(wick, Is.Not.Null);
                Assert.That(Vector3.Dot(wick.up, hand.transform.forward), Is.GreaterThan(.99f));
                Assert.That(sync.EquippedItem.Count, Is.EqualTo(1), "Holding a torch costs nothing.");
                InputSystem.QueueDeltaStateEvent(device.trackingState, 0);
                yield return null;
                yield return null;
                Assert.That(hand.transform.Find("glowwick"), Is.Null);
                Assert.That(lights.CarriedLight, Is.Null);
                InputSystem.QueueDeltaStateEvent(device.trackingState, 3);
                sync.SetSelectedHotbarSlot(1);
                yield return null;
                yield return null;
                var lantern = hand.transform.Find("lumen_lamp");
                Assert.That(lantern, Is.Not.Null);
                var belt = Find<HotbarStripController>().Root;
                Assert.That(belt.Query(className: "hb-slot--selected").ToList().Count, Is.EqualTo(1));
                Assert.That(belt.Q("bv-hotbar-slot-1").ClassListContains("hb-slot--selected"), Is.True);
                Assert.That(Vector3.Dot(lantern.up, Vector3.up), Is.GreaterThan(.99f));
                Assert.That(Vector3.Distance(lantern.position + lantern.up * HeldItemGeometry.LanternHandleHeight,
                    hand.transform.position), Is.LessThan(.01f));
                var shelf = new BlockPosition(4, manager.World.Bounds.Height - 5, 5);
                var placed = shelf + new BlockPosition(0, 1, 0);
                manager.World.SetBlock(shelf, BlockRegistry.WorkPlank);
                manager.World.SetBlock(placed, BlockRegistry.Air);
                head.transform.position = new Vector3(4.5f, placed.Y + .6f, 4f);
                sync.ConfigureLocalTrackedHead(head.transform);
                var use = sync.TrySubmitUse(shelf, placed, out bool sent);
                Assert.That(sent, Is.False);
                Assert.That(use.Accepted, Is.True, use.FailureReason.ToString());
                yield return null;
                yield return null;
                Assert.That(manager.World.GetBlock(placed), Is.EqualTo(BlockRegistry.LumenLamp));
                Assert.That(lights.IsTrackingEmitter(placed), Is.True);
                Assert.That(hand.transform.Find("lumen_lamp"), Is.Null);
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
                sync.SetMode(PlayerModeState.Creative);
                var creative = Find<CreativeHotbar>();
                Assert.That(creative.SelectBlock(BlockRegistry.Glowwick), Is.True);
                yield return null;
                yield return null;
                Assert.That(hand.transform.Find("glowwick"), Is.Not.Null);
                Assert.That(sync.LocalEquippedItemId, Is.EqualTo("glowwick"));
                Assert.That(creative.SelectBlock(BlockRegistry.LumenLamp), Is.True);
                yield return null;
                yield return null;
                Assert.That(hand.transform.Find("lumen_lamp"), Is.Not.Null);
                Assert.That(sync.LocalEquippedItemId, Is.EqualTo("lumen_lamp"));
                Assert.That(creative.SelectBlock(BlockRegistry.Graystone), Is.True);
                yield return null;
                yield return null;
                Assert.That(sync.LocalEquippedItemId, Is.Null);
                Assert.That(hand.transform.Find("lumen_lamp"), Is.Null);
                sync.SetMode(PlayerModeState.Survival);
                manager.SetGameMode(WorldGameMode.Survival);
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
                sync.SetMode(PlayerModeState.Survival);
                sync.RestoreLocalInventory(new Inventory(ItemRegistry.Default), 0);
                sync.SetSelectedHotbarSlot(0);
                var target = new BlockPosition(4, manager.World.Bounds.Height - 3, 5);
                var other = new BlockPosition(5, target.Y, 5);
                var closeToBoth = new Vector3(target.X + 1, target.Y + 1, target.Z - 1);
                tracked.transform.position = closeToBoth;
                sync.ConfigureLocalTrackedHead(tracked.transform);
                manager.World.SetBlock(target, BlockRegistry.StorageCrate);
                manager.World.SetBlock(other, BlockRegistry.ClayKiln);
                var cache = new Inventory(ItemRegistry.Default, Inventory.DefaultSlotCount, 0);
                manager.GetOrCreateContainerStore().Set(target, cache);
                var held = new ItemStack(ItemId.ClayLump, 2);
                var last = ItemRegistry.Default.CreateItemStack(ItemId.FlintAxe).WithDurability(2);
                foreach (bool dark in new[] { false, true })
                {
                    comfort.DarkJournal = dark;
                    string theme = dark ? "Dark" : "Light";
                    cache.SetSlot(cache.SlotCount - 1, last);
                    var supplies = new Inventory(ItemRegistry.Default);
                    supplies.SetSlot(0, held);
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
                    Assert.That(crate.Root.Q<Label>("bv-title").text, Is.EqualTo("Storage"));
                    Assert.That(crate.Root.Q("bv-page-row").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                    Assert.That(crate.Root.Q("bv-transfer-slot-3").ClassListContains("hs-button--selected"), Is.True);
                    Dispatch(crate.Root.Q("bv-transfer-slot-1"), ClickEvent.GetPooled());
                    Assert.That(sync.EquippedItem, Is.EqualTo(held));
                    Assert.That(crate.Root.Q("bv-transfer-slot-1").ClassListContains("hs-button--selected"), Is.True);
                    Dispatch(crate.Root.Q<Button>("bv-deposit"), ClickEvent.GetPooled());
                    Assert.That(cache.GetSlot(0), Is.EqualTo(held));
                    Assert.That(sync.EquippedItem.IsEmpty, Is.True);
                    Assert.That(sync.SharedCrateInventory.GetSlot(0).IsEmpty, Is.True);
                    Dispatch(crate.Root.Q("bv-crate-slot-1"), PointerEnterEvent.GetPooled());
                    Assert.That(crate.Root.Q<Label>("bv-slot-name").text, Is.Not.Empty);
                    for (int page = 0; page < 3; page++)
                        Dispatch(crate.Root.Q("bv-page-next"), ClickEvent.GetPooled());
                    yield return null;
                    yield return null;
                    Assert.That(crate.Root.Q<Label>("bv-slot-name").text, Is.Empty);
                    Assert.That(crate.Root.Q<Button>("bv-page-next").enabledSelf, Is.False);
                    Assert.That(crate.Root.Q<Button>("bv-crate-slot-9").resolvedStyle.visibility, Is.EqualTo(Visibility.Hidden));
                    Assert.That(InPanel(crate.Root.Q("bv-page-row"), crate.Root)
                        .Overlaps(InPanel(crate.Root.Q("bv-close"), crate.Root)), Is.False);
                    CapturePanel(theme + "-Storage", crate);
                    Dispatch(crate.Root.Q("bv-crate-slot-8"), ClickEvent.GetPooled());
                    Assert.That(cache.GetSlot(cache.SlotCount - 1).IsEmpty, Is.True);
                    Assert.That(sync.EquippedItem, Is.EqualTo(last));
                    Dispatch(crate.Root.Q("bv-close"), ClickEvent.GetPooled());
                    Assert.That(crate.IsOpenAt(target), Is.False);
                    Assert.That(sync.TrySubmitContainerWithdraw(target, 0, held, out _).Accepted, Is.False);
                    Assert.That(cache.GetSlot(0), Is.EqualTo(held));

                    menu.Router.PushScreen(new ScreenRoute(MenuActions.StationCrateScreen));
                    yield return null;
                    Assert.That(crate.Root.Q<Label>("bv-title").text, Is.EqualTo("Shared Crate"));
                    Assert.That(crate.Root.Q("bv-page-row").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                    menu.CloseStationCrateScreen();

                    sync.LocalInventory.SetSlot(0, ItemStack.Empty);
                    Assert.That(sync.TrySubmitUse(target, other, out _).Accepted, Is.True);
                    Dispatch(crate.Root.Q("bv-crate-slot-1"), ClickEvent.GetPooled());
                    Assert.That(sync.EquippedItem, Is.EqualTo(held));
                    menu.CloseStationCrateScreen();
                    Assert.That(sync.TrySubmitUse(other, target, out _).Accepted, Is.True);
                    yield return null;
                    Assert.That(station.IsVisible && station.IsOpenAt(other) && station.AcceptsInput, Is.True);
                    Dispatch(station.Root.Q("bv-station-add-input"), ClickEvent.GetPooled());
                    Assert.That(sync.EquippedItem.Count, Is.EqualTo(1));
                    Dispatch(station.Root.Q("bv-station-withdraw-input"), ClickEvent.GetPooled());
                    Assert.That(sync.EquippedItem, Is.EqualTo(held));
                    // Identical IDs with distinct contents must respect the pointed input slot.
                    var tagged = new Inventory();
                    tagged.SetSlot(0, new ItemStack(ItemId.WorkPlank, 1, ItemId.ClayLump));
                    tagged.SetSlot(1, new ItemStack(ItemId.WorkPlank, 1, ItemId.StoneRubble));
                    sync.RestoreLocalInventory(tagged, 0);
                    Dispatch(station.Root.Q("bv-station-add-input"), ClickEvent.GetPooled());
                    Dispatch(station.Root.Q("bv-transfer-slot-2"), ClickEvent.GetPooled());
                    Dispatch(station.Root.Q("bv-station-add-input"), ClickEvent.GetPooled());
                    Dispatch(station.Root.Q("bv-station-input-2"), ClickEvent.GetPooled());
                    Assert.That(sync.LocalInventory.GetSlot(0), Is.EqualTo(tagged.GetSlot(1)));
                    Dispatch(station.Root.Q("bv-station-withdraw-input"), ClickEvent.GetPooled());
                    Assert.That(sync.LocalInventory.GetSlot(1), Is.EqualTo(tagged.GetSlot(0)));
                    SeedSlots(supplies);
                    supplies.SetSlot(0, new ItemStack(ItemId.ClearpaneGlass, 2));
                    supplies.SetSlot(1, new ItemStack(ItemId.PaletinBar, 3));
                    supplies.SetSlot(2, new ItemStack(ItemId.Embercoal, 2));
                    sync.RestoreLocalInventory(supplies, 0);
                    for (int slot = 1; slot <= 3; slot++)
                    {
                        var button = station.Root.Q<Button>("bv-transfer-slot-" + slot);
                        Dispatch(button, PointerEnterEvent.GetPooled());
                        Assert.That(station.Root.Q<Label>("bv-slot-name").text,
                            Is.EqualTo(ItemRegistry.Default.Get(supplies.GetSlot(slot - 1).ItemId).Name));
                        Dispatch(button, ClickEvent.GetPooled());
                        Dispatch(button, PointerLeaveEvent.GetPooled());
                        Assert.That(button.ClassListContains("hs-button--selected"), Is.True);
                        Assert.That(station.Root.Q<Label>("bv-slot-name").text, Is.Empty);
                        Assert.That(sync.SelectedHotbarSlotIndex, Is.EqualTo(slot - 1));
                        string action = slot < 3 ? "bv-station-add-input" : "bv-station-add-fuel";
                        Dispatch(station.Root.Q(action), ClickEvent.GetPooled());
                        Assert.That(sync.EquippedItem.Count, Is.EqualTo(supplies.GetSlot(slot - 1).Count - 1));
                        if (slot == 2)
                        {
                            Dispatch(station.Root.Q("bv-station-input-2"), ClickEvent.GetPooled());
                            Assert.That(sync.EquippedItem.Count, Is.EqualTo(3));
                            Dispatch(station.Root.Q(action), ClickEvent.GetPooled());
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
                    Assert.That(sync.RecipePin.PinnedOutputId, Is.EqualTo(ItemId.MirrorPane));
                    Assert.That(station.Root.Q("bv-station-progress").style.width.value.value, Is.InRange(40f, 69f));
                    Assert.That(station.Root.Q<Label>("bv-station-progress-label").text, Does.Contain("Smelting"));
                    Assert.That(station.Root.Q<Button>("bv-station-collect").enabledSelf, Is.False);
                    CapturePanel(theme + "-MirrorPane", station);
                    sync.TickStations(12 * SmeltingModel.TicksPerSecond);
                    yield return null;
                    Assert.That(station.Root.Q("bv-station-progress").style.width.value.value, Is.EqualTo(100));
                    Assert.That(station.Root.Q<Button>("bv-station-collect").enabledSelf, Is.True);
                    Dispatch(station.Root.Q("bv-station-output"), PointerEnterEvent.GetPooled());
                    Assert.That(station.Root.Q<Label>("bv-slot-name").text, Is.EqualTo("Mirror Pane"));
                    Dispatch(station.Root.Q("bv-station-collect"), ClickEvent.GetPooled());
                    Assert.That(sync.LocalInventory.CountOf(ItemId.MirrorPane), Is.EqualTo(1));
                    Assert.That(sync.RecipePin.PinnedOutputId.IsNone, Is.True);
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
        public IEnumerator AudioPageRestoresClassicSoundsVolumesAndComfortAfterReopeningBoot()
        {
            Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var initial = Find<BlockiverseFeedbackSettings>();
            var initialComfort = Find<BlockiverseComfortSettings>();
            bool turnAround = initialComfort.SnapTurnAroundEnabled;
            bool togglePlace = initialComfort.PlaceModifierToggleEnabled;
            bool classic = initial.ClassicBlockSoundsEnabled;
            bool reduced = initial.ReducedParticles;
            bool mute = initial.MuteAll;
            float weather = initial.WeatherVolume;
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
                    menu.DispatchAction(MenuActions.SettingsOpenComfort);
                    yield return null;
                    var comfort = Find<ComfortSettingsScreenController>();
                    Assert.That(comfort.IsVisible && comfort.AcceptsInput, Is.True);
                    var turn = comfort.Root.Q<Toggle>("bv-comfort-turn-around");
                    var place = comfort.Root.Q<Toggle>("bv-comfort-place-modifier-toggle");
                    if (pass == 0)
                    {
                        turn.value = !turnAround;
                        place.value = !togglePlace;
                    }
                    yield return null;
                    Assert.That(turn.value, Is.EqualTo(!turnAround));
                    Assert.That(place.value, Is.EqualTo(!togglePlace));
                    var settings = Find<BlockiverseComfortSettings>();
                    Assert.That(settings.SnapTurnAroundEnabled, Is.EqualTo(!turnAround));
                    Assert.That(settings.PlaceModifierToggleEnabled, Is.EqualTo(!togglePlace));
                    menu.DispatchAction(MenuActions.ComfortSettingsClose);
                    yield return null;
                    menu.DispatchAction(MenuActions.SettingsOpenAudio);
                    yield return null;
                    var page = Find<AudioSettingsScreenController>();
                    Assert.That(page.IsVisible && page.AcceptsInput, Is.True);
                    var toggle = page.Root.Q<Toggle>("bv-audio-classic-block-sounds");
                    var particles = page.Root.Q<Toggle>("bv-audio-reduced-particles");
                    var master = page.Root.Q<Toggle>("bv-audio-mute-all");
                    var weatherSlider = page.Root.Q<Slider>("bv-audio-weather-volume");
                    var musicSlider = page.Root.Q<Slider>("bv-audio-music-volume");
                    if (pass == 0)
                    {
                        toggle.value = !classic;
                        particles.value = !reduced;
                        weatherSlider.value = 0f;
                        musicSlider.value = .37f;
                        master.value = !mute;
                    }
                    yield return null;
                    var active = Find<BlockiverseFeedbackSettings>();
                    Assert.That(active.ClassicBlockSoundsEnabled, Is.EqualTo(!classic));
                    Assert.That(toggle.value, Is.EqualTo(!classic));
                    Assert.That(active.ReducedParticles, Is.EqualTo(!reduced));
                    Assert.That(particles.value, Is.EqualTo(!reduced));
                    Assert.That(active.WeatherVolume, Is.Zero);
                    Assert.That(weatherSlider.value, Is.Zero);
                    Assert.That(active.MusicVolume, Is.EqualTo(.37f).Within(.001f));
                    Assert.That(musicSlider.value, Is.EqualTo(.37f).Within(.001f));
                    Assert.That(active.MuteAll, Is.EqualTo(!mute));
                    Assert.That(master.value, Is.EqualTo(!mute));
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
                    settings.SnapTurnAroundEnabled = turnAround;
                    settings.PlaceModifierToggleEnabled = togglePlace;
                    active.ClassicBlockSoundsEnabled = classic;
                    active.ReducedParticles = reduced;
                    active.WeatherVolume = weather;
                    active.MusicVolume = music;
                    active.MuteAll = mute;
                    Find<BlockiverseSettingsPersistence>()?.SendMessage("OnApplicationPause", true);
                }
            }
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
                    MenuActions.SettingsScreen, MenuActions.AudioSettingsScreen, MenuActions.ControlsScreen,
                    MenuActions.TexturesSettingsScreen, MenuActions.ControllerMappingScreen,
                    MenuActions.GameplayScreensScreen, MenuActions.NewWorldScreen, MenuActions.LoadWorldScreen,
                    MenuActions.WorldDetailsScreen, MenuActions.WorldLoadingScreen, MenuActions.LanMultiplayerScreen,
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
                        case MenuActions.GameplayScreensScreen:
                            menu.EnterGameplay();
                            Find<BlockiverseInputRig>().ScreensPressed.Invoke();
                            break;
                        case MenuActions.WorldDetailsScreen:
                            var date = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
                            menu.ShowWorldDetails(new WorldSaveSummary("Riverbend", "42", "survival", "normal", 3,
                                lastPlayedUtc: date, createdUtc: date));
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
                        if (page is LoadWorldScreenController worlds)
                        {
                            var art = page.Root.Q("bv-empty-art");
                            Assert.That(art.resolvedStyle.backgroundImage.sprite, Is.Not.Null);
                            Assert.That(page.Root.Q("bv-status").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                            var samples = new WorldSaveSummary[LoadWorldScreenController.MaxEntries + 1];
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
                            Assert.That(worlds.PageCount, Is.EqualTo(2));
                            Assert.That(page.Root.Q("bv-no-worlds").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                            CapturePanel((dark ? "Dark-" : "Light-") + "saved_worlds", worlds);
                            Dispatch(page.Root.Q<Button>("bv-next-page"), ClickEvent.GetPooled());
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
        static Rect InPanel(VisualElement element, VisualElement root) =>
            element.ChangeCoordinatesTo(root, new Rect(Vector2.zero, element.layout.size));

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
            if (Environment.GetEnvironmentVariable("BLOCKIVERSE_JOURNAL_PREVIEWS") != "1")
                return;
            if (screen.TryMeasureContentFit(out float overflow, out bool scrolls))
                Debug.Log($"[JournalFit] {name} delta={overflow:0.0} scroll={scrolls}");
            UIDocument doc = screen.GetComponent<UIDocument>();
            Vector2 size = doc.worldSpaceSize * screen.transform.localScale.x / doc.panelSettings.referenceSpritePixelsPerUnit;
            Capture(name, screen.transform.position - screen.transform.forward, screen.transform.rotation,
                size + new Vector2(0.06f, 0.06f));
        }

        static void CaptureHud(string name)
        {
            Transform head = Camera.main.transform;
            Capture(name, head.position, head.rotation, new Vector2(2.3f, 1.64f));
        }

        static void Capture(string name, Vector3 position, Quaternion rotation, Vector2 frame)
        {
#if UNITY_EDITOR
            if (Environment.GetEnvironmentVariable("BLOCKIVERSE_JOURNAL_PREVIEWS") != "1")
                return;
            var cameraObject = new GameObject("Journal layout review");
            RenderTexture previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(Mathf.RoundToInt(frame.x * 1100), Mathf.RoundToInt(frame.y * 1100), 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                // Review this page at its depth, excluding the forearm and distant menus.
                camera.nearClipPlane = 0.80f;
                camera.farClipPlane = 1.40f;
                camera.orthographic = true;
                camera.orthographicSize = frame.y * 0.5f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.24f, 0.33f, 0.3f);
                camera.cullingMask = 1 << BlockiverseProject.InteractionLayerIndex;
                camera.transform.SetPositionAndRotation(position, rotation);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                string folder = Path.Combine("TestResults", "Unity", "Journal");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), pixels.EncodeToPNG());
                camera.targetTexture = null;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
                Object.Destroy(cameraObject);
            }
#endif
        }
    }
}
