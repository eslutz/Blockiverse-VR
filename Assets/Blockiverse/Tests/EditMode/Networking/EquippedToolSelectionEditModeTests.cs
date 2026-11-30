using Blockiverse.Networking;
using Blockiverse.Survival;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode.Networking
{
    public sealed class EquippedToolSelectionEditModeTests
    {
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
