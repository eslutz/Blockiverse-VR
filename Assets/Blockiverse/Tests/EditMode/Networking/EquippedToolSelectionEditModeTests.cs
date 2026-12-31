using Blockiverse.Networking;
using Blockiverse.Survival;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode.Networking
{
    public sealed class EquippedToolSelectionEditModeTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void PointerTransferLeavesEquipmentInPlaceAndSlotTransferIsExclusive(bool left)
        {
            var root = new GameObject("Independent grips");
            try
            {
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, null);
                Inventory bag = sync.LocalInventory;
                bag.SetSlot(1, ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe));
                bag.SetSlot(2, new ItemStack(ItemId.BerryCluster, 3));
                sync.EquipHand(left, 1);
                sync.EquipHand(!left, 2);
                sync.SetHandFocus(left);
                Assert.That(sync.LocalEquippedToolId, Is.EqualTo("flint_pickaxe"));
                Assert.That(sync.HoldsConsumable(!left), Is.True);
                sync.SetHandFocus(!left);
                Assert.That(sync.HandSlot(left), Is.EqualTo(1));
                Assert.That(sync.LocalEquippedItemId, Is.EqualTo(ItemId.BerryCluster.Value));
                sync.EquipHand(left, 2);
                Assert.That(sync.HandSlot(!left), Is.EqualTo(-1));
                Assert.That(sync.HandSlot(left), Is.EqualTo(2));
                Assert.That(bag.GetSlot(2).Count, Is.EqualTo(3));
                Assert.That(bag.GetSlot(1).ItemId, Is.EqualTo(ItemId.FlintPickaxe));
                sync.EquipHand(!left, bag.HotbarSlotCount);
                Assert.That(sync.HandSlot(!left), Is.EqualTo(-1));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void OnlyTheSelectedPlayersHotbarToolHasAnEquippedModel()
        {
            var root = new GameObject("Equipment selection test");
            try
            {
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, null);
                const ulong guest = 27;
                Inventory guestInventory = sync.GetInventory(guest);
                int toolCount = 0;
                foreach (ItemDefinition definition in ItemRegistry.Default.All)
                {
                    if (definition.Id.IsNone)
                        continue;

                    guestInventory.SetSlot(2, ItemRegistry.Default.CreateItemStack(definition.Id));
                    string expected = definition.Kind == ItemKind.Tool ? definition.CanonicalId : null;
                    Assert.That(sync.ResolveEquippedToolId(guest, 2), Is.EqualTo(expected), definition.CanonicalId);
                    if (expected != null)
                        toolCount++;
                }
                Assert.That(toolCount, Is.EqualTo(49));

                ItemStack pickaxe = ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe);
                guestInventory.SetSlot(guestInventory.HotbarSlotCount, pickaxe);
                Assert.That(sync.ResolveEquippedToolId(guest, guestInventory.HotbarSlotCount), Is.Null);
                Assert.That(sync.ResolveEquippedToolId(guest, -1), Is.Null);
                Assert.That(sync.ResolveEquippedToolId(guest, int.MaxValue), Is.Null);

                sync.LocalInventory.SetSlot(2, pickaxe);
                sync.SetSelectedHotbarSlot(2);
                Assert.That(sync.LocalEquippedToolId, Is.EqualTo("flint_pickaxe"));
                guestInventory.ClearSlot(2);
                Assert.That(sync.ResolveEquippedToolId(guest, 2), Is.Null);
                sync.LocalInventory.ClearSlot(2);
                Assert.That(sync.LocalEquippedToolId, Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
