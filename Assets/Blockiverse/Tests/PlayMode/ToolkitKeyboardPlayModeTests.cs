using System.Collections;
using Blockiverse.Core;
using Blockiverse.UI;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.PlayMode
{
    // Exercise the real panel scheduler. Native keyboard presentation is
    // separate from which field owns the next focus event.
    public sealed class ToolkitKeyboardPlayModeTests : BootScenePlayModeFixture
    {
        BlockiverseMenuController menu;
        TextField name;
        TextField seed;

        [UnitySetUp]
        public IEnumerator OpenForm()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            menu = Object.FindAnyObjectByType<BlockiverseMenuController>();
            menu.ShowTitleScreen();
            menu.DispatchAction(MenuActions.TitleNewWorld);
            yield return null;
            var form = Object.FindAnyObjectByType<NewWorldScreenController>(FindObjectsInactive.Include);
            // The Seed field lives in More options. Exercise focus transfer
            // between two visible, keyboard-accessible fields.
            var more = form.Root.Q<Button>("bv-more");
            using (var expand = NavigationSubmitEvent.GetPooled())
            {
                expand.target = more;
                more.SendEvent(expand);
            }
            yield return null;
            Assert.That(form.Root.Q("bv-options").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            name = form.Root.Q<TextField>("bv-name-field");
            seed = form.Root.Q<TextField>("bv-seed-field");
            name.Focus();
            yield return null;
            Assert.That(Focused(name), Is.True);
        }

        static bool Focused(TextField field) =>
            field.focusController?.focusedElement is VisualElement active &&
            (field == active || field.Contains(active));

        void TapAgain()
        {
            using var press = PointerDownEvent.GetPooled();
            press.target = name;
            name.SendEvent(press);
            using var release = PointerUpEvent.GetPooled();
            release.target = name;
            name.SendEvent(release);
        }

        [UnityTest]
        public IEnumerator ExpandedWorldFieldsKeepKeyboardFocusAtLargestScale()
        {
            var comfort = Object.FindAnyObjectByType<BlockiverseComfortSettings>();
            var persistence = Object.FindAnyObjectByType<BlockiverseSettingsPersistence>();
            float before = comfort.UiScale;
            bool persist = persistence != null && persistence.enabled;
            if (persistence != null) persistence.enabled = false;
            try
            {
                comfort.UiScale = BlockiverseComfortSettings.MaxUiScale;
                foreach (TextField field in new[] { seed, name })
                {
                    field.Focus();
                    yield return null;
                    yield return null;
                    Assert.That(Focused(field), Is.True, field.name);
                    var viewport = field.GetFirstAncestorOfType<ScrollView>().contentViewport;
                    var box = PanelLayout.In(viewport, field);
                    Assert.That(box.width, Is.InRange(200f, 760.5f), field.name);
                    // Check the exact layout floor locally. UI Toolkit's panel transform
                    // can round 64 down by a few millionths on the return trip.
                    Assert.That(field.layout.height, Is.GreaterThanOrEqualTo(64f), field.name);
                    Assert.That(box.height, Is.GreaterThanOrEqualTo(64f - .0001f), field.name);
                    Assert.That(box.xMin, Is.GreaterThanOrEqualTo(-.5f), field.name);
                    Assert.That(box.xMax, Is.LessThanOrEqualTo(viewport.layout.width + .5f), field.name);
                }
            }
            finally
            {
                comfort.UiScale = before;
                if (persistence != null) persistence.enabled = persist;
            }
        }

        [UnityTest]
        public IEnumerator KeyboardHandoffReleasesScrollCaptureWithoutLosingTheSeed()
        {
            var form = Object.FindAnyObjectByType<NewWorldScreenController>(FindObjectsInactive.Include);
            // The compact layout fits at normal scale. Limit just the test
            // viewport so a stuck thumb really could move in either direction.
            var scroll = seed.GetFirstAncestorOfType<ScrollView>();
            scroll.style.maxHeight = 240f;
            seed.Focus();
            seed.value = "6401";
            yield return null;
            yield return null;
            Assert.That(scroll.verticalScroller.highValue, Is.GreaterThan(80f));
            scroll.verticalScroller.value = scroll.verticalScroller.highValue * .5f;
            yield return null;
            var offset = scroll.scrollOffset;
            Assert.That(offset.y, Is.InRange(20f, scroll.verticalScroller.highValue - 20f));
            var slider = scroll.verticalScroller.slider;
            int pointer = PointerId.mousePointerId;
            slider.CapturePointer(pointer);
            Assert.That(slider.HasPointerCapture(pointer), Is.True);
            form.SetVisible(true, false);
            Assert.That(slider.HasPointerCapture(pointer), Is.False);
            Assert.That(form.AcceptsInput, Is.False);
            form.SetVisible(true, true);
            var more = form.Root.Q<Button>("bv-more");
            int strayClicks = 0;
            void Count(ClickEvent _) => ++strayClicks;
            more.RegisterCallback<ClickEvent>(Count);
            using (var stale = ClickEvent.GetPooled())
            {
                stale.target = more;
                more.SendEvent(stale);
            }
            more.UnregisterCallback<ClickEvent>(Count);
            Assert.That(strayClicks, Is.Zero, "The canceled pointer may not click a control before another press.");
            using (var moved = PointerMoveEvent.GetPooled())
            {
                moved.target = slider;
                slider.SendEvent(moved);
            }
            yield return null;
            Assert.That(scroll.scrollOffset, Is.EqualTo(offset));
            Assert.That(form.AcceptsInput, Is.True);
            Assert.That(seed.value, Is.EqualTo("6401"));
            // A new, deliberate scroll must still work on this same panel.
            using (var wheel = WheelEvent.GetPooled(new Event
                   {
                       type = EventType.ScrollWheel,
                       mousePosition = scroll.contentViewport.worldBound.center,
                       delta = Vector2.up
                   }))
            {
                wheel.target = scroll.contentViewport;
                scroll.contentViewport.SendEvent(wheel);
            }
            yield return null;
            Assert.That(scroll.scrollOffset.y, Is.GreaterThan(offset.y));
            Assert.That(seed.value, Is.EqualTo("6401"));
            slider.CapturePointer(pointer);
            form.SetVisible(false, false);
            Assert.That(slider.HasPointerCapture(pointer), Is.False);
        }

        [UnityTest]
        public IEnumerator RetappingCanRecoverAFocusedField()
        {
            TapAgain();
            yield return null;
            yield return null;
            Assert.That(Focused(name), Is.True);
        }

        [UnityTest]
        public IEnumerator DelayedRefocusCannotStealTheNextField()
        {
            TapAgain();
            seed.Focus();
            Assert.That(Focused(seed), Is.True);
            yield return null;
            yield return null;
            Assert.That(Focused(seed), Is.True, "Newer input owns the keyboard.");
        }

        [UnityTest]
        public IEnumerator DetachedFieldsDropTheirDelayedRefocus()
        {
            TapAgain();
            ToolkitKeyboardField.Detach(name);
            name.Blur();
            ToolkitKeyboardField.Attach(name);
            yield return null;
            yield return null;
            Assert.That(Focused(name), Is.False);
        }

        [UnityTest]
        public IEnumerator ClosingAndReopeningAFormCannotReopenItsKeyboard()
        {
            TapAgain();
            menu.ShowTitleScreen();
            yield return null;
            menu.DispatchAction(MenuActions.TitleNewWorld);
            yield return null;
            yield return null;
            var form = Object.FindAnyObjectByType<NewWorldScreenController>(FindObjectsInactive.Include);
            Assert.That(Focused(form.Root.Q<TextField>("bv-name-field")), Is.False);
            Assert.That(Focused(form.Root.Q<TextField>("bv-seed-field")), Is.False);
        }
    }
}
