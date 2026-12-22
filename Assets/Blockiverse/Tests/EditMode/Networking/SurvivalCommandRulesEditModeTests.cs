using System.Reflection;
using Blockiverse.Networking;
using Blockiverse.Survival;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;

namespace Blockiverse.Tests.Networking.EditMode
{
    public sealed class SurvivalCommandRulesEditModeTests
    {
        [Test]
        public void OutOfOrderRequestsApplyOnceAndNeverReplayAfterEviction()
        {
            var seen = new ProcessedRequestWindow();
            Assert.That(seen.Add(0), Is.False);
            Assert.That(seen.Add(10), Is.True);
            Assert.That(seen.Add(12), Is.True);
            Assert.That(seen.Add(11), Is.True);
            Assert.That(seen.Add(12), Is.False);
            Assert.That(seen.Add(11), Is.False);
            Assert.That(seen.Add(1034), Is.True);
            Assert.That(seen.Add(10), Is.False);
            Assert.That(seen.Add(1034), Is.False);
            Assert.That(new ProcessedRequestWindow().Add(10), Is.True);
        }

        [Test]
        public void RequestWindowAllowsCounterWrapAndStillRejectsDuplicates()
        {
            var seen = new ProcessedRequestWindow();
            Assert.That(seen.Add(uint.MaxValue), Is.True);
            Assert.That(seen.Add(1), Is.True);
            Assert.That(seen.Add(uint.MaxValue - 1), Is.True);
            Assert.That(seen.Add(uint.MaxValue), Is.False);
            Assert.That(seen.Add(1), Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TransferRequiresMatchingSourceAndSpaceBeforeChangingEitherInventory(bool deposit)
        {
            var player = new Inventory(slotCount: 1, hotbarSlotCount: 1);
            var crate = new Inventory(slotCount: 1, hotbarSlotCount: 0);
            Inventory from = deposit ? player : crate;
            Inventory to = deposit ? crate : player;
            var original = new ItemStack(ItemId.WorkPlank, 2, ItemId.ClayLump);
            var blocker = new ItemStack(ItemId.ReedFiber, 1);
            from.SetSlot(0, original);
            to.SetSlot(0, blocker);
            SurvivalCommandFailureReason Move(ItemStack expected) =>
                InventoryTransfer.Move(ItemRegistry.Default, player, crate, deposit, 0, expected);

            Assert.That(Move(original), Is.EqualTo(SurvivalCommandFailureReason.InventoryFull));
            Assert.That(from.GetSlot(0), Is.EqualTo(original));
            Assert.That(to.GetSlot(0), Is.EqualTo(blocker));

            to.ClearSlot(0);
            Assert.That(Move(new ItemStack(ItemId.WorkPlank, 2)), Is.Not.EqualTo(SurvivalCommandFailureReason.None));
            Assert.That(from.GetSlot(0), Is.EqualTo(original));
            Assert.That(to.GetSlot(0).IsEmpty, Is.True);

            Assert.That(Move(original), Is.EqualTo(SurvivalCommandFailureReason.None));
            Assert.That(Move(original), Is.Not.EqualTo(SurvivalCommandFailureReason.None));
            Assert.That(from.GetSlot(0).IsEmpty, Is.True);
            Assert.That(to.GetSlot(0), Is.EqualTo(original));
        }

        [TestCase(1, 4, true)]
        [TestCase(0, 4, false)]
        [TestCase(1, 3, false)]
        [TestCase(1, 5, false)]
        public void HarvestDecoderRequiresOneCompleteNonzeroRequest(int id, int fields, bool accepted)
        {
            using var writer = new FastBufferWriter(64, Allocator.Temp);
            writer.WriteValueSafe((uint)id);
            writer.WriteValueSafe((int)SurvivalCommandKind.HarvestResource);
            for (int i = 0; i < fields; ++i)
                writer.WriteValueSafe(i);

            using var reader = new FastBufferReader(writer, Allocator.Temp);
            var request = typeof(MultiplayerSurvivalSync).GetNestedType("Request", BindingFlags.NonPublic);
            var decode = request.GetMethod("TryRead", BindingFlags.Static | BindingFlags.Public);
            Assert.That(decode.Invoke(null, new object[] { reader, null }), Is.EqualTo(accepted));
        }
    }
}
