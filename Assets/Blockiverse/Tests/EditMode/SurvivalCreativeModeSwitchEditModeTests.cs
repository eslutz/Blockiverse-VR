using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class SurvivalCreativeModeSwitchEditModeTests
    {
        ItemRegistry registry;
        Inventory inventory;
        SurvivalCreativeModeSwitch modeSwitch;

        [SetUp]
        public void SetUp()
        {
            registry = ItemRegistry.CreateDefault();
            inventory = new Inventory(registry);
            modeSwitch = new SurvivalCreativeModeSwitch();
        }

        [Test]
        public void DefaultModeIsSurvival()
        {
            Assert.That(modeSwitch.CurrentMode, Is.EqualTo(PlayerModeState.Survival));
        }

        [Test]
        public void SwitchToCreativeReturnsTrueAndChangesMode()
        {
            bool result = modeSwitch.SwitchToCreative(inventory);

            Assert.That(result, Is.True);
            Assert.That(modeSwitch.CurrentMode, Is.EqualTo(PlayerModeState.Creative));
        }

        [Test]
        public void SwitchToCreativeWhenAlreadyCreativeReturnsFalse()
        {
            modeSwitch.SwitchToCreative(inventory);

            bool result = modeSwitch.SwitchToCreative(inventory);

            Assert.That(result, Is.False);
            Assert.That(modeSwitch.CurrentMode, Is.EqualTo(PlayerModeState.Creative));
        }

        [Test]
        public void SwitchToSurvivalWhenAlreadySurvivalReturnsFalse()
        {
            bool result = modeSwitch.SwitchToSurvival(inventory);

            Assert.That(result, Is.False);
            Assert.That(modeSwitch.CurrentMode, Is.EqualTo(PlayerModeState.Survival));
        }

        [Test]
        public void SurvivalInventorySnapshotPreservedOnSwitchToCreative()
        {
            inventory.Add(new ItemStack(ItemId.ReedwoodPickaxe, 1));

            modeSwitch.SwitchToCreative(inventory);

            Assert.That(inventory.CountOf(ItemId.ReedwoodPickaxe), Is.EqualTo(0),
                "Creative inventory should be empty after switch.");
            Assert.That(modeSwitch.HasSurvivalSnapshot, Is.True);
        }

        [Test]
        public void SurvivalInventoryRestoredOnSwitchBack()
        {
            inventory.Add(new ItemStack(ItemId.ReedwoodPickaxe, 1));

            modeSwitch.SwitchToCreative(inventory);

            inventory.Add(new ItemStack(ItemId.FlintPickaxe, 1));
            Assert.That(inventory.CountOf(ItemId.FlintPickaxe), Is.EqualTo(1));

            modeSwitch.SwitchToSurvival(inventory);

            Assert.That(inventory.CountOf(ItemId.ReedwoodPickaxe), Is.EqualTo(1),
                "Survival item should be restored.");
            Assert.That(inventory.CountOf(ItemId.FlintPickaxe), Is.EqualTo(0),
                "Creative item should be stripped on switch-back.");
        }

        [Test]
        public void SmallerBagCannotPartiallyRestoreOrLoseTheStashedHands()
        {
            inventory.SetSlot(0, new ItemStack(ItemId.BerryCluster, 3));
            inventory.SetSlot(1, new ItemStack(ItemId.Graystone, 2));
            inventory.SetSlot(12, new ItemStack(ItemId.BerryCluster, 1));
            inventory.SetSlot(13, new ItemStack(ItemId.WorkPlank, 1));
            inventory.RestoreHands(1, 0);
            Assert.That(modeSwitch.SwitchToCreative(inventory), Is.True);
            Assert.That(inventory.HasHandSelection, Is.False);

            var tooSmall = new Inventory(registry, 2, 2);
            tooSmall.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 2));
            Assert.That(modeSwitch.SwitchToSurvival(tooSmall), Is.False);
            Assert.That(modeSwitch.CurrentMode, Is.EqualTo(PlayerModeState.Creative));
            Assert.That(tooSmall.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 2)));
            Assert.That(tooSmall.GetSlot(1).IsEmpty, Is.True);

            var fits = new Inventory(registry, 3, 2);
            Assert.That(modeSwitch.SwitchToSurvival(fits), Is.True);
            Assert.That(fits.LeftSlot, Is.EqualTo(1));
            Assert.That(fits.RightSlot, Is.Zero);
            Assert.That(fits.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.BerryCluster, 4)));
            Assert.That(fits.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.Graystone, 2)));
            Assert.That(fits.GetSlot(2), Is.EqualTo(new ItemStack(ItemId.WorkPlank, 1)));
        }

        [Test]
        public void RoundTripSurvivalCreativeSurvivalPreservesItems()
        {
            inventory.Add(new ItemStack(ItemId.ReedwoodSpade, 1));
            inventory.Add(new ItemStack(ItemId.FlintMallet, 1));

            modeSwitch.SwitchToCreative(inventory);
            modeSwitch.SwitchToSurvival(inventory);

            Assert.That(inventory.CountOf(ItemId.ReedwoodSpade), Is.EqualTo(1));
            Assert.That(inventory.CountOf(ItemId.FlintMallet), Is.EqualTo(1));
        }

        [Test]
        public void SwitchToSurvivalWithNoSnapshotClearsInventory()
        {
            modeSwitch.SwitchToCreative(inventory);
            inventory.Add(new ItemStack(ItemId.FlintAxe, 1));

            modeSwitch.SwitchToSurvival(inventory);

            Assert.That(inventory.CountOf(ItemId.FlintAxe), Is.EqualTo(0));
        }

        [Test]
        public void HasSurvivalSnapshotIsFalseAfterSwitchBackToSurvival()
        {
            inventory.Add(new ItemStack(ItemId.ReedwoodSpade, 1));

            modeSwitch.SwitchToCreative(inventory);
            Assert.That(modeSwitch.HasSurvivalSnapshot, Is.True);

            modeSwitch.SwitchToSurvival(inventory);
            Assert.That(modeSwitch.HasSurvivalSnapshot, Is.False);
        }
    }
}
