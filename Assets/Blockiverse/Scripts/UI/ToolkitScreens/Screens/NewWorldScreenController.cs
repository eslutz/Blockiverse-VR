using System;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.UI.Toolkit;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.NewWorldScreen, "Assets/Blockiverse/UI/Documents/NewWorldScreen.uxml",
        1030, 946, UiToolkitPlacementProfile.Menu)]
    public sealed class NewWorldScreenController : UiToolkitScreenController, IUiToolkitNewWorldScreen
    {
        // Row order is the New World screen's selector order; the three tables below and the
        // UXML rows are indexed together and must never be reordered independently.
        static readonly string[] SelectorElementPrefixes =
        {
            "bv-game-mode",
            "bv-difficulty",
            "bv-world-preset",
            "bv-texture-set",
            "bv-biome",
            "bv-time",
            "bv-needs",
            "bv-story",
        };
        // Texture packs show their own name, not a localized canonical ID.
        static readonly int TextureSelector = Array.IndexOf(SelectorElementPrefixes, "bv-texture-set");

        static readonly Action<NewWorldConfig, bool>[] CycleActions =
        {
            (config, forward) => config.CycleGameMode(forward),
            (config, forward) => config.CycleDifficulty(forward),
            (config, forward) => config.CycleWorldPreset(forward),
            (config, forward) => config.CycleTextureSet(forward),
            (config, forward) => config.CycleBiome(forward),
            (config, forward) => config.CycleTime(forward),
            (config, forward) => config.ToggleNeeds(),
            (config, forward) => config.ToggleStory(),
        };

        static readonly Func<NewWorldConfig, string>[] ValueGetters =
        {
            config => config.GameMode,
            config => config.Difficulty,
            config => config.WorldPreset,
            config => config.TextureSet,
            config => config.Biome.ToString().ToLowerInvariant(),
            config => config.Time.ToString().ToLowerInvariant(),
            config => config.HungerAndThirstEnabled ? "on" : "off",
            config => config.StoryEnabled ? "on" : "off",
        };

        // Canonical option ids are lowercase snake_case, so prefix + id is exactly what
        // BlockiverseLocalization.NormalizeKey would produce — no normalization pass needed.
        const string CanonicalValueKeyPrefix = "ui.value.canonical.";
        const string StatusRejectedClassName = "hs-status--rejected";

        TextField nameField;
        TextField seedField;
        readonly Button[] backButtons = new Button[SelectorElementPrefixes.Length];
        readonly Button[] nextButtons = new Button[SelectorElementPrefixes.Length];
        readonly Label[] valueLabels = new Label[SelectorElementPrefixes.Length];
        Button more;
        VisualElement advanced;
        bool expanded;
        Button createButton;
        Button cancelButton;
        Label statusLabel;

        EventCallback<ChangeEvent<string>> nameChangedCallback;
        EventCallback<ChangeEvent<string>> seedChangedCallback;
        EventCallback<ClickEvent>[] backClickCallbacks;
        EventCallback<ClickEvent>[] nextClickCallbacks;
        EventCallback<ClickEvent> createClickCallback;
        EventCallback<ClickEvent> cancelClickCallback;

        NewWorldConfig config;

        public override string ScreenId => MenuActions.NewWorldScreen;

        // Pending-state read for the session controller (host → PendingNewWorldConfig). Null
        // until the first ResetForNewWorld, exactly like the uGUI panel's Config. Text is
        // pulled from the fields at read time: the value-changed callbacks keep the config
        // current at runtime, but a detached panel (EditMode tests, tree rebuilds) never
        // fires ChangeEvents, and the config must still reflect what the fields show.
        public NewWorldConfig Config
        {
            get
            {
                SyncFieldsIntoConfig();
                return config;
            }
        }

        public void ClearDraft() => config = null;

        public void ResetForNewWorld(string name = null)
        {
            config = new NewWorldConfig();
            config.SetName(string.IsNullOrWhiteSpace(name) ? UiText.Get("ui.world.number", ("count", 1)) : name);
            expanded = false;
            ShowOptions();
            config.RandomizeSeed(null);
            ApplyConfigToElements();
            SetStatus(string.Empty);
        }

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;

            nameField = Require<TextField>(root, "bv-name-field", ref allFound);
            seedField = Require<TextField>(root, "bv-seed-field", ref allFound);

            for (int i = 0; i < SelectorElementPrefixes.Length; i++)
            {
                string prefix = SelectorElementPrefixes[i];
                backButtons[i] = Require<Button>(root, prefix + "-back", ref allFound);
                valueLabels[i] = Require<Label>(root, prefix + "-value", ref allFound);
                nextButtons[i] = Require<Button>(root, prefix + "-next", ref allFound);
            }

            more = Require<Button>(root, "bv-more", ref allFound);
            advanced = Require<VisualElement>(root, "bv-options", ref allFound);
            ShowOptions();
            createButton = Require<Button>(root, "bv-create", ref allFound);
            cancelButton = Require<Button>(root, "bv-cancel", ref allFound);
            statusLabel = Require<Label>(root, "bv-status", ref allFound);

            // A rebuild mid-session gets brand-new blank elements; re-render the pending
            // config into them so the screen does not come back empty.
            if (config != null)
                ApplyConfigToElements();

            return allFound;
        }

        void PlayCue(BlockiverseAudioCue cue) =>
            PlayUiFeedback(cue);

        protected override void OnRegisterCallbacks()
        {
            if (more != null) more.clicked += ToggleOptions;
            nameChangedCallback = evt => config?.SetName(evt.newValue);
            seedChangedCallback = evt => config?.SetSeed(evt.newValue);
            nameField?.RegisterValueChangedCallback(nameChangedCallback);
            seedField?.RegisterValueChangedCallback(seedChangedCallback);

            backClickCallbacks = new EventCallback<ClickEvent>[SelectorElementPrefixes.Length];
            nextClickCallbacks = new EventCallback<ClickEvent>[SelectorElementPrefixes.Length];

            for (int i = 0; i < SelectorElementPrefixes.Length; i++)
            {
                int index = i;
                // The cue rides the CLICK, not CycleSelector/SubmitCreate — those are the public
                // seams the EditMode tests drive directly, and they must not need an audio rig.
                backClickCallbacks[i] = _ => { PlayCue(BlockiverseAudioCue.UiSetting); CycleSelector(index, forward: false); };
                nextClickCallbacks[i] = _ => { PlayCue(BlockiverseAudioCue.UiSetting); CycleSelector(index, forward: true); };
                backButtons[i]?.RegisterCallback(backClickCallbacks[i]);
                nextButtons[i]?.RegisterCallback(nextClickCallbacks[i]);
            }

            // Create really is a confirmation and Cancel really is a cancel, so these two earn the
            // distinct cues; every arrow above stays a plain click (Eric's ruling, 2026-08-23).
            createClickCallback = _ => { PlayCue(BlockiverseAudioCue.UiConfirm); SubmitCreate(); };
            cancelClickCallback = _ => { PlayCue(BlockiverseAudioCue.UiCancel); SubmitCancel(); };
            createButton?.RegisterCallback(createClickCallback);
            cancelButton?.RegisterCallback(cancelClickCallback);

            // The five value labels are dynamic text (UiText); static labels update through
            // their own bindings (matrix §4: locale change).
            if (LocalizationSettings.HasSettings)
                GameTextTable.Ready += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            if (more != null) more.clicked -= ToggleOptions;
            nameField?.UnregisterValueChangedCallback(nameChangedCallback);
            seedField?.UnregisterValueChangedCallback(seedChangedCallback);
            nameChangedCallback = null;
            seedChangedCallback = null;

            for (int i = 0; i < SelectorElementPrefixes.Length; i++)
            {
                if (backClickCallbacks != null && backClickCallbacks[i] != null)
                    backButtons[i]?.UnregisterCallback(backClickCallbacks[i]);
                if (nextClickCallbacks != null && nextClickCallbacks[i] != null)
                    nextButtons[i]?.UnregisterCallback(nextClickCallbacks[i]);
            }

            backClickCallbacks = null;
            nextClickCallbacks = null;

            if (createClickCallback != null)
                createButton?.UnregisterCallback(createClickCallback);
            if (cancelClickCallback != null)
                cancelButton?.UnregisterCallback(cancelClickCallback);
            createClickCallback = null;
            cancelClickCallback = null;

            if (LocalizationSettings.HasSettings)
                GameTextTable.Ready -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            SyncFieldsIntoConfig();
            more = null;
            advanced = null;
            nameField = null;
            seedField = null;

            for (int i = 0; i < SelectorElementPrefixes.Length; i++)
            {
                backButtons[i] = null;
                nextButtons[i] = null;
                valueLabels[i] = null;
            }

            createButton = null;
            cancelButton = null;
            statusLabel = null;
        }

        // Public handler seams (also the click targets): mirror the uGUI panel's OnCycle /
        // OnCreate / cancel-click semantics, including its silent no-op while Config is null
        // (the host resets the screen before routing to it, so null means "never opened").
        public void CycleSelector(int selectorIndex, bool forward)
        {
            if (config == null || selectorIndex < 0 || selectorIndex >= CycleActions.Length)
                return;

            CycleActions[selectorIndex](config, forward);
            UpdateRows();
            RefreshSelectorValueLabel(selectorIndex);
        }

        public void SubmitCreate()
        {
            if (config == null)
                return;

            SyncFieldsIntoConfig();

            if (!config.IsValid(out string error))
            {
                SetStatus(error);
                return;
            }

            SetStatus(string.Empty);
            DispatchAction(MenuActions.NewWorldCreate);
        }

        public void SubmitCancel()
        {
            DispatchAction(MenuActions.NewWorldCancel);
        }

        void ToggleOptions()
        {
            expanded = !expanded;
            ShowOptions();
            PlayCue(BlockiverseAudioCue.UiPage);
        }

        void ShowOptions()
        {
            if (advanced != null) advanced.style.display = expanded ? DisplayStyle.Flex : DisplayStyle.None;
            if (more != null) more.text = UiText.Get(expanded ? "ui.world.fewer" : "ui.world.more");
        }

        void OnSelectedLocaleChanged(Locale locale)
        {
            ShowOptions();
            RefreshAllSelectorValueLabels();
        }

        void SyncFieldsIntoConfig()
        {
            if (config == null)
                return;

            if (nameField != null)
                config.SetName(nameField.value);
            if (seedField != null)
                config.SetSeed(seedField.value);
        }

        void ApplyConfigToElements()
        {
            nameField?.SetValueWithoutNotify(config.Name);
            seedField?.SetValueWithoutNotify(config.SeedText);
            RefreshAllSelectorValueLabels();
        }

        void UpdateRows()
        {
            if (config == null || advanced == null) return;
            Show("bv-row-biome", config.WorldPreset != WorldPresetIds.FlatBuilder);
            Show("bv-row-needs", !config.IsCreativeMode);
            Show("bv-row-story", !config.IsCreativeMode);
            Show("bv-row-difficulty", !config.IsCreativeMode);
            void Show(string name, bool visible)
            {
                var row = advanced.Q<VisualElement>(name);
                if (row != null) row.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        void RefreshAllSelectorValueLabels()
        {
            UpdateRows();
            for (int i = 0; i < ValueGetters.Length; i++)
                RefreshSelectorValueLabel(i);
        }

        void RefreshSelectorValueLabel(int selectorIndex)
        {
            if (config == null)
                return;

            Label label = valueLabels[selectorIndex];
            if (label != null)
                label.text = selectorIndex == TextureSelector ? config.TextureName :
                    UiText.Get(CanonicalValueKeyPrefix + ValueGetters[selectorIndex](config));
        }

        void SetStatus(string message)
        {
            if (statusLabel == null)
                return;

            statusLabel.text = message;
            statusLabel.style.visibility = string.IsNullOrEmpty(message) ? Visibility.Hidden : Visibility.Visible;
            // Validation failures are rejections ("it will not work as configured"); colour
            // never carries the signal alone — the message text is the word.
            statusLabel.EnableInClassList(StatusRejectedClassName, !string.IsNullOrEmpty(message));
        }
    }
}
