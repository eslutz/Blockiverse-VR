using System;
using System.Collections;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Persistence;
using Blockiverse.UI;
using Blockiverse.VR;
using Blockiverse.Networking;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class MenuFlowPlayModeTests : BootScenePlayModeFixture
    {
        private BlockiverseMenuController menu;
        private BlockiverseWorldSessionController session;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;

            menu = UnityEngine.Object.FindAnyObjectByType<BlockiverseMenuController>();
            session = UnityEngine.Object.FindAnyObjectByType<BlockiverseWorldSessionController>();
            
            Assert.That(menu, Is.Not.Null);
            Assert.That(session, Is.Not.Null);

            // Ensure we are at Title
            menu.ShowTitleScreen();
            yield return null;
        }

        [UnityTest]
        public IEnumerator SessionInterruptionKeepsTheOpenFormAndPausesAnOfflineWorldUntilResumed()
        {
            var rig = menu.GetComponentInParent<BlockiverseInputRig>();
            var avatar = rig.GetComponent<BlockiverseNetworkAvatarRig>();
            var clock = UnityEngine.Object.FindAnyObjectByType<WorldTimeClock>();
            menu.DispatchAction(MenuActions.TitleSettings);
            Assert.That(menu.IsActiveScreen(MenuActions.SettingsScreen), Is.True);
            rig.SetSessionAvailability(false, true, true);
            yield return null;
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.SettingsScreen), Is.True);
            Assert.That(avatar.FirstPersonFallbackVisualsSuppressed, Is.True);
            Assert.That(rig.InputSuspended && rig.LocomotionSuppressed, Is.True);
            Assert.That(rig.CanUseHand(BlockiverseControllerRole.Left) ||
                rig.CanUseHand(BlockiverseControllerRole.Right), Is.False);
            Assert.That(rig.MoveInput, Is.EqualTo(Vector2.zero));
            Assert.That(rig.LeftInteractionRay.gameObject.activeInHierarchy, Is.False);
            Assert.That(rig.RightInteractionRay.gameObject.activeInHierarchy, Is.False);
            rig.SetSessionAvailability(true, true, true);
            yield return null;
            yield return null;
            Assert.That(rig.InputSuspended, Is.False);
            Assert.That(avatar.FirstPersonFallbackVisualsSuppressed, Is.False);

            menu.EnterGameplay();
            rig.SetSessionAvailability(true, false, true);
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
            Assert.That(BlockiverseRuntimeState.IsGamePaused, Is.True);
            long paused = clock.TotalElapsedTicks;
            rig.SetSessionAvailability(true, true, false);
            clock.AdvanceRuntime(0.5f);
            yield return null;
            Assert.That(rig.InputSuspended, Is.True);
            rig.SetSessionAvailability(true, true, true);
            yield return null;
            yield return null;
            Assert.That(rig.InputSuspended, Is.False);
            Assert.That(clock.TotalElapsedTicks, Is.EqualTo(paused));
            Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
            menu.OnMenuPressed();
            Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
            Assert.That(BlockiverseRuntimeState.IsGamePaused, Is.False);
            clock.AdvanceRuntime(0.5f);
            Assert.That(clock.TotalElapsedTicks, Is.GreaterThan(paused));
        }

        [UnityTest]
        public IEnumerator HostInterruptionStopsLocalActionsButKeepsTheSharedClockRunning()
        {
            var rig = menu.GetComponentInParent<BlockiverseInputRig>();
            var lan = UnityEngine.Object.FindAnyObjectByType<LanMultiplayerScreenController>(FindObjectsInactive.Include);
            lan.ConfigureDiscovery(null);
            foreach (var discovery in UnityEngine.Object.FindObjectsByType<BlockiverseLanDiscovery>(FindObjectsInactive.Include))
                UnityEngine.Object.Destroy(discovery);
            yield return null;
            menu.DispatchAction(MenuActions.TitleMultiplayer);
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.LanMultiplayerScreen), Is.True);
            var host = lan.Session;
            var clock = UnityEngine.Object.FindAnyObjectByType<WorldTimeClock>();
            const string loopback = BlockiverseNetworkConfig.DefaultAddress;
            host.Configure(new BlockiverseNetworkConfig(loopback, loopback, 28773));
            try
            {
                lan.StartLanHost();
                Assert.That(menu.IsActiveScreen(MenuActions.WorldLoadingScreen), Is.True);
                Assert.That(host.NetworkManager.IsListening, Is.False, "Loading must render before host preparation.");
                float deadline = Time.realtimeSinceStartup + 45f;
                while (!host.NetworkManager.IsHost && Time.realtimeSinceStartup < deadline)
                    yield return null;
                lan.RefreshStatus();
                Assert.That(host.NetworkManager.IsHost, Is.True);
                while (!menu.IsActiveScreen(MenuActions.GameplayHudScreen) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
                rig.SetSessionAvailability(true, true, false);
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
                Assert.That(menu.IsMultiplayerSessionLive, Is.True);
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);
                Assert.That(BlockiverseRuntimeState.IsGamePaused, Is.False);
                Assert.That(rig.InputSuspended, Is.True);
                long before = clock.TotalElapsedTicks;
                clock.AdvanceRuntime(0.5f);
                Assert.That(clock.TotalElapsedTicks, Is.GreaterThan(before));
                rig.SetSessionAvailability(true, true, true);
                yield return null;
                yield return null;
                Assert.That(rig.InputSuspended, Is.False);
                menu.OnMenuPressed();
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
                Assert.That(host.NetworkManager.IsHost, Is.True);
            }
            finally
            {
                host.StopSession();
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator DisabledMenuStopsListeningAndReenablingDoesNotDoubleTogglePause()
        {
            menu.EnterGameplay();
            var rig = menu.GetComponentInParent<IBlockiverseInputRig>();
            Assert.That(rig, Is.Not.Null);
            for (int pass = 0; pass < 2; pass++)
            {
                menu.enabled = false;
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);
                rig.MenuPressed.Invoke();
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
                menu.enabled = true;
                yield return null;
                rig.MenuPressed.Invoke();
                Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
                rig.MenuPressed.Invoke();
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
            }
        }

        [UnityTest]
        public IEnumerator RemovingAnOldMenuCannotClearTheCurrentRoute()
        {
            var preview = new GameObject("Temporary menu");
            try
            {
                var second = preview.AddComponent<BlockiverseMenuController>();
                yield return null;
                menu.EnterGameplay();
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
                second.enabled = false;
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
                UnityEngine.Object.Destroy(preview);
                yield return null;
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);

                menu.OnMenuPressed();
                Assert.That(BlockiverseRuntimeState.IsGamePaused, Is.True);
                menu.enabled = false;
                Assert.That(BlockiverseRuntimeState.IsGamePaused, Is.True);
                menu.enabled = true;
                Assert.That(BlockiverseRuntimeState.IsGamePaused, Is.True);
                UnityEngine.Object.Destroy(menu);
                yield return null;
                Assert.That(BlockiverseRuntimeState.IsGamePaused, Is.False);
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);
                Assert.That(BlockiverseRuntimeState.InTitleWorld, Is.False);
            }
            finally
            {
                if (preview != null)
                    UnityEngine.Object.Destroy(preview);
            }
        }

        [UnityTest]
        public IEnumerator SerializedMenuRigSupersedesParentAndReleasesItOnRemoval()
        {
            menu.EnterGameplay();
            var parent = menu.GetComponentInParent<IBlockiverseInputRig>();
            var explicitObject = new GameObject("Explicit menu input");
            explicitObject.SetActive(false);
            var assigned = explicitObject.AddComponent<Blockiverse.VR.BlockiverseInputRig>();
            var field = typeof(BlockiverseMenuController).GetField("serializedInputRig",
                BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                menu.enabled = false;
                field.SetValue(menu, assigned);
                menu.enabled = true;
                parent.MenuPressed.Invoke();
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
                assigned.MenuPressed.Invoke();
                Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
                menu.enabled = false;
                field.SetValue(menu, null);
                menu.enabled = true;
                assigned.MenuPressed.Invoke();
                Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
                parent.MenuPressed.Invoke();
                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
            }
            finally
            {
                menu.enabled = false;
                field.SetValue(menu, null);
                menu.enabled = true;
                UnityEngine.Object.Destroy(explicitObject);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator Flow_Title_NewWorld_Gameplay()
        {
            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
            
            // 1. Title -> New World
            InvokeHandleAction(MenuActions.TitleNewWorld);
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.NewWorldScreen), Is.True);

            // 2. Configure and Create
            var config = menu.PendingNewWorldConfig;
            config.SetName("PlayMode Test World");
            config.CycleWorldPreset(true); // From SurvivalTerrain to FlatBuilder
            config.CycleGameMode(); // survival -> creative: survival worlds reject builder presets (NewWorldConfig.IsValid)
            
            InvokeHandleAction(MenuActions.NewWorldCreate);
            
            // 3. Wait for loading -> Gameplay
            float timeout = Time.realtimeSinceStartup + 10f;
            while (!menu.IsActiveScreen(MenuActions.GameplayHudScreen) && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
        }

        [UnityTest]
        public IEnumerator StructurePilotEntersTheLiveBootWorldFromNewSurvival()
        {
            const string key = WorldSaveGeneration.StructurePilotEnvironment;
            string previous = Environment.GetEnvironmentVariable(key);
            try
            {
                Environment.SetEnvironmentVariable(key, "1");
                InvokeHandleAction(MenuActions.TitleNewWorld);
                yield return null;
                var config = menu.PendingNewWorldConfig;
                config.SetName("Structure Pilot PlayMode");
                config.SetSeed("6401");
                InvokeHandleAction(MenuActions.NewWorldCreate);

                float deadline = Time.realtimeSinceStartup + 45f;
                while (!menu.IsActiveScreen(MenuActions.GameplayHudScreen) && Time.realtimeSinceStartup < deadline)
                    yield return null;

                Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
                Assert.That(session.IsStructurePilot, Is.True);
                Assert.That(session.CurrentSavePath, Is.Null);
                var manager = UnityEngine.Object.FindAnyObjectByType<Blockiverse.Gameplay.CreativeWorldManager>();
                Assert.That(manager.Sites.Templates.Count, Is.EqualTo(4));
                Assert.That(manager.Sites.TryInnBed(out var guest) && manager.Sites.PilotGuestBed(guest), Is.True);
            }
            finally
            {
                Environment.SetEnvironmentVariable(key, previous);
            }
        }

        [UnityTest]
        public IEnumerator Flow_Pause_Settings_Return()
        {
            // Start a world first
            yield return Flow_Title_NewWorld_Gameplay();

            // 1. Pause
            menu.OnMenuPressed();
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);

            // 2. Settings
            InvokeHandleAction(MenuActions.PauseSettings);
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.SettingsScreen), Is.True);

            // 5. Return to Pause
            menu.CloseSettingsScreen();
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);

            // 6. Resume
            InvokeHandleAction(MenuActions.PauseResume);
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
        }

        [UnityTest]
        public IEnumerator Flow_Pause_CreativeTools()
        {
            yield return Flow_Title_NewWorld_Gameplay();

            menu.OnMenuPressed();
            yield return null;

            InvokeHandleAction(MenuActions.PauseCreativeTools);
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.CreativeToolsScreen), Is.True);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);

            menu.CloseCreativeToolsScreen();
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
            Assert.That(BlockiverseRuntimeState.IsGamePaused, Is.False);
        }

        [UnityTest]
        public IEnumerator Flow_Title_LoadWorld_Gameplay()
        {
            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);

            var clock = UnityEngine.Object.FindAnyObjectByType<WorldTimeClock>();
            Assert.That(WorldTimeClock.ClockMinutes(clock.NormalizedTime), Is.EqualTo(12 * 60));

            // 1. A fresh world defaults to 09:00. Leave it at midnight so a leaked
            // title offset is also distinguishable from a fresh start on reload.
            yield return Flow_Title_NewWorld_Gameplay();
            Assert.That(WorldTimeClock.ClockMinutes(clock.NormalizedTime), Is.InRange(9 * 60, 9 * 60 + 7));
            string path = session.CurrentSavePath;
            Assert.That(path, Is.Not.Null.And.Not.Empty);
            clock.SetNormalizedTime(.75f);
            clock.SetTimeScale(0f);
            InvokeHandleAction(MenuActions.PauseReturnToTitle);
            yield return null;
            InvokeHandleAction(MenuActions.ConfirmAccept); // Confirm quit
            // Returning to title saves the active world through the session
            // controller, which can span multiple frames — wait like the
            // gameplay transitions in this file do.
            float returnTimeout = Time.realtimeSinceStartup + 10f;
            while (!menu.IsActiveScreen(MenuActions.TitleScreen) && Time.realtimeSinceStartup < returnTimeout)
            {
                yield return null;
            }
            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);

            Assert.That(WorldTimeClock.ClockMinutes(clock.NormalizedTime), Is.EqualTo(12 * 60));

            // 2. Title -> Load World
            InvokeHandleAction(MenuActions.TitleLoadWorld);
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.LoadWorldScreen), Is.True);

            // Load World retains the player's last selection when the list
            // refreshes. Pick this test's slot even if an older one is selected.
            string slot = System.IO.Path.GetFileName(path);
            var saved = WorldSaveService.TryReadSaveInfo(path);
            Assert.That(saved, Is.Not.Null);
            Assert.That(saved.Calendar.Phase, Is.EqualTo(.75f).Within(.0001f));
            Assert.That(saved.Calendar.Scale, Is.Zero);
            var picker = UnityEngine.Object.FindAnyObjectByType<LoadWorldScreenController>();
            foreach (WorldSaveSummary row in picker.Root.Q<ListView>("bv-save-list").itemsSource)
                if (row.SlotId == slot)
                {
                    picker.SelectSave(row);
                    break;
                }
            Assert.That(menu.PendingLoadSave?.SlotId, Is.EqualTo(slot));
            InvokeHandleAction(MenuActions.LoadWorldLoad);
            float timeout = Time.realtimeSinceStartup + 10f;
            while (!menu.IsActiveScreen(MenuActions.GameplayHudScreen) && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
            }

            Assert.That(menu.IsActiveScreen(MenuActions.GameplayHudScreen), Is.True);
            Assert.That(System.IO.Path.GetFullPath(session.CurrentSavePath), Is.EqualTo(System.IO.Path.GetFullPath(path)));
            Assert.That(clock.NormalizedTime, Is.EqualTo(.75f).Within(.0001f));
            Assert.That(clock.TimeScale, Is.Zero);
        }

        [UnityTest]
        public IEnumerator Flow_LAN_Reconnect_Close()
        {
            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);

            var lanMenu = UnityEngine.Object.FindAnyObjectByType<LanMultiplayerScreenController>();
            Assert.That(lanMenu, Is.Not.Null);

            var sessionObj = lanMenu.Session;
            Assert.That(sessionObj, Is.Not.Null);

            // 1. Simulate that we connected as client previously
            var hasConnectedProp = typeof(BlockiverseNetworkSession).GetProperty("HasConnectedAsClient", 
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            hasConnectedProp.GetSetMethod(nonPublic: true).Invoke(sessionObj, new object[] { true });

            var currentStateProp = typeof(BlockiverseNetworkSession).GetProperty("CurrentState", 
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            currentStateProp.GetSetMethod(nonPublic: true).Invoke(sessionObj, new object[] { BlockiverseConnectionState.Disconnected });

            var lastJoinProp = typeof(LanMultiplayerScreenController).GetProperty("LastJoinAddress",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            lastJoinProp.GetSetMethod(nonPublic: true).Invoke(lanMenu, new object[] { "127.0.0.1" });

            // 2. Wait for Update() to route to LAN menu
            yield return null;

            Assert.That(menu.IsActiveScreen(MenuActions.LanMultiplayerScreen), Is.True);
            Assert.That(lanMenu.IsShowingSessionEndedMessage, Is.True);

            // World input must stay suppressed while the host-left surface owns input.
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);

            // 3. Close LAN menu
            menu.CloseLanMultiplayerScreen();
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
        }

        [UnityTest]
        public IEnumerator UI_Suppression_BlocksInput()
        {
            yield return Flow_Title_NewWorld_Gameplay();
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);

            // Open Inventory
            menu.OpenInventoryScreen();
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.InventoryScreen), Is.True);
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);

            menu.CloseInventoryScreen();
            yield return null;
            Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
        }

        private void InvokeHandleAction(string actionId)
        {
            var method = typeof(BlockiverseMenuController).GetMethod("HandleAction", 
                BindingFlags.Instance | BindingFlags.NonPublic);
            method.Invoke(menu, new object[] { actionId });
        }
    }
}
