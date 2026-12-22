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
        readonly List<UiBoundAction<WorldSaveSummary?>> selectionActions = new();
        IReadOnlyList<WorldSaveSummary> visible => model.VisibleSaves;
        Button loadButton, renameButton, duplicateButton, deleteButton, cancelButton, firstWorld;
        Label metadata, statusLabel;
        TextField renameField;
        ListView saveList;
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
            model.SetSaves(saves);
            RefreshList();
        }

        public void SelectSave(WorldSaveSummary save)
        {
            if (model.Select(save)) RefreshSelectedRow();
        }

        public void SelectEntry(int index)
        {
            if (model.Select(index)) RefreshSelectedRow();
        }

        void RefreshSelectedRow()
        {
            RefreshSelection();
            saveList?.RefreshItems();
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

            DispatchAction(model.SelectedSave.Value.RequiresNewWorld
                ? MenuActions.TitleNewWorld : MenuActions.LoadWorldLoad);
        }

        public void RequestRename() => Request(MenuActions.LoadWorldRename);
        public void RequestDuplicate() => Request(MenuActions.LoadWorldDuplicate);
        public void RequestDelete() => Request(MenuActions.LoadWorldDeleteRequested);
        void Request(string id)
        {
            if (!SelectedSave.HasValue || SelectedSave.Value.RequiresNewWorld) return;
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
            saveList = Require<ListView>(root, "bv-save-list", ref allFound);
            if (saveList != null)
            {
                // Only a completed, identity-checked click selects a row. Native pointer-down
                // selection would retarget an action while the other controller is held.
                saveList.selectionType = SelectionType.None;
                saveList.fixedItemHeight = 80;
                saveList.virtualizationMethod = CollectionVirtualizationMethod.FixedHeight;
                saveList.makeItem = () => new SaveRow(OnEntryClicked);
                saveList.bindItem = BindRow;
                saveList.unbindItem = (element, _) => ((SaveRow)element).ClearBinding();
            }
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
            WireSelection(renameButton, RequestRename);
            WireSelection(duplicateButton, RequestDuplicate);
            WireSelection(deleteButton, RequestDelete);
            WireSelection(loadButton, OnLoadClicked);
            cancelButton?.RegisterCallback<ClickEvent>(OnCancelClicked);
            if (firstWorld != null)
                firstWorld.clicked += OnFirstWorldClicked;

            if (LocalizationSettings.HasSettings)
                GameTextTable.Ready += OnSelectedLocaleChanged;
        }

        void WireSelection(Button button, Action action)
        {
            if (button == null) return;
            var target = new UiBoundAction<WorldSaveSummary?>(button, action);
            target.Bind(SelectedSave);
            selectionActions.Add(target);
        }

        protected override void OnUnregisterCallbacks()
        {
            foreach (var action in selectionActions) action.Unbind();
            selectionActions.Clear();
            cancelButton?.UnregisterCallback<ClickEvent>(OnCancelClicked);
            if (firstWorld != null)
                firstWorld.clicked -= OnFirstWorldClicked;

            if (LocalizationSettings.HasSettings)
                GameTextTable.Ready -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            if (saveList != null)
            {
                saveList.itemsSource = null;
                saveList.unbindItem = null;
                saveList.bindItem = null;
                saveList.makeItem = null;
            }
            footer = emptyState = null;
            metadata = statusLabel = null;
            renameField = null;
            loadButton = renameButton = duplicateButton = deleteButton = cancelButton = firstWorld = null;
            saveList = null;
        }

        void PlayCue(BlockiverseAudioCue cue) =>
            PlayUiFeedback(cue);

        void OnEntryClicked(WorldSaveSummary save)
        {
            if (!model.Select(save)) return;
            PlayCue(BlockiverseAudioCue.UiSelect);
            RefreshSelectedRow();
        }

        void OnLoadClicked()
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

        sealed class SaveRow : Button
        {
            readonly UiBoundAction<WorldSaveSummary?> action;
            WorldSaveSummary? bound;

            public SaveRow(Action<WorldSaveSummary> select)
            {
                AddToClassList("hs-button");
                AddToClassList("hs-figures");
                action = new(this, () => { if (bound.HasValue) select(bound.Value); });
            }

            public void ClearBinding()
            {
                name = string.Empty;
                bound = null;
                action.Bind(null);
            }

            public void Bind(WorldSaveSummary save, int index, bool selected)
            {
                bound = save;
                action.Bind(save);
                name = SaveEntryNamePrefix + (index + 1);
                text = UiText.Format(BlockiverseLocalization.Keys.LoadWorldEntry, save.Name, save.DayCount);
                EnableInClassList(SelectedRowClassName, selected);
            }
        }

        void BindRow(VisualElement element, int index) =>
            ((SaveRow)element).Bind(visible[index], index, index == model.SelectedIndex);

        void RefreshList(bool preserveRename = false)
        {
            if (saveList == null || emptyState == null) return;
            bool empty = visible.Count == 0;
            emptyState.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
            saveList.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            if (saveList.itemsSource == model.Items) saveList.RefreshItems();
            else saveList.itemsSource = model.Items;
            RefreshSelection(preserveRename);
        }

        void RefreshSelection(bool preserveRename = false)
        {
            if (footer == null) return;
            var selected = SelectedSave;
            foreach (var action in selectionActions) action.Bind(selected);
            footer.style.display = selected.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            footer.SetEnabled(selected.HasValue);
            if (!preserveRename)
                renameField?.SetValueWithoutNotify(selected?.Name ?? string.Empty);
            if (metadata != null) metadata.text = selected.HasValue ? WorldSaveMetadataText.Build(selected.Value) : string.Empty;
            bool incompatible = selected?.RequiresNewWorld == true;
            renameField?.SetEnabled(!incompatible);
            renameButton?.SetEnabled(!incompatible);
            deleteButton?.SetEnabled(!incompatible);
            duplicateButton?.SetEnabled(!incompatible);
            if (loadButton != null)
                loadButton.text = UiText.Get(incompatible ? BlockiverseLocalization.Keys.TitleNewWorld :
                    BlockiverseLocalization.Keys.LoadWorldLoad);
            SetStatus(incompatible ? Blockiverse.Persistence.WorldSaveService.IncompatibleMap : string.Empty);
        }
    }
}
