using System.Collections;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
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
        public void CreativeLanternsFollowDaylightWithoutConsumingFuel()
        {
            var root = new GameObject("Daylight and Creative catalog");
            var manager = RestWorld("Lamp mode transition");
            try
            {
                var cell = new BlockPosition(6, 4, 6);
                var sync = ConfigureOfflineSurvivalSync(root, manager);
                var dynamics = root.AddComponent<EnvironmentDynamicsController>();
                dynamics.Configure(manager, root.GetComponent<MultiplayerChunkAuthoritySync>());
                root.transform.position = new Vector3(6.5f, 4.5f, 6.5f);
                sync.ConfigureLocalTrackedHead(root.transform);
                manager.SetWeather(Blockiverse.WorldGen.WeatherState.Clear);
                manager.WorldTimeClock.SetNormalizedTime(.25f);
                int fuel = LightSources.Generated | LanternFuel.StarterState;
                manager.World.SetBlock(cell, BlockRegistry.Lantern, false, fuel);
                dynamics.TickDynamics(1);
                Assert.That(manager.World.GetBlockState(cell), Is.EqualTo(fuel | LanternFuel.DaylightStandby));

                manager.SetGameMode(WorldGameMode.Creative);
                sync.AcceptWorldMode();
                sync.SetLocalToolHand(true, true, BlockRegistry.Lantern);
                Assert.That(sync.HandLanternEmpty(true), Is.True);
                foreach (bool night in new[] { true, false, true })
                {
                    manager.WorldTimeClock.SetNormalizedTime(night ? .75f : .25f);
                    dynamics.TickDynamics(10);
                    sync.TickHeldLanterns(10);
                    Assert.That(manager.World.GetBlockState(cell),
                        Is.EqualTo(night ? fuel : fuel | LanternFuel.DaylightStandby));
                    Assert.That(sync.HandLanternEmpty(true), Is.EqualTo(!night));
                    Assert.That(sync.HandLanternEmpty(false), Is.False);
                    Assert.That(sync.EquippedItem.IsEmpty, Is.True);
                }
                manager.WorldTimeClock.SetNormalizedTime(.25f);
                sync.SetLocalToolHand(false, true, BlockRegistry.EverlightLantern);
                Assert.That(sync.HandLanternEmpty(false), Is.False);
                sync.SetLocalToolHand(false, true, BlockRegistry.Lantern);
                Assert.That(sync.HandLanternEmpty(false), Is.True);
                manager.SetGameMode(WorldGameMode.Survival);
                sync.AcceptWorldMode();
                manager.WorldTimeClock.SetNormalizedTime(.75f);
                dynamics.TickDynamics(10);
                Assert.That(LanternFuel.PortableState(manager.World.GetBlockState(cell)),
                    Is.GreaterThan(LanternFuel.StarterState));
            }
            finally
            {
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
                charge = LanternFuel.OperatingState(charge, manager.LanternDaylight(cell));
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
        public void FireplacePlacementCannotInjectFuelAndRefillConsumesOnlyLegalBeltFuel()
        {
            var root = new GameObject("Fireplace authority");
            var manager = CreateSurvivalWorldManager("Fireplace world");
            try
            {
                var cell = new BlockPosition(6, 4, 6);
                var sync = ConfigureOfflineSurvivalSync(root, manager);
                // Reach must depend on this player's pose, never a camera in a prior scene.
                root.transform.position = new Vector3(6.5f, 5.5f, 4.5f);
                sync.ConfigureLocalTrackedHead(root.transform);
                var bag = sync.LocalInventory;
                bag.SetSlot(2, new ItemStack(ItemId.Fireplace, 1));
                bag.SetSlot(3, new ItemStack(ItemId.LanternOil, 1));
                bag.SetSlot(4, new ItemStack(ItemId.WorkPlank, 1));
                Assert.That(sync.TrySubmitPlace(cell, out _, 2, FireplaceFuel.FullState).Accepted, Is.False);
                Assert.That(sync.TrySubmitPlace(cell, out _, 2).Accepted, Is.True);
                Assert.That(bag.GetSlot(2).IsEmpty, Is.True);
                Assert.That(manager.World.GetBlockState(cell), Is.EqualTo(FireplaceFuel.EmptyState));
                Assert.That(sync.TryRefuelLantern(cell, LanternSupplies.PlacedFireplace, 3, out _).Accepted, Is.False);
                Assert.That(bag.GetSlot(3).Count, Is.EqualTo(1));
                sync.SetSelectedHotbarSlot(4);
                var adjacent = cell + new BlockPosition(1, 0, 0);
                Assert.That(sync.FocusedSlot, Is.EqualTo(4));
                Assert.That(UseVerbResolver.Resolve(sync.DescribeUse(cell, adjacent)).Trigger, Is.EqualTo(UseVerb.Refuel));
                Assert.That(sync.TrySubmitUse(cell, adjacent, out _).Accepted, Is.True);
                Assert.That(bag.GetSlot(4).IsEmpty, Is.True);
                Assert.That(FireplaceFuel.Lit(manager.World.GetBlockState(cell)), Is.True);
                Assert.That(sync.UseOpensStorageOrStation(cell), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(manager.gameObject);
            }
        }

        [Test]
        public void StaleRefuelRejectsReplacementFixtureWithoutSpendingFuel()
        {
            var root = new GameObject("Refuel target changed");
            var manager = CreateSurvivalWorldManager("Stale fixture refuel");
            try
            {
                var cell = new BlockPosition(6, 4, 6);
                var sync = ConfigureOfflineSurvivalSync(root, manager);
                var wood = new ItemStack(ItemId.WorkPlank, 1);
                sync.LocalInventory.SetSlot(3, wood);
                void Reject(int requestTarget, BlockId replacement, int state)
                {
                    manager.World.SetBlock(cell, replacement, true, state);
                    Assert.That(sync.TryRefuelLantern(cell, requestTarget, 3, out _).Accepted, Is.False);
                    Assert.That(sync.LocalInventory.GetSlot(3), Is.EqualTo(wood));
                    Assert.That(manager.World.GetBlockState(cell), Is.EqualTo(state));
                }

                // Both cold fixtures would otherwise accept this exact plank.
                Reject(-1, BlockRegistry.Fireplace, FireplaceFuel.EmptyState);
                Reject(-2, BlockRegistry.Lantern, LanternFuel.Capacity);
                Reject(-3, BlockRegistry.Lantern, LanternFuel.Capacity);
                Assert.That(sync.TryRefuelLantern(cell, -1, 3, out _).Accepted, Is.True);
                Assert.That(sync.LocalInventory.GetSlot(3).IsEmpty, Is.True);
                Assert.That(manager.World.GetBlockState(cell), Is.EqualTo(LanternFuel.StarterState));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(manager.gameObject);
            }
        }

        [Test]
        public void EverlightMountsStoresDropsAndEntersADeathCrateLikeAnyItem()
        {
            var root = new GameObject("Ordinary Everlight");
            var head = new GameObject("Everlight carrier");
            var manager = CreateSurvivalWorldManager("Ordinary Everlight world");
            try
            {
                BlockPosition cell = new(6, 4, 6), crate = new(7, 4, 6);
                for (int x = 4; x < 9; x++)
                    for (int z = 4; z < 9; z++) manager.World.SetBlock(new BlockPosition(x, 3, z), BlockRegistry.Graystone);
                manager.World.SetBlock(crate, BlockRegistry.StorageCrate);
                var storage = manager.ContainerStore.GetOrCreate(crate, BlockRegistry.StorageCrate);
                var sync = ConfigureOfflineSurvivalSync(root, manager);
                head.transform.position = new Vector3(5.5f, 5.4f, 5.5f);
                sync.ConfigureLocalTrackedHead(head.transform);
                sync.RestorePopulation(new NpcSave { populated = true, nextSpawn = 100000 });
                var lamp = new ItemStack(ItemId.EverlightLantern, 1);
                int Carried() => sync.LocalInventory.CountOf(ItemId.EverlightLantern);
                int Slot() => sync.LocalInventory.FindFirstSlot(ItemId.EverlightLantern);
                void Accept(SurvivalCommandResult result, string step) =>
                    Assert.That(result.Accepted, Is.True, step + ": " + result.FailureReason);

                sync.LocalInventory.SetSlot(0, lamp);
                Accept(sync.TrySubmitPlace(cell, out _, 0), "mount");
                Assert.That(manager.World.GetBlock(cell), Is.EqualTo(BlockRegistry.EverlightLantern));
                Assert.That(Carried(), Is.Zero);
                Accept(sync.TrySubmitHarvest(cell, out _), "take down");
                Assert.That(Carried(), Is.EqualTo(1));

                Accept(sync.TrySubmitUse(crate, default, out _), "open crate");
                Accept(sync.TrySubmitContainerDeposit(crate, Slot(), lamp, out _), "store");
                Assert.That(Carried(), Is.Zero);
                Assert.That(storage.CountOf(ItemId.EverlightLantern), Is.EqualTo(1));
                Accept(sync.TrySubmitContainerWithdraw(crate, storage.FindFirstSlot(ItemId.EverlightLantern), lamp, out _), "withdraw");

                Accept(sync.TrySubmitDrop(Slot(), 1, out _), "drop");
                Assert.That(Carried(), Is.Zero);
                var dropped = sync.GroundItems.Items.Single(item => item.Stack.ItemId == ItemId.EverlightLantern);
                Accept(sync.TrySubmitPickup(dropped.Id, out _), "pick up");
                Assert.That(Carried(), Is.EqualTo(1));

                Accept(sync.TrySubmitDeathDrop(cell, out _), "death");
                Assert.That(Carried(), Is.Zero);
                Assert.That(manager.ContainerStore.Positions.Sum(at =>
                    manager.ContainerStore.GetOrNull(at).CountOf(ItemId.EverlightLantern)), Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(head);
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
            var equipment = ConfigureSurvivalSync(host, authority, home);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            yield return WaitFor(() => host.NetworkManager.IsHost && host.CurrentState == BlockiverseConnectionState.Hosting,
                "Host never started.");
            var pos = new BlockPosition(3, 5, 3);
            var post = pos + new BlockPosition(0, -1, 0);
            home.World.SetBlock(post + new BlockPosition(0, -1, 0), BlockRegistry.WorkPlank);
            home.World.SetBlock(post, BlockRegistry.LanternPost, true, 4);
            Assert.That(authority.TrySubmitMutation(pos, BlockRegistry.Lantern, out _, out _,
                BlockMutationSubmissionKind.WorldSimulation).Accepted, Is.True);
            LanternFuel.Advance(home.World, pos, 222);
            var fireplace = new BlockPosition(7, 4, 6);
            home.World.SetBlock(fireplace, BlockRegistry.Fireplace, true, FireplaceFuel.FullState);
            FireplaceFuel.Advance(home.World, fireplace, 17);
            int remaining = home.World.GetBlockState(fireplace);
            int initial = home.World.GetBlockState(pos);
            Assert.That(initial, Is.Positive);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => receiver.HasHostGenerationSnapshotForSession &&
                away.World.GetBlock(pos) == BlockRegistry.Lantern, "Guest never received a lantern.");
            Assert.That(away.World.GetBlockState(pos), Is.EqualTo(initial));
            Assert.That(away.World.GetBlock(post), Is.EqualTo(BlockRegistry.LanternPost));
            Assert.That(away.World.GetBlockState(post), Is.EqualTo(4));
            Assert.That(away.World.GetBlockState(fireplace), Is.EqualTo(remaining));
            FireplaceFuel.Advance(home.World, fireplace, int.MaxValue);
            yield return WaitFor(() => away.World.GetBlockState(fireplace) == FireplaceFuel.EmptyState,
                "Fireplace burnout did not reach guest.");
            var fuel = new Inventory();
            fuel.SetSlot(0, new ItemStack(ItemId.Embercoal, 1));
            Assert.That(LanternSupplies.TryRefuel(fuel, LanternSupplies.PlacedFireplace, 0, home.World, fireplace), Is.True);
            yield return WaitFor(() => away.World.GetBlockState(fireplace) == FireplaceFuel.FullState,
                "Fireplace refill did not reach guest.");
            LanternFuel.Advance(home.World, pos, 333, 8);
            yield return WaitFor(() => away.World.GetBlockState(pos) == (initial | LanternFuel.DaylightStandby),
                "Daylight standby did not reach guest.");
            LanternFuel.Advance(home.World, pos, int.MaxValue, 6);
            yield return WaitFor(() => LanternFuel.IsEmpty(away.World.GetBlockState(pos)),
                "Lantern expiry did not reach guest.");
            Assert.That(LanternFuel.TopOff(home.World, pos), Is.True);
            yield return WaitFor(() => away.World.GetBlockState(pos) == 0, "Lantern refill did not reach guest.");
            Assert.That(away.World.GetBlock(pos), Is.EqualTo(BlockRegistry.Lantern));

            // Switch catalog lights without changing the Survival belt focus.
            // The guest should never see a second light in the opposite hand.
            var remote = GetPlayerObject(guest.NetworkManager, host.LocalClientId)
                .GetComponent<BlockiverseNetworkAvatarRig>();
            equipment.SetHandFocus(false);
            home.SetGameMode(WorldGameMode.Creative);
            equipment.AcceptWorldMode();
            foreach (var lamp in new[] { BlockRegistry.Lantern, BlockRegistry.EverlightLantern, BlockRegistry.Glowwick })
            {
                equipment.SetLocalToolHand(left: true, tracked: true, creativeSelection: lamp);
                string id = BlockRegistry.Default.Get(lamp).CanonicalId;
                Assert.That(equipment.LocalEquippedItemId, Is.EqualTo(id));
                yield return WaitFor(() => remote.EquippedToolId == id && remote.EquippedToolIsLeft &&
                    !remote.EquippedToolHidden && remote.OtherToolId == null &&
                    remote.EquippedLanternEmpty == equipment.HandLanternEmpty(true),
                    $"Creative host's {id} did not follow the active hand on the guest.");
            }
            guest.StopSession();
            host.StopSession();
        }
    }
}
