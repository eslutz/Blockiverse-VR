using System.Collections;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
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
        public IEnumerator FrontierFindFallsReachConnectedGuest()
        {
            yield return LoadMultiplayerTestScene();
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var home = CreateCreativeWorldManager("Host finds");
            var away = CreateCreativeWorldManager("Guest finds");
            var authority = ConfigureChunkSync(host, home);
            var receiver = ConfigureChunkSync(guest, away);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            yield return WaitFor(() => host.NetworkManager.IsHost, "Find host did not start.");
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => receiver.HasHostGenerationSnapshotForSession, "Find guest did not join.");

            home.World.LoadFrontierColumn(0, 1);
            away.World.LoadFrontierColumn(0, 1);
            foreach (int gap in new[] { 0, 2 })
            {
                var floor = new BlockPosition(5 + gap, 1, 18);
                var landing = new BlockPosition(floor.X, 2, 18);
                var support = new BlockPosition(floor.X, 2 + gap, 18);
                var top = new BlockPosition(floor.X, support.Y + 1, 18);
                home.World.SetBlock(floor, BlockRegistry.Graystone);
                home.World.SetBlock(support, BlockRegistry.Graystone);
                home.World.SetBlock(top, BlockRegistry.SurfacePebbles);
                yield return WaitFor(() => away.World.GetBlock(top) == BlockRegistry.SurfacePebbles,
                    "Guest missed the supported find.");
                int before = authority.Diagnostics.BroadcastDeltaCount;
                var result = authority.TrySubmitMutation(support, BlockRegistry.Air, out _, out _,
                    BlockMutationSubmissionKind.WorldSimulation);
                Assert.That(result.Accepted, Is.True);
                Assert.That(authority.Diagnostics.BroadcastDeltaCount - before, Is.EqualTo(3));
                yield return WaitFor(() => away.World.GetBlock(landing) == BlockRegistry.SurfacePebbles &&
                    away.World.GetBlock(top) == BlockRegistry.Air, "Guest missed a frontier fall endpoint.");
                foreach (var pos in new[] { support, top, landing })
                    Assert.That(away.World.GetBlock(pos), Is.EqualTo(home.World.GetBlock(pos)));
            }
            guest.StopSession();
            host.StopSession();
        }

        [UnityTest]
        public IEnumerator LateJoinKeepsCollectedFindsCollected()
        {
            yield return LoadMultiplayerTestScene();
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var home = CreateCreativeWorldManager("Host collected finds");
            var away = CreateCreativeWorldManager("Guest collected finds");
            home.StreamFrontier = away.StreamFrontier = false;
            // The guest must regenerate the finds itself, so this needs real terrain.
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(96, 128, 96, 16, 6401);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            home.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                preset.GenerateNewWorld(), CreativeWorldGenerationPreset.SurvivalGradedSettlements,
                preset.ContainerLoot, preset.Sites));
            var authority = ConfigureChunkSync(host, home);
            var receiver = ConfigureChunkSync(guest, away);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            yield return WaitFor(() => host.NetworkManager.IsHost, "Collected find host did not start.");

            var down = new BlockPosition(0, -1, 0);
            var finds = new List<BlockPosition>();
            home.World.CollectBlockPositions(new HashSet<BlockId> { BlockRegistry.SurfacePebbles }, finds);
            finds.RemoveAll(p => !BlockRegistry.Default.Get(home.World.GetBlock(p + down)).IsSolid ||
                !BlockRegistry.Default.Get(home.World.GetBlock(p + down + down)).IsSolid);
            Assert.That(finds.Count, Is.GreaterThanOrEqualTo(3), "Control: the terrain has too few generated finds.");
            BlockPosition collected = finds[0], fallen = finds[1];
            void Remove(BlockPosition cell) => Assert.That(authority.TrySubmitMutation(cell, BlockRegistry.Air,
                out _, out _, BlockMutationSubmissionKind.WorldSimulation).Accepted, Is.True);
            foreach (var top in new[] { collected, fallen })
            {
                Remove(top + down);
                Assert.That(home.World.GetBlock(top + down), Is.EqualTo(BlockRegistry.SurfacePebbles));
                Assert.That(home.World.GetBlock(top), Is.EqualTo(BlockRegistry.Air));
            }
            Remove(collected + down);

            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => receiver.HasHostGenerationSnapshotForSession, "Collected find guest did not join.");
            Assert.That(away.World.Seed, Is.EqualTo(settings.Seed));
            Assert.That(away.World.GetBlock(finds[^1]), Is.EqualTo(BlockRegistry.SurfacePebbles),
                "Control: the guest generates the same finds itself.");
            foreach (var top in new[] { collected, fallen })
            foreach (var cell in new[] { top, top + down })
                Assert.That(away.World.GetBlock(cell), Is.EqualTo(home.World.GetBlock(cell)), cell.ToString());
            Assert.That(away.ReplayingRecordedChanges, Is.False);
            guest.StopSession();
            host.StopSession();
        }

        [Test]
        public void FindAboveAFilledCrateFallsWhenTheHostBreaksIt()
        {
            var root = new GameObject("Crate below a find");
            var manager = CreateSurvivalWorldManager("Crate find world");
            try
            {
                var crate = new BlockPosition(6, 4, 6);
                var top = new BlockPosition(6, 5, 6);
                manager.World.SetBlock(new BlockPosition(6, 3, 6), BlockRegistry.Graystone);
                manager.World.SetBlock(crate, BlockRegistry.StorageCrate);
                manager.World.SetBlock(top, BlockRegistry.SurfacePebbles);
                manager.ContainerStore.GetOrCreate(crate, BlockRegistry.StorageCrate)
                    .SetSlot(0, new ItemStack(ItemId.ReedFiber, 5));
                var sync = ConfigureOfflineSurvivalSync(root, manager);
                var mallet = new ItemStack(ItemId.ReedwoodMallet, 1).WithDurability(20);
                sync.LocalInventory.SetSlot(0, mallet);
                var result = sync.TrySubmitHarvest(crate, mallet, out _, equippedSlotIndex: 0);
                Assert.That(result.Accepted, Is.True, result.FailureReason.ToString());
                Assert.That(sync.LocalInventory.CountOf(ItemId.ReedFiber), Is.EqualTo(5));
                Assert.That(manager.World.GetBlock(crate), Is.EqualTo(BlockRegistry.SurfacePebbles));
                Assert.That(manager.World.GetBlock(top), Is.EqualTo(BlockRegistry.Air));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(manager.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator CrossBoundaryBedsSurviveLivePlacementReturnAndLateJoin()
        {
            yield return LoadMultiplayerTestScene();
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var late = CreateClientSession(host);
            var home = CreateCreativeWorldManager("Host beds");
            var away = CreateCreativeWorldManager("Guest beds");
            var arriving = CreateCreativeWorldManager("Late beds");
            var authority = ConfigureChunkSync(host, home);
            var receiver = ConfigureChunkSync(guest, away);
            var joining = ConfigureChunkSync(late, arriving);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            late.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            yield return WaitFor(() => host.NetworkManager.IsHost, "Bed host did not start.");
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => receiver.HasHostGenerationSnapshotForSession, "Bed guest did not join.");

            // The guest sees the rotated bed at the east seam now and visits the south column later.
            var east = (head: new BlockPosition(15, 4, 8), foot: new BlockPosition(16, 4, 8), state: 2);
            var south = (head: new BlockPosition(8, 4, -1), foot: new BlockPosition(8, 4, 0), state: 0);
            home.World.LoadFrontierColumn(1, 0);
            home.World.LoadFrontierColumn(0, -1);
            away.World.LoadFrontierColumn(1, 0);
            void Commit(BlockPosition p, BlockId block, int state = 0)
            {
                var edit = new BlockChange(p, home.World.GetBlock(p), block, home.World.GetBlockState(p), state);
                var request = new BlockMutationRequest(host.NetworkManager.LocalClientId, edit);
                var result = authority.TrySubmitMutation(request, out _, out _, BlockMutationSubmissionKind.WorldSimulation);
                Assert.That(result.Accepted, Is.True, result.Message);
            }
            void Return(VoxelWorld world, int x, int z)
            {
                world.UnloadFrontierColumn(x, z);
                world.LoadFrontierColumn(x, z);
                world.ReapplyChanges(x, z);
            }
            void Check(VoxelWorld world, bool placed)
            {
                Return(world, 1, 0);
                Return(world, 0, -1);
                foreach (var bed in new[] { east, south })
                {
                    Assert.That(world.GetBlock(bed.head), Is.EqualTo(placed ? BlockRegistry.WoodenBed : BlockRegistry.Air));
                    Assert.That(world.GetBlock(bed.foot), Is.EqualTo(placed ? BlockRegistry.WoodenBedFoot : BlockRegistry.Air));
                    Assert.That(world.GetBlockState(bed.head), Is.EqualTo(placed ? bed.state : 0));
                    Assert.That(world.GetBlockState(bed.foot), Is.EqualTo(placed ? bed.state : 0));
                }
            }
            Commit(east.head, BlockRegistry.WoodenBed, east.state);
            Commit(south.head, BlockRegistry.WoodenBed, south.state);
            yield return WaitFor(() => away.World.GetBlock(east.head) == BlockRegistry.WoodenBed &&
                away.World.GetBlock(south.foot) == BlockRegistry.WoodenBedFoot, "Guest missed a live bed.");
            Check(away.World, true);
            Assert.That(late.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => joining.HasHostGenerationSnapshotForSession &&
                arriving.World.GetBlock(east.head) == BlockRegistry.WoodenBed &&
                arriving.World.GetBlock(south.foot) == BlockRegistry.WoodenBedFoot, "Late joiner missed a bed.");
            Check(arriving.World, true);
            arriving.World.UnloadFrontierColumn(1, 0);
            away.World.UnloadFrontierColumn(0, -1);
            Commit(east.head, BlockRegistry.Air);
            Commit(south.head, BlockRegistry.Air);
            foreach (var world in new[] { home.World, away.World, arriving.World })
            {
                yield return WaitFor(() => world.GetBlock(east.head) == BlockRegistry.Air &&
                    world.GetBlock(south.foot) == BlockRegistry.Air, "A bed was not removed.");
                Check(world, false);
            }
            late.StopSession();
            guest.StopSession();
            host.StopSession();
        }

        [UnityTest]
        public IEnumerator LateJoinReceivesFlareFuelAndHostOrderedSnowAndFlareRemoval()
        {
            yield return LoadMultiplayerTestScene();
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            Assert.That(host, Is.Not.Null);
            var guest = CreateClientSession(host);
            var hostWorld = CreateCreativeWorldManager("Host environment");
            var guestWorld = CreateCreativeWorldManager("Guest environment");
            var authority = ConfigureChunkSync(host, hostWorld);
            var receiver = ConfigureChunkSync(guest, guestWorld);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            yield return WaitFor(
                () => host.NetworkManager.IsHost && host.CurrentState == BlockiverseConnectionState.Hosting,
                "Host did not start for the environment test.");

            void Write(BlockPosition cell, BlockId block)
            {
                var result = authority.TrySubmitMutation(
                    cell, block, out _, out bool sent, BlockMutationSubmissionKind.WorldSimulation);
                Assert.That(result.Accepted, Is.True);
                Assert.That(sent, Is.False);
            }

            var flare = new BlockPosition(3, 3, 3);
            var support = new BlockPosition(5, 3, 5);
            var snow = new BlockPosition(5, 4, 5);
            Write(flare, BlockRegistry.SparkFlare);
            Write(support, BlockRegistry.WorkPlank);
            Write(snow, BlockRegistry.SnowDrift);
            // These inactive managers advance only when explicitly ticked.
            var local = hostWorld.gameObject.AddComponent<EnvironmentDynamicsController>();
            local.Configure(hostWorld, authority);
            local.TickDynamics(20);
            int spent = hostWorld.World.GetBlockState(flare);
            Assert.That(spent, Is.EqualTo(BlockState.BurnFlare(0, 20, false)));

            // A generated leaf is removed and replaced. Its block delta cancels
            // out, but the replacement must survive decay on every late joiner.
            var leaf = new BlockPosition(7, 5, 7);
            var log = new BlockPosition(7, 4, 7);
            hostWorld.World.SetBlock(leaf, BlockRegistry.Leafmoss, trackChange: false);
            hostWorld.World.SetBlock(leaf, BlockRegistry.Air);
            hostWorld.World.SetBlock(leaf, BlockRegistry.Leafmoss);
            hostWorld.World.SetBlockState(leaf, BlockState.Persistent);
            Write(log, BlockRegistry.BranchwoodLog);
            Assert.That(hostWorld.World.HasBlockChange(leaf), Is.False);

            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(
                () => guest.NetworkManager.IsConnectedClient && receiver.HasHostGenerationSnapshotForSession &&
                      guestWorld.World.GetBlock(flare) == BlockRegistry.SparkFlare &&
                      guestWorld.World.GetBlock(snow) == BlockRegistry.SnowDrift,
                "Late guest never received the lit flare and full snow cap.");
            Assert.That(guestWorld.World.GetBlockState(flare), Is.EqualTo(spent));
            Assert.That(guestWorld.World.GetBlockState(leaf), Is.EqualTo(BlockState.Persistent));
            Assert.That(receiver.Diagnostics.AppliedSnapshotBlockCount, Is.EqualTo(hostWorld.World.GetChangedBlocks().Count + 1));
            Write(log, BlockRegistry.Air);
            yield return WaitFor(() => guestWorld.World.GetBlock(log) == BlockRegistry.Air, "Log removal was lost.");
            foreach (var peer in new[] { hostWorld.World, guestWorld.World })
            {
                var natural = new BlockPosition(8, 5, 7);
                peer.SetBlock(natural, BlockRegistry.Leafmoss, trackChange: false);
                new VegetationService().TickLeafDecay(peer, 120);
                Assert.That(peer.GetBlock(natural), Is.EqualTo(BlockRegistry.Air), "The decay pass must run.");
                Assert.That(peer.GetBlock(leaf), Is.EqualTo(BlockRegistry.Leafmoss));
            }
            var remote = guestWorld.gameObject.AddComponent<EnvironmentDynamicsController>();
            remote.Configure(guestWorld, receiver);
            remote.TickDynamics(BlockState.FlareLifetimeTicks);
            Assert.That(guestWorld.World.GetBlock(flare), Is.EqualTo(BlockRegistry.SparkFlare));
            Assert.That(guestWorld.World.GetBlockState(flare), Is.EqualTo(spent));

            Write(support, BlockRegistry.Air);
            local.TickDynamics(1);
            yield return WaitFor(
                () => guestWorld.World.GetBlock(support) == BlockRegistry.Air &&
                      guestWorld.World.GetBlock(snow) == BlockRegistry.Air,
                "Guest kept unsupported snow or missed the support removal.");
            local.TickDynamics(BlockState.FlareLifetimeTicks - 22);
            Assert.That(hostWorld.World.GetBlock(flare), Is.EqualTo(BlockRegistry.SparkFlare));
            Assert.That(guestWorld.World.GetBlock(flare), Is.EqualTo(BlockRegistry.SparkFlare));
            local.TickDynamics(1);
            yield return WaitFor(
                () => hostWorld.World.GetBlock(flare) == BlockRegistry.Air &&
                      guestWorld.World.GetBlock(flare) == BlockRegistry.Air,
                "Host expiry did not remove the flare on both peers.");
            Assert.That(guestWorld.World.GetBlockState(flare), Is.Zero);
            guest.StopSession();
            host.StopSession();
        }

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
                // Walking is only possible after the loading screen. Starting this timed
                // sample while two views are meshing measures load stalls instead of gait.
                var hostView = host.GetComponent<MultiplayerChunkAuthoritySync>();
                var clientView = client.GetComponent<MultiplayerChunkAuthoritySync>();
                yield return WaitFor(() => client.HasInitialClientState && !hostView.InitialViewPending &&
                    !clientView.InitialViewPending, "Walking peers never finished loading.", 2 * WorldReadyTimeoutSeconds);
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
