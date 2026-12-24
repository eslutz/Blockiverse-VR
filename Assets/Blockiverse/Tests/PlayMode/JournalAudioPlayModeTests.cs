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
        public IEnumerator TalkSoftensBackgroundLoopsWithoutMaskingWarningsOrChangingSliders()
        {
            var owner = new GameObject("Outdoor conversation audio test");
            var clip = AudioClip.Create("Outdoor cue", 8000, 1, 8000, false);
            try
            {
                var mix = owner.AddComponent<BlockiverseFeedbackSettings>();
                var player = owner.AddComponent<BlockiverseAudioCuePlayer>();
                player.ConfigureFeedbackSettings(mix);
                mix.WorldVolume = .5f;
                AudioSource Start(BlockiverseAudioCue cue)
                {
                    player.ConfigureClip(cue, clip);
                    Assert.That(player.StartLoop(cue), Is.True);
                    return owner.transform.Find($"{cue} Loop Audio Source").GetComponent<AudioSource>();
                }
                var rain = Start(BlockiverseAudioCue.RainHeavyLoop);
                var fire = Start(BlockiverseAudioCue.CampfireLoop);
                var water = Start(BlockiverseAudioCue.SubmergedLoop);
                float fullRain = rain.volume, fullFire = fire.volume;
                Assert.That(fullRain, Is.GreaterThan(0));
                Assert.That(fullFire, Is.GreaterThan(0));
                mix.SetLiveDialogue(true);
                yield return BlockiversePlayModeSceneTestUtility.AdvanceAudioMix(.18f);
                Assert.That(rain.volume, Is.EqualTo(fullRain * .12f).Within(.001f));
                Assert.That(fire.volume, Is.EqualTo(fullFire * .12f).Within(.001f));
                Assert.That(Start(BlockiverseAudioCue.WaterfallLoop).volume, Is.EqualTo(rain.volume).Within(.001f));
                Assert.That(water.volume, Is.EqualTo(fullRain).Within(.001f));
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Weather), Is.EqualTo(.5f));
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Effects), Is.EqualTo(.5f));
                mix.WorldVolume = .25f;
                yield return null;
                Assert.That(rain.volume, Is.EqualTo(fullRain * .06f).Within(.001f));
                Assert.That(fire.volume, Is.EqualTo(fullFire * .06f).Within(.001f));
                mix.SetLiveDialogue(false);
                yield return BlockiversePlayModeSceneTestUtility.AdvanceAudioMix(.72f);
                Assert.That(rain.volume, Is.EqualTo(fullRain * .5f).Within(.001f));
                Assert.That(fire.volume, Is.EqualTo(fullFire * .5f).Within(.001f));
            }
            finally
            {
                Object.Destroy(owner);
                Object.Destroy(clip);
            }
        }

        [UnityTest]
        public IEnumerator TalkLeavesTheSlidersAloneAndRestoresTheCurrentMixOnExit()
        {
            var owner = new GameObject("Live conversation audio test");
            try
            {
                var mix = owner.AddComponent<BlockiverseFeedbackSettings>();
                mix.MasterVolume = .8f;
                mix.MusicVolume = .85f;
                mix.WorldVolume = .1f;
                mix.SetLiveDialogue(true);
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Music), Is.EqualTo(.68f).Within(.001f));
                yield return BlockiversePlayModeSceneTestUtility.AdvanceAudioMix(.18f);
                mix.SetLiveDialogue(true);
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Music), Is.EqualTo(.032f).Within(.001f));
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Ambience), Is.EqualTo(.0048f).Within(.001f));
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.NpcDialogue), Is.EqualTo(.8f).Within(.001f));
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Effects), Is.EqualTo(.08f).Within(.001f));
                Assert.That(mix.MusicVolume, Is.EqualTo(.85f));
                Assert.That(mix.WorldVolume, Is.EqualTo(.1f));
                mix.WorldVolume = 0;
                mix.MusicVolume = .5f;
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Ambience), Is.Zero);
                mix.SetLiveDialogue(false);
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Music), Is.EqualTo(.032f).Within(.001f));
                mix.MasterVolume = 0f;
                Assert.That(mix.ResolveVolume(BlockiverseAudioCategory.Music), Is.Zero);
                yield return BlockiversePlayModeSceneTestUtility.AdvanceAudioMix(.72f);
                mix.MasterVolume = .8f;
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
            mix.MasterVolume = mix.WorldVolume = 1f;
            Find<CreativeWorldManager>().SetGameMode(WorldGameMode.Survival);
            sync.AcceptWorldMode();
            sync.LocalInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 3));
            sync.SetSelectedHotbarSlot(0);
            menu.EnterGameplay();
            yield return null;
            var bag = Find<InventoryScreenController>();
            var crate = Find<CrateScreenController>();
            var crafting = Find<CraftingScreenController>();
            clips.Clear();
            audio.CuePlayed += Heard;
            try
            {
                menu.OpenInventoryScreen();
                Expect("inventory_open");
                var slot = bag.Root.Q("bv-slot-1");
                Send(slot, PointerEnterEvent.GetPooled());
                slot.Focus();
                Send(slot, PointerLeaveEvent.GetPooled());
                slot.Blur();
                Expect();
                Send(slot, ClickEvent.GetPooled());
                Expect("ui_slot");
                Send(bag.Root.Q("bv-drop"), NavigationSubmitEvent.GetPooled());
                Send(bag.Root.Q("bv-confirm-transfer"), NavigationSubmitEvent.GetPooled());
                Expect("ui_swap");
                Send(bag.Root.Q("bv-close"), NavigationSubmitEvent.GetPooled());
                Expect("inventory_close");

                menu.Router.PushScreen(new ScreenRoute(MenuActions.StationCrateScreen));
                Expect("container_open");
                Send(crate.Root.Q("bv-transfer-slot-1"), ClickEvent.GetPooled());
                Expect("ui_swap");
                Send(crate.Root.Q("bv-crate-slot-1"), ClickEvent.GetPooled());
                Expect("ui_swap");
                Send(crate.Root.Q("bv-close"), ClickEvent.GetPooled());
                Expect("container_close");

                menu.OpenCraftingScreen();
                Expect();
                crafting.TogglePin(ItemId.WorkPlank);
                Expect("ui_pin");
                crafting.TogglePin(ItemId.WorkPlank);
                Expect("ui_unpin");
                Send(crafting.Root.Q("bv-ready-only"), NavigationSubmitEvent.GetPooled());
                Expect("ui_page");
                Send(crafting.Root.Q<Button>("bv-tab-items"), NavigationSubmitEvent.GetPooled());
                Expect("inventory_open");
                menu.CloseInventoryScreen();
                Expect("inventory_close");
                menu.OpenCatalogScreen();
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
            mix.MasterVolume = mix.WorldVolume = 1f;
            menu.ShowTitleScreen();
            menu.DispatchAction(MenuActions.TitleSettings);
            yield return null;
            var page = Find<ComfortSettingsScreenController>();
            Send(page.Root.Q<Button>("bv-setting-sound"), ClickEvent.GetPooled());
            Assert.That(page.AcceptsInput, Is.True);
            var slider = page.Root.Q<Slider>("bv-setting-world");
            var toggle = page.Root.Q<Button>("bv-setting-reduce");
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
                Assert.That(mix.WorldVolume, Is.EqualTo(.36f).Within(.001f));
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
                menu.CloseSettingsScreen();
                Expect("ui_setting");
                menu.DispatchAction(MenuActions.TitleSettings);
                Send(page.Root.Q<Button>("bv-setting-sound"), ClickEvent.GetPooled());
                Expect("ui_setting");
                slider.value = .57f;
                slider.value = .58f;
                Expect("ui_setting", "ui_setting");
                Send(toggle, ClickEvent.GetPooled());
                Expect("ui_setting");
                mix.MasterVolume = 0f;
                slider.value = .59f;
                Send(toggle, ClickEvent.GetPooled());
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
