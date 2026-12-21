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
    // A whole stack moves only after the host verifies its exact source slot.
    [UiToolkitScreen(MenuActions.StationCrateScreen, "Assets/Blockiverse/UI/Documents/CrateScreen.uxml",
        968, 728, UiToolkitPlacementProfile.Menu)]
    public sealed class CrateScreenController : PackScreenController
    {
        public const int CrateSlotElementCount = MultiplayerSurvivalSync.SharedCrateSlotCount;

        static class Keys
        {
            public const string Storage = "ui.generated.crate.storage";
            public const string Stored = "ui.status.crate.stored";
            public const string Shared = "ui.status.crate.shared";
            public const string Offline = "ui.status.crate.offline";
            public const string NothingHeld = "ui.status.crate.nothing_held";
            public const string Deposited = "ui.status.transfer.stored";
            public const string EmptySlot = "ui.status.crate.empty_slot";
            public const string Withdrew = "ui.status.transfer.taken";
            public const string Transferring = "ui.status.crate.transferring";
            public const string TransferRejected = "ui.status.crate.transfer_rejected";

            public const string Title = "ui.generated.crate.title";
            public const string Deposit = "ui.generated.crate.deposit";
        }

        enum StatusSignal
        {
            None,
            Confirmed,
            Refused,
            Rejected,
        }

        static readonly ItemRegistry DefaultItemRegistry = ItemRegistry.Default;

        readonly JournalTransferSlots slots = new(CrateSlotElementCount);
        BlockiverseItemIconLibrary iconLibrary;
        Inventory container;
        BlockPosition containerPosition;
        int page;
        VisualElement pager;
        Label pageLabel;
        Button previousButton;
        Button nextButton;
        protected override bool ShowTabs => container == null;
        Inventory Current => container ?? (survivalSync != null ? survivalSync.SharedCrateInventory : null);
        string IdleKey => container == null ? Keys.Shared :
            survivalSync != null && survivalSync.ViewingToolRack ? "ui.status.crate.tools" : Keys.Stored;
        int PageStart => page * CrateSlotElementCount;
        int PageCount => Current == null ? 1 : (Current.SlotCount + CrateSlotElementCount - 1) / CrateSlotElementCount;

        uint pending;
        SurvivalCommandKind pendingKind;
        float clearReceiptAt;
        Label titleLabel;
        Button depositButton;
        Label statusLabel;
        Button closeButton;

        EventCallback<ClickEvent> depositCallback;
        EventCallback<ClickEvent> closeCallback;

        MultiplayerSurvivalSync survivalSync;
        ItemRegistry itemRegistry;

        // Raised after an accepted deposit/withdraw so sibling screens can refresh — the
        // uGUI HUD's CrateChanged consumer semantics, never raised for pending or rejected.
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
                survivalSync.ContainerChanged += Refresh;
                survivalSync.CommandFeedback += OnHostReply;
            }
            SetStatus(UiText.Get(survivalSync != null ? IdleKey : Keys.Offline), StatusSignal.None);
            Refresh();
        }

        // Deposits the player's currently selected hotbar item (whole stack) into the shared crate.
        public bool IsOpenAt(BlockPosition position) => container != null && containerPosition.Equals(position);

        public void OpenContainer(MultiplayerSurvivalSync sync, BlockPosition position, Inventory items)
        {
            containerPosition = position;
            container = items;
            page = 0;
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
            page = 0;
            pending = 0;
            ApplyStaticText();
            Refresh();
        }

        void PreviousPage(ClickEvent _) => ChangePage(page - 1);
        void NextPage(ClickEvent _) => ChangePage(page + 1);

        void ChangePage(int target)
        {
            if (pending != 0 || target < 0 || target >= PageCount)
                return;
            SlotNames.Clear();
            page = target;
            PlayFeedback(BlockiverseAudioCue.UiPage);
            Refresh();
        }

        public SurvivalCommandResult DepositHeld()
        {
            if (pending != 0)
                return SurvivalCommandResult.RequestSent(pendingKind, pending);
            if (survivalSync == null)
            {
                SetStatus(UiText.Get(Keys.Offline), StatusSignal.Rejected);
                return SurvivalCommandResult.Reject(SurvivalCommandKind.SharedCrateDeposit, SurvivalCommandFailureReason.InvalidTransfer);
            }

            ItemStack held = survivalSync.EquippedItem;
            if (held.IsEmpty)
            {
                SetStatus(UiText.Get(Keys.NothingHeld), StatusSignal.Refused);
                PlayFeedback(BlockiverseAudioCue.ToolWrong);
                return SurvivalCommandResult.Reject(SurvivalCommandKind.SharedCrateDeposit, SurvivalCommandFailureReason.InvalidTransfer);
            }

            int slot = survivalSync.SelectedHotbarSlotIndex;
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
            if (pager != null && nextButton != null && previousButton != null && pageLabel != null)
            {
                pager.style.display = PageCount > 1 ? DisplayStyle.Flex : DisplayStyle.None;
                previousButton.SetEnabled(pending == 0 && page > 0);
                nextButton.SetEnabled(pending == 0 && page + 1 < PageCount);
                pageLabel.text = UiText.Format("ui.common.page", page + 1, PageCount);
            }
            for (int i = 0; i < CrateSlotElementCount; i++)
            {
                int slot = PageStart + i;
                bool visible = crate == null || slot < crate.SlotCount;
                ItemStack stack = crate != null && visible ? crate.GetSlot(slot) : ItemStack.Empty;
                slots.DrawStorage(i, stack, iconLibrary, pending == 0, visible, keepSpace: true);
            }
            depositButton?.SetEnabled(pending == 0);
            RefreshHotbar();
        }

        void RefreshHotbar()
        {
            slots.DrawHotbar(survivalSync, itemRegistry, iconLibrary, pending == 0);
            SlotNames.Refresh();
        }

        void SelectSlot(int index)
        {
            if (survivalSync == null || pending != 0 || index >= survivalSync.LocalInventory.HotbarSlotCount)
                return;
            survivalSync.SetSelectedHotbarSlot(index);
            PlayFeedback(BlockiverseAudioCue.UiSlot);
            SetStatus(UiText.Get(IdleKey), StatusSignal.None);
            RefreshHotbar();
        }

        public void SimulateClose() => OnClosePressed();

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;

            titleLabel = Require<Label>(root, "bv-title", ref allFound);
            pager = Require<VisualElement>(root, "bv-page-row", ref allFound);
            pageLabel = Require<Label>(root, "bv-page-label", ref allFound);
            previousButton = Require<Button>(root, "bv-page-previous", ref allFound);
            nextButton = Require<Button>(root, "bv-page-next", ref allFound);
            allFound &= slots.Attach(root, index => "bv-crate-slot-" + (index + 1));
            depositButton = Require<Button>(root, "bv-deposit", ref allFound);
            statusLabel = Require<Label>(root, "bv-status", ref allFound);
            closeButton = Require<Button>(root, "bv-close", ref allFound);

            ApplyStaticText();
            Refresh();

            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            base.OnRegisterCallbacks();
            previousButton?.RegisterCallback<ClickEvent>(PreviousPage);
            nextButton?.RegisterCallback<ClickEvent>(NextPage);
            slots.Register(SlotNames, SelectSlot, index => WithdrawSlot(PageStart + index));
            depositCallback = _ => DepositHeld();
            closeCallback = _ => OnClosePressed();
            depositButton?.RegisterCallback(depositCallback);
            closeButton?.RegisterCallback(closeCallback);

            // The title and deposit labels are UiText-rendered stand-ins for static bindings
            // (their keys are pending central addition), so they must track locale changes
            // the way a native binding would.
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            base.OnUnregisterCallbacks();
            slots.Unregister();
            if (previousButton != null) previousButton.UnregisterCallback<ClickEvent>(PreviousPage);
            if (nextButton != null) nextButton.UnregisterCallback<ClickEvent>(NextPage);

            if (depositCallback != null)
                depositButton?.UnregisterCallback(depositCallback);
            if (closeCallback != null)
                closeButton?.UnregisterCallback(closeCallback);
            depositCallback = null;
            closeCallback = null;

            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            titleLabel = null;
            slots.Detach();
            pager = null;
            pageLabel = null;
            previousButton = nextButton = null;
            depositButton = null;
            statusLabel = null;
            closeButton = null;
        }

        protected override void OnShown()
        {
            RefreshTabs();
            PlayFeedback(BlockiverseAudioCue.ContainerOpen);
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
                RefreshHotbar();
        }

        void OnSelectedLocaleChanged(Locale locale)
        {
            ApplyStaticText();
            Refresh();
        }

        void OnClosePressed()
        {
            MenuController?.CloseStationCrateScreen();
        }

        void ApplyStaticText()
        {
            if (titleLabel != null)
                titleLabel.text = UiText.Get(container == null ? Keys.Title : Keys.Storage);
            if (depositButton != null)
                depositButton.text = UiText.Get(Keys.Deposit);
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
