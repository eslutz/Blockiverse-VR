using System.Collections;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class ConversationMixPlayModeTests
    {
        [UnityTest]
        public IEnumerator TalkLeavesTheSlidersAloneAndRestoresTheCurrentMixOnExit()
        {
            var owner = new GameObject("Live conversation audio test");
            try
            {
                var mix = owner.AddComponent<BlockiverseFeedbackSettings>();
                mix.MasterVolume = .8f;
                mix.MusicVolume = .85f;
                mix.AmbienceVolume = .1f;
                mix.SetLiveDialogue(true);
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Music), Is.EqualTo(.68f).Within(.001f));
                yield return new WaitForSecondsRealtime(.18f);
                mix.SetLiveDialogue(true);
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Music), Is.EqualTo(.032f).Within(.001f));
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Ambience), Is.EqualTo(.016f).Within(.001f));
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.NpcDialogue), Is.EqualTo(.8f).Within(.001f));
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Effects), Is.EqualTo(.8f).Within(.001f));
                Assert.That(mix.MusicVolume, Is.EqualTo(.85f));
                Assert.That(mix.AmbienceVolume, Is.EqualTo(.1f));
                mix.AmbienceVolume = 0;
                mix.MusicVolume = .5f;
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Ambience), Is.Zero);
                mix.SetLiveDialogue(false);
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Music), Is.EqualTo(.032f).Within(.001f));
                mix.MuteAll = true;
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Music), Is.Zero);
                yield return new WaitForSecondsRealtime(.72f);
                mix.MuteAll = false;
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Music), Is.EqualTo(.4f).Within(.001f));
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Ambience), Is.Zero);
            }
            finally { Object.Destroy(owner); }
        }
    }

    public sealed class JournalAudioPlayModeTests : BootScenePlayModeFixture
    {
        readonly List<string> clips = new();

        static T Find<T>() where T : Object =>
            Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);

        void Heard(BlockiverseAudioCue cue, AudioClip clip) => clips.Add(clip.name);

        void Expect(params string[] expected)
        {
            Assert.That(clips, Is.EqualTo(expected));
            clips.Clear();
        }

        static void Send(VisualElement control, EventBase evt)
        {
            using (evt)
            {
                Assert.That(control, Is.Not.Null);
                evt.target = control;
                control.SendEvent(evt);
            }
        }

        [UnityTest]
        public IEnumerator BootRoutesPlayOneOutcomePerActionAndHoverIsSilent()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var sync = Find<MultiplayerSurvivalSync>();
            var prefs = Find<BlockiverseSettingsPersistence>();
            var audio = Find<BlockiverseAudioCuePlayer>();
            var mix = Find<BlockiverseFeedbackSettings>();
            prefs.enabled = false;
            mix.MasterVolume = mix.UiVolume = mix.EffectsVolume = 1f;
            mix.MuteAll = false;
            sync.SetMode(PlayerModeState.Survival);
            sync.LocalInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 3));
            sync.SetSelectedHotbarSlot(0);
            menu.EnterGameplay();
            yield return null;
            var hud = Find<GameplayHudController>();
            var bag = Find<InventoryScreenController>();
            var crate = Find<CrateScreenController>();
            var crafting = Find<CraftingScreenController>();
            clips.Clear();
            audio.CuePlayed += Heard;
            try
            {
                hud.OpenInventory();
                Expect("inventory_open");
                var slot = bag.Root.Q("bv-slot-1");
                Send(slot, PointerEnterEvent.GetPooled());
                slot.Focus();
                Send(slot, PointerLeaveEvent.GetPooled());
                slot.Blur();
                Expect();
                Send(slot, ClickEvent.GetPooled());
                Expect("ui_slot");
                Send(bag.Root.Q("bv-drop-one"), ClickEvent.GetPooled());
                Expect("ui_swap");
                Send(bag.Root.Q("bv-close"), ClickEvent.GetPooled());
                Expect("inventory_close");

                menu.Router.PushScreen(new ScreenRoute(MenuActions.GameplayScreensScreen));
                Find<GameplayScreensScreenController>().PressAction(MenuActions.ScreensOpenCrate);
                Expect("container_open");
                Send(crate.Root.Q("bv-deposit"), ClickEvent.GetPooled());
                Expect("ui_swap");
                Send(crate.Root.Q("bv-crate-slot-1"), ClickEvent.GetPooled());
                Expect("ui_swap");
                Send(crate.Root.Q("bv-close"), ClickEvent.GetPooled());
                Expect("container_close");

                hud.OpenCrafting();
                Expect("ui_select");
                crafting.TogglePin();
                Expect("ui_pin");
                crafting.TogglePin();
                Expect("ui_unpin");
                Send(crafting.Root.Q("bv-page-next"), ClickEvent.GetPooled());
                Expect("ui_page");
                Send(crafting.Root.Q<Button>("bv-open-inventory"), NavigationSubmitEvent.GetPooled());
                Expect("inventory_open");
                menu.CloseInventoryScreen();
                Expect("inventory_close");
                hud.OpenCatalog();
                Expect("inventory_open");
                menu.CloseCatalogScreen();
                Expect("inventory_close");
            }
            finally
            {
                audio.CuePlayed -= Heard;
                menu.ShowTitleScreen();
            }
        }

        [UnityTest]
        public IEnumerator SliderDragSoundsOnceAndResetsOnCancelOrClose()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            var audio = Find<BlockiverseAudioCuePlayer>();
            var mix = Find<BlockiverseFeedbackSettings>();
            Find<BlockiverseSettingsPersistence>().enabled = false;
            mix.MasterVolume = mix.UiVolume = 1f;
            mix.MuteAll = false;
            menu.ShowTitleScreen();
            menu.DispatchAction(MenuActions.TitleSettings);
            menu.DispatchAction(MenuActions.SettingsOpenAudio);
            yield return null;
            var page = Find<AudioSettingsScreenController>();
            Assert.That(page.AcceptsInput, Is.True);
            var slider = page.Root.Q<Slider>("bv-audio-weather-volume");
            var toggle = page.Root.Q<Toggle>("bv-audio-reduced-flash");
            clips.Clear();
            audio.CuePlayed += Heard;
            try
            {
                slider.SetValueWithoutNotify(.7f);
                Send(slider, PointerEnterEvent.GetPooled());
                Expect();
                Send(slider, PointerDownEvent.GetPooled());
                slider.value = .61f;
                slider.value = .44f;
                slider.value = .36f;
                Assert.That(mix.WeatherVolume, Is.EqualTo(.36f).Within(.001f));
                Expect("ui_setting");
                Send(slider, PointerUpEvent.GetPooled());
                slider.value = .51f;
                Expect("ui_setting");
                Send(slider, PointerDownEvent.GetPooled());
                slider.value = .52f;
                slider.value = .53f;
                Send(slider, PointerCancelEvent.GetPooled());
                Expect("ui_setting");
                slider.value = .54f;
                Expect("ui_setting");
                Send(slider, PointerDownEvent.GetPooled());
                slider.value = .55f;
                slider.value = .56f;
                menu.CloseAudioSettingsScreen();
                Expect("ui_setting");
                menu.DispatchAction(MenuActions.SettingsOpenAudio);
                slider.value = .57f;
                slider.value = .58f;
                Expect("ui_setting", "ui_setting");
                toggle.value = !toggle.value;
                Expect("ui_setting");
                mix.MuteAll = true;
                slider.value = .59f;
                toggle.value = !toggle.value;
                Expect();
            }
            finally
            {
                audio.CuePlayed -= Heard;
                menu.ShowTitleScreen();
            }
        }
    }
}
