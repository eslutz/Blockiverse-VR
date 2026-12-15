using System;
using System.Collections.Generic;
using System.Text;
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
    // Selecting a row previews it. Only the Craft action submits the recipe.
    [UiToolkitScreen(MenuActions.CraftingScreen, "Assets/Blockiverse/UI/Documents/CraftingScreen.uxml",
        1000, 904, UiToolkitPlacementProfile.Menu)]
    public sealed class CraftingScreenController : UiToolkitScreenController
    {
        public const int RecipeRowCount = 5;

        // Requested table entry (english "Repair Held Tool"); UiText.Get falls back to the key
        // string until the entry lands centrally.
        const string RepairLabelKey = "ui.generated.crafting.repair";

        const string ReadyKey = "ui.status.crafting.ready";
        const string RecipeUnavailableKey = "ui.status.crafting.recipe_unavailable";
        const string CraftedKey = "ui.status.crafting.crafted";
        const string CannotCraftKey = "ui.status.crafting.cannot_craft";
        const string PendingKey = "ui.status.crafting.pending";
        const string ToolRepairedKey = "ui.status.crafting.tool_repaired";
        const string RepairingKey = "ui.status.crafting.repairing";
        const string CannotRepairKey = "ui.status.crafting.cannot_repair";
        const string PageKey = "ui.common.page";
        const string StackKey = "ui.common.stack";

        // The ui.value.* namespaces resolve almost entirely through humanized fallbacks by
        // design (same shape as BlockiverseLocalization.DisplayName).
        const string CraftingFailureValueKeyPrefix = "ui.value.crafting_failure.";
        const string SurvivalCommandFailureValueKeyPrefix = "ui.value.survival_command_failure.";
        const string RepairFailureValueKeyPrefix = "ui.value.repair_failure.";

        const string StatusConfirmedClassName = "hs-status--confirmed";
        const string StatusRefusedClassName = "hs-status--refused";

        // Station proximity scan cadence, mirrored from SurvivalHudController (§8: cheap cube
        // scan to unlock station-gated recipes without per-frame world reads).
        const float StationScanIntervalSeconds = 0.5f;

        enum StatusTone
        {
            Neutral,
            Confirmed,
            Refused
        }

        JournalRecipeView details;
        Label availability;
        Label pinStatus;
        Button pinButton;
        Button craftButton;
        Button inventoryButton;
        int selectedRow;
        CraftingRecipe selectedRecipe;
        RecipePinState localPin;
        RecipePinState Pin => survivalSync != null ? survivalSync.RecipePin : localPin;
        uint pendingRequest;
        ItemId pendingOutput;

        readonly Button[] recipeButtons = new Button[RecipeRowCount];
        readonly VisualElement[] recipeIcons = new VisualElement[RecipeRowCount];
        readonly Label[] recipeLabels = new Label[RecipeRowCount];
        Button repairButton;
        Button previousPageButton;
        Button nextPageButton;
        Label titleLabel;
        Label pageLabel;
        CraftingStation focusOnOpen;
        CraftingStation openedFrom;
        static readonly CraftingStation[] InstantStations =
        {
            CraftingStation.BuildTable, CraftingStation.PrepBoard, CraftingStation.Campfire, CraftingStation.MendBench
        };
        Label statusLabel;
        Button closeButton;

        EventCallback<ClickEvent>[] recipeClickCallbacks;
        EventCallback<ClickEvent> repairClickCallback;
        EventCallback<ClickEvent> previousPageClickCallback;
        EventCallback<ClickEvent> nextPageClickCallback;
        EventCallback<ClickEvent> closeClickCallback;

        CraftingRecipeBook recipeBook;
        Inventory inventory;
        ItemRegistry itemRegistry;
        CraftingStationSet availableStations;
        MultiplayerSurvivalSync survivalSync;
        CreativeWorldManager worldManager;
        BlockiverseItemIconLibrary iconLibrary;

        // GetSortedRecipes cache: CraftingRecipeBook is append-only (Register), so the bound
        // book instance plus its recipe count identifies the content that produced the list.
        readonly List<CraftingRecipe> sortedRecipesCache = new();
        CraftingRecipeBook sortedRecipesSource;
        int sortedRecipesSourceCount = -1;
        int recipePage;

        float nextStationScanTime;
        CraftingStationSet lastScannedStations;

        string statusText = string.Empty;
        StatusTone statusTone = StatusTone.Neutral;

        BlockiverseVfxCuePlayer vfxCuePlayer;

        public event Action CraftingChanged;
        public int RecipePage => recipePage;

        public override string ScreenId => MenuActions.CraftingScreen;

        // Routes crafting through the host-authoritative survival sync when present, so a
        // remote client cannot craft against its local inventory mirror without host
        // validation. Falls back to local CraftingService for isolated use (tests, no
        // networking) — same contract as the uGUI panel.
        public void ConfigureSurvivalSync(MultiplayerSurvivalSync sync)
        {
            if (survivalSync != null)
            {
                survivalSync.LocalInventoryChanged -= OnLocalInventoryChanged;
                survivalSync.CommandFeedback -= OnHostReply;
            }
            pendingRequest = 0;
            survivalSync = sync;
            if (sync != null)
            {
                sync.LocalInventoryChanged += OnLocalInventoryChanged;
                sync.CommandFeedback += OnHostReply;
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
                selectedRow = recipePage = 0;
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

            // Runtime self-bind, mirroring what SurvivalHudController.BindValidationState does
            // for the uGUI crafting panel: the authoritative survival inventory when the sync
            // is present, a standalone inventory otherwise.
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
            bool allFound = true;

            for (int i = 0; i < RecipeRowCount; i++)
            {
                int rowNumber = i + 1;
                recipeButtons[i] = Require<Button>(root, "bv-recipe-" + rowNumber, ref allFound);
                recipeIcons[i] = Require<VisualElement>(root, "bv-recipe-icon-" + rowNumber, ref allFound);
                recipeLabels[i] = Require<Label>(root, "bv-recipe-label-" + rowNumber, ref allFound);
            }

            repairButton = Require<Button>(root, "bv-repair", ref allFound);
            previousPageButton = Require<Button>(root, "bv-page-previous", ref allFound);
            nextPageButton = Require<Button>(root, "bv-page-next", ref allFound);
            titleLabel = Require<Label>(root, "bv-crafting-title", ref allFound);
            pageLabel = Require<Label>(root, "bv-page-label", ref allFound);
            statusLabel = Require<Label>(root, "bv-crafting-status", ref allFound);
            availability = Require<Label>(root, "bv-recipe-state", ref allFound);
            pinStatus = Require<Label>(root, "bv-pin-status", ref allFound);
            pinButton = Require<Button>(root, "bv-pin-recipe", ref allFound);
            craftButton = Require<Button>(root, "bv-craft", ref allFound);
            inventoryButton = Require<Button>(root, "bv-open-inventory", ref allFound);
            details = new JournalRecipeView(root);
            allFound &= details.Bound;
            closeButton = Require<Button>(root, "bv-crafting-close", ref allFound);

            // Runtime label (no table entry yet; the requested key resolves once it lands).
            if (repairButton != null)
                repairButton.text = UiText.Get(RepairLabelKey);

            // Brand-new elements know nothing: re-render the pending state into them.
            ApplyStatusToLabel();
            Refresh();

            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            recipeClickCallbacks = new EventCallback<ClickEvent>[RecipeRowCount];
            for (int i = 0; i < RecipeRowCount; i++)
            {
                int visibleIndex = i;
                recipeClickCallbacks[i] = _ => SelectRecipe(visibleIndex);
                recipeButtons[i]?.RegisterCallback(recipeClickCallbacks[i]);
            }

            repairClickCallback = _ => TryRepairHeldTool();
            // These three had no cue of their own and were audible only through the host's
            // route-change sound, which Eric's 2026-08-23 ruling removed — deleting it silenced
            // them by accident. Craft/repair rows keep outcome cues instead of a click.
            previousPageClickCallback = _ => { PlayFeedback(BlockiverseAudioCue.UiPage); ShowPreviousRecipePage(); };
            nextPageClickCallback = _ => { PlayFeedback(BlockiverseAudioCue.UiPage); ShowNextRecipePage(); };
            closeClickCallback = _ => { PlayFeedback(BlockiverseAudioCue.UiCancel); CloseScreen(); };
            if (pinButton != null)
                pinButton.clicked += TogglePin;
            if (craftButton != null)
                craftButton.clicked += CraftSelected;
            if (inventoryButton != null)
                inventoryButton.clicked += OpenInventory;
            repairButton?.RegisterCallback(repairClickCallback);
            previousPageButton?.RegisterCallback(previousPageClickCallback);
            nextPageButton?.RegisterCallback(nextPageClickCallback);
            closeButton?.RegisterCallback(closeClickCallback);

            // The recipe-row render cache keys on recipe/station/inventory state, not locale,
            // so a runtime language switch must invalidate it explicitly (matrix §4).
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            for (int i = 0; i < RecipeRowCount; i++)
            {
                if (recipeClickCallbacks != null && recipeClickCallbacks[i] != null)
                    recipeButtons[i]?.UnregisterCallback(recipeClickCallbacks[i]);
            }

            if (pinButton != null)
                pinButton.clicked -= TogglePin;
            if (craftButton != null)
                craftButton.clicked -= CraftSelected;
            if (inventoryButton != null)
                inventoryButton.clicked -= OpenInventory;
            recipeClickCallbacks = null;

            if (repairClickCallback != null)
                repairButton?.UnregisterCallback(repairClickCallback);
            if (previousPageClickCallback != null)
                previousPageButton?.UnregisterCallback(previousPageClickCallback);
            if (nextPageClickCallback != null)
                nextPageButton?.UnregisterCallback(nextPageClickCallback);
            if (closeClickCallback != null)
                closeButton?.UnregisterCallback(closeClickCallback);
            repairClickCallback = null;
            previousPageClickCallback = null;
            nextPageClickCallback = null;
            closeClickCallback = null;

            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            for (int i = 0; i < RecipeRowCount; i++)
            {
                recipeButtons[i] = null;
                recipeIcons[i] = null;
                recipeLabels[i] = null;
            }

            details = null;
            availability = pinStatus = null;
            pinButton = craftButton = inventoryButton = null;
            repairButton = null;
            previousPageButton = null;
            nextPageButton = null;
            titleLabel = null;
            pageLabel = null;
            statusLabel = null;
            closeButton = null;
        }

        public void FocusStationOnOpen(CraftingStation station) => focusOnOpen = station;

        protected override void OnShown()
        {
            openedFrom = focusOnOpen;
            focusOnOpen = CraftingStation.None;
            nextStationScanTime = 0f;
            ScanNearbyStations();
            if (openedFrom != CraftingStation.None && availableStations.Contains(openedFrom))
            {
                int first = GetSortedRecipes().FindIndex(r => r.RequiredStation == openedFrom);
                if (first >= 0)
                {
                    recipePage = first / PageSize;
                    selectedRow = first % PageSize;
                }
            }
            ClearFinishedStatus();
            Refresh();
        }

        // A new world can restore its contents into the same Inventory. A receipt
        // belongs to the current visit and selection, while a live request belongs
        // to the sync and must still disable Craft and Repair after navigation.
        void ClearFinishedStatus()
        {
            if (AwaitingHost)
                return;
            pendingRequest = 0;
            SetStatus(string.Empty, StatusTone.Neutral);
        }

        bool AwaitingHost => pendingRequest != 0 && survivalSync != null && survivalSync.IsAwaitingHost(pendingRequest);

        CraftingStation TitleStation()
        {
            if (selectedRecipe != null && selectedRecipe.RequiredStation != CraftingStation.None &&
                availableStations.Contains(selectedRecipe.RequiredStation))
                return selectedRecipe.RequiredStation;
            if (openedFrom != CraftingStation.None && availableStations.Contains(openedFrom))
                return openedFrom;
            foreach (CraftingStation station in InstantStations)
                if (availableStations.Contains(station))
                    return station;
            return CraftingStation.None;
        }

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

        // Same scan as SurvivalHudController.ScanNearbyStations: cube scan around the camera
        // every 0.5 s, pushed down only when the set actually changed.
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
                Transform origin = head != null ? head.transform : transform;
                stations = StationProximity.ScanNearby(worldManager.World, CreativeInteractionController.ToBlockPosition(origin.position));
            }
            if (stations.Equals(availableStations))
                return;

            lastScannedStations = stations;
            SetAvailableStations(stations);
        }

        void OnLocalInventoryChanged()
        {
            if (survivalSync != null && !ReferenceEquals(inventory, survivalSync.LocalInventory))
            {
                // The sync replaced its inventory instance: rebind, then re-apply the cached
                // station set — Bind resets stations to None and the proximity scan skips its
                // push while the scan result still equals lastScannedStations.
                Bind(recipeBook ?? CraftingRecipeBook.Default, survivalSync.LocalInventory, itemRegistry, CraftingStation.None);
                SetAvailableStations(lastScannedStations);
            }

            Refresh();
        }

        void OnSelectedLocaleChanged(Locale locale)
        {
            if (repairButton != null)
                repairButton.text = UiText.Get(RepairLabelKey);

            Refresh();
        }

        void CloseScreen()
        {
            BlockiverseMenuController controller = MenuController;
            if (controller != null)
                controller.CloseCraftingScreen();
        }

        // The station actually claimed for a craft: the recipe's own requirement when it is in
        // reach, otherwise None (which the validation gate rejects with MissingStation).
        CraftingStation EffectiveStationFor(CraftingRecipe recipe) =>
            availableStations.Contains(recipe.RequiredStation) ? recipe.RequiredStation : CraftingStation.None;

        public CraftingResult TryCraftAtIndex(int index)
        {
            EnsureBound();

            List<CraftingRecipe> recipes = GetSortedRecipes();

            if (index < 0 || index >= recipes.Count)
            {
                SetStatus(UiText.Get(RecipeUnavailableKey), StatusTone.Refused);
                PlayFeedback(BlockiverseAudioCue.CraftFail);
                return CraftingResult.Failure(CraftingFailureReason.MissingIngredient);
            }

            return TryCraft(recipes[index]);
        }

        public CraftingResult TryCraftVisibleIndex(int visibleIndex)
        {
            return TryCraftAtIndex(recipePage * PageSize + visibleIndex);
        }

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
                        EnumDisplayName(CraftingFailureValueKeyPrefix, result.FailureReason.ToString())),
                result.Succeeded ? StatusTone.Confirmed : StatusTone.Refused);
            Refresh();
            PlayFeedback(result.Succeeded ? BlockiverseAudioCue.CraftSuccess : BlockiverseAudioCue.CraftFail);

            if (result.Succeeded)
            {
                localPin?.OnRecipeCrafted(recipe.Output.ItemId);
                RefreshDetail();
                CraftingChanged?.Invoke();
            }
            return result;
        }

        // Host-authoritative craft: the host validates and mutates the inventory, then
        // broadcasts the result/snapshot. On the host/offline peer this resolves immediately;
        // on a remote client it is pending until the host responds (the inventory mirror
        // updates from the snapshot).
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
                        EnumDisplayName(CraftingFailureValueKeyPrefix, command.CraftingFailureReason.ToString())),
                    StatusTone.Refused);
            Refresh();
            if (!sentToHost)
                PlayFeedback(command.Accepted ? BlockiverseAudioCue.CraftSuccess : BlockiverseAudioCue.CraftFail);

            if (command.Accepted)
                CraftingChanged?.Invoke();

            return acceptedOrPending
                ? CraftingResult.Success()
                : CraftingResult.Failure(command.CraftingFailureReason, recipe.Output.ItemId);
        }

        // Mend Bench repair of the held tool (§10.7). Routed through the host-authoritative
        // sync when present (the host re-validates bench proximity); falls back to local
        // MendBenchRepair for isolated use. toolSlotIndex -1 repairs the selected hotbar slot.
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
                            EnumDisplayName(SurvivalCommandFailureValueKeyPrefix, command.FailureReason.ToString())),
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
                        EnumDisplayName(RepairFailureValueKeyPrefix, result.FailureReason.ToString())),
                result.Succeeded ? StatusTone.Confirmed : StatusTone.Refused);
            Refresh();
            PlayFeedback(result.Succeeded ? BlockiverseAudioCue.CraftSuccess : BlockiverseAudioCue.CraftFail);

            if (result.Succeeded)
                CraftingChanged?.Invoke();

            return result.Succeeded;
        }

        public void Refresh()
        {
            List<CraftingRecipe> recipes = GetSortedRecipes();
            ClampRecipePage(recipes.Count);
            int offset = recipePage * PageSize;
            selectedRow = Mathf.Clamp(selectedRow, 0, Mathf.Max(0, Math.Min(RecipeRowCount, recipes.Count - offset) - 1));
            selectedRecipe = offset + selectedRow < recipes.Count ? recipes[offset + selectedRow] : null;
            if (titleLabel != null)
                SetTextIfChanged(titleLabel, BlockiverseLocalization.DisplayName(TitleStation()));
            CraftingResult? selectedPreview = null;
            for (int i = 0; i < RecipeRowCount; i++)
            {
                if (recipeLabels[i] == null)
                    continue;

                int recipeIndex = offset + i;
                bool hasRecipe = recipeIndex < recipes.Count;
                CraftingRecipe recipe = hasRecipe ? recipes[recipeIndex] : null;
                string label = string.Empty;
                if (hasRecipe)
                {
                    // Both the list and detail use the same transaction as the host,
                    // including space recovered from ingredients and any byproducts.
                    CraftingResult result = Preview(recipe);
                    if (i == selectedRow)
                        selectedPreview = result;
                    label = AvailabilityMarker(result.FailureReason) + " " + itemRegistry.Get(recipe.Output.ItemId).Name;
                }
                SetTextIfChanged(recipeLabels[i], label);
                recipeButtons[i]?.EnableInClassList("hs-button--selected", hasRecipe && i == selectedRow);
                SetRecipeIcon(i, recipe);
                recipeButtons[i]?.SetEnabled(hasRecipe);
            }

            RefreshPagingControls(recipes.Count);
            RefreshDetail(selectedPreview);
        }

        public void ShowNextRecipePage()
        {
            int pageCount = RecipePageCount(GetSortedRecipes().Count);
            if (recipePage < pageCount - 1)
            {
                selectedRow = 0;
                recipePage++;
                ClearFinishedStatus();
                Refresh();
            }
        }

        public void ShowPreviousRecipePage()
        {
            if (recipePage > 0)
            {
                selectedRow = 0;
                recipePage--;
                ClearFinishedStatus();
                Refresh();
            }
        }

        List<CraftingRecipe> GetSortedRecipes()
        {
            int recipeCount = recipeBook != null ? recipeBook.All.Count : 0;
            if (ReferenceEquals(sortedRecipesSource, recipeBook) && sortedRecipesSourceCount == recipeCount)
                return sortedRecipesCache;

            sortedRecipesCache.Clear();
            sortedRecipesSource = recipeBook;
            sortedRecipesSourceCount = recipeCount;

            if (recipeBook == null)
                return sortedRecipesCache;

            // Registration order (basics → stations → smelting → tools → utility) keeps
            // early-game recipes at the top of the limited recipe slots, which alphabetical
            // order would bury. Timed (kiln/forge) recipes are excluded: they run on the
            // fueled station model via the station screen, and CraftingService rejects them
            // as instant crafts anyway.
            foreach (CraftingRecipe recipe in recipeBook.All)
            {
                if (recipe.TimeTicks <= 0)
                    sortedRecipesCache.Add(recipe);
            }

            return sortedRecipesCache;
        }

        int PageSize => RecipeRowCount;

        int RecipePageCount(int recipeCount)
        {
            int pageSize = PageSize;
            return Math.Max(1, (recipeCount + pageSize - 1) / pageSize);
        }

        void ClampRecipePage(int recipeCount)
        {
            recipePage = Mathf.Clamp(recipePage, 0, RecipePageCount(recipeCount) - 1);
        }

        void RefreshPagingControls(int recipeCount)
        {
            int pageCount = RecipePageCount(recipeCount);
            if (pageLabel != null)
                SetTextIfChanged(pageLabel, UiText.Format(PageKey, recipePage + 1, pageCount));

            previousPageButton?.SetEnabled(recipePage > 0);
            nextPageButton?.SetEnabled(recipePage < pageCount - 1);
        }

        // Output-item icon next to the recipe row (hidden, not collapsed, when no icon exists
        // for the output, so rows keep one silhouette).
        void SetRecipeIcon(int index, CraftingRecipe recipe)
        {
            VisualElement iconElement = recipeIcons[index];
            if (iconElement == null)
                return;

            var art = JournalItemArt.Resolve(iconLibrary, recipe?.Output.ItemId ?? ItemId.None);
            JournalItemArt.Apply(iconElement, art, hideMissing: true);
        }

        CraftingResult Preview(CraftingRecipe recipe) =>
            inventory == null
                ? CraftingResult.Failure(CraftingFailureReason.MissingIngredient)
                : CraftingService.Preview(inventory, recipe, EffectiveStationFor(recipe));

        static string AvailabilityMarker(CraftingFailureReason reason) =>
            reason switch
            {
                CraftingFailureReason.None => "✓",
                CraftingFailureReason.MissingIngredient => "✗",
                _ => "!"
            };

        public void SelectRecipe(int row)
        {
            if (row < 0 || row >= RecipeRowCount || recipePage * PageSize + row >= GetSortedRecipes().Count)
                return;
            selectedRow = row;
            ClearFinishedStatus();
            Refresh();
            PlayFeedback(BlockiverseAudioCue.UiSelect);
        }

        public void TogglePin()
        {
            if (selectedRecipe == null || Pin == null)
                return;
            RecipePinSource source = selectedRecipe.RequiredStation switch
            {
                CraftingStation.Campfire => RecipePinSource.Campfire,
                CraftingStation.PrepBoard => RecipePinSource.PrepBoard,
                _ => RecipePinSource.Crafting,
            };
            Pin.Toggle(selectedRecipe.Output.ItemId, source);
            RefreshDetail();
            PlayFeedback(Pin.HasPin ? BlockiverseAudioCue.UiPin : BlockiverseAudioCue.UiUnpin);
        }

        void OpenInventory()
        {
            MenuController?.Router.ReplaceScreen(new ScreenRoute(MenuActions.InventoryScreen));
        }

        public void CraftSelected()
        {
            if (pendingRequest == 0 && selectedRecipe != null)
                TryCraft(selectedRecipe);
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
                string reason = result.CraftingFailureReason != CraftingFailureReason.None
                    ? BlockiverseLocalization.DisplayName(result.CraftingFailureReason)
                    : BlockiverseLocalization.DisplayName(result.FailureReason);
                SetStatus(craft ? UiText.Format(CannotCraftKey, itemRegistry.Get(pendingOutput).Name, reason)
                    : UiText.Format(CannotRepairKey, reason), StatusTone.Refused);
            }
            Refresh();
            if (IsVisible)
                PlayFeedback(result.Accepted ? BlockiverseAudioCue.CraftSuccess : BlockiverseAudioCue.CraftFail);
        }

        void RefreshDetail(CraftingResult? selectedPreview = null)
        {
            if (details == null || !details.Bound || craftButton == null || pinButton == null || pinStatus == null ||
                availability == null || selectedRecipe == null || itemRegistry == null || inventory == null)
                return;

            details.Display(selectedRecipe, inventory, itemRegistry, iconLibrary);
            CraftingResult preview = selectedPreview ?? Preview(selectedRecipe);
            craftButton.SetEnabled(preview.Succeeded && pendingRequest == 0);
            repairButton?.SetEnabled(pendingRequest == 0);
            craftButton.text = UiText.Get("ui.journal.craft_count", ("count", selectedRecipe.Output.Count));
            bool pinned = Pin != null && Pin.HasPin;
            bool selectedPinned = pinned && Pin.PinnedOutputId == selectedRecipe.Output.ItemId;
            pinButton.text = UiText.Get(selectedPinned ? "ui.journal.unpin" : "ui.journal.pin");
            pinStatus.text = pinned && itemRegistry.TryGet(Pin.PinnedOutputId, out ItemDefinition item)
                ? UiText.Get("ui.journal.pinned_item", ("name", item.Name))
                : UiText.Get("ui.journal.no_pin");

            availability.EnableInClassList("cr-state--blocked", !preview.Succeeded);
            availability.text = preview.FailureReason switch
            {
                CraftingFailureReason.None => UiText.Get("ui.journal.ready"),
                CraftingFailureReason.OutputBlocked => UiText.Get("ui.journal.output_blocked"),
                CraftingFailureReason.MissingStation => BlockiverseLocalization.DisplayName(CraftingFailureReason.MissingStation),
                _ => UiText.Get("ui.journal.missing"),
            };
        }

        string FormatStack(ItemStack stack)
        {
            ItemDefinition definition = itemRegistry.Get(stack.ItemId);
            return UiText.Format(StackKey, definition.Name, stack.Count);
        }

        static void SetTextIfChanged(Label label, string text)
        {
            if (label != null && !string.Equals(label.text, text, StringComparison.Ordinal))
                label.text = text;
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

        // ui.value.* resolution with the same humanize fallback BlockiverseLocalization uses:
        // most of these namespaces have no table entries by design, and a raw key string or a
        // raw enum name on a player-facing panel would both be regressions.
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
