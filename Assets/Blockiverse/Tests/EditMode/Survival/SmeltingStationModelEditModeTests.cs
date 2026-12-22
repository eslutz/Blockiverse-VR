using System.Collections.Generic;
using Blockiverse.Survival;
using NUnit.Framework;

namespace Blockiverse.Tests.Survival.EditMode
{
    public sealed class SmeltingStationModelEditModeTests
    {
        static SmeltingStationModel CreateKiln(out ItemRegistry registry)
        {
            registry = ItemRegistry.CreateDefault();
            return new SmeltingStationModel(CraftingStation.ClayKiln, inputSlotCount: 1, CraftingRecipeBook.CreateDefault(registry), registry);
        }

        [TestCase(0, false)]
        [TestCase(1, false)]
        [TestCase(160, false)]
        [TestCase(160, true)]
        public void OverlappingRecipesWaitForChoiceWithoutSpendingFuel(int delay, bool pigmentFirst)
        {
            var kiln = new SmeltingStationModel(CraftingStation.ClayKiln, 2);
            var clay = new ItemStack(ItemId.ClayLump, 4);
            var pigment = new ItemStack(ItemId.PottersOchre, 1);
            kiln.TryDepositFuel(new ItemStack(ItemId.Embercoal, 1));
            Assert.That(kiln.TryDepositInput(pigmentFirst ? pigment : clay), Is.True);
            kiln.Tick(delay);
            Assert.That(kiln.Fuel.Count, Is.EqualTo(1));
            Assert.That(kiln.TryDepositInput(pigmentFirst ? clay : pigment), Is.True);
            var recipe = CraftingRecipeBook.Default.GetByOutput(ItemId.PaintedTile);
            kiln.Tick(recipe.TimeTicks);
            Assert.That(kiln.Output, Is.EqualTo(recipe.Output));
        }

        [Test]
        public void ExplicitBatchSurvivesSnapshotAndRepeatsUntilDepleted()
        {
            var kiln = new SmeltingStationModel(CraftingStation.ClayKiln, 2);
            kiln.TryDepositInput(new ItemStack(ItemId.ClayLump, 4));
            kiln.TryDepositFuel(new ItemStack(ItemId.Embercoal, 2));
            Assert.That(kiln.RequiresChoice, Is.True);
            Assert.That(kiln.TryChoose(ItemId.PaintedTile), Is.False);
            Assert.That(kiln.TryChoose(ItemId.FiredBrick), Is.True);
            Assert.That(kiln.TryChoose(ItemId.FiredBrick), Is.False);
            var reload = new SmeltingStationModel(kiln.StationType, 2);
            reload.ApplyHostSnapshot(new[] { kiln.GetInput(0) }, kiln.Fuel, kiln.Output, kiln.ActiveRecipe, 0);
            reload.Tick(2 * kiln.RequiredTicks);
            Assert.That(reload.Output, Is.EqualTo(new ItemStack(ItemId.FiredBrick, 2)));
            Assert.That(reload.IsActive, Is.False);
        }

        [Test]
        public void EveryTimedRecipeFitsItsRuntimeStationAndProducesTheListedOutput()
        {
            int checkedRecipes = 0;
            foreach (CraftingRecipe recipe in CraftingRecipeBook.Default.All)
            {
                if (recipe.TimeTicks <= 0)
                    continue;
                checkedRecipes++;
                var model = new SmeltingStationModel(recipe.RequiredStation,
                    SmeltingStationModel.InputSlotCountFor(recipe.RequiredStation));
                string output = recipe.Output.ItemId.Value;
                foreach (ItemStack ingredient in recipe.AggregatedIngredients)
                    for (int n = 0; n < ingredient.Count; n++)
                        Assert.That(model.TryDepositInput(ingredient.WithCount(1)), Is.True, output);
                var fuel = new ItemStack(ItemId.Embercoal, SmeltingModel.FuelUnitsRequired(
                    recipe.TimeTicks, ItemId.Embercoal, recipe.RequiredStation));
                Assert.That(model.TryDepositFuel(fuel), Is.True, output);
                if (model.RequiresChoice)
                    Assert.That(model.TryChoose(recipe.Output.ItemId), Is.True, output);
                model.Tick(recipe.TimeTicks - 1);
                Assert.That(model.Output.IsEmpty, Is.True, output);
                model.Tick(1);
                Assert.That(model.CollectOutput(), Is.EqualTo(recipe.Output), output);
                Assert.That(model.Fuel.IsEmpty, Is.True, output);
                for (int index = 0; index < model.InputSlotCount; index++)
                    Assert.That(model.GetInput(index).IsEmpty, Is.True, output);
            }
            Assert.That(checkedRecipes, Is.GreaterThan(10));
        }

