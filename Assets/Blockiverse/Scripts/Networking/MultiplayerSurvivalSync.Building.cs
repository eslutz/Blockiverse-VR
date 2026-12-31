using Blockiverse.Survival;
using Blockiverse.Voxel;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        SurvivalCommandResult ProcessHostPlace(
            ulong clientId,
            uint requestId,
            BlockPosition position,
            int equippedSlotIndex,
            bool sendResponse,
            bool requesterCrouching,
            int placementState)
        {
            ReceivedPlaceRequestCount++;
            // The crouch flag on a REMOTE placement request is client-asserted. Taking it verbatim
            // lets a client claim "crouching" to place a block inside its own head volume, because
            // a crouching player occupies fewer cells and so passes the overlap check. Trust the
            // separately tracked (and rate-limited) crouch state instead, and let the request's
            // claim only make the check stricter, never more permissive.
            //
            // sendResponse false is the host's OWN command, where the value came from
            // ResolveLocalCrouchActive() rather than off the wire -- there is no one to lie, and
            // distrusting it would reject the host's own legitimate crouch-placements.
            if (sendResponse)
            {
                bool trackedCrouching = lastKnownCrouchStateByClientId.TryGetValue(clientId, out bool tracked) && tracked;
                requesterCrouching = trackedCrouching && requesterCrouching;
            }

            if (TryRejectCommand(clientId, requestId, SurvivalCommandKind.PlaceBlock, sendResponse,
                out var rejection, position))
                return rejection;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            if (held.IsEmpty ||
                (held.ItemId == ItemId.EverlightLantern && population?.CanMountEverlight(PopulationKey(clientId)) != true) ||
                !itemRegistry.TryGet(held.ItemId, out ItemDefinition def) ||
                !def.HasBlockMapping)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.PlaceBlock,
                    SurvivalCommandFailureReason.NotPlaceable,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            if (TryRejectPlacementOverlappingPlayer(clientId, requestId, position, requesterCrouching, sendResponse,
                out SurvivalCommandResult overlapFailure, def.BlockId.Value, placementState))
                return overlapFailure;

            // Read the live cell rather than assuming Air, so a block can be placed into water --
            // but keep passing the value we actually observed. expectedCurrentBlock is the
            // optimistic-concurrency guard: dropping it would let two clients racing for the same
            // cell both succeed.
            VoxelWorld placementWorld = ResolveWorld();
            BlockId existing = placementWorld != null && placementWorld.Contains(position)
                ? placementWorld.GetBlock(position)
                : BlockRegistry.Air;

            // Registry overload so passable vegetation is replaceable here too. The host and the
            // local creative path MUST answer this identically or a client places into grass, the
            // host rejects it, and the block visibly rubber-bands.
            if (!BlockPlacement.IsReplaceable(existing, BlockRegistry.Default))
            {
                var occupied = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.PlaceBlock,
                    SurvivalCommandFailureReason.PlacementRejected,
                    requestId,
                    new ItemStack(held.ItemId, 1));
                SendCommandFailure(clientId, occupied, sendResponse);
                return occupied;
            }

            BlockId block = def.BlockId.Value;
            if (placementState != 0 && (!BlockState.Directional(block) || (placementState & ~BlockState.StairMask) != 0))
            {
                var invalid = SurvivalCommandResult.Reject(SurvivalCommandKind.PlaceBlock,
                    SurvivalCommandFailureReason.PlacementRejected, requestId);
                SendCommandFailure(clientId, invalid, sendResponse);
                return invalid;
            }
            // The client sends no fuel. Transfer only the host's authoritative charge.
            if (block == BlockRegistry.Lantern)
                placementState = LanternFuel.OperatingState(held.Durability, worldManager.LanternDaylight(position));
            else if (block == BlockRegistry.Fireplace)
                placementState = FireplaceFuel.EmptyState;
            if (Furniture.TryPartner(position, block, out var second, out _) &&
                TryRejectPlacementOverlappingPlayer(clientId, requestId, second, requesterCrouching, sendResponse, out overlapFailure))
                return overlapFailure;
            BlockMutationResult mutation = ResolveChunkAuthoritySync().TrySubmitMutation(
                (BlockState.Directional(block) || block == BlockRegistry.Lantern || block == BlockRegistry.Fireplace) &&
                placementWorld != null && placementWorld.Contains(position)
                    ? new BlockMutationRequest(clientId, new BlockChange(position, existing, block,
                        placementWorld.GetBlockState(position), placementState))
                    : new BlockMutationRequest(clientId, position, block, existing),
                out _,
                out _,
                BlockMutationSubmissionKind.SurvivalCommand);

            if (!mutation.Accepted)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.PlaceBlock,
                    SurvivalCommandFailureReason.PlacementRejected,
                    requestId,
                    new ItemStack(held.ItemId, 1));
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            inventory.SetSlot(equippedSlotIndex, held.Count > 1 ? held.WithCount(held.Count - 1) : ItemStack.Empty);

            if (held.ItemId == ItemId.EverlightLantern)
                population.RecordEverlightMount(PopulationKey(clientId), position, installed: true);
            AcceptedPlaceCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.PlaceBlock,
                requestId,
                new ItemStack(held.ItemId, 1),
                block);
            return PublishInventoryChange(clientId, accepted, sendResponse);
        }

        SurvivalCommandResult ProcessHostStripLog(
            ulong clientId,
            uint requestId,
            BlockPosition position,
            int equippedSlotIndex,
            bool sendResponse)
        {
            ReceivedStripLogRequestCount++;

            if (TryRejectCommand(clientId, requestId, SurvivalCommandKind.StripLog, sendResponse,
                out var rejection, position))
                return rejection;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            VoxelWorld world = ResolveWorld();
            if (held.IsEmpty || !itemRegistry.TryGet(held.ItemId, out var def) || !world.Contains(position) ||
                !BlockUseRules.CanStrip(def.ToolClass, world.GetBlock(position)))
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.StripLog,
                    SurvivalCommandFailureReason.NotStrippable,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            BlockMutationResult mutation = ResolveChunkAuthoritySync().TrySubmitMutation(
                new BlockMutationRequest(clientId, position, BlockRegistry.SmoothBranchwood, BlockRegistry.BranchwoodLog),
                out _,
                out _,
                BlockMutationSubmissionKind.SurvivalCommand);

            if (!mutation.Accepted)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.StripLog,
                    SurvivalCommandFailureReason.StripRejected,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            ApplyToolDurability(inventory, equippedSlotIndex, cost: 1);

            AcceptedStripLogCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(SurvivalCommandKind.StripLog, requestId);
            return PublishInventoryChange(clientId, accepted, sendResponse);
        }

        SurvivalCommandResult ProcessPath(ulong client, uint request, BlockPosition cell, int slot,
            ItemStack expected, int expectedBlock, int expectedState, bool remote)
        {
            const SurvivalCommandKind kind = SurvivalCommandKind.SurfacePath;
            if (TryRejectCommand(client, request, kind, remote, out var denied, cell)) return denied;
            SurvivalCommandResult Refuse(SurvivalCommandFailureReason reason)
            {
                var result = SurvivalCommandResult.Reject(kind, reason, request);
                SendCommandFailure(client, result, remote);
                return result;
            }

            var world = ResolveWorld();
            var inventory = GetInventory(client);
            var held = GetHotbarSlotOrEmpty(inventory, slot);
            // A stale slot can now be empty. Correct the guest's inventory even in that case.
            if (remote && !MatchesSnapshot(client, held, expected) ||
                held.IsEmpty || !itemRegistry.TryGet(held.ItemId, out var item) ||
                !BlockState.ExposedGround(world, cell) || world.GetBlock(cell).Value != expectedBlock ||
                world.GetBlockState(cell) != expectedState || TryGetBed(cell, out _))
                return Refuse(SurvivalCommandFailureReason.PlacementRejected);

            bool spade = item.ToolClass == HarvestToolKind.Spade;
            if (!spade && held.ItemId != ItemId.GravelPath && held.ItemId != ItemId.StonePath)
                return Refuse(SurvivalCommandFailureReason.NotPlaceable);
            var old = BlockState.Surface(expectedState);
            var next = UseVerbResolver.PathAction(held.ItemId, old);
            if (old == next) return Refuse(SurvivalCommandFailureReason.PlacementRejected);
            var refund = old == PathSurface.Gravel ? ItemId.GravelPath :
                old == PathSurface.Stone ? ItemId.StonePath : ItemId.None;
            if (!refund.IsNone && (spade || held.Count > 1) && inventory.GetAvailableCapacity(refund) < 1)
                return Refuse(SurvivalCommandFailureReason.InventoryFull);
            var block = world.GetBlock(cell);
            var change = new BlockChange(cell, block, block, expectedState, BlockState.PathState(next));
            var mutation = ResolveChunkAuthoritySync().TrySubmitMutation(new BlockMutationRequest(client, change),
                out _, out _, BlockMutationSubmissionKind.SurvivalCommand);
            if (!mutation.Accepted) return Refuse(SurvivalCommandFailureReason.PlacementRejected);

            if (spade) ApplyToolDurability(inventory, slot, cost: 1);
            else inventory.SetSlot(slot, held.Count > 1 ? held.WithCount(held.Count - 1) : ItemStack.Empty);
            if (!refund.IsNone) inventory.Add(new ItemStack(refund, 1));
            return PublishInventoryChange(client, SurvivalCommandResult.Accept(kind, request), remote);
        }

        SurvivalCommandResult ProcessHostTill(
            ulong clientId,
            uint requestId,
            BlockPosition position,
            int equippedSlotIndex,
            bool sendResponse)
        {
            ReceivedTillRequestCount++;

            if (TryRejectCommand(clientId, requestId, SurvivalCommandKind.TillSoil, sendResponse,
                out var rejection, position))
                return rejection;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            VoxelWorld world = ResolveWorld();
            if (held.IsEmpty || !itemRegistry.TryGet(held.ItemId, out var def) || !world.Contains(position) ||
                !BlockUseRules.CanTill(def.ToolClass, world.GetBlock(position), water: true))
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.TillSoil,
                    SurvivalCommandFailureReason.NotTillable,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            bool waterNearby = FarmingService.HasFreshwaterNearby(world, position);
            int waterSlot = waterNearby ? -1 : inventory.FindFirstSlot(ItemId.CleanWaterFlask);
            if (!BlockUseRules.CanTill(def.ToolClass, world.GetBlock(position), waterNearby || waterSlot >= 0))
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.TillSoil,
                    SurvivalCommandFailureReason.TillRequiresWater,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            BlockMutationResult mutation = ResolveChunkAuthoritySync().TrySubmitMutation(
                new BlockMutationRequest(clientId, position, BlockRegistry.TendedSoil, world.GetBlock(position)),
                out _,
                out _,
                BlockMutationSubmissionKind.SurvivalCommand);

            if (!mutation.Accepted)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.TillSoil,
                    SurvivalCommandFailureReason.TillRejected,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            if (waterSlot >= 0)
                inventory.SetSlot(waterSlot, new ItemStack(ItemId.WaterFlask, 1));

            ApplyToolDurability(inventory, equippedSlotIndex, cost: 1);

            AcceptedTillCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(SurvivalCommandKind.TillSoil, requestId);
            return PublishInventoryChange(clientId, accepted, sendResponse);
        }

        SurvivalCommandResult ProcessHostPlantSeed(
            ulong clientId,
            uint requestId,
            BlockPosition soilPosition,
            int equippedSlotIndex,
            bool sendResponse)
        {
            ReceivedPlantRequestCount++;

            if (TryRejectCommand(clientId, requestId, SurvivalCommandKind.PlantSeed, sendResponse,
                out var rejection, soilPosition))
                return rejection;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            VoxelWorld world = ResolveWorld();
            if (GardenCatalog.Special(held.ItemId) || population?.HasBed(soilPosition) == true)
                return HostGarden(clientId, requestId, soilPosition, equippedSlotIndex, sendResponse);
            var cropPosition = new BlockPosition(soilPosition.X, soilPosition.Y + 1, soilPosition.Z);

            if (held.IsEmpty || !world.Contains(soilPosition) ||
                !BlockUseRules.CanPlant(held.ItemId, world.GetBlock(soilPosition),
                    world.Contains(cropPosition) && world.GetBlock(cropPosition) == BlockRegistry.Air, out var cropKind))
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.PlantSeed,
                    SurvivalCommandFailureReason.NotPlantable,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            BlockMutationResult mutation = ResolveChunkAuthoritySync().TrySubmitMutation(
                new BlockMutationRequest(clientId, cropPosition, cropKind, BlockRegistry.Air),
                out _,
                out _,
                BlockMutationSubmissionKind.SurvivalCommand);

            if (!mutation.Accepted)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.PlantSeed,
                    SurvivalCommandFailureReason.PlantRejected,
                    requestId,
                    new ItemStack(held.ItemId, 1));
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            inventory.SetSlot(equippedSlotIndex, held.Count > 1 ? held.WithCount(held.Count - 1) : ItemStack.Empty);

            AcceptedPlantCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.PlantSeed,
                requestId,
                new ItemStack(held.ItemId, 1));
            return PublishInventoryChange(clientId, accepted, sendResponse);
        }

        SurvivalCommandResult ProcessHostFillBucket(
            ulong clientId,
            uint requestId,
            BlockPosition position,
            int equippedSlotIndex,
            bool sendResponse, HandSelection selection = default)
        {
            ReceivedBucketRequestCount++;

            if (TryRejectCommand(clientId, requestId, SurvivalCommandKind.FillBucket, sendResponse,
                out var rejection, position))
                return rejection;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            VoxelWorld world = ResolveWorld();
            BlockId target = world.Contains(position) ? world.GetBlock(position) : BlockRegistry.Air;
            if (held.IsEmpty || !BlockUseRules.CanFill(held.ItemId, target, out var filledBucket) ||
                sendResponse && !BucketInHand(clientId, inventory, equippedSlotIndex, selection))
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.FillBucket,
                    SurvivalCommandFailureReason.NotBucketUse,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            BlockMutationResult mutation = ResolveChunkAuthoritySync().TrySubmitMutation(
                new BlockMutationRequest(clientId, position, BlockRegistry.Air, target),
                out _,
                out _,
                BlockMutationSubmissionKind.SurvivalCommand);

            if (!mutation.Accepted)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.FillBucket,
                    SurvivalCommandFailureReason.BucketRejected,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            if (sendResponse) CommitEquipment(clientId, inventory, selection);
            inventory.SetSlot(equippedSlotIndex, new ItemStack(filledBucket, 1));

            AcceptedBucketCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.FillBucket,
                requestId,
                new ItemStack(filledBucket, 1));
            return PublishInventoryChange(clientId, accepted, sendResponse);
        }

        bool BucketInHand(ulong client, Inventory inventory, int slot, in HandSelection selection) =>
            (selection.Left == slot || selection.Right == slot) &&
            CheckEquipment(client, inventory, selection) == SelectionState.Current;

        SurvivalCommandResult ProcessHostPourBucket(
            ulong clientId,
            uint requestId,
            BlockPosition position,
            int equippedSlotIndex,
            bool sendResponse, HandSelection selection = default)
        {
            ReceivedBucketRequestCount++;

            if (TryRejectCommand(clientId, requestId, SurvivalCommandKind.PourBucket, sendResponse,
                out var rejection, position))
                return rejection;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            VoxelWorld world = ResolveWorld();
            if (held.IsEmpty || !BlockUseRules.CanPour(held.ItemId,
                world.Contains(position) && world.GetBlock(position) == BlockRegistry.Air, out var fluid) ||
                sendResponse && !BucketInHand(clientId, inventory, equippedSlotIndex, selection))
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.PourBucket,
                    SurvivalCommandFailureReason.NotBucketUse,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            BlockMutationResult mutation = ResolveChunkAuthoritySync().TrySubmitMutation(
                new BlockMutationRequest(clientId, position, fluid, BlockRegistry.Air),
                out _,
                out _,
                BlockMutationSubmissionKind.SurvivalCommand);

            if (!mutation.Accepted)
            {
                var result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.PourBucket,
                    SurvivalCommandFailureReason.BucketRejected,
                    requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return result;
            }

            if (sendResponse) CommitEquipment(clientId, inventory, selection);
            inventory.SetSlot(equippedSlotIndex, new ItemStack(ItemId.EmptyBucket, 1));

            AcceptedBucketCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.PourBucket,
                requestId,
                new ItemStack(held.ItemId, 1));
            return PublishInventoryChange(clientId, accepted, sendResponse);
        }
    }
}
