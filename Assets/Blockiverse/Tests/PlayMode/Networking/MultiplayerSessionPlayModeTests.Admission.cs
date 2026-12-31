using System.Collections;
using System.Linq;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.Networking.PlayMode
{
    public sealed partial class MultiplayerSessionPlayModeTests
    {
        static void PublishInventory(MultiplayerSurvivalSync server, ulong client) =>
            typeof(MultiplayerSurvivalSync).GetMethod("SendInventorySnapshot",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(server, new object[] { client });

        [UnityTest]
        public IEnumerator JoiningWaitsForTheInventoryEvenWhenTerrainArrivesFirst()
        {
            yield return LoadMultiplayerTestScene();
            var host = UnityEngine.Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var menu = CreateMenuController("Joining while inventory is delayed");
            var screen = CreateLanScreen("Guest waiting for inventory", guest, menu);
            ushort port = NextPort();
            var config = CreateTestNetworkConfig(port);
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);

            var server = host.GetComponent<MultiplayerSurvivalSync>();
            var terrain = guest.GetComponent<MultiplayerChunkAuthoritySync>();
            var inventory = guest.GetComponent<MultiplayerSurvivalSync>();
            // Temporarily defer the inventory handshake, without delaying terrain generation.
            server.enabled = false;
            bool premature;
            try
            {
                LanAddressField(screen).value = $"{BlockiverseNetworkConfig.DefaultAddress}:{port}";
                screen.JoinLanSession();
                yield return WaitFor(() => guest.NetworkManager.IsConnectedClient &&
                    terrain.HasHostGenerationSnapshotForSession, "The world did not arrive before the inventory.");
                screen.RefreshStatus();
                Assert.That(inventory.Diagnostics.ReceivedInventorySnapshotCount, Is.Zero);
                premature = menu.IsActiveScreen(MenuActions.GameplayHudScreen);
            }
            finally
            {
                server.enabled = true;
            }

            var bandage = new ItemStack(ItemId.FieldBandage, 2);
            server.GetInventory(guest.LocalClientId).SetSlot(2, bandage);
            typeof(MultiplayerSurvivalSync).GetMethod("HandleClientConnected",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(server, new object[] { guest.LocalClientId });
            yield return WaitFor(() => inventory.Diagnostics.ReceivedInventorySnapshotCount > 0,
                "The resumed inventory handshake did not finish.");
            screen.RefreshStatus();
            yield return WaitForMultiplayerHud(menu);
            Assert.That(inventory.LocalInventory.GetSlot(2), Is.EqualTo(bandage));
            Assert.That(premature, Is.False, "The HUD opened while the player's items were missing.");
        }

        [UnityTest]
        public IEnumerator GuestTeardownForgetsReplicasWhileHostRetainsTheReconnectInventory()
        {
            yield return LoadMultiplayerTestScene();
            var host = UnityEngine.Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            var server = host.GetComponent<MultiplayerSurvivalSync>();
            var inventory = guest.GetComponent<MultiplayerSurvivalSync>();
            var stack = new ItemStack(ItemId.FieldBandage, 2);
            server.SharedCrateInventory.SetSlot(1, stack);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => guest.NetworkManager.IsConnectedClient &&
                    inventory.SharedCrateInventory.GetSlot(1).Equals(stack),
                "Guest did not receive the shared crate.");
            server.GetInventory(guest.LocalClientId).SetSlot(4, stack);
            PublishInventory(server, guest.LocalClientId);
            yield return WaitFor(() => inventory.LocalInventory.GetSlot(4).Equals(stack),
                "The bandages did not arrive on the guest.");
            inventory.SetSelectedHotbarSlot(4);
            inventory.SetLocalToolHand(true, true);
            guest.StopSession();
            yield return WaitFor(() => !guest.NetworkManager.IsListening && !guest.NetworkManager.ShutdownInProgress &&
                host.NetworkManager.ConnectedClientsIds.Count == 1, "Guest did not disconnect.");
            Assert.That(server.SharedCrateInventory.GetSlot(1), Is.EqualTo(stack));
            Assert.That(server.BuildPersistedPlayerInventories().Select(player => player.Inventory.GetSlot(4)),
                Does.Contain(stack));
            Assert.That(inventory.LocalInventory.GetSlot(4).IsEmpty, Is.True);
            Assert.That(inventory.SharedCrateInventory.GetSlot(1).IsEmpty, Is.True);
            Assert.That(inventory.SelectedHotbarSlotIndex, Is.Zero);
            Assert.That(inventory.LocalToolHandTracked, Is.False);
            Assert.That(inventory.HasHostInventorySnapshotForSession, Is.False);
            Assert.That(guest.HasInitialClientState, Is.False);

            int snapshots = inventory.Diagnostics.ReceivedInventorySnapshotCount;
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => inventory.Diagnostics.ReceivedInventorySnapshotCount > snapshots,
                "Reconnect did not establish a fresh inventory.");
            Assert.That(inventory.LocalInventory.GetSlot(4), Is.EqualTo(stack));
            Assert.That(inventory.SelectedHotbarSlotIndex, Is.EqualTo(4));
            Assert.That(inventory.LocalToolHandTracked, Is.False);

            guest.StopSession();
            yield return WaitFor(() => !guest.NetworkManager.IsListening && !guest.NetworkManager.ShutdownInProgress &&
                host.NetworkManager.ConnectedClientsIds.Count == 1, "Guest did not leave the first server.");
            host.StopSession();
            yield return WaitFor(() => !host.NetworkManager.IsListening && !host.NetworkManager.ShutdownInProgress,
                "Host did not release the first port.");
            config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => guest.HasInitialClientState, "Second host did not send a fresh inventory.");
            Assert.That(inventory.SelectedHotbarSlotIndex, Is.Zero, "Another endpoint inherited the last selection.");
            Assert.That(inventory.LocalInventory.GetSlot(4).IsEmpty, Is.True);
        }

        [UnityTest]
        public IEnumerator PauseReturnStopsTheHostOnlyAfterAConfirmedSuccessfulSave()
        {
            yield return LoadMultiplayerTestScene();
            var session = UnityEngine.Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var menu = CreateMenuController("Host menu for exit");
            var screen = CreateLanScreen("Host exit test", session, menu);
            session.Configure(CreateTestNetworkConfig(NextPort()));
            screen.StartLanHost();
            yield return WaitFor(() => session.NetworkManager.IsHost, "Unable to start host");
            screen.RefreshStatus();
            yield return WaitForMultiplayerHud(menu);
            menu.OnMenuPressed();
            int attempts = 0;
            bool Save(out string reason)
            {
                attempts++;
                bool success = attempts > BlockiverseNetworkSession.ForcedHostShutdownPreparationFailureThreshold;
                reason = success ? string.Empty : "Unavailable test storage";
                return success;
            }
            session.HostShutdownPreparing += Save;
            try
            {
                menu.DispatchAction(MenuActions.PauseReturnToTitle);
                menu.DispatchAction(MenuActions.ConfirmCancel);
                Assert.That(session.NetworkManager.IsListening, Is.True);
                Assert.That(attempts, Is.Zero);

                for (int i = 1; i <= BlockiverseNetworkSession.ForcedHostShutdownPreparationFailureThreshold; i++)
                {
                    menu.DispatchAction(MenuActions.PauseReturnToTitle);
                    menu.DispatchAction(MenuActions.ConfirmAccept);
                    yield return null;
                    Assert.That(attempts, Is.EqualTo(i));
                    Assert.That(session.NetworkManager.IsHost, Is.True);
                    Assert.That(session.LastStopForcedAfterPreparationFailure, Is.False);
                    Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
                    Assert.That(menu.Router.InputTarget, Is.EqualTo(MenuActions.ErrorModal));
                    menu.DispatchAction(MenuActions.ErrorClose);
                }

                menu.DispatchAction(MenuActions.PauseReturnToTitle);
                menu.DispatchAction(MenuActions.ConfirmAccept);
                if (session.NetworkManager.IsListening || session.NetworkManager.ShutdownInProgress)
                    Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.False);
                yield return WaitFor(() => session.CurrentMode == NetworkSessionMode.Offline &&
                    menu.IsActiveScreen(MenuActions.TitleScreen), "The host did not exit to title after saving.");
                Assert.That(session.NetworkManager.IsListening, Is.False);
                Assert.That(session.NetworkManager.ShutdownInProgress, Is.False);
                Assert.That(session.LastStopForcedAfterPreparationFailure, Is.False);
                Assert.That(attempts, Is.EqualTo(BlockiverseNetworkSession.ForcedHostShutdownPreparationFailureThreshold + 1));
                Assert.That(menu.Router.AllowWorldInput, Is.False);
            }
            finally
            {
                session.HostShutdownPreparing -= Save;
            }
        }

        [UnityTest]
        public IEnumerator DedicatedAccessListGatesWorldAndInventoryEvenAfterAValidChallenge()
        {
            yield return LoadMultiplayerTestScene();
            var server = UnityEngine.Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var player = CreateClientSession(server);
            var config = CreateTestNetworkConfig(NextPort());
            server.Configure(config);
            player.Configure(config);
            var authority = server.GetComponent<MultiplayerChunkAuthoritySync>();
            var inventory = player.GetComponent<MultiplayerSurvivalSync>();
            if (!server.TryGetComponent(out BlockiverseServerAuthGate gate))
                gate = server.gameObject.AddComponent<BlockiverseServerAuthGate>();
            if (!player.TryGetComponent(out BlockiverseServerAuthGate clientGate))
                clientGate = player.gameObject.AddComponent<BlockiverseServerAuthGate>();
            bool grant = false;
            int checks = 0, admissions = 0;
            gate.ConfigurePlayerAccess(_ => { ++checks; return grant; });
            gate.ConfigureServer("fixture", true);
            var join = CreateLanScreen("Admission and bookmark", player);
            string destination = $"{BlockiverseNetworkConfig.DefaultAddress}:{config.Port}";
            var secret = join.Root.Q<TextField>("bv-lan-secret");
            Assert.That(secret.isPasswordField, Is.True);
            LanAddressField(join).value = destination;
            secret.value = "fixture";
            Assert.That(BlockiverseServerBookmarkStore.Find(destination), Is.Null);
            gate.ClientAuthorized += _ => ++admissions;
            yield return null;
            Assert.That(server.StartServer(), Is.True);
            join.JoinLanSession();
            Assert.That(BlockiverseServerBookmarkStore.Find(destination), Is.Null,
                "Starting a client must not persist unverified credentials.");
            yield return WaitFor(() => checks > 0 && !player.NetworkManager.IsListening,
                "The access list did not refuse the join.");
            Assert.That(admissions, Is.Zero);
            Assert.That(authority.Diagnostics.SentLateJoinSnapshotCount, Is.Zero);
            Assert.That(authority.Diagnostics.SentEnvironmentSnapshotCount, Is.Zero);
            Assert.That(inventory.Diagnostics.ReceivedInventorySnapshotCount, Is.Zero);

            join.RefreshStatus();
            Assert.That(BlockiverseServerBookmarkStore.Find(destination), Is.Null, "Host refused admission.");
            grant = true;
            secret.value = "fixture";
            join.ReconnectLanSession();
            yield return WaitFor(() => inventory.Diagnostics.ReceivedInventorySnapshotCount > 0 &&
                authority.Diagnostics.SentLateJoinSnapshotCount > 0, "Allowed reconnect received no world or inventory.");
            yield return WaitFor(() => player.GetComponent<MultiplayerChunkAuthoritySync>()
                .HasHostGenerationSnapshotForSession, "Admitted client has no host world.");
            join.RefreshStatus();
            Assert.That(clientGate.AnsweredSecretChallenge, Is.True);
            Assert.That(BlockiverseServerBookmarkStore.Find(destination)?.secret, Is.EqualTo("fixture"));
            Assert.That(admissions, Is.EqualTo(1));
            Assert.That(checks, Is.EqualTo(2));
            Assert.That(authority.Diagnostics.SentLateJoinSnapshotCount, Is.EqualTo(1));
        }

        // The frontier keeps changing while a slow device builds its world. Throwing those
        // changes away and asking for the world again would only start the same work over.
        [UnityTest]
        public IEnumerator ManyBlockChangesDuringAJoinDoNotRestartIt()
        {
            yield return LoadMultiplayerTestScene();
            var host = UnityEngine.Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var hostWorld = CreateCreativeWorldManager("Busy host",
                new WorldGenerationSettings(width: 64, height: 32, depth: 64, chunkSize: 16, seed: 1230, groundHeight: 2));
            var guestWorld = CreateCreativeWorldManager("Joining guest");
            var authority = ConfigureChunkSync(host, hostWorld);
            var receiver = ConfigureChunkSync(guest, guestWorld);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => authority.Diagnostics.SentLateJoinSnapshotCount > 0, "The guest was never sent a world.");
            Assert.That(receiver.HasHostGenerationSnapshotForSession, Is.False, "Setup: the guest must still be joining.");

            var cell = new BlockPosition(3, 5, 3);
            int changes = MultiplayerChunkAuthoritySync.MaxBufferedChunkDeltas + 45;
            for (int i = 0; i < changes; i++)
            {
                var block = i % 2 == 0 ? BlockRegistry.WorkPlank : BlockRegistry.Graystone;
                Assert.That(authority.TrySubmitMutation(cell, block, out _, out _,
                    BlockMutationSubmissionKind.WorldSimulation).Accepted, Is.True);
            }

            yield return WaitFor(() => receiver.HasHostGenerationSnapshotForSession &&
                receiver.Diagnostics.AppliedChunkDeltaCount >= changes, "The guest lost changes made while it joined.");
            Assert.That(receiver.Diagnostics.SentResyncRequestCount, Is.Zero);
            Assert.That(authority.Diagnostics.SentLateJoinSnapshotCount, Is.EqualTo(1));
            Assert.That(guestWorld.World.GetBlock(cell), Is.EqualTo(hostWorld.World.GetBlock(cell)));
        }
    }
}
