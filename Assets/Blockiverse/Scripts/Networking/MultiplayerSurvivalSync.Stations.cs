using System;
using System.Collections.Generic;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        const string StationSnapshotMessage = "Blockiverse.Survival.StationSnapshot";

        const int StationSnapshotMessageBytes = 64 + (SmeltingStationModel.MaxInputSlots + 3) * SurvivalSyncWireCodec.MaxSlotBytes;
        const int StationRemovedSnapshotType = -1;

        readonly Dictionary<BlockPosition, SmeltingStationModel> stationModels = new();
        readonly List<BlockPosition> staleStationPositions = new();

        ItemStack[] stationSnapshotInputs = Array.Empty<ItemStack>();

        WorldTimeClock subscribedStationClock;
        readonly Dictionary<ulong, StorageVisit<SmeltingStationModel>> stationObservers = new();
        StorageVisit<SmeltingStationModel> localStation;
        // Each peer can retain one previously opened batch in reach. Its
        // original visit id routes updates but grants no transfer authority.
        readonly Dictionary<ulong, StorageVisit<SmeltingStationModel>> recipeObservers = new();
        StorageVisit<SmeltingStationModel> localRecipe;
        public int StationRevision { get; private set; }

        public void CloseStation(BlockPosition position)
        {
            if (!localStation.Matches(position, localStation.Visit))
                return;

            if (IsActiveClientOnly())
            {
                TrySubmitStationCommand(SurvivalCommandKind.StationClose, position, ItemId.None, 0, out bool sent);
                if (localRecipe.Model != null) stationModels.Remove(localRecipe.Position);
                localRecipe = sent ? localStation : default;
                if (!sent) stationModels.Remove(position);
            }
            localStation = default;
            StationRevision++;
        }

        void ClearStationViews()
        {
            stationObservers.Clear();
            recipeObservers.Clear();
            localRecipe = default;
            StationRevision++;
            if (localStation.Model == null)
                return;
            var position = localStation.Position;
            localStation = default;
            StationRemoved?.Invoke(position);
        }

        public event Action<BlockPosition, CraftingStation> StationOpenRequested;
        public event Action<BlockPosition> StationRemoved;

        public SmeltingStationModel GetOrCreateStationModel(BlockPosition position, CraftingStation stationType)
        {
            if (!SmeltingStationModel.IsTimedStation(stationType))
                throw new ArgumentException("Only timed stations (kiln/forge) have runtime models.", nameof(stationType));

            if (stationModels.TryGetValue(position, out SmeltingStationModel model) &&
                model.StationType == stationType)
            {
                return model;
            }

            model = new SmeltingStationModel(
                stationType,
                SmeltingStationModel.InputSlotCountFor(stationType),
                ResolveRecipeBook(),
                ResolveItemRegistry());
            stationModels[position] = model;
            return model;
        }

        public readonly struct StationPersistentState
        {
            public readonly BlockPosition Position;
            public readonly CraftingStation StationType;
            public readonly ItemStack[] Inputs;
            public readonly ItemStack Fuel;
            public readonly ItemStack Output;
            public readonly ItemId ActiveRecipeOutput;
            public readonly int ProgressTicks;

            public StationPersistentState(
                BlockPosition position,
                CraftingStation stationType,
                ItemStack[] inputs,
                ItemStack fuel,
                ItemStack output,
                ItemId activeRecipeOutput,
                int progressTicks)
            {
                Position = position;
                StationType = stationType;
                Inputs = inputs;
                Fuel = fuel;
                Output = output;
                ActiveRecipeOutput = activeRecipeOutput;
                ProgressTicks = progressTicks;
            }
        }

        public IReadOnlyList<StationPersistentState> ExportStationStates()
        {
            var result = new List<StationPersistentState>(stationModels.Count);

            foreach (KeyValuePair<BlockPosition, SmeltingStationModel> pair in stationModels)
            {
                SmeltingStationModel model = pair.Value;
                var inputs = new ItemStack[model.InputSlotCount];
                for (int i = 0; i < inputs.Length; i++)
                    inputs[i] = model.GetInput(i);

                result.Add(new StationPersistentState(
                    pair.Key,
                    model.StationType,
                    inputs,
                    model.Fuel,
                    model.Output,
                    model.ActiveRecipe?.Output.ItemId ?? ItemId.None,
                    model.ProgressTicks));
            }

            return result;
        }

        public void RestoreStationStates(IEnumerable<StationPersistentState> states)
        {
            ClearStationViews();
            stationModels.Clear();
            if (states == null)
                return;

            CraftingRecipeBook recipeBook = ResolveRecipeBook();
            foreach (StationPersistentState state in states)
            {
                if (!SmeltingStationModel.IsTimedStation(state.StationType))
                    continue;

                CraftingRecipe activeRecipe = null;
                if (!state.ActiveRecipeOutput.IsNone)
                    recipeBook.TryGetByOutput(state.ActiveRecipeOutput, out activeRecipe);

                SmeltingStationModel model = GetOrCreateStationModel(state.Position, state.StationType);
                model.ApplyHostSnapshot(state.Inputs, state.Fuel, state.Output, activeRecipe, state.ProgressTicks);
            }
        }

        public void TickStations(int ticks)
        {
            if (ticks <= 0 || stationModels.Count == 0 || IsActiveClientOnly())
                return;

            VoxelWorld world = ResolveWorldOrNull();
            staleStationPositions.Clear();

            foreach (KeyValuePair<BlockPosition, SmeltingStationModel> pair in stationModels)
            {
                // ADR 0013: a station in an unloaded frontier column is paused, not destroyed.
                // Its block cannot be inspected until the column loads again.
                if (world != null && !world.Contains(pair.Key) && world.Bounds.WithinLimit(pair.Key))
                    continue;

                if (world != null &&
                    (!world.Contains(pair.Key) ||
                     !StationProximity.TryGetStationForBlock(world.GetBlock(pair.Key), out CraftingStation blockStation) ||
                     blockStation != pair.Value.StationType))
                {
                    staleStationPositions.Add(pair.Key);
                    continue;
                }

                SmeltingStationModel model = pair.Value;
                int before = model.ContentVersion;
                bool wasActive = model.IsActive;
                int previousProgressSecond = model.ProgressTicks / SmeltingModel.TicksPerSecond;
                int previousOutputCount = model.Output.Count;
                int previousFuelCount = model.Fuel.Count;

                model.Tick(ticks);
                bool changed = before != model.ContentVersion;
                if (changed) StationRevision++;

                // Keep client progress moving at most once per simulated second between
                // state transitions, without giving the UI a second smelting clock.
                if (model.IsActive != wasActive || model.ProgressTicks / SmeltingModel.TicksPerSecond != previousProgressSecond ||
                    model.Output.Count != previousOutputCount ||
                    model.Fuel.Count != previousFuelCount)
                {
                    RefreshStationObservers(model, changed);
                }
            }

            foreach (BlockPosition stale in staleStationPositions)
                RemoveStationModel(stale, broadcast: true);
        }

        void RemoveStationModel(BlockPosition position, bool broadcast)
        {
            if (!stationModels.Remove(position))
                return;

            StationRevision++;
            if (localRecipe.Model != null && localRecipe.Position == position)
            {
                localRecipe = default;
                return;
            }
            if (localStation.Position.Equals(position))
                localStation = default;
            StationRemoved?.Invoke(position);

            if (broadcast)
                RefreshStationObservers();
        }

        void RefreshStationClockSubscription()
        {
            WorldTimeClock clock = worldManager != null ? worldManager.WorldTimeClock : null;
            if (ReferenceEquals(subscribedStationClock, clock))
                return;

            UnsubscribeStationClock();
            subscribedStationClock = clock;
            if (subscribedStationClock != null)
                subscribedStationClock.Ticked += OnWorldClockTicked;
        }

        void UnsubscribeStationClock()
        {
            if (subscribedStationClock == null)
                return;

            subscribedStationClock.Ticked -= OnWorldClockTicked;
            subscribedStationClock = null;
        }

        void OnWorldClockTicked(int ticks)
        {
            groundItems?.RemoveExpired(ResolveWorldTick());
            TickStations(ticks);
            TickHeldLanterns(ticks);
        }

        public SurvivalCommandResult TrySubmitStationOpen(BlockPosition position, out bool requestSentToHost)
            => TrySubmitStationCommand(SurvivalCommandKind.StationOpen, position, ItemId.None, 0, out requestSentToHost);

        public SurvivalCommandResult TrySubmitStationDepositInput(
            BlockPosition position, ItemId itemId, int count, out bool requestSentToHost, int sourceSlot = -1)
            => TrySubmitStationCommand(SurvivalCommandKind.StationDepositInput, position, itemId, count, out requestSentToHost, sourceSlot);

        public SurvivalCommandResult TrySubmitStationDepositFuel(
            BlockPosition position, ItemId itemId, int count, out bool requestSentToHost, int sourceSlot = -1)
            => TrySubmitStationCommand(SurvivalCommandKind.StationDepositFuel, position, itemId, count, out requestSentToHost, sourceSlot);

        public BlockPosition? RecipeOrigin =>
            TryResolveClientBlockPosition(ResolveLocalClientId(), out var origin) ? origin : null;

        public (CraftingStation Nearby, SmeltingStationModel Model, int Version) RecipeContext(CraftingRecipe recipe,
            CraftingStationSet? scanned = null)
        {
            var required = recipe.RequiredStation;
            if (required == CraftingStation.None || !TryResolveClientBlockPosition(ResolveLocalClientId(), out var origin))
                return default;
            var world = ResolveWorldOrNull();
            if (world == null || !(scanned?.Contains(required) ?? StationProximity.ValidateClaim(world, origin, required)))
                return default;
            SmeltingStationModel best = null;
            int bestRank = int.MaxValue, bestDistance = int.MaxValue;
            BlockPosition previous = default;
            if (recipe.TimeTicks > 0)
            {
                foreach (var entry in stationModels)
                {
                    var model = entry.Value;
                    var at = entry.Key;
                    if (model.StationType != required || !StationProximity.IsWithinRadius(origin, at) ||
                        !world.Contains(at) || !StationProximity.TryGetStationForBlock(world.GetBlock(at), out var type) ||
                        type != required) continue;
                    int rank = model.ActiveRecipe?.Output.ItemId == recipe.Output.ItemId ? 0 :
                        model.Output.ItemId == recipe.Output.ItemId ? 1 : model == localStation.Model ? 2 :
                        model.IsActive ? 4 : 3;
                    int dx = origin.X - at.X, dy = origin.Y - at.Y, dz = origin.Z - at.Z;
                    int distance = dx * dx + dy * dy + dz * dz;
                    if (rank > bestRank || rank == bestRank && (distance > bestDistance ||
                        distance == bestDistance && (at.X, at.Y, at.Z).CompareTo((previous.X, previous.Y, previous.Z)) >= 0))
                        continue;
                    bestRank = rank;
                    bestDistance = distance;
                    previous = at;
                    best = model;
                }
            }
            return (required, best, best?.ContentVersion ?? 0);
        }

        public SurvivalCommandResult TrySubmitStationChoice(BlockPosition position, ItemId output, out bool sent)
            => TrySubmitStationCommand(SurvivalCommandKind.StationChooseRecipe, position, output, 1, out sent);

        public SurvivalCommandResult TrySubmitStationCollect(BlockPosition position, out bool requestSentToHost)
            => TrySubmitStationCommand(SurvivalCommandKind.StationCollectOutput, position, ItemId.None, 0, out requestSentToHost);

        public SurvivalCommandResult TrySubmitStationWithdrawInput(
            BlockPosition position, ItemId itemId, int count, out bool requestSentToHost, int inputIndex = -1)
            => TrySubmitStationCommand(SurvivalCommandKind.StationWithdrawInput, position, itemId, count, out requestSentToHost, inputIndex);

        public SurvivalCommandResult TrySubmitStationWithdrawFuel(
            BlockPosition position, ItemId itemId, int count, out bool requestSentToHost)
            => TrySubmitStationCommand(SurvivalCommandKind.StationWithdrawFuel, position, itemId, count, out requestSentToHost);

        // A station click always describes the actual stack the player saw. An item
        // ID alone could move the wrong tool or empty a different bucket.
        static bool StationUsesSlot(SurvivalCommandKind kind) =>
            kind is SurvivalCommandKind.StationDepositInput or SurvivalCommandKind.StationDepositFuel or
                SurvivalCommandKind.StationWithdrawInput;

        ItemStack StationSource(SurvivalCommandKind kind, BlockPosition position, ItemId item, int count, int inputIndex, out int slot)
        {
            slot = -1;
            if (kind is SurvivalCommandKind.StationDepositInput or SurvivalCommandKind.StationDepositFuel)
            {
                Inventory inventory = LocalInventory;
                // A Pack press identifies an exact stack. Do not substitute another one
                // with the same item id, even if the request is no longer satisfiable.
                if (inputIndex != -1)
                {
                    if (inputIndex < 0 || inputIndex >= inventory.SlotCount) return ItemStack.Empty;
                    var source = inventory.GetSlot(inputIndex);
                    if (source.ItemId != item || source.Count < count) return ItemStack.Empty;
                    slot = inputIndex;
                    return source;
                }
                if (EquippedItem.ItemId == item && EquippedItem.Count >= count)
                    slot = SelectedHotbarSlotIndex;
                else
                    for (int i = 0; i < inventory.SlotCount; i++)
                    {
                        ItemStack candidate = inventory.GetSlot(i);
                        if (candidate.ItemId == item && candidate.Count >= count)
                        {
                            slot = i;
                            break;
                        }
                    }
                return slot == -1 ? ItemStack.Empty : inventory.GetSlot(slot);
            }
            if (!stationModels.TryGetValue(position, out SmeltingStationModel model))
                return ItemStack.Empty;
            if (kind == SurvivalCommandKind.StationChooseRecipe && !item.IsNone)
                return new ItemStack(item, 1);
            if (kind == SurvivalCommandKind.StationCollectOutput)
                return model.Output;
            if (kind == SurvivalCommandKind.StationWithdrawFuel && model.Fuel.ItemId == item)
                return model.Fuel;
            if (kind == SurvivalCommandKind.StationWithdrawInput)
                for (int i = 0; i < model.InputSlotCount; i++)
                {
                    ItemStack input = model.GetInput(i);
                    if ((inputIndex == -1 || i == inputIndex) && input.ItemId == item && input.Count >= count)
                    {
                        slot = i;
                        return input;
                    }
                }
            return ItemStack.Empty;
        }

        SurvivalCommandResult TrySubmitStationCommand(
            SurvivalCommandKind commandKind,
            BlockPosition position,
            ItemId itemId,
            int count,
            out bool requestSentToHost,
            int inputIndex = -1)
        {
            requestSentToHost = false;
            ItemStack expected = StationSource(commandKind, position, itemId, count, inputIndex, out int slot);
            if (slot < 0 && StationUsesSlot(commandKind))
                return CompleteLocalCommand(SurvivalCommandResult.Reject(commandKind,
                    SurvivalCommandFailureReason.InvalidTransfer), position);
            if (IsActiveClientOnly())
            {
                if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                {
                    LastCommandResult = SurvivalCommandResult.Reject(
                        commandKind,
                        SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
                    return LastCommandResult;
                }

                if (commandKind != SurvivalCommandKind.StationOpen && !localStation.Matches(position, localStation.Visit))
                    return CompleteLocalCommand(SurvivalCommandResult.Reject(commandKind,
                        SurvivalCommandFailureReason.NotAStation), position);

                uint requestId = AllocateCommandRequestId();
                if (!SendStationCommandRequest(requestId, commandKind, position, slot, expected, count))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(commandKind, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(commandKind, requestId);
                return LastCommandResult;
            }

            return CompleteLocalCommand(
                ProcessHostStationCommand(
                    ResolveLocalClientId(), requestId: 0, commandKind, position, slot, expected, count, sendResponse: false),
                position);
        }

        SurvivalCommandResult ProcessHostStationCommand(
            ulong clientId,
            uint requestId,
            SurvivalCommandKind commandKind,
            BlockPosition position,
            int slot,
            ItemStack expected,
            int count,
            bool sendResponse,
            uint visit = 0)
        {
            ItemId itemId = expected.ItemId;
            ReceivedStationCommandRequestCount++;

            if (TryRejectCommand(clientId, requestId, commandKind, sendResponse, out var denied))
                return denied;

            if (commandKind == SurvivalCommandKind.StationClose)
            {
                if (stationObservers.TryGetValue(clientId, out var open) && open.Matches(position, visit))
                {
                    stationObservers.Remove(clientId);
                    recipeObservers.Remove(clientId);
                    if (IsCurrentStation(open) && WithinStationReach(clientId, position) && HasBatch(open.Model))
                        recipeObservers[clientId] = open;
                    else SendStationRemovedSnapshot(clientId, position, visit);
                }
                var closed = SurvivalCommandResult.Accept(commandKind, requestId);
                SendCommandResult(clientId, closed, sendResponse);
                return closed;
            }

            if ((sendResponse || localTrackedHead != null) && !WithinStationReach(clientId, position))
            {
                var tooFar = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.OutOfReach, requestId);
                SendCommandFailure(clientId, tooFar, sendResponse);
                return tooFar;
            }

            VoxelWorld world = ResolveWorldOrNull();
            if (world == null ||
                !world.Contains(position) ||
                !StationProximity.TryGetStationForBlock(world.GetBlock(position), out CraftingStation stationType) ||
                !SmeltingStationModel.IsTimedStation(stationType))
            {
                var invalidResult = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.NotAStation, requestId);
                SendCommandFailure(clientId, invalidResult, sendResponse);
                return invalidResult;
            }

            if (sendResponse && commandKind != SurvivalCommandKind.StationOpen &&
                (!stationObservers.TryGetValue(clientId, out var view) || !view.Matches(position, visit) ||
                 !stationModels.TryGetValue(position, out var current) || !ReferenceEquals(current, view.Model) ||
                 current.StationType != stationType))
            {
                var stale = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.NotAStation, requestId);
                SendCommandFailure(clientId, stale, true);
                return stale;
            }

            SmeltingStationModel station = GetOrCreateStationModel(position, stationType);
            Inventory inventory = GetInventory(clientId);
            SurvivalCommandResult result;

            switch (commandKind)
            {
                case SurvivalCommandKind.StationChooseRecipe:
                    if (count != 1 || itemId.IsNone || !station.RequiresChoice || !station.TryChoose(itemId))
                    {
                        result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.StationRejected, requestId);
                        SendCommandFailure(clientId, result, sendResponse);
                        return result;
                    }
                    result = SurvivalCommandResult.Accept(commandKind, requestId);
                    break;

                case SurvivalCommandKind.StationOpen:
                    result = SurvivalCommandResult.Accept(commandKind, requestId);
                    break;

                case SurvivalCommandKind.StationDepositInput:
                case SurvivalCommandKind.StationDepositFuel:
                {
                    if (!IsValidTransferItem(itemId) || count <= 0 || count > expected.Count ||
                        slot < 0 || slot >= inventory.SlotCount || !MatchesSnapshot(clientId, inventory.GetSlot(slot), expected))
                    {
                        result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.InvalidTransfer, requestId);
                        SendCommandFailure(clientId, result, sendResponse);
                        return result;
                    }

                    // A held lantern can burn between the last snapshot and
                    // arrival of this request. Transfer the authoritative charge.
                    ItemStack stack = inventory.GetSlot(slot).WithCount(count);
                    bool deposited = commandKind == SurvivalCommandKind.StationDepositInput
                        ? station.TryDepositInput(stack)
                        : station.TryDepositFuel(stack);

                    if (!deposited)
                    {
                        result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.StationRejected, requestId, stack);
                        SendCommandFailure(clientId, result, sendResponse);
                        return result;
                    }

                    inventory.SplitSlot(slot, count);
                    if (inventory.GetSlot(slot).IsEmpty)
                        population?.MoveWornGuard(PopulationKey(clientId), slot);
                    result = SurvivalCommandResult.Accept(commandKind, requestId, stack);
                    break;
                }

                case SurvivalCommandKind.StationCollectOutput:
                {
                    ItemStack output = station.Output;
                    if (output.IsEmpty || !output.Equals(expected))
                    {
                        SendStationSnapshot(clientId, position);
                        result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.StationRejected, requestId);
                        SendCommandFailure(clientId, result, sendResponse);
                        return result;
                    }

                    if (inventory.GetAvailableCapacity(output) < output.Count)
                    {
                        result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.InventoryFull, requestId, output);
                        SendCommandFailure(clientId, result, sendResponse);
                        return result;
                    }

                    inventory.TryAddAll(station.CollectOutput());
                    result = SurvivalCommandResult.Accept(commandKind, requestId, output);
                    break;
                }

                case SurvivalCommandKind.StationWithdrawInput:
                case SurvivalCommandKind.StationWithdrawFuel:
                {
                    if (!IsValidTransferItem(itemId) || count <= 0)
                    {
                        result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.InvalidTransfer, requestId);
                        SendCommandFailure(clientId, result, sendResponse);
                        return result;
                    }

                    ItemStack candidate = commandKind == SurvivalCommandKind.StationWithdrawFuel
                        ? station.Fuel
                        : slot >= 0 && slot < station.InputSlotCount ? station.GetInput(slot) : ItemStack.Empty;
                    if (!candidate.Equals(expected) || candidate.Count < count)
                    {
                        SendStationSnapshot(clientId, position);
                        result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.StationRejected, requestId);
                        SendCommandFailure(clientId, result, sendResponse);
                        return result;
                    }

                    ItemStack requestedStack = candidate.WithCount(count);
                    if (inventory.GetAvailableCapacity(requestedStack) < requestedStack.Count)
                    {
                        result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.InventoryFull, requestId, requestedStack);
                        SendCommandFailure(clientId, result, sendResponse);
                        return result;
                    }

                    ItemStack stack;
                    bool withdrew = commandKind == SurvivalCommandKind.StationWithdrawInput
                        ? station.TryWithdrawInput(itemId, count, out stack, slot)
                        : station.TryWithdrawFuel(itemId, count, out stack);

                    if (!withdrew)
                    {
                        result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.StationRejected, requestId, requestedStack);
                        SendCommandFailure(clientId, result, sendResponse);
                        return result;
                    }

                    if (!inventory.TryAddAll(stack))
                    {
                        if (commandKind == SurvivalCommandKind.StationWithdrawInput)
                            station.TryDepositInput(stack);
                        else
                            station.TryDepositFuel(stack);

                        result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.InventoryFull, requestId, stack);
                        SendCommandFailure(clientId, result, sendResponse);
                        return result;
                    }

                    result = SurvivalCommandResult.Accept(commandKind, requestId, stack);
                    break;
                }

                default:
                {
                    result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.InvalidTransfer, requestId);
                    SendCommandFailure(clientId, result, sendResponse);
                    return result;
                }
            }

            AcceptedStationCommandCount++;
            StationRevision++;
            SendInventorySnapshot(clientId);
            if (commandKind == SurvivalCommandKind.StationOpen)
            {
                var opened = new StorageVisit<SmeltingStationModel>(position, station, requestId);
                if (sendResponse)
                {
                    containerObservers.Remove(clientId);
                    if (recipeObservers.TryGetValue(clientId, out var previous) && previous.Position == position)
                        recipeObservers.Remove(clientId);
                    stationObservers[clientId] = opened;
                    SendStationSnapshot(clientId, position, opening: true);
                }
                else
                    localStation = opened;
            }
            else
            {
                RefreshStationObservers(station);
                SendCommandResult(clientId, result, sendResponse);
            }
            RefreshLocalInventoryReference();
            LastCommandResult = result;
            return result;
        }

        bool SendStationCommandRequest(
            uint requestId, SurvivalCommandKind commandKind, BlockPosition position, int slot, ItemStack expected, int count) =>
            SendCommandRequest(commandKind, requestId, (ref FastBufferWriter writer) =>
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, position);
                writer.WriteValueSafe(commandKind == SurvivalCommandKind.StationOpen ? 0u : localStation.Visit);
                if (commandKind is SurvivalCommandKind.StationOpen or SurvivalCommandKind.StationClose)
                    return;
                if (StationUsesSlot(commandKind))
                    SurvivalSyncWireCodec.WriteExpectedSlot(ref writer, slot, expected);
                else
                    SurvivalSyncWireCodec.WriteItemStack(ref writer, expected);
                writer.WriteValueSafe(count);
            }, position);

        void SendStationSnapshot(ulong clientId, BlockPosition position, bool opening = false)
        {
            if (!stationObservers.TryGetValue(clientId, out var view) || !view.Position.Equals(position) ||
                !stationModels.TryGetValue(position, out var station) || !ReferenceEquals(station, view.Model))
                return;

            SendStationSnapshot(clientId, view, opening);
        }

        void SendStationSnapshot(ulong clientId, StorageVisit<SmeltingStationModel> view, bool opening)
        {
            var station = view.Model;
            var position = view.Position;
            if (!CanShareInventoryWith(clientId))
                return;

            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null ||
                !networkManager.IsListening ||
                !networkManager.IsServer ||
                clientId == networkManager.LocalClientId)
            {
                return;
            }

            RegisterMessageHandlers();
            var writer = new FastBufferWriter(512, Allocator.Temp, StationSnapshotMessageBytes);

            try
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, position);
                writer.WriteValueSafe((int)station.StationType);
                writer.WriteValueSafe(view.Visit);
                writer.WriteValueSafe(opening);
                writer.WriteValueSafe(station.InputSlotCount);
                for (int slot = 0; slot < station.InputSlotCount; slot++)
                    SurvivalSyncWireCodec.WriteItemStack(ref writer, station.GetInput(slot));
                SurvivalSyncWireCodec.WriteItemStack(ref writer, station.Fuel);
                SurvivalSyncWireCodec.WriteItemStack(ref writer, station.Output);
                writer.WriteValueSafe(station.IsActive);
                writer.WriteValueSafe(station.IsActive ? station.ActiveRecipe.Output.ItemId.Value : string.Empty);
                writer.WriteValueSafe(station.ProgressTicks);
                networkManager.CustomMessagingManager.SendNamedMessage(StationSnapshotMessage, clientId, writer, InventorySnapshotDelivery);
            }
            finally
            {
                writer.Dispose();
            }
        }

        bool WithinStationReach(ulong clientId, BlockPosition position) =>
            TryResolveClientWorldPosition(clientId, out Vector3 head) &&
            IsBlockWithinInteractionReach(head, position) &&
            StationProximity.IsWithinRadius(ToBlockPosition(head), position);

        bool IsCurrentStation(StorageVisit<SmeltingStationModel> view)
        {
            VoxelWorld world = ResolveWorldOrNull();
            return world != null && world.Contains(view.Position) &&
                stationModels.TryGetValue(view.Position, out var model) && ReferenceEquals(model, view.Model) &&
                StationProximity.TryGetStationForBlock(world.GetBlock(view.Position), out var type) &&
                model.StationType == type;
        }

        static bool HasBatch(SmeltingStationModel model)
        {
            if (model.IsActive || !model.Output.IsEmpty) return true;
            for (int i = 0; i < model.InputSlotCount; i++)
                if (!model.GetInput(i).IsEmpty) return true;
            return false;
        }

        void RefreshStationObservers(SmeltingStationModel changed = null, bool contentChanged = true)
        {
            if (localStation.Model != null && !IsActiveClientOnly() &&
                (!IsCurrentStation(localStation) ||
                 (localTrackedHead != null && !WithinStationReach(ResolveLocalClientId(), localStation.Position))))
            {
                var position = localStation.Position;
                localStation = default;
                StationRemoved?.Invoke(position);
            }
            if (recipeObservers.Count != 0 && contentChanged)
                RefreshVisits(recipeObservers, changed, readOnly: true);
            RefreshVisits(stationObservers, changed, readOnly: false);
        }

        void RefreshVisits(Dictionary<ulong, StorageVisit<SmeltingStationModel>> visits,
            SmeltingStationModel changed, bool readOnly)
        {
            if (visits.Count == 0)
                return;
            staleObservers.Clear();
            foreach (var pair in visits)
            {
                var view = pair.Value;
                if (!CanShareInventoryWith(pair.Key) || !IsCurrentStation(view) || !WithinStationReach(pair.Key, view.Position) ||
                    readOnly && !HasBatch(view.Model))
                {
                    staleObservers.Add(pair.Key);
                    SendStationRemovedSnapshot(pair.Key, view.Position, view.Visit);
                }
                else if (ReferenceEquals(view.Model, changed))
                    SendStationSnapshot(pair.Key, view, opening: false);
            }
            foreach (ulong client in staleObservers)
                visits.Remove(client);
        }

        void SendStationRemovedSnapshot(ulong clientId, BlockPosition position, uint visit)
        {
            if (!CanShareInventoryWith(clientId))
                return;

            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null ||
                !networkManager.IsListening ||
                !networkManager.IsServer ||
                clientId == networkManager.LocalClientId)
            {
                return;
            }

            RegisterMessageHandlers();
            var writer = new FastBufferWriter(512, Allocator.Temp, StationSnapshotMessageBytes);

            try
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, position);
                writer.WriteValueSafe(StationRemovedSnapshotType);
                writer.WriteValueSafe(visit);
                writer.WriteValueSafe(false);
                networkManager.CustomMessagingManager.SendNamedMessage(StationSnapshotMessage, clientId, writer, InventorySnapshotDelivery);
            }
            finally
            {
                writer.Dispose();
            }
        }

        void HandleStationSnapshotMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsMessageFromHost(senderClientId))
                return;

            if (!reader.TryBeginRead(sizeof(int) * 5 + sizeof(bool)))
                return;
            BlockPosition position = SurvivalSyncWireCodec.ReadBlockPosition(ref reader);
            reader.ReadValueSafe(out int stationTypeValue);
            reader.ReadValueSafe(out uint visit);
            reader.ReadValueSafe(out bool opening);
            var target = localStation.Matches(position, visit) ? localStation : localRecipe;
            if (opening ? !IsPendingOpen(visit, position, SurvivalCommandKind.StationOpen)
                        : !target.Matches(position, visit))
                return;
            if (stationTypeValue == StationRemovedSnapshotType)
            {
                if (!opening && reader.Position == reader.Length)
                    RemoveStationModel(position, broadcast: false);
                return;
            }

            var stationType = (CraftingStation)stationTypeValue;
            if (ResolveWorldOrNull()?.Contains(position) != true ||
                !SmeltingStationModel.IsTimedStation(stationType) || !reader.TryBeginRead(sizeof(int)) ||
                (!opening && target.Model.StationType != stationType))
                return;
            reader.ReadValueSafe(out int inputCount);
            if (inputCount != SmeltingStationModel.InputSlotCountFor(stationType))
                return;
            if (stationSnapshotInputs.Length < inputCount)
                stationSnapshotInputs = new ItemStack[inputCount];
            for (int slot = 0; slot < inputCount; slot++)
            {
                if (!SurvivalSyncWireCodec.TryReadItemStack(ref reader, out stationSnapshotInputs[slot]) ||
                    !IsValidStationStack(stationSnapshotInputs[slot]))
                    return;
            }
            for (int slot = inputCount; slot < stationSnapshotInputs.Length; slot++)
                stationSnapshotInputs[slot] = ItemStack.Empty;
            if (!SurvivalSyncWireCodec.TryReadItemStack(ref reader, out ItemStack fuel))
                return;
            if (!SurvivalSyncWireCodec.TryReadItemStack(ref reader, out ItemStack output))
                return;
            if (!reader.TryBeginRead(sizeof(bool)))
                return;
            reader.ReadValueSafe(out bool isActive);
            if (!SurvivalSyncWireCodec.TryReadBoundedNetworkString(ref reader, SurvivalSyncWireCodec.MaxNetworkItemIdChars, out string activeOutputItemId))
                return;
            if (!reader.TryBeginRead(sizeof(int)))
                return;
            reader.ReadValueSafe(out int progressTicks);
            if (reader.Position != reader.Length || !IsValidStationStack(fuel) || !IsValidStationStack(output) ||
                progressTicks < 0 || isActive == string.IsNullOrWhiteSpace(activeOutputItemId))
                return;
            CraftingRecipe activeRecipe = isActive
                ? FindStationRecipeByOutput(stationType, new ItemId(activeOutputItemId))
                : null;
            if (isActive ? activeRecipe == null || progressTicks >= activeRecipe.TimeTicks : progressTicks != 0)
                return;

            if (opening && localStation.Model != null && !localStation.Position.Equals(position))
                stationModels.Remove(localStation.Position);
            if (opening && localRecipe.Position == position) localRecipe = default;
            var model = GetOrCreateStationModel(position, stationType);
            model.ApplyHostSnapshot(stationSnapshotInputs, fuel, output, activeRecipe, progressTicks);
            StationRevision++;
            ReceivedStationSnapshotCount++;
            if (opening)
            {
                localStation = new StorageVisit<SmeltingStationModel>(position, model, visit);
                CompletePendingOpen(visit, position, SurvivalCommandKind.StationOpen);
            }
        }

        bool IsValidStationStack(ItemStack stack) =>
            stack.IsEmpty || (ResolveItemRegistry().TryGet(stack.ItemId, out ItemDefinition definition) &&
                              stack.Count <= definition.MaxStackSize);

        CraftingRecipe FindStationRecipeByOutput(CraftingStation stationType, ItemId outputItemId)
        {
            if (ResolveRecipeBook().TryGetByOutput(outputItemId, out CraftingRecipe recipe) &&
                recipe.RequiredStation == stationType && recipe.TimeTicks > 0)
            {
                return recipe;
            }

            return null;
        }
    }
}
