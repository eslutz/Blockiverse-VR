using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class LanternFuelEditModeTests
    {
        static readonly BlockPosition Cell = new(5, 4, 5);

        [TestCase(WorldDifficulty.Hard, 0.5)]
        [TestCase(WorldDifficulty.Normal, 0.75)]
        [TestCase(WorldDifficulty.Easy, 1.0)]
        public void AllChargesBurnForExactLitDaysAcrossCalendars(WorldDifficulty difficulty, double woodDays)
        {
            foreach (int day in new[] { SimulationTime.LegacyTicksPerDay, SimulationTime.TicksPerDay })
            foreach (var (fuel, multiple) in new[] { (ItemId.WorkPlank, 1), (ItemId.Embercoal, 3), (ItemId.LanternOil, 6) })
            {
                int duration = (int)(woodDays * day * multiple);
                Assert.That(LanternFuel.TryAdd(LanternFuel.Capacity, LanternSupplies.Charge(fuel), out int state), Is.True);
                Assert.That(LanternFuel.RemainingTicks(state, difficulty, day), Is.EqualTo(duration));
                int last = LanternFuel.Burn(state, duration - 1, difficulty, day);
                Assert.That(LanternFuel.IsEmpty(last), Is.False);
                Assert.That(LanternFuel.Burn(last, 1, difficulty, day), Is.EqualTo(LanternFuel.Capacity));
                Assert.That(LanternFuel.Burn(state, int.MaxValue, difficulty, day), Is.EqualTo(LanternFuel.Capacity));
            }
        }

        [Test]
        public void GeneratedLanternBurnsUnderwaterWithoutLosingProvenanceAndCanRelight()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 8);
            world.SetBlock(Cell, BlockRegistry.Lantern, false, LightSources.Generated);
            world.SetBlock(Cell + new BlockPosition(0, 1, 0), BlockRegistry.Brine);
            var index = new VoxelEmitterIndex(world, BlockRegistry.Default);
            int changes = 0;
            world.BlockChanged += change => { index.ApplyChange(change); changes++; };
            Assert.That(index.Count, Is.EqualTo(1));
            LanternFuel.Advance(world, Cell, 1);
            Assert.That(changes, Is.Zero);
            int left = LanternFuel.RemainingTicks(world.GetBlockState(Cell), world.Difficulty, world.DayTicks);
            LanternFuel.Advance(world, Cell, left - 1);
            Assert.That(index.Count, Is.EqualTo(1));
            LanternFuel.Advance(world, Cell, 1);
            Assert.That(changes, Is.EqualTo(2), "Only low and empty transitions should publish.");
            Assert.That(index.Count, Is.Zero);
            Assert.That(world.GetBlockState(Cell), Is.EqualTo(LightSources.Generated | LanternFuel.Capacity));
            Assert.That(LanternFuel.TopOff(world, Cell), Is.True);
            Assert.That(world.GetBlockState(Cell), Is.EqualTo(LightSources.Generated));
            Assert.That(index.Count, Is.EqualTo(1));
            Assert.That(LanternFuel.TopOff(world, Cell), Is.False);
        }

        [Test]
        public void RefillUsesOneMatchingUnitAndNeverWastesOverflowOrMintsGeneratedFlags()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 8);
            var bag = new Inventory();
            var item = new ItemStack(ItemId.Lantern, 1).WithDurability(LanternFuel.StarterState);
            bag.SetSlot(12, item);
            bag.SetSlot(2, new ItemStack(ItemId.Embercoal, 3));
            bag.SetSlot(3, new ItemStack(ItemId.LanternOil, 1));
            Assert.That(LanternSupplies.TryRefuel(bag, 12, 3, world, Cell), Is.False);
            Assert.That(bag.GetSlot(3).Count, Is.EqualTo(1));
            Assert.That(LanternSupplies.TryRefuel(bag, 12, 2, world, Cell), Is.True);
            Assert.That(bag.GetSlot(12).Durability, Is.EqualTo(LanternFuel.StarterState - LanternFuel.Coal));
            Assert.That(LanternSupplies.TryRefuel(bag, 12, 2, world, Cell), Is.False);
            Assert.That(bag.GetSlot(2).Count, Is.EqualTo(2));
            Assert.That(LanternSupplies.TryRefuel(bag, -1, 3, world, Cell), Is.False);
            world.SetBlock(Cell, BlockRegistry.Lantern, false, LightSources.Generated | LanternFuel.Capacity);
            Assert.That(LanternSupplies.TryRefuel(bag, -1, 3, world, Cell), Is.True);
            Assert.That(bag.GetSlot(3).IsEmpty, Is.True);
            Assert.That(world.GetBlockState(Cell), Is.EqualTo(LightSources.Generated));
            Assert.That(BlockState.ValidForReplay(BlockRegistry.Lantern, LightSources.Generated | 1, BlockRegistry.Default), Is.False);
            Assert.That(BlockState.ForPlacement(BlockRegistry.Lantern, BlockRegistry.Default, LightSources.Generated), Is.Zero);
        }

        [Test]
        public void HarvestAndSavePreserveSpentChargeButDoNotTransferSettlementIdentity()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 8);
            var bag = new Inventory();
            world.SetBlock(Cell, BlockRegistry.Lantern, false, LightSources.Generated | LanternFuel.StarterState);
            var service = new ResourceHarvestService();
            var harvest = service.TryHarvest(world, bag, Cell, ItemStack.Empty);
            Assert.That(harvest.Succeeded, Is.True);
            var lamp = bag.GetSlot(bag.FindFirstSlot(ItemId.Lantern));
            Assert.That(lamp.Durability, Is.EqualTo(LanternFuel.StarterState));
            Assert.That(service.RollHarvestDrops(harvest)[0], Is.EqualTo(lamp));
            Assert.That(WorldSaveStateMapper.FromSavedSlot(WorldSaveStateMapper.ToSavedSlot(lamp)), Is.EqualTo(lamp));
            var forged = lamp.WithDurability(LightSources.Generated);
            Assert.That(WorldSaveStateMapper.FromSavedSlot(WorldSaveStateMapper.ToSavedSlot(forged)).IsEmpty, Is.True);
        }

        [TestCase(CraftingStation.ClayKiln)]
        [TestCase(CraftingStation.BellowsForge)]
        public void StationInputsCannotConcealQuestRewards(CraftingStation station)
        {
            var reward = new ItemStack(ItemId.EverlightLantern, 1);
            var model = new SmeltingStationModel(station, SmeltingStationModel.InputSlotCountFor(station));
            Assert.That(StationTransfer.Destinations(station, reward.ItemId), Is.EqualTo(StationWell.None));
            Assert.That(model.TryDepositInput(reward), Is.False);
            Assert.That(model.TryDepositFuel(reward), Is.False);
            Assert.That(model.GetInput(0).IsEmpty, Is.True);
            Assert.That(model.Fuel.IsEmpty, Is.True);
        }

        [Test]
        public void OnlyAGuestHeldLampCanDriftWithinOneUpdateAndNeverRefundFuel()
        {
            var bag = new Inventory();
            var storage = new Inventory();
            var mirror = new ItemStack(ItemId.Lantern, 1).WithDurability(LanternFuel.StarterState);
            var actual = mirror.WithDurability(LanternFuel.Burn(mirror.Durability, 1,
                WorldDifficulty.Hard, SimulationTime.TicksPerDay));
            bag.SetSlot(0, actual);
            SurvivalCommandFailureReason Deposit(ItemStack expected, bool allow = true) =>
                InventoryTransfer.Move(ItemRegistry.Default, bag, storage, true, 0, expected, allow);

            Assert.That(Deposit(mirror, false), Is.EqualTo(SurvivalCommandFailureReason.InvalidTransfer));
            Assert.That(Deposit(mirror.WithDurability(0)), Is.EqualTo(SurvivalCommandFailureReason.InvalidTransfer));
            Assert.That(Deposit(mirror.WithDurability(actual.Durability + 2)), Is.EqualTo(SurvivalCommandFailureReason.InvalidTransfer));
            Assert.That(Deposit(mirror.WithContent(ItemId.Embercoal)), Is.EqualTo(SurvivalCommandFailureReason.InvalidTransfer));
            Assert.That(Deposit(mirror), Is.EqualTo(SurvivalCommandFailureReason.None));
            Assert.That(storage.GetSlot(0), Is.EqualTo(actual));
            Assert.That(bag.GetSlot(0).IsEmpty, Is.True);
            Assert.That(InventoryTransfer.Move(ItemRegistry.Default, bag, storage, false, 0, mirror, true),
                Is.EqualTo(SurvivalCommandFailureReason.SharedCrateEmpty));
        }

        [Test]
        public void PlankTargetsLanternBeforePlacingButOnlyWithinReach()
        {
            var context = new UseContext { Block = BlockRegistry.Lantern, Solid = BlockRegistry.Lantern,
                Held = new ItemStack(ItemId.WorkPlank, 1), GroundState = LanternFuel.Capacity };
            Assert.That(UseVerbResolver.Resolve(context).Trigger, Is.EqualTo(UseVerb.Refuel));
            context.OutsideReach = true;
            Assert.That(UseVerbResolver.Resolve(context).Trigger, Is.Not.EqualTo(UseVerb.Refuel));
        }
    }
}