        [Test]
        public void KilnCraftsFiredBrickAfterItsDurationConsumingInputAndFuel()
        {
            SmeltingStationModel kiln = CreateKiln(out _);
            kiln.SetInput(0, new ItemStack(ItemId.ClayLump, 2));
            kiln.SetFuel(new ItemStack(ItemId.Embercoal, 1));

            kiln.Tick(8 * SmeltingModel.TicksPerSecond);

            Assert.That(kiln.Output, Is.EqualTo(new ItemStack(ItemId.FiredBrick, 1)));
            Assert.That(kiln.GetInput(0).IsEmpty, Is.True);
            Assert.That(kiln.Fuel.IsEmpty, Is.True);
            Assert.That(kiln.IsActive, Is.False);
        }

        [Test]
        public void KilnDoesNotCompleteBeforeItsDuration()
        {
            SmeltingStationModel kiln = CreateKiln(out _);
            kiln.SetInput(0, new ItemStack(ItemId.ClayLump, 2));
            kiln.SetFuel(new ItemStack(ItemId.Embercoal, 1));

            kiln.Tick(8 * SmeltingModel.TicksPerSecond - 1);

            Assert.That(kiln.IsActive, Is.True);
            Assert.That(kiln.Output.IsEmpty, Is.True);
            Assert.That(kiln.ProgressTicks, Is.EqualTo(8 * SmeltingModel.TicksPerSecond - 1));
        }

        [Test]
        public void KilnAutoContinuesWhileInputsAndFuelRemain()
        {
            SmeltingStationModel kiln = CreateKiln(out _);
            kiln.SetInput(0, new ItemStack(ItemId.ClayLump, 4));
            kiln.SetFuel(new ItemStack(ItemId.Embercoal, 2));

            kiln.Tick(16 * SmeltingModel.TicksPerSecond);

            Assert.That(kiln.Output, Is.EqualTo(new ItemStack(ItemId.FiredBrick, 2)));
            Assert.That(kiln.GetInput(0).IsEmpty, Is.True);
        }

        [Test]
        public void StationWithoutFuelDoesNotStart()
        {
            SmeltingStationModel kiln = CreateKiln(out _);
            kiln.SetInput(0, new ItemStack(ItemId.ClayLump, 2));

            Assert.That(kiln.TryBeginCraft(), Is.False);
            kiln.Tick(1000);
            Assert.That(kiln.IsActive, Is.False);
            Assert.That(kiln.Output.IsEmpty, Is.True);
        }

        [Test]
        public void TryDepositInputMergesIntoMatchingSlot()
        {
            SmeltingStationModel kiln = CreateKiln(out _);

            Assert.That(kiln.TryDepositInput(new ItemStack(ItemId.ClayLump, 2)), Is.True);
            Assert.That(kiln.TryDepositInput(new ItemStack(ItemId.ClayLump, 3)), Is.True);

            Assert.That(kiln.GetInput(0), Is.EqualTo(new ItemStack(ItemId.ClayLump, 5)));
        }

        [Test]
        public void TryDepositInputRejectsStacksAboveItemMax()
        {
            SmeltingStationModel kiln = CreateKiln(out ItemRegistry registry);
            int max = registry.Get(ItemId.ClayLump).MaxStackSize;

            Assert.That(kiln.TryDepositInput(new ItemStack(ItemId.ClayLump, max + 1)), Is.False);

            Assert.That(kiln.GetInput(0).IsEmpty, Is.True);
            Assert.That(kiln.ContentVersion, Is.EqualTo(0));
        }

