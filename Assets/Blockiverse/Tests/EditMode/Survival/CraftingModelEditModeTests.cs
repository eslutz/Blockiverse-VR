using System.Linq;
using Blockiverse.Survival;
using NUnit.Framework;

namespace Blockiverse.Tests.Survival.EditMode
{
    public sealed class CraftingModelEditModeTests
    {
        [Test]
        public void RepeatedReadyPreviewsDoNotAllocateOrChangeStock()
        {
            var recipe = CraftingRecipeBook.Default.GetByOutput(ItemId.StorageCrate);
            var stock = new Inventory();
            foreach (var ingredient in recipe.AggregatedIngredients)
                Assert.That(stock.TryAddAll(ingredient), Is.True);

            Assert.That(CraftingService.Preview(stock, recipe, recipe.RequiredStation).Succeeded, Is.True);
            var revision = stock.Revision;
            long allocated = MeasureReadyPreviews(stock, recipe, out int successes);

            Assert.That(successes, Is.EqualTo(128));
            Assert.That(allocated, Is.Zero);
            Assert.That(stock.Revision, Is.EqualTo(revision));
            foreach (var ingredient in recipe.AggregatedIngredients)
                Assert.That(stock.CountOf(ingredient.ItemId), Is.EqualTo(ingredient.Count));
            Assert.That(stock.CountOf(recipe.Output.ItemId), Is.Zero);
        }

        // Keep NUnit's boxed assertion arguments outside the measured method.
        static long MeasureReadyPreviews(Inventory stock, CraftingRecipe recipe, out int successes)
        {
            successes = 0;
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++)
                if (CraftingService.Preview(stock, recipe, recipe.RequiredStation).Succeeded) successes++;
            return System.GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [TestCase(1, 1, false, CraftingFailureReason.None)]
        [TestCase(1, 2, false, CraftingFailureReason.OutputBlocked)]
        [TestCase(2, 2, true, CraftingFailureReason.OutputBlocked)]
        [TestCase(2, 1, true, CraftingFailureReason.None)]
        public void PreviewAccountsForSlotsFreedByInputsAndSharedByOutputs(
            int slots, int logs, bool byproduct, CraftingFailureReason expected)
        {
            var stock = new Inventory(slotCount: slots, hotbarSlotCount: 1);
            var input = new ItemStack(ItemId.BranchwoodLog, logs);
            stock.SetSlot(0, input);
            var recipe = new CraftingRecipe(new ItemStack(ItemId.WorkPlank, 6), CraftingStation.None, 0,
                new[] { input.WithCount(1) }, byproduct ? new[] { new ItemStack(ItemId.StoutPole, 1) } : null);
            var revision = stock.Revision;
            CraftingResult preview = CraftingService.Preview(stock, recipe, CraftingStation.None);
            Assert.That(stock.GetSlot(0), Is.EqualTo(input));
            Assert.That(stock.Revision, Is.EqualTo(revision));
            Assert.That(preview.FailureReason, Is.EqualTo(expected));
            Assert.That(CraftingService.TryCraft(stock, recipe, CraftingStation.None), Is.EqualTo(preview));
        }

        [Test]
        public void ReadinessAgreesWithExecutionForAllImmediateRecipes()
        {
            foreach (var recipe in CraftingRecipeBook.Default.All)
            {
                if (recipe.TimeTicks != 0) continue;
                var bag = new Inventory();
                foreach (var cost in recipe.AggregatedIngredients)
                    Assert.That(bag.TryAddAll(cost), Is.True);
                var ready = new RecipeReadiness(recipe, bag, recipe.RequiredStation);
                Assert.That(ready.Instant.Succeeded, Is.True, recipe.Output.ItemId.Value);
                if (recipe.RequiredStation != CraftingStation.None)
                    Assert.That(new RecipeReadiness(recipe, bag, CraftingStation.None).StationAvailable, Is.False);
                Assert.That(CraftingService.TryCraft(bag, recipe, recipe.RequiredStation).Succeeded, Is.True);
                Assert.That(bag.CountOf(recipe.Output.ItemId), Is.EqualTo(recipe.Output.Count));
            }
        }

        [Test]
        public void DefaultRecipeBookContainsCanonicalRecipes()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(itemRegistry);

