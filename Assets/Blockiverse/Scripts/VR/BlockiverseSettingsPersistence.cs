using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using UnityEngine;

namespace Blockiverse.VR
{
    // Read before the first-run choice and never overwrite a profile on a pause
    // before startup. Retired preferences are left intact for previous builds.
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class BlockiverseSettingsPersistence : MonoBehaviour, IPlayerSettingsWriter
    {
        const string KeyPrefix = "Blockiverse.Settings.";
        public const string DominantHandPrefsKey = KeyPrefix + "DominantHand";
        public const string SwapSticksPrefsKey = KeyPrefix + "SwapSticks";
        public const int PrefsVersion = 4;
        const string VersionKey = KeyPrefix + "PrefsVersion";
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

        static int Read(string name, int fallback) => BlockiversePlayerStorage.GetInt(KeyPrefix + name, fallback);
        static float Number(string name, float fallback) => BlockiversePlayerStorage.GetFloat(KeyPrefix + name, fallback);
        static bool Flag(string name, bool fallback) => Read(name, fallback ? 1 : 0) == 1;

        void LoadSettings()
        {
            bool migrate = BlockiversePlayerStorage.GetInt(VersionKey) < PrefsVersion;
            if (comfortSettings != null)
            {
                var c = comfortSettings;
                c.LocomotionMode = (BlockiverseLocomotionMode)Read("LocomotionMode", (int)c.LocomotionMode);
                c.SingleControllerHand = (BlockiverseControllerRole)Read("SingleControllerHand", (int)c.SingleControllerHand);
                c.SingleControllerEnabled = Flag("SingleController", c.SingleControllerEnabled);
                c.RealPlayerHeightEnabled = Flag("RealPlayerHeight", c.RealPlayerHeightEnabled);
                c.SmoothTurnEnabled = Flag("SmoothTurn", c.SmoothTurnEnabled);
                c.DarkJournal = Flag("DarkJournal", c.DarkJournal);
                c.UiScale = Number("UiScale", c.UiScale);
                if (BlockiverseComfortSettings.DebugOverlayAvailable)
                    c.DebugOverlayEnabled = Flag("DebugOverlayEnabled", c.DebugOverlayEnabled);
                if (migrate)
                {
                    if (BlockiversePlayerStorage.HasKey(DominantHandPrefsKey))
                        c.SwapSticks = Read("DominantHand", -1) == (int)BlockiverseControllerRole.Left;
                    c.SwingEnabled = Read("MiningMethod", 0) != 1;
                    var move = Number("MoveSpeed", c.ContinuousMoveSpeed);
                    c.Pace = move < 1.6f ? MovePace.Slow : move > 2.1f ? MovePace.Fast : MovePace.Normal;
                    var snap = Number("SnapTurnDegrees", c.SnapTurnDegrees);
                    var smooth = Number("ContinuousTurnSpeed", c.ContinuousTurnSpeed);
                    c.SnapAmount = snap < 37.5f ? TurnAmount.Small : snap > 67.5f ? TurnAmount.Large : TurnAmount.Medium;
                    c.SmoothAmount = smooth < 52.5f ? TurnAmount.Small : smooth > 90f ? TurnAmount.Large : TurnAmount.Medium;
                    c.Shading = !Flag("VignetteEnabled", true) ? ComfortShading.Off :
                        Number("VignetteStrength", .3f) <= .4f ? ComfortShading.Light : ComfortShading.Strong;
                }
                c.SwapSticks = Flag("SwapSticks", c.SwapSticks);
                c.SwingEnabled = Flag("SwingEnabled", c.SwingEnabled);
                c.Pace = (MovePace)Read("MovePace", (int)c.Pace);
                c.SnapAmount = (TurnAmount)Read("SnapAmount", (int)c.SnapAmount);
                c.SmoothAmount = (TurnAmount)Read("SmoothAmount", (int)c.SmoothAmount);
                c.Shading = (ComfortShading)Read("Shading", (int)c.Shading);
            }

            if (feedbackSettings != null)
            {
                var f = feedbackSettings;
                f.MasterVolume = Number("MasterVolume", f.MasterVolume);
                f.NpcDialogueVolume = Number("NpcDialogueVolume", f.NpcDialogueVolume);
                f.MusicVolume = Number("MusicVolume", f.MusicVolume);
                f.HapticIntensity = Number("HapticIntensity", f.HapticIntensity);
                if (migrate)
                {
                    if (Read("AudioMixVersion", 0) < 1 && f.MusicVolume == .5f)
                        f.MusicVolume = BlockiverseFeedbackSettings.DefaultMusicVolume;
                    if (Flag("MuteAll", false)) f.MasterVolume = 0f;
                    if (!Flag("HapticsEnabled", true)) f.HapticIntensity = 0f;
                    f.WorldVolume = Number("EffectsVolume", f.WorldVolume);
                    f.ReduceEffects = Flag("ReducedFlash", false) || Flag("ReducedParticles", false);
                    f.CaptionPercent = Flag("NpcCaptionBubbles", true) ? 100 : 0;
                }
                f.WorldVolume = Number("WorldVolume", f.WorldVolume);
                f.ReduceEffects = Flag("ReduceEffects", f.ReduceEffects);
                f.CaptionPercent = Read("CaptionPercent", f.CaptionPercent);
            }

            loaded = true;
            // Only the complete player rig may mark a migration as finished. A
            // partial preview (or a missing component) must not skip the other half.
            if (migrate && comfortSettings != null && feedbackSettings != null &&
                (BlockiversePlayerStorage.HasKey(KeyPrefix + "LocomotionMode") ||
                 BlockiversePlayerStorage.HasKey(KeyPrefix + "MasterVolume"))) SaveIfChanged();
            else Capture(saved);
        }

        public void CommitSettings()
        {
            if (!loaded) return;
            saved.Ints.Clear();
            SaveIfChanged();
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
            if (comfortSettings != null && feedbackSettings != null)
                target.Ints.Add((VersionKey, PrefsVersion));
            if (comfortSettings != null)
            {
                target.Ints.Add((KeyPrefix + "LocomotionMode", (int)comfortSettings.LocomotionMode));
                target.Ints.Add((SwapSticksPrefsKey, comfortSettings.SwapSticks ? 1 : 0));
                target.Ints.Add((KeyPrefix + "SingleController", comfortSettings.SingleControllerEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "SingleControllerHand", (int)comfortSettings.SingleControllerHand));
                target.Ints.Add((KeyPrefix + "SwingEnabled", comfortSettings.SwingEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "RealPlayerHeight", comfortSettings.RealPlayerHeightEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "MovePace", (int)comfortSettings.Pace));
                target.Ints.Add((KeyPrefix + "SmoothTurn", comfortSettings.SmoothTurnEnabled ? 1 : 0));
                target.Ints.Add((KeyPrefix + "SmoothAmount", (int)comfortSettings.SmoothAmount));
                target.Ints.Add((KeyPrefix + "SnapAmount", (int)comfortSettings.SnapAmount));
                target.Ints.Add((KeyPrefix + "DarkJournal", comfortSettings.DarkJournal ? 1 : 0));
                target.Floats.Add((KeyPrefix + "UiScale", comfortSettings.UiScale));
                target.Ints.Add((KeyPrefix + "Shading", (int)comfortSettings.Shading));
                if (BlockiverseComfortSettings.DebugOverlayAvailable)
                    target.Ints.Add((KeyPrefix + "DebugOverlayEnabled", comfortSettings.DebugOverlayEnabled ? 1 : 0));
            }

            if (feedbackSettings != null)
            {
                target.Floats.Add((KeyPrefix + "MasterVolume", feedbackSettings.MasterVolume));
                target.Floats.Add((KeyPrefix + "WorldVolume", feedbackSettings.WorldVolume));
                target.Floats.Add((KeyPrefix + "NpcDialogueVolume", feedbackSettings.NpcDialogueVolume));
                target.Floats.Add((KeyPrefix + "MusicVolume", feedbackSettings.MusicVolume));
                target.Ints.Add((KeyPrefix + "CaptionPercent", feedbackSettings.CaptionPercent));
                target.Floats.Add((KeyPrefix + "HapticIntensity", feedbackSettings.HapticIntensity));
                target.Ints.Add((KeyPrefix + "ReduceEffects", feedbackSettings.ReduceEffects ? 1 : 0));
            }
        }
    }
}
