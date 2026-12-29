using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        SurvivalCommandResult ProcessHostDeathDrop(
            ulong clientId,
            uint requestId,
            BlockPosition preferredPosition,
            bool sendResponse)
        {
            ReceivedDeathDropRequestCount++;

            if (TryRejectCommand(clientId, requestId, SurvivalCommandKind.DeathDropInventory, sendResponse,
                out var rejection, preferredPosition))
                return rejection;

            // Checked after reach so a legitimate death is not refused for a stale cooldown when
            // the request was going to be rejected anyway.
            if (TryRejectDeathDropCooldown(clientId, requestId, sendResponse, out SurvivalCommandResult cooldownFailure))
                return cooldownFailure;

            Inventory inventory = GetInventory(clientId);
            if (!InventoryHasItems(inventory))
            {
                population?.Protect(PopulationKey(clientId));
                SurvivalCommandResult emptyAccepted = SurvivalCommandResult.Accept(SurvivalCommandKind.DeathDropInventory, requestId);
                SendInventorySnapshot(clientId);
                SendCommandResult(clientId, emptyAccepted, sendResponse);
                LastCommandResult = emptyAccepted;
                return emptyAccepted;
            }

            VoxelWorld world = ResolveWorldOrNull();
            if (world == null || worldManager == null || !TryResolveDeathDropPosition(world, preferredPosition, out BlockPosition dropPosition))
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.DeathDropInventory,
                    SurvivalCommandFailureReason.MutationRejected,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            BlockMutationResult mutation = ResolveChunkAuthoritySync().TrySubmitMutation(
                new BlockMutationRequest(clientId, dropPosition, BlockRegistry.StorageCrate, BlockRegistry.Air),
                out _,
                out _,
                BlockMutationSubmissionKind.SurvivalCommand);

            if (!mutation.Accepted)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.DeathDropInventory,
                    SurvivalCommandFailureReason.MutationRejected,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            Inventory deathCache = inventory.Copy(hotbarSlotCount: 0);
            bool keepBoundLight = population?.EverlightPerPlayer == true && deathCache.Remove(ItemId.EverlightLantern, 1);
            worldManager.GetOrCreateContainerStore().Set(dropPosition, deathCache);
            inventory.ClearContents();
            if (keepBoundLight) inventory.TryAddAll(new ItemStack(ItemId.EverlightLantern, 1));

            population?.Protect(PopulationKey(clientId));
            AcceptedDeathDropCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(SurvivalCommandKind.DeathDropInventory, requestId);
            return PublishInventoryChange(clientId, accepted, sendResponse);
        }

        static bool InventoryHasItems(Inventory inventory)
        {
            if (inventory == null)
                return false;

            for (int slot = 0; slot < inventory.SlotCount; slot++)
            {
                if (!inventory.GetSlot(slot).IsEmpty)
                    return true;
            }

            return false;
        }

        static bool TryResolveDeathDropPosition(VoxelWorld world, BlockPosition preferredPosition, out BlockPosition dropPosition)
        {
            if (TryAcceptDeathDropCandidate(world, preferredPosition, out dropPosition))
                return true;

            const int searchRadius = 3;
            for (int radius = 1; radius <= searchRadius; radius++)
            {
                for (int y = -1; y <= 2; y++)
                {
                    for (int z = -radius; z <= radius; z++)
                    {
                        for (int x = -radius; x <= radius; x++)
                        {
                            if (Mathf.Abs(x) != radius && Mathf.Abs(z) != radius)
                                continue;

                            var candidate = new BlockPosition(
                                preferredPosition.X + x,
                                preferredPosition.Y + y,
                                preferredPosition.Z + z);
                            if (TryAcceptDeathDropCandidate(world, candidate, out dropPosition))
                                return true;
                        }
                    }
                }
            }

            dropPosition = default;
            return false;
        }

        static bool TryAcceptDeathDropCandidate(VoxelWorld world, BlockPosition candidate, out BlockPosition dropPosition)
        {
            if (world != null &&
                world.Contains(candidate) &&
                world.GetBlock(candidate) == BlockRegistry.Air)
            {
                dropPosition = candidate;
                return true;
            }

            dropPosition = default;
            return false;
        }

        SurvivalCommandResult ProcessHostRepair(
            ulong clientId,
            uint requestId,
            int toolSlotIndex,
            bool sendResponse, ItemStack expected = default)
        {
            ReceivedRepairRequestCount++;

            if (TryRejectCommand(clientId, requestId, SurvivalCommandKind.RepairTool, sendResponse,
                out var rejection))
                return rejection;

            CraftingStation station = ResolveValidatedStationClaim(clientId, CraftingStation.MendBench);

            Inventory inventory = GetInventory(clientId);
            if (!IsHotbarSlot(inventory, toolSlotIndex) ||
                (sendResponse && !MatchesSnapshot(clientId, inventory.GetSlot(toolSlotIndex), expected)))
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.RepairTool,
                    SurvivalCommandFailureReason.RepairRejected,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            RepairResult repair = MendBenchRepair.TryRepair(ResolveItemRegistry(), inventory, toolSlotIndex, station);

            if (!repair.Succeeded)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.RepairTool,
                    SurvivalCommandFailureReason.RepairRejected,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            AcceptedRepairCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.RepairTool,
                requestId,
                new ItemStack(repair.MaterialUsed, 1));
            return PublishInventoryChange(clientId, accepted, sendResponse);
        }

        SurvivalCommandResult ProcessHostUseConsumable(
            ulong clientId,
            uint requestId,
            int slotIndex,
            bool sendResponse, ItemStack expected = default, HandSelection selection = default)
        {
            ReceivedConsumableRequestCount++;

            if (TryRejectCommand(clientId, requestId, SurvivalCommandKind.UseConsumable, sendResponse,
                out var rejection))
                return rejection;

            Inventory inventory = GetInventory(clientId);
            ItemStack stack = slotIndex >= 0 && slotIndex < inventory.SlotCount
                ? inventory.GetSlot(slotIndex)
                : ItemStack.Empty;

            if ((sendResponse && !MatchesSnapshot(clientId, stack, expected)) || stack.IsEmpty ||
                !ResolveItemRegistry().TryGet(stack.ItemId, out ItemDefinition definition) ||
                definition.Kind != ItemKind.Consumable)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.UseConsumable,
                    SurvivalCommandFailureReason.NotConsumable,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            // Flasks occupy one slot. Drinking changes the vessel in the
            // selected hand even if an earlier hotbar slot happens to be free.
            if (sendResponse)
            {
                var state = CheckEquipment(clientId, inventory, selection);
                if (state is SelectionState.Invalid or SelectionState.Stale)
                {
                    var denied = SurvivalCommandResult.Reject(SurvivalCommandKind.UseConsumable,
                        SurvivalCommandFailureReason.InvalidTransfer, requestId);
                    SendCommandFailure(clientId, denied, true);
                    return denied;
                }
                // Pack actions can use an unequipped slot. A subsequent hand selection
                // must not be overwritten by a valid, earlier Pack action.
                if (state == SelectionState.Current) CommitEquipment(clientId, inventory, selection);
            }
            inventory.SetSlot(slotIndex, ConsumableEffects.ReturnsFlask(stack.ItemId)
                ? new ItemStack(ItemId.WaterFlask, 1)
                : stack.WithCount(stack.Count - 1));

            AcceptedConsumableCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.UseConsumable,
                requestId,
                new ItemStack(stack.ItemId, 1));
            return PublishInventoryChange(clientId, accepted, sendResponse);
        }

        void ApplyToolDurability(Inventory inventory, int slotIndex, int cost)
        {
            if (!IsHotbarSlot(inventory, slotIndex))
                return;

            ItemStack slot = inventory.GetSlot(slotIndex);
            if (slot.IsEmpty || slot.Durability <= 0 || slot.ItemId == ItemId.Lantern)
                return;

            int remaining = slot.Durability - Math.Max(1, cost);
            inventory.SetSlot(slotIndex, remaining > 0
                ? slot.WithDurability(remaining)
                : ItemStack.Empty);
        }

        static ItemStack ResolveAuthoritativeTool(Inventory inventory, ItemStack equippedItem, int equippedSlotIndex, bool sendResponse)
        {
            bool slotIsValid = IsHotbarSlot(inventory, equippedSlotIndex);
            if (sendResponse)
                return slotIsValid ? inventory.GetSlot(equippedSlotIndex) : ItemStack.Empty;
            return slotIsValid ? inventory.GetSlot(equippedSlotIndex) : equippedItem;
        }

        static ItemStack GetHotbarSlotOrEmpty(Inventory inventory, int slotIndex) =>
            IsHotbarSlot(inventory, slotIndex)
                ? inventory.GetSlot(slotIndex)
                : ItemStack.Empty;

        static bool IsHotbarSlot(Inventory inventory, int slotIndex) =>
            inventory != null &&
            slotIndex >= 0 &&
            slotIndex < inventory.HotbarSlotCount &&
            slotIndex < inventory.SlotCount;

        SurvivalCommandResult ProcessHostCraft(
            ulong clientId,
            uint requestId,
            ItemId outputItemId,
            CraftingStation availableStation,
            bool sendResponse)
        {
            ReceivedCraftRequestCount++;

            if (TryRejectCommand(clientId, requestId, SurvivalCommandKind.CraftRecipe, sendResponse,
                out var rejection))
                return rejection;

            if (!ResolveRecipeBook().TryGetByOutput(outputItemId, out CraftingRecipe recipe))
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.CraftRecipe,
                    SurvivalCommandFailureReason.MissingRecipe,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            // The journal refreshes periodically. A local host or solo player can submit a
            // stale preview between scans just as a remote client can.
            availableStation = ResolveValidatedStationClaim(clientId, availableStation);

            Inventory inventory = GetInventory(clientId);
            CraftingResult crafting = CraftingService.TryCraft(inventory, recipe, availableStation);

            if (!crafting.Succeeded)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.CraftRecipe,
                    SurvivalCommandFailureReason.CraftingRejected,
                    requestId,
                    recipe.Output,
                    craftingFailureReason: crafting.FailureReason);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            AcceptedCraftCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.CraftRecipe,
                requestId,
                recipe.Output);
            return PublishInventoryChange(clientId, accepted, sendResponse);
        }

        SurvivalCommandResult ProcessHostCrateTransfer(
            ulong clientId,
            uint requestId,
            SurvivalCommandKind commandKind,
            int sourceSlot,
            ItemStack expected,
            bool sendResponse,
            ulong revision = 0,
            HandSelection selection = default)
        {
            ReceivedCrateTransferRequestCount++;

            if (TryRejectCommand(clientId, requestId, commandKind, sendResponse,
                out var rejection))
                return rejection;

            SurvivalCommandResult Reject(SurvivalCommandFailureReason reason)
            {
                var rejected = SurvivalCommandResult.Reject(commandKind, reason, requestId);
                SendCommandFailure(clientId, rejected, sendResponse);
                return rejected;
            }

            bool deposit = commandKind == SurvivalCommandKind.SharedCrateDeposit;
            if (!deposit && commandKind != SurvivalCommandKind.SharedCrateWithdraw)
                return Reject(SurvivalCommandFailureReason.InvalidTransfer);
            var failure = TransferStack(clientId, SharedCrateInventory, deposit, sourceSlot, expected, sendResponse,
                revision, selection);
            if (failure != SurvivalCommandFailureReason.None)
            {
                if (sendResponse)
                {
                    SendInventorySnapshot(clientId);
                    SendSharedCrateSnapshot(clientId);
                }
                return Reject(failure);
            }
            SurvivalCommandResult result = SurvivalCommandResult.Accept(commandKind, requestId, expected);
            AcceptedCrateTransferCount++;
            SendInventorySnapshot(clientId);
            BroadcastSharedCrateSnapshot();
            SharedCrateChanged?.Invoke();
            SendCommandResult(clientId, result, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = result;
            return result;
        }

        bool IsValidTransferItem(ItemId itemId)
        {
            return itemId != ItemId.None && ResolveItemRegistry().TryGet(itemId, out _);
        }

        CraftingStation ResolveValidatedStationClaim(ulong clientId, CraftingStation claimed)
        {
            if (claimed == CraftingStation.None)
                return claimed;

            VoxelWorld world = ResolveWorldOrNull();
            return world != null &&
                   Enum.IsDefined(typeof(CraftingStation), claimed) &&
                   TryResolveClientBlockPosition(clientId, out BlockPosition requesterPosition) &&
                   StationProximity.ValidateClaim(world, requesterPosition, claimed)
                ? claimed
                : CraftingStation.None;
        }
    }
}
