using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.UI.Toolkit;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.EditMode
{
    // Screen-level mirror of the SurvivalUiEditModeTests inventory oracle: the same slot
    // rendering, paging, hotbar select/swap and feedback behaviours observed through the UI
    // Toolkit screen. UIDocument builds no tree in EditMode, so the document is instantiated
    // directly and attached via AttachForTest; clicks are driven through the controller's
    // public handler seams (ClickSlot/ShowNextPage/SimulateClose) because ClickEvent dispatch
    // needs a live panel.
    public sealed class InventoryScreenEditModeTests
    {
        const string DocumentPath = "Assets/Blockiverse/UI/Documents/InventoryScreen.uxml";

        readonly List<GameObject> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
            {
                if (target != null)
                    Object.DestroyImmediate(target);
            }

            objectsToDestroy.Clear();
        }

        InventoryScreenController CreateAttachedController(out VisualElement root)
        {
            var gameObject = new GameObject("Inventory Screen Under Test");
            objectsToDestroy.Add(gameObject);
            InventoryScreenController controller = gameObject.AddComponent<InventoryScreenController>();

            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DocumentPath);
            Assert.That(tree, Is.Not.Null, $"Document failed to load: {DocumentPath}");

            root = tree.Instantiate();
            controller.AttachForTest(root);
            return controller;
        }

        InventoryScreenController CreateRoutedController(out BlockiverseMenuController menu)
        {
            var hostObject = new GameObject("Toolkit Host Under Test");
            objectsToDestroy.Add(hostObject);
            UiToolkitMenuHost host = hostObject.AddComponent<UiToolkitMenuHost>();
            menu = hostObject.AddComponent<BlockiverseMenuController>();
            host.Configure(menu);
            menu.RegisterFrontend(host);

            InventoryScreenController controller = CreateAttachedController(out _);
            controller.ConfigureHost(host);
            return controller;
        }

        MultiplayerSurvivalSync CreateSurvivalSync()
        {
            var gameObject = new GameObject("Survival Sync Under Test");
            objectsToDestroy.Add(gameObject);
            MultiplayerSurvivalSync sync = gameObject.AddComponent<MultiplayerSurvivalSync>();
            sync.Configure(null, null, null);
            return sync;
        }

        BlockiverseAudioCuePlayer CreateCuePlayer()
        {
            GameObject gameObject = new("Audio Cue Player");
            objectsToDestroy.Add(gameObject);
            gameObject.AddComponent<AudioSource>();
            return gameObject.AddComponent<BlockiverseAudioCuePlayer>();
        }

        BlockiverseInteractionHaptics CreateHaptics()
        {
            GameObject gameObject = new("Interaction Haptics");
            objectsToDestroy.Add(gameObject);
            return gameObject.AddComponent<BlockiverseInteractionHaptics>();
        }

        static AudioClip CreateClip(string name)
        {
            return AudioClip.Create(name, 16, 1, 44100, false);
        }

        [Test]
        public void AttachBindsEveryElementAndAnEmptyTreeRefusesToBind()
        {
            InventoryScreenController controller = CreateAttachedController(out _);

            Assert.That(controller.IsBound, Is.True,
                "Every named element in InventoryScreen.uxml must resolve.");
            Assert.That(controller.CallbackRegistrationBalance, Is.EqualTo(1),
                "Attach must leave exactly one callback registration.");

            // Negative control: a controller that returned true from OnAttach without
            // querying anything would also 'pass' the real document — it must fail here.
            bool previous = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                var strayObject = new GameObject("Empty Tree Control");
                objectsToDestroy.Add(strayObject);
                InventoryScreenController stray = strayObject.AddComponent<InventoryScreenController>();
                stray.AttachForTest(new VisualElement());
                Assert.That(stray.IsBound, Is.False,
                    "An empty tree has none of the screen's elements; IsBound must be false.");
            }
            finally
            {
                LogAssert.ignoreFailingMessages = previous;
            }
        }

        [Test]
        public void RendersSlotsAndSelectedHotbar()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var inventory = new Inventory(itemRegistry, slotCount: 3, hotbarSlotCount: 2);
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 12));
            inventory.SetSlot(2, new ItemStack(ItemId.ReedwoodPickaxe, 1));
            InventoryScreenController controller = CreateAttachedController(out VisualElement root);

            controller.Bind(inventory, itemRegistry, targetSelectedHotbarSlotIndex: 1);

            Assert.That(root.Q<Label>("bv-slot-1-label").text,
                Is.EqualTo("x12"));
            Assert.That(root.Q<Label>("bv-slot-2-label").text, Is.Empty);
            Assert.That(root.Q<Label>("bv-pack-slot-1-label").text, Is.EqualTo("x1"));
            Assert.That(root.Q<Label>("bv-hotbar-label").text, Is.EqualTo("Belt 2 / 2"));
        }

        [Test]
        public void PreviewShowsLiveWearOnlyForTheToolBeingInspected()
        {
            ItemRegistry registry = ItemRegistry.CreateDefault();
            var inventory = new Inventory(registry);
            inventory.SetSlot(0, registry.CreateItemStack(ItemId.FlintPickaxe).WithDurability(64));
            inventory.SetSlot(10, registry.CreateItemStack(ItemId.ReedwoodPickaxe).WithDurability(11));
            InventoryScreenController controller = CreateAttachedController(out VisualElement root);
            controller.Bind(inventory, registry);
            Label detail = root.Q<Label>("bv-item-count");
            Assert.That(detail.text, Is.EqualTo("Durability 64 / 90"));
            Assert.That(root.Q<Label>("bv-slot-name").text, Is.Empty);
            controller.ClickSlot(Inventory.DefaultHotbarSlotCount);
            Assert.That(detail.text, Is.EqualTo("Durability 11 / 48"));
            inventory.SetSlot(10, inventory.GetSlot(10).WithDurability(9));
            controller.Refresh();
            Assert.That(detail.text, Is.EqualTo("Durability 9 / 48"));
            controller.ClickSlot(10);
            Assert.That(controller.SelectedSlotIndex, Is.EqualTo(10), "Inspection must not move a stack.");
            Assert.That(detail.text, Is.EqualTo("Durability 9 / 48"));
            controller.ClickSlot(1);
            inventory.SetSlot(1, new ItemStack(ItemId.FieldBandage, 3));
            controller.Refresh();
            Assert.That(detail.text, Is.EqualTo("x3"));
            inventory.ClearSlot(1);
            controller.Refresh();
            Assert.That(detail.text, Is.Empty);
            Assert.That(root.Q<Label>("bv-slot-name").text, Is.Empty);
        }

        [Test]
        public void TheLastBackpackSlotIsAddressableOnTheSamePageAsTheBelt()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var inventory = new Inventory(itemRegistry);
            inventory.SetSlot(43, new ItemStack(ItemId.FieldBandage, 2));
            InventoryScreenController controller = CreateAttachedController(out VisualElement root);

            controller.Bind(inventory, itemRegistry);
            Assert.That(root.Q<Label>("bv-pack-slot-34-label").text, Is.EqualTo("x2"));
            Assert.That(root.Q("bv-next-page"), Is.Null);
            Assert.That(root.Query<Button>(className: "pack-slot").ToList(), Has.Count.EqualTo(44));
            controller.ClickSlot(43);
            Assert.That(controller.SelectedSlotIndex, Is.EqualTo(43));
            Assert.That(inventory.GetSlot(43).Count, Is.EqualTo(2));
        }

        [Test]
        public void SelectsTenthBeltSlot()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var inventory = new Inventory(itemRegistry);
            InventoryScreenController controller = CreateAttachedController(out VisualElement root);

            controller.Bind(inventory, itemRegistry);
            controller.ClickSlot(9);

            Assert.That(controller.SelectedHotbarSlotIndex, Is.EqualTo(9));
            Assert.That(root.Q<Label>("bv-hotbar-label").text,
                Is.EqualTo(UiText.Get("ui.pack.belt", ("slot", 10), ("maximum", 10))));
        }

        [Test]
        public void PackMovesNeedConfirmationAndPreviewMergesSplitsAndSwaps()
        {
            var sync = CreateSurvivalSync();
            var inventory = sync.LocalInventory;
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));
            for (int i = 1; i < 10; ++i)
                inventory.SetSlot(i, new ItemStack(ItemId.WorkPlank, 1));
            inventory.SetSlot(10, new ItemStack(ItemId.FieldBandage, 2));
            InventoryScreenController controller = CreateAttachedController(out VisualElement root);

            controller.ConfigureSurvivalSync(sync);
            sync.EquipHand(false, 0);
            controller.ClickSlot(Inventory.DefaultHotbarSlotCount);
            Assert.That(inventory.GetSlot(0).ItemId, Is.EqualTo(ItemId.BranchwoodLog),
                "Choosing a source only previews it.");
            controller.ClickSlot(10);
            Assert.That(inventory.GetSlot(0).ItemId, Is.EqualTo(ItemId.BranchwoodLog));
            Assert.That(root.Q<Button>("bv-equip-left").enabledSelf, Is.False, "No empty belt slot.");
            var confirm = root.Q<Button>("bv-confirm-transfer");
            controller.BeginMove();
            controller.ClickSlot(0);
            Assert.That(confirm.text, Is.EqualTo("Swap"));
            Assert.That(inventory.GetSlot(0).ItemId, Is.EqualTo(ItemId.BranchwoodLog));
            controller.ConfirmTransfer();
            Assert.That(sync.HandSlot(false), Is.EqualTo(-1));
            Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.FieldBandage, 2)));
            Assert.That(inventory.GetSlot(10), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 1)));
            Assert.That(root.Q<Label>("bv-pack-slot-1-label").text,
                Is.EqualTo("x1"),
                "The visible slot must repaint the swapped-in stack.");
            controller.BeginSplit();
            controller.ClickSlot(1);
            Assert.That(confirm.enabledSelf, Is.False, "Cannot split into another item.");
            controller.ClickSlot(43);
            Assert.That(confirm.text, Is.EqualTo("Split"));
            controller.ConfirmTransfer();
            Assert.That(inventory.GetSlot(43).Count, Is.EqualTo(1));
            controller.BeginMove();
            controller.ClickSlot(0);
            Assert.That(confirm.text, Is.EqualTo("Merge"));
            controller.ConfirmTransfer();
            Assert.That(inventory.GetSlot(43).IsEmpty, Is.True);
            Assert.That(inventory.GetSlot(0).Count, Is.EqualTo(2));
            Assert.That(inventory.CountOf(ItemId.FieldBandage), Is.EqualTo(2));
        }

        [Test]
        public void RenderCacheSkipsRewritesUntilTheSlotActuallyChanges()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var inventory = new Inventory(itemRegistry);
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 12));
            InventoryScreenController controller = CreateAttachedController(out VisualElement root);
            controller.Bind(inventory, itemRegistry);

            Label slotLabel = root.Q<Label>("bv-slot-1-label");
            Label hotbarLabel = root.Q<Label>("bv-hotbar-label");
            string slotTextBefore = slotLabel.text;
            string hotbarTextBefore = hotbarLabel.text;

            controller.Refresh();

            // FormatStack allocates a fresh string every time it runs, so an identical
            // reference proves the render-diff cache skipped the write entirely.
            Assert.That(slotLabel.text, Is.SameAs(slotTextBefore),
                "An unchanged slot must not be reformatted or rewritten.");
            Assert.That(hotbarLabel.text, Is.SameAs(hotbarTextBefore),
                "An unchanged hotbar readout must not be rewritten.");

            // Positive control: a real change must break through the cache.
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 13));
            controller.Refresh();
            Assert.That(slotLabel.text, Is.EqualTo("x13"));
            Assert.That(slotLabel.text, Is.Not.SameAs(slotTextBefore));
        }

        [Test]
        public void SlotNamesStayHiddenWithoutFocusEvenIfArtIsMissing()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var inventory = new Inventory(itemRegistry);
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 12));
            inventory.SetSlot(1, new ItemStack(ItemId.FieldBandage, 2));
            InventoryScreenController controller = CreateAttachedController(out VisualElement root);

            var libraryObject = new GameObject("Icon Library Under Test");
            objectsToDestroy.Add(libraryObject);
            BlockiverseItemIconLibrary library = libraryObject.AddComponent<BlockiverseItemIconLibrary>();
            var texture = new Texture2D(8, 8);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 8f, 8f), new Vector2(0.5f, 0.5f));
            library.Configure(new[] { ItemId.BranchwoodLog.Value }, new[] { sprite });

            controller.ConfigureIconLibrary(library);
            controller.Bind(inventory, itemRegistry);

            VisualElement iconWithSprite = root.Q<VisualElement>("bv-slot-1-icon");
            Assert.That(iconWithSprite.style.backgroundImage.value.sprite, Is.SameAs(sprite));
            Assert.That(iconWithSprite.style.visibility.value, Is.EqualTo(Visibility.Visible));
            Assert.That(root.Q<Label>("bv-slot-1-label").text,
                Is.EqualTo(UiText.Format("ui.common.stack_count", 12)),
                "An icon slot renders only the count.");
            Assert.That(root.Q<Label>("bv-slot-1-label").text, Is.EqualTo("x12"));

            VisualElement iconWithoutSprite = root.Q<VisualElement>("bv-slot-2-icon");
            Assert.That(iconWithoutSprite.style.visibility.value, Is.EqualTo(Visibility.Hidden));
            Assert.That(root.Q<Label>("bv-slot-2-label").text,
                Is.EqualTo("x2"),
                "An art miss must not pin a name in a round slot.");
            Assert.That(root.Q<Label>("bv-slot-name").text, Is.Empty);
            Assert.That(root.Q<Label>("bv-slot-name").style.display.value, Is.EqualTo(DisplayStyle.None));
            Object.DestroyImmediate(sprite);
            Object.DestroyImmediate(texture);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InspectionPreservesTheToolUntilAnExplicitHandIsChosen(bool left)
        {
            var sync = CreateSurvivalSync();
            sync.SetHandFocus(left);
            sync.LocalInventory.SetSlot(1, ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe));
            sync.LocalInventory.SetSlot(3, new ItemStack(ItemId.BerryCluster, 2));
            sync.EquipHand(left, 1);
            var controller = CreateAttachedController(out var root);
            controller.ConfigureSurvivalSync(sync);
            controller.ClickSlot(3);
            Assert.That(controller.SelectedSlotIndex, Is.EqualTo(3));
            Assert.That(sync.HandSlot(left), Is.EqualTo(1));
            controller.Equip(!left);
            Assert.That(sync.HandSlot(!left), Is.EqualTo(3));
            Assert.That(sync.HandSlot(left), Is.EqualTo(1));
            controller.ClickSlot(3);
            Assert.That(root.Q<Button>(left ? "bv-equip-right" : "bv-equip-left").enabledSelf, Is.False);
            sync.LocalInventory.SetSlot(3, new ItemStack(ItemId.BerryCluster, 1));
            controller.Equip(left);
            Assert.That(sync.HandSlot(left), Is.EqualTo(1), "A stale inspection cannot equip a changed stack");
            controller.Refresh();
            controller.Equip(left);
            Assert.That(sync.HandSlot(!left), Is.EqualTo(-1));
            Assert.That(sync.HandSlot(left), Is.EqualTo(3));
            Assert.That(sync.LocalInventory.CountOf(ItemId.BerryCluster), Is.EqualTo(1));
        }

        [Test]
        public void EquipPreviewsBothHandsAndPublishesOnePairOnlyOnDone()
        {
            var sync = CreateSurvivalSync();
            var bag = sync.LocalInventory;
            for (int i = 0; i < 4; i++) bag.SetSlot(i, new ItemStack(ItemId.WorkPlank, 1 + i));
            sync.EquipHand(true, 0);
            sync.EquipHand(false, 1);
            var controller = CreateAttachedController(out var root);
            controller.ConfigureSurvivalSync(sync);
            int changed = 0;
            sync.LocalHotbarSelectionChanged += () => changed++;

            controller.ClickSlot(3);
            controller.BeginEquip();
            controller.PreviewHand(true, 2);
            controller.PreviewHand(false, 3);
            Assert.That(root.Q<Label>("bv-left-choice").text, Does.Contain("Work Plank"));
            Assert.That(sync.HandSlot(true), Is.EqualTo(0));
            Assert.That(sync.HandSlot(false), Is.EqualTo(1));
            Assert.That(changed, Is.Zero);
            controller.CancelTransfer();
            Assert.That(changed, Is.Zero);

            controller.BeginEquip();
            controller.PreviewHand(true, 2);
            controller.ConfirmTransfer();
            Assert.That((sync.HandSlot(true), sync.HandSlot(false)), Is.EqualTo((2, 1)));
            Assert.That(changed, Is.EqualTo(1));
            controller.BeginEquip();
            controller.PreviewHand(true, 1);
            controller.PreviewHand(false, 2);
            controller.ConfirmTransfer();
            Assert.That((sync.HandSlot(true), sync.HandSlot(false)), Is.EqualTo((1, 2)));
            Assert.That(changed, Is.EqualTo(2));
            Assert.That(sync.TryEquipPair(bag.Revision, 1, 2, 0, 0), Is.False);
            Assert.That(sync.TryEquipPair(bag.Revision, 1, 2, 3, 10), Is.False);
            controller.BeginEquip();
            controller.PreviewHand(false, 3);
            bag.ClearSlot(3);
            controller.ConfirmTransfer();
            Assert.That((sync.HandSlot(true), sync.HandSlot(false)), Is.EqualTo((1, 2)));
            Assert.That(changed, Is.EqualTo(2));
        }

        [TestCase(1, 0)]
        [TestCase(2, 1)]
        [TestCase(3, 1)]
        [TestCase(4, 2)]
        [TestCase(5, 2)]
        [TestCase(ItemRegistry.BlockStackSize, ItemRegistry.BlockStackSize / 2)]
        public void SplittingStartsAtHalfAndCannotEmptyTheSource(int total, int half)
        {
            var sync = CreateSurvivalSync();
            sync.LocalInventory.SetSlot(3, new ItemStack(ItemId.WorkPlank, total));
            var controller = CreateAttachedController(out var root);
            controller.ConfigureSurvivalSync(sync);
            controller.ClickSlot(3);
            Assert.That(root.Q<Button>("bv-split").enabledSelf, Is.EqualTo(total > 1));
            controller.BeginSplit();
            var amount = root.Q<Label>("bv-quantity");
            Assert.That(amount.text, Is.EqualTo(half == 0 ? string.Empty : $"{half} / {total}"));
            controller.Adjust(int.MaxValue);
            Assert.That(amount.text, Is.EqualTo(half == 0 ? string.Empty : $"{total - 1} / {total}"));
            controller.CancelTransfer();
            Assert.That(sync.LocalInventory.GetSlot(3).Count, Is.EqualTo(total));
        }

        [Test]
        public void DropPreviewResetsOnCancelReplacementAndEmptySelection()
        {
            var sync = CreateSurvivalSync();
            sync.LocalInventory.SetSlot(3, new ItemStack(ItemId.WorkPlank, 4));
            var controller = CreateAttachedController(out var root);
            controller.ConfigureSurvivalSync(sync);
            var confirm = root.Q<Button>("bv-confirm-transfer");
            controller.ClickSlot(3);
            controller.BeginDrop();
            controller.ClickSlot(3);
            Assert.That(confirm.text, Is.EqualTo("Drop 2"));
            controller.Adjust(99);
            Assert.That(confirm.text, Is.EqualTo("Drop All"));
            controller.Adjust(-1);
            Assert.That(confirm.text, Is.EqualTo("Drop 3"));
            controller.CancelTransfer();
            Assert.That(sync.LocalInventory.GetSlot(3).Count, Is.EqualTo(4));
            controller.BeginDrop();
            Assert.That(confirm.text, Is.EqualTo("Drop 1"));
            sync.LocalInventory.SetSlot(3, new ItemStack(ItemId.Graystone, 3));
            controller.ConfirmTransfer();
            Assert.That(sync.LocalInventory.GetSlot(3).Count, Is.EqualTo(3));
            Assert.That(confirm.enabledSelf, Is.False);
            controller.BeginDrop();
            sync.LocalInventory.ClearSlot(3);
            controller.Refresh();
            Assert.That(confirm.enabledSelf, Is.False);
            Assert.That(confirm.text, Is.Empty);
            Assert.That(root.Q<Label>("bv-quantity").text, Is.Empty);
            Assert.That(root.Q("bv-move"), Is.Null, "Whole stacks move by direct drag.");
            foreach (var name in new[] { "bv-drop", "bv-split", "bv-equip", "bv-equip-left", "bv-equip-right" })
                Assert.That(root.Q<Button>(name).enabledSelf, Is.False, name);
        }

        [Test]
        public void PointingWithTheOtherHandKeepsTheInspectedItemAndTransfer()
        {
            var sync = CreateSurvivalSync();
            var controller = CreateAttachedController(out var root);
            var supply = new Inventory();
            supply.SetSlot(2, ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe));
            supply.SetSlot(4, new ItemStack(ItemId.BerryCluster, 2));
            supply.SetSlot(11, new ItemStack(ItemId.WorkPlank, 4));
            supply.Equip(false, 2);
            supply.Equip(true, 4);
            sync.SetHandFocus(false);
            sync.RestoreLocalInventory(supply, 2);
            controller.ConfigureSurvivalSync(sync);
            controller.ClickSlot(11);
            controller.BeginDrop();
            controller.Adjust(2);
            var confirm = root.Q<Button>("bv-confirm-transfer");
            Assert.That(confirm.text, Is.EqualTo("Drop 3"));
            foreach (bool left in new[] { true, false })
            {
                sync.SetHandFocus(left);
                Assert.That(sync.SelectedHotbarSlotIndex, Is.EqualTo(left ? 4 : 2));
                Assert.That(controller.SelectedSlotIndex, Is.EqualTo(11));
                Assert.That(confirm.text, Is.EqualTo("Drop 3"));
                Assert.That(confirm.enabledSelf, Is.True);
            }
            sync.SetSelectedHotbarSlot(6);
            Assert.That(controller.SelectedSlotIndex, Is.EqualTo(6), "A real Belt change still moves the footer.");
            Assert.That(sync.LocalInventory.GetSlot(11).Count, Is.EqualTo(4));
        }

        [Test]
        public void PackTransferPreservesTheOtherHandsEmptySlot()
        {
            var sync = CreateSurvivalSync();
            var controller = CreateAttachedController(out _);
            controller.ConfigureSurvivalSync(sync);
            foreach (bool left in new[] { true, false })
            {
                sync.SetHandFocus(left);
                var supply = new Inventory();
                supply.SetSlot(2, ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe));
                supply.SetSlot(11, new ItemStack(ItemId.BerryCluster, 2));
                supply.Equip(left, 2);
                supply.Equip(!left, 0);
                sync.RestoreLocalInventory(supply, 2);
                controller.ClickSlot(0);
                controller.ClickSlot(11);
                controller.Equip(left);
                Assert.That(sync.LastCommandResult.Accepted, Is.True);
                Assert.That(sync.HandSlot(left), Is.EqualTo(1));
                Assert.That(sync.HandSlot(!left), Is.Zero);
                Assert.That(sync.LocalInventory.GetSlot(0).IsEmpty, Is.True);
                Assert.That(sync.LocalInventory.GetSlot(2).ItemId, Is.EqualTo(ItemId.FlintPickaxe));
                Assert.That(sync.EquippedItem, Is.EqualTo(new ItemStack(ItemId.BerryCluster, 2)));
                Assert.That(controller.SelectedSlotIndex, Is.EqualTo(1));
                Assert.That(sync.LocalInventory.GetSlot(11).IsEmpty, Is.True);
            }
        }

        [Test]
        public void EatOrUseFromTheBackpackDoesNotDisplaceTheHeldTool()
        {
            var sync = CreateSurvivalSync();
            InventoryScreenController controller = CreateAttachedController(out VisualElement root);
            controller.ConfigureSurvivalSync(sync);
            controller.Bind(sync.LocalInventory);
            var tool = ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe);
            sync.LocalInventory.SetSlot(2, tool);
            sync.LocalInventory.SetSlot(11, new ItemStack(ItemId.FieldBandage, 2));
            controller.ClickSlot(2);
            controller.Equip(false);
            Assert.That(root.Q<Button>("bv-slot-3").ClassListContains("hs-button--selected"), Is.True);
            controller.ClickSlot(11);
            Assert.That(controller.SelectedSlotIndex, Is.EqualTo(11));
            Assert.That(sync.EquippedItem, Is.EqualTo(tool));
            Assert.That(root.Q<Button>("bv-drop").enabledSelf, Is.True);
            Assert.That(root.Q<Button>("bv-consume").text, Is.EqualTo("Use"));
            int consumed = 0;
            sync.ConsumableConsumed += _ => consumed++;
            controller.UseSelected();
            Assert.That(consumed, Is.EqualTo(1));
            Assert.That(sync.EquippedItem, Is.EqualTo(tool));
            Assert.That(sync.LocalInventory.GetSlot(11).Count, Is.EqualTo(1));
            controller.ClickSlot(11);
            controller.Equip(false);
            Assert.That(sync.LastCommandResult.CommandKind, Is.EqualTo(SurvivalCommandKind.SwapSlots));
            Assert.That(sync.SelectedHotbarSlotIndex, Is.Zero, "The first free Belt slot receives the stack.");
            Assert.That(sync.EquippedItem.ItemId, Is.EqualTo(ItemId.FieldBandage));
            Assert.That(sync.LocalInventory.GetSlot(2), Is.EqualTo(tool));
            Assert.That(sync.LocalInventory.GetSlot(11).IsEmpty, Is.True);
            controller.ClickSlot(43);
            sync.SetSelectedHotbarSlot(2);
            Assert.That(controller.SelectedSlotIndex, Is.EqualTo(2), "X/Y move the footer back to the Belt.");
        }

        [Test]
        public void RebindsWhenTheSyncReplacesItsLocalInventoryInstance()
        {
            MultiplayerSurvivalSync sync = CreateSurvivalSync();
            InventoryScreenController controller = CreateAttachedController(out VisualElement root);
            controller.ConfigureSurvivalSync(sync);
            controller.Bind(sync.LocalInventory);

            Inventory first = sync.LocalInventory;
            first.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 3));
            controller.Refresh();
            Assert.That(root.Q<Label>("bv-slot-1-label").text, Does.Contain("x3"));

            // Re-Configure replaces the sync's inventory instance and raises
            // LocalInventoryChanged — the screen must rebind, not keep painting the corpse.
            sync.Configure(null, null, null);

            Assert.That(controller.BoundInventory, Is.SameAs(sync.LocalInventory));
            Assert.That(controller.BoundInventory, Is.Not.SameAs(first));
            Assert.That(root.Q<Label>("bv-slot-1-label").text, Is.Empty,
                "The repaint must come from the replacement inventory.");
        }

        [Test]
        public void SelectionPlaysUiSlotAndHapticTick()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var inventory = new Inventory(itemRegistry, slotCount: 4, hotbarSlotCount: 3);
            InventoryScreenController controller = CreateAttachedController(out _);
            BlockiverseAudioCuePlayer audioCuePlayer = CreateCuePlayer();
            BlockiverseInteractionHaptics haptics = CreateHaptics();
            var playedCues = new List<BlockiverseAudioCue>();
            int clicks = 0;

            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.UiSlot, CreateClip("ui_slot"));
            audioCuePlayer.CuePlayed += (cue, _) => playedCues.Add(cue);
            haptics.UiClickRequested += () => clicks++;

            controller.ConfigureFeedback(audioCuePlayer, haptics);
            controller.Bind(inventory, itemRegistry);
            controller.ClickSlot(1);

            Assert.That(controller.SelectedHotbarSlotIndex, Is.EqualTo(1));
            Assert.That(playedCues, Is.EqualTo(new[] { BlockiverseAudioCue.UiSlot }));
            Assert.That(clicks, Is.EqualTo(1));
        }

        [Test]
        public void RoutedVisibilityPlaysInventoryOpenAndCloseCues()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            InventoryScreenController controller = CreateAttachedController(out _);
            BlockiverseAudioCuePlayer audioCuePlayer = CreateCuePlayer();
            BlockiverseInteractionHaptics haptics = CreateHaptics();
            var playedCues = new List<BlockiverseAudioCue>();

            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.InventoryOpen, CreateClip("inventory_open"));
            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.InventoryClose, CreateClip("inventory_close"));
            audioCuePlayer.CuePlayed += (cue, _) => playedCues.Add(cue);

            controller.ConfigureFeedback(audioCuePlayer, haptics);
            controller.Bind(new Inventory(itemRegistry), itemRegistry);

            controller.SetVisible(true, true);
            controller.SetVisible(false, false);

            Assert.That(playedCues, Is.EqualTo(new[]
            {
                BlockiverseAudioCue.InventoryOpen,
                BlockiverseAudioCue.InventoryClose
            }));
        }

        [Test]
        public void CloseRoutesThroughTheMenuControllerVerb()
        {
            InventoryScreenController controller = CreateRoutedController(out BlockiverseMenuController menu);

            menu.OpenInventoryScreen();
            Assert.That(menu.Router.ActiveScreen.ScreenId, Is.EqualTo(MenuActions.InventoryScreen));

            controller.SimulateClose();

            Assert.That(menu.Router.ActiveScreen.ScreenId, Is.Not.EqualTo(MenuActions.InventoryScreen),
                "Close must pop the inventory route via MenuController.CloseInventoryScreen.");
        }
    }

    // Screen-level tests for the shared-crate flow. There is no uGUI EditMode oracle for the
    // crate panel (its coverage lives in the multiplayer PlayMode suite), so these pin the
    // ported behaviour against the real MultiplayerSurvivalSync host path — the same seam the
    // PlayMode tests submit through, minus the network hop.
    public sealed class CrateScreenEditModeTests
    {
        const string DocumentPath = "Assets/Blockiverse/UI/Documents/CrateScreen.uxml";

        readonly List<GameObject> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
            {
                if (target != null)
                    Object.DestroyImmediate(target);
            }

            objectsToDestroy.Clear();
        }

        CrateScreenController CreateAttachedController(out VisualElement root)
        {
            var gameObject = new GameObject("Crate Screen Under Test");
            objectsToDestroy.Add(gameObject);
            CrateScreenController controller = gameObject.AddComponent<CrateScreenController>();

            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DocumentPath);
            Assert.That(tree, Is.Not.Null, $"Document failed to load: {DocumentPath}");

            root = tree.Instantiate();
            controller.AttachForTest(root);
            return controller;
        }

        MultiplayerSurvivalSync CreateSurvivalSync()
        {
            var gameObject = new GameObject("Survival Sync Under Test");
            objectsToDestroy.Add(gameObject);
            MultiplayerSurvivalSync sync = gameObject.AddComponent<MultiplayerSurvivalSync>();
            sync.Configure(null, null, null);
            return sync;
        }

        BlockiverseAudioCuePlayer CreateCuePlayer()
        {
            GameObject gameObject = new("Audio Cue Player");
            objectsToDestroy.Add(gameObject);
            gameObject.AddComponent<AudioSource>();
            return gameObject.AddComponent<BlockiverseAudioCuePlayer>();
        }

        BlockiverseInteractionHaptics CreateHaptics()
        {
            GameObject gameObject = new("Interaction Haptics");
            objectsToDestroy.Add(gameObject);
            return gameObject.AddComponent<BlockiverseInteractionHaptics>();
        }

        static AudioClip CreateClip(string name)
        {
            return AudioClip.Create(name, 16, 1, 44100, false);
        }

        [Test]
        public void AttachBindsEveryElementAndAnEmptyTreeRefusesToBind()
        {
            CrateScreenController controller = CreateAttachedController(out VisualElement root);

            Assert.That(controller.IsBound, Is.True,
                "Every named element in CrateScreen.uxml must resolve.");
            Assert.That(controller.CallbackRegistrationBalance, Is.EqualTo(1));

            // The title and deposit labels render through UiText against requested keys, so
            // asserting the resolution keeps this test tracking the central table addition.
            Assert.That(root.Q<Label>("bv-title").text, Is.EqualTo("Pack"));
            Assert.That(root.Q<Label>("bv-take").text, Is.EqualTo(UiText.Get("ui.generated.crate.title")));
            Assert.That(root.Q<Label>("bv-belt-heading"), Is.Not.Null);
            Assert.That(root.Q<Label>("bv-title").text, Is.Not.Empty,
                "A do-nothing controller would leave the title blank.");
            Assert.That(root.Q("bv-deposit"), Is.Null);
            Assert.That(root.Q<Label>("bv-store").text, Is.EqualTo("Backpack"));

            bool previous = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                var strayObject = new GameObject("Empty Tree Control");
                objectsToDestroy.Add(strayObject);
                CrateScreenController stray = strayObject.AddComponent<CrateScreenController>();
                stray.AttachForTest(new VisualElement());
                Assert.That(stray.IsBound, Is.False);
            }
            finally
            {
                LogAssert.ignoreFailingMessages = previous;
            }
        }

        [Test]
        public void BindSetsSharedOrOfflineStatusAndPaintsEmptySlots()
        {
            MultiplayerSurvivalSync sync = CreateSurvivalSync();
            CrateScreenController controller = CreateAttachedController(out VisualElement root);

            controller.Bind(sync);
            Assert.That(root.Q<Label>("bv-status").text, Is.EqualTo("Shared crate"));
            Assert.That(root.Q<Label>("bv-status").text, Is.EqualTo(UiText.Get("ui.status.crate.shared")));
            Assert.That(root.Q<Label>("bv-crate-slot-1-label").text, Is.Empty);

            controller.Bind(null);
            Assert.That(root.Q<Label>("bv-status").text, Is.EqualTo(UiText.Get("ui.status.crate.offline")));
        }

        [Test]
        public void DepositFromTheBackpackMovesTheWholeStackAndReportsSuccess()
        {
            MultiplayerSurvivalSync sync = CreateSurvivalSync();
            var held = new ItemStack(ItemId.BranchwoodLog, 5);
            sync.LocalInventory.SetSlot(43, held);
            sync.SetSelectedHotbarSlot(2);
            CrateScreenController controller = CreateAttachedController(out VisualElement root);
            controller.Bind(sync);
            int crateChangedCount = 0;
            controller.CrateChanged += () => crateChangedCount++;

            SurvivalCommandResult result = controller.DepositSlot(43);
            Assert.That(sync.SelectedHotbarSlotIndex, Is.EqualTo(2));

            Assert.That(result.Accepted, Is.True, result.FailureReason.ToString());
            Assert.That(sync.SharedCrateInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(5));
            Assert.That(sync.LocalInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(0));
            Assert.That(crateChangedCount, Is.EqualTo(1));

            Label status = root.Q<Label>("bv-status");
            Assert.That(status.text, Is.EqualTo(UiText.Get("ui.status.transfer.stored")));
            Assert.That(status.text, Does.Not.Contain(ItemRegistry.Default.Get(ItemId.BranchwoodLog).Name));
            Assert.That(status.ClassListContains("hs-status--confirmed"), Is.True,
                "An accepted transfer carries the confirmed signal alongside the message.");
            Assert.That(root.Q<Label>("bv-crate-slot-1-label").text, Is.EqualTo(UiText.Format("ui.common.stack_count", 5)),
                "The crate slot must repaint the deposited stack.");
        }

        [Test]
        public void DepositWithNothingHeldRefusesWithoutTouchingTheCrate()
        {
            MultiplayerSurvivalSync sync = CreateSurvivalSync();
            CrateScreenController controller = CreateAttachedController(out VisualElement root);
            controller.Bind(sync);
            int crateChangedCount = 0;
            controller.CrateChanged += () => crateChangedCount++;

            SurvivalCommandResult result = controller.DepositSlot(0);

            Assert.That(result.Accepted, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.InvalidTransfer));
            Assert.That(crateChangedCount, Is.EqualTo(0));
            Assert.That(root.Q<Label>("bv-status").text, Is.EqualTo(UiText.Get("ui.pack.empty")));
        }

        [Test]
        public void WithdrawReturnsTheStackAndEmptySlotsAreRefused()
        {
            MultiplayerSurvivalSync sync = CreateSurvivalSync();
            sync.SharedCrateInventory.SetSlot(0, new ItemStack(ItemId.FieldBandage, 2));
            CrateScreenController controller = CreateAttachedController(out VisualElement root);
            controller.Bind(sync);
            int crateChangedCount = 0;
            controller.CrateChanged += () => crateChangedCount++;

            SurvivalCommandResult withdraw = controller.WithdrawSlot(0);

            Assert.That(withdraw.Accepted, Is.True, withdraw.FailureReason.ToString());
            Assert.That(sync.LocalInventory.CountOf(ItemId.FieldBandage), Is.EqualTo(2));
            Assert.That(sync.SharedCrateInventory.CountOf(ItemId.FieldBandage), Is.EqualTo(0));
            Assert.That(crateChangedCount, Is.EqualTo(1));
            Assert.That(root.Q<Label>("bv-status").text, Is.EqualTo(UiText.Get("ui.status.transfer.taken")));
            Assert.That(root.Q<Label>("bv-slot-name").text, Is.Empty);
            Assert.That(root.Q<Label>("bv-crate-slot-1-label").text, Is.Empty,
                "The emptied slot must repaint.");

            SurvivalCommandResult emptyWithdraw = controller.WithdrawSlot(1);

            Assert.That(emptyWithdraw.Accepted, Is.False);
            Assert.That(emptyWithdraw.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.SharedCrateEmpty));
            Assert.That(crateChangedCount, Is.EqualTo(1), "A refused withdraw must not raise CrateChanged.");
            Assert.That(root.Q<Label>("bv-status").text, Is.EqualTo(UiText.Get("ui.status.crate.empty_slot")));

            // Out-of-range indices reject silently, exactly like the uGUI panel.
            string statusBefore = root.Q<Label>("bv-status").text;
            SurvivalCommandResult outOfRange = controller.WithdrawSlot(99);
            Assert.That(outOfRange.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.InvalidTransfer));
            Assert.That(root.Q<Label>("bv-status").text, Is.EqualTo(statusBefore));
        }

        [Test]
        public void HostRejectedDepositShowsRejectionAndRaisesNoCrateChanged()
        {
            MultiplayerSurvivalSync sync = CreateSurvivalSync();
            // Fill every crate slot with a different item: zero capacity for the deposit, so
            // the host path rejects with InventoryFull — a real host rejection, not a local
            // pre-check, which is exactly the path matrix §4 item 2 protects.
            for (int i = 0; i < sync.SharedCrateInventory.SlotCount; i++)
                sync.SharedCrateInventory.SetSlot(i, new ItemStack(ItemId.FieldBandage, 1));
            sync.LocalInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 5));
            sync.SetSelectedHotbarSlot(0);
            CrateScreenController controller = CreateAttachedController(out VisualElement root);
            controller.Bind(sync);
            int crateChangedCount = 0;
            controller.CrateChanged += () => crateChangedCount++;

            SurvivalCommandResult result = controller.DepositSlot(0);

            Assert.That(result.Accepted, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.InventoryFull));
            Assert.That(crateChangedCount, Is.EqualTo(0),
                "CrateChanged fires ONLY on Accepted — never on a rejection.");
            Assert.That(sync.LocalInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(5),
                "A rejected deposit must not mutate the player inventory.");

            Label status = root.Q<Label>("bv-status");
            Assert.That(status.text, Is.EqualTo(UiText.Get("ui.status.crate.transfer_rejected")));
            Assert.That(status.ClassListContains("hs-status--rejected"), Is.True);
            Assert.That(status.ClassListContains("hs-status--confirmed"), Is.False);
        }

        [Test]
        public void SharedCratePlaysOneLidCuePerVisibilityChange()
        {
            CrateScreenController controller = CreateAttachedController(out _);
            BlockiverseAudioCuePlayer audio = CreateCuePlayer();
            var heard = new List<BlockiverseAudioCue>();
            audio.ConfigureClip(BlockiverseAudioCue.ContainerOpen, CreateClip("container_open"));
            audio.ConfigureClip(BlockiverseAudioCue.ContainerClose, CreateClip("container_close"));
            audio.CuePlayed += (cue, _) => heard.Add(cue);
            controller.ConfigureFeedback(audio, CreateHaptics());
            controller.Bind(CreateSurvivalSync());
            controller.SetVisible(true, true);
            controller.SetVisible(true, false);
            controller.SetVisible(true, true);
            controller.SetVisible(false, false);
            controller.SetVisible(false, false);
            Assert.That(heard, Is.EqualTo(new[] { BlockiverseAudioCue.ContainerOpen, BlockiverseAudioCue.ContainerClose }));
        }

        [Test]
        public void TransfersPlayUiSwapOnSuccessAndToolWrongOnRefusal()
        {
            MultiplayerSurvivalSync sync = CreateSurvivalSync();
            sync.LocalInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 5));
            sync.SetSelectedHotbarSlot(0);
            CrateScreenController controller = CreateAttachedController(out _);
            BlockiverseAudioCuePlayer audioCuePlayer = CreateCuePlayer();
            BlockiverseInteractionHaptics haptics = CreateHaptics();
            var playedCues = new List<BlockiverseAudioCue>();

            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.UiSwap, CreateClip("ui_swap"));
            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.ToolWrong, CreateClip("tool_wrong"));
            audioCuePlayer.CuePlayed += (cue, _) => playedCues.Add(cue);

            controller.ConfigureFeedback(audioCuePlayer, haptics);
            controller.Bind(sync);

            controller.DepositSlot(0);
            controller.DepositSlot(0);

            // First deposit succeeds (UiSwap); the hand is then empty, so the second is
            // refused before submission (ToolWrong).
            Assert.That(playedCues, Is.EqualTo(new[]
            {
                BlockiverseAudioCue.UiSwap,
                BlockiverseAudioCue.ToolWrong
            }));
        }

        [Test]
        public void SharedCrateSnapshotsRepaintTheSlots()
        {
            MultiplayerSurvivalSync sync = CreateSurvivalSync();
            CrateScreenController controller = CreateAttachedController(out VisualElement root);
            controller.Bind(sync);

            sync.SharedCrateInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 7));
            controller.Refresh();
            Assert.That(root.Q<Label>("bv-crate-slot-1-label").text, Is.EqualTo(UiText.Format("ui.common.stack_count", 7)));

            // Re-Configure replaces the crate mirror with a fresh empty one and raises
            // SharedCrateChanged — the same signal a client receives with a host snapshot.
            // Only the screen's subscription can flip the painted slot back to Empty here;
            // a controller that never subscribed would keep showing the stale stack.
            sync.Configure(null, null, null);

            Assert.That(root.Q<Label>("bv-crate-slot-1-label").text, Is.Empty,
                "SharedCrateChanged must repaint the slots from the current mirror.");
        }

        [Test]
        public void CloseRoutesThroughTheMenuControllerVerb()
        {
            var hostObject = new GameObject("Toolkit Host Under Test");
            objectsToDestroy.Add(hostObject);
            UiToolkitMenuHost host = hostObject.AddComponent<UiToolkitMenuHost>();
            BlockiverseMenuController menu = hostObject.AddComponent<BlockiverseMenuController>();
            host.Configure(menu);
            menu.RegisterFrontend(host);

            CrateScreenController controller = CreateAttachedController(out _);
            controller.ConfigureHost(host);

            menu.Router.PushScreen(new ScreenRoute(MenuActions.StationCrateScreen));
            Assert.That(menu.Router.ActiveScreen.ScreenId, Is.EqualTo(MenuActions.StationCrateScreen));

            controller.SimulateClose();

            Assert.That(menu.Router.ActiveScreen.ScreenId, Is.Not.EqualTo(MenuActions.StationCrateScreen),
                "Close must pop the crate route via MenuController.CloseStationCrateScreen.");
        }

        [Test]
        public void SharedCrateStartsAtItsOwnSizeAndExpandsForLargerPhysicalContainers()
        {
            var sync = CreateSurvivalSync();
            var screen = CreateAttachedController(out var root);
            screen.Bind(sync);
            Assert.That(root.Q("bv-crate-slot-13"), Is.Null);
            var locker = new Inventory(ItemRegistry.Default, 48, 0);
            locker.SetSlot(47, new ItemStack(ItemId.FieldBandage, 3));
            screen.OpenContainer(sync, default, locker);
            Assert.That(root.Q<Label>("bv-crate-slot-48-label").text, Is.EqualTo("x3"));
            Assert.That(root.Q("bv-page-next"), Is.Null);
        }

        [Test]
        public void TheSharedCrateShowsTwelveSlotsAndTheEntirePack()
        {
            CrateScreenController controller = CreateAttachedController(out VisualElement root);

            for (int i = 1; i <= Inventory.SharedCrateSlotCount; i++)
            {
                Assert.That(root.Q<Button>("bv-crate-slot-" + i), Is.Not.Null,
                    $"bv-crate-slot-{i} is missing from CrateScreen.uxml.");
            }

            Assert.That(controller.IsBound, Is.True);
        }

        [Test]
        public void TransfersOnlyMoveThePointedStackEvenWhenTheToolKindRepeats()
        {
            MultiplayerSurvivalSync sync = CreateSurvivalSync();
            var first = new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(11);
            var other = first.WithDurability(7);
            sync.LocalInventory.SetSlot(0, first);
            sync.LocalInventory.SetSlot(3, other);
            sync.SetSelectedHotbarSlot(3);
            sync.SharedCrateInventory.SetSlot(0, first);
            CrateScreenController screen = CreateAttachedController(out VisualElement root);
            screen.Bind(sync);
            Assert.That(screen.DepositSlot(3).Accepted, Is.True);
            Assert.That(sync.LocalInventory.GetSlot(0), Is.EqualTo(first));
            Assert.That(sync.LocalInventory.GetSlot(3).IsEmpty, Is.True);
            Assert.That(sync.SharedCrateInventory.GetSlot(1), Is.EqualTo(other));
            Assert.That(root.Q<Button>("bv-crate-slot-2").text, Is.Empty);
            Assert.That(root.Q<Label>("bv-slot-name").text, Is.Empty);

            // A stale LAN request must never take the replacement stack.
            Assert.That(sync.TrySubmitCrateWithdraw(1, first, out _).Accepted, Is.False);
            Assert.That(sync.SharedCrateInventory.GetSlot(1), Is.EqualTo(other));
            Assert.That(screen.WithdrawSlot(1).Item, Is.EqualTo(other));
            Assert.That(sync.SharedCrateInventory.GetSlot(0), Is.EqualTo(first));
            Assert.That(sync.SharedCrateInventory.GetSlot(1).IsEmpty, Is.True);
            Assert.That(sync.LocalInventory.CountOf(first.ItemId), Is.EqualTo(2));
        }

        [Test]
        public void AStackInTheLastSlotIsVisibleAndWithdrawable()
        {
            // The exact failure Codex described, reproduced end to end: something lands past
            // slot 4 and the player needs to get it back. Slot index 11 is the crate's LAST slot
            // (12 slots, zero-based) -- the one furthest from ever being reachable under the old
            // 4-element limit.
            MultiplayerSurvivalSync sync = CreateSurvivalSync();
            var stack = new ItemStack(ItemId.BranchwoodLog, 3);
            sync.SharedCrateInventory.SetSlot(11, stack);

            CrateScreenController controller = CreateAttachedController(out VisualElement root);
            controller.Bind(sync);

            Assert.That(root.Q<Label>("bv-crate-slot-12-label").text, Is.EqualTo(UiText.Format("ui.common.stack_count", 3)),
                "Slot 12 must render the stack deposited there.");

            SurvivalCommandResult result = controller.WithdrawSlot(11);

            Assert.That(result.Accepted, Is.True, result.FailureReason.ToString());
            Assert.That(sync.SharedCrateInventory.GetSlot(11).IsEmpty, Is.True);
            Assert.That(sync.LocalInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(3));
        }
    }
}
