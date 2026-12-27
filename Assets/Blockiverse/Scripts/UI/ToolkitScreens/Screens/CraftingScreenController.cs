using System;
using System.Collections.Generic;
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
    // The Craft tab previews recipes against the inventory and stations within reach.
    [UiToolkitScreen(MenuActions.CraftingScreen, "Assets/Blockiverse/UI/Documents/CraftingScreen.uxml",
        PackScreenController.Width, PackScreenController.Height, UiToolkitPlacementProfile.Menu)]
    public sealed partial class CraftingScreenController : PackScreenController
    {
        const string RepairLabelKey = "ui.generated.crafting.repair";

        const string ReadyKey = "ui.status.crafting.ready";
        const string RecipeUnavailableKey = "ui.status.crafting.recipe_unavailable";
        const string CraftedKey = "ui.status.crafting.crafted";
        const string CannotCraftKey = "ui.status.crafting.cannot_craft";
        const string PendingKey = "ui.status.crafting.pending";
        const string ToolRepairedKey = "ui.status.crafting.tool_repaired";
        const string RepairingKey = "ui.status.crafting.repairing";
        const string CannotRepairKey = "ui.status.crafting.cannot_repair";
        const string StackKey = "ui.common.stack";
        const string StatusConfirmedClassName = "hs-status--confirmed";
        const string StatusRefusedClassName = "hs-status--refused";
        internal const float StationScanIntervalSeconds = 0.5f;

        enum StatusTone
        {
            Neutral,
            Confirmed,
            Refused
        }

        // In addition to All, each filter corresponds to a place that makes recipes.
        // The Mend Bench has a separate action, not a recipe.
        static readonly CraftingStation?[] Categories =
        {
            null, CraftingStation.None, CraftingStation.BuildTable, CraftingStation.PrepBoard,
            CraftingStation.Campfire, CraftingStation.ClayKiln, CraftingStation.BellowsForge
        };
        static readonly string[] CategoryKeys =
        {
            "ui.craft.all", "ui.craft.hand", "ui.craft.table", "ui.craft.prep",
            "ui.craft.fire", "ui.craft.kiln", "ui.craft.forge"
        };
        readonly List<CraftingRecipe> rows = new();
        readonly List<CraftingRecipe> unavailable = new();
        readonly Button[] filters = new Button[Categories.Length];
        readonly Action[] selectCategory = new Action[Categories.Length];
        ListView list;
        VisualElement repairRow;
        Label titleLabel, statusLabel, empty, repairHint;
        VisualElement help;
        Button showAll;
        Button repairButton, closeButton, filter;
        bool readyOnly = true;
        CraftingStation? category;
        CraftingStation openedAt;
        CraftingStation focusOnOpen;

        RecipePinState localPin;
        RecipePinState Pin => survivalSync != null ? survivalSync.RecipePin : localPin;
        uint pendingRequest;
        ItemId pendingOutput;
        CraftingRecipeBook recipeBook;
        Inventory inventory;
        ItemRegistry itemRegistry;
        CraftingStationSet availableStations;
        MultiplayerSurvivalSync survivalSync;
        CreativeWorldManager worldManager;
        BlockiverseItemIconLibrary iconLibrary;
        float nextStationScanTime;
        CraftingStationSet lastScannedStations;
        int lastStationRevision;
        BlockPosition? lastRecipeOrigin;

        string statusText = string.Empty;
        StatusTone statusTone = StatusTone.Neutral;

        BlockiverseVfxCuePlayer vfxCuePlayer;

        public event Action CraftingChanged;
        public IReadOnlyList<CraftingRecipe> VisibleRecipes => rows;
        public bool CanCraft(ItemId output) => !AwaitingHost && inventory != null && recipeBook != null &&
            recipeBook.TryGetByOutput(output, out var recipe) && Preview(recipe).Succeeded;

        public override string ScreenId => MenuActions.CraftingScreen;

        public void ConfigureSurvivalSync(MultiplayerSurvivalSync sync)
        {
            if (survivalSync != null)
            {
                survivalSync.LocalInventoryChanged -= OnLocalInventoryChanged;
                survivalSync.CommandFeedback -= OnHostReply;
                survivalSync.LocalHotbarSelectionChanged -= RefreshRepair;
            }
            pendingRequest = 0;
            survivalSync = sync;
            if (sync != null)
            {
                sync.LocalInventoryChanged += OnLocalInventoryChanged;
                sync.CommandFeedback += OnHostReply;
                sync.LocalHotbarSelectionChanged += RefreshRepair;
            }
        }

        public void Bind(
            CraftingRecipeBook targetRecipeBook,
            Inventory targetInventory,
            ItemRegistry registry = null,
            CraftingStation station = CraftingStation.None)
        {
            if (!ReferenceEquals(recipeBook, targetRecipeBook) || !ReferenceEquals(inventory, targetInventory))
            {
                category = null;
                readyOnly = true;
                localPin = null;
                pendingRequest = 0;
            }
            recipeBook = targetRecipeBook ?? throw new ArgumentNullException(nameof(targetRecipeBook));
            if (survivalSync == null)
                localPin ??= new RecipePinState(recipeBook);
            inventory = targetInventory ?? throw new ArgumentNullException(nameof(targetInventory));
            itemRegistry = registry ?? ItemRegistry.Default;
            availableStations = CraftingStationSet.Of(station);
            SetStatus(UiText.Get(ReadyKey), StatusTone.Neutral);
            Refresh();
        }

        // Updates the set of stations currently in reach so station-gated recipes become
        // craftable when the player stands at the station (§8).
        public void SetAvailableStations(CraftingStationSet stations)
        {
            availableStations = stations;
            Refresh();
        }

        protected override void OnAwake()
        {
            if (!Application.isPlaying)
                return;

            itemRegistry = ItemRegistry.Default;
            ConfigureSurvivalSync(FindNetworkComponent<MultiplayerSurvivalSync>());
            worldManager = FindWorldComponent<CreativeWorldManager>();
            iconLibrary = FindRigComponent<BlockiverseItemIconLibrary>();

            Inventory boundInventory = survivalSync != null ? survivalSync.LocalInventory : new Inventory(itemRegistry);
            Bind(CraftingRecipeBook.Default, boundInventory, itemRegistry, CraftingStation.None);

        }

        void OnDestroy() => ConfigureSurvivalSync(null);

        protected override bool OnAttach(VisualElement root)
        {
            bool found = true;
            repairRow = Require<VisualElement>(root, "bv-repair-row", ref found);
            repairButton = Require<Button>(root, "bv-repair", ref found);
            repairHint = Require<Label>(root, "bv-repair-hint", ref found);
            titleLabel = Require<Label>(root, "bv-crafting-title", ref found);
            statusLabel = Require<Label>(root, "bv-crafting-status", ref found);
            empty = Require<Label>(root, "bv-empty-recipes", ref found);
            help = Require<VisualElement>(root, "bv-craft-help", ref found);
            showAll = Require<Button>(root, "bv-show-all", ref found);
            filter = Require<Button>(root, "bv-ready-only", ref found);
            closeButton = Require<Button>(root, "bv-crafting-close", ref found);
            list = Require<ListView>(root, "bv-recipes", ref found);
            for (int i = 0; i < filters.Length; ++i)
                filters[i] = Require<Button>(root, "bv-category-" + i, ref found);
            if (!found) return false;
            list.selectionType = SelectionType.None;
            list.virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight;
            list.fixedItemHeight = 84;
            list.makeItem = () => new RecipeRow(CraftRow, TogglePin);
            list.bindItem = BindRow;
            list.itemsSource = rows;
            ApplyStatusToLabel();
            Refresh();
            return true;
        }

        protected override void OnRegisterCallbacks()
        {
            base.OnRegisterCallbacks();
            for (int i = 0; i < filters.Length; i++)
            {
                if (filters[i] == null) continue;
                int index = i;
                selectCategory[i] = () => Filter(Categories[index], readyOnly);
                filters[i].clicked += selectCategory[i];
            }
            if (showAll != null) showAll.clicked += ShowAll;
            if (filter != null) filter.clicked += ToggleAvailability;
            if (repairButton != null) repairButton.clicked += Repair;
            if (closeButton != null) closeButton.clicked += CloseScreen;
            if (LocalizationSettings.HasSettings)
                GameTextTable.Ready += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            base.OnUnregisterCallbacks();
            for (int i = 0; i < filters.Length; ++i)
            {
                if (filters[i] != null) filters[i].clicked -= selectCategory[i];
                selectCategory[i] = null;
            }
            if (showAll != null) showAll.clicked -= ShowAll;
            if (filter != null) filter.clicked -= ToggleAvailability;
            if (repairButton != null) repairButton.clicked -= Repair;
            if (closeButton != null) closeButton.clicked -= CloseScreen;
            if (list != null)
            {
                list.itemsSource = null;
                list.bindItem = null;
                list.makeItem = null;
            }
            if (LocalizationSettings.HasSettings)
                GameTextTable.Ready -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            Array.Clear(filters, 0, filters.Length);
            list = null;
            showAll = filter = repairButton = closeButton = null;
            help = null;
            repairRow = null;
            titleLabel = statusLabel = empty = repairHint = null;
        }

        void ToggleAvailability() => Filter(category, !readyOnly);
        public void ShowAll() => Filter(null, false);

        public void Filter(CraftingStation? only, bool makeable)
        {
            category = only;
            readyOnly = makeable;
            ClearFinishedStatus();
            Refresh();
            ScrollToTop();
            PlayFeedback(BlockiverseAudioCue.UiPage);
        }

        void ScrollToTop()
        {
            if (list?.panel != null && rows.Count > 0) list.ScrollToItem(0);
        }

        public void FocusStationOnOpen(CraftingStation station) => focusOnOpen = station;

        protected override ScrollView TabScroll => list?.Q<ScrollView>();

        protected override void OnShown()
        {
            bool restore = ReturningToTab && focusOnOpen == CraftingStation.None;
            openedAt = focusOnOpen;
            if (!restore)
            {
                category = focusOnOpen is CraftingStation.None or CraftingStation.MendBench ? null : focusOnOpen;
                readyOnly = category == null;
            }
            focusOnOpen = CraftingStation.None;
            nextStationScanTime = 0f;
            ScanNearbyStations();
            ClearFinishedStatus();
            Refresh();
            if (!restore) ScrollToTop();
        }

        void ClearFinishedStatus()
        {
            if (AwaitingHost)
                return;
            pendingRequest = 0;
            SetStatus(string.Empty, StatusTone.Neutral);
        }

        bool AwaitingHost => pendingRequest != 0 && survivalSync != null && survivalSync.IsAwaitingHost(pendingRequest);

        void Update()
        {
            if (!IsVisible)
                return;
            if (pendingRequest != 0 && !AwaitingHost)
            {
                pendingRequest = 0;
                SetStatus(UiText.Get("ui.journal.no_reply"), StatusTone.Refused);
                Refresh();
            }
            ScanNearbyStations();
        }

        void ScanNearbyStations()
        {
            if (worldManager == null || worldManager.World == null)
                return;

            if (Time.unscaledTime < nextStationScanTime)
                return;

            nextStationScanTime = Time.unscaledTime + StationScanIntervalSeconds;

            CraftingStationSet stations;
            if (survivalSync != null)
                stations = survivalSync.LocalCraftingStations();
            else
            {
                Camera head = BlockiverseWorldPresentation.ResolveLocalViewer(worldManager);
                Transform scanOrigin = head != null ? head.transform : transform;
                stations = StationProximity.ScanNearby(worldManager.World, CreativeInteractionController.ToBlockPosition(scanOrigin.position));
            }
            int revision = survivalSync != null ? survivalSync.StationRevision : 0;
            var recipeOrigin = survivalSync != null ? survivalSync.RecipeOrigin : null;
            if (stations.Equals(availableStations) && revision == lastStationRevision && recipeOrigin == lastRecipeOrigin)
                return;

            lastRecipeOrigin = recipeOrigin;
            lastStationRevision = revision;
            lastScannedStations = stations;
            SetAvailableStations(stations);
        }

        void OnLocalInventoryChanged()
        {
            if (survivalSync != null && !ReferenceEquals(inventory, survivalSync.LocalInventory))
            {
                // Changing the authoritative inventory also resets pending requests.
                Bind(recipeBook ?? CraftingRecipeBook.Default, survivalSync.LocalInventory, itemRegistry, CraftingStation.None);
                SetAvailableStations(lastScannedStations);
                return;
            }
            if (IsVisible || !Application.isPlaying) Refresh();
        }

        void OnSelectedLocaleChanged(Locale _) => Refresh();

        void CloseScreen()
        {
            PlayFeedback(BlockiverseAudioCue.UiCancel);
            MenuController?.CloseCraftingScreen();
        }

        void Repair()
        {
            if (!AwaitingHost && availableStations.Contains(CraftingStation.MendBench))
                TryRepairHeldTool();
        }

        CraftingStation EffectiveStationFor(CraftingRecipe recipe) =>
            availableStations.Contains(recipe.RequiredStation) ? recipe.RequiredStation : CraftingStation.None;

        public CraftingResult TryCraftByOutput(ItemId outputItemId)
        {
            EnsureBound();

            if (!recipeBook.TryGetByOutput(outputItemId, out CraftingRecipe recipe))
            {
                SetStatus(UiText.Get(RecipeUnavailableKey), StatusTone.Refused);
                PlayFeedback(BlockiverseAudioCue.CraftFail);
                return CraftingResult.Failure(CraftingFailureReason.MissingIngredient, outputItemId);
            }

            return TryCraft(recipe);
        }

        CraftingResult TryCraft(CraftingRecipe recipe)
        {
            if (survivalSync != null)
                return TryCraftAuthoritative(recipe);

            CraftingResult result = CraftingService.TryCraft(inventory, recipe, EffectiveStationFor(recipe));
            SetStatus(
                result.Succeeded
                    ? UiText.Format(CraftedKey, FormatStack(recipe.Output))
                    : UiText.Format(
                        CannotCraftKey,
                        itemRegistry.Get(recipe.Output.ItemId).Name,
                        BlockiverseLocalization.DisplayName(result.FailureReason)),
                result.Succeeded ? StatusTone.Confirmed : StatusTone.Refused);
            PlayFeedback(result.Succeeded ? BlockiverseAudioCue.CraftSuccess : BlockiverseAudioCue.CraftFail);

            if (result.Succeeded)
            {
                CraftingChanged?.Invoke();
            }
            Refresh();
            return result;
        }

        static string FailureText(SurvivalCommandResult command) =>
            command.CraftingFailureReason == CraftingFailureReason.None
                ? AimText.Refused(command.FailureReason)
                : BlockiverseLocalization.DisplayName(command.CraftingFailureReason);

        CraftingResult TryCraftAuthoritative(CraftingRecipe recipe)
        {
            SurvivalCommandResult command = survivalSync.TrySubmitCraft(recipe.Output.ItemId, EffectiveStationFor(recipe), out bool sentToHost);
            bool acceptedOrPending = command.Accepted || command.PendingHostValidation || sentToHost;

            if (command.Accepted)
                SetStatus(UiText.Format(CraftedKey, FormatStack(recipe.Output)), StatusTone.Confirmed);
            else if (sentToHost)
            {
                WaitForHost(command, recipe.Output.ItemId);
                SetStatus(UiText.Format(PendingKey, itemRegistry.Get(recipe.Output.ItemId).Name), StatusTone.Neutral);
            }
            else
                SetStatus(
                    UiText.Format(
                        CannotCraftKey,
                        itemRegistry.Get(recipe.Output.ItemId).Name,
                        FailureText(command)),
                    StatusTone.Refused);
            Refresh();
            if (!sentToHost)
                PlayFeedback(command.Accepted ? BlockiverseAudioCue.CraftSuccess : BlockiverseAudioCue.CraftFail);

            if (command.Accepted)
                CraftingChanged?.Invoke();

            if (acceptedOrPending) return CraftingResult.Success();
            var reason = command.CraftingFailureReason;
            return CraftingResult.Failure(reason == CraftingFailureReason.None
                ? CraftingFailureReason.CommandRejected : reason, recipe.Output.ItemId);
        }

        public bool TryRepairHeldTool(int toolSlotIndex = -1)
        {
            EnsureBound();

            if (survivalSync != null)
            {
                SurvivalCommandResult command = survivalSync.TrySubmitRepair(out bool sentToHost, toolSlotIndex);
                bool acceptedOrPending = command.Accepted || command.PendingHostValidation || sentToHost;

                if (command.Accepted)
                    SetStatus(UiText.Get(ToolRepairedKey), StatusTone.Confirmed);
                else if (sentToHost)
                {
                    WaitForHost(command, ItemId.None);
                    SetStatus(UiText.Get(RepairingKey), StatusTone.Neutral);
                }
                else
                    SetStatus(
                        UiText.Format(
                            CannotRepairKey,
                            FailureText(command)),
                        StatusTone.Refused);
                Refresh();
                if (!sentToHost)
                PlayFeedback(command.Accepted ? BlockiverseAudioCue.CraftSuccess : BlockiverseAudioCue.CraftFail);

                if (command.Accepted)
                    CraftingChanged?.Invoke();

                return acceptedOrPending;
            }

            CraftingStation station = availableStations.Contains(CraftingStation.MendBench)
                ? CraftingStation.MendBench
                : CraftingStation.None;
            RepairResult result = MendBenchRepair.TryRepair(itemRegistry, inventory, Math.Max(0, toolSlotIndex), station);

            SetStatus(
                result.Succeeded
                    ? UiText.Get(ToolRepairedKey)
                    : UiText.Format(
                        CannotRepairKey,
                        BlockiverseLocalization.DisplayName(result.FailureReason)),
                result.Succeeded ? StatusTone.Confirmed : StatusTone.Refused);
            Refresh();
            PlayFeedback(result.Succeeded ? BlockiverseAudioCue.CraftSuccess : BlockiverseAudioCue.CraftFail);

            if (result.Succeeded)
                CraftingChanged?.Invoke();

            return result.Succeeded;
        }

        public void Refresh()
        {
            rows.Clear();
            unavailable.Clear();
            if (recipeBook == null || inventory == null) return;
            if (Pin != null)
                foreach (var output in Pin.Outputs)
                    if (recipeBook.TryGetByOutput(output, out var recipe)) rows.Add(recipe);
            string emptyReason = "ui.craft.filtered";
            foreach (var recipe in recipeBook.All)
            {
                if (Pin?.Contains(recipe.Output.ItemId) == true || category.HasValue && recipe.RequiredStation != category) continue;
                var preview = Preview(recipe);
                if (preview.Succeeded) rows.Add(recipe);
                else if (!readyOnly) unavailable.Add(recipe);
                else if (emptyReason == "ui.craft.filtered" || preview.FailureReason == CraftingFailureReason.MissingIngredient)
                    emptyReason = preview.FailureReason switch
                    {
                        CraftingFailureReason.MissingIngredient => "ui.craft.materials",
                        CraftingFailureReason.MissingStation => "ui.craft.station",
                        CraftingFailureReason.TimedRecipeRequiresStation => "ui.craft.timed",
                        CraftingFailureReason.OutputBlocked => "ui.craft.output",
                        _ => "ui.craft.filtered"
                    };
            }
            rows.AddRange(unavailable);
            if (list == null || filter == null) return;
            titleLabel.text = openedAt != CraftingStation.None && availableStations.Contains(openedAt)
                ? BlockiverseLocalization.DisplayName(openedAt) : UiText.Get("ui.wrist.pack");
            for (int i = 0; i < filters.Length; ++i)
            {
                filters[i].text = UiText.Get(CategoryKeys[i]);
                filters[i].EnableInClassList("hs-button--selected", Categories[i] == category);
            }
            filter.text = UiText.Get(readyOnly ? "ui.craft.ready" : "ui.craft.every");
            filter.EnableInClassList("hs-button--selected", readyOnly);
            empty.text = UiText.Get(emptyReason);
            help.style.display = rows.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            list.style.display = rows.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            RefreshRepair();
            list.RefreshItems();
        }

        void RefreshRepair()
        {
            if (repairRow == null || inventory == null || itemRegistry == null) return;
            bool near = availableStations.Contains(CraftingStation.MendBench);
            repairRow.style.display = near ? DisplayStyle.Flex : DisplayStyle.None;
            if (!near) return;
            int slot = survivalSync != null ? survivalSync.SelectedHotbarSlotIndex : 0;
            var preview = MendBenchRepair.TryRepair(itemRegistry, inventory.Copy(), slot, CraftingStation.MendBench);
            repairButton.text = UiText.Get(RepairLabelKey);
            repairButton.SetEnabled(!AwaitingHost && preview.Succeeded);
            var tool = inventory.GetSlot(slot);
            var material = !tool.IsEmpty && itemRegistry.TryGet(tool.ItemId, out var held)
                ? MendBenchRepair.RepairMaterialForTier(held.ToolTier) : ItemId.None;
            repairHint.text = !material.IsNone && (preview.Succeeded || preview.FailureReason == RepairFailureReason.MissingRepairMaterial)
                ? UiText.Get("ui.craft.mend", ("tool", itemRegistry.Get(tool.ItemId).Name),
                    ("material", itemRegistry.Get(material).Name), ("count", inventory.CountOf(material))) : BlockiverseLocalization.DisplayName(preview.FailureReason);
        }

        void WaitForHost(SurvivalCommandResult command, ItemId output)
        {
            pendingRequest = command.RequestId;
            pendingOutput = output;
        }

        void OnHostReply(SurvivalCommandResult result, BlockPosition _)
        {
            if (pendingRequest == 0 || result.RequestId != pendingRequest ||
                (result.CommandKind != SurvivalCommandKind.CraftRecipe && result.CommandKind != SurvivalCommandKind.RepairTool))
                return;

            pendingRequest = 0;
            bool craft = result.CommandKind == SurvivalCommandKind.CraftRecipe;
            if (result.Accepted)
            {
                SetStatus(craft ? UiText.Format(CraftedKey, FormatStack(result.Item)) : UiText.Get(ToolRepairedKey),
                    StatusTone.Confirmed);
                CraftingChanged?.Invoke();
            }
            else
            {
                string reason = FailureText(result);
                SetStatus(craft ? UiText.Format(CannotCraftKey, itemRegistry.Get(pendingOutput).Name, reason)
                    : UiText.Format(CannotRepairKey, reason), StatusTone.Refused);
            }
            Refresh();
            if (IsVisible)
                PlayFeedback(result.Accepted ? BlockiverseAudioCue.CraftSuccess : BlockiverseAudioCue.CraftFail);
        }
        string FormatStack(ItemStack stack)
        {
            ItemDefinition definition = itemRegistry.Get(stack.ItemId);
            return UiText.Format(StackKey, definition.Name, stack.Count);
        }
        void SetStatus(string message, StatusTone tone)
        {
            statusText = message ?? string.Empty;
            statusTone = tone;
            ApplyStatusToLabel();
        }

        void ApplyStatusToLabel()
        {
            if (statusLabel == null)
                return;

            statusLabel.text = statusText;
            // Keep the footer in place when the result clears under a stationary ray.
            statusLabel.style.visibility = string.IsNullOrEmpty(statusText) ? Visibility.Hidden : Visibility.Visible;
            statusLabel.EnableInClassList(StatusConfirmedClassName, statusTone == StatusTone.Confirmed);
            statusLabel.EnableInClassList(StatusRefusedClassName, statusTone == StatusTone.Refused);
        }

        void PlayFeedback(BlockiverseAudioCue cue)
        {
            PlayUiFeedback(cue);
            DiscoverVfxFeedback();

            // Visual punctuation at the panel itself: sparks on success, a dull puff on failure.
            if (cue == BlockiverseAudioCue.CraftSuccess)
                vfxCuePlayer?.PlayCue(BlockiverseVfxCue.CraftSuccessSpark, transform.position);
            else if (cue == BlockiverseAudioCue.CraftFail)
                vfxCuePlayer?.PlayCue(BlockiverseVfxCue.CraftFailPuff, transform.position);
        }

        void DiscoverVfxFeedback()
        {
            if (!Application.isPlaying)
                return;

            if (vfxCuePlayer == null)
                vfxCuePlayer = FindRigComponent<BlockiverseVfxCuePlayer>();
        }

        void EnsureBound()
        {
            if (recipeBook == null || inventory == null)
                throw new InvalidOperationException("Crafting screen has not been bound.");
        }
    }
}
