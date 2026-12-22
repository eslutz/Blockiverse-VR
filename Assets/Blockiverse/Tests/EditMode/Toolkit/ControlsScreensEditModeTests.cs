using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.EditMode
{
    public sealed class ControlsScreensEditModeTests
    {
        const string ControlsDocumentPath = "Assets/Blockiverse/UI/Documents/ControlsScreen.uxml";

        sealed class RecordingLogSink : IBlockiverseLogSink
        {
            public readonly List<BlockiverseLogEntry> Entries = new();

            public void Log(BlockiverseLogEntry entry) => Entries.Add(entry);
        }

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

        static VisualElement InstantiateDocument(string path)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            Assert.That(tree, Is.Not.Null, $"Document missing from disk: '{path}'.");
            return tree.Instantiate();
        }

        // The host GameObject stays INACTIVE so the host never runs Awake/OnEnable — no scene
        // scans, no frontend registration. The screen controllers only need Host.MenuController,
        // which is plain field access; the menu controller must be active because its Awake
        // builds the router.
        (UiToolkitMenuHost host, BlockiverseMenuController menuController) CreateMenuStack()
        {
            var controllerObject = new GameObject("Menu Controller Under Test");
            objectsToDestroy.Add(controllerObject);
            BlockiverseMenuController menuController = controllerObject.AddComponent<BlockiverseMenuController>();

            var hostObject = new GameObject("Menu Host Under Test");
            objectsToDestroy.Add(hostObject);
            hostObject.SetActive(false);
            UiToolkitMenuHost host = hostObject.AddComponent<UiToolkitMenuHost>();
            host.Configure(menuController);

            return (host, menuController);
        }

        T CreateScreen<T>(UiToolkitMenuHost host) where T : UiToolkitScreenController
        {
            var screenObject = new GameObject(typeof(T).Name + " Under Test");
            objectsToDestroy.Add(screenObject);
            T screen = screenObject.AddComponent<T>();

            if (host != null)
                screen.ConfigureHost(host);

            return screen;
        }

        [TestCase(BlockiverseControllerRole.Left)]
        [TestCase(BlockiverseControllerRole.Right)]
        public void GuideShowsIdenticalVerbsThenOnlyTheSelectedController(BlockiverseControllerRole hand)
        {
            var (host, menu) = CreateMenuStack();
            var settings = menu.gameObject.AddComponent<BlockiverseComfortSettings>();
            var guide = CreateScreen<ControlsScreenController>(host);
            var root = InstantiateDocument(ControlsDocumentPath);
            guide.AttachForTest(root);
            guide.SetVisible(true, true);
            Assert.That(guide.IsBound, Is.True);
            var body = root.Q(ControlsScreenController.BodyElementName);
            Assert.That(body.childCount, Is.EqualTo(2));
            foreach (var card in body.Children())
            {
                var labels = card.Query<Label>().ToList().ConvertAll(label => label.text);
                Assert.That(labels.Exists(t => t.Contains("Trigger") && t.Contains("Use or select")), Is.True);
                Assert.That(labels.Exists(t => t.Contains("Grip") && t.Contains("Take or mine")), Is.True);
            }
            guide.SetVisible(false, false);
            settings.SingleControllerHand = hand;
            settings.SingleControllerEnabled = true;
            guide.SetVisible(true, true);
            Assert.That(body.childCount, Is.EqualTo(1));
            Assert.That(body[0].name, Is.EqualTo(hand == BlockiverseControllerRole.Left ? "bv-left-guide" : "bv-right-guide"));
            var letters = body[0].Query<Label>(className: "guide-letter").ToList();
            Assert.That(letters.Count, Is.EqualTo(2));
            bool left = hand == BlockiverseControllerRole.Left;
            var upper = letters.Find(l => l.text == (left ? "Y" : "B"));
            var lower = letters.Find(l => l.text == (left ? "X" : "A"));
            Assert.That(upper, Is.Not.Null);
            Assert.That(lower, Is.Not.Null);
            Assert.That(upper.style.top.value.value, Is.LessThan(lower.style.top.value.value));
            // In the player's view both face buttons sit inward of the stick.
            float inward = left ? 1 : -1;
            Assert.That((upper.style.left.value.value - lower.style.left.value.value) * inward, Is.Positive);
            Assert.That(root.Q<Button>("bv-tips").text, Is.Not.Empty);
            guide.SetVisible(false, false);
            settings.SingleControllerEnabled = false;
            guide.SetVisible(true, true);
            Assert.That(body.childCount, Is.EqualTo(2));
        }

        [Test]
        public void ControlsCloseDispatchesTheCanonicalActionAndPops()
        {
            (UiToolkitMenuHost host, BlockiverseMenuController menuController) = CreateMenuStack();
            ControlsScreenController screen = CreateScreen<ControlsScreenController>(host);
            screen.AttachForTest(InstantiateDocument(ControlsDocumentPath));

            menuController.DispatchAction(MenuActions.SettingsOpenControls);

            // Negative control: the route in must land on controls before the click.
            Assert.That(menuController.Router.ActiveScreen.ScreenId, Is.EqualTo(MenuActions.ControlsScreen));
            Assert.That(menuController.Router.IsGamePaused, Is.True);

            screen.RequestClose();

            Assert.That(menuController.Router.ActiveScreen.ScreenId, Is.EqualTo(MenuActions.TitleScreen));
            Assert.That(menuController.Router.ScreenDepth, Is.EqualTo(1));
        }
        [Test]
        public void AControllerAttachedToTheWrongDocumentReportsUnbound()
        {
            var sink = new RecordingLogSink();
            BlockiverseLog.SetSinkForTesting(sink);

            try
            {
                ControlsScreenController screen = CreateScreen<ControlsScreenController>(host: null);
                screen.AttachForTest(new VisualElement());
                Assert.That(screen.IsBound, Is.False);
                Assert.That(sink.Entries, Has.Some.Matches<BlockiverseLogEntry>(
                    entry => entry.Level == LogType.Error),
                    "A failed bind must be loud, not silent.");
            }
            finally
            {
                BlockiverseLog.ResetSinkForTesting();
            }
        }
    }
}
