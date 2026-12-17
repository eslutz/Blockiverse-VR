using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using UnityEngine;

namespace Blockiverse.VR
{
    // Persists the player-facing comfort and feedback settings across launches via PlayerPrefs:
    // loads them over the components' serialized defaults on startup, then writes back whenever a
    // value changes (debounced to a slow poll) and on pause/quit. Without this every option in
    // the comfort menu silently reset each session.
    // Load before the menu's Start. The first-run screen reads every field when
    // it opens and writes them back together on the first control change.
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class BlockiverseSettingsPersistence : MonoBehaviour
    {
        const string KeyPrefix = "Blockiverse.Settings.";
        public const string DominantHandPrefsKey = KeyPrefix + "DominantHand";
        const int VignettePrefsVersion = 3;
        const int AudioMixVersion = 1;
        const float PollIntervalSeconds = 5.0f;

        [SerializeField] BlockiverseComfortSettings comfortSettings;
        [SerializeField] BlockiverseFeedbackSettings feedbackSettings;

        float nextPollTime;
        Snapshot saved = new();
        Snapshot sample = new();
        bool loaded;

        void Start()
        {
            ResolveReferences();
            LoadSettings();
        }

        void Update()
        {
            if (!loaded || Time.unscaledTime < nextPollTime)
                return;

            nextPollTime = Time.unscaledTime + PollIntervalSeconds;
            SaveIfChanged();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused)
                SaveIfChanged();
        }

        void OnApplicationQuit()
        {
            SaveIfChanged();
        }

        void ResolveReferences()
        {
            if (comfortSettings == null)
                comfortSettings = GetComponent<BlockiverseComfortSettings>() ??
                    FindAnyObjectByType<BlockiverseComfortSettings>(FindObjectsInactive.Include);

            if (feedbackSettings == null)
                feedbackSettings = GetComponent<BlockiverseFeedbackSettings>() ??
                    FindAnyObjectByType<BlockiverseFeedbackSettings>(FindObjectsInactive.Include);
        }

