using System.Collections.Generic;
using System.Reflection;
using Blockiverse.Gameplay;
using Blockiverse.VR;
using Blockiverse.Core;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseSettingsPersistenceEditModeTests
    {
        const string KeyPrefix = "Blockiverse.Settings.";

        readonly List<GameObject> objectsToDestroy = new();

        sealed class Preference : IControllerHandPreference
        {
            public int Reads;
            public BlockiverseControllerRole? Hand;
            public BlockiverseControllerRole? Read()
            {
                ++Reads;
                return Hand;
            }
        }

        [TestCase(BlockiverseControllerRole.Left, true)]
        [TestCase(BlockiverseControllerRole.Right, false)]
        [TestCase(null, true)]
        public void FirstRunHandHintOnlySeedsTheLayoutOnce(BlockiverseControllerRole? hand, bool expected)
        {
            var root = new GameObject("First run");
            objectsToDestroy.Add(root);
            root.SetActive(false);
            var settings = root.AddComponent<BlockiverseComfortSettings>();
            settings.SwapSticks = hand != BlockiverseControllerRole.Left;
            var resolver = root.AddComponent<BlockiverseDominantHandResolver>();
            var preference = new Preference { Hand = hand };
            Assert.That(resolver.ApplySystemDominantHandIfUnset(preference), Is.EqualTo(hand.HasValue));
            Assert.That(settings.SwapSticks, Is.EqualTo(expected));
            settings.SwapSticks = !expected;
            Assert.That(resolver.ApplySystemDominantHandIfUnset(preference), Is.False);
            Assert.That(settings.SwapSticks, Is.EqualTo(!expected));
            Assert.That(preference.Reads, Is.EqualTo(1));
        }

        [TestCase(BlockiverseSettingsPersistence.SwapSticksPrefsKey)]
        [TestCase(BlockiverseSettingsPersistence.DominantHandPrefsKey)]
        public void ExistingStickChoiceSkipsThePlatform(string key)
        {
            BlockiversePlayerStorage.SetInt(key, 1);
            var root = new GameObject("Saved preferences");
            objectsToDestroy.Add(root);
            root.SetActive(false);
            root.AddComponent<BlockiverseComfortSettings>();
            var resolver = root.AddComponent<BlockiverseDominantHandResolver>();
            var preference = new Preference { Hand = BlockiverseControllerRole.Left };
            Assert.That(resolver.ApplySystemDominantHandIfUnset(preference), Is.False);
            Assert.That(preference.Reads, Is.Zero);
            Assert.That(Blockiverse.MetaPlatform.MetaControllerHandPreference.Instance.Read(), Is.Null,
                "The Editor is not a Quest device and must stay offline.");
        }

        [SetUp]
        public void SetUp()
        {
            ClearPrefs();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
                if (target != null)
                    Object.DestroyImmediate(target);

            objectsToDestroy.Clear();
            ClearPrefs();
        }

        [TestCase(0)]
        [TestCase(99)]
        public void SurvivalMiningDefaultsToSwing(int saved)
        {
            if (saved != 0)
                BlockiversePlayerStorage.SetInt(KeyPrefix + "MiningMethod", saved);
            Assert.That(CreateProfile().GetComponent<BlockiverseComfortSettings>().SwingEnabled, Is.True);
        }

        [Test]
        public void LegacyPanelPreferencesArePreservedAndNeverApplied()
        {
            BlockiversePlayerStorage.SetInt(KeyPrefix + "Hud.Clock.Placed", 1);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "Hud.Clock.X", -110.5f);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "ViewAnchorEnabled", 1);
            var profile = CreateProfile();
            profile.GetComponent<BlockiverseComfortSettings>().UiScale = .85f;
            Invoke(profile, "SaveIfChanged");
            Assert.That(CreateProfile().GetComponent<BlockiverseComfortSettings>().UiScale, Is.EqualTo(.85f));
            Assert.That(BlockiversePlayerStorage.GetInt(KeyPrefix + "Hud.Clock.Placed"), Is.EqualTo(1));
            Assert.That(BlockiversePlayerStorage.GetFloat(KeyPrefix + "Hud.Clock.X"), Is.EqualTo(-110.5f));
            Assert.That(BlockiversePlayerStorage.GetInt(KeyPrefix + "ViewAnchorEnabled"), Is.EqualTo(1));
            Assert.That(typeof(BlockiverseComfortSettings).GetProperty("HudLayout"), Is.Null);
            Assert.That(typeof(BlockiverseComfortSettings).GetProperty("ViewAnchorEnabled"), Is.Null);
        }

        static IEnumerable<TestCaseData> Preferences()
        {
            foreach (var type in new[] { typeof(BlockiverseComfortSettings), typeof(BlockiverseFeedbackSettings) })
            {
                foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (property.CanRead && property.CanWrite)
                        yield return new TestCaseData(type, property.Name);
                }
            }
        }

        [TestCaseSource(nameof(Preferences))]
        public void ChangingOnlyThisPreferenceSurvivesRestart(System.Type type, string name)
        {
            var profile = CreateProfile();
            var settings = profile.GetComponent(type);
            var property = type.GetProperty(name);
            object initial = property.GetValue(settings);
            object changed;
            if (initial is bool flag)
                changed = !flag;
            else if (initial is float number)
                changed = number > 1 ? number + 1f : number == 0.75f ? 0.8f : 0.75f;
            else if (initial is int) changed = 150;
            else
            {
                var options = System.Enum.GetValues(property.PropertyType);
                changed = options.GetValue(initial.Equals(options.GetValue(0)) ? 1 : 0);
            }

            try
            {
                property.SetValue(settings, changed);
                object expected = property.GetValue(settings);
                Assert.That(expected, Is.Not.EqualTo(initial), name);
                Invoke(profile, "SaveIfChanged");
                var next = CreateProfile();
                Assert.That(property.GetValue(next.GetComponent(type)), Is.EqualTo(expected), name);
            }
            finally
            {
                property.SetValue(settings, initial);
                Invoke(profile, "SaveIfChanged");
            }
        }

        [Test]
        public void PauseBeforeStartupCannotReplaceAnExistingProfileWithPrefabDefaults()
        {
            var profile = CreateProfile(start: false);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "MoveSpeed", 2.6f);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "MuteAll", 1);
            Invoke(profile, "OnApplicationPause", true);
            Invoke(profile, "Start");
            Assert.That(profile.GetComponent<BlockiverseComfortSettings>().ContinuousMoveSpeed, Is.EqualTo(2.4f));
            Assert.That(profile.GetComponent<BlockiverseFeedbackSettings>().MasterVolume, Is.Zero);
            Assert.That(BlockiversePlayerStorage.GetFloat(KeyPrefix + "MoveSpeed"), Is.EqualTo(2.6f));
        }

        BlockiverseSettingsPersistence CreateProfile(bool start = true)
        {
            GameObject target = new("Settings profile");
            objectsToDestroy.Add(target);
            target.AddComponent<BlockiverseComfortSettings>();
            target.AddComponent<BlockiverseFeedbackSettings>();
            var persistence = target.AddComponent<BlockiverseSettingsPersistence>();
            // Boot's serialized references exist before the first pause callback.
            Invoke(persistence, start ? "Start" : "ResolveReferences");
            return persistence;
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void InvalidStoredFloatsUseConfiguredComfortAndFeedbackDefaults(float invalid)
        {
            foreach (string key in new[] { "MoveSpeed", "SwimSpeedFactor", "ContinuousTurnSpeed", "SnapTurnDegrees",
                         "UiScale", "VignetteStrength", "MasterVolume", "MusicVolume", "AmbienceVolume", "HapticIntensity" })
                BlockiversePlayerStorage.SetFloat(KeyPrefix + key, invalid);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "EffectsVolume", .625f);

            var profile = CreateProfile();
            var settings = profile.GetComponent<BlockiverseComfortSettings>();
            Assert.That(settings.ContinuousMoveSpeed, Is.EqualTo(1.8f));
            Assert.That(settings.ContinuousTurnSpeed, Is.EqualTo(60f));
            Assert.That(settings.SnapTurnDegrees, Is.EqualTo(45f));
            Assert.That(settings.UiScale, Is.EqualTo(1f));
            Assert.That(settings.Shading, Is.EqualTo(ComfortShading.Light));

            var feedback = profile.GetComponent<BlockiverseFeedbackSettings>();
            Assert.That(feedback.ResolveVolume(BlockiverseAudioCategory.Weather), Is.EqualTo(0.625f));
            Assert.That(feedback.MusicVolume, Is.EqualTo(0.2f));
            Assert.That(feedback.WorldVolume, Is.EqualTo(.625f));
            Assert.That(feedback.HapticIntensity, Is.EqualTo(1f));
        }

        [TestCase(.5f, MovePace.Slow, 30f, 45f, TurnAmount.Small)]
        [TestCase(1.599f, MovePace.Slow, 37.4f, 52f, TurnAmount.Small)]
        [TestCase(1.6f, MovePace.Normal, 37.5f, 52.5f, TurnAmount.Medium)]
        [TestCase(2.1f, MovePace.Normal, 60f, 90f, TurnAmount.Medium)]
        [TestCase(2.11f, MovePace.Fast, 68f, 91f, TurnAmount.Large)]
        public void ContinuousPreferencesMigrateOnceWithoutReplacingOriginals(
            float speed, MovePace pace, float snap, float turn, TurnAmount amount)
        {
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "MoveSpeed", speed);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "ContinuousTurnSpeed", turn);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "SnapTurnDegrees", snap);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "LocomotionMode", (int)BlockiverseLocomotionMode.Glide);
            var c = CreateProfile().GetComponent<BlockiverseComfortSettings>();
            Assert.That(c.LocomotionMode, Is.EqualTo(BlockiverseLocomotionMode.Glide));
            Assert.That(c.Pace, Is.EqualTo(pace));
            Assert.That(c.SnapAmount, Is.EqualTo(amount));
            Assert.That(c.SmoothAmount, Is.EqualTo(amount));
            Assert.That(BlockiversePlayerStorage.GetInt(KeyPrefix + "PrefsVersion"), Is.EqualTo(4));
            Assert.That(BlockiversePlayerStorage.GetFloat(KeyPrefix + "MoveSpeed"), Is.EqualTo(speed));
            Assert.That(BlockiversePlayerStorage.GetFloat(KeyPrefix + "SnapTurnDegrees"), Is.EqualTo(snap));
            Assert.That(BlockiversePlayerStorage.GetFloat(KeyPrefix + "ContinuousTurnSpeed"), Is.EqualTo(turn));
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "MoveSpeed", speed == .5f ? 4f : .5f);
            Assert.That(CreateProfile().GetComponent<BlockiverseComfortSettings>().Pace, Is.EqualTo(pace));
        }

        [TestCase(0, 1f, ComfortShading.Off)]
        [TestCase(1, .4f, ComfortShading.Light)]
        [TestCase(1, .401f, ComfortShading.Strong)]
        public void ShadingIsMigratedButOldKeysRemain(int enabled, float strength, ComfortShading result)
        {
            BlockiversePlayerStorage.SetInt(KeyPrefix + "VignetteEnabled", enabled);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "VignetteStrength", strength);
            var profile = CreateProfile();
            Assert.That(profile.GetComponent<BlockiverseComfortSettings>().Shading, Is.EqualTo(result));
            profile.CommitSettings();
            Assert.That(BlockiversePlayerStorage.GetFloat(KeyPrefix + "VignetteStrength"), Is.EqualTo(strength));
            Assert.That(BlockiversePlayerStorage.GetInt(KeyPrefix + "VignetteEnabled"), Is.EqualTo(enabled));
        }

        [Test]
        public void SingleControllerModeAndHandArePersistedIndependentlyOfDominance()
        {
            BlockiverseComfortSettings settings = CreateSettingsWithPersistence();
            Assert.That(settings.SingleControllerEnabled, Is.False);
            settings.SingleControllerEnabled = true;
            Invoke(settings.GetComponent<BlockiverseSettingsPersistence>(), "SaveIfChanged");
            Assert.That(BlockiversePlayerStorage.GetInt(KeyPrefix + "SingleController"), Is.EqualTo(1));
            settings.SingleControllerHand = BlockiverseControllerRole.Left;
            Invoke(settings.GetComponent<BlockiverseSettingsPersistence>(), "SaveIfChanged");

            var restored = CreateSettingsWithPersistence();
            Assert.That(restored.SingleControllerEnabled, Is.True);
            Assert.That(restored.SingleControllerHand, Is.EqualTo(BlockiverseControllerRole.Left));
            restored.SingleControllerEnabled = false;
            Assert.That(restored.SwapSticks, Is.False);

            BlockiversePlayerStorage.SetInt(KeyPrefix + "SingleControllerHand", 191);
            Assert.That(CreateSettingsWithPersistence().SingleControllerHand, Is.EqualTo(BlockiverseControllerRole.Right));
        }

        [TestCase(BlockiverseControllerRole.Left, true, 1, false)]
        [TestCase(BlockiverseControllerRole.Right, false, 0, true)]
        public void HandAndMiningChoicesMigrateIndependently(
            BlockiverseControllerRole hand, bool swap, int method, bool swings)
        {
            BlockiversePlayerStorage.SetInt(KeyPrefix + "DominantHand", (int)hand);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "MiningMethod", method);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "ToggleToMine", 1);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "SurvivalPointer", 0);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "PlaceModifierToggle", 1);
            var profile = CreateProfile();
            var c = profile.GetComponent<BlockiverseComfortSettings>();
            Assert.That(c.SwapSticks, Is.EqualTo(swap));
            Assert.That(c.SwingEnabled, Is.EqualTo(swings));
            c.SwapSticks = !swap;
            c.SwingEnabled = !swings;
            Invoke(profile, "OnApplicationPause", true);
            var after = CreateProfile().GetComponent<BlockiverseComfortSettings>();
            Assert.That(after.SwapSticks, Is.EqualTo(!swap));
            Assert.That(after.SwingEnabled, Is.EqualTo(!swings));
            Assert.That(BlockiversePlayerStorage.GetInt(KeyPrefix + "DominantHand"), Is.EqualTo((int)hand));
            Assert.That(BlockiversePlayerStorage.GetInt(KeyPrefix + "MiningMethod"), Is.EqualTo(method));
            Assert.That(BlockiversePlayerStorage.GetInt(KeyPrefix + "ToggleToMine"), Is.EqualTo(1));
            Assert.That(BlockiversePlayerStorage.GetInt(KeyPrefix + "SurvivalPointer", -1), Is.Zero);
        }

        [TestCase(1, 0, 1, 0, 0, .4f)]
        [TestCase(0, 1, 0, 1, 100, .2f)]
        public void EarlierMixPreservesMuteVibrationCaptionAndReducedEffectsChoices(
            int flash, int particles, int mute, int enabled, int captions, float effects)
        {
            BlockiversePlayerStorage.SetInt(KeyPrefix + "HapticsEnabled", enabled);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "HapticIntensity", .75f);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "EffectsVolume", effects);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "WeatherVolume", .33f);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "ReducedFlash", flash);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "ReducedParticles", particles);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "MuteAll", mute);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "MasterVolume", .87f);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "NpcCaptionBubbles", enabled);
            var f = CreateProfile().GetComponent<BlockiverseFeedbackSettings>();
            Assert.That(f.WorldVolume, Is.EqualTo(effects));
            Assert.That(f.CaptionPercent, Is.EqualTo(captions));
            Assert.That(f.ReduceEffects, Is.True);
            Assert.That(f.MasterVolume, Is.EqualTo(mute == 1 ? 0 : .87f));
            Assert.That(f.HapticIntensity, Is.EqualTo(enabled == 0 ? 0 : .75f));
            Assert.That(BlockiversePlayerStorage.GetFloat(KeyPrefix + "WeatherVolume"), Is.EqualTo(.33f));
            f.WorldVolume = .91f;
            f.MusicVolume = .72f;
            f.NpcDialogueVolume = .62f;
            f.MasterVolume = .57f;
            Invoke(f.GetComponent<BlockiverseSettingsPersistence>(), "OnApplicationPause", true);
            var after = CreateProfile().GetComponent<BlockiverseFeedbackSettings>();
            Assert.That(after.MasterVolume, Is.EqualTo(.57f));
            Assert.That(after.WorldVolume, Is.EqualTo(.91f));
            Assert.That(after.MusicVolume, Is.EqualTo(.72f));
            Assert.That(after.NpcDialogueVolume, Is.EqualTo(.62f));
            Assert.That(BlockiversePlayerStorage.GetFloat(KeyPrefix + "EffectsVolume"), Is.EqualTo(effects));
        }

        [TestCase(0, .5f, .2f)]
        [TestCase(1, .5f, .5f)]
        [TestCase(0, .51f, .51f)]
        public void HistoricalMusicDefaultStillMigratesOnlyOnce(int version, float value, float expected)
        {
            BlockiversePlayerStorage.SetInt(KeyPrefix + "AudioMixVersion", version);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "MusicVolume", value);
            var settings = CreateProfile();
            Assert.That(settings.GetComponent<BlockiverseFeedbackSettings>().MusicVolume, Is.EqualTo(expected));
            settings.CommitSettings();
            Assert.That(CreateProfile().GetComponent<BlockiverseFeedbackSettings>().MusicVolume, Is.EqualTo(expected));
        }

        static void Invoke(BlockiverseSettingsPersistence persistence, string methodName, params object[] arguments)
        {
            MethodInfo method = typeof(BlockiverseSettingsPersistence)
                .GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(method, Is.Not.Null, $"{methodName} should exist");
            method.Invoke(persistence, arguments);
        }

        BlockiverseComfortSettings CreateSettingsWithPersistence()
        {
            GameObject target = new("Settings Persistence");
            objectsToDestroy.Add(target);

            BlockiverseComfortSettings settings = target.AddComponent<BlockiverseComfortSettings>();
            BlockiverseSettingsPersistence persistence = target.AddComponent<BlockiverseSettingsPersistence>();
            MethodInfo startMethod = typeof(BlockiverseSettingsPersistence)
                .GetMethod("Start", BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.That(startMethod, Is.Not.Null);
            startMethod.Invoke(persistence, null);
            return settings;
        }

        static void ClearPrefs()
        {
            foreach (var key in new[] { "PrefsVersion", "LocomotionMode", "MovePace", "SmoothTurn", "SmoothAmount",
                "SnapAmount", "Shading", "SwapSticks", "SwingEnabled", "RealPlayerHeight", "DarkJournal",
                "DebugOverlayEnabled", "WorldVolume", "EffectsVolume", "ReduceEffects", "ReducedParticles",
                "ReducedFlash", "CaptionPercent", "NpcCaptionBubbles", "HapticsEnabled", "ViewAnchorEnabled" })
                BlockiversePlayerStorage.DeleteKey(KeyPrefix + key);
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "MiningMethod");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "ToggleToMine");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "MoveSpeed");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "SwimSpeedFactor");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "ContinuousTurnSpeed");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "SnapTurnDegrees");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "UiScale");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "MasterVolume");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "WeatherVolume");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "MusicVolume");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "HapticIntensity");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "VignetteEnabled");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "VignetteStrength");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "VignettePrefsVersion");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "ClassicBlockSounds");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "AmbienceVolume");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "AudioMixVersion");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "NpcDialogueVolume");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "SingleController");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "SingleControllerHand");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "DominantHand");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "MuteAll");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "SnapTurnAround");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "PlaceModifierToggle");
            BlockiversePlayerStorage.DeleteKey(KeyPrefix + "SurvivalPointer");
            foreach (HudPanel panel in System.Enum.GetValues(typeof(HudPanel)))
                foreach (string field in new[] { "Placed", "X", "Y", "Z", "Qx", "Qy", "Qz", "Qw" })
                    BlockiversePlayerStorage.DeleteKey(KeyPrefix + "Hud." + panel + "." + field);
            BlockiversePlayerStorage.Save();
        }
    }
}
