using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        int catalogLanternState;
        float nextFrozenLampCheck;

        bool CatalogLanternUnlit => localCreativeLight == "lantern" && !LanternFuel.Lit(catalogLanternState);

        public bool HandLanternEmpty(bool left) => CurrentMode == PlayerModeState.Creative
            ? left == LocalToolHandIsLeft && CatalogLanternUnlit
            : LanternEmpty(ResolveLocalClientId(), HandSlot(left));

        internal bool LanternEmpty(ulong client, int slot)
        {
            if (slot < 0) return false;
            if (CurrentMode == PlayerModeState.Creative && client == ResolveLocalClientId())
                return slot == selectedHotbarSlotIndex && CatalogLanternUnlit;
            var stack = GetHotbarSlotOrEmpty(GetInventory(client), slot);
            return stack.ItemId == ItemId.Lantern && !LanternFuel.Lit(stack.Durability);
        }

        public double LanternDays(int state)
        {
            var world = ResolveWorldOrNull();
            int day = world?.DayTicks ?? SimulationTime.TicksPerDay;
            return LanternFuel.RemainingTicks(state, world?.Difficulty ?? WorldDifficulty.Normal, day) / (double)day;
        }

        int HeldLanternDaylight(ulong clientId, ulong local, Pose head, int slot, bool leftHand)
        {
            // Use the authenticated wick socket even if only one hand
            // reaches inside a window or goes below the waterline.
            Pose grip = head;
            bool tracked = false;
            if (clientId == local)
            {
                if (localTrackedHead != null && localTrackedHead.parent != null)
                {
                    var hand = BlockiverseNetworkAvatarRig.FindController(localTrackedHead.parent, leftHand);
                    tracked = BlockiverseNetworkAvatarRig.IsControllerTracked(hand);
                    if (tracked) grip = new Pose(hand.position, hand.rotation);
                }
            }
            else
            {
                var manager = ResolveNetworkManagerOrNull();
                if (manager != null && manager.ConnectedClients.TryGetValue(clientId, out var client) &&
                    client.PlayerObject != null && client.PlayerObject.TryGetComponent<BlockiverseNetworkAvatarRig>(out var rig))
                    tracked = rig.TryEquippedPose(out int reported, out grip, leftHand != rig.EquippedToolIsLeft) &&
                        reported == slot;
            }
            Vector3 point = grip.position + grip.up * LightSources.GripOffset(BlockRegistry.Lantern);
            return worldManager.LanternDaylight(ToBlockPosition(tracked && Finite(point) &&
                (point - head.position).sqrMagnitude <= 3.24f ? point : head.position));
        }

        // Creative's catalog has no item stack. Its local operating state is
        // visual only. The host mirrors it with the same unlit flag as Survival.
        void SampleCatalogLantern()
        {
            if (localCreativeLight != "lantern" || worldManager == null) return;
            ulong local = ResolveLocalClientId();
            if (TryResolveClientHead(local, out var head) && Finite(head.position))
                catalogLanternState = LanternFuel.OperatingState(catalogLanternState,
                    HeldLanternDaylight(local, local, head, selectedHotbarSlotIndex, LocalToolHandIsLeft));
        }

        public void TickHeldLanterns(int ticks)
        {
            if (ticks <= 0 || worldManager == null) return;
            bool creative = worldManager.GameMode == WorldGameMode.Creative;
            if (creative)
            {
                SampleCatalogLantern();
                ticks = 0; // Published inventory hands still change standby state.
            }
            if (IsActiveClientOnly()) return;
            var world = ResolveWorldOrNull();
            if (world == null) return;
            ulong local = ResolveLocalClientId();
            bool refresh = false;
            foreach (var pair in inventoriesByClientId)
            {
                if (creative && pair.Key == local) continue;
                var bag = pair.Value;
                int left = bag.HasHandSelection ? bag.LeftSlot : pair.Key == local ? selectedHotbarSlotIndex : -1;
                int right = bag.HasHandSelection ? bag.RightSlot : -1;
                bool HoldsLamp(int slot) => (uint)slot < bag.HotbarSlotCount && bag.GetSlot(slot).ItemId == ItemId.Lantern;
                if (!HoldsLamp(left) && !HoldsLamp(right)) continue;
                bool hasHead = TryResolveClientHead(pair.Key, out var head) && Finite(head.position);
                int Daylight(int slot, bool leftHand)
                {
                    if (!hasHead || !HoldsLamp(slot)) return 7;
                    return HeldLanternDaylight(pair.Key, local, head, slot, leftHand);
                }
                bool changed = bag.BurnLantern(left, ticks, world.Difficulty, world.DayTicks, Daylight(left, true));
                if (right != left) changed |= bag.BurnLantern(right, ticks, world.Difficulty, world.DayTicks, Daylight(right, false));
                if (!changed) continue;
                if (pair.Key == local) refresh = true;
                else SendInventorySnapshot(pair.Key);
            }
            if (refresh) LocalInventoryChanged?.Invoke();
        }

        // Negative slots identify a world fixture type. Pack requests carry
        // both slot snapshots. Neither request supplies the resulting fuel.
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
            if (TryRejectCommand(client, request, kind, remote, out var denied, lampSlot < 0 ? cell : null))
                return denied;
            var bag = GetInventory(client);
            if ((uint)fuelSlot >= bag.SlotCount || lampSlot < LanternSupplies.PlacedFireplace || lampSlot >= bag.SlotCount ||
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
