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
        const int VignettePrefsVersion = 3;

        readonly List<GameObject> objectsToDestroy = new();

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
            Assert.That(CreateProfile().GetComponent<BlockiverseComfortSettings>().MiningMethod,
                Is.EqualTo(SurvivalMiningMethod.Swing));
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
            Assert.That(profile.GetComponent<BlockiverseComfortSettings>().ContinuousMoveSpeed, Is.EqualTo(2.6f));
            Assert.That(profile.GetComponent<BlockiverseFeedbackSettings>().MuteAll, Is.True);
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
            BlockiversePlayerStorage.SetInt(KeyPrefix + "VignettePrefsVersion", VignettePrefsVersion);
            foreach (string key in new[] { "MoveSpeed", "SwimSpeedFactor", "ContinuousTurnSpeed", "SnapTurnDegrees",
                         "UiScale", "VignetteStrength", "MasterVolume", "MusicVolume", "AmbienceVolume", "HapticIntensity" })
                BlockiversePlayerStorage.SetFloat(KeyPrefix + key, invalid);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "WeatherVolume", 0.625f);

            var settings = CreateSettingsWithPersistence();
            Assert.That(settings.ContinuousMoveSpeed, Is.EqualTo(1.8f));
            Assert.That(settings.SwimSpeedFactor, Is.EqualTo(0.55f));
            Assert.That(settings.ContinuousTurnSpeed, Is.EqualTo(60f));
            Assert.That(settings.SnapTurnDegrees, Is.EqualTo(45f));
            Assert.That(settings.UiScale, Is.EqualTo(1f));
            Assert.That(settings.VignetteStrength, Is.EqualTo(0.3f));

            var (feedback, _) = CreateFeedbackWithPersistence();
            Assert.That(feedback.ResolveVolume(BlockiverseAudioCategory.Weather), Is.EqualTo(0.625f));
            Assert.That(feedback.MusicVolume, Is.EqualTo(0.2f));
            Assert.That(feedback.AmbienceVolume, Is.EqualTo(0.3f));
            Assert.That(feedback.HapticIntensity, Is.EqualTo(1f));
        }

        [Test]
        public void StaleVignettePrefsResetToOpenStartupView()
        {
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "MoveSpeed", 2.4f);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "VignetteEnabled", 1);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "VignetteStrength", 1.0f);

            BlockiverseComfortSettings settings = CreateSettingsWithPersistence();

            Assert.That(settings.ContinuousMoveSpeed, Is.EqualTo(2.4f).Within(0.001f));
            Assert.That(settings.VignetteEnabled, Is.True);
            Assert.That(settings.VignetteStrength, Is.EqualTo(0.3f).Within(0.001f));
            Assert.That(settings.VignetteAperture, Is.EqualTo(0.88f).Within(0.001f));
            Assert.That(BlockiversePlayerStorage.HasKey(KeyPrefix + "VignetteEnabled"), Is.False);
            Assert.That(BlockiversePlayerStorage.HasKey(KeyPrefix + "VignetteStrength"), Is.False);
            Assert.That(BlockiversePlayerStorage.GetInt(KeyPrefix + "VignettePrefsVersion", 0), Is.EqualTo(VignettePrefsVersion));
        }

        [Test]
        public void CurrentVignettePrefsRemainLoadableAfterMigration()
        {
            BlockiversePlayerStorage.SetInt(KeyPrefix + "VignettePrefsVersion", VignettePrefsVersion);
            BlockiversePlayerStorage.SetInt(KeyPrefix + "VignetteEnabled", 1);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "VignetteStrength", 0.5f);

            BlockiverseComfortSettings settings = CreateSettingsWithPersistence();

            Assert.That(settings.VignetteEnabled, Is.True);
            Assert.That(settings.VignetteStrength, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(settings.VignetteAperture, Is.EqualTo(0.8f).Within(0.001f));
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
            Assert.That(restored.ActiveControllerHand, Is.EqualTo(BlockiverseControllerRole.Left));
            restored.SingleControllerEnabled = false;
            Assert.That(restored.ActiveControllerHand, Is.EqualTo(BlockiverseControllerRole.Right));

            BlockiversePlayerStorage.SetInt(KeyPrefix + "SingleControllerHand", 191);
            Assert.That(CreateSettingsWithPersistence().SingleControllerHand, Is.EqualTo(BlockiverseControllerRole.Right));
        }

        [Test]
        public void ChangingThreeMixSlidersTogetherSurvivesPauseAndReload()
        {
            // These two mixes produced the same value in the old 31-based settings hash.
            var (feedback, persistence) = CreateFeedbackWithPersistence();
            feedback.WeatherVolume = 1f;
            feedback.AmbienceVolume = 0.5f;
            feedback.MusicVolume = 0.75f;
            Invoke(persistence, "SaveIfChanged");

            feedback.WeatherVolume = 0.75f;
            feedback.AmbienceVolume = 0.25f;
            feedback.MusicVolume = 0.5f;
            Invoke(persistence, "OnApplicationPause", true);

            var (reloaded, _) = CreateFeedbackWithPersistence();
            Assert.That(reloaded.WeatherVolume, Is.EqualTo(0.75f));
            Assert.That(reloaded.AmbienceVolume, Is.EqualTo(0.25f));
            Assert.That(reloaded.MusicVolume, Is.EqualTo(0.5f));
        }

        [TestCase(.6f, .5f, .3f, .2f)]
        [TestCase(.6f, .13f, .3f, .13f)]
        [TestCase(.73f, .5f, .73f, .2f)]
        [TestCase(0f, 0f, 0f, 0f)]
        public void QuieterBackgroundDefaultsPreserveIndividualMixChoices(
            float oldAmbience, float oldMusic, float ambience, float music)
        {
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "AmbienceVolume", oldAmbience);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "MusicVolume", oldMusic);
            BlockiversePlayerStorage.SetFloat(KeyPrefix + "NpcDialogueVolume", .89f);
            var (mix, persistence) = CreateFeedbackWithPersistence();
            Assert.That(mix.AmbienceVolume, Is.EqualTo(ambience));
            Assert.That(mix.MusicVolume, Is.EqualTo(music));
            Assert.That(mix.NpcDialogueVolume, Is.EqualTo(.89f));
            mix.AmbienceVolume = .6f;
            mix.MusicVolume = .5f;
            Invoke(persistence, "SaveIfChanged");
            var (restored, _) = CreateFeedbackWithPersistence();
            Assert.That(restored.AmbienceVolume, Is.EqualTo(.6f));
            Assert.That(restored.MusicVolume, Is.EqualTo(.5f));
        }

        [TestCase(0f)]
        [TestCase(0.37f)]
        public void AmbienceSurvivesARestartWithoutChangingWeather(float savedVolume)
        {
            var (feedback, persistence) = CreateFeedbackWithPersistence();
            Assert.That(feedback.AmbienceVolume, Is.EqualTo(0.3f));
            float weather = feedback.WeatherVolume;
            feedback.AmbienceVolume = savedVolume;
            Invoke(persistence, "SaveIfChanged");
            var (restored, _) = CreateFeedbackWithPersistence();
            Assert.That(restored.AmbienceVolume, Is.EqualTo(savedVolume).Within(0.0001f));
            Assert.That(restored.WeatherVolume, Is.EqualTo(weather));
        }

        [Test]
        public void ClassicBlockSoundsSurvivesARestart()
        {
            // Persisting a new setting takes three edits — load, save, and the
            // change-detection hash. Miss the hash and the value reads back fine in
            // the same session but never actually reaches PlayerPrefs, so this
            // asserts the write, not just the read.
            (BlockiverseFeedbackSettings feedback, BlockiverseSettingsPersistence persistence) =
                CreateFeedbackWithPersistence();
            Assert.That(feedback.ClassicBlockSoundsEnabled, Is.False, "should default off");

            feedback.ClassicBlockSoundsEnabled = true;
            Invoke(persistence, "SaveIfChanged");

            Assert.That(BlockiversePlayerStorage.GetInt(KeyPrefix + "ClassicBlockSounds", 0), Is.EqualTo(1),
                "enabling the setting should reach PlayerPrefs");

            // A fresh component pair stands in for the next launch.
            (BlockiverseFeedbackSettings reloaded, _) = CreateFeedbackWithPersistence();
            Assert.That(reloaded.ClassicBlockSoundsEnabled, Is.True);
        }

        (BlockiverseFeedbackSettings, BlockiverseSettingsPersistence) CreateFeedbackWithPersistence()
        {
            GameObject target = new("Feedback Settings Persistence");
            objectsToDestroy.Add(target);

            BlockiverseFeedbackSettings feedback = target.AddComponent<BlockiverseFeedbackSettings>();
            BlockiverseSettingsPersistence persistence = target.AddComponent<BlockiverseSettingsPersistence>();
            Invoke(persistence, "Start");
            return (feedback, persistence);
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
