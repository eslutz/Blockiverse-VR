using Blockiverse.Core;
using Blockiverse.Gameplay;
using System;
using System.Collections.Generic;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // UI Toolkit port of BlockiverseLoadWorldPanel (voxel_survival_menus §6.4): a fixed
    // six-row page over SaveListModel. The behaviour is copied from the uGUI panel
    // deliberately, not redesigned — same paging clamps, same first-save auto-selection on a
    // page change, same row/page/selection strings through the same localization keys — so
    // the two backends stay interchangeable during the coexistence window. Like the uGUI
    // panel, entry clicks select without loading, and Load/Details are inert without a
    // selection.
    [UiToolkitScreen(
        MenuActions.LoadWorldScreen,
        "Assets/Blockiverse/UI/Documents/LoadWorldScreen.uxml",
        900,
        894,
        UiToolkitPlacementProfile.Menu)]
    public sealed class LoadWorldScreenController : UiToolkitScreenController, IUiToolkitSaveListScreen, IUiToolkitStatusScreen
    {
        public const int MaxEntries = 6;

        public const string SaveEntryNamePrefix = "bv-save-";
        public const string PreviousPageButtonName = "bv-previous-page";
        public const string NextPageButtonName = "bv-next-page";
        public const string PageLabelName = "bv-page-label";
        public const string LoadButtonName = "bv-load";
        public const string DetailsButtonName = "bv-details";
        public const string CancelButtonName = "bv-cancel";
        public const string StatusLabelName = "bv-status";

        public const string SelectedRowClassName = "hs-button--selected";

        readonly SaveListModel model = new();
        readonly Button[] entryButtons = new Button[MaxEntries];
        Button previousPageButton;
        Button nextPageButton;
        Label pageLabel;
        Button loadButton;
        Button detailsButton;
        Button cancelButton;
        Button firstWorld;
        VisualElement emptyState;
        ScrollView saveList;
        Label statusLabel;
        int pageIndex;

        public override string ScreenId => MenuActions.LoadWorldScreen;

        public WorldSaveSummary? SelectedSave => model.SelectedSave;
        public int PageIndex => pageIndex;
        public int PageCount => PageCountFor(model.VisibleSaves.Count);

        public void SetSaves(IEnumerable<WorldSaveSummary> saves)
        {
            model.SetSaves(saves);
            pageIndex = 0;
            RefreshList();
        }

        public void SetStatus(string message)
        {
            if (statusLabel == null)
                return;

            statusLabel.text = message ?? string.Empty;
            statusLabel.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // Entry click: selects without loading, exactly like the uGUI save rows. Public seam —
        // EditMode tests cannot raise ClickEvent without a live panel.
        public void SelectEntry(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= MaxEntries)
                return;

            IReadOnlyList<WorldSaveSummary> visible = model.VisibleSaves;
            int saveIndex = pageIndex * MaxEntries + slotIndex;

            if (saveIndex >= visible.Count)
                return;

            model.SelectVisible(visible[saveIndex]);
            RefreshSelection();
        }

        public void ChangePage(int delta)
        {
            IReadOnlyList<WorldSaveSummary> visible = model.VisibleSaves;
            int pageCount = PageCountFor(visible.Count);
            int nextPage = Mathf.Clamp(pageIndex + delta, 0, pageCount - 1);

            if (nextPage == pageIndex)
                return;

            pageIndex = nextPage;
            SelectFirstOnCurrentPage(visible);
            RefreshList();
        }

        // Guarded like the uGUI buttons' interactable gate: Load/Details without a selection
        // must not dispatch, however the request arrives.
        public void RequestLoad()
        {
            if (!model.SelectedSave.HasValue)
                return;

            DispatchAction(MenuActions.LoadWorldLoad);
        }

        public void RequestDetails()
        {
            if (!model.SelectedSave.HasValue)
                return;

            DispatchAction(MenuActions.LoadWorldDetails);
        }

        public void RequestCancel() => DispatchAction(MenuActions.LoadWorldCancel);

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;

            for (int i = 0; i < MaxEntries; i++)
                entryButtons[i] = Require<Button>(root, SaveEntryNamePrefix + (i + 1), ref allFound);

            previousPageButton = Require<Button>(root, PreviousPageButtonName, ref allFound);
            nextPageButton = Require<Button>(root, NextPageButtonName, ref allFound);
            pageLabel = Require<Label>(root, PageLabelName, ref allFound);
            loadButton = Require<Button>(root, LoadButtonName, ref allFound);
            detailsButton = Require<Button>(root, DetailsButtonName, ref allFound);
            cancelButton = Require<Button>(root, CancelButtonName, ref allFound);
            statusLabel = Require<Label>(root, StatusLabelName, ref allFound);
            firstWorld = Require<Button>(root, "bv-first-world", ref allFound);
            saveList = Require<ScrollView>(root, "bv-save-list", ref allFound);
            emptyState = Require<VisualElement>(root, "bv-no-worlds", ref allFound);
            var art = Require<VisualElement>(root, "bv-empty-art", ref allFound);
            var icons = FindRigComponent<BlockiverseItemIconLibrary>();
            if (art != null && icons != null &&
                icons.TryGetIcon(Blockiverse.Survival.ItemId.MeadowTurf, out Sprite sprite))
                art.style.backgroundImage = new StyleBackground(sprite);

            // The tree is brand new on every attach; render the retained model state into it.
            RefreshList();

            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            for (int i = 0; i < MaxEntries; i++)
                entryButtons[i]?.RegisterCallback<ClickEvent, int>(OnEntryClicked, i);

            previousPageButton?.RegisterCallback<ClickEvent>(OnPreviousPageClicked);
            nextPageButton?.RegisterCallback<ClickEvent>(OnNextPageClicked);
            loadButton?.RegisterCallback<ClickEvent>(OnLoadClicked);
            detailsButton?.RegisterCallback<ClickEvent>(OnDetailsClicked);
            cancelButton?.RegisterCallback<ClickEvent>(OnCancelClicked);
            if (firstWorld != null)
                firstWorld.clicked += OnFirstWorldClicked;

            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            for (int i = 0; i < MaxEntries; i++)
                entryButtons[i]?.UnregisterCallback<ClickEvent, int>(OnEntryClicked);

            previousPageButton?.UnregisterCallback<ClickEvent>(OnPreviousPageClicked);
            nextPageButton?.UnregisterCallback<ClickEvent>(OnNextPageClicked);
            loadButton?.UnregisterCallback<ClickEvent>(OnLoadClicked);
            detailsButton?.UnregisterCallback<ClickEvent>(OnDetailsClicked);
            cancelButton?.UnregisterCallback<ClickEvent>(OnCancelClicked);
            if (firstWorld != null)
                firstWorld.clicked -= OnFirstWorldClicked;

            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            for (int i = 0; i < MaxEntries; i++)
                entryButtons[i] = null;

            previousPageButton = null;
            nextPageButton = null;
            pageLabel = null;
            loadButton = null;
            detailsButton = null;
            cancelButton = firstWorld = null;
            saveList = null;
            emptyState = null;
            statusLabel = null;
        }

        void PlayCue(BlockiverseAudioCue cue) =>
            PlayUiFeedback(cue);

        // Cues live in these ClickEvent-only handlers, not in the Request*/Select* seams the
        // tests drive directly. Load commits entering a world, so like Create on the New World
        // screen it earns the confirm cue; Cancel earns the cancel; everything else is the plain
        // click (Eric's ruling, 2026-08-23).
        void OnEntryClicked(ClickEvent evt, int slotIndex)
        {
            PlayCue(BlockiverseAudioCue.UiSelect);
            SelectEntry(slotIndex);
        }

        void OnPreviousPageClicked(ClickEvent evt)
        {
            PlayCue(BlockiverseAudioCue.UiPage);
            ChangePage(-1);
        }

        void OnNextPageClicked(ClickEvent evt)
        {
            PlayCue(BlockiverseAudioCue.UiPage);
            ChangePage(1);
        }

        void OnLoadClicked(ClickEvent evt)
        {
            PlayCue(BlockiverseAudioCue.UiConfirm);
            RequestLoad();
        }

        void OnDetailsClicked(ClickEvent evt)
        {
            PlayCue(BlockiverseAudioCue.UiSelect);
            RequestDetails();
        }

        void OnFirstWorldClicked()
        {
            if (model.VisibleSaves.Count == 0)
            {
                PlayCue(BlockiverseAudioCue.UiSelect);
                DispatchAction(MenuActions.TitleNewWorld);
            }
        }

        void OnCancelClicked(ClickEvent evt)
        {
            PlayCue(BlockiverseAudioCue.UiCancel);
            RequestCancel();
        }

        // Rows, page counter and selection status are dynamic strings cached in element text;
        // static bindings update natively on locale change but these must be re-rendered.
        void OnSelectedLocaleChanged(Locale locale) => RefreshList();

        void RefreshList()
        {
            IReadOnlyList<WorldSaveSummary> visible = model.VisibleSaves;
            int pageCount = PageCountFor(visible.Count);
            pageIndex = Mathf.Clamp(pageIndex, 0, pageCount - 1);
            int firstVisibleIndex = pageIndex * MaxEntries;
            bool empty = visible.Count == 0;
            if (emptyState != null)
                emptyState.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
            if (saveList != null)
                saveList.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            if (loadButton != null && detailsButton != null)
                loadButton.style.display = detailsButton.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;

            for (int i = 0; i < MaxEntries; i++)
            {
                Button entry = entryButtons[i];

                if (entry == null)
                    continue;

                int saveIndex = firstVisibleIndex + i;
                bool hasEntry = saveIndex < visible.Count;

                entry.style.display = hasEntry ? DisplayStyle.Flex : DisplayStyle.None;
                entry.text = hasEntry
                    ? UiText.Format(
                        BlockiverseLocalization.Keys.LoadWorldEntry,
                        visible[saveIndex].Name,
                        visible[saveIndex].DayCount)
                    : string.Empty;
            }

            RefreshPaging(visible.Count);
            RefreshSelection();
        }

        void SelectFirstOnCurrentPage(IReadOnlyList<WorldSaveSummary> visible)
        {
            int firstVisibleIndex = pageIndex * MaxEntries;

            if (firstVisibleIndex < visible.Count)
                model.SelectVisible(visible[firstVisibleIndex]);
        }

        void RefreshPaging(int visibleCount)
        {
            int pageCount = PageCountFor(visibleCount);
            bool hasMultiplePages = visibleCount > MaxEntries;
            DisplayStyle pagingDisplay = hasMultiplePages ? DisplayStyle.Flex : DisplayStyle.None;

            if (previousPageButton != null)
            {
                previousPageButton.style.display = pagingDisplay;
                previousPageButton.SetEnabled(pageIndex > 0);
            }

            if (nextPageButton != null)
            {
                nextPageButton.style.display = pagingDisplay;
                nextPageButton.SetEnabled(pageIndex < pageCount - 1);
            }

            if (pageLabel != null)
            {
                pageLabel.style.display = pagingDisplay;
                pageLabel.text = UiText.Format(
                    BlockiverseLocalization.Keys.LoadWorldPage,
                    pageIndex + 1,
                    pageCount);
            }
        }

        void RefreshSelection()
        {
            bool hasSave = model.SelectedSave.HasValue;
            string selectedName = hasSave ? model.SelectedSave.Value.Name : null;

            if (statusLabel != null)
            {
                statusLabel.style.display = model.HasSaves ? DisplayStyle.Flex : DisplayStyle.None;
                statusLabel.text = hasSave
                    ? selectedName
                    : UiText.Get(BlockiverseLocalization.Keys.LoadWorldNoSaveSelected);
            }

            loadButton?.SetEnabled(hasSave);
            detailsButton?.SetEnabled(hasSave);

            IReadOnlyList<WorldSaveSummary> visible = model.VisibleSaves;
            int firstVisibleIndex = pageIndex * MaxEntries;

            for (int i = 0; i < MaxEntries; i++)
            {
                Button entry = entryButtons[i];

                if (entry == null)
                    continue;

                int saveIndex = firstVisibleIndex + i;
                bool isSelected = hasSave && saveIndex < visible.Count &&
                    visible[saveIndex].SameSlot(model.SelectedSave.Value);
                entry.EnableInClassList(SelectedRowClassName, isSelected);
            }
        }

        static int PageCountFor(int visibleCount) =>
            Mathf.Max(1, Mathf.CeilToInt(visibleCount / (float)MaxEntries));
    }
}
