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
    [UiToolkitScreen(
        MenuActions.LoadWorldScreen,
        "Assets/Blockiverse/UI/Documents/LoadWorldScreen.uxml",
        1080,
        940,
        UiToolkitPlacementProfile.Menu)]
    public sealed class LoadWorldScreenController : UiToolkitScreenController, IUiToolkitSaveListScreen, IUiToolkitStatusScreen
    {
        public const string SaveEntryNamePrefix = "bv-save-";
        public const string LoadButtonName = "bv-load";
        public const string CancelButtonName = "bv-cancel";
        public const string StatusLabelName = "bv-status";
        public const string SelectedRowClassName = "hs-button--selected";

        readonly SaveListModel model = new();
        readonly List<Button> rows = new();
        IReadOnlyList<WorldSaveSummary> visible = Array.Empty<WorldSaveSummary>();
        Button loadButton, renameButton, duplicateButton, deleteButton, cancelButton, firstWorld;
        Label metadata, statusLabel;
        TextField renameField;
        ScrollView saveList;
        VisualElement emptyState, footer;

        public override string ScreenId => MenuActions.LoadWorldScreen;
        public WorldSaveSummary? SelectedSave => model.SelectedSave;
        public string PendingRenameText => renameField?.value ?? string.Empty;

        public string NextName
        {
            get
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var save in visible) used.Add(save.Name);
                for (int i = 1; i <= used.Count + 1; ++i)
                {
                    string suggestion = UiText.Get("ui.world.number", ("count", i));
                    if (!used.Contains(suggestion)) return suggestion;
                }
                return NewWorldConfig.DefaultName;
            }
        }

        public void SetSaves(IEnumerable<WorldSaveSummary> saves)
        {
            var previous = SelectedSave;
            model.SetSaves(saves);
            visible = model.VisibleSaves;
            if (previous.HasValue) SelectSave(previous.Value);
            RefreshList();
        }

        public void SelectSave(WorldSaveSummary save)
        {
            for (int i = 0; i < visible.Count; ++i)
            {
                if (!visible[i].SameSlot(save)) continue;
                SelectEntry(i);
                return;
            }
        }

        public void SelectEntry(int index)
        {
            if (index < 0 || index >= visible.Count) return;
            model.SelectVisible(visible[index]);
            RefreshSelection();
        }

        public void SetStatus(string message)
        {
            if (statusLabel == null)
                return;

            statusLabel.text = message ?? string.Empty;
            statusLabel.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void RequestLoad()
        {
            if (!model.SelectedSave.HasValue)
                return;

            DispatchAction(MenuActions.LoadWorldLoad);
        }

        public void RequestRename() => Request(MenuActions.LoadWorldRename);
        public void RequestDuplicate() => Request(MenuActions.LoadWorldDuplicate);
        public void RequestDelete() => Request(MenuActions.LoadWorldDeleteRequested);
        void Request(string id)
        {
            if (!SelectedSave.HasValue) return;
            PlayCue(BlockiverseAudioCue.UiSelect);
            DispatchAction(id);
        }

        public void RequestCancel() => DispatchAction(MenuActions.LoadWorldCancel);

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;

            renameButton = Require<Button>(root, "bv-rename", ref allFound);
            duplicateButton = Require<Button>(root, "bv-duplicate", ref allFound);
            deleteButton = Require<Button>(root, "bv-delete", ref allFound);
            renameField = Require<TextField>(root, "bv-rename-field", ref allFound);
            footer = Require<VisualElement>(root, "bv-selection", ref allFound);
            metadata = Require<Label>(root, "bv-metadata", ref allFound);
            loadButton = Require<Button>(root, LoadButtonName, ref allFound);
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
            RefreshList();

            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            if (renameButton != null) renameButton.clicked += RequestRename;
            if (duplicateButton != null) duplicateButton.clicked += RequestDuplicate;
            if (deleteButton != null) deleteButton.clicked += RequestDelete;
            loadButton?.RegisterCallback<ClickEvent>(OnLoadClicked);
            cancelButton?.RegisterCallback<ClickEvent>(OnCancelClicked);
            if (firstWorld != null)
                firstWorld.clicked += OnFirstWorldClicked;

            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            if (renameButton != null) renameButton.clicked -= RequestRename;
            if (duplicateButton != null) duplicateButton.clicked -= RequestDuplicate;
            if (deleteButton != null) deleteButton.clicked -= RequestDelete;
            loadButton?.UnregisterCallback<ClickEvent>(OnLoadClicked);
            cancelButton?.UnregisterCallback<ClickEvent>(OnCancelClicked);
            if (firstWorld != null)
                firstWorld.clicked -= OnFirstWorldClicked;

            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            ClearRows();
            footer = emptyState = null;
            metadata = statusLabel = null;
            renameField = null;
            loadButton = renameButton = duplicateButton = deleteButton = cancelButton = firstWorld = null;
            saveList = null;
        }

        void PlayCue(BlockiverseAudioCue cue) =>
            PlayUiFeedback(cue);

        void OnEntryClicked(ClickEvent evt, int slotIndex)
        {
            PlayCue(BlockiverseAudioCue.UiSelect);
            SelectEntry(slotIndex);
        }

        void OnLoadClicked(ClickEvent evt)
        {
            PlayCue(BlockiverseAudioCue.UiConfirm);
            RequestLoad();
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

        void OnSelectedLocaleChanged(Locale locale) => RefreshList(preserveRename: true);

        void ClearRows()
        {
            foreach (var row in rows)
                row.UnregisterCallback<ClickEvent, int>(OnEntryClicked);
            rows.Clear();
            saveList?.Clear();
        }

        void RefreshList(bool preserveRename = false)
        {
            if (saveList == null || emptyState == null) return;
            ClearRows();
            bool empty = visible.Count == 0;
            emptyState.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
            saveList.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            for (int i = 0; i < visible.Count; ++i)
            {
                var save = visible[i];
                var row = new Button
                {
                    name = SaveEntryNamePrefix + (i + 1),
                    text = UiText.Format(BlockiverseLocalization.Keys.LoadWorldEntry, save.Name, save.DayCount)
                };
                row.AddToClassList("hs-button");
                row.AddToClassList("hs-figures");
                row.RegisterCallback<ClickEvent, int>(OnEntryClicked, i);
                saveList.Add(row);
                rows.Add(row);
            }
            RefreshSelection(preserveRename);
        }

        void RefreshSelection(bool preserveRename = false)
        {
            if (footer == null) return;
            var selected = SelectedSave;
            footer.style.display = selected.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            footer.SetEnabled(selected.HasValue);
            if (!preserveRename)
                renameField?.SetValueWithoutNotify(selected?.Name ?? string.Empty);
            if (metadata != null) metadata.text = selected.HasValue ? WorldSaveMetadataText.Build(selected.Value) : string.Empty;
            SetStatus(string.Empty);
            for (int i = 0; i < rows.Count; ++i)
                rows[i].EnableInClassList(SelectedRowClassName,
                    i < visible.Count && selected.HasValue && visible[i].SameSlot(selected.Value));
        }
    }
}