            Assert.That(recipeBook.All.Count, Is.EqualTo(149));
            AssertRecipe(recipeBook, ItemId.Fireplace, CraftingStation.BuildTable, new ItemStack(ItemId.Fireplace, 1),
                new ItemStack(ItemId.CutstoneBlock, 4), new ItemStack(ItemId.Campfire, 1));
            AssertRecipe(recipeBook, ItemId.Chimney, CraftingStation.BuildTable, new ItemStack(ItemId.Chimney, 2),
                new ItemStack(ItemId.CutstoneBlock, 2));
            AssertRecipe(recipeBook, ItemId.GravelPath, CraftingStation.BuildTable, new ItemStack(ItemId.GravelPath, 4),
                new ItemStack(ItemId.ShingleGravel, 1));
            AssertRecipe(recipeBook, ItemId.StonePath, CraftingStation.BuildTable, new ItemStack(ItemId.StonePath, 4),
                new ItemStack(ItemId.CutstoneBlock, 1));
            AssertRecipe(recipeBook, ItemId.WoodenStairs, CraftingStation.BuildTable, new ItemStack(ItemId.WoodenStairs, 4),
                new ItemStack(ItemId.WorkPlank, 3));
            AssertRecipe(recipeBook, ItemId.CutstoneStairs, CraftingStation.BuildTable, new ItemStack(ItemId.CutstoneStairs, 4),
                new ItemStack(ItemId.CutstoneBlock, 3));

            // §9.1 basics are handcraft (no station).
            AssertRecipe(recipeBook, ItemId.WorkPlank, CraftingStation.None, new ItemStack(ItemId.WorkPlank, 6), new ItemStack(ItemId.BranchwoodLog, 1));
            AssertRecipe(recipeBook, ItemId.StoutPole, CraftingStation.None, new ItemStack(ItemId.StoutPole, 4), new ItemStack(ItemId.WorkPlank, 2));
            AssertRecipe(recipeBook, ItemId.FiberCord, CraftingStation.None, new ItemStack(ItemId.FiberCord, 2), new ItemStack(ItemId.ReedFiber, 3));
            AssertRecipe(recipeBook, ItemId.BuildTable, CraftingStation.None, new ItemStack(ItemId.BuildTable, 1), new ItemStack(ItemId.WorkPlank, 8), new ItemStack(ItemId.FiberCord, 2));

