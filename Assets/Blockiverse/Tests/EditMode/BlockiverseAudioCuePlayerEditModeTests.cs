using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using TMPro;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseAudioCuePlayerEditModeTests
    {
        readonly List<GameObject> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
            {
                if (target != null)
                    Object.DestroyImmediate(target);
            }

            objectsToDestroy.Clear();
        }

        [TestCase(BlockiverseAudioCue.UiSetting, "ui_setting")]
        [TestCase(BlockiverseAudioCue.UiPage, "ui_page")]
        [TestCase(BlockiverseAudioCue.UiSlot, "ui_slot")]
        [TestCase(BlockiverseAudioCue.UiSwap, "ui_swap")]
        [TestCase(BlockiverseAudioCue.UiPin, "ui_pin")]
        [TestCase(BlockiverseAudioCue.UiUnpin, "ui_unpin")]
        public void JournalActionsUseTheirOwnClipAndRespectUiVolume(BlockiverseAudioCue cue, string name)
        {
            Assert.That(BlockiverseAudioCuePlayer.GetCategory(cue), Is.EqualTo(BlockiverseAudioCategory.Ui));
            var player = CreateCuePlayer();
            var settings = player.gameObject.AddComponent<BlockiverseFeedbackSettings>();
            player.ConfigureFeedbackSettings(settings);
            var played = new List<string>();
            player.ConfigureClip(cue, CreateClip(name));
            player.CuePlayed += (_, clip) => played.Add(clip.name);
            settings.UiVolume = 0f;
            player.PlayCue(cue);
            Assert.That(played, Is.Empty);
            settings.UiVolume = 1f;
            player.PlayCue(cue);
            Assert.That(played, Is.EqualTo(new[] { name }));
        }

        [Test]
        public void SwimStrokesShareOneRotationAcrossTheSurfaceAndSkipMutedAttempts()
        {
            const BlockiverseAudioCue stroke = BlockiverseAudioCue.SwimStroke;
            var player = CreateCuePlayer();
            var settings = player.gameObject.AddComponent<BlockiverseFeedbackSettings>();
            player.ConfigureFeedbackSettings(settings);
            settings.WeatherVolume = 0f;
            var played = new List<string>();
            player.CuePlayed += (_, clip) => played.Add(clip.name);
            player.ConfigureSwimStrokeClips(CreateClip("one"), null, CreateClip("two"), CreateClip("three"));

            Assert.That(player.HasClipForCue(stroke), Is.True);
            player.PlaySwimStroke(false);
            settings.EffectsVolume = 0f;
            player.PlaySwimStroke(true);
            settings.EffectsVolume = 1f;
            player.PlaySwimStroke(true);
            player.PlayCue(stroke);
            player.PlaySwimStroke(false);
            Assert.That(played, Is.EqualTo(new[] { "one", "two", "three", "one" }));

            player.ConfigureClip(stroke, CreateClip("single"));
            player.PlaySwimStroke(true);
            player.PlaySwimStroke(false);
            Assert.That(played, Is.EqualTo(new[] { "one", "two", "three", "one", "single", "single" }));
            player.ConfigureClip(stroke, null);
            Assert.That(player.HasClipForCue(stroke), Is.False);
        }

        [Test]
        public void DryAndSnowWindUseTheirOwnBusesAndNativePitch()
        {
            var player = CreateCuePlayer();
            var settings = player.gameObject.AddComponent<BlockiverseFeedbackSettings>();
            player.ConfigureFeedbackSettings(settings);
            var breeze = CreateClip("wind_loop");
            var snow = CreateClip("snow_wind_loop");
            player.ConfigureClip(BlockiverseAudioCue.WindLoop, breeze);
            player.ConfigureClip(BlockiverseAudioCue.SnowWindLoop, snow);
            settings.AmbienceVolume = 1f;
            settings.WeatherVolume = 0f;
            Assert.That(player.StartLoop(BlockiverseAudioCue.WindLoop), Is.True);
            Assert.That(player.StartLoop(BlockiverseAudioCue.SnowWindLoop), Is.False);
            var source = System.Array.Find(player.GetComponentsInChildren<AudioSource>(), s => s.clip == breeze);
            Assert.That(source.pitch, Is.EqualTo(1f));
            player.StopLoop(BlockiverseAudioCue.WindLoop);
            settings.AmbienceVolume = 0f;
            settings.WeatherVolume = 1f;
            Assert.That(player.StartLoop(BlockiverseAudioCue.WindLoop), Is.False);
            Assert.That(player.StartLoop(BlockiverseAudioCue.SnowWindLoop), Is.True);
        }

        [Test]
        public void FootstepCueAlternatesBetweenConfiguredClips()
        {
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            AudioClip first = CreateClip("footstep_01");
            AudioClip second = CreateClip("footstep_02");
            var playedClips = new List<string>();

            player.ConfigureFootstepClips(first, second);
            player.CuePlayed += (_, clip) => playedClips.Add(clip.name);

            player.PlayCue(BlockiverseAudioCue.Footstep);
            player.PlayCue(BlockiverseAudioCue.Footstep);
            player.PlayCue(BlockiverseAudioCue.Footstep);

            Assert.That(playedClips, Is.EqualTo(new[] { "footstep_01", "footstep_02", "footstep_01" }));
        }

        [Test]
        public void InventoryAndCraftingCuesResolveConfiguredClips()
        {
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            var playedCues = new List<BlockiverseAudioCue>();

            player.ConfigureClip(BlockiverseAudioCue.InventoryOpen, CreateClip("inventory_open"));
            player.ConfigureClip(BlockiverseAudioCue.InventoryClose, CreateClip("inventory_close"));
            player.ConfigureClip(BlockiverseAudioCue.CraftSuccess, CreateClip("craft_success"));
            player.ConfigureClip(BlockiverseAudioCue.CraftFail, CreateClip("craft_fail"));
            player.CuePlayed += (cue, _) => playedCues.Add(cue);

            player.PlayCue(BlockiverseAudioCue.InventoryOpen);
            player.PlayCue(BlockiverseAudioCue.InventoryClose);
            player.PlayCue(BlockiverseAudioCue.CraftSuccess);
            player.PlayCue(BlockiverseAudioCue.CraftFail);

            Assert.That(playedCues, Is.EqualTo(new[]
            {
                BlockiverseAudioCue.InventoryOpen,
                BlockiverseAudioCue.InventoryClose,
                BlockiverseAudioCue.CraftSuccess,
                BlockiverseAudioCue.CraftFail
            }));
        }

        [Test]
        public void Phase13CuesResolveConfiguredClipsAndCategories()
        {
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            var playedCues = new List<BlockiverseAudioCue>();

            foreach (BlockiverseAudioCue cue in System.Enum.GetValues(typeof(BlockiverseAudioCue)))
            {
                if (cue == BlockiverseAudioCue.Footstep)
                    player.ConfigureFootstepClips(CreateClip("footstep_01"), CreateClip("footstep_02"));
                else
                    player.ConfigureClip(cue, CreateClip(cue.ToString()));
            }

            player.CuePlayed += (cue, _) => playedCues.Add(cue);

            player.PlayCue(BlockiverseAudioCue.ToolHitSoft);
            player.PlayCue(BlockiverseAudioCue.ToolHitStone);
            player.PlayCue(BlockiverseAudioCue.PickupItem);
            player.PlayCue(BlockiverseAudioCue.ContainerOpen);
            player.PlayCue(BlockiverseAudioCue.TorchIgnite);
            player.PlayCue(BlockiverseAudioCue.RainLightLoop);
            player.PlayCueAt(BlockiverseAudioCue.BlockBreak, Vector3.one);

            Assert.That(playedCues, Is.EqualTo(new[]
            {
                BlockiverseAudioCue.ToolHitSoft,
                BlockiverseAudioCue.ToolHitStone,
                BlockiverseAudioCue.PickupItem,
                BlockiverseAudioCue.ContainerOpen,
                BlockiverseAudioCue.TorchIgnite,
                BlockiverseAudioCue.RainLightLoop,
                BlockiverseAudioCue.BlockBreak
            }));
            Assert.That(BlockiverseAudioCuePlayer.GetCategory(BlockiverseAudioCue.UiConfirm), Is.EqualTo(BlockiverseAudioCategory.Ui));
            Assert.That(BlockiverseAudioCuePlayer.GetCategory(BlockiverseAudioCue.RainLightLoop), Is.EqualTo(BlockiverseAudioCategory.Weather));
            Assert.That(BlockiverseAudioCuePlayer.GetCategory(BlockiverseAudioCue.BlockBreak), Is.EqualTo(BlockiverseAudioCategory.Effects));
        }

        [Test]
        public void BlockFeedbackCuesUseStoneCueForHardBlocksAndSoftCueForOrganicBlocks()
        {
            BlockRegistry registry = BlockRegistry.Default;

            Assert.That(
                BlockiverseBlockFeedbackCues.ToolHitForBlock(registry, BlockRegistry.Graystone),
                Is.EqualTo(BlockiverseAudioCue.ToolHitStone));
            Assert.That(
                BlockiverseBlockFeedbackCues.ToolHitForBlock(registry, BlockRegistry.EmbercoalSeam),
                Is.EqualTo(BlockiverseAudioCue.ToolHitStone));
            Assert.That(
                BlockiverseBlockFeedbackCues.ToolHitForBlock(registry, BlockRegistry.BranchwoodLog),
                Is.EqualTo(BlockiverseAudioCue.ToolHitSoft));
        }

        [Test]
        public void LoopCuesUsePersistentSourcesUntilStopped()
        {
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            AudioClip loopClip = CreateClip("rain_light_loop");
            var playedCues = new List<BlockiverseAudioCue>();

            player.ConfigureClip(BlockiverseAudioCue.RainLightLoop, loopClip);
            player.CuePlayed += (cue, _) => playedCues.Add(cue);

            bool started = player.StartLoop(BlockiverseAudioCue.RainLightLoop);
            bool duplicateStart = player.StartLoop(BlockiverseAudioCue.RainLightLoop);

            Assert.That(started, Is.True);
            Assert.That(duplicateStart, Is.False);
            Assert.That(player.ActiveLoopCount, Is.EqualTo(1));
            Assert.That(player.IsLoopActive(BlockiverseAudioCue.RainLightLoop), Is.True);
            Assert.That(BlockiverseAudioCuePlayer.IsLoopCue(BlockiverseAudioCue.RainLightLoop), Is.True);
            Assert.That(BlockiverseAudioCuePlayer.IsLoopCue(BlockiverseAudioCue.ThunderNear), Is.False);
            Assert.That(playedCues, Is.EqualTo(new[] { BlockiverseAudioCue.RainLightLoop }));

            player.StopLoop(BlockiverseAudioCue.RainLightLoop);

            Assert.That(player.ActiveLoopCount, Is.Zero);
            Assert.That(player.IsLoopActive(BlockiverseAudioCue.RainLightLoop), Is.False);
        }

        [Test]
        public void FeedbackSettingsScaleAudioAndHaptics()
        {
            var gameObject = new GameObject("Feedback Settings");
            objectsToDestroy.Add(gameObject);
            BlockiverseFeedbackSettings settings = gameObject.AddComponent<BlockiverseFeedbackSettings>();

            settings.MasterVolume = 0.5f;
            settings.EffectsVolume = 0.5f;
            settings.UiVolume = 0.25f;
            settings.WeatherVolume = 0.2f;
            settings.HapticIntensity = 0.4f;

            Assert.That(settings.ResolveVolume(BlockiverseAudioCategory.Effects), Is.EqualTo(0.25f).Within(0.001f));
            Assert.That(settings.ResolveVolume(BlockiverseAudioCategory.Ui), Is.EqualTo(0.125f).Within(0.001f));
            Assert.That(settings.ResolveVolume(BlockiverseAudioCategory.Weather), Is.EqualTo(0.1f).Within(0.001f));
            Assert.That(BlockiverseHapticPattern.BlockBreak.Scale(settings.ResolveHapticIntensity()).Amplitude, Is.EqualTo(0.24f).Within(0.001f));

            settings.MuteAll = true;
            settings.HapticsEnabled = false;

            Assert.That(settings.ResolveVolume(BlockiverseAudioCategory.Effects), Is.Zero);
            Assert.That(BlockiverseHapticPattern.BlockBreak.Scale(settings.ResolveHapticIntensity()).Amplitude, Is.Zero);
        }

        // The scene hotbar (Blockiverse.Gameplay's CreativeHotbar) survives the uGUI cutover —
        // the Toolkit catalog screen mirrors selection into it now, reached from the wrist menu
        // and the support grip's screens hub — and it owns these three cues itself. What went
        // with the uGUI presenter is the haptic tick that used to ride alongside show/hide.
        [Test]
        public void CreativeHotbarShowSelectionAndHidePlayInventoryFeedback()
        {
            GameObject hotbarObject = new("Creative Hotbar");
            objectsToDestroy.Add(hotbarObject);
            Canvas canvas = hotbarObject.AddComponent<Canvas>();
            CreativeHotbar hotbar = hotbarObject.AddComponent<CreativeHotbar>();
            TMP_Text label = CreateText("Selected Block Label");
            BlockiverseAudioCuePlayer audioCuePlayer = CreateCuePlayer();
            var playedCues = new List<BlockiverseAudioCue>();

            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.InventoryOpen, CreateClip("inventory_open"));
            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.UiSlot, CreateClip("ui_slot"));
            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.InventoryClose, CreateClip("inventory_close"));
            audioCuePlayer.CuePlayed += (cue, _) => playedCues.Add(cue);

            hotbar.ConfigureDefault(label);
            hotbar.ConfigureCanvas(canvas);
            hotbar.ConfigureFeedback(audioCuePlayer);

            hotbar.Show();
            hotbar.SelectNext();
            hotbar.Hide();

            // Order matters, not just membership: a selection cue that fires before the open
            // cue reads as a stutter in the headset.
            Assert.That(playedCues, Is.EqualTo(new[]
            {
                BlockiverseAudioCue.InventoryOpen,
                BlockiverseAudioCue.UiSlot,
                BlockiverseAudioCue.InventoryClose
            }));
        }

        [Test]
        public void PerCallVolumeScaleCannotBypassTheMixGates()
        {
            // The whole reason the thunder distance curve folds into ResolveVolume rather than
            // being applied at the PlayOneShot call: a caller must not be able to scale its way
            // past mute-all or the category bus.
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            player.ConfigureClip(BlockiverseAudioCue.ThunderFar, CreateClip("thunder_far"));

            var settingsObject = new GameObject("Thunder Feedback Settings");
            objectsToDestroy.Add(settingsObject);
            BlockiverseFeedbackSettings settings = settingsObject.AddComponent<BlockiverseFeedbackSettings>();
            player.ConfigureFeedbackSettings(settings);

            var played = new List<BlockiverseAudioCue>();
            player.CuePlayed += (cue, _) => played.Add(cue);

            player.PlayCue(BlockiverseAudioCue.ThunderFar, volumeScale: 0.25f);
            Assert.That(played, Has.Count.EqualTo(1), "A quiet distant clap should still play.");

            // Zero scale is how a strike past the silence distance drops out, and it must drop out
            // rather than play inaudibly.
            player.PlayCue(BlockiverseAudioCue.ThunderFar, volumeScale: 0.0f);
            Assert.That(played, Has.Count.EqualTo(1));

            settings.WeatherVolume = 0.0f;
            player.PlayCue(BlockiverseAudioCue.ThunderFar, volumeScale: 1.0f);
            Assert.That(played, Has.Count.EqualTo(1), "The weather bus must still be able to silence thunder.");

            settings.WeatherVolume = 1.0f;
            settings.MuteAll = true;
            player.PlayCue(BlockiverseAudioCue.ThunderFar, volumeScale: 1.0f);
            Assert.That(played, Has.Count.EqualTo(1), "Mute All must still win over a full-volume strike.");
        }

        [Test]
        public void SourceLevelsRespectTheMixAndAreReusedAfterSilence()
        {
            var player = CreateCuePlayer();
            var settings = player.gameObject.AddComponent<BlockiverseFeedbackSettings>();
            player.ConfigureFeedbackSettings(settings);
            player.ConfigureClip(BlockiverseAudioCue.DayAmbienceLoop, CreateClip("day"));
            settings.AmbienceVolume = 0f;
            player.BlendLoop(BlockiverseAudioCue.DayAmbienceLoop, 1f);
            Assert.That(player.ActiveLoopCount, Is.Zero);

            settings.MasterVolume = 0.5f;
            settings.AmbienceVolume = 0.4f;
            settings.WeatherVolume = 0f;
            player.BlendLoop(BlockiverseAudioCue.DayAmbienceLoop, 0.25f, 900f);
            AudioSource source = player.transform.GetChild(0).GetComponent<AudioSource>();
            Assert.That(source.volume, Is.EqualTo(0.8f * 0.5f * 0.4f * 0.25f).Within(1e-5f));
            Assert.That(source.GetComponent<AudioLowPassFilter>().cutoffFrequency, Is.EqualTo(900f).Within(1f));
            player.BlendLoop(BlockiverseAudioCue.DayAmbienceLoop, 0f);
            Assert.That(source.clip, Is.Null);
            player.BlendLoop(BlockiverseAudioCue.DayAmbienceLoop, 1f);
            Assert.That(player.transform.childCount, Is.EqualTo(1));
            Assert.That(source.GetComponent<AudioLowPassFilter>().enabled, Is.False);
            Assert.That(player.ActiveLoopCount, Is.EqualTo(1));
        }

        [Test]
        public void WeatherRetriesAfterMutedStartAndStopsPreviousLoopOnChange()
        {
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            var settings = player.gameObject.AddComponent<BlockiverseFeedbackSettings>();
            var weather = player.gameObject.AddComponent<WeatherFeedbackController>();
            weather.Configure(player);
            player.ConfigureFeedbackSettings(settings);
            player.ConfigureClip(BlockiverseAudioCue.RainHeavyLoop, CreateClip("rain"));
            player.ConfigureClip(BlockiverseAudioCue.SnowWindLoop, CreateClip("snow"));
            var update = typeof(WeatherFeedbackController).GetMethod("UpdatePrecipitationLoop",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            void Apply(PrecipitationKind kind) => update.Invoke(weather, new object[]
            {
                new EnvironmentState { Precipitation = kind, PrecipitationIntensity = 1f }
            });

            settings.WeatherVolume = 0f;
            Apply(PrecipitationKind.Rain);
            Assert.That(player.ActiveLoopCount, Is.Zero);
            settings.WeatherVolume = 1f;
            Apply(PrecipitationKind.Rain);
            Assert.That(player.IsLoopActive(BlockiverseAudioCue.RainHeavyLoop), Is.True);
            AudioSource loop = player.transform.GetChild(0).GetComponent<AudioSource>();
            settings.WeatherVolume = 0f;
            player.ConfigureFeedbackSettings(settings);
            Assert.That(loop.mute, Is.True);
            Assert.That(loop.volume, Is.Zero);
            settings.WeatherVolume = 1f;
            player.ConfigureFeedbackSettings(settings);
            Assert.That(loop.mute, Is.False);
            Assert.That(loop.volume, Is.Positive);
            Apply(PrecipitationKind.Snow);
            Assert.That(player.ActiveLoopCount, Is.EqualTo(1));
            Assert.That(player.IsLoopActive(BlockiverseAudioCue.SnowWindLoop), Is.True);
            Apply(PrecipitationKind.None);
            Assert.That(player.ActiveLoopCount, Is.Zero);
        }

        BlockiverseAudioCuePlayer CreateCuePlayer()
        {
            var gameObject = new GameObject("Audio Cue Player");
            objectsToDestroy.Add(gameObject);
            gameObject.AddComponent<AudioSource>();
            return gameObject.AddComponent<BlockiverseAudioCuePlayer>();
        }

        TextMeshProUGUI CreateText(string name)
        {
            var gameObject = new GameObject(name);
            objectsToDestroy.Add(gameObject);
            return gameObject.AddComponent<TextMeshProUGUI>();
        }

        static AudioClip CreateClip(string name)
        {
            return AudioClip.Create(name, 16, 1, 44100, false);
        }
    }
}
