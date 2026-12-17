using System.Globalization;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // UI Toolkit port of BlockiverseComfortMenu (matrix row 11): every toggle and slider maps
    // one comfort setting, the Glide/Teleport pair behaves as a radio group that can never be
    // both-off, and push-down uses SetValueWithoutNotify everywhere so mirroring settings into
    // the widgets can never echo back into the settings (matrix §4 items 10 and 14).
    //
    // Deliberate deviation from the uGUI panel: its UnregisterControlCallbacks omitted 8 of
    // the 20 registered controls (toggleToMine, realPlayerHeight, sprint, crouch, and the four
    // swim controls) — a known defect, not a behaviour. This controller unregisters every
    // callback it registers, and RegisteredElementCallbackCount exists so a test can falsify
    // an incomplete unregister (a leftover registration shows up as a count drift across
    // re-attach).
    [UiToolkitScreen(
        MenuActions.ComfortSettingsScreen,
        "Assets/Blockiverse/UI/Documents/ComfortSettingsScreen.uxml",
        1090,
        786,
        UiToolkitPlacementProfile.Menu)]
    public sealed class ComfortSettingsScreenController : UiToolkitScreenController
    {
        // Requested ui.generated.comfort.* entries (none of the uGUI comfort strings exist in
        // the UI table yet). Until the entries land centrally, UiText.Get falls back to the
        // key string, so the screen stays legible rather than blank.
        const string TitleKey = "ui.generated.comfort.title";
        const string MovementModeKey = "ui.generated.comfort.movement_mode";
        const string GlideMotionKey = "ui.generated.comfort.glide_motion";
        const string TeleportKey = "ui.generated.comfort.teleport";
        const string MoveSpeedKey = "ui.generated.comfort.move_speed";
        const string WalkHeadBobKey = "ui.generated.comfort.walk_head_bob";
        const string TurningKey = "ui.generated.comfort.turning";
        const string TurnAroundKey = "ui.generated.comfort.turn_around";
        const string SmoothTurnSpeedKey = "ui.generated.comfort.smooth_turn_speed";
        const string ControlOptionsKey = "ui.generated.comfort.control_options";
        const string SingleControllerKey = "ui.generated.comfort.single_controller";
        const string ToggleToMineKey = "ui.generated.comfort.toggle_to_mine";
        const string SprintToggleKey = "ui.generated.comfort.sprint_toggle";
        const string CrouchToggleKey = "ui.generated.comfort.crouch_toggle";
        const string PlaceModifierToggleKey = "ui.generated.comfort.place_modifier_toggle";
        const string ViewComfortKey = "ui.generated.comfort.view_comfort";
        const string MotionVignetteKey = "ui.generated.comfort.motion_vignette";
        const string ViewAnchorKey = "ui.generated.comfort.view_anchor";
        const string VignetteStrengthKey = "ui.generated.comfort.vignette_strength";
        const string PlayerViewKey = "ui.generated.comfort.player_view";
        const string ResetHeightKey = "ui.generated.comfort.reset_height";
        const string RealPlayerHeightKey = "ui.generated.comfort.real_player_height";
        const string UiScaleKey = "ui.generated.comfort.ui_scale";
        const string SwimSinkKey = "ui.generated.comfort.swim_sink";
        const string SwimVignetteKey = "ui.generated.comfort.swim_vignette";
        const string SwimClimbOutKey = "ui.generated.comfort.swim_climb_out";
        const string SwimSpeedKey = "ui.generated.comfort.swim_speed";

        Label titleLabel;
        Button closeButton;
        Button arrange, saveHud, resetHud, cancelHud;
        HudLayoutEditor layoutEditor;
        EventCallback<ClickEvent> editLayout, saveLayout, resetLayout, cancelLayout;
        Label movementHeading;
        Label turningHeading;
        Label controlOptionsHeading;
        Label viewComfortHeading;
        Label playerViewHeading;

        Toggle glideToggle;
        Toggle teleportToggle;
        Toggle glideBobToggle;
        JournalChoice smoothTurnToggle;
        Toggle turnAroundToggle;
        JournalChoice leftHandToggle;
        Toggle singleControllerToggle;
        JournalChoice singleLeftToggle;
        Toggle survivalPointer;
        Toggle toggleToMineToggle;
        Toggle sprintToggleToggle;
        Toggle crouchToggleToggle;
        Toggle placeModifierToggleToggle;
        Toggle vignetteToggle;
        Toggle viewAnchorToggle;
        JournalChoice miningChoice;
        JournalChoice darkJournalToggle;
        Toggle realPlayerHeightToggle;
        Toggle swimPassiveSinkToggle;
        Toggle swimVignetteToggle;
        Toggle swimClimbOutToggle;

        Slider moveSpeedSlider;
        Slider snapTurnSlider;
        Slider smoothTurnSpeedSlider;
        Slider vignetteStrengthSlider;
        Slider uiScaleSlider;
        Slider swimSpeedSlider;

        Label moveSpeedValueLabel;
        Label snapTurnValueLabel;
        Label smoothTurnSpeedValueLabel;
        Label vignetteStrengthValueLabel;
        Label uiScaleValueLabel;
        Label swimSpeedValueLabel;

        Button heightResetButton;
        readonly Button[] tabs = new Button[3];
        readonly VisualElement[] pages = new VisualElement[3];
        static readonly int[] PresetAngles = { 30, 45, 60 };
        readonly Button[] presets = new Button[PresetAngles.Length];
        VisualElement presetRow;
        EventCallback<ClickEvent> changeTab;
        EventCallback<ClickEvent> selectAngle;

        BlockiverseComfortSettings settings;
        IBlockiverseHeightReset heightReset;
        EventCallback<ChangeEvent<bool>> onGlideChanged;
        EventCallback<ChangeEvent<bool>> onTeleportChanged;
        EventCallback<ChangeEvent<bool>> onToggleChanged;
        EventCallback<ChangeEvent<float>> onSliderChanged;
        EventCallback<ClickEvent> onCloseClicked;
        EventCallback<ClickEvent> onHeightResetClicked;

        public override string ScreenId => MenuActions.ComfortSettingsScreen;

        // Mirrors the actual element Register/Unregister calls one-for-one. An unregister that
        // skips a control (the uGUI defect this port fixes) leaves the count above the
        // registered set size after a re-attach cycle.
        public int RegisteredElementCallbackCount { get; private set; }

        public void ConfigureSettings(BlockiverseComfortSettings comfortSettings) =>
            settings = comfortSettings;

        public void ConfigureHeightReset(IBlockiverseHeightReset targetHeightReset) =>
            heightReset = targetHeightReset;

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;

            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i] = Require<Button>(root, "bv-comfort-tab-" + i, ref allFound);
                pages[i] = Require<VisualElement>(root, "bv-comfort-page-" + i, ref allFound);
            }
            presetRow = Require<VisualElement>(root, "bv-comfort-presets", ref allFound);
            for (int i = 0; i < presets.Length; i++)
                presets[i] = Require<Button>(root, "bv-comfort-snap-" + PresetAngles[i], ref allFound);
            SelectPage(0);

            titleLabel = Require<Label>(root, "bv-comfort-title", ref allFound);
            arrange = Require<Button>(root, "bv-arrange", ref allFound);
            saveHud = Require<Button>(root, "bv-layout-save", ref allFound);
            resetHud = Require<Button>(root, "bv-layout-reset", ref allFound);
            cancelHud = Require<Button>(root, "bv-layout-cancel", ref allFound);
            closeButton = Require<Button>(root, "bv-comfort-close", ref allFound);
            movementHeading = Require<Label>(root, "bv-comfort-movement-heading", ref allFound);
            turningHeading = Require<Label>(root, "bv-comfort-turning-heading", ref allFound);
            controlOptionsHeading = Require<Label>(root, "bv-comfort-control-options-heading", ref allFound);
            viewComfortHeading = Require<Label>(root, "bv-comfort-view-comfort-heading", ref allFound);
            playerViewHeading = Require<Label>(root, "bv-comfort-player-view-heading", ref allFound);

            glideToggle = Require<Toggle>(root, "bv-comfort-glide", ref allFound);
            teleportToggle = Require<Toggle>(root, "bv-comfort-teleport", ref allFound);
            glideBobToggle = Require<Toggle>(root, "bv-comfort-glide-bob", ref allFound);
            smoothTurnToggle = Require<JournalChoice>(root, "bv-comfort-smooth-turn", ref allFound);
            turnAroundToggle = Require<Toggle>(root, "bv-comfort-turn-around", ref allFound);
            leftHandToggle = Require<JournalChoice>(root, "bv-comfort-left-hand", ref allFound);
            singleControllerToggle = Require<Toggle>(root, "bv-comfort-single-controller", ref allFound);
            singleLeftToggle = Require<JournalChoice>(root, "bv-comfort-single-left", ref allFound);
            survivalPointer = Require<Toggle>(root, "bv-comfort-survival-pointer", ref allFound);
            toggleToMineToggle = Require<Toggle>(root, "bv-comfort-toggle-to-mine", ref allFound);
            sprintToggleToggle = Require<Toggle>(root, "bv-comfort-sprint-toggle", ref allFound);
            placeModifierToggleToggle = Require<Toggle>(root, "bv-comfort-place-modifier-toggle", ref allFound);
            crouchToggleToggle = Require<Toggle>(root, "bv-comfort-crouch-toggle", ref allFound);
            vignetteToggle = Require<Toggle>(root, "bv-comfort-vignette", ref allFound);
            viewAnchorToggle = Require<Toggle>(root, "bv-comfort-view-anchor", ref allFound);
            miningChoice = Require<JournalChoice>(root, "bv-comfort-mining", ref allFound);
            darkJournalToggle = Require<JournalChoice>(root, "bv-comfort-dark-journal", ref allFound);
            realPlayerHeightToggle = Require<Toggle>(root, "bv-comfort-real-height", ref allFound);
            swimPassiveSinkToggle = Require<Toggle>(root, "bv-comfort-swim-sink", ref allFound);
            swimVignetteToggle = Require<Toggle>(root, "bv-comfort-swim-vignette", ref allFound);
            swimClimbOutToggle = Require<Toggle>(root, "bv-comfort-swim-climb-out", ref allFound);

            moveSpeedSlider = Require<Slider>(root, "bv-comfort-move-speed", ref allFound);
            snapTurnSlider = Require<Slider>(root, "bv-comfort-snap-turn", ref allFound);
            smoothTurnSpeedSlider = Require<Slider>(root, "bv-comfort-smooth-turn-speed", ref allFound);
            vignetteStrengthSlider = Require<Slider>(root, "bv-comfort-vignette-strength", ref allFound);
            uiScaleSlider = Require<Slider>(root, "bv-comfort-ui-scale", ref allFound);
            swimSpeedSlider = Require<Slider>(root, "bv-comfort-swim-speed", ref allFound);

            moveSpeedValueLabel = Require<Label>(root, "bv-comfort-move-speed-value", ref allFound);
            snapTurnValueLabel = Require<Label>(root, "bv-comfort-snap-turn-value", ref allFound);
            smoothTurnSpeedValueLabel = Require<Label>(root, "bv-comfort-smooth-turn-speed-value", ref allFound);
            vignetteStrengthValueLabel = Require<Label>(root, "bv-comfort-vignette-strength-value", ref allFound);
            uiScaleValueLabel = Require<Label>(root, "bv-comfort-ui-scale-value", ref allFound);
            swimSpeedValueLabel = Require<Label>(root, "bv-comfort-swim-speed-value", ref allFound);

            heightResetButton = Require<Button>(root, "bv-comfort-height-reset", ref allFound);

            if (settings == null)
                settings = FindRigComponent<BlockiverseComfortSettings>();

            ApplyStaticLabels();
            RefreshFromSettings();

            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            onGlideChanged ??= changeEvent => ApplyGlideToggled(changeEvent.newValue);
            onTeleportChanged ??= changeEvent => ApplyTeleportToggled(changeEvent.newValue);
            onToggleChanged ??= _ => ApplyOtherControlsWithFeedback();
            onSliderChanged ??= _ => ApplyOtherControls();
            EnableSliderFeedback();
            onCloseClicked ??= _ => { PlayFeedback(BlockiverseAudioCue.UiCancel); RequestClose(); };
            onHeightResetClicked ??= _ => { PlayFeedback(BlockiverseAudioCue.UiSetting); ResetPlayerHeight(); };

            RegisterToggle(glideToggle, onGlideChanged);
            RegisterToggle(teleportToggle, onTeleportChanged);
            RegisterToggle(glideBobToggle, onToggleChanged);
            RegisterToggle(smoothTurnToggle, onToggleChanged);
            RegisterToggle(turnAroundToggle, onToggleChanged);
            RegisterToggle(leftHandToggle, onToggleChanged);
            RegisterToggle(singleControllerToggle, onToggleChanged);
            RegisterToggle(singleLeftToggle, onToggleChanged);
            RegisterToggle(survivalPointer, onToggleChanged);
            RegisterToggle(toggleToMineToggle, onToggleChanged);
            RegisterToggle(sprintToggleToggle, onToggleChanged);
            RegisterToggle(crouchToggleToggle, onToggleChanged);

            RegisterToggle(placeModifierToggleToggle, onToggleChanged);
            RegisterToggle(vignetteToggle, onToggleChanged);
            RegisterToggle(viewAnchorToggle, onToggleChanged);
            RegisterToggle(miningChoice, onToggleChanged);
            RegisterToggle(darkJournalToggle, onToggleChanged);
            RegisterToggle(realPlayerHeightToggle, onToggleChanged);
            RegisterToggle(swimPassiveSinkToggle, onToggleChanged);
            RegisterToggle(swimVignetteToggle, onToggleChanged);
            RegisterToggle(swimClimbOutToggle, onToggleChanged);

            RegisterSlider(moveSpeedSlider, onSliderChanged);
            RegisterSlider(snapTurnSlider, onSliderChanged);
            RegisterSlider(smoothTurnSpeedSlider, onSliderChanged);
            RegisterSlider(vignetteStrengthSlider, onSliderChanged);
            RegisterSlider(uiScaleSlider, onSliderChanged);
            RegisterSlider(swimSpeedSlider, onSliderChanged);

            changeTab ??= evt =>
            {
                SelectPage(System.Array.IndexOf(tabs, evt.currentTarget as Button));
                PlayFeedback(BlockiverseAudioCue.UiPage);
            };
            selectAngle ??= evt =>
            {
                int index = System.Array.IndexOf(presets, evt.currentTarget as Button);
                if (index >= 0)
                    snapTurnSlider.value = PresetAngles[index];
            };
            foreach (Button tab in tabs)
                RegisterButton(tab, changeTab);
            foreach (Button preset in presets)
                RegisterButton(preset, selectAngle);
            editLayout ??= _ => BeginLayout();
            saveLayout ??= _ => FinishLayout(true);
            resetLayout ??= _ => layoutEditor?.Reset();
            cancelLayout ??= _ => FinishLayout(false);
            RegisterButton(arrange, editLayout);
            RegisterButton(saveHud, saveLayout);
            RegisterButton(resetHud, resetLayout);
            RegisterButton(cancelHud, cancelLayout);
            RegisterButton(closeButton, onCloseClicked);
            RegisterButton(heightResetButton, onHeightResetClicked);

            // Every visible label on this screen is dynamic UiText (no table entries yet), so
            // a locale change must re-resolve them; the Close button's native binding updates
            // itself.
            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            UnregisterToggle(glideToggle, onGlideChanged);
            UnregisterToggle(teleportToggle, onTeleportChanged);
            UnregisterToggle(glideBobToggle, onToggleChanged);
            UnregisterToggle(smoothTurnToggle, onToggleChanged);
            UnregisterToggle(turnAroundToggle, onToggleChanged);
            UnregisterToggle(leftHandToggle, onToggleChanged);
            UnregisterToggle(singleControllerToggle, onToggleChanged);
            UnregisterToggle(singleLeftToggle, onToggleChanged);
            UnregisterToggle(survivalPointer, onToggleChanged);
            UnregisterToggle(toggleToMineToggle, onToggleChanged);
            UnregisterToggle(sprintToggleToggle, onToggleChanged);
            UnregisterToggle(crouchToggleToggle, onToggleChanged);
            UnregisterToggle(placeModifierToggleToggle, onToggleChanged);
            UnregisterToggle(vignetteToggle, onToggleChanged);
            UnregisterToggle(viewAnchorToggle, onToggleChanged);
            UnregisterToggle(miningChoice, onToggleChanged);
            UnregisterToggle(darkJournalToggle, onToggleChanged);
            UnregisterToggle(realPlayerHeightToggle, onToggleChanged);
            UnregisterToggle(swimPassiveSinkToggle, onToggleChanged);
            UnregisterToggle(swimVignetteToggle, onToggleChanged);
            UnregisterToggle(swimClimbOutToggle, onToggleChanged);

            UnregisterSlider(moveSpeedSlider, onSliderChanged);
            UnregisterSlider(snapTurnSlider, onSliderChanged);
            UnregisterSlider(smoothTurnSpeedSlider, onSliderChanged);
            UnregisterSlider(vignetteStrengthSlider, onSliderChanged);
            UnregisterSlider(uiScaleSlider, onSliderChanged);
            UnregisterSlider(swimSpeedSlider, onSliderChanged);

            foreach (Button tab in tabs)
                UnregisterButton(tab, changeTab);
            foreach (Button preset in presets)
                UnregisterButton(preset, selectAngle);
            UnregisterButton(arrange, editLayout);
            UnregisterButton(saveHud, saveLayout);
            UnregisterButton(resetHud, resetLayout);
            UnregisterButton(cancelHud, cancelLayout);
            UnregisterButton(closeButton, onCloseClicked);
            UnregisterButton(heightResetButton, onHeightResetClicked);

            if (LocalizationSettings.HasSettings)
                LocalizationSettings.SelectedLocaleChanged -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            FinishLayout(false);
            arrange = saveHud = resetHud = cancelHud = null;
            presetRow = null;
            System.Array.Clear(tabs, 0, tabs.Length);
            System.Array.Clear(pages, 0, pages.Length);
            System.Array.Clear(presets, 0, presets.Length);
            placeModifierToggleToggle = null;
            titleLabel = null;
            closeButton = null;
            movementHeading = null;
            turningHeading = null;
            controlOptionsHeading = null;
            viewComfortHeading = null;
            playerViewHeading = null;

            glideToggle = null;
            teleportToggle = null;
            glideBobToggle = null;
            smoothTurnToggle = null;
            turnAroundToggle = null;
            leftHandToggle = null;
            singleControllerToggle = null;
            singleLeftToggle = null;
            survivalPointer = null;
            toggleToMineToggle = null;
            sprintToggleToggle = null;
            crouchToggleToggle = null;
            vignetteToggle = null;
            viewAnchorToggle = null;
            miningChoice = null;
            darkJournalToggle = null;
            realPlayerHeightToggle = null;
            swimPassiveSinkToggle = null;
            swimVignetteToggle = null;
            swimClimbOutToggle = null;

            moveSpeedSlider = null;
            snapTurnSlider = null;
            smoothTurnSpeedSlider = null;
            vignetteStrengthSlider = null;
            uiScaleSlider = null;
            swimSpeedSlider = null;

            moveSpeedValueLabel = null;
            snapTurnValueLabel = null;
            smoothTurnSpeedValueLabel = null;
            vignetteStrengthValueLabel = null;
            uiScaleValueLabel = null;
            swimSpeedValueLabel = null;

            heightResetButton = null;
        }

        // The uGUI panel synced only at Awake/configure time; re-syncing on every routed show
        // additionally covers settings changed while the screen was hidden (persistence load,
        // another session surface) without any behavioural cost — push-down never notifies.
        void RefreshControllerOptions()
        {
            if (leftHandToggle != null)
                leftHandToggle.style.display = settings.SingleControllerEnabled ? DisplayStyle.None : DisplayStyle.Flex;
            if (toggleToMineToggle != null)
                toggleToMineToggle.style.display = settings.MiningMethod == SurvivalMiningMethod.Trigger ? DisplayStyle.Flex : DisplayStyle.None;
            if (singleLeftToggle != null)
                singleLeftToggle.style.display = settings.SingleControllerEnabled ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void SelectPage(int index)
        {
            if (index < 0 || index >= pages.Length)
                return;
            for (int i = 0; i < pages.Length; i++)
            {
                tabs[i]?.EnableInClassList("hs-button--selected", index == i);
                if (pages[i] != null)
                    pages[i].style.display = index == i ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        protected override void OnShown()
        {
            SelectPage(0);
            RefreshFromSettings();
        }

        protected override void OnHidden() => FinishLayout(false);

        void BeginLayout()
        {
            if (layoutEditor != null || Host == null || settings == null || MenuController?.HudGrabSource == null)
                return;
            layoutEditor = new HudLayoutEditor(this, settings);
        }

        void LateUpdate()
        {
            if (layoutEditor != null)
                layoutEditor.Update(AcceptsInput ? MenuController?.HudGrabSource : null);
        }

        internal void FinishLayout(bool save)
        {
            layoutEditor?.Finish(save);
            layoutEditor = null;
        }

        public void RequestClose()
        {
            if (layoutEditor != null) FinishLayout(false);
            else DispatchAction(MenuActions.ComfortSettingsClose);
        }

        public void ResetPlayerHeight()
        {
            // A wrist panel can be reparented. Prefer its owning menu to its current parent.
            var target = heightReset;
            if (target == null || (target is Object receiver && receiver == null))
            {
                var menu = MenuController;
                target = menu != null ? menu.GetComponentInChildren<IBlockiverseHeightReset>(true)
                    : GetComponentInParent<IBlockiverseHeightReset>(true);
            }
            target?.ResetHeight();
        }

        // Glide and Teleport are a radio pair: selecting one deselects the other, and
        // deselecting one implicitly selects the other so the pair can never be both-off.
        // Public: the EditMode tests drive these seams directly because ChangeEvents do not
        // dispatch on a panel-less tree.
        public void ApplyGlideToggled(bool isOn)
        {
            if (settings == null)
                return;

            if (isOn)
            {
                settings.LocomotionMode = BlockiverseLocomotionMode.Glide;
                teleportToggle?.SetValueWithoutNotify(false);
            }
            else
            {
                settings.LocomotionMode = BlockiverseLocomotionMode.Teleport;
                teleportToggle?.SetValueWithoutNotify(true);
            }

            PlayFeedback(BlockiverseAudioCue.UiSetting);
        }

        public void ApplyTeleportToggled(bool isOn)
        {
            if (settings == null)
                return;

            if (isOn)
            {
                settings.LocomotionMode = BlockiverseLocomotionMode.Teleport;
                glideToggle?.SetValueWithoutNotify(false);
            }
            else
            {
                settings.LocomotionMode = BlockiverseLocomotionMode.Glide;
                glideToggle?.SetValueWithoutNotify(true);
            }

            PlayFeedback(BlockiverseAudioCue.UiSetting);
        }

        public void ApplyOtherControlsWithFeedback()
        {
            if (settings == null)
                return;
            ApplyOtherControls();
            PlayFeedback(BlockiverseAudioCue.UiSetting);
        }

        void ApplyOtherControls()
        {
            if (settings == null)
                return;

            if (smoothTurnToggle != null)
                settings.SmoothTurnEnabled = smoothTurnToggle.value;

            // The uGUI snap-turn slider used wholeNumbers; UI Toolkit's Slider has no
            // equivalent, so the whole-degree contract is kept by rounding here.
            if (snapTurnSlider != null)
                settings.SnapTurnDegrees = Mathf.Round(snapTurnSlider.value);

            if (turnAroundToggle != null)
                settings.SnapTurnAroundEnabled = turnAroundToggle.value;

            if (moveSpeedSlider != null)
                settings.ContinuousMoveSpeed = moveSpeedSlider.value;

            if (smoothTurnSpeedSlider != null)
                settings.ContinuousTurnSpeed = smoothTurnSpeedSlider.value;

            if (leftHandToggle != null)
            {
                settings.SingleControllerEnabled = singleControllerToggle?.value == true;
                settings.SingleControllerHand = singleLeftToggle?.value == true
                    ? BlockiverseControllerRole.Left
                    : BlockiverseControllerRole.Right;
                RefreshControllerOptions();

                settings.DominantHand = leftHandToggle.value
                    ? BlockiverseControllerRole.Left
                    : BlockiverseControllerRole.Right;

            }

            if (survivalPointer != null)
                settings.SurvivalPointerEnabled = survivalPointer.value;
            if (toggleToMineToggle != null)
                settings.ToggleToMineEnabled = toggleToMineToggle.value;

            if (realPlayerHeightToggle != null)
                settings.RealPlayerHeightEnabled = realPlayerHeightToggle.value;

            if (sprintToggleToggle != null)
                settings.SprintToggleEnabled = sprintToggleToggle.value;

            if (placeModifierToggleToggle != null)
                settings.PlaceModifierToggleEnabled = placeModifierToggleToggle.value;

            if (crouchToggleToggle != null)
                settings.CrouchToggleEnabled = crouchToggleToggle.value;

            // The toggle asks "should I sink?", so it maps straight onto the setting rather
            // than being inverted into an accommodation flag (same reasoning as the uGUI menu).
            if (swimPassiveSinkToggle != null)
                settings.SwimPassiveSinkEnabled = swimPassiveSinkToggle.value;

            if (swimSpeedSlider != null)
                settings.SwimSpeedFactor = swimSpeedSlider.value;

            if (swimVignetteToggle != null)
                settings.SwimVignetteBoost = swimVignetteToggle.value;

            if (swimClimbOutToggle != null)
                settings.SwimClimbOutEnabled = swimClimbOutToggle.value;

            if (vignetteToggle != null)
                settings.VignetteEnabled = vignetteToggle.value;

            if (viewAnchorToggle != null)
                settings.ViewAnchorEnabled = viewAnchorToggle.value;
            if (miningChoice != null)
                settings.MiningMethod = miningChoice.value ? SurvivalMiningMethod.Trigger : SurvivalMiningMethod.Swing;
            RefreshControllerOptions();
            if (darkJournalToggle != null)
                settings.DarkJournal = darkJournalToggle.value;

            if (glideBobToggle != null)
                settings.GlideStyle = glideBobToggle.value ? GlideStyle.Bobbing : GlideStyle.Smooth;

            if (vignetteStrengthSlider != null)
                settings.VignetteStrength = vignetteStrengthSlider.value;

            if (uiScaleSlider != null)
                settings.UiScale = uiScaleSlider.value;

            RefreshSliderValueLabels();
        }

        // Push-down: mirrors current settings into the widgets without triggering callbacks.
        public void RefreshFromSettings()
        {
            if (settings != null)
            {
                bool isGlide = settings.LocomotionMode == BlockiverseLocomotionMode.Glide;
                glideToggle?.SetValueWithoutNotify(isGlide);
                teleportToggle?.SetValueWithoutNotify(!isGlide);

                smoothTurnToggle?.SetValueWithoutNotify(settings.SmoothTurnEnabled);
                turnAroundToggle?.SetValueWithoutNotify(settings.SnapTurnAroundEnabled);
                singleControllerToggle?.SetValueWithoutNotify(settings.SingleControllerEnabled);
                singleLeftToggle?.SetValueWithoutNotify(settings.SingleControllerHand == BlockiverseControllerRole.Left);
                RefreshControllerOptions();
                leftHandToggle?.SetValueWithoutNotify(settings.DominantHand == BlockiverseControllerRole.Left);
                survivalPointer?.SetValueWithoutNotify(settings.SurvivalPointerEnabled);
                toggleToMineToggle?.SetValueWithoutNotify(settings.ToggleToMineEnabled);
                realPlayerHeightToggle?.SetValueWithoutNotify(settings.RealPlayerHeightEnabled);
                sprintToggleToggle?.SetValueWithoutNotify(settings.SprintToggleEnabled);
                placeModifierToggleToggle?.SetValueWithoutNotify(settings.PlaceModifierToggleEnabled);
                crouchToggleToggle?.SetValueWithoutNotify(settings.CrouchToggleEnabled);
                swimPassiveSinkToggle?.SetValueWithoutNotify(settings.SwimPassiveSinkEnabled);
                swimVignetteToggle?.SetValueWithoutNotify(settings.SwimVignetteBoost);
                swimClimbOutToggle?.SetValueWithoutNotify(settings.SwimClimbOutEnabled);
                vignetteToggle?.SetValueWithoutNotify(settings.VignetteEnabled);
                viewAnchorToggle?.SetValueWithoutNotify(settings.ViewAnchorEnabled);
                miningChoice?.SetValueWithoutNotify(settings.MiningMethod == SurvivalMiningMethod.Trigger);
                darkJournalToggle?.SetValueWithoutNotify(settings.DarkJournal);
                glideBobToggle?.SetValueWithoutNotify(settings.GlideStyle == GlideStyle.Bobbing);

                moveSpeedSlider?.SetValueWithoutNotify(settings.ContinuousMoveSpeed);
                snapTurnSlider?.SetValueWithoutNotify(settings.SnapTurnDegrees);
                smoothTurnSpeedSlider?.SetValueWithoutNotify(settings.ContinuousTurnSpeed);
                vignetteStrengthSlider?.SetValueWithoutNotify(settings.VignetteStrength);
                uiScaleSlider?.SetValueWithoutNotify(settings.UiScale);
                swimSpeedSlider?.SetValueWithoutNotify(settings.SwimSpeedFactor);
            }

            RefreshSliderValueLabels();
        }

        void ApplyStaticLabels()
        {
            SetText(titleLabel, UiText.Get(TitleKey));
            string left = UiText.Get("ui.journal.left");
            string right = UiText.Get("ui.journal.right");
            leftHandToggle?.Configure(UiText.Get("ui.journal.hand"), left, right, true);
            singleLeftToggle?.Configure(UiText.Get("ui.journal.single_hand"), left, right, true);
            miningChoice?.Configure(UiText.Get("ui.mining.method"), UiText.Get("ui.mining.swing"), UiText.Get("ui.mining.trigger"));
            darkJournalToggle?.Configure(UiText.Get("ui.journal.theme"), UiText.Get("ui.journal.light"), UiText.Get("ui.journal.dark"));
            smoothTurnToggle?.Configure(string.Empty, UiText.Get("ui.journal.snap"), UiText.Get("ui.journal.smooth"));
            SetFieldLabel(snapTurnSlider, "ui.journal.angle");
            for (int i = 0; i < presets.Length; i++)
                if (presets[i] != null)
                    presets[i].text = UiText.Format("ui.journal.degrees", PresetAngles[i]);
            SetLabel(movementHeading, MovementModeKey);
            SetLabel(turningHeading, TurningKey);
            SetLabel(controlOptionsHeading, ControlOptionsKey);
            SetLabel(viewComfortHeading, ViewComfortKey);
            SetLabel(playerViewHeading, PlayerViewKey);

            SetFieldLabel(glideToggle, GlideMotionKey);
            SetFieldLabel(teleportToggle, TeleportKey);
            SetFieldLabel(glideBobToggle, WalkHeadBobKey);
            SetFieldLabel(turnAroundToggle, TurnAroundKey);
            SetFieldLabel(singleControllerToggle, SingleControllerKey);
            SetFieldLabel(survivalPointer, "ui.comfort.survival_pointer");
            SetFieldLabel(toggleToMineToggle, ToggleToMineKey);
            SetFieldLabel(sprintToggleToggle, SprintToggleKey);
            SetFieldLabel(placeModifierToggleToggle, PlaceModifierToggleKey);
            SetFieldLabel(crouchToggleToggle, CrouchToggleKey);
            SetFieldLabel(vignetteToggle, MotionVignetteKey);
            SetFieldLabel(viewAnchorToggle, ViewAnchorKey);
            SetFieldLabel(realPlayerHeightToggle, RealPlayerHeightKey);
            SetFieldLabel(swimPassiveSinkToggle, SwimSinkKey);
            SetFieldLabel(swimVignetteToggle, SwimVignetteKey);
            SetFieldLabel(swimClimbOutToggle, SwimClimbOutKey);

            SetFieldLabel(moveSpeedSlider, MoveSpeedKey);
            SetFieldLabel(smoothTurnSpeedSlider, SmoothTurnSpeedKey);
            SetFieldLabel(vignetteStrengthSlider, VignetteStrengthKey);
            SetFieldLabel(uiScaleSlider, UiScaleKey);
            SetFieldLabel(swimSpeedSlider, SwimSpeedKey);

            if (heightResetButton != null)
                heightResetButton.text = UiText.Get(ResetHeightKey);
        }

        void RefreshSliderValueLabels()
        {
            // Identifiers these are not — but the uGUI panel had no value readouts at all, so
            // the format is new presentation: invariant decimals with the precision each range
            // needs, in hs-figures so the digits column-align.
            if (smoothTurnToggle != null && snapTurnSlider != null && smoothTurnSpeedSlider != null && presetRow != null)
            {
                bool smooth = smoothTurnToggle.value;
                presetRow.style.display = smooth ? DisplayStyle.None : DisplayStyle.Flex;
                snapTurnSlider.parent.style.display = smooth ? DisplayStyle.None : DisplayStyle.Flex;
                smoothTurnSpeedSlider.parent.style.display = smooth ? DisplayStyle.Flex : DisplayStyle.None;
                for (int i = 0; i < presets.Length; i++)
                    presets[i]?.EnableInClassList("hs-button--selected", Mathf.RoundToInt(snapTurnSlider.value) == PresetAngles[i]);
            }
            SetFigure(moveSpeedValueLabel, moveSpeedSlider, "0.0");
            SetFigure(snapTurnValueLabel, snapTurnSlider, "0");
            SetFigure(smoothTurnSpeedValueLabel, smoothTurnSpeedSlider, "0");
            SetFigure(vignetteStrengthValueLabel, vignetteStrengthSlider, "0.00");
            SetFigure(uiScaleValueLabel, uiScaleSlider, "0.00");
            SetFigure(swimSpeedValueLabel, swimSpeedSlider, "0.00");
        }

        static void SetText(Label label, string text)
        {
            if (label != null && label.text != text)
                label.text = text;
        }

        static void SetLabel(Label label, string key) => SetText(label, UiText.Get(key));

        static void SetFieldLabel<T>(BaseField<T> field, string key)
        {
            if (field == null)
                return;

            string text = UiText.Get(key);
            if (field.label != text)
                field.label = text;
        }

        static void SetFigure(Label label, Slider slider, string format)
        {
            if (label == null || slider == null)
                return;

            SetText(label, slider.value.ToString(format, CultureInfo.InvariantCulture));
        }

        void RegisterToggle(BaseField<bool> toggle, EventCallback<ChangeEvent<bool>> callback)
        {
            if (toggle == null)
                return;

            toggle.RegisterValueChangedCallback(callback);
            RegisteredElementCallbackCount++;
        }

        void UnregisterToggle(BaseField<bool> toggle, EventCallback<ChangeEvent<bool>> callback)
        {
            if (toggle == null)
                return;

            toggle.UnregisterValueChangedCallback(callback);
            RegisteredElementCallbackCount--;
        }

        void RegisterSlider(Slider slider, EventCallback<ChangeEvent<float>> callback)
        {
            if (slider == null)
                return;

            slider.RegisterValueChangedCallback(callback);
            RegisteredElementCallbackCount++;
        }

        void UnregisterSlider(Slider slider, EventCallback<ChangeEvent<float>> callback)
        {
            if (slider == null)
                return;

            slider.UnregisterValueChangedCallback(callback);
            RegisteredElementCallbackCount--;
        }

        void RegisterButton(Button button, EventCallback<ClickEvent> callback)
        {
            if (button == null)
                return;

            button.RegisterCallback(callback);
            RegisteredElementCallbackCount++;
        }

        void UnregisterButton(Button button, EventCallback<ClickEvent> callback)
        {
            if (button == null)
                return;

            button.UnregisterCallback(callback);
            RegisteredElementCallbackCount--;
        }

        void OnSelectedLocaleChanged(Locale locale) => ApplyStaticLabels();

        void PlayFeedback(BlockiverseAudioCue cue) =>
            PlayUiFeedback(cue);
    }
}