            // §9.2 build-table.
            AssertRecipe(recipeBook, ItemId.StorageCrate, CraftingStation.BuildTable, new ItemStack(ItemId.StorageCrate, 1), new ItemStack(ItemId.WorkPlank, 12), new ItemStack(ItemId.StoutPole, 2));
            AssertRecipe(recipeBook, ItemId.ReedBasket, CraftingStation.BuildTable, new ItemStack(ItemId.ReedBasket, 1),
                new ItemStack(ItemId.ReedFiber, 10), new ItemStack(ItemId.FiberCord, 2));
            AssertRecipe(recipeBook, ItemId.ToolRack, CraftingStation.BuildTable, new ItemStack(ItemId.ToolRack, 1),
                new ItemStack(ItemId.WorkPlank, 8), new ItemStack(ItemId.StoutPole, 4), new ItemStack(ItemId.FiberCord, 2));
            AssertRecipe(recipeBook, ItemId.PantryJar, CraftingStation.BuildTable, new ItemStack(ItemId.PantryJar, 1),
                new ItemStack(ItemId.ClayLump, 6), new ItemStack(ItemId.GlassShard, 2), new ItemStack(ItemId.ResinKnot, 1));
            AssertRecipe(recipeBook, ItemId.DeepLocker, CraftingStation.BuildTable, new ItemStack(ItemId.DeepLocker, 1),
                new ItemStack(ItemId.CutstoneBlock, 4), new ItemStack(ItemId.IronrootBar, 2), new ItemStack(ItemId.FiberCord, 2));
            AssertRecipe(recipeBook, ItemId.Bedroll, CraftingStation.BuildTable, new ItemStack(ItemId.Bedroll, 1),
                new ItemStack(ItemId.Leafmoss, 6), new ItemStack(ItemId.ReedFiber, 8), new ItemStack(ItemId.FiberCord, 4));
            AssertRecipe(recipeBook, ItemId.Doorleaf, CraftingStation.BuildTable, new ItemStack(ItemId.Doorleaf, 1),
                new ItemStack(ItemId.WorkPlank, 6), new ItemStack(ItemId.FiberCord, 1));
            AssertRecipe(recipeBook, ItemId.TrapHatch, CraftingStation.BuildTable, new ItemStack(ItemId.TrapHatch, 2),
                new ItemStack(ItemId.WorkPlank, 6), new ItemStack(ItemId.ResinKnot, 1));
            AssertRecipe(recipeBook, ItemId.WoodenBed, CraftingStation.BuildTable, new ItemStack(ItemId.WoodenBed, 1),
                new ItemStack(ItemId.WorkPlank, 4), new ItemStack(ItemId.Bedroll, 1));
            AssertRecipe(recipeBook, ItemId.Stool, CraftingStation.BuildTable, new ItemStack(ItemId.Stool, 1),
                new ItemStack(ItemId.WorkPlank, 3));
            AssertRecipe(recipeBook, ItemId.Bench, CraftingStation.BuildTable, new ItemStack(ItemId.Bench, 1),
                new ItemStack(ItemId.WorkPlank, 5));
            AssertRecipe(recipeBook, ItemId.Table, CraftingStation.BuildTable, new ItemStack(ItemId.Table, 1),
                new ItemStack(ItemId.WorkPlank, 6));
            AssertRecipe(recipeBook, ItemId.Shelf, CraftingStation.BuildTable, new ItemStack(ItemId.Shelf, 1),
                new ItemStack(ItemId.WorkPlank, 4));
            AssertRecipe(recipeBook, ItemId.FiredBrickBlock, CraftingStation.BuildTable, new ItemStack(ItemId.FiredBrickBlock, 4), new ItemStack(ItemId.FiredBrick, 8));
            AssertRecipe(recipeBook, ItemId.EmbercoalBlock, CraftingStation.BuildTable, new ItemStack(ItemId.EmbercoalBlock, 1), new ItemStack(ItemId.Embercoal, 9));

            // §9.6 utility.
            AssertRecipe(recipeBook, ItemId.Lantern, CraftingStation.BuildTable,
                new ItemStack(ItemId.Lantern, 1).WithDurability(Blockiverse.Voxel.LanternFuel.StarterState),
                new ItemStack(ItemId.RosycopperBar, 1), new ItemStack(ItemId.GlassShard, 2), new ItemStack(ItemId.Glowwick, 1));
            AssertRecipe(recipeBook, ItemId.LanternOil, CraftingStation.BuildTable, new ItemStack(ItemId.LanternOil, 1),
                new ItemStack(ItemId.LoomflaxSeed, 2), new ItemStack(ItemId.ResinKnot, 1));
            AssertRecipe(recipeBook, ItemId.LumenLamp, CraftingStation.BuildTable, new ItemStack(ItemId.LumenLamp, 1),
                new ItemStack(ItemId.LumenCrystal, 3), new ItemStack(ItemId.ClearpaneGlass, 2),
                new ItemStack(ItemId.SunmetalBar, 2), new ItemStack(ItemId.StaropalShard, 1));
            AssertRecipe(recipeBook, ItemId.LanternPost, CraftingStation.BuildTable, new ItemStack(ItemId.LanternPost, 1),
                new ItemStack(ItemId.StoutPole, 2), new ItemStack(ItemId.WorkPlank, 2), new ItemStack(ItemId.FiberCord, 1));
            Assert.That(recipeBook.TryGetByOutput(ItemId.EverlightLantern, out _), Is.False);
            AssertRecipe(recipeBook, ItemId.FieldBandage, CraftingStation.PrepBoard, new ItemStack(ItemId.FieldBandage, 2),
                new ItemStack(ItemId.ReedFiber, 4), new ItemStack(ItemId.ResinKnot, 1));
            AssertRecipe(recipeBook, ItemId.TrailRation, CraftingStation.PrepBoard, new ItemStack(ItemId.TrailRation, 2),
                new ItemStack(ItemId.GrainBundle, 2), new ItemStack(ItemId.BerryCluster, 2), new ItemStack(ItemId.Brightsalt, 1));
            AssertRecipe(recipeBook, ItemId.BerryMash, CraftingStation.PrepBoard, new ItemStack(ItemId.BerryMash, 1),
                new ItemStack(ItemId.BerryCluster, 3));
            AssertRecipe(recipeBook, ItemId.Flatbread, CraftingStation.Campfire, new ItemStack(ItemId.Flatbread, 1),
                new ItemStack(ItemId.GrainBundle, 2));
            AssertRecipe(recipeBook, ItemId.RawMorsel, CraftingStation.PrepBoard, new ItemStack(ItemId.RawMorsel, 1),
                new ItemStack(ItemId.Brushbean, 1), new ItemStack(ItemId.Copperroot, 1));
            AssertRecipe(recipeBook, ItemId.CookedMorsel, CraftingStation.Campfire, new ItemStack(ItemId.CookedMorsel, 1),
                new ItemStack(ItemId.RawMorsel, 1));
        }

