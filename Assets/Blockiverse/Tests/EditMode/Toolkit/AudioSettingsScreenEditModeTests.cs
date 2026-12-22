using Blockiverse.Gameplay;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.EditMode
{
    public sealed class AudioSettingsScreenEditModeTests
    {
        GameObject rig;
        BlockiverseFeedbackSettings mix;
        ComfortSettingsScreenController settings;

        [SetUp]
        public void SetUp()
        {
            rig = new GameObject("Sound tab");
            mix = rig.AddComponent<BlockiverseFeedbackSettings>();
            settings = rig.AddComponent<ComfortSettingsScreenController>();
            settings.ConfigureFeedbackSettings(mix);
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Blockiverse/UI/Documents/ComfortSettingsScreen.uxml");
            settings.AttachForTest(tree.Instantiate());
            settings.SetVisible(true, true);
        }

        [TearDown] public void TearDown() => Object.DestroyImmediate(rig);

        [TestCase(0)]
        [TestCase(50)]
        [TestCase(75)]
        [TestCase(100)]
        [TestCase(150)]
        [TestCase(200)]
        public void SoundTabExposesExactlyFiveFadersAndCaptionSize(int size)
        {
            mix.CaptionPercent = size;
            mix.MasterVolume = .85f;
            mix.MusicVolume = .12f;
            mix.NpcDialogueVolume = .71f;
            mix.WorldVolume = .42f;
            mix.HapticIntensity = .65f;
            mix.ReduceEffects = true;
            settings.RefreshFromSettings();
            var root = settings.Root.Q("bv-preferences-sound");
            Assert.That(root.Query<Slider>().ToList(), Has.Count.EqualTo(5));
            Assert.That(root.Q<Slider>("bv-setting-master").value, Is.EqualTo(.85f));
            Assert.That(root.Q<Slider>("bv-setting-music").value, Is.EqualTo(.12f));
            Assert.That(root.Q<Slider>("bv-setting-voices").value, Is.EqualTo(.71f));
            Assert.That(root.Q<Slider>("bv-setting-world").value, Is.EqualTo(.42f));
            Assert.That(root.Q<Slider>("bv-setting-vibration").value, Is.EqualTo(.65f));
            Assert.That(root.Q<Label>("bv-value-reduce").text, Is.EqualTo("On"));
            Assert.That(root.Q<Label>("bv-value-captions").text, Is.EqualTo(size == 0 ? "Off" : size + "%"));
            Assert.That(mix.CaptionPercent, Is.EqualTo(size));
        }

        [TestCase(-.2f, 0f)]
        [TestCase(1.5f, 1f)]
        [TestCase(float.NaN, 1f)]
        public void LimitsApplyToEveryFader(float input, float expected)
        {
            mix.MasterVolume = mix.WorldVolume = mix.HapticIntensity = mix.MusicVolume = mix.NpcDialogueVolume = input;
            Assert.That(mix.MasterVolume, Is.EqualTo(expected));
            Assert.That(mix.WorldVolume, Is.EqualTo(expected));
            Assert.That(mix.NpcDialogueVolume, Is.EqualTo(expected));
            Assert.That(mix.MusicVolume, Is.EqualTo(float.IsNaN(input) ? BlockiverseFeedbackSettings.DefaultMusicVolume : expected));
            Assert.That(mix.ResolveHapticIntensity(), Is.EqualTo(expected));
        }

        [Test]
        public void WorldFaderPreservesMixAndDoesNotAlterVoiceMusicOrHaptics()
        {
            mix.WorldVolume = .5f;
            mix.MusicVolume = .31f;
            mix.NpcDialogueVolume = .42f;
            mix.HapticIntensity = .77f;
            Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Weather), Is.EqualTo(.5f));
            Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Ui), Is.EqualTo(.5f));
            Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Effects), Is.EqualTo(.5f));
            Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Ambience), Is.EqualTo(.15f).Within(.001f));
            Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Creatures), Is.EqualTo(.4f).Within(.001f));
            mix.WorldVolume = 0;
            Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.NpcDialogue), Is.EqualTo(.42f));
            Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Music), Is.EqualTo(.31f));
            mix.MasterVolume = 0;
            foreach (BlockiverseAudioCategory category in System.Enum.GetValues(typeof(BlockiverseAudioCategory)))
                Assert.That(mix.ResolveVolume(category), Is.Zero, category.ToString());
            Assert.That(mix.ResolveHapticIntensity(), Is.EqualTo(.77f));
            mix.HapticIntensity = 0;
            Assert.That(mix.ResolveHapticIntensity(), Is.Zero);
        }
    }
}
