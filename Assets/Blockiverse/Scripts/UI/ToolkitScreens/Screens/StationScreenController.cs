using Blockiverse.Core;
using Blockiverse.Gameplay;
using System;
using System.Collections.Generic;
using System.Text;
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
    // The host owns station ticks. A local station or client mirror supplies the view,
    // including authoritative progress and all input, fuel and output transfers.
    [UiToolkitScreen(MenuActions.StationMenuScreen, "Assets/Blockiverse/UI/Documents/StationScreen.uxml",
        1000, 1018, UiToolkitPlacementProfile.Menu)]
    public sealed class StationScreenController : UiToolkitScreenController, IUiToolkitStationScreen
    {
        const string StationTitleKey = "ui.generated.station.title";
        const string IdleKey = "ui.generated.station.idle";
        const string ActiveKey = "ui.common.active";
        const string SendingKey = "ui.common.sending";
        const string HoldItemKey = "ui.status.station.hold_item";
        const string FuelAddedKey = "ui.status.station.fuel_added";
        const string InputAddedKey = "ui.status.station.input_added";
        const string CannotDepositKey = "ui.status.station.cannot_deposit";
        const string WithdrewKey = "ui.status.transfer.taken";
        const string CannotWithdrawKey = "ui.status.station.cannot_withdraw";
        const string CollectedKey = "ui.status.transfer.collected";
        const string CannotCollectKey = "ui.status.station.cannot_collect";
        const string CraftingStationValueKeyPrefix = "ui.value.crafting_station.";
        const string SurvivalCommandFailureValueKeyPrefix = "ui.value.survival_command_failure.";

        const string StatusConfirmedClassName = "hs-status--confirmed";
        const string StatusRefusedClassName = "hs-status--refused";

        const int FuelSlot = SmeltingStationModel.MaxInputSlots;
        const int OutputSlot = FuelSlot + 1;

        enum StatusTone
        {
            Neutral,
            Confirmed,
            Refused
        }

        Label titleLabel;
        readonly JournalTransferSlots slots = new(OutputSlot + 1);
        BlockiverseItemIconLibrary iconLibrary;
        Label statusLabel;
        VisualElement progressFill;
        Label progressCaption;
        int lastProgress = -1;
        int lastSeconds = -1;
        float clearReceiptAt;
        Button closeButton;
        Button depositInputButton;
        Button pinButton;
        Button depositFuelButton;
        Button collectOutputButton;
        Button withdrawInputButton;
        Button withdrawFuelButton;

        EventCallback<ClickEvent> closeClickCallback;
        EventCallback<ClickEvent> depositInputClickCallback;
        EventCallback<ClickEvent> depositFuelClickCallback;
        EventCallback<ClickEvent> collectClickCallback;
        EventCallback<ClickEvent> withdrawInputClickCallback;
        EventCallback<ClickEvent> withdrawFuelClickCallback;

        MultiplayerSurvivalSync survivalSync;
        ItemRegistry itemRegistry;
        SmeltingStationModel station;
        BlockPosition stationPosition;
        string customTitle;
        uint pending;
        int lastContentVersion = -1;

        string statusText = string.Empty;
        StatusTone statusTone = StatusTone.Neutral;

        public event Action CloseRequested;

        public bool IsOpen => station != null;
        public BlockPosition OpenPosition => stationPosition;

        public override string ScreenId => MenuActions.StationMenuScreen;

        public void ConfigureSurvivalSync(MultiplayerSurvivalSync sync)
        {
            if (survivalSync != null)
            {
                survivalSync.CommandFeedback -= OnHostReply;
                survivalSync.LocalInventoryChanged -= RefreshHotbar;
            }
            survivalSync = sync;
            if (survivalSync != null)
            {
                survivalSync.CommandFeedback += OnHostReply;
                survivalSync.LocalInventoryChanged += RefreshHotbar;
                RefreshDisplay();
            }
        }

        public void ConfigureItemRegistry(ItemRegistry registry) => itemRegistry = registry;

        // ---- IUiToolkitStationScreen (the close-on-station-removed seam) ----

        public bool IsOpenAt(BlockPosition position) => station != null && stationPosition.Equals(position);

        public void CloseView() => Close();

        public void Open(SmeltingStationModel model, BlockPosition position, string displayTitle = null)
        {
            SlotNames.Clear();
            station = model;
            stationPosition = position;
            customTitle = model != null ? displayTitle : null;
            SetPending(0);
            lastContentVersion = -1;
            if (model != null)
            {
                RenderTitle();
                SetStatus(
                    model.IsActive ? UiText.Get(ActiveKey) : UiText.Get(IdleKey),
                    StatusTone.Neutral);
            }

            RefreshDisplay();
        }

        public void Close()
        {
            SlotNames.Clear();
            if (station != null && survivalSync != null)
                survivalSync.CloseStation(stationPosition);
            station = null;
            SetPending(0);
        }

        protected override void OnShown()
        {
            if (iconLibrary == null)
                iconLibrary = FindRigComponent<BlockiverseItemIconLibrary>();
            RefreshDisplay();
        }

        protected override void OnHidden() => Close();

        void OnDestroy() => ConfigureSurvivalSync(null);

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;

            titleLabel = Require<Label>(root, "bv-station-title", ref allFound);
            allFound &= slots.Attach(root, index => index switch
            {
                FuelSlot => "bv-station-fuel",
                OutputSlot => "bv-station-output",
                _ => "bv-station-input-" + (index + 1)
            });
            statusLabel = Require<Label>(root, "bv-station-status", ref allFound);
            progressFill = Require<VisualElement>(root, "bv-station-progress", ref allFound);
            progressCaption = Require<Label>(root, "bv-station-progress-label", ref allFound);
            closeButton = Require<Button>(root, "bv-station-close", ref allFound);
            pinButton = Require<Button>(root, "bv-station-pin", ref allFound);
            if (pinButton != null)
                pinButton.style.display = DisplayStyle.None;
            depositInputButton = Require<Button>(root, "bv-station-add-input", ref allFound);
            depositFuelButton = Require<Button>(root, "bv-station-add-fuel", ref allFound);
            collectOutputButton = Require<Button>(root, "bv-station-collect", ref allFound);
            withdrawInputButton = Require<Button>(root, "bv-station-withdraw-input", ref allFound);
            withdrawFuelButton = Require<Button>(root, "bv-station-withdraw-fuel", ref allFound);

            RenderTitle();
            ApplyStatusToLabel();
            RefreshDisplay();

            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            slots.Register(SlotNames, SelectSlot, TakeSlot);
            closeClickCallback = _ =>
            {
                PlayUiFeedback(BlockiverseAudioCue.UiCancel);
                MenuController?.CloseStationCrateScreen();
                CloseRequested?.Invoke();
            };
            depositInputClickCallback = _ => SubmitDepositInput();
            depositFuelClickCallback = _ => SubmitDepositFuel();
            collectClickCallback = _ => SubmitCollect();
            withdrawInputClickCallback = _ => SubmitWithdrawInput();
            withdrawFuelClickCallback = _ => SubmitWithdrawFuel();

            if (pinButton != null)
                pinButton.clicked += PinStationRecipe;
            closeButton?.RegisterCallback(closeClickCallback);
            depositInputButton?.RegisterCallback(depositInputClickCallback);
            depositFuelButton?.RegisterCallback(depositFuelClickCallback);
            collectOutputButton?.RegisterCallback(collectClickCallback);
            withdrawInputButton?.RegisterCallback(withdrawInputClickCallback);
            withdrawFuelButton?.RegisterCallback(withdrawFuelClickCallback);

            // The slot labels are ContentVersion-gated dynamic text and the title is a
            // runtime-resolved display name, so a live language switch must re-render both
            // (matrix §4) — static bindings cover only the captions and command buttons.
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            slots.Unregister();
            if (pinButton != null)
                pinButton.clicked -= PinStationRecipe;
            if (closeClickCallback != null)
                closeButton?.UnregisterCallback(closeClickCallback);
            if (depositInputClickCallback != null)
                depositInputButton?.UnregisterCallback(depositInputClickCallback);
            if (depositFuelClickCallback != null)
                depositFuelButton?.UnregisterCallback(depositFuelClickCallback);
            if (collectClickCallback != null)
                collectOutputButton?.UnregisterCallback(collectClickCallback);
            if (withdrawInputClickCallback != null)
                withdrawInputButton?.UnregisterCallback(withdrawInputClickCallback);
            if (withdrawFuelClickCallback != null)
                withdrawFuelButton?.UnregisterCallback(withdrawFuelClickCallback);

            closeClickCallback = null;
            depositInputClickCallback = null;
            depositFuelClickCallback = null;
            collectClickCallback = null;
            withdrawInputClickCallback = null;
            withdrawFuelClickCallback = null;

            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            Close();
            titleLabel = null;
            slots.Detach();
            statusLabel = null;
            progressFill = null;
            progressCaption = null;
            closeButton = null;
            pinButton = null;
            depositInputButton = null;
            depositFuelButton = null;
            collectOutputButton = null;
            withdrawInputButton = null;
            withdrawFuelButton = null;
        }

        void Update()
        {
            if (station == null)
                return;

            if (pending != 0 && (survivalSync == null || !survivalSync.IsAwaitingHost(pending)))
            {
                SetPending(0);
                RefreshDisplay();
                SetStatus(UiText.Get("ui.status.inventory.unconfirmed"), StatusTone.Refused);
            }

            if (clearReceiptAt > 0 && Time.unscaledTime >= clearReceiptAt)
                SetStatus(UiText.Get(station.IsActive ? ActiveKey : IdleKey), StatusTone.Neutral);
            if (station.ContentVersion != lastContentVersion)
                RefreshLabels();
            RefreshProgress();
        }

        void OnSelectedLocaleChanged(Locale locale)
        {
            RenderTitle();
            RefreshDisplay();
        }

        // Test/click seams for the transfer commands (EditMode cannot deliver a ClickEvent
        // without a runtime panel).

        // Deposits one of the held hotbar item into a station input slot (host-validated).
        public void SubmitDepositInput() => SubmitHeldItemTransfer(isFuel: false);

        // Deposits one of the held hotbar item as fuel (host-validated; non-fuels are rejected).
        public void SubmitDepositFuel() => SubmitHeldItemTransfer(isFuel: true);

        public void SubmitWithdrawInput() => SubmitStationWithdrawal(isFuel: false);

        public void SubmitWithdrawFuel() => SubmitStationWithdrawal(isFuel: true);

        public void SubmitCollect()
        {
            if (pending != 0 || station == null || !DiscoverSurvivalSync())
                return;

            SurvivalCommandResult result = survivalSync.TrySubmitStationCollect(stationPosition, out bool sentToHost);
            Report(result, sentToHost);
        }

        void SubmitHeldItemTransfer(bool isFuel)
        {
            if (pending != 0 || station == null || !DiscoverSurvivalSync())
                return;

            ItemStack held = survivalSync.EquippedItem;
            if (held.IsEmpty)
            {
                PlayUiFeedback(BlockiverseAudioCue.ToolWrong);
                SetStatus(UiText.Get(HoldItemKey), StatusTone.Refused);
                return;
            }

            bool sentToHost;
            SurvivalCommandResult result = isFuel
                ? survivalSync.TrySubmitStationDepositFuel(stationPosition, held.ItemId, 1, out sentToHost)
                : survivalSync.TrySubmitStationDepositInput(stationPosition, held.ItemId, 1, out sentToHost);

            Report(result, sentToHost);
        }

        void SelectSlot(int index)
        {
            if (survivalSync == null || station == null || pending != 0 || index >= survivalSync.LocalInventory.HotbarSlotCount)
                return;
            survivalSync.SetSelectedHotbarSlot(index);
            SetStatus(UiText.Get(station.IsActive ? ActiveKey : IdleKey), StatusTone.Neutral);
            RefreshHotbar();
            PlayUiFeedback(BlockiverseAudioCue.UiSlot);
        }

        void TakeSlot(int index)
        {
            if (station == null || pending != 0)
                return;
            if (index == OutputSlot)
                SubmitCollect();
            else if (index == FuelSlot)
                SubmitWithdrawFuel();
            else if (index < station.InputSlotCount)
                SubmitStationWithdrawal(false, index);
        }

        void SubmitStationWithdrawal(bool isFuel, int index = -1)
        {
            if (pending != 0 || station == null || !DiscoverSurvivalSync())
                return;

            ItemStack target = isFuel ? station.Fuel : index >= 0 ? station.GetInput(index) : FirstInputStack();
            if (target.IsEmpty)
            {
                PlayUiFeedback(BlockiverseAudioCue.ToolWrong);
                SetStatus(
                    UiText.Format(
                        CannotWithdrawKey,
                        EnumDisplayName(
                            SurvivalCommandFailureValueKeyPrefix,
                            SurvivalCommandFailureReason.StationRejected.ToString())),
                    StatusTone.Refused);
                return;
            }

            bool sentToHost;
            SurvivalCommandResult result = isFuel
                ? survivalSync.TrySubmitStationWithdrawFuel(stationPosition, target.ItemId, target.Count, out sentToHost)
                : survivalSync.TrySubmitStationWithdrawInput(stationPosition, target.ItemId, target.Count, out sentToHost, index);

            Report(result, sentToHost);
        }

        void SetPending(uint request)
        {
            pending = request;
            depositInputButton?.SetEnabled(pending == 0);
            depositFuelButton?.SetEnabled(pending == 0);
            collectOutputButton?.SetEnabled(pending == 0);
            withdrawInputButton?.SetEnabled(pending == 0);
            withdrawFuelButton?.SetEnabled(pending == 0);
        }

        void OnHostReply(SurvivalCommandResult result, BlockPosition position)
        {
            if (pending != 0 && result.RequestId == pending && IsOpenAt(position))
                Report(result, false);
        }

        void Report(SurvivalCommandResult result, bool sent)
        {
            SetPending(sent ? result.RequestId : 0);
            RefreshDisplay();
            if (sent)
            {
                SetStatus(UiText.Get(SendingKey), StatusTone.Neutral);
                return;
            }
            if (result.Accepted)
            {
                PlayUiFeedback(result.CommandKind == SurvivalCommandKind.StationCollectOutput
                    ? BlockiverseAudioCue.CraftSuccess : BlockiverseAudioCue.UiSwap);
                string message = result.CommandKind switch
                {
                    SurvivalCommandKind.StationCollectOutput => UiText.Get(CollectedKey),
                    SurvivalCommandKind.StationDepositInput => UiText.Get(InputAddedKey),
                    SurvivalCommandKind.StationDepositFuel => UiText.Get(FuelAddedKey),
                    _ => UiText.Get(WithdrewKey)
                };
                SetStatus(message, StatusTone.Confirmed);
                return;
            }
            PlayUiFeedback(BlockiverseAudioCue.ToolWrong);
            string key = result.CommandKind switch
            {
                SurvivalCommandKind.StationCollectOutput => CannotCollectKey,
                SurvivalCommandKind.StationDepositInput or SurvivalCommandKind.StationDepositFuel => CannotDepositKey,
                _ => CannotWithdrawKey
            };
            SetStatus(UiText.Format(key, EnumDisplayName(SurvivalCommandFailureValueKeyPrefix,
                result.FailureReason.ToString())), StatusTone.Refused);
        }

        ItemStack FirstInputStack()
        {
            if (station == null)
                return ItemStack.Empty;

            for (int i = 0; i < station.InputSlotCount; i++)
            {
                ItemStack input = station.GetInput(i);
                if (!input.IsEmpty)
                    return input;
            }

            return ItemStack.Empty;
        }

        bool DiscoverSurvivalSync()
        {
            if (survivalSync == null && Application.isPlaying)
                ConfigureSurvivalSync(FindNetworkComponent<MultiplayerSurvivalSync>());

            return survivalSync != null;
        }

        void RenderTitle()
        {
            if (titleLabel == null)
                return;

            titleLabel.text = station != null
                ? customTitle ?? EnumDisplayName(CraftingStationValueKeyPrefix, station.StationType.ToString())
                : UiText.Get(StationTitleKey);
        }

        void RefreshDisplay()
        {
            if (station == null)
                return;

            RefreshLabels();
            RefreshProgress();
        }

        ItemId StationOutput =>
            station?.ActiveRecipe?.Output.ItemId ?? station?.Output.ItemId ?? ItemId.None;

        void PinStationRecipe()
        {
            ItemId output = StationOutput;
            if (survivalSync == null || output.IsNone)
                return;
            survivalSync.RecipePin.Toggle(output, RecipePinSource.SmeltingStation);
            RefreshPin();
            PlayUiFeedback(survivalSync.RecipePin.HasPin ? BlockiverseAudioCue.UiPin : BlockiverseAudioCue.UiUnpin);
        }

        void RefreshPin()
        {
            if (pinButton == null)
                return;
            ItemId output = StationOutput;
            bool available = survivalSync != null && !output.IsNone &&
                CraftingRecipeBook.Default.TryGetByOutput(output, out _);
            pinButton.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
            if (available)
                pinButton.text = UiText.Get(survivalSync.RecipePin.PinnedOutputId == output
                    ? "ui.journal.unpin" : "ui.journal.pin_station");
        }

        void RefreshLabels()
        {
            RefreshPin();
            lastContentVersion = station.ContentVersion;

            for (int i = 0; i < FuelSlot; i++)
            {
                bool visible = i < station.InputSlotCount;
                slots.DrawStorage(i, visible ? station.GetInput(i) : ItemStack.Empty, iconLibrary, pending == 0, visible);
            }
            slots.DrawStorage(FuelSlot, station.Fuel, iconLibrary, pending == 0);
            slots.DrawStorage(OutputSlot, station.Output, iconLibrary, pending == 0);
            RefreshHotbar();

            if (pending == 0 && statusTone == StatusTone.Neutral)
                SetStatus(UiText.Get(station.IsActive ? ActiveKey : IdleKey), StatusTone.Neutral);

            collectOutputButton?.SetEnabled(pending == 0 && !station.Output.IsEmpty);
            withdrawInputButton?.SetEnabled(pending == 0 && !station.IsActive && !FirstInputStack().IsEmpty);
            withdrawFuelButton?.SetEnabled(pending == 0 && !station.Fuel.IsEmpty);
            lastProgress = lastSeconds = -1;
        }

        void RefreshProgress()
        {
            if (progressFill == null || progressCaption == null || station == null || lastProgress == station.ProgressTicks)
                return;
            lastProgress = station.ProgressTicks;
            bool ready = !station.Output.IsEmpty;
            float fraction = station.IsActive
                ? Mathf.Clamp01((float)station.ProgressTicks / Mathf.Max(1, station.RequiredTicks))
                : ready ? 1f : 0f;
            progressFill.style.width = Length.Percent(100 * fraction);
            int seconds = Mathf.CeilToInt((station.RequiredTicks - station.ProgressTicks) / (float)SmeltingModel.TicksPerSecond);
            if (lastSeconds == seconds)
                return;
            lastSeconds = seconds;
            progressCaption.text = station.IsActive
                ? UiText.Format("ui.journal.smelting", seconds)
                : UiText.Get(ready ? "ui.journal.output_ready"
                    : !FirstInputStack().IsEmpty && station.Fuel.IsEmpty ? "ui.status.station.no_fuel" : IdleKey);
        }

        void RefreshHotbar()
        {
            if (station == null)
                return;
            slots.DrawHotbar(survivalSync, itemRegistry, iconLibrary, pending == 0);
            SlotNames.Refresh();
        }

        void SetStatus(string message, StatusTone tone)
        {
            statusText = message ?? string.Empty;
            statusTone = tone;
            clearReceiptAt = tone == StatusTone.Confirmed ? Time.unscaledTime + 3f : 0f;
            ApplyStatusToLabel();
        }

        void ApplyStatusToLabel()
        {
            if (statusLabel == null)
                return;

            statusLabel.text = statusText;
            statusLabel.EnableInClassList(StatusConfirmedClassName, statusTone == StatusTone.Confirmed);
            statusLabel.EnableInClassList(StatusRefusedClassName, statusTone == StatusTone.Refused);
        }

        // ui.value.* resolution with the same humanize fallback BlockiverseLocalization uses;
        // duplicated from CraftingScreenController deliberately — the two screens are the only
        // consumers and a shared helper file is outside this migration slice's file set.
        static string EnumDisplayName(string keyPrefix, string enumValueName)
        {
            string key = keyPrefix + ToSnakeCase(enumValueName);
            string resolved = UiText.Get(key);
            return string.Equals(resolved, key, StringComparison.Ordinal)
                ? HumanizeEnumName(enumValueName)
                : resolved;
        }

        static string ToSnakeCase(string value)
        {
            var builder = new StringBuilder(value.Length + 8);
            char previous = '\0';

            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                bool nextIsLower = i + 1 < value.Length && char.IsLower(value[i + 1]);
                if (builder.Length > 0 &&
                    char.IsUpper(character) &&
                    (char.IsLower(previous) || char.IsDigit(previous) || (char.IsUpper(previous) && nextIsLower)))
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(character));
                previous = character;
            }

            return builder.ToString();
        }

        static string HumanizeEnumName(string value)
        {
            var words = new List<string>();
            var builder = new StringBuilder(value.Length);
            char previous = '\0';

            for (int i = 0; i < value.Length; i++)
            {
                char character = value[i];
                bool nextIsLower = i + 1 < value.Length && char.IsLower(value[i + 1]);
                if (builder.Length > 0 &&
                    char.IsUpper(character) &&
                    (char.IsLower(previous) || char.IsDigit(previous) || (char.IsUpper(previous) && nextIsLower)))
                {
                    words.Add(builder.ToString());
                    builder.Clear();
                }

                builder.Append(character);
                previous = character;
            }

            if (builder.Length > 0)
                words.Add(builder.ToString());

            for (int i = 0; i < words.Count; i++)
            {
                string lower = words[i].ToLowerInvariant();
                bool lowerMinorWord = i > 0 && (lower == "a" || lower == "an" || lower == "the" || lower == "of" || lower == "to");
                words[i] = lowerMinorWord ? lower : char.ToUpperInvariant(lower[0]) + lower.Substring(1);
            }

            return string.Join(" ", words);
        }
    }
}
