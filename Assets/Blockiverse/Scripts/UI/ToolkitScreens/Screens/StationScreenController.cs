using Blockiverse.Core;
using Blockiverse.Gameplay;
using System;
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
    [UiToolkitScreen(MenuActions.StationMenuScreen, "Assets/Blockiverse/UI/Documents/StationScreen.uxml",
        1000, 1018, UiToolkitPlacementProfile.Menu)]
    public sealed class StationScreenController : UiToolkitScreenController, IUiToolkitStationScreen
    {
        const string StationTitleKey = "ui.generated.station.title";
        const string IdleKey = "ui.generated.station.idle";
        const string ActiveKey = "ui.common.active";
        const string SendingKey = "ui.common.sending";
        const string FuelAddedKey = "ui.status.station.fuel_added";
        const string InputAddedKey = "ui.status.station.input_added";
        const string CannotDepositKey = "ui.status.station.cannot_deposit";
        const string WithdrewKey = "ui.status.transfer.taken";
        const string CannotWithdrawKey = "ui.status.station.cannot_withdraw";
        const string CollectedKey = "ui.status.transfer.collected";
        const string CannotCollectKey = "ui.status.station.cannot_collect";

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
        Button pinButton, all, ten, one;
        VisualElement recipeChoices;
        Label inputHint, fuelHint, outputHint, beltLabel, packLabel;
        EventCallback<ClickEvent> closeClickCallback;
        int amount;
        int marked = -1;
        ItemStack markedStack;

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
                survivalSync.LocalHotbarSelectionChanged -= RefreshHotbar;
            }
            survivalSync = sync;
            if (survivalSync != null)
            {
                survivalSync.CommandFeedback += OnHostReply;
                survivalSync.LocalInventoryChanged += RefreshHotbar;
                survivalSync.LocalHotbarSelectionChanged += RefreshHotbar;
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
            marked = -1;
            SetAmount(0);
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
            marked = -1;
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
            recipeChoices = new VisualElement { name = "bv-recipe-choices", pickingMode = PickingMode.Ignore };
            recipeChoices.style.flexDirection = FlexDirection.Row;
            pinButton?.parent.Add(recipeChoices);
            if (pinButton != null)
                pinButton.style.display = DisplayStyle.None;
            all = Require<Button>(root, "bv-amount-all", ref allFound);
            ten = Require<Button>(root, "bv-amount-ten", ref allFound);
            one = Require<Button>(root, "bv-amount-one", ref allFound);
            inputHint = Require<Label>(root, "bv-input-hint", ref allFound);
            fuelHint = Require<Label>(root, "bv-fuel-hint", ref allFound);
            outputHint = Require<Label>(root, "bv-output-hint", ref allFound);
            packLabel = Require<Label>(root, "bv-pack-hint", ref allFound);
            beltLabel = Require<Label>(root, "bv-belt-index", ref allFound);
            SetAmount(amount);

            RenderTitle();
            ApplyStatusToLabel();
            RefreshDisplay();

            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            slots.Register(SlotNames, SelectSlot, TakeSlot, Intent);
            Root.RegisterCallback<ClickEvent>(DismissChoice, TrickleDown.TrickleDown);
            if (all != null) all.clicked += All;
            if (ten != null) ten.clicked += Ten;
            if (one != null) one.clicked += One;
            closeClickCallback = _ =>
            {
                PlayUiFeedback(BlockiverseAudioCue.UiCancel);
                MenuController?.CloseStationCrateScreen();
                CloseRequested?.Invoke();
            };
            if (pinButton != null)
                pinButton.clicked += PinStationRecipe;
            closeButton?.RegisterCallback(closeClickCallback);
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            slots.Unregister();
            Root.UnregisterCallback<ClickEvent>(DismissChoice, TrickleDown.TrickleDown);
            if (all != null) all.clicked -= All;
            if (ten != null) ten.clicked -= Ten;
            if (one != null) one.clicked -= One;
            if (pinButton != null)
                pinButton.clicked -= PinStationRecipe;
            if (closeClickCallback != null)
                closeButton?.UnregisterCallback(closeClickCallback);
            closeClickCallback = null;
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            slots.Detach();
            titleLabel = statusLabel = progressCaption = null;
            inputHint = fuelHint = outputHint = packLabel = beltLabel = null;
            progressFill = null;
            recipeChoices?.RemoveFromHierarchy();
            recipeChoices = null;
            closeButton = pinButton = all = ten = one = null;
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
            slots.Invalidate();
            SetAmount(amount);
            RenderTitle();
            RefreshDisplay();
        }

        void All() => SetAmount(0);
        void Ten() => SetAmount(10);
        void One() => SetAmount(1);

        void SetAmount(int value)
        {
            marked = -1;
            amount = value;
            if (all != null)
            {
                all.text = UiText.Get("ui.pack.all");
                all.EnableInClassList("hs-button--selected", amount == 0);
            }
            ten?.EnableInClassList("hs-button--selected", amount == 10);
            one?.EnableInClassList("hs-button--selected", amount == 1);
            RefreshDisplay();
        }

        void DismissChoice(ClickEvent e)
        {
            if (marked < 0 || slots.ContainsButton(e.target as VisualElement)) return;
            marked = -1;
            RefreshDisplay();
        }

        string Intent(int index, ItemStack stack)
        {
            if (station == null) return string.Empty;
            if (marked >= 0) return UiText.Get("ui.pack.cancel_choice");
            return UiText.Get(StationTransfer.Destinations(station.StationType, stack.ItemId) switch
            {
                StationWell.Either => "ui.pack.choose_well",
                StationWell.Input => "ui.pack.into_input",
                StationWell.Fuel => "ui.pack.into_fuel",
                _ => "ui.pack.unusable"
            });
        }

        void SelectSlot(int index)
        {
            if (pending != 0 || station == null || !DiscoverSurvivalSync()) return;
            if (marked >= 0)
            {
                marked = -1;
                RefreshDisplay();
                return;
            }
            var stack = survivalSync.LocalInventory.GetSlot(index);
            switch (StationTransfer.Destinations(station.StationType, stack.ItemId))
            {
                case StationWell.Either:
                    marked = index;
                    markedStack = stack;
                    PlayUiFeedback(BlockiverseAudioCue.UiSlot);
                    RefreshDisplay();
                    break;
                case StationWell.Input:
                    Deposit(index, stack, false);
                    break;
                case StationWell.Fuel:
                    Deposit(index, stack, true);
                    break;
                default:
                    PlayUiFeedback(BlockiverseAudioCue.ToolWrong);
                    SetStatus(UiText.Get(stack.IsEmpty ? "ui.pack.empty" : "ui.pack.unusable"), StatusTone.Refused);
                    break;
            }
        }

        void Deposit(int index, ItemStack stack, bool fuel)
        {
            int count = amount == 0 ? stack.Count : Math.Min(stack.Count, amount);
            bool sent;
            var result = fuel
                ? survivalSync.TrySubmitStationDepositFuel(stationPosition, stack.ItemId, count, out sent, index)
                : survivalSync.TrySubmitStationDepositInput(stationPosition, stack.ItemId, count, out sent, index);
            Report(result, sent);
        }

        void TakeSlot(int index)
        {
            if (station == null || pending != 0 || !DiscoverSurvivalSync()) return;
            if (marked >= 0)
            {
                int source = marked;
                marked = -1;
                if ((index == FuelSlot || index < station.InputSlotCount) &&
                    survivalSync.LocalInventory.GetSlot(source).Equals(markedStack))
                    Deposit(source, markedStack, index == FuelSlot);
                else RefreshDisplay();
                return;
            }
            if (index == OutputSlot)
            {
                var result = survivalSync.TrySubmitStationCollect(stationPosition, out bool sent);
                Report(result, sent);
            }
            else if (index == FuelSlot || index < station.InputSlotCount)
                Withdraw(index);
        }

        void Withdraw(int index)
        {
            bool isFuel = index == FuelSlot;
            ItemStack target = isFuel ? station.Fuel : station.GetInput(index);
            if (target.IsEmpty) return;
            bool sentToHost;
            SurvivalCommandResult result = isFuel
                ? survivalSync.TrySubmitStationWithdrawFuel(stationPosition, target.ItemId, target.Count, out sentToHost)
                : survivalSync.TrySubmitStationWithdrawInput(stationPosition, target.ItemId, target.Count, out sentToHost, index);

            Report(result, sentToHost);
        }

        void SetPending(uint request) => pending = request;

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
            SetStatus(UiText.Format(key, BlockiverseLocalization.DisplayName(result.FailureReason)), StatusTone.Refused);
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
                ? customTitle ?? BlockiverseLocalization.DisplayName(station.StationType)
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

        void ShowChoices()
        {
            if (recipeChoices == null) return;
            recipeChoices.Clear();
            recipeChoices.style.display = station.RequiresChoice ? DisplayStyle.Flex : DisplayStyle.None;
            var fuel = station.Fuel.IsEmpty ? ItemId.Embercoal : station.Fuel.ItemId;
            foreach (var recipe in station.Choices)
            {
                var output = recipe.Output.ItemId;
                var registry = itemRegistry ?? ItemRegistry.Default;
                int cost = SmeltingModel.FuelUnitsRequired(recipe.TimeTicks, fuel, station.StationType);
                var button = new Button(() =>
                {
                    if (pending != 0 || survivalSync == null || station == null || !station.RequiresChoice) return;
                    var result = survivalSync.TrySubmitStationChoice(stationPosition, output, out bool sent);
                    Report(result, sent);
                });
                button.text = $"{recipe.Output.Count} × {registry.Get(output).Name}  ·  {cost} × {registry.Get(fuel).Name}";
                button.AddToClassList("hs-button");
                button.style.flexGrow = 1;
                button.SetEnabled(pending == 0 && survivalSync != null && station.CanStart(recipe));
                recipeChoices.Add(button);
            }
        }

        void RefreshLabels()
        {
            ShowChoices();
            RefreshPin();
            lastContentVersion = station.ContentVersion;
            bool choose = marked >= 0;
            slots.ShowDestinations(choose);
            if (inputHint != null)
            {
                inputHint.text = UiText.Get(choose ? "ui.pack.put_input" : "ui.pack.input");
                fuelHint.text = UiText.Get(choose ? "ui.pack.put_fuel" : "ui.pack.fuel");
                outputHint.text = UiText.Get("ui.pack.output");
                packLabel.text = UiText.Get(choose ? "ui.pack.choose_well" : "ui.pack.deposit");
            }
            for (int i = 0; i < FuelSlot; i++)
            {
                bool visible = i < station.InputSlotCount;
                var stack = visible ? station.GetInput(i) : ItemStack.Empty;
                slots.DrawStorage(i, stack, iconLibrary,
                    pending == 0 && (choose || !station.IsActive && !stack.IsEmpty), visible, choose);
            }
            slots.DrawStorage(FuelSlot, station.Fuel, iconLibrary, pending == 0 &&
                (choose || !station.Fuel.IsEmpty), destination: choose);
            slots.DrawStorage(OutputSlot, station.Output, iconLibrary, pending == 0 &&
                (choose || !station.Output.IsEmpty));
            RefreshHotbar();

            if (pending == 0 && statusTone == StatusTone.Neutral)
                SetStatus(UiText.Get(station.IsActive ? ActiveKey : IdleKey), StatusTone.Neutral);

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
            var inv = survivalSync != null ? survivalSync.LocalInventory : null;
            if (marked >= 0 && (inv == null || !inv.GetSlot(marked).Equals(markedStack)))
            {
                marked = -1;
                RefreshLabels();
                return;
            }
            int held = survivalSync != null ? survivalSync.SelectedHotbarSlotIndex : -1;
            if (beltLabel != null)
                beltLabel.text = held < 0 ? string.Empty : UiText.Get("ui.pack.belt", ("slot", held + 1),
                    ("maximum", Inventory.DefaultHotbarSlotCount));
            slots.DrawPack(inv, itemRegistry, iconLibrary, pending == 0, held, marked);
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
    }
}
