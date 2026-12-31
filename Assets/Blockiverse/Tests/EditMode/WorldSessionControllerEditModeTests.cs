using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.UI;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.EditMode
{
    public sealed class WorldSessionControllerEditModeTests
    {
        GameObject worldObject;
        GameObject sessionObject;
        GameObject menuObject;
        string tempRoot;

        [TearDown]
        public void TearDown()
        {
            if (sessionObject != null)
                Object.DestroyImmediate(sessionObject);
            if (menuObject != null)
                Object.DestroyImmediate(menuObject);
            if (worldObject != null)
                Object.DestroyImmediate(worldObject);
            GameObject sunObject = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
            if (sunObject != null)
                Object.DestroyImmediate(sunObject);
            if (!string.IsNullOrEmpty(tempRoot) && Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
            SetStaticField<string>("savesRoot", null);
            BlockiverseTexturePackLibrary.ResetPackRootForTesting();
        }

        [Test]
        public void AutosaveGateHelpersUseSharedSaveServiceCadence()
        {
            float beforeInterval = WorldSaveService.AutoSaveIntervalSeconds - 0.1f;
            float atInterval = WorldSaveService.AutoSaveIntervalSeconds;

            Assert.That(BlockiverseWorldSessionController.ShouldStartAutoSave(false, atInterval, 0f), Is.False);
            Assert.That(BlockiverseWorldSessionController.ShouldStartAutoSave(true, beforeInterval, 0f), Is.False);
            Assert.That(BlockiverseWorldSessionController.ShouldStartAutoSave(true, atInterval, 0f), Is.True);

            Assert.That(MultiplayerWorldPersistence.ShouldStartHostAutoSave(false, true, atInterval, 0f), Is.False);
            Assert.That(MultiplayerWorldPersistence.ShouldStartHostAutoSave(true, false, atInterval, 0f), Is.False);
            Assert.That(MultiplayerWorldPersistence.ShouldStartHostAutoSave(true, true, beforeInterval, 0f), Is.False);
            Assert.That(MultiplayerWorldPersistence.ShouldStartHostAutoSave(true, true, atInterval, 0f), Is.True);
        }

        [Test]
        public void SuspendActiveSessionForMultiplayerSavesAndClearsSinglePlayerAutosaveTarget()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-session-controller-" + System.Guid.NewGuid().ToString("N"));
            string savePath = Path.Combine(tempRoot, "Single Player.vxlworld");

            CreativeWorldManager worldManager = CreateWorldManager();
            BlockiverseWorldSessionController controller = CreateSessionController(worldManager);
            InvokePrivateMethod(controller, "BindSaveTarget", savePath, "Single Player");

            Assert.That(controller.HasActiveSession, Is.True);

            bool suspended = controller.TrySuspendActiveSessionForMultiplayer(out string failureReason);

            Assert.That(suspended, Is.True, failureReason);
            Assert.That(controller.CurrentSavePath, Is.Null);
            Assert.That(controller.HasActiveSession, Is.False);
            Assert.That(Directory.Exists(savePath), Is.True);
        }

        [Test]
        public void FailedSuspendKeepsTheWorldActiveAndLogsTheSaveStepWithoutAPath()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-session-controller-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            string path = Path.Combine(tempRoot, "private-slot.vxlworld");
            File.WriteAllText(path, "occupied");
            var controller = CreateSessionController(CreateWorldManager());
            InvokePrivateMethod(controller, "BindSaveTarget", path, "Airborne");
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(
                @"^\[Blockiverse\]\[Persistence\] Failed to save world session name=Airborne exception=IOException stage=open hresult=0x[0-9A-F]{8}$"));
            Assert.That(controller.TrySuspendActiveSessionForMultiplayer(out _), Is.False);
            Assert.That(controller.HasActiveSession, Is.True);
            Assert.That(controller.CurrentSavePath, Is.EqualTo(path));
            Assert.That(File.ReadAllText(path), Is.EqualTo("occupied"));
        }

        [Test]
        public void ApplicationPauseSavesActiveSinglePlayerSession()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-session-controller-" + System.Guid.NewGuid().ToString("N"));
            string savePath = Path.Combine(tempRoot, "Paused Single Player.vxlworld");

            CreativeWorldManager worldManager = CreateWorldManager();
            BlockiverseWorldSessionController controller = CreateSessionController(worldManager);
            InvokePrivateMethod(controller, "BindSaveTarget", savePath, "Paused Single Player");
            var editedPosition = new BlockPosition(2, 2, 2);
            worldManager.World.SetBlock(editedPosition, BlockRegistry.LumenQuartzCluster);

            InvokeUnityMessage(controller, "OnApplicationPause", true);

            WorldLoadResult result = new WorldSaveService().Load(savePath);
            Assert.That(result.Success, Is.True, result.Error);
            VoxelWorld loaded = WorldSaveGeneration.Regenerate(result.Data).World;
            Assert.That(loaded.TerrainRevision, Is.EqualTo(worldManager.World.TerrainRevision));
            result.ApplyTo(loaded);
            Assert.That(loaded.GetBlock(editedPosition), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
        }

        [TestCase(MenuActions.PauseReturnToTitle)]
        [TestCase(MenuActions.DeathReturnToTitle)]
        public void FailedSaveKeepsTheActiveWorldAndDoesNotReturnToTitle(string action)
        {
            BlockiverseMenuController menu = CreateMenuController();
            var session = menu.GetComponent<BlockiverseWorldSessionController>();
            session.Configure(menu, null);
            SetPrivateField(session, "currentSavePath", "unsaved.vxlworld");
            SetPrivateField(session, "currentWorldName", "Unsaved");
            menu.EnterGameplay();
            menu.OnMenuPressed();
            menu.DispatchAction(action);
            if (action == MenuActions.PauseReturnToTitle)
                menu.DispatchAction(MenuActions.ConfirmAccept);

            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.False);
            Assert.That(session.CurrentSavePath, Is.EqualTo("unsaved.vxlworld"));
            Assert.That(menu.Router.InputTarget, Is.EqualTo(MenuActions.ErrorModal));
            menu.DispatchAction(MenuActions.ErrorClose);
            Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
        }

        [Test]
        public void OpeningMenuReportsCompletionOnlyAfterTheSnapshotWasWritten()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-session-controller-" + System.Guid.NewGuid().ToString("N"));
            string savePath = Path.Combine(tempRoot, "Pause Save.vxlworld");

            CreativeWorldManager worldManager = CreateWorldManager();
            BlockiverseMenuController menuController = CreateMenuControllerWithRecordedStatuses(out StatusRecordingFrontend frontend);
            BlockiverseWorldSessionController controller = CreateSessionController(worldManager, menuController);
            InvokePrivateMethod(controller, "BindSaveTarget", savePath, "Pause Save");

            SetPrivateField(menuController, "sessionController", controller);
            menuController.EnterGameplay();
            menuController.OnMenuPressed();
            Assert.That(frontend.Statuses[MenuActions.PauseScreen], Is.EqualTo(UiText.Get("ui.menu.saving")));
            menuController.DispatchAction(MenuActions.PauseSettings);
            InvokePrivateMethod(controller, "WaitForAutoSave");
            InvokeUnityMessage(menuController, "Update");
            Assert.That(menuController.IsActiveScreen(MenuActions.SettingsScreen), Is.True);
            menuController.CloseSettingsScreen();
            Assert.That(menuController.IsActiveScreen(MenuActions.PauseScreen), Is.True);
            Assert.That(frontend.Statuses[MenuActions.PauseScreen], Does.Match(@"^Saved \d{2}:\d{2}$"));
            Assert.That(Directory.Exists(savePath), Is.True);
        }

        [Test]
        public void OpeningMenuDuringAWritePersistsTheNewestSnapshotInOrder()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-save-writer-" + System.Guid.NewGuid().ToString("N"));
            string savePath = Path.Combine(tempRoot, "Reopened Menu.vxlworld");
            var world = CreateWorldManager().World;
            var service = new WorldSaveService();
            var edited = new BlockPosition(2, 2, 2);
            using var started = new System.Threading.ManualResetEventSlim();
            using var finish = new System.Threading.ManualResetEventSlim();
            int writes = 0;
            var writer = new WorldSaveWriter(snapshot =>
            {
                if (System.Threading.Interlocked.Increment(ref writes) == 1)
                {
                    started.Set();
                    if (!finish.Wait(15000)) throw new System.TimeoutException("Waiting for the second snapshot.");
                }
                service.Save(snapshot);
            });
            var first = writer.Enqueue(service.CaptureSnapshot(savePath, "Original", world));
            try
            {
                Assert.That(started.Wait(10000), Is.True);
                world.SetBlock(edited, BlockRegistry.Graystone);
                var second = writer.Enqueue(service.CaptureSnapshot(savePath, "Intermediate", world));
                world.SetBlock(edited, BlockRegistry.LumenQuartzCluster);
                var third = writer.Enqueue(service.CaptureSnapshot(savePath, "Latest", world));
                Assert.That(second, Is.SameAs(first));
                Assert.That(third, Is.SameAs(first));
                Assert.That(third.IsCompleted, Is.False);
                Assert.That(writes, Is.EqualTo(1));
                Assert.Throws<System.InvalidOperationException>(() =>
                    writer.Enqueue(service.CaptureSnapshot(savePath + "-other", "Different", world)));
            }
            finally
            {
                finish.Set();
                first.GetAwaiter().GetResult();
            }
            Assert.That(writes, Is.EqualTo(2));
            WorldLoadResult result = service.Load(savePath);
            Assert.That(result.Success, Is.True, result.Error);
            var loaded = WorldSaveGeneration.Regenerate(result.Data).World;
            result.ApplyTo(loaded);
            Assert.That(loaded.GetBlock(edited), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
        }

        [Test]
        public void FailedWriteDoesNotPoisonTheNextRequest()
        {
            int writes = 0;
            var writer = new WorldSaveWriter(_ =>
            {
                if (++writes == 1) throw new IOException("Storage unavailable");
            });
            var snapshot = new WorldSaveService().CaptureSnapshot("TestSlot", "Test", CreateWorldManager().World);
            var failed = writer.Enqueue(snapshot);
            Assert.Throws<IOException>(() => failed.GetAwaiter().GetResult());
            Assert.That(writer.Enqueue(snapshot).GetAwaiter().GetResult(), Is.GreaterThan(System.DateTime.MinValue));
            Assert.That(writes, Is.EqualTo(2));
        }

        [Test]
        public void AutoSaveCompletionReportsStatusOnPauseMenu()
        {
            CreativeWorldManager worldManager = CreateWorldManager();
            BlockiverseMenuController menuController = CreateMenuControllerWithRecordedStatuses(out StatusRecordingFrontend frontend);
            BlockiverseWorldSessionController controller = CreateSessionController(worldManager, menuController);
            menuController.EnterGameplay();
            menuController.OnMenuPressed();
            var written = new System.DateTime(2026, 12, 21, 19, 23, 45);
            SetPrivateField(controller, "autoSaveTask", Task.FromResult(written));
            SetPrivateField(controller, "autoSaveWorldName", "Autosave Success");
            InvokePrivateMethod(controller, "CompleteAutoSaveIfReady");
            Assert.That(frontend.Statuses[MenuActions.PauseScreen], Is.EqualTo("Saved 19:23"));

            SetPrivateField(controller, "autoSaveTask", Task.FromException<System.DateTime>(new IOException("autosave failed")));
            SetPrivateField(controller, "autoSaveWorldName", "Autosave Failure");
            LogAssert.Expect(LogType.Error, "[Blockiverse][Persistence] Failed to autosave world session name=Autosave Failure exception=IOException");
            InvokePrivateMethod(controller, "CompleteAutoSaveIfReady");
            Assert.That(frontend.Statuses[MenuActions.PauseScreen], Is.EqualTo(
                BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusSaveFailed)));
        }

        [Test]
        public void SuspendActiveSessionForMultiplayerKeepsTargetWhenCurrentWorldCannotBeSaved()
        {
            const string savePath = "/tmp/blockiverse-unsaved-session.vxlworld";
            sessionObject = new GameObject("Session Controller");
            BlockiverseWorldSessionController controller = sessionObject.AddComponent<BlockiverseWorldSessionController>();
            SetPrivateField(controller, "currentSavePath", savePath);
            SetPrivateField(controller, "currentWorldName", "Unsaved Session");

            bool suspended = controller.TrySuspendActiveSessionForMultiplayer(out string failureReason);

            Assert.That(suspended, Is.False);
            Assert.That(failureReason, Is.Not.Empty);
            Assert.That(controller.CurrentSavePath, Is.EqualTo(savePath));
            Assert.That(controller.HasActiveSession, Is.True);
        }

        [TestCase("manual")]
        [TestCase("pause")]
        [TestCase("autosave")]
        [TestCase("quit")]
        [TestCase("new terrain")]
        public void LostWorldCannotReplaceASinglePlayerSave(string trigger)
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-session-controller-" + System.Guid.NewGuid().ToString("N"));
            SetStaticField("savesRoot", tempRoot);
            string savePath = Path.Combine(tempRoot, "Original.vxlworld");
            var marker = new BlockPosition(4, 10, 4);
            VoxelWorld original = CreateFlatBuilderWorld(seed: 4401);
            original.SetBlock(marker, BlockRegistry.LumenQuartzCluster);
            var storage = new WorldSaveService();
            storage.Save(savePath, "Original", original, gameMode: "creative", worldPreset: "flat_builder");
            CreativeWorldManager first = CreateWorldManager();
            BlockiverseWorldSessionController session = CreateSessionController(first);
            Assert.That(session.LoadSave(savePath), Is.True);
            Assert.That(first.World.GetBlock(marker), Is.EqualTo(BlockRegistry.LumenQuartzCluster));

            if (trigger == "new terrain")
                first.InitializeDefaultWorld();
            else
            {
                Object.DestroyImmediate(worldObject);
                CreateWorldManager();
            }

            switch (trigger)
            {
                case "autosave":
                    SetPrivateField(session, "lastSaveTime", -WorldSaveService.AutoSaveIntervalSeconds - 1f);
                    InvokeUnityMessage(session, "Update");
                    InvokePrivateMethod(session, "WaitForAutoSave");
                    break;
                case "pause":
                    InvokeUnityMessage(session, "OnApplicationPause", true);
                    break;
                case "quit":
                    InvokeUnityMessage(session, "OnApplicationQuit");
                    break;
                default:
                    Assert.That(session.SaveCurrentWorld(), Is.False);
                    break;
            }

            WorldLoadResult disk = storage.Load(savePath);
            Assert.That(disk.Success, Is.True, disk.Error);
            Assert.That(disk.Data.Seed, Is.EqualTo(original.Seed));
            VoxelWorld restored = CreateFlatBuilderWorld(original.Seed);
            disk.ApplyTo(restored);
            Assert.That(restored.GetBlock(marker), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
            Assert.That(session.CurrentSavePath, Is.EqualTo(savePath));
            Assert.That(session.LoadSave(savePath), Is.EqualTo(trigger == "new terrain"),
                "A destroyed world needs explicit reconfiguration before loading.");
        }

        [Test]
        public void SuspendAndQuitCannotPublishThePendingLandingPose()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-deferred-" + System.Guid.NewGuid().ToString("N"));
            SetStaticField("savesRoot", tempRoot);
            string path = Path.Combine(tempRoot, "Deferred.vxlworld");
            var service = new WorldSaveService();
            var pose = new SavedPlayerState
            {
                PositionX = 12.5f, PositionY = 10, PositionZ = 7.5f, YawDegrees = 90,
                Health = 73, Hunger = 41, Thirst = 28, Stamina = 66
            };
            service.Save(path, "Deferred", CreateFlatBuilderWorld(4401), gameMode: "creative",
                worldPreset: WorldPresetIds.FlatBuilder, extras: new WorldSaveExtras { PlayerState = pose });
            var manifest = Path.Combine(path, "manifest.json");
            string before = File.ReadAllText(manifest);
            var loaded = service.Load(path);
            Assert.That(loaded.Success, Is.True, loaded.Error);
            var session = CreateSessionController(CreateWorldManager());
            InvokePrivateMethod(session, "BeginWorldTransition");
            InvokePrivateMethod(session, "ApplyLoadedWorld", path, loaded, WorldSaveGeneration.Regenerate(loaded.Data), true);
            Assert.That(session.CurrentSavePath, Is.EqualTo(path));

            InvokeUnityMessage(session, "OnApplicationPause", true);
            InvokeUnityMessage(session, "OnApplicationQuit");
            Assert.That(session.SaveCurrentWorld(), Is.False);
            InvokeUnityMessage(session, "OnDisable");
            Assert.That(session.HasActiveSession, Is.False);
            InvokeUnityMessage(session, "OnApplicationQuit");
            Assert.That(File.ReadAllText(manifest), Is.EqualTo(before));
            var saved = service.Load(path).Data.PlayerState;
            Assert.That(saved.PositionX, Is.EqualTo(pose.PositionX));
            Assert.That(saved.PositionY, Is.EqualTo(pose.PositionY));
            Assert.That(saved.PositionZ, Is.EqualTo(pose.PositionZ));
            Assert.That(saved.YawDegrees, Is.EqualTo(pose.YawDegrees));
        }

        [Test]
        public void LoadSaveRestoresSavedWorldAndEntersActiveSession()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-session-controller-" + System.Guid.NewGuid().ToString("N"));
            SetStaticField("savesRoot", tempRoot);
            string library = Path.Combine(tempRoot, "packs");
            BlockiverseTexturePackLibrary.SetPackRootForTesting(library);
            string savePath = Path.Combine(tempRoot, "Loaded World.vxlworld");
            var editedPosition = new BlockPosition(4, 10, 4);

            VoxelWorld savedWorld = CreateFlatBuilderWorld(seed: 4401);
            savedWorld.SetBlock(editedPosition, BlockRegistry.LumenQuartzCluster);
            new WorldSaveService().Save(
                savePath,
                "Loaded World",
                savedWorld,
                gameMode: "creative",
                worldPreset: "flat_builder",
                textureSet: "ai_simplified");

            CreativeWorldManager worldManager = CreateWorldManager();
            BlockiverseMenuController menuController = CreateMenuController();
            BlockiverseWorldSessionController controller = CreateSessionController(worldManager, menuController);

            bool loaded = controller.LoadSave(savePath);

            Assert.That(loaded, Is.True);
            Assert.That(controller.HasActiveSession, Is.True);
            Assert.That(controller.CurrentSavePath, Is.EqualTo(savePath));
            Assert.That(worldManager.World.GetBlock(editedPosition), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
            Assert.That(worldManager.GameMode, Is.EqualTo(WorldGameMode.Creative));
            Assert.That(worldManager.TextureSet, Is.EqualTo(BlockTextureSetIds.Grove));
            Assert.That(menuController.Router.ActiveScreen.ScreenId, Is.EqualTo(MenuActions.GameplayHudScreen));

            // A temporary fallback must never overwrite the player's original selection.
            Assert.That(controller.SaveCurrentWorld(), Is.True);
            Assert.That(new WorldSaveService().Load(savePath).Data.TextureSet, Is.EqualTo("ai_simplified"));
            const string archiveId = "archive_ai_simplified";
            string archive = Directory.CreateDirectory(Path.Combine(library, archiveId)).FullName;
            File.WriteAllText(Path.Combine(archive, BlockiverseTexturePackLibrary.ManifestFileName),
                "{\"formatVersion\":1,\"packId\":\"archive_ai_simplified\",\"displayName\":\"Archive\"," +
                "\"tilePixels\":32,\"baseTextureSet\":\"enhanced\"}");
            Assert.That(controller.LoadSave(savePath), Is.True);
            Assert.That(worldManager.TextureSet, Is.EqualTo(BlockiverseTextureSelection.ForPack(archiveId)));
            Assert.That(worldManager.RequestedTextureSet, Is.EqualTo("ai_simplified"));
            var preference = BlockiverseTexturePackPreferences.Token;
            try
            {
                BlockiverseTexturePackPreferences.Token = BlockiverseTextureSelection.ForPack(archiveId);
                var config = new NewWorldConfig();
                Assert.That(config.TextureSet, Is.EqualTo(BlockiverseTextureSelection.ForPack(archiveId)));
                Assert.That(config.TextureName, Is.EqualTo("Archive"));
                config.CycleTextureSet();
                Assert.That(config.TextureSet, Is.EqualTo(BlockTextureSetIds.Grove));
                Assert.That(worldManager.RequestedTextureSet, Is.EqualTo("ai_simplified"));
            }
            finally { BlockiverseTexturePackPreferences.Token = preference; }
            Assert.That(controller.SaveCurrentWorld(), Is.True);
            Assert.That(new WorldSaveService().Load(savePath).Data.TextureSet, Is.EqualTo("ai_simplified"));
        }

        [Test]
        public void ContinueLatestSaveLoadsMostRecentlyModifiedSlot()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-session-controller-" + System.Guid.NewGuid().ToString("N"));
            SetStaticField("savesRoot", tempRoot);
            string oldPath = Path.Combine(tempRoot, "Old World.vxlworld");
            string latestPath = Path.Combine(tempRoot, "Latest World.vxlworld");
            var editedPosition = new BlockPosition(5, 10, 5);

            VoxelWorld oldWorld = CreateFlatBuilderWorld(seed: 5101);
            oldWorld.SetBlock(editedPosition, BlockRegistry.Graystone);
            VoxelWorld latestWorld = CreateFlatBuilderWorld(seed: 5102);
            latestWorld.SetBlock(editedPosition, BlockRegistry.Glowwick);

            new WorldSaveService().Save(oldPath, "Old World", oldWorld, gameMode: "creative", worldPreset: "flat_builder");
            new WorldSaveService().Save(latestPath, "Latest World", latestWorld, gameMode: "creative", worldPreset: "flat_builder");
            WriteManifestModifiedAt(oldPath, System.DateTime.UtcNow.AddDays(-1));
            WriteManifestModifiedAt(latestPath, System.DateTime.UtcNow.AddDays(1));

            CreativeWorldManager worldManager = CreateWorldManager();
            BlockiverseMenuController menuController = CreateMenuController();
            BlockiverseWorldSessionController controller = CreateSessionController(worldManager, menuController);

            InvokePrivateMethod(controller, "ContinueLatestSave");

            Assert.That(controller.HasActiveSession, Is.True);
            Assert.That(controller.CurrentSavePath, Is.EqualTo(latestPath));
            Assert.That(worldManager.World.GetBlock(editedPosition), Is.EqualTo(BlockRegistry.Glowwick));
            Assert.That(menuController.Router.ActiveScreen.ScreenId, Is.EqualTo(MenuActions.GameplayHudScreen));
        }

        [Test]
        public void DetailsSaveResolutionUsesSummaryKeyWhenDisplayNamesCollide()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-save-details-" + System.Guid.NewGuid().ToString("N"));
            SetStaticField("savesRoot", tempRoot);
            string firstPath = Path.Combine(tempRoot, "A Shared Name.vxlworld");
            string secondPath = Path.Combine(tempRoot, "B Shared Name.vxlworld");

            new WorldSaveService().Save(firstPath, "Shared Name", CreateFlatBuilderWorld(seed: 6101), gameMode: "creative", worldPreset: "flat_builder");
            new WorldSaveService().Save(secondPath, "Shared Name", CreateFlatBuilderWorld(seed: 6102), gameMode: "creative", worldPreset: "flat_builder");

            CreativeWorldManager worldManager = CreateWorldManager();
            BlockiverseMenuController menuController = CreateMenuController();
            BlockiverseWorldSessionController controller = CreateSessionController(worldManager, menuController);
            controller.RefreshSaveList();
            WorldSaveService.WorldSaveInfo secondInfo = FindSaveInfo(secondPath);
            var selected = new WorldSaveSummary(
                secondInfo.Manifest.WorldName,
                secondInfo.Manifest.Seed.ToString(),
                secondInfo.Manifest.GameMode,
                secondInfo.Manifest.Difficulty,
                dayCount: 1,
                lastPlayedUtc: System.DateTime.Parse(secondInfo.Manifest.ModifiedAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind),
                createdUtc: System.DateTime.Parse(secondInfo.Manifest.CreatedAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind));

            object[] args = { selected, null };
            MethodInfo resolver = typeof(BlockiverseWorldSessionController).GetMethod(
                "TryResolveSavePath",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(resolver, Is.Not.Null);

            bool resolved = (bool)resolver.Invoke(controller, args);

            Assert.That(resolved, Is.True);
            Assert.That(args[1], Is.EqualTo(secondPath));

            var row = new WorldSaveSummary(selected.Name, selected.Seed, selected.GameMode, selected.Difficulty,
                selected.DayCount, selected.LastPlayedUtc, selected.CreatedUtc, Path.GetFileName(secondPath));
            object[] pinned = { row, null };
            Assert.That((bool)resolver.Invoke(controller, pinned), Is.True);
            Assert.That(pinned[1], Is.EqualTo(secondPath));
            Directory.Move(secondPath, Path.Combine(tempRoot, "Moved.vxlworld"));
            Assert.That((bool)resolver.Invoke(controller, pinned), Is.False,
                "A stale row cannot fall back to a different same-named world.");
            Assert.That(pinned[1], Is.Null);
            new WorldSaveService().Save(secondPath, "Shared Name", CreateFlatBuilderWorld(seed: 6103),
                gameMode: "creative", worldPreset: "flat_builder");
            Assert.That((bool)resolver.Invoke(controller, pinned), Is.False,
                "The folder now belongs to a different world.");
            Assert.That(pinned[1], Is.Null);
        }

        [Test]
        public void LoadSaveFailureOnLoadWorldScreenUsesVisiblePanelStatus()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-session-controller-" + System.Guid.NewGuid().ToString("N"));
            SetStaticField("savesRoot", tempRoot);
            string missingPath = Path.Combine(tempRoot, "Missing World.vxlworld");

            CreativeWorldManager worldManager = CreateWorldManager();
            BlockiverseMenuController menuController = CreateMenuControllerWithRecordedStatuses(out StatusRecordingFrontend frontend);
            BlockiverseWorldSessionController controller = CreateSessionController(worldManager, menuController);
            menuController.Router.PushScreen(new ScreenRoute(MenuActions.LoadWorldScreen, pauseGame: true));

            bool loaded = controller.LoadSave(missingPath);

            Assert.That(loaded, Is.False);
            Assert.That(frontend.Statuses[MenuActions.LoadWorldScreen], Does.Contain("Failed to load:"));
            // The whole point of the branch: with the load screen routed, the failure must not
            // be written to the title screen the player cannot see.
            Assert.That(frontend.Statuses.ContainsKey(MenuActions.TitleScreen), Is.False);
        }

        // Re-homed from MenuRuntimeWiringEditModeTests.WorldDetailsMetadataFormatsDatesWithCurrentCulture.
        // It never touched a uGUI object — it called a static that happened to live on the uGUI
        // world-details panel and now lives in WorldSaveMetadataText. The property is that saved
        // timestamps render in the player's locale rather than in the invariant round-trip form
        // the manifest stores them in, which only a non-en culture can distinguish.
        [Test]
        public void WorldDetailsMetadataFormatsDatesWithCurrentCulture()
        {
            CultureInfo previousCulture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            try
            {
                System.DateTime created = new(2026, 6, 1, 12, 0, 0, System.DateTimeKind.Utc);
                System.DateTime lastPlayed = new(2026, 6, 10, 12, 0, 0, System.DateTimeKind.Utc);
                var save = new WorldSaveSummary(
                    "Meadow Home",
                    "1234",
                    "survival",
                    "normal",
                    4,
                    lastPlayed,
                    created);

                string metadata = WorldSaveMetadataText.Build(save);

                Assert.That(metadata, Does.Contain(created.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)));
                Assert.That(metadata, Does.Contain(lastPlayed.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)));
                Assert.That(metadata, Does.Not.Contain("2026-06-01"));
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Test]
        public void DetailsOperationsRequireARealSiblingSaveAndKeepTheOriginalDuringDuplication()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-save-actions-" + System.Guid.NewGuid().ToString("N"));
            string source = Path.Combine(tempRoot, "Home.vxlworld");
            string duplicate = Path.Combine(tempRoot, "Copy.vxlworld");
            string renamed = Path.Combine(tempRoot, "River.vxlworld");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "manifest.json"), "{}");
            Assert.That(WorldSaveService.TryRenameSave(source, renamed, "River"), Is.False);
            Assert.That(WorldSaveService.TryDuplicateSave(source, duplicate, "Copy"), Is.False);
            Assert.That(WorldSaveService.TryDeleteSave(source), Is.False);
            Assert.That(Directory.Exists(source), Is.True);
            Assert.That(Directory.Exists(duplicate) || Directory.Exists(renamed), Is.False);

            var service = new WorldSaveService();
            Assert.Throws<IOException>(() => service.Save(source, "Bad", CreateFlatBuilderWorld(seed: 6104),
                gameMode: "creative", worldPreset: "flat_builder"));
            Assert.That(File.ReadAllText(Path.Combine(source, "manifest.json")), Is.EqualTo("{}"));
            source = Path.Combine(tempRoot, "Valid.vxlworld");
            service.Save(source, "Home", CreateFlatBuilderWorld(seed: 6104),
                gameMode: "creative", worldPreset: "flat_builder");
            Assert.That(WorldSaveService.TryDuplicateSave(source, Path.Combine(source, "Nested.vxlworld"), "Bad"), Is.False);
            Assert.That(WorldSaveService.TryDuplicateSave(source, duplicate, "Copy"), Is.True);
            Assert.That(WorldSaveService.TryRenameSave(source, duplicate, "Occupied"), Is.False);
            Assert.That(service.Load(duplicate).Data.WorldName, Is.EqualTo("Copy"));
            Assert.That(service.Load(source).Data.WorldName, Is.EqualTo("Home"));
            Assert.That(WorldSaveService.TryRenameSave(duplicate, renamed, "River"), Is.True);
            Assert.That(service.Load(renamed).Data.WorldName, Is.EqualTo("River"));
            Assert.That(WorldSaveService.EnumerateSaves(tempRoot), Has.Count.EqualTo(2));
            Assert.That(WorldSaveService.TryDeleteSave(renamed), Is.True);
            Assert.That(service.Load(source).Success, Is.True);
            Assert.That(Directory.GetDirectories(tempRoot), Is.EquivalentTo(new[] { source,
                Path.Combine(tempRoot, "Home.vxlworld") }), "The corrupt slot must stay untouched.");
        }

        [TestCase(null)]
        [TestCase("invalid")]
        [TestCase("00000000000000000000000000000000")]
        public void WorldProfileScopeSurvivesLegacyLoadResaveAndRenameWhileCopiesAreIndependent(string legacy)
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-profiles-" + System.Guid.NewGuid().ToString("N"));
            string source = Path.Combine(tempRoot, "Home.vxlworld");
            string duplicate = Path.Combine(tempRoot, "Copy.vxlworld");
            string renamed = Path.Combine(tempRoot, "River.vxlworld");
            var service = new WorldSaveService();
            var world = CreateFlatBuilderWorld(seed: 6104);
            void Save() => service.Save(source, "Home", world, gameMode: "creative", worldPreset: "flat_builder");
            Save();
            var first = service.Load(source).Data.ProfileScope;
            Assert.That(System.Guid.ParseExact(first, "N"), Is.Not.EqualTo(System.Guid.Empty));
            Save();
            Assert.That(service.Load(source).Data.ProfileScope, Is.EqualTo(first));
            string file = Path.Combine(source, "manifest.json");
            string original = File.ReadAllText(file);
            string old = legacy != null ? original.Replace(first, legacy) :
                System.Text.RegularExpressions.Regex.Replace(original, @"""ProfileScope""\s*:\s*""[^""]*""\s*,", "");
            Assert.That(old, Is.Not.EqualTo(original));
            File.WriteAllText(file, old);
            var scope = service.Load(source).Data.ProfileScope;
            Assert.That(System.Guid.ParseExact(scope, "N"), Is.Not.EqualTo(System.Guid.Empty));
            Assert.That(service.Load(source).Data.ProfileScope, Is.EqualTo(scope));
            Assert.That(WorldSaveService.EnumerateSaves(tempRoot), Has.Count.EqualTo(1));
            Assert.That(File.ReadAllText(file), Is.EqualTo(old));
            Save();
            Assert.That(service.Load(source).Data.ProfileScope, Is.EqualTo(scope));
            Assert.That(WorldSaveService.TryDuplicateSave(source, duplicate, "Copy"), Is.True);
            Assert.That(service.Load(duplicate).Data.ProfileScope, Is.Not.EqualTo(scope));
            Assert.That(WorldSaveService.TryRenameSave(source, renamed, "River"), Is.True);
            Assert.That(service.Load(renamed).Data.ProfileScope, Is.EqualTo(scope));
        }

        [Test]
        public void WorldSaveSlotServiceSanitizesDirectoriesButPreservesDisplayNames()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "blockiverse-save-slots-" + System.Guid.NewGuid().ToString("N"));

            (string firstPath, string firstName) = WorldSaveSlotService.AllocateSavePath(tempRoot, "Bad/Name");
            Directory.CreateDirectory(firstPath);
            (string secondPath, string secondName) = WorldSaveSlotService.AllocateSavePath(tempRoot, "Bad/Name");
            (string unicodePath, string unicodeName) = WorldSaveSlotService.AllocateSavePath(tempRoot, "Café Village");

            Assert.That(firstName, Is.EqualTo("Bad/Name"));
            Assert.That(Path.GetFileName(firstPath), Is.EqualTo("Bad_Name.vxlworld"));
            Assert.That(secondName, Is.EqualTo("Bad/Name (2)"));
            Assert.That(Path.GetFileName(secondPath), Is.EqualTo("Bad_Name (2).vxlworld"));
            Assert.That(unicodeName, Is.EqualTo("Café Village"));
            Assert.That(WorldSaveSlotService.SanitizeFileName("con"), Is.EqualTo("_con"));
            Assert.That(WorldSaveSlotService.SanitizeFileName("COM9.world"), Is.EqualTo("_COM9.world"));
            Assert.That(WorldSaveSlotService.SanitizeFileName("COM10"), Is.EqualTo("COM10"));
            Assert.That(WorldSaveSlotService.SanitizeFileName(new string('x', 4096)), Has.Length.LessThan(100));
            Assert.That(Path.GetFileName(unicodePath), Is.EqualTo("Caf_ Village.vxlworld"));
        }

        [Test]
        public void WorldSaveGenerationOwnsMenuSeedAndSizeMapping()
        {
            Assert.That(WorldSaveGeneration.FoldSeed(0x0000000100000002UL), Is.EqualTo(3));
            Assert.That(WorldSaveGeneration.SizeFor("small"), Is.EqualTo((192, 192)));
            Assert.That(WorldSaveGeneration.SizeFor("medium"), Is.EqualTo((256, 256)));
            Assert.That(WorldSaveGeneration.SizeFor("large"), Is.EqualTo((384, 384)));
            Assert.That(WorldSaveGeneration.SizeFor("x_large"), Is.EqualTo((512, 512)));
            Assert.That(WorldSaveGeneration.SizeFor("unknown"), Is.EqualTo((192, 192)));
        }

        [Test]
        public void NewSurvivalWorldUsesTheTerrainAwareCenterSpawn()
        {
            GeneratedCreativeWorld generated = WorldSaveGeneration.GenerateNewWorld(
                WorldPresetIds.SurvivalTerrain, seed: 6401, width: 32, depth: 48);

            BlockPosition expected = SurvivalSpawnResolver.Resolve(seed: 6401, width: 32, height: 96, depth: 48);
            Assert.That(generated.Settings.SpawnPosition, Is.EqualTo(expected),
                "New worlds must keep the centered spawn aligned to the surrounding generated terrain.");
        }

        CreativeWorldManager CreateWorldManager()
        {
            worldObject = new GameObject("World Manager");
            worldObject.SetActive(false);
            CreativeWorldManager manager = worldObject.AddComponent<CreativeWorldManager>();
            BlockiverseWorldPresentation.Attach(manager, null, -1)
                .ConfigureBlockTextureAtlases(BlockTextureSetIds.All, LoadBlockTextureSetAtlases());
            manager.InitializeDefaultWorld();
            return manager;
        }

        static Texture2D[] LoadBlockTextureSetAtlases()
        {
            string[] textureSetIds = BlockTextureSetIds.All;
            var atlases = new Texture2D[textureSetIds.Length];
            for (int i = 0; i < textureSetIds.Length; i++)
            {
                string path = BlockVisualAtlas.AtlasPathForTextureSet(textureSetIds[i]);
                atlases[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                Assert.That(atlases[i], Is.Not.Null, $"Missing block atlas for texture set {textureSetIds[i]} at {path}.");
            }

            return atlases;
        }

        BlockiverseWorldSessionController CreateSessionController(
            CreativeWorldManager worldManager,
            BlockiverseMenuController menuController = null)
        {
            sessionObject = new GameObject("Session Controller");
            BlockiverseWorldSessionController controller = sessionObject.AddComponent<BlockiverseWorldSessionController>();
            controller.Configure(menuController, worldManager);
            return controller;
        }

        BlockiverseMenuController CreateMenuController()
        {
            menuObject = new GameObject("Menu Controller");
            BlockiverseMenuController controller = menuObject.AddComponent<BlockiverseMenuController>();
            InvokeUnityMessage(controller, "Start");
            return controller;
        }

        // These three status tests used to read the text off a uGUI panel object wired through
        // BlockiverseMenuController.Configure. Both are gone; the behaviour is not. What is
        // actually under test is that the session layer's status reaches the SCREEN THE PLAYER
        // IS LOOKING AT — a pause save reports on the pause screen, a load failure on the load
        // screen — so the assertion moved to the push the controller makes, which is the only
        // thing it ever controlled. Recording it here rather than through UiToolkitMenuHost
        // keeps these tests about the session controller instead of about UXML binding.
        sealed class StatusRecordingFrontend : IBlockiverseMenuFrontend
        {
            public readonly Dictionary<string, string> Statuses = new(System.StringComparer.Ordinal);

            public void SetActionMenu(string screenId, string title, IReadOnlyList<MenuAction> actions)
            {
            }

            public void SetScreenStatus(string screenId, string message) => Statuses[screenId] = message;

            public void SetSaveList(IEnumerable<WorldSaveSummary> saves)
            {
            }

            public void SelectSave(WorldSaveSummary save)
            {
            }

            public void SetTitleMenuPose(Pose pose)
            {
            }

            public void RefreshCreativeEnvironmentControls()
            {
            }

            public void CycleHotbarSlot(int delta)
            {
            }

            public void ClearNewWorldDraft() { }
            public void ResetNewWorldScreen()
            {
            }

            public NewWorldConfig PendingNewWorldConfig => null;
            public WorldSaveSummary? PendingLoadSave => null;
            public string PendingRenameText => string.Empty;

            public bool IsStationOpenAt(BlockPosition position) => false;

            public void CloseStationView()
            {
            }
        }

        BlockiverseMenuController CreateMenuControllerWithRecordedStatuses(out StatusRecordingFrontend frontend)
        {
            menuObject = new GameObject("Menu Controller");
            BlockiverseMenuController controller = menuObject.AddComponent<BlockiverseMenuController>();
            frontend = new StatusRecordingFrontend();
            controller.RegisterFrontend(frontend);
            InvokeUnityMessage(controller, "Start");
            return controller;
        }

        static VoxelWorld CreateFlatBuilderWorld(int seed)
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(
                width: 32,
                height: 64,
                depth: 32,
                chunkSize: WorldConstants.ChunkSize,
                seed: seed,
                groundHeight: WorldSaveGeneration.FlatBuilderGroundHeight);
            return new FlatBuilderPreset(registry, settings).Generate();
        }

        static void WriteManifestModifiedAt(string savePath, System.DateTime modifiedAtUtc)
        {
            string manifestPath = Path.Combine(savePath, "manifest.json");
            VxlwManifest manifest = JsonUtility.FromJson<VxlwManifest>(File.ReadAllText(manifestPath));
            manifest.ModifiedAtUtc = modifiedAtUtc.ToString("o");
            File.WriteAllText(manifestPath, JsonUtility.ToJson(manifest, prettyPrint: true));
        }

        static WorldSaveService.WorldSaveInfo FindSaveInfo(string savePath)
        {
            foreach (WorldSaveService.WorldSaveInfo info in WorldSaveService.EnumerateSaves(Path.GetDirectoryName(savePath)))
                if (string.Equals(info.Path, savePath, System.StringComparison.Ordinal))
                    return info;

            Assert.Fail($"Missing save info for {savePath}.");
            return null;
        }

        static void InvokePrivateMethod(BlockiverseWorldSessionController controller, string methodName, params object[] args)
        {
            MethodInfo method = typeof(BlockiverseWorldSessionController).GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, $"Missing private method {methodName}.");
            method.Invoke(controller, args);
        }

        static void InvokeUnityMessage(MonoBehaviour target, string methodName, params object[] args)
        {
            MethodInfo method = FindInstanceMethod(target.GetType(), methodName);
            Assert.That(method, Is.Not.Null, $"Missing Unity message {methodName} on {target.GetType().Name}");
            method.Invoke(target, args);
        }

        static MethodInfo FindInstanceMethod(System.Type type, string methodName)
        {
            for (System.Type current = type; current != null; current = current.BaseType)
            {
                MethodInfo method = current.GetMethod(
                    methodName,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (method != null)
                    return method;
            }

            return null;
        }

        static void SetPrivateField<T>(MonoBehaviour controller, string fieldName, T value)
        {
            FieldInfo field = controller.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Missing private field {fieldName}.");
            field.SetValue(controller, value);
        }

        static void SetStaticField<T>(string fieldName, T value)
        {
            FieldInfo field = typeof(BlockiverseWorldSessionController).GetField(
                fieldName,
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Missing static field {fieldName}.");
            field.SetValue(null, value);
        }
    }
}
