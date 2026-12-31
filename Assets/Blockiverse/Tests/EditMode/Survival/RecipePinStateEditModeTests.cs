using System.Collections.Generic;
using Blockiverse.Survival;
using NUnit.Framework;

namespace Blockiverse.Tests.Survival.EditMode
{
    public sealed class RecipePinStateEditModeTests
    {
        static CraftingRecipeBook Book => CraftingRecipeBook.Default;

        [Test]
        public void DuplicatePinsAreIdempotentAndUnpinIsIndependent()
        {
            var pins = new RecipePinState(Book);
            int changed = 0;
            pins.PinnedRecipeChanged += () => changed++;
            Assert.That(pins.HasPin, Is.False);
            Assert.That(pins.Pin(ItemId.BuildTable), Is.True);
            Assert.That(pins.Pin(ItemId.BuildTable), Is.False);
            Assert.That(pins.Pin(ItemId.StorageCrate), Is.True);
            Assert.That(pins.Pin(ItemId.None), Is.False);
            Assert.That(pins.Outputs, Is.EqualTo(new[] { ItemId.BuildTable, ItemId.StorageCrate }));
            Assert.That(pins.Unpin(ItemId.BuildTable), Is.True);
            Assert.That(pins.Unpin(ItemId.BuildTable), Is.False);
            Assert.That(pins.Outputs, Is.EqualTo(new[] { ItemId.StorageCrate }));
            Assert.That(changed, Is.EqualTo(3));
            pins.Clear();
            pins.Clear();
            Assert.That(changed, Is.EqualTo(4));
        }

        [Test]
        public void CombinedDemandUsesOnePileAndDoesNotChargeForStandingAtATable()
        {
            var bag = new Inventory();
            bag.SetSlot(0, new ItemStack(ItemId.WorkPlank, 4));
            var into = new List<RecipePinRequirement>();
            var pins = new RecipePinState(Book);
            Assert.That(pins.GetRequirements(bag, into), Is.Zero);
            pins.Pin(ItemId.BuildTable);
            pins.Pin(ItemId.StorageCrate);
            Assert.That(pins.GetRequirements(bag, into), Is.EqualTo(3));
            Assert.That(into.Exists(r => r.ItemId == ItemId.BuildTable), Is.False);
            var demand = into.Find(r => r.ItemId == ItemId.WorkPlank);
            Assert.That(demand.IsSatisfied, Is.False);
            Assert.That(demand.Needed - demand.Have, Is.EqualTo(16));
            bag.SetSlot(0, new ItemStack(ItemId.WorkPlank, 12));
            pins.Unpin(ItemId.BuildTable);
            Assert.That(pins.GetRequirements(bag, into), Is.EqualTo(2));
            Assert.That(into.Find(r => r.ItemId == ItemId.WorkPlank).IsSatisfied, Is.True);
        }

        [Test]
        public void TwoKilnPinsShareOneInputStackOnlyWhileInReach()
        {
            var pins = new RecipePinState(Book);
            pins.Pin(ItemId.FiredBrick);
            pins.Pin(ItemId.PaintedTile);
            var kiln = new SmeltingStationModel(CraftingStation.ClayKiln, 2);
            kiln.SetInput(0, new ItemStack(ItemId.ClayLump, 1));
            var nearby = (CraftingStation.ClayKiln, kiln, 1);
            var demand = new List<RecipePinRequirement>();
            var bag = new Inventory();
            pins.GetRequirements(bag, demand, new[] { nearby, nearby });
            var clay = demand.Find(x => x.ItemId == ItemId.ClayLump);
            Assert.That(clay.Needed, Is.GreaterThan(1));
            Assert.That(clay.Have, Is.EqualTo(1));
            pins.GetRequirements(bag, demand);
            Assert.That(demand.Find(x => x.ItemId == ItemId.ClayLump).Have, Is.Zero);
        }

        [Test]
        public void AllRegisteredOutputsPersistInOrderAndIgnoreDuplicatesAndDeletedRecipes()
        {
            var pins = new RecipePinState(Book);
            foreach (var recipe in Book.All) Assert.That(pins.Pin(recipe.Output.ItemId), Is.True);
            var restored = new RecipePinState(Book);
            restored.Restore("deleted_recipe,," + pins.Capture() + "," + pins.Outputs[0].Value);
            Assert.That(restored.Outputs, Is.EqualTo(pins.Outputs));
            Assert.That(restored.Outputs.Count, Is.EqualTo(Book.All.Count));
            var custom = new CraftingRecipeBook();
            custom.Register(Book.All[0]);
            Assert.Throws<System.InvalidOperationException>(() => custom.Register(Book.All[0]));
            restored.Restore(null);
            Assert.That(restored.HasPin, Is.False);
        }
    }
}
