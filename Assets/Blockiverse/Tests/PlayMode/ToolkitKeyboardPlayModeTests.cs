using System.Collections;
using Blockiverse.UI;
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
