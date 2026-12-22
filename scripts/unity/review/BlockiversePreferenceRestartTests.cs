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
                Assert.That(PlayerPrefs.HasKey("Blockiverse.Settings.WorldVolume"), Is.False);
                PlayerPrefs.SetString(proof, token);
                BlockiversePlayerStorage.SetInt(BlockiverseMenuController.MovementChosenPrefKey, 1);
            }
            else
            {
                Assert.That(PlayerPrefs.GetString(proof), Is.EqualTo(token));
                Assert.That(PlayerPrefs.GetFloat("Blockiverse.Settings.WorldVolume", -1), Is.EqualTo(.75f));
            }

            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Object.FindAnyObjectByType<BlockiverseMenuController>();
            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
            menu.DispatchAction(MenuActions.TitleSettings);
            yield return null;
            var page = Object.FindAnyObjectByType<ComfortSettingsScreenController>(FindObjectsInactive.Include);
            Assert.That(page.IsVisible && page.AcceptsInput, Is.True);
            void Click(string id)
            {
                var button = page.Root.Q<Button>("bv-setting-" + id);
                using var click = ClickEvent.GetPooled();
                click.target = button;
                button.SendEvent(click);
            }
            if (write) Click("dark");
            yield return null;
            Assert.That(Object.FindAnyObjectByType<BlockiverseComfortSettings>().DarkJournal, Is.True);
            Click("sound");
            yield return null;
            var world = page.Root.Q<Slider>("bv-setting-world");
            var voices = page.Root.Q<Slider>("bv-setting-voices");
            var music = page.Root.Q<Slider>("bv-setting-music");
            if (write)
            {
                var profile = Object.FindAnyObjectByType<BlockiverseSettingsPersistence>();
                Click("reduce");
                world.value = 1f;
                voices.value = .5f;
                music.value = .75f;
                yield return null;
                profile.SendMessage("OnApplicationPause", true);
                Assert.That(PlayerPrefs.GetFloat("Blockiverse.Settings.MusicVolume"), Is.EqualTo(.75f));
                world.value = .75f;
                voices.value = .25f;
                music.value = .5f;
                yield return null;
                profile.SendMessage("OnApplicationPause", true);
            }
            var settings = Object.FindAnyObjectByType<BlockiverseFeedbackSettings>();
            Assert.That(settings.ReduceEffects, Is.True);
            Assert.That(settings.WorldVolume, Is.EqualTo(.75f));
            Assert.That(settings.NpcDialogueVolume, Is.EqualTo(.25f));
            Assert.That(settings.MusicVolume, Is.EqualTo(.5f));
            Assert.That(world.value, Is.EqualTo(settings.WorldVolume));
            Assert.That(voices.value, Is.EqualTo(settings.NpcDialogueVolume));
            Assert.That(music.value, Is.EqualTo(settings.MusicVolume));
            Assert.That(PlayerPrefs.GetFloat("Blockiverse.Settings.WorldVolume"), Is.EqualTo(.75f));
            Debug.Log($"[Preference restart] {pass} confirmed Dark, Reduce effects, World 75%, Voices 25%, Music 50%.");
        }
    }
}
#endif