        [Test]
        public void TryDepositInputRejectsWhenNoSlotCanReceive()
        {
            SmeltingStationModel kiln = CreateKiln(out _);
            kiln.SetInput(0, new ItemStack(ItemId.PaleSand, 1));

            // Single input slot already holds a different item — the deposit must be rejected
            // and the existing slot left untouched.
            Assert.That(kiln.TryDepositInput(new ItemStack(ItemId.ClayLump, 1)), Is.False);
            Assert.That(kiln.GetInput(0), Is.EqualTo(new ItemStack(ItemId.PaleSand, 1)));
        }

        [Test]
        public void TryDepositFuelRejectsNonFuelItems()
        {
            SmeltingStationModel kiln = CreateKiln(out _);

            Assert.That(kiln.TryDepositFuel(new ItemStack(ItemId.ClayLump, 1)), Is.False);
            Assert.That(kiln.Fuel.IsEmpty, Is.True);
        }

        [Test]
        public void CollectOutputReturnsAndClearsTheOutputSlot()
        {
            SmeltingStationModel kiln = CreateKiln(out _);
            kiln.SetInput(0, new ItemStack(ItemId.ClayLump, 2));
            kiln.SetFuel(new ItemStack(ItemId.Embercoal, 1));
            kiln.Tick(8 * SmeltingModel.TicksPerSecond);

            Assert.That(kiln.CollectOutput(), Is.EqualTo(new ItemStack(ItemId.FiredBrick, 1)));
            Assert.That(kiln.Output.IsEmpty, Is.True);
            Assert.That(kiln.CollectOutput().IsEmpty, Is.True);
        }

        [Test]
        public void WithdrawInputReturnsRequestedStackAndLeavesRemainder()
        {
            SmeltingStationModel kiln = CreateKiln(out _);
            kiln.SetInput(0, new ItemStack(ItemId.ClayLump, 5));

            bool withdrew = kiln.TryWithdrawInput(ItemId.ClayLump, 2, out ItemStack stack);

            Assert.That(withdrew, Is.True);
            Assert.That(stack, Is.EqualTo(new ItemStack(ItemId.ClayLump, 2)));
            Assert.That(kiln.GetInput(0), Is.EqualTo(new ItemStack(ItemId.ClayLump, 3)));
        }

        [Test]
        public void WithdrawFuelReturnsRequestedStackAndLeavesRemainder()
        {
            SmeltingStationModel kiln = CreateKiln(out _);
            kiln.SetFuel(new ItemStack(ItemId.Embercoal, 3));

            bool withdrew = kiln.TryWithdrawFuel(ItemId.Embercoal, 1, out ItemStack stack);

            Assert.That(withdrew, Is.True);
            Assert.That(stack, Is.EqualTo(new ItemStack(ItemId.Embercoal, 1)));
            Assert.That(kiln.Fuel, Is.EqualTo(new ItemStack(ItemId.Embercoal, 2)));
        }

        [Test]
        public void DrainContentsReturnsSlotsAndClearsStation()
        {
            SmeltingStationModel kiln = CreateKiln(out ItemRegistry registry);
            CraftingRecipe recipe = CraftingRecipeBook.CreateDefault(registry).GetByOutput(ItemId.FiredBrick);
            kiln.ApplyHostSnapshot(
                new[] { new ItemStack(ItemId.ClayLump, 2) },
                new ItemStack(ItemId.Embercoal, 1),
                new ItemStack(ItemId.FiredBrick, 1),
                recipe,
                progressTicks: 3);

            IReadOnlyList<ItemStack> drained = kiln.DrainContents();

            CollectionAssert.AreEquivalent(
                new[]
                {
                    new ItemStack(ItemId.ClayLump, 2),
                    new ItemStack(ItemId.Embercoal, 1),
                    new ItemStack(ItemId.FiredBrick, 1)
                },
                drained);
            Assert.That(kiln.GetInput(0).IsEmpty, Is.True);
            Assert.That(kiln.Fuel.IsEmpty, Is.True);
            Assert.That(kiln.Output.IsEmpty, Is.True);
            Assert.That(kiln.IsActive, Is.False);
            Assert.That(kiln.ProgressTicks, Is.EqualTo(0));
        }

