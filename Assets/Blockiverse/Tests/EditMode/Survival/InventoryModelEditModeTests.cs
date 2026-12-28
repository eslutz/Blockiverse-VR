using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using NUnit.Framework;

namespace Blockiverse.Tests.Survival.EditMode
{
    public sealed class InventoryModelEditModeTests
    {
        [Test]
        public void FullStoreChecksSpaceAtThePostHarvestSurfaceBeforeBreakingABlock()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var target = new BlockPosition(4, 4, 5);
            var shelf = new BlockPosition(5, 4, 5);
            world.SetBlock(target, BlockRegistry.Graystone, false);
            world.SetBlock(shelf, BlockRegistry.Graystone, false);
            var item = new ItemStack(ItemId.Graystone, 1);
            var bag = new Inventory(slotCount: 1, hotbarSlotCount: 1);
            bag.SetSlot(0, new ItemStack(ItemId.WorkPlank, 1));
            var ground = new GroundItemStore();
            ground.RefreshSupport(world);
            var neighbor = ground.Spawn(item, 5.5f, 5.5f, 5.5f, 0, "player");
            for (int i = 1; i < GroundItemStore.MaxSavedItems; ++i)
                ground.Spawn(item, i % 16, 0, i / 16, 0, i.ToString());
            int revision = ground.Revision;
            bool Fits(BlockPosition? removed, BlockPosition? partner = null) =>
                ground.CanAcceptDrops(bag, new[] { item }, 4.5f, 4.5f, 5.5f, 0, "player",
                    removedCell: removed, removedCompanion: partner);
            Assert.That(Fits(null), Is.True);
            Assert.That(Fits(target), Is.False, "The stack would land too far below its neighbor.");
            Assert.That(Fits(target, shelf), Is.True, "Both stacks would land together.");
            Assert.That(ground.Find(neighbor.Id), Is.SameAs(neighbor));
            Assert.That(ground.Revision, Is.EqualTo(revision));
            Assert.That(world.GetBlock(target), Is.EqualTo(BlockRegistry.Graystone));
        }

        [Test]
        public void FallingOntoANewerStackResolvesContactAndStopsAtTheCeiling() => AssertLanding(1);

        [Test]
        public void FallingOntoANewerFullLayerLeavesAllNineSupportsInPlace() => AssertLanding(9);