        [Test]
        public void SharedDefaultRecipeBookIsStableAndCanonical()
        {
            CraftingRecipeBook shared = CraftingRecipeBook.Default;

            Assert.That(CraftingRecipeBook.Default, Is.SameAs(shared));
            Assert.That(shared.All.Count, Is.EqualTo(CraftingRecipeBook.CreateDefault(ItemRegistry.Default).All.Count));
            AssertRecipe(shared, ItemId.EmbercoalBlock, CraftingStation.BuildTable, new ItemStack(ItemId.EmbercoalBlock, 1), new ItemStack(ItemId.Embercoal, 9));
        }

        [Test]
        public void KilnAndForgeRecipesCarryCanonicalDurations()
        {
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(ItemRegistry.CreateDefault());

            CraftingRecipe firedBrick = recipeBook.GetByOutput(ItemId.FiredBrick);
            Assert.That(firedBrick.RequiredStation, Is.EqualTo(CraftingStation.ClayKiln));
            Assert.That(firedBrick.TimeTicks, Is.EqualTo(8 * SmeltingModel.TicksPerSecond));

            CraftingRecipe rosycopperBar = recipeBook.GetByOutput(ItemId.RosycopperBar);
            Assert.That(rosycopperBar.RequiredStation, Is.EqualTo(CraftingStation.ClayKiln));
            Assert.That(rosycopperBar.TimeTicks, Is.EqualTo(12 * SmeltingModel.TicksPerSecond));

            CraftingRecipe starforgedCore = recipeBook.GetByOutput(ItemId.StarforgedCore);
            Assert.That(starforgedCore.RequiredStation, Is.EqualTo(CraftingStation.BellowsForge));
            Assert.That(starforgedCore.TimeTicks, Is.EqualTo(30 * SmeltingModel.TicksPerSecond));
        }

        [Test]
        public void ToolRecipesFollowCanonicalStationsAndIngredients()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(itemRegistry);

