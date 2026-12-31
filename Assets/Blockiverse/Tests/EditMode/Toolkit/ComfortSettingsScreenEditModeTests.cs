using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.EditMode
{
    public sealed class ComfortSettingsScreenEditModeTests
    {
        const string DocumentPath = "Assets/Blockiverse/UI/Documents/ComfortSettingsScreen.uxml";
#if DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE
        const int ExpectedElementCallbackCount = 26;
#else
        const int ExpectedElementCallbackCount = 25;
#endif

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

        [Test]
        public void AttachBindsEveryNamedElementAndRegistersEveryCallback()
        {
            BlockiverseComfortSettings settings = CreateSettings();
            ComfortSettingsScreenController controller = CreateController(settings);

            controller.AttachForTest(InstantiateTree());

            Assert.That(controller.IsBound, Is.True,
                "Every named element in the document must resolve; a rename in either file is a break.");
            Assert.That(controller.RegisteredElementCallbackCount, Is.EqualTo(ExpectedElementCallbackCount));
            Assert.That(controller.CallbackRegistrationBalance, Is.EqualTo(1));
        }

        [TestCase(false, BlockiverseControllerRole.Left, "Both")]
        [TestCase(true, BlockiverseControllerRole.Left, "Left only")]
        [TestCase(true, BlockiverseControllerRole.Right, "Right only")]
        public void ControllerChoiceDisablesOnlySwapAndPreservesPair(bool single,
            BlockiverseControllerRole hand, string expected)
        {
            var settings = CreateSettings();
            settings.SwapSticks = true;
            settings.SingleControllerHand = hand;
            settings.SingleControllerEnabled = single;
            var controller = CreateController(settings);
            var root = InstantiateTree();
            controller.AttachForTest(root);
            controller.SetVisible(true, true);
            Assert.That(root.Q<Label>("bv-value-controllers").text, Is.EqualTo(expected));
            Assert.That(root.Q<Button>("bv-setting-swap").enabledSelf, Is.EqualTo(!single));
            Assert.That(root.Q<Button>("bv-setting-swing").enabledSelf, Is.True);
            Assert.That(settings.SwapSticks, Is.True);
        }

        [Test]
        public void AttachingToAForeignTreeReportsUnboundAndWiresNothing()
        {
            // Negative control for the whole class: against a tree with none of the named
            // elements the controller must fail loudly, register nothing, and a handler drive
            // must leave settings untouched — a do-nothing controller cannot pass this pair.
            BlockiverseComfortSettings settings = CreateSettings();
            ComfortSettingsScreenController controller = CreateController(settings);

            bool previousIgnore = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                controller.AttachForTest(new VisualElement());
            }
            finally
            {
                LogAssert.ignoreFailingMessages = previousIgnore;
            }

            Assert.That(controller.IsBound, Is.False);
            Assert.That(controller.RegisteredElementCallbackCount, Is.Zero);
            controller.SetVisible(true, true);
            Assert.DoesNotThrow(controller.RefreshFromSettings);
            Assert.That(settings.SmoothTurnEnabled, Is.False);
        }

        [TestCase(false, TurnAmount.Small, "30°")]
        [TestCase(false, TurnAmount.Large, "90°")]
        [TestCase(true, TurnAmount.Small, "45°/s")]
        [TestCase(true, TurnAmount.Large, "120°/s")]
        public void RefreshShowsCurrentModeAndValuesWithoutEcho(bool smooth, TurnAmount amount, string degrees)
        {
            var settings = CreateSettings();
            settings.SmoothTurnEnabled = smooth;
            if (smooth) settings.SmoothAmount = amount;
            else settings.SnapAmount = amount;
            settings.LocomotionMode = BlockiverseLocomotionMode.Glide;
            settings.DarkJournal = true;
            settings.Shading = ComfortShading.Strong;
            settings.Pace = MovePace.Fast;
            settings.SwingEnabled = false;
            settings.RealPlayerHeightEnabled = true;
            settings.UiScale = 1.25f;
            var controller = CreateController(settings);
            var root = InstantiateTree();
            controller.AttachForTest(root);
            var size = root.Q<Slider>("bv-setting-size");
            int calls = 0;
            size.RegisterValueChangedCallback(_ => calls++);
            controller.SetVisible(true, true);
            string Value(string name) => root.Q<Label>("bv-value-" + name).text;
            Assert.That(Value("move"), Is.EqualTo("Walk"));
            Assert.That(Value("amount"), Does.Contain(degrees));
            Assert.That(Value("turn"), Is.EqualTo(smooth ? "Smooth" : "Snap"));
            Assert.That(Value("pace"), Is.EqualTo("Fast"));
            Assert.That(Value("dark"), Is.EqualTo("On"));
            Assert.That(Value("height"), Is.EqualTo("My height"));
            Assert.That(Value("shade"), Is.EqualTo("Strong"));
            Assert.That(Value("swing"), Is.EqualTo("Off"));
            Assert.That(size.value, Is.EqualTo(1.25f));
            Assert.That(Value("size"), Is.EqualTo("125%"));
            settings.LocomotionMode = BlockiverseLocomotionMode.Teleport;
            settings.UiScale = 1;
            controller.RefreshFromSettings();
            Assert.That(Value("move"), Is.EqualTo("Teleport"));
            Assert.That(Value("size"), Is.EqualTo("100%"));
            Assert.That(Value("dark"), Is.EqualTo("On"));
            Assert.That(calls, Is.Zero);
            foreach (var label in root.Query<Label>().ToList())
                if (label.name != null && label.name.StartsWith("bv-name-"))
                    Assert.That(label.text, Is.Not.Null.And.Not.Empty.And.Not.StartsWith("ui."), label.name);
        }

        [Test]
        public void ReattachUnregistersEverythingItRegistered()
        {
            // The uGUI panel's unregister omitted 8 of its 20 controls. The controller counts
            // real Register/Unregister calls, so a port of that defect surfaces here as a
            // count above the registered set size after a second attach.
            BlockiverseComfortSettings settings = CreateSettings();
            ComfortSettingsScreenController controller = CreateController(settings);

            controller.AttachForTest(InstantiateTree());
            Assert.That(controller.RegisteredElementCallbackCount, Is.EqualTo(ExpectedElementCallbackCount));

            VisualElement secondRoot = InstantiateTree();
            controller.AttachForTest(secondRoot);

            Assert.That(controller.AttachCount, Is.EqualTo(2));
            Assert.That(controller.CallbackRegistrationBalance, Is.EqualTo(1));
            Assert.That(controller.RegisteredElementCallbackCount, Is.EqualTo(ExpectedElementCallbackCount),
                "An incomplete unregister leaves stale registrations behind across re-attach.");
            controller.SetVisible(true, true);
            settings.DarkJournal = true;
            controller.RefreshFromSettings();
            Assert.That(secondRoot.Q<Label>("bv-value-dark").text, Is.EqualTo("On"));
        }

        [Test]
        public void CloseDispatchesTheCanonicalCloseActionThroughTheMenuController()
        {
            var menu = CreateObject("Menu Controller").AddComponent<BlockiverseMenuController>();
            var host = CreateObject("Menu Host").AddComponent<UiToolkitMenuHost>();
            host.Configure(menu);
            menu.RegisterFrontend(host);
            var controller = CreateController(CreateSettings());
            controller.ConfigureHost(host);
            controller.AttachForTest(InstantiateTree());
            string before = menu.Router.ActiveScreen.ScreenId;
            menu.DispatchAction(MenuActions.PauseSettings);
            Assert.That(menu.Router.ActiveScreen.ScreenId, Is.EqualTo(MenuActions.SettingsScreen));
            controller.RequestClose();
            Assert.That(menu.Router.ActiveScreen.ScreenId, Is.EqualTo(before));
        }

        sealed class HeightOwner : IBlockiverseHeightReset
        {
            public HeightRecovery Recovery { get; set; }
            public int Calls;
            public void ResetHeight() => Calls++;
            public void ApplyStandingEyeHeight(float height) { }
        }

        [Test]
        public void RecoveryRowFollowsTheBoundOriginWithoutReregisteringItsButton()
        {
            var settings = CreateSettings();
            var controller = CreateController(settings);
            var owner = new HeightOwner { Recovery = HeightRecovery.Recalibrate };
            controller.ConfigureHeightReset(owner);
            var root = InstantiateTree();
            controller.AttachForTest(root);
            controller.SetVisible(true, true);
            var reset = root.Q<Button>("bv-setting-reset");
            int callbacks = controller.RegisteredElementCallbackCount;
            Assert.That(reset.text, Is.EqualTo("Recalibrate Height"));
            Assert.That(root.Q<Label>("bv-preferences-help").text, Does.Contain("standard eye level"));
            controller.ResetPlayerHeight();
            Assert.That(owner.Calls, Is.EqualTo(1));
            settings.RealPlayerHeightEnabled = true;
            owner.Recovery = HeightRecovery.None;
            controller.RefreshFromSettings();
            Assert.That(reset.style.display.value, Is.EqualTo(DisplayStyle.None));
            owner.Recovery = HeightRecovery.RestoreOffset;
            controller.RefreshFromSettings();
            Assert.That(reset.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(reset.text, Is.EqualTo("Restore eye offset"));
            Assert.That(controller.RegisteredElementCallbackCount, Is.EqualTo(callbacks));
        }

        VisualElement InstantiateTree()
        {
            VisualTreeAsset tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DocumentPath);
            Assert.That(tree, Is.Not.Null, $"UXML document missing at {DocumentPath}");
            return tree.Instantiate();
        }

        ComfortSettingsScreenController CreateController(BlockiverseComfortSettings settings)
        {
            GameObject gameObject = CreateObject("Comfort Screen Under Test");
            gameObject.AddComponent<UIDocument>();
            ComfortSettingsScreenController controller =
                gameObject.AddComponent<ComfortSettingsScreenController>();
            controller.ConfigureSettings(settings);
            return controller;
        }

        BlockiverseComfortSettings CreateSettings()
        {
            return CreateObject("Comfort Settings").AddComponent<BlockiverseComfortSettings>();
        }

        GameObject CreateObject(string name)
        {
            GameObject target = new(name);
            objectsToDestroy.Add(target);
            return target;
        }
    }
}
