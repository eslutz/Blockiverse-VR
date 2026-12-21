#if UNITY_EDITOR
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Persistence;
using Blockiverse.UI;
using Blockiverse.VR;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    // Optional external-process check. Install in an isolated project's Tests/PlayMode
    // directory only for the lifetime of the local Linux server smoke test.
    public sealed class BlockiverseDedicatedLoopbackTests
    {
        BlockiverseNetworkSession session;

        [UnityTest]
        public IEnumerator BootJoinsAndRejoinsPasswordProtectedServer()
        {
            Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));
            Assert.That(ushort.TryParse(Environment.GetEnvironmentVariable("BLOCKIVERSE_LOOPBACK_PORT"),
                NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port >= 1024, Is.True);
            string password = Environment.GetEnvironmentVariable("BLOCKIVERSE_LOOPBACK_TEST_KEY");
            Assert.That(password?.Length == 32, Is.True, "Expected the disposable server test key.");
            BlockiversePlayerStorage.SetInt(BlockiverseMenuController.ControllerMappingPopupSeenPrefKey, 1);
            BlockiversePlayerStorage.SetInt(BlockiverseMenuController.ComfortScreenSeenPrefKey, 1);
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Object.FindAnyObjectByType<BlockiverseMenuController>();
            Assert.That(menu, Is.Not.Null);
            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
            var lan = Object.FindAnyObjectByType<LanMultiplayerScreenController>(FindObjectsInactive.Include);
            lan.ConfigureDiscovery(null);
            foreach (var discovery in Object.FindObjectsByType<BlockiverseLanDiscovery>(FindObjectsInactive.Include))
                Object.Destroy(discovery);
            yield return null;
            session = lan.Session;
            var world = session.GetComponent<MultiplayerChunkAuthoritySync>();
            var inventory = session.GetComponent<MultiplayerSurvivalSync>();
            var auth = session.GetComponent<BlockiverseServerAuthGate>();
            Assert.That(world, Is.Not.Null);
            Assert.That(inventory, Is.Not.Null);
            Assert.That(auth, Is.Not.Null);

            string endpoint = "127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture);
            ulong? lastClientId = null;
            void CheckCleared()
            {
                Assert.That(world.HasHostGenerationSnapshotForSession, Is.False);
                Assert.That(inventory.HasHostInventorySnapshotForSession, Is.False);
                Assert.That(session.HasInitialClientState, Is.False);
            }

            bool enteredBeforeSnapshots = false;
            void CheckRouting() => enteredBeforeSnapshots |= menu.IsActiveScreen(MenuActions.GameplayHudScreen)
                                                    && (!world.HasHostGenerationSnapshotForSession || !inventory.HasHostInventorySnapshotForSession);
            for (int visit = 0; visit <= 2; visit++)
            {
                if (visit != 1)
                {
                    Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
                    menu.DispatchAction(MenuActions.TitleMultiplayer);
                }
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.LanMultiplayerScreen), Is.True);
                CheckCleared();
                if (visit == 0)
                {
                    lan.Root.Q<Toggle>("bv-lan-remember-passwords").value = false;
                    yield return null;
                    menu.DispatchAction(MenuActions.ConfirmAccept);
                    yield return null;
                }
                Assert.That(BlockiverseServerBookmarkStore.RememberPasswords, Is.False);
                Assert.That(auth.AnsweredSecretChallenge, Is.False);
                int inventoryCount = inventory.Diagnostics.ReceivedInventorySnapshotCount;
                int environmentCount = world.Diagnostics.AppliedEnvironmentSnapshotCount;
                lan.Root.Q<TextField>("bv-lan-address").value = endpoint;
                lan.Root.Q<TextField>("bv-lan-secret").value = visit == 0 ? "invalid-test-key" : password;
                Assert.That(lan.ResolveJoinAddress(), Is.EqualTo(endpoint));
                lan.JoinLanSession();
                if (visit == 0)
                {
                    yield return WaitForDisconnect(CheckRouting);
                    Debug.Log("[Dedicated loopback] Rejected join exposed gameplay=" + enteredBeforeSnapshots);
                    string reason = session.LastDisconnectReason;
                    string result = reason == BlockiverseServerAuthGate.ReasonSecretRejected ? "rejected" :
                        Enum.TryParse(reason, out BlockiverseJoinRejectionReason refused) ? refused.ToString() : "unknown";
                    Debug.Log("[Dedicated loopback] Invalid test password result=" + result);
                    Assert.That(session.NetworkManager.IsListening, Is.False);
                    Assert.That(result, Is.EqualTo("rejected"), "The challenge must reject an incorrect room key.");
                    Assert.That(menu.IsActiveScreen(MenuActions.LanMultiplayerScreen), Is.True);
                    Assert.That(lan.Root.Q<Label>("bv-lan-status").text,
                        Does.Contain("password was declined").And.Not.Contain(reason).And.Not.Contain("host disconnected"));
                    Assert.That(inventory.Diagnostics.ReceivedInventorySnapshotCount, Is.EqualTo(inventoryCount));
                    Assert.That(world.Diagnostics.AppliedEnvironmentSnapshotCount, Is.EqualTo(environmentCount));
                    CheckCleared();
                    Assert.That(BlockiverseServerBookmarkStore.Find(endpoint), Is.Null);
                    continue;
                }

                float deadline = Time.realtimeSinceStartup + 45f;
                bool Ready() => session.NetworkManager.IsConnectedClient && auth.AnsweredSecretChallenge &&
                    session.HasInitialClientState && inventory.Diagnostics.ReceivedInventorySnapshotCount > inventoryCount &&
                    world.Diagnostics.AppliedEnvironmentSnapshotCount > environmentCount &&
                    menu.IsActiveScreen(MenuActions.GameplayHudScreen);
                while (!Ready() && Time.realtimeSinceStartup < deadline &&
                       session.CurrentState is not (BlockiverseConnectionState.Disconnected or BlockiverseConnectionState.Failed))
                {
                    CheckRouting();
                    yield return null;
                }

                string progress = $"Visit {visit} state={session.CurrentState} auth={auth.AnsweredSecretChallenge} " +
                    $"generation={world.HasHostGenerationSnapshotForSession} " +
                    $"inventory={inventory.Diagnostics.ReceivedInventorySnapshotCount} " +
                    $"environment={world.Diagnostics.AppliedEnvironmentSnapshotCount} " +
                    $"hud={menu.IsActiveScreen(MenuActions.GameplayHudScreen)} preWorldGameplay={enteredBeforeSnapshots}";
                Debug.Log("[Dedicated loopback] " + progress);
                Assert.That(Ready(), Is.True, progress);
                Assert.That(session.IsServer, Is.False);
                Assert.That(session.LocalClientId, Is.Not.EqualTo(lastClientId));
                Assert.That(inventory.LocalInventory.HotbarSlotCount, Is.EqualTo(10));
                // Wait for an actual server population sample, including after a
                // change of connection ID. The client's own simulation stays off.
                deadline = Time.realtimeSinceStartup + 20;
                while ((inventory.Journal == null || !inventory.VisibleNpcs.Any(a => a.Kind == NpcKind.Nell)) &&
                    Time.realtimeSinceStartup < deadline) yield return null;
                var keeper = inventory.VisibleNpcs.Single(a => a.Kind == NpcKind.Nell);
                Assert.That(inventory.ExportPopulation(), Is.Null);
                Assert.That(inventory.Journal, Is.Not.Null);
                Assert.That(inventory.Journal.relationships, Has.Length.EqualTo(NpcCatalog.PeopleCount));
                Assert.That(inventory.AdultSoloAvailable, Is.False);
                Assert.That(inventory.CanSpeakLocally(keeper.Id, NpcKind.Nell), Is.False);
                if (visit == 1)
                {
                    var rig = Object.FindAnyObjectByType<BlockiverseInputRig>();
                    var origin = rig.GetComponent<XROrigin>();
                    while ((!BlockiverseRuntimeState.AllowWorldInput || rig.LocomotionSuppressed) &&
                        Time.realtimeSinceStartup < deadline) yield return null;
                    var transition = rig.GetComponent<BlockiverseComfortTransition>();
                    while (transition != null && transition.IsTransitioning &&
                        Time.realtimeSinceStartup < deadline) yield return null;
                    Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.True);
                    deadline = Time.realtimeSinceStartup + 25;
                    bool motor = rig.CharacterController.enabled;
                    // The synthetic walk supplies the entire head path. Without the
                    // capsule, XRI gravity still accelerates the rig through the map.
                    bool suppressed = rig.LocomotionSuppressed;
                    rig.LocomotionSuppressed = true;
                    rig.CharacterController.enabled = false;
                    try
                    {
                        var feet = keeper.Feet;
                        var stop = new Vector3(feet.X + .5f, feet.Y + 1.6f, feet.Z + .5f);
                        Debug.Log($"[Dedicated loopback] Approaching {feet} from {origin.Camera.transform.position} at {inventory.ActorSample}.");
                        while (Time.realtimeSinceStartup < deadline)
                        {
                            // A keeper may leave the original tile during the walk.
                            feet = inventory.VisibleNpcs.Single(a => a.Id == keeper.Id).Feet;
                            stop = new Vector3(feet.X + .5f, feet.Y + 1.6f, feet.Z + .5f);
                            if ((origin.Camera.transform.position - stop).sqrMagnitude <= .05f) break;
                            origin.MoveCameraToWorldLocation(Vector3.MoveTowards(origin.Camera.transform.position, stop,
                                4 * Time.unscaledDeltaTime));
                            yield return null;
                        }
                        Assert.That(Vector3.Distance(origin.Camera.transform.position, stop), Is.LessThan(.23f),
                            "The test rig did not reach the current keeper position.");
                        BlockiverseRigPlacement.NotifyRelocation(rig.transform);
                        while (!inventory.Journal.Knows(NpcKind.Nell) && Time.realtimeSinceStartup < deadline) yield return null;
                        Debug.Log($"[Dedicated loopback] Reached {origin.Camera.transform.position} at {inventory.ActorSample}.");
                        Assert.That(inventory.Journal.Knows(NpcKind.Nell), Is.True, "Server did not observe the walk to Nell.");
                        Assert.That(inventory.TryInteractNpc(keeper.Id, NpcRequest.Talk), Is.True);
                        while (!inventory.Journal.Feelings(NpcKind.Nell).met && Time.realtimeSinceStartup < deadline)
                            yield return null;
                        Assert.That(inventory.Journal.Feelings(NpcKind.Nell).affection, Is.Zero,
                            "Talking alone should not earn affection.");
                        Assert.That(inventory.TryInteractNpc(keeper.Id, NpcRequest.Appreciate), Is.True);
                        while (inventory.Journal.Feelings(NpcKind.Nell).affection == 0 && Time.realtimeSinceStartup < deadline)
                            yield return null;
                    }
                    finally
                    {
                        rig.CharacterController.enabled = motor;
                        rig.LocomotionSuppressed = suppressed;
                    }
                }
                var opinion = inventory.Journal.Feelings(NpcKind.Nell);
                Assert.That(opinion.met, Is.True, "Private progress must survive reconnect.");
                Assert.That(opinion.affection, Is.Positive, "Server treatment must survive reconnect.");
                Assert.That(inventory.Journal.Feelings(NpcKind.Bram).affection, Is.Zero);
                Assert.That(opinion.interest, Is.Zero);
                Debug.Log($"[Dedicated loopback] Visit {visit} saw Nell and received the correct private journal.");
                yield return null;
                var bookmark = BlockiverseServerBookmarkStore.Find(endpoint);
                Assert.That(bookmark, Is.Not.Null);
                Assert.That(string.IsNullOrEmpty(bookmark.secret), Is.True, "Password entered a bookmark after opt out.");
                lastClientId = session.LocalClientId;
                if (visit == 1)
                {
                    string directory = Environment.GetEnvironmentVariable("BLOCKIVERSE_LOOPBACK_DIRECTORY");
                    Assert.That(directory, Does.StartWith("BlockiverseLoopback-"));
                    Assert.That(Path.GetFileName(directory), Is.EqualTo(directory));
                    string marker = Path.Combine(Application.dataPath, "..", "Library", directory, "ready");
                    using (File.Open(marker, FileMode.CreateNew, FileAccess.Write)) { }

                    yield return WaitForDisconnect();
                    yield return null;
                    Assert.That(session.NetworkManager.IsListening, Is.False);
                    CheckCleared();
                    Assert.That(menu.IsActiveScreen(MenuActions.LanMultiplayerScreen), Is.True);
                    Assert.That(lan.Root.Q<Label>("bv-lan-status").text, Does.Contain("server operator"));
                    Assert.That(lan.Root.Q<Button>("bv-lan-reconnect").enabledSelf, Is.True);
                    menu.CloseLanMultiplayerScreen();
                    yield return null;
                    Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
                    Assert.That(menu.Router.AllowWorldInput, Is.False);
                    Debug.Log("[Dedicated loopback] Server disconnect recovered through the live menu.");
                    continue;
                }
                var input = menu.GetComponentInParent<BlockiverseInputRig>();
                input.SetSessionAvailability(true, false, true);
                yield return null;
                Assert.That(input.InputSuspended, Is.True);
                Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
                Assert.That(menu.IsMultiplayerSessionLive, Is.True);
                Assert.That(BlockiverseRuntimeState.AllowWorldInput, Is.False);
                Assert.That(BlockiverseRuntimeState.IsGamePaused, Is.False);
                input.SetSessionAvailability(true, true, true);
                yield return null;
                yield return null;
                Assert.That(input.InputSuspended, Is.False);
                Assert.That(session.NetworkManager.IsConnectedClient, Is.True);
                Assert.That(session.LocalClientId, Is.EqualTo(lastClientId));
                menu.OnMenuPressed();
                Assert.That(Ready(), Is.True, "Client lost its state across a focus interruption.");
                Debug.Log("[Dedicated loopback] Focus recovered without reconnecting or pausing the server.");
                menu.OnMenuPressed();
                Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
                menu.DispatchAction(MenuActions.PauseReturnToTitle);
                menu.DispatchAction(MenuActions.ConfirmCancel);
                yield return null;
                Assert.That(session.NetworkManager.IsConnectedClient, Is.True);
                Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
                menu.DispatchAction(MenuActions.PauseReturnToTitle);
                menu.DispatchAction(MenuActions.ConfirmAccept);
                yield return WaitForDisconnect();
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
                Assert.That(menu.Router.AllowWorldInput, Is.False);
                Assert.That(session.NetworkManager.IsListening, Is.False);
                CheckCleared();
            }
            Assert.That(enteredBeforeSnapshots, Is.False, "Gameplay opened before both host snapshots were available.");
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            if (session != null && session.NetworkManager.IsListening)
            {
                session.StopSession();
                yield return WaitForDisconnect();
            }
            yield return BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
        }

        IEnumerator WaitForDisconnect(Action observe = null)
        {
            float deadline = Time.realtimeSinceStartup + 12f;
            while ((session.NetworkManager.IsListening || session.NetworkManager.ShutdownInProgress) &&
                   Time.realtimeSinceStartup < deadline)
            {
                observe?.Invoke();
                yield return null;
            }
            yield return null;
        }
    }
}
#endif