        void LoadSettings()
        {
            if (comfortSettings != null)
            {
                comfortSettings.LocomotionMode = (BlockiverseLocomotionMode)BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "LocomotionMode", (int)comfortSettings.LocomotionMode);
                // A stale or corrupt pref can hold an int outside the enum; fall back to Glide
                // rather than letting an undefined value degrade the rig to Teleport behavior.
                if (!System.Enum.IsDefined(typeof(BlockiverseLocomotionMode), comfortSettings.LocomotionMode))
                    comfortSettings.LocomotionMode = BlockiverseLocomotionMode.Glide;
                comfortSettings.GlideStyle = (GlideStyle)BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "GlideStyle", (int)comfortSettings.GlideStyle);
                // A stale or corrupt pref can hold an int outside the enum; fall back to Smooth
                // rather than letting an undefined value select an unsupported glide profile.
                if (!System.Enum.IsDefined(typeof(GlideStyle), comfortSettings.GlideStyle))
                    comfortSettings.GlideStyle = GlideStyle.Smooth;
                comfortSettings.DominantHand = (BlockiverseControllerRole)BlockiversePlayerStorage.GetInt(
                    DominantHandPrefsKey, (int)comfortSettings.DominantHand);
                if (!System.Enum.IsDefined(typeof(BlockiverseControllerRole), comfortSettings.DominantHand))
                    comfortSettings.DominantHand = BlockiverseControllerRole.Right;
                comfortSettings.SingleControllerEnabled = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "SingleController", comfortSettings.SingleControllerEnabled ? 1 : 0) == 1;
                comfortSettings.SingleControllerHand = (BlockiverseControllerRole)BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "SingleControllerHand", (int)comfortSettings.SingleControllerHand);
                comfortSettings.MiningMethod = BlockiversePlayerStorage.GetInt(KeyPrefix + "MiningMethod", 0) == 1
                    ? SurvivalMiningMethod.Trigger : SurvivalMiningMethod.Swing;
                LoadHud(comfortSettings.HudLayout);
                comfortSettings.SurvivalPointerEnabled = BlockiversePlayerStorage.GetInt(KeyPrefix + "SurvivalPointer", 0) != 0;
                comfortSettings.ToggleToMineEnabled = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "ToggleToMine", comfortSettings.ToggleToMineEnabled ? 1 : 0) != 0;
                comfortSettings.RealPlayerHeightEnabled = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "RealPlayerHeight", comfortSettings.RealPlayerHeightEnabled ? 1 : 0) != 0;
                comfortSettings.SprintToggleEnabled = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "SprintToggle", comfortSettings.SprintToggleEnabled ? 1 : 0) != 0;
                comfortSettings.PlaceModifierToggleEnabled = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "PlaceModifierToggle", comfortSettings.PlaceModifierToggleEnabled ? 1 : 0) != 0;
                comfortSettings.CrouchToggleEnabled = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "CrouchToggle", comfortSettings.CrouchToggleEnabled ? 1 : 0) != 0;
                comfortSettings.SwimPassiveSinkEnabled = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "SwimPassiveSink", comfortSettings.SwimPassiveSinkEnabled ? 1 : 0) != 0;
                comfortSettings.SwimSpeedFactor = BlockiversePlayerStorage.GetFloat(
                    KeyPrefix + "SwimSpeedFactor", comfortSettings.SwimSpeedFactor);
                comfortSettings.SwimVignetteBoost = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "SwimVignetteBoost", comfortSettings.SwimVignetteBoost ? 1 : 0) != 0;
                comfortSettings.SwimClimbOutEnabled = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "SwimClimbOutEnabled", comfortSettings.SwimClimbOutEnabled ? 1 : 0) != 0;
                comfortSettings.ContinuousMoveSpeed = BlockiversePlayerStorage.GetFloat(
                    KeyPrefix + "MoveSpeed", comfortSettings.ContinuousMoveSpeed);
                comfortSettings.SmoothTurnEnabled = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "SmoothTurn", comfortSettings.SmoothTurnEnabled ? 1 : 0) != 0;
                comfortSettings.SnapTurnAroundEnabled = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "SnapTurnAround", comfortSettings.SnapTurnAroundEnabled ? 1 : 0) != 0;
                comfortSettings.ContinuousTurnSpeed = BlockiversePlayerStorage.GetFloat(
                    KeyPrefix + "ContinuousTurnSpeed", comfortSettings.ContinuousTurnSpeed);
                comfortSettings.SnapTurnDegrees = BlockiversePlayerStorage.GetFloat(
                    KeyPrefix + "SnapTurnDegrees", comfortSettings.SnapTurnDegrees);
                comfortSettings.DarkJournal = BlockiversePlayerStorage.GetInt(
                    KeyPrefix + "DarkJournal", comfortSettings.DarkJournal ? 1 : 0) == 1;
                comfortSettings.UiScale = BlockiversePlayerStorage.GetFloat(
                    KeyPrefix + "UiScale", comfortSettings.UiScale);

                if (HasCurrentVignettePrefs())
                {
                    comfortSettings.VignetteEnabled = BlockiversePlayerStorage.GetInt(
                        KeyPrefix + "VignetteEnabled", comfortSettings.VignetteEnabled ? 1 : 0) != 0;
                    comfortSettings.ViewAnchorEnabled = BlockiversePlayerStorage.GetInt(
                        KeyPrefix + "ViewAnchorEnabled", comfortSettings.ViewAnchorEnabled ? 1 : 0) != 0;
                    comfortSettings.DebugOverlayEnabled = BlockiversePlayerStorage.GetInt(
                        KeyPrefix + "DebugOverlayEnabled", comfortSettings.DebugOverlayEnabled ? 1 : 0) != 0;
                    comfortSettings.VignetteStrength = BlockiversePlayerStorage.GetFloat(
                        KeyPrefix + "VignetteStrength", comfortSettings.VignetteStrength);
                }
                else
                {
                    ApplyComfortFirstVignetteDefaults();
                }
            }

            if (feedbackSettings != null)
            {
                feedbackSettings.MasterVolume = BlockiversePlayerStorage.GetFloat(KeyPrefix + "MasterVolume", feedbackSettings.MasterVolume);
                feedbackSettings.EffectsVolume = BlockiversePlayerStorage.GetFloat(KeyPrefix + "EffectsVolume", feedbackSettings.EffectsVolume);
                feedbackSettings.UiVolume = BlockiversePlayerStorage.GetFloat(KeyPrefix + "UiVolume", feedbackSettings.UiVolume);
                feedbackSettings.WeatherVolume = BlockiversePlayerStorage.GetFloat(KeyPrefix + "WeatherVolume", feedbackSettings.WeatherVolume);
                // An unrelated setting change also saved the old untouched sliders. Update
                // only those exact defaults. Future saves can explicitly choose them again.
                bool earlierMix = BlockiversePlayerStorage.GetInt(KeyPrefix + "AudioMixVersion", 0) < AudioMixVersion;
                float ambience = BlockiversePlayerStorage.GetFloat(KeyPrefix + "AmbienceVolume", feedbackSettings.AmbienceVolume);
                float music = BlockiversePlayerStorage.GetFloat(KeyPrefix + "MusicVolume", feedbackSettings.MusicVolume);
                feedbackSettings.AmbienceVolume = earlierMix && ambience == 0.6f
                    ? BlockiverseFeedbackSettings.DefaultAmbienceVolume : ambience;
                feedbackSettings.MusicVolume = earlierMix && music == 0.5f
                    ? BlockiverseFeedbackSettings.DefaultMusicVolume : music;
                feedbackSettings.CreatureVolume = BlockiversePlayerStorage.GetFloat(KeyPrefix + "CreatureVolume", feedbackSettings.CreatureVolume);
                feedbackSettings.NpcDialogueVolume = BlockiversePlayerStorage.GetFloat(KeyPrefix + "NpcDialogueVolume", feedbackSettings.NpcDialogueVolume);
                feedbackSettings.MuteAll = BlockiversePlayerStorage.GetInt(KeyPrefix + "MuteAll", feedbackSettings.MuteAll ? 1 : 0) != 0;
                feedbackSettings.NpcCaptionBubbles = BlockiversePlayerStorage.GetInt(KeyPrefix + "NpcCaptionBubbles", feedbackSettings.NpcCaptionBubbles ? 1 : 0) != 0;
                feedbackSettings.HapticsEnabled = BlockiversePlayerStorage.GetInt(KeyPrefix + "HapticsEnabled", feedbackSettings.HapticsEnabled ? 1 : 0) != 0;
                feedbackSettings.HapticIntensity = BlockiversePlayerStorage.GetFloat(KeyPrefix + "HapticIntensity", feedbackSettings.HapticIntensity);
                feedbackSettings.ReducedFlash = BlockiversePlayerStorage.GetInt(KeyPrefix + "ReducedFlash", feedbackSettings.ReducedFlash ? 1 : 0) != 0;
                feedbackSettings.ReducedParticles = BlockiversePlayerStorage.GetInt(KeyPrefix + "ReducedParticles", feedbackSettings.ReducedParticles ? 1 : 0) != 0;
                feedbackSettings.ClassicBlockSoundsEnabled = BlockiversePlayerStorage.GetInt(KeyPrefix + "ClassicBlockSounds", feedbackSettings.ClassicBlockSoundsEnabled ? 1 : 0) != 0;
            }

            Capture(saved);
            loaded = true;
        }

        // Cache keys once so polling never allocates per-panel strings.
        static readonly string[,] HudKeys = MakeHudKeys();

        static string[,] MakeHudKeys()
        {
            var fields = new[] { "Placed", "X", "Y", "Z", "Qx", "Qy", "Qz", "Qw" };
            var keys = new string[HudLayout.PanelCount + 1, fields.Length];
            for (int i = 1; i <= HudLayout.PanelCount; i++)
            for (int k = 0; k < fields.Length; k++)
                keys[i, k] = KeyPrefix + "Hud." + (HudPanel)i + "." + fields[k];
            return keys;
        }

        static void LoadHud(HudLayout layout)
        {
            float Value(int i, int k) => BlockiversePlayerStorage.GetFloat(HudKeys[i, k]);
            for (int i = 1; i <= HudLayout.PanelCount; i++)
                layout[(HudPanel)i] = BlockiversePlayerStorage.GetInt(HudKeys[i, 0]) == 1
                    ? new Pose(new Vector3(Value(i, 1), Value(i, 2), Value(i, 3)),
                        new Quaternion(Value(i, 4), Value(i, 5), Value(i, 6), Value(i, 7)))
                    : null;
        }

        static void CaptureHud(HudLayout layout, Snapshot target)
        {
            for (int i = 1; i <= HudLayout.PanelCount; i++)
            {
                Pose? stored = layout[(HudPanel)i];
                target.Ints.Add((HudKeys[i, 0], stored.HasValue ? 1 : 0));
                if (stored is not Pose pose) continue;
                for (int k = 0; k < 3; k++)
                    target.Floats.Add((HudKeys[i, 1 + k], pose.position[k]));
                for (int k = 0; k < 4; k++)
                    target.Floats.Add((HudKeys[i, 4 + k], pose.rotation[k]));
            }
        }

        void SaveIfChanged()
        {
            // A pause during startup can precede LoadSettings. Never write unsampled prefab values.
            if (!loaded)
                return;

            Capture(sample);
            if (sample.Matches(saved))
                return;

            foreach (var pair in sample.Ints)
                BlockiversePlayerStorage.SetInt(pair.Key, pair.Value);
            foreach (var pair in sample.Floats)
                BlockiversePlayerStorage.SetFloat(pair.Key, pair.Value);
            BlockiversePlayerStorage.Save();
            (saved, sample) = (sample, saved);
        }

        // One mapping for change detection and writing. Compare exact values because two
        // different combinations of audio sliders can have the same aggregate hash.
        sealed class Snapshot
        {
            public readonly List<(string Key, int Value)> Ints = new();
            public readonly List<(string Key, float Value)> Floats = new();

            public bool Matches(Snapshot other) =>
                SameValues(Ints, other.Ints) && SameValues(Floats, other.Floats);

            static bool SameValues<T>(List<T> a, List<T> b) where T : IEquatable<T>
            {
                if (a.Count != b.Count)
                    return false;

                for (int i = 0; i < a.Count; i++)
                    if (!a[i].Equals(b[i]))
                        return false;

                return true;
            }
        }

        void Capture(Snapshot target)
        {
            target.Ints.Clear();
            target.Floats.Clear();
            if (comfortSettings != null)
            {
                target.Ints.Add((KeyPrefix + "LocomotionMode", (int)comfortSettings.LocomotionMode));
                target.Ints.Add((KeyPrefix + "GlideStyle", (int)comfortSettings.GlideStyle));
                target.Ints.Add((DominantHandPrefsKey, (int)comfortSettings.DominantHand));
                target.Ints.Add((KeyPrefix + "SingleController", comfortSettings.SingleControllerEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "SingleControllerHand", (int)comfortSettings.SingleControllerHand));
                target.Ints.Add((KeyPrefix + "MiningMethod", (int)comfortSettings.MiningMethod));
                CaptureHud(comfortSettings.HudLayout, target);
                target.Ints.Add((KeyPrefix + "SurvivalPointer", comfortSettings.SurvivalPointerEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "ToggleToMine", comfortSettings.ToggleToMineEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "RealPlayerHeight", comfortSettings.RealPlayerHeightEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "SprintToggle", comfortSettings.SprintToggleEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "PlaceModifierToggle", comfortSettings.PlaceModifierToggleEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "CrouchToggle", comfortSettings.CrouchToggleEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "SwimPassiveSink", comfortSettings.SwimPassiveSinkEnabled ? 1 : 0));
                target.Floats.Add((KeyPrefix + "SwimSpeedFactor", comfortSettings.SwimSpeedFactor));
                target.Ints.Add((KeyPrefix + "SwimVignetteBoost", comfortSettings.SwimVignetteBoost ? 1 : 0));
                target.Ints.Add((KeyPrefix + "SwimClimbOutEnabled", comfortSettings.SwimClimbOutEnabled ? 1 : 0));
                target.Floats.Add((KeyPrefix + "MoveSpeed", comfortSettings.ContinuousMoveSpeed));
                target.Ints.Add((KeyPrefix + "SmoothTurn", comfortSettings.SmoothTurnEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "SnapTurnAround", comfortSettings.SnapTurnAroundEnabled ? 1 : 0));
                target.Floats.Add((KeyPrefix + "ContinuousTurnSpeed", comfortSettings.ContinuousTurnSpeed));
                target.Floats.Add((KeyPrefix + "SnapTurnDegrees", comfortSettings.SnapTurnDegrees));
                target.Ints.Add((KeyPrefix + "DarkJournal", comfortSettings.DarkJournal ? 1 : 0));
                target.Floats.Add((KeyPrefix + "UiScale", comfortSettings.UiScale));
                target.Ints.Add((KeyPrefix + "VignetteEnabled", comfortSettings.VignetteEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "ViewAnchorEnabled", comfortSettings.ViewAnchorEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "DebugOverlayEnabled", comfortSettings.DebugOverlayEnabled ? 1 : 0));
                target.Floats.Add((KeyPrefix + "VignetteStrength", comfortSettings.VignetteStrength));
                target.Ints.Add((KeyPrefix + "VignettePrefsVersion", VignettePrefsVersion));
            }

            if (feedbackSettings != null)
            {
                target.Ints.Add((KeyPrefix + "AudioMixVersion", AudioMixVersion));
                target.Floats.Add((KeyPrefix + "MasterVolume", feedbackSettings.MasterVolume));
                target.Floats.Add((KeyPrefix + "EffectsVolume", feedbackSettings.EffectsVolume));
                target.Floats.Add((KeyPrefix + "UiVolume", feedbackSettings.UiVolume));
                target.Floats.Add((KeyPrefix + "WeatherVolume", feedbackSettings.WeatherVolume));
                target.Floats.Add((KeyPrefix + "AmbienceVolume", feedbackSettings.AmbienceVolume));
                target.Floats.Add((KeyPrefix + "CreatureVolume", feedbackSettings.CreatureVolume));
                target.Floats.Add((KeyPrefix + "NpcDialogueVolume", feedbackSettings.NpcDialogueVolume));
                target.Floats.Add((KeyPrefix + "MusicVolume", feedbackSettings.MusicVolume));
                target.Ints.Add((KeyPrefix + "MuteAll", feedbackSettings.MuteAll ? 1 : 0));
                target.Ints.Add((KeyPrefix + "NpcCaptionBubbles", feedbackSettings.NpcCaptionBubbles ? 1 : 0));
                target.Ints.Add((KeyPrefix + "HapticsEnabled", feedbackSettings.HapticsEnabled ? 1 : 0));
                target.Floats.Add((KeyPrefix + "HapticIntensity", feedbackSettings.HapticIntensity));
                target.Ints.Add((KeyPrefix + "ReducedFlash", feedbackSettings.ReducedFlash ? 1 : 0));
                target.Ints.Add((KeyPrefix + "ReducedParticles", feedbackSettings.ReducedParticles ? 1 : 0));
                target.Ints.Add((KeyPrefix + "ClassicBlockSounds", feedbackSettings.ClassicBlockSoundsEnabled ? 1 : 0));
            }
        }

        static bool HasCurrentVignettePrefs()
        {
            return BlockiversePlayerStorage.GetInt(KeyPrefix + "VignettePrefsVersion", 0) >= VignettePrefsVersion;
        }

        // Installs predating the current VignettePrefsVersion re-default to the comfort-first
        // posture: vignette ON at a low strength. The motion tunneling vignette only renders during
        // locomotion, so this stays out of the way of a static title/menu while cutting nausea for
        // players who never visit the comfort menu. Writing the version key stops this re-running.
        void ApplyComfortFirstVignetteDefaults()
        {
            comfortSettings.VignetteEnabled = true;
            comfortSettings.VignetteStrength = 0.3f;
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "VignetteEnabled");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "VignetteStrength");
            BlockiversePlayerStorage.SetInt(KeyPrefix + "VignettePrefsVersion", VignettePrefsVersion);
            BlockiversePlayerStorage.Save();
        }
    }
}
