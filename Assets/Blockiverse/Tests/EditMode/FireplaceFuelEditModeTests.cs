using System;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class FireplaceFuelEditModeTests
    {
        static readonly BlockPosition Cell = new(5, 4, 5);
        static VoxelWorld World() => new(new WorldBounds(32, 32, 32), 16, 6401);

        [TestCase(WorldDifficulty.Hard, 3d, 7d)]
        [TestCase(WorldDifficulty.Normal, 4.5d, 10.5d)]
        [TestCase(WorldDifficulty.Easy, 6d, 14d)]
        public void WoodAndCoalLastExactFullCalendarDays(WorldDifficulty difficulty, double wood, double coal)
        {
            foreach (int day in new[] { SimulationTime.LegacyTicksPerDay, SimulationTime.TicksPerDay })
            foreach (var (fuel, days) in new[] { (ItemId.WorkPlank, wood), (ItemId.Embercoal, coal) })
            {
                int ticks = (int)(day * days);
                Assert.That(FireplaceFuel.TryAdd(0, LanternSupplies.FireplaceCharge(fuel), out int state), Is.True);
                Assert.That(FireplaceFuel.RemainingTicks(state, difficulty, day), Is.EqualTo(ticks));
                int afterDay = FireplaceFuel.Burn(state, day, difficulty, day);
                int final = FireplaceFuel.Burn(afterDay, ticks - day - 1, difficulty, day);
                Assert.That(FireplaceFuel.Lit(final), Is.True);
                Assert.That(FireplaceFuel.Percent(final), Is.EqualTo(1));
                Assert.That(FireplaceFuel.Burn(final, 1, difficulty, day), Is.EqualTo(FireplaceFuel.EmptyState));
                Assert.That(FireplaceFuel.Burn(state, int.MaxValue, difficulty, day), Is.EqualTo(FireplaceFuel.EmptyState));
            }
        }

        [Test]
        public void FuelTakesPriorityOverPlacementAndColdHearthCannotCook()
        {
            var world = World();
            world.SetBlock(Cell, BlockRegistry.Fireplace, true, FireplaceFuel.EmptyState);
            var c = new UseContext { Block = BlockRegistry.Fireplace, Solid = BlockRegistry.Fireplace,
                SelectedBlock = BlockRegistry.WorkPlank, CanPlace = true, Held = new ItemStack(ItemId.WorkPlank, 1) };
            Assert.That(UseVerbResolver.Resolve(c).Trigger, Is.EqualTo(UseVerb.Refuel));
            c.Held = new ItemStack(ItemId.Embercoal, 1);
            Assert.That(UseVerbResolver.Resolve(c).Trigger, Is.EqualTo(UseVerb.Refuel));
            c.OutsideReach = true;
            Assert.That(UseVerbResolver.Resolve(c).Trigger, Is.Not.EqualTo(UseVerb.Refuel));
            c.OutsideReach = false;
            c.Held = new ItemStack(ItemId.LanternOil, 1);
            Assert.That(UseVerbResolver.Resolve(c).Hint, Is.EqualTo(UseHint.NeedsFuel));
            Assert.That(StationProximity.ValidateClaim(world, Cell, CraftingStation.Campfire), Is.False);

            var bag = new Inventory();
            bag.SetSlot(0, new ItemStack(ItemId.WorkPlank, 3));
            bag.SetSlot(1, new ItemStack(ItemId.Embercoal, 1));
            bag.SetSlot(2, new ItemStack(ItemId.LanternOil, 1));
            bag.SetSlot(3, new ItemStack(ItemId.Fireplace, 1));
            bag.SetSlot(10, new ItemStack(ItemId.Embercoal, 1));
            bool Fuel(int slot) => LanternSupplies.TryRefuel(bag, LanternSupplies.PlacedFireplace, slot, world, Cell);
            Assert.That(LanternSupplies.TryRefuel(bag, LanternSupplies.PlacedLantern, 0, world, Cell), Is.False);
            Assert.That(bag.CountOf(ItemId.WorkPlank), Is.EqualTo(3));
            Assert.That(world.GetBlockState(Cell), Is.EqualTo(FireplaceFuel.EmptyState));
            Assert.That(Fuel(2), Is.False);
            Assert.That(Fuel(10), Is.False, "Placed fixtures require a belt slot.");
            Assert.That(LanternSupplies.TryRefuel(bag, 3, 0, world, Cell), Is.False, "Carried fireplaces store no fuel.");
            Assert.That(Fuel(0), Is.True);
            Assert.That(Fuel(0), Is.True);
            Assert.That(Fuel(0), Is.False, "No waste when an entire charge would not fit.");
            Assert.That(Fuel(1), Is.False);
            Assert.That(bag.CountOf(ItemId.WorkPlank), Is.EqualTo(1));
            Assert.That(bag.CountOf(ItemId.Embercoal), Is.EqualTo(2));
            Assert.That(bag.CountOf(ItemId.LanternOil), Is.EqualTo(1));
            c.GroundState = world.GetBlockState(Cell);
            c.Held = default;
            Assert.That(UseVerbResolver.Resolve(c).Trigger, Is.EqualTo(UseVerb.OpenStation));
            Assert.That(StationProximity.ValidateClaim(world, Cell, CraftingStation.Campfire), Is.True);
            Assert.That(CraftingRecipeBook.Default.TryGetByOutput(ItemId.Flatbread, out var bread), Is.True);
            bag.SetSlot(4, new ItemStack(ItemId.GrainBundle, 2));
            Assert.That(StationProximity.TryGetActiveStation(world, Cell, out var station), Is.True);
            Assert.That(CraftingService.TryCraft(bag, bread, station).Succeeded, Is.True);
            FireplaceFuel.Advance(world, Cell, int.MaxValue);
            Assert.That(StationProximity.ValidateClaim(world, Cell, CraftingStation.Campfire), Is.False);
            Assert.That(Fuel(1), Is.True);
            Assert.That(world.GetBlockState(Cell), Is.EqualTo(FireplaceFuel.FullState));
            Assert.That(FireplaceFuel.Percent(world.GetBlockState(Cell)), Is.EqualTo(100));
        }

        [Test]
        public void GuestIsOfferedFuelOnlyWhenTheEntireChargeFits()
        {
            var world = World();
            var c = new UseContext { Block = BlockRegistry.Fireplace, Solid = BlockRegistry.Fireplace,
                MirroredFuel = true, GroundState = FireplaceFuel.FullState, Held = new ItemStack(ItemId.WorkPlank, 1) };
            Assert.That(UseVerbResolver.Resolve(c).Trigger, Is.EqualTo(UseVerb.OpenStation));

            int limit = FireplaceFuel.FullState - FireplaceFuel.Wood;
            int tick = FireplaceFuel.FullState - FireplaceFuel.Burn(FireplaceFuel.FullState, 1, world.Difficulty, world.DayTicks);
            c.GroundState = limit + tick;
            Assert.That(UseVerbResolver.Resolve(c).Trigger, Is.EqualTo(UseVerb.OpenStation));
            world.SetBlock(Cell, BlockRegistry.Fireplace, true, c.GroundState);
            world.BlockChanged += change => c.GroundState = change.NewState;
            FireplaceFuel.Advance(world, Cell, 1);
            Assert.That(FireplaceFuel.Percent(limit + tick), Is.EqualTo(FireplaceFuel.Percent(limit)));
            Assert.That(c.GroundState, Is.EqualTo(limit), "Publish the newly available action within the same percentage.");
            Assert.That(UseVerbResolver.Resolve(c).Trigger, Is.EqualTo(UseVerb.Refuel));
            c.Held = new ItemStack(ItemId.Embercoal, 1);
            Assert.That(UseVerbResolver.Resolve(c).Trigger, Is.EqualTo(UseVerb.OpenStation));
            FireplaceFuel.Advance(world, Cell, int.MaxValue);
            Assert.That(UseVerbResolver.Resolve(c).Trigger, Is.EqualTo(UseVerb.Refuel));
        }

        [Test]
        public void FireplaceTracksLiveLightAndCookingWithoutKeeperServiceOrHarvestedFuel()
        {
            var world = World();
            var registry = BlockRegistry.Default;
            Assert.That(LightSources.Get(BlockRegistry.Fireplace), Is.EqualTo(LightSources.Fire));
            Assert.That(LightSources.IsFixture(BlockRegistry.Fireplace), Is.False);
            Assert.That(registry.Get(BlockRegistry.Chimney).HasGroundCollider, Is.True);
            Assert.That(registry.Get(BlockRegistry.Chimney).BlocksLight, Is.True);
            var emitter = new VoxelEmitterIndex(world, registry);
            int events = 0;
            world.BlockChanged += edit => { emitter.ApplyChange(edit); ++events; };
            new SetBlockCommand(Cell, BlockRegistry.Fireplace).Execute(world);
            Assert.That(VoxelLightSampler.EmitterOffset(world, registry, Cell, BlockRegistry.Fireplace),
                Is.EqualTo(new Vector3(.5f, .45f, .5f)));
            Assert.That(emitter.Contains(Cell), Is.True);
            Assert.That(world.Fireplaces().MoveNext(), Is.True);
            Assert.That(world.Lanterns().MoveNext(), Is.False);
            Assert.That(LanternFuel.TopOff(world, Cell), Is.False);
            FireplaceFuel.Advance(world, Cell, 1);
            Assert.That(events, Is.EqualTo(1), "A one-tick burn must not publish a mesh change.");
            FireplaceFuel.Advance(world, Cell, int.MaxValue);
            Assert.That(emitter.Contains(Cell), Is.False);
            Assert.That(events, Is.EqualTo(2));
            world.SetBlock(Cell, BlockRegistry.Fireplace, true, FireplaceFuel.FullState);
            Assert.That(emitter.Contains(Cell), Is.True);

            var bag = new Inventory();
            var harvest = new ResourceHarvestService().TryHarvest(world, bag, Cell,
                ItemRegistry.Default.CreateItemStack(ItemId.FlintMallet));
            Assert.That(harvest.Succeeded, Is.True);
            Assert.That(bag.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.Fireplace, 1)));
            Assert.That(emitter.Contains(Cell), Is.False);
            Assert.That(world.Fireplaces().MoveNext(), Is.False);
            Assert.That(LanternSupplies.Valid(bag.GetSlot(0).WithDurability(FireplaceFuel.FullState)), Is.False);
            world.SetBlock(Cell, BlockRegistry.Campfire);
            Assert.That(StationProximity.ValidateClaim(world, Cell, CraftingStation.Campfire), Is.True);
            Assert.That(emitter.Contains(Cell), Is.True);
        }

        [Test]
        public void GeneratedFireplaceRemainsSpentAcrossStreamingAndStateOnlySnapshots()
        {
            var world = World();
            var cell = new BlockPosition(-3, 4, 5);
            void LoadColumn()
            {
                var column = World();
                column.LoadFrontierColumn(-1, 0);
                column.SetBlock(cell, BlockRegistry.Fireplace, false, FireplaceFuel.FullState);
                world.AdoptFrontierColumn(column, -1, 0);
                world.ReapplyChanges(-1, 0);
            }
            LoadColumn();
            Assert.That(world.GetBlockState(cell), Is.EqualTo(FireplaceFuel.FullState));
            FireplaceFuel.Advance(world, cell, int.MaxValue);
            Assert.That(world.UnloadFrontierColumn(-1, 0), Is.True);
            Assert.That(world.Fireplaces().MoveNext(), Is.False);
            LoadColumn();
            Assert.That(world.Fireplaces().MoveNext(), Is.True);
            Assert.That(world.SnapshotChanges().Single().Position, Is.EqualTo(cell));
            var snapshot = new WorldSaveService().CaptureSnapshot("inspection", "fuel", world);
            Assert.That(snapshot.ChangedBlocks.Single().State, Is.EqualTo(FireplaceFuel.EmptyState));
            Assert.That(StationProximity.ValidateClaim(world, cell, CraftingStation.Campfire), Is.False);
        }

        [TestCase(-1)]
        [TestCase(1)]
        [TestCase(FireplaceFuel.FullState + 2)]
        [TestCase(LightSources.Generated)]
        public void ForgedChargeIsRejectedAtReplayAndSnapshot(int state)
        {
            var world = World();
            Assert.That(FireplaceFuel.Lit(state), Is.False);
            Assert.That(FireplaceFuel.TryAdd(state, FireplaceFuel.Wood, out _), Is.False);
            Assert.That(BlockState.ValidForReplay(BlockRegistry.Fireplace, state, BlockRegistry.Default), Is.False);
            world.SetBlock(Cell, BlockRegistry.Fireplace, true, state);
            Assert.Throws<InvalidOperationException>(() =>
                new WorldSaveService().CaptureSnapshot("inspection", "invalid", world));
        }
    }
}
