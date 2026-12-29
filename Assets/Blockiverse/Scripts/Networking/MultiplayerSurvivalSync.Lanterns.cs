using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Netcode;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        public bool HandLanternEmpty(bool left) => LanternEmpty(ResolveLocalClientId(), HandSlot(left));

        internal bool LanternEmpty(ulong client, int slot)
        {
            if (slot < 0 || worldManager?.GameMode == WorldGameMode.Creative) return false;
            var stack = GetHotbarSlotOrEmpty(GetInventory(client), slot);
            return stack.ItemId == ItemId.Lantern && LanternFuel.IsEmpty(stack.Durability);
        }

        public double LanternDays(int state)
        {
            var world = ResolveWorldOrNull();
            int day = world?.DayTicks ?? SimulationTime.TicksPerDay;
            return LanternFuel.RemainingTicks(state, world?.Difficulty ?? WorldDifficulty.Normal, day) / (double)day;
        }

        public void TickHeldLanterns(int ticks)
        {
            if (ticks <= 0 || worldManager?.GameMode != WorldGameMode.Survival || IsActiveClientOnly())
                return;
            var world = ResolveWorldOrNull();
            if (world == null) return;
            ulong local = ResolveLocalClientId();
            bool refresh = false;
            foreach (var pair in inventoriesByClientId)
            {
                var bag = pair.Value;
                int left = bag.HasHandSelection ? bag.LeftSlot : pair.Key == local ? selectedHotbarSlotIndex : -1;
                int right = bag.HasHandSelection ? bag.RightSlot : -1;
                bool changed = bag.BurnLantern(left, ticks, world.Difficulty, world.DayTicks);
                if (right != left) changed |= bag.BurnLantern(right, ticks, world.Difficulty, world.DayTicks);
                if (!changed) continue;
                if (pair.Key == local) refresh = true;
                else SendInventorySnapshot(pair.Key);
            }
            if (refresh) LocalInventoryChanged?.Invoke();
        }

        // -1 denotes a world fixture. A Pack command identifies both slots,
        // never an amount of fuel or a desired final state.
        public SurvivalCommandResult TryRefuelLantern(BlockPosition cell, int lampSlot, int fuelSlot, out bool sent)
        {
            const SurvivalCommandKind kind = SurvivalCommandKind.Refuel;
            sent = false;
            if (!IsActiveClientOnly())
                return CompleteLocalCommand(ProcessRefuel(ResolveLocalClientId(), 0, cell, lampSlot, fuelSlot,
                    default, default, false), cell);
            if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                return LastCommandResult = SurvivalCommandResult.Reject(kind, SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
            uint request = AllocateCommandRequestId();
            sent = SendCommandRequest(kind, request, (ref FastBufferWriter writer) =>
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, cell);
                writer.WriteValueSafe(lampSlot);
                WriteLocalSlot(ref writer, fuelSlot);
                if (lampSlot >= 0) SurvivalSyncWireCodec.WriteItemStack(ref writer, LocalStack(lampSlot));
            }, cell);
            if (!sent) return RejectPendingCommandLimit(kind, request);
            return LastCommandResult = SurvivalCommandResult.RequestSent(kind, request);
        }

        SurvivalCommandResult ProcessRefuel(ulong client, uint request, BlockPosition cell, int lampSlot,
            int fuelSlot, ItemStack expectedFuel, ItemStack expectedLamp, bool remote)
        {
            const SurvivalCommandKind kind = SurvivalCommandKind.Refuel;
            if (TryRejectCommand(client, request, kind, remote, out var denied, lampSlot == -1 ? cell : null))
                return denied;
            var bag = GetInventory(client);
            if ((uint)fuelSlot >= bag.SlotCount || lampSlot < -1 || lampSlot >= bag.SlotCount ||
                remote && (!MatchesSnapshot(client, bag.GetSlot(fuelSlot), expectedFuel) ||
                    lampSlot >= 0 && !MatchesSnapshot(client, bag.GetSlot(lampSlot), expectedLamp)) ||
                !LanternSupplies.TryRefuel(bag, lampSlot, fuelSlot, ResolveWorldOrNull(), cell))
            {
                var failure = SurvivalCommandResult.Reject(kind, SurvivalCommandFailureReason.InvalidTransfer, request);
                SendCommandFailure(client, failure, remote);
                return failure;
            }
            return PublishInventoryChange(client, SurvivalCommandResult.Accept(kind, request), remote);
        }
    }
}
