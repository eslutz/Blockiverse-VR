using System;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.InventoryScreen, "Assets/Blockiverse/UI/Documents/InventoryScreen.uxml",
        1000, 760, UiToolkitPlacementProfile.Menu)]
    public sealed class InventoryScreenController : PackScreenController
    {
        readonly JournalTransferSlots slots = new();
        Label hotbarLabel, needs, itemCount, hint, selectedName;
        VisualElement itemPreview;
        Button consume, wear, equipLeft, equipRight, dropOne, close;
        UiBoundAction<(int, ItemStack, ulong)> equipLeftAction, equipRightAction;
        SurvivalVitalsRuntime vitals;
        BlockiverseItemIconLibrary iconLibrary;
        MultiplayerSurvivalSync survivalSync;
        Inventory inventory;
        ItemRegistry itemRegistry = ItemRegistry.Default;
        int selectedHotbarSlotIndex;
        int backpackSelection = -1;
        int swapDestination = -1;
        int lastHunger = -1, lastThirst = -1;
        float nextNeedsRefresh, clearStatusAt, guardDeadline;
        uint pendingRequest;
        bool guardPending;
        string statusKey;

        public override string ScreenId => MenuActions.InventoryScreen;
        public Inventory BoundInventory => inventory;
        public int SelectedHotbarSlotIndex => selectedHotbarSlotIndex;
        public int SelectedSlotIndex => backpackSelection >= 0 ? backpackSelection : selectedHotbarSlotIndex;
        public event Action<int> SelectionChanged;

        bool IsLiveInventory => survivalSync != null && ReferenceEquals(inventory, survivalSync.LocalInventory);
        bool Busy => pendingRequest != 0 || guardPending;
        bool CanAct => !Busy && IsLiveInventory && survivalSync.Capabilities.HasInventory;
        int Worn => survivalSync != null ? survivalSync.Journal?.bodySlot ?? -1 : -1;
        ItemStack Selected => inventory != null && SelectedSlotIndex < inventory.SlotCount
            ? inventory.GetSlot(SelectedSlotIndex) : ItemStack.Empty;

        public void ConfigureIconLibrary(BlockiverseItemIconLibrary library)
        {
            iconLibrary = library;
            slots.Invalidate();
        }

        public void ConfigureSurvivalSync(MultiplayerSurvivalSync sync)
        {
            if (survivalSync != null)
            {
                survivalSync.LocalInventoryChanged -= OnInventoryChanged;
                survivalSync.LocalHotbarSelectionChanged -= OnBeltChanged;
                survivalSync.CommandFeedback -= OnHostReply;
                survivalSync.NpcFeedback -= OnGuardReply;
                survivalSync.JournalChanged -= OnGearChanged;
            }
            if (survivalSync != sync)
            {
                pendingRequest = 0;
                swapDestination = -1;
                guardPending = false;
                statusKey = null;
            }
            survivalSync = sync;
            if (survivalSync == null) return;
            survivalSync.LocalInventoryChanged += OnInventoryChanged;
            survivalSync.LocalHotbarSelectionChanged += OnBeltChanged;
            survivalSync.CommandFeedback += OnHostReply;
            survivalSync.NpcFeedback += OnGuardReply;
            survivalSync.JournalChanged += OnGearChanged;
            OnInventoryChanged();
        }

        public void Bind(Inventory targetInventory, ItemRegistry registry = null, int targetSelectedHotbarSlotIndex = 0)
        {
            inventory = targetInventory ?? throw new ArgumentNullException(nameof(targetInventory));
            itemRegistry = registry ?? ItemRegistry.Default;
            SlotNames.Clear();
            slots.Invalidate();
            // Opening a screen is observational. A belt cursor can represent an empty hand.
            if (IsLiveInventory) OnBeltChanged();
            else SetSelectedHotbarSlotIndex(targetSelectedHotbarSlotIndex);
            Refresh();
        }

        public void SetSelectedHotbarSlotIndex(int slotIndex)
        {
            if (slotIndex < 0 || (inventory != null && slotIndex >= Math.Max(1, inventory.HotbarSlotCount)))
                throw new ArgumentOutOfRangeException(nameof(slotIndex));
            if (IsLiveInventory) survivalSync.SetSelectedHotbarSlot(slotIndex);
            InspectBeltSlot(slotIndex);
        }

        void InspectBeltSlot(int slotIndex)
        {
            backpackSelection = -1;
            selectedHotbarSlotIndex = slotIndex;
            SelectionChanged?.Invoke(slotIndex);
            Refresh();
        }

        void OnBeltChanged()
        {
            if (!IsLiveInventory) return;
            if (selectedHotbarSlotIndex != survivalSync.SelectedHotbarSlotIndex)
            {
                selectedHotbarSlotIndex = survivalSync.SelectedHotbarSlotIndex;
                backpackSelection = -1;
            }
            Refresh();
        }

        void OnInventoryChanged()
        {
            if (survivalSync == null) return;
            if (!IsLiveInventory)
                Bind(survivalSync.LocalInventory, itemRegistry, survivalSync.SelectedHotbarSlotIndex);
            else Refresh();
        }

        void OnGearChanged()
        {
            if (IsVisible) Refresh();
        }

        public void Refresh()
        {
            if (hotbarLabel == null || inventory == null) return;
            slots.DrawPack(inventory, itemRegistry, iconLibrary, !Busy, selectedHotbarSlotIndex, backpackSelection, Worn);
            SlotNames.Refresh();
            SetTextIfChanged(hotbarLabel, UiText.Get("ui.pack.belt", ("slot", selectedHotbarSlotIndex + 1),
                ("maximum", inventory.HotbarSlotCount)));
            RefreshDetail();
            RefreshNeeds();
        }

        string Intent(int slot, ItemStack stack) => UiText.Get(slot < inventory.HotbarSlotCount
            ? "ui.pack.select" : slot == backpackSelection ? "ui.pack.to_belt" : "ui.pack.select");

        string PreviewQuantity(ItemStack stack)
        {
            if (stack.IsEmpty) return string.Empty;
            if (stack.Durability > 0 && itemRegistry.TryGet(stack.ItemId, out var item) && item.MaxDurability > 0)
                return UiText.Get("ui.journal.durability", ("current", stack.Durability), ("maximum", item.MaxDurability));
            return UiText.Format("ui.common.stack_count", stack.Count);
        }

        void RefreshDetail()
        {
            if (consume == null || wear == null || itemPreview == null) return;
            var stack = Selected;
            bool valid = !stack.IsEmpty && itemRegistry.TryGet(stack.ItemId, out _);
            var item = valid ? itemRegistry.Get(stack.ItemId) : null;
            bool food = valid && item.Kind == ItemKind.Consumable;
            int guard = valid ? FieldGear.GuardPercent(stack.ItemId) : 0;
            bool worn = guard > 0 && Worn == SelectedSlotIndex;
            JournalItemArt.Apply(itemPreview, JournalItemArt.Resolve(iconLibrary, stack.ItemId));
            SetTextIfChanged(selectedName, valid ? item.Name : UiText.Get("ui.pack.empty"));
            SetTextIfChanged(itemCount, PreviewQuantity(stack));
            string message = Busy ? "ui.status.inventory.waiting" : statusKey;
            hint.text = message != null ? UiText.Get(message) :
                backpackSelection >= 0 && valid ? UiText.Get("ui.pack.again") :
                guard > 0 ? UiText.Get("ui.pack.protect", ("amount", guard)) : UiText.Get("ui.pack.inspect");
            consume.style.display = food ? DisplayStyle.Flex : DisplayStyle.None;
            consume.text = UiText.Get(food && stack.ItemId != ItemId.FieldBandage && !ConsumableEffects.ReturnsFlask(stack.ItemId)
                ? "ui.pack.eat" : "ui.action.inventory.use");
            consume.SetEnabled(CanAct && food);
            wear.style.display = guard > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            wear.text = UiText.Get(worn ? "ui.pack.remove" : "ui.pack.wear");
            wear.SetEnabled(CanAct && guard > 0 && (worn || stack.Durability > 0));
            bool beltItem = valid && SelectedSlotIndex < inventory.HotbarSlotCount;
            var key = (SelectedSlotIndex, stack, inventory.Revision);
            equipLeftAction?.Bind(key);
            equipRightAction?.Bind(key);
            equipLeft.SetEnabled(CanAct && beltItem && survivalSync.HandSlot(true) != SelectedSlotIndex);
            equipRight.SetEnabled(CanAct && beltItem && survivalSync.HandSlot(false) != SelectedSlotIndex);
            dropOne.SetEnabled(CanAct && valid);
        }

        void Update()
        {
            if (!IsVisible) return;
            if ((pendingRequest != 0 && (survivalSync == null || !survivalSync.IsAwaitingHost(pendingRequest))) ||
                (guardPending && Time.unscaledTime >= guardDeadline))
            {
                pendingRequest = 0;
                swapDestination = -1;
                guardPending = false;
                ReportStatus("ui.status.inventory.unconfirmed");
                Refresh();
            }
            if (statusKey != null && Time.unscaledTime >= clearStatusAt)
            {
                statusKey = null;
                RefreshDetail();
            }
            if (Time.unscaledTime >= nextNeedsRefresh)
            {
                nextNeedsRefresh = Time.unscaledTime + .5f;
                RefreshNeeds();
            }
        }

        void RefreshNeeds()
        {
            if (needs == null)
                return;
            if (vitals == null || !vitals.IsSurvivalModeActive)
            {
                needs.text = string.Empty;
                lastHunger = lastThirst = -1;
                return;
            }

            var status = vitals.SurvivalVitalsView;
            if (status.Hunger == lastHunger && status.Thirst == lastThirst)
                return;
            lastHunger = status.Hunger;
            lastThirst = status.Thirst;
            needs.text = UiText.Get("ui.journal.needs", ("hunger", lastHunger), ("thirst", lastThirst));
        }

        // Slots in this API, the footer and host commands use the inventory's logical index.
        public void ClickSlot(int slot)
        {
            if (Busy || inventory == null || slot < 0 || slot >= inventory.SlotCount) return;
            statusKey = null;
            if (slot < inventory.HotbarSlotCount)
            {
                // Inspecting a stack must leave both hands intact until the destination is known.
                InspectBeltSlot(slot);
            }
            else if (slot == backpackSelection && !inventory.GetSlot(slot).IsEmpty)
            {
                MoveToBelt();
                return;
            }
            else
            {
                backpackSelection = slot;
                Refresh();
            }
            PlayUiFeedback(BlockiverseAudioCue.UiSlot);
        }

        void MoveToBelt()
        {
            if (inventory.HotbarSlotCount == 0 || (survivalSync != null && !CanAct)) return;
            swapDestination = selectedHotbarSlotIndex;
            int reserved = IsLiveInventory ? survivalSync.OtherHandSlot : -1;
            for (int i = 0; i < inventory.HotbarSlotCount; ++i)
            {
                if (i == reserved || !inventory.GetSlot(i).IsEmpty) continue;
                swapDestination = i;
                break;
            }
            if (IsLiveInventory)
            {
                ReportAction(survivalSync.TrySubmitSwapSlots(backpackSelection, swapDestination, out _,
                    equipFromPack: true));
                return;
            }
            inventory.SwapSlots(backpackSelection, swapDestination);
            FinishSwap();
        }

        void FinishSwap()
        {
            int destination = swapDestination;
            swapDestination = -1;
            // The transfer committed the original hand. A late reply can only update the cursor.
            InspectBeltSlot(destination);
            PlayUiFeedback(BlockiverseAudioCue.UiSwap);
        }

        public void UseSelected()
        {
            if (CanAct && !Selected.IsEmpty && itemRegistry.TryGet(Selected.ItemId, out var item) &&
                item.Kind == ItemKind.Consumable)
                ReportAction(survivalSync.TrySubmitUseConsumable(out _, SelectedSlotIndex));
        }

        void EquipLeft() => Equip(true);
        void EquipRight() => Equip(false);

        public void Equip(bool left)
        {
            if (!CanAct || Selected.IsEmpty || SelectedSlotIndex >= inventory.HotbarSlotCount ||
                !(left ? equipLeftAction : equipRightAction).Matches((SelectedSlotIndex, Selected, inventory.Revision))) return;
            survivalSync.EquipHand(left, SelectedSlotIndex);
            Refresh();
        }

        public void DropOne()
        {
            if (CanAct && !Selected.IsEmpty)
                ReportAction(survivalSync.TrySubmitDropOne(SelectedSlotIndex, out _));
        }

        public void ToggleGuard()
        {
            if (!CanAct || Selected.IsEmpty || FieldGear.GuardPercent(Selected.ItemId) == 0) return;
            guardPending = true;
            guardDeadline = Time.unscaledTime + 3f;
            int slot = Worn == SelectedSlotIndex ? -1 : SelectedSlotIndex;
            if (!survivalSync.TryInteractNpc(slot, NpcRequest.EquipGuard) && guardPending)
            {
                guardPending = false;
                ReportStatus("ui.status.inventory.failed");
            }
            Refresh();
        }

        void OnGuardReply(NpcResult result)
        {
            if (!guardPending || result.Actor != 0) return;
            guardPending = false;
            if (!result.Accepted) ReportStatus("ui.status.inventory.failed");
            if (IsVisible) PlayUiFeedback(result.Accepted ? BlockiverseAudioCue.UiSwap : BlockiverseAudioCue.ToolWrong);
            Refresh();
        }

        void OnHostReply(SurvivalCommandResult result, BlockPosition _)
        {
            if (pendingRequest == 0 || pendingRequest != result.RequestId) return;
            ReportAction(result);
        }

        void ReportAction(SurvivalCommandResult result)
        {
            pendingRequest = result.PendingHostValidation ? result.RequestId : 0;
            statusKey = null;
            if (pendingRequest == 0)
            {
                if (result.Accepted && result.CommandKind == SurvivalCommandKind.SwapSlots && swapDestination >= 0)
                    FinishSwap();
                else if (!result.Accepted)
                {
                    swapDestination = -1;
                    ReportStatus(result.FailureReason == SurvivalCommandFailureReason.NoConsumableBenefit
                        ? "ui.status.inventory.not_needed" : "ui.status.inventory.failed");
                    PlayUiFeedback(BlockiverseAudioCue.ToolWrong);
                }
            }
            Refresh();
        }

        void ReportStatus(string key)
        {
            statusKey = key;
            clearStatusAt = Time.unscaledTime + 3f;
        }

        protected override bool OnAttach(VisualElement root)
        {
            bool found = slots.Attach(root);
            hotbarLabel = Require<Label>(root, "bv-hotbar-label", ref found);
            needs = Require<Label>(root, "bv-needs", ref found);
            itemCount = Require<Label>(root, "bv-item-count", ref found);
            hint = Require<Label>(root, "bv-item-hint", ref found);
            selectedName = Require<Label>(root, "bv-item-name", ref found);
            itemPreview = Require<VisualElement>(root, "bv-item-preview", ref found);
            consume = Require<Button>(root, "bv-consume", ref found);
            wear = Require<Button>(root, "bv-wear", ref found);
            equipLeft = Require<Button>(root, "bv-equip-left", ref found);
            equipRight = Require<Button>(root, "bv-equip-right", ref found);
            dropOne = Require<Button>(root, "bv-drop-one", ref found);
            close = Require<Button>(root, "bv-close", ref found);
            lastHunger = lastThirst = -1;
            if (found) Refresh();
            return found;
        }

        protected override void OnRegisterCallbacks()
        {
            base.OnRegisterCallbacks();
            slots.Register(SlotNames, ClickSlot, null, Intent);
            if (consume != null) consume.clicked += UseSelected;
            if (wear != null) wear.clicked += ToggleGuard;
            if (equipLeft != null) equipLeftAction = new(equipLeft, EquipLeft);
            if (equipRight != null) equipRightAction = new(equipRight, EquipRight);
            if (inventory != null) RefreshDetail();
            if (dropOne != null) dropOne.clicked += DropOne;
            if (close != null) close.clicked += SimulateClose;
            if (LocalizationSettings.HasSettings) GameTextTable.Ready += LocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            base.OnUnregisterCallbacks();
            slots.Unregister();
            if (consume != null) consume.clicked -= UseSelected;
            if (wear != null) wear.clicked -= ToggleGuard;
            equipLeftAction?.Unbind();
            equipRightAction?.Unbind();
            equipLeftAction = equipRightAction = null;
            if (dropOne != null) dropOne.clicked -= DropOne;
            if (close != null) close.clicked -= SimulateClose;
            if (LocalizationSettings.HasSettings) GameTextTable.Ready -= LocaleChanged;
        }

        public void SimulateClose() => MenuController?.CloseInventoryScreen();

        void LocaleChanged(Locale _)
        {
            slots.Invalidate();
            lastHunger = lastThirst = -1;
            Refresh();
        }

        protected override void OnDetach()
        {
            slots.Detach();
            hotbarLabel = needs = itemCount = hint = selectedName = null;
            itemPreview = null;
            consume = wear = equipLeft = equipRight = dropOne = close = null;
        }

        protected override void OnShown()
        {
            if (vitals == null) vitals = FindNetworkComponent<SurvivalVitalsRuntime>();
            if (iconLibrary == null) iconLibrary = FindRigComponent<BlockiverseItemIconLibrary>();
            if (survivalSync == null) ConfigureSurvivalSync(FindNetworkComponent<MultiplayerSurvivalSync>());
            if (inventory == null) Bind(new Inventory(itemRegistry));
            if (IsLiveInventory) selectedHotbarSlotIndex = survivalSync.SelectedHotbarSlotIndex;
            statusKey = null;
            Refresh();
            PlayUiFeedback(BlockiverseAudioCue.InventoryOpen);
        }

        protected override void OnHidden()
        {
            backpackSelection = -1;
            statusKey = null;
            if (MenuController == null || MenuController.Router.AllowWorldInput)
                PlayUiFeedback(BlockiverseAudioCue.InventoryClose);
        }

        void OnDestroy() => ConfigureSurvivalSync(null);

        static void SetTextIfChanged(Label label, string text)
        {
            if (label != null && !string.Equals(label.text, text, StringComparison.Ordinal))
                label.text = text;
        }
    }
}
