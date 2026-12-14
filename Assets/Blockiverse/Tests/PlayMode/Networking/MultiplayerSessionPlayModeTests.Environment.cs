using System.Collections;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.Networking.PlayMode
{
    public sealed partial class MultiplayerSessionPlayModeTests
    {
        [UnityTest]
        public IEnumerator OnlyRemotePosesDriveNearbySpatialFootstepsAcrossMaterialChanges()
        {
            yield return LoadMultiplayerTestScene();
            var host = UnityEngine.Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var client = CreateClientSession(host);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            client.Configure(config);

            var ground = CreateCreativeWorldManager("Remote step surface");
            for (int x = 1; x <= 14; x++)
                ground.World.SetBlock(new BlockPosition(x, 3, 5), x < 6 ? BlockRegistry.WorkPlank : BlockRegistry.Graystone);

            var player = new GameObject("Stationary local listener");
            var root = new GameObject("Remote tracking origin");
            var wood = AudioClip.Create("Work Plank", 2000, 1, 16000, false);
            var stone = AudioClip.Create("Graystone", 2000, 1, 16000, false);
            try
            {
                player.AddComponent<BlockiversePlayerRigAnchor>();
                player.AddComponent<AudioListener>();
                var sound = player.AddComponent<BlockiverseAudioCuePlayer>();
                sound.ConfigureFootstepBanks(new[]
                {
                    new BlockiverseFootstepBank { Surface = BlockiverseSurfaceFamily.Wood, Clips = new[] { wood } },
                    new BlockiverseFootstepBank { Surface = BlockiverseSurfaceFamily.Stone, Clips = new[] { stone } }
                });
                player.AddComponent<BlockiverseLocomotionFeedback>().Configure(null, sound, world: ground);
                var heard = new List<AudioClip>();
                sound.CuePlayed += (cue, clip) =>
                {
                    if (cue == BlockiverseAudioCue.Footstep)
                        heard.Add(clip);
                };

                BlockiverseRuntimeState.SetRouterState(false, true);
                Assert.That(host.StartHost(), Is.True);
                Assert.That(client.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(() => client.NetworkManager.IsConnectedClient &&
                    host.NetworkManager.ConnectedClientsIds.Count == 2, "Walking peer did not connect.");
                var owner = GetPlayerObject(client.NetworkManager, client.LocalClientId)
                    .GetComponent<BlockiverseNetworkAvatarRig>();
                var remote = GetPlayerObject(host.NetworkManager, client.LocalClientId)
                    .GetComponent<BlockiverseNetworkAvatarRig>();
                int localPoses = 0;
                int remotePoses = 0;
                owner.RemotePoseAccepted += _ => localPoses++;
                BlockiverseNetworkAvatarRig.AvatarPose lastPose = default;
                remote.RemotePoseAccepted += pose =>
                {
                    remotePoses++;
                    lastPose = pose;
                };

                var head = new GameObject("Tracked head").transform;
                head.SetParent(root.transform, false);
                head.localPosition = new Vector3(0, 1.65f, 0);
                Vector3 start = new(3.5f, 4f, 5.5f);
                root.transform.position = start;
                owner.ConfigureTrackingSources(root.transform, head, head, head);
                yield return WaitFor(() => remotePoses >= 3 && (remote.transform.position - start).magnitude < .1f,
                    "Remote tracking origin did not settle.");
                Assert.That(heard, Is.Empty);
                Assert.That(BlockiversePlayerRigAnchor.TryGetRigTransform(out var listener), Is.True);
                Assert.That(listener, Is.EqualTo(player.transform));
                // The session positions the anchor at world spawn during connection.
                listener.position = new Vector3(6f, 5.65f, 5.5f);
                Assert.That(player.GetComponent<AudioListener>().isActiveAndEnabled, Is.True);
                Assert.That(ground.World.GetBlock(new BlockPosition(4, 3, 5)), Is.EqualTo(BlockRegistry.WorkPlank));
                Assert.That(BlockiverseRuntimeState.InTitleWorld, Is.False);
                Assert.That(BlockiverseRuntimeState.IsGamePaused, Is.False);
                int beforeWalk = remotePoses;
                float began = Time.unscaledTime;
                while (Time.unscaledTime - began < 2.8f)
                {
                    root.transform.position = start + Vector3.right * ((Time.unscaledTime - began) * 1.8f);
                    yield return null;
                }
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(localPoses, Is.Zero, "The owner may never hear the network copy of their own gait.");
                Assert.That(remotePoses - beforeWalk, Is.GreaterThan(15));
                Assert.That(lastPose.RootPosition.x, Is.GreaterThan(8f));
                Assert.That(heard, Does.Contain(wood), $"Received {remotePoses - beforeWalk} poses ending at {lastPose.RootPosition} head {lastPose.HeadLocalPosition}");
                Assert.That(heard, Does.Contain(stone));
                Assert.That(heard.Count, Is.InRange(4, 7));
                Assert.That(heard.LastIndexOf(wood), Is.LessThan(heard.IndexOf(stone)));
                int atRest = heard.Count;
                root.transform.position = new Vector3(12.5f, 4f, 5.5f);
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(heard.Count, Is.EqualTo(atRest), "A teleport or its visual interpolation emitted a step.");
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                UnityEngine.Object.Destroy(player);
                UnityEngine.Object.Destroy(root);
                UnityEngine.Object.Destroy(ground.gameObject);
                UnityEngine.Object.Destroy(wood);
                UnityEngine.Object.Destroy(stone);
            }
        }

        [UnityTest]
        public IEnumerator GuestsReceiveEachHostLightningStrikeOnceIncludingAfterReconnect()
        {
            yield return LoadMultiplayerTestScene();
            BlockiverseNetworkSession host = UnityEngine.Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            BlockiverseNetworkSession guest = CreateClientSession(host);
            var settings = new WorldGenerationSettings(width: 64, height: 8, depth: 64, chunkSize: 16,
                seed: 210, groundHeight: 2, spawnPosition: new BlockPosition(12, 3, 12));
            CreativeWorldManager hostWorld = CreateCreativeWorldManager("Lightning Host", settings);
            CreativeWorldManager guestWorld = CreateCreativeWorldManager("Lightning Guest");
            MultiplayerChunkAuthoritySync hostSync = ConfigureChunkSync(host, hostWorld);
            MultiplayerChunkAuthoritySync guestSync = ConfigureChunkSync(guest, guestWorld);
            ConfigurePersistence(host, hostWorld, CreateTempSavePath());
            var hostDynamics = host.GetComponent<EnvironmentDynamicsController>();
            var guestDynamics = guest.GetComponent<EnvironmentDynamicsController>();
            var hostRelay = host.GetComponent<MultiplayerEnvironmentRelay>();
            Assert.That(hostRelay, Is.Not.Null, "The multiplayer prefab must broadcast weather as well as block deltas.");
            Assert.That(guest.GetComponent<MultiplayerEnvironmentRelay>(), Is.Not.Null);
            hostDynamics.Configure(hostWorld, hostSync);
            guestDynamics.Configure(guestWorld, guestSync);
            var local = new List<BlockPosition>();
            var remote = new List<BlockPosition>();
            hostDynamics.LightningStruck += local.Add;
            guestDynamics.LightningStruck += remote.Add;
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            yield return WaitFor(() => host.NetworkManager.IsHost, "Lightning host did not start.");

            for (int visit = 0; visit < 2; visit++)
            {
                Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(() => guest.NetworkManager.IsConnectedClient && guestSync.HasHostGenerationSnapshotForSession &&
                    host.NetworkManager.ConnectedClientsIds.Count == 2, "The guest world was never ready for weather.");
                int x = 53 + visit;
                const int z = 55;
                Assert.That(guestDynamics.TryApplyLightningStrike(guestWorld.World, x, z), Is.False);
                hostRelay.BroadcastLightningStrike(new BlockPosition(-1, 1, z));
                Assert.That(hostDynamics.TryApplyLightningStrike(hostWorld.World, x, z), Is.True);
                yield return WaitFor(() => remote.Count > visit, "The guest missed the lightning strike.");
                yield return null;
                Assert.That(local.Count, Is.EqualTo(visit + 1));
                Assert.That(remote, Is.EqualTo(local), "The guest must receive exactly the valid strike.");
                Assert.That(remote[visit].X, Is.EqualTo(x));
                guest.StopSession();
                yield return WaitFor(() => !guest.NetworkManager.IsListening && !guest.NetworkManager.ShutdownInProgress &&
                    host.NetworkManager.ConnectedClientsIds.Count == 1, "Guest did not leave cleanly.");
            }
            host.StopSession();
            yield return WaitFor(() => !host.NetworkManager.IsListening, "Lightning host did not shut down.");
        }
    }
}
