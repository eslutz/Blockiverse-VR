using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.EditMode
{
    public sealed class WorldManageScreensEditModeTests
    {
        const string LoadWorldDocumentPath = "Assets/Blockiverse/UI/Documents/LoadWorldScreen.uxml";

        static readonly DateTime CreatedUtc = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

        readonly List<UnityEngine.Object> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object target in objectsToDestroy)
                if (target != null)
                    UnityEngine.Object.DestroyImmediate(target);
            objectsToDestroy.Clear();
            BlockiverseRuntimeState.Reset();
        }

        // A detached document has no layout pass. Exercise the native row factory and binder directly.
        static Button Row(VisualElement root, int index)
        {
            var list = root.Q<ListView>("bv-save-list");
            var button = (Button)list.makeItem();
            list.bindItem(button, index);
            return button;
        }

        [Test]
        public void LoadWorldRendersSaveRowsAndSelectsNewestByDefault()
        {
            LoadWorldScreenController screen = CreateLoadWorldScreen(out VisualElement root);

            screen.SetSaves(new[]
            {
                Save("Meadow Home", 12, CreatedUtc.AddDays(10)),
                Save("Old Camp", 3, CreatedUtc.AddDays(1)),
            });

            Button firstRow = Row(root, 0);
            Button secondRow = Row(root, 1);
            var list = root.Q<ListView>("bv-save-list");
            Assert.That(list.itemsSource.Count, Is.EqualTo(2));

            Assert.That(firstRow.text, Does.Contain("Meadow Home"));
            Assert.That(firstRow.text, Does.Contain("Day 12"));
            Assert.That(firstRow.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(secondRow.text, Does.Contain("Old Camp"));
            list.unbindItem(secondRow, 1);
            list.bindItem(secondRow, 0);
            Assert.That(secondRow.name, Is.EqualTo("bv-save-1"));
            Assert.That(secondRow.text, Is.EqualTo(firstRow.text));
            Assert.That(secondRow.ClassListContains("hs-button--selected"), Is.True);
            list.bindItem(secondRow, 1);

            Assert.That(screen.SelectedSave?.Name, Is.EqualTo("Meadow Home"));
            Assert.That(firstRow.ClassListContains("hs-button--selected"), Is.True);
            Assert.That(secondRow.ClassListContains("hs-button--selected"), Is.False);
            Assert.That(screen.PendingRenameText, Is.EqualTo("Meadow Home"));
            Assert.That(root.Q<Button>("bv-load").enabledSelf, Is.True);
            Assert.That(root.Q("bv-selection").enabledSelf, Is.True);
        }

        [Test]
        public void LoadWorldEmptyListDisablesLoadAndDetailsAndCollapsesRows()
        {
            LoadWorldScreenController screen = CreateLoadWorldScreen(out VisualElement root);

            screen.SetSaves(Array.Empty<WorldSaveSummary>());

            Assert.That(screen.SelectedSave, Is.Null);
            Assert.That(root.Q<ListView>("bv-save-list").itemsSource.Count, Is.Zero);
            Assert.That(root.Q("bv-selection").enabledSelf, Is.False);
            Assert.That(root.Q("bv-selection").style.display.value, Is.EqualTo(DisplayStyle.None));

            // Negative control: an entry click on an empty slot must not conjure a selection.
            screen.SelectEntry(0);
            Assert.That(screen.SelectedSave, Is.Null);
        }

        [Test]
        public void CopiedSaveFoldersWithIdenticalMetadataRemainIndependentlySelectable()
        {
            LoadWorldScreenController screen = CreateLoadWorldScreen(out VisualElement root);
            screen.SetSaves(new[]
            {
                new WorldSaveSummary("Home", "33", "survival", "normal", 1, CreatedUtc, CreatedUtc, "A.vxlworld"),
                new WorldSaveSummary("Home", "33", "survival", "normal", 1, CreatedUtc, CreatedUtc, "B.vxlworld")
            });
            screen.SelectEntry(1);
            Assert.That(screen.SelectedSave?.SlotId, Is.EqualTo("B.vxlworld"));
            Assert.That(Row(root, 0).ClassListContains("hs-button--selected"), Is.False);
            Assert.That(Row(root, 1).ClassListContains("hs-button--selected"), Is.True);
        }

        [Test]
        public void LoadWorldSelectionUpdatesSelectedSaveAndHighlight()
        {
            LoadWorldScreenController screen = CreateLoadWorldScreen(out VisualElement root);

            screen.SetSaves(new[]
            {
                Save("World A", 5, CreatedUtc.AddDays(3)),
                Save("World B", 4, CreatedUtc.AddDays(2)),
                Save("World C", 3, CreatedUtc.AddDays(1)),
            });

            // LastPlayed-descending: row 1 = A, row 2 = B, row 3 = C.
            screen.SelectEntry(2);

            Assert.That(screen.SelectedSave?.Name, Is.EqualTo("World C"));
            Assert.That(Row(root, 2).ClassListContains("hs-button--selected"), Is.True);
            Assert.That(Row(root, 0).ClassListContains("hs-button--selected"), Is.False);
            Assert.That(screen.PendingRenameText, Is.EqualTo("World C"));

            // Negative control: clicking an empty slot leaves the selection alone.
            screen.SelectEntry(5);
            Assert.That(screen.SelectedSave?.Name, Is.EqualTo("World C"));
        }

        [Test]
        public void AllSavesShareOneListAndSelectionSurvivesResorting()
        {
            var screen = CreateLoadWorldScreen(out var root);
            var saves = new List<WorldSaveSummary>();
            for (int i = 1; i <= 17; ++i)
                saves.Add(Save("World " + i, i, CreatedUtc.AddDays(i)));
            screen.SetSaves(saves);
            Assert.That(screen.NextName, Is.EqualTo("World 18"));
            Assert.That(root.Q<ListView>("bv-save-list").itemsSource.Count, Is.EqualTo(17));
            screen.SelectEntry(16);
            Assert.That(screen.SelectedSave?.Name, Is.EqualTo("World 1"));
            saves.RemoveAt(1);
            screen.SetSaves(saves);
            Assert.That(screen.NextName, Is.EqualTo("World 2"));
            Assert.That(Row(root, 15).ClassListContains("hs-button--selected"), Is.True);
            Assert.That(root.Q<ListView>("bv-save-list").itemsSource.Count, Is.EqualTo(16));
        }

        [Test]
        public void LoadWorldStatusPushWritesStatusUntilSelectionRefreshes()
        {
            LoadWorldScreenController screen = CreateLoadWorldScreen(out VisualElement root);
            Label status = root.Q<Label>("bv-status");

            screen.SetSaves(new[] { Save("Meadow Home", 12, CreatedUtc.AddDays(10)) });

            ((IUiToolkitStatusScreen)screen).SetStatus("Load failed.");
            Assert.That(status.text, Is.EqualTo("Load failed."));

            // A selection refresh reclaims the shared label, as in the uGUI panel.
            screen.SelectEntry(0);
            Assert.That(status.text, Is.Empty);

            ((IUiToolkitStatusScreen)screen).SetStatus(null);
            Assert.That(status.text, Is.Empty);
        }

        [Test]
        public void SelectedSaveShowSaveRendersMetadataWithCurrentCultureDates()
        {
            CultureInfo previousCulture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            try
            {
                var screen = CreateLoadWorldScreen(out VisualElement root);
                DateTime lastPlayed = new(2026, 6, 10, 12, 0, 0, DateTimeKind.Utc);
                var save = new WorldSaveSummary("Meadow Home", "918273645", "survival", "normal", 4, lastPlayed, CreatedUtc);

                screen.SetSaves(new[] { save });

                Label metadata = root.Q<Label>("bv-metadata");
                Assert.That(metadata.text, Does.Contain(CreatedUtc.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)));
                Assert.That(metadata.text, Does.Contain(lastPlayed.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)));
                Assert.That(metadata.text, Does.Not.Contain("2026-06-01"));
                Assert.That(metadata.text, Does.Contain("918273645"));
                Assert.That(root.Q<TextField>("bv-rename-field").value, Is.EqualTo("Meadow Home"));
                Assert.That(screen.SelectedSave?.Name, Is.EqualTo("Meadow Home"));
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Test]
        public void SelectedSaveMinValueDatesRenderAsDash()
        {
            var screen = CreateLoadWorldScreen(out VisualElement root);
            var save = new WorldSaveSummary(
                "Fresh World", "42", "creative", "easy", 1,
                CreatedUtc.AddDays(1), DateTime.MinValue);

            screen.SetSaves(new[] { save });

            Assert.That(root.Q<Label>("bv-metadata").text, Does.Contain("—"));
        }

        [Test]
        public void SelectedSavePendingRenameTextTracksRenameField()
        {
            var screen = CreateLoadWorldScreen(out VisualElement root);
            var save = new WorldSaveSummary("Meadow Home", "1234", "survival", "normal", 4, CreatedUtc.AddDays(9), CreatedUtc);

            screen.SetSaves(new[] { save });
            Assert.That(screen.PendingRenameText, Is.EqualTo("Meadow Home"));

            root.Q<TextField>("bv-rename-field").value = "Meadow Camp";
            Assert.That(screen.PendingRenameText, Is.EqualTo("Meadow Camp"));

            screen.SetSaves(Array.Empty<WorldSaveSummary>());
            Assert.That(screen.PendingRenameText, Is.Empty);
            Assert.That(screen.SelectedSave, Is.Null);
            Assert.That(root.Q<Label>("bv-metadata").text, Is.Empty);
        }

        [Test]
        public void WorldManageScreensDispatchThroughMenuControllerFrontend()
        {
            GameObject controllerObject = CreateRoot("Menu Controller");
            BlockiverseMenuController menuController = controllerObject.AddComponent<BlockiverseMenuController>();

            GameObject hostRoot = CreateRoot("Toolkit Menus");
            GameObject loadPanel = CreateChild(hostRoot.transform, "LoadWorldScreen Panel");
            loadPanel.AddComponent<UIDocument>();
            LoadWorldScreenController loadScreen = loadPanel.AddComponent<LoadWorldScreenController>();

            UiToolkitMenuHost host = hostRoot.AddComponent<UiToolkitMenuHost>();
            host.Configure(menuController);
            InvokeLifecycle(host, "Awake");

            VisualElement loadRoot = InstantiateDocument(LoadWorldDocumentPath);
            loadScreen.AttachForTest(loadRoot);
            Assert.That(loadScreen.IsBound, Is.True, "Load World controller failed to bind its document.");
            InvokeLifecycle(host, "Start");

            var invoked = new List<string>();
            menuController.ActionRequested += id => invoked.Add(id);

            // No saves: Load must not dispatch, mirroring the disabled uGUI button.
            host.SetSaveList(Array.Empty<WorldSaveSummary>());
            Assert.That(loadRoot.Q("bv-selection").enabledSelf, Is.False);
            loadScreen.RequestLoad();
            Assert.That(invoked, Is.Empty);

            host.SetSaveList(new[] { Save("Meadow Home", 12, CreatedUtc.AddDays(10)) });
            Assert.That(loadScreen.SelectedSave?.Name, Is.EqualTo("Meadow Home"));
            loadScreen.RequestLoad();
            Assert.That(invoked, Is.EqualTo(new[] { MenuActions.LoadWorldLoad }));

            // Cancel is pure routing: it pops the load-world route without forwarding.
            menuController.Router.PushScreen(new ScreenRoute(MenuActions.LoadWorldScreen, pauseGame: true));
            loadScreen.RequestCancel();
            Assert.That(menuController.Router.ActiveScreen.ScreenId, Is.EqualTo(MenuActions.TitleScreen));
            Assert.That(invoked.Count, Is.EqualTo(1));

            menuController.Router.PushScreen(new ScreenRoute(MenuActions.LoadWorldScreen, pauseGame: true));
            Assert.That(loadRoot.Q<Label>("bv-metadata").text, Does.Contain("918273645"));
            loadRoot.Q<TextField>("bv-rename-field").value = "Camp";
            loadScreen.RequestRename();
            Assert.That(menuController.PendingRenameText, Is.EqualTo("Camp"));
            loadScreen.RequestDuplicate();
            loadScreen.RequestDelete();
            Assert.That(menuController.Router.HasModal, Is.True);
            menuController.DispatchAction(MenuActions.ConfirmCancel);
            Assert.That(invoked, Is.EqualTo(new[] { MenuActions.LoadWorldLoad, MenuActions.LoadWorldRename,
                MenuActions.LoadWorldDuplicate }));
            loadScreen.RequestDelete();
            host.SetSaveList(new[] { Save("Other", 2, CreatedUtc) });
            menuController.DispatchAction(MenuActions.ConfirmAccept);
            Assert.That(invoked, Has.Count.EqualTo(3), "A refreshed list cannot redirect deletion.");
            loadScreen.RequestDelete();
            menuController.DispatchAction(MenuActions.ConfirmAccept);
            Assert.That(invoked[3], Is.EqualTo(MenuActions.LoadWorldDeleteRequested));
            Assert.That(menuController.IsActiveScreen(MenuActions.LoadWorldScreen), Is.True);
        }

        static WorldSaveSummary Save(string name, int dayCount, DateTime lastPlayedUtc) =>
            new(name, "918273645", "survival", "normal", dayCount, lastPlayedUtc, CreatedUtc);

        static VisualElement InstantiateDocument(string path)
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            Assert.That(tree, Is.Not.Null, $"UXML document missing at {path}.");
            return tree.Instantiate();
        }

        LoadWorldScreenController CreateLoadWorldScreen(out VisualElement root)
        {
            GameObject panel = CreateRoot("Load World Screen Panel");
            panel.AddComponent<UIDocument>();
            LoadWorldScreenController screen = panel.AddComponent<LoadWorldScreenController>();
            root = InstantiateDocument(LoadWorldDocumentPath);
            screen.AttachForTest(root);
            Assert.That(screen.IsBound, Is.True, "Load World controller failed to bind — element names drifted.");
            return screen;
        }

        GameObject CreateRoot(string name)
        {
            var target = new GameObject(name);
            objectsToDestroy.Add(target);
            return target;
        }

        GameObject CreateChild(Transform parent, string name)
        {
            var target = new GameObject(name);
            target.transform.SetParent(parent, false);
            return target;
        }

        // EditMode never runs MonoBehaviour lifecycle methods; the host's discovery and
        // frontend registration live in Awake/Start, so the integration test invokes them the
        // same way MenuRuntimeWiringEditModeTests starts the menu controller.
        static void InvokeLifecycle(MonoBehaviour behaviour, string methodName)
        {
            MethodInfo method = behaviour
                .GetType()
                .GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, $"{behaviour.GetType().Name}.{methodName} not found.");
            method.Invoke(behaviour, null);
        }
    }
}