            // Wood/flint tools at the Build Table, instant.
            CraftingRecipe reedwoodPickaxe = recipeBook.GetByOutput(ItemId.ReedwoodPickaxe);
            Assert.That(reedwoodPickaxe.RequiredStation, Is.EqualTo(CraftingStation.BuildTable));
            Assert.That(reedwoodPickaxe.TimeTicks, Is.EqualTo(0));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.WorkPlank, 3), new ItemStack(ItemId.StoutPole, 2) },
                reedwoodPickaxe.Ingredients.ToArray());

            CraftingRecipe reedwoodSickle = recipeBook.GetByOutput(ItemId.ReedwoodSickle);
            Assert.That(reedwoodSickle.RequiredStation, Is.EqualTo(CraftingStation.BuildTable));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.WorkPlank, 2), new ItemStack(ItemId.StoutPole, 1), new ItemStack(ItemId.FiberCord, 1) },
                reedwoodSickle.Ingredients.ToArray());

            CraftingRecipe reedwoodMallet = recipeBook.GetByOutput(ItemId.ReedwoodMallet);
            Assert.That(reedwoodMallet.RequiredStation, Is.EqualTo(CraftingStation.BuildTable));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.WorkPlank, 4), new ItemStack(ItemId.StoutPole, 2) },
                reedwoodMallet.Ingredients.ToArray());

            CraftingRecipe reedwoodKnife = recipeBook.GetByOutput(ItemId.ReedwoodKnife);
            Assert.That(reedwoodKnife.RequiredStation, Is.EqualTo(CraftingStation.BuildTable));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.WorkPlank, 1), new ItemStack(ItemId.StoutPole, 1), new ItemStack(ItemId.FiberCord, 1) },
                reedwoodKnife.Ingredients.ToArray());

            CraftingRecipe reedwoodTiller = recipeBook.GetByOutput(ItemId.ReedwoodTiller);
            Assert.That(reedwoodTiller.RequiredStation, Is.EqualTo(CraftingStation.BuildTable));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.WorkPlank, 2), new ItemStack(ItemId.StoutPole, 2) },
                reedwoodTiller.Ingredients.ToArray());

            CraftingRecipe flintSickle = recipeBook.GetByOutput(ItemId.FlintSickle);
            Assert.That(flintSickle.RequiredStation, Is.EqualTo(CraftingStation.BuildTable));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.FlintyShingle, 2), new ItemStack(ItemId.StoutPole, 1), new ItemStack(ItemId.FiberCord, 1) },
                flintSickle.Ingredients.ToArray());

            CraftingRecipe flintMallet = recipeBook.GetByOutput(ItemId.FlintMallet);
            Assert.That(flintMallet.RequiredStation, Is.EqualTo(CraftingStation.BuildTable));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.FlintyShingle, 4), new ItemStack(ItemId.StoutPole, 2) },
                flintMallet.Ingredients.ToArray());

            CraftingRecipe flintTiller = recipeBook.GetByOutput(ItemId.FlintTiller);
            Assert.That(flintTiller.RequiredStation, Is.EqualTo(CraftingStation.BuildTable));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.FlintyShingle, 2), new ItemStack(ItemId.StoutPole, 2), new ItemStack(ItemId.FiberCord, 1) },
                flintTiller.Ingredients.ToArray());

            // Metal tools at the Bellows Forge, from bars.
            CraftingRecipe rosycopperPickaxe = recipeBook.GetByOutput(new ItemId("rosycopper_pickaxe"));
            Assert.That(rosycopperPickaxe.RequiredStation, Is.EqualTo(CraftingStation.BellowsForge));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.RosycopperBar, 3), new ItemStack(ItemId.StoutPole, 2) },
                rosycopperPickaxe.Ingredients.ToArray());

            // Starforged tools share one recipe shape across all seven classes.
            CraftingRecipe starforgedMallet = recipeBook.GetByOutput(new ItemId("starforged_mallet"));
            Assert.That(starforgedMallet.RequiredStation, Is.EqualTo(CraftingStation.BellowsForge));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.StarforgedCore, 1), new ItemStack(ItemId.DeepsteelBar, 2), new ItemStack(ItemId.StoutPole, 2) },
                starforgedMallet.Ingredients.ToArray());
        }

        [Test]
        public void CraftingValidationRequiresStationBeforeConsumingInputs()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(itemRegistry);
            Inventory inventory = new(itemRegistry);
            inventory.SetSlot(0, new ItemStack(ItemId.WorkPlank, 12));
            inventory.SetSlot(1, new ItemStack(ItemId.StoutPole, 2));

            CraftingRecipe recipe = recipeBook.GetByOutput(ItemId.StorageCrate);
            CraftingResult result = CraftingService.TryCraft(inventory, recipe, CraftingStation.None);

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(CraftingFailureReason.MissingStation));
            Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.WorkPlank, 12)));
            Assert.That(inventory.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.StoutPole, 2)));
            Assert.That(inventory.CountOf(ItemId.StorageCrate), Is.Zero);
        }

        [Test]
        public void CraftingConsumesIngredientsAndAddsOutputWhenRequirementsAreMet()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(itemRegistry);
            Inventory inventory = new(itemRegistry);
            inventory.SetSlot(0, new ItemStack(ItemId.WorkPlank, 3));
            inventory.SetSlot(1, new ItemStack(ItemId.StoutPole, 2));

            CraftingRecipe recipe = recipeBook.GetByOutput(ItemId.ReedwoodPickaxe);
            CraftingResult result = CraftingService.TryCraft(inventory, recipe, CraftingStation.BuildTable);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(result.FailureReason, Is.EqualTo(CraftingFailureReason.None));
            Assert.That(inventory.CountOf(ItemId.WorkPlank), Is.Zero);
            Assert.That(inventory.CountOf(ItemId.StoutPole), Is.Zero);
            Assert.That(inventory.CountOf(ItemId.ReedwoodPickaxe), Is.EqualTo(1));
        }

        [Test]
        public void CraftingRejectsMissingIngredientsWithoutChangingInventory()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(itemRegistry);
            Inventory inventory = new(itemRegistry);
            inventory.SetSlot(0, new ItemStack(ItemId.WorkPlank, 1));
            inventory.SetSlot(1, new ItemStack(ItemId.StoutPole, 2));

            CraftingRecipe recipe = recipeBook.GetByOutput(ItemId.ReedwoodPickaxe); // needs work_plank ×3
            CraftingResult result = CraftingService.TryCraft(inventory, recipe, CraftingStation.BuildTable);

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(CraftingFailureReason.MissingIngredient));
            Assert.That(result.FailedItemId, Is.EqualTo(ItemId.WorkPlank));
            Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.WorkPlank, 1)));
            Assert.That(inventory.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.StoutPole, 2)));
            Assert.That(inventory.CountOf(ItemId.ReedwoodPickaxe), Is.Zero);
        }

        [Test]
        public void CraftingAggregatesDuplicateIngredientsBeforeConsumingInventory()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            Inventory inventory = new(itemRegistry);
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 2));
            CraftingRecipe recipe = new(
                new ItemStack(ItemId.Glowwick, 1),
                CraftingStation.BuildTable,
                new ItemStack(ItemId.BranchwoodLog, 2),
                new ItemStack(ItemId.BranchwoodLog, 2));

            CraftingResult result = CraftingService.TryCraft(inventory, recipe, CraftingStation.BuildTable);

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(CraftingFailureReason.MissingIngredient));
            Assert.That(result.FailedItemId, Is.EqualTo(ItemId.BranchwoodLog));
            Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 2)));
            Assert.That(inventory.CountOf(ItemId.Glowwick), Is.Zero);
        }

        [Test]
        public void HandcraftAndBuildTableRecipesAreInstantWhileSmeltingIsTimed()
        {
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(ItemRegistry.CreateDefault());

            Assert.That(recipeBook.GetByOutput(ItemId.Campfire).RequiredStation, Is.EqualTo(CraftingStation.None));
            Assert.That(recipeBook.GetByOutput(ItemId.Campfire).TimeTicks, Is.EqualTo(0));
            Assert.That(recipeBook.GetByOutput(ItemId.FlintPickaxe).RequiredStation, Is.EqualTo(CraftingStation.BuildTable));
            Assert.That(recipeBook.GetByOutput(ItemId.FlintPickaxe).TimeTicks, Is.EqualTo(0));
            Assert.That(recipeBook.GetByOutput(ItemId.BronzeBar).TimeTicks, Is.GreaterThan(0));
        }

        [Test]
        public void FluidContainerRecipesFollowTheCanonicalChain()
        {
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(ItemRegistry.CreateDefault());

            // §632: buckets are crafted empty at the Build Table; filled ones come from the
            // world fill action, never from a recipe.
            AssertRecipe(recipeBook, ItemId.EmptyBucket, CraftingStation.BuildTable,
                new ItemStack(ItemId.EmptyBucket, 1), new ItemStack(ItemId.RosycopperBar, 3));
            Assert.That(recipeBook.TryGetByOutput(ItemId.FreshwaterBucket, out _), Is.False);
            Assert.That(recipeBook.TryGetByOutput(ItemId.BrineBucket, out _), Is.False);

            // §623: the empty glass flask is a timed kiln fire.
            CraftingRecipe waterFlask = recipeBook.GetByOutput(ItemId.WaterFlask);
            Assert.That(waterFlask.RequiredStation, Is.EqualTo(CraftingStation.ClayKiln));
            Assert.That(waterFlask.TimeTicks, Is.EqualTo(8 * SmeltingModel.TicksPerSecond));

            // §624/§731: filling the flask at the campfire returns the emptied bucket.
            CraftingRecipe cleanFlask = recipeBook.GetByOutput(ItemId.CleanWaterFlask);
            Assert.That(cleanFlask.RequiredStation, Is.EqualTo(CraftingStation.Campfire));
            Assert.That(cleanFlask.TimeTicks, Is.EqualTo(0));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.WaterFlask, 1), new ItemStack(ItemId.FreshwaterBucket, 1) },
                cleanFlask.Ingredients.ToArray());
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.EmptyBucket, 1) },
                cleanFlask.Byproducts.ToArray());

            // §9.6: brine boils to brightsalt at the campfire (instant), returning the bucket.
            CraftingRecipe brineBoil = recipeBook.GetByOutput(ItemId.Brightsalt);
            Assert.That(brineBoil.RequiredStation, Is.EqualTo(CraftingStation.Campfire));
            Assert.That(brineBoil.Output, Is.EqualTo(new ItemStack(ItemId.Brightsalt, 3)));
            CollectionAssert.AreEquivalent(
                new[] { new ItemStack(ItemId.EmptyBucket, 1) },
                brineBoil.Byproducts.ToArray());
        }

        [Test]
        public void CraftingGrantsByproductsAlongsideTheOutput()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(itemRegistry);
            Inventory inventory = new(itemRegistry);
            inventory.SetSlot(0, new ItemStack(ItemId.WaterFlask, 1));
            inventory.SetSlot(1, new ItemStack(ItemId.FreshwaterBucket, 1));

            CraftingResult result = CraftingService.TryCraft(
                inventory, recipeBook.GetByOutput(ItemId.CleanWaterFlask), CraftingStation.Campfire);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(inventory.CountOf(ItemId.CleanWaterFlask), Is.EqualTo(1));
            Assert.That(inventory.CountOf(ItemId.EmptyBucket), Is.EqualTo(1), "The emptied bucket must return (§731).");
            Assert.That(inventory.CountOf(ItemId.WaterFlask), Is.Zero);
            Assert.That(inventory.CountOf(ItemId.FreshwaterBucket), Is.Zero);
        }

        [Test]
        public void CraftingRollsBackEverythingWhenAByproductCannotFit()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            // One slot: the ingredient frees it, the output takes it, the byproduct cannot fit.
            Inventory inventory = new(itemRegistry, slotCount: 1, hotbarSlotCount: 1);
            inventory.SetSlot(0, new ItemStack(ItemId.ReedFiber, 1));
            CraftingRecipe recipe = new(
                new ItemStack(ItemId.WorkPlank, 1),
                CraftingStation.None,
                timeTicks: 0,
                new[] { new ItemStack(ItemId.ReedFiber, 1) },
                new[] { new ItemStack(ItemId.EmptyBucket, 1) });

            CraftingResult result = CraftingService.TryCraft(inventory, recipe, CraftingStation.None);

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(CraftingFailureReason.OutputBlocked));
            Assert.That(result.FailedItemId, Is.EqualTo(ItemId.EmptyBucket));
            Assert.That(inventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.ReedFiber, 1)), "A blocked byproduct must undo the whole craft.");
            Assert.That(inventory.CountOf(ItemId.WorkPlank), Is.Zero);
            Assert.That(inventory.CountOf(ItemId.EmptyBucket), Is.Zero);
        }

        [Test]
        public void TimedRecipesCannotDeclareByproducts()
        {
            // The fueled station model grants only the primary output, so a timed recipe with a
            // byproduct would silently drop it — the constructor forbids the combination.
            Assert.Throws<System.ArgumentException>(() => new CraftingRecipe(
                new ItemStack(ItemId.Brightsalt, 3),
                CraftingStation.ClayKiln,
                timeTicks: 10 * SmeltingModel.TicksPerSecond,
                new[] { new ItemStack(ItemId.BrineBucket, 1) },
                new[] { new ItemStack(ItemId.EmptyBucket, 1) }));
        }

        static void AssertRecipe(CraftingRecipeBook recipeBook, ItemId outputItemId, CraftingStation requiredStation, ItemStack output, params ItemStack[] ingredients)
        {
            CraftingRecipe recipe = recipeBook.GetByOutput(outputItemId);

            Assert.That(recipe.RequiredStation, Is.EqualTo(requiredStation));
            Assert.That(recipe.Output, Is.EqualTo(output));
            CollectionAssert.AreEquivalent(ingredients, recipe.Ingredients.ToArray());
        }
    }
}
