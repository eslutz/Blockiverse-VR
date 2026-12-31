using System.Collections;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Tests.Networking.EditMode
{
    public sealed class MultiplayerSurvivalSyncSerializationEditModeTests
    {
        [Test]
        public void LocalPinsSurviveReentryAndStayPrivateToTheirWorld()
        {
            var root = new GameObject("Pin profile");
            root.SetActive(false);
            try
            {
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, null);
                var first = System.Guid.NewGuid().ToString("N");
                var second = System.Guid.NewGuid().ToString("N");
                sync.RestoreWorldProfile(first);
                sync.RecipePin.Pin(ItemId.StorageCrate);
                sync.RecipePin.Pin(ItemId.BuildTable);
                sync.LeaveWorld();
                Assert.That(sync.RecipePin.HasPin, Is.False);
                sync.RestoreWorldProfile(second);
                Assert.That(sync.RecipePin.HasPin, Is.False);
                sync.RecipePin.Pin(ItemId.FiberCord);
                sync.RestoreWorldProfile(first);
                Assert.That(sync.RecipePin.Outputs, Is.EqualTo(new[] { ItemId.StorageCrate, ItemId.BuildTable }));
                sync.RecipePin.Unpin(ItemId.StorageCrate);
                sync.RestoreWorldProfile(second);
                Assert.That(sync.RecipePin.Outputs, Is.EqualTo(new[] { ItemId.FiberCord }));
                sync.RecipePin.Clear();
                sync.RestoreWorldProfile(first);
                Assert.That(sync.RecipePin.Outputs, Is.EqualTo(new[] { ItemId.BuildTable }));
                sync.RecipePin.Clear();
                sync.LeaveWorld();
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReorderedSnapshotsPreserveFreshHandChoicesAndAuthoritativeSwaps(bool left)
        {
            var root = new GameObject("Selection snapshot ordering");
            root.SetActive(false);
            try
            {
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, null);
                var receive = typeof(MultiplayerSurvivalSync).GetMethod("ApplyPlayerInventorySnapshot",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(receive, Is.Not.Null);
                var source = new Inventory();
                source.SetSlot(0, ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe));
                source.SetSlot(2, new ItemStack(ItemId.BerryCluster, 3));
                void Receive(ulong revision, ulong generation, int chosen, int other)
                {
                    var writer = new FastBufferWriter(8192, Allocator.Temp);
                    try
                    {
                        writer.WriteBytesSafe(System.Guid.ParseExact(sync.WorldProfileScope, "N").ToByteArray());
                        writer.WriteValueSafe(revision);
                        writer.WriteValueSafe(generation);
                        writer.WriteValueSafe(left ? chosen : other);
                        writer.WriteValueSafe(left ? other : chosen);
                        SurvivalSyncWireCodec.WriteInventorySnapshot(ref writer, source);
                        using var reader = new FastBufferReader(writer, Allocator.Temp);
                        receive.Invoke(sync, new object[] { reader });
                    }
                    finally { writer.Dispose(); }
                }

                Receive(1, 0, -1, 0);
                sync.SetHandFocus(!left);
                sync.EquipHand(left, 2);
                Receive(1, 0, -1, 0); // This snapshot was queued before the guest chose berries.
                Assert.That(sync.HandSlot(left), Is.EqualTo(2));
                Assert.That(sync.FocusedSlot, Is.Zero);
                source.SwapSlots(0, 1);
                source.SetSlot(2, new ItemStack(ItemId.BerryCluster, 2));
                Receive(2, 0, -1, 1);
                Assert.That(sync.HandSlot(left), Is.EqualTo(2));
                Assert.That(sync.FocusedSlot, Is.EqualTo(1));
                Assert.That(sync.LocalInventory.CountOf(ItemId.BerryCluster), Is.EqualTo(2));
                Receive(2, 1, 2, 1);
                source.SetSlot(2, new ItemStack(ItemId.BerryCluster, 3));
                Receive(2, 0, -1, 0); // An older selection at the same inventory revision.
                Receive(1, 1, 2, 0);  // An older inventory at the same selection generation.
                Receive(3, 1, 1, 1);  // Invalid dual ownership must reject the entire snapshot.
                Assert.That(sync.HandSlot(left), Is.EqualTo(2));
                Assert.That(sync.FocusedSlot, Is.EqualTo(1));
                Assert.That(sync.LocalInventory.CountOf(ItemId.BerryCluster), Is.EqualTo(2));

                sync.EquipHand(!left, 2); // Transfer berries away from their earlier hand.
                Receive(2, 1, 2, 1);
                Assert.That(sync.HandSlot(left), Is.EqualTo(-1));
                Assert.That(sync.FocusedSlot, Is.EqualTo(2));
                source.SetSlot(2, new ItemStack(ItemId.Graystone, 1));
                Receive(3, 1, -1, 1);
                Assert.That(sync.FocusedSlot, Is.EqualTo(1), "A pending choice cannot equip a replacement item.");
                Assert.That(sync.LocalInventory.CountOf(ItemId.BerryCluster), Is.Zero);
                sync.EquipHand(!left, 4);
                source.SetSlot(4, new ItemStack(ItemId.WorkPlank, 1));
                Receive(4, 2, -1, 1);
                Assert.That(sync.FocusedSlot, Is.EqualTo(4), "Keep a selected belt cell as a backpack transfer fills it.");
                Assert.That(sync.EquippedItem.ItemId, Is.EqualTo(ItemId.WorkPlank));

                Assert.That(sync.TryEquipPair(sync.LocalInventory.Revision, sync.HandSlot(true),
                    sync.HandSlot(false), 1, 2), Is.True);
                Receive(4, 2, -1, 4);
                Assert.That((sync.HandSlot(true), sync.HandSlot(false)), Is.EqualTo((1, 2)));
                source.SetSlot(left ? 1 : 2, new ItemStack(ItemId.BerryCluster, 1));
                Receive(5, 2, -1, 4);
                Assert.That(sync.HandSlot(left), Is.EqualTo(-1));
                Assert.That(sync.HandSlot(!left), Is.EqualTo(4), "A stale pair cannot replay only one hand.");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void HostRejectsOldSelectionsAndConflictingReplaysWithoutChangingTheBag()
        {
            var root = new GameObject("Host selection ordering");
            root.SetActive(false);
            try
            {
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, null);
                const ulong guest = 17;
                var bag = sync.GetInventory(guest);
                bag.SetSlot(2, new ItemStack(ItemId.BerryCluster, 3));
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var submit = typeof(MultiplayerSurvivalSync).GetMethod("TryAcceptEquipment", flags);
                var ready = typeof(MultiplayerSurvivalSync).GetField("inventoryReadyClients", flags);
                Assert.That(submit, Is.Not.Null);
                Assert.That(ready, Is.Not.Null);
                bool Accept(ulong generation, int left, int right) =>
                    (bool)submit.Invoke(sync, new object[] { guest, bag.Revision, generation, left, right });
                Assert.That(Accept(3, 2, 0), Is.False, "No equipment before an authorized inventory handshake.");
                ((System.Collections.Generic.HashSet<ulong>)ready.GetValue(sync)).Add(guest);
                Assert.That(Accept(3, 2, 0), Is.True);
                Assert.That(Accept(3, 2, 0), Is.True, "Tracking visibility can change without re-equipping.");
                Assert.That(Accept(2, 0, 2), Is.False);
                Assert.That(Accept(3, 0, 2), Is.False);
                Assert.That(Accept(4, 2, 2), Is.False);
                Assert.That(Accept(4, -2, 1), Is.False, "Legacy sentinels belong only to host snapshots.");
                Assert.That(Accept(4, bag.HotbarSlotCount, -1), Is.False);
                Assert.That((bool)submit.Invoke(sync, new object[] { guest, bag.Revision - 1, 4UL, 0, 2 }), Is.False,
                    "A newer selection alone cannot authorize an old inventory revision.");
                Assert.That(bag.LeftSlot, Is.EqualTo(2));
                Assert.That(bag.RightSlot, Is.Zero);
                Assert.That(bag.CountOf(ItemId.BerryCluster), Is.EqualTo(3));
                Assert.That(Accept(4, 0, 2), Is.True, "A denied attempt must not consume the generation.");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void AStackOnASeatIsReachableAboveButNotThroughTheSeat()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            world.SetBlock(new BlockPosition(4, 3, 5), BlockRegistry.Stool);
            var ground = new GroundItemStore();
            ground.RefreshSupport(world);
            var stack = ground.Spawn(new ItemStack(ItemId.ResinKnot, 1), 4.5f, 5, 5.5f, 1);
            var point = new Vector3(stack.X, stack.Y, stack.Z);
            var path = typeof(MultiplayerSurvivalSync).GetMethod("ClearVoxelPath",
                BindingFlags.Static | BindingFlags.NonPublic);
            bool Reach(float y) => (bool)path.Invoke(null,
                new object[] { world, new Vector3(point.x, y, point.z), point, null });

            Assert.That(Reach(4.7f), Is.True);
            Assert.That(Reach(3.1f), Is.False);
            world.SetBlock(new BlockPosition(4, 4, 5), BlockRegistry.Graystone);
            Assert.That(Reach(5.1f), Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LateConsumePreservesNewerHandsAndRejectsAnIdenticalReplacement(bool replace)
        {
            var root = new GameObject("Delayed consumption");
            root.SetActive(false);
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                manager.SetGameMode(WorldGameMode.Survival);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, manager);

                const ulong guest = 17;
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(MultiplayerSurvivalSync);
                var bag = sync.GetInventory(guest);
                var berries = new ItemStack(ItemId.BerryCluster, 3);
                bag.SetSlot(2, berries);
                var oldChoice = System.Activator.CreateInstance(type.GetNestedType("HandSelection", BindingFlags.NonPublic),
                    bag.Revision, 1UL, 2, 0);
                if (replace)
                {
                    bag.SetSlot(2, ItemStack.Empty);
                    bag.SetSlot(2, berries);
                }
                ((System.Collections.Generic.HashSet<ulong>)type.GetField("inventoryReadyClients", flags)
                    .GetValue(sync)).Add(guest);
                Assert.That(type.GetMethod("TryAcceptEquipment", flags).Invoke(sync,
                    new object[] { guest, bag.Revision, 2UL, 0, 2 }), Is.True);

                var result = (SurvivalCommandResult)type.GetMethod("ProcessHostUseConsumable", flags)
                    .Invoke(sync, new object[] { guest, 1U, 2, true, berries, oldChoice });
                Assert.That(result.Accepted, Is.EqualTo(!replace));
                if (replace) Assert.That(result.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.InvalidTransfer));
                Assert.That(bag.GetSlot(2).Count, Is.EqualTo(replace ? 3 : 2));
                Assert.That((bag.LeftSlot, bag.RightSlot), Is.EqualTo((0, 2)));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void NewWorldClearsTheCreativeStashInventoryCrateAndRecipePin()
        {
            var root = new GameObject("World inventory");
            root.SetActive(false);
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                manager.SetGameMode(WorldGameMode.Creative);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, manager);
                sync.LocalInventory.SetSlot(2, new ItemStack(ItemId.ReedFiber, 1));
                sync.SharedCrateInventory.SetSlot(1, new ItemStack(ItemId.WorkPlank, 5));
                sync.RecipePin.Pin(ItemId.FiberCord);
                sync.SetSelectedHotbarSlot(2);
                sync.AcceptWorldMode();
                Assert.That(sync.CurrentMode, Is.EqualTo(PlayerModeState.Creative));
                Assert.That(sync.BuildPersistedInventory().GetSlot(2).Count, Is.EqualTo(1));
                Assert.That(sync.RecipePin.HasPin, Is.True);

                sync.ResetForNewWorld();
                Assert.That(sync.CurrentMode, Is.EqualTo(PlayerModeState.Survival));
                Assert.That(sync.BuildPersistedInventory().GetSlot(2).IsEmpty, Is.True);
                Assert.That(sync.SelectedHotbarSlotIndex, Is.Zero);
                Assert.That(sync.SharedCrateInventory.GetSlot(1).IsEmpty, Is.True);
                Assert.That(sync.RecipePin.HasPin, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void RebindingLiveInventoryPreservesStacksAndRestoringFewerSlotsClearsTheTail()
        {
            var root = new GameObject("Rebind inventory");
            root.SetActive(false);
            try
            {
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, null);
                Inventory original = sync.LocalInventory;
                var tagged = new ItemStack(ItemId.WorkPlank, 2, ItemId.ClayLump);
                original.SetSlot(2, tagged);
                int changes = 0;
                sync.LocalInventoryChanged += () => changes++;
                sync.RestoreLocalInventory(original, 2);
                Assert.That(sync.EquippedItem, Is.EqualTo(tagged));
                Assert.That(sync.LocalInventory, Is.SameAs(original));
                Assert.That(changes, Is.EqualTo(1));

                var smaller = new Inventory(slotCount: 2, hotbarSlotCount: 2);
                smaller.SetSlot(0, new ItemStack(ItemId.FieldBandage, 1));
                sync.RestoreLocalInventory(smaller, 0);
                Assert.That(sync.EquippedItem, Is.EqualTo(smaller.GetSlot(0)));
                Assert.That(original.GetSlot(2).IsEmpty, Is.True);
                Assert.That(changes, Is.EqualTo(2));

                var tooLarge = new Inventory(slotCount: original.SlotCount + 1);
                tooLarge.SetSlot(original.SlotCount, tagged);
                Assert.Throws<System.InvalidOperationException>(() => sync.RestoreLocalInventory(tooLarge, 1));
                Assert.That(sync.EquippedItem, Is.EqualTo(smaller.GetSlot(0)));
                Assert.That(changes, Is.EqualTo(2));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [TestCase("valid")]
        [TestCase("unknown")]
        [TestCase("excess")]
        [TestCase("truncated")]
        [TestCase("bad-count")]
        public void SnapshotReplacesAllSlotsOnlyAfterCompleteValidation(string scenario)
        {
            var inventory = new Inventory(slotCount: 2, hotbarSlotCount: 1);
            var before = new ItemStack(ItemId.FieldBandage, 2);
            var after = new ItemStack(ItemId.WorkPlank, 2, ItemId.ClayLump);
            inventory.SetSlot(0, before);
            var writer = new FastBufferWriter(512, Allocator.Temp);
            try
            {
                writer.WriteValueSafe(2);
                writer.WriteValueSafe(1);
                SurvivalSyncWireCodec.WriteItemStack(ref writer, after);
                if (scenario == "truncated")
                    writer.WriteValueSafe(99);
                else if (scenario == "bad-count")
                {
                    writer.WriteValueSafe(string.Empty);
                    writer.WriteValueSafe(5);
                    writer.WriteValueSafe(0);
                    writer.WriteValueSafe(string.Empty);
                }
                else
                    SurvivalSyncWireCodec.WriteItemStack(ref writer, scenario switch
                    {
                        "unknown" => new ItemStack(new ItemId("unregistered"), 1),
                        "excess" => new ItemStack(ItemId.Graystone, 10000),
                        _ => ItemStack.Empty
                    });

                var reader = new FastBufferReader(writer, Allocator.Temp);
                try
                {
                    bool applied = SurvivalSyncWireCodec.ApplyInventorySnapshot(inventory, ref reader);
                    Assert.That(applied, Is.EqualTo(scenario == "valid"));
                    Assert.That(inventory.GetSlot(0), Is.EqualTo(scenario == "valid" ? after : before));
                    Assert.That(inventory.GetSlot(1).IsEmpty, Is.True);
                }
                finally { reader.Dispose(); }
            }
            finally { writer.Dispose(); }
        }

        static VoxelWorld PickupWorld(WorldGenerationSettings settings)
        {
            var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
            for (int z = 2; z <= 5; ++z)
                world.SetBlock(new BlockPosition(2, 0, z), BlockRegistry.WorkPlank, false);
            return world;
        }

        [Test]
        public void SwapDropAndRecollectUseTheSameHostInventoryAndRejectObstructedGrabs()
        {
            var root = new GameObject("Inventory and world");
            var camera = new GameObject("Pickup eye", typeof(Camera)) { tag = "MainCamera" };
            camera.transform.position = new Vector3(2.5f, 2.5f, 2.5f);
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(8, 6, 8, 2, 43, 1);
                var world = PickupWorld(settings);
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings, world,
                    CreativeWorldGenerationPreset.FlatCreative));
                manager.SetGameMode(WorldGameMode.Survival);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, manager);
                sync.ConfigureLocalTrackedHead(camera.transform);
                var item = ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe).WithDurability(17);
                Inventory inventory = sync.LocalInventory;
                inventory.SetSlot(0, new ItemStack(ItemId.ReedFiber, 4));
                sync.EquipHand(false, 0);
                Assert.That(sync.TrySubmitDrop(0, 5, out _).Accepted, Is.False);
                Assert.That(sync.TrySubmitDrop(0, 0, out _).Accepted, Is.False);
                Assert.That(sync.VisibleGroundItems, Is.Empty);
                Assert.That(sync.TrySubmitDrop(0, 3, out _).Accepted, Is.True);
                Assert.That(inventory.GetSlot(0).Count, Is.EqualTo(1));
                Assert.That(sync.HandSlot(false), Is.Zero);
                Assert.That(sync.ExportGroundItems()[0].Stack.Count, Is.EqualTo(3));
                var partial = sync.VisibleGroundItems[0].Id;
                Assert.That(sync.TrySubmitPickup(partial, out _).Accepted, Is.True);
                Assert.That(sync.TrySubmitPickup(partial, out _).Accepted, Is.False);
                Assert.That(inventory.CountOf(ItemId.ReedFiber), Is.EqualTo(4));
                Assert.That(sync.TrySubmitDrop(0, 4, out _).Accepted, Is.True);
                Assert.That(sync.HandSlot(false), Is.EqualTo(-1));
                Assert.That(sync.ExportGroundItems()[0].Stack.Count, Is.EqualTo(4));
                sync.RestoreGroundItems(null);
                inventory.SetSlot(12, item);
                Assert.That(sync.TrySubmitSwapSlots(12, -1, out _).Accepted, Is.False);
                Assert.That(sync.TrySubmitSwapSlots(12, 4, out _).Accepted, Is.True);
                var drop = sync.TrySubmitDropOne(4, out bool sent);
                Assert.That(drop.Accepted, Is.True, $"{drop.FailureReason} from {camera.transform.position}");
                Assert.That(sent, Is.False);
                Assert.That(inventory.GetSlot(4).IsEmpty, Is.True);
                Assert.That(sync.TrySubmitDropOne(4, out _).Accepted, Is.False);
                Assert.That(sync.VisibleGroundItems.Count, Is.EqualTo(1));
                long previous = sync.VisibleGroundItems[0].Id;
                var saved = sync.ExportGroundItems();
                Assert.That(saved, Has.Length.EqualTo(1));
                Assert.That(saved[0].LocalOwner, Is.True);
                Assert.That(saved[0].Stack.Durability, Is.EqualTo(17));
                Assert.That(sync.VisibleGroundItems[0].Position.y, Is.EqualTo(1 + GroundItemStore.CenterHeight));
                sync.RestoreGroundItems(null);
                Assert.That(sync.VisibleGroundItems, Is.Empty);
                sync.RestoreGroundItems(saved);
                sync.CollectNearbyDrops(camera.transform.position, 1f);
                Assert.That(sync.VisibleGroundItems.Count, Is.EqualTo(1), "Restoring a save cannot undo Drop 1.");
                long id = sync.VisibleGroundItems[0].Id;
                Assert.That(sync.VisibleGroundItems[0].Position.y, Is.EqualTo(1 + GroundItemStore.CenterHeight));
                Assert.That(id, Is.Not.EqualTo(previous));
                Assert.That(sync.TrySubmitPickup(previous, out _).Accepted, Is.False);
                Assert.That(sync.TrySubmitPickup(id, out _).Accepted, Is.True);
                Assert.That(sync.TrySubmitPickup(id, out _).Accepted, Is.False);
                Assert.That(sync.EquippedItem, Is.EqualTo(item));
                Assert.That(sync.LocalEquippedItemId, Is.EqualTo(item.ItemId.Value));
                Assert.That(sync.VisibleGroundItems, Is.Empty);

                var wall = new BlockPosition(2, 2, 3);
                world.SetBlock(wall, BlockRegistry.Graystone, false);
                var other = sync.GroundItems.Spawn(new ItemStack(ItemId.WorkPlank, 1), 2.5f, 2.5f, 4.5f, 0);
                Assert.That(sync.TrySubmitPickup(other.Id, out _).FailureReason, Is.EqualTo(SurvivalCommandFailureReason.OutOfReach));
                world.SetBlock(wall, BlockRegistry.ClearpaneGlass, false);
                Assert.That(sync.TrySubmitPickup(other.Id, out _).FailureReason, Is.EqualTo(SurvivalCommandFailureReason.OutOfReach));
                world.SetBlock(wall, BlockRegistry.MirrorPane, false);
                Assert.That(sync.TrySubmitPickup(other.Id, out _).FailureReason, Is.EqualTo(SurvivalCommandFailureReason.OutOfReach));
                world.SetBlock(wall, BlockRegistry.Air, false);
                int planks = inventory.CountOf(ItemId.WorkPlank);
                Assert.That(sync.TrySubmitPickup(other.Id, out _).Accepted, Is.True);
                Assert.That(inventory.CountOf(ItemId.WorkPlank), Is.EqualTo(planks + 1));
                Assert.That(sync.EquippedItem, Is.EqualTo(item));
                Assert.That(sync.LocalEquippedItemId, Is.EqualTo(item.ItemId.Value));
                saved[0].LocalOwner = false;
                saved[0].ProtectionTicks = 2;
                saved[0].RemainingTicks = 5;
                sync.RestoreGroundItems(saved);
                GroundItem reservation = sync.GroundItems.Items[0];
                Assert.That(sync.TrySubmitPickup(reservation.Id, out _).Accepted, Is.False);
                Assert.That(reservation.IsProtectedFrom("0", reservation.ProtectedUntilTick), Is.False);
                Assert.That(sync.GroundItems.RemoveExpired(reservation.DespawnTick - 1), Is.Zero);
                Assert.That(sync.GroundItems.RemoveExpired(reservation.DespawnTick), Is.EqualTo(1));
                Assert.That(sync.ExportGroundItems(), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(camera);
                var sun = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
                if (sun != null)
                    Object.DestroyImmediate(sun);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PickupBindsItsReceivingStackWithoutTouchingTheOtherHand(bool left)
        {
            var root = new GameObject("Pickup bindings");
            root.SetActive(false);
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(8, 6, 8, 2, 43, 1);
                var world = PickupWorld(settings);
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings, world,
                    CreativeWorldGenerationPreset.FlatCreative));
                manager.SetGameMode(WorldGameMode.Survival);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, manager);
                root.transform.position = new Vector3(2.5f, 2.5f, 2.5f);
                sync.ConfigureLocalTrackedHead(root.transform);
                var bag = sync.LocalInventory;
                var full = new ItemStack(ItemId.BerryCluster, ItemRegistry.Default.Get(ItemId.BerryCluster).MaxStackSize);
                bag.SetSlot(0, full);
                sync.SetHandFocus(left);
                sync.EquipHand(!left, 0);
                sync.EquipHand(left, 2);
                var pickup = sync.GroundItems.Spawn(new ItemStack(ItemId.BerryCluster, 1), 2.5f, 2.5f, 3f, 0);
                Assert.That(sync.TrySubmitPickup(pickup.Id, out bool sent).Accepted, Is.True);
                Assert.That(sent, Is.False);
                Assert.That(sync.TrySubmitPickup(pickup.Id, out _).Accepted, Is.False);
                Assert.That(sync.HandSlot(!left), Is.Zero);
                Assert.That(sync.FocusedSlot, Is.EqualTo(1));
                Assert.That(sync.EquippedItem.Count, Is.EqualTo(1));
                Assert.That(bag.GetSlot(0), Is.EqualTo(full));
                bag.ClearSlot(0);
                bag.ClearSlot(1);
                sync.GroundItems.Spawn(new ItemStack(ItemId.Graystone, 1), 2.5f, 2.5f, 3f, 0);
                sync.CollectNearbyDrops(root.transform.position, 1);
                Assert.That(bag.GetSlot(0).IsEmpty && bag.GetSlot(1).IsEmpty, Is.True);
                Assert.That(bag.GetSlot(2).ItemId, Is.EqualTo(ItemId.Graystone));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void FullPackCollectsWhatFitsAndRetriesOnlyWhenRoomOpens()
        {
            var root = new GameObject("Full pack world");
            var camera = new GameObject("Head", typeof(Camera)) { tag = "MainCamera" };
            var at = new Vector3(2.5f, 2.5f, 2.8f);
            camera.transform.position = at;
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(8, 6, 8, 2, 43, 1);
                var world = PickupWorld(settings);
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings, world,
                    CreativeWorldGenerationPreset.FlatCreative));
                manager.SetGameMode(WorldGameMode.Survival);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, manager);
                sync.ConfigureLocalTrackedHead(camera.transform);
                var bag = sync.LocalInventory;
                var tool = ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe).WithDurability(9);
                for (int i = 0; i < bag.SlotCount; ++i) bag.SetSlot(i, tool);
                bag.SetSlot(20, new ItemStack(ItemId.BerryCluster, 3));
                sync.SetSelectedHotbarSlot(0);
                int warnings = 0;
                sync.CommandFeedback += (result, _) =>
                {
                    if (!result.Accepted && result.CommandKind == SurvivalCommandKind.CollectItem) ++warnings;
                };
                float now = 1;
                // An unrelated local command marks the start of each pass, so the last
                // result shows whether collection contacted the authority at all.
                bool Attempts(int passes)
                {
                    Assert.That(sync.TrySubmitSwapSlots(30, 30, out _).Accepted, Is.False);
                    for (int i = 0; i < passes; ++i) sync.CollectNearbyDrops(at, now += .2f);
                    return sync.LastCommandResult.CommandKind == SurvivalCommandKind.CollectItem;
                }
                var wood = sync.GroundItems.Spawn(new ItemStack(ItemId.WorkPlank, 2), at.x, at.y, at.z + .2f, 0);
                sync.GroundItems.Spawn(new ItemStack(ItemId.BerryCluster, 2), at.x, at.y, at.z + .6f, 0);
                Assert.That(Attempts(2), Is.True);
                Assert.That(bag.GetSlot(20).Count, Is.EqualTo(5), "The nearer wood cannot hide berries that fit.");
                Assert.That(sync.GroundItems.Items[0].Stack, Is.EqualTo(wood.Stack));
                Assert.That(warnings, Is.EqualTo(1));

                Assert.That(Attempts(10), Is.False, "Receiving berries opened no room for wood.");
                bag.SetSlot(6, tool.WithDurability(8));
                Assert.That(Attempts(10), Is.False, "Tool wear opened no room either.");
                sync.GroundItems.Spawn(new ItemStack(ItemId.Graystone, 1), at.x, at.y, at.z + .4f, 0);
                Assert.That(Attempts(1), Is.True, "Every new stack gets its own check.");
                Assert.That(Attempts(10), Is.False);
                Assert.That(warnings, Is.EqualTo(1), "One warning covers the same full pack.");

                // Overflow uses the only free belt cell without putting wood in the hand.
                sync.SetSelectedHotbarSlot(7);
                bag.ClearSlot(7);
                Assert.That(Attempts(4), Is.True);
                Assert.That(bag.GetSlot(7), Is.EqualTo(wood.Stack));
                Assert.That(sync.FocusedSlot, Is.EqualTo(-1));
                Assert.That(sync.EquippedItem.IsEmpty, Is.True);
                Assert.That(sync.GroundItems.Count, Is.EqualTo(1));
                Assert.That(warnings, Is.EqualTo(2));
                Assert.That(Attempts(10), Is.False);
                sync.SetSelectedHotbarSlot(0);
                Assert.That(Attempts(4), Is.False, "Selecting a different hand cell opens no capacity.");
                Assert.That(warnings, Is.EqualTo(2));
                Assert.That(sync.GroundItems.Count, Is.EqualTo(1));

                // A replaced drop has a new id, so an old refusal never applies to it.
                sync.GroundItems.Clear();
                Assert.That(Attempts(3), Is.False);
                sync.GroundItems.Spawn(new ItemStack(ItemId.Graystone, 1), at.x, at.y, at.z + .4f, 0);
                Assert.That(Attempts(1), Is.True);
                Assert.That(sync.GroundItems.Count, Is.EqualTo(1));
                bag.ClearSlot(8);
                Assert.That(Attempts(2), Is.True);
                Assert.That(sync.GroundItems.Count, Is.Zero);
                Assert.That(bag.CountOf(ItemId.Graystone), Is.EqualTo(1));
                Assert.That(bag.CountOf(ItemId.WorkPlank), Is.EqualTo(2));
                Assert.That(bag.CountOf(ItemId.BerryCluster), Is.EqualTo(5));

                // A changed stack in the selected cell can create merge capacity.
                sync.SetSelectedHotbarSlot(9);
                sync.GroundItems.Spawn(new ItemStack(ItemId.ResinKnot, 2), at.x, at.y, at.z + .4f, 0);
                Assert.That(Attempts(2), Is.True);
                Assert.That(Attempts(5), Is.False);
                Assert.That(sync.GroundItems.Count, Is.EqualTo(1));
                bag.SetSlot(9, new ItemStack(ItemId.ResinKnot, 1));
                Assert.That(Attempts(2), Is.True);
                Assert.That(bag.GetSlot(9).Count, Is.EqualTo(3));
                Assert.That(sync.GroundItems.Count, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(camera);
                var sun = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
                if (sun != null) Object.DestroyImmediate(sun);
            }
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void PickupUsesLastEmptyHandCellWithoutDisplacingEquipment(bool left, bool grip)
        {
            var root = new GameObject("Last belt cell");
            root.SetActive(false);
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(8, 6, 8, 2, 43, 1);
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                    PickupWorld(settings), CreativeWorldGenerationPreset.FlatCreative));
                manager.SetGameMode(WorldGameMode.Survival);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, manager);
                var head = root.transform;
                head.position = new Vector3(2.5f, 2.5f, 2.8f);
                sync.ConfigureLocalTrackedHead(head);
                var bag = sync.LocalInventory;
                var tool = ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe).WithDurability(9);
                for (int i = 0; i < bag.SlotCount; ++i) bag.SetSlot(i, tool);
                bag.ClearSlot(1);
                var stack = new ItemStack(ItemId.WorkPlank, 2);
                sync.SetHandFocus(left);
                sync.EquipHand(left, 0);
                sync.EquipHand(!left, 1);
                var drop = sync.GroundItems.Spawn(stack, 2.5f, 2.5f, 3f, 0);
                if (grip) Assert.That(sync.TrySubmitPickup(drop.Id, out _, left).Accepted, Is.True);
                else sync.CollectNearbyDrops(head.position, 1f);
                Assert.That(sync.GroundItems.Count, Is.Zero);
                Assert.That(bag.GetSlot(1), Is.EqualTo(stack));
                Assert.That(bag.CountOf(stack.ItemId), Is.EqualTo(2));
                Assert.That(sync.HandSlot(left), Is.Zero);
                Assert.That(sync.EquippedItem, Is.EqualTo(tool));
                Assert.That(sync.HandSlot(!left), Is.EqualTo(-1));
                Assert.That(sync.HandItem(!left), Is.Null);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void NearbyDropsSeparateAndWalkOverKeepsTheOccupiedHand(bool left)
        {
            var root = new GameObject("Drop pile");
            root.SetActive(false);
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(8, 6, 8, 2, 43, 1);
                var world = PickupWorld(settings);
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings, world,
                    CreativeWorldGenerationPreset.FlatCreative));
                manager.SetGameMode(WorldGameMode.Survival);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, manager);
                var head = root.transform;
                head.position = new Vector3(2.5f, 2.5f, 2.9f);
                sync.ConfigureLocalTrackedHead(head);
                var bag = sync.LocalInventory;
                bag.Clear();
                bag.SetSlot(0, new ItemStack(ItemId.WorkPlank, 1));
                bag.SetSlot(1, new ItemStack(ItemId.Graystone, 1));
                bag.SetSlot(2, new ItemStack(ItemId.ReedFiber, 1));
                sync.SetHandFocus(left);
                sync.EquipHand(left, 0);
                Assert.That(sync.TrySubmitDropOne(1, out _).Accepted, Is.True);
                Assert.That(sync.TrySubmitDropOne(2, out _).Accepted, Is.True);
                var first = sync.VisibleGroundItems[0];
                var second = sync.VisibleGroundItems[1];
                Assert.That(Vector3.Distance(first.Position, second.Position), Is.GreaterThan(.25f));
                sync.CollectNearbyDrops(head.position, 1f);
                Assert.That(sync.GroundItems.Count, Is.EqualTo(2));
                head.position = new Vector3(first.Position.x, 2.5f, first.Position.z);
                typeof(MultiplayerSurvivalSync).GetMethod("RefreshGroundItems", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(sync, null);
                sync.CollectNearbyDrops(head.position, 2f);
                Assert.That(sync.GroundItems.Find(first.Id), Is.Null);
                Assert.That(sync.TrySubmitPickup(second.Id, out _, left).Accepted, Is.True);
                Assert.That(sync.HandSlot(left), Is.Zero);
                Assert.That(sync.EquippedItem.ItemId, Is.EqualTo(ItemId.WorkPlank));
                Assert.That(sync.GroundItems.Count, Is.Zero);
                Assert.That(bag.CountOf(ItemId.Graystone), Is.EqualTo(1));
                Assert.That(bag.CountOf(ItemId.ReedFiber), Is.EqualTo(1));

                world.SetBlock(new BlockPosition(3, 0, 3), BlockRegistry.Graystone);
                var surface = new BlockPosition(3, 3, 3);
                var support = new BlockPosition(3, 2, 3);
                world.SetBlock(support, BlockRegistry.MeadowTurf);
                world.SetBlock(surface, BlockRegistry.SurfacePebbles);
                world.SetBlock(support, BlockRegistry.Air);
                Assert.That(world.GetBlock(surface), Is.EqualTo(BlockRegistry.Air));
                Assert.That(world.GetBlock(new BlockPosition(3, 1, 3)), Is.EqualTo(BlockRegistry.SurfacePebbles));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void CollectionPreservesTheHandAndWaitsForMovementOrInventoryChanges()
        {
            var root = new GameObject("Collection world");
            var camera = new GameObject("Head", typeof(Camera)) { tag = "MainCamera" };
            // Keep the far stack in cell 4 beyond the obstructing wall at 3.
            // Placing it in cell 3 would instead lift the stack onto the wall.
            var at = new Vector3(2.5f, 2.5f, 2.8f);
            camera.transform.position = at;
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(8, 6, 8, 2, 43, 1);
                var world = PickupWorld(settings);
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings, world,
                    CreativeWorldGenerationPreset.FlatCreative));
                manager.SetGameMode(WorldGameMode.Survival);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, manager);
                sync.ConfigureLocalTrackedHead(camera.transform);
                var bag = sync.LocalInventory;
                bag.Clear();
                sync.SetSelectedHotbarSlot(0);
                var tool = ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe).WithDurability(9);
                var stack = new ItemStack(ItemId.WorkPlank, 1);
                sync.GroundItems.Spawn(tool, at.x, at.y, at.z + .5f, 0);
                sync.CollectNearbyDrops(at, 1);
                Assert.That(sync.EquippedItem.IsEmpty, Is.True);
                Assert.That(bag.GetSlot(1), Is.EqualTo(tool));
                sync.SetSelectedHotbarSlot(1);
                sync.GroundItems.Spawn(stack, at.x, at.y, at.z + .45f, 0);
                sync.CollectNearbyDrops(at, 2);
                Assert.That(sync.EquippedItem, Is.EqualTo(tool));
                Assert.That(sync.TrySubmitDropOne(0, out _).Accepted, Is.True);
                sync.CollectNearbyDrops(at, 3);
                sync.CollectNearbyDrops(at, 50);
                Assert.That(sync.GroundItems.Count, Is.EqualTo(1), "Own drops have no timer.");
                camera.transform.position += Vector3.right * 2f;
                typeof(MultiplayerSurvivalSync).GetMethod("RefreshGroundItems", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(sync, null);
                camera.transform.position = at;
                sync.CollectNearbyDrops(at, 51);
                Assert.That(sync.GroundItems.Count, Is.Zero);
                Assert.That(bag.CountOf(stack.ItemId), Is.EqualTo(1));

                int refusals = 0;
                sync.CommandFeedback += (result, _) => { if (!result.Accepted) ++refusals; };
                var wall = new BlockPosition(2, 2, 3);
                world.SetBlock(wall, BlockRegistry.Graystone, false);
                sync.GroundItems.Spawn(stack, at.x, at.y, at.z + 1.3f, 0);
                sync.CollectNearbyDrops(at, 52);
                world.SetBlock(wall, BlockRegistry.Air, false);
                sync.CollectNearbyDrops(at, 55);
                Assert.That(sync.GroundItems.Count, Is.EqualTo(1), "A failed path is not retried on a timer.");
                camera.transform.position = at + Vector3.right * .2f;
                sync.CollectNearbyDrops(camera.transform.position, 56);
                Assert.That(sync.GroundItems.Count, Is.Zero);
                Assert.That(refusals, Is.Zero);

                // A previous denial must not hide a new reachable position.
                camera.transform.position = at;
                world.SetBlock(wall, BlockRegistry.Graystone, false);
                var ledge = new BlockPosition(2, 1, 4);
                world.SetBlock(ledge, BlockRegistry.WorkPlank, false);
                sync.GroundItems.Spawn(stack, at.x, at.y, at.z + 1.3f, 0);
                sync.CollectNearbyDrops(at, 56.2f);
                Assert.That(sync.GroundItems.Count, Is.EqualTo(1));
                world.SetBlock(ledge, BlockRegistry.Air, false);
                world.SetBlock(wall, BlockRegistry.Air, false);
                sync.CollectNearbyDrops(at, 56.5f);
                Assert.That(sync.GroundItems.Count, Is.Zero, "Retry after support changes with no head movement.");

                // A full bag still refuses once, even when both hands are free.
                for (int i = 0; i < bag.SlotCount; ++i) bag.SetSlot(i, tool);
                bag.RestoreHands(-1, -1);
                sync.GroundItems.Spawn(stack, at.x, at.y, at.z, 0);
                sync.CollectNearbyDrops(camera.transform.position, 57);
                sync.CollectNearbyDrops(camera.transform.position, 75);
                Assert.That(refusals, Is.EqualTo(1));
                Assert.That(sync.GroundItems.Count, Is.EqualTo(1));
                Assert.That(sync.EquippedItem.IsEmpty, Is.True);
                bag.ClearSlot(43);
                sync.CollectNearbyDrops(camera.transform.position, 76);
                Assert.That(bag.GetSlot(43), Is.EqualTo(stack));
                Assert.That(sync.GroundItems.Count, Is.Zero);
                Assert.That(sync.EquippedItem.IsEmpty, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(camera);
                var sun = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
                if (sun != null) Object.DestroyImmediate(sun);
            }
        }

        [Test]
        public void BoundedNetworkStringReadsValidNgoString()
        {
            var writer = new FastBufferWriter(64, Allocator.Temp);
            try
            {
                writer.WriteValueSafe("clay_lump");
                var reader = new FastBufferReader(writer, Allocator.Temp);
                try
                {
                    bool read = SurvivalSyncWireCodec.TryReadBoundedNetworkString(
                        ref reader,
                        maxChars: 32,
                        out string value);

                    Assert.That(read, Is.True);
                    Assert.That(value, Is.EqualTo("clay_lump"));
                }
                finally
                {
                    reader.Dispose();
                }
            }
            finally
            {
                writer.Dispose();
            }
        }

        [Test]
        public void BoundedNetworkStringRejectsOversizedLengthBeforeAllocatingString()
        {
            var writer = new FastBufferWriter(sizeof(int), Allocator.Temp);
            try
            {
                writer.WriteValueSafe(4096);
                var reader = new FastBufferReader(writer, Allocator.Temp);
                try
                {
                    bool read = SurvivalSyncWireCodec.TryReadBoundedNetworkString(
                        ref reader,
                        maxChars: 64,
                        out string value);

                    Assert.That(read, Is.False);
                    Assert.That(value, Is.Empty);
                    Assert.That(reader.Position, Is.EqualTo(reader.Length));
                }
                finally
                {
                    reader.Dispose();
                }
            }
            finally
            {
                writer.Dispose();
            }
        }

        [Test]
        public void CommandResultRoundTripsThroughWireCodec()
        {
            SurvivalCommandResult original = SurvivalCommandResult.Reject(
                SurvivalCommandKind.HarvestResource,
                SurvivalCommandFailureReason.HarvestRejected,
                requestId: 42,
                item: new ItemStack(new ItemId("clay_lump"), 3).WithDurability(7),
                harvestFailureReason: BlockHarvestFailureReason.InventoryFull);

            var writer = new FastBufferWriter(128, Allocator.Temp);
            try
            {
                SurvivalSyncWireCodec.WriteCommandResult(ref writer, original);
                var reader = new FastBufferReader(writer, Allocator.Temp);
                try
                {
                    SurvivalCommandResult decoded = SurvivalSyncWireCodec.ReadCommandResult(ref reader);

                    Assert.That(decoded.Accepted, Is.EqualTo(original.Accepted));
                    Assert.That(decoded.CommandKind, Is.EqualTo(original.CommandKind));
                    Assert.That(decoded.FailureReason, Is.EqualTo(original.FailureReason));
                    Assert.That(decoded.RequestId, Is.EqualTo(original.RequestId));
                    Assert.That(decoded.Item, Is.EqualTo(original.Item));
                    Assert.That(decoded.HarvestFailureReason, Is.EqualTo(original.HarvestFailureReason));
                }
                finally
                {
                    reader.Dispose();
                }
            }
            finally
            {
                writer.Dispose();
            }
        }

        [Test]
        public void HostDuplicateRequestWindowRejectsReplayWithoutFeedback()
        {
            var syncObject = new GameObject("Duplicate Request Survival Sync");
            syncObject.SetActive(false);

            try
            {
                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                MethodInfo rejectDuplicate = typeof(MultiplayerSurvivalSync).GetMethod(
                    "TryRejectDuplicate",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(rejectDuplicate, Is.Not.Null, "The host duplicate guard should remain present.");

                int feedbackCount = 0;
                sync.CommandFeedback += (_, _) => feedbackCount++;

                object[] firstArgs = { 42ul, 101u, SurvivalCommandKind.PlaceBlock, false, null };
                Assert.That(rejectDuplicate.Invoke(sync, firstArgs), Is.False);

                object[] replayArgs = { 42ul, 101u, SurvivalCommandKind.PlaceBlock, false, null };
                Assert.That(rejectDuplicate.Invoke(sync, replayArgs), Is.True);
                var replayResult = (SurvivalCommandResult)replayArgs[4];

                Assert.That(replayResult.IsDuplicate, Is.True);
                Assert.That(replayResult.CommandKind, Is.EqualTo(SurvivalCommandKind.PlaceBlock));
                Assert.That(replayResult.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.DuplicateRequest));
                Assert.That(replayResult.RequestId, Is.EqualTo(101u));
                Assert.That(feedbackCount, Is.EqualTo(0), "Duplicate replays should not raise local command feedback.");

                object[] zeroArgs = { 42ul, 0u, SurvivalCommandKind.PlaceBlock, false, null };
                Assert.That(rejectDuplicate.Invoke(sync, zeroArgs), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
            }
        }

        [Test]
        public void ClearSessionStateDropsReconnectIdentityAndStashes()
        {
            var syncObject = new GameObject("Reconnect State Survival Sync");
            syncObject.SetActive(false);

            try
            {
                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, null);

                IDictionary identityByClient = (IDictionary)typeof(MultiplayerSurvivalSync)
                    .GetField("playerIdentityKeysByClientId", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(sync);
                IDictionary stashes = (IDictionary)typeof(MultiplayerSurvivalSync)
                    .GetField("stashedInventoriesByIdentityKey", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(sync);
                identityByClient.Add(42ul, "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa_bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");
                stashes.Add("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa_bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", new Inventory(ItemRegistry.CreateDefault()));

                MethodInfo clearSessionState = typeof(MultiplayerSurvivalSync).GetMethod(
                    "ClearSessionState",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                clearSessionState.Invoke(sync, null);

                Assert.That(identityByClient.Count, Is.EqualTo(0));
                Assert.That(stashes.Count, Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
            }
        }

        [Test]
        public void UntouchedStarterKitsNeverEvictAnOfflinePlayersInventory()
        {
            var root = new GameObject("Visitor churn");
            root.SetActive(false);
            try
            {
                var settings = new WorldGenerationSettings(width: 6, height: 4, depth: 6,
                    chunkSize: 2, seed: 47, groundHeight: 1);
                var manager = root.AddComponent<CreativeWorldManager>();
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                    new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed),
                    CreativeWorldGenerationPreset.FlatCreative));
                manager.SetGameMode(WorldGameMode.Survival);
                var world = manager.World;
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, manager);
                MethodInfo stash = typeof(MultiplayerSurvivalSync).GetMethod(
                    "StashInventory", BindingFlags.Instance | BindingFlags.NonPublic);
                void Leave(string identity, Inventory bag) => stash.Invoke(sync, new object[] { identity, bag });
                Inventory Visitor(string identity)
                {
                    var bag = new Inventory(ItemRegistry.Default);
                    Assert.That(MultiplayerSurvivalSync.GrantStarterKit(world, bag, identity), Is.True, identity);
                    return bag;
                }

                var regular = new Inventory(ItemRegistry.Default);
                regular.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 7));
                Leave("regular", regular);
                for (int i = 0; i <= MultiplayerSurvivalSync.DefaultMaxStashedPlayers; i++)
                    Leave("visitor" + i, Visitor("visitor" + i));
                Assert.That(sync.StashedPlayerCount, Is.EqualTo(1));
                Assert.That(sync.BuildPersistedPlayerInventories()[0].PlayerId, Is.EqualTo("regular"));
                Assert.That(world.StarterRecipients, Is.Empty);

                // A returning visitor gets the kit again. Using any of it makes the bag worth keeping.
                var used = Visitor("visitor0");
                used.SetSlot(1, ItemStack.Empty);
                Leave("visitor0", used);
                Assert.That(sync.StashedPlayerCount, Is.EqualTo(2));
                Assert.That(world.HasStarterRecipient("visitor0"), Is.True);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void PlayerIdentityKeyRequiresValidGuidAndSecret()
        {
            MethodInfo buildIdentity = typeof(MultiplayerSurvivalSync).GetMethod(
                "TryBuildPlayerIdentityKey",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(buildIdentity, Is.Not.Null);

            object[] validArgs =
            {
                "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                string.Empty
            };
            Assert.That(buildIdentity.Invoke(null, validArgs), Is.True);
            string key = (string)validArgs[2];
            Assert.That(key, Does.StartWith("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa_h1_"));
            Assert.That(key, Does.Not.Contain((string)validArgs[1]));
            Assert.That(key.Length, Is.LessThanOrEqualTo(93));
            Assert.That(buildIdentity.Invoke(null, validArgs), Is.True);
            Assert.That(validArgs[2], Is.EqualTo(key));
            validArgs[1] = "cccccccccccccccccccccccccccccccc";
            Assert.That(buildIdentity.Invoke(null, validArgs), Is.True);
            Assert.That(validArgs[2], Is.Not.EqualTo(key));
            validArgs[1] = "00000000000000000000000000000000";
            Assert.That(buildIdentity.Invoke(null, validArgs), Is.False);

            object[] missingSecret =
            {
                "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                string.Empty,
                "unchanged"
            };
            Assert.That(buildIdentity.Invoke(null, missingSecret), Is.False);
            Assert.That(missingSecret[2], Is.EqualTo(string.Empty));

            object[] malformedGuid =
            {
                "client_guid",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                "unchanged"
            };
            Assert.That(buildIdentity.Invoke(null, malformedGuid), Is.False);
            Assert.That(malformedGuid[2], Is.EqualTo(string.Empty));
        }

        [Test]
        public void PlayerIdentityGuardRejectsDuplicateActiveClientClaims()
        {
            var syncObject = new GameObject("Reconnect Duplicate Survival Sync");
            syncObject.SetActive(false);

            try
            {
                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, null);

                const string identityKey = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa_bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
                IDictionary identityByClient = (IDictionary)typeof(MultiplayerSurvivalSync)
                    .GetField("playerIdentityKeysByClientId", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(sync);
                identityByClient.Add(42ul, identityKey);

                MethodInfo isDuplicateIdentity = typeof(MultiplayerSurvivalSync).GetMethod(
                    "IsPlayerIdentityBoundToDifferentClient",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(isDuplicateIdentity.Invoke(sync, new object[] { 42ul, identityKey }), Is.False);
                Assert.That(isDuplicateIdentity.Invoke(sync, new object[] { 43ul, identityKey }), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
            }
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(Inventory.MaxSlotCount + 1, 0)]
        [TestCase(Inventory.DefaultSlotCount, 0)]
        public void ContainerSnapshotsRejectInvalidShapeOrIncompleteData(int size, int hotbar)
        {
            var writer = new FastBufferWriter(128, Allocator.Temp);
            try
            {
                writer.WriteValueSafe(size);
                writer.WriteValueSafe(hotbar);
                SurvivalSyncWireCodec.WriteItemStack(ref writer, new ItemStack(ItemId.WorkPlank, 2));
                var reader = new FastBufferReader(writer, Allocator.Temp);
                try
                {
                    Assert.That(SurvivalSyncWireCodec.TryReadContainer(ref reader, ItemRegistry.Default, out Inventory items), Is.False);
                    Assert.That(items, Is.Null);
                }
                finally { reader.Dispose(); }
            }
            finally { writer.Dispose(); }
        }

        [Test]
        public void UseOnPlacedContainerRaisesOpenEventWithoutPlacingHeldItem()
        {
            var worldObject = new GameObject("Container World Manager");
            var syncObject = new GameObject("Container Survival Sync");
            var target = new BlockPosition(2, 1, 2);
            var placement = new BlockPosition(2, 2, 2);

            try
            {
                CreativeWorldManager worldManager = worldObject.AddComponent<CreativeWorldManager>();
                BlockRegistry registry = BlockRegistry.CreateDefault();
                var settings = new WorldGenerationSettings(
                    width: 6,
                    height: 4,
                    depth: 6,
                    chunkSize: 2,
                    seed: 47,
                    groundHeight: 1);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                world.SetBlock(target, BlockRegistry.StorageCrate, trackChange: false);
                worldManager.InitializeGeneratedWorld(new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
                worldManager.SetGameMode(WorldGameMode.Survival);

                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, worldManager);
                syncObject.transform.position = new Vector3(2.5f, 2.5f, 1.5f);
                sync.ConfigureLocalTrackedHead(syncObject.transform);
                sync.LocalInventory.SetSlot(0, new ItemStack(ItemId.StorageCrate, 1));

                bool opened = false;
                BlockPosition openedPosition = default;
                Inventory openedInventory = null;
                sync.ContainerOpenRequested += (position, inventory) =>
                {
                    opened = true;
                    openedPosition = position;
                    openedInventory = inventory;
                };

                SurvivalCommandResult result = sync.TrySubmitUse(target, placement, out bool requestSentToHost);

                Assert.That(result.Accepted, Is.True, result.FailureReason.ToString());
                Assert.That(result.CommandKind, Is.EqualTo(SurvivalCommandKind.ContainerOpen));
                Assert.That(requestSentToHost, Is.False);
                Assert.That(opened, Is.True);
                Assert.That(openedPosition, Is.EqualTo(target));
                Assert.That(openedInventory, Is.Not.Null);
                Assert.That(openedInventory.SlotCount, Is.EqualTo(ContainerInventoryStore.DefaultContainerSlotCount));
                Assert.That(worldManager.ContainerStore.Contains(target), Is.True);
                Assert.That(world.GetBlock(placement), Is.EqualTo(BlockRegistry.Air),
                    "Opening a placed container must not fall through to placing the held block.");
                Assert.That(sync.LocalInventory.CountOf(ItemId.StorageCrate), Is.EqualTo(1),
                    "Opening a placed container must not consume the held block.");

                for (int index = 0; index < openedInventory.SlotCount; index++)
                    openedInventory.SetSlot(index, new ItemStack(ItemId.ReedwoodAxe, 1));
                var held = sync.EquippedItem;
                Assert.That(sync.TrySubmitContainerDeposit(target, 0, held, out _).FailureReason,
                    Is.EqualTo(SurvivalCommandFailureReason.InventoryFull));
                Assert.That(sync.EquippedItem, Is.EqualTo(held));
                for (int index = 1; index < sync.LocalInventory.SlotCount; index++)
                    sync.LocalInventory.SetSlot(index, new ItemStack(ItemId.ReedwoodAxe, 1));
                var last = openedInventory.GetSlot(openedInventory.SlotCount - 1);
                Assert.That(sync.TrySubmitContainerWithdraw(target, openedInventory.SlotCount - 1, last, out _).FailureReason,
                    Is.EqualTo(SurvivalCommandFailureReason.InventoryFull));
                Assert.That(openedInventory.GetSlot(openedInventory.SlotCount - 1), Is.EqualTo(last));
                Assert.That(sync.TrySubmitContainerWithdraw(placement, 0, last, out _).Accepted, Is.False);
                Assert.That(worldManager.ContainerStore.Count, Is.EqualTo(1));

                sync.CloseContainer(target);
                world.SetBlock(placement, BlockRegistry.ToolRack);
                Assert.That(sync.TrySubmitUse(placement, target, out _).Accepted, Is.True);
                Assert.That(sync.ViewingToolRack, Is.True);
                Assert.That(sync.TrySubmitContainerDeposit(placement, 0, held, out _).Accepted, Is.False);
                Assert.That(sync.EquippedItem, Is.EqualTo(held));
                var rack = worldManager.ContainerStore.GetOrNull(placement);
                Assert.That(rack.SlotCount, Is.EqualTo(6));
                ItemStack worn = last.WithDurability(2);
                sync.LocalInventory.SetSlot(1, worn);
                Assert.That(sync.TrySubmitContainerDeposit(placement, 1, worn, out _).Accepted, Is.True);
                Assert.That(rack.GetSlot(0), Is.EqualTo(worn));
                sync.CloseContainer(placement);
                Assert.That(sync.ViewingToolRack, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
                Object.DestroyImmediate(worldObject);
                GameObject sunObject = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
                if (sunObject != null)
                    Object.DestroyImmediate(sunObject);
            }
        }

        [TestCase("meadow_turf")]
        [TestCase("graystone")]
        [TestCase("pale_sand")]
        [TestCase("work_plank")]
        [TestCase("leafmoss")]
        [TestCase("clearpane_glass")]
        [TestCase("staropal_geode")]
        [TestCase("rustcore_ore")]
        [TestCase("snowpack")]
        public void FeedbackCarriesTheActualEditedMaterialEvenWithNoDrop(string canonicalId)
        {
            Assert.That(BlockRegistry.Default.TryGetByCanonicalId(canonicalId, out var block), Is.True);
            var result = SurvivalCommandResult.Accept(SurvivalCommandKind.HarvestResource, 25,
                affectedBlock: block.Id);
            var writer = new FastBufferWriter(128, Allocator.Temp);
            try
            {
                SurvivalSyncWireCodec.WriteCommandResult(ref writer, result);
                var reader = new FastBufferReader(writer, Allocator.Temp);
                try
                {
                    Assert.That(SurvivalSyncWireCodec.TryReadCommandResult(ref reader, out var response), Is.True);
                    Assert.That(response.AffectedBlock, Is.EqualTo(block.Id));
                    Assert.That(response.Item.IsEmpty, Is.True);
                    Assert.That(reader.Position, Is.EqualTo(reader.Length));
                }
                finally { reader.Dispose(); }
            }
            finally { writer.Dispose(); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SuccessfulEditConsumesTheHeldSlotEvenWhenAnotherStackMatches(bool plant)
        {
            var root = new GameObject("Selected Stack");
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(width: 6, height: 4, depth: 6,
                    chunkSize: 2, seed: 47, groundHeight: 1);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                var target = new BlockPosition(2, 1, 2);
                if (plant)
                    world.SetBlock(target, BlockRegistry.TendedSoil, trackChange: false);
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                    world, CreativeWorldGenerationPreset.FlatCreative));
                manager.SetGameMode(WorldGameMode.Survival);
                var chunks = root.AddComponent<MultiplayerChunkAuthoritySync>();
                chunks.Configure(null, manager);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, chunks, manager);
                ItemId id = plant ? ItemId.MeadowSeed : ItemId.WorkPlank;
                sync.LocalInventory.SetSlot(0, new ItemStack(id, 2));
                sync.LocalInventory.SetSlot(2, new ItemStack(id, 1));
                var result = plant ? sync.TrySubmitPlantSeed(target, out _, 2) : sync.TrySubmitPlace(target, out _, 2);
                Assert.That(result.Accepted, Is.True, result.FailureReason.ToString());
                Assert.That(sync.LocalInventory.GetSlot(0).Count, Is.EqualTo(2));
                Assert.That(sync.LocalInventory.GetSlot(2).IsEmpty, Is.True);
                if (!plant)
                    Assert.That(result.AffectedBlock, Is.EqualTo(BlockRegistry.WorkPlank));
            }
            finally
            {
                Object.DestroyImmediate(root);
                GameObject sun = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
                if (sun != null)
                    Object.DestroyImmediate(sun);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StairCraftPlacementRejectionAndHarvestConserveStack(bool stone)
        {
            var root = new GameObject("Stair authority");
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(width: 8, height: 8, depth: 8,
                    chunkSize: 2, seed: 47, groundHeight: 1);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                    world, CreativeWorldGenerationPreset.FlatCreative));
                manager.SetGameMode(WorldGameMode.Survival);
                var chunks = root.AddComponent<MultiplayerChunkAuthoritySync>();
                chunks.Configure(null, manager);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, chunks, manager);
                var item = stone ? ItemId.CutstoneStairs : ItemId.WoodenStairs;
                var block = stone ? BlockRegistry.CutstoneStairs : BlockRegistry.WoodenStairs;
                var materials = stone ? ItemId.CutstoneBlock : ItemId.WorkPlank;
                var inventory = sync.LocalInventory;
                inventory.SetSlot(0, new ItemStack(materials, 3));
                Assert.That(CraftingRecipeBook.Default.TryGetByOutput(item, out var recipe));
                Assert.That(CraftingService.TryCraft(inventory, recipe, CraftingStation.BuildTable).Succeeded);
                Assert.That(inventory.CountOf(materials), Is.Zero);
                Assert.That(inventory.CountOf(item), Is.EqualTo(4));
                int slot = inventory.FindFirstSlot(item);
                var cell = new BlockPosition(2, 1, 2);
                Assert.That(sync.TrySubmitPlace(cell, out _, slot, 9).Accepted, Is.False);
                Assert.That(inventory.CountOf(item), Is.EqualTo(4));
                Assert.That(sync.TrySubmitPlace(cell, out _, slot, 2).Accepted);
                Assert.That(sync.TrySubmitPlace(cell, out _, slot, 6).Accepted, Is.False);
                Assert.That(inventory.CountOf(item), Is.EqualTo(3));
                Assert.That(world.GetBlock(cell), Is.EqualTo(block));
                Assert.That(world.GetBlockState(cell), Is.EqualTo(2));
                var tool = new ItemStack(stone ? ItemId.FlintMallet : ItemId.FlintAxe, 1).WithDurability(40);
                var harvested = sync.TrySubmitHarvest(cell, tool, out _);
                Assert.That(harvested.Accepted, Is.True, harvested.FailureReason.ToString());
                Assert.That(inventory.CountOf(item), Is.EqualTo(4));
                Assert.That(world.GetBlock(cell), Is.EqualTo(BlockRegistry.Air));
                Assert.That(world.GetBlockState(cell), Is.Zero);
                Assert.That(sync.GroundItems.Count, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(root);
                GameObject sun = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
                if (sun != null) Object.DestroyImmediate(sun);
            }
        }

        [Test]
        public void HostPlaceRejectsEquippedSlotOutsideHotbar()
        {
            var worldObject = new GameObject("Hotbar Slot World Manager");
            var syncObject = new GameObject("Hotbar Slot Survival Sync");
            var target = new BlockPosition(2, 1, 2);

            try
            {
                CreativeWorldManager worldManager = worldObject.AddComponent<CreativeWorldManager>();
                BlockRegistry registry = BlockRegistry.CreateDefault();
                var settings = new WorldGenerationSettings(
                    width: 6,
                    height: 4,
                    depth: 6,
                    chunkSize: 2,
                    seed: 47,
                    groundHeight: 1);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                worldManager.InitializeGeneratedWorld(new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
                worldManager.SetGameMode(WorldGameMode.Survival);

                MultiplayerChunkAuthoritySync chunkSync = syncObject.AddComponent<MultiplayerChunkAuthoritySync>();
                chunkSync.Configure(null, worldManager);
                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, chunkSync, worldManager);
                int backpackSlot = sync.LocalInventory.HotbarSlotCount;
                sync.LocalInventory.SetSlot(backpackSlot, new ItemStack(ItemId.StorageCrate, 1));

                MethodInfo processPlace = typeof(MultiplayerSurvivalSync).GetMethod(
                    "ProcessHostPlace",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(processPlace, Is.Not.Null);

                var result = (SurvivalCommandResult)processPlace.Invoke(
                    sync,
                    new object[] { NetworkManager.ServerClientId, 41u, target, backpackSlot, false, false, 0 });

                Assert.That(result.Accepted, Is.False);
                Assert.That(result.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.NotPlaceable));
                Assert.That(world.GetBlock(target), Is.EqualTo(BlockRegistry.Air));
                Assert.That(sync.LocalInventory.GetSlot(backpackSlot), Is.EqualTo(new ItemStack(ItemId.StorageCrate, 1)));
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
                Object.DestroyImmediate(worldObject);
                GameObject sunObject = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
                if (sunObject != null)
                    Object.DestroyImmediate(sunObject);
            }
        }

        [Test]
        public void HostRepairRejectsToolSlotOutsideHotbar()
        {
            var syncObject = new GameObject("Repair Hotbar Slot Survival Sync");

            try
            {
                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, null);
                int backpackSlot = sync.LocalInventory.HotbarSlotCount;
                ItemStack wornTool = new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(1);
                sync.LocalInventory.SetSlot(backpackSlot, wornTool);
                sync.LocalInventory.SetSlot(0, new ItemStack(ItemId.WorkPlank, 1));

                MethodInfo processRepair = typeof(MultiplayerSurvivalSync).GetMethod(
                    "ProcessHostRepair",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(processRepair, Is.Not.Null);

                var result = (SurvivalCommandResult)processRepair.Invoke(
                    sync,
                    new object[] { NetworkManager.ServerClientId, 42u, backpackSlot, false, ItemStack.Empty });

                Assert.That(result.Accepted, Is.False);
                Assert.That(result.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.RepairRejected));
                Assert.That(sync.LocalInventory.GetSlot(backpackSlot), Is.EqualTo(wornTool));
                Assert.That(sync.LocalInventory.CountOf(ItemId.WorkPlank), Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
            }
        }

        [Test]
        public void RemoteSurvivalCommandsAreRejectedInCreativeWorlds()
        {
            var worldObject = new GameObject("Creative Mode World Manager");
            var syncObject = new GameObject("Creative Mode Survival Sync");

            try
            {
                CreativeWorldManager worldManager = worldObject.AddComponent<CreativeWorldManager>();
                worldManager.SetGameMode(WorldGameMode.Creative);
                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, worldManager);

                MethodInfo processCraft = typeof(MultiplayerSurvivalSync).GetMethod(
                    "ProcessHostCraft",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(processCraft, Is.Not.Null);

                var result = (SurvivalCommandResult)processCraft.Invoke(
                    sync,
                    new object[]
                    {
                        42ul,
                        41u,
                        ItemId.WorkPlank,
                        CraftingStation.None,
                        true
                    });

                Assert.That(result.Accepted, Is.False);
                Assert.That(result.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.GameModeRejected));
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
                Object.DestroyImmediate(worldObject);
            }
        }

        [Test]
        public void DiagnosticsExposeSurvivalSyncCountersAsGroupedSnapshot()
        {
            var syncObject = new GameObject("Diagnostics Survival Sync");
            syncObject.SetActive(false);

            try
            {
                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, null);
                MethodInfo processCraft = typeof(MultiplayerSurvivalSync).GetMethod(
                    "ProcessHostCraft",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(processCraft, Is.Not.Null);

                processCraft.Invoke(
                    sync,
                    new object[]
                    {
                        NetworkManager.ServerClientId,
                        0u,
                        ItemId.None,
                        CraftingStation.None,
                        false
                    });

                SurvivalSyncDiagnostics diagnostics = sync.Diagnostics;
                Assert.That(diagnostics.ReceivedCraftRequestCount, Is.EqualTo(1));
                Assert.That(diagnostics.AcceptedCraftCount, Is.Zero);
                Assert.That(diagnostics.RejectedCommandCount, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
            }
        }

        [Test]
        public void HarvestingContainerDropsCrateWhenContainerLootConsumesLastInventorySlot()
        {
            var worldObject = new GameObject("Container Harvest World");
            var syncObject = new GameObject("Container Harvest Survival Sync");
            var target = new BlockPosition(2, 1, 2);

            try
            {
                CreativeWorldManager worldManager = worldObject.AddComponent<CreativeWorldManager>();
                BlockRegistry registry = BlockRegistry.CreateDefault();
                var settings = new WorldGenerationSettings(
                    width: 6,
                    height: 4,
                    depth: 6,
                    chunkSize: 2,
                    seed: 47,
                    groundHeight: 1);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                world.SetBlock(target, BlockRegistry.StorageCrate, trackChange: false);
                worldManager.InitializeGeneratedWorld(new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
                worldManager.SetGameMode(WorldGameMode.Survival);
                worldManager.GetOrCreateContainerStore()
                    .GetOrCreate(target)
                    .SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));

                MultiplayerChunkAuthoritySync chunkSync = syncObject.AddComponent<MultiplayerChunkAuthoritySync>();
                chunkSync.Configure(null, worldManager);
                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, chunkSync, worldManager);

                for (int slot = 0; slot < sync.LocalInventory.SlotCount; slot++)
                    sync.LocalInventory.SetSlot(slot, new ItemStack(ItemId.LooseLoam, ItemRegistry.BlockStackSize));
                sync.LocalInventory.SetSlot(0, ItemStack.Empty);

                SurvivalCommandResult result = sync.TrySubmitHarvest(
                    target,
                    new ItemStack(ItemId.FlintMallet, 1).WithDurability(108),
                    out bool requestSentToHost);

                Assert.That(result.Accepted, Is.True);
                Assert.That(requestSentToHost, Is.False);
                Assert.That(world.GetBlock(target), Is.EqualTo(BlockRegistry.Air));
                Assert.That(worldManager.ContainerStore.Contains(target), Is.False);
                Assert.That(result.AffectedBlock, Is.EqualTo(BlockRegistry.StorageCrate));
                Assert.That(sync.LocalInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(1));
                Assert.That(sync.LocalInventory.CountOf(ItemId.StorageCrate), Is.Zero);
                Assert.That(sync.GroundItems.Count, Is.EqualTo(1));
                Assert.That(sync.GroundItems.Items[0].Stack, Is.EqualTo(new ItemStack(ItemId.StorageCrate, 1)));
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
                Object.DestroyImmediate(worldObject);
                GameObject sunObject = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
                if (sunObject != null)
                    Object.DestroyImmediate(sunObject);
            }
        }

        [Test]
        public void RemoteHarvestRejectsOverflowBeforeSpawningUnsyncedGroundDrop()
        {
            var worldObject = new GameObject("Remote Overflow Harvest World");
            var syncObject = new GameObject("Remote Overflow Harvest Survival Sync");
            var target = new BlockPosition(2, 1, 2);
            const ulong RemoteClientId = 42;

            try
            {
                CreativeWorldManager worldManager = worldObject.AddComponent<CreativeWorldManager>();
                BlockRegistry registry = BlockRegistry.CreateDefault();
                var settings = new WorldGenerationSettings(
                    width: 6,
                    height: 4,
                    depth: 6,
                    chunkSize: 2,
                    seed: 47,
                    groundHeight: 1);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                world.SetBlock(target, BlockRegistry.BranchwoodLog, trackChange: false);
                worldManager.InitializeGeneratedWorld(new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
                worldManager.SetGameMode(WorldGameMode.Survival);

                MultiplayerChunkAuthoritySync chunkSync = syncObject.AddComponent<MultiplayerChunkAuthoritySync>();
                chunkSync.Configure(null, worldManager);
                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, chunkSync, worldManager);

                Inventory remoteInventory = sync.GetInventory(RemoteClientId);
                for (int slot = 0; slot < remoteInventory.SlotCount; slot++)
                    remoteInventory.SetSlot(slot, new ItemStack(ItemId.LooseLoam, ItemRegistry.BlockStackSize));

                Assert.That(sync.TryEvaluateHarvestWorkSeconds(target, out float seconds), Is.True);
                for (int slot = 0; slot < sync.LocalInventory.SlotCount; slot++)
                    sync.LocalInventory.SetSlot(slot, new ItemStack(ItemId.LooseLoam, ItemRegistry.BlockStackSize));
                Assert.That(sync.TryEvaluateHarvestWorkSeconds(target, out float full), Is.True,
                    "A full backpack must not bypass the hold duration.");
                Assert.That(full, Is.EqualTo(seconds));

                SurvivalCommandResult result = InvokeRemoteHostHarvest(
                    sync,
                    RemoteClientId,
                    requestId: 1,
                    target);

                Assert.That(result.Accepted, Is.False);
                Assert.That(result.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.InventoryFull));
                Assert.That(result.HarvestFailureReason, Is.EqualTo(BlockHarvestFailureReason.InventoryFull));
                Assert.That(world.GetBlock(target), Is.EqualTo(BlockRegistry.BranchwoodLog));
                Assert.That(sync.GroundItems.Count, Is.Zero);
                Assert.That(remoteInventory.CountOf(ItemId.BranchwoodLog), Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
                Object.DestroyImmediate(worldObject);
                GameObject sunObject = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
                if (sunObject != null)
                    Object.DestroyImmediate(sunObject);
            }
        }

        [Test]
        public void StationPersistentStateExportRestoreRoundTripsAndClears()
        {
            var syncObject = new GameObject("Station Persistence Survival Sync");
            syncObject.SetActive(false);

            try
            {
                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, null);

                var position = new BlockPosition(4, 5, 6);
                var restoredState = new MultiplayerSurvivalSync.StationPersistentState(
                    position,
                    CraftingStation.ClayKiln,
                    new[] { new ItemStack(ItemId.ClayLump, 4) },
                    new ItemStack(ItemId.Embercoal, 1),
                    new ItemStack(ItemId.FiredBrick, 1),
                    ItemId.FiredBrick,
                    progressTicks: 60);

                sync.RestoreStationStates(new[] { restoredState });
                var exported = sync.ExportStationStates();

                Assert.That(exported, Has.Count.EqualTo(1));
                MultiplayerSurvivalSync.StationPersistentState roundTripped = exported[0];
                Assert.That(roundTripped.Position, Is.EqualTo(position));
                Assert.That(roundTripped.StationType, Is.EqualTo(CraftingStation.ClayKiln));
                Assert.That(roundTripped.Inputs, Has.Length.EqualTo(2));
                Assert.That(roundTripped.Inputs[1].IsEmpty, Is.True, "Older kilns restore with an available second input.");
                Assert.That(roundTripped.Inputs[0], Is.EqualTo(new ItemStack(ItemId.ClayLump, 4)));
                Assert.That(roundTripped.Fuel, Is.EqualTo(new ItemStack(ItemId.Embercoal, 1)));
                Assert.That(roundTripped.Output, Is.EqualTo(new ItemStack(ItemId.FiredBrick, 1)));
                Assert.That(roundTripped.ActiveRecipeOutput, Is.EqualTo(ItemId.FiredBrick));
                Assert.That(roundTripped.ProgressTicks, Is.EqualTo(60));

                sync.RestoreStationStates(null);
                Assert.That(sync.ExportStationStates(), Is.Empty);
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
            }
        }

        [Test]
        public void HostStationCraftsAdvanceFromWorldTimeClockTicks()
        {
            var worldObject = new GameObject("Station Clock World");
            var syncObject = new GameObject("Station Clock Survival Sync");
            var stationPosition = new BlockPosition(2, 1, 2);

            try
            {
                BlockiverseRuntimeState.Reset();
                WorldTimeClock clock = worldObject.AddComponent<WorldTimeClock>();
                clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, startNormalizedTime: 0.25f, timeScale: 1.0f);
                CreativeWorldManager worldManager = worldObject.AddComponent<CreativeWorldManager>();
                BlockRegistry registry = BlockRegistry.CreateDefault();
                var settings = new WorldGenerationSettings(
                    width: 6,
                    height: 4,
                    depth: 6,
                    chunkSize: 2,
                    seed: 47,
                    groundHeight: 1);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                world.SetBlock(stationPosition, BlockRegistry.ClayKiln, trackChange: false);
                worldManager.InitializeGeneratedWorld(new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
                worldManager.SetGameMode(WorldGameMode.Survival);

                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, worldManager);
                var nearer = new BlockPosition(1, 1, 2);
                world.SetBlock(nearer, BlockRegistry.ClayKiln, trackChange: false);
                syncObject.transform.position = new Vector3(1.5f, 1.5f, 2.5f);
                sync.ConfigureLocalTrackedHead(syncObject.transform);
                var idle = sync.GetOrCreateStationModel(nearer, CraftingStation.ClayKiln);
                SmeltingStationModel station = sync.GetOrCreateStationModel(stationPosition, CraftingStation.ClayKiln);
                Assert.That(CraftingRecipeBook.Default.TryGetByOutput(ItemId.FiredBrick, out var recipe), Is.True);
                Assert.That(sync.RecipeContext(recipe).Model, Is.SameAs(idle));
                Assert.That(station.TryDepositInput(new ItemStack(ItemId.ClayLump, 2)), Is.True);
                Assert.That(station.TryDepositFuel(new ItemStack(ItemId.Embercoal, 1)), Is.True);
                Assert.That(station.TryChoose(ItemId.FiredBrick), Is.True);

                clock.AdvanceRuntime(1.0f);

                Assert.That(station.IsActive, Is.True);
                Assert.That(station.ProgressTicks, Is.EqualTo(SmeltingModel.TicksPerSecond));
                Assert.That(sync.RecipeContext(recipe).Model, Is.SameAs(station),
                    "A matching active batch outranks a nearer empty station.");
                clock.AdvanceRuntime(7f);
                Assert.That(sync.RecipeContext(recipe).Model, Is.SameAs(station));
                var ready = new RecipeReadiness(recipe, sync.LocalInventory, CraftingStation.ClayKiln, station);
                Assert.That(ready.OutputReady, Is.True);
                Assert.That(ready.Processing, Is.False);
                station.CollectOutput();
                Assert.That(sync.RecipeContext(recipe).Model, Is.SameAs(idle));
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.DestroyImmediate(syncObject);
                Object.DestroyImmediate(worldObject);
            }
        }

        [Test]
        public void HostPrunesStaleStationModelsAndRaisesRemovalEvent()
        {
            var worldObject = new GameObject("Stale Station World");
            var syncObject = new GameObject("Stale Station Survival Sync");
            var stationPosition = new BlockPosition(2, 1, 2);

            try
            {
                BlockiverseRuntimeState.Reset();
                CreativeWorldManager worldManager = worldObject.AddComponent<CreativeWorldManager>();
                BlockRegistry registry = BlockRegistry.CreateDefault();
                var settings = new WorldGenerationSettings(
                    width: 6,
                    height: 4,
                    depth: 6,
                    chunkSize: 2,
                    seed: 47,
                    groundHeight: 1);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                world.SetBlock(stationPosition, BlockRegistry.ClayKiln, trackChange: false);
                worldManager.InitializeGeneratedWorld(new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
                worldManager.SetGameMode(WorldGameMode.Survival);

                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, worldManager);
                sync.GetOrCreateStationModel(stationPosition, CraftingStation.ClayKiln);

                int removalEvents = 0;
                BlockPosition removedPosition = default;
                sync.StationRemoved += removed =>
                {
                    removalEvents++;
                    removedPosition = removed;
                };

                world.SetBlock(stationPosition, BlockRegistry.Air, trackChange: false);
                sync.TickStations(1);

                Assert.That(sync.ExportStationStates(), Is.Empty);
                Assert.That(removalEvents, Is.EqualTo(1));
                Assert.That(removedPosition, Is.EqualTo(stationPosition));
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.DestroyImmediate(syncObject);
                Object.DestroyImmediate(worldObject);
            }
        }

        [Test]
        public void HostKeepsAStationWhoseFrontierColumnIsUnloaded()
        {
            var worldObject = new GameObject("Paused Station World");
            var syncObject = new GameObject("Paused Station Survival Sync");
            // ADR 0013: a frontier station out of range is paused, not destroyed.
            var stationPosition = new BlockPosition(-5, 1, 2);

            try
            {
                BlockiverseRuntimeState.Reset();
                CreativeWorldManager worldManager = worldObject.AddComponent<CreativeWorldManager>();
                BlockRegistry registry = BlockRegistry.CreateDefault();
                var settings = new WorldGenerationSettings(
                    width: 6, height: 4, depth: 6, chunkSize: 2, seed: 47, groundHeight: 1);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                worldManager.InitializeGeneratedWorld(new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
                worldManager.SetGameMode(WorldGameMode.Survival);

                MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, worldManager);
                Assert.That(world.Contains(stationPosition), Is.False);
                sync.GetOrCreateStationModel(stationPosition, CraftingStation.ClayKiln);

                int removalEvents = 0;
                sync.StationRemoved += _ => removalEvents++;
                sync.TickStations(1);

                Assert.That(sync.ExportStationStates(), Has.Count.EqualTo(1));
                Assert.That(removalEvents, Is.EqualTo(0));
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.DestroyImmediate(syncObject);
                Object.DestroyImmediate(worldObject);
            }
        }

        [Test]
        public void InventorySnapshotsUseFragmentedReliableDelivery()
        {
            FieldInfo field = typeof(MultiplayerSurvivalSync).GetField(
                "InventorySnapshotDelivery",
                BindingFlags.Static | BindingFlags.NonPublic);

            Assert.That(field, Is.Not.Null, "Inventory snapshot delivery contract field is missing.");
            Assert.That(field.GetValue(null), Is.EqualTo(NetworkDelivery.ReliableFragmentedSequenced));
        }

        static SurvivalCommandResult InvokeRemoteHostHarvest(
            MultiplayerSurvivalSync sync,
            ulong clientId,
            uint requestId,
            BlockPosition position)
        {
            MethodInfo method = typeof(MultiplayerSurvivalSync).GetMethod(
                "ProcessHostHarvest",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.That(method, Is.Not.Null);
            return (SurvivalCommandResult)method.Invoke(
                sync,
                new object[] { clientId, requestId, position, ItemStack.Empty, true, -1 });
        }
    }
}
