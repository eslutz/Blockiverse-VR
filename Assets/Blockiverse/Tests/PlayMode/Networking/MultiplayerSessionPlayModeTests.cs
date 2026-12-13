using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using Blockiverse.UI;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Utilities;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.Networking.PlayMode
{
    public sealed partial class MultiplayerSessionPlayModeTests
    {
        // Advanced only via Interlocked so parallel test execution never hands out the same port.
        static int nextPort = 7809;

        // Per-instance so concurrently executing fixtures cannot clear each other's pending deletes.
        readonly List<string> tempSavePaths = new();

        [UnityTest]
        public IEnumerator LanScreenHostsAndJoinsLocalClientAgainstALiveSession()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);
            AssertSceneHasUiInputSystem();

            // Both peers' screens are built here. The MultiplayerTest scene used to ship a uGUI
            // LAN menu for the host side and the client side was constructed in-test; the scene
            // is now a headless network testbed, so the two sides are symmetric.
            BlockiverseMenuController hostMenuController = CreateMenuController("Host Menu Controller");
            LanMultiplayerScreenController hostMenu = CreateLanScreen("Host LAN Screen", hostSession, hostMenuController);
            Assert.That(hostMenu.Session, Is.SameAs(hostSession));

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            BlockiverseMenuController clientMenuController = CreateMenuController("Client Menu Controller");
            LanMultiplayerScreenController clientMenu = CreateLanScreen("Client LAN Screen", clientSession, clientMenuController);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            hostMenu.StartLanHost();
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host screen did not start host.");

            hostMenu.RefreshStatus();
            StringAssert.Contains("Hosting LAN session", LanStatusText(hostMenu));
            Assert.That(hostMenuController.Router.ActiveScreen.ScreenId, Is.EqualTo(MenuActions.GameplayHudScreen));

            // An empty field would join on the DEFAULT port (a bare or empty address always
            // means default now, so a stale port from a previous join can never leak into the
            // next one); this host is on a test port, so type it like a player would.
            LanAddressField(clientMenu).value = $"{BlockiverseNetworkConfig.DefaultAddress}:{port}";
            clientMenu.JoinLanSession();
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client screen did not connect to host.");

            clientMenu.RefreshStatus();
            Assert.That(clientMenu.ResolveJoinAddress(),
                Is.EqualTo($"{BlockiverseNetworkConfig.DefaultAddress}:{port}"));
            StringAssert.Contains("Connected to LAN session", LanStatusText(clientMenu));
            Assert.That(clientMenuController.Router.ActiveScreen.ScreenId, Is.EqualTo(MenuActions.GameplayHudScreen));

            hostMenu.StopSession();
            yield return WaitFor(
                () => !hostSession.NetworkManager.IsListening && !clientSession.NetworkManager.IsListening,
                "Host screen shutdown did not stop all local session managers.");

            hostMenu.RefreshStatus();
            StringAssert.Contains("LAN session stopped", LanStatusText(hostMenu));
        }

        [UnityTest]
        public IEnumerator MultiplayerTestSceneStartsHostAndConnectsLocalClient()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);
            Assert.That(hostSession.NetworkManager.NetworkConfig.PlayerPrefab, Is.Not.Null);
            Assert.That(hostSession.NetworkManager.NetworkConfig.NetworkTransport, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect to host.");

            ulong[] connectedClientIds = hostSession.NetworkManager.ConnectedClientsIds.OrderBy(id => id).ToArray();
            Assert.That(connectedClientIds, Has.Length.EqualTo(2));
            Assert.That(connectedClientIds.Distinct().Count(), Is.EqualTo(2));
            Assert.That(clientSession.NetworkManager.LocalClientId, Is.Not.EqualTo(hostSession.NetworkManager.LocalClientId));

            AssertPlayerObjectExists(hostSession.NetworkManager, hostSession.NetworkManager.LocalClientId);
            AssertPlayerObjectExists(hostSession.NetworkManager, clientSession.NetworkManager.LocalClientId);
            AssertFallbackAvatarExists(hostSession.NetworkManager, hostSession.NetworkManager.LocalClientId);
            AssertFallbackAvatarExists(hostSession.NetworkManager, clientSession.NetworkManager.LocalClientId);
            AssertFallbackAvatarExists(clientSession.NetworkManager, hostSession.NetworkManager.LocalClientId);
            AssertFallbackAvatarExists(clientSession.NetworkManager, clientSession.NetworkManager.LocalClientId);

            hostSession.StopSession();
            yield return WaitFor(
                () => !hostSession.NetworkManager.IsListening && !clientSession.NetworkManager.IsListening,
                "Host shutdown did not stop all local session managers.");

            Assert.That(hostSession.CurrentState, Is.EqualTo(BlockiverseConnectionState.Stopped));
            Assert.That(clientSession.CurrentState, Is.EqualTo(BlockiverseConnectionState.Disconnected));
            AssertNoSpawnedObjects(hostSession.NetworkManager);
            AssertNoSpawnedObjects(clientSession.NetworkManager);
        }

        [UnityTest]
        public IEnumerator EquippedToolReplicatesFromTheHostInventoryThroughLateJoinAndDespawn()
        {
            yield return LoadMultiplayerTestScene();
            var host = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var observer = CreateClientSession(host);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            observer.Configure(config);
            var hostSurvival = host.GetComponent<MultiplayerSurvivalSync>();
            var guestSurvival = guest.GetComponent<MultiplayerSurvivalSync>();

            Assert.That(host.StartHost(), Is.True);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => guest.NetworkManager.IsConnectedClient &&
                                       guestSurvival.Diagnostics.ReceivedInventorySnapshotCount > 0 &&
                                       hostSurvival.TryGetPlayerIdForClient(guest.LocalClientId, out _),
                "Guest inventory did not synchronize.");

            ulong guestId = guest.LocalClientId;
            Inventory authority = hostSurvival.GetInventory(guestId);
            authority.SetSlot(2, ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe));
            // Deliberately give the guest a different item. Only its slot and hand may reach the host.
            guestSurvival.LocalInventory.SetSlot(2, ItemRegistry.Default.CreateItemStack(ItemId.ReedwoodAxe));
            guestSurvival.SetSelectedHotbarSlot(2);
            guestSurvival.SetLocalToolHand(left: true, tracked: true);

            var onHost = GetPlayerObject(host.NetworkManager, guestId).GetComponent<BlockiverseNetworkAvatarRig>();
            yield return WaitFor(() => onHost.EquippedToolId == "flint_pickaxe" && onHost.EquippedToolIsLeft,
                "Host did not resolve the guest's requested slot against its own inventory.");

            Assert.That(observer.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => observer.NetworkManager.IsConnectedClient &&
                                       observer.NetworkManager.SpawnManager.SpawnedObjectsList.Any(
                                           o => o.IsPlayerObject && o.OwnerClientId == guestId),
                "Observer did not receive the existing guest's avatar.");
            var remote = GetPlayerObject(observer.NetworkManager, guestId).GetComponent<BlockiverseNetworkAvatarRig>();
            yield return WaitFor(() => remote.transform.Find("Equipped Tool Grip/flint_pickaxe") != null,
                "Late joiner did not see the already equipped tool.", 15f);
            Assert.That(remote.EquippedToolIsLeft, Is.True);
            Transform grip = remote.transform.Find("Equipped Tool Grip");
            Assert.That(IsClose(grip.position, remote.LeftHandAnchor.position), Is.True);
            Assert.That(grip.GetChild(0).localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(grip.GetChild(0).localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(grip.GetChild(0).localScale, Is.EqualTo(Vector3.one));
            var ownerRig = GetPlayerObject(guest.NetworkManager, guestId).GetComponent<BlockiverseNetworkAvatarRig>();
            Assert.That(ownerRig.transform.Find("Equipped Tool Grip"), Is.Null,
                "The owner's spawned mirror must not duplicate its first-person tool.");

            authority.SetSlot(4, ItemRegistry.Default.CreateItemStack(ItemId.FlintSpade));
            guestSurvival.SetSelectedHotbarSlot(4);
            guestSurvival.SetLocalToolHand(left: false, tracked: true);
            yield return WaitFor(() => !remote.EquippedToolIsLeft && grip.Find("flint_spade") != null,
                "Slot/hand switch was not presented.");
            Assert.That(IsClose(grip.position, remote.RightHandAnchor.position), Is.True);
            Assert.That(grip.childCount, Is.EqualTo(1));

            authority.ClearSlot(4); // The same mutation made when the last durability point is used.
            yield return WaitFor(() => remote.EquippedToolId == null && grip.childCount == 0,
                "A broken or removed tool remained equipped.");
            guestSurvival.SetSelectedHotbarSlot(2);
            yield return WaitFor(() => grip.Find("flint_pickaxe") != null, "Re-selection failed.");
            guestSurvival.SetLocalToolHand(left: true, tracked: false);
            yield return WaitFor(() => grip.childCount == 0, "Tracking loss left a floating tool.");
            guestSurvival.SetLocalToolHand(left: true, tracked: true);
            yield return WaitFor(() => grip.Find("flint_pickaxe") != null, "Tracking recovery failed.");

            ownerRig.enabled = false;
            yield return WaitFor(() => remote.IsPoseStale && grip.childCount == 0, "A stale pose left a floating tool.");
            ownerRig.enabled = true;
            yield return WaitFor(() => !remote.IsPoseStale && grip.Find("flint_pickaxe") != null,
                "Fresh poses did not restore the equipped tool.");

            guest.StopSession();
            yield return WaitFor(() => remote == null && grip == null && !guest.NetworkManager.IsListening,
                "The departing guest left its equipped object behind.");
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => guest.NetworkManager.IsConnectedClient && guest.LocalClientId != guestId,
                "Guest did not reconnect with a new connection id.");
            ulong rejoinedId = guest.LocalClientId;
            yield return WaitFor(() => observer.NetworkManager.SpawnManager.SpawnedObjectsList.Any(
                                     o => o.IsPlayerObject && o.OwnerClientId == rejoinedId),
                "Observer did not receive the reconnected player's avatar.");
            var rejoined = GetPlayerObject(observer.NetworkManager, rejoinedId).GetComponent<BlockiverseNetworkAvatarRig>();
            yield return WaitFor(() => rejoined.transform.Find("Equipped Tool Grip/flint_pickaxe") != null,
                "The reconnected guest did not re-publish its selection against the restored host inventory.");
        }

        [UnityTest]
        public IEnumerator DedicatedServerReplicatesEquippedToolsWithoutRequestingClientPresentation()
        {
            yield return LoadMultiplayerTestScene();
            var server = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            var player = CreateClientSession(server);
            var observer = CreateClientSession(server);
            var config = CreateTestNetworkConfig(NextPort());
            server.Configure(config);
            player.Configure(config);
            observer.Configure(config);
            var local = player.GetComponent<MultiplayerSurvivalSync>();
            var authority = server.GetComponent<MultiplayerSurvivalSync>();
            if (!server.TryGetComponent(out BlockiverseServerAuthGate gate))
                gate = server.gameObject.AddComponent<BlockiverseServerAuthGate>();
            if (!observer.TryGetComponent<BlockiverseServerAuthGate>(out _))
                observer.gameObject.AddComponent<BlockiverseServerAuthGate>();
            var proofSource = new PendingEquipmentObserverProof();
            var originalProofSource = BlockiverseServerAuthGate.IdentityProofSource;
            bool serverRequestedVisual = false;
            void CheckPresentationRequest(BlockiverseNetworkAvatarRig rig)
            {
                if (rig.NetworkManager == server.NetworkManager)
                    serverRequestedVisual = true;
            }

            BlockiverseNetworkAvatarRig.RemoteClientRigSpawned += CheckPresentationRequest;
            try
            {
                yield return null; // Let the gate subscribe before the first connection.
                Assert.That(server.StartServer(), Is.True);
                Assert.That(server.NetworkManager.IsClient, Is.False);
                Assert.That(player.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(() => player.NetworkManager.IsConnectedClient &&
                                           local.Diagnostics.ReceivedInventorySnapshotCount > 0,
                    "Player did not connect to the server-only session.");
                ulong playerId = player.LocalClientId;
                authority.GetInventory(playerId).SetSlot(1, ItemRegistry.Default.CreateItemStack(ItemId.FlintAxe));
                local.SetSelectedHotbarSlot(1);
                local.SetLocalToolHand(left: false, tracked: true);
                var serverRig = GetPlayerObject(server.NetworkManager, playerId).GetComponent<BlockiverseNetworkAvatarRig>();
                yield return WaitFor(() => serverRig.EquippedToolId == "flint_axe", "Server did not accept the selection.");

                BlockiverseServerAuthGate.IdentityProofSource = proofSource;
                gate.ConfigureIdentityRequirement(true, (id, nonce, completed) => completed(true));
                Assert.That(observer.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(() => observer.NetworkManager.IsConnectedClient && proofSource.Complete != null &&
                                           observer.NetworkManager.SpawnManager.SpawnedObjectsList.Any(
                                               o => o.IsPlayerObject && o.OwnerClientId == playerId),
                    "Observer did not receive the player avatar.");
                var remote = GetPlayerObject(observer.NetworkManager, playerId);
                var observerRig = remote.GetComponent<BlockiverseNetworkAvatarRig>();
                Assert.That(gate.IsClientAuthorized(observer.LocalClientId), Is.False);
                Assert.That(observerRig.EquippedToolId, Is.Null, "The spawn snapshot disclosed inventory before authorization.");
                authority.GetInventory(playerId).SetSlot(1, ItemRegistry.Default.CreateItemStack(ItemId.FlintSpade));
                var playerRig = GetPlayerObject(player.NetworkManager, playerId).GetComponent<BlockiverseNetworkAvatarRig>();
                yield return WaitFor(() => playerRig.EquippedToolId == "flint_spade",
                    "An authorized client did not receive the equipment change.");
                Assert.That(observerRig.EquippedToolId, Is.Null, "A change disclosed inventory before authorization.");
                proofSource.Complete(42, "fixture-proof");
                yield return WaitFor(() => remote.transform.Find("Equipped Tool Grip/flint_spade") != null,
                    "The observer did not render the dedicated server's equipped state.", 15f);
                Assert.That(serverRequestedVisual, Is.False, "Only rendered client copies may request a presentation component.");
                Assert.That(serverRig.transform.Find("Equipped Tool Grip"), Is.Null);
            }
            finally
            {
                BlockiverseServerAuthGate.IdentityProofSource = originalProofSource;
                BlockiverseNetworkAvatarRig.RemoteClientRigSpawned -= CheckPresentationRequest;
            }
        }

        sealed class PendingEquipmentObserverProof : IBlockiverseIdentityProofSource
        {
            public Action<ulong, string> Complete { get; private set; }
            public void RequestProof(Action<ulong, string> completed) => Complete = completed;
        }

        [UnityTest]
        public IEnumerator FallbackAvatarPoseSyncsBetweenOwnersAndRemoteCopies()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect to host.");

            BlockiverseNetworkAvatarRig hostOwnerAvatar = GetPlayerObject(
                hostSession.NetworkManager,
                hostSession.NetworkManager.LocalClientId).GetComponent<BlockiverseNetworkAvatarRig>();
            BlockiverseNetworkAvatarRig clientCopyOfHostAvatar = GetPlayerObject(
                clientSession.NetworkManager,
                hostSession.NetworkManager.LocalClientId).GetComponent<BlockiverseNetworkAvatarRig>();
            BlockiverseNetworkAvatarRig clientOwnerAvatar = GetPlayerObject(
                clientSession.NetworkManager,
                clientSession.NetworkManager.LocalClientId).GetComponent<BlockiverseNetworkAvatarRig>();
            BlockiverseNetworkAvatarRig hostCopyOfClientAvatar = GetPlayerObject(
                hostSession.NetworkManager,
                clientSession.NetworkManager.LocalClientId).GetComponent<BlockiverseNetworkAvatarRig>();

            Assert.That(hostOwnerAvatar, Is.Not.Null);
            Assert.That(clientCopyOfHostAvatar, Is.Not.Null);
            Assert.That(clientOwnerAvatar, Is.Not.Null);
            Assert.That(hostCopyOfClientAvatar, Is.Not.Null);

            GameObject clientHeadSource = CreateTrackingSource(
                "Client Tracked Head",
                new Vector3(1.25f, 1.68f, -0.5f),
                Quaternion.Euler(0.0f, 35.0f, 0.0f));
            GameObject clientLeftSource = CreateTrackingSource(
                "Client Tracked Left Hand",
                new Vector3(0.85f, 1.12f, -0.25f),
                Quaternion.Euler(0.0f, -15.0f, -20.0f));
            GameObject clientRightSource = CreateTrackingSource(
                "Client Tracked Right Hand",
                new Vector3(1.62f, 1.15f, -0.18f),
                Quaternion.Euler(0.0f, 15.0f, 20.0f));
            GameObject hostHeadSource = CreateTrackingSource(
                "Host Tracked Head",
                new Vector3(-0.7f, 1.72f, 0.45f),
                Quaternion.Euler(4.0f, -28.0f, 0.0f));
            GameObject hostLeftSource = CreateTrackingSource(
                "Host Tracked Left Hand",
                new Vector3(-1.08f, 1.18f, 0.62f),
                Quaternion.Euler(2.0f, -44.0f, -18.0f));
            GameObject hostRightSource = CreateTrackingSource(
                "Host Tracked Right Hand",
                new Vector3(-0.35f, 1.14f, 0.64f),
                Quaternion.Euler(2.0f, 6.0f, 18.0f));
            var clientRootPose = new Pose(new Vector3(1.0f, 0.0f, -0.6f), Quaternion.Euler(0.0f, 20.0f, 0.0f));
            var hostRootPose = new Pose(new Vector3(-0.8f, 0.0f, 0.5f), Quaternion.Euler(0.0f, -15.0f, 0.0f));

            try
            {
                clientOwnerAvatar.transform.SetPositionAndRotation(clientRootPose.position, clientRootPose.rotation);
                hostOwnerAvatar.transform.SetPositionAndRotation(hostRootPose.position, hostRootPose.rotation);
                clientOwnerAvatar.ConfigureTrackingSources(
                    clientHeadSource.transform,
                    clientLeftSource.transform,
                    clientRightSource.transform);
                hostOwnerAvatar.ConfigureTrackingSources(
                    hostHeadSource.transform,
                    hostLeftSource.transform,
                    hostRightSource.transform);

                Pose expectedClientHead = ExpectedLocalPose(clientOwnerAvatar.transform, clientHeadSource.transform);
                Pose expectedClientLeftHand = ExpectedLocalPose(clientOwnerAvatar.transform, clientLeftSource.transform);
                Pose expectedClientRightHand = ExpectedLocalPose(clientOwnerAvatar.transform, clientRightSource.transform);
                Pose expectedHostHead = ExpectedLocalPose(hostOwnerAvatar.transform, hostHeadSource.transform);
                Pose expectedHostLeftHand = ExpectedLocalPose(hostOwnerAvatar.transform, hostLeftSource.transform);
                Pose expectedHostRightHand = ExpectedLocalPose(hostOwnerAvatar.transform, hostRightSource.transform);

                yield return WaitFor(
                    () => AvatarPoseMatches(
                              hostCopyOfClientAvatar,
                              clientRootPose,
                              expectedClientHead,
                              expectedClientLeftHand,
                              expectedClientRightHand) &&
                          AvatarPoseMatches(
                              clientCopyOfHostAvatar,
                              hostRootPose,
                              expectedHostHead,
                              expectedHostLeftHand,
                              expectedHostRightHand),
                    "Fallback proxy avatar poses did not synchronize between owners and remote copies.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clientHeadSource);
                UnityEngine.Object.DestroyImmediate(clientLeftSource);
                UnityEngine.Object.DestroyImmediate(clientRightSource);
                UnityEngine.Object.DestroyImmediate(hostHeadSource);
                UnityEngine.Object.DestroyImmediate(hostLeftSource);
                UnityEngine.Object.DestroyImmediate(hostRightSource);
            }
        }

        [UnityTest]
        public IEnumerator ClientMenuShowsSessionEndedAndReconnectsAfterLanHostRestarts()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);
            LanMultiplayerScreenController hostMenu = CreateLanScreen("Host LAN Screen", hostSession);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            LanMultiplayerScreenController clientMenu = CreateLanScreen("Client LAN Screen", clientSession);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);
            // A bare address joins on the default port by design; this host is on a test port.
            LanAddressField(clientMenu).value = $"{BlockiverseNetworkConfig.DefaultAddress}:{port}";

            hostMenu.StartLanHost();
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host screen did not start host.");

            clientMenu.JoinLanSession();
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client screen did not connect before host shutdown.");

            hostMenu.StopSession();
            yield return WaitFor(
                () => hostSession.CurrentState == BlockiverseConnectionState.Stopped &&
                      clientSession.CurrentState == BlockiverseConnectionState.Disconnected &&
                      !hostSession.NetworkManager.IsListening &&
                      !clientSession.NetworkManager.IsListening &&
                      !hostSession.NetworkManager.ShutdownInProgress &&
                      !clientSession.NetworkManager.ShutdownInProgress,
                "Host shutdown did not return the client to a disconnected menu state.");

            clientMenu.RefreshStatus();
            Assert.That(clientMenu.IsShowingSessionEndedMessage, Is.True);
            // The uGUI version parented the menu under a deliberately disabled Canvas here and
            // asserted the recovery path re-enabled it, because a client whose menu had been
            // switched off with the gameplay HUD had no way back. A routed UI Toolkit screen is
            // shown by the host from router state instead, so the equivalent guarantee is that
            // the screen is still bound and still repainting its status after the session died.
            Assert.That(clientMenu.IsBound, Is.True,
                "The LAN screen must survive the session ending — it is the reconnect surface.");
            StringAssert.Contains("LAN session ended because the host disconnected", LanStatusText(clientMenu));
            StringAssert.Contains($"Use Join to reconnect to {BlockiverseNetworkConfig.DefaultAddress}:{port}", LanStatusText(clientMenu));
            string lowerStatusText = LanStatusText(clientMenu).ToLowerInvariant();
            Assert.That(lowerStatusText, Does.Not.Contain("matchmaking"));
            Assert.That(lowerStatusText, Does.Not.Contain("relay"));
            Assert.That(lowerStatusText, Does.Not.Contain("lobby"));
            Assert.That(LanButton(clientMenu, "bv-lan-join").enabledSelf, Is.True);
            Assert.That(LanButton(clientMenu, "bv-lan-stop").enabledSelf, Is.False);

            hostMenu.StartLanHost();
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host screen did not restart host.");

            clientMenu.JoinLanSession();
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      clientSession.CurrentState == BlockiverseConnectionState.ConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client screen did not reconnect after the LAN host restarted.");

            clientMenu.RefreshStatus();
            Assert.That(clientMenu.IsShowingSessionEndedMessage, Is.False);
            StringAssert.Contains("Connected to LAN session", LanStatusText(clientMenu));
        }

        [UnityTest]
        public IEnumerator ClientMenuShowsJoinFailedInsteadOfSessionEndedWhenHostUnavailable()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            LanMultiplayerScreenController clientMenu = CreateLanScreen("Client LAN Screen", clientSession);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            clientSession.Configure(testConfig);
            clientSession.UnityTransport.ConnectTimeoutMS = 50;
            clientSession.UnityTransport.MaxConnectAttempts = 1;
            LanAddressField(clientMenu).value = BlockiverseNetworkConfig.DefaultAddress;

            LogAssert.Expect(LogType.Error, new Regex(@"^Failed to connect to server\. Possible reasons:"));
            clientMenu.JoinLanSession();
            yield return WaitFor(
                () => clientSession.CurrentState == BlockiverseConnectionState.Disconnected &&
                      !clientSession.NetworkManager.IsListening &&
                      !clientSession.NetworkManager.ShutdownInProgress,
                "Client did not return to a disconnected state after joining an unavailable LAN host.",
                timeoutSeconds: 5.0f);

            clientMenu.RefreshStatus();
            Assert.That(clientMenu.IsShowingSessionEndedMessage, Is.False);
            StringAssert.Contains("Unable to reach LAN session", LanStatusText(clientMenu));
            Assert.That(LanStatusText(clientMenu), Does.Not.Contain("host disconnected"));
            Assert.That(LanButton(clientMenu, "bv-lan-join").enabledSelf, Is.True);
            Assert.That(LanButton(clientMenu, "bv-lan-stop").enabledSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator ClientStopSessionDoesNotShowHostDisconnectedUx()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            LanMultiplayerScreenController clientMenu = CreateLanScreen("Client LAN Screen", clientSession);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect to host.");

            clientMenu.StopSession();
            yield return WaitFor(
                () => clientSession.CurrentState == BlockiverseConnectionState.Stopped &&
                      !clientSession.NetworkManager.IsListening &&
                      !clientSession.NetworkManager.ShutdownInProgress,
                "Client stop did not finish as a local stopped session.");

            clientMenu.RefreshStatus();
            Assert.That(clientMenu.IsShowingSessionEndedMessage, Is.False);
            StringAssert.Contains("LAN session stopped", LanStatusText(clientMenu));
            Assert.That(LanStatusText(clientMenu), Does.Not.Contain("host disconnected"));
        }

        [UnityTest]
        public IEnumerator HostShutdownPersistsWorldBeforeClientDisconnectAndRestoresOnRestart()
        {
            yield return LoadMultiplayerTestScene();

            string savePath = CreateTempSavePath();
            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            CreativeWorldManager worldManager = CreateCreativeWorldManager("Host Save World");
            MultiplayerChunkAuthoritySync hostChunkSync = ConfigureChunkSync(hostSession, worldManager);
            MultiplayerSurvivalSync hostSurvivalSync = ConfigureSurvivalSync(hostSession, hostChunkSync, worldManager);
            MultiplayerWorldPersistence persistence = ConfigurePersistence(hostSession, worldManager, savePath);
            CreativeWorldManager clientWorldManager = CreateCreativeWorldManager("Client Save World");
            MultiplayerChunkAuthoritySync clientChunkSync = ConfigureChunkSync(clientSession, clientWorldManager);
            ConfigureSurvivalSync(clientSession, clientChunkSync, clientWorldManager);
            var editPosition = new BlockPosition(2, 2, 2);
            var restartEditPosition = new BlockPosition(3, 2, 2);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);
            bool clientWasListeningDuringShutdownPreparation = false;

            bool CaptureShutdownPreparation(out string failureReason)
            {
                failureReason = string.Empty;
                clientWasListeningDuringShutdownPreparation = clientSession.NetworkManager.IsListening;
                return true;
            }

            try
            {
                hostSession.Configure(testConfig);
                clientSession.Configure(testConfig);
                hostSession.HostShutdownPreparing += CaptureShutdownPreparation;

                Assert.That(hostSession.StartHost(), Is.True);
                yield return WaitFor(
                    () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                    "Host did not start.");

                Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(
                    () => clientSession.NetworkManager.IsConnectedClient &&
                          hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                    "Client did not connect to host.");

                yield return WaitFor(
                    () => hostSurvivalSync.BuildPersistedPlayerInventories().Count == 1,
                    "Host did not register the client's persistent player identity.");

                ulong clientId = clientSession.NetworkManager.LocalClientId;
                hostSurvivalSync.LocalInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 3));
                hostSurvivalSync.SelectedHotbarSlotIndex = 0;
                hostSurvivalSync.GetInventory(clientId).SetSlot(1, new ItemStack(ItemId.FieldBandage, 2));
                hostSurvivalSync.SharedCrateInventory.SetSlot(2, new ItemStack(ItemId.Embercoal, 1));

                worldManager.World.SetBlock(editPosition, BlockRegistry.LumenQuartzCluster);
                persistence.SendMessage("OnApplicationPause", true);
                Assert.That(persistence.LastApplicationPauseSaveAttempted, Is.True);
                Assert.That(persistence.LastApplicationPauseSaveSucceeded, Is.True, persistence.LastFailureReason);
                WorldLoadResult pauseSaved = new WorldSaveService().Load(savePath);
                Assert.That(pauseSaved.Success, Is.True, pauseSaved.Error);
                Assert.That(pauseSaved.CreateInventory().GetSlot(0), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 3)));
                Assert.That(pauseSaved.Data.MultiplayerPlayerInventories, Has.Length.EqualTo(1));
                Assert.That(
                    WorldSaveService.CreateInventoryFromData(pauseSaved.Data.SharedCrateInventory).GetSlot(2),
                    Is.EqualTo(new ItemStack(ItemId.Embercoal, 1)));
                hostSession.StopSession();

                Assert.That(hostSession.LastStopRequestSucceeded, Is.True);
                Assert.That(persistence.LastShutdownSaveAttempted, Is.True);
                Assert.That(persistence.LastShutdownSaveSucceeded, Is.True);
                Assert.That(clientWasListeningDuringShutdownPreparation, Is.True);

                yield return WaitFor(
                    () => hostSession.CurrentState == BlockiverseConnectionState.Stopped &&
                          clientSession.CurrentState == BlockiverseConnectionState.Disconnected &&
                          !hostSession.NetworkManager.IsListening &&
                          !clientSession.NetworkManager.IsListening,
                    "Host shutdown did not stop after saving the world.");

                Assert.That(Directory.Exists(savePath), Is.True);
                WorldLoadResult saved = new WorldSaveService().Load(savePath);
                Assert.That(saved.Success, Is.True, saved.Error);
                Assert.That(saved.CreateInventory().GetSlot(0), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 3)));
                Assert.That(saved.Data.MultiplayerPlayerInventories, Has.Length.EqualTo(1));
                Assert.That(
                    WorldSaveService.CreateInventoryFromData(saved.Data.MultiplayerPlayerInventories[0].Inventory).GetSlot(1),
                    Is.EqualTo(new ItemStack(ItemId.FieldBandage, 2)));
                Assert.That(
                    WorldSaveService.CreateInventoryFromData(saved.Data.SharedCrateInventory).GetSlot(2),
                    Is.EqualTo(new ItemStack(ItemId.Embercoal, 1)));

                worldManager.World.SetBlock(editPosition, BlockRegistry.Air);
                hostSurvivalSync.LocalInventory.ClearSlot(0);
                hostSurvivalSync.SharedCrateInventory.ClearSlot(2);

                Assert.That(hostSession.StartHost(), Is.True);
                yield return WaitFor(
                    () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                    "Host did not restart.");

                Assert.That(persistence.LastHostLoadAttempted, Is.True);
                Assert.That(persistence.LastHostLoadSucceeded, Is.True);
                Assert.That(worldManager.World.GetBlock(editPosition), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
                Assert.That(hostSurvivalSync.LocalInventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 3)));
                Assert.That(hostSurvivalSync.SharedCrateInventory.GetSlot(2), Is.EqualTo(new ItemStack(ItemId.Embercoal, 1)));
                Assert.That(
                    hostSurvivalSync.BuildPersistedPlayerInventories()
                        .Select(player => player.Inventory.GetSlot(1))
                        .Any(stack => stack.Equals(new ItemStack(ItemId.FieldBandage, 2))),
                    Is.True);

                worldManager.World.SetBlock(restartEditPosition, BlockRegistry.LooseLoam);
                hostSession.StopSession();

                Assert.That(hostSession.LastStopRequestSucceeded, Is.True);
                Assert.That(persistence.LastShutdownSaveAttempted, Is.True);
                Assert.That(persistence.LastShutdownSaveSucceeded, Is.True);

                yield return WaitFor(
                    () => hostSession.CurrentState == BlockiverseConnectionState.Stopped &&
                          !hostSession.NetworkManager.IsListening,
                    "Restarted host did not stop after saving the world.");

                worldManager.World.SetBlock(editPosition, BlockRegistry.Air);
                worldManager.World.SetBlock(restartEditPosition, BlockRegistry.Air);

                Assert.That(hostSession.StartHost(), Is.True);
                yield return WaitFor(
                    () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                    "Host did not restart after the second shutdown save.");

                Assert.That(worldManager.World.GetBlock(editPosition), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
                Assert.That(worldManager.World.GetBlock(restartEditPosition), Is.EqualTo(BlockRegistry.LooseLoam));
            }
            finally
            {
                hostSession.HostShutdownPreparing -= CaptureShutdownPreparation;
                DeleteIfExists(savePath);
            }
        }

        [UnityTest]
        public IEnumerator HostStartWithMissingMultiplayerSaveInitializesFreshGeneratedWorld()
        {
            yield return LoadMultiplayerTestScene();

            string savePath = CreateTempSavePath();
            DeleteIfExists(savePath);
            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            CreativeWorldManager worldManager = CreateCreativeWorldManager(
                "Host Existing Single Player World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 3210, groundHeight: 2));
            var stalePosition = new BlockPosition(2, 4, 2);
            worldManager.World.SetBlock(stalePosition, BlockRegistry.LumenQuartzCluster);
            worldManager.SetGameMode(WorldGameMode.Creative);
            MultiplayerChunkAuthoritySync chunkSync = ConfigureChunkSync(hostSession, worldManager);
            MultiplayerSurvivalSync survivalSync = ConfigureSurvivalSync(hostSession, chunkSync, worldManager);
            survivalSync.LocalInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 2));
            survivalSync.SharedCrateInventory.SetSlot(0, new ItemStack(ItemId.Embercoal, 1));
            MultiplayerWorldPersistence persistence = ConfigurePersistence(hostSession, worldManager, savePath);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            try
            {
                hostSession.Configure(testConfig);

                Assert.That(hostSession.StartHost(), Is.True);
                yield return WaitFor(
                    () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                    "Host did not start with a missing multiplayer save.");

                Assert.That(persistence.LastHostLoadAttempted, Is.False);
                Assert.That(persistence.LastFailureReason, Is.Empty);
                Assert.That(worldManager.World.Bounds.Width, Is.EqualTo(WorldGenerationSettings.CreateDefaultSurvivalTerrain().Bounds.Width));
                Assert.That(worldManager.World.Bounds.Height, Is.EqualTo(WorldGenerationSettings.CreateDefaultSurvivalTerrain().Bounds.Height));
                Assert.That(worldManager.World.Bounds.Depth, Is.EqualTo(WorldGenerationSettings.CreateDefaultSurvivalTerrain().Bounds.Depth));
                Assert.That(worldManager.World.Seed, Is.EqualTo(6401));
                Assert.That(worldManager.GameMode, Is.EqualTo(WorldGameMode.Survival));
                Assert.That(survivalSync.LocalInventory.GetSlot(0).IsEmpty, Is.True);
                Assert.That(survivalSync.SharedCrateInventory.GetSlot(0).IsEmpty, Is.True);
                Assert.That(survivalSync.CurrentMode, Is.EqualTo(PlayerModeState.Survival));
            }
            finally
            {
                DeleteIfExists(savePath);
            }
        }

        [UnityTest]
        public IEnumerator HostStartRegeneratesSavedWorldThatDoesNotMatchInitializedWorld()
        {
            yield return LoadMultiplayerTestScene();

            string savePath = CreateTempSavePath();
            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            CreativeWorldManager worldManager = CreateCreativeWorldManager("Host Mismatched Save World");
            MultiplayerChunkAuthoritySync chunkSync = ConfigureChunkSync(hostSession, worldManager);
            ConfigureSurvivalSync(hostSession, chunkSync, worldManager);
            MultiplayerWorldPersistence persistence = ConfigurePersistence(hostSession, worldManager, savePath);
            var savedBlockPosition = new BlockPosition(3, 10, 3);
            VoxelWorld savedWorld = new VoxelWorld(new WorldBounds(16, 64, 16), chunkSize: 16, seed: 2026);
            savedWorld.SetBlock(savedBlockPosition, BlockRegistry.LumenQuartzCluster);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            try
            {
                new WorldSaveService().Save(savePath, "mismatched-save", savedWorld, worldPreset: "flat_builder");
                hostSession.Configure(testConfig);

                Assert.That(hostSession.StartHost(), Is.True);
                yield return WaitFor(
                    () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                    "Host did not start after regenerating a saved multiplayer world.");

                Assert.That(persistence.LastHostLoadAttempted, Is.True);
                Assert.That(persistence.LastHostLoadSucceeded, Is.True);
                Assert.That(persistence.LastFailureReason, Is.Empty);
                Assert.That(worldManager.World.Bounds.Width, Is.EqualTo(16));
                Assert.That(worldManager.World.Bounds.Height, Is.EqualTo(64));
                Assert.That(worldManager.World.Bounds.Depth, Is.EqualTo(16));
                Assert.That(worldManager.World.Seed, Is.EqualTo(2026));
                Assert.That(worldManager.World.GetBlock(savedBlockPosition), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
            }
            finally
            {
                DeleteIfExists(savePath);
            }
        }

        [UnityTest]
        public IEnumerator RepeatedHostShutdownSaveFailureAllowsForcedStop()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            LanMultiplayerScreenController hostMenu = CreateLanScreen("Host LAN Screen", hostSession);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            CreativeWorldManager worldManager = CreateCreativeWorldManager("Host Save Failure World");
            // Configure rejects untrusted paths up front, so an invalid path can no longer reach
            // the save itself. Use a trusted temp path and block it with a plain file below so the
            // shutdown save fails inside WorldSaveService instead.
            string savePath = CreateTempSavePath();
            MultiplayerWorldPersistence persistence = ConfigurePersistence(hostSession, worldManager, savePath);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect to host.");

            // A regular file at the save path makes the save's Directory.CreateDirectory throw.
            File.WriteAllText(savePath, "occupies the multiplayer save path");

            LogAssert.Expect(
                LogType.Error,
                new Regex(@"\[Blockiverse\]\[Persistence\] Failed to save multiplayer host world before shutdown.*exception=IOException"));

            hostMenu.StopSession();
            yield return null;

            Assert.That(hostSession.LastStopRequestSucceeded, Is.False);
            Assert.That(hostSession.LastStopForcedAfterPreparationFailure, Is.False);
            Assert.That(hostSession.ConsecutiveHostShutdownPreparationFailures, Is.EqualTo(1));
            Assert.That(hostSession.CurrentState, Is.EqualTo(BlockiverseConnectionState.Hosting));
            Assert.That(hostSession.NetworkManager.IsListening, Is.True);
            Assert.That(clientSession.NetworkManager.IsListening, Is.True);
            Assert.That(clientSession.NetworkManager.IsConnectedClient, Is.True);
            Assert.That(persistence.LastShutdownSaveAttempted, Is.True);
            Assert.That(persistence.LastShutdownSaveSucceeded, Is.False);
            StringAssert.Contains("Unable to save multiplayer world before host shutdown", hostSession.LastDisconnectReason);
            hostMenu.RefreshStatus();
            StringAssert.Contains("Unable to stop LAN session", LanStatusText(hostMenu));
            StringAssert.Contains("Unable to save multiplayer world before host shutdown", LanStatusText(hostMenu));

            LogAssert.Expect(
                LogType.Error,
                new Regex(@"\[Blockiverse\]\[Persistence\] Failed to save multiplayer host world before shutdown.*exception=IOException"));

            hostMenu.StopSession();
            yield return null;

            Assert.That(hostSession.LastStopRequestSucceeded, Is.True);
            Assert.That(hostSession.LastStopForcedAfterPreparationFailure, Is.True);
            Assert.That(hostSession.ConsecutiveHostShutdownPreparationFailures, Is.EqualTo(BlockiverseNetworkSession.ForcedHostShutdownPreparationFailureThreshold));
            StringAssert.Contains("Stopping LAN session without the latest shutdown save", LanStatusText(hostMenu));
            StringAssert.Contains("Unable to save multiplayer world before host shutdown", LanStatusText(hostMenu));

            yield return WaitFor(
                () => !hostSession.NetworkManager.IsListening &&
                      hostSession.CurrentState == BlockiverseConnectionState.Stopped &&
                      !clientSession.NetworkManager.IsConnectedClient,
                "Host did not stop after forced shutdown.");
        }

        [UnityTest]
        public IEnumerator ClientBlockMutationRequestsAreHostValidatedBroadcastAndLateJoinSynced()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            BlockiverseNetworkSession observerClientSession = CreateClientSession(hostSession);
            BlockiverseNetworkSession lateJoinClientSession = CreateClientSession(hostSession);
            CreativeWorldManager hostWorldManager = CreateCreativeWorldManager("Host Chunk Authority World");
            CreativeWorldManager clientWorldManager = CreateCreativeWorldManager(
                "Client Chunk Authority World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 1220, groundHeight: 2));
            CreativeWorldManager observerWorldManager = CreateCreativeWorldManager(
                "Observer Chunk Authority World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 1219, groundHeight: 2));
            CreativeWorldManager lateJoinWorldManager = CreateCreativeWorldManager(
                "Late Join Chunk Authority World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 1221, groundHeight: 2));
            MultiplayerChunkAuthoritySync hostSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientSync = ConfigureChunkSync(clientSession, clientWorldManager);
            MultiplayerChunkAuthoritySync observerSync = ConfigureChunkSync(observerClientSession, observerWorldManager);
            MultiplayerChunkAuthoritySync lateJoinSync = ConfigureChunkSync(lateJoinClientSession, lateJoinWorldManager);
            var editPosition = new BlockPosition(2, 2, 2);
            var stalePosition = new BlockPosition(3, 2, 2);
            var postLateJoinPosition = new BlockPosition(4, 2, 2);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);
            observerClientSession.Configure(testConfig);
            lateJoinClientSession.Configure(testConfig);
            hostWorldManager.World.SetBlock(stalePosition, BlockRegistry.LooseLoam);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for chunk authority sync.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for chunk authority sync.");

            Assert.That(observerClientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => observerClientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 3,
                "Observer client did not connect for chunk authority sync.");

            yield return WaitFor(
                () => clientSync.Diagnostics.AppliedGenerationSnapshotCount >= 1 &&
                      clientSync.HasHostGenerationSnapshotForSession &&
                      clientWorldManager.World.Bounds == hostWorldManager.World.Bounds &&
                      clientWorldManager.World.Seed == hostWorldManager.World.Seed &&
                      clientWorldManager.World.GetBlock(stalePosition) == BlockRegistry.LooseLoam &&
                      observerSync.Diagnostics.AppliedGenerationSnapshotCount >= 1 &&
                      observerSync.HasHostGenerationSnapshotForSession &&
                      observerWorldManager.World.Bounds == hostWorldManager.World.Bounds &&
                      observerWorldManager.World.Seed == hostWorldManager.World.Seed &&
                      observerWorldManager.World.GetBlock(stalePosition) == BlockRegistry.LooseLoam,
                "Connected clients did not replace local generation with the host-owned world snapshot.");

            BlockMutationResult requestResult = clientSync.TrySubmitMutation(
                editPosition,
                BlockRegistry.LumenQuartzCluster,
                out SetBlockCommand clientCommand,
                out bool requestSentToHost);

            Assert.That(requestSentToHost, Is.True);
            Assert.That(requestResult.PendingHostValidation, Is.True);
            Assert.That(requestResult.RpcRequestId, Is.EqualTo(1));
            Assert.That(clientCommand, Is.Null);
            Assert.That(clientSync.Diagnostics.LastSentMutationRequestId, Is.EqualTo(1));
            Assert.That(clientSync.Diagnostics.PendingMutationRequestCount, Is.EqualTo(1));
            Assert.That(clientWorldManager.World.GetBlock(editPosition), Is.EqualTo(BlockRegistry.Air));

            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(editPosition) == BlockRegistry.LumenQuartzCluster &&
                      clientWorldManager.World.GetBlock(editPosition) == BlockRegistry.LumenQuartzCluster &&
                      observerWorldManager.World.GetBlock(editPosition) == BlockRegistry.LumenQuartzCluster,
                "Host did not validate and broadcast the client block mutation.");

            Assert.That(hostSync.CurrentBoundary.OwnsMutationValidation, Is.True);
            Assert.That(hostSync.CurrentBoundary.CanBroadcastDeltas, Is.True);
            Assert.That(clientSync.CurrentBoundary.MustRequestMutations, Is.True);
            Assert.That(clientSync.CurrentBoundary.CanBroadcastDeltas, Is.False);
            Assert.That(hostSync.Diagnostics.ReceivedMutationRequestCount, Is.EqualTo(1));
            Assert.That(hostSync.Diagnostics.LastReceivedMutationRequestId, Is.EqualTo(1));
            Assert.That(hostSync.Diagnostics.BroadcastDeltaCount, Is.EqualTo(1));
            Assert.That(hostSync.RecordedChunkDeltas, Has.Count.EqualTo(1));
            Assert.That(hostSync.Diagnostics.LastBroadcastChunkDeltaSequence, Is.EqualTo(1));
            Assert.That(hostSync.RecordedChunkDeltas[0].SequenceId, Is.EqualTo(1));
            Assert.That(hostSync.RecordedChunkDeltas[0].Chunk, Is.EqualTo(new ChunkCoordinate(0, 0, 0)));
            Assert.That(hostSync.RecordedChunkDeltas[0].Change.Position, Is.EqualTo(editPosition));
            Assert.That(hostSync.RecordedChunkDeltas[0].Change.NewBlock, Is.EqualTo(BlockRegistry.LumenQuartzCluster));
            Assert.That(clientSync.Diagnostics.SentMutationRequestCount, Is.EqualTo(1));
            Assert.That(clientSync.Diagnostics.AppliedRemoteDeltaCount, Is.EqualTo(1));
            Assert.That(clientSync.Diagnostics.AppliedChunkDeltaCount, Is.EqualTo(1));
            Assert.That(clientSync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(1));
            Assert.That(clientSync.Diagnostics.AcceptedMutationResponseCount, Is.EqualTo(1));
            Assert.That(clientSync.Diagnostics.PendingMutationRequestCount, Is.Zero);
            Assert.That(clientSync.Diagnostics.LastCompletedMutationRequestId, Is.EqualTo(1));
            Assert.That(clientSync.LastMutationResult.RpcRequestId, Is.EqualTo(1));
            Assert.That(observerSync.Diagnostics.SentMutationRequestCount, Is.Zero);
            Assert.That(observerSync.Diagnostics.AppliedRemoteDeltaCount, Is.EqualTo(1));
            Assert.That(observerSync.Diagnostics.AppliedChunkDeltaCount, Is.EqualTo(1));
            Assert.That(observerSync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(1));
            Assert.That(observerSync.Diagnostics.AcceptedMutationResponseCount, Is.Zero);
            Assert.That(observerSync.Diagnostics.PendingMutationRequestCount, Is.Zero);
            Assert.That(observerSync.LastMutationResult.RpcRequestId, Is.Zero);

            BlockMutationResult rejectedRequest = clientSync.TrySubmitMutation(
                new BlockPosition(-1, 2, 2),
                BlockRegistry.Graystone,
                out SetBlockCommand rejectedClientCommand,
                out bool rejectedRequestSentToHost);

            Assert.That(rejectedRequestSentToHost, Is.True);
            Assert.That(rejectedRequest.PendingHostValidation, Is.True);
            Assert.That(rejectedRequest.RpcRequestId, Is.EqualTo(2));
            Assert.That(rejectedClientCommand, Is.Null);
            Assert.That(clientSync.Diagnostics.PendingMutationRequestCount, Is.EqualTo(1));

            yield return WaitFor(
                () => clientSync.LastMutationResult.RejectionReason == BlockMutationRejectionReason.PositionOutOfBounds,
                "Host did not report deterministic rejection for an invalid client mutation request.");

            Assert.That(clientSync.Diagnostics.ReceivedMutationRejectionCount, Is.EqualTo(1));
            Assert.That(clientSync.Diagnostics.PendingMutationRequestCount, Is.Zero);
            Assert.That(clientSync.Diagnostics.LastCompletedMutationRequestId, Is.EqualTo(2));
            Assert.That(clientSync.LastMutationResult.RpcRequestId, Is.EqualTo(2));

            clientWorldManager.World.SetBlock(stalePosition, BlockRegistry.Air, trackChange: false);
            BlockMutationResult staleRequest = clientSync.TrySubmitMutation(
                stalePosition,
                BlockRegistry.Graystone,
                out SetBlockCommand staleClientCommand,
                out bool staleRequestSentToHost);

            Assert.That(staleRequestSentToHost, Is.True);
            Assert.That(staleRequest.PendingHostValidation, Is.True);
            Assert.That(staleRequest.RpcRequestId, Is.EqualTo(3));
            Assert.That(staleClientCommand, Is.Null);

            yield return WaitFor(
                () => clientSync.LastMutationResult.RejectionReason == BlockMutationRejectionReason.ExpectedBlockMismatch &&
                      clientWorldManager.World.GetBlock(stalePosition) == BlockRegistry.LooseLoam,
                "Host did not reject and correct a stale client mutation request.");

            Assert.That(clientSync.Diagnostics.ReceivedMutationRejectionCount, Is.EqualTo(2));
            Assert.That(hostSync.Diagnostics.LastReceivedMutationRequestId, Is.EqualTo(3));
            Assert.That(clientSync.Diagnostics.PendingMutationRequestCount, Is.Zero);
            Assert.That(clientSync.Diagnostics.LastCompletedMutationRequestId, Is.EqualTo(3));
            Assert.That(clientSync.LastMutationResult.RpcRequestId, Is.EqualTo(3));

            Assert.That(lateJoinClientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => lateJoinClientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 4,
                "Late join client did not connect for chunk authority sync.");

            yield return WaitFor(
                () => lateJoinWorldManager.World.GetBlock(editPosition) == BlockRegistry.LumenQuartzCluster,
                "Late join client did not receive the host chunk snapshot.");

            Assert.That(hostSync.CurrentBoundary.CanServeLateJoinSync, Is.True);
            Assert.That(hostSync.Diagnostics.SentLateJoinSnapshotCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(lateJoinSync.HasHostGenerationSnapshotForSession, Is.True);
            Assert.That(lateJoinSync.Diagnostics.AppliedGenerationSnapshotCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(lateJoinSync.Diagnostics.AppliedSnapshotBlockCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(lateJoinSync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(hostSync.Diagnostics.LastBroadcastChunkDeltaSequence));
            Assert.That(lateJoinWorldManager.World.Bounds, Is.EqualTo(hostWorldManager.World.Bounds));
            Assert.That(lateJoinWorldManager.World.Seed, Is.EqualTo(hostWorldManager.World.Seed));
            Assert.That(lateJoinWorldManager.GenerationPreset, Is.EqualTo(hostWorldManager.GenerationPreset));

            BlockMutationResult postLateJoinRequest = clientSync.TrySubmitMutation(
                postLateJoinPosition,
                BlockRegistry.Graystone,
                out SetBlockCommand postLateJoinClientCommand,
                out bool postLateJoinRequestSentToHost);

            Assert.That(postLateJoinRequestSentToHost, Is.True);
            Assert.That(postLateJoinRequest.PendingHostValidation, Is.True);
            Assert.That(postLateJoinRequest.RpcRequestId, Is.EqualTo(4));
            Assert.That(postLateJoinClientCommand, Is.Null);
            Assert.That(clientSync.Diagnostics.PendingMutationRequestCount, Is.EqualTo(1));

            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(postLateJoinPosition) == BlockRegistry.Graystone &&
                      clientWorldManager.World.GetBlock(postLateJoinPosition) == BlockRegistry.Graystone &&
                      observerWorldManager.World.GetBlock(postLateJoinPosition) == BlockRegistry.Graystone &&
                      lateJoinWorldManager.World.GetBlock(postLateJoinPosition) == BlockRegistry.Graystone,
                "Late join client did not remain synchronized with subsequent host chunk deltas.");

            Assert.That(hostSync.Diagnostics.BroadcastDeltaCount, Is.EqualTo(2));
            Assert.That(hostSync.RecordedChunkDeltas, Has.Count.EqualTo(2));
            Assert.That(hostSync.Diagnostics.LastBroadcastChunkDeltaSequence, Is.EqualTo(2));
            Assert.That(hostSync.RecordedChunkDeltas[1].SequenceId, Is.EqualTo(2));
            Assert.That(
                hostSync.RecordedChunkDeltas[1].Chunk,
                Is.EqualTo(ChunkCoordinate.FromBlockPosition(postLateJoinPosition, hostWorldManager.World.ChunkSize)));
            Assert.That(hostSync.RecordedChunkDeltas[1].Change.Position, Is.EqualTo(postLateJoinPosition));
            Assert.That(hostSync.RecordedChunkDeltas[1].Change.NewBlock, Is.EqualTo(BlockRegistry.Graystone));
            Assert.That(clientSync.Diagnostics.AppliedRemoteDeltaCount, Is.EqualTo(2));
            Assert.That(clientSync.Diagnostics.AppliedChunkDeltaCount, Is.EqualTo(2));
            Assert.That(clientSync.Diagnostics.AcceptedMutationResponseCount, Is.EqualTo(2));
            Assert.That(clientSync.Diagnostics.PendingMutationRequestCount, Is.Zero);
            Assert.That(clientSync.Diagnostics.LastCompletedMutationRequestId, Is.EqualTo(4));
            Assert.That(clientSync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(2));
            Assert.That(observerSync.Diagnostics.AppliedRemoteDeltaCount, Is.EqualTo(2));
            Assert.That(observerSync.Diagnostics.AppliedChunkDeltaCount, Is.EqualTo(2));
            Assert.That(observerSync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(2));
            Assert.That(lateJoinSync.Diagnostics.AppliedRemoteDeltaCount, Is.EqualTo(1));
            Assert.That(lateJoinSync.Diagnostics.AppliedChunkDeltaCount, Is.EqualTo(1));
            Assert.That(lateJoinSync.Diagnostics.AcceptedMutationResponseCount, Is.Zero);
            Assert.That(lateJoinSync.Diagnostics.PendingMutationRequestCount, Is.Zero);
            Assert.That(lateJoinSync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(2));

            clientSession.StopSession();
            yield return WaitFor(
                () => !clientSession.NetworkManager.IsListening,
                "Client did not stop after chunk authority sync validation.");
            Assert.That(clientSync.HasHostGenerationSnapshotForSession, Is.False);
            Assert.That(clientSync.Diagnostics.PendingMutationRequestCount, Is.Zero);
            Assert.That(clientSync.Diagnostics.LastSentMutationRequestId, Is.Zero);
            Assert.That(clientSync.Diagnostics.LastCompletedMutationRequestId, Is.Zero);
        }

        // The regression test for the defect batching exists to fix: before the late-join
        // snapshot was split into bounded messages, one oversized message went undelivered and
        // the joining client never received a world at all. The old ceiling sat near 380 changed
        // blocks, which a played world crosses within minutes of fluid flow and crop growth
        // alone, so this deliberately builds a world several times past it.
        [UnityTest]
        public IEnumerator LateJoinSyncsAWorldWithFarMoreChangedBlocksThanFitOneMessage()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession lateJoinSession = CreateClientSession(hostSession);
            var hostSettings = new WorldGenerationSettings(
                width: 32,
                height: 16,
                depth: 32,
                chunkSize: 16,
                seed: 7300,
                groundHeight: 4);
            CreativeWorldManager hostWorldManager = CreateCreativeWorldManager("Large Snapshot Host World", hostSettings);
            CreativeWorldManager lateJoinWorldManager = CreateCreativeWorldManager(
                "Large Snapshot Late Join World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 7301, groundHeight: 2));
            MultiplayerChunkAuthoritySync hostSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync lateJoinSync = ConfigureChunkSync(lateJoinSession, lateJoinWorldManager);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            lateJoinSession.Configure(testConfig);

            // Mutate the host world directly: this stands in for the accumulated changed-block
            // set a played world carries (player edits, fluid flow, crop growth, snow settle).
            const int changedBlockCount = 2000;
            var changedPositions = new List<BlockPosition>(changedBlockCount);
            // Spans several layers: one y level only holds width*depth (1024 here), which is
            // fewer batches than a single frame sends and would leave pacing untested.
            int placed = 0;
            for (int y = hostSettings.GroundHeight;
                 y < hostSettings.Bounds.Height - 1 && placed < changedBlockCount;
                 y++)
            {
                for (int x = 0; x < hostSettings.Bounds.Width && placed < changedBlockCount; x++)
                {
                    for (int z = 0; z < hostSettings.Bounds.Depth && placed < changedBlockCount; z++)
                    {
                        var position = new BlockPosition(x, y, z);
                        hostWorldManager.World.SetBlock(position, BlockRegistry.Graystone);
                        changedPositions.Add(position);
                        placed++;
                    }
                }
            }

            Assert.That(placed, Is.EqualTo(changedBlockCount), "The test world must actually reach the target block count.");

            Assert.That(
                hostWorldManager.World.GetChangedBlocks().Count,
                Is.GreaterThan(MultiplayerChunkAuthoritySync.SnapshotBatchMaxBlocks * 2),
                "The host world must exceed a single batch several times over for this to be a real test.");

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for the large late-join snapshot.");

            int expectedChangedBlocks = hostWorldManager.World.GetChangedBlocks().Count;
            int expectedBatches =
                (expectedChangedBlocks + MultiplayerChunkAuthoritySync.SnapshotBatchMaxBlocks - 1) /
                MultiplayerChunkAuthoritySync.SnapshotBatchMaxBlocks;

            // Sampling starts BEFORE the client connects, so the whole send is observed. If it
            // started after, a synchronous send would already have finished, every delta would
            // be zero, and the cap assertion below would pass while proving nothing.
            Assert.That(lateJoinSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);

            int previousSent = hostSync.Diagnostics.SentSnapshotBatchCount;
            int largestFrameBurst = 0;
            float pacingDeadline = Time.realtimeSinceStartup + 25.0f;

            while (!lateJoinSync.HasHostGenerationSnapshotForSession &&
                   Time.realtimeSinceStartup < pacingDeadline)
            {
                yield return null;
                int sent = hostSync.Diagnostics.SentSnapshotBatchCount;
                largestFrameBurst = Mathf.Max(largestFrameBurst, sent - previousSent);
                previousSent = sent;
            }

            Assert.That(
                lateJoinSession.NetworkManager.IsConnectedClient,
                Is.True,
                "Late join client did not connect for the large late-join snapshot.");
            Assert.That(
                lateJoinSync.HasHostGenerationSnapshotForSession,
                Is.True,
                "Late join client never received the batched world snapshot.");
            Assert.That(
                largestFrameBurst,
                Is.GreaterThan(0),
                "The send was never observed in flight, so the pacing assertion would be vacuous.");
            Assert.That(
                expectedBatches,
                Is.GreaterThan(MultiplayerChunkAuthoritySync.SnapshotBatchesPerFrame),
                "This world must need more batches than one frame sends, or pacing is untested.");
            Assert.That(
                largestFrameBurst,
                Is.LessThanOrEqualTo(MultiplayerChunkAuthoritySync.SnapshotBatchesPerFrame),
                "Snapshot batches must be paced across frames, not queued in one burst.");

            Assert.That(hostSync.Diagnostics.SentLateJoinSnapshotCount, Is.EqualTo(1));
            Assert.That(hostSync.Diagnostics.SentSnapshotBatchCount, Is.EqualTo(expectedBatches));
            Assert.That(lateJoinSync.Diagnostics.AppliedSnapshotBatchCount, Is.EqualTo(expectedBatches));
            Assert.That(lateJoinSync.Diagnostics.AppliedSnapshotBlockCount, Is.EqualTo(expectedChangedBlocks));
            Assert.That(lateJoinWorldManager.World.Bounds, Is.EqualTo(hostWorldManager.World.Bounds));
            Assert.That(lateJoinWorldManager.World.Seed, Is.EqualTo(hostWorldManager.World.Seed));

            // Spot-check the ends and the middle rather than all 900: a batch boundary bug shows
            // up as a contiguous run of missing blocks, which any of these would catch.
            foreach (int index in new[] { 0, 1, changedPositions.Count / 2, changedPositions.Count - 2, changedPositions.Count - 1 })
            {
                Assert.That(
                    lateJoinWorldManager.World.GetBlock(changedPositions[index]),
                    Is.EqualTo(BlockRegistry.Graystone),
                    $"Changed block {index} of {changedPositions.Count} did not survive the batched snapshot.");
            }

            int mismatches = 0;
            foreach (BlockPosition position in changedPositions)
            {
                if (lateJoinWorldManager.World.GetBlock(position) != BlockRegistry.Graystone)
                    mismatches++;
            }

            Assert.That(mismatches, Is.Zero, "Every changed block should have arrived across the batches.");

            lateJoinSession.StopSession();
            yield return WaitFor(
                () => !lateJoinSession.NetworkManager.IsListening,
                "Late join client did not stop after the large snapshot test.");
        }

        [UnityTest]
        public IEnumerator HostRejectsAClientEditFarOutsideItsReach()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            var settings = new WorldGenerationSettings(
                width: 32,
                height: 16,
                depth: 32,
                chunkSize: 16,
                seed: 7400,
                groundHeight: 4);
            CreativeWorldManager hostWorldManager = CreateCreativeWorldManager("Reach Host World", settings);
            CreativeWorldManager clientWorldManager = CreateCreativeWorldManager("Reach Client World", settings);
            MultiplayerChunkAuthoritySync hostSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientSync = ConfigureChunkSync(clientSession, clientWorldManager);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for the reach check.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for the reach check.");

            yield return WaitFor(
                () => clientSync.HasHostGenerationSnapshotForSession,
                "Client did not receive the world snapshot before the reach check.");

            // Positions are derived from the head the host actually resolves rather than a fixed
            // coordinate: the owner republishes its pose every frame, so anything this test wrote
            // into the host's copy of the player object would be overwritten moments later.
            ulong clientId = clientSession.NetworkManager.LocalClientId;
            yield return WaitFor(
                () => hostSession.TryResolvePlayerHeadWorldPosition(clientId, out _),
                "Host never resolved the client's head position for the reach check.");

            Assert.That(hostSession.TryResolvePlayerHeadWorldPosition(clientId, out Vector3 headPosition), Is.True);

            var nearPosition = new BlockPosition(
                Mathf.Clamp(Mathf.FloorToInt(headPosition.x) + 1, 0, settings.Bounds.Width - 1),
                Mathf.Clamp(Mathf.FloorToInt(headPosition.y), 0, settings.Bounds.Height - 1),
                Mathf.Clamp(Mathf.FloorToInt(headPosition.z), 0, settings.Bounds.Depth - 1));

            // Diagonally opposite corner of the world: well past the reach limit plus its
            // pose-latency tolerance, whatever the head ended up at.
            var farPosition = new BlockPosition(
                headPosition.x < settings.Bounds.Width * 0.5f ? settings.Bounds.Width - 1 : 0,
                Mathf.Clamp(Mathf.FloorToInt(headPosition.y), 0, settings.Bounds.Height - 1),
                headPosition.z < settings.Bounds.Depth * 0.5f ? settings.Bounds.Depth - 1 : 0);

            Assert.That(
                Vector3.Distance(headPosition, new Vector3(farPosition.X, farPosition.Y, farPosition.Z)),
                Is.GreaterThan(BlockiverseInteractionLimits.MaxHostValidatedReachMeters + 2.0f),
                "The far block must be comfortably outside the host-validated reach.");

            BlockId originalFarBlock = hostWorldManager.World.GetBlock(farPosition);

            clientSync.TrySubmitMutation(
                farPosition,
                BlockRegistry.Graystone,
                out _,
                out bool farRequestSent);

            Assert.That(farRequestSent, Is.True);

            yield return WaitFor(
                () => hostSync.Diagnostics.OutOfReachRejectedMutationCount >= 1,
                "Host did not reject an edit made far outside the client's reach.");

            Assert.That(hostWorldManager.World.GetBlock(farPosition), Is.EqualTo(originalFarBlock));

            yield return WaitFor(
                () => clientSync.LastMutationResult.RejectionReason == BlockMutationRejectionReason.OutOfReach &&
                      clientSync.Diagnostics.PendingMutationRequestCount == 0,
                "Client did not clear the pending request after an out-of-reach rejection.");

            // A block right next to the player must still be editable — the check has to reject
            // the impossible edit without breaking ordinary building.
            clientSync.TrySubmitMutation(
                nearPosition,
                BlockRegistry.Graystone,
                out _,
                out bool nearRequestSent);

            Assert.That(nearRequestSent, Is.True);

            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(nearPosition) == BlockRegistry.Graystone &&
                      clientWorldManager.World.GetBlock(nearPosition) == BlockRegistry.Graystone,
                "Host rejected an in-reach client edit.");

            clientSession.StopSession();
            yield return WaitFor(
                () => !clientSession.NetworkManager.IsListening,
                "Client did not stop after the reach check.");
        }

        // The recovery path from ruleset §7.5: a client that misses one delta is stuck one
        // sequence behind forever without it, because every later delta buffers against a gap
        // that nothing will ever fill.
        [UnityTest]
        public IEnumerator ClientRecoversFromAMissedDeltaByResyncingWithTheHost()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            var settings = new WorldGenerationSettings(
                width: 32,
                height: 16,
                depth: 32,
                chunkSize: 16,
                seed: 7600,
                groundHeight: 4);
            CreativeWorldManager hostWorldManager = CreateCreativeWorldManager("Resync Host World", settings);
            CreativeWorldManager clientWorldManager = CreateCreativeWorldManager("Resync Client World", settings);
            MultiplayerChunkAuthoritySync hostSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientSync = ConfigureChunkSync(clientSession, clientWorldManager);
            var missedPosition = new BlockPosition(5, 6, 5);
            var laterPosition = new BlockPosition(6, 6, 5);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for the resync check.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for the resync check.");

            yield return WaitFor(
                () => clientSync.HasHostGenerationSnapshotForSession,
                "Client did not receive the world snapshot before the resync check.");

            // Disabling the sync unregisters its message handlers, so the next delta is delivered
            // by the transport and then dropped with nowhere to go — the same observable state as
            // a host-side handler that threw.
            clientSync.enabled = false;
            yield return null;

            hostSync.TrySubmitMutation(missedPosition, BlockRegistry.Graystone, out _, out _);
            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(missedPosition) == BlockRegistry.Graystone,
                "Host did not apply its own edit during the resync check.");

            // Give the dropped delta time to actually reach the client's transport and be
            // discarded before handlers come back, so the miss is deterministic rather than a
            // race against re-registration.
            for (int frame = 0; frame < 10; frame++)
                yield return null;

            clientSync.enabled = true;
            yield return null;

            Assert.That(
                clientWorldManager.World.GetBlock(missedPosition),
                Is.Not.EqualTo(BlockRegistry.Graystone),
                "The client should have missed the first delta for this test to mean anything.");

            // This one arrives, but its sequence is ahead of what the client has applied, so it
            // buffers against the gap instead of being applied.
            hostSync.TrySubmitMutation(laterPosition, BlockRegistry.Graystone, out _, out _);
            yield return WaitFor(
                () => clientSync.Diagnostics.LastAppliedChunkDeltaSequence == 0 &&
                      clientWorldManager.World.GetBlock(laterPosition) != BlockRegistry.Graystone,
                "The out-of-order delta should have buffered rather than applied.");

            // Age past the gap timeout. Update() also ticks this, so allow for either path
            // having already fired the request.
            clientSync.TickChunkDeltaRecovery(MultiplayerChunkAuthoritySync.ChunkDeltaGapTimeoutSeconds + 0.1f);

            Assert.That(clientSync.Diagnostics.SentResyncRequestCount, Is.GreaterThanOrEqualTo(1));

            yield return WaitFor(
                () => clientSync.HasHostGenerationSnapshotForSession &&
                      clientWorldManager.World.GetBlock(missedPosition) == BlockRegistry.Graystone &&
                      clientWorldManager.World.GetBlock(laterPosition) == BlockRegistry.Graystone,
                "Client did not converge on the host world after requesting a resync.",
                timeoutSeconds: 15.0f);

            Assert.That(hostSync.Diagnostics.ServedResyncRequestCount, Is.GreaterThanOrEqualTo(1));

            clientSession.StopSession();
            yield return WaitFor(
                () => !clientSession.NetworkManager.IsListening,
                "Client did not stop after the resync check.");
        }

        [UnityTest]
        public IEnumerator ClientRefusesNewEditsOnceThePendingRequestLimitIsReached()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            var settings = new WorldGenerationSettings(
                width: 32,
                height: 16,
                depth: 32,
                chunkSize: 16,
                seed: 7500,
                groundHeight: 4);
            CreativeWorldManager hostWorldManager = CreateCreativeWorldManager("Pending Limit Host World", settings);
            CreativeWorldManager clientWorldManager = CreateCreativeWorldManager("Pending Limit Client World", settings);
            ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientSync = ConfigureChunkSync(clientSession, clientWorldManager);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for the pending-request limit check.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for the pending-request limit check.");

            yield return WaitFor(
                () => clientSync.HasHostGenerationSnapshotForSession,
                "Client did not receive the world snapshot before the pending-request limit check.");

            // Stop the host from answering so requests pile up the way they would if the host
            // went unreachable mid-build.
            hostSession.NetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(
                "Blockiverse.ChunkAuthority.MutationRequest");

            int refusedAt = -1;
            for (int index = 0; index < MultiplayerChunkAuthoritySync.MaxPendingMutationRequests + 8; index++)
            {
                var position = new BlockPosition(index % 30, 6, index / 30);
                BlockMutationResult result = clientSync.TrySubmitMutation(
                    position,
                    BlockRegistry.Graystone,
                    out _,
                    out _);

                if (result.RejectionReason != BlockMutationRejectionReason.PendingRequestLimitReached)
                    continue;

                refusedAt = index;
                break;
            }

            Assert.That(
                refusedAt,
                Is.EqualTo(MultiplayerChunkAuthoritySync.MaxPendingMutationRequests),
                "The client should refuse the first edit past the pending-request cap, and no earlier.");
            Assert.That(
                clientSync.Diagnostics.PendingMutationRequestCount,
                Is.EqualTo(MultiplayerChunkAuthoritySync.MaxPendingMutationRequests));
            Assert.That(clientSync.Diagnostics.RefusedPendingLimitMutationCount, Is.GreaterThanOrEqualTo(1));

            // Pending requests age out, and the client asks the host to resync rather than
            // sitting on a world it can no longer prove is correct.
            clientSync.TickChunkDeltaRecovery(MultiplayerChunkAuthoritySync.PendingMutationRequestTimeoutSeconds + 0.1f);

            Assert.That(clientSync.Diagnostics.TimedOutMutationRequestCount, Is.GreaterThan(0));
            Assert.That(clientSync.Diagnostics.PendingMutationRequestCount, Is.Zero);
            Assert.That(clientSync.Diagnostics.SentResyncRequestCount, Is.EqualTo(1));
            Assert.That(clientSync.HasHostGenerationSnapshotForSession, Is.False);

            clientSession.StopSession();
            yield return WaitFor(
                () => !clientSession.NetworkManager.IsListening,
                "Client did not stop after the pending-request limit check.");
        }

        // A refused survival command must be reported as refused. Reporting RequestSent for a
        // command that was never put on the wire tells the player the action is in flight and
        // leaves the UI waiting on a reply that cannot come.
        [UnityTest]
        public IEnumerator SurvivalCommandsRefusedAtThePendingCapReportRejectionAndAgeOut()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            var settings = new WorldGenerationSettings(
                width: 32,
                height: 16,
                depth: 32,
                chunkSize: 16,
                seed: 7700,
                groundHeight: 4);
            CreativeWorldManager hostWorldManager = CreateSurvivalWorldManager("Survival Cap Host World", settings);
            CreativeWorldManager clientWorldManager = CreateSurvivalWorldManager("Survival Cap Client World", settings);
            MultiplayerChunkAuthoritySync hostSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientSync = ConfigureChunkSync(clientSession, clientWorldManager);
            MultiplayerSurvivalSync hostSurvival = ConfigureSurvivalSync(hostSession, hostSync, hostWorldManager);
            MultiplayerSurvivalSync clientSurvival = ConfigureSurvivalSync(clientSession, clientSync, clientWorldManager);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for the survival cap check.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for the survival cap check.");

            yield return WaitFor(
                () => clientSync.HasHostGenerationSnapshotForSession,
                "Client did not receive the world snapshot before the survival cap check.");

            // Stop the host answering so commands pile up the way they would if it went away.
            hostSession.NetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(
                "Blockiverse.Survival.CommandRequest");

            SurvivalCommandResult refused = default;
            bool refusedSent = true;
            int submitted = 0;

            for (int index = 0; index < MultiplayerSurvivalSync.MaxPendingCommandRequests + 8; index++)
            {
                var position = new BlockPosition(index % 30, 5, index / 30);
                SurvivalCommandResult result = clientSurvival.TrySubmitHarvest(position, out bool sentToHost);
                submitted++;

                if (result.FailureReason != SurvivalCommandFailureReason.PendingRequestLimitReached)
                    continue;

                refused = result;
                refusedSent = sentToHost;
                break;
            }

            Assert.That(
                refused.FailureReason,
                Is.EqualTo(SurvivalCommandFailureReason.PendingRequestLimitReached),
                "The client should refuse commands once the pending cap is reached.");
            Assert.That(refused.Accepted, Is.False);
            Assert.That(refused.PendingHostValidation, Is.False, "A refused command is not awaiting the host.");
            Assert.That(refusedSent, Is.False, "A refused command must not claim it reached the host.");
            Assert.That(submitted, Is.EqualTo(MultiplayerSurvivalSync.MaxPendingCommandRequests + 1));
            Assert.That(
                clientSurvival.PendingCommandRequestCount,
                Is.EqualTo(MultiplayerSurvivalSync.MaxPendingCommandRequests));

            // Without a timeout the cap would be permanent for the rest of the session.
            clientSurvival.TickPendingCommandTimeouts(
                MultiplayerSurvivalSync.PendingCommandRequestTimeoutSeconds + 0.1f);

            Assert.That(clientSurvival.TimedOutCommandRequestCount, Is.GreaterThan(0));
            Assert.That(clientSurvival.PendingCommandRequestCount, Is.Zero);

            // And the client can act again once the backlog drains.
            clientSurvival.TrySubmitHarvest(new BlockPosition(1, 5, 1), out bool sentAfterDrain);
            Assert.That(sentAfterDrain, Is.True, "The client should be able to act again after the backlog clears.");

            Assert.That(hostSurvival, Is.Not.Null);

            clientSession.StopSession();
            yield return WaitFor(
                () => !clientSession.NetworkManager.IsListening,
                "Client did not stop after the survival cap check.");
        }

        // Giving up on a reply and the reply never coming are different things. The pending entry
        // is the only place the client holds the position a command referred to, so dropping it on
        // timeout used to mean a host answer that arrived late applied to the world in silence: no
        // block cue, no impact effect, no haptic, and no stamina charged for the harvest, because
        // every one of those hangs off CommandFeedback. The timeout must free the pending slot
        // without erasing what the request was.
        [UnityTest]
        public IEnumerator ASurvivalCommandAnsweredAfterItsTimeoutStillReportsFeedbackAtItsPosition()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            var settings = new WorldGenerationSettings(
                width: 8,
                height: 8,
                depth: 8,
                chunkSize: 4,
                seed: 7701,
                groundHeight: 2);
            CreativeWorldManager hostWorldManager = CreateSurvivalWorldManager("Late Reply Host World", settings);
            CreativeWorldManager clientWorldManager = CreateSurvivalWorldManager("Late Reply Client World", settings);

            // Within the host's 6 m interaction reach of the spawned player object
            // (IsBlockWithinInteractionReach), matching the geometry of the survival-sync tests that
            // are known to be accepted. Farther out the harvest is rejected OutOfReach, and this test
            // then proves only that a rejection feeds back, which is not what it is for.
            var harvestPosition = new BlockPosition(2, 2, 2);
            hostWorldManager.World.SetBlock(harvestPosition, BlockRegistry.BranchwoodLog);
            MultiplayerChunkAuthoritySync hostSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientSync = ConfigureChunkSync(clientSession, clientWorldManager);
            MultiplayerSurvivalSync hostSurvival = ConfigureSurvivalSync(hostSession, hostSync, hostWorldManager);
            MultiplayerSurvivalSync clientSurvival = ConfigureSurvivalSync(clientSession, clientSync, clientWorldManager);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for the late reply check.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for the late reply check.");

            yield return WaitFor(
                () => clientSync.HasHostGenerationSnapshotForSession,
                "Client did not receive the world snapshot before the late reply check.");

            Assert.That(hostSurvival, Is.Not.Null);

            // Nothing in the suite watched this event before, which is why the regression was
            // invisible: the sync's own counters all looked healthy while the player got nothing.
            int feedbackCount = 0;
            BlockPosition feedbackPosition = default;
            SurvivalCommandResult feedbackResult = default;
            void OnFeedback(SurvivalCommandResult result, BlockPosition position)
            {
                feedbackCount++;
                feedbackPosition = position;
                feedbackResult = result;
            }

            clientSurvival.CommandFeedback += OnFeedback;

            try
            {
                clientSurvival.TrySubmitHarvest(harvestPosition, ItemStack.Empty, out bool sentToHost);
                Assert.That(sentToHost, Is.True, "The harvest should have reached the host.");
                Assert.That(feedbackCount, Is.Zero, "Feedback belongs to the host's answer, not the request.");

                // Age the request out in the same frame it was sent, before the reply can complete
                // its round trip. That is the real shape of the bug: a reply delayed behind other
                // traffic rather than a host that has gone away.
                clientSurvival.TickPendingCommandTimeouts(
                    MultiplayerSurvivalSync.PendingCommandRequestTimeoutSeconds + 0.1f);

                Assert.That(clientSurvival.PendingCommandRequestCount, Is.Zero,
                    "The timeout must still free the pending slot.");
                Assert.That(clientSurvival.TimedOutCommandRequestCount, Is.GreaterThan(0));
                Assert.That(clientSurvival.RetainedExpiredCommandRequestCount, Is.GreaterThan(0),
                    "The timed-out request must keep its descriptor so a late reply can resolve.");

                yield return WaitFor(
                    () => feedbackCount > 0,
                    "The host's late reply raised no command feedback, so the player got no cue and paid no stamina.");

                Assert.That(feedbackPosition, Is.EqualTo(harvestPosition),
                    "Late feedback must carry the position the command was for, not the world origin.");

                // Without this the test passes on a rejected harvest too, and the thing it exists to
                // protect — SurvivalVitalsRuntime.OnCommandFeedback charging harvest stamina — only
                // runs for an accepted one. A rejection would satisfy every other assertion here.
                Assert.That(feedbackResult.Accepted, Is.True,
                    "The late reply must be the accepted harvest, not a rejection that happens to feed back. "
                    + $"Rejected with FailureReason={feedbackResult.FailureReason}, "
                    + $"HarvestFailureReason={feedbackResult.HarvestFailureReason}.");
                Assert.That(feedbackResult.CommandKind, Is.EqualTo(SurvivalCommandKind.HarvestResource));
                Assert.That(feedbackResult.IsDuplicate, Is.False);
                Assert.That(clientSurvival.LateCommandResultCount, Is.EqualTo(1));
                Assert.That(clientSurvival.RetainedExpiredCommandRequestCount, Is.Zero,
                    "A resolved late reply must not stay retained.");
            }
            finally
            {
                clientSurvival.CommandFeedback -= OnFeedback;
            }

            clientSession.StopSession();
            yield return WaitFor(
                () => !clientSession.NetworkManager.IsListening,
                "Client did not stop after the late reply check.");
        }

        // Join and leave notifications must describe what a player would call an arrival or a
        // departure, which is not the set of events Netcode reports. Three seats, not two: with a
        // host and a single guest, the guest has no peer other than the host, so the peer-delivery
        // path this exists to cover never executes and every client-side assertion is vacuous.
        [UnityTest]
        public IEnumerator PeerArrivalsAndDeparturesReachGuestSeatsAndAnnounceOnce()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession host = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(host, Is.Not.Null);

            BlockiverseNetworkSession guestA = CreateClientSession(host);
            BlockiverseNetworkSession guestB = CreateClientSession(host);
            var testConfig = CreateTestNetworkConfig(NextPort());

            host.Configure(testConfig);
            guestA.Configure(testConfig);
            guestB.Configure(testConfig);

            var log = new PeerNotificationLog(host, guestA, guestB);

            try
            {
                yield return StartHostAndTwoGuests(host, guestA, guestB);

                ulong guestAId = guestA.LocalClientId;
                ulong guestBId = guestB.LocalClientId;

                yield return WaitFor(
                    () => log.Host.Arrivals.Count == 2 && log.GuestA.Arrivals.Count == 1,
                    "The host was not told both guests arrived, or guest A never heard guest B join.");
                yield return WaitForSeconds(BlockiverseNetworkSession.PeerDepartureSettleSeconds + 0.2f);

                Assert.That(log.Host.Arrivals, Is.EquivalentTo(new[] { guestAId, guestBId }),
                    "The host announces each guest exactly once, despite Netcode reporting each arrival twice.");
                Assert.That(log.GuestA.Arrivals, Is.EqualTo(new[] { guestBId }),
                    "Guest A was connected when B joined, so B is an arrival to A. This is the delivery "
                    + "path the legacy callbacks never reached on a client seat.");
                Assert.That(log.GuestB.Arrivals, Is.Empty,
                    "A was already in the world when B joined, so A is not an arrival to B.");
                Assert.That(log.Host.Departures, Is.Empty);
                Assert.That(log.GuestA.Departures, Is.Empty);
                Assert.That(log.GuestB.Departures, Is.Empty);

                // Positive control for the shutdown test below: one guest genuinely leaving IS
                // announced, on the host and on the other guest, once each.
                //
                // Guest A is the one to stop, deliberately. B joined last, so B knows about A only
                // because HandleConnectionEvent seeded B's set from ConnectionEventData.PeerClientIds
                // — Netcode announces nothing for peers who were already present. Nothing else reads
                // that seeded set: stopping B instead would exercise A's set, which was filled by an
                // ordinary PeerConnected, and the seeding could then be deleted outright with every
                // test still green. The shipped symptom would be seat-dependent and horrible to
                // reproduce — the last player to join never sees anyone who preceded them leave.
                guestA.StopSession();
                yield return WaitFor(
                    () => log.Host.Departures.Count > 0 && log.GuestB.Departures.Count > 0,
                    "A guest leaving was not announced on the host and on the guest that joined after it.");
                yield return WaitForSeconds(BlockiverseNetworkSession.PeerDepartureSettleSeconds + 0.2f);

                Assert.That(log.Host.Departures, Is.EqualTo(new[] { guestAId }));
                Assert.That(log.GuestB.Departures, Is.EqualTo(new[] { guestAId }),
                    "B learned about A only through the seeded set, so this is what proves it was seeded.");
                Assert.That(log.GuestA.Departures, Is.Empty, "Leaving is not being told someone left.");
            }
            finally
            {
                log.Dispose();
            }
        }

        // Stopping a host disconnects each guest in turn, and Netcode broadcasts every one of those
        // disconnects to the guests still connected (OnClientDisconnectFromServer). A guest is
        // therefore told the others left a fraction of a second before losing its own connection.
        // True message by message, wrong as a description: nobody left, the world closed.
        [UnityTest]
        public IEnumerator StoppingTheHostAnnouncesNoDeparturesOnAnySeat()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession host = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(host, Is.Not.Null);

            BlockiverseNetworkSession guestA = CreateClientSession(host);
            BlockiverseNetworkSession guestB = CreateClientSession(host);
            var testConfig = CreateTestNetworkConfig(NextPort());

            host.Configure(testConfig);
            guestA.Configure(testConfig);
            guestB.Configure(testConfig);

            var log = new PeerNotificationLog(host, guestA, guestB);

            try
            {
                yield return StartHostAndTwoGuests(host, guestA, guestB);
                yield return WaitFor(
                    () => log.Host.Arrivals.Count == 2,
                    "Both guests must be established before the shutdown is meaningful.");

                log.ClearDepartures();

                host.StopSession();

                // Anchor the negative assertion: wait until both guests have actually observed the
                // disconnect, so "nothing was announced" cannot pass by the event not having
                // happened yet. Then wait out the settle window on top.
                yield return WaitFor(
                    () => !host.NetworkManager.IsListening &&
                          !guestA.NetworkManager.IsConnectedClient &&
                          !guestB.NetworkManager.IsConnectedClient,
                    "Guests never observed the host shutting down, so the assertions below would be vacuous.");
                yield return WaitForSeconds(BlockiverseNetworkSession.PeerDepartureSettleSeconds + 0.3f);

                Assert.That(log.Host.Departures, Is.Empty,
                    "A host closing its own world is one event, not one departure per guest.");
                // Which seat actually carries this coverage is decided by Netcode, not by the test.
                // OnClientDisconnectFromServer removes a guest from ConnectedClientIds BEFORE
                // broadcasting its departure, so the guest disconnected first is structurally
                // incapable of hearing anything, and by the time the second goes there is nobody
                // left to tell. Exactly one seat — whichever Netcode disconnects second — receives
                // the broadcast, and it is still processing messages when it does: TransportDisconnect
                // drains the incoming queue before handling the disconnect, deliberately
                // (NetworkConnectionManager.cs, "so that we get everything from the server
                // disconnecting us"). So one of these two assertions is load-bearing every run and
                // the other is free, and there is no way to say in advance which. Asserting both is
                // the point; dropping either would make the coverage a coin flip.
                Assert.That(log.GuestA.Departures, Is.Empty,
                    "Guest A is told B disconnected moments before losing its own connection. "
                    + "That is the world closing, not B leaving.");
                Assert.That(log.GuestB.Departures, Is.Empty,
                    "Same from B's seat, whichever guest Netcode happens to disconnect first.");
            }
            finally
            {
                log.Dispose();
            }
        }

        // The regression that produced this whole change: a join the host REFUSES is disconnected
        // by Netcode through the ordinary server disconnect path, so the host announced that a
        // player left who had never arrived. Covered against the live session here, not only
        // against BlockiversePeerPresence in isolation — the helper was never where the bug was.
        [UnityTest]
        public IEnumerator AJoinRefusedByTheHostAnnouncesNothing()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession host = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(host, Is.Not.Null);

            BlockiverseNetworkSession refusedGuest = CreateClientSession(host);
            ushort port = NextPort();

            // One seat total: the host fills it, so the guest is refused with SessionFull.
            host.Configure(CreateTestNetworkConfig(port).WithMaxPlayers(1));
            refusedGuest.Configure(CreateTestNetworkConfig(port));

            var log = new PeerNotificationLog(host, refusedGuest);

            try
            {
                Assert.That(host.StartHost(), Is.True);
                yield return WaitFor(
                    () => host.NetworkManager.IsHost && host.CurrentState == BlockiverseConnectionState.Hosting,
                    "Host did not start for the refused-join check.");

                Assert.That(refusedGuest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);

                // Anchor: the refusal must actually have happened and been processed by the host.
                yield return WaitFor(
                    () => !refusedGuest.NetworkManager.IsConnectedClient &&
                          host.NetworkManager.ConnectedClientsIds.Count <= 1 &&
                          refusedGuest.CurrentState != BlockiverseConnectionState.StartingClient,
                    "The join was never refused, so the assertions below would be vacuous.");
                yield return WaitForSeconds(BlockiverseNetworkSession.PeerDepartureSettleSeconds + 0.3f);

                Assert.That(log.Host.Arrivals, Is.Empty, "A refused connection never arrived.");
                Assert.That(log.Host.Departures, Is.Empty,
                    "A refused connection was never present, so it cannot leave. The host used to "
                    + "play the leave cue here for someone who never joined.");
            }
            finally
            {
                log.Dispose();
            }
        }

        // Brings up a host and two guests, which is the smallest session in which a guest has a
        // peer at all.
        static IEnumerator StartHostAndTwoGuests(
            BlockiverseNetworkSession host,
            BlockiverseNetworkSession guestA,
            BlockiverseNetworkSession guestB)
        {
            Assert.That(host.StartHost(), Is.True);
            yield return WaitFor(
                () => host.NetworkManager.IsHost && host.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start.");

            Assert.That(guestA.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => guestA.NetworkManager.IsConnectedClient && host.NetworkManager.ConnectedClientsIds.Count == 2,
                "First guest did not connect.");

            Assert.That(guestB.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => guestB.NetworkManager.IsConnectedClient && host.NetworkManager.ConnectedClientsIds.Count == 3,
                "Second guest did not connect.");
        }

        // Records what each seat was told, and unsubscribes as a unit so a failed assertion cannot
        // leave handlers attached to a session the next test reuses.
        sealed class PeerNotificationLog : IDisposable
        {
            readonly List<SeatLog> seats = new();

            public PeerNotificationLog(params BlockiverseNetworkSession[] sessions)
            {
                foreach (BlockiverseNetworkSession session in sessions)
                    seats.Add(new SeatLog(session));
            }

            public SeatLog Host => seats[0];
            public SeatLog GuestA => seats[1];
            public SeatLog GuestB => seats[2];

            public void ClearDepartures()
            {
                foreach (SeatLog seat in seats)
                    seat.Departures.Clear();
            }

            public void Dispose()
            {
                foreach (SeatLog seat in seats)
                    seat.Dispose();
            }

            public sealed class SeatLog : IDisposable
            {
                readonly BlockiverseNetworkSession session;

                public SeatLog(BlockiverseNetworkSession session)
                {
                    this.session = session;
                    session.ClientConnected += OnConnected;
                    session.ClientDisconnected += OnDisconnected;
                }

                public List<ulong> Arrivals { get; } = new();
                public List<ulong> Departures { get; } = new();

                void OnConnected(ulong clientId) => Arrivals.Add(clientId);
                void OnDisconnected(ulong clientId) => Departures.Add(clientId);

                public void Dispose()
                {
                    session.ClientConnected -= OnConnected;
                    session.ClientDisconnected -= OnDisconnected;
                }
            }
        }

        [UnityTest]
        public IEnumerator CompetingClientBlockMutationsRejectStaleRequestAndPreserveAuthoritativeWinner()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession firstClientSession = CreateClientSession(hostSession);
            BlockiverseNetworkSession competingClientSession = CreateClientSession(hostSession);
            CreativeWorldManager hostWorldManager = CreateCreativeWorldManager("Host Conflict World");
            CreativeWorldManager firstClientWorldManager = CreateCreativeWorldManager(
                "First Client Conflict World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 1222, groundHeight: 2));
            CreativeWorldManager competingClientWorldManager = CreateCreativeWorldManager(
                "Competing Client Conflict World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 1223, groundHeight: 2));
            MultiplayerChunkAuthoritySync hostSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync firstClientSync = ConfigureChunkSync(firstClientSession, firstClientWorldManager);
            MultiplayerChunkAuthoritySync competingClientSync = ConfigureChunkSync(competingClientSession, competingClientWorldManager);
            var conflictPosition = new BlockPosition(2, 2, 2);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            firstClientSession.Configure(testConfig);
            competingClientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for conflict handling.");

            Assert.That(firstClientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => firstClientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "First client did not connect for conflict handling.");

            Assert.That(competingClientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => competingClientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 3,
                "Competing client did not connect for conflict handling.");

            yield return WaitFor(
                () => firstClientSync.HasHostGenerationSnapshotForSession &&
                      competingClientSync.HasHostGenerationSnapshotForSession,
                "Clients did not receive host generation snapshots for conflict handling.");

            BlockMutationResult winningRequest = firstClientSync.TrySubmitMutation(
                new BlockMutationRequest(
                    firstClientSync.CurrentBoundary.LocalClientId,
                    conflictPosition,
                    BlockRegistry.LumenQuartzCluster,
                    BlockRegistry.Air),
                out SetBlockCommand firstClientCommand,
                out bool winningRequestSentToHost);

            Assert.That(winningRequestSentToHost, Is.True);
            Assert.That(winningRequest.PendingHostValidation, Is.True);
            Assert.That(firstClientCommand, Is.Null);

            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(conflictPosition) == BlockRegistry.LumenQuartzCluster &&
                      firstClientWorldManager.World.GetBlock(conflictPosition) == BlockRegistry.LumenQuartzCluster &&
                      competingClientWorldManager.World.GetBlock(conflictPosition) == BlockRegistry.LumenQuartzCluster,
                "Winning competing mutation did not converge before stale conflict request.");

            BlockMutationResult staleCompetingRequest = competingClientSync.TrySubmitMutation(
                new BlockMutationRequest(
                    competingClientSync.CurrentBoundary.LocalClientId,
                    conflictPosition,
                    BlockRegistry.Graystone,
                    BlockRegistry.Air),
                out SetBlockCommand competingClientCommand,
                out bool staleRequestSentToHost);

            Assert.That(staleRequestSentToHost, Is.True);
            Assert.That(staleCompetingRequest.PendingHostValidation, Is.True);
            Assert.That(competingClientCommand, Is.Null);

            yield return WaitFor(
                () => competingClientSync.LastMutationResult.RejectionReason == BlockMutationRejectionReason.ExpectedBlockMismatch,
                "Host did not reject stale competing mutation deterministically.");

            Assert.That(hostSync.Diagnostics.ReceivedMutationRequestCount, Is.EqualTo(2));
            Assert.That(hostSync.Diagnostics.BroadcastDeltaCount, Is.EqualTo(1));
            Assert.That(hostSync.Diagnostics.ConflictRejectedMutationCount, Is.EqualTo(1));
            Assert.That(competingClientSync.Diagnostics.ReceivedMutationRejectionCount, Is.EqualTo(1));
            Assert.That(competingClientSync.Diagnostics.PendingMutationRequestCount, Is.Zero);
            Assert.That(hostWorldManager.World.GetBlock(conflictPosition), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
            Assert.That(firstClientWorldManager.World.GetBlock(conflictPosition), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
            Assert.That(competingClientWorldManager.World.GetBlock(conflictPosition), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
        }

        [UnityTest]
        public IEnumerator ActiveBlockEditingConvergesUnderSimulated100MsLatency()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            CreativeWorldManager hostWorldManager = CreateCreativeWorldManager("Host Latency World");
            CreativeWorldManager clientWorldManager = CreateCreativeWorldManager(
                "Client Latency World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 5100, groundHeight: 2));
            MultiplayerChunkAuthoritySync hostSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientSync = ConfigureChunkSync(clientSession, clientWorldManager);
            var editPosition = new BlockPosition(2, 2, 2);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for latency simulation.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for latency simulation.");

            yield return WaitFor(
                () => clientSync.HasHostGenerationSnapshotForSession,
                "Client did not receive host generation snapshot before latency simulation.");

            SimulatorUtility.Parameters hostSimulator = ApplyTransportSimulator(hostSession, packetDelayMs: 100, packetDropInterval: 0, randomSeed: 5100);
            SimulatorUtility.Parameters clientSimulator = ApplyTransportSimulator(clientSession, packetDelayMs: 100, packetDropInterval: 0, randomSeed: 5101);

            Assert.That(hostSimulator.PacketDelayMs, Is.EqualTo(100));
            Assert.That(clientSimulator.PacketDelayMs, Is.EqualTo(100));

            BlockMutationResult requestResult = clientSync.TrySubmitMutation(
                new BlockMutationRequest(
                    clientSync.CurrentBoundary.LocalClientId,
                    editPosition,
                    BlockRegistry.LumenQuartzCluster,
                    BlockRegistry.Air),
                out SetBlockCommand clientCommand,
                out bool requestSentToHost);

            Assert.That(requestSentToHost, Is.True);
            Assert.That(requestResult.PendingHostValidation, Is.True);
            Assert.That(clientCommand, Is.Null);

            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(editPosition) == BlockRegistry.LumenQuartzCluster &&
                      clientWorldManager.World.GetBlock(editPosition) == BlockRegistry.LumenQuartzCluster &&
                      clientSync.Diagnostics.PendingMutationRequestCount == 0,
                "Active block edit did not converge under simulated 100ms latency.",
                timeoutSeconds: 8.0f);

            Assert.That(hostSync.Diagnostics.ReceivedMutationRequestCount, Is.EqualTo(1));
            Assert.That(hostSync.Diagnostics.BroadcastDeltaCount, Is.EqualTo(1));
            Assert.That(clientSync.Diagnostics.AcceptedMutationResponseCount, Is.EqualTo(1));
            Assert.That(clientSync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ChunkDeltasConvergeUnderSimulatedPacketLoss()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            BlockiverseNetworkSession observerSession = CreateClientSession(hostSession);
            CreativeWorldManager hostWorldManager = CreateCreativeWorldManager("Host Packet Loss World");
            CreativeWorldManager clientWorldManager = CreateCreativeWorldManager(
                "Client Packet Loss World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 6200, groundHeight: 2));
            CreativeWorldManager observerWorldManager = CreateCreativeWorldManager(
                "Observer Packet Loss World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 6201, groundHeight: 2));
            MultiplayerChunkAuthoritySync hostSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientSync = ConfigureChunkSync(clientSession, clientWorldManager);
            MultiplayerChunkAuthoritySync observerSync = ConfigureChunkSync(observerSession, observerWorldManager);
            var editPositions = new[]
            {
                new BlockPosition(2, 2, 2),
                new BlockPosition(3, 2, 2),
                new BlockPosition(4, 2, 2)
            };
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);
            observerSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for packet-loss simulation.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for packet-loss simulation.");

            Assert.That(observerSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => observerSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 3,
                "Observer client did not connect for packet-loss simulation.");

            yield return WaitFor(
                () => clientSync.HasHostGenerationSnapshotForSession &&
                      observerSync.HasHostGenerationSnapshotForSession,
                "Clients did not receive host generation snapshots before packet-loss simulation.");

            SimulatorUtility.Parameters hostSimulator = ApplyTransportSimulator(hostSession, packetDelayMs: 0, packetDropInterval: 5, randomSeed: 6200);
            SimulatorUtility.Parameters clientSimulator = ApplyTransportSimulator(clientSession, packetDelayMs: 0, packetDropInterval: 5, randomSeed: 6201);
            SimulatorUtility.Parameters observerSimulator = ApplyTransportSimulator(observerSession, packetDelayMs: 0, packetDropInterval: 5, randomSeed: 6202);

            Assert.That(hostSimulator.PacketDropInterval, Is.EqualTo(5));
            Assert.That(clientSimulator.PacketDropInterval, Is.EqualTo(5));
            Assert.That(observerSimulator.PacketDropInterval, Is.EqualTo(5));

            for (int index = 0; index < editPositions.Length; index++)
            {
                BlockMutationResult requestResult = clientSync.TrySubmitMutation(
                    new BlockMutationRequest(
                        clientSync.CurrentBoundary.LocalClientId,
                        editPositions[index],
                        index == 1 ? BlockRegistry.Graystone : BlockRegistry.LumenQuartzCluster,
                        BlockRegistry.Air),
                    out SetBlockCommand clientCommand,
                    out bool requestSentToHost);

                Assert.That(requestSentToHost, Is.True);
                Assert.That(requestResult.PendingHostValidation, Is.True);
                Assert.That(clientCommand, Is.Null);
            }

            yield return WaitFor(
                () => editPositions.All(position =>
                          hostWorldManager.World.GetBlock(position) != BlockRegistry.Air &&
                          clientWorldManager.World.GetBlock(position) == hostWorldManager.World.GetBlock(position) &&
                          observerWorldManager.World.GetBlock(position) == hostWorldManager.World.GetBlock(position)) &&
                      clientSync.Diagnostics.PendingMutationRequestCount == 0 &&
                      clientSync.Diagnostics.LastAppliedChunkDeltaSequence == 3 &&
                      observerSync.Diagnostics.LastAppliedChunkDeltaSequence == 3,
                "Chunk deltas did not converge under simulated packet loss.",
                timeoutSeconds: 10.0f);

            Assert.That(hostSync.Diagnostics.ReceivedMutationRequestCount, Is.EqualTo(3));
            Assert.That(hostSync.Diagnostics.BroadcastDeltaCount, Is.EqualTo(3));
            Assert.That(clientSync.Diagnostics.AcceptedMutationResponseCount, Is.EqualTo(3));
            Assert.That(observerSync.Diagnostics.AppliedChunkDeltaCount, Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator NetworkedSurvivalLiteActionsStayHostAuthoritativeAndPerPlayer()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession firstClientSession = CreateClientSession(hostSession);
            BlockiverseNetworkSession secondClientSession = CreateClientSession(hostSession);
            CreativeWorldManager hostWorldManager = CreateSurvivalWorldManager("Host Survival Sync World");
            CreativeWorldManager firstClientWorldManager = CreateSurvivalWorldManager(
                "First Client Survival Sync World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 3112, groundHeight: 2));
            CreativeWorldManager secondClientWorldManager = CreateSurvivalWorldManager(
                "Second Client Survival Sync World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 4112, groundHeight: 2));
            var timberPosition = new BlockPosition(2, 2, 2);
            var coalstonePosition = new BlockPosition(3, 2, 2);
            var crateTimberPosition = timberPosition;
            hostWorldManager.World.SetBlock(timberPosition, BlockRegistry.BranchwoodLog);
            hostWorldManager.World.SetBlock(coalstonePosition, BlockRegistry.EmbercoalSeam);

            MultiplayerChunkAuthoritySync hostChunkSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync firstClientChunkSync = ConfigureChunkSync(firstClientSession, firstClientWorldManager);
            MultiplayerChunkAuthoritySync secondClientChunkSync = ConfigureChunkSync(secondClientSession, secondClientWorldManager);
            MultiplayerSurvivalSync hostSurvivalSync = ConfigureSurvivalSync(hostSession, hostChunkSync, hostWorldManager);
            MultiplayerSurvivalSync firstClientSurvivalSync = ConfigureSurvivalSync(firstClientSession, firstClientChunkSync, firstClientWorldManager);
            MultiplayerSurvivalSync secondClientSurvivalSync = ConfigureSurvivalSync(secondClientSession, secondClientChunkSync, secondClientWorldManager);
            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);

            hostSession.Configure(testConfig);
            firstClientSession.Configure(testConfig);
            secondClientSession.Configure(testConfig);

            double hostCommandTime = 10.0d;
            SetHostCommandTimeProvider(hostSurvivalSync, () => hostCommandTime);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for survival sync.");

            Assert.That(firstClientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => firstClientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "First client did not connect for survival sync.");

            Assert.That(secondClientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => secondClientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 3,
                "Second client did not connect for survival sync.");

            yield return WaitFor(
                () => firstClientChunkSync.HasHostGenerationSnapshotForSession &&
                      secondClientChunkSync.HasHostGenerationSnapshotForSession &&
                      firstClientSurvivalSync.Diagnostics.ReceivedInventorySnapshotCount > 0 &&
                      secondClientSurvivalSync.Diagnostics.ReceivedInventorySnapshotCount > 0,
                "Clients did not receive host-owned survival and world snapshots.");

            SurvivalCommandResult timberHarvest = firstClientSurvivalSync.TrySubmitHarvest(
                timberPosition,
                ItemStack.Empty,
                out bool timberHarvestSentToHost);

            Assert.That(timberHarvestSentToHost, Is.True);
            Assert.That(timberHarvest.PendingHostValidation, Is.True);
            Assert.That(timberHarvest.CommandKind, Is.EqualTo(SurvivalCommandKind.HarvestResource));

            yield return WaitFor(
                () => firstClientSurvivalSync.LocalInventory.CountOf(ItemId.BranchwoodLog) == 1 &&
                      hostSurvivalSync.GetInventory(firstClientChunkSync.CurrentBoundary.LocalClientId).CountOf(ItemId.BranchwoodLog) == 1 &&
                      secondClientSurvivalSync.LocalInventory.CountOf(ItemId.BranchwoodLog) == 0 &&
                      hostWorldManager.World.GetBlock(timberPosition) == BlockRegistry.Air &&
                      firstClientWorldManager.World.GetBlock(timberPosition) == BlockRegistry.Air &&
                      secondClientWorldManager.World.GetBlock(timberPosition) == BlockRegistry.Air,
                "Host did not grant harvested timber only to the requesting client.");

            hostCommandTime += 100.0d;

            // Embercoal Seam requires a tier-2 Pickaxe (Flint); a tier-1 Reedwood tool cannot mine
            // ores per the survival ruleset (§3, §7.1). Harvest validation is server-authoritative:
            // the host reads the equipped tool from its own copy of the client's inventory at the
            // supplied slot, so the client's claimed stack is ignored. Seed the host-authoritative
            // inventory with the tool and reference it by slot — the client passes no claimed item.
            ulong firstClientId = firstClientChunkSync.CurrentBoundary.LocalClientId;
            const int coalToolSlotIndex = 9;
            hostSurvivalSync.GetInventory(firstClientId).SetSlot(
                coalToolSlotIndex, new ItemStack(ItemId.FlintPickaxe, 1).WithDurability(35));

            SurvivalCommandResult coalHarvest = firstClientSurvivalSync.TrySubmitHarvest(
                coalstonePosition,
                ItemStack.Empty,
                out bool coalHarvestSentToHost,
                equippedSlotIndex: coalToolSlotIndex);

            Assert.That(coalHarvestSentToHost, Is.True);
            Assert.That(coalHarvest.PendingHostValidation, Is.True);

            yield return WaitFor(
                () => firstClientSurvivalSync.LocalInventory.CountOf(ItemId.Embercoal) == 1,
                "Host did not grant harvested coalstone to the requesting client.");

            hostCommandTime += 100.0d;

            // Craft is server-authoritative: Work Plank is the canonical handcraft recipe
            // (branchwood_log ×1 → work_plank ×6, §9.1) and is achievable from the harvested log.
            SurvivalCommandResult craftPlanks = firstClientSurvivalSync.TrySubmitCraft(
                ItemId.WorkPlank,
                CraftingStation.BuildTable,
                out bool craftSentToHost);

            Assert.That(craftSentToHost, Is.True);
            Assert.That(craftPlanks.PendingHostValidation, Is.True);

            yield return WaitFor(
                () => firstClientSurvivalSync.LocalInventory.CountOf(ItemId.WorkPlank) == 6 &&
                      firstClientSurvivalSync.LocalInventory.CountOf(ItemId.BranchwoodLog) == 0 &&
                      hostSurvivalSync.GetInventory(firstClientChunkSync.CurrentBoundary.LocalClientId).CountOf(ItemId.WorkPlank) == 6,
                "Host did not validate crafting consistently for the requesting client.");

            hostCommandTime += 100.0d;
            hostWorldManager.World.SetBlock(crateTimberPosition, BlockRegistry.BranchwoodLog);
            firstClientWorldManager.World.SetBlock(crateTimberPosition, BlockRegistry.BranchwoodLog);
            secondClientWorldManager.World.SetBlock(crateTimberPosition, BlockRegistry.BranchwoodLog);

            SurvivalCommandResult crateTimberHarvest = firstClientSurvivalSync.TrySubmitHarvest(
                crateTimberPosition,
                ItemStack.Empty,
                out bool crateTimberHarvestSentToHost);

            Assert.That(crateTimberHarvestSentToHost, Is.True);
            Assert.That(crateTimberHarvest.PendingHostValidation, Is.True);

            yield return WaitFor(
                () => firstClientSurvivalSync.LastCommandResult.RequestId == crateTimberHarvest.RequestId &&
                      !firstClientSurvivalSync.LastCommandResult.PendingHostValidation,
                "Host did not answer the crate timber harvest command.");
            Assert.That(
                firstClientSurvivalSync.LastCommandResult.Accepted,
                Is.True,
                $"Crate timber harvest was rejected: {firstClientSurvivalSync.LastCommandResult.FailureReason} / {firstClientSurvivalSync.LastCommandResult.HarvestFailureReason}");

            yield return WaitFor(
                () => firstClientSurvivalSync.LocalInventory.CountOf(ItemId.BranchwoodLog) == 1,
                "Host did not grant timber before crate transfer.");

            SurvivalCommandResult depositTimber = firstClientSurvivalSync.TrySubmitCrateDeposit(
                ItemId.BranchwoodLog,
                1,
                out bool depositSentToHost);

            Assert.That(depositSentToHost, Is.True);
            Assert.That(depositTimber.PendingHostValidation, Is.True);

            yield return WaitFor(
                () => firstClientSurvivalSync.LocalInventory.CountOf(ItemId.BranchwoodLog) == 0 &&
                      firstClientSurvivalSync.SharedCrateInventory.CountOf(ItemId.BranchwoodLog) == 1 &&
                      secondClientSurvivalSync.SharedCrateInventory.CountOf(ItemId.BranchwoodLog) == 1,
                "Shared crate deposit did not sync to both clients.");

            SurvivalCommandResult withdrawTimber = secondClientSurvivalSync.TrySubmitCrateWithdraw(
                ItemId.BranchwoodLog,
                1,
                out bool withdrawSentToHost);

            Assert.That(withdrawSentToHost, Is.True);
            Assert.That(withdrawTimber.PendingHostValidation, Is.True);

            yield return WaitFor(
                () => secondClientSurvivalSync.LocalInventory.CountOf(ItemId.BranchwoodLog) == 1 &&
                      firstClientSurvivalSync.SharedCrateInventory.CountOf(ItemId.BranchwoodLog) == 0 &&
                      secondClientSurvivalSync.SharedCrateInventory.CountOf(ItemId.BranchwoodLog) == 0,
                "Shared crate withdrawal did not update the withdrawing client and crate mirrors.");

            Assert.That(hostSurvivalSync.Diagnostics.AcceptedHarvestCount, Is.EqualTo(3));
            Assert.That(hostSurvivalSync.Diagnostics.AcceptedCraftCount, Is.EqualTo(1));
            Assert.That(hostSurvivalSync.Diagnostics.AcceptedCrateTransferCount, Is.EqualTo(2));
            Assert.That(firstClientSurvivalSync.PendingCommandRequestCount, Is.Zero);
            Assert.That(secondClientSurvivalSync.PendingCommandRequestCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator NetworkedSurvivalPlaceConsumesHeldBlockAuthoritatively()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            CreativeWorldManager hostWorldManager = CreateSurvivalWorldManager("Host Place World");
            CreativeWorldManager clientWorldManager = CreateSurvivalWorldManager(
                "Client Place World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 5112, groundHeight: 2));

            var placePosition = new BlockPosition(2, 4, 2); // an air cell above the ground band
            Assert.That(hostWorldManager.World.GetBlock(placePosition), Is.EqualTo(BlockRegistry.Air));

            MultiplayerChunkAuthoritySync hostChunkSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientChunkSync = ConfigureChunkSync(clientSession, clientWorldManager);
            MultiplayerSurvivalSync hostSurvivalSync = ConfigureSurvivalSync(hostSession, hostChunkSync, hostWorldManager);
            MultiplayerSurvivalSync clientSurvivalSync = ConfigureSurvivalSync(clientSession, clientChunkSync, clientWorldManager);

            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);
            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for survival place.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for survival place.");

            yield return WaitFor(
                () => clientChunkSync.HasHostGenerationSnapshotForSession &&
                      clientSurvivalSync.Diagnostics.ReceivedInventorySnapshotCount > 0,
                "Client did not receive host-owned survival and world snapshots.");

            // Seed the host-authoritative copy of the client's inventory with a placeable block item.
            ulong clientId = clientChunkSync.CurrentBoundary.LocalClientId;
            const int blockSlotIndex = 0;
            hostSurvivalSync.GetInventory(clientId).SetSlot(blockSlotIndex, new ItemStack(ItemId.BranchwoodLog, 2));

            SurvivalCommandResult place = clientSurvivalSync.TrySubmitPlace(
                placePosition,
                out bool placeSentToHost,
                blockSlotIndex);

            Assert.That(placeSentToHost, Is.True);
            Assert.That(place.PendingHostValidation, Is.True);
            Assert.That(place.CommandKind, Is.EqualTo(SurvivalCommandKind.PlaceBlock));

            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(placePosition) == BlockRegistry.BranchwoodLog &&
                      clientWorldManager.World.GetBlock(placePosition) == BlockRegistry.BranchwoodLog &&
                      hostSurvivalSync.GetInventory(clientId).CountOf(ItemId.BranchwoodLog) == 1,
                "Host did not place the held block authoritatively and consume one item.");

            Assert.That(hostSurvivalSync.Diagnostics.AcceptedPlaceCount, Is.EqualTo(1));
            Assert.That(clientSurvivalSync.PendingCommandRequestCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator NetworkedAxeStripLogConvertsBranchwoodAuthoritatively()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            CreativeWorldManager hostWorldManager = CreateSurvivalWorldManager("Host Strip World");
            CreativeWorldManager clientWorldManager = CreateSurvivalWorldManager(
                "Client Strip World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 6112, groundHeight: 2));

            var logPosition = new BlockPosition(2, 4, 2);
            hostWorldManager.World.SetBlock(logPosition, BlockRegistry.BranchwoodLog);

            MultiplayerChunkAuthoritySync hostChunkSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientChunkSync = ConfigureChunkSync(clientSession, clientWorldManager);
            MultiplayerSurvivalSync hostSurvivalSync = ConfigureSurvivalSync(hostSession, hostChunkSync, hostWorldManager);
            MultiplayerSurvivalSync clientSurvivalSync = ConfigureSurvivalSync(clientSession, clientChunkSync, clientWorldManager);

            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);
            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for strip-log.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for strip-log.");

            yield return WaitFor(
                () => clientChunkSync.HasHostGenerationSnapshotForSession &&
                      clientSurvivalSync.Diagnostics.ReceivedInventorySnapshotCount > 0,
                "Client did not receive host-owned survival and world snapshots.");

            // Seed the host-authoritative copy of the client's inventory with an Axe in a slot.
            ulong clientId = clientChunkSync.CurrentBoundary.LocalClientId;
            const int axeSlotIndex = 0;
            hostSurvivalSync.GetInventory(clientId).SetSlot(axeSlotIndex, new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(10));

            SurvivalCommandResult strip = clientSurvivalSync.TrySubmitStripLog(
                logPosition,
                out bool stripSentToHost,
                axeSlotIndex);

            Assert.That(stripSentToHost, Is.True);
            Assert.That(strip.CommandKind, Is.EqualTo(SurvivalCommandKind.StripLog));

            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(logPosition) == BlockRegistry.SmoothBranchwood &&
                      clientWorldManager.World.GetBlock(logPosition) == BlockRegistry.SmoothBranchwood &&
                      hostSurvivalSync.GetInventory(clientId).GetSlot(axeSlotIndex).Durability == 9,
                "Axe strip-log did not convert the log to smooth_branchwood and spend durability.");

            Assert.That(hostSurvivalSync.Diagnostics.AcceptedStripLogCount, Is.EqualTo(1));
            Assert.That(clientSurvivalSync.PendingCommandRequestCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator NetworkedStationSmeltingStaysHostAuthoritative()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            CreativeWorldManager hostWorldManager = CreateSurvivalWorldManager("Host Station World");
            CreativeWorldManager clientWorldManager = CreateSurvivalWorldManager(
                "Client Station World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 6113, groundHeight: 2));

            var kilnPosition = new BlockPosition(2, 4, 2);
            hostWorldManager.World.SetBlock(kilnPosition, BlockRegistry.ClayKiln);

            MultiplayerChunkAuthoritySync hostChunkSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientChunkSync = ConfigureChunkSync(clientSession, clientWorldManager);
            MultiplayerSurvivalSync hostSurvivalSync = ConfigureSurvivalSync(hostSession, hostChunkSync, hostWorldManager);
            MultiplayerSurvivalSync clientSurvivalSync = ConfigureSurvivalSync(clientSession, clientChunkSync, clientWorldManager);

            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);
            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for station smelting.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for station smelting.");

            yield return WaitFor(
                () => clientChunkSync.HasHostGenerationSnapshotForSession &&
                      clientSurvivalSync.Diagnostics.ReceivedInventorySnapshotCount > 0,
                "Client did not receive host-owned survival and world snapshots.");

            // Seed the host-authoritative copy of the client's inventory with smelting materials.
            ulong clientId = clientChunkSync.CurrentBoundary.LocalClientId;
            Inventory clientInventoryOnHost = hostSurvivalSync.GetInventory(clientId);
            clientInventoryOnHost.SetSlot(0, new ItemStack(ItemId.ClayLump, 2));
            clientInventoryOnHost.SetSlot(1, new ItemStack(ItemId.Embercoal, 1));

            // Client deposits input + fuel; the host derives the station from the world block and
            // moves the items out of its authoritative copy of the inventory.
            clientSurvivalSync.TrySubmitStationDepositInput(kilnPosition, ItemId.ClayLump, 2, out bool inputSent);
            Assert.That(inputSent, Is.True);
            yield return WaitFor(
                () => hostSurvivalSync.Diagnostics.AcceptedStationCommandCount == 1 &&
                      clientInventoryOnHost.CountOf(ItemId.ClayLump) == 0,
                "Station input deposit was not host-validated.");

            clientSurvivalSync.TrySubmitStationDepositFuel(kilnPosition, ItemId.Embercoal, 1, out bool fuelSent);
            Assert.That(fuelSent, Is.True);
            yield return WaitFor(
                () => hostSurvivalSync.Diagnostics.AcceptedStationCommandCount == 2 &&
                      clientInventoryOnHost.CountOf(ItemId.Embercoal) == 0,
                "Station fuel deposit was not host-validated.");

            // Host ticks the station through one full kiln craft (fired brick, 8 s).
            hostSurvivalSync.TickStations(8 * SmeltingModel.TicksPerSecond);
            SmeltingStationModel hostStation = hostSurvivalSync.GetOrCreateStationModel(kilnPosition, CraftingStation.ClayKiln);
            Assert.That(hostStation.Output, Is.EqualTo(new ItemStack(ItemId.FiredBrick, 1)));

            // Client collects the output into its inventory via the host.
            clientSurvivalSync.TrySubmitStationCollect(kilnPosition, out bool collectSent);
            Assert.That(collectSent, Is.True);
            yield return WaitFor(
                () => hostSurvivalSync.Diagnostics.AcceptedStationCommandCount == 3 &&
                      clientInventoryOnHost.CountOf(ItemId.FiredBrick) == 1 &&
                      clientSurvivalSync.LocalInventory.CountOf(ItemId.FiredBrick) == 1,
                "Station collect did not deliver the output to the client inventory.");

            Assert.That(hostStation.Output.IsEmpty, Is.True);
            Assert.That(clientSurvivalSync.Diagnostics.ReceivedStationSnapshotCount, Is.GreaterThan(0),
                "Client should mirror station state from host snapshots.");
            Assert.That(clientSurvivalSync.PendingCommandRequestCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator NetworkedConsumableUseDecrementsInventoryAuthoritatively()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            CreativeWorldManager hostWorldManager = CreateSurvivalWorldManager("Host Consumable World");
            CreativeWorldManager clientWorldManager = CreateSurvivalWorldManager(
                "Client Consumable World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 6114, groundHeight: 2));

            MultiplayerChunkAuthoritySync hostChunkSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientChunkSync = ConfigureChunkSync(clientSession, clientWorldManager);
            MultiplayerSurvivalSync hostSurvivalSync = ConfigureSurvivalSync(hostSession, hostChunkSync, hostWorldManager);
            MultiplayerSurvivalSync clientSurvivalSync = ConfigureSurvivalSync(clientSession, clientChunkSync, clientWorldManager);

            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);
            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for consumable use.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for consumable use.");

            yield return WaitFor(
                () => clientChunkSync.HasHostGenerationSnapshotForSession &&
                      clientSurvivalSync.Diagnostics.ReceivedInventorySnapshotCount > 0,
                "Client did not receive host-owned survival snapshots.");

            // Seed the host-authoritative copy of the client's inventory with two bandages.
            ulong clientId = clientChunkSync.CurrentBoundary.LocalClientId;
            const int bandageSlot = 0;
            Inventory clientInventoryOnHost = hostSurvivalSync.GetInventory(clientId);
            clientInventoryOnHost.SetSlot(bandageSlot, new ItemStack(ItemId.FieldBandage, 2));

            // The consuming peer applies the vitals effect when the host confirms the command.
            ItemStack consumed = ItemStack.Empty;
            clientSurvivalSync.ConsumableConsumed += item => consumed = item;

            SurvivalCommandResult use = clientSurvivalSync.TrySubmitUseConsumable(out bool useSent, bandageSlot);
            Assert.That(useSent, Is.True);
            Assert.That(use.CommandKind, Is.EqualTo(SurvivalCommandKind.UseConsumable));

            yield return WaitFor(
                () => hostSurvivalSync.Diagnostics.AcceptedConsumableCount == 1 &&
                      clientInventoryOnHost.GetSlot(bandageSlot).Count == 1 &&
                      clientSurvivalSync.LocalInventory.GetSlot(bandageSlot).Count == 1 &&
                      !consumed.IsEmpty,
                "Consumable use was not host-validated and mirrored to the client.");

            Assert.That(consumed, Is.EqualTo(new ItemStack(ItemId.FieldBandage, 1)));
            Assert.That(clientSurvivalSync.PendingCommandRequestCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator NetworkedTillPlantRepairAndBucketUseStayHostAuthoritative()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            CreativeWorldManager hostWorldManager = CreateSurvivalWorldManager("Host Farming World");
            CreativeWorldManager clientWorldManager = CreateSurvivalWorldManager(
                "Client Farming World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 6115, groundHeight: 2));

            var soilPosition = new BlockPosition(2, 4, 2);
            var cropPosition = new BlockPosition(2, 5, 2);
            var waterPosition = new BlockPosition(3, 4, 2);
            var pourPosition = waterPosition;
            hostWorldManager.World.SetBlock(soilPosition, BlockRegistry.LooseLoam);
            // §11.1: tilling requires freshwater within reach (or a clean water flask). Place a
            // source beside the soil on the host (the till is validated against the host world).
            hostWorldManager.World.SetBlock(waterPosition, BlockRegistry.Freshwater);

            MultiplayerChunkAuthoritySync hostChunkSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientChunkSync = ConfigureChunkSync(clientSession, clientWorldManager);
            MultiplayerSurvivalSync hostSurvivalSync = ConfigureSurvivalSync(hostSession, hostChunkSync, hostWorldManager);
            MultiplayerSurvivalSync clientSurvivalSync = ConfigureSurvivalSync(clientSession, clientChunkSync, clientWorldManager);

            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);
            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for till/plant/repair.");

            Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => clientSession.NetworkManager.IsConnectedClient &&
                      hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                "Client did not connect for till/plant/repair.");

            yield return WaitFor(
                () => clientChunkSync.HasHostGenerationSnapshotForSession &&
                      clientSurvivalSync.Diagnostics.ReceivedInventorySnapshotCount > 0,
                "Client did not receive host-owned survival and world snapshots.");

            // Seed the host-authoritative copy of the client's inventory: tiller, seed, worn tool
            // and its repair material.
            ulong clientId = clientChunkSync.CurrentBoundary.LocalClientId;
            Inventory clientInventoryOnHost = hostSurvivalSync.GetInventory(clientId);
            clientInventoryOnHost.SetSlot(0, new ItemStack(ItemId.ReedwoodTiller, 1).WithDurability(10));
            clientInventoryOnHost.SetSlot(1, new ItemStack(ItemId.MeadowSeed, 2));
            clientInventoryOnHost.SetSlot(2, new ItemStack(ItemId.FlintPickaxe, 1).WithDurability(30));
            clientInventoryOnHost.SetSlot(3, new ItemStack(ItemId.FlintyShingle, 2));
            clientInventoryOnHost.SetSlot(4, new ItemStack(ItemId.EmptyBucket, 1));

            // Till: loose_loam → tended_soil, host-validated against the held Tiller (§11.1).
            clientSurvivalSync.TrySubmitTill(soilPosition, out bool tillSent, equippedSlotIndex: 0);
            Assert.That(tillSent, Is.True);
            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(soilPosition) == BlockRegistry.TendedSoil &&
                      clientWorldManager.World.GetBlock(soilPosition) == BlockRegistry.TendedSoil &&
                      clientInventoryOnHost.GetSlot(0).Durability == 9,
                "Till did not convert the soil authoritatively and spend tiller durability.");
            Assert.That(hostSurvivalSync.Diagnostics.AcceptedTillCount, Is.EqualTo(1));

            // Plant: meadow_seed → grain_stalk above the tended soil, consuming one seed (§11.2).
            clientSurvivalSync.TrySubmitPlantSeed(soilPosition, out bool plantSent, equippedSlotIndex: 1);
            Assert.That(plantSent, Is.True);
            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(cropPosition) == BlockRegistry.GrainStalk &&
                      clientWorldManager.World.GetBlock(cropPosition) == BlockRegistry.GrainStalk &&
                      clientInventoryOnHost.CountOf(ItemId.MeadowSeed) == 1,
                "Plant did not place the crop authoritatively and consume a seed.");
            Assert.That(hostSurvivalSync.Diagnostics.AcceptedPlantCount, Is.EqualTo(1));

            // Fill: empty_bucket + freshwater source -> freshwater_bucket, source removed (§631).
            clientSurvivalSync.TrySubmitFillBucket(waterPosition, out bool fillSent, equippedSlotIndex: 4);
            Assert.That(fillSent, Is.True);
            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(waterPosition) == BlockRegistry.Air &&
                      clientWorldManager.World.GetBlock(waterPosition) == BlockRegistry.Air &&
                      clientInventoryOnHost.GetSlot(4).ItemId == ItemId.FreshwaterBucket &&
                      clientSurvivalSync.LocalInventory.GetSlot(4).ItemId == ItemId.FreshwaterBucket,
                "FillBucket did not scoop the source and mirror the filled bucket.");
            Assert.That(hostSurvivalSync.Diagnostics.AcceptedBucketCount, Is.EqualTo(1));

            // Pour: freshwater_bucket -> freshwater source block, bucket returned empty (§631/§731).
            SurvivalCommandResult pourBucket = clientSurvivalSync.TrySubmitPourBucket(pourPosition, out bool pourSent, equippedSlotIndex: 4);
            Assert.That(pourSent, Is.True);
            yield return WaitFor(
                () => clientSurvivalSync.LastCommandResult.RequestId == pourBucket.RequestId &&
                      !clientSurvivalSync.LastCommandResult.PendingHostValidation,
                "Host did not answer the pour bucket command.");
            Assert.That(
                clientSurvivalSync.LastCommandResult.Accepted,
                Is.True,
                $"PourBucket was rejected: {clientSurvivalSync.LastCommandResult.FailureReason}");
            yield return WaitFor(
                () => hostWorldManager.World.GetBlock(pourPosition) == BlockRegistry.Freshwater &&
                      clientWorldManager.World.GetBlock(pourPosition) == BlockRegistry.Freshwater &&
                      clientInventoryOnHost.GetSlot(4).ItemId == ItemId.EmptyBucket &&
                      clientSurvivalSync.LocalInventory.GetSlot(4).ItemId == ItemId.EmptyBucket,
                "PourBucket did not place the source and return an empty bucket.");
            Assert.That(hostSurvivalSync.Diagnostics.AcceptedBucketCount, Is.EqualTo(2));

            // Repair requires standing at a Mend Bench (§10.7). The client's avatar is spawned, so
            // the host resolves its position and validates the claim against the world — place a
            // Mend Bench at that resolved block position so the proximity check passes.
            NetworkObject clientAvatarOnHost = GetPlayerObject(hostSession.NetworkManager, clientId);
            Vector3 avatarPosition = clientAvatarOnHost.transform.position;
            WorldBounds hostBounds = hostWorldManager.World.Bounds;
            var benchPosition = new BlockPosition(
                Mathf.Clamp(Mathf.FloorToInt(avatarPosition.x), 0, hostBounds.Width - 1),
                Mathf.Clamp(Mathf.FloorToInt(avatarPosition.y), 0, hostBounds.Height - 1),
                Mathf.Clamp(Mathf.FloorToInt(avatarPosition.z), 0, hostBounds.Depth - 1));
            hostWorldManager.World.SetBlock(benchPosition, BlockRegistry.MendBench);

            // Repair: +25% of the Flint Pickaxe's 90 max (23), consuming one flinty_shingle (§10.7).
            clientSurvivalSync.TrySubmitRepair(out bool repairSent, toolSlotIndex: 2);
            Assert.That(repairSent, Is.True);
            yield return WaitFor(
                () => clientInventoryOnHost.GetSlot(2).Durability == 53 &&
                      clientInventoryOnHost.CountOf(ItemId.FlintyShingle) == 1 &&
                      clientSurvivalSync.LocalInventory.GetSlot(2).Durability == 53,
                "Repair did not restore durability authoritatively and consume the material.");
            Assert.That(hostSurvivalSync.Diagnostics.AcceptedRepairCount, Is.EqualTo(1));
            Assert.That(clientSurvivalSync.PendingCommandRequestCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ReconnectingClientReclaimsInventoryByPersistentPlayerGuid()
        {
            yield return LoadMultiplayerTestScene();

            const string playerGuidKey = "Blockiverse.PlayerGuid";
            PlayerPrefs.DeleteKey(playerGuidKey);

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            BlockiverseNetworkSession clientSession = CreateClientSession(hostSession);
            CreativeWorldManager hostWorldManager = CreateCreativeWorldManager("Host Reconnect Inventory World");
            CreativeWorldManager clientWorldManager = CreateCreativeWorldManager("Client Reconnect Inventory World");
            MultiplayerChunkAuthoritySync hostChunkSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerChunkAuthoritySync clientChunkSync = ConfigureChunkSync(clientSession, clientWorldManager);
            MultiplayerSurvivalSync hostSurvivalSync = ConfigureSurvivalSync(hostSession, hostChunkSync, hostWorldManager);
            MultiplayerSurvivalSync clientSurvivalSync = ConfigureSurvivalSync(clientSession, clientChunkSync, clientWorldManager);

            ushort port = NextPort();
            var testConfig = CreateTestNetworkConfig(port);
            hostSession.Configure(testConfig);
            clientSession.Configure(testConfig);

            try
            {
                Assert.That(hostSession.StartHost(), Is.True);
                yield return WaitFor(
                    () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                    "Host did not start for reconnect inventory test.");

                Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(
                    () => clientSession.NetworkManager.IsConnectedClient &&
                          hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                    "Client did not connect for reconnect inventory test.");

                yield return WaitFor(
                    () => clientChunkSync.HasHostGenerationSnapshotForSession &&
                          hostSurvivalSync.BuildPersistedPlayerInventories().Count == 1,
                    "Client did not introduce its persistent player identity.");

                ulong firstClientId = clientChunkSync.CurrentBoundary.LocalClientId;
                hostSurvivalSync.GetInventory(firstClientId).SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 7));

                clientSession.StopSession();
                yield return WaitFor(
                    () => !clientSession.NetworkManager.IsListening &&
                          hostSession.NetworkManager.IsListening &&
                          hostSession.NetworkManager.ConnectedClientsIds.Count == 1,
                    "Client did not disconnect while host stayed alive.");

                Assert.That(hostSurvivalSync.BuildPersistedPlayerInventories(), Has.Count.EqualTo(1));

                int snapshotsBeforeReconnect = clientSurvivalSync.Diagnostics.ReceivedInventorySnapshotCount;
                Assert.That(clientSession.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(
                    () => clientSession.NetworkManager.IsConnectedClient &&
                          hostSession.NetworkManager.ConnectedClientsIds.Count == 2,
                    "Client did not reconnect for inventory reclaim.");

                yield return WaitFor(
                    () => clientSurvivalSync.Diagnostics.ReceivedInventorySnapshotCount > snapshotsBeforeReconnect &&
                          clientSurvivalSync.LocalInventory.GetSlot(0).Equals(new ItemStack(ItemId.BranchwoodLog, 7)),
                    "Reconnected client did not reclaim its stashed inventory.");

                ulong reconnectedClientId = clientChunkSync.CurrentBoundary.LocalClientId;
                Assert.That(
                    hostSurvivalSync.GetInventory(reconnectedClientId).GetSlot(0),
                    Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 7)));
            }
            finally
            {
                PlayerPrefs.DeleteKey(playerGuidKey);
            }
        }

        [Test]
        public void OfflineBucketFillAndPourMutateWorldAndInventory()
        {
            GameObject syncObject = new("Offline Bucket Survival Sync");
            CreativeWorldManager worldManager = CreateCreativeWorldManager(
                "Offline Bucket World",
                new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 6310, groundHeight: 2));
            MultiplayerChunkAuthoritySync chunkSync = syncObject.AddComponent<MultiplayerChunkAuthoritySync>();
            MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
            var waterPosition = new BlockPosition(3, 4, 2);
            var pourPosition = new BlockPosition(4, 4, 2);

            try
            {
                worldManager.World.SetBlock(waterPosition, BlockRegistry.Freshwater);
                worldManager.World.SetBlock(pourPosition, BlockRegistry.Air);
                chunkSync.Configure(null, worldManager);
                survivalSync.Configure(null, chunkSync, worldManager);

                Inventory inventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                inventory.SetSlot(0, new ItemStack(ItemId.EmptyBucket, 1));

                SurvivalCommandResult fill = survivalSync.TrySubmitFillBucket(waterPosition, out bool fillSent, equippedSlotIndex: 0);

                Assert.That(fillSent, Is.False);
                Assert.That(fill.Accepted, Is.True);
                Assert.That(fill.CommandKind, Is.EqualTo(SurvivalCommandKind.FillBucket));
                Assert.That(worldManager.World.GetBlock(waterPosition), Is.EqualTo(BlockRegistry.Air));
                Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.FreshwaterBucket, 1)));

                SurvivalCommandResult pour = survivalSync.TrySubmitPourBucket(pourPosition, out bool pourSent, equippedSlotIndex: 0);

                Assert.That(pourSent, Is.False);
                Assert.That(pour.Accepted, Is.True);
                Assert.That(pour.CommandKind, Is.EqualTo(SurvivalCommandKind.PourBucket));
                Assert.That(worldManager.World.GetBlock(pourPosition), Is.EqualTo(BlockRegistry.Freshwater));
                Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.EmptyBucket, 1)));
                Assert.That(survivalSync.Diagnostics.AcceptedBucketCount, Is.EqualTo(2));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
                UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        [Test]
        public void HostRejectsNonConsumableUseWithoutThrowing()
        {
            GameObject syncObject = new("Non-Consumable Use Survival Sync");
            MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
            survivalSync.Configure(null, null, null);
            bool requestSentToHost = true;
            SurvivalCommandResult result = default;

            try
            {
                // Offline host-local commands resolve the server client id's inventory.
                Inventory hostInventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                hostInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));

                Assert.DoesNotThrow(
                    () => result = survivalSync.TrySubmitUseConsumable(out requestSentToHost, slotIndex: 0));
                Assert.That(requestSentToHost, Is.False);
                Assert.That(result.Accepted, Is.False);
                Assert.That(result.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.NotConsumable));
                Assert.That(survivalSync.Diagnostics.AcceptedConsumableCount, Is.Zero);
                Assert.That(hostInventory.GetSlot(0).Count, Is.EqualTo(1),
                    "A rejected consumable use must not consume the held item.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
            }
        }

        [Test]
        public void HostRejectsPlaceFromEmptySlotWithoutWorldMutation()
        {
            GameObject syncObject = new("Empty Place Survival Sync");
            CreativeWorldManager worldManager = null;
            var targetPosition = new BlockPosition(3, 4, 3);

            try
            {
                worldManager = CreateCreativeWorldManager(
                    "Empty Place World",
                    new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 7911, groundHeight: 2));
                worldManager.World.SetBlock(targetPosition, BlockRegistry.Air);

                MultiplayerSurvivalSync survivalSync = ConfigureOfflineSurvivalSync(syncObject, worldManager);

                SurvivalCommandResult result = survivalSync.TrySubmitPlace(targetPosition, out bool requestSentToHost, equippedSlotIndex: 0);

                AssertRejectedLocalCommand(result, requestSentToHost, SurvivalCommandFailureReason.NotPlaceable);
                Assert.That(worldManager.World.GetBlock(targetPosition), Is.EqualTo(BlockRegistry.Air));
                Assert.That(survivalSync.Diagnostics.AcceptedPlaceCount, Is.Zero);
                Assert.That(survivalSync.Diagnostics.RejectedCommandCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
                if (worldManager != null)
                    UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        [Test]
        public void HostRejectsPlaceOfNonBlockItemWithoutConsumingInventory()
        {
            GameObject syncObject = new("Non-Block Place Survival Sync");
            CreativeWorldManager worldManager = null;
            var targetPosition = new BlockPosition(3, 4, 3);

            try
            {
                worldManager = CreateCreativeWorldManager(
                    "Non-Block Place World",
                    new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 7912, groundHeight: 2));
                worldManager.World.SetBlock(targetPosition, BlockRegistry.Air);

                MultiplayerSurvivalSync survivalSync = ConfigureOfflineSurvivalSync(syncObject, worldManager);
                Inventory hostInventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                hostInventory.SetSlot(0, new ItemStack(ItemId.ReedFiber, 1));

                SurvivalCommandResult result = survivalSync.TrySubmitPlace(targetPosition, out bool requestSentToHost, equippedSlotIndex: 0);

                AssertRejectedLocalCommand(result, requestSentToHost, SurvivalCommandFailureReason.NotPlaceable);
                Assert.That(worldManager.World.GetBlock(targetPosition), Is.EqualTo(BlockRegistry.Air));
                Assert.That(hostInventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.ReedFiber, 1)));
                Assert.That(survivalSync.Diagnostics.AcceptedPlaceCount, Is.Zero);
                Assert.That(survivalSync.Diagnostics.RejectedCommandCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
                if (worldManager != null)
                    UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        [Test]
        public void HostPlaceValidationUsesCrouchAwarePlayerOccupancy()
        {
            GameObject syncObject = new("Crouch Place Survival Sync");
            GameObject cameraObject = null;
            CreativeWorldManager worldManager = null;
            var feetPosition = new BlockPosition(3, 4, 3);
            var headPosition = new BlockPosition(3, 5, 3);

            try
            {
                worldManager = CreateCreativeWorldManager(
                    "Crouch Place World",
                    new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 7913, groundHeight: 2));
                worldManager.World.SetBlock(feetPosition, BlockRegistry.Air);
                worldManager.World.SetBlock(headPosition, BlockRegistry.Air);
                cameraObject = CreateMainCamera("Crouch Place Camera", new Vector3(3.5f, 5.5f, 3.5f));

                MultiplayerSurvivalSync survivalSync = ConfigureOfflineSurvivalSync(syncObject, worldManager);
                Inventory hostInventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                hostInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 3));
                survivalSync.ConfigureLocalCrouchStateProvider(() => false);

                SurvivalCommandResult standingHead = survivalSync.TrySubmitPlace(headPosition, out bool standingSent, equippedSlotIndex: 0);

                AssertRejectedLocalCommand(standingHead, standingSent, SurvivalCommandFailureReason.PlacementRejected);
                Assert.That(worldManager.World.GetBlock(headPosition), Is.EqualTo(BlockRegistry.Air));
                Assert.That(hostInventory.GetSlot(0).Count, Is.EqualTo(3));

                survivalSync.ConfigureLocalCrouchStateProvider(() => true);
                SurvivalCommandResult crouchingHead = survivalSync.TrySubmitPlace(headPosition, out bool crouchingHeadSent, equippedSlotIndex: 0);

                AssertAcceptedLocalCommand(crouchingHead, crouchingHeadSent);
                Assert.That(worldManager.World.GetBlock(headPosition), Is.EqualTo(BlockRegistry.BranchwoodLog));
                Assert.That(hostInventory.GetSlot(0).Count, Is.EqualTo(2));

                SurvivalCommandResult crouchingFeet = survivalSync.TrySubmitPlace(feetPosition, out bool crouchingFeetSent, equippedSlotIndex: 0);

                AssertRejectedLocalCommand(crouchingFeet, crouchingFeetSent, SurvivalCommandFailureReason.PlacementRejected);
                Assert.That(worldManager.World.GetBlock(feetPosition), Is.EqualTo(BlockRegistry.Air));
                Assert.That(hostInventory.GetSlot(0).Count, Is.EqualTo(2));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
                if (cameraObject != null)
                    UnityEngine.Object.DestroyImmediate(cameraObject);
                if (worldManager != null)
                    UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        [Test]
        public void CrouchStateCacheClearsWithSessionAndClientLifecycle()
        {
            GameObject syncObject = new("Crouch Lifecycle Survival Sync");
            MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
            survivalSync.Configure(null, null, null);

            try
            {
                SeedKnownCrouchState(survivalSync, 42UL, crouching: true);
                SeedKnownCrouchState(survivalSync, 43UL, crouching: false);
                Assert.That(KnownCrouchStates(survivalSync), Has.Count.EqualTo(2));

                survivalSync.Configure(null, null, null);
                Assert.That(KnownCrouchStates(survivalSync), Is.Empty,
                    "Configure should clear cached per-client crouch state from earlier sessions.");

                SeedKnownCrouchState(survivalSync, 42UL, crouching: true);
                InvokeClearSessionState(survivalSync);
                Assert.That(KnownCrouchStates(survivalSync), Is.Empty,
                    "Session shutdown should clear cached per-client crouch state.");

                SeedKnownCrouchState(survivalSync, 42UL, crouching: true);
                SeedKnownCrouchState(survivalSync, 43UL, crouching: true);
                InvokeClearClientConnectionState(survivalSync, 42UL);

                Dictionary<ulong, bool> knownCrouchStates = KnownCrouchStates(survivalSync);
                Assert.That(knownCrouchStates.ContainsKey(42UL), Is.False,
                    "Disconnect cleanup should remove the departing client's crouch state.");
                Assert.That(knownCrouchStates.ContainsKey(43UL), Is.True,
                    "Disconnect cleanup should not clear unrelated clients still in the session.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
            }
        }

        [Test]
        public void HostRejectsSharedCrateWithdrawExceedingCountWithoutMutation()
        {
            GameObject syncObject = new("Crate Overdraw Survival Sync");
            MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
            survivalSync.Configure(null, null, null);

            try
            {
                Inventory hostInventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                survivalSync.SharedCrateInventory.SetSlot(0, new ItemStack(ItemId.ReedFiber, 1));

                SurvivalCommandResult result = survivalSync.TrySubmitCrateWithdraw(
                    ItemId.ReedFiber,
                    2,
                    out bool requestSentToHost);

                AssertRejectedLocalCommand(result, requestSentToHost, SurvivalCommandFailureReason.SharedCrateEmpty);
                Assert.That(hostInventory.CountOf(ItemId.ReedFiber), Is.Zero);
                Assert.That(survivalSync.SharedCrateInventory.CountOf(ItemId.ReedFiber), Is.EqualTo(1));
                Assert.That(survivalSync.Diagnostics.AcceptedCrateTransferCount, Is.Zero);
                Assert.That(survivalSync.Diagnostics.RejectedCommandCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
            }
        }

        [Test]
        public void HostRejectsTillOnNonTillableBlockWithoutDurabilityLoss()
        {
            GameObject syncObject = new("Non-Tillable Survival Sync");
            CreativeWorldManager worldManager = null;
            var targetPosition = new BlockPosition(3, 4, 3);
            ItemStack tiller = new ItemStack(ItemId.ReedwoodTiller, 1).WithDurability(10);

            try
            {
                worldManager = CreateCreativeWorldManager(
                    "Non-Tillable World",
                    new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 7913, groundHeight: 2));
                worldManager.World.SetBlock(targetPosition, BlockRegistry.Graystone);

                MultiplayerSurvivalSync survivalSync = ConfigureOfflineSurvivalSync(syncObject, worldManager);
                Inventory hostInventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                hostInventory.SetSlot(0, tiller);

                SurvivalCommandResult result = survivalSync.TrySubmitTill(targetPosition, out bool requestSentToHost, equippedSlotIndex: 0);

                AssertRejectedLocalCommand(result, requestSentToHost, SurvivalCommandFailureReason.NotTillable);
                Assert.That(worldManager.World.GetBlock(targetPosition), Is.EqualTo(BlockRegistry.Graystone));
                Assert.That(hostInventory.GetSlot(0), Is.EqualTo(tiller));
                Assert.That(survivalSync.Diagnostics.AcceptedTillCount, Is.Zero);
                Assert.That(survivalSync.Diagnostics.RejectedCommandCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
                if (worldManager != null)
                    UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        [Test]
        public void HostRejectsPlantOnUntendedSoilWithoutConsumingSeed()
        {
            GameObject syncObject = new("Untended Plant Survival Sync");
            CreativeWorldManager worldManager = null;
            var soilPosition = new BlockPosition(3, 4, 3);
            var cropPosition = new BlockPosition(3, 5, 3);

            try
            {
                worldManager = CreateCreativeWorldManager(
                    "Untended Plant World",
                    new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 7914, groundHeight: 2));
                worldManager.World.SetBlock(soilPosition, BlockRegistry.LooseLoam);
                worldManager.World.SetBlock(cropPosition, BlockRegistry.Air);

                MultiplayerSurvivalSync survivalSync = ConfigureOfflineSurvivalSync(syncObject, worldManager);
                Inventory hostInventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                hostInventory.SetSlot(0, new ItemStack(ItemId.MeadowSeed, 1));

                SurvivalCommandResult result = survivalSync.TrySubmitPlantSeed(soilPosition, out bool requestSentToHost, equippedSlotIndex: 0);

                AssertRejectedLocalCommand(result, requestSentToHost, SurvivalCommandFailureReason.NotPlantable);
                Assert.That(worldManager.World.GetBlock(soilPosition), Is.EqualTo(BlockRegistry.LooseLoam));
                Assert.That(worldManager.World.GetBlock(cropPosition), Is.EqualTo(BlockRegistry.Air));
                Assert.That(hostInventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.MeadowSeed, 1)));
                Assert.That(survivalSync.Diagnostics.AcceptedPlantCount, Is.Zero);
                Assert.That(survivalSync.Diagnostics.RejectedCommandCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
                if (worldManager != null)
                    UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        [Test]
        public void HostRejectsRepairWithoutMendBenchWithoutConsumingMaterial()
        {
            GameObject syncObject = new("No Mend Bench Survival Sync");
            CreativeWorldManager worldManager = null;
            GameObject cameraObject = null;
            ItemStack wornTool = new ItemStack(ItemId.FlintPickaxe, 1).WithDurability(5);

            try
            {
                worldManager = CreateCreativeWorldManager(
                    "No Mend Bench World",
                    new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 7915, groundHeight: 2));
                cameraObject = CreateMainCamera("No Mend Bench Camera", new Vector3(3.5f, 4.5f, 3.5f));

                MultiplayerSurvivalSync survivalSync = ConfigureOfflineSurvivalSync(syncObject, worldManager);
                Inventory hostInventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                hostInventory.SetSlot(0, wornTool);
                hostInventory.SetSlot(1, new ItemStack(ItemId.FlintyShingle, 1));

                SurvivalCommandResult result = survivalSync.TrySubmitRepair(out bool requestSentToHost, toolSlotIndex: 0);

                AssertRejectedLocalCommand(result, requestSentToHost, SurvivalCommandFailureReason.RepairRejected);
                Assert.That(hostInventory.GetSlot(0), Is.EqualTo(wornTool));
                Assert.That(hostInventory.CountOf(ItemId.FlintyShingle), Is.EqualTo(1));
                Assert.That(survivalSync.Diagnostics.AcceptedRepairCount, Is.Zero);
                Assert.That(survivalSync.Diagnostics.RejectedCommandCount, Is.EqualTo(1));
            }
            finally
            {
                if (cameraObject != null)
                    UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(syncObject);
                if (worldManager != null)
                    UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        [Test]
        public void HostRejectsStationFuelDepositOfNonFuelWithoutInventoryMutation()
        {
            GameObject syncObject = new("Non-Fuel Station Survival Sync");
            CreativeWorldManager worldManager = null;
            var stationPosition = new BlockPosition(3, 4, 3);

            try
            {
                worldManager = CreateCreativeWorldManager(
                    "Non-Fuel Station World",
                    new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 7916, groundHeight: 2));
                worldManager.World.SetBlock(stationPosition, BlockRegistry.ClayKiln);

                MultiplayerSurvivalSync survivalSync = ConfigureOfflineSurvivalSync(syncObject, worldManager);
                const ulong RemoteClientId = 42;
                Inventory hostInventory = survivalSync.GetInventory(RemoteClientId);
                hostInventory.SetSlot(0, new ItemStack(ItemId.ReedFiber, 1));

                SurvivalCommandResult result = InvokeHostStationCommand(
                    survivalSync,
                    RemoteClientId,
                    SurvivalCommandKind.StationDepositFuel,
                    stationPosition,
                    ItemId.ReedFiber,
                    1);
                SmeltingStationModel station = survivalSync.GetOrCreateStationModel(stationPosition, CraftingStation.ClayKiln);

                Assert.That(result.Accepted, Is.False);
                Assert.That(result.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.StationRejected));
                Assert.That(hostInventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.ReedFiber, 1)));
                Assert.That(station.Fuel.IsEmpty, Is.True);
                Assert.That(survivalSync.Diagnostics.AcceptedStationCommandCount, Is.Zero);
                Assert.That(survivalSync.Diagnostics.RejectedCommandCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
                if (worldManager != null)
                    UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        [Test]
        public void SharedCrateTransfersPreserveStackDurability()
        {
            GameObject syncObject = new("Durable Shared Crate Survival Sync");
            MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
            survivalSync.Configure(null, null, null);
            ItemStack wornTool = new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(7);

            try
            {
                Inventory hostInventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                hostInventory.SetSlot(0, wornTool);

                SurvivalCommandResult deposit = survivalSync.TrySubmitCrateDeposit(
                    ItemId.ReedwoodAxe,
                    1,
                    out bool depositSentToHost);

                Assert.That(depositSentToHost, Is.False);
                Assert.That(deposit.Accepted, Is.True);
                Assert.That(deposit.Item, Is.EqualTo(wornTool));
                Assert.That(hostInventory.GetSlot(0).IsEmpty, Is.True);

                int crateSlot = FindSlotWith(survivalSync.SharedCrateInventory, ItemId.ReedwoodAxe);
                Assert.That(crateSlot, Is.GreaterThanOrEqualTo(0));
                Assert.That(survivalSync.SharedCrateInventory.GetSlot(crateSlot), Is.EqualTo(wornTool));

                SurvivalCommandResult withdraw = survivalSync.TrySubmitCrateWithdraw(
                    ItemId.ReedwoodAxe,
                    1,
                    out bool withdrawSentToHost);

                Assert.That(withdrawSentToHost, Is.False);
                Assert.That(withdraw.Accepted, Is.True);
                Assert.That(withdraw.Item, Is.EqualTo(wornTool));
                Assert.That(hostInventory.GetSlot(0), Is.EqualTo(wornTool));
                Assert.That(survivalSync.SharedCrateInventory.GetSlot(crateSlot).IsEmpty, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
            }
        }

        [Test]
        public void StationDepositsPreserveStackDurabilityThroughHostCommand()
        {
            GameObject syncObject = new("Durable Station Survival Sync");
            CreativeWorldManager worldManager = null;
            ItemStack wornTool = new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(7);

            try
            {
                worldManager = CreateCreativeWorldManager(
                    "Durable Station World",
                    new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 8813, groundHeight: 2));
                var stationPosition = new BlockPosition(2, 4, 2);
                worldManager.World.SetBlock(stationPosition, BlockRegistry.ClayKiln);

                MultiplayerChunkAuthoritySync chunkSync = syncObject.AddComponent<MultiplayerChunkAuthoritySync>();
                chunkSync.Configure(null, worldManager);
                MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                survivalSync.Configure(null, chunkSync, worldManager);

                Inventory hostInventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                hostInventory.SetSlot(0, wornTool);

                SurvivalCommandResult deposit = survivalSync.TrySubmitStationDepositInput(
                    stationPosition,
                    ItemId.ReedwoodAxe,
                    1,
                    out bool requestSentToHost);

                Assert.That(requestSentToHost, Is.False);
                Assert.That(deposit.Accepted, Is.True);
                Assert.That(deposit.Item, Is.EqualTo(wornTool));
                Assert.That(hostInventory.GetSlot(0).IsEmpty, Is.True);

                SmeltingStationModel station = survivalSync.GetOrCreateStationModel(stationPosition, CraftingStation.ClayKiln);
                Assert.That(station.GetInput(0), Is.EqualTo(wornTool));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
                if (worldManager != null)
                    UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        [Test]
        public void StationWithdrawsPreserveStackDurabilityThroughHostCommand()
        {
            GameObject syncObject = new("Withdraw Station Survival Sync");
            CreativeWorldManager worldManager = null;
            ItemStack wornTool = new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(7);

            try
            {
                worldManager = CreateCreativeWorldManager(
                    "Withdraw Station World",
                    new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 8814, groundHeight: 2));
                var stationPosition = new BlockPosition(2, 4, 2);
                worldManager.World.SetBlock(stationPosition, BlockRegistry.ClayKiln);

                MultiplayerChunkAuthoritySync chunkSync = syncObject.AddComponent<MultiplayerChunkAuthoritySync>();
                chunkSync.Configure(null, worldManager);
                MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                survivalSync.Configure(null, chunkSync, worldManager);

                Inventory hostInventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                hostInventory.SetSlot(0, wornTool);
                hostInventory.SetSlot(1, new ItemStack(ItemId.Embercoal, 1));

                Assert.That(survivalSync.TrySubmitStationDepositInput(
                    stationPosition,
                    ItemId.ReedwoodAxe,
                    1,
                    out _).Accepted, Is.True);
                Assert.That(survivalSync.TrySubmitStationDepositFuel(
                    stationPosition,
                    ItemId.Embercoal,
                    1,
                    out _).Accepted, Is.True);

                SurvivalCommandResult inputWithdraw = survivalSync.TrySubmitStationWithdrawInput(
                    stationPosition,
                    ItemId.ReedwoodAxe,
                    1,
                    out bool inputRequestSentToHost);
                SurvivalCommandResult fuelWithdraw = survivalSync.TrySubmitStationWithdrawFuel(
                    stationPosition,
                    ItemId.Embercoal,
                    1,
                    out bool fuelRequestSentToHost);

                SmeltingStationModel station = survivalSync.GetOrCreateStationModel(stationPosition, CraftingStation.ClayKiln);
                Assert.That(inputRequestSentToHost, Is.False);
                Assert.That(fuelRequestSentToHost, Is.False);
                Assert.That(inputWithdraw.Accepted, Is.True);
                Assert.That(inputWithdraw.Item, Is.EqualTo(wornTool));
                Assert.That(fuelWithdraw.Accepted, Is.True);
                Assert.That(fuelWithdraw.Item, Is.EqualTo(new ItemStack(ItemId.Embercoal, 1)));
                Assert.That(hostInventory.GetSlot(0), Is.EqualTo(wornTool));
                Assert.That(hostInventory.CountOf(ItemId.Embercoal), Is.EqualTo(1));
                Assert.That(station.GetInput(0).IsEmpty, Is.True);
                Assert.That(station.Fuel.IsEmpty, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
                if (worldManager != null)
                    UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        [Test]
        public void HarvestingStationTransfersStoredContentsToBreakerInventory()
        {
            GameObject syncObject = new("Break Station Survival Sync");
            CreativeWorldManager worldManager = null;

            try
            {
                worldManager = CreateCreativeWorldManager(
                    "Break Station World",
                    new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 8815, groundHeight: 2));
                var stationPosition = new BlockPosition(2, 4, 2);
                worldManager.World.SetBlock(stationPosition, BlockRegistry.ClayKiln);

                MultiplayerChunkAuthoritySync chunkSync = syncObject.AddComponent<MultiplayerChunkAuthoritySync>();
                chunkSync.Configure(null, worldManager);
                MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                survivalSync.Configure(null, chunkSync, worldManager);

                Inventory hostInventory = survivalSync.GetInventory(NetworkManager.ServerClientId);
                ItemStack mallet = new ItemStack(ItemId.ReedwoodMallet, 1).WithDurability(20);
                hostInventory.SetSlot(0, mallet);

                SmeltingStationModel station = survivalSync.GetOrCreateStationModel(stationPosition, CraftingStation.ClayKiln);
                station.ApplyHostSnapshot(
                    new[] { new ItemStack(ItemId.ClayLump, 2) },
                    new ItemStack(ItemId.Embercoal, 1),
                    new ItemStack(ItemId.FiredBrick, 1),
                    activeRecipe: null,
                    progressTicks: 0);

                SurvivalCommandResult harvest = survivalSync.TrySubmitHarvest(
                    stationPosition,
                    mallet,
                    out bool requestSentToHost,
                    equippedSlotIndex: 0);

                Assert.That(requestSentToHost, Is.False);
                Assert.That(harvest.Accepted, Is.True);
                Assert.That(worldManager.World.GetBlock(stationPosition), Is.EqualTo(BlockRegistry.Air));
                Assert.That(hostInventory.CountOf(ItemId.ClayLump), Is.EqualTo(2));
                Assert.That(hostInventory.CountOf(ItemId.Embercoal), Is.EqualTo(1));
                Assert.That(hostInventory.CountOf(ItemId.FiredBrick), Is.EqualTo(1));
                Assert.That(hostInventory.CountOf(ItemId.ClayKiln), Is.EqualTo(1));
                Assert.That(station.GetInput(0).IsEmpty, Is.True);
                Assert.That(station.Fuel.IsEmpty, Is.True);
                Assert.That(station.Output.IsEmpty, Is.True);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
                if (worldManager != null)
                    UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        [Test]
        public void RemoteHarvestRequestsAreRateLimitedByHostMiningWork()
        {
            GameObject syncObject = new("Rate Limited Survival Sync");
            CreativeWorldManager worldManager = null;

            try
            {
                worldManager = CreateSurvivalWorldManager(
                    "Rate Limited Harvest World",
                    new WorldGenerationSettings(width: 8, height: 8, depth: 8, chunkSize: 4, seed: 9815, groundHeight: 2));
                var firstPosition = new BlockPosition(2, 4, 2);
                var secondPosition = new BlockPosition(3, 4, 2);
                worldManager.World.SetBlock(firstPosition, BlockRegistry.BranchwoodLog);
                worldManager.World.SetBlock(secondPosition, BlockRegistry.BranchwoodLog);

                MultiplayerChunkAuthoritySync chunkSync = syncObject.AddComponent<MultiplayerChunkAuthoritySync>();
                chunkSync.Configure(null, worldManager);
                MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                survivalSync.Configure(null, chunkSync, worldManager);

                double hostTime = 10.0d;
                SetHostCommandTimeProvider(survivalSync, () => hostTime);
                const ulong RemoteClientId = 42;

                SurvivalCommandResult first = InvokeRemoteHostHarvest(
                    survivalSync,
                    RemoteClientId,
                    requestId: 1,
                    firstPosition);

                Assert.That(first.Accepted, Is.True);
                Assert.That(worldManager.World.GetBlock(firstPosition), Is.EqualTo(BlockRegistry.Air));

                hostTime += 0.05d;
                SurvivalCommandResult tooFast = InvokeRemoteHostHarvest(
                    survivalSync,
                    RemoteClientId,
                    requestId: 2,
                    secondPosition);

                Assert.That(tooFast.Accepted, Is.False);
                Assert.That(tooFast.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.HarvestRejected));
                Assert.That(worldManager.World.GetBlock(secondPosition), Is.EqualTo(BlockRegistry.BranchwoodLog));
                Assert.That(survivalSync.Diagnostics.RejectedCommandCount, Is.EqualTo(1));

                BlockHarvestRule logRule = BlockHarvestRuleSet.CreateDefault(ItemRegistry.CreateDefault())
                    .Get(BlockRegistry.BranchwoodLog);
                hostTime = 10.0d + logRule.HandMineTicks / (double)WorldConstants.TicksPerSecond + 0.01d;
                SurvivalCommandResult afterMiningWindow = InvokeRemoteHostHarvest(
                    survivalSync,
                    RemoteClientId,
                    requestId: 3,
                    secondPosition);

                Assert.That(afterMiningWindow.Accepted, Is.True);
                Assert.That(worldManager.World.GetBlock(secondPosition), Is.EqualTo(BlockRegistry.Air));
                Assert.That(survivalSync.Diagnostics.AcceptedHarvestCount, Is.EqualTo(2));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
                if (worldManager != null)
                    UnityEngine.Object.DestroyImmediate(worldManager.gameObject);
            }
        }

        // The only live-host coverage of the crafting/crate accept path: every UI Toolkit mirror
        // of these two screens is EditMode, so nothing else proves that a screen's craft or
        // transfer actually lands in MultiplayerSurvivalSync's authoritative state with a real
        // NetworkManager running. The screens are only the driver here; the subject is the sync.
        [UnityTest]
        public IEnumerator SurvivalScreensRouteCraftAndCrateThroughAuthoritativeSync()
        {
            yield return LoadMultiplayerTestScene();

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            Assert.That(hostSession, Is.Not.Null);

            CreativeWorldManager hostWorldManager = CreateCreativeWorldManager("Host Panel Routing World");
            MultiplayerChunkAuthoritySync hostChunkSync = ConfigureChunkSync(hostSession, hostWorldManager);
            MultiplayerSurvivalSync hostSurvivalSync = ConfigureSurvivalSync(hostSession, hostChunkSync, hostWorldManager);

            ushort port = NextPort();
            hostSession.Configure(CreateTestNetworkConfig(port));

            Assert.That(hostSession.StartHost(), Is.True);
            yield return WaitFor(
                () => hostSession.NetworkManager.IsHost && hostSession.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for panel routing.");

            // After StartHost the host's LocalInventory is the authoritative local-player inventory.
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            hostSurvivalSync.LocalInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 2));
            hostSurvivalSync.SelectedHotbarSlotIndex = 0;

            // Crafting screen → authoritative TrySubmitCraft (Work Plank: branchwood_log ×1 → ×6, §9.1).
            CraftingScreenController craftingPanel = CreateDetachedScreen<CraftingScreenController>("Test Crafting Screen");
            craftingPanel.ConfigureSurvivalSync(hostSurvivalSync);
            craftingPanel.Bind(CraftingRecipeBook.CreateDefault(itemRegistry), hostSurvivalSync.LocalInventory, itemRegistry, CraftingStation.BuildTable);
            craftingPanel.TryCraftByOutput(ItemId.WorkPlank);

            Assert.That(hostSurvivalSync.LocalInventory.CountOf(ItemId.WorkPlank), Is.EqualTo(6),
                "Crafting screen should craft through the authoritative sync into the shared inventory.");
            Assert.That(hostSurvivalSync.Diagnostics.AcceptedCraftCount, Is.EqualTo(1));

            // Crate screen → authoritative deposit/withdraw of the held item (the remaining branchwood_log).
            CrateScreenController cratePanel = CreateDetachedScreen<CrateScreenController>("Test Crate Screen");
            cratePanel.Bind(hostSurvivalSync, itemRegistry);

            cratePanel.DepositHeld();
            Assert.That(hostSurvivalSync.SharedCrateInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(1),
                "Crate screen deposit should move the held item into the shared crate.");
            Assert.That(hostSurvivalSync.LocalInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(0));

            int crateSlot = FindSlotWith(hostSurvivalSync.SharedCrateInventory, ItemId.BranchwoodLog);
            Assert.That(crateSlot, Is.GreaterThanOrEqualTo(0));
            cratePanel.WithdrawSlot(crateSlot);
            Assert.That(hostSurvivalSync.LocalInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(1),
                "Crate screen withdraw should return the item to the player inventory.");
            Assert.That(hostSurvivalSync.Diagnostics.AcceptedCrateTransferCount, Is.EqualTo(2));

            UnityEngine.Object.Destroy(craftingPanel.gameObject);
            UnityEngine.Object.Destroy(cratePanel.gameObject);
        }

        static int FindSlotWith(Inventory inventory, ItemId itemId)
        {
            for (int i = 0; i < inventory.SlotCount; i++)
                if (inventory.GetSlot(i).ItemId.Equals(itemId) && !inventory.GetSlot(i).IsEmpty)
                    return i;
            return -1;
        }

        static void AssertRejectedLocalCommand(
            SurvivalCommandResult result,
            bool requestSentToHost,
            SurvivalCommandFailureReason expectedReason)
        {
            Assert.That(requestSentToHost, Is.False);
            Assert.That(result.Accepted, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(expectedReason));
        }

        static void AssertAcceptedLocalCommand(SurvivalCommandResult result, bool requestSentToHost)
        {
            Assert.That(requestSentToHost, Is.False);
            Assert.That(result.Accepted, Is.True);
        }

        [Test]
        public void HostRejectsUnknownCrateTransferItemWithoutThrowing()
        {
            GameObject syncObject = new("Malformed Crate Transfer Survival Sync");
            MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
            survivalSync.Configure(null, null, null);
            bool requestSentToHost = true;
            SurvivalCommandResult result = default;

            try
            {
                Assert.DoesNotThrow(
                    () => result = survivalSync.TrySubmitCrateDeposit(new ItemId("unknown_item_test_9999"), 1, out requestSentToHost));
                Assert.That(requestSentToHost, Is.False);
                Assert.That(result.Accepted, Is.False);
                Assert.That(result.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.InvalidTransfer));
                Assert.That(survivalSync.Diagnostics.AcceptedCrateTransferCount, Is.Zero);
                Assert.That(survivalSync.Diagnostics.RejectedCommandCount, Is.EqualTo(1));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(syncObject);
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                foreach (NetworkManager manager in UnityEngine.Object.FindObjectsByType<NetworkManager>(FindObjectsSortMode.None))
                    ShutdownManagerSafely(manager);

                yield return WaitFor(
                    () => UnityEngine.Object.FindObjectsByType<NetworkManager>(FindObjectsSortMode.None)
                        .All(manager => manager == null || !manager.IsListening),
                    "Network managers did not stop during test cleanup.",
                    timeoutSeconds: 3.0f);
            }
            finally
            {
                // Destruction and temp-save cleanup must run even when a shutdown throws or the
                // wait above times out, otherwise a NetworkManager that was shut down but never
                // destroyed (or vice versa) leaks into the next test.
                foreach (NetworkManager manager in UnityEngine.Object.FindObjectsByType<NetworkManager>(FindObjectsSortMode.None))
                {
                    ShutdownManagerSafely(manager);
                    DestroyManagerSafely(manager);
                }

                foreach (string tempSavePath in tempSavePaths)
                {
                    try
                    {
                        DeleteIfExists(tempSavePath);
                    }
                    catch (Exception exception)
                    {
                        Debug.LogWarning($"Failed to delete temp save path '{tempSavePath}' during test cleanup: {exception.GetType().Name}");
                    }
                }

                tempSavePaths.Clear();
            }
        }

        static void ShutdownManagerSafely(NetworkManager manager)
        {
            if (manager == null || (!manager.IsListening && !manager.ShutdownInProgress))
                return;

            try
            {
                manager.Shutdown();
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Failed to shut down NetworkManager '{manager.name}' during test cleanup: {exception.GetType().Name}");
            }
        }

        static void DestroyManagerSafely(NetworkManager manager)
        {
            if (manager == null)
                return;

            try
            {
                UnityEngine.Object.DestroyImmediate(manager.gameObject);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Failed to destroy NetworkManager '{manager.name}' during test cleanup: {exception.GetType().Name}");
            }
        }

        IEnumerator LoadMultiplayerTestScene()
        {
#if UNITY_EDITOR
            AsyncOperation operation = EditorSceneManager.LoadSceneAsyncInPlayMode(
                BlockiverseProject.MultiplayerTestScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            string sceneName = Path.GetFileNameWithoutExtension(BlockiverseProject.MultiplayerTestScenePath);
            AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
#endif

            Assert.That(operation, Is.Not.Null);

            while (!operation.isDone)
                yield return null;

            BlockiverseNetworkSession hostSession = UnityEngine.Object.FindFirstObjectByType<BlockiverseNetworkSession>();
            CreativeWorldManager worldManager = UnityEngine.Object.FindFirstObjectByType<CreativeWorldManager>(FindObjectsInactive.Include);

            if (hostSession != null && worldManager != null)
                ConfigurePersistence(hostSession, worldManager, CreateTempSavePath());
        }

        static BlockiverseNetworkSession CreateClientSession(BlockiverseNetworkSession hostSession)
        {
            GameObject clientObject = UnityEngine.Object.Instantiate(hostSession.gameObject);
            clientObject.name = "Blockiverse Network Client";
            BlockiverseNetworkSession clientSession = clientObject.GetComponent<BlockiverseNetworkSession>();

            Assert.That(clientSession, Is.Not.Null);
            Assert.That(clientSession.NetworkManager, Is.Not.SameAs(hostSession.NetworkManager));
            return clientSession;
        }

        static MultiplayerWorldPersistence ConfigurePersistence(
            BlockiverseNetworkSession session,
            CreativeWorldManager worldManager,
            string savePath)
        {
            MultiplayerWorldPersistence persistence = session.GetComponent<MultiplayerWorldPersistence>();

            if (persistence == null)
                persistence = session.gameObject.AddComponent<MultiplayerWorldPersistence>();

            persistence.Configure(session, worldManager, savePath, "playmode-multiplayer");
            return persistence;
        }

        static MultiplayerChunkAuthoritySync ConfigureChunkSync(
            BlockiverseNetworkSession session,
            CreativeWorldManager worldManager)
        {
            MultiplayerChunkAuthoritySync sync = session.GetComponent<MultiplayerChunkAuthoritySync>();

            if (sync == null)
                sync = session.gameObject.AddComponent<MultiplayerChunkAuthoritySync>();

            sync.Configure(session, worldManager);
            return sync;
        }

        static MultiplayerSurvivalSync ConfigureSurvivalSync(
            BlockiverseNetworkSession session,
            MultiplayerChunkAuthoritySync chunkSync,
            CreativeWorldManager worldManager)
        {
            MultiplayerSurvivalSync sync = session.GetComponent<MultiplayerSurvivalSync>();

            if (sync == null)
                sync = session.gameObject.AddComponent<MultiplayerSurvivalSync>();

            sync.Configure(session, chunkSync, worldManager);
            return sync;
        }

        static MultiplayerSurvivalSync ConfigureOfflineSurvivalSync(
            GameObject syncObject,
            CreativeWorldManager worldManager)
        {
            MultiplayerChunkAuthoritySync chunkSync = syncObject.AddComponent<MultiplayerChunkAuthoritySync>();
            chunkSync.Configure(null, worldManager);
            MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
            survivalSync.Configure(null, chunkSync, worldManager);
            return survivalSync;
        }

        static GameObject CreateMainCamera(string name, Vector3 position)
        {
            foreach (Camera camera in UnityEngine.Object.FindObjectsByType<Camera>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None))
            {
                if (camera != null && camera.CompareTag("MainCamera"))
                    camera.tag = "Untagged";
            }

            GameObject cameraObject = new(name)
            {
                tag = "MainCamera"
            };
            cameraObject.transform.position = position;
            cameraObject.AddComponent<Camera>();
            return cameraObject;
        }

        static void SetHostCommandTimeProvider(MultiplayerSurvivalSync sync, Func<double> provider)
        {
            var field = typeof(MultiplayerSurvivalSync).GetField(
                "hostCommandTimeProvider",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            Assert.That(field, Is.Not.Null);
            field.SetValue(sync, provider);
        }

        static SurvivalCommandResult InvokeRemoteHostHarvest(
            MultiplayerSurvivalSync sync,
            ulong clientId,
            uint requestId,
            BlockPosition position)
        {
            var method = typeof(MultiplayerSurvivalSync).GetMethod(
                "ProcessHostHarvest",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            Assert.That(method, Is.Not.Null);
            return (SurvivalCommandResult)method.Invoke(
                sync,
                new object[] { clientId, requestId, position, ItemStack.Empty, true, -1 });
        }

        static SurvivalCommandResult InvokeHostStationCommand(
            MultiplayerSurvivalSync sync,
            ulong clientId,
            SurvivalCommandKind commandKind,
            BlockPosition position,
            ItemId itemId,
            int count)
        {
            var method = typeof(MultiplayerSurvivalSync).GetMethod(
                "ProcessHostStationCommand",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            Assert.That(method, Is.Not.Null);
            return (SurvivalCommandResult)method.Invoke(
                sync,
                new object[] { clientId, 0u, commandKind, position, itemId, count, false });
        }

        static Dictionary<ulong, bool> KnownCrouchStates(MultiplayerSurvivalSync sync)
        {
            var field = typeof(MultiplayerSurvivalSync).GetField(
                "lastKnownCrouchStateByClientId",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            Assert.That(field, Is.Not.Null);
            return (Dictionary<ulong, bool>)field.GetValue(sync);
        }

        static void SeedKnownCrouchState(MultiplayerSurvivalSync sync, ulong clientId, bool crouching)
        {
            KnownCrouchStates(sync)[clientId] = crouching;
        }

        static void InvokeClearSessionState(MultiplayerSurvivalSync sync)
        {
            var method = typeof(MultiplayerSurvivalSync).GetMethod(
                "ClearSessionState",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            Assert.That(method, Is.Not.Null);
            method.Invoke(sync, null);
        }

        static void InvokeClearClientConnectionState(MultiplayerSurvivalSync sync, ulong clientId)
        {
            var method = typeof(MultiplayerSurvivalSync).GetMethod(
                "ClearClientConnectionState",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            Assert.That(method, Is.Not.Null);
            method.Invoke(sync, new object[] { clientId });
        }

        static CreativeWorldManager CreateCreativeWorldManager(string name, WorldGenerationSettings settings = null)
        {
            GameObject worldObject = new(name);
            worldObject.SetActive(false);
            CreativeWorldManager manager = worldObject.AddComponent<CreativeWorldManager>();
            BlockiverseWorldPresentation.Attach(manager, CreateBlockAtlasMaterial(), -1);
            BlockRegistry registry = BlockRegistry.CreateDefault();
            settings ??= new WorldGenerationSettings(
                    width: 16,
                    height: 8,
                    depth: 16,
                    chunkSize: 16,
                    seed: 9901,
                    groundHeight: 2);
            VoxelWorld world = new FlatBuilderPreset(registry, settings).Generate();
            manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(
                registry,
                settings,
                world,
                CreativeWorldGenerationPreset.FlatCreative));
            return manager;
        }

        static CreativeWorldManager CreateSurvivalWorldManager(string name, WorldGenerationSettings settings = null)
        {
            CreativeWorldManager manager = CreateCreativeWorldManager(name, settings);
            manager.SetGameMode(WorldGameMode.Survival);
            return manager;
        }

        static Material CreateBlockAtlasMaterial()
        {
            var atlasTexture = new Texture2D(
                BlockVisualAtlas.AtlasWidthPixels,
                BlockVisualAtlas.AtlasHeightPixels,
                TextureFormat.RGBA32,
                mipChain: false)
            {
                name = BlockVisualAtlas.AuthoredAtlasName
            };

            Material material = new(Shader.Find("Sprites/Default"));
            material.mainTexture = atlasTexture;
            return material;
        }

        const string LanScreenDocumentPath = "Assets/Blockiverse/UI/Documents/LanMultiplayerScreen.uxml";

        // A UI Toolkit screen controller stood up outside a UIDocument panel, for tests that
        // need the controller's behaviour against a live Netcode session rather than a rendered
        // panel. The GameObject is created INACTIVE before the component is added, and that is
        // load-bearing twice over: [RequireComponent(typeof(UIDocument))] gives the object a
        // UIDocument with no PanelSettings and no source asset, so letting OnEnable run would
        // have the base class bind against an empty tree and log its missing-elements error
        // (a PlayMode test failure on its own); and several screens self-bind to whatever
        // survival sync and world manager they can find in OnAwake, which would silently
        // overwrite the explicit Bind the caller is about to perform.
        static T CreateDetachedScreen<T>(string name) where T : UiToolkitScreenController
        {
            GameObject screenObject = new(name);
            screenObject.SetActive(false);
            return screenObject.AddComponent<T>();
        }

        // The LAN screen additionally needs its real element tree, because these tests assert
        // the status copy the player reads. It comes from the shipped UXML through AttachForTest,
        // the same seam the EditMode screen tests use — dispatching real ClickEvents would need
        // a live panel, so the button verbs are called directly.
        static LanMultiplayerScreenController CreateLanScreen(
            string name,
            BlockiverseNetworkSession session,
            BlockiverseMenuController menuController = null)
        {
            LanMultiplayerScreenController screen = CreateDetachedScreen<LanMultiplayerScreenController>(name);
            screen.AttachForTest(LoadUiDocument(LanScreenDocumentPath).Instantiate());
            Assert.That(screen.IsBound, Is.True,
                "LanMultiplayerScreen.uxml did not bind — every status assertion would silently no-op.");

            if (menuController != null)
                screen.ConfigureHost(CreateMenuHost(menuController));

            screen.Configure(session);
            return screen;
        }

        static VisualTreeAsset LoadUiDocument(string documentPath)
        {
#if UNITY_EDITOR
            VisualTreeAsset tree = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(documentPath);
            Assert.That(tree, Is.Not.Null, $"{documentPath} did not load — the document path drifted.");
            return tree;
#else
            // UXML documents are not under Resources, so a player build cannot reach one by path.
            // On device the screens come from the scene's own UIDocument instead.
            Assert.Ignore($"{documentPath} is only reachable through AssetDatabase.");
            return null;
#endif
        }

        static TextField LanAddressField(LanMultiplayerScreenController screen) =>
            screen.Root.Q<TextField>("bv-lan-address");

        static string LanStatusText(LanMultiplayerScreenController screen) =>
            screen.Root.Q<Label>("bv-lan-status").text;

        static Button LanButton(LanMultiplayerScreenController screen, string elementName) =>
            screen.Root.Q<Button>(elementName);

        static BlockiverseMenuController CreateMenuController(string name)
        {
            GameObject controllerObject = new(name);
            BlockiverseMenuController controller = controllerObject.AddComponent<BlockiverseMenuController>();
            controller.SendMessage("Start");
            return controller;
        }

        // The screen reaches the router through UiToolkitMenuHost, exactly as the shipped scene
        // wires it. Inactive again on purpose: an enabled host resolves its menu controller by
        // scene lookup in OnEnable, and in a two-peer fixture that binds the client's screen to
        // whichever controller the lookup happens to find first.
        static UiToolkitMenuHost CreateMenuHost(BlockiverseMenuController controller)
        {
            GameObject hostObject = new($"{controller.name} Toolkit Host");
            hostObject.SetActive(false);
            UiToolkitMenuHost host = hostObject.AddComponent<UiToolkitMenuHost>();
            host.Configure(controller);
            controller.RegisterFrontend(host);
            return host;
        }

        static ushort NextPort()
        {
            return (ushort)Interlocked.Increment(ref nextPort);
        }

        static BlockiverseNetworkConfig CreateTestNetworkConfig(ushort port) =>
            new BlockiverseNetworkConfig(
                BlockiverseNetworkConfig.DefaultAddress,
                BlockiverseNetworkConfig.DefaultAddress,
                port).WithMaxPlayers(BlockiverseNetworkConfig.MaxSupportedPlayers);

        string CreateTempSavePath()
        {
            string path = Path.Combine(Path.GetTempPath(), $"blockiverse-multiplayer-{Guid.NewGuid():N}.vxlworld");
            tempSavePaths.Add(path);
            return path;
        }

        static void DeleteIfExists(string path)
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            else if (File.Exists(path))
                File.Delete(path);
        }

        // Settles for a fixed number of frames, for asserting that something did NOT happen —
        // WaitFor cannot express that, because a condition that is already true returns at once.
        static IEnumerator WaitForFrames(int frames)
        {
            for (int frame = 0; frame < frames; frame++)
                yield return null;
        }

        // Real-time settle, for waiting out a window measured in seconds rather than frames.
        static IEnumerator WaitForSeconds(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
                yield return null;
        }

        static IEnumerator WaitFor(Func<bool> condition, string failureMessage, float timeoutSeconds = 5.0f)
        {
            float timeoutAt = Time.realtimeSinceStartup + timeoutSeconds;

            while (!condition() && Time.realtimeSinceStartup < timeoutAt)
                yield return null;

            Assert.That(condition(), Is.True, failureMessage);
        }

        static SimulatorUtility.Parameters ApplyTransportSimulator(
            BlockiverseNetworkSession session,
            int packetDelayMs,
            int packetDropInterval,
            uint randomSeed)
        {
            UnityTransport transport = session.NetworkManager.NetworkConfig.NetworkTransport as UnityTransport;
            Assert.That(transport, Is.Not.Null);

            ref NetworkDriver driver = ref transport.GetNetworkDriver();
            Assert.That(driver.IsCreated, Is.True, "Unity Transport driver must be created before applying simulator settings.");

            NetworkSettings settings = driver.CurrentSettings;
            SimulatorUtility.Parameters parameters = settings.GetSimulatorStageParameters();
            Assert.That(parameters.MaxPacketCount, Is.GreaterThan(0), "Unity Transport simulator stage was not initialized.");

            parameters.Mode = ApplyMode.AllPackets;
            parameters.PacketDelayMs = packetDelayMs;
            parameters.PacketJitterMs = 0;
            parameters.PacketDropInterval = packetDropInterval;
            parameters.PacketDropPercentage = 0;
            parameters.PacketDuplicationPercentage = 0;
            parameters.FuzzFactor = 0;
            parameters.FuzzOffset = 0;
            parameters.RandomSeed = randomSeed;
            driver.ModifySimulatorStageParameters(parameters);
            return parameters;
        }

        static void AssertPlayerObjectExists(NetworkManager networkManager, ulong clientId)
        {
            NetworkObject playerObject = GetPlayerObject(networkManager, clientId);

            Assert.That(playerObject, Is.Not.Null);
            Assert.That(playerObject.OwnerClientId, Is.EqualTo(clientId));
        }

        static void AssertFallbackAvatarExists(NetworkManager networkManager, ulong clientId)
        {
            NetworkObject playerObject = GetPlayerObject(networkManager, clientId);
            BlockiverseNetworkAvatarRig avatarRig = playerObject.GetComponent<BlockiverseNetworkAvatarRig>();

            Assert.That(avatarRig, Is.Not.Null);
            Assert.That(avatarRig.IsUsingFallbackProxy, Is.True);
            Assert.That(avatarRig.FallbackRoot, Is.Not.Null);
            Assert.That(avatarRig.FallbackRoot.gameObject.activeSelf, Is.True);
            Assert.That(avatarRig.HeadAnchor, Is.Not.Null);
            Assert.That(avatarRig.LeftHandAnchor, Is.Not.Null);
            Assert.That(avatarRig.RightHandAnchor, Is.Not.Null);
        }

        static NetworkObject GetPlayerObject(NetworkManager networkManager, ulong clientId)
        {
            if (networkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client))
            {
                Assert.That(client.PlayerObject, Is.Not.Null);
                return client.PlayerObject;
            }

            if (networkManager.SpawnManager != null)
            {
                NetworkObject remotePlayer = networkManager.SpawnManager.SpawnedObjectsList
                    .FirstOrDefault(spawnedObject => spawnedObject != null &&
                                                     spawnedObject.IsPlayerObject &&
                                                     spawnedObject.OwnerClientId == clientId);

                if (remotePlayer != null)
                    return remotePlayer;
            }

            Assert.That(networkManager.LocalClientId, Is.EqualTo(clientId));
            Assert.That(networkManager.LocalClient, Is.Not.Null);
            Assert.That(networkManager.LocalClient.PlayerObject, Is.Not.Null);
            return networkManager.LocalClient.PlayerObject;
        }

        static GameObject CreateTrackingSource(string name, Vector3 position, Quaternion rotation)
        {
            GameObject source = new(name);
            source.transform.SetPositionAndRotation(position, rotation);
            return source;
        }

        static bool IsClose(Vector3 actual, Vector3 expected)
        {
            return (actual - expected).sqrMagnitude <= 0.0025f;
        }

        static bool IsClose(Quaternion actual, Quaternion expected)
        {
            return Quaternion.Angle(actual, expected) <= 0.5f;
        }

        static Pose ExpectedLocalPose(Transform root, Transform source)
        {
            return new Pose(
                root.InverseTransformPoint(source.position),
                Quaternion.Inverse(root.rotation) * source.rotation);
        }

        static bool AvatarPoseMatches(
            BlockiverseNetworkAvatarRig avatarRig,
            Pose rootPose,
            Pose headPose,
            Pose leftHandPose,
            Pose rightHandPose)
        {
            return IsClose(avatarRig.transform.position, rootPose.position) &&
                   IsClose(avatarRig.transform.rotation, rootPose.rotation) &&
                   IsClose(avatarRig.HeadAnchor.localPosition, headPose.position) &&
                   IsClose(avatarRig.HeadAnchor.localRotation, headPose.rotation) &&
                   IsClose(avatarRig.LeftHandAnchor.localPosition, leftHandPose.position) &&
                   IsClose(avatarRig.LeftHandAnchor.localRotation, leftHandPose.rotation) &&
                   IsClose(avatarRig.RightHandAnchor.localPosition, rightHandPose.position) &&
                   IsClose(avatarRig.RightHandAnchor.localRotation, rightHandPose.rotation);
        }

        static void AssertNoSpawnedObjects(NetworkManager networkManager)
        {
            if (networkManager.SpawnManager == null)
                return;

            Assert.That(networkManager.SpawnManager.SpawnedObjectsList.Count, Is.Zero);
        }

        static void AssertSceneHasUiInputSystem()
        {
            EventSystem[] eventSystems = UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None);

            Assert.That(eventSystems, Has.Length.EqualTo(1));
            // VR UI now uses XRI's tracked-device input module (a BaseInputModule) instead of the
            // screen-space InputSystemUIInputModule. Assert without an XRI dependency in this asmdef.
            Assert.That(eventSystems[0].GetComponent<BaseInputModule>(), Is.Not.Null);
            Assert.That(eventSystems[0].GetComponent<InputSystemUIInputModule>(), Is.Null);
        }
    }
}
