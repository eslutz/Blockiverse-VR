using System.Collections;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.Networking.PlayMode
{
    public sealed partial class MultiplayerSessionPlayModeTests
    {
        [UnityTest]
        public IEnumerator GuestDoorEditIsSingleUseAndReplicatesBothPanels()
        {
            yield return LoadMultiplayerTestScene();
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var hostWorld = CreateSurvivalWorldManager("Door host");
            var guestWorld = CreateSurvivalWorldManager("Door guest");
            var bottom = new BlockPosition(2, 4, 2);
            var top = new BlockPosition(2, 5, 2);
            var server = ConfigureSurvivalSync(host, ConfigureChunkSync(host, hostWorld), hostWorld);
            var client = ConfigureSurvivalSync(guest, ConfigureChunkSync(guest, guestWorld), guestWorld);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => guest.NetworkManager.IsConnectedClient &&
                client.Diagnostics.ReceivedInventorySnapshotCount > 0 &&
                guest.GetComponent<MultiplayerChunkAuthoritySync>().HasHostGenerationSnapshotForSession,
                "Door client did not receive the initial snapshot.");
            yield return WaitForTrackedGuest(host, guest);
            var inventory = server.GetInventory(guest.LocalClientId);
            inventory.SetSlot(0, new ItemStack(ItemId.Doorleaf, 1));
            client.TrySubmitPlace(bottom, out bool sent, 0);
            Assert.That(sent, Is.True);
            yield return WaitFor(() => client.PendingCommandRequestCount == 0 &&
                guestWorld.World.GetBlock(top) == BlockRegistry.DoorleafUpper, "The second panel never arrived.");
            Assert.That(inventory.GetSlot(0).IsEmpty, Is.True);
            Assert.That(hostWorld.World.GetBlock(bottom), Is.EqualTo(BlockRegistry.Doorleaf));

            client.TrySubmitUse(bottom, default, out bool first);
            client.TrySubmitUse(bottom, default, out bool second);
            Assert.That(first && second, Is.True);
            yield return WaitFor(() => client.PendingCommandRequestCount == 0 &&
                guestWorld.World.GetBlock(bottom) == BlockRegistry.DoorleafOpen &&
                guestWorld.World.GetBlock(top) == BlockRegistry.DoorleafUpperOpen,
                "Two simultaneous opens should produce one complete open door.");
            Assert.That(hostWorld.World.GetBlock(top), Is.EqualTo(BlockRegistry.DoorleafUpperOpen));
            Assert.That(client.LastCommandResult.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.MutationRejected));
            client.TrySubmitUse(bottom, default, out _);
            yield return WaitFor(() => client.PendingCommandRequestCount == 0 &&
                guestWorld.World.GetBlock(top) == BlockRegistry.DoorleafUpper &&
                hostWorld.World.GetBlock(bottom) == BlockRegistry.Doorleaf, "Closing did not update both panels.");
        }

        [UnityTest]
        public IEnumerator GuestHandcraftPreservesOnlyLiveRequestsAcrossNavigationAndReconnect()
        {
            yield return LoadMultiplayerTestScene();
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var hostWorld = CreateSurvivalWorldManager("Craft host");
            var guestWorld = CreateSurvivalWorldManager("Craft guest");
            var server = ConfigureSurvivalSync(host, ConfigureChunkSync(host, hostWorld), hostWorld);
            var client = ConfigureSurvivalSync(guest, ConfigureChunkSync(guest, guestWorld), guestWorld);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => guest.NetworkManager.IsConnectedClient && guest.HasInitialClientState,
                "Guest could not open the Survival journal.");
            var screen = CreateDetachedScreen<CraftingScreenController>("Guest Handcraft");
            try
            {
                var stack = new ItemStack(ItemId.BranchwoodLog, 2);
                ulong guestId = guest.LocalClientId;
                server.GetInventory(guestId).SetSlot(0, stack);
                client.LocalInventory.SetSlot(0, stack);
                screen.AttachForTest(LoadUiDocument("Assets/Blockiverse/UI/Documents/CraftingScreen.uxml").Instantiate());
                Assert.That(screen.IsBound, Is.True);
                screen.ConfigureSurvivalSync(client);
                screen.Bind(CraftingRecipeBook.Default, client.LocalInventory);
                screen.SetVisible(true, true);
                var message = screen.Root.Q<Label>("bv-crafting-status");
                Assert.That(client.WorldProfileScope, Is.EqualTo(server.WorldProfileScope));
                client.RecipePin.Pin(ItemId.WorkPlank);
                client.RecipePin.Pin(ItemId.BuildTable);
                int confirmed = 0;
                screen.CraftingChanged += () => confirmed++;
                Assert.That(screen.CanCraft(ItemId.WorkPlank), Is.True);
                screen.TryCraftByOutput(ItemId.WorkPlank);
                uint request = client.LastCommandResult.RequestId;
                Assert.That(client.IsAwaitingHost(request), Is.True);
                Assert.That(confirmed, Is.Zero);
                string waiting = message.text;
                Assert.That(waiting, Is.Not.Empty);
                screen.Filter(CraftingStation.BuildTable, false);
                screen.SetVisible(false, false);
                screen.SetVisible(true, true);
                screen.Filter(null, true);
                Assert.That(message.text, Is.EqualTo(waiting));
                Assert.That(screen.CanCraft(ItemId.WorkPlank), Is.False);
                yield return WaitFor(() => confirmed == 1 && client.LocalInventory.CountOf(ItemId.WorkPlank) == 6,
                    "Host result did not resolve the pending craft.");
                Assert.That(message.ClassListContains("hs-status--confirmed"), Is.True);
                Assert.That(screen.CanCraft(ItemId.WorkPlank), Is.True);
                Assert.That(server.Diagnostics.AcceptedCraftCount, Is.EqualTo(1));
                Assert.That(client.RecipePin.Outputs, Is.EqualTo(new[] { ItemId.WorkPlank, ItemId.BuildTable }));
                Assert.That(server.RecipePin.HasPin, Is.False);
                screen.SetVisible(false, false);
                guest.StopSession();
                yield return WaitFor(() => !guest.NetworkManager.IsListening, "Guest failed to disconnect.");
                Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(() => guest.NetworkManager.IsConnectedClient &&
                    guest.LocalClientId != guestId && guest.HasInitialClientState, "Guest did not reconnect.");
                yield return WaitFor(() => client.HasHostInventorySnapshotForSession, "No inventory on reconnect.");
                Assert.That(client.RecipePin.Outputs, Is.EqualTo(new[] { ItemId.WorkPlank, ItemId.BuildTable }));
                client.RecipePin.Clear();
                screen.SetVisible(true, true);
                Assert.That(message.text, Is.Empty);
                screen.TryCraftByOutput(ItemId.WorkPlank);
                uint current = client.LastCommandResult.RequestId;
                Assert.That(client.IsAwaitingHost(current), Is.True);
                Assert.That(current, Is.Not.EqualTo(request), "A menu can still remember the previous request.");
                yield return WaitFor(() => !client.IsAwaitingHost(current), "Guest received no result after rejoining.");
            }
            finally
            {
                screen.ConfigureSurvivalSync(null);
                Object.Destroy(screen.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator NetworkedStorageSharesOneAuthoritativeStackOnlyWithCurrentViewers()
        {
            yield return LoadMultiplayerTestScene();
            var host = UnityEngine.Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var hostWorld = CreateSurvivalWorldManager("Host storage");
            var guestWorld = CreateSurvivalWorldManager("Guest storage");
            hostWorld.World.CreationOptions = new WorldCreationOptions(time: StartingTime.Night,
                hungerAndThirstEnabled: false, storyEnabled: false);
            var target = new BlockPosition(6, 4, 5);
            hostWorld.World.SetBlock(target, BlockRegistry.DeepLocker);
            var server = ConfigureSurvivalSync(host, ConfigureChunkSync(host, hostWorld), hostWorld);
            var client = ConfigureSurvivalSync(guest, ConfigureChunkSync(guest, guestWorld), guestWorld);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => guest.NetworkManager.IsConnectedClient &&
                client.Diagnostics.ReceivedInventorySnapshotCount > 0 &&
                guest.GetComponent<MultiplayerChunkAuthoritySync>().HasHostGenerationSnapshotForSession,
                "Storage client did not complete the handshake.");
            ulong id = guest.LocalClientId;
            Assert.That(guestWorld.World.CreationOptions.Packed, Is.EqualTo(hostWorld.World.CreationOptions.Packed));
            var avatar = GetPlayerObject(guest.NetworkManager, id).GetComponent<BlockiverseNetworkAvatarRig>();
            var head = CreateTrackingSource("Container tracking", new Vector3(6.5f, 5f, 6.5f), Quaternion.identity);
            try
            {
                avatar.transform.position = head.transform.position - Vector3.up * 1.65f;
                avatar.ConfigureTrackingSources(head.transform, head.transform, head.transform);
                yield return WaitFor(() => host.TryResolvePlayerHeadWorldPosition(id, out Vector3 at) &&
                    IsClose(at, head.transform.position), "The host never saw the guest approach.");
                yield return WaitFor(() => guestWorld.World.GetBlock(target) == BlockRegistry.DeepLocker,
                    "The placed locker did not replicate.");
                var backing = new Inventory(ItemRegistry.Default, ContainerInventoryStore.SlotCountFor(BlockRegistry.DeepLocker), 0);
                var stack = new ItemStack(ItemId.WorkPlank, 3, ItemId.ClayLump);
                int last = backing.SlotCount - 1;
                backing.SetSlot(last, stack);
                hostWorld.GetOrCreateContainerStore().Set(target, backing);
                Inventory mirror = null;
                int closed = 0;
                client.ContainerOpenRequested += (position, items) =>
                {
                    Assert.That(position, Is.EqualTo(target));
                    mirror = items;
                };
                client.ContainerRemoved += _ => closed++;
                // The same reach rule now drives the displayed verb and local execution.
                // Give the two local players tracked heads at the locker, away from the scene origin.
                server.ConfigureLocalTrackedHead(head.transform);
                client.ConfigureLocalTrackedHead(head.transform);
                var localUse = server.TrySubmitUse(target, default, out _);
                Assert.That(localUse.Accepted, Is.True, localUse.FailureReason.ToString());
                var open = client.TrySubmitUse(target, default, out bool sent);
                Assert.That(sent && client.IsAwaitingHost(open.RequestId), Is.True);
                var repeated = client.TrySubmitUse(target, default, out bool repeatedSent);
                Assert.That(repeatedSent, Is.False);
                Assert.That(repeated.RequestId, Is.EqualTo(open.RequestId));
                Assert.That(mirror, Is.Null);
                yield return WaitFor(() => mirror != null && client.PendingCommandRequestCount == 0,
                    "No authorized container view was delivered.");
                Assert.That(mirror, Is.Not.SameAs(backing));
                Assert.That(mirror.GetSlot(last), Is.EqualTo(stack));
                Assert.That(guestWorld.ContainerStore?.GetOrNull(target), Is.Not.SameAs(mirror));

                var stale = new ItemStack(ItemId.WorkPlank, 3);
                mirror.SetSlot(last, stale);
                client.TrySubmitContainerWithdraw(target, last, stale, out sent);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => client.PendingCommandRequestCount == 0 && mirror.GetSlot(last).Equals(stack),
                    "A stale content tag was not reconciled.");
                Assert.That(client.LastCommandResult.Accepted, Is.False);
                Assert.That(backing.GetSlot(last), Is.EqualTo(stack));

                // Changing a different slot supersedes the old container snapshot
                // even when the requested stack is still byte-for-byte identical.
                backing.SetSlot(1, new ItemStack(ItemId.WorkPlank, 2));
                client.TrySubmitContainerWithdraw(target, last, stack, out sent);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => client.PendingCommandRequestCount == 0 && mirror.GetSlot(1).Count == 2,
                    "A stale container revision was not refreshed.");
                Assert.That(client.LastCommandResult.Accepted, Is.False);
                Assert.That(backing.GetSlot(last), Is.EqualTo(stack));
                backing.ClearSlot(1);

                // The host takes it while the guest's old page is still visible.
                Assert.That(server.TrySubmitContainerWithdraw(target, last, stack, out _).Accepted, Is.True);
                client.TrySubmitContainerWithdraw(target, last, stack, out _);
                yield return WaitFor(() => client.PendingCommandRequestCount == 0 && mirror.GetSlot(last).IsEmpty,
                    "The guest view did not reflect the host withdrawal.");
                Assert.That(server.GetInventory(id).CountOf(stack.ItemId), Is.Zero);
                int hostSlot = server.LocalInventory.FindFirstSlot(stack.ItemId);
                Assert.That(hostSlot, Is.InRange(0, server.LocalInventory.HotbarSlotCount - 1));
                Assert.That(server.LocalInventory.GetSlot(hostSlot), Is.EqualTo(stack));
                Assert.That(server.TrySubmitContainerDeposit(target, hostSlot, stack, out _).Accepted, Is.True);
                yield return WaitFor(() => mirror.GetSlot(0).Equals(stack), "Live deposit did not update the other viewer.");
                client.TrySubmitContainerWithdraw(target, 0, stack, out _);
                yield return WaitFor(() => client.PendingCommandRequestCount == 0 &&
                    client.LocalInventory.CountOf(stack.ItemId) == stack.Count && mirror.GetSlot(0).IsEmpty,
                    "The guest could not withdraw a stack with metadata.");
                int guestSlot = client.LocalInventory.FindFirstSlot(stack.ItemId);
                Assert.That(guestSlot, Is.InRange(0, client.LocalInventory.HotbarSlotCount - 1));
                Assert.That(client.LocalInventory.GetSlot(guestSlot), Is.EqualTo(stack));
                client.TrySubmitSwapSlots(guestSlot, 43, out _);
                yield return WaitFor(() => client.PendingCommandRequestCount == 0 &&
                    client.LocalInventory.GetSlot(43).Equals(stack), "The guest could not put the stack in the last backpack slot.");
                client.TrySubmitContainerDeposit(target, 43, stack, out _);
                yield return WaitFor(() => client.PendingCommandRequestCount == 0 &&
                    client.LocalInventory.GetSlot(43).IsEmpty && mirror.GetSlot(0).Equals(stack),
                    "The guest could not deposit a backpack stack.");
                Assert.That(server.GetInventory(id).CountOf(stack.ItemId), Is.Zero);

                client.CloseContainer(target);
                yield return WaitFor(() => client.PendingCommandRequestCount == 0, "The host did not close the visit.");
                Assert.That(server.TrySubmitContainerWithdraw(target, 0, stack, out _).Accepted, Is.True);
                client.TrySubmitContainerWithdraw(target, 0, stack, out _);
                yield return WaitFor(() => client.PendingCommandRequestCount == 0, "Closed request timed out.");
                Assert.That(client.LastCommandResult.Accepted, Is.False);
                Assert.That(mirror.GetSlot(0), Is.EqualTo(stack), "Closed clients must no longer receive crate updates.");
                mirror = null;
                client.TrySubmitUse(target, default, out _);
                yield return WaitFor(() => mirror != null && mirror.GetSlot(0).IsEmpty, "Reopening returned stale data.");

                var replacement = new Inventory(ItemRegistry.Default, 24, 0);
                replacement.SetSlot(0, stack);
                hostWorld.GetOrCreateContainerStore().Set(target, replacement);
                client.TrySubmitContainerWithdraw(target, 0, stack, out _);
                yield return WaitFor(() => closed == 1 && client.PendingCommandRequestCount == 0,
                    "Replacing a locker did not evict its old guest viewer.");
                Assert.That(replacement.GetSlot(0), Is.EqualTo(stack));
                Assert.That(server.GetInventory(id).CountOf(stack.ItemId), Is.Zero);
                head.transform.position = new Vector3(14.5f, 5, 14.5f);
                avatar.transform.position = head.transform.position - Vector3.up * 1.65f;
                yield return WaitFor(() => host.TryResolvePlayerHeadWorldPosition(id, out Vector3 at) &&
                    IsClose(at, head.transform.position), "The host never saw the guest move away.");
                mirror = null;
                client.TrySubmitUse(target, default, out _);
                yield return WaitFor(() => client.PendingCommandRequestCount == 0, "Out of reach interaction timed out.");
                Assert.That(client.LastCommandResult.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.OutOfReach));
                Assert.That(mirror, Is.Null);
            }
            finally { UnityEngine.Object.Destroy(head); }
        }

        [UnityTest]
        public IEnumerator NetworkedBackpackDropPickupAndLateJoinShareOneHostOwnedStack()
        {
            yield return LoadMultiplayerTestScene();
            var host = UnityEngine.Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var observer = CreateClientSession(host);
            var config = CreateTestNetworkConfig(NextPort());
            VoxelWorld hostTerrain = null;
            IMultiplayerWorldContext guestWorld = null, observerWorld = null;
            var support = new BlockPosition(6, 2, 7);
            MultiplayerSurvivalSync Prepare(BlockiverseNetworkSession session, string name)
            {
                var manager = CreateSurvivalWorldManager(name);
                if (session == host)
                {
                    hostTerrain = manager.World;
                    hostTerrain.SetBlock(support, BlockRegistry.WorkPlank);
                }
                else if (session == guest) guestWorld = manager;
                else observerWorld = manager;
                var chunkSync = ConfigureChunkSync(session, manager);
                var survival = ConfigureSurvivalSync(session, chunkSync, manager);
                session.Configure(config);
                return survival;
            }
            var server = Prepare(host, "Host inventory world");
            var player = Prepare(guest, "Guest inventory world");
            var late = Prepare(observer, "Late inventory world");
            Assert.That(host.StartHost(), Is.True);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => guest.NetworkManager.IsConnectedClient &&
                player.Diagnostics.ReceivedInventorySnapshotCount > 0 &&
                guest.GetComponent<MultiplayerChunkAuthoritySync>().HasHostGenerationSnapshotForSession,
                "Guest never received the survival handshake.");
            ulong guestId = guest.LocalClientId;
            var avatar = GetPlayerObject(guest.NetworkManager, guestId).GetComponent<BlockiverseNetworkAvatarRig>();
            var source = CreateTrackingSource("Drop tracking", new Vector3(6.5f, 4f, 6.5f), Quaternion.identity);
            try
            {
                avatar.transform.position = source.transform.position - Vector3.up * 1.65f;
                avatar.ConfigureTrackingSources(source.transform, source.transform, source.transform);
                yield return WaitFor(() => host.TryResolvePlayerHeadWorldPosition(guestId, out Vector3 head) &&
                    IsClose(head, source.transform.position), "No tracked head for the owner.");

                var stack = new ItemStack(ItemId.WorkPlank, 1, ItemId.ClayLump);
                Inventory inventory = server.GetInventory(guestId);
                Assert.That(inventory.GetSlot(0), Is.EqualTo(ItemRegistry.Default.CreateItemStack(ItemId.ReedwoodSpade)));
                Assert.That(inventory.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.Glowwick, 1)));
                // This scenario specifically exercises pickups with two free hands.
                inventory.ClearSlot(0);
                inventory.ClearSlot(1);
                inventory.SetSlot(12, stack);
                player.LocalInventory.SetSlot(12, new ItemStack(ItemId.Graystone, 7));
                player.SetSelectedHotbarSlot(3);
                SurvivalCommandResult stale = player.TrySubmitSwapSlots(12, 3, out bool sent);
                Assert.That(sent && player.IsAwaitingHost(stale.RequestId), Is.True);
                yield return WaitFor(() => !player.IsAwaitingHost(stale.RequestId) &&
                    player.LocalInventory.GetSlot(12).Equals(stack), "The host did not correct a stale backpack.");
                Assert.That(player.LastCommandResult.Accepted, Is.False);
                Assert.That(inventory.GetSlot(12), Is.EqualTo(stack));
                Assert.That(inventory.GetSlot(3).IsEmpty, Is.True);

                player.TrySubmitSwapSlots(12, 3, out sent);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.EquippedItem.Equals(stack), "The backpack swap was not mirrored with its contents.");
                Assert.That(inventory.GetSlot(12).IsEmpty, Is.True);
                player.LocalInventory.SetSlot(3, new ItemStack(ItemId.WorkPlank, 1));
                stale = player.TrySubmitDropOne(3, out sent);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => !player.IsAwaitingHost(stale.RequestId) &&
                    player.EquippedItem.Equals(stack), "A stale contents tag was not corrected.");
                Assert.That(server.GroundItems.Count, Is.Zero);
                Assert.That(inventory.GetSlot(3), Is.EqualTo(stack));
                player.TrySubmitDropOne(3, out sent);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => player.VisibleGroundItems.Count == 1 && player.EquippedItem.IsEmpty &&
                    server.GroundItems.Count == 1, "Host did not replicate the drop.");
                long id = player.VisibleGroundItems[0].Id;
                Assert.That(player.VisibleGroundItems[0].ItemId, Is.EqualTo(ItemId.WorkPlank.Value));
                Assert.That(inventory.CountOf(ItemId.WorkPlank), Is.Zero);
                Assert.That(observer.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(() => observer.NetworkManager.IsConnectedClient &&
                    late.Diagnostics.ReceivedInventorySnapshotCount > 0 &&
                    observer.GetComponent<MultiplayerChunkAuthoritySync>().HasHostGenerationSnapshotForSession,
                    "The late joiner did not synchronize the host world and inventory.");
                Assert.That(server.GroundItems.Count, Is.EqualTo(1), "The host discarded an uncollected drop.");
                yield return WaitFor(() => late.VisibleGroundItems.Count == 1 && late.VisibleGroundItems[0].Id == id,
                    "A late joiner did not see the drop.");

                var before = player.VisibleGroundItems[0].Position;
                Assert.That(before.y, Is.EqualTo(3 + GroundItemStore.CenterHeight).Within(.001f));
                Assert.That(late.VisibleGroundItems[0].Position, Is.EqualTo(before));
                hostTerrain.SetBlock(support, BlockRegistry.Air);
                yield return WaitFor(() => player.VisibleGroundItems.Count == 1 && late.VisibleGroundItems.Count == 1 &&
                    IsClose(player.VisibleGroundItems[0].Position, before - Vector3.up) &&
                    IsClose(late.VisibleGroundItems[0].Position, before - Vector3.up),
                    "Both clients should receive the new support height, including the late joiner.");
                Assert.That(server.GroundItems.Find(id).Stack, Is.EqualTo(stack));
                Assert.That(late.VisibleGroundItems[0].Id, Is.EqualTo(id));

                var receipts = new System.Collections.Generic.List<(SurvivalCommandResult result, BlockPosition location)>();
                player.CommandFeedback += (result, location) =>
                {
                    if (result.Accepted && result.CommandKind is SurvivalCommandKind.CollectItem or SurvivalCommandKind.PickupItem)
                        receipts.Add((result, location));
                };
                player.CollectNearbyDrops(source.transform.position, 1);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LastCommandResult.CommandKind == SurvivalCommandKind.CollectItem,
                    "The host did not acknowledge the collection request.");
                Assert.That(player.LastCommandResult.Accepted, Is.False, "A player took back their own drop without leaving.");
                Assert.That(server.GroundItems.Count, Is.EqualTo(1));

                player.TrySubmitPickup(id, out sent);
                Assert.That(sent, Is.True);
                player.TrySubmitPickup(id, out _);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.EquippedItem.Equals(stack) && server.GroundItems.Count == 0 &&
                    player.VisibleGroundItems.Count == 0 && late.VisibleGroundItems.Count == 0,
                    "The owner did not receive the tagged item or a stale copy remained.");
                Assert.That(inventory.CountOf(ItemId.WorkPlank), Is.EqualTo(1));
                Assert.That(player.LocalInventory.CountOf(ItemId.WorkPlank), Is.EqualTo(1));
                Assert.That(player.LocalInventory.CountOf(ItemId.Graystone), Is.Zero);
                Assert.That(late.LocalInventory.CountOf(ItemId.WorkPlank), Is.Zero);
                Assert.That(receipts, Has.Count.EqualTo(1), "Only the accepted deliberate pickup should produce feedback.");
                Assert.That(receipts[0].result.Item.Count, Is.EqualTo(stack.Count));

                player.SetSelectedHotbarSlot(1);
                Assert.That(player.EquippedItem.IsEmpty, Is.True);
                Vector3 position = source.transform.position;
                var nearby = server.GroundItems.Spawn(new ItemStack(ItemId.Graystone, 1),
                    position.x, position.y, position.z + .4f, 0);
                yield return WaitFor(() => player.VisibleGroundItems.Count == 1 &&
                    player.VisibleGroundItems[0].Id == nearby.Id, "The new stack was not mirrored.");
                Vector3 dropPoint = player.VisibleGroundItems[0].Position;
                player.CollectNearbyDrops(position, 2);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LocalInventory.CountOf(ItemId.Graystone) == 1, "Guest collection was not replicated.");
                Assert.That(receipts, Has.Count.EqualTo(2));
                Assert.That(receipts[1].result.CommandKind, Is.EqualTo(SurvivalCommandKind.CollectItem));
                Assert.That(receipts[1].result.Item.Count, Is.EqualTo(1));
                Assert.That(receipts[1].location, Is.EqualTo(new BlockPosition(Mathf.FloorToInt(dropPoint.x),
                    Mathf.FloorToInt(dropPoint.y), Mathf.FloorToInt(dropPoint.z))));
                Assert.That(inventory.GetSlot(1).IsEmpty && player.EquippedItem.IsEmpty, Is.True);
                Assert.That(player.SelectedHotbarSlotIndex, Is.EqualTo(1));
                Assert.That(server.GroundItems.Count, Is.Zero);

                // Slot 0 holds the tagged plank, 1 is the right hand's selected empty slot,
                // and automatic collection put the stone in 2.
                player.SetHandFocus(true);
                player.EquipHand(true, 2);
                yield return WaitFor(() => inventory.LeftSlot == 2 && inventory.RightSlot == 1,
                    "Host did not bind the guest's two hands independently.");
                var berries = server.GroundItems.Spawn(new ItemStack(ItemId.BerryCluster, 2),
                    position.x, position.y, position.z + .4f, 0);
                yield return WaitFor(() => player.VisibleGroundItems.Count == 1, "Missing berry pickup.");
                player.TrySubmitPickup(berries.Id, out sent);
                Assert.That(sent, Is.True);
                player.SetHandFocus(false);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LocalInventory.CountOf(ItemId.BerryCluster) == 2, "The guest never received the berries.");
                Assert.That(receipts, Has.Count.EqualTo(3));
                Assert.That(receipts[2].result.Item.Count, Is.EqualTo(2));
                Assert.That(inventory.GetSlot(3).ItemId, Is.EqualTo(ItemId.BerryCluster));
                Assert.That(inventory.GetSlot(2).ItemId, Is.EqualTo(ItemId.Graystone));
                Assert.That(inventory.LeftSlot, Is.EqualTo(2), "Grip stores the berries when already holding stone.");
                Assert.That(player.HandSlot(true), Is.EqualTo(2));
                Assert.That(player.FocusedSlot, Is.EqualTo(1), "Receipt of the grab cannot change pointer focus.");
                Assert.That(player.EquippedItem.IsEmpty, Is.True);
                Assert.That(inventory.RightSlot, Is.EqualTo(1));
                player.TrySubmitPickup(berries.Id, out sent);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0, "Stale grab was not answered.");
                Assert.That(player.LastCommandResult.Accepted, Is.False);
                Assert.That(player.HandSlot(true), Is.EqualTo(2));
                Assert.That(inventory.GetSlot(3).Count, Is.EqualTo(2));
                Assert.That(player.FocusedSlot, Is.EqualTo(1));

                var tool = server.GroundItems.Spawn(ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe),
                    position.x, position.y, position.z + .4f, 0);
                yield return WaitFor(() => player.VisibleGroundItems.Count == 1 &&
                    player.VisibleGroundItems[0].Id == tool.Id, "Missing tool pickup.");
                player.SetHandFocus(true);
                player.TrySubmitPickup(tool.Id, out sent);
                Assert.That(sent, Is.True);
                player.EquipHand(true, 0);
                player.SetHandFocus(false);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LocalInventory.CountOf(ItemId.FlintPickaxe) == 1 && inventory.LeftSlot == 0,
                    "The newer equip must win even when the pickup receipt arrives later.");
                Assert.That(player.HandSlot(true), Is.Zero);
                Assert.That(player.FocusedSlot, Is.EqualTo(1));
                Assert.That(inventory.RightSlot, Is.EqualTo(1));
                Assert.That(inventory.CountOf(ItemId.BerryCluster), Is.EqualTo(2));
                Assert.That(inventory.CountOf(ItemId.FlintPickaxe), Is.EqualTo(1));

                // Equip both hands and grab in the same frame. The command may reach the host
                // before the avatar's LateUpdate publishes its equipment. The left hand now
                // owns the empty cell. The right hand must keep its stone and store the log.
                var log = server.GroundItems.Spawn(new ItemStack(ItemId.BranchwoodLog, 1),
                    position.x, position.y, position.z + .4f, 0);
                yield return WaitFor(() => player.VisibleGroundItems.Count == 1 &&
                    player.VisibleGroundItems[0].Id == log.Id, "Missing log pickup.");
                player.EquipHand(false, 2);
                player.EquipHand(true, 1);
                player.TrySubmitPickup(log.Id, out sent);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LocalInventory.CountOf(ItemId.BranchwoodLog) == 1,
                    "The same-frame grab was not mirrored.");
                Assert.That(inventory.GetSlot(1).IsEmpty, Is.True, "The other hand's empty slot is reserved.");
                Assert.That(inventory.LeftSlot, Is.EqualTo(1));
                Assert.That(player.HandSlot(true), Is.EqualTo(1));
                Assert.That(player.HandSlot(false), Is.EqualTo(inventory.RightSlot));
                Assert.That(inventory.RightSlot, Is.EqualTo(2));
                Assert.That(player.EquippedItem.ItemId, Is.EqualTo(ItemId.Graystone));
                Assert.That(inventory.GetSlot(5).ItemId, Is.EqualTo(ItemId.BranchwoodLog));
                Assert.That(inventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(1));

                var fiber = server.GroundItems.Spawn(new ItemStack(ItemId.ReedFiber, 1),
                    position.x, position.y, position.z + .4f, 0);
                yield return WaitFor(() => player.VisibleGroundItems.Count == 1 &&
                    player.VisibleGroundItems[0].Id == fiber.Id, "Missing automatic collection item.");
                player.EquipHand(false, 1);
                player.EquipHand(true, 6);
                player.CollectNearbyDrops(position, 3);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LocalInventory.CountOf(ItemId.ReedFiber) == 1, "Automatic collection did not finish.");
                Assert.That(inventory.LeftSlot, Is.EqualTo(6));
                Assert.That(inventory.RightSlot, Is.EqualTo(1));
                Assert.That(inventory.GetSlot(6).IsEmpty && inventory.GetSlot(1).IsEmpty, Is.True);
                Assert.That(player.HandItem(true), Is.Null);
                Assert.That(player.HandItem(false), Is.Null);

                player.EquipHand(true, 2);
                player.TrySubmitSwapSlots(2, 5, out sent);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LocalInventory.GetSlot(5).ItemId == ItemId.Graystone,
                    "The same-frame swap was not mirrored.");
                Assert.That(inventory.LeftSlot, Is.EqualTo(5));
                Assert.That(player.HandSlot(true), Is.EqualTo(5));
                Assert.That(inventory.RightSlot, Is.EqualTo(1));
                Assert.That(player.FocusedSlot, Is.EqualTo(1));

                player.TrySubmitSwapSlots(2, 12, out sent);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LocalInventory.GetSlot(12).ItemId == ItemId.BranchwoodLog,
                    "The log was not moved into the backpack.");
                player.TrySubmitSwapSlots(12, 5, out sent, equipFromPack: true);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0, "Denied move went unanswered.");
                Assert.That(player.LastCommandResult.Accepted, Is.False, "The other hand owns slot 5.");
                Assert.That(inventory.GetSlot(12).ItemId, Is.EqualTo(ItemId.BranchwoodLog));
                Assert.That(inventory.GetSlot(5).ItemId, Is.EqualTo(ItemId.Graystone));
                player.TrySubmitSwapSlots(12, 2, out sent, equipFromPack: true);
                Assert.That(sent, Is.True);
                player.SetHandFocus(true);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LocalInventory.GetSlot(2).ItemId == ItemId.BranchwoodLog,
                    "The log was not moved from Pack to Belt.");
                Assert.That(inventory.RightSlot, Is.EqualTo(2));
                Assert.That(player.HandSlot(false), Is.EqualTo(2));
                Assert.That(player.FocusedSlot, Is.EqualTo(5));
                Assert.That(player.EquippedItem.ItemId, Is.EqualTo(ItemId.Graystone));
                Assert.That(inventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(1));

                var supply = server.GroundItems.Spawn(new ItemStack(ItemId.ResinKnot, 4),
                    position.x, position.y, position.z + .4f, 0);
                yield return WaitFor(() => player.VisibleGroundItems.Count == 1, "Missing quantity fixture.");
                player.EquipHand(true, 1);
                Assert.That(player.EquippedItem.IsEmpty, Is.True, "Empty Grip should equip the resin.");
                player.TrySubmitPickup(supply.Id, out sent);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.EquippedItem.ItemId == ItemId.ResinKnot, "Missing resin stack.");
                int slot = player.FocusedSlot;
                player.TrySubmitMove(slot, 43, 2, out sent);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LocalInventory.GetSlot(43).Count == 2, "Backpack split was not mirrored.");
                Assert.That(player.FocusedSlot, Is.EqualTo(slot));
                player.TrySubmitMove(43, slot, 2, out sent);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.EquippedItem.Count == 4, "Belt merge was not mirrored.");
                player.TrySubmitDrop(slot, 3, out sent);
                player.TrySubmitDrop(slot, 3, out _);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.VisibleGroundItems.Count == 1, "A quantity drop was not mirrored.");
                Assert.That(player.EquippedItem.Count, Is.EqualTo(1));
                Assert.That(server.GroundItems.Count, Is.EqualTo(1));
                Assert.That(server.GroundItems.Items[0].Stack.Count, Is.EqualTo(3));
                long token = player.VisibleGroundItems[0].Id;
                player.TrySubmitPickup(token, out _);
                player.TrySubmitPickup(token, out _);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LocalInventory.CountOf(ItemId.ResinKnot) == 4, "Quantity pickup was not conserved.");
                Assert.That(inventory.CountOf(ItemId.ResinKnot), Is.EqualTo(4));
                Assert.That(server.GroundItems.Count, Is.Zero);

                yield return CollectOnlyWhatFits(server, player, inventory, position);
                yield return CompareGroundSupportAcrossReload(server, player, late, hostTerrain,
                    guestWorld.World, observerWorld.World);
            }
            finally { UnityEngine.Object.Destroy(source); }
        }

        IEnumerator CollectOnlyWhatFits(MultiplayerSurvivalSync server, MultiplayerSurvivalSync player,
            Inventory inventory, Vector3 position)
        {
            var tool = ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe);
            for (int i = 0; i < inventory.SlotCount; ++i) inventory.SetSlot(i, tool);
            inventory.SetSlot(43, new ItemStack(ItemId.BerryCluster, 3));
            // A stale move is refused with the host's current contents.
            player.LocalInventory.SetSlot(20, new ItemStack(ItemId.Graystone, 9));
            player.TrySubmitSwapSlots(20, 21, out _);
            yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                player.LocalInventory.GetSlot(43).Count == 3 && player.LocalInventory.GetSlot(20).Equals(tool),
                "The full pack was not mirrored.");

            int warnings = 0;
            float now = 10;
            void Count(SurvivalCommandResult result, BlockPosition _)
            {
                if (!result.Accepted && result.CommandKind == SurvivalCommandKind.CollectItem) ++warnings;
            }
            IEnumerator Collect(int passes)
            {
                for (int i = 0; i < passes; ++i)
                {
                    player.CollectNearbyDrops(position, now += .2f);
                    yield return WaitFor(() => player.PendingCommandRequestCount == 0, "Collection went unanswered.");
                    yield return null;
                }
            }
            player.CommandFeedback += Count;
            try
            {
                var wood = server.GroundItems.Spawn(new ItemStack(ItemId.WorkPlank, 2),
                    position.x, position.y, position.z + .2f, 0);
                server.GroundItems.Spawn(new ItemStack(ItemId.BerryCluster, 2),
                    position.x, position.y, position.z + .6f, 0);
                yield return WaitFor(() => player.VisibleGroundItems.Count == 2, "Missing mixed drops.");
                yield return Collect(3);
                yield return WaitFor(() => player.LocalInventory.GetSlot(43).Count == 5 &&
                    player.VisibleGroundItems.Count == 1, "The guest's berries were blocked by wood that cannot fit.");
                Assert.That(inventory.GetSlot(43).Count, Is.EqualTo(5));
                Assert.That(server.GroundItems.Find(wood.Id).Stack, Is.EqualTo(wood.Stack));
                Assert.That(warnings, Is.EqualTo(1));
                yield return Collect(1);
                uint settled = player.LastCommandResult.RequestId;
                yield return Collect(6);
                Assert.That(player.LastCommandResult.RequestId, Is.EqualTo(settled),
                    "A full guest kept asking the host for the same stack.");
                Assert.That(warnings, Is.EqualTo(1));

                player.TrySubmitDropOne(20, out bool sent);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => player.PendingCommandRequestCount == 0 &&
                    player.LocalInventory.GetSlot(20).IsEmpty && player.VisibleGroundItems.Count == 2,
                    "The guest could not free a slot.");
                yield return Collect(3);
                yield return WaitFor(() => player.LocalInventory.CountOf(ItemId.WorkPlank) == 2 &&
                    player.VisibleGroundItems.Count == 1, "The wood was not retried after a slot opened.");
                Assert.That(inventory.CountOf(ItemId.WorkPlank), Is.EqualTo(2));
                Assert.That(server.GroundItems.Items[0].Stack, Is.EqualTo(tool), "The guest's own drop stays put.");
                Assert.That(inventory.CountOf(ItemId.BerryCluster), Is.EqualTo(5));

                // The host drops requests above 30 a second. Start with a clear window, so the
                // next two test the reply and not the limit.
                yield return new WaitForSecondsRealtime(1.1f);

                // The host can change the bag while either pickup is in flight.
                for (int trial = 0; trial < 2; ++trial)
                {
                    server.GroundItems.Clear();
                    yield return WaitFor(() => player.VisibleGroundItems.Count == 0, "Old drops remained.");
                    var resin = server.GroundItems.Spawn(new ItemStack(ItemId.ResinKnot, 1),
                        position.x, position.y, position.z + .4f, 0);
                    yield return WaitFor(() => player.VisibleGroundItems.Count == 1, "Missing resin.");
                    if (trial == 0) player.CollectNearbyDrops(position, now += .2f);
                    else player.TrySubmitPickup(resin.Id, out sent);
                    Assert.That(player.PendingCommandRequestCount, Is.EqualTo(1));
                    inventory.ClearSlot(30 + trial);
                    yield return WaitFor(() => player.PendingCommandRequestCount == 0, "Pickup went unanswered.", 4);
                    Assert.That(player.LastCommandResult.Accepted, Is.True, "Unrelated changes cannot refuse a pickup.");
                    yield return WaitFor(() => player.LocalInventory.CountOf(ItemId.ResinKnot) == trial + 1,
                        "The resin was not mirrored.");
                    Assert.That(inventory.CountOf(ItemId.ResinKnot), Is.EqualTo(trial + 1));
                    Assert.That(server.GroundItems.Count, Is.Zero);
                }
            }
            finally { player.CommandFeedback -= Count; }
            server.GroundItems.Clear();
            yield return WaitFor(() => player.VisibleGroundItems.Count == 0, "The last drop was not cleared.");
        }

        IEnumerator CompareGroundSupportAcrossReload(MultiplayerSurvivalSync server, MultiplayerSurvivalSync guest,
            MultiplayerSurvivalSync observer, VoxelWorld hostWorld, VoxelWorld guestWorld, VoxelWorld lateWorld)
        {
            var water = new BlockPosition(16, 2, 6);
            var bottom = new BlockPosition(16, 1, 6);
            var ledge = new BlockPosition(15, 3, 6);
            foreach (var world in new[] { hostWorld, guestWorld, lateWorld })
            {
                world.LoadFrontierColumn(1, 0);
                world.SetBlock(bottom, BlockRegistry.Graystone);
                world.SetBlock(water, BlockRegistry.Freshwater);
                world.SetBlock(ledge, BlockRegistry.WorkPlank);
            }
            GroundItemStore store = server.GroundItems;
            var resin = new ItemStack(ItemId.ResinKnot, 2);
            var tagged = new ItemStack(ItemId.WorkPlank, 1, ItemId.ClayLump);
            var first = store.Spawn(resin, 16.25f, 6.4f, 6.5f, 0);
            var merged = store.Spawn(resin.WithCount(1), 16.45f, 5.8f, 6.5f, 0);
            var land = store.Spawn(tagged, 15.75f, 6.1f, 6.5f, 0);
            Assert.That(merged.Id, Is.EqualTo(first.Id));
            Assert.That(merged.Stack.Count, Is.EqualTo(3));
            bool Matches(MultiplayerSurvivalSync peer, long token, float surface)
            {
                var view = peer.VisibleGroundItems;
                return view.Count == 2 && view[0].Id == token &&
                    IsClose(view[0].Position, new Vector3(16.25f, surface + GroundItemStore.CenterHeight, 6.5f)) &&
                    view[1].ItemId == tagged.ItemId.Value &&
                    IsClose(view[1].Position, new Vector3(15.75f, 4 + GroundItemStore.CenterHeight, 6.5f));
            }
            bool Both(long token, float surface) => Matches(guest, token, surface) && Matches(observer, token, surface);
            yield return WaitFor(() => Both(first.Id, 3), "Water and higher bank did not replicate together.");

            lateWorld.UnloadFrontierColumn(1, 0);
            Assert.That(observer.VisibleGroundItems.Count, Is.EqualTo(1));
            Assert.That(observer.VisibleGroundItems[0].Id, Is.EqualTo(land.Id));
            Assert.That(Matches(guest, first.Id, 3), Is.True);
            lateWorld.LoadFrontierColumn(1, 0);
            lateWorld.SetBlock(bottom, BlockRegistry.Graystone);
            lateWorld.SetBlock(water, BlockRegistry.Freshwater);
            Assert.That(Matches(observer, first.Id, 3), Is.True, "Adoption should reveal the retained snapshot.");

            var saves = new WorldSaveService();
            string path = CreateTempSavePath();
            saves.Save(new WorldSaveRequest(path, "Ground support", hostWorld)
            {
                GameMode = "creative",
                WorldPreset = Blockiverse.Core.WorldPresetIds.FlatBuilder,
                Extras = new WorldSaveExtras { GroundItems = server.ExportGroundItems() }
            });
            var loaded = saves.Load(path);
            Assert.That(loaded.Success, Is.True, loaded.Error);
            Assert.That(loaded.Data.GroundItems.Length, Is.EqualTo(2));
            Assert.That(loaded.Data.GroundItems[0].Y, Is.EqualTo(merged.Y));
            Assert.That(loaded.Data.GroundItems[1].Y, Is.EqualTo(land.Y));
            server.RestoreGroundItems(loaded.Data.GroundItems);
            long restored = store.Items[0].Id;
            Assert.That(restored, Is.Not.EqualTo(first.Id));
            Assert.That(store.Find(first.Id), Is.Null);
            Assert.That(store.Items[0].Stack, Is.EqualTo(merged.Stack));
            Assert.That(store.Items[1].Stack, Is.EqualTo(tagged));
            yield return WaitFor(() => Both(restored, 3), "Reload should replace both clients' pickup tokens.");

            foreach (var world in new[] { hostWorld, guestWorld, lateWorld })
                world.SetBlock(water, BlockRegistry.Air);
            yield return WaitFor(() => Both(restored, 2), "A drained column left the restored item in mid-air.");
            Assert.That(store.Find(restored).Stack, Is.EqualTo(merged.Stack));
        }
    }
}
