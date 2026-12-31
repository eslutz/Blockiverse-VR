using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UIElements;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.SettingsScreen, "Assets/Blockiverse/UI/Documents/ComfortSettingsScreen.uxml",
        1160, 808, UiToolkitPlacementProfile.Menu)]
    public sealed class ComfortSettingsScreenController : UiToolkitScreenController
    {
        static readonly int[] CaptionSteps = { 0, 50, 75, 100, 150, 200 };
        static readonly string[] Fields = { "move", "pace", "turn", "amount", "shade", "swap", "controllers",
            "height", "swing", "size", "dark", "textures", "master", "music", "voices", "world",
            "vibration", "captions", "reduce" };
        static readonly string[] Sliders = { "size", "master", "music", "voices", "world", "vibration" };
        static readonly string[] Commands = { "play", "sound", "close", "reset", "previous", "next" };

        readonly Dictionary<string, Label> names = new(), values = new();
        readonly Dictionary<string, Slider> sliders = new();
        readonly Dictionary<string, Button> buttons = new();
        readonly List<(string token, string name)> textures = new();
        VisualElement play, sound;
        Label heading, help;
        BlockiverseComfortSettings comfort;
        BlockiverseFeedbackSettings mix;
        IBlockiverseHeightReset heightReset;
        HeightRecovery recovery;
        float nextHeightRead;
        bool soundTab;
        ToggleButtonGroup tabs;
        int textureIndex;

        public override string ScreenId => MenuActions.SettingsScreen;
        public string SelectedToken => MenuController != null ? MenuController.SelectedTexture : BlockiverseTexturePackPreferences.Token;
        public int RegisteredElementCallbackCount { get; private set; }
        public void ConfigureSettings(BlockiverseComfortSettings settings) => comfort = settings;
        public void ConfigureFeedbackSettings(BlockiverseFeedbackSettings settings) => mix = settings;
        public void ConfigureHeightReset(IBlockiverseHeightReset target) => heightReset = target;

        protected override bool OnAttach(VisualElement root)
        {
            bool ok = true;
            names.Clear();
            values.Clear();
            sliders.Clear();
            buttons.Clear();
            tabs = Require<ToggleButtonGroup>(root, "bv-settings-tabs", ref ok);
            play = Require<VisualElement>(root, "bv-preferences-play", ref ok);
            sound = Require<VisualElement>(root, "bv-preferences-sound", ref ok);
            heading = Require<Label>(root, "bv-preferences", ref ok);
            help = Require<Label>(root, "bv-preferences-help", ref ok);
            foreach (string key in Fields)
            {
                names[key] = Require<Label>(root, "bv-name-" + key, ref ok);
                values[key] = Require<Label>(root, "bv-value-" + key, ref ok);
                if (System.Array.IndexOf(Sliders, key) >= 0)
                    sliders[key] = Require<Slider>(root, "bv-setting-" + key, ref ok);
                else if (key != "textures")
                    buttons[key] = Require<Button>(root, "bv-setting-" + key, ref ok);
            }
            foreach (string key in Commands)
                buttons[key] = Require<Button>(root, "bv-setting-" + key, ref ok);
            if (!ok) return false;
#if DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE
            var close = buttons["close"];
            var memories = ExtraButton(close.parent, "memories", "pref-tab");
            close.PlaceInFront(memories);
#endif
            if (BlockiverseComfortSettings.DebugOverlayAvailable)
                ExtraButton(buttons["reduce"].parent, "debug", "pref-choice");
            Localize();
            return true;
        }

        Button ExtraButton(VisualElement parent, string key, string style)
        {
            var name = "bv-setting-" + key;
            var button = parent.Q<Button>(name);
            if (button == null)
            {
                button = new Button { name = name };
                button.AddToClassList("hs-button");
                button.AddToClassList(style);
                parent.Add(button);
            }
            buttons[key] = button;
            return button;
        }

        protected override void OnRegisterCallbacks()
        {
            if (!IsBound) return;
            if (IsVisible) Open();
            foreach (var button in buttons.Values)
                if (button != null) button.RegisterCallback<ClickEvent>(OnButton);
            foreach (var field in sliders.Values)
                field?.RegisterValueChangedCallback(OnSlider);
            RegisteredElementCallbackCount = buttons.Count + sliders.Count;
            EnableSliderFeedback();
            GameTextTable.Ready += OnLocale;
        }

        protected override void OnUnregisterCallbacks()
        {
            GameTextTable.Ready -= OnLocale;
            foreach (var button in buttons.Values)
                if (button != null) button.UnregisterCallback<ClickEvent>(OnButton);
            foreach (var field in sliders.Values)
                field?.UnregisterValueChangedCallback(OnSlider);
            RegisteredElementCallbackCount = 0;
        }

        protected override void OnDetach()
        {
            tabs = null;
            names.Clear();
            values.Clear();
            sliders.Clear();
            buttons.Clear();
            textures.Clear();
            play = sound = null;
            heading = help = null;
        }

        void OnLocale(Locale _)
        {
            if (!IsBound) return;
            Localize();
            if (IsVisible) { ReadTextures(); RefreshFromSettings(); }
        }

        static string Text(string key) => UiText.Get("ui.preferences." + key);
        static string OnOff(bool enabled) => Text(enabled ? "on" : "off");
        static string Percent(int value) => UiText.Get("ui.preferences.format", ("amount", value));

        void Localize()
        {
            heading.text = Text("title");
            foreach (var pair in names) pair.Value.text = Text(pair.Key);
            foreach (string key in Commands) buttons[key].text = Text(key);
            if (buttons.TryGetValue("memories", out var tab)) tab.text = Text("memories");
        }

        protected override void OnShown()
        {
            if (IsBound) Open();
        }

        void Open()
        {
            if (comfort == null) comfort = FindRigComponent<BlockiverseComfortSettings>();
            if (mix == null) mix = FindRigComponent<BlockiverseFeedbackSettings>();
            soundTab = false;
            if (buttons.TryGetValue("memories", out var tab))
                tab.SetEnabled(MenuController != null && MenuController.CanViewNpcMemories());
            ReadTextures();
            RefreshFromSettings();
        }

        void ReadTextures()
        {
            TextureCatalog.Populate(textures);
            string requested = SelectedToken;
            textureIndex = textures.FindIndex(pair => pair.token == requested);
            // A temporary fallback must never be saved merely by visiting Settings.
        }

        void StepTexture(int direction)
        {
            if (textures.Count == 0) return;
            if (textureIndex < 0) textureIndex = direction < 0 ? textures.Count - 1 : 0;
            else textureIndex = (textureIndex + direction + textures.Count) % textures.Count;
            BlockiverseTexturePackPreferences.Token = textures[textureIndex].token;
            DispatchAction(MenuActions.TexturesSettingsSelect);
        }

        public void RequestClose() => DispatchAction(MenuActions.SettingsClose);

        IBlockiverseHeightReset HeightOwner()
        {
            var target = heightReset;
            if (target == null || target is Object unity && unity == null)
                target = MenuController != null ? MenuController.GetComponentInChildren<IBlockiverseHeightReset>(true)
                    : GetComponentInParent<IBlockiverseHeightReset>(true);
            return target;
        }

        public void ResetPlayerHeight() => HeightOwner()?.ResetHeight();

        void Update()
        {
            if (!IsBound || !IsVisible || soundTab || Time.unscaledTime < nextHeightRead) return;
            nextHeightRead = Time.unscaledTime + .25f;
            var active = HeightOwner()?.Recovery ?? HeightRecovery.None;
            if (recovery != active) RefreshHeight(active);
        }

        void RefreshHeight(HeightRecovery active)
        {
            recovery = active;
            var reset = buttons["reset"];
            reset.style.display = active == HeightRecovery.None ? DisplayStyle.None : DisplayStyle.Flex;
            reset.text = Text(active == HeightRecovery.RestoreOffset ? "restore_offset" : "reset");
            if (soundTab || textureIndex < 0) return;
            help.text = active switch
            {
                HeightRecovery.Recalibrate => Text("height_help"),
                HeightRecovery.RestoreOffset => Text("offset_help"),
                _ => Text("shade_help")
            };
        }

        void OnButton(ClickEvent evt)
        {
            if (!AcceptsInput || evt.currentTarget is not Button button || !button.enabledInHierarchy) return;
            var action = button.name.Substring("bv-setting-".Length);
            if (action == "close")
            {
                PlayUiFeedback(BlockiverseAudioCue.UiCancel);
                RequestClose();
                return;
            }
            PlayUiFeedback(BlockiverseAudioCue.UiSetting);
            switch (action)
            {
                case "play": soundTab = false; break;
                case "sound": soundTab = true; break;
#if DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE
                case "memories": DispatchAction(MenuActions.SettingsMemories); return;
#endif
                case "reset": ResetPlayerHeight(); break;
                case "previous": StepTexture(-1); break;
                case "next": StepTexture(1); break;
                case "captions":
                    if (mix != null) mix.CaptionPercent =
                        CaptionSteps[(System.Array.IndexOf(CaptionSteps, mix.CaptionPercent) + 1) % CaptionSteps.Length];
                    break;
                case "reduce": if (mix != null) mix.ReduceEffects = !mix.ReduceEffects; break;
                default: ChangePlay(action); break;
            }
            RefreshFromSettings();
        }

        void ChangePlay(string action)
        {
            var c = comfort;
            if (c == null) return;
            switch (action)
            {
                case "move":
                    c.LocomotionMode = c.LocomotionMode == BlockiverseLocomotionMode.Glide
                        ? BlockiverseLocomotionMode.Teleport : BlockiverseLocomotionMode.Glide;
                    break;
                case "pace": c.Pace = (MovePace)(((int)c.Pace + 1) % 3); break;
                case "turn": c.SmoothTurnEnabled = !c.SmoothTurnEnabled; break;
                case "amount":
                    if (c.SmoothTurnEnabled) c.SmoothAmount = (TurnAmount)(((int)c.SmoothAmount + 1) % 3);
                    else c.SnapAmount = (TurnAmount)(((int)c.SnapAmount + 1) % 3);
                    break;
                case "shade": c.Shading = (ComfortShading)(((int)c.Shading + 1) % 3); break;
                case "swap": c.SwapSticks = !c.SwapSticks; break;
                case "controllers":
                    if (!c.SingleControllerEnabled) { c.SingleControllerHand = Role.Left; c.SingleControllerEnabled = true; }
                    else if (c.SingleControllerHand == Role.Left) c.SingleControllerHand = Role.Right;
                    else c.SingleControllerEnabled = false;
                    break;
                case "height":
                    c.RealPlayerHeightEnabled = !c.RealPlayerHeightEnabled;
                    ResetPlayerHeight();
                    break;
                case "swing": c.SwingEnabled = !c.SwingEnabled; break;
                case "dark": c.DarkJournal = !c.DarkJournal; break;
                case "debug" when BlockiverseComfortSettings.DebugOverlayAvailable:
                    c.DebugOverlayEnabled = !c.DebugOverlayEnabled;
                    break;
            }
        }

        void OnSlider(ChangeEvent<float> evt)
        {
            if (!AcceptsInput || evt.currentTarget is not Slider slider) return;
            string key = slider.name.Substring("bv-setting-".Length);
            float value = Mathf.Round(evt.newValue * 100) / 100;
            if (key == "size")
            {
                if (comfort != null) comfort.UiScale = value;
            }
            else if (mix != null)
            {
                switch (key)
                {
                    case "master": mix.MasterVolume = value; break;
                    case "music": mix.MusicVolume = value; break;
                    case "voices": mix.NpcDialogueVolume = value; break;
                    case "world": mix.WorldVolume = value; break;
                    case "vibration": mix.HapticIntensity = value; break;
                }
            }
            SetSlider(key, value);
        }

        void SetSlider(string key, float value)
        {
            sliders[key].SetValueWithoutNotify(value);
            values[key].text = Percent(Mathf.RoundToInt(value * 100));
        }

        public void RefreshFromSettings()
        {
            if (!IsBound || play == null) return;
            tabs.SetValueWithoutNotify(new ToggleButtonGroupState(soundTab ? 2UL : 1UL, 2));
            play.style.display = soundTab ? DisplayStyle.None : DisplayStyle.Flex;
            sound.style.display = soundTab ? DisplayStyle.Flex : DisplayStyle.None;
            buttons["play"].EnableInClassList("hs-button--selected", !soundTab);
            buttons["sound"].EnableInClassList("hs-button--selected", soundTab);
            help.text = Text(soundTab ? "sound_help" : "shade_help");
            if (mix != null)
            {
                SetSlider("master", mix.MasterVolume);
                SetSlider("music", mix.MusicVolume);
                SetSlider("voices", mix.NpcDialogueVolume);
                SetSlider("world", mix.WorldVolume);
                SetSlider("vibration", mix.HapticIntensity);
                values["captions"].text = mix.CaptionPercent == 0 ? Text("off") : Percent(mix.CaptionPercent);
                values["reduce"].text = OnOff(mix.ReduceEffects);
            }
            values["textures"].text = textureIndex < 0 || textureIndex >= textures.Count
                ? UiText.Get("ui.preferences.missing", ("name", SelectedToken)) : textures[textureIndex].name;
            if (!soundTab && textureIndex < 0) help.text = values["textures"].text;
            var c = comfort;
            if (c == null) return;
            values["move"].text = Text(c.LocomotionMode == BlockiverseLocomotionMode.Glide ? "walk" : "teleport");
            values["pace"].text = Text(c.Pace switch { MovePace.Slow => "slow", MovePace.Fast => "fast", _ => "normal" });
            bool smooth = c.SmoothTurnEnabled;
            values["turn"].text = Text(smooth ? "smooth" : "snap");
            string step = Text((smooth ? c.SmoothAmount : c.SnapAmount) switch
            {
                TurnAmount.Small => "small", TurnAmount.Large => "large", _ => "medium"
            });
            values["amount"].text = UiText.Get(smooth ? "ui.preferences.smooth_degrees" : "ui.preferences.snap_degrees",
                ("name", step), ("amount", smooth ? c.ContinuousTurnSpeed : c.SnapTurnDegrees));
            values["shade"].text = Text(c.Shading switch
            {
                ComfortShading.Off => "off", ComfortShading.Strong => "strong", _ => "light"
            });
            values["swap"].text = OnOff(c.SwapSticks);
            buttons["swap"].SetEnabled(!c.SingleControllerEnabled);
            values["controllers"].text = Text(!c.SingleControllerEnabled ? "both" :
                c.SingleControllerHand == Role.Left ? "left" : "right");
            values["height"].text = Text(c.RealPlayerHeightEnabled ? "real" : "standard");
            RefreshHeight(HeightOwner()?.Recovery ?? HeightRecovery.None);
            values["swing"].text = OnOff(c.SwingEnabled);
            SetSlider("size", c.UiScale);
            values["dark"].text = OnOff(c.DarkJournal);
            if (BlockiverseComfortSettings.DebugOverlayAvailable)
                buttons["debug"].text = UiText.Get("ui.aim.pair", ("name", Text("debug")),
                    ("detail", OnOff(c.DebugOverlayEnabled)));
        }
    }
}
