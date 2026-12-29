using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.Networking.PlayMode
{
    public sealed partial class MultiplayerSessionPlayModeTests
    {
        [Test]
        public void CreativeFixtureUndoOnlyRestoresExactHostObservedRemovals()
        {
            var root = new GameObject("Creative fixture history");
            var manager = CreateCreativeWorldManager("Generated fixtures");
            try
            {
                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
                var sync = root.AddComponent<MultiplayerChunkAuthoritySync>();
                sync.Configure(null, manager);
                Assert.That(MultiplayerChunkAuthoritySync.MaxPendingMutationRequests,
                    Is.GreaterThanOrEqualTo(GameModeConstants.CreativeUndoHistoryLimit));
                var controller = root.AddComponent<CreativeInteractionController>();
                controller.Configure(manager.World, manager.Registry, null, null, null, authoritySync: sync);
                var cell = new BlockPosition(6, 4, 6);
                var elsewhere = new BlockPosition(7, 4, 6);
                ulong sender = sync.CurrentBoundary.LocalClientId;
                bool Restore(ulong client, BlockPosition at, BlockId block, int state) =>
                    sync.TrySubmitMutation(new BlockMutationRequest(client,
                        new BlockChange(at, BlockRegistry.Air, block, 0, state)), out _, out _).Accepted;

                Assert.That(Restore(sender, cell, BlockRegistry.LumenLamp, LightSources.Generated), Is.False);
                foreach (var fixture in new[] { BlockRegistry.Glowwick, BlockRegistry.LumenLamp, BlockRegistry.Lantern })
                {
                    int state = LightSources.Generated | (fixture == BlockRegistry.Lantern ? LanternFuel.StarterState : 0);
                    manager.World.SetBlock(cell, fixture, false, state);
                    controller.ResetEditHistory();
                    Assert.That(controller.TryBreakBlock(cell), Is.True);
                    Assert.That(Restore(sender + 1, cell, fixture, state), Is.False);
                    Assert.That(Restore(sender, elsewhere, fixture, state), Is.False);
                    var different = fixture == BlockRegistry.LumenLamp ? BlockRegistry.Glowwick : BlockRegistry.LumenLamp;
                    Assert.That(Restore(sender, cell, different, LightSources.Generated), Is.False);
                    if (fixture == BlockRegistry.Lantern)
                        Assert.That(Restore(sender, cell, fixture, LightSources.Generated), Is.False);
                    Assert.That(controller.UndoLast(), Is.True);
                    Assert.That(manager.World.GetBlock(cell), Is.EqualTo(fixture));
                    Assert.That(manager.World.GetBlockState(cell), Is.EqualTo(state));
                    Assert.That(controller.Replay(false), Is.EqualTo(WorldEditResult.Success));
                    Assert.That(controller.UndoLast(), Is.True);
                    Assert.That(manager.World.GetBlockState(cell), Is.EqualTo(state));
                    // A later unrelated removal cannot reuse the consumed permission.
                    manager.World.SetBlock(cell, BlockRegistry.Air, false);
                    Assert.That(Restore(sender, cell, fixture, state), Is.False);
                }
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(manager.gameObject);
            }
        }

        [Test]
        public void LanternFuelFollowsBothHandsPlacementAndRefillWithoutBurningThePack()
        {
            var root = new GameObject("Lantern authority");
            var manager = CreateSurvivalWorldManager("Lantern world");
            try
            {
                var cell = new BlockPosition(6, 4, 6);
                var sync = ConfigureOfflineSurvivalSync(root, manager);
                var bag = sync.LocalInventory;
                var lamp = new ItemStack(ItemId.Lantern, 1).WithDurability(LanternFuel.StarterState);
                bag.SetSlot(0, lamp);
                bag.SetSlot(1, lamp);
                bag.SetSlot(10, lamp);
                bag.RestoreHands(0, 1);
                ulong revision = bag.Revision;
                sync.TickHeldLanterns(4);
                Assert.That(bag.Revision, Is.EqualTo(revision));
                Assert.That(bag.GetSlot(0).Durability, Is.GreaterThan(lamp.Durability));
                Assert.That(bag.GetSlot(1), Is.EqualTo(bag.GetSlot(0)));
                Assert.That(bag.GetSlot(10), Is.EqualTo(lamp));
                int charge = bag.GetSlot(0).Durability;
                Assert.That(sync.TrySubmitPlace(cell, out _, 0, LightSources.Generated).Accepted, Is.False);
                Assert.That(sync.TrySubmitPlace(cell, out _, 0).Accepted, Is.True);
                Assert.That(manager.World.GetBlockState(cell), Is.EqualTo(charge));
                bag.SetSlot(2, new ItemStack(ItemId.Embercoal, 2));
                Assert.That(sync.TryRefuelLantern(cell, -1, 2, out _).Accepted, Is.True);
                Assert.That(manager.World.GetBlockState(cell), Is.EqualTo(charge - LanternFuel.Coal));
                Assert.That(sync.TryRefuelLantern(default, 10, 2, out _).Accepted, Is.True);
                Assert.That(bag.GetSlot(10).Durability, Is.EqualTo(lamp.Durability - LanternFuel.Coal));
                Assert.That(bag.GetSlot(2).IsEmpty, Is.True);
                sync.TickHeldLanterns(int.MaxValue);
                Assert.That(sync.HandLanternEmpty(false), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(manager.gameObject);
            }
        }

        [Test]
        public void LanternFuelStationRejectsEverlightWithoutConsumingTheReward()
        {
            var root = new GameObject("Station authority");
            var manager = CreateSurvivalWorldManager("Reward custody");
            try
            {
                var cell = new BlockPosition(2, 4, 2);
                manager.World.SetBlock(cell, BlockRegistry.ClayKiln);
                var sync = ConfigureOfflineSurvivalSync(root, manager);
                var lamp = new ItemStack(ItemId.EverlightLantern, 1);
                sync.LocalInventory.SetSlot(2, lamp);
                var result = sync.TrySubmitStationDepositInput(cell, lamp.ItemId, 1, out bool sent, 2);
                Assert.That(sent, Is.False);
                Assert.That(result.Accepted, Is.False);
                Assert.That(result.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.StationRejected));
                Assert.That(sync.LocalInventory.GetSlot(2), Is.EqualTo(lamp));
                Assert.That(sync.GetOrCreateStationModel(cell, CraftingStation.ClayKiln).GetInput(0).IsEmpty, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(manager.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator LanternFuelReplicatesChargeAtJoinThenExpiryAndKeeperRefill()
        {
            yield return LoadMultiplayerTestScene();
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var home = CreateSurvivalWorldManager("Lantern host");
            var away = CreateSurvivalWorldManager("Lantern guest");
            var authority = ConfigureChunkSync(host, home);
            var receiver = ConfigureChunkSync(guest, away);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            yield return WaitFor(() => host.NetworkManager.IsHost && host.CurrentState == BlockiverseConnectionState.Hosting,
                "Host never started.");
            var pos = new BlockPosition(3, 3, 3);
            Assert.That(authority.TrySubmitMutation(pos, BlockRegistry.Lantern, out _, out _,
                BlockMutationSubmissionKind.WorldSimulation).Accepted, Is.True);
            LanternFuel.Advance(home.World, pos, 222);
            int initial = home.World.GetBlockState(pos);
            Assert.That(initial, Is.Positive);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => receiver.HasHostGenerationSnapshotForSession &&
                away.World.GetBlock(pos) == BlockRegistry.Lantern, "Guest never received a lantern.");
            Assert.That(away.World.GetBlockState(pos), Is.EqualTo(initial));
            LanternFuel.Advance(home.World, pos, int.MaxValue);
            yield return WaitFor(() => LanternFuel.IsEmpty(away.World.GetBlockState(pos)),
                "Lantern expiry did not reach guest.");
            Assert.That(LanternFuel.TopOff(home.World, pos), Is.True);
            yield return WaitFor(() => away.World.GetBlockState(pos) == 0, "Lantern refill did not reach guest.");
            Assert.That(away.World.GetBlock(pos), Is.EqualTo(BlockRegistry.Lantern));
            guest.StopSession();
            host.StopSession();
        }
    }
}
