using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Networking
{
    public enum SurvivalCommandKind
    {
        None,
        HarvestResource,
        CraftRecipe,
        SharedCrateDeposit,
        SharedCrateWithdraw,
        PlaceBlock,
        StripLog,
        TillSoil,
        PlantSeed,
        RepairTool,
        StationOpen,
        ContainerOpen,
        StationDepositInput,
        StationDepositFuel,
        StationCollectOutput,
        StationWithdrawInput,
        StationWithdrawFuel,
        UseConsumable,
        FillBucket,
        PourBucket,
        DeathDropInventory,
        SwapSlots,
        DropItem,
        PickupItem,
        ContainerDeposit,
        ContainerWithdraw,
        ContainerClose,
        StationClose,
        MiningSwing,
        ToggleDoor
    }

    public enum SurvivalCommandFailureReason
    {
        None,
        AwaitingHostWorldSnapshot,
        HostOnlyAuthorityOperation,
        HarvestRejected,
        MutationRejected,
        MissingRecipe,
        CraftingRejected,
        InvalidTransfer,
        InventoryFull,
        SharedCrateEmpty,
        DuplicateRequest,
        NotPlaceable,
        PlacementRejected,
        NotStrippable,
        StripRejected,
        NotTillable,
        TillRejected,
        TillRequiresWater,
        NotPlantable,
        PlantRejected,
        RepairRejected,
        NotAStation,
        StationRejected,
        NotConsumable,
        NotBucketUse,
        BucketRejected,
        GameModeRejected,
        OutOfReach,
        // The client already has the maximum number of unanswered commands in flight
        // (ruleset §14); the command is refused locally and never sent.
        PendingRequestLimitReached,
        // Appended, so existing values keep their ordinals on the wire.
        // A death drop was requested again inside the cooldown. The server has no authoritative
        // death state to validate against, so this bounds the request rather than judging it.
        DeathDropCooldown,
        // Local feedback only. A peer owns its own vitals, including when joining a host.
        NoConsumableBenefit
    }

    public readonly struct SurvivalCommandResult
    {
        public SurvivalCommandResult(
            bool accepted,
            bool pendingHostValidation,
            bool duplicate,
            SurvivalCommandKind commandKind,
            SurvivalCommandFailureReason failureReason,
            uint requestId,
            ItemStack item,
            BlockHarvestFailureReason harvestFailureReason,
            CraftingFailureReason craftingFailureReason,
            BlockId affectedBlock = default)
        {
            Accepted = accepted;
            PendingHostValidation = pendingHostValidation;
            IsDuplicate = duplicate;
            CommandKind = commandKind;
            FailureReason = failureReason;
            RequestId = requestId;
            Item = item;
            HarvestFailureReason = harvestFailureReason;
            CraftingFailureReason = craftingFailureReason;
            AffectedBlock = affectedBlock;
        }

        public bool Accepted { get; }
        public bool PendingHostValidation { get; }
        public bool IsDuplicate { get; }
        public SurvivalCommandKind CommandKind { get; }
        public SurvivalCommandFailureReason FailureReason { get; }
        public uint RequestId { get; }
        public ItemStack Item { get; }
        public BlockHarvestFailureReason HarvestFailureReason { get; }
        public CraftingFailureReason CraftingFailureReason { get; }

        // The item dropped by a block can have a different material, or there may be
        // no drop at all. Carry the actual edit across both orders of delta and reply.
        public BlockId AffectedBlock { get; }

        public static SurvivalCommandResult Accept(
            SurvivalCommandKind commandKind,
            uint requestId,
            ItemStack item = default,
            BlockId affectedBlock = default)
        {
            return new SurvivalCommandResult(
                accepted: true,
                pendingHostValidation: false,
                duplicate: false,
                commandKind,
                SurvivalCommandFailureReason.None,
                requestId,
                item,
                BlockHarvestFailureReason.None,
                CraftingFailureReason.None,
                affectedBlock);
        }

        public static SurvivalCommandResult RequestSent(SurvivalCommandKind commandKind, uint requestId)
        {
            return new SurvivalCommandResult(
                accepted: false,
                pendingHostValidation: true,
                duplicate: false,
                commandKind,
                SurvivalCommandFailureReason.None,
                requestId,
                default,
                BlockHarvestFailureReason.None,
                CraftingFailureReason.None);
        }

        public static SurvivalCommandResult DuplicateResult(SurvivalCommandKind commandKind, uint requestId)
        {
            return new SurvivalCommandResult(
                accepted: false,
                pendingHostValidation: false,
                duplicate: true,
                commandKind,
                SurvivalCommandFailureReason.DuplicateRequest,
                requestId,
                default,
                BlockHarvestFailureReason.None,
                CraftingFailureReason.None);
        }

        public static SurvivalCommandResult Reject(
            SurvivalCommandKind commandKind,
            SurvivalCommandFailureReason failureReason,
            uint requestId = 0,
            ItemStack item = default,
            BlockHarvestFailureReason harvestFailureReason = BlockHarvestFailureReason.None,
            CraftingFailureReason craftingFailureReason = CraftingFailureReason.None)
        {
            if (failureReason == SurvivalCommandFailureReason.None)
                throw new ArgumentException("Rejected survival commands must include a concrete reason.", nameof(failureReason));

            return new SurvivalCommandResult(
                accepted: false,
                pendingHostValidation: false,
                duplicate: false,
                commandKind,
                failureReason,
                requestId,
                item,
                harvestFailureReason,
                craftingFailureReason);
        }
    }

    public readonly struct SurvivalSyncDiagnostics
    {
        public SurvivalSyncDiagnostics(MultiplayerSurvivalSync sync)
        {
            ReceivedHarvestRequestCount = sync.ReceivedHarvestRequestCount;
            ReceivedPlaceRequestCount = sync.ReceivedPlaceRequestCount;
            AcceptedPlaceCount = sync.AcceptedPlaceCount;
            ReceivedStripLogRequestCount = sync.ReceivedStripLogRequestCount;
            AcceptedStripLogCount = sync.AcceptedStripLogCount;
            ReceivedTillRequestCount = sync.ReceivedTillRequestCount;
            AcceptedTillCount = sync.AcceptedTillCount;
            ReceivedPlantRequestCount = sync.ReceivedPlantRequestCount;
            AcceptedPlantCount = sync.AcceptedPlantCount;
            ReceivedRepairRequestCount = sync.ReceivedRepairRequestCount;
            AcceptedRepairCount = sync.AcceptedRepairCount;
            ReceivedConsumableRequestCount = sync.ReceivedConsumableRequestCount;
            AcceptedConsumableCount = sync.AcceptedConsumableCount;
            ReceivedBucketRequestCount = sync.ReceivedBucketRequestCount;
            AcceptedBucketCount = sync.AcceptedBucketCount;
            ReceivedStationCommandRequestCount = sync.ReceivedStationCommandRequestCount;
            AcceptedStationCommandCount = sync.AcceptedStationCommandCount;
            ReceivedStationSnapshotCount = sync.ReceivedStationSnapshotCount;
            ReceivedCraftRequestCount = sync.ReceivedCraftRequestCount;
            ReceivedCrateTransferRequestCount = sync.ReceivedCrateTransferRequestCount;
            AcceptedHarvestCount = sync.AcceptedHarvestCount;
            AcceptedCraftCount = sync.AcceptedCraftCount;
            AcceptedCrateTransferCount = sync.AcceptedCrateTransferCount;
            ReceivedDeathDropRequestCount = sync.ReceivedDeathDropRequestCount;
            AcceptedDeathDropCount = sync.AcceptedDeathDropCount;
            RejectedCommandCount = sync.RejectedCommandCount;
            RateLimitedCommandRequestCount = sync.RateLimitedCommandRequestCount;
            ReceivedInventorySnapshotCount = sync.ReceivedInventorySnapshotCount;
            ReceivedSharedCrateSnapshotCount = sync.ReceivedSharedCrateSnapshotCount;
            LastSentCommandRequestId = sync.LastSentCommandRequestId;
            LastCompletedCommandRequestId = sync.LastCompletedCommandRequestId;
        }

        public int ReceivedHarvestRequestCount { get; }
        public int ReceivedPlaceRequestCount { get; }
        public int AcceptedPlaceCount { get; }
        public int ReceivedStripLogRequestCount { get; }
        public int AcceptedStripLogCount { get; }
        public int ReceivedTillRequestCount { get; }
        public int AcceptedTillCount { get; }
        public int ReceivedPlantRequestCount { get; }
        public int AcceptedPlantCount { get; }
        public int ReceivedRepairRequestCount { get; }
        public int AcceptedRepairCount { get; }
        public int ReceivedConsumableRequestCount { get; }
        public int AcceptedConsumableCount { get; }
        public int ReceivedBucketRequestCount { get; }
        public int AcceptedBucketCount { get; }
        public int ReceivedStationCommandRequestCount { get; }
        public int AcceptedStationCommandCount { get; }
        public int ReceivedStationSnapshotCount { get; }
        public int ReceivedCraftRequestCount { get; }
        public int ReceivedCrateTransferRequestCount { get; }
        public int AcceptedHarvestCount { get; }
        public int AcceptedCraftCount { get; }
        public int AcceptedCrateTransferCount { get; }
        public int ReceivedDeathDropRequestCount { get; }
        public int AcceptedDeathDropCount { get; }
        public int RejectedCommandCount { get; }
        public int RateLimitedCommandRequestCount { get; }
        public int ReceivedInventorySnapshotCount { get; }
        public int ReceivedSharedCrateSnapshotCount { get; }
        public uint LastSentCommandRequestId { get; }
        public uint LastCompletedCommandRequestId { get; }
    }

    [DisallowMultipleComponent]
    public sealed partial class MultiplayerSurvivalSync : MonoBehaviour
    {
        const string CommandRequestMessage = "Blockiverse.Survival.CommandRequest";
        const string CommandResultMessage = "Blockiverse.Survival.CommandResult";
        const string InventorySnapshotMessage = "Blockiverse.Survival.InventorySnapshot";
        const string SharedCrateSnapshotMessage = "Blockiverse.Survival.SharedCrateSnapshot";
        const string InventoryReadyMessage = "Blockiverse.Survival.InventoryReady";
        const string PlayerHelloMessage = "Blockiverse.Survival.PlayerHello";
        const string PlayerCrouchStateMessage = "Blockiverse.Survival.PlayerCrouchState";
        const int CommandRequestMessageBytes = sizeof(uint) + sizeof(int) + 2 * SurvivalSyncWireCodec.MaxSlotBytes;

        /// <summary>Maximum unanswered survival commands before new ones are refused (ruleset §14).</summary>
        public const int MaxPendingCommandRequests = 64;

        /// <summary>
        /// How many timed-out commands keep their descriptor after they stop counting against
        /// <see cref="MaxPendingCommandRequests"/>. Giving up on a reply must not erase what the
        /// request was: a host answer that arrives late is still authoritative, and the position
        /// it refers to exists nowhere else on the client. Without this the late reply applies to
        /// the world while the acting player gets no cue, no impact effect, no haptic, and — for a
        /// harvest — never pays the stamina, because all of that hangs off the feedback event.
        /// </summary>
        const int MaxRetainedExpiredCommandRequests = MaxPendingCommandRequests;

        /// <summary>
        /// How long a survival command may go unanswered before the client stops waiting on it.
        /// Without this the pending set only ever grows: a host that silently drops commands
        /// (rate limiting, a handler that threw) would otherwise wedge the client at the cap for
        /// the rest of the session. Longer than the block-mutation timeout because a survival
        /// command can legitimately wait on host-side station work.
        /// </summary>
        public const float PendingCommandRequestTimeoutSeconds = 5.0f;
        const int CommandResultMessageBytes = 64 + 2 * SurvivalSyncWireCodec.MaxSlotBytes;
        const int InventorySnapshotMessageBytes = 8 + Inventory.DefaultSlotCount * SurvivalSyncWireCodec.MaxSlotBytes;
        const int PlayerHelloMessageBytes = 192;
        const int PlayerCrouchStateMessageBytes = 1;
        static readonly NetworkDelivery InventorySnapshotDelivery = NetworkDelivery.ReliableFragmentedSequenced;
        public const int SharedCrateSlotCount = Inventory.SharedCrateSlotCount;
        const int MaxNetworkPlayerGuidChars = 64;
        const int MaxNetworkPlayerSecretChars = 64;
        const double HostHarvestRateGraceSeconds = 0.15d;
        const int HostCommandRateLimitMaxRequests = 30;
        const double HostCommandRateLimitWindowSeconds = 1.0d;
        const float CrouchStateHeartbeatSeconds = 0.25f;

        [SerializeField] BlockiverseNetworkSession session;
        [SerializeField] MultiplayerChunkAuthoritySync chunkAuthoritySync;
        [SerializeField] MonoBehaviour worldManagerObject;
        MultiplayerWorldReference worldReference;
        IMultiplayerWorldContext worldManager => worldReference.Resolve(worldManagerObject);

        readonly Dictionary<ulong, Inventory> inventoriesByClientId = new();
        readonly HashSet<ulong> waitingForAuthorization = new();
        readonly HashSet<ulong> inventoryReadyClients = new();
        bool sentHello;

        // Cumulative diagnostics also include earlier connections. The join UI needs this session.
        public bool HasHostInventorySnapshotForSession { get; private set; }
        readonly Dictionary<ulong, string> playerIdentityKeysByClientId = new();
        // Inventories held for disconnected players so a reconnect reclaims them. The key is
        // supplied by the CLIENT (its PlayerHello identity), so without a bound a peer can grow
        // this without limit by reconnecting under fresh identities -- and it is serialized into
        // every save, so it grows the world on disk too. Bounded and aged instead.
        readonly Dictionary<string, Inventory> stashedInventoriesByIdentityKey = new();
        readonly List<string> stashedIdentityOrder = new();
        public const int DefaultMaxStashedPlayers = 64;
        int maxStashedPlayers = DefaultMaxStashedPlayers;

        // Operators raise this when a server has more regular players than the default window.
        public void ConfigureMaxStashedPlayers(int value) =>
            maxStashedPlayers = value > 0 ? value : DefaultMaxStashedPlayers;

        public int StashedPlayerCount => stashedInventoriesByIdentityKey.Count;

        // Least-recently-stashed eviction. An inventory with nothing in it is not worth a slot at
        // all, so those are dropped rather than stored -- which is also what a churn attack
        // produces, since a fresh identity has an empty inventory.
        void StashInventory(string identityKey, Inventory inventory)
        {
            if (string.IsNullOrEmpty(identityKey) || inventory == null)
                return;

            if (IsInventoryEmpty(inventory))
            {
                ForgetStashedInventory(identityKey);
                return;
            }

            if (!stashedInventoriesByIdentityKey.ContainsKey(identityKey))
                stashedIdentityOrder.Add(identityKey);
            else
                TouchStashOrder(identityKey);

            stashedInventoriesByIdentityKey[identityKey] = inventory;

            while (stashedIdentityOrder.Count > maxStashedPlayers)
            {
                string oldest = stashedIdentityOrder[0];
                stashedIdentityOrder.RemoveAt(0);
                stashedInventoriesByIdentityKey.Remove(oldest);
            }
        }

        void TouchStashOrder(string identityKey)
        {
            if (stashedIdentityOrder.Remove(identityKey))
                stashedIdentityOrder.Add(identityKey);
        }

        void ForgetStashedInventory(string identityKey)
        {
            stashedInventoriesByIdentityKey.Remove(identityKey);
            stashedIdentityOrder.Remove(identityKey);
        }

        static bool IsInventoryEmpty(Inventory inventory)
        {
            for (int index = 0; index < inventory.SlotCount; index++)
            {
                if (!inventory.GetSlot(index).IsEmpty)
                    return false;
            }

            return true;
        }
        readonly Dictionary<ulong, ProcessedRequestWindow> processedRequestsByClientId = new();
        // PlayerHello was unlimited and is the most attractive channel to abuse: each one can
        // create a stashed-inventory entry. Crouch state was unlimited and is now trusted for
        // placement validation (see ProcessHostPlace), so it must not be floodable either.
        readonly PerClientRequestRateLimiter playerHelloRateLimiter = new(maxRequests: 5, windowSeconds: 10.0);
        readonly PerClientRequestRateLimiter crouchStateRateLimiter = new(maxRequests: 20, windowSeconds: 1.0);

        // Counting violations without acting on them means a client can hammer a channel forever
        // and the server just absorbs it. Sustained abuse now ends the connection.
        readonly BlockiverseAbuseLedger abuseLedger = new();

        // The player guid a connected client authenticated as, for operator tooling. `ban` takes a
        // player id, so a server that never reveals one makes its own moderation commands unusable.
        public bool TryGetPlayerIdForClient(ulong clientId, out string playerId)
        {
            playerId = null;
            if (!playerIdentityKeysByClientId.TryGetValue(clientId, out string identityKey) ||
                string.IsNullOrEmpty(identityKey))
            {
                return false;
            }

            // Only the guid identifies a player to the operator. Keep the verifier private.
            int separator = identityKey.IndexOf('_');
            playerId = separator > 0 ? identityKey.Substring(0, separator) : identityKey;
            return true;
        }

        // Disconnects any connected client authenticated as this player. Adding an id to a ban file
        // without this leaves the banned player in the world until they choose to leave.
        public int DisconnectPlayer(string playerId, string reason)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || !networkManager.IsServer || string.IsNullOrEmpty(playerId))
                return 0;

            var targets = new List<ulong>();
            foreach (ulong clientId in networkManager.ConnectedClientsIds)
            {
                if (clientId == networkManager.LocalClientId)
                    continue;
                bool matchesGuid = TryGetPlayerIdForClient(clientId, out string candidate) &&
                    string.Equals(candidate, playerId, StringComparison.OrdinalIgnoreCase);
                bool matchesAccount = survivalAuthGate != null &&
                    survivalAuthGate.TryGetMetaUserId(clientId, out ulong verified) &&
                    string.Equals($"meta:{verified}", playerId, StringComparison.OrdinalIgnoreCase);
                if (matchesGuid || matchesAccount)
                {
                    targets.Add(clientId);
                }
            }

            foreach (ulong clientId in targets)
                networkManager.DisconnectClient(clientId, reason);

            return targets.Count;
        }

        readonly PerClientRequestRateLimiter hostCommandRateLimiter =
            new(HostCommandRateLimitMaxRequests, HostCommandRateLimitWindowSeconds);
        readonly Dictionary<uint, (SurvivalCommandKind kind, BlockPosition position, float createdAtSeconds)> pendingCommandRequests = new();
        readonly List<uint> expiredCommandRequestScratch = new();
        readonly Dictionary<uint, (SurvivalCommandKind kind, BlockPosition position)> expiredCommandRequests = new();
        readonly Queue<uint> expiredCommandRequestOrder = new();
        float clientCommandElapsedSeconds;
        readonly Dictionary<ulong, double> lastAcceptedHarvestTimeByClientId = new();
        readonly Dictionary<ulong, bool> lastKnownCrouchStateByClientId = new();

        NetworkManager subscribedNetworkManager;
        ItemRegistry itemRegistry;
        CraftingRecipeBook recipeBook;
        ResourceHarvestService harvestService;
        GroundItemStore groundItems;
        Inventory localInventory;
        Inventory sharedCrateInventory;
        Func<double> hostCommandTimeProvider;
        Func<bool> localCrouchStateProvider;
        Transform localTrackedHead;
        internal Transform LocalTrackedHead => localTrackedHead;

        public void ConfigureLocalTrackedHead(Transform head) => localTrackedHead = head;
        // A hidden menu can still remember its previous request. Keep allocating
        // across reconnects so a new command cannot immediately inherit that ID.
        uint nextCommandRequestId = 1;
        bool messagesRegistered;
        bool hasSentLocalCrouchState;
        bool lastSentLocalCrouchState;
        float nextCrouchStateHeartbeatTime;

        public Inventory LocalInventory => GetInventory(ResolveLocalClientId());
        public Inventory SharedCrateInventory => sharedCrateInventory ??= CreateSharedCrateInventory();
        public GroundItemStore GroundItems
        {
            get
            {
                EnsureGroundWorld();
                return groundItems ??= new GroundItemStore(itemRegistry);
            }
        }
        public SurvivalCommandResult LastCommandResult { get; private set; }
        public int PendingCommandRequestCount => pendingCommandRequests.Count;
        public bool IsAwaitingHost(uint requestId) => requestId != 0 && pendingCommandRequests.ContainsKey(requestId);

        public event Action LocalInventoryChanged;
        // Selecting the equipped stack does not mutate the inventory. Keep the
        // belt in sync with other screens without refreshing every open recipe.
        public event Action LocalHotbarSelectionChanged;
        public event Action SharedCrateChanged;

        public event Action<SurvivalCommandResult, BlockPosition> CommandFeedback;

        /// <summary>
        /// The single pinned recipe (voxel_survival_menus §6.10a).
        ///
        /// ⚠ CLIENT-LOCAL AND SESSION-ONLY — a deliberate second carve-out from this class's
        /// host-authoritative contract, alongside vitals. Everything else here is replication:
        /// clients send requests and mirror host snapshots. The pin is not. It MUST NEVER enter a
        /// survival command, a sync snapshot, or the save file.
        ///
        /// Stated explicitly because a client-local field living inside the replication component
        /// reads like an oversight, and "fixing" the inconsistency would put a HUD convenience on
        /// the wire and into the player save for no gain — a pin changes no world state, so
        /// host authority buys nothing.
        ///
        /// It lives here because this component is generated unconditionally into the Boot scene
        /// (BlockiverseProjectBootstrapper.Scenes.cs), so it exists in single-player too, and it
        /// already owns local survival state and the inventory-change events the HUD refreshes on.
        /// </summary>
        public RecipePinState RecipePin { get; } = new(CraftingRecipeBook.Default);

        void RaiseCommandFeedback(SurvivalCommandResult result, BlockPosition position)
        {
            // Auto-unpin (§6.10a): crafting the pinned recipe is the tracked goal completing.
            // Hooked here rather than in TrySubmitCraft because a client's craft is only ACCEPTED
            // later, when the host's result arrives — and this is the one path both the
            // host/single-player and deferred-client completions funnel through.
            if (result.Accepted && (result.CommandKind == SurvivalCommandKind.CraftRecipe ||
                                    result.CommandKind == SurvivalCommandKind.StationCollectOutput))
                RecipePin.OnRecipeCrafted(result.Item.ItemId);

            if (result.Accepted && result.CommandKind == SurvivalCommandKind.StationOpen &&
                stationModels.TryGetValue(position, out SmeltingStationModel model))
                StationOpenRequested?.Invoke(position, model.StationType);
            if (result.Accepted && result.CommandKind == SurvivalCommandKind.ContainerOpen &&
                localContainer.Model != null && localContainer.Position.Equals(position))
                ContainerOpenRequested?.Invoke(position, localContainer.Model);
            CommandFeedback?.Invoke(result, position);
        }

        SurvivalCommandResult CompleteLocalCommand(SurvivalCommandResult result, BlockPosition position = default)
        {
            LastCommandResult = result;
            if (!result.IsDuplicate)
                RaiseCommandFeedback(result, position);
            return result;
        }

        double HostCommandTimeSeconds => hostCommandTimeProvider?.Invoke() ?? Time.unscaledTimeAsDouble;

        readonly List<ulong> staleLocalInventoryIds = new();

        int selectedHotbarSlotIndex;
        string guestDestination;
        int reconnectSlot;

        // Only the slot number follows a reconnect. Never retain item stacks or replay a
        // tracked pose after leaving. A different host, port or transport starts on slot 1.
        internal void PrepareGuestDestination(string destination)
        {
            if (guestDestination != destination)
                reconnectSlot = 0;
            guestDestination = destination;
        }

        public int SelectedHotbarSlotIndex
        {
            get => selectedHotbarSlotIndex;
            set
            {
                int hotbar = LocalInventory.HotbarSlotCount;
                int next = hotbar > 0 ? Mathf.Clamp(value, 0, hotbar - 1) : 0;
                if (selectedHotbarSlotIndex == next) return;
                selectedHotbarSlotIndex = next;
                LocalHotbarSelectionChanged?.Invoke();
            }
        }

        public void SetSelectedHotbarSlot(int slotIndex) => SelectedHotbarSlotIndex = slotIndex;

        public bool LocalToolHandIsLeft { get; private set; }
        public bool LocalToolHandTracked { get; private set; }

        string localCreativeLight;

        // Creative selection belongs to the local host's catalog. The
        // network still carries only a hand and a slot from guests.
        public void SetLocalToolHand(bool left, bool tracked, BlockId creativeSelection = default)
        {
            LocalToolHandIsLeft = left;
            LocalToolHandTracked = tracked;
            localCreativeLight = tracked && CurrentMode == PlayerModeState.Creative &&
                (creativeSelection == BlockRegistry.Glowwick || creativeSelection == BlockRegistry.LumenLamp)
                ? BlockRegistry.Default.Get(creativeSelection).CanonicalId : null;
        }

        public string LocalEquippedToolId => ResolveEquippedToolId(ResolveLocalClientId(), selectedHotbarSlotIndex);
        public string LocalEquippedItemId => ResolveEquippedItemId(ResolveLocalClientId(), selectedHotbarSlotIndex);

        public string ResolveEquippedToolId(ulong clientId, int slot) =>
            ResolveEquippedDefinition(clientId, slot) is { Kind: ItemKind.Tool } tool ? tool.CanonicalId : null;

        public string ResolveEquippedItemId(ulong clientId, int slot)
        {
            if (CurrentMode == PlayerModeState.Creative && clientId == ResolveLocalClientId())
                return CanUseCreativeMode && slot == selectedHotbarSlotIndex ? localCreativeLight : null;

            return ResolveEquippedDefinition(clientId, slot)?.CanonicalId;
        }

        public bool EquippedItemIsConsumable =>
            ResolveEquippedDefinition(ResolveLocalClientId(), selectedHotbarSlotIndex)?.Kind == ItemKind.Consumable;
        public bool EquippedItemTargetsFluid => EquippedItem.IsEmpty || EquippedItem.ItemId == ItemId.EmptyBucket;

        ItemDefinition ResolveEquippedDefinition(ulong clientId, int slot)
        {
            Inventory inventory = GetInventory(clientId);
            if (slot < 0 || slot >= inventory.HotbarSlotCount)
                return null;

            ItemStack stack = inventory.GetSlot(slot);
            return !stack.IsEmpty &&
                   (itemRegistry ?? ItemRegistry.Default).TryGet(stack.ItemId, out ItemDefinition definition)
                ? definition : null;
        }

        readonly SurvivalCreativeModeSwitch modeSwitch = new();
        public PlayerModeState CurrentMode => modeSwitch.CurrentMode;
        public bool CanUseCreativeMode => worldManager != null &&
            CreativePermissionPolicy.CanUseCreativeMode(worldManager.GameMode, IsActiveClientOnly());
        public bool CanToggleMode => worldManager != null &&
            CreativePermissionPolicy.CanTogglePlayerMode(worldManager.GameMode, modeSwitch.CurrentMode, IsActiveClientOnly());

        public void ConfigureLocalCrouchStateProvider(Func<bool> crouchStateProvider)
        {
            localCrouchStateProvider = crouchStateProvider;
        }

        public void ReleaseLocalInput(Func<bool> crouchStateProvider, Transform head)
        {
            if (localCrouchStateProvider != crouchStateProvider)
                return;
            localCrouchStateProvider = null;
            if (ReferenceEquals(localTrackedHead, head))
                localTrackedHead = null;
        }

        public bool ToggleMode()
        {
            if (!CanToggleMode)
                return false;

            if (modeSwitch.CurrentMode == PlayerModeState.Survival && !CanUseCreativeMode)
                return false;

            localCreativeLight = null;
            if (modeSwitch.CurrentMode == PlayerModeState.Survival)
                modeSwitch.SwitchToCreative(LocalInventory);
            else
                modeSwitch.SwitchToSurvival(LocalInventory);

            LocalInventoryChanged?.Invoke();
            return true;
        }

        public void SetMode(PlayerModeState mode)
        {
            if (mode == modeSwitch.CurrentMode)
                return;

            ToggleMode();
        }

        public Inventory BuildPersistedInventory()
        {
            if (modeSwitch.CurrentMode == PlayerModeState.Survival || !modeSwitch.HasSurvivalSnapshot)
                return LocalInventory;

            Inventory inventory = CreatePlayerInventory();
            System.Collections.Generic.IReadOnlyList<ItemStack> slots = modeSwitch.SurvivalSnapshotSlots;
            int count = Math.Min(slots.Count, inventory.SlotCount);
            for (int index = 0; index < count; index++)
            {
                if (!slots[index].IsEmpty)
                    inventory.SetSlot(index, slots[index]);
            }

            return inventory;
        }

        public IReadOnlyList<WorldSavePlayerInventory> BuildPersistedPlayerInventories()
        {
            var result = new List<WorldSavePlayerInventory>();
            var seenPlayerIds = new HashSet<string>(StringComparer.Ordinal);
            ulong localClientId = ResolveLocalClientId();

            foreach (KeyValuePair<ulong, string> pair in playerIdentityKeysByClientId)
            {
                if (pair.Key == localClientId ||
                    string.IsNullOrWhiteSpace(pair.Value) ||
                    !seenPlayerIds.Add(pair.Value) ||
                    !inventoriesByClientId.TryGetValue(pair.Key, out Inventory inventory))
                {
                    continue;
                }

                result.Add(new WorldSavePlayerInventory(pair.Value, inventory.Copy()));
            }

            foreach (KeyValuePair<string, Inventory> pair in stashedInventoriesByIdentityKey)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) ||
                    pair.Value == null ||
                    !seenPlayerIds.Add(pair.Key))
                {
                    continue;
                }

                result.Add(new WorldSavePlayerInventory(pair.Key, pair.Value.Copy()));
            }

            return result;
        }

        public Inventory BuildPersistedSharedCrateInventory()
        {
            return SharedCrateInventory.Copy();
        }

        // Fresh solo and hosted worlds share the same isolation boundary. None of these
        // inventories, loose stacks, stations or visits belongs to the next world.
        public void ResetForNewWorld()
        {
            if (IsActiveClientOnly())
                return;

            RestorePopulation(null);
            swings.Clear();
            RecipePin.Clear();
            ClearContainerViews();
            RestoreGroundItems(null);
            RestoreStationStates(null);
            RestoreLocalInventory(CreatePlayerInventory(), selectedHotbarSlot: 0);
            RestoreSharedCrateInventory(null);
            RestorePersistedRemoteInventories(null);
        }

        public void RestoreLocalInventory(Inventory loaded, int selectedHotbarSlot)
        {
            if (loaded == null || IsActiveClientOnly())
                return;

            localCreativeLight = null;
            // Discard the old world's Creative stash before restoring this world's slots.
            // Otherwise switching back to Survival replaces the newly loaded inventory.
            if (!ReferenceEquals(loaded, LocalInventory))
                modeSwitch.SwitchToSurvival(LocalInventory);
            LocalInventory.RestoreFrom(loaded);
            SelectedHotbarSlotIndex = selectedHotbarSlot;
            LocalInventoryChanged?.Invoke();
        }

        public void RestoreSharedCrateInventory(SavedPlayerInventory savedInventory)
        {
            if (IsActiveClientOnly())
                return;

            if (savedInventory == null)
                SharedCrateInventory.Clear();
            else
                SharedCrateInventory.RestoreFrom(WorldSaveService.CreateInventoryFromData(
                    savedInventory, itemRegistry ?? ItemRegistry.Default));
            SharedCrateChanged?.Invoke();
        }

        public void RestorePersistedRemoteInventories(IEnumerable<SavedMultiplayerPlayerInventory> savedPlayers)
        {
            ulong localClientId = ResolveLocalClientId();
            staleLocalInventoryIds.Clear();
            foreach (KeyValuePair<ulong, Inventory> pair in inventoriesByClientId)
            {
                if (pair.Key != localClientId)
                    staleLocalInventoryIds.Add(pair.Key);
            }

            foreach (ulong staleId in staleLocalInventoryIds)
                inventoriesByClientId.Remove(staleId);

            playerIdentityKeysByClientId.Clear();
            stashedInventoriesByIdentityKey.Clear();
            stashedIdentityOrder.Clear();

            if (savedPlayers == null)
                return;

            ItemRegistry registry = itemRegistry ?? ItemRegistry.Default;
            foreach (SavedMultiplayerPlayerInventory savedPlayer in savedPlayers)
            {
                if (savedPlayer == null ||
                    string.IsNullOrWhiteSpace(savedPlayer.PlayerId) ||
                    savedPlayer.Inventory == null)
                {
                    continue;
                }

                // The client snapshot codec expects a full player inventory even for a smaller legacy save.
                var restored = new Inventory(registry);
                restored.RestoreFrom(WorldSaveService.CreateInventoryFromData(savedPlayer.Inventory, registry));
                StashInventory(savedPlayer.PlayerId, restored);
            }
        }

        /// <summary>Whether the equipped item places a block, as opposed to acting on the block it
        /// is aimed at (an Axe stripping a log, a Tiller working soil).
        ///
        /// The input bridge can use the block ID without referencing the Survival item registry.
        /// The preview draws a placeable in the adjacent cell and highlights the target for tools.</summary>
        public BlockId? EquippedPlacementBlock
        {
            get
            {
                ItemStack held = EquippedItem;
                return !held.IsEmpty && ItemRegistry.Default.TryGet(held.ItemId, out ItemDefinition definition)
                    ? definition.BlockId : null;
            }
        }

        public bool EquippedItemPlacesBlock => EquippedPlacementBlock.HasValue;

        public ItemStack EquippedItem
        {
            get
            {
                Inventory inv = LocalInventory;
                return selectedHotbarSlotIndex >= 0 && selectedHotbarSlotIndex < inv.HotbarSlotCount
                    ? inv.GetSlot(selectedHotbarSlotIndex)
                    : ItemStack.Empty;
            }
        }

        internal int ReceivedHarvestRequestCount { get; private set; }
        internal int ReceivedPlaceRequestCount { get; private set; }
        internal int AcceptedPlaceCount { get; private set; }
        internal int ReceivedStripLogRequestCount { get; private set; }
        internal int AcceptedStripLogCount { get; private set; }
        internal int ReceivedTillRequestCount { get; private set; }
        internal int AcceptedTillCount { get; private set; }
        internal int ReceivedPlantRequestCount { get; private set; }
        internal int AcceptedPlantCount { get; private set; }
        internal int ReceivedRepairRequestCount { get; private set; }
        internal int AcceptedRepairCount { get; private set; }
        internal int ReceivedConsumableRequestCount { get; private set; }
        internal int AcceptedConsumableCount { get; private set; }
        internal int ReceivedBucketRequestCount { get; private set; }
        internal int AcceptedBucketCount { get; private set; }
        internal int ReceivedStationCommandRequestCount { get; private set; }
        internal int AcceptedStationCommandCount { get; private set; }
        internal int ReceivedStationSnapshotCount { get; private set; }
        internal int ReceivedCraftRequestCount { get; private set; }
        internal int ReceivedCrateTransferRequestCount { get; private set; }
        internal int AcceptedHarvestCount { get; private set; }
        internal int AcceptedCraftCount { get; private set; }
        internal int AcceptedCrateTransferCount { get; private set; }
        internal int ReceivedDeathDropRequestCount { get; private set; }
        internal int AcceptedDeathDropCount { get; private set; }
        internal int RejectedCommandCount { get; private set; }
        internal int RateLimitedCommandRequestCount { get; private set; }
        internal int ReceivedInventorySnapshotCount { get; private set; }
        internal int ReceivedSharedCrateSnapshotCount { get; private set; }
        internal uint LastSentCommandRequestId { get; private set; }
        internal uint LastCompletedCommandRequestId { get; private set; }
        public SurvivalSyncDiagnostics Diagnostics => new(this);

        public void Configure(
            BlockiverseNetworkSession targetSession,
            MultiplayerChunkAuthoritySync targetChunkAuthoritySync,
            IMultiplayerWorldContext targetWorldManager,
            ItemRegistry targetItemRegistry = null,
            CraftingRecipeBook targetRecipeBook = null)
        {
            UnsubscribeNetworkCallbacks();
            PrepareGuestDestination(null);
            session = targetSession;
            chunkAuthoritySync = targetChunkAuthoritySync;
            var previous = worldManager;
            if (previous != null)
                previous.ReleaseLootRecipient(this);
            worldReference.Bind(ref worldManagerObject, targetWorldManager);
            var assigned = worldManager;
            if (assigned != null)
                assigned.BindLootRecipient(this);
            itemRegistry = targetItemRegistry ?? ItemRegistry.Default;
            recipeBook = targetRecipeBook ?? (ReferenceEquals(itemRegistry, ItemRegistry.Default) ? CraftingRecipeBook.Default : CraftingRecipeBook.CreateDefault(itemRegistry));
            harvestService = new ResourceHarvestService(
                BlockRegistry.Default,
                itemRegistry,
                BlockHarvestRuleSet.CreateDefault(itemRegistry));
            groundItems = new GroundItemStore(itemRegistry);
            RecipePin.Clear();
            ResetGroundView();
            inventoriesByClientId.Clear();
            playerIdentityKeysByClientId.Clear();
            ClearContainerViews();
            ResetInventoryHandshake();
            stashedInventoriesByIdentityKey.Clear();
            stashedIdentityOrder.Clear();
            ClearPerClientEnforcementState();
            ResetPendingCommands();
            ClearKnownCrouchState();
            ClearStationViews();
            stationModels.Clear();
            localInventory = CreatePlayerInventory();
            sharedCrateInventory = CreateSharedCrateInventory();
            SubscribeNetworkCallbacks();
            RefreshStationClockSubscription();
            RefreshLocalInventoryReference();
            LocalInventoryChanged?.Invoke();
            SharedCrateChanged?.Invoke();
        }

        void Awake()
        {
            ResolveReferences();
        }

        void OnEnable()
        {
            ResolveReferences();
            SubscribeNetworkCallbacks();
            RefreshStationClockSubscription();
            RefreshLocalInventoryReference();
        }

        void OnDisable()
        {
            if (LocalResting) LeaveFurniture();
            ResetRest();
            UnsubscribeNetworkCallbacks();
            UnsubscribeStationClock();
        }

        void Update()
        {
            RefreshStationClockSubscription();
            RefreshGroundItems();
            RefreshPopulation();
            UpdateRest();
            RefreshContainerObservers();
            RefreshStationObservers();
            RefreshCrouchStateReplication();
            TickPendingCommandTimeouts(Time.unscaledDeltaTime);
        }

        /// <summary>
        /// Ages out unanswered commands. Takes an explicit delta so tests can step it
        /// deterministically, mirroring the chunk-authority recovery tick.
        /// </summary>
        public void TickPendingCommandTimeouts(float deltaSeconds)
        {
            clientCommandElapsedSeconds += Mathf.Max(0.0f, deltaSeconds);

            if (pendingCommandRequests.Count == 0)
                return;

            expiredCommandRequestScratch.Clear();

            foreach (KeyValuePair<uint, (SurvivalCommandKind kind, BlockPosition position, float createdAtSeconds)> pending in pendingCommandRequests)
            {
                if (clientCommandElapsedSeconds - pending.Value.createdAtSeconds >= PendingCommandRequestTimeoutSeconds)
                    expiredCommandRequestScratch.Add(pending.Key);
            }

            if (expiredCommandRequestScratch.Count == 0)
                return;

            foreach (uint requestId in expiredCommandRequestScratch)
            {
                if (pendingCommandRequests.TryGetValue(
                        requestId,
                        out (SurvivalCommandKind kind, BlockPosition position, float createdAtSeconds) expired))
                    RetainExpiredCommandRequest(requestId, expired.kind, expired.position);

                pendingCommandRequests.Remove(requestId);
                ClearPendingSwing(requestId, expired.position);
                TimedOutCommandRequestCount++;
            }

            BlockiverseLog.Warning(
                BlockiverseLogCategory.Networking,
                $"Gave up on {expiredCommandRequestScratch.Count} unanswered survival command(s) after {PendingCommandRequestTimeoutSeconds:0.#}s.",
                this);
            expiredCommandRequestScratch.Clear();
        }

        /// <summary>Unanswered survival commands the client has stopped waiting on.</summary>
        public int TimedOutCommandRequestCount { get; private set; }

        /// <summary>
        /// Host replies that arrived after this client had already given up waiting. They still
        /// resolve normally; this only exists so the case is observable rather than silent.
        /// </summary>
        public int LateCommandResultCount { get; private set; }

        /// <summary>Timed-out commands still holding a descriptor for a possible late reply.</summary>
        public int RetainedExpiredCommandRequestCount => expiredCommandRequests.Count;

        // Keeps a timed-out request's descriptor alive after it stops occupying a pending slot,
        // oldest evicted first so the store cannot grow with the session.
        void RetainExpiredCommandRequest(uint requestId, SurvivalCommandKind kind, BlockPosition position)
        {
            if (expiredCommandRequests.ContainsKey(requestId))
                return;

            while (expiredCommandRequestOrder.Count >= MaxRetainedExpiredCommandRequests)
                expiredCommandRequests.Remove(expiredCommandRequestOrder.Dequeue());

            expiredCommandRequests[requestId] = (kind, position);
            expiredCommandRequestOrder.Enqueue(requestId);
        }

        // The eviction order queue is compacted lazily rather than searched: a resolved id stays
        // queued until it reaches the front, where dequeuing it simply frees nothing. The queue is
        // what the bound is enforced against, so it still cannot grow past the cap.
        //
        // AllocateCommandRequestId reserves queued IDs even after resolution. An
        // old queue entry therefore cannot evict a newer result after wraparound.
        void ForgetExpiredCommandRequest(uint requestId)
        {
            expiredCommandRequests.Remove(requestId);
        }

        // Shared by every Try* path that finds the pending set full.
        SurvivalCommandResult RejectPendingCommandLimit(SurvivalCommandKind commandKind, uint requestId) =>
            SurvivalCommandResult.Reject(
                commandKind,
                SurvivalCommandFailureReason.PendingRequestLimitReached,
                requestId);

        void OnDestroy()
        {
            var assigned = worldManager;
            if (assigned != null)
                assigned.ReleaseLootRecipient(this);
            UnsubscribeNetworkCallbacks();
            UnsubscribeStationClock();
        }

        public Inventory GetInventory(ulong clientId)
        {
            if (!inventoriesByClientId.TryGetValue(clientId, out Inventory inventory))
            {
                inventory = clientId == ResolveLocalClientId()
                    ? localInventory ??= CreatePlayerInventory()
                    : CreatePlayerInventory();
                inventoriesByClientId.Add(clientId, inventory);
            }

            return inventory;
        }

        void RebindLocalInventoryMapping()
        {
            if (localInventory == null)
                return;

            staleLocalInventoryIds.Clear();
            foreach (KeyValuePair<ulong, Inventory> pair in inventoriesByClientId)
            {
                if (ReferenceEquals(pair.Value, localInventory))
                    staleLocalInventoryIds.Add(pair.Key);
            }

            foreach (ulong staleId in staleLocalInventoryIds)
                inventoriesByClientId.Remove(staleId);

            inventoriesByClientId[ResolveLocalClientId()] = localInventory;
        }

        public SurvivalCommandResult TrySubmitHarvest(
            BlockPosition position,
            ItemStack equippedItem,
            out bool requestSentToHost,
            int equippedSlotIndex = -1)
        {
            requestSentToHost = false;

            if (IsActiveClientOnly())
            {
                if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                {
                    LastCommandResult = SurvivalCommandResult.Reject(
                        SurvivalCommandKind.HarvestResource,
                        SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
                    return LastCommandResult;
                }

                uint requestId = AllocateCommandRequestId();
                if (!SendHarvestRequest(requestId, position, equippedSlotIndex))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(SurvivalCommandKind.HarvestResource, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(SurvivalCommandKind.HarvestResource, requestId);
                return LastCommandResult;
            }

            return CompleteLocalCommand(
                ProcessHostHarvest(ResolveLocalClientId(), requestId: 0, position, equippedItem, sendResponse: false, equippedSlotIndex),
                position);
        }

        public SurvivalCommandResult TrySubmitHarvest(BlockPosition position, out bool requestSentToHost)
            => TrySubmitHarvest(position, EquippedItem, out requestSentToHost, SelectedHotbarSlotIndex);

        public SurvivalCommandResult TrySubmitPlace(BlockPosition position, out bool requestSentToHost)
            => TrySubmitPlace(position, out requestSentToHost, SelectedHotbarSlotIndex);

        public SurvivalCommandResult TrySubmitPlace(
            BlockPosition position,
            out bool requestSentToHost,
            int equippedSlotIndex = -1)
        {
            requestSentToHost = false;

            if (IsActiveClientOnly())
            {
                if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                {
                    LastCommandResult = SurvivalCommandResult.Reject(
                        SurvivalCommandKind.PlaceBlock,
                        SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
                    return LastCommandResult;
                }

                uint requestId = AllocateCommandRequestId();
                if (!SendPlaceCommandRequest(requestId, position, equippedSlotIndex, ResolveLocalCrouchActive()))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(SurvivalCommandKind.PlaceBlock, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(SurvivalCommandKind.PlaceBlock, requestId);
                return LastCommandResult;
            }

            return CompleteLocalCommand(
                ProcessHostPlace(
                    ResolveLocalClientId(),
                    requestId: 0,
                    position,
                    equippedSlotIndex,
                    sendResponse: false,
                    requesterCrouching: ResolveLocalCrouchActive()),
                position);
        }

        public SurvivalCommandResult TrySubmitDeathDrop(BlockPosition preferredPosition, out bool requestSentToHost)
        {
            requestSentToHost = false;

            if (IsActiveClientOnly())
            {
                if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                {
                    LastCommandResult = SurvivalCommandResult.Reject(
                        SurvivalCommandKind.DeathDropInventory,
                        SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
                    return LastCommandResult;
                }

                uint requestId = AllocateCommandRequestId();
                if (!SendDeathDropRequest(requestId, preferredPosition))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(SurvivalCommandKind.DeathDropInventory, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(SurvivalCommandKind.DeathDropInventory, requestId);
                return LastCommandResult;
            }

            return CompleteLocalCommand(
                ProcessHostDeathDrop(ResolveLocalClientId(), requestId: 0, preferredPosition, sendResponse: false),
                preferredPosition);
        }

        public CraftingStationSet LocalCraftingStations()
        {
            VoxelWorld world = ResolveWorldOrNull();
            return world != null && TryResolveClientBlockPosition(ResolveLocalClientId(), out BlockPosition center)
                ? StationProximity.ScanNearby(world, center)
                : CraftingStationSet.None;
        }

        public bool UseOpensStorageOrStation(BlockPosition position)
        {
            VoxelWorld world = ResolveWorldOrNull();
            if (world == null || !world.Contains(position))
                return false;
            BlockId block = world.GetBlock(position);
            return ContainerInventoryStore.IsContainerBlock(block) ||
                   (StationProximity.TryGetStationForBlock(block, out CraftingStation type) &&
                    (SmeltingStationModel.IsTimedStation(type) || !EquippedItemPlacesBlock));
        }

        public SurvivalCommandResult TrySubmitUse(BlockPosition targetBlock, BlockPosition placement, out bool requestSentToHost)
        {
            VoxelWorld targetWorld = ResolveWorldOrNull();
            if (LocalResting || !EquippedItemPlacesBlock && targetWorld != null && targetWorld.Contains(targetBlock) &&
                (Furniture.IsBed(targetWorld.GetBlock(targetBlock)) || Furniture.IsSeat(targetWorld.GetBlock(targetBlock))))
                return SubmitRest(targetBlock, out requestSentToHost);
            if (GardenTarget(targetWorld, targetBlock, EquippedItem, out var bed))
                return TrySubmitPlantSeed(bed, out requestSentToHost, SelectedHotbarSlotIndex);
            if (targetWorld != null && targetWorld.Contains(targetBlock) &&
                Furniture.IsDoor(targetWorld.GetBlock(targetBlock)) && !EquippedItemPlacesBlock)
                return SubmitDoor(targetBlock, targetWorld.GetBlock(targetBlock), out requestSentToHost);
            if (UseOpensStorageOrStation(targetBlock))
            {
                // A second grip click before a reply must not replace the visit the
                // first reply is about to display.
                foreach (var pending in pendingCommandRequests)
                {
                    if (pending.Value.kind is not (SurvivalCommandKind.ContainerOpen or SurvivalCommandKind.StationOpen))
                        continue;
                    requestSentToHost = false;
                    return SurvivalCommandResult.RequestSent(pending.Value.kind, pending.Key);
                }
                if (ContainerInventoryStore.IsContainerBlock(targetWorld.GetBlock(targetBlock)))
                    return SubmitContainerCommand(SurvivalCommandKind.ContainerOpen, targetBlock, -1, default, out requestSentToHost);
                if (StationProximity.TryGetStationForBlock(targetWorld.GetBlock(targetBlock), out CraftingStation type) &&
                    !SmeltingStationModel.IsTimedStation(type))
                {
                    // Browsing instant recipes is local. The host rechecks proximity, inputs
                    // and output capacity on every craft, including after the table is removed.
                    requestSentToHost = false;
                    if (!WithinStationReach(ResolveLocalClientId(), targetBlock))
                        return CompleteLocalCommand(SurvivalCommandResult.Reject(SurvivalCommandKind.StationOpen,
                            SurvivalCommandFailureReason.OutOfReach, 0), targetBlock);
                    LastCommandResult = SurvivalCommandResult.Accept(SurvivalCommandKind.StationOpen, requestId: 0);
                    StationOpenRequested?.Invoke(targetBlock, type);
                    return LastCommandResult;
                }
                return TrySubmitStationOpen(targetBlock, out requestSentToHost);
            }

            ItemStack held = EquippedItem;

            if (targetWorld != null &&
                targetWorld.Contains(targetBlock) &&
                FluidBlocks.IsFreshwater(targetWorld.GetBlock(targetBlock)) &&
                held.ItemId != ItemId.EmptyBucket)
            {
                requestSentToHost = false;
                WorldDrinkRequested?.Invoke();
                LastCommandResult = SurvivalCommandResult.Accept(SurvivalCommandKind.None, requestId: 0);
                return LastCommandResult;
            }

            if (!held.IsEmpty && itemRegistry.TryGet(held.ItemId, out ItemDefinition def))
            {
                if (def.ToolClass == HarvestToolKind.Axe)
                    return TrySubmitStripLog(targetBlock, out requestSentToHost, SelectedHotbarSlotIndex);

                if (def.ToolClass == HarvestToolKind.Tiller)
                    return TrySubmitTill(targetBlock, out requestSentToHost, SelectedHotbarSlotIndex);

                if (FarmingService.IsSeedItem(held.ItemId))
                    return TrySubmitPlantSeed(targetBlock, out requestSentToHost, SelectedHotbarSlotIndex);

                if (held.ItemId == ItemId.EmptyBucket)
                    return TrySubmitFillBucket(targetBlock, out requestSentToHost, SelectedHotbarSlotIndex);

                if (held.ItemId == ItemId.FreshwaterBucket || held.ItemId == ItemId.BrineBucket)
                    return TrySubmitPourBucket(placement, out requestSentToHost, SelectedHotbarSlotIndex);

                if (def.Kind == ItemKind.Consumable)
                    return TrySubmitUseConsumable(out requestSentToHost, SelectedHotbarSlotIndex);
            }

            return TrySubmitPlace(placement, out requestSentToHost, SelectedHotbarSlotIndex);
        }

        public SurvivalCommandResult TrySubmitStripLog(
            BlockPosition position,
            out bool requestSentToHost,
            int equippedSlotIndex = -1)
        {
            requestSentToHost = false;

            if (IsActiveClientOnly())
            {
                if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                {
                    LastCommandResult = SurvivalCommandResult.Reject(
                        SurvivalCommandKind.StripLog,
                        SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
                    return LastCommandResult;
                }

                uint requestId = AllocateCommandRequestId();
                if (!SendBlockCommandRequest(SurvivalCommandKind.StripLog, requestId, position, equippedSlotIndex))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(SurvivalCommandKind.StripLog, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(SurvivalCommandKind.StripLog, requestId);
                return LastCommandResult;
            }

            return CompleteLocalCommand(
                ProcessHostStripLog(ResolveLocalClientId(), requestId: 0, position, equippedSlotIndex, sendResponse: false),
                position);
        }

        public SurvivalCommandResult TrySubmitTill(
            BlockPosition position,
            out bool requestSentToHost,
            int equippedSlotIndex = -1)
        {
            requestSentToHost = false;

            if (IsActiveClientOnly())
            {
                if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                {
                    LastCommandResult = SurvivalCommandResult.Reject(
                        SurvivalCommandKind.TillSoil,
                        SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
                    return LastCommandResult;
                }

                uint requestId = AllocateCommandRequestId();
                if (!SendBlockCommandRequest(SurvivalCommandKind.TillSoil, requestId, position, equippedSlotIndex))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(SurvivalCommandKind.TillSoil, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(SurvivalCommandKind.TillSoil, requestId);
                return LastCommandResult;
            }

            return CompleteLocalCommand(
                ProcessHostTill(ResolveLocalClientId(), requestId: 0, position, equippedSlotIndex, sendResponse: false),
                position);
        }

        public SurvivalCommandResult TrySubmitPlantSeed(
            BlockPosition soilPosition,
            out bool requestSentToHost,
            int equippedSlotIndex = -1)
        {
            requestSentToHost = false;

            if (IsActiveClientOnly())
            {
                if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                {
                    LastCommandResult = SurvivalCommandResult.Reject(
                        SurvivalCommandKind.PlantSeed,
                        SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
                    return LastCommandResult;
                }

                uint requestId = AllocateCommandRequestId();
                if (!SendBlockCommandRequest(SurvivalCommandKind.PlantSeed, requestId, soilPosition, equippedSlotIndex))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(SurvivalCommandKind.PlantSeed, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(SurvivalCommandKind.PlantSeed, requestId);
                return LastCommandResult;
            }

            return CompleteLocalCommand(
                ProcessHostPlantSeed(ResolveLocalClientId(), requestId: 0, soilPosition, equippedSlotIndex, sendResponse: false),
                soilPosition);
        }

        public SurvivalCommandResult TrySubmitFillBucket(
            BlockPosition position,
            out bool requestSentToHost,
            int equippedSlotIndex = -1)
        {
            requestSentToHost = false;

            if (IsActiveClientOnly())
            {
                if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                {
                    LastCommandResult = SurvivalCommandResult.Reject(
                        SurvivalCommandKind.FillBucket,
                        SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
                    return LastCommandResult;
                }

                uint requestId = AllocateCommandRequestId();
                if (!SendBlockCommandRequest(SurvivalCommandKind.FillBucket, requestId, position, equippedSlotIndex))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(SurvivalCommandKind.FillBucket, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(SurvivalCommandKind.FillBucket, requestId);
                return LastCommandResult;
            }

            return CompleteLocalCommand(
                ProcessHostFillBucket(ResolveLocalClientId(), requestId: 0, position, equippedSlotIndex, sendResponse: false),
                position);
        }

        public SurvivalCommandResult TrySubmitPourBucket(
            BlockPosition position,
            out bool requestSentToHost,
            int equippedSlotIndex = -1)
        {
            requestSentToHost = false;

            if (IsActiveClientOnly())
            {
                if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                {
                    LastCommandResult = SurvivalCommandResult.Reject(
                        SurvivalCommandKind.PourBucket,
                        SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
                    return LastCommandResult;
                }

                uint requestId = AllocateCommandRequestId();
                if (!SendBlockCommandRequest(SurvivalCommandKind.PourBucket, requestId, position, equippedSlotIndex))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(SurvivalCommandKind.PourBucket, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(SurvivalCommandKind.PourBucket, requestId);
                return LastCommandResult;
            }

            return CompleteLocalCommand(
                ProcessHostPourBucket(ResolveLocalClientId(), requestId: 0, position, equippedSlotIndex, sendResponse: false),
                position);
        }

        public SurvivalCommandResult TrySubmitRepair(out bool requestSentToHost, int toolSlotIndex = -1)
        {
            requestSentToHost = false;

            if (toolSlotIndex < 0)
                toolSlotIndex = SelectedHotbarSlotIndex;

            if (IsActiveClientOnly())
            {
                uint requestId = AllocateCommandRequestId();
                if (!SendSlotCommandRequest(SurvivalCommandKind.RepairTool, requestId, toolSlotIndex))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(SurvivalCommandKind.RepairTool, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(SurvivalCommandKind.RepairTool, requestId);
                return LastCommandResult;
            }

            return CompleteLocalCommand(
                ProcessHostRepair(ResolveLocalClientId(), requestId: 0, toolSlotIndex, sendResponse: false));
        }

        public bool TryPreviewMining(BlockPosition position, out BlockHarvestResult preview)
        {
            VoxelWorld world = ResolveWorldOrNull();
            if (world == null)
            {
                preview = default;
                return false;
            }

            // A full bag changes where the reward lands, never the time needed to mine.
            preview = ResolveHarvestService().TryPreviewHarvest(
                world, LocalInventory, position, EquippedItem, allowGroundDrops: true);
            return preview.Succeeded;
        }

        public bool TryEvaluateHarvestWorkSeconds(BlockPosition position, out float seconds)
        {
            bool valid = TryPreviewMining(position, out BlockHarvestResult preview);
            seconds = valid ? preview.WorkRequired / (float)MiningFormula.TicksPerSecond : 0f;
            return valid;
        }

        Func<ItemId, bool> localConsumableCheck;

        public void ConfigureLocalConsumableCheck(Func<ItemId, bool> check) => localConsumableCheck = check;

        public void ReleaseLocalConsumableCheck(Func<ItemId, bool> check)
        {
            if (localConsumableCheck == check)
                localConsumableCheck = null;
        }

        public event Action<ItemStack> ConsumableConsumed;
        public event Action WorldDrinkRequested;

        public SurvivalCommandResult TrySubmitUseConsumable(out bool requestSentToHost, int slotIndex = -1)
        {
            requestSentToHost = false;

            if (slotIndex < 0)
                slotIndex = SelectedHotbarSlotIndex;

            // Only the consuming peer simulates its vitals. Never judge a remote
            // player's need using the host's health, hunger, thirst or stamina.
            if (localConsumableCheck != null && slotIndex >= 0 && slotIndex < LocalInventory.SlotCount)
            {
                ItemStack stack = LocalInventory.GetSlot(slotIndex);
                if (!stack.IsEmpty && ResolveItemRegistry().TryGet(stack.ItemId, out ItemDefinition item) &&
                    item.Kind == ItemKind.Consumable && !localConsumableCheck(stack.ItemId))
                    return CompleteLocalCommand(SurvivalCommandResult.Reject(
                        SurvivalCommandKind.UseConsumable, SurvivalCommandFailureReason.NoConsumableBenefit, 0));
            }

            if (IsActiveClientOnly())
            {
                // The previous item's effect is applied only on acknowledgement.
                // Re-evaluate the meters before allowing another item to be spent.
                foreach (var pending in pendingCommandRequests)
                    if (pending.Value.kind == SurvivalCommandKind.UseConsumable)
                        return SurvivalCommandResult.RequestSent(pending.Value.kind, pending.Key);

                uint requestId = AllocateCommandRequestId();
                if (!SendSlotCommandRequest(SurvivalCommandKind.UseConsumable, requestId, slotIndex))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(SurvivalCommandKind.UseConsumable, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(SurvivalCommandKind.UseConsumable, requestId);
                return LastCommandResult;
            }

            SurvivalCommandResult consumableResult =
                ProcessHostUseConsumable(ResolveLocalClientId(), requestId: 0, slotIndex, sendResponse: false);
            if (consumableResult.Accepted)
                ConsumableConsumed?.Invoke(consumableResult.Item);
            return CompleteLocalCommand(consumableResult);
        }

        public SurvivalCommandResult TrySubmitCraft(
            ItemId outputItemId,
            CraftingStation availableStation,
            out bool requestSentToHost)
        {
            requestSentToHost = false;

            if (IsActiveClientOnly())
            {
                uint requestId = AllocateCommandRequestId();
                if (!SendCraftRequest(requestId, outputItemId, availableStation))
                {
                    requestSentToHost = false;
                    return RejectPendingCommandLimit(SurvivalCommandKind.CraftRecipe, requestId);
                }

                requestSentToHost = true;
                LastCommandResult = SurvivalCommandResult.RequestSent(SurvivalCommandKind.CraftRecipe, requestId);
                return LastCommandResult;
            }

            return CompleteLocalCommand(
                ProcessHostCraft(ResolveLocalClientId(), requestId: 0, outputItemId, availableStation, sendResponse: false));
        }

        public event Action<BlockPosition, Inventory> ContainerOpenRequested;

        // Always carry the exact source shown to the player. A second client can take or
        // replace a crate slot while the first client's ray is still over its old contents.
        public SurvivalCommandResult TrySubmitCrateDeposit(int slot, ItemStack expected, out bool sent) =>
            TrySubmitCrateTransfer(SurvivalCommandKind.SharedCrateDeposit, slot, expected, out sent);

        public SurvivalCommandResult TrySubmitCrateWithdraw(int slot, ItemStack expected, out bool sent) =>
            TrySubmitCrateTransfer(SurvivalCommandKind.SharedCrateWithdraw, slot, expected, out sent);

        SurvivalCommandResult TrySubmitCrateTransfer(SurvivalCommandKind kind, int slot, ItemStack expected, out bool sent)
        {
            sent = false;
            if (!IsActiveClientOnly())
                return CompleteLocalCommand(ProcessHostCrateTransfer(ResolveLocalClientId(), 0, kind, slot, expected, false));

            if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                return LastCommandResult = SurvivalCommandResult.Reject(kind, SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);

            uint requestId = AllocateCommandRequestId();
            sent = SendCommandRequest(kind, requestId, (ref FastBufferWriter writer) =>
            {
                SurvivalSyncWireCodec.WriteExpectedSlot(ref writer, slot, expected);
            });
            return sent ? LastCommandResult = SurvivalCommandResult.RequestSent(kind, requestId)
                : RejectPendingCommandLimit(kind, requestId);
        }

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

            if (!completedSwing && TryRejectDuplicate(clientId, requestId, SurvivalCommandKind.HarvestResource, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, SurvivalCommandKind.HarvestResource, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

            if (TryRejectOutOfReach(clientId, requestId, SurvivalCommandKind.HarvestResource, position, sendResponse, out SurvivalCommandResult reachFailure))
                return reachFailure;

            Inventory inventory = GetInventory(clientId);
            ItemStack authoritativeItem = ResolveAuthoritativeTool(inventory, equippedItem, equippedSlotIndex, sendResponse);
            BlockHarvestResult harvest = ResolveHarvestService().TryPreviewHarvest(
                ResolveWorld(),
                inventory,
                position,
                authoritativeItem,
                allowGroundDrops: true);

            if (!harvest.Succeeded)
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
            bool allowOverflow = !sendResponse || (CanProcessHostRequests() && CanShareInventoryWith(clientId));
            if (!GroundItems.CanAcceptDrops(inventory, pendingDrops, position.X + 0.5f, position.Y + 0.5f,
                position.Z + 0.5f, ResolveWorldTick(), clientId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                allowOverflow))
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
                    new BlockMutationRequest(clientId, position, BlockRegistry.Air, harvest.BlockId),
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
                if (!serverSlot.IsEmpty && serverSlot.Durability > 0)
                    ApplyToolDurability(inventory, equippedSlotIndex, ResolveHarvestService().GetHarvestDurabilityCost(harvest, serverSlot));
            }

            AcceptedHarvestCount++;
            RecordAcceptedHarvest(clientId, sendResponse);
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.HarvestResource,
                requestId,
                drop,
                harvest.BlockId);
            SendInventorySnapshot(clientId);
            SendCommandResult(clientId, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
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

        SurvivalCommandResult ProcessHostPlace(
            ulong clientId,
            uint requestId,
            BlockPosition position,
            int equippedSlotIndex,
            bool sendResponse,
            bool requesterCrouching)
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

            if (TryRejectDuplicate(clientId, requestId, SurvivalCommandKind.PlaceBlock, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, SurvivalCommandKind.PlaceBlock, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

            if (TryRejectOutOfReach(clientId, requestId, SurvivalCommandKind.PlaceBlock, position, sendResponse, out SurvivalCommandResult reachFailure))
                return reachFailure;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            if (held.IsEmpty ||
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

            if (TryRejectPlacementOverlappingPlayer(clientId, requestId, position, requesterCrouching, sendResponse, out SurvivalCommandResult overlapFailure))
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
            if (Furniture.TryPartner(position, block, out var second, out _) &&
                TryRejectPlacementOverlappingPlayer(clientId, requestId, second, requesterCrouching, sendResponse, out overlapFailure))
                return overlapFailure;
            BlockMutationResult mutation = ResolveChunkAuthoritySync().TrySubmitMutation(
                new BlockMutationRequest(clientId, position, block, existing),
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

            AcceptedPlaceCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.PlaceBlock,
                requestId,
                new ItemStack(held.ItemId, 1),
                block);
            SendInventorySnapshot(clientId);
            SendCommandResult(clientId, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
        }

        SurvivalCommandResult ProcessHostDeathDrop(
            ulong clientId,
            uint requestId,
            BlockPosition preferredPosition,
            bool sendResponse)
        {
            ReceivedDeathDropRequestCount++;

            if (TryRejectDuplicate(clientId, requestId, SurvivalCommandKind.DeathDropInventory, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, SurvivalCommandKind.DeathDropInventory, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

            if (TryRejectOutOfReach(clientId, requestId, SurvivalCommandKind.DeathDropInventory, preferredPosition, sendResponse, out SurvivalCommandResult reachFailure))
                return reachFailure;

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
            worldManager.GetOrCreateContainerStore().Set(dropPosition, deathCache);
            inventory.Clear();

            population?.Protect(PopulationKey(clientId));
            AcceptedDeathDropCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(SurvivalCommandKind.DeathDropInventory, requestId);
            SendInventorySnapshot(clientId);
            SendCommandResult(clientId, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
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

        SurvivalCommandResult ProcessHostStripLog(
            ulong clientId,
            uint requestId,
            BlockPosition position,
            int equippedSlotIndex,
            bool sendResponse)
        {
            ReceivedStripLogRequestCount++;

            if (TryRejectDuplicate(clientId, requestId, SurvivalCommandKind.StripLog, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, SurvivalCommandKind.StripLog, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

            if (TryRejectOutOfReach(clientId, requestId, SurvivalCommandKind.StripLog, position, sendResponse, out SurvivalCommandResult reachFailure))
                return reachFailure;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            bool heldIsAxe = !held.IsEmpty &&
                itemRegistry.TryGet(held.ItemId, out ItemDefinition def) &&
                def.ToolClass == HarvestToolKind.Axe;

            if (!heldIsAxe || ResolveWorld().GetBlock(position) != BlockRegistry.BranchwoodLog)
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
            SendInventorySnapshot(clientId);
            SendCommandResult(clientId, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
        }

        SurvivalCommandResult ProcessHostTill(
            ulong clientId,
            uint requestId,
            BlockPosition position,
            int equippedSlotIndex,
            bool sendResponse)
        {
            ReceivedTillRequestCount++;

            if (TryRejectDuplicate(clientId, requestId, SurvivalCommandKind.TillSoil, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, SurvivalCommandKind.TillSoil, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

            if (TryRejectOutOfReach(clientId, requestId, SurvivalCommandKind.TillSoil, position, sendResponse, out SurvivalCommandResult reachFailure))
                return reachFailure;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            bool heldIsTiller = !held.IsEmpty &&
                itemRegistry.TryGet(held.ItemId, out ItemDefinition def) &&
                def.ToolClass == HarvestToolKind.Tiller;

            VoxelWorld world = ResolveWorld();
            if (!heldIsTiller ||
                !world.Contains(position) ||
                !FarmingService.IsTillableBlock(world.GetBlock(position)))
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
            if (!waterNearby && waterSlot < 0)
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
            SendInventorySnapshot(clientId);
            SendCommandResult(clientId, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
        }

        SurvivalCommandResult ProcessHostPlantSeed(
            ulong clientId,
            uint requestId,
            BlockPosition soilPosition,
            int equippedSlotIndex,
            bool sendResponse)
        {
            ReceivedPlantRequestCount++;

            if (TryRejectDuplicate(clientId, requestId, SurvivalCommandKind.PlantSeed, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, SurvivalCommandKind.PlantSeed, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

            if (TryRejectOutOfReach(clientId, requestId, SurvivalCommandKind.PlantSeed, soilPosition, sendResponse, out SurvivalCommandResult reachFailure))
                return reachFailure;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            VoxelWorld world = ResolveWorld();
            if (GardenCatalog.Special(held.ItemId) || population?.HasBed(soilPosition) == true)
                return HostGarden(clientId, requestId, soilPosition, equippedSlotIndex, sendResponse);
            var cropPosition = new BlockPosition(soilPosition.X, soilPosition.Y + 1, soilPosition.Z);

            if (held.IsEmpty ||
                !FarmingService.TryGetCropForSeed(held.ItemId, out BlockId cropKind) ||
                !world.Contains(soilPosition) ||
                world.GetBlock(soilPosition) != BlockRegistry.TendedSoil ||
                !world.Contains(cropPosition) ||
                world.GetBlock(cropPosition) != BlockRegistry.Air)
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
            SendInventorySnapshot(clientId);
            SendCommandResult(clientId, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
        }

        SurvivalCommandResult ProcessHostRepair(
            ulong clientId,
            uint requestId,
            int toolSlotIndex,
            bool sendResponse, ItemStack expected = default)
        {
            ReceivedRepairRequestCount++;

            if (TryRejectDuplicate(clientId, requestId, SurvivalCommandKind.RepairTool, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, SurvivalCommandKind.RepairTool, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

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
            SendInventorySnapshot(clientId);
            SendCommandResult(clientId, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
        }

        SurvivalCommandResult ProcessHostUseConsumable(
            ulong clientId,
            uint requestId,
            int slotIndex,
            bool sendResponse, ItemStack expected = default)
        {
            ReceivedConsumableRequestCount++;

            if (TryRejectDuplicate(clientId, requestId, SurvivalCommandKind.UseConsumable, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, SurvivalCommandKind.UseConsumable, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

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
            inventory.SetSlot(slotIndex, ConsumableEffects.ReturnsFlask(stack.ItemId)
                ? new ItemStack(ItemId.WaterFlask, 1)
                : stack.WithCount(stack.Count - 1));

            AcceptedConsumableCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.UseConsumable,
                requestId,
                new ItemStack(stack.ItemId, 1));
            SendInventorySnapshot(clientId);
            SendCommandResult(clientId, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
        }

        SurvivalCommandResult ProcessHostFillBucket(
            ulong clientId,
            uint requestId,
            BlockPosition position,
            int equippedSlotIndex,
            bool sendResponse)
        {
            ReceivedBucketRequestCount++;

            if (TryRejectDuplicate(clientId, requestId, SurvivalCommandKind.FillBucket, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, SurvivalCommandKind.FillBucket, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

            if (TryRejectOutOfReach(clientId, requestId, SurvivalCommandKind.FillBucket, position, sendResponse, out SurvivalCommandResult reachFailure))
                return reachFailure;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            VoxelWorld world = ResolveWorld();
            BlockId target = world.Contains(position) ? world.GetBlock(position) : BlockRegistry.Air;
            ItemId filledBucket = target == BlockRegistry.Freshwater ? ItemId.FreshwaterBucket
                : target == BlockRegistry.Brine ? ItemId.BrineBucket
                : ItemId.None;

            if (held.IsEmpty || held.ItemId != ItemId.EmptyBucket || filledBucket.IsNone)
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

            inventory.SetSlot(equippedSlotIndex, new ItemStack(filledBucket, 1));

            AcceptedBucketCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.FillBucket,
                requestId,
                new ItemStack(filledBucket, 1));
            SendInventorySnapshot(clientId);
            SendCommandResult(clientId, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
        }

        SurvivalCommandResult ProcessHostPourBucket(
            ulong clientId,
            uint requestId,
            BlockPosition position,
            int equippedSlotIndex,
            bool sendResponse)
        {
            ReceivedBucketRequestCount++;

            if (TryRejectDuplicate(clientId, requestId, SurvivalCommandKind.PourBucket, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, SurvivalCommandKind.PourBucket, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

            if (TryRejectOutOfReach(clientId, requestId, SurvivalCommandKind.PourBucket, position, sendResponse, out SurvivalCommandResult reachFailure))
                return reachFailure;

            Inventory inventory = GetInventory(clientId);
            ItemStack held = GetHotbarSlotOrEmpty(inventory, equippedSlotIndex);

            BlockId fluid = held.ItemId == ItemId.FreshwaterBucket ? BlockRegistry.Freshwater
                : held.ItemId == ItemId.BrineBucket ? BlockRegistry.Brine
                : BlockRegistry.Air;

            VoxelWorld world = ResolveWorld();
            if (fluid == BlockRegistry.Air ||
                !world.Contains(position) ||
                world.GetBlock(position) != BlockRegistry.Air)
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

            inventory.SetSlot(equippedSlotIndex, new ItemStack(ItemId.EmptyBucket, 1));

            AcceptedBucketCount++;
            SurvivalCommandResult accepted = SurvivalCommandResult.Accept(
                SurvivalCommandKind.PourBucket,
                requestId,
                new ItemStack(held.ItemId, 1));
            SendInventorySnapshot(clientId);
            SendCommandResult(clientId, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
        }

        void ApplyToolDurability(Inventory inventory, int slotIndex, int cost)
        {
            if (!IsHotbarSlot(inventory, slotIndex))
                return;

            ItemStack slot = inventory.GetSlot(slotIndex);
            if (slot.IsEmpty || slot.Durability <= 0)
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

            if (TryRejectDuplicate(clientId, requestId, SurvivalCommandKind.CraftRecipe, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, SurvivalCommandKind.CraftRecipe, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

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
            SendInventorySnapshot(clientId);
            SendCommandResult(clientId, accepted, sendResponse);
            RefreshLocalInventoryReference();
            LastCommandResult = accepted;
            return accepted;
        }

        SurvivalCommandResult ProcessHostCrateTransfer(
            ulong clientId,
            uint requestId,
            SurvivalCommandKind commandKind,
            int sourceSlot,
            ItemStack expected,
            bool sendResponse)
        {
            ReceivedCrateTransferRequestCount++;

            if (TryRejectDuplicate(clientId, requestId, commandKind, sendResponse, out SurvivalCommandResult duplicate))
                return duplicate;

            if (TryRejectSurvivalCommandForWorldMode(clientId, requestId, commandKind, sendResponse, out SurvivalCommandResult modeFailure))
                return modeFailure;

            SurvivalCommandResult Reject(SurvivalCommandFailureReason reason)
            {
                var rejection = SurvivalCommandResult.Reject(commandKind, reason, requestId);
                SendCommandFailure(clientId, rejection, sendResponse);
                return rejection;
            }

            bool deposit = commandKind == SurvivalCommandKind.SharedCrateDeposit;
            if (!deposit && commandKind != SurvivalCommandKind.SharedCrateWithdraw)
                return Reject(SurvivalCommandFailureReason.InvalidTransfer);
            SurvivalCommandFailureReason failure = TransferStack(GetInventory(clientId), SharedCrateInventory, deposit, sourceSlot, expected);
            if (failure != SurvivalCommandFailureReason.None)
            {
                if (sendResponse)
                {
                    if (deposit)
                        SendInventorySnapshot(clientId);
                    else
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

        bool TryRejectOutOfReach(
            ulong clientId,
            uint requestId,
            SurvivalCommandKind commandKind,
            BlockPosition targetPosition,
            bool sendResponse,
            out SurvivalCommandResult result)
        {
            result = default;

            // Local commands and offline simulation have no remote sender. On either
            // kind of listening host, a missing player is never an unrestricted edit.
            if (!sendResponse || !CanProcessHostRequests())
                return false;

            if (TryResolveClientWorldPosition(clientId, out Vector3 requesterPosition) &&
                IsBlockWithinInteractionReach(requesterPosition, targetPosition))
                return false;

            result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.OutOfReach, requestId);
            SendCommandFailure(clientId, result, sendResponse);
            return true;
        }

        bool TryRejectPlacementOverlappingPlayer(
            ulong clientId,
            uint requestId,
            BlockPosition targetPosition,
            bool requesterCrouching,
            bool sendResponse,
            out SurvivalCommandResult result)
        {
            result = default;

            // Residents and creatures block placement as players do. Without this the
            // simulation removes a swimmer or flier inside the new block, or relocates a resident.
            if (!IsBlockOccupiedByPlayer(targetPosition, clientId, requesterCrouching) &&
                population?.ActorOccupies(targetPosition) != true)
                return false;

            result = SurvivalCommandResult.Reject(
                SurvivalCommandKind.PlaceBlock,
                SurvivalCommandFailureReason.PlacementRejected,
                requestId);
            SendCommandFailure(clientId, result, sendResponse);
            return true;
        }

        bool IsBlockOccupiedByPlayer(BlockPosition targetPosition, ulong fallbackClientId, bool fallbackCrouching)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager != null && networkManager.IsListening)
            {
                foreach (ulong clientId in networkManager.ConnectedClientsIds)
                {
                    bool crouching = clientId == fallbackClientId
                        ? fallbackCrouching
                        : TryResolveKnownClientCrouch(clientId, out bool knownCrouching) && knownCrouching;

                    if (TryResolveClientBlockPosition(clientId, out BlockPosition playerPosition) &&
                        IsPlayerOccupyingBlock(targetPosition, playerPosition, crouching))
                    {
                        return true;
                    }
                }

                return false;
            }

            return TryResolveClientBlockPosition(fallbackClientId, out BlockPosition fallbackPosition) &&
                   IsPlayerOccupyingBlock(targetPosition, fallbackPosition, fallbackCrouching);
        }

        bool TryResolveKnownClientCrouch(ulong clientId, out bool crouching)
        {
            if (clientId == ResolveLocalClientId())
            {
                crouching = ResolveLocalCrouchActive();
                return true;
            }

            return lastKnownCrouchStateByClientId.TryGetValue(clientId, out crouching);
        }

        bool ResolveLocalCrouchActive() => localCrouchStateProvider != null && localCrouchStateProvider();

        // Every per-client enforcement store, cleared together. Kept as one method rather than
        // parallel .Clear() calls at each lifecycle boundary: those drift, and a limiter that
        // quietly stops being reset is invisible until someone abuses the channel it guards.
        void ClearPerClientEnforcementState()
        {
            swings.Clear();
            hostCommandRateLimiter.Clear();
            playerHelloRateLimiter.Clear();
            crouchStateRateLimiter.Clear();
            abuseLedger.Clear();
            lastDeathDropTimeByClientId.Clear();
            lastAcceptedHarvestTimeByClientId.Clear();
            processedRequestsByClientId.Clear();
        }

        void ClearKnownCrouchState()
        {
            lastKnownCrouchStateByClientId.Clear();
            hasSentLocalCrouchState = false;
            lastSentLocalCrouchState = false;
            nextCrouchStateHeartbeatTime = 0.0f;
        }

        void RefreshCrouchStateReplication()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || !networkManager.IsListening)
                return;

            bool crouching = ResolveLocalCrouchActive();
            lastKnownCrouchStateByClientId[ResolveLocalClientId()] = crouching;

            if (!IsActiveClientOnly())
                return;

            if (hasSentLocalCrouchState &&
                lastSentLocalCrouchState == crouching &&
                Time.unscaledTime < nextCrouchStateHeartbeatTime)
            {
                return;
            }

            SendPlayerCrouchState(crouching);
            hasSentLocalCrouchState = true;
            lastSentLocalCrouchState = crouching;
            nextCrouchStateHeartbeatTime = Time.unscaledTime + CrouchStateHeartbeatSeconds;
        }

        bool TryRejectSurvivalCommandForWorldMode(
            ulong clientId,
            uint requestId,
            SurvivalCommandKind commandKind,
            bool sendResponse,
            out SurvivalCommandResult result)
        {
            result = default;

            if (!sendResponse || worldManager == null || worldManager.GameMode != WorldGameMode.Creative)
                return false;

            result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.GameModeRejected, requestId);
            SendCommandFailure(clientId, result, sendResponse);
            return true;
        }

        // Reject a stale action and send the latest stack before replying. A delayed
        // click must never consume, repair, drop or swap whatever replaced the old item.
        bool MatchesSnapshot(ulong clientId, ItemStack actual, ItemStack expected)
        {
            if (actual.Equals(expected))
                return true;

            SendInventorySnapshot(clientId);
            return false;
        }

        bool TryRejectDuplicate(
            ulong clientId,
            uint requestId,
            SurvivalCommandKind commandKind,
            bool sendResponse,
            out SurvivalCommandResult result)
        {
            result = default;

            if (requestId == 0)
                return false;

            ProcessedRequestWindow processedRequests = GetProcessedRequests(clientId);
            if (!processedRequests.Add(requestId))
            {
                result = SurvivalCommandResult.DuplicateResult(commandKind, requestId);
                SendInventorySnapshot(clientId);
                SendSharedCrateSnapshot(clientId);
                SendCommandResult(clientId, result, sendResponse);
                return true;
            }

            return false;
        }

        void SendCommandFailure(ulong clientId, SurvivalCommandResult result, bool sendResponse)
        {
            RejectedCommandCount++;
            SendCommandResult(clientId, result, sendResponse);
            LastCommandResult = result;
        }

        void HandleCommandRequestMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (IsSenderUnauthorized(senderClientId))
                return;

            if (!CanProcessHostRequests())
                return;

            if (!hostCommandRateLimiter.TryConsume(senderClientId, HostCommandTimeSeconds))
            {
                RateLimitedCommandRequestCount++;
                NoteViolation(senderClientId, "survival command flood");
                return;
            }

            if (!CanShareInventoryWith(senderClientId) || !reader.TryBeginRead(sizeof(uint) + sizeof(int)))
                return;

            reader.ReadValueSafe(out uint requestId);
            reader.ReadValueSafe(out int kindValue);
            if (requestId == 0)
                return;
            var commandKind = (SurvivalCommandKind)kindValue;
            if (!reader.TryBeginRead(MinimumPayloadBytes(commandKind)))
                return;

            switch (commandKind)
            {
                case SurvivalCommandKind.SwapSlots:
                {
                    if (!SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out int first, out ItemStack a) ||
                        !SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out int second, out ItemStack b) ||
                        reader.Position != reader.Length)
                        return;
                    ProcessInventoryCommand(senderClientId, requestId, commandKind, first, second, 0, true, a, b);
                    break;
                }
                case SurvivalCommandKind.DropItem:
                {
                    if (!SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out int slot, out ItemStack expected) ||
                        reader.Position != reader.Length)
                        return;
                    ProcessInventoryCommand(senderClientId, requestId, commandKind, slot, 0, 0, true, expected);
                    break;
                }
                case SurvivalCommandKind.PickupItem:
                {
                    reader.ReadValueSafe(out long id);
                    ProcessInventoryCommand(senderClientId, requestId, commandKind, 0, 0, id, true);
                    break;
                }
                case SurvivalCommandKind.MiningSwing:
                    if (SwingContact.TryRead(ref reader, out var hit))
                        ProcessSwing(senderClientId, requestId, hit, true);
                    break;
                case SurvivalCommandKind.ToggleDoor:
                {
                    var target = SurvivalSyncWireCodec.ReadBlockPosition(ref reader);
                    reader.ReadValueSafe(out int expectedOpen);
                    ProcessDoor(senderClientId, requestId, target, expectedOpen, sendResponse: true);
                    break;
                }
                case SurvivalCommandKind.HarvestResource:
                {
                    BlockPosition position = SurvivalSyncWireCodec.ReadBlockPosition(ref reader);
                    reader.ReadValueSafe(out int equippedSlotIndex);
                    ProcessHostHarvest(senderClientId, requestId, position, ItemStack.Empty, sendResponse: true, equippedSlotIndex);
                    break;
                }
                case SurvivalCommandKind.PlaceBlock:
                case SurvivalCommandKind.StripLog:
                case SurvivalCommandKind.TillSoil:
                case SurvivalCommandKind.PlantSeed:
                case SurvivalCommandKind.FillBucket:
                case SurvivalCommandKind.PourBucket:
                {
                    BlockPosition position = SurvivalSyncWireCodec.ReadBlockPosition(ref reader);
                    reader.ReadValueSafe(out int equippedSlotIndex);

                    if (commandKind == SurvivalCommandKind.PlaceBlock)
                    {
                        reader.ReadValueSafe(out bool requesterCrouching);
                        ProcessHostPlace(senderClientId, requestId, position, equippedSlotIndex, sendResponse: true, requesterCrouching: requesterCrouching);
                    }
                    else if (commandKind == SurvivalCommandKind.StripLog)
                        ProcessHostStripLog(senderClientId, requestId, position, equippedSlotIndex, sendResponse: true);
                    else if (commandKind == SurvivalCommandKind.TillSoil)
                        ProcessHostTill(senderClientId, requestId, position, equippedSlotIndex, sendResponse: true);
                    else if (commandKind == SurvivalCommandKind.PlantSeed)
                        ProcessHostPlantSeed(senderClientId, requestId, position, equippedSlotIndex, sendResponse: true);
                    else if (commandKind == SurvivalCommandKind.FillBucket)
                        ProcessHostFillBucket(senderClientId, requestId, position, equippedSlotIndex, sendResponse: true);
                    else
                        ProcessHostPourBucket(senderClientId, requestId, position, equippedSlotIndex, sendResponse: true);
                    break;
                }
                case SurvivalCommandKind.RepairTool:
                case SurvivalCommandKind.UseConsumable:
                {
                    if (!SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out int slot, out ItemStack expected) ||
                        reader.Position != reader.Length)
                        return;
                    if (commandKind == SurvivalCommandKind.RepairTool)
                        ProcessHostRepair(senderClientId, requestId, slot, true, expected);
                    else
                        ProcessHostUseConsumable(senderClientId, requestId, slot, true, expected);
                    break;
                }
                case SurvivalCommandKind.DeathDropInventory:
                {
                    BlockPosition position = SurvivalSyncWireCodec.ReadBlockPosition(ref reader);
                    ProcessHostDeathDrop(senderClientId, requestId, position, sendResponse: true);
                    break;
                }
                case SurvivalCommandKind.CraftRecipe:
                {
                    if (!SurvivalSyncWireCodec.TryReadBoundedNetworkString(ref reader, SurvivalSyncWireCodec.MaxNetworkItemIdChars, out string outputItemId))
                        return;
                    if (!reader.TryBeginRead(sizeof(int)))
                        return;
                    reader.ReadValueSafe(out int availableStation);
                    ItemId outputId = string.IsNullOrWhiteSpace(outputItemId)
                        ? ItemId.None
                        : new ItemId(outputItemId);
                    ProcessHostCraft(
                        senderClientId,
                        requestId,
                        outputId,
                        (CraftingStation)availableStation,
                        sendResponse: true);
                    break;
                }
                case SurvivalCommandKind.ContainerOpen:
                case SurvivalCommandKind.ContainerClose:
                case SurvivalCommandKind.ContainerDeposit:
                case SurvivalCommandKind.ContainerWithdraw:
                    ReadContainerCommand(senderClientId, requestId, commandKind, ref reader);
                    break;
                case SurvivalCommandKind.SharedCrateDeposit:
                case SurvivalCommandKind.SharedCrateWithdraw:
                {
                    if (!SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out int slot, out ItemStack stack) ||
                        reader.Position != reader.Length)
                        return;
                    ProcessHostCrateTransfer(senderClientId, requestId, commandKind, slot, stack, sendResponse: true);
                    break;
                }
                case SurvivalCommandKind.StationClose:
                case SurvivalCommandKind.StationOpen:
                case SurvivalCommandKind.StationDepositInput:
                case SurvivalCommandKind.StationDepositFuel:
                case SurvivalCommandKind.StationCollectOutput:
                case SurvivalCommandKind.StationWithdrawInput:
                case SurvivalCommandKind.StationWithdrawFuel:
                {
                    ReadStationCommand(senderClientId, requestId, commandKind, ref reader);
                    break;
                }
            }
        }

        // Check fixed-size prefixes before NGO reads. Variable-length fields check their own
        // lengths and any trailing fields are checked after decoding them.
        static int MinimumPayloadBytes(SurvivalCommandKind kind) => kind switch
        {
            SurvivalCommandKind.ContainerOpen or SurvivalCommandKind.ContainerClose or
            SurvivalCommandKind.ContainerDeposit or SurvivalCommandKind.ContainerWithdraw => sizeof(int) * 4,
            SurvivalCommandKind.PickupItem => sizeof(long),
            SurvivalCommandKind.SwapSlots => sizeof(int) * 2,
            SurvivalCommandKind.RepairTool or SurvivalCommandKind.UseConsumable or
                SurvivalCommandKind.DropItem => sizeof(int),
            SurvivalCommandKind.PlaceBlock => sizeof(int) * 4 + sizeof(bool),
            SurvivalCommandKind.ToggleDoor or SurvivalCommandKind.HarvestResource or SurvivalCommandKind.StripLog or SurvivalCommandKind.TillSoil or
                SurvivalCommandKind.PlantSeed or SurvivalCommandKind.FillBucket or SurvivalCommandKind.PourBucket => sizeof(int) * 4,
            SurvivalCommandKind.DeathDropInventory => sizeof(int) * 3,
            SurvivalCommandKind.StationClose or SurvivalCommandKind.StationOpen or
                SurvivalCommandKind.StationDepositInput or SurvivalCommandKind.StationDepositFuel or
                SurvivalCommandKind.StationCollectOutput or SurvivalCommandKind.StationWithdrawInput or
                SurvivalCommandKind.StationWithdrawFuel => sizeof(int) * 4,
            _ => 0
        };

        delegate void CommandPayloadWriter(ref FastBufferWriter writer);

        bool SendCommandRequest(SurvivalCommandKind commandKind, uint requestId, CommandPayloadWriter writePayload, BlockPosition position = default)
        {
            // Ruleset §14: cap unanswered commands. Without this a client that keeps acting while
            // the host is unreachable grows a pending set that no reply will ever drain, and the
            // survival HUD stays wedged on stale mirrors long after the session is unrecoverable.
            // Returning false rather than dropping silently matters: the caller would otherwise
            // tell the player the action is in flight when nothing was sent.
            if (pendingCommandRequests.Count >= MaxPendingCommandRequests)
            {
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Networking,
                    $"Refusing survival command kind={commandKind}: {pendingCommandRequests.Count} requests are already awaiting host validation.",
                    this);
                return false;
            }

            NetworkManager networkManager = ResolveNetworkManager();
            RegisterMessageHandlers();
            // Intermediate swings receive only progress. The final strike resolves as a harvest.
            var reply = commandKind == SurvivalCommandKind.MiningSwing ? SurvivalCommandKind.HarvestResource : commandKind;
            pendingCommandRequests[requestId] = (reply, position, clientCommandElapsedSeconds);
            LastSentCommandRequestId = requestId;
            var writer = new FastBufferWriter(CommandRequestMessageBytes, Allocator.Temp);

            try
            {
                writer.WriteValueSafe(requestId);
                writer.WriteValueSafe((int)commandKind);
                writePayload(ref writer);
                networkManager.CustomMessagingManager.SendNamedMessage(CommandRequestMessage, NetworkManager.ServerClientId, writer);
            }
            finally
            {
                writer.Dispose();
            }

            return true;
        }

        bool SendBlockCommandRequest(SurvivalCommandKind commandKind, uint requestId, BlockPosition position, int slotIndex) =>
            SendCommandRequest(commandKind, requestId, (ref FastBufferWriter writer) =>
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, position);
                writer.WriteValueSafe(slotIndex);
            }, position);

        bool SendPlaceCommandRequest(uint requestId, BlockPosition position, int slotIndex, bool requesterCrouching) =>
            SendCommandRequest(SurvivalCommandKind.PlaceBlock, requestId, (ref FastBufferWriter writer) =>
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, position);
                writer.WriteValueSafe(slotIndex);
                writer.WriteValueSafe(requesterCrouching);
            }, position);

        bool SendSlotCommandRequest(SurvivalCommandKind commandKind, uint requestId, int slotIndex) =>
            SendCommandRequest(commandKind, requestId, (ref FastBufferWriter writer) => WriteLocalSlot(ref writer, slotIndex));

        void HandleCommandResultMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsMessageFromHost(senderClientId))
                return;

            if (!SurvivalSyncWireCodec.TryReadCommandResult(ref reader, out SurvivalCommandResult result) ||
                result.PendingHostValidation || reader.Position != reader.Length ||
                (result.Accepted && result.CommandKind is SurvivalCommandKind.ContainerOpen or SurvivalCommandKind.StationOpen) ||
                !TryCompletePendingCommandRequest(result.RequestId, result.CommandKind, out var pending))
                return;

            ClearPendingSwing(result.RequestId, pending.position);
            LastCommandResult = result;
            if (result.IsDuplicate)
                return;

            if (result.Accepted && result.CommandKind == SurvivalCommandKind.UseConsumable)
                ConsumableConsumed?.Invoke(result.Item);
            if (result.Accepted && result.CommandKind == SurvivalCommandKind.PickupItem)
            {
                SelectPickedUpSlot(result.Item);
                LocalInventoryChanged?.Invoke();
            }
            RaiseCommandFeedback(result, pending.position);
        }

        void HandleInventorySnapshotMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsMessageFromHost(senderClientId))
                return;

            if (!SurvivalSyncWireCodec.ApplyInventorySnapshot(LocalInventory, ref reader))
                return;
            if (!HasHostInventorySnapshotForSession && guestDestination != null)
                SelectedHotbarSlotIndex = reconnectSlot;
            HasHostInventorySnapshotForSession = true;
            ReceivedInventorySnapshotCount++;
            LocalInventoryChanged?.Invoke();
        }

        void HandleSharedCrateSnapshotMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsMessageFromHost(senderClientId))
                return;

            if (!SurvivalSyncWireCodec.ApplyInventorySnapshot(SharedCrateInventory, ref reader))
                return;
            ReceivedSharedCrateSnapshotCount++;
            SharedCrateChanged?.Invoke();
        }

        bool SendHarvestRequest(uint requestId, BlockPosition position, int equippedSlotIndex = -1) =>
            SendCommandRequest(SurvivalCommandKind.HarvestResource, requestId, (ref FastBufferWriter writer) =>
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, position);
                writer.WriteValueSafe(equippedSlotIndex);
            }, position);

        bool SendDeathDropRequest(uint requestId, BlockPosition position) =>
            SendCommandRequest(SurvivalCommandKind.DeathDropInventory, requestId, (ref FastBufferWriter writer) =>
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, position), position);

        bool SendCraftRequest(uint requestId, ItemId outputItemId, CraftingStation availableStation) =>
            SendCommandRequest(SurvivalCommandKind.CraftRecipe, requestId, (ref FastBufferWriter writer) =>
            {
                writer.WriteValueSafe(outputItemId.Value);
                writer.WriteValueSafe((int)availableStation);
            });

        void SendCommandResult(ulong clientId, SurvivalCommandResult result, bool sendResponse)
        {
            if (!sendResponse)
                return;

            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null ||
                !networkManager.IsListening ||
                !networkManager.IsServer ||
                clientId == networkManager.LocalClientId)
            {
                return;
            }

            var writer = new FastBufferWriter(CommandResultMessageBytes, Allocator.Temp);

            try
            {
                SurvivalSyncWireCodec.WriteCommandResult(ref writer, result);
                networkManager.CustomMessagingManager.SendNamedMessage(CommandResultMessage, clientId, writer);
            }
            finally
            {
                writer.Dispose();
            }
        }

        void SendInventorySnapshot(ulong clientId)
        {
            if (clientId == ResolveLocalClientId())
            {
                LocalInventoryChanged?.Invoke();
                return;
            }

            if (!CanShareInventoryWith(clientId))
                return;

            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null ||
                !networkManager.IsListening ||
                !networkManager.IsServer)
            {
                return;
            }

            RegisterMessageHandlers();
            var writer = new FastBufferWriter(2048, Allocator.Temp, InventorySnapshotMessageBytes);

            try
            {
                SurvivalSyncWireCodec.WriteInventorySnapshot(ref writer, GetInventory(clientId));
                networkManager.CustomMessagingManager.SendNamedMessage(
                    InventorySnapshotMessage,
                    clientId,
                    writer,
                    InventorySnapshotDelivery);
            }
            finally
            {
                writer.Dispose();
            }
        }

        void SendSharedCrateSnapshot(ulong clientId)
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
            var writer = new FastBufferWriter(2048, Allocator.Temp, InventorySnapshotMessageBytes);

            try
            {
                SurvivalSyncWireCodec.WriteInventorySnapshot(ref writer, SharedCrateInventory);
                networkManager.CustomMessagingManager.SendNamedMessage(
                    SharedCrateSnapshotMessage,
                    clientId,
                    writer,
                    InventorySnapshotDelivery);
            }
            finally
            {
                writer.Dispose();
            }
        }

        void BroadcastSharedCrateSnapshot()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null ||
                !networkManager.IsListening ||
                !networkManager.IsServer)
            {
                return;
            }

            foreach (ulong clientId in networkManager.ConnectedClientsIds)
                SendSharedCrateSnapshot(clientId);
        }

        uint AllocateCommandRequestId()
        {
            // Each collection is bounded to 64. Zero is reserved for local work.
            uint requestId;
            do
            {
                requestId = nextCommandRequestId;
                nextCommandRequestId = requestId == uint.MaxValue ? 1u : requestId + 1;
            }
            while (pendingCommandRequests.ContainsKey(requestId) || expiredCommandRequestOrder.Contains(requestId));

            return requestId;
        }

        bool TryCompletePendingCommandRequest(
            uint requestId, SurvivalCommandKind expectedKind,
            out (SurvivalCommandKind kind, BlockPosition position) pending)
        {
            pending = default;

            if (requestId == 0)
                return false;

            if (!pendingCommandRequests.TryGetValue(
                    requestId,
                    out (SurvivalCommandKind kind, BlockPosition position, float createdAtSeconds) tracked))
            {
                // We stopped waiting, but the host answered anyway. The reply is authoritative and
                // its effects have already been applied, so completing it here is what keeps the
                // player's feedback and stamina in step with the world.
                if (!expiredCommandRequests.TryGetValue(
                        requestId,
                        out (SurvivalCommandKind kind, BlockPosition position) late) || late.kind != expectedKind)
                    return false;

                pending = late;
                ForgetExpiredCommandRequest(requestId);

                // Deliberately not assigned when it would move backwards: a late reply resolves an
                // id older than requests that already completed while this one was being waited on,
                // so "last completed" would run backwards and read as ids being reused.
                if (requestId > LastCompletedCommandRequestId)
                    LastCompletedCommandRequestId = requestId;

                LateCommandResultCount++;
                return true;
            }

            if (tracked.kind != expectedKind)
                return false;
            pending = (tracked.kind, tracked.position);
            pendingCommandRequests.Remove(requestId);
            LastCompletedCommandRequestId = requestId;
            return true;
        }

        void ClearExpiredCommandRequests()
        {
            expiredCommandRequests.Clear();
            expiredCommandRequestOrder.Clear();
        }

        void ResetPendingCommands()
        {
            pendingSwingGroups.Clear();
            pendingCommandRequests.Clear();
            ClearExpiredCommandRequests();
            clientCommandElapsedSeconds = 0.0f;
            LastSentCommandRequestId = 0;
            LastCompletedCommandRequestId = 0;
        }

        void HandleServerStarted()
        {
            RegisterMessageHandlers();
            RefreshLocalInventoryReference();
        }

        void HandleClientStarted()
        {
            RegisterMessageHandlers();

            if (IsActiveClientOnly())
            {
                ResetPendingCommands();
                ClearGuestInventory();
            }

            RefreshLocalInventoryReference();
        }

        void ClearGuestInventory()
        {
            HasHostInventorySnapshotForSession = false;
            selectedHotbarSlotIndex = 0;
            SetLocalToolHand(false, false);
            LocalInventory.Clear();
            SharedCrateInventory.Clear();
            LocalInventoryChanged?.Invoke();
            SharedCrateChanged?.Invoke();
        }

        void HandleClientConnected(ulong clientId)
        {
            if (!CanProcessHostRequests() || clientId == ResolveLocalClientId())
                return;

            // A challenge can finish after NGO connects. Ask for identity only once the gate opens.
            if (!MaySubmitPlayerHello(clientId))
            {
                waitingForAuthorization.Add(clientId);
                survivalAuthGate.PlayerHelloReady -= HandlePlayerHelloReady;
                survivalAuthGate.PlayerHelloReady += HandlePlayerHelloReady;
                return;
            }
            RequestPlayerHello(clientId);
        }

        void HandlePlayerHelloReady(ulong clientId)
        {
            if (waitingForAuthorization.Remove(clientId) && CanProcessHostRequests() && MaySubmitPlayerHello(clientId))
                RequestPlayerHello(clientId);
        }

        void RequestPlayerHello(ulong clientId)
        {
            using var writer = new FastBufferWriter(1, Allocator.Temp);
            writer.WriteValueSafe(true);
            ResolveNetworkManager().CustomMessagingManager.SendNamedMessage(InventoryReadyMessage, clientId, writer);
        }

        void HandleInventoryReady(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsMessageFromHost(senderClientId) || sentHello || reader.Length - reader.Position != 1)
                return;
            reader.ReadByteSafe(out byte ready);
            if (ready != 1)
                return;
            sentHello = true;
            SendPlayerHello();
        }

        bool CanShareInventoryWith(ulong clientId) =>
            clientId == ResolveLocalClientId() ||
            (inventoryReadyClients.Contains(clientId) && !IsSenderUnauthorized(clientId));

        void ResetInventoryHandshake()
        {
            waitingForAuthorization.Clear();
            inventoryReadyClients.Clear();
            sentHello = false;
            HasHostInventorySnapshotForSession = false;
        }

        void ClearSessionState()
        {
            RecipePin.Clear();
            inventoriesByClientId.Clear();
            playerIdentityKeysByClientId.Clear();
            ClearPopulationSession();
            ClearContainerViews();
            ResetInventoryHandshake();
            stashedInventoriesByIdentityKey.Clear();
            stashedIdentityOrder.Clear();
            ClearPerClientEnforcementState();
            ClearKnownCrouchState();
            groundItems = new GroundItemStore(itemRegistry);
            ResetGroundView();
            ClearStationViews();
            stationModels.Clear();
            ResetPendingCommands();
            RefreshLocalInventoryReference();
        }

        void HandleServerStopped(bool wasHost)
        {
            ClearSessionState();
            UnregisterMessageHandlers();
        }

        void HandleClientStopped(bool wasHost)
        {
            if (!wasHost && HasHostInventorySnapshotForSession && guestDestination != null)
                reconnectSlot = SelectedHotbarSlotIndex;
            ClearSessionState();
            UnregisterMessageHandlers();
            if (!wasHost)
                ClearGuestInventory();
        }

        void SubscribeNetworkCallbacks()
        {
            ResolveReferences();
            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null || subscribedNetworkManager == networkManager)
                return;

            subscribedNetworkManager = networkManager;
            subscribedNetworkManager.OnServerStarted += HandleServerStarted;
            subscribedNetworkManager.OnClientStarted += HandleClientStarted;
            subscribedNetworkManager.OnClientConnectedCallback += HandleClientConnected;
            subscribedNetworkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            subscribedNetworkManager.OnServerStopped += HandleServerStopped;
            subscribedNetworkManager.OnClientStopped += HandleClientStopped;
            RegisterMessageHandlers();
        }

        void HandleClientDisconnected(ulong clientId)
        {
            if (!CanProcessHostRequests() || clientId == ResolveLocalClientId())
                return;

            ClearClientConnectionState(clientId);

            waitingForAuthorization.Remove(clientId);
            inventoryReadyClients.Remove(clientId);
            bool known = playerIdentityKeysByClientId.Remove(clientId, out string identityKey);
            if (inventoriesByClientId.Remove(clientId, out Inventory inventory) && known)
            {
                StashInventory(identityKey, inventory);
            }
        }

        void ClearClientConnectionState(ulong clientId)
        {
            ForgetPopulationClient(clientId);
            containerObservers.Remove(clientId);
            stationObservers.Remove(clientId);
            processedRequestsByClientId.Remove(clientId);
            swings.Remove(clientId);
            hostCommandRateLimiter.RemoveClient(clientId);
            playerHelloRateLimiter.RemoveClient(clientId);
            crouchStateRateLimiter.RemoveClient(clientId);
            abuseLedger.RemoveClient(clientId);
            lastAcceptedHarvestTimeByClientId.Remove(clientId);
            lastKnownCrouchStateByClientId.Remove(clientId);
            lastDeathDropTimeByClientId.Remove(clientId);
        }

        // Death-drop cooldown. Vitals are simulated per-peer by design, so the server has NO
        // authoritative death state to check against -- a client can ask to dump its inventory at
        // any reachable position at any time. This does not fix that; it bounds it, so the request
        // cannot be used as a repeatable world-spam primitive. The real fix needs server-side
        // vitals, which is a larger change than this one.
        readonly Dictionary<ulong, double> lastDeathDropTimeByClientId = new();
        public const double DeathDropCooldownSeconds = 30.0;

        bool TryRejectDeathDropCooldown(
            ulong clientId,
            uint requestId,
            bool sendResponse,
            out SurvivalCommandResult result)
        {
            result = default;

            if (!sendResponse)
                return false;

            double now = HostCommandTimeSeconds;
            if (lastDeathDropTimeByClientId.TryGetValue(clientId, out double last) &&
                now - last < DeathDropCooldownSeconds)
            {
                NoteViolation(clientId, "death drop cooldown");
                result = SurvivalCommandResult.Reject(
                    SurvivalCommandKind.DeathDropInventory, SurvivalCommandFailureReason.DeathDropCooldown, requestId);
                SendCommandFailure(clientId, result, sendResponse);
                return true;
            }

            lastDeathDropTimeByClientId[clientId] = now;
            return false;
        }

        void SendPlayerHello()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || networkManager.CustomMessagingManager == null)
                return;

            RegisterMessageHandlers();
            var writer = new FastBufferWriter(PlayerHelloMessageBytes, Allocator.Temp);

            try
            {
                var identity = session.ClientIdentity;
                if (string.IsNullOrEmpty(identity.secret))
                    return;
                writer.WriteValueSafe(identity.playerId);
                writer.WriteValueSafe(identity.secret);
                networkManager.CustomMessagingManager.SendNamedMessage(PlayerHelloMessage, NetworkManager.ServerClientId, writer);
            }
            finally
            {
                writer.Dispose();
            }
        }

        void SendPlayerCrouchState(bool crouching)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || networkManager.CustomMessagingManager == null)
                return;

            RegisterMessageHandlers();
            var writer = new FastBufferWriter(PlayerCrouchStateMessageBytes, Allocator.Temp);

            try
            {
                writer.WriteValueSafe(crouching);
                networkManager.CustomMessagingManager.SendNamedMessage(PlayerCrouchStateMessage, NetworkManager.ServerClientId, writer);
            }
            finally
            {
                writer.Dispose();
            }
        }

        void HandlePlayerHelloMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!CanProcessHostRequests() || !MaySubmitPlayerHello(senderClientId) ||
                inventoryReadyClients.Contains(senderClientId))
                return;

            // Each accepted hello can bind an identity and reclaim a stashed inventory, so this is
            // the channel where a flood is worth the most to an attacker.
            if (!playerHelloRateLimiter.TryConsume(senderClientId, HostCommandTimeSeconds))
            {
                NoteViolation(senderClientId, "player hello flood");
                return;
            }

            if (!SurvivalSyncWireCodec.TryReadBoundedNetworkString(ref reader, MaxNetworkPlayerGuidChars, out string guid))
                return;
            if (!SurvivalSyncWireCodec.TryReadBoundedNetworkString(ref reader, MaxNetworkPlayerSecretChars, out string secret))
                return;
            if (reader.Position != reader.Length || !TryBuildPlayerIdentityKey(guid, secret, out string identityKey))
                return;

            // Multiple local test instances can share PlayerPrefs. A second instance never
            // takes over an active player's inventory. Dedicated servers reject duplicate joins.
            bool duplicate = IsPlayerIdentityBoundToDifferentClient(senderClientId, identityKey);
            if (duplicate && survivalAuthGate != null && survivalAuthGate.RequiresPlayerAccess)
            {
                ResolveNetworkManager().DisconnectClient(senderClientId, "Player already connected.");
                return;
            }
            if (survivalAuthGate != null && !survivalAuthGate.AdmitPlayer(senderClientId, guid))
                return;

            if (!duplicate)
            {
                playerIdentityKeysByClientId[senderClientId] = identityKey;
                stashedIdentityOrder.Remove(identityKey);
                if (stashedInventoriesByIdentityKey.Remove(identityKey, out Inventory stashed))
                    inventoriesByClientId[senderClientId] = stashed;
            }

            inventoryReadyClients.Add(senderClientId);
            SendInventorySnapshot(senderClientId);
            SendSharedCrateSnapshot(senderClientId);
            SendGroundSnapshot(senderClientId);
        }

        void HandlePlayerCrouchStateMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (IsSenderUnauthorized(senderClientId))
                return;

            if (!CanProcessHostRequests())
                return;

            if (!crouchStateRateLimiter.TryConsume(senderClientId, HostCommandTimeSeconds))
            {
                NoteViolation(senderClientId, "crouch state flood");
                return;
            }

            if (!reader.TryBeginRead(sizeof(bool)))
                return;
            reader.ReadValueSafe(out bool crouching);
            lastKnownCrouchStateByClientId[senderClientId] = crouching;
        }

        // Records a protocol violation and disconnects the client once sustained abuse crosses the
        // ledger's threshold. Violations decay, so a single bad network moment does not accumulate
        // into a disconnect an hour later.
        void NoteViolation(ulong clientId, string reason)
        {
            if (!abuseLedger.RecordViolation(clientId, HostCommandTimeSeconds))
                return;

            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || !networkManager.IsServer)
                return;

            BlockiverseLog.Warning(
                BlockiverseLogCategory.Networking,
                $"Disconnecting client {clientId} for sustained protocol abuse ({reason}).",
                this);

            abuseLedger.RemoveClient(clientId);
            networkManager.DisconnectClient(clientId, "Disconnected for sustained protocol abuse.");
        }

        bool IsPlayerIdentityBoundToDifferentClient(ulong clientId, string identityKey)
        {
            foreach (KeyValuePair<ulong, string> pair in playerIdentityKeysByClientId)
            {
                if (pair.Key != clientId && string.Equals(pair.Value, identityKey, StringComparison.Ordinal))
                    return true;
            }

            return false;
        }

        static bool TryBuildPlayerIdentityKey(string guid, string secret, out string identityKey)
        {
            return WorldSavePlayerInventory.TryCreateReconnectKey(guid, secret, out identityKey);
        }

        void UnsubscribeNetworkCallbacks()
        {
            if (survivalAuthGate != null)
                survivalAuthGate.PlayerHelloReady -= HandlePlayerHelloReady;
            UnregisterMessageHandlers();

            if (subscribedNetworkManager == null)
                return;

            subscribedNetworkManager.OnServerStarted -= HandleServerStarted;
            subscribedNetworkManager.OnClientStarted -= HandleClientStarted;
            subscribedNetworkManager.OnClientConnectedCallback -= HandleClientConnected;
            subscribedNetworkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            subscribedNetworkManager.OnServerStopped -= HandleServerStopped;
            subscribedNetworkManager.OnClientStopped -= HandleClientStopped;
            subscribedNetworkManager = null;
        }

        void RegisterMessageHandlers()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (messagesRegistered ||
                networkManager == null ||
                !networkManager.IsListening ||
                networkManager.CustomMessagingManager == null)
            {
                return;
            }

            RegisterPopulationMessages(networkManager.CustomMessagingManager);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(CommandRequestMessage, HandleCommandRequestMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(SwingProgressMessage, HandleSwingProgress);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(StationSnapshotMessage, HandleStationSnapshotMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(CommandResultMessage, HandleCommandResultMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(InventorySnapshotMessage, HandleInventorySnapshotMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(ContainerSnapshotMessage, HandleContainerSnapshot);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(SharedCrateSnapshotMessage, HandleSharedCrateSnapshotMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(GroundSnapshotMessage, HandleGroundSnapshot);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(InventoryReadyMessage, HandleInventoryReady);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(PlayerHelloMessage, HandlePlayerHelloMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(PlayerCrouchStateMessage, HandlePlayerCrouchStateMessage);
            messagesRegistered = true;
        }

        void UnregisterMessageHandlers()
        {
            if (!messagesRegistered ||
                subscribedNetworkManager == null ||
                subscribedNetworkManager.CustomMessagingManager == null)
            {
                messagesRegistered = false;
                return;
            }

            UnregisterPopulationMessages(subscribedNetworkManager.CustomMessagingManager);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(CommandRequestMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(SwingProgressMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(StationSnapshotMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(CommandResultMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(InventorySnapshotMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(ContainerSnapshotMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(SharedCrateSnapshotMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(GroundSnapshotMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(InventoryReadyMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(PlayerHelloMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(PlayerCrouchStateMessage);
            messagesRegistered = false;
        }

        void ResolveReferences()
        {
            if (session == null)
                session = GetComponent<BlockiverseNetworkSession>();

            if (chunkAuthoritySync == null)
                chunkAuthoritySync = GetComponent<MultiplayerChunkAuthoritySync>();

            itemRegistry ??= ItemRegistry.Default;
            recipeBook ??= ReferenceEquals(itemRegistry, ItemRegistry.Default)
                ? CraftingRecipeBook.Default
                : CraftingRecipeBook.CreateDefault(itemRegistry);
            harvestService ??= new ResourceHarvestService(
                BlockRegistry.Default,
                itemRegistry,
                BlockHarvestRuleSet.CreateDefault(itemRegistry));
            groundItems ??= new GroundItemStore(itemRegistry);
        }

        void RefreshLocalInventoryReference()
        {
            RebindLocalInventoryMapping();
        }

        bool CanProcessHostRequests()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            return networkManager != null &&
                   networkManager.IsListening &&
                   networkManager.IsServer;
        }

        bool IsActiveClientOnly()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            return networkManager != null &&
                   networkManager.IsListening &&
                   networkManager.IsClient &&
                   !networkManager.IsServer;
        }

        bool IsMessageFromHost(ulong senderClientId)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            return networkManager != null &&
                   networkManager.IsListening &&
                   senderClientId == NetworkManager.ServerClientId &&
                   IsActiveClientOnly();
        }

        ulong ResolveLocalClientId()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            return networkManager != null && networkManager.IsListening
                ? networkManager.LocalClientId
                : NetworkManager.ServerClientId;
        }

        NetworkManager ResolveNetworkManager()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null)
                throw new InvalidOperationException("Multiplayer survival sync requires a network session.");

            return networkManager;
        }

        BlockiverseServerAuthGate survivalAuthGate;

        bool MaySubmitPlayerHello(ulong clientId)
        {
            if (survivalAuthGate == null)
                survivalAuthGate = GetComponent<BlockiverseServerAuthGate>();
            return survivalAuthGate == null || survivalAuthGate.MaySubmitPlayerHello(clientId);
        }

        /// <summary>
        /// Server-side only: survival commands, hellos, and crouch updates from a client that has
        /// not passed the join-secret challenge are dropped. Everything downstream of PlayerHello
        /// hands out inventory state, which is exactly what the secret exists to protect.
        /// </summary>
        bool IsSenderUnauthorized(ulong senderClientId)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || !networkManager.IsServer)
                return false;

            if (survivalAuthGate == null)
                survivalAuthGate = GetComponent<BlockiverseServerAuthGate>();

            return survivalAuthGate != null && !survivalAuthGate.IsClientAuthorized(senderClientId);
        }

        NetworkManager ResolveNetworkManagerOrNull()
        {
            if (session == null)
                session = GetComponent<BlockiverseNetworkSession>();

            return session != null ? session.NetworkManager : null;
        }

        MultiplayerChunkAuthoritySync ResolveChunkAuthoritySync()
        {
            if (chunkAuthoritySync == null)
                chunkAuthoritySync = GetComponent<MultiplayerChunkAuthoritySync>();

            if (chunkAuthoritySync == null)
                throw new InvalidOperationException("Multiplayer survival sync requires chunk authority sync.");

            return chunkAuthoritySync;
        }

        VoxelWorld ResolveWorld()
        {
            return ResolveWorldOrNull() ?? throw new InvalidOperationException("Multiplayer survival sync requires a voxel world.");
        }

        VoxelWorld ResolveWorldOrNull()
        {
            return worldManager != null ? worldManager.World : null;
        }

        long ResolveWorldTick()
        {
            return worldManager != null && worldManager.WorldTimeClock != null
                ? worldManager.WorldTimeClock.TotalElapsedTicks
                : 0L;
        }

        bool TryResolveClientBlockPosition(ulong clientId, out BlockPosition position)
        {
            if (TryResolveClientWorldPosition(clientId, out Vector3 worldPosition))
            {
                position = ToBlockPosition(worldPosition);
                return true;
            }

            position = default;
            return false;
        }

        bool TryResolveClientWorldPosition(ulong clientId, out Vector3 position)
        {
            bool found = TryResolveClientHead(clientId, out Pose head);
            position = head.position;
            return found;
        }

        /// <summary>ADR 0013: on a host or server, every connected player's head position, so the
        /// frontier stays loaded wherever any of them can edit. Empty on a client.</summary>
        public void CollectPlayerHeads(List<Vector3> heads)
        {
            NetworkManager manager = ResolveNetworkManagerOrNull();
            if (heads == null || manager == null || !manager.IsListening || !manager.IsServer) return;
            foreach (ulong id in manager.ConnectedClientsIds)
                if (TryResolveClientHead(id, out Pose head) && Finite(head.position)) heads.Add(head.position);
        }

        bool TryResolveClientHead(ulong clientId, out Pose head)
        {
            head = default;
            bool local = clientId == ResolveLocalClientId();
            Transform source = local ? localTrackedHead : null;
            if (source == null)
            {
                NetworkManager manager = ResolveNetworkManagerOrNull();
                if (manager != null && manager.IsListening && manager.IsServer &&
                    manager.ConnectedClients.TryGetValue(clientId, out NetworkClient client))
                    return BlockiverseNetworkAvatarRig.TryResolvePlayerHeadWorldPose(client.PlayerObject, out head);

                if (!local || Camera.main == null)
                    return false;
                source = Camera.main.transform;
            }

            head = new Pose(source.position, source.rotation);
            return Finite(head.position);
        }

        CraftingRecipeBook ResolveRecipeBook()
        {
            ResolveReferences();
            return recipeBook;
        }

        ItemRegistry ResolveItemRegistry()
        {
            ResolveReferences();
            return itemRegistry;
        }

        ResourceHarvestService ResolveHarvestService()
        {
            ResolveReferences();
            return harvestService;
        }

        Inventory CreatePlayerInventory()
        {
            ResolveReferences();
            return new Inventory(itemRegistry);
        }

        Inventory CreateSharedCrateInventory()
        {
            ResolveReferences();
            return new Inventory(itemRegistry, SharedCrateSlotCount, hotbarSlotCount: 0);
        }

        ProcessedRequestWindow GetProcessedRequests(ulong clientId)
        {
            if (!processedRequestsByClientId.TryGetValue(clientId, out ProcessedRequestWindow processedRequests))
            {
                processedRequests = new ProcessedRequestWindow();
                processedRequestsByClientId.Add(clientId, processedRequests);
            }

            return processedRequests;
        }

        private static BlockPosition ToBlockPosition(Vector3 worldPosition)
        {
            return new BlockPosition(
                Mathf.FloorToInt(worldPosition.x),
                Mathf.FloorToInt(worldPosition.y),
                Mathf.FloorToInt(worldPosition.z));
        }

        // ONE formula and ONE tolerance for every server-side reach gate (ruleset §16). This used
        // to measure to the block's CENTRE at a hardcoded 6.0 m, which rejected legitimate edits
        // the client had already accepted -- it was tighter than the chunk-path gate by the whole
        // 1.5 m pose-lag tolerance plus up to sqrt(3)/2 ≈ 0.87 m of centre-versus-box. A survival
        // harvest at the far end of reach failed while the identical creative edit succeeded.
        //
        // CreativeInteractionController.IsBlockWithinInteractionReach states the contract that was
        // being broken: the client shares the Core implementation "so a locally legal edit is never
        // rejected as out of reach by the host on a mismatched formula". Do not reintroduce a
        // second formula here; change BlockiverseInteractionLimits instead.
        public static bool IsBlockWithinInteractionReach(Vector3 requesterPosition, BlockPosition targetPosition)
        {
            return BlockiverseInteractionLimits.IsWithinReach(
                requesterPosition.x,
                requesterPosition.y,
                requesterPosition.z,
                targetPosition.X,
                targetPosition.Y,
                targetPosition.Z,
                BlockiverseInteractionLimits.MaxHostValidatedReachMeters);
        }

        private static bool IsPlayerOccupyingBlock(BlockPosition targetPosition, BlockPosition playerHeadPosition, bool crouching)
        {
            if (targetPosition.X != playerHeadPosition.X || targetPosition.Z != playerHeadPosition.Z)
                return false;

            int feetY = playerHeadPosition.Y - 1;
            return targetPosition.Y == feetY || (!crouching && targetPosition.Y == playerHeadPosition.Y);
        }

        sealed class ProcessedRequestWindow
        {
            const int MaxTrackedRequests = 1024;

            readonly HashSet<uint> ids = new();
            readonly Queue<uint> order = new();

            public bool Add(uint requestId)
            {
                if (!ids.Add(requestId))
                    return false;

                order.Enqueue(requestId);
                if (order.Count > MaxTrackedRequests)
                    ids.Remove(order.Dequeue());

                return true;
            }
        }
    }
}
