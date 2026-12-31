using System.Collections.Generic;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        SurvivalCommandResult ProcessHostHarvest(
            ulong clientId,
            uint requestId,
            BlockPosition position,
            ItemStack equippedItem,
            bool sendResponse,
            int equippedSlotIndex = -1) =>
            CommitHostHarvest(clientId, requestId, position, equippedItem, sendResponse, equippedSlotIndex, completedSwing: false);

        SurvivalCommandResult CommitHostHarvest(
            ulong clientId, uint requestId, BlockPosition position, ItemStack equippedItem,
            bool sendResponse, int equippedSlotIndex, bool completedSwing)
        {
            ReceivedHarvestRequestCount++;

            if (TryRejectCommand(clientId, requestId, SurvivalCommandKind.HarvestResource, sendResponse,
                out var rejection, position, alreadyReserved: completedSwing))
                return rejection;

            Inventory inventory = GetInventory(clientId);
            ItemStack authoritativeItem = ResolveAuthoritativeTool(inventory, equippedItem, equippedSlotIndex, sendResponse);
            BlockHarvestResult harvest = ResolveHarvestService().TryPreviewHarvest(
                ResolveWorld(),
                inventory,
                position,
                authoritativeItem,
                allowGroundDrops: true);

            bool everlight = harvest.BlockId == BlockRegistry.EverlightLantern;
            if (!harvest.Succeeded || (everlight && population?.CanRetrieveEverlight(PopulationKey(clientId), position) != true))
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.HarvestResource,
                    SurvivalCommandFailureReason.HarvestRejected,
                    requestId,
                    harvest.Drop,
                    harvest.FailureReason);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            if (!completedSwing && TryRejectHarvestCadence(clientId, requestId, harvest, sendResponse, out SurvivalCommandResult cadenceFailure))
                return cadenceFailure;

            if (!completedSwing && swings.TryGetValue(clientId, out var progress))
                progress.Work = 0;
            bool hasContainerAtPosition = worldManager != null &&
                worldManager.ContainerStore != null &&
                worldManager.ContainerStore.Contains(position);
            List<ItemStack> containerDrops = hasContainerAtPosition
                ? CaptureContainerContents(position)
                : null;
            ItemStack[] drops = ResolveHarvestService().RollHarvestDrops(harvest);
            var pendingDrops = new List<ItemStack>();
            if (containerDrops != null)
                pendingDrops.AddRange(containerDrops);
            pendingDrops.AddRange(drops);

            if (stationModels.TryGetValue(position, out SmeltingStationModel station))
            {
                for (int i = 0; i < station.InputSlotCount; i++)
                    pendingDrops.Add(station.GetInput(i));
                pendingDrops.Add(station.Fuel);
                pendingDrops.Add(station.Output);
            }

            // A remote action may overflow only while this peer can receive the shared
            // ground snapshot. Otherwise the block must stay in the world.
            bool allowOverflow = (!everlight || !population.EverlightPerPlayer) &&
                (!sendResponse || (CanProcessHostRequests() && CanShareInventoryWith(clientId)));
            BlockPosition? mate = Furniture.TryPartner(position, harvest.BlockId, out var companion, out _)
                ? companion : null;
            if (!GroundItems.CanAcceptDrops(inventory, pendingDrops, position.X + 0.5f, position.Y + 0.5f,
                position.Z + 0.5f, ResolveWorldTick(), clientId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                allowOverflow, position, mate))
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.HarvestResource,
                    SurvivalCommandFailureReason.InventoryFull,
                    requestId,
                    harvest.Drop,
                    BlockHarvestFailureReason.InventoryFull);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            bool restoreAutoLoot = false;
            if (hasContainerAtPosition)
            {
                restoreAutoLoot = !worldManager.SuppressContainerAutoLoot;
                worldManager.SuppressContainerAutoLoot = true;
            }

            BlockMutationResult mutation;
            try
            {
                mutation = ResolveChunkAuthoritySync().TrySubmitMutation(
                    new BlockMutationRequest(clientId, position, BlockState.AfterHarvest(harvest.BlockId), harvest.BlockId),
                    out _,
                    out _,
                    BlockMutationSubmissionKind.SurvivalCommand);
            }
            finally
            {
                if (restoreAutoLoot)
                    worldManager.SuppressContainerAutoLoot = false;
            }

            if (!mutation.Accepted)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.HarvestResource,
                    SurvivalCommandFailureReason.MutationRejected,
                    requestId,
                    harvest.Drop);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            if (everlight) population.RecordEverlightMount(PopulationKey(clientId), position, installed: false);
            population?.Heard(PopulationKey(clientId), position);
            bool grantedContainerLoot = false;
            if (containerDrops != null)
            {
                foreach (ItemStack stack in containerDrops)
                {
                    if (stack.IsEmpty)
                        continue;

                    GrantStackToInventoryOrGround(inventory, stack, position, clientId);
                    grantedContainerLoot = true;
                }
            }

            if (grantedContainerLoot)
                worldManager.NotifyContainerLooted(position);

            foreach (ItemStack stack in drops)
            {
                if (stack.IsEmpty)
                    continue;

                GrantStackToInventoryOrGround(inventory, stack, position, clientId);
            }
            ItemStack drop = drops.Length > 0 ? drops[0] : ItemStack.Empty;

            if (station != null)
            {
                foreach (ItemStack stack in station.DrainContents())
                    GrantStackToInventoryOrGround(inventory, stack, position, clientId);
                RemoveStationModel(position, broadcast: true);
            }

            if (IsHotbarSlot(inventory, equippedSlotIndex))
            {
                ItemStack serverSlot = inventory.GetSlot(equippedSlotIndex);
                if (!serverSlot.IsEmpty && serverSlot.Durability > 0 && serverSlot.ItemId != ItemId.Lantern)
                    ApplyToolDurability(inventory, equippedSlotIndex, ResolveHarvestService().GetHarvestDurabilityCost(harvest, serverSlot));
            }

            AcceptedHarvestCount++;
            RecordAcceptedHarvest(clientId, sendResponse);
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.HarvestResource,
                requestId,
                drop,
                harvest.BlockId);
            return PublishInventoryChange(clientId, accepted, sendResponse);
        }

        List<ItemStack> CaptureContainerContents(BlockPosition position)
        {
            ContainerInventoryStore containerStore = worldManager != null ? worldManager.ContainerStore : null;
            Inventory container = containerStore?.GetOrNull(position);
            var stacks = new List<ItemStack>();
            if (container == null)
                return stacks;

            for (int slot = 0; slot < container.SlotCount; slot++)
            {
                ItemStack stack = container.GetSlot(slot);
                if (!stack.IsEmpty)
                    stacks.Add(stack);
            }

            return stacks;
        }

        void GrantStackToInventoryOrGround(Inventory inventory, ItemStack stack, BlockPosition position, ulong clientId)
        {
            if (stack.IsEmpty)
                return;

            ItemStack remaining = inventory != null ? inventory.Add(stack) : stack;
            if (remaining.IsEmpty)
                return;

            GroundItems.Spawn(
                remaining,
                position.X + 0.5f,
                position.Y + 0.5f,
                position.Z + 0.5f,
                ResolveWorldTick(),
                clientId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        bool TryRejectHarvestCadence(
            ulong clientId,
            uint requestId,
            BlockHarvestResult harvest,
            bool sendResponse,
            out SurvivalCommandResult result)
        {
            result = default;

            if (!sendResponse || harvest.WorkRequired <= 0)
                return false;

            if (!lastAcceptedHarvestTimeByClientId.TryGetValue(clientId, out double lastAcceptedHarvestTime))
                return false;

            double requiredSeconds = harvest.WorkRequired / (double)WorldConstants.TicksPerSecond;
            double elapsedSeconds = HostCommandTimeSeconds - lastAcceptedHarvestTime;
            if (elapsedSeconds + HostHarvestRateGraceSeconds >= requiredSeconds)
                return false;

            result = SurvivalCommandResult.Reject(
                SurvivalCommandKind.HarvestResource,
                SurvivalCommandFailureReason.HarvestRejected,
                requestId,
                harvest.Drop);
            SendCommandFailure(clientId, result, sendResponse);
            return true;
        }

        void RecordAcceptedHarvest(ulong clientId, bool sendResponse)
        {
            if (sendResponse)
                lastAcceptedHarvestTimeByClientId[clientId] = HostCommandTimeSeconds;
        }
    }
}
