#if UNITY_EDITOR_WIN
using System;
using System.Collections;
using System.IO;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.UI;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    // Opt-in only. Use a disposable copy with its own Windows Editor PlayerPrefs
    // namespace and data directory. Never load the player's normal profile.
    public sealed class BlockiversePreferenceRestartTests
    {
        [UnityTest]
        public IEnumerator ProductionSettingsSurviveASeparateEditorProcess()
        {
            string token = Environment.GetEnvironmentVariable("BLOCKIVERSE_TEST_PROFILE_ID");
            Assert.That(Guid.TryParseExact(token, "N", out Guid id) && id != Guid.Empty, Is.True);
            string pass = Environment.GetEnvironmentVariable("BLOCKIVERSE_TEST_PROFILE_PASS");
            Assert.That(pass is "Write" or "Read", Is.True);
            bool write = pass == "Write";
            Assert.That(Application.isBatchMode, Is.True);
            Assert.That(Application.companyName, Is.EqualTo("Blockiverse Test"));
            Assert.That(Application.productName, Is.EqualTo("Preferences-" + token));
            var directory = new DirectoryInfo(Application.persistentDataPath);
            Assert.That(directory.Name, Is.EqualTo(Application.productName));
            Assert.That(directory.Parent?.Name, Is.EqualTo(Application.companyName));
            Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));

            // Exercise the shipping PlayerPrefs implementation only in this private profile.
            BlockiversePlayerStorage.EndTestRun();
            const string proof = "Blockiverse.Test.Profile";
            if (write)
            {
                Assert.That(PlayerPrefs.HasKey(proof), Is.False);
                Assert.That(PlayerPrefs.HasKey("Blockiverse.Settings.WeatherVolume"), Is.False);
                PlayerPrefs.SetString(proof, token);
                BlockiversePlayerStorage.SetInt(BlockiverseMenuController.ControllerMappingPopupSeenPrefKey, 1);
                BlockiversePlayerStorage.SetInt(BlockiverseMenuController.ComfortScreenSeenPrefKey, 1);
            }
            else
            {
                Assert.That(PlayerPrefs.GetString(proof), Is.EqualTo(token));
                Assert.That(PlayerPrefs.GetFloat("Blockiverse.Settings.WeatherVolume", -1), Is.EqualTo(.75f));
            }

            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Object.FindAnyObjectByType<BlockiverseMenuController>();
            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
            menu.DispatchAction(MenuActions.TitleSettings);
            yield return null;
            menu.DispatchAction(MenuActions.SettingsOpenComfort);
            yield return null;
            var comfort = Object.FindAnyObjectByType<ComfortSettingsScreenController>(FindObjectsInactive.Include);
            Assert.That(comfort.IsVisible && comfort.AcceptsInput, Is.True);
            var dark = comfort.Root.Q<JournalChoice>("bv-comfort-dark-journal");
            if (write)
                dark.value = true;
            yield return null;
            Assert.That(dark.value, Is.True);
            Assert.That(Object.FindAnyObjectByType<BlockiverseComfortSettings>().DarkJournal, Is.True);
            menu.DispatchAction(MenuActions.ComfortSettingsClose);
            yield return null;
            menu.DispatchAction(MenuActions.SettingsOpenAudio);
            yield return null;
            var page = Object.FindAnyObjectByType<AudioSettingsScreenController>(FindObjectsInactive.Include);
            Assert.That(page.IsVisible && page.AcceptsInput, Is.True);
            var classic = page.Root.Q<Toggle>("bv-audio-classic-block-sounds");
            var weather = page.Root.Q<Slider>("bv-audio-weather-volume");
            var ambience = page.Root.Q<Slider>("bv-audio-ambience-volume");
            var music = page.Root.Q<Slider>("bv-audio-music-volume");
            if (write)
            {
                var profile = Object.FindAnyObjectByType<BlockiverseSettingsPersistence>();
                classic.value = true;
                weather.value = 1f;
                ambience.value = .5f;
                music.value = .75f;
                yield return null;
                profile.SendMessage("OnApplicationPause", true);
                Assert.That(PlayerPrefs.GetFloat("Blockiverse.Settings.MusicVolume"), Is.EqualTo(.75f));
                weather.value = .75f;
                ambience.value = .25f;
                music.value = .5f;
                yield return null;
                profile.SendMessage("OnApplicationPause", true);
            }

            var settings = Object.FindAnyObjectByType<BlockiverseFeedbackSettings>();
            Assert.That(settings.ClassicBlockSoundsEnabled && classic.value, Is.True);
            Assert.That(settings.WeatherVolume, Is.EqualTo(.75f));
            Assert.That(settings.AmbienceVolume, Is.EqualTo(.25f));
            Assert.That(settings.MusicVolume, Is.EqualTo(.5f));
            Assert.That(weather.value, Is.EqualTo(settings.WeatherVolume));
            Assert.That(ambience.value, Is.EqualTo(settings.AmbienceVolume));
            Assert.That(music.value, Is.EqualTo(settings.MusicVolume));
            Assert.That(PlayerPrefs.GetFloat("Blockiverse.Settings.WeatherVolume"), Is.EqualTo(.75f));
            Debug.Log($"[Preference restart] {pass} confirmed Dark, Classic, weather 75%, ambience 25%, music 50%.");
        }
    }
}
#endif
