using System;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.StationCrateScreen, "Assets/Blockiverse/UI/Documents/CrateScreen.uxml",
        PackScreenController.Width, PackScreenController.Height, UiToolkitPlacementProfile.Menu)]
    public sealed class CrateScreenController : PackScreenController
    {
        static class Keys
        {
            public const string Storage = "ui.generated.crate.storage";
            public const string Stored = "ui.status.crate.stored";
            public const string Shared = "ui.status.crate.shared";
            public const string Offline = "ui.status.crate.offline";
            public const string Deposited = "ui.status.transfer.stored";
            public const string EmptySlot = "ui.status.crate.empty_slot";
            public const string Withdrew = "ui.status.transfer.taken";
            public const string Transferring = "ui.status.crate.transferring";
            public const string TransferRejected = "ui.status.crate.transfer_rejected";

            public const string Title = "ui.generated.crate.title";
        }

        enum StatusSignal
        {
            None,
            Confirmed,
            Refused,
            Rejected,
        }

        static readonly ItemRegistry DefaultItemRegistry = ItemRegistry.Default;

        readonly JournalTransferSlots slots = new(Inventory.SharedCrateSlotCount);
        BlockiverseItemIconLibrary iconLibrary;
        Inventory container;
        BlockPosition containerPosition;
        ScrollView storage;
        Label take, store, belt;
        protected override bool ShowTabs => container == null;
        protected override ScrollView TabScroll => storage;
        Inventory Current => container ?? (survivalSync != null ? survivalSync.SharedCrateInventory : null);
        string IdleKey => container == null ? Keys.Shared :
            survivalSync != null && survivalSync.ViewingToolRack ? "ui.status.crate.tools" : Keys.Stored;

        uint pending;
        SurvivalCommandKind pendingKind;
        float clearReceiptAt;
        Label titleLabel;
        Label statusLabel;
        Button closeButton;

        EventCallback<ClickEvent> closeCallback;

        MultiplayerSurvivalSync survivalSync;
        ItemRegistry itemRegistry;

        // Only confirmed transfers notify other views.
        public event Action CrateChanged;

        public override string ScreenId => MenuActions.StationCrateScreen;

        public void Bind(MultiplayerSurvivalSync sync, ItemRegistry registry = null)
        {
            Unsubscribe();
            survivalSync = sync;
            itemRegistry = registry ?? DefaultItemRegistry;
            if (survivalSync != null)
            {
                survivalSync.SharedCrateChanged += Refresh;
                survivalSync.LocalInventoryChanged += OnInventoryChanged;
                survivalSync.LocalHotbarSelectionChanged += OnInventoryChanged;
                survivalSync.ContainerChanged += Refresh;
                survivalSync.CommandFeedback += OnHostReply;
            }
            SetStatus(UiText.Get(survivalSync != null ? IdleKey : Keys.Offline), StatusSignal.None);
            Refresh();
        }

        public bool IsOpenAt(BlockPosition position) => container != null && containerPosition.Equals(position);

        public void OpenContainer(MultiplayerSurvivalSync sync, BlockPosition position, Inventory items)
        {
            containerPosition = position;
            container = items;
            if (storage != null) storage.scrollOffset = Vector2.zero;
            SlotNames.Clear();
            Bind(sync);
            ApplyStaticText();
        }

        protected override void OnHidden()
        {
            if (MenuController == null || MenuController.Router.AllowWorldInput)
                PlayFeedback(BlockiverseAudioCue.ContainerClose);
            if (container == null)
                return;
            if (survivalSync != null)
                survivalSync.CloseContainer(containerPosition);
            container = null;
            pending = 0;
            ApplyStaticText();
            Refresh();
        }

        public SurvivalCommandResult DepositSlot(int slot)
        {
            if (pending != 0)
                return SurvivalCommandResult.RequestSent(pendingKind, pending);
            if (survivalSync == null)
            {
                SetStatus(UiText.Get(Keys.Offline), StatusSignal.Rejected);
                return SurvivalCommandResult.Reject(SurvivalCommandKind.SharedCrateDeposit, SurvivalCommandFailureReason.InvalidTransfer);
            }

            var inventory = survivalSync.LocalInventory;
            ItemStack held = slot >= 0 && slot < inventory.SlotCount ? inventory.GetSlot(slot) : ItemStack.Empty;
            if (held.IsEmpty)
            {
                SetStatus(UiText.Get("ui.pack.empty"), StatusSignal.Refused);
                PlayFeedback(BlockiverseAudioCue.ToolWrong);
                return SurvivalCommandResult.Reject(SurvivalCommandKind.SharedCrateDeposit, SurvivalCommandFailureReason.InvalidTransfer);
            }

            bool sentToHost;
            SurvivalCommandResult result = container == null
                ? survivalSync.TrySubmitCrateDeposit(slot, held, out sentToHost)
                : survivalSync.TrySubmitContainerDeposit(containerPosition, slot, held, out sentToHost);
            ReportTransfer(
                result,
                sentToHost,
                UiText.Get(Keys.Deposited));
            return result;
        }

        // Withdraws the crate stack at the given slot index back to the player inventory.
        public SurvivalCommandResult WithdrawSlot(int slotIndex)
        {
            if (pending != 0)
                return SurvivalCommandResult.RequestSent(pendingKind, pending);
            if (survivalSync == null)
            {
                SetStatus(UiText.Get(Keys.Offline), StatusSignal.Rejected);
                return SurvivalCommandResult.Reject(SurvivalCommandKind.SharedCrateWithdraw, SurvivalCommandFailureReason.InvalidTransfer);
            }

            Inventory crate = Current;
            if (slotIndex < 0 || slotIndex >= crate.SlotCount)
                return SurvivalCommandResult.Reject(SurvivalCommandKind.SharedCrateWithdraw, SurvivalCommandFailureReason.InvalidTransfer);

            ItemStack stack = crate.GetSlot(slotIndex);
            if (stack.IsEmpty)
            {
                SetStatus(UiText.Get(Keys.EmptySlot), StatusSignal.Refused);
                PlayFeedback(BlockiverseAudioCue.ToolWrong);
                return SurvivalCommandResult.Reject(SurvivalCommandKind.SharedCrateWithdraw, SurvivalCommandFailureReason.SharedCrateEmpty);
            }

            bool sentToHost;
            SurvivalCommandResult result = container == null
                ? survivalSync.TrySubmitCrateWithdraw(slotIndex, stack, out sentToHost)
                : survivalSync.TrySubmitContainerWithdraw(containerPosition, slotIndex, stack, out sentToHost);
            ReportTransfer(
                result,
                sentToHost,
                UiText.Get(Keys.Withdrew));
            return result;
        }

        public void Refresh()
        {
            Inventory crate = Current;
            slots.EnsureStorage(crate?.SlotCount ?? 0);
            for (int slot = 0; slot < slots.StorageCount; slot++)
            {
                bool visible = slot < (crate?.SlotCount ?? Inventory.SharedCrateSlotCount);
                ItemStack stack = visible && crate != null ? crate.GetSlot(slot) : ItemStack.Empty;
                slots.DrawStorage(slot, stack, iconLibrary, pending == 0, visible);
            }
            RefreshPack();
        }

        void RefreshPack()
        {
            int held = survivalSync != null ? survivalSync.SelectedHotbarSlotIndex : -1;
            slots.DrawPack(survivalSync != null ? survivalSync.LocalInventory : null, itemRegistry,
                iconLibrary, pending == 0, held);
            if (belt != null) belt.text = held < 0 ? string.Empty : UiText.Get("ui.storage.selected", ("slot", held + 1));
            SlotNames.Refresh();
        }

        string TransferHint(bool takeFromCrate, ItemStack stack) =>
            UiText.Get(takeFromCrate ? "ui.storage.take" : "ui.storage.store",
                ("count", stack.Count), ("name", itemRegistry.Get(stack.ItemId).Name));

        public void SimulateClose() => OnClosePressed();

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;

            titleLabel = Require<Label>(root, "bv-title", ref allFound);
            take = Require<Label>(root, "bv-take", ref allFound);
            store = Require<Label>(root, "bv-store", ref allFound);
            belt = Require<Label>(root, "bv-belt-index", ref allFound);
            storage = Require<ScrollView>(root, "bv-storage-list", ref allFound);
            allFound &= slots.Attach(root, index => "bv-crate-slot-" + (index + 1));
            statusLabel = Require<Label>(root, "bv-status", ref allFound);
            closeButton = Require<Button>(root, "bv-close", ref allFound);

            ApplyStaticText();
            Refresh();

            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            base.OnRegisterCallbacks();
            slots.Register(SlotNames, index => DepositSlot(index), index => WithdrawSlot(index), null, TransferHint);
            closeCallback = _ => OnClosePressed();
            closeButton?.RegisterCallback(closeCallback);

            if (LocalizationSettings.HasSettings)
                GameTextTable.Ready += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            base.OnUnregisterCallbacks();
            slots.Unregister();
            if (closeCallback != null)
                closeButton?.UnregisterCallback(closeCallback);
            closeCallback = null;

            if (LocalizationSettings.HasSettings)
                GameTextTable.Ready -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            titleLabel = null;
            slots.Detach();
            storage = null;
            take = store = belt = null;
            statusLabel = null;
            closeButton = null;
        }

        protected override void OnShown()
        {
            RefreshTabs();
            if (storage != null && !ReturningToTab) storage.scrollOffset = Vector2.zero;
            PlayFeedback(BlockiverseAudioCue.ContainerOpen);
            ApplyStaticText();
            if (iconLibrary == null)
                iconLibrary = FindRigComponent<BlockiverseItemIconLibrary>();

            if (survivalSync == null)
                Bind(FindNetworkComponent<MultiplayerSurvivalSync>(), itemRegistry);
            else
            {
                if (!survivalSync.IsAwaitingHost(pending))
                    pending = 0;
                SetStatus(UiText.Get(pending != 0 ? Keys.Transferring : IdleKey), StatusSignal.None);
                Refresh();
            }
        }

        void Update()
        {
            if (!IsVisible)
                return;
            if (pending != 0 && (survivalSync == null || !survivalSync.IsAwaitingHost(pending)))
            {
                pending = 0;
                SetStatus(UiText.Get("ui.status.inventory.unconfirmed"), StatusSignal.Refused);
                Refresh();
            }
            if (clearReceiptAt > 0 && Time.unscaledTime >= clearReceiptAt)
                SetStatus(UiText.Get(IdleKey), StatusSignal.None);
        }

        void OnDestroy() => Unsubscribe();

        void Unsubscribe()
        {
            pending = 0;
            if (survivalSync == null)
                return;
            survivalSync.SharedCrateChanged -= Refresh;
            survivalSync.LocalInventoryChanged -= OnInventoryChanged;
            survivalSync.LocalHotbarSelectionChanged -= OnInventoryChanged;
            survivalSync.ContainerChanged -= Refresh;
            survivalSync.CommandFeedback -= OnHostReply;
        }

        void OnHostReply(SurvivalCommandResult result, BlockPosition _)
        {
            if (pending == 0 || result.RequestId != pending)
                return;
            string key = result.CommandKind is SurvivalCommandKind.SharedCrateDeposit or SurvivalCommandKind.ContainerDeposit
                ? Keys.Deposited : Keys.Withdrew;
            ReportTransfer(result, false, result.Accepted ? UiText.Get(key) : string.Empty);
        }

        void OnInventoryChanged()
        {
            if (IsVisible)
                RefreshPack();
        }

        void OnSelectedLocaleChanged(Locale locale)
        {
            slots.Invalidate();
            ApplyStaticText();
            Refresh();
        }

        void OnClosePressed()
        {
            MenuController?.CloseStationCrateScreen();
        }

        void ApplyStaticText()
        {
            string title = container == null ? UiText.Get(Keys.Title)
                : survivalSync != null && survivalSync.OpenContainerBlock is { } block
                    ? BlockRegistry.Default.Get(block).Name : UiText.Get(Keys.Storage);
            if (titleLabel != null) titleLabel.text = UiText.Get(ShowTabs ? "ui.wrist.pack" : "ui.storage.move");
            if (take != null) take.text = title;
            if (store != null) store.text = UiText.Get("ui.pack.backpack");
        }

        void ReportTransfer(SurvivalCommandResult result, bool sentToHost, string successText)
        {
            pending = sentToHost ? result.RequestId : 0;
            pendingKind = result.CommandKind;
            if (result.Accepted)
                SetStatus(successText, StatusSignal.Confirmed);
            else if (sentToHost)
                SetStatus(UiText.Get(Keys.Transferring), StatusSignal.None);
            else
                SetStatus(UiText.Get(container != null && survivalSync != null && survivalSync.ViewingToolRack &&
                    result.CommandKind == SurvivalCommandKind.ContainerDeposit && result.FailureReason == SurvivalCommandFailureReason.InvalidTransfer
                    ? "ui.status.crate.tools" : Keys.TransferRejected), StatusSignal.Rejected);
            Refresh();
            if (!sentToHost && (IsVisible || result.RequestId == 0))
                PlayFeedback(result.Accepted ? BlockiverseAudioCue.UiSwap : BlockiverseAudioCue.ToolWrong);
            if (result.Accepted)
                CrateChanged?.Invoke();
        }

        void SetStatus(string message, StatusSignal signal)
        {
            if (statusLabel == null)
                return;

            clearReceiptAt = signal == StatusSignal.Confirmed ? Time.unscaledTime + 3f : 0f;
            statusLabel.text = message;
            statusLabel.EnableInClassList("hs-status--confirmed", signal == StatusSignal.Confirmed);
            statusLabel.EnableInClassList("hs-status--refused", signal == StatusSignal.Refused);
            statusLabel.EnableInClassList("hs-status--rejected", signal == StatusSignal.Rejected);
        }

        void PlayFeedback(BlockiverseAudioCue cue)
        {
            PlayUiFeedback(cue);
        }
    }
}