        static void AssertLanding(int baseCount)
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var store = new GroundItemStore();
            var shelf = new BlockPosition(4, 2, 5);
            world.SetBlock(shelf, BlockRegistry.WorkPlank);
            world.SetBlock(new BlockPosition(4, 0, 5), BlockRegistry.Graystone);
            store.RefreshSupport(world);
            var stack = new ItemStack(ItemId.Graystone, 1);
            var top = store.Spawn(stack, 4.5f, 4, 5.5f, 1, "a");
            var bases = new GroundItem[baseCount];
            for (int n = 0; n < baseCount; ++n)
                bases[n] = store.Spawn(stack, 4.5f, 1, 5.5f, 1, "base" + n);
            world.SetBlock(shelf, BlockRegistry.Air);
            store.RefreshSupport(world);
            var first = store.Find(top.Id);
            foreach (var bottom in bases)
            {
                Assert.That(bottom.Y, Is.EqualTo(1 + GroundItemStore.CenterHeight));
                Assert.That(store.Find(bottom.Id), Is.SameAs(bottom), "A falling stone cannot displace its support");
            }
            var center = bases[0];
            if (baseCount == 1)
            {
                Assert.That(first.Y, Is.EqualTo(center.Y));
                Assert.That(first.DistanceSquaredTo(center.X, center.Y, center.Z), Is.InRange(.33f * .33f, .35f * .35f));
            }
            else
            {
                Assert.That(first.Y, Is.EqualTo(center.Y + GroundItemStore.LayerHeight).Within(.0001f));
                Assert.That(first.X, Is.EqualTo(center.X));
                Assert.That(first.Z, Is.EqualTo(center.Z));
            }
            world.SetBlock(shelf, BlockRegistry.WorkPlank);
            store.RefreshSupport(world);
            Assert.That(store.Find(top.Id), Is.SameAs(first));
            foreach (var bottom in bases) Assert.That(store.Find(bottom.Id), Is.SameAs(bottom));
            for (int n = 0; n < GroundItemStore.MaxSavedItems; ++n)
            {
                if (!store.TrySpawn(stack, 4.5f, 1, 5.5f, 1, "owner" + n, out var drop)) break;
                Assert.That(drop.Y, Is.LessThan(1.91f));
                foreach (var existing in store.Items)
                    if (existing.Id != drop.Id)
                        Assert.That(existing.DistanceSquaredTo(drop.X, drop.Y, drop.Z), Is.GreaterThan(.22f * .22f));
            }
            Assert.That(store.Count, Is.InRange(10, 36));
            Assert.That(store.TrySpawn(stack, 4.5f, 1, 5.5f, 1, "overflow", out _), Is.False);
        }

        [Test]
        public void DropsClearDiagonalWallsEvenWhenBothCardinalNeighborsAreOpen()
        {
            foreach (int dx in new[] { -1, 1 })
            foreach (int dz in new[] { -1, 1 })
            {
                var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
                world.SetBlock(new BlockPosition(4, 0, 5), BlockRegistry.Graystone);
                world.SetBlock(new BlockPosition(4 + dx, 1, 5 + dz), BlockRegistry.WorkPlank);
                var store = new GroundItemStore();
                store.RefreshSupport(world);
                float x = dx < 0 ? 4.01f : 4.99f, z = dz < 0 ? 5.01f : 5.99f;
                var drop = store.Spawn(new ItemStack(ItemId.Graystone, 1), x, 3, z, 1);
                const float inset = GroundItemStore.Clearance * .5f;
                Assert.That(drop.X, Is.InRange(4 + inset, 5 - inset));
                Assert.That(drop.Z, Is.InRange(5 + inset, 6 - inset));
                Assert.That(drop.Y, Is.EqualTo(1 + GroundItemStore.CenterHeight));
            }
        }

        [Test]
        public void DropsRespectWallsStairRisersAndARepeatedPickupAfterCapacityChanges()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            world.SetBlock(new BlockPosition(4, 0, 5), BlockRegistry.Graystone);
            world.SetBlock(new BlockPosition(3, 1, 5), BlockRegistry.WorkPlank);
            world.SetBlock(new BlockPosition(9, 1, 5), BlockRegistry.WoodenStairs);
            var store = new GroundItemStore();
            store.RefreshSupport(world);
            var stone = new ItemStack(ItemId.Graystone, 2);
            var plank = new ItemStack(ItemId.WorkPlank, 1);
            var first = store.Spawn(stone, 4.01f, 3f, 5.5f, 1);
            Assert.That(first.X, Is.GreaterThanOrEqualTo(4 + GroundItemStore.Clearance * .5f));
            var second = store.Spawn(plank, 4.01f, 3f, 5.5f, 2);
            Assert.That(second.DistanceSquaredTo(first.X, first.Y, first.Z), Is.GreaterThanOrEqualTo(.33f * .33f));
            var riser = store.Spawn(plank, 9.5f, 3, 5.24f, 3);
            Assert.That(riser.Y, Is.EqualTo(1.5f + GroundItemStore.CenterHeight).Within(.001f));
            Assert.That(GroundItemStore.SweepDistanceSquared(0, 0, 1, 0, .5f, .1f), Is.EqualTo(.01f).Within(.0001f));
            var saved = new GroundItemStore();
            saved.RefreshSupport(world);
            foreach (var item in store.Items)
                saved.RestoreStack(item.Stack, item.X, item.Y, item.Z, 4, 300, 0, "");
            Assert.That(saved.Items.Select(i => (i.X, i.Y, i.Z)), Is.EqualTo(store.Items.Select(i => (i.X, i.Y, i.Z))));

            int capacity = ItemRegistry.Default.Get(ItemId.Graystone).MaxStackSize;
            var bag = new Inventory(slotCount: 1, hotbarSlotCount: 1);
            bag.SetSlot(0, stone.WithCount(capacity - 1));
            bool Collect(out ItemStack taken) => store.TryPickup(first.Id, bag, 4.5f, 1, 5.5f, 5, "owner", out taken);
            Assert.That(Collect(out _), Is.False);
            Assert.That(store.Find(first.Id).Stack.Count + bag.GetSlot(0).Count, Is.EqualTo(capacity + 1));
            bag.SetSlot(0, stone.WithCount(capacity - 2));
            Assert.That(Collect(out var accepted), Is.True);
            Assert.That(accepted, Is.EqualTo(stone));
            Assert.That(Collect(out _), Is.False);
            Assert.That(bag.GetSlot(0).Count, Is.EqualTo(capacity));
        }

        [Test]
        public void GroundStacksFollowSupportWithoutChangingIdentityOrOwnership()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var store = new GroundItemStore();
            store.RefreshSupport(world);
            var low = new BlockPosition(4, 2, 5);
            var high = new BlockPosition(4, 3, 5);
            world.SetBlock(low, BlockRegistry.MeadowTurf);
            world.SetBlock(high, BlockRegistry.WorkPlank);
            var stack = new ItemStack(ItemId.ResinKnot, 1);
            var first = store.Spawn(stack, 4.6f, 6.5f, 5.2f, 10, "owner");
            Assert.That(first.Y, Is.EqualTo(4 + GroundItemStore.CenterHeight));
            var merged = store.Spawn(stack, 4.5f, 5.8f, 5.2f, 16, "owner");
            Assert.That(merged.Id, Is.EqualTo(first.Id));
            Assert.That(merged.Stack.Count, Is.EqualTo(2));
            world.SetBlock(high, BlockRegistry.Air);
            store.RefreshSupport(world);
            var moved = store.Find(first.Id);
            Assert.That(moved.Y, Is.EqualTo(3 + GroundItemStore.CenterHeight));
            Assert.That(moved.Stack, Is.EqualTo(merged.Stack));
            Assert.That(moved.ProtectedUntilTick, Is.EqualTo(merged.ProtectedUntilTick));
            Assert.That(moved.DespawnTick, Is.EqualTo(merged.DespawnTick));
            Assert.That(moved.IsProtectedFrom("visitor", 17), Is.True);
            int revision = store.Revision;
            store.RefreshSupport(world);
            Assert.That(store.Revision, Is.EqualTo(revision), "No per-frame snapshot churn");
            world.SetBlock(high, BlockRegistry.StorageCrate);
            store.RefreshSupport(world);
            Assert.That(store.Find(first.Id).Y, Is.EqualTo(first.Y), "Placing support lifts the same stack");
        }

        [Test]
        public void DropSupportFollowsTheSharedFurnitureShapeAcrossRotationAndRemoval()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var ground = new GroundItemStore();
            var cell = new BlockPosition(4, 3, 5);
            world.SetBlock(new BlockPosition(4, 2, 5), BlockRegistry.Graystone);
            world.SetBlock(cell, BlockRegistry.Stool);
            ground.RefreshSupport(world);
            var seat = ground.Spawn(new ItemStack(ItemId.Graystone, 1), 4.34f, 6, 5.5f, 1);
            var edge = ground.Spawn(new ItemStack(ItemId.ResinKnot, 1), 4.05f, 6, 5.5f, 1);
            Assert.That(edge.Y, Is.EqualTo(3 + GroundItemStore.CenterHeight), "Outside the seat footprint");
            Check(7.7f);
            world.SetBlock(cell, BlockRegistry.Bench);
            Check(7.7f);
            world.SetBlock(new BlockPosition(5, 3, 5), BlockRegistry.Table);
            Check(14.25f);
            world.SetBlock(cell, BlockRegistry.BuildTable);
            Check(13.9f);
            world.SetBlock(cell, BlockRegistry.Air);
            Check(0);

            void Check(float sixteenths)
            {
                ground.RefreshSupport(world);
                Assert.That(ground.Find(seat.Id).Y,
                    Is.EqualTo(3 + sixteenths / 16f + GroundItemStore.CenterHeight).Within(.0001f));
            }
        }

        [Test]
        public void GroundSupportUsesTheLocalWaterEdgeAndWaitsForFrontierAdoption()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var store = new GroundItemStore();
            store.RefreshSupport(world);
            var water = new BlockPosition(16, 2, 5);
            var shore = new BlockPosition(15, 3, 5);
            world.SetBlock(shore, BlockRegistry.WorkPlank);
            store.RestoreStack(new ItemStack(ItemId.WorkPlank, 1, ItemId.ClayLump),
                16.2f, 8.2f, 5.4f, 32, 500, 30, "owner");
            var saved = store.Items[0];
            Assert.That(saved.Y, Is.EqualTo(8.2f), "Wait until the actual base exists");
            world.LoadFrontierColumn(1, 0);
            world.SetBlock(water, BlockRegistry.Freshwater);
            store.RefreshSupport(world);
            var floating = store.Find(saved.Id);
            Assert.That(floating.Y, Is.EqualTo(3 + GroundItemStore.CenterHeight));
            var land = store.Spawn(new ItemStack(ItemId.Graystone, 1), 15.85f, 8, 5.4f, 32);
            Assert.That(land.Y, Is.EqualTo(4 + GroundItemStore.CenterHeight));
            world.UnloadFrontierColumn(1, 0);
            store.RefreshSupport(world);
            Assert.That(store.Find(saved.Id), Is.SameAs(floating));
            world.LoadFrontierColumn(1, 0);
            world.SetBlock(new BlockPosition(16, 1, 5), BlockRegistry.Graystone);
            store.RefreshSupport(world);
            Assert.That(store.Find(saved.Id).Y, Is.EqualTo(2 + GroundItemStore.CenterHeight));
            var bag = new Inventory();
            Assert.That(store.TryPickup(saved.Id, bag, 16.2f, 3.8f, 5.4f, 33, "visitor", out _), Is.False);
            Assert.That(store.TryPickup(saved.Id, bag, 16.2f, 3.8f, 5.4f, 33, "owner", out var result), Is.True);
            Assert.That(result, Is.EqualTo(saved.Stack));
            Assert.That(store.TryPickup(saved.Id, bag, 16.2f, 3.8f, 5.4f, 33, "owner", out _), Is.False);
        }

        [Test]
        public void FullGroundStoreCanMergeButNeverOverflowsOrSharesOneSpaceAcrossSeveralDrops()
        {
            var ground = new GroundItemStore();
            int limit = ItemRegistry.Default.Get(ItemId.Graystone).MaxStackSize;
            ItemStack almostFull = new ItemStack(ItemId.Graystone, limit - 1);
            for (int i = 0; i < GroundItemStore.MaxSavedItems; i++)
                ground.Spawn(almostFull, i * 2, 0, 0, 0, "a");

            var inventory = new Inventory(slotCount: 1, hotbarSlotCount: 1);
            inventory.SetSlot(0, almostFull);
            ItemStack two = almostFull.WithCount(2);
            int revision = ground.Revision;
            Assert.That(ground.CanAcceptDrops(inventory, new[] { two }, 0, 0, 0, 1, "a"), Is.True);
            Assert.That(ground.CanAcceptDrops(inventory, new[] { two, two }, 0, 0, 0, 1, "a"), Is.False);
            Assert.That(ground.CanAcceptDrops(inventory, new[] { two }, 0, 0, 0, 1, "b"), Is.False);
            Assert.That(ground.CanAcceptDrops(inventory, new[] { two }, 0, 0, 0, 1, "a", false), Is.False);
            Assert.That(ground.Revision, Is.EqualTo(revision));
            Assert.That(inventory.GetSlot(0), Is.EqualTo(almostFull));

            ItemStack one = almostFull.WithCount(1);
            Assert.Throws<ArgumentOutOfRangeException>(() => ground.Spawn(one, 0, 0, 0, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => ground.Spawn(one, 0, 0, 0, long.MaxValue));
            Assert.That(ground.TrySpawn(one, 0, 0, 0, 1, "a", out GroundItem merged), Is.True);
            Assert.That(merged.Stack.Count, Is.EqualTo(limit));
            Assert.That(ground.TrySpawn(one, 0, 0, 0, 1, "a", out _), Is.False);
            Assert.Throws<InvalidOperationException>(() => ground.Spawn(one, 0, 0, 0, 1, "a"));
            Assert.That(ground.Count, Is.EqualTo(GroundItemStore.MaxSavedItems));
        }

        [Test]
        public void OnlyCompatibleNearbyDropsMergeAndExactPickupPreservesContents()
        {
            var store = new GroundItemStore();
            var inventory = new Inventory();
            var tagged = new ItemStack(ItemId.WorkPlank, 1, ItemId.ClayLump);
            GroundItem first = store.Spawn(tagged, 0, 0, 0, 0, "owner");
            GroundItem second = store.Spawn(tagged, 1, 0, 0, 1, "owner");
            Assert.That(second.Id, Is.EqualTo(first.Id));
            Assert.That(second.Stack, Is.EqualTo(tagged.WithCount(2)));
            store.Spawn(tagged, 0, 0, 0, 1, "neighbour");
            store.Spawn(tagged.WithContent(ItemId.None), 0, 0, 0, 1, "owner");
            store.Spawn(tagged, 2, 0, 0, 1, "owner");
            Assert.That(store.Count, Is.EqualTo(4));
            Assert.That(store.TryPickup(first.Id, inventory, 0, 0, 0, 2, "neighbour", out _), Is.False);
            Assert.That(store.TryPickup(first.Id, inventory, float.NaN, 0, 0, 2, "owner", out _), Is.False);
            Assert.That(store.TryPickup(first.Id, inventory, 3, 0, 0, 2, "owner", out _), Is.False);
            Assert.That(store.TryPickup(first.Id, inventory, 0, 0, 0, 2, "owner", out var picked), Is.True);
            Assert.That(picked, Is.EqualTo(tagged.WithCount(2)));
            Assert.That(inventory.GetSlot(0), Is.EqualTo(picked));
            Assert.That(store.TryPickup(first.Id, inventory, 0, 0, 0, 2, "owner", out _), Is.False);
        }

        [Test]
        public void ExpiredOrClearedHandlesCannotTakeNewItemsAndNearestSkipsAnUncollectableStack()
        {
            var store = new GroundItemStore();
            var inventory = new Inventory(slotCount: 1, hotbarSlotCount: 1);
            var plank = new ItemStack(ItemId.WorkPlank, 1);
            var stone = new ItemStack(ItemId.Graystone, 1);
            inventory.SetSlot(0, plank);
            GroundItem old = store.Spawn(plank, 0, 0, 0, 0);
            Assert.That(store.TryPickup(old.Id, inventory, 0, 0, 0, old.DespawnTick, null, out _), Is.False);
            store.Clear();
            var next = store.Spawn(stone, 0, 0, 0, 0);
            Assert.That(next.Id, Is.Not.EqualTo(old.Id));
            store.Spawn(plank, 2, 0, 0, 0);
            Assert.That(store.TryPickupNearest(inventory, 0, 0, 0, 0, null, out var picked), Is.True);
            Assert.That(picked, Is.EqualTo(plank));
            Assert.That(store.Find(next.Id), Is.SameAs(next));
            Assert.Throws<ArgumentOutOfRangeException>(() => store.Spawn(plank, float.PositiveInfinity, 0, 0, 0));
        }

        [Test]
        public void CapacityRespectsContentsAndCannotReuseAnEmptySlotTwice()
        {
            var inventory = new Inventory(slotCount: 2, hotbarSlotCount: 1);
            var plain = new ItemStack(ItemId.WorkPlank, 1);
            var tagged = plain.WithContent(ItemId.ClayLump);
            inventory.SetSlot(0, plain);
            Assert.That(inventory.CountOverflowStacks(new[] { tagged, new ItemStack(ItemId.Graystone, 1) }), Is.EqualTo(1));
            Assert.That(inventory.GetSlot(1).IsEmpty, Is.True);
            inventory.SetSlot(1, new ItemStack(ItemId.Graystone, 1));
            Assert.That(inventory.TryAddAll(tagged), Is.False);
            Assert.That(inventory.GetSlot(0), Is.EqualTo(plain));
            inventory.SetSlot(0, tagged);
            Assert.That(inventory.TryAddAll(tagged), Is.True);
            Assert.That(inventory.GetSlot(0), Is.EqualTo(tagged.WithCount(2)));
        }

        [Test]
        public void DefaultRegistryContainsCanonicalItemDefinitionsAndBlockMappings()
        {
            ItemRegistry registry = ItemRegistry.CreateDefault();

            Assert.That(ItemId.None.IsNone, Is.True);
            Assert.That(registry.TryGetItemForBlock(BlockRegistry.Air, out _), Is.False);

            AssertBlockMapsToItem(registry, BlockRegistry.MeadowTurf,        ItemId.MeadowTurf);
            AssertBlockMapsToItem(registry, BlockRegistry.LooseLoam,          ItemId.LooseLoam);
            AssertBlockMapsToItem(registry, BlockRegistry.Graystone,          ItemId.Graystone);
            AssertBlockMapsToItem(registry, BlockRegistry.BranchwoodLog,      ItemId.BranchwoodLog);
            AssertBlockMapsToItem(registry, BlockRegistry.SmoothBranchwood,   ItemId.SmoothBranchwood);
            AssertBlockMapsToItem(registry, BlockRegistry.Leafmoss,           ItemId.Leafmoss);
            AssertBlockMapsToItem(registry, BlockRegistry.LumenQuartzCluster, ItemId.LumenCrystal);
            AssertBlockMapsToItem(registry, BlockRegistry.EmbercoalSeam,      ItemId.Embercoal);
            AssertBlockMapsToItem(registry, BlockRegistry.RosycopperBloom,    ItemId.RawRosycopper);
            AssertBlockMapsToItem(registry, BlockRegistry.RustcoreOre,        ItemId.RawRustcore);
            AssertBlockMapsToItem(registry, BlockRegistry.BuildTable,         ItemId.BuildTable);
            AssertBlockMapsToItem(registry, BlockRegistry.Glowwick,           ItemId.Glowwick);
            AssertBlockMapsToItem(registry, BlockRegistry.StorageCrate,       ItemId.StorageCrate);
            AssertBlockMapsToItem(registry, BlockRegistry.ReedBasket,         ItemId.ReedBasket);
            AssertBlockMapsToItem(registry, BlockRegistry.ToolRack,           ItemId.ToolRack);
            AssertBlockMapsToItem(registry, BlockRegistry.PantryJar,          ItemId.PantryJar);
            AssertBlockMapsToItem(registry, BlockRegistry.DeepLocker,         ItemId.DeepLocker);
            AssertBlockMapsToItem(registry, BlockRegistry.Bedroll,            ItemId.Bedroll);

            // Metal/crystal nodes drop their canonical raw resource (§3).
            AssertBlockMapsToItem(registry, BlockRegistry.PaletinThread,      ItemId.RawPaletin);
            AssertBlockMapsToItem(registry, BlockRegistry.SunmetalFleck,      ItemId.RawSunmetal);
            AssertBlockMapsToItem(registry, BlockRegistry.NiterstonePocket,   ItemId.SparkNiter);
            AssertBlockMapsToItem(registry, BlockRegistry.UmbraliteNode,      ItemId.RawUmbralite);
            AssertBlockMapsToItem(registry, BlockRegistry.StaropalGeode,      ItemId.StaropalShard);

            Assert.That(registry.Get(ItemId.ReedwoodPickaxe).DisplayKey, Is.EqualTo("item.reedwood_pickaxe.name"));
        }

        [Test]
        public void SharedDefaultRegistryIsStableAndMatchesFactoryContents()
        {
            ItemRegistry shared = ItemRegistry.Default;
            ItemRegistry factory = ItemRegistry.CreateDefault();

            Assert.That(ItemRegistry.Default, Is.SameAs(shared));
            Assert.That(shared.All.Count, Is.EqualTo(factory.All.Count));
            AssertBlockMapsToItem(shared, BlockRegistry.SmoothBranchwood, ItemId.SmoothBranchwood);
            Assert.That(shared.Get(ItemId.BuildTable).MaxStackSize, Is.EqualTo(ItemRegistry.StationStackSize));
        }

        [Test]
        public void ItemRegistryKeysItemsByCanonicalIdNotDisplayName()
        {
            var registry = new ItemRegistry();
            registry.Register(new ItemDefinition(new ItemId("test_first"), "Shared Display", ItemKind.Resource, maxStackSize: 1));
            registry.Register(new ItemDefinition(new ItemId("test_second"), "Shared Display", ItemKind.Resource, maxStackSize: 1));

            Assert.That(registry.TryGetByCanonicalId("test_first", out ItemDefinition first), Is.True);
            Assert.That(first.Id, Is.EqualTo(new ItemId("test_first")));
            Assert.That(first.DisplayKey, Is.EqualTo("item.test_first.name"));
            Assert.That(registry.TryGetByCanonicalId("Shared Display", out _), Is.False);
        }

        [Test]
        public void DefaultRegistryContainsCraftedSmeltingIntermediates()
        {
            ItemRegistry registry = ItemRegistry.CreateDefault();

            // Smelted bars and work parts are non-placeable crafted resource items (§9).
            foreach (ItemId id in new[]
            {
                ItemId.StoutPole, ItemId.FiberCord, ItemId.ReedFiber, ItemId.StoneRubble,
                ItemId.ClayLump, ItemId.GlassShard, ItemId.LumenDust, ItemId.EmbercoalBlock,
                ItemId.RosycopperBar, ItemId.PaletinBar, ItemId.BronzeBar, ItemId.IronrootBar,
                ItemId.SunmetalBar, ItemId.DeepsteelBar, ItemId.StarforgedCore,
            })
            {
                Assert.That(registry.TryGet(id, out ItemDefinition def), Is.True, $"Expected {id} to be registered.");
                Assert.That(def.Kind, Is.EqualTo(ItemKind.Resource));
                Assert.That(def.HasBlockMapping, Is.False, $"{id} should not be a placeable block item.");
            }
        }

        [Test]
        public void DefaultRegistryUsesRequiredStackSizesPerCategory()
        {
            ItemRegistry registry = ItemRegistry.CreateDefault();

            Assert.That(registry.Get(ItemId.MeadowTurf).MaxStackSize,    Is.EqualTo(ItemRegistry.BlockStackSize));
            Assert.That(registry.Get(ItemId.BranchwoodLog).MaxStackSize,  Is.EqualTo(ItemRegistry.BlockStackSize));
            Assert.That(registry.Get(ItemId.Embercoal).MaxStackSize,      Is.EqualTo(ItemRegistry.OreStackSize));
            Assert.That(registry.Get(ItemId.LumenCrystal).MaxStackSize,   Is.EqualTo(ItemRegistry.CrystalStackSize));
            Assert.That(registry.Get(ItemId.BuildTable).MaxStackSize,     Is.EqualTo(ItemRegistry.StationStackSize));
            Assert.That(registry.Get(ItemId.ClayKiln).MaxStackSize,       Is.EqualTo(ItemRegistry.StationStackSize));
            Assert.That(registry.Get(ItemId.StorageCrate).MaxStackSize,   Is.EqualTo(ItemRegistry.StorageContainerStackSize));
            Assert.That(registry.Get(ItemId.DeepLocker).MaxStackSize,     Is.EqualTo(ItemRegistry.StorageContainerStackSize));
            Assert.That(registry.Get(ItemId.Bedroll).MaxStackSize,        Is.EqualTo(ItemRegistry.BlockStackSize));
            Assert.That(registry.Get(ItemId.ReedwoodAxe).MaxStackSize, Is.EqualTo(ItemRegistry.ToolStackSize));
            Assert.That(registry.Get(ItemId.ReedwoodMallet).MaxStackSize, Is.EqualTo(ItemRegistry.ToolStackSize));
            Assert.That(registry.Get(ItemId.ReedwoodPickaxe).MaxStackSize, Is.EqualTo(ItemRegistry.ToolStackSize));
            Assert.That(registry.Get(ItemId.FieldBandage).MaxStackSize,   Is.EqualTo(ItemRegistry.FieldBandageStackSize));
            Assert.That(registry.Get(ItemId.RawMorsel).Kind,              Is.EqualTo(ItemKind.Resource));
            Assert.That(registry.Get(ItemId.BerryMash).Kind,              Is.EqualTo(ItemKind.Consumable));
            Assert.That(registry.Get(ItemId.Flatbread).MaxStackSize,      Is.EqualTo(ItemRegistry.FoodStackSize));
            Assert.That(registry.Get(ItemId.CookedMorsel).MaxStackSize,   Is.EqualTo(ItemRegistry.FoodStackSize));
            Assert.That(registry.Get(ItemId.TrailRation).MaxStackSize,    Is.EqualTo(ItemRegistry.FoodStackSize));
        }

        [Test]
        public void DefaultInventoryHasFortyFourSlotsAndTenHotbarSlots()
        {
            var inventory = new Inventory(ItemRegistry.CreateDefault());

            Assert.That(inventory.SlotCount, Is.EqualTo(Inventory.DefaultSlotCount));
            Assert.That(inventory.SlotCount, Is.EqualTo(44));
            Assert.That(inventory.HotbarSlotCount, Is.EqualTo(Inventory.DefaultHotbarSlotCount));
            Assert.That(inventory.HotbarSlotCount, Is.EqualTo(10));
            Assert.That(Enumerable.Range(0, inventory.SlotCount).All(slot => inventory.GetSlot(slot).IsEmpty), Is.True);
        }

        [Test]
        public void MovePreservesStockAndEquipmentAcrossBeltAndPack()
        {
            var bag = new Inventory();
            var stack = new ItemStack(ItemId.WorkPlank, 5, ItemId.ClayLump);
            bag.SetSlot(0, stack);
            bag.SetSlot(1, new ItemStack(ItemId.BerryCluster, 1));
            bag.RestoreHands(0, 1);
            Assert.That(bag.Move(0, 1, 5), Is.EqualTo(InventoryMove.Swap));
            Assert.That((bag.LeftSlot, bag.RightSlot), Is.EqualTo((1, 0)));
            Assert.That(bag.Move(1, 2, 2), Is.EqualTo(InventoryMove.Split));
            Assert.That(bag.LeftSlot, Is.EqualTo(1));
            Assert.That(bag.GetSlot(2).ContentId, Is.EqualTo(ItemId.ClayLump));
            var revision = bag.Revision;
            foreach (var amount in new[] { -1, 0, 4, int.MaxValue })
                Assert.That(bag.Move(1, 2, amount), Is.EqualTo(InventoryMove.Refused));
            Assert.That(bag.Move(1, 0, 1), Is.EqualTo(InventoryMove.Refused));
            Assert.That(bag.Move(1, 1, 3), Is.EqualTo(InventoryMove.Refused));
            Assert.That(bag.Revision, Is.EqualTo(revision));
            Assert.That(bag.Move(1, 2, 3), Is.EqualTo(InventoryMove.Merge));
            Assert.That(bag.LeftSlot, Is.EqualTo(2));
            Assert.That(bag.GetSlot(2), Is.EqualTo(stack));
            Assert.That(bag.Move(2, 43, 5), Is.EqualTo(InventoryMove.Move));
            Assert.That((bag.LeftSlot, bag.RightSlot), Is.EqualTo((-1, 0)));
            Assert.That(bag.Move(43, 11, 5), Is.EqualTo(InventoryMove.Move));
            Assert.That(bag.GetSlot(11), Is.EqualTo(stack));
            Assert.That(bag.CountOf(ItemId.WorkPlank), Is.EqualTo(5));
        }

        [Test]
        public void SwapSlotsExchangesStacksWithoutChangingCounts()
        {
            var inventory = new Inventory(ItemRegistry.CreateDefault(), slotCount: 4, hotbarSlotCount: 2);
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 4));
            inventory.SetSlot(3, new ItemStack(ItemId.FieldBandage, 2));

            inventory.SwapSlots(0, 3);

            Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.FieldBandage, 2)));
            Assert.That(inventory.GetSlot(3), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 4)));
        }

        [Test]
        public void AddMergesIntoPartialStacksBeforeUsingEmptySlots()
        {
            var inventory = new Inventory(ItemRegistry.CreateDefault(), slotCount: 3, hotbarSlotCount: 1);
            inventory.SetSlot(1, new ItemStack(ItemId.LooseLoam, 95));

            ItemStack leftover = inventory.Add(new ItemStack(ItemId.LooseLoam, 10));

            Assert.That(leftover.IsEmpty, Is.True);
            Assert.That(inventory.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.LooseLoam, 99)));
            Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.LooseLoam, 6)));
            Assert.That(inventory.GetSlot(2).IsEmpty, Is.True);
        }

        [Test]
        public void AddDoesNotMergeStacksWithDurability()
        {
            var inventory = new Inventory(ItemRegistry.CreateDefault(), slotCount: 3, hotbarSlotCount: 1);
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 2).WithDurability(5));
            inventory.SetSlot(1, new ItemStack(ItemId.BranchwoodLog, 2));

            ItemStack leftover = inventory.Add(new ItemStack(ItemId.BranchwoodLog, 2).WithDurability(5));

            Assert.That(leftover.IsEmpty, Is.True);
            Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 2).WithDurability(5)));
            Assert.That(inventory.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 2)));
            Assert.That(inventory.GetSlot(2), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 2).WithDurability(5)));
        }

        [Test]
        public void AddReturnsLeftoverWhenInventoryCannotFitFullStack()
        {
            var inventory = new Inventory(ItemRegistry.CreateDefault(), slotCount: 2, hotbarSlotCount: 1);
            inventory.SetSlot(0, new ItemStack(ItemId.MeadowTurf, 99));
            inventory.SetSlot(1, new ItemStack(ItemId.MeadowTurf, 95));

            ItemStack leftover = inventory.Add(new ItemStack(ItemId.MeadowTurf, 10));

            Assert.That(leftover, Is.EqualTo(new ItemStack(ItemId.MeadowTurf, 6)));
            Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.MeadowTurf, 99)));
            Assert.That(inventory.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.MeadowTurf, 99)));
        }

        [Test]
        public void TryAddAllReturnsFalseAndLeavesInventoryUnchangedWhenCapacityIsInsufficient()
        {
            var inventory = new Inventory(ItemRegistry.CreateDefault(), slotCount: 1, hotbarSlotCount: 1);
            inventory.SetSlot(0, new ItemStack(ItemId.LooseLoam, 94));

            bool added = inventory.TryAddAll(new ItemStack(ItemId.LooseLoam, 10));

            Assert.That(added, Is.False);
            Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.LooseLoam, 94)));
        }

        [Test]
        public void SplitSlotRemovesRequestedCountAndLeavesRemainder()
        {
            var inventory = new Inventory(ItemRegistry.CreateDefault());
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 20));

            ItemStack split = inventory.SplitSlot(0, 7);

            Assert.That(split, Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 7)));
            Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 13)));

            ItemStack remainder = inventory.SplitSlot(0, 13);

            Assert.That(remainder, Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 13)));
            Assert.That(inventory.GetSlot(0).IsEmpty, Is.True);
        }

        [Test]
        public void RemoveConsumesExactCountAcrossStacksOrLeavesInventoryUnchanged()
        {
            var inventory = new Inventory(ItemRegistry.CreateDefault());
            inventory.SetSlot(0, new ItemStack(ItemId.LooseLoam, 5));
            inventory.SetSlot(1, new ItemStack(ItemId.LooseLoam, 10));

            bool removed = inventory.Remove(ItemId.LooseLoam, 12);

            Assert.That(removed, Is.True);
            Assert.That(inventory.GetSlot(0).IsEmpty, Is.True);
            Assert.That(inventory.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.LooseLoam, 3)));

            bool removedTooMuch = inventory.Remove(ItemId.LooseLoam, 4);

            Assert.That(removedTooMuch, Is.False);
            Assert.That(inventory.GetSlot(0).IsEmpty, Is.True);
            Assert.That(inventory.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.LooseLoam, 3)));
        }

        [Test]
        public void InventoryValidatesInvalidCountsStackSizesAndUnknownItems()
        {
            var inventory = new Inventory(ItemRegistry.CreateDefault());

            Assert.Throws<ArgumentOutOfRangeException>(() => new ItemStack(ItemId.BranchwoodLog, 0));
            Assert.Throws<ArgumentException>(() => new ItemStack(ItemId.None, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Inventory(ItemRegistry.CreateDefault(), Inventory.MaxSlotCount + 1, hotbarSlotCount: 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => inventory.Remove(ItemId.BranchwoodLog, 0));
            Assert.Throws<KeyNotFoundException>(() => inventory.Add(new ItemStack(new ItemId("unknown_item_test_999"), 1)));
            Assert.Throws<InvalidOperationException>(() => inventory.SetSlot(0, new ItemStack(ItemId.ReedwoodPickaxe, 2)));
        }

        static void AssertBlockMapsToItem(ItemRegistry registry, BlockId blockId, ItemId itemId)
        {
            Assert.That(registry.TryGetItemForBlock(blockId, out ItemDefinition definition), Is.True);
            Assert.That(definition.Id, Is.EqualTo(itemId));
        }
    }
}
