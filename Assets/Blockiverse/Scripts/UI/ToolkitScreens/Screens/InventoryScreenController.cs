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
        PackScreenController.Width, PackScreenController.Height, UiToolkitPlacementProfile.Menu)]
    public sealed partial class InventoryScreenController : PackScreenController
    {
        readonly JournalTransferSlots slots = new();
        Label hotbarLabel, needs, itemCount, hint, selectedName;
        VisualElement itemPreview;
        Button consume, wear, close;
        Button split, drop, less, more, all, cancel, confirm;
        Label amount;
        enum Edit { None, Move, Split, Carry, Drop, Equip, Refuel }
        Edit editing;
        int quantity, sourceSlot, destination = -1;
        ulong sourceRevision;
        UiBoundAction<(Edit, int, int, int, ulong, int, int)> confirmAction;
        SurvivalVitalsRuntime vitals;
        BlockiverseItemIconLibrary iconLibrary;
        MultiplayerSurvivalSync survivalSync;
        Inventory inventory;
        ItemRegistry itemRegistry = ItemRegistry.Default;
        int selectedHotbarSlotIndex;
        int backpackSelection = -1;
        bool pointerLeft;
        int swapDestination = -1;
        int lastHunger = -1, lastThirst = -1;
        float nextNeedsRefresh, clearStatusAt, guardDeadline;
        uint pendingRequest;
        bool resumeEquipAfterMove;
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
                resumeEquipAfterMove = false;
                swapDestination = -1;
                guardPending = false;
                statusKey = null;
            }
            survivalSync = sync;
            if (survivalSync == null) return;
            pointerLeft = survivalSync.FocusIsLeft;
            survivalSync.LocalInventoryChanged += OnInventoryChanged;
            survivalSync.LocalHotbarSelectionChanged += OnBeltChanged;
            survivalSync.CommandFeedback += OnHostReply;
            survivalSync.NpcFeedback += OnGuardReply;
            survivalSync.JournalChanged += OnGearChanged;
            OnInventoryChanged();
        }

        public void Bind(Inventory targetInventory, ItemRegistry registry = null, int targetSelectedHotbarSlotIndex = 0)
        {
            ResetTransfer();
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
            if (!IsLiveInventory || committingHands) return;
            // Pointing with the other hand changes which Belt slot is held. It is not
            // a choice in Pack, so keep the inspected item and any transfer in progress.
            bool pointerChanged = pointerLeft != survivalSync.FocusIsLeft;
            pointerLeft = survivalSync.FocusIsLeft;
            if (!pointerChanged && selectedHotbarSlotIndex != survivalSync.SelectedHotbarSlotIndex)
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
            if (committingHands || hotbarLabel == null || inventory == null) return;
            if (editing != Edit.None && !ValidSource) ResetTransfer();
            slots.DrawPack(inventory, itemRegistry, iconLibrary, !Busy, SelectedSlotIndex, -1, Worn,
                destination);
            SlotNames.Refresh();
            SetTextIfChanged(hotbarLabel, UiText.Get("ui.pack.belt", ("slot", selectedHotbarSlotIndex + 1),
                ("maximum", inventory.HotbarSlotCount)));
            RefreshDetail();
            RefreshNeeds();
        }

        string Intent(int slot, ItemStack stack) => UiText.Get(
            editing is Edit.Move or Edit.Carry && slot != sourceSlot ? "ui.pack.destination" : "ui.pack.select");

        string PreviewQuantity(ItemStack stack)
        {
            if (stack.IsEmpty) return string.Empty;
            if (stack.ItemId == ItemId.Lantern && survivalSync != null)
                return LanternStatus(stack.Durability);
            if (stack.Durability > 0 && itemRegistry.TryGet(stack.ItemId, out var item) && item.MaxDurability > 0)
                return UiText.Get("ui.journal.durability", ("current", stack.Durability), ("maximum", item.MaxDurability));
            return UiText.Format("ui.common.stack_count", stack.Count);
        }

        ulong inspectedRevision;
        void RefreshDetail()
        {
            if (consume == null || wear == null || itemPreview == null) return;
            inspectedRevision = inventory.Revision;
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
                guard > 0 ? UiText.Get("ui.pack.protect", ("amount", guard)) : UiText.Get("ui.pack.inspect");
            bool lamp = stack.ItemId == ItemId.Lantern;
            consume.style.display = (food || lamp) && editing == Edit.None ? DisplayStyle.Flex : DisplayStyle.None;
            consume.text = UiText.Get(lamp ? "ui.lantern.refuel" : food && stack.ItemId != ItemId.FieldBandage && !ConsumableEffects.ReturnsFlask(stack.ItemId)
                ? "ui.pack.eat" : "ui.action.inventory.use");
            consume.SetEnabled(CanAct && (food || lamp && stack.Durability > 0));
            wear.style.display = guard > 0 && editing == Edit.None ? DisplayStyle.Flex : DisplayStyle.None;
            wear.text = UiText.Get(worn ? "ui.pack.remove" : "ui.pack.wear");
            wear.SetEnabled(CanAct && guard > 0 && (worn || stack.Durability > 0));
            bool idle = editing == Edit.None;
            bool choosing = editing == Edit.Equip;
            Apply(equip, idle, valid && (SelectedSlotIndex < inventory.HotbarSlotCount ||
                DestinationForEquip(true) >= 0 || DestinationForEquip(false) >= 0));
            handChoices.style.display = choosing ? DisplayStyle.Flex : DisplayStyle.None;
            if (choosing)
            {
                leftChoice.text = HandPreview(true);
                rightChoice.text = HandPreview(false);
            }
            Apply(split, idle && !lamp, valid && stack.Count > 1);
            Apply(drop, idle, valid);
            bool adjust = editing is Edit.Drop or Edit.Split or Edit.Refuel;
            countControls.style.display = adjust ? DisplayStyle.Flex : DisplayStyle.None;
            Apply(less, adjust, quantity > 1);
            Apply(more, adjust, quantity < Limit);
            Apply(all, editing == Edit.Drop, quantity < Limit);
            amount.style.display = adjust ? DisplayStyle.Flex : DisplayStyle.None;
            amount.text = adjust ? UiText.Get("ui.pack.quantity", ("count", quantity), ("total", stack.Count)) : string.Empty;
            less.text = "−";
            more.text = "+";
            less.tooltip = UiText.Get("ui.pack.decrease");
            more.tooltip = UiText.Get("ui.pack.increase");
            bool explicitConfirmation = !idle && !(editing == Edit.Move && pointer >= 0);
            Apply(cancel, explicitConfirmation && !choosing, true);
            var action = inventory.PreviewMove(SelectedSlotIndex, destination, quantity);
            bool dropping = editing == Edit.Drop;
            Apply(confirm, explicitConfirmation && editing != Edit.Carry,
                choosing || editing == Edit.Split || dropping || action != InventoryMove.Refused);
            confirmAction?.Bind(TransferIdentity);
            confirm.text = string.Empty;
            if (idle) return;
            if (editing == Edit.Split || editing == Edit.Carry)
            {
                confirm.text = $"{UiText.Get("ui.pack.split")} {quantity}";
                hint.text = UiText.Get(editing == Edit.Carry ? "ui.pack.choose" : "ui.pack.choose_count");
                return;
            }
            if (editing == Edit.Refuel)
            {
                var fuel = Fuels[quantity - 1];
                int available = inventory.CountOf(fuel);
                string name = itemRegistry.Get(fuel).Name;
                bool fits = LanternFuel.TryAdd(stack.Durability, LanternSupplies.Charge(fuel), out int next);
                Apply(confirm, true, fits && available > 0);
                confirm.text = UiText.Get("ui.lantern.refuel");
                less.text = "‹";
                more.text = "›";
                less.tooltip = UiText.Get("ui.lantern.previous");
                more.tooltip = UiText.Get("ui.lantern.next");
                amount.text = UiText.Get("ui.pack.quantity", ("count", quantity), ("total", Fuels.Length));
                hint.text = !fits ? UiText.Get("ui.lantern.no_room", ("name", name)) :
                    available == 0 ? UiText.Get("ui.lantern.missing", ("name", name)) :
                    UiText.Get("ui.lantern.preview", ("name", name), ("count", available), ("status", LanternStatus(next)));
                return;
            }
            if (choosing)
            {
                hint.text = UiText.Get("ui.pack.choose_hands");
                confirm.text = UiText.Get("ui.pack.done");
                return;
            }
            if (dropping)
            {
                hint.text = UiText.Get("ui.pack.choose_count");
                confirm.text = quantity == Selected.Count ? UiText.Get("ui.pack.drop_all") :
                    UiText.Get("ui.pack.drop_count", ("count", quantity));
                return;
            }

            confirm.text = UiText.Get(action switch
            {
                InventoryMove.Swap => "ui.pack.swap",
                InventoryMove.Merge => "ui.pack.merge",
                InventoryMove.Split => "ui.pack.split",
                _ => "ui.pack.move"
            });
            bool belt = destination < inventory.HotbarSlotCount;
            hint.text = destination < 0 ? UiText.Get("ui.pack.choose") :
                action == InventoryMove.Refused ? UiText.Get("ui.pack.refused") :
                UiText.Get("ui.pack.preview", ("action", confirm.text), ("count", quantity),
                    ("area", UiText.Get(belt ? "ui.pack.belt_name" : "ui.pack.backpack")),
                    ("slot", 1 + destination - (belt ? 0 : inventory.HotbarSlotCount)));

            void Apply(Button control, bool visible, bool allowed)
            {
                control.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                control.SetEnabled(visible && CanAct && allowed);
            }
        }

        static readonly ItemId[] Fuels = { ItemId.WorkPlank, ItemId.Embercoal, ItemId.LanternOil };

        string LanternStatus(int state)
        {
            if (LanternFuel.IsEmpty(state)) return UiText.Get("ui.lantern.empty");
            double remaining = survivalSync.LanternDays(state);
            return UiText.Get(LanternFuel.IsLow(state) ? "ui.lantern.low" : "ui.lantern.status",
                ("percent", LanternFuel.Percent(state)), ("days", remaining < .01 ? "<0.01" : remaining.ToString("0.##")));
        }

        int Limit => editing == Edit.Refuel ? Fuels.Length : Selected.Count - (editing == Edit.Split ? 1 : 0);
        bool ValidSource => !Busy && inventory != null && sourceSlot == SelectedSlotIndex &&
            inventory.Revision == sourceRevision && !Selected.IsEmpty && (editing != Edit.Equip || SameHands);
        (Edit, int, int, int, ulong, int, int) TransferIdentity =>
            (editing, sourceSlot, destination, quantity, sourceRevision, previewLeft, previewRight);

        void ResetTransfer()
        {
            if (editing == Edit.Carry)
            {
                ghost.style.display = DisplayStyle.None;
                slots.HighlightMoves(null, -1, 0);
            }
            if (editing == Edit.Equip) EquipPointers?.SetEquipPointers(false);
            if (pointer >= 0) ignoredClicks |= 1u << pointer;
            ClearPress();
            editing = Edit.None;
            sourceSlot = destination = -1;
            quantity = 0;
            sourceRevision = 0;
        }

        void Begin(Edit edit)
        {
            if (!CanAct || editing != Edit.None || Selected.IsEmpty || edit == Edit.Split && Selected.Count == 1) return;
            statusKey = null;
            editing = edit;
            sourceSlot = SelectedSlotIndex;
            sourceRevision = inventory.Revision;
            quantity = edit switch
            {
                Edit.Move => Selected.Count,
                Edit.Split => Selected.Count / 2,
                _ => 1
            };
            Refresh();
        }

        public void BeginMove() => Begin(Edit.Move);
        public void BeginSplit() => Begin(Edit.Split);
        public void BeginDrop() => Begin(Edit.Drop);
        void Increase() => Adjust(1);
        void Decrease() => Adjust(-1);
        void SelectAll() => Adjust(Selected.Count);

        public void Adjust(int delta)
        {
            if (editing is not (Edit.Split or Edit.Drop or Edit.Refuel)) return;
            if (ValidSource) quantity = (int)Math.Clamp((long)quantity + delta, 1, Limit);
            Refresh();
        }

        public void CancelTransfer()
        {
            ResetTransfer();
            Refresh();
        }

        public void ConfirmTransfer()
        {
            if (editing == Edit.None || !CanAct || !ValidSource || !confirmAction.Matches(TransferIdentity))
            {
                Refresh();
                return;
            }
            if (editing == Edit.Equip) { CancelTransfer(); return; }
            if (editing == Edit.Carry) return;
            if (editing == Edit.Split)
            {
                editing = Edit.Carry;
                pressedHand = pointerLeft ? Blockiverse.Core.BlockiverseControllerRole.Left : Blockiverse.Core.BlockiverseControllerRole.Right;
                JournalItemArt.Apply(ghost, JournalItemArt.Resolve(iconLibrary, Selected.ItemId));
                Refresh();
                slots.HighlightMoves(inventory, sourceSlot, quantity);
                return;
            }
            if (editing == Edit.Refuel)
            {
                int lamp = sourceSlot, fuel = inventory.FindFirstSlot(Fuels[quantity - 1]);
                if (fuel < 0) return;
                ResetTransfer();
                ReportAction(survivalSync.TryRefuelLantern(default, lamp, fuel, out _));
                return;
            }
            int from = sourceSlot, to = destination, count = quantity;
            bool dropping = editing == Edit.Drop;
            if (!dropping && inventory.PreviewMove(from, to, count) == InventoryMove.Refused) return;
            ResetTransfer();
            swapDestination = to;
            ReportAction(dropping ? survivalSync.TrySubmitDrop(from, count, out _) :
                survivalSync.TrySubmitMove(from, to, count, out _));
        }

        void Update()
        {
            if (!IsVisible) return;
            CheckGesture();
            if (editing != Edit.None && !ValidSource) Refresh();
            if ((pendingRequest != 0 && (survivalSync == null || !survivalSync.IsAwaitingHost(pendingRequest))) ||
                (guardPending && Time.unscaledTime >= guardDeadline))
            {
                pendingRequest = 0;
                resumeEquipAfterMove = false;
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
            if (vitals == null || !vitals.IsSurvivalModeActive || !vitals.HungerAndThirstEnabled)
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
            if (editing == Edit.Equip)
            {
                PreviewHand(pointerLeft, slot);
                return;
            }
            if (editing != Edit.None && !ValidSource)
            {
                CancelTransfer();
                return;
            }
            if (editing == Edit.Carry)
            {
                if (!CanAct || inventory.PreviewMove(sourceSlot, slot, quantity) is InventoryMove.Refused or InventoryMove.Swap)
                    return;
                int source = sourceSlot, count = quantity;
                ResetTransfer();
                swapDestination = slot;
                ReportAction(survivalSync.TrySubmitMove(source, slot, count, out _));
                return;
            }
            if (editing is Edit.Split or Edit.Drop && slot == sourceSlot)
                Increase();
            else if (editing == Edit.Move)
            {
                destination = slot;
                Refresh();
            }
            else
            {
                ResetTransfer();
                if (slot < inventory.HotbarSlotCount) InspectBeltSlot(slot);
                else
                {
                    backpackSelection = slot;
                    Refresh();
                }
            }
            PlayUiFeedback(BlockiverseAudioCue.UiSlot);
        }

        int DestinationForEquip(bool left)
        {
            if (!CanAct || survivalSync.HandSlot(left) == SelectedSlotIndex) return -1;
            if (SelectedSlotIndex < inventory.HotbarSlotCount) return SelectedSlotIndex;
            int reserved = survivalSync.HandSlot(!left);
            for (int i = 0; i < inventory.HotbarSlotCount; ++i)
                if (i != reserved && inventory.GetSlot(i).IsEmpty) return i;
            return -1; // Never evict a held item without a swap preview.
        }

        void FinishSwap()
        {
            int destination = swapDestination;
            swapDestination = -1;
            // The transfer committed the original hand. A late reply can only update the cursor.
            if (destination < inventory.HotbarSlotCount) InspectBeltSlot(destination);
            else backpackSelection = destination;
            PlayUiFeedback(BlockiverseAudioCue.UiSwap);
        }

        public void UseSelected()
        {
            if (Selected.ItemId == ItemId.Lantern && Selected.Durability > 0)
            {
                Begin(Edit.Refuel);
                return;
            }
            if (CanAct && editing == Edit.None && !Selected.IsEmpty && itemRegistry.TryGet(Selected.ItemId, out var item) &&
                item.Kind == ItemKind.Consumable)
                ReportAction(survivalSync.TrySubmitUseConsumable(out _, SelectedSlotIndex));
        }

        public void Equip(bool left)
        {
            if (editing != Edit.None || !CanAct || Selected.IsEmpty) return;
            if (inspectedRevision != inventory.Revision) return;
            int target = DestinationForEquip(left);
            if (target < 0) return;
            if (target == SelectedSlotIndex) survivalSync.EquipHand(left, target);
            else
            {
                swapDestination = target;
                ReportAction(survivalSync.TrySubmitMove(SelectedSlotIndex, target, Selected.Count, out _, left));
            }
            Refresh();
        }

        public void ToggleGuard()
        {
            if (editing != Edit.None || !CanAct || Selected.IsEmpty || FieldGear.GuardPercent(Selected.ItemId) == 0) return;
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
            bool resume = false;
            pendingRequest = result.PendingHostValidation ? result.RequestId : 0;
            statusKey = null;
            if (pendingRequest == 0)
            {
                resume = resumeEquipAfterMove && result.Accepted &&
                    result.CommandKind == SurvivalCommandKind.SwapSlots && swapDestination >= 0;
                resumeEquipAfterMove = false;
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
            if (resume && AcceptsInput) BeginEquip();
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
            ghost = Require<VisualElement>(root, "bv-dragged", ref found);
            countControls = Require<VisualElement>(root, "bv-count-controls", ref found);
            handChoices = Require<VisualElement>(root, "bv-hand-choices", ref found);
            leftChoice = Require<Label>(root, "bv-left-choice", ref found);
            rightChoice = Require<Label>(root, "bv-right-choice", ref found);
            equip = Require<Button>(root, "bv-equip", ref found);
            split = Require<Button>(root, "bv-split", ref found);
            drop = Require<Button>(root, "bv-drop", ref found);
            less = Require<Button>(root, "bv-less", ref found);
            more = Require<Button>(root, "bv-more", ref found);
            all = Require<Button>(root, "bv-all", ref found);
            cancel = Require<Button>(root, "bv-cancel-transfer", ref found);
            confirm = Require<Button>(root, "bv-confirm-transfer", ref found);
            amount = Require<Label>(root, "bv-quantity", ref found);
            close = Require<Button>(root, "bv-close", ref found);
            lastHunger = lastThirst = -1;
            if (found) Refresh();
            return found;
        }

        protected override void OnRegisterCallbacks()
        {
            base.OnRegisterCallbacks();
            slots.Register(SlotNames, ClickSlot, null, Intent);
            BindDirectInput();
            if (consume != null) consume.clicked += UseSelected;
            if (wear != null) wear.clicked += ToggleGuard;
            if (inventory != null) RefreshDetail();
            if (split != null) split.clicked += BeginSplit;
            if (drop != null) drop.clicked += BeginDrop;
            if (less != null) less.clicked += Decrease;
            if (more != null) more.clicked += Increase;
            if (all != null) all.clicked += SelectAll;
            if (cancel != null) cancel.clicked += CancelTransfer;
            if (confirm != null) confirmAction = new(confirm, ConfirmTransfer);
            if (close != null) close.clicked += SimulateClose;
            if (LocalizationSettings.HasSettings) GameTextTable.Ready += LocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            base.OnUnregisterCallbacks();
            UnbindDirectInput();
            slots.Unregister();
            if (consume != null) consume.clicked -= UseSelected;
            if (wear != null) wear.clicked -= ToggleGuard;
            if (split != null) split.clicked -= BeginSplit;
            if (drop != null) drop.clicked -= BeginDrop;
            if (less != null) less.clicked -= Decrease;
            if (more != null) more.clicked -= Increase;
            if (all != null) all.clicked -= SelectAll;
            if (cancel != null) cancel.clicked -= CancelTransfer;
            confirmAction?.Unbind();
            confirmAction = null;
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
            consume = wear = close = null;
            split = drop = less = more = all = cancel = confirm = null;
            amount = null;
            ResetTransfer();
            ghost = countControls = handChoices = null;
            leftChoice = rightChoice = null;
            equip = null;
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
            resumeEquipAfterMove = false;
            ResetTransfer();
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
