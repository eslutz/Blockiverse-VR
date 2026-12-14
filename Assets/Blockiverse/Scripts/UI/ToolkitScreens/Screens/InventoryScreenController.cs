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
    // The backpack pages independently of the ten always-visible destinations.
    // Choosing a source never mutates inventory. Only the explicit swap goes to the host.
    [UiToolkitScreen(MenuActions.InventoryScreen, "Assets/Blockiverse/UI/Documents/InventoryScreen.uxml",
        1000, 760, UiToolkitPlacementProfile.Menu)]
    public sealed class InventoryScreenController : UiToolkitScreenController
    {
        // The document carries exactly ten slots — the same visible-window size the generated
        // uGUI panel got from its ten "Slot N" labels, so every paging clamp matches.
        public const int SlotElementCount = Inventory.DefaultHotbarSlotCount;
        const int RenderedSlots = SlotElementCount * 2;

        // Table keys shared with the uGUI panel — the copy contract. Values must match
        // BlockiverseLocalization.Keys verbatim; duplicating the strings here keeps this
        // screen off the uGUI shim (screen controllers never call BlockiverseLocalization).
        static class Keys
        {
            public const string Swap = "ui.action.inventory.swap";
            public const string Select = "ui.journal.select";
            public const string Needs = "ui.journal.needs";
            public const string Durability = "ui.journal.durability";
            public const string NoSpace = "ui.journal.no_space";
            public const string CommonStackCount = "ui.common.stack_count";
            public const string HotbarEmpty = "ui.status.inventory.hotbar_empty";
            public const string Hotbar = "ui.status.inventory.hotbar";
            public const string SlotsRange = "ui.status.inventory.slots_range";
            public const string Hold = "ui.action.inventory.hold";
            public const string Use = "ui.action.inventory.use";
        }

        static readonly ItemRegistry DefaultItemRegistry = ItemRegistry.Default;

        // Lazy, not a field initializer, same constraint as the uGUI panel: the build reaches
        // into the localization table, and a static field initializer runs whenever the type
        // is first touched — including mid-deserialization, where the table lookup throws.
        static string[] cachedStackCounts;
        static string[] CachedStackCounts => cachedStackCounts ??= BuildCachedStackCounts();

        readonly Button[] slotButtons = new Button[RenderedSlots];
        readonly Label[] slotLabels = new Label[RenderedSlots];
        readonly VisualElement[] slotIcons = new VisualElement[RenderedSlots];
        Label hotbarLabel;
        Label tooltip;
        Label needs;
        Label itemCount;
        Label swapHint;
        Button swapButton;
        Button handcraftButton;
        VisualElement itemPreview;
        VisualElement itemActions;
        SurvivalVitalsRuntime vitals;
        int backpackSelection = -1;
        float nextNeedsRefresh;
        int lastHunger = -1;
        int lastThirst = -1;
        Button holdUseButton;
        Button dropOneButton;
        Button previousPageButton;
        Button nextPageButton;
        Label pageLabel;
        Button closeButton;

        EventCallback<ClickEvent>[] slotClickCallbacks;
        EventCallback<ClickEvent> previousPageCallback;
        EventCallback<ClickEvent> nextPageCallback;
        EventCallback<ClickEvent> closeCallback;
        EventCallback<ClickEvent> holdUseCallback;
        EventCallback<ClickEvent> dropOneCallback;

        BlockiverseItemIconLibrary iconLibrary;
        MultiplayerSurvivalSync survivalSync;
        // The exact mirror subscription, stored so re-configuring against a different sync
        // instance detaches the previous handler instead of leaking it (same discipline as
        // SurvivalHudController.UnsubscribeSelectionChanged).
        Action<int> selectionMirrorHandler;

        Inventory inventory;
        ItemRegistry itemRegistry;
        int selectedHotbarSlotIndex;
        int firstVisibleSlotIndex;
        SlotRenderState[] slotRenderCache = Array.Empty<SlotRenderState>();
        string renderedHotbarText;
        uint pendingRequest;
        string statusKey;
        float clearStatusAt;

        struct SlotRenderState
        {
            public int SlotIndex;
            public ItemStack Stack;
            public Sprite Icon;
            public bool IsValid;
        }

        public override string ScreenId => MenuActions.InventoryScreen;

        public Inventory BoundInventory => inventory;
        public int SelectedHotbarSlotIndex => selectedHotbarSlotIndex;
        public int FirstVisibleSlotIndex => firstVisibleSlotIndex;

        // Raised when the selected hotbar slot changes, so the survival runtime can mirror the
        // held tool/block for harvest and placement.
        public event Action<int> SelectionChanged;

        public void ConfigureIconLibrary(BlockiverseItemIconLibrary targetIconLibrary)
        {
            iconLibrary = targetIconLibrary;
            InvalidateRenderCache();
        }

        // Mirrors the HUD wiring: seed the sync's selected slot, subscribe the selection
        // mirror, and repaint on authoritative local-inventory changes (host snapshots on
        // clients, host-side command results, mode switches).
        public void ConfigureSurvivalSync(MultiplayerSurvivalSync sync)
        {
            if (survivalSync != null)
            {
                survivalSync.LocalInventoryChanged -= OnLocalInventoryChanged;
                if (selectionMirrorHandler != null)
                    SelectionChanged -= selectionMirrorHandler;
                selectionMirrorHandler = null;
            }

            if (survivalSync != null)
                survivalSync.CommandFeedback -= OnHostReply;
            if (survivalSync != sync)
            {
                pendingRequest = 0;
                statusKey = null;
            }
            survivalSync = sync;

            if (survivalSync != null)
            {
                // ADOPT the sync's selection; do not push ours into it.
                //
                // This screen used to force-write its own copy here, which was harmless while it
                // was the only thing that could change the held slot. HotbarStripController now
                // also writes selection (the support hand's face buttons cycle it), so pushing a
                // stale copy would silently reset the held item: cycle to slot 5, open the
                // inventory, and the held slot snaps back to whatever this screen last knew.
                // The sync is the authority — HotbarStripController reads back from it for the
                // same reason — so binding must read, not write.
                selectedHotbarSlotIndex = survivalSync.SelectedHotbarSlotIndex;
                selectionMirrorHandler = survivalSync.SetSelectedHotbarSlot;
                SelectionChanged += selectionMirrorHandler;
                survivalSync.LocalInventoryChanged -= OnLocalInventoryChanged;
                survivalSync.LocalInventoryChanged += OnLocalInventoryChanged;
                survivalSync.CommandFeedback += OnHostReply;
            }
        }

        public void Bind(Inventory targetInventory, ItemRegistry registry = null, int targetSelectedHotbarSlotIndex = 0)
        {
            inventory = targetInventory ?? throw new ArgumentNullException(nameof(targetInventory));
            backpackSelection = -1;
            SlotNames.Clear();
            itemRegistry = registry ?? DefaultItemRegistry;
            firstVisibleSlotIndex = ClampFirstVisibleSlot(firstVisibleSlotIndex);
            InvalidateRenderCache();
            SetSelectedHotbarSlotIndex(targetSelectedHotbarSlotIndex);
        }

        public void SetSelectedHotbarSlotIndex(int slotIndex)
        {
            if (inventory != null && !IsValidHotbarSlot(slotIndex, inventory.HotbarSlotCount))
                throw new ArgumentOutOfRangeException(nameof(slotIndex), "Selected hotbar slot must fit inside the inventory hotbar.");

            selectedHotbarSlotIndex = slotIndex;
            SelectionChanged?.Invoke(selectedHotbarSlotIndex);
            Refresh();
        }

        public void Refresh()
        {
            EnsureRenderCache(RenderedSlots);
            for (int i = 0; i < RenderedSlots; i++)
            {
                if (slotLabels[i] == null)
                    continue;

                int slotIndex = ResolveIndex(i);
                bool valid = inventory != null && slotIndex >= 0 && slotIndex < inventory.SlotCount;
                slotButtons[i]?.SetEnabled(valid && pendingRequest == 0);
                bool selected = valid && (i < SlotElementCount
                    ? slotIndex == selectedHotbarSlotIndex : slotIndex == backpackSelection);
                slotButtons[i]?.EnableInClassList("hs-button--selected", selected);
                ItemStack stack = GetSlotStack(slotIndex);
                var art = JournalItemArt.Resolve(iconLibrary, stack.ItemId);
                bool hasIcon = art.Sprite != null;
                SlotRenderState previous = slotRenderCache[i];
                if (previous.IsValid &&
                    previous.SlotIndex == slotIndex &&
                    previous.Stack.Equals(stack) &&
                    previous.Icon == art.Sprite)
                {
                    continue;
                }

                JournalItemArt.Apply(slotIcons[i], art, hideMissing: true);
                // No persistent names, including while art is loading. A missing icon
                // gets a quantity even for a single item. Hover still gives its name.
                bool showCount = !stack.IsEmpty && (!hasIcon || stack.Count > 1);
                SetTextIfChanged(slotLabels[i], showCount ? StackCountText(stack.Count) : string.Empty);
                slotLabels[i].style.display = showCount ? DisplayStyle.Flex : DisplayStyle.None;
                slotRenderCache[i] = new SlotRenderState
                {
                    SlotIndex = slotIndex,
                    Stack = stack,
                    Icon = art.Sprite,
                    IsValid = true,
                };
            }

            SlotNames.Refresh();
            RefreshDetail();
            RefreshNeeds();

            if (hotbarLabel != null)
            {
                string hotbarText = inventory == null || inventory.HotbarSlotCount == 0
                    ? UiText.Get(Keys.HotbarEmpty)
                    : UiText.Format(Keys.Hotbar, selectedHotbarSlotIndex + 1, inventory.HotbarSlotCount);
                if (!string.Equals(renderedHotbarText, hotbarText, StringComparison.Ordinal))
                {
                    hotbarLabel.text = hotbarText;
                    renderedHotbarText = hotbarText;
                }
            }

            RefreshPageControls();
        }

        int ResolveIndex(int visibleIndex)
        {
            if (visibleIndex < 0 || visibleIndex >= RenderedSlots || inventory == null)
                return -1;
            if (visibleIndex < SlotElementCount)
                return visibleIndex < inventory.HotbarSlotCount ? visibleIndex : -1;
            return firstVisibleSlotIndex + visibleIndex - SlotElementCount;
        }

        string SlotName(int visibleIndex)
        {
            ItemStack stack = GetSlotStack(ResolveIndex(visibleIndex));
            return !stack.IsEmpty && itemRegistry.TryGet(stack.ItemId, out ItemDefinition item)
                ? item.Name : string.Empty;
        }

        string PreviewQuantity(ItemStack stack)
        {
            if (stack.IsEmpty)
                return string.Empty;
            if (stack.Durability > 0 && itemRegistry.TryGet(stack.ItemId, out ItemDefinition item) &&
                item.MaxDurability > 0)
                return UiText.Get(Keys.Durability, ("current", stack.Durability), ("maximum", item.MaxDurability));

            return StackCountText(stack.Count);
        }

        void RefreshDetail()
        {
            if (swapButton == null || itemPreview == null || itemActions == null || swapHint == null ||
                dropOneButton == null || holdUseButton == null)
                return;
            bool moving = backpackSelection >= 0;
            ItemStack selected = GetSlotStack(selectedHotbarSlotIndex);
            ItemStack preview = moving ? GetSlotStack(backpackSelection) : selected;
            JournalItemArt.Apply(itemPreview, JournalItemArt.Resolve(iconLibrary, preview.ItemId));
            SetTextIfChanged(itemCount, PreviewQuantity(preview));
            swapButton.style.display = moving ? DisplayStyle.Flex : DisplayStyle.None;
            itemActions.style.display = moving ? DisplayStyle.None : DisplayStyle.Flex;
            string hintKey = pendingRequest != 0 ? "ui.status.inventory.waiting" : statusKey;
            swapHint.text = hintKey != null ? UiText.Get(hintKey) : moving ? string.Empty : UiText.Get(Keys.Select);
            swapHint.style.display = moving && hintKey == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (moving)
            {
                swapButton.text = UiText.Get(Keys.Swap, ("slot", selectedHotbarSlotIndex + 1));
                bool canSwap = survivalSync == null || (IsLiveInventory && survivalSync.CurrentMode == PlayerModeState.Survival);
                swapButton.SetEnabled(pendingRequest == 0 && canSwap && inventory.HotbarSlotCount > 0 &&
                    (!preview.IsEmpty || !selected.IsEmpty));
            }

            bool canAct = pendingRequest == 0 && !moving && IsLiveInventory && survivalSync.CurrentMode == PlayerModeState.Survival && !selected.IsEmpty;
            dropOneButton.SetEnabled(canAct);
            holdUseButton.SetEnabled(canAct);
            holdUseButton.text = UiText.Get(canAct && survivalSync.EquippedItemIsConsumable ? Keys.Use : Keys.Hold);
        }

        void Update()
        {
            if (IsVisible && pendingRequest != 0 && (survivalSync == null || !survivalSync.IsAwaitingHost(pendingRequest)))
            {
                pendingRequest = 0;
                ReportStatus("ui.status.inventory.unconfirmed");
                Refresh();
            }
            if (IsVisible && statusKey != null && Time.unscaledTime >= clearStatusAt)
            {
                statusKey = null;
                RefreshDetail();
            }
            if (IsVisible && Time.unscaledTime >= nextNeedsRefresh)
            {
                nextNeedsRefresh = Time.unscaledTime + GameplayStatsController.VitalsRefreshIntervalSeconds;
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
            needs.text = UiText.Get(Keys.Needs, ("hunger", lastHunger), ("thirst", lastThirst));
        }

        public void ShowPreviousPage()
        {
            SetFirstVisibleSlotIndex(firstVisibleSlotIndex - SlotElementCount);
        }

        public void ShowNextPage()
        {
            SetFirstVisibleSlotIndex(firstVisibleSlotIndex + SlotElementCount);
        }

        // Public handler seam (also the click target): visibleIndex is the on-screen slot,
        // resolved against the current page exactly like the uGUI closure did at click time.
        public void ClickSlot(int visibleIndex)
        {
            HandleSlotClicked(ResolveIndex(visibleIndex));
        }

        public void SimulateClose() => OnClosePressed();

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;

            for (int i = 0; i < RenderedSlots; i++)
            {
                string prefix = i < SlotElementCount ? "bv-slot-" + (i + 1) : "bv-pack-slot-" + (i - SlotElementCount + 1);
                slotButtons[i] = Require<Button>(root, prefix, ref allFound);
                slotIcons[i] = Require<VisualElement>(root, prefix + "-icon", ref allFound);
                slotLabels[i] = Require<Label>(root, prefix + "-label", ref allFound);
            }

            hotbarLabel = Require<Label>(root, "bv-hotbar-label", ref allFound);
            tooltip = Require<Label>(root, "bv-slot-name", ref allFound);
            needs = Require<Label>(root, "bv-needs", ref allFound);
            itemCount = Require<Label>(root, "bv-item-count", ref allFound);
            swapHint = Require<Label>(root, "bv-swap-hint", ref allFound);
            swapButton = Require<Button>(root, "bv-swap", ref allFound);
            handcraftButton = Require<Button>(root, "bv-handcraft", ref allFound);
            itemPreview = Require<VisualElement>(root, "bv-item-preview", ref allFound);
            itemActions = Require<VisualElement>(root, "bv-item-actions", ref allFound);
            lastHunger = lastThirst = -1;
            holdUseButton = Require<Button>(root, "bv-hold-use", ref allFound);
            dropOneButton = Require<Button>(root, "bv-drop-one", ref allFound);
            previousPageButton = Require<Button>(root, "bv-prev-page", ref allFound);
            nextPageButton = Require<Button>(root, "bv-next-page", ref allFound);
            pageLabel = Require<Label>(root, "bv-page-label", ref allFound);
            closeButton = Require<Button>(root, "bv-close", ref allFound);

            // A rebuild mid-session gets brand-new blank elements; the render cache keyed on
            // stack contents would skip repainting them.
            InvalidateRenderCache();
            if (inventory != null)
                Refresh();

            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            SlotNames.Bind(tooltip, SlotName);
            slotClickCallbacks = new EventCallback<ClickEvent>[RenderedSlots];
            for (int i = 0; i < RenderedSlots; i++)
            {
                int index = i;
                slotClickCallbacks[i] = _ => ClickSlot(index);
                slotButtons[i]?.RegisterCallback(slotClickCallbacks[i]);
                SlotNames.Add(slotButtons[i]);
            }

            previousPageCallback = _ => { PlayFeedback(BlockiverseAudioCue.UiPage); ShowPreviousPage(); };
            nextPageCallback = _ => { PlayFeedback(BlockiverseAudioCue.UiPage); ShowNextPage(); };
            closeCallback = _ => OnClosePressed();
            holdUseCallback = _ => HoldOrUseSelected();
            dropOneCallback = _ => DropOne();
            if (swapButton != null)
                swapButton.clicked += SwapSelected;
            if (handcraftButton != null)
                handcraftButton.clicked += OpenHandcraft;
            holdUseButton?.RegisterCallback(holdUseCallback);
            dropOneButton?.RegisterCallback(dropOneCallback);
            previousPageButton?.RegisterCallback(previousPageCallback);
            nextPageButton?.RegisterCallback(nextPageCallback);
            closeButton?.RegisterCallback(closeCallback);

            // Live language switching: the static stack-count cache and the per-slot render
            // cache both key off stack contents, not locale, so neither one notices a locale
            // change on its own — Refresh() would silently keep rendering the old language.
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            for (int i = 0; i < RenderedSlots; i++)
            {
                if (slotClickCallbacks != null && slotClickCallbacks[i] != null)
                    slotButtons[i]?.UnregisterCallback(slotClickCallbacks[i]);
            }

            if (swapButton != null)
                swapButton.clicked -= SwapSelected;
            if (handcraftButton != null)
                handcraftButton.clicked -= OpenHandcraft;
            slotClickCallbacks = null;

            if (previousPageCallback != null)
                previousPageButton?.UnregisterCallback(previousPageCallback);
            if (nextPageCallback != null)
                nextPageButton?.UnregisterCallback(nextPageCallback);
            if (closeCallback != null)
                closeButton?.UnregisterCallback(closeCallback);
            if (holdUseCallback != null)
                holdUseButton?.UnregisterCallback(holdUseCallback);
            if (dropOneCallback != null)
                dropOneButton?.UnregisterCallback(dropOneCallback);
            holdUseCallback = null;
            dropOneCallback = null;
            previousPageCallback = null;
            nextPageCallback = null;
            closeCallback = null;

            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            for (int i = 0; i < RenderedSlots; i++)
            {
                slotButtons[i] = null;
                slotIcons[i] = null;
                slotLabels[i] = null;
            }

            hotbarLabel = null;
            tooltip = needs = itemCount = swapHint = null;
            swapButton = handcraftButton = null;
            itemPreview = itemActions = null;
            holdUseButton = null;
            dropOneButton = null;
            previousPageButton = null;
            nextPageButton = null;
            pageLabel = null;
            closeButton = null;
        }

        protected override void OnShown()
        {
            EnsureRuntimeBindings();
            statusKey = null;
            if (survivalSync == null || !survivalSync.IsAwaitingHost(pendingRequest))
                pendingRequest = 0;
            if (IsLiveInventory)
                selectedHotbarSlotIndex = survivalSync.SelectedHotbarSlotIndex;
            Refresh();
            PlayFeedback(BlockiverseAudioCue.InventoryOpen);
        }

        protected override void OnHidden()
        {
            backpackSelection = -1;
            statusKey = null;
            PlayFeedback(BlockiverseAudioCue.InventoryClose);
        }

        void OnDestroy() => ConfigureSurvivalSync(null);

        // The SurvivalHudController.BindValidationState slice this screen owns: discover the
        // sync and icon library at the routed-visibility boundary (never OnEnable — screens
        // hide by collapsing the root), fall back to a standalone inventory offline.
        void EnsureRuntimeBindings()
        {
            if (vitals == null)
                vitals = FindNetworkComponent<SurvivalVitalsRuntime>();
            if (iconLibrary == null)
                iconLibrary = FindRigComponent<BlockiverseItemIconLibrary>();

            if (survivalSync == null)
            {
                MultiplayerSurvivalSync sync = FindNetworkComponent<MultiplayerSurvivalSync>();
                if (sync != null)
                    ConfigureSurvivalSync(sync);
            }

            if (inventory == null)
            {
                Bind(
                    survivalSync != null ? survivalSync.LocalInventory : new Inventory(DefaultItemRegistry),
                    DefaultItemRegistry,
                    selectedHotbarSlotIndex);
            }
        }

        void OnLocalInventoryChanged()
        {
            // The sync replaced its inventory instance (explicit Configure): rebind so the
            // slots render the authoritative inventory, keeping the current selection.
            if (survivalSync != null)
            {
                selectedHotbarSlotIndex = survivalSync.SelectedHotbarSlotIndex;
                if (!IsLiveInventory)
                    Bind(survivalSync.LocalInventory, itemRegistry, selectedHotbarSlotIndex);
            }

            Refresh();
        }

        bool IsLiveInventory => survivalSync != null && ReferenceEquals(inventory, survivalSync.LocalInventory);

        public void HoldOrUseSelected()
        {
            if (pendingRequest != 0 || backpackSelection >= 0 || !IsLiveInventory ||
                survivalSync.CurrentMode != PlayerModeState.Survival || survivalSync.EquippedItem.IsEmpty)
                return;

            if (survivalSync.EquippedItemIsConsumable)
                ReportAction(survivalSync.TrySubmitUseConsumable(out _));
            else
                OnClosePressed();
        }

        public void DropOne()
        {
            if (pendingRequest == 0 && backpackSelection < 0 && IsLiveInventory &&
                survivalSync.CurrentMode == PlayerModeState.Survival && !survivalSync.EquippedItem.IsEmpty)
                ReportAction(survivalSync.TrySubmitDropOne(survivalSync.SelectedHotbarSlotIndex, out _));
        }

        void OnHostReply(SurvivalCommandResult result, BlockPosition _)
        {
            if (pendingRequest != 0 && pendingRequest == result.RequestId)
                ReportAction(result);
        }

        void ReportAction(SurvivalCommandResult result)
        {
            pendingRequest = result.PendingHostValidation ? result.RequestId : 0;
            statusKey = null;
            if (pendingRequest == 0 && result.CommandKind == SurvivalCommandKind.SwapSlots)
            {
                if (result.Accepted)
                    backpackSelection = -1;
                if (IsVisible)
                    PlayFeedback(result.Accepted ? BlockiverseAudioCue.UiSwap : BlockiverseAudioCue.ToolWrong);
            }
            if (pendingRequest == 0 && !result.Accepted)
                ReportStatus(result.FailureReason == SurvivalCommandFailureReason.NoConsumableBenefit
                    ? "ui.status.inventory.not_needed"
                    : "ui.status.inventory.failed");
            Refresh();
        }

        void ReportStatus(string key)
        {
            statusKey = key;
            clearStatusAt = Time.unscaledTime + 3f;
        }

        void OnSelectedLocaleChanged(Locale locale)
        {
            lastHunger = lastThirst = -1;
            cachedStackCounts = null;
            InvalidateRenderCache();
            Refresh();
        }

        void OnClosePressed()
        {
            MenuController?.CloseInventoryScreen();
        }

        void HandleSlotClicked(int slotIndex)
        {
            if (pendingRequest != 0)
                return;
            statusKey = null;
            if (inventory == null || slotIndex < 0 || slotIndex >= inventory.SlotCount)
                return;

            if (slotIndex < inventory.HotbarSlotCount)
            {
                SetSelectedHotbarSlotIndex(slotIndex);
                PlayFeedback(BlockiverseAudioCue.UiSlot);
                return;
            }

            backpackSelection = backpackSelection == slotIndex ? -1 : slotIndex;
            Refresh();
            PlayFeedback(BlockiverseAudioCue.UiSlot);
        }

        void OpenHandcraft()
        {
            MenuController?.Router.ReplaceScreen(new ScreenRoute(MenuActions.CraftingScreen));
        }

        public void SwapSelected()
        {
            if (pendingRequest != 0 || inventory == null || inventory.HotbarSlotCount == 0 ||
                backpackSelection < inventory.HotbarSlotCount || backpackSelection >= inventory.SlotCount)
                return;
            if (IsLiveInventory)
            {
                ReportAction(survivalSync.TrySubmitSwapSlots(survivalSync.SelectedHotbarSlotIndex, backpackSelection, out _));
                return;
            }
            else if (survivalSync == null)
            {
                inventory.SwapSlots(selectedHotbarSlotIndex, backpackSelection);
            }
            else
                return;
            backpackSelection = -1;
            Refresh();
            PlayFeedback(BlockiverseAudioCue.UiSwap);
        }

        void SetFirstVisibleSlotIndex(int slotIndex)
        {
            if (pendingRequest != 0)
                return;
            statusKey = null;
            firstVisibleSlotIndex = ClampFirstVisibleSlot(slotIndex);
            backpackSelection = -1;
            SlotNames.Clear();
            Refresh();
        }

        void RefreshPageControls()
        {
            int slotCount = inventory != null ? inventory.SlotCount : SlotElementCount;
            int first = Math.Min(firstVisibleSlotIndex, Math.Max(0, slotCount - 1));
            int last = Math.Min(slotCount, first + SlotElementCount);

            if (pageLabel != null)
            {
                pageLabel.text = inventory == null || inventory.HotbarSlotCount == inventory.SlotCount
                    ? UiText.Get(Keys.NoSpace)
                    : UiText.Format(Keys.SlotsRange, first + 1, last, slotCount);
            }

            previousPageButton?.SetEnabled(pendingRequest == 0 && inventory != null && firstVisibleSlotIndex > inventory.HotbarSlotCount);
            nextPageButton?.SetEnabled(pendingRequest == 0 && inventory != null && firstVisibleSlotIndex + SlotElementCount < inventory.SlotCount);
        }

        int ClampFirstVisibleSlot(int slotIndex)
        {
            if (inventory == null)
                return 0;

            int start = inventory.HotbarSlotCount;
            int pages = Math.Max(0, inventory.SlotCount - start - 1) / SlotElementCount;
            return Math.Clamp(slotIndex, start, start + pages * SlotElementCount);
        }

        ItemStack GetSlotStack(int slotIndex)
        {
            if (inventory == null || slotIndex < 0 || slotIndex >= inventory.SlotCount)
                return ItemStack.Empty;

            return inventory.GetSlot(slotIndex);
        }

        static string StackCountText(int count) =>
            count >= 0 && count < CachedStackCounts.Length
                ? CachedStackCounts[count]
                : UiText.Format(Keys.CommonStackCount, count);

        static string[] BuildCachedStackCounts()
        {
            var values = new string[100];
            for (int i = 0; i < values.Length; i++)
                values[i] = UiText.Format(Keys.CommonStackCount, i);
            return values;
        }

        static void SetTextIfChanged(Label label, string text)
        {
            if (label != null && !string.Equals(label.text, text, StringComparison.Ordinal))
                label.text = text;
        }

        void EnsureRenderCache(int length)
        {
            if (slotRenderCache.Length == length)
                return;

            slotRenderCache = new SlotRenderState[length];
            InvalidateRenderCache();
        }

        void InvalidateRenderCache()
        {
            for (int i = 0; i < slotRenderCache.Length; i++)
                slotRenderCache[i].IsValid = false;
            renderedHotbarText = null;
        }

        static bool IsValidHotbarSlot(int slotIndex, int hotbarSlotCount)
        {
            if (hotbarSlotCount == 0)
                return slotIndex == 0;

            return slotIndex >= 0 && slotIndex < hotbarSlotCount;
        }

        void PlayFeedback(BlockiverseAudioCue cue)
        {
            PlayUiFeedback(cue);
        }
    }
}