        [Test]
        public void InvalidOrObsoleteSmeltingWorkCannotCreateOutput()
        {
            var kiln = CreateKiln(out ItemRegistry registry);
            CraftingRecipeBook book = CraftingRecipeBook.CreateDefault(registry);
            CraftingRecipe brick = book.GetByOutput(ItemId.FiredBrick);
            var inputs = new[] { new ItemStack(ItemId.ClayLump, 2) };
            var output = new ItemStack(ItemId.FiredBrick, 1, ItemId.WorkPlank);
            Assert.That(kiln.TryDepositInput(new ItemStack(new ItemId("retired"), 1)), Is.False);
            Assert.That(kiln.TryDepositFuel(new ItemStack(ItemId.Embercoal,
                registry.Get(ItemId.Embercoal).MaxStackSize + 1)), Is.False);
            kiln.ApplyHostSnapshot(inputs, default, default, brick, int.MaxValue);
            Assert.That(kiln.IsActive, Is.False);
            kiln.ApplyHostSnapshot(inputs, default, default, book.GetByOutput(ItemId.WorkPlank), 0);
            Assert.That(kiln.IsActive, Is.False);
            kiln.ApplyHostSnapshot(null, default, default, brick, 1);
            kiln.Tick(brick.TimeTicks);
            Assert.That(kiln.Output.IsEmpty, Is.True);
            kiln.ApplyHostSnapshot(inputs, new ItemStack(ItemId.Embercoal, 1), output, brick, 1);
            kiln.Tick(brick.TimeTicks);
            Assert.That(kiln.Output, Is.EqualTo(output));
            Assert.That(kiln.GetInput(0), Is.EqualTo(inputs[0]));
            Assert.That(kiln.Fuel.Count, Is.EqualTo(1));
        }

        [Test]
        public void ApplyHostSnapshotMirrorsHostState()
        {
            SmeltingStationModel mirror = CreateKiln(out ItemRegistry registry);
            CraftingRecipe recipe = CraftingRecipeBook.CreateDefault(registry).GetByOutput(ItemId.FiredBrick);

            mirror.ApplyHostSnapshot(
                new[] { new ItemStack(ItemId.ClayLump, 2) },
                new ItemStack(ItemId.Embercoal, 1),
                new ItemStack(ItemId.FiredBrick, 3),
                recipe,
                progressTicks: 42);

            Assert.That(mirror.GetInput(0), Is.EqualTo(new ItemStack(ItemId.ClayLump, 2)));
            Assert.That(mirror.Fuel, Is.EqualTo(new ItemStack(ItemId.Embercoal, 1)));
            Assert.That(mirror.Output, Is.EqualTo(new ItemStack(ItemId.FiredBrick, 3)));
            Assert.That(mirror.ActiveRecipe, Is.SameAs(recipe));
            Assert.That(mirror.ProgressTicks, Is.EqualTo(42));
        }

        [Test]
        public void ApplyHostSnapshotZeroesProgressWhenInactive()
        {
            SmeltingStationModel mirror = CreateKiln(out _);

            mirror.ApplyHostSnapshot(
                new[] { ItemStack.Empty },
                ItemStack.Empty,
                ItemStack.Empty,
                activeRecipe: null,
                progressTicks: 42);

            Assert.That(mirror.IsActive, Is.False);
            Assert.That(mirror.ProgressTicks, Is.EqualTo(0));
        }

        [Test]
        public void ForgeSmeltsBronzeBarFromCopperAndTin()
        {
            ItemRegistry registry = ItemRegistry.CreateDefault();
            var forge = new SmeltingStationModel(CraftingStation.BellowsForge, inputSlotCount: 3, CraftingRecipeBook.CreateDefault(registry), registry);
            forge.SetInput(0, new ItemStack(ItemId.RosycopperBar, 3));
            forge.SetInput(1, new ItemStack(ItemId.PaletinBar, 1));
            forge.SetFuel(new ItemStack(ItemId.Embercoal, 1));

            forge.Tick(16 * SmeltingModel.TicksPerSecond);

            Assert.That(forge.Output, Is.EqualTo(new ItemStack(ItemId.BronzeBar, 4)));
            Assert.That(forge.GetInput(0).IsEmpty, Is.True);
            Assert.That(forge.GetInput(1).IsEmpty, Is.True);
        }
    }
}
