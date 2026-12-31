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
        ToggleDoor,
        CollectItem,
        StationChooseRecipe,
        SurfacePath,
        Refuel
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
        NoConsumableBenefit,
        DropProtected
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
        const int CommandRequestMessageBytes = sizeof(uint) + 2 * sizeof(int) + sizeof(byte) + InventoryHeaderBytes +
            2 * SurvivalSyncWireCodec.MaxSlotBytes;

        /// <summary>Maximum unanswered survival commands before new ones are refused (ruleset §14).</summary>
        public const int MaxPendingCommandRequests = 64;

        /// <summary>
        /// How many timed-out commands keep their descriptor after they stop counting against
        /// <see cref="MaxPendingCommandRequests"/>. A late host result still needs the original
        /// position for world cues and the feedback event for effects such as harvest stamina.
        /// The timeout retires the controller press separately so a late reply cannot vibrate
        /// either hand during a newer interaction.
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
        const int InventoryHeaderBytes = 2 * sizeof(ulong) + 2 * sizeof(int);
        const int InventorySnapshotMessageBytes = 16 + 8 + InventoryHeaderBytes + Inventory.DefaultSlotCount * SurvivalSyncWireCodec.MaxSlotBytes;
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
        // all, so those are dropped rather than stored. An untouched starter kit is treated the
        // same way and granted again on return, because it is what every fresh identity leaves with:
        // storing it would let connection churn evict the bags of real offline players.
        void StashInventory(string identityKey, Inventory inventory)
        {
            if (string.IsNullOrEmpty(identityKey) || inventory == null)
                return;

            if (IsInventoryEmpty(inventory))
            {
                ForgetStashedInventory(identityKey);
                return;
            }

            VoxelWorld world = ResolveWorldOrNull();
            // Enrolled grants are permanent and independent of the reconnect
            // key. Keep those bags like any other nonempty inventory.
            var gate = survivalAuthGate != null ? survivalAuthGate : GetComponent<BlockiverseServerAuthGate>();
            if ((gate == null || !gate.RequiresStarterEnrollment) && world != null &&
                worldManager.GameMode == WorldGameMode.Survival && IsUntouchedStarterKit(inventory))
            {
                ForgetStashedInventory(identityKey);
                world.ForgetStarterRecipient(identityKey);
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
        CharacterController localBody;
        internal Transform LocalTrackedHead => localTrackedHead;

        public void ConfigureLocalTrackedHead(Transform head)
        {
            localTrackedHead = head;
            localBody = head != null ? head.GetComponentInParent<CharacterController>() : null;
        }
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
                groundItems ??= new GroundItemStore(itemRegistry);
                if (!IsActiveClientOnly()) groundItems.RefreshSupport(groundWorld);
                return groundItems;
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
        // Presentation may associate a local input with this request. The host
        // never trusts or needs to know the controller that initiated an action.
        public event Action<uint, SurvivalCommandKind> CommandSubmitted;
        public event Action<uint> CommandRetired;

        // The opaque world scope is stable across autosaves and reconnects.
        // Pin contents stay in the active player's private profile. They are
        // never serialized into a world save, LAN command or inventory reply.
        public RecipePinState RecipePin { get; } = new(CraftingRecipeBook.Default);
        // Netcode serializes this fixed 16-byte value as a single unmanaged
        // field. Guid itself is not one of its primitive overloads.
        struct ProfileId : INetworkSerializeByMemcpy
        {
            public Guid Value;
        }

        Guid profileScope = Guid.NewGuid();
        string pinPreference;
        public string WorldProfileScope => profileScope.ToString("N");
        public string GuestProfileKey { get; private set; }
        public event Action<string> GuestProfileChanged;

        public void RestoreWorldProfile(string scope)
        {
            if (!Guid.TryParseExact(scope, "N", out var parsed) || parsed == Guid.Empty)
                parsed = Guid.NewGuid();
            BindProfile(parsed);
        }

        void BindProfile(Guid scope, bool guest = false)
        {
            if (pinPreference != null && profileScope == scope) return;
            ReleaseProfile();
            profileScope = scope;
#if !UNITY_SERVER
            pinPreference = "Blockiverse.RecipePins." + BlockiverseReconnectIdentity.LocalPlayerId + "." + WorldProfileScope;
            RecipePin.Restore(BlockiversePlayerStorage.GetString(pinPreference));
            RecipePin.PinnedRecipeChanged += SavePins;
            if (guest)
            {
                GuestProfileKey = BlockiverseReconnectIdentity.LocalPlayerId + "." + WorldProfileScope;
                GuestProfileChanged?.Invoke(GuestProfileKey);
            }
#endif
        }

        void SavePins()
        {
            if (RecipePin.HasPin) BlockiversePlayerStorage.SetString(pinPreference, RecipePin.Capture());
            else BlockiversePlayerStorage.DeleteKey(pinPreference);
        }

        void ReleaseProfile()
        {
            if (GuestProfileKey != null)
            {
                GuestProfileKey = null;
                GuestProfileChanged?.Invoke(null);
            }
            RecipePin.PinnedRecipeChanged -= SavePins;
            if (pinPreference != null) BlockiversePlayerStorage.Save();
            pinPreference = null;
            RecipePin.Clear();
        }

        // Identifies only the reply currently being delivered, including UI opened
        // by that reply. Preserve the caller when a listener issues a local command.
        public uint FeedbackRequestId { get; private set; }

        void RaiseCommandFeedback(SurvivalCommandResult result, BlockPosition position)
        {
            uint previous = FeedbackRequestId;
            FeedbackRequestId = result.RequestId;
            try
            {
                PublishCommandFeedback(result, position);
            }
            finally
            {
                FeedbackRequestId = previous;
                if (result.RequestId != 0)
                    CommandRetired?.Invoke(result.RequestId);
            }
        }

        void PublishCommandFeedback(SurvivalCommandResult result, BlockPosition position)
        {
            // Proximity rejections are local collection state. Only a full
            // Pack needs a message. Manual pickups retain all feedback.
            if (result.CommandKind == SurvivalCommandKind.CollectItem &&
                !FinishCollection(result)) return;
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
        int reconnectLeft = -1, reconnectRight = -1;
        bool reconnectPair;
        bool focusLeft;
        ulong hostInventoryRevision, acknowledgedSelection;
        readonly Dictionary<ulong, ulong> acceptedSelections = new();
        internal ulong SelectionGeneration { get; private set; }
        HandIntent pendingLeft, pendingRight;

        // An inventory snapshot can overtake a reliable hand change. Remember only the
        // requested bindings. Item counts, wear and authoritative swaps always come from the host.
        readonly struct HandIntent
        {
            readonly ulong generation;
            readonly int slot;
            readonly ItemId item, content;

            public HandIntent(ulong generation, Inventory bag, int slot)
            {
                this.generation = generation;
                this.slot = slot;
                var stack = GetHotbarSlotOrEmpty(bag, slot);
                item = stack.ItemId;
                content = stack.ContentId;
            }

            public bool SharesGeneration(HandIntent other) => generation != 0 && generation == other.generation;

            public bool Apply(Inventory bag, bool left, ulong acknowledged)
            {
                if (generation <= acknowledged) return false;
                var stack = GetHotbarSlotOrEmpty(bag, slot);
                // An explicitly selected empty cell remains selected when a pending
                // backpack transfer fills it. A choice of an item must still match.
                if (!item.IsNone && (stack.ItemId != item || stack.ContentId != content)) return false;
                bag.Equip(left, slot);
                return true;
            }
        }

        // Avatar updates and inventory transfers can arrive in either order. Both use the
        // same authoritative inventory revision and the guest's pair of belt references.
        readonly struct HandSelection
        {
            public readonly ulong Revision, Generation;
            public readonly int Left, Right;

            public HandSelection(ulong revision, ulong generation, int left, int right)
            {
                Revision = revision;
                Generation = generation;
                Left = left;
                Right = right;
            }

            public bool ValidSlots(int count) => Left >= -1 && Left < count && Right >= -1 && Right < count &&
                (Left < 0 || Left != Right);

            public void Write(ref FastBufferWriter writer)
            {
                writer.WriteValueSafe(Revision);
                writer.WriteValueSafe(Generation);
                writer.WriteValueSafe(Left);
                writer.WriteValueSafe(Right);
            }

            public static bool TryRead(ref FastBufferReader reader, out HandSelection selection)
            {
                selection = default;
                if (!reader.TryBeginRead(InventoryHeaderBytes)) return false;
                reader.ReadValueSafe(out ulong revision);
                reader.ReadValueSafe(out ulong generation);
                reader.ReadValueSafe(out int left);
                reader.ReadValueSafe(out int right);
                selection = new HandSelection(revision, generation, left, right);
                return true;
            }
        }

        // Stale means that the bag changed after the request, not that the hands are wrong.
        enum SelectionState { Invalid, Stale, Superseded, Current }

        SelectionState CheckEquipment(ulong client, Inventory bag, in HandSelection selection)
        {
            if (!selection.ValidSlots(bag.HotbarSlotCount)) return SelectionState.Invalid;
            // An old hand choice may still consume from an unchanged bag. A
            // replaced stack can look identical, so check its revision first.
            if (selection.Revision != bag.Revision)
            {
                SendInventorySnapshot(client);
                return SelectionState.Stale;
            }
            bool known = acceptedSelections.TryGetValue(client, out var last);
            if (known && selection.Generation < last) return SelectionState.Superseded;
            if (known && selection.Generation == last &&
                (selection.Left != bag.LeftSlot || selection.Right != bag.RightSlot))
                return SelectionState.Invalid;
            return SelectionState.Current;
        }

        void CommitEquipment(ulong client, Inventory bag, in HandSelection selection)
        {
            acceptedSelections[client] = selection.Generation;
            bag.RestoreHands(selection.Left, selection.Right);
        }

        internal bool TryAcceptEquipment(ulong client, ulong revision, ulong generation, int left, int right)
        {
            if (!CanShareInventoryWith(client)) return false;
            var bag = GetInventory(client);
            var selection = new HandSelection(revision, generation, left, right);
            if (CheckEquipment(client, bag, selection) != SelectionState.Current) return false;
            if (client != ResolveLocalClientId()) CommitEquipment(client, bag, selection);
            return true;
        }

        internal ulong EquipmentRevision => IsActiveClientOnly() ? hostInventoryRevision : LocalInventory.Revision;
        internal bool AwaitingEquipment => IsActiveClientOnly() && !HasHostInventorySnapshotForSession;
        public bool OtherHandTracked { get; private set; }

        // Only belt references follow a reconnect. Never retain item stacks or replay a
        // tracked pose after leaving. A different host, port or transport starts on slot 1.
        internal void PrepareGuestDestination(string destination)
        {
            if (guestDestination != destination)
            {
                reconnectSlot = 0;
                reconnectPair = false;
            }
            guestDestination = destination;
        }

        // The selection cursor remains valid for save v1 even when a hand is empty.
        public int SelectedHotbarSlotIndex
        {
            get => selectedHotbarSlotIndex;
            set => EquipHand(focusLeft, value);
        }

        public int HandSlot(bool left)
        {
            var bag = LocalInventory;
            return bag.HasHandSelection ? (left ? bag.LeftSlot : bag.RightSlot)
                : left == focusLeft ? selectedHotbarSlotIndex : -1;
        }

        // An unequipped hand owns no belt slot, even when the belt has free space.
        public int FocusedSlot => HandSlot(focusLeft);
        public int OtherHandSlot => HandSlot(!focusLeft);

        public bool FocusIsLeft => focusLeft;

        public void SetHandFocus(bool left)
        {
            if (focusLeft == left) return;
            var bag = LocalInventory;
            if (!bag.HasHandSelection && bag.HotbarSlotCount > 0)
                bag.Equip(focusLeft, selectedHotbarSlotIndex);
            focusLeft = left;
            RefreshHandSelection();
        }

        void RefreshHandSelection()
        {
            selectedHotbarSlotIndex = Math.Max(0, FocusedSlot);
            LocalHotbarSelectionChanged?.Invoke();
        }

        // Equip mode previews both references without changing either one.
        // Commit one generation, so a guest cannot publish a half-edited pair.
        public bool TryEquipPair(ulong revision, int previousLeft, int previousRight, int left, int right)
        {
            var bag = LocalInventory;
            var pair = new HandSelection(EquipmentRevision, SelectionGeneration, left, right);
            if (!Capabilities.HasInventory || bag.Revision != revision ||
                HandSlot(true) != previousLeft || HandSlot(false) != previousRight ||
                !pair.ValidSlots(bag.HotbarSlotCount) ||
                left != previousLeft && left >= 0 && bag.GetSlot(left).IsEmpty ||
                right != previousRight && right >= 0 && bag.GetSlot(right).IsEmpty) return false;

            bag.RestoreHands(left, right);
            if (HasHostInventorySnapshotForSession)
            {
                ++SelectionGeneration;
                if (left != previousLeft) pendingLeft = new HandIntent(SelectionGeneration, bag, left);
                if (right != previousRight) pendingRight = new HandIntent(SelectionGeneration, bag, right);
            }
            RefreshHandSelection();
            return true;
        }

        public void EquipHand(bool left, int slot)
        {
            var bag = LocalInventory;
            if (slot < 0 || slot >= bag.HotbarSlotCount) return;
            if (bag.HasHandSelection && HandSlot(left) == slot && (left != focusLeft || selectedHotbarSlotIndex == slot)) return;
            if (!bag.HasHandSelection && left != focusLeft)
                bag.Equip(focusLeft, selectedHotbarSlotIndex);
            bool transferred = HandSlot(!left) == slot;
            bag.Equip(left, slot);
            if (HasHostInventorySnapshotForSession)
            {
                SelectionGeneration++;
                // Replaying the destination also transfers ownership if the previous hand
                // still holds it. Never clear an independently replaced source binding.
                if (transferred) pendingLeft = pendingRight = default;
                if (left) pendingLeft = new HandIntent(SelectionGeneration, bag, slot);
                else pendingRight = new HandIntent(SelectionGeneration, bag, slot);
            }
            RefreshHandSelection();
        }

        public bool HoldsConsumable(bool left) =>
            ResolveEquippedDefinition(ResolveLocalClientId(), HandSlot(left)) is { Kind: ItemKind.Consumable } item &&
            ConsumableEffects.IsFood(item.Id);

        public bool CanEatHeldFood(bool left)
        {
            if (!Capabilities.CanConsume || !HoldsConsumable(left)) return false;
            foreach (var pending in pendingCommandRequests)
                if (pending.Value.kind == SurvivalCommandKind.UseConsumable) return false;
            return localConsumableCheck == null || localConsumableCheck(LocalInventory.GetSlot(HandSlot(left)).ItemId);
        }

        public string HandItem(bool left) => ResolveEquippedItemId(ResolveLocalClientId(), HandSlot(left));

        public void SetSelectedHotbarSlot(int slotIndex) => SelectedHotbarSlotIndex = slotIndex;

        public bool LocalToolHandIsLeft { get; private set; }
        public bool LocalToolHandTracked { get; private set; }

        string localCreativeLight;

        // Creative selection belongs to the local host's catalog. The
        // network still carries only a hand and a slot from guests.
        public void SetLocalToolHand(bool left, bool tracked, BlockId creativeSelection = default, bool otherTracked = false)
        {
            bool newGrip = LocalToolHandIsLeft != left || !LocalToolHandTracked || localCreativeLight != "lantern";
            LocalToolHandIsLeft = left;
            LocalToolHandTracked = tracked;
            OtherHandTracked = otherTracked;
            localCreativeLight = CurrentMode == PlayerModeState.Creative &&
                LightSources.Get(creativeSelection).Portable
                ? BlockRegistry.Default.Get(creativeSelection).CanonicalId : null;
            if (localCreativeLight != "lantern") catalogLanternState = 0;
            else if (tracked && newGrip) SampleCatalogLantern();
        }

        public string HandTool(bool left) => ResolveEquippedToolId(ResolveLocalClientId(), HandSlot(left));
        public string LocalEquippedToolId => ResolveEquippedToolId(ResolveLocalClientId(), FocusedSlot);
        public string LocalEquippedItemId => ResolveEquippedItemId(ResolveLocalClientId(),
            CurrentMode == PlayerModeState.Creative ? SelectedHotbarSlotIndex : FocusedSlot);

        public string ResolveEquippedToolId(ulong clientId, int slot) =>
            ResolveEquippedDefinition(clientId, slot) is { Kind: ItemKind.Tool } tool ? tool.CanonicalId : null;

        public string ResolveEquippedItemId(ulong clientId, int slot)
        {
            if (CurrentMode == PlayerModeState.Creative && clientId == ResolveLocalClientId())
                return CanUseCreativeMode && slot == selectedHotbarSlotIndex ? localCreativeLight : null;

            return ResolveEquippedDefinition(clientId, slot)?.CanonicalId;
        }

        public bool EquippedItemIsConsumable =>
            ResolveEquippedDefinition(ResolveLocalClientId(), FocusedSlot)?.Kind == ItemKind.Consumable;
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
            CreativePermissionPolicy.CanUseCreativeMode(worldManager.GameMode) &&
            (!IsActiveClientOnly() || Capabilities.HasBlockCatalog);
        public PlayerCapabilities Capabilities
        {
            get
            {
                bool guest = IsActiveClientOnly();
                if (guest && (chunkAuthoritySync == null || !chunkAuthoritySync.HasHostGenerationSnapshotForSession))
                    return default;
                var context = worldManager;
                return new PlayerCapabilities(context != null ? context.GameMode : WorldGameMode.Survival,
                    CurrentMode, guest || CanProcessHostRequests(), guest);
            }
        }
        public void ConfigureLocalCrouchStateProvider(Func<bool> crouchStateProvider)
        {
            localCrouchStateProvider = crouchStateProvider;
        }

        public void ReleaseLocalInput(Func<bool> crouchStateProvider, Transform head)
        {
            if (localCrouchStateProvider != crouchStateProvider)
                return;
            localCrouchStateProvider = null;
            ConfigureLocalSeat(null, null);
            if (ReferenceEquals(localTrackedHead, head))
                ConfigureLocalTrackedHead(null);
        }

        // Called only after the world and the owner's inventory have been adopted.
        // A guest accepts the server's mode but cannot choose another one.
        public void AcceptWorldMode()
        {
            if (worldManager == null)
                return;
            ApplyPlayerMode(worldManager.GameMode == WorldGameMode.Creative
                ? PlayerModeState.Creative : PlayerModeState.Survival);
        }

        public void LeaveWorld()
        {
            ReleaseProfile();
            ApplyPlayerMode(PlayerModeState.Survival);
        }

        void ApplyPlayerMode(PlayerModeState mode)
        {
            localCreativeLight = null;
            if (IsActiveClientOnly())
                modeSwitch.AcceptRemoteMode(mode);
            else if (mode == PlayerModeState.Creative)
                modeSwitch.SwitchToCreative(LocalInventory);
            else
                modeSwitch.SwitchToSurvival(LocalInventory);

            if (mode == PlayerModeState.Survival && LocalInventory.HasHandSelection) RefreshHandSelection();
            LocalInventoryChanged?.Invoke();
        }

        public Inventory BuildPersistedInventory() => modeSwitch.CopySurvivalSnapshot() ?? LocalInventory;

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
        public void ResetForNewWorld(bool localPlayer = true)
        {
            if (IsActiveClientOnly())
                return;

            RestorePopulation(null);
            swings.Clear();
            BindProfile(Guid.NewGuid());
            ClearContainerViews();
            RestoreGroundItems(null);
            RestoreStationStates(null);
            var initialBag = CreatePlayerInventory();
            if (localPlayer && worldManager != null && worldManager.GameMode == WorldGameMode.Survival)
                GrantStarterKit(ResolveWorldOrNull(), initialBag, "local_player");
            RestoreLocalInventory(initialBag, selectedHotbarSlot: 0);
            RestoreSharedCrateInventory(null);
            RestorePersistedRemoteInventories(null);
        }

        public static bool GrantStarterKit(VoxelWorld world, Inventory bag, string identity)
        {
            if (world == null || bag == null || string.IsNullOrEmpty(identity) ||
                world.StarterRecipients.Count >= VoxelWorld.MaxStarterRecipients ||
                world.HasStarterRecipient(identity)) return false;
            int first = -1;
            for (int slot = 0; slot < bag.HotbarSlotCount; slot++)
            {
                if (!bag.GetSlot(slot).IsEmpty) continue;
                if (first < 0) { first = slot; continue; }
                world.AddStarterRecipient(identity);
                bag.SetSlot(first, ItemRegistry.Default.CreateItemStack(ItemId.ReedwoodSpade));
                bag.SetSlot(slot, new ItemStack(ItemId.Glowwick, 1));
                return true;
            }
            return false;
        }

        // Moving the two stacks around still leaves the kit exactly as it was granted.
        public static bool IsUntouchedStarterKit(Inventory bag)
        {
            ItemStack spade = ItemRegistry.Default.CreateItemStack(ItemId.ReedwoodSpade);
            var wick = new ItemStack(ItemId.Glowwick, 1);
            bool hasSpade = false, hasWick = false;
            for (int slot = 0; slot < bag.SlotCount; slot++)
            {
                ItemStack stack = bag.GetSlot(slot);
                if (stack.IsEmpty) continue;
                if (!hasSpade && stack.Equals(spade)) hasSpade = true;
                else if (!hasWick && stack.Equals(wick)) hasWick = true;
                else return false;
            }
            return hasSpade && hasWick;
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
            if (!LocalInventory.HasHandSelection)
                LocalInventory.Equip(focusLeft, Mathf.Clamp(selectedHotbarSlot, 0, LocalInventory.HotbarSlotCount - 1));
            RefreshHandSelection();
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
                int slot = HandSlot(focusLeft);
                return slot >= 0 && slot < inv.HotbarSlotCount
                    ? inv.GetSlot(slot)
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
            if (chunkAuthoritySync != null) chunkAuthoritySync.BindPlayerOccupancy(this);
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
            ReleaseProfile();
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
            modeSwitch.AcceptRemoteMode(PlayerModeState.Survival);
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
            if (subscribedStationClock != null && subscribedStationClock.TimeScale == 0 &&
                Time.unscaledTime >= nextFrozenLampCheck && worldManager.GameMode == WorldGameMode.Creative)
            {
                nextFrozenLampCheck = Time.unscaledTime + .25f;
                TickHeldLanterns(1);
            }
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

            foreach (var pending in pendingCommandRequests)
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
                        out var expired))
                    RetainExpiredCommandRequest(requestId, expired.kind, expired.position);

                pendingCommandRequests.Remove(requestId);
                CommandRetired?.Invoke(requestId);
                if (expired.kind == SurvivalCommandKind.CollectItem) ExpireCollection(requestId);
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
            => TrySubmitHarvest(position, EquippedItem, out requestSentToHost, FocusedSlot);

        public SurvivalCommandResult TrySubmitPlace(BlockPosition position, out bool requestSentToHost)
            => TrySubmitPlace(position, out requestSentToHost, FocusedSlot);

        public SurvivalCommandResult TrySubmitPlace(
            BlockPosition position,
            out bool requestSentToHost,
            int equippedSlotIndex = -1,
            int placementState = 0)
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
                if (!SendPlaceCommandRequest(requestId, position, equippedSlotIndex, ResolveLocalCrouchActive(), placementState))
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
                    requesterCrouching: ResolveLocalCrouchActive(), placementState),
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

        SurvivalCommandResult SubmitPath(UseContext context, int slot, out bool sent)
        {
            const SurvivalCommandKind kind = SurvivalCommandKind.SurfacePath;
            var position = context.Target;
            int id = context.Block.Value.Value, state = context.GroundState;
            sent = false;
            if (!IsActiveClientOnly())
                return CompleteLocalCommand(ProcessPath(ResolveLocalClientId(), 0, position, slot,
                    context.Held, id, state, false), position);
            if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                return LastCommandResult = SurvivalCommandResult.Reject(kind, SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
            uint request = AllocateCommandRequestId();
            sent = SendCommandRequest(kind, request, (ref FastBufferWriter writer) =>
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, position);
                writer.WriteValueSafe(id);
                writer.WriteValueSafe(state);
                WriteLocalSlot(ref writer, slot);
            }, position);
            if (!sent) return RejectPendingCommandLimit(kind, request);
            return LastCommandResult = SurvivalCommandResult.RequestSent(kind, request);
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
                toolSlotIndex = FocusedSlot;
            if (toolSlotIndex < 0)
                return CompleteLocalCommand(SurvivalCommandResult.Reject(
                    SurvivalCommandKind.RepairTool, SurvivalCommandFailureReason.RepairRejected, 0));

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
            => TryPreviewMining(position, EquippedItem, out preview);

        public bool CanSwingAt(BlockPosition position, bool left)
        {
            return TryGetSwingEquipment(LocalInventory, HandSlot(left), out var equipment) &&
                TryPreviewMining(position, equipment, out _);
        }

        bool TryPreviewMining(BlockPosition position, ItemStack item, out BlockHarvestResult preview)
        {
            VoxelWorld world = ResolveWorldOrNull();
            if (world == null)
            {
                preview = default;
                return false;
            }

            // A full bag changes where the reward lands, never the time needed to mine.
            preview = ResolveHarvestService().TryPreviewHarvest(
                world, LocalInventory, position, item, allowGroundDrops: true);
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
                slotIndex = FocusedSlot;

            if (!Capabilities.CanConsume)
                return CompleteLocalCommand(SurvivalCommandResult.Reject(
                    SurvivalCommandKind.UseConsumable, SurvivalCommandFailureReason.GameModeRejected, 0));
            if (slotIndex < 0 || slotIndex >= LocalInventory.SlotCount)
                return CompleteLocalCommand(SurvivalCommandResult.Reject(
                    SurvivalCommandKind.UseConsumable, SurvivalCommandFailureReason.NotConsumable, 0));

            // Only the consuming peer simulates its vitals. Never judge a remote
            // player's need using the host's health, hunger, thirst or stamina.
            if (localConsumableCheck != null)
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
            ulong revision = hostSharedRevision;
            sent = SendCommandRequest(kind, requestId, (ref FastBufferWriter writer) =>
            {
                writer.WriteValueSafe(revision);
                SurvivalSyncWireCodec.WriteExpectedSlot(ref writer, slot, expected);
            });
            return sent ? LastCommandResult = SurvivalCommandResult.RequestSent(kind, requestId)
                : RejectPendingCommandLimit(kind, requestId);
        }

        bool TryRejectPlacementOverlappingPlayer(
            ulong clientId,
            uint requestId,
            BlockPosition targetPosition,
            bool requesterCrouching,
            bool sendResponse,
            out SurvivalCommandResult result, BlockId block = default, int state = 0)
        {
            result = default;

            // Residents and creatures block placement as players do. Without this the
            // simulation removes a swimmer or flier inside the new block, or relocates a resident.
            if (!IsBlockOccupiedByPlayer(targetPosition, clientId, requesterCrouching, null, block, state) &&
                population?.ActorOccupies(targetPosition) != true)
                return false;

            result = SurvivalCommandResult.Reject(
                SurvivalCommandKind.PlaceBlock,
                SurvivalCommandFailureReason.PlacementRejected,
                requestId);
            SendCommandFailure(clientId, result, sendResponse);
            return true;
        }

        internal bool AnyPlayerOccupies(BlockPosition position, BlockId block = default, int state = 0) =>
            IsBlockOccupiedByPlayer(position, ResolveLocalClientId(), ResolveLocalCrouchActive(), null, block, state);

        // Spawned player objects are present on guests too. Use the accepted
        // remote pose, not interpolation, throughout preview and release.
        public bool IntersectsOtherPlayer(in PlayerCapsule destination)
        {
            var manager = ResolveNetworkManagerOrNull();
            if (manager == null || !manager.IsListening || manager.SpawnManager == null) return false;
            foreach (var player in manager.SpawnManager.SpawnedObjectsList)
            {
                if (player == null || !player.IsPlayerObject || player.IsLocalPlayer ||
                    !player.TryGetComponent<BlockiverseNetworkAvatarRig>(out var rig)) continue;
                bool crouching = TryResolveKnownClientCrouch(player.OwnerClientId, out bool state) && state;
                if (rig.RemoteCapsule(crouching) is { } other && destination.Intersects(other)) return true;
            }
            return false;
        }

        bool IsBlockOccupiedByPlayer(BlockPosition targetPosition, ulong fallbackClientId, bool fallbackCrouching,
            ulong? exceptPlayer = null, BlockId block = default, int state = 0)
        {
            foreach (var pair in seatExits)
                if (pair.Key != exceptPlayer && pair.Value.Occupies(targetPosition)) return true;
            NetworkManager manager = ResolveNetworkManagerOrNull();
            ulong localId = ResolveLocalClientId();
            if (manager == null || !manager.IsListening || !manager.IsServer)
                return LocalOccupies();

            foreach (ulong clientId in manager.ConnectedClientsIds)
            {
                if (clientId == exceptPlayer) continue;
                if (clientId == localId)
                {
                    if (LocalOccupies()) return true;
                    continue;
                }

                if (!manager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) ||
                    client.PlayerObject == null || !client.PlayerObject.TryGetComponent(out BlockiverseNetworkAvatarRig rig))
                    continue;
                bool crouching = clientId == fallbackClientId ? fallbackCrouching :
                    TryResolveKnownClientCrouch(clientId, out bool knownCrouching) && knownCrouching;
                if (rig.RemoteCapsule(crouching)?.Intersects(targetPosition, block, state) == true) return true;
            }

            return false;

            bool LocalOccupies() =>
                localId != exceptPlayer && TryResolveClientWorldPosition(localId, out Vector3 head) &&
                BlockiverseNetworkAvatarRig.LocalCapsule(head, localBody, ResolveLocalCrouchActive())
                    .Intersects(targetPosition, block, state);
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

            if (CanShareInventoryWith(senderClientId) && Request.TryRead(ref reader, out Request command))
                ExecuteRequest(senderClientId, command);
        }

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
            // LateUpdate may publish the avatar after this command. Capture both hands
            // before notifying submission listeners so a later choice cannot leak in.
            bool carriesSelection = CarriesHandSelection(commandKind);
            var selection = carriesSelection
                ? new HandSelection(EquipmentRevision, SelectionGeneration, HandSlot(true), HandSlot(false))
                : default;
            // Intermediate swings receive only progress. The final strike resolves as a harvest.
            var reply = commandKind == SurvivalCommandKind.MiningSwing ? SurvivalCommandKind.HarvestResource : commandKind;
            pendingCommandRequests[requestId] = (reply, position, clientCommandElapsedSeconds);
            CommandSubmitted?.Invoke(requestId, reply);
            LastSentCommandRequestId = requestId;
            var writer = new FastBufferWriter(CommandRequestMessageBytes, Allocator.Temp);

            try
            {
                writer.WriteValueSafe(requestId);
                writer.WriteValueSafe((int)commandKind);
                writePayload(ref writer);
                if (carriesSelection) selection.Write(ref writer);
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

        bool SendPlaceCommandRequest(uint requestId, BlockPosition position, int slotIndex, bool requesterCrouching,
            int placementState) =>
            SendCommandRequest(SurvivalCommandKind.PlaceBlock, requestId, (ref FastBufferWriter writer) =>
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, position);
                writer.WriteValueSafe(slotIndex);
                writer.WriteValueSafe(requesterCrouching);
                writer.WriteValueSafe(placementState);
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

            if (result.Accepted && pendingSwingGroups.TryGetValue(result.RequestId, out uint swingGroup))
                SwingCompleted?.Invoke(pending.position, swingGroup);
            ClearPendingSwing(result.RequestId, pending.position);
            LastCommandResult = result;
            if (result.IsDuplicate)
            {
                CommandRetired?.Invoke(result.RequestId);
                if (result.CommandKind == SurvivalCommandKind.CollectItem)
                    ExpireCollection(result.RequestId);
                return;
            }

            if (result.Accepted && result.CommandKind == SurvivalCommandKind.UseConsumable)
                ConsumableConsumed?.Invoke(result.Item);
            RaiseCommandFeedback(result, pending.position);
        }

        void HandleInventorySnapshotMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsMessageFromHost(senderClientId))
                return;
            ApplyPlayerInventorySnapshot(reader);
        }

        void ApplyPlayerInventorySnapshot(FastBufferReader reader)
        {
            if (!reader.TryBeginRead(16)) return;
            reader.ReadValueSafe(out ProfileId key);
            Guid scope = key.Value;
            if (scope == Guid.Empty || HasHostInventorySnapshotForSession && scope != profileScope ||
                !HandSelection.TryRead(ref reader, out var selection)) return;
            ulong revision = selection.Revision, acknowledged = selection.Generation;
            int left = selection.Left, right = selection.Right;
            bool legacy = left == -2 && right == -2;
            if (!legacy && !selection.ValidSlots(LocalInventory.HotbarSlotCount)) return;
            if (acknowledged > SelectionGeneration || acknowledged < acknowledgedSelection ||
                (HasHostInventorySnapshotForSession && revision < hostInventoryRevision)) return;
            if (!SurvivalSyncWireCodec.ApplyInventorySnapshot(LocalInventory, ref reader)) return;
            hostInventoryRevision = revision;
            acknowledgedSelection = acknowledged;
            // A swap can remap either equipped stack. Apply the pair with the new
            // slots before publishing the inventory or sending another hand intent.
            if (!legacy)
            {
                LocalInventory.RestoreHands(left, right);
                bool keptLeft = pendingLeft.Apply(LocalInventory, true, acknowledged);
                bool keptRight = pendingRight.Apply(LocalInventory, false, acknowledged);
                if (keptLeft != keptRight && pendingLeft.SharesGeneration(pendingRight))
                {
                    // A replacement stack invalidates the whole pending pair.
                    // Never publish a mixture of the snapshot and half a preview.
                    LocalInventory.RestoreHands(left, right);
                    keptLeft = keptRight = false;
                }
                if (!keptLeft) pendingLeft = default;
                if (!keptRight) pendingRight = default;
                RefreshHandSelection();
            }
            else if (!HasHostInventorySnapshotForSession && guestDestination != null)
            {
                if (reconnectPair)
                {
                    LocalInventory.RestoreHands(reconnectLeft, reconnectRight);
                    RefreshHandSelection();
                }
                else SelectedHotbarSlotIndex = reconnectSlot;
            }
            if (!HasHostInventorySnapshotForSession) BindProfile(scope, guest: true);
            HasHostInventorySnapshotForSession = true;
            ReceivedInventorySnapshotCount++;
            LocalInventoryChanged?.Invoke();
        }

        void HandleSharedCrateSnapshotMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsMessageFromHost(senderClientId))
                return;

            if (!reader.TryBeginRead(sizeof(ulong))) return;
            reader.ReadValueSafe(out ulong revision);
            if (revision < hostSharedRevision ||
                !SurvivalSyncWireCodec.ApplyInventorySnapshot(SharedCrateInventory, ref reader))
                return;
            hostSharedRevision = revision;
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

        internal void SendInventorySnapshot(ulong clientId)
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
                var bag = GetInventory(clientId);
                acceptedSelections.TryGetValue(clientId, out ulong acknowledged);
                writer.WriteValueSafe(new ProfileId { Value = profileScope });
                // -2 denotes a legacy player, -1 denotes an explicitly empty hand.
                new HandSelection(bag.Revision, acknowledged, bag.HasHandSelection ? bag.LeftSlot : -2,
                    bag.HasHandSelection ? bag.RightSlot : -2).Write(ref writer);
                SurvivalSyncWireCodec.WriteInventorySnapshot(ref writer, bag);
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
                writer.WriteValueSafe(SharedCrateInventory.Revision);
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
                    out var tracked))
            {
                // We stopped waiting, but the host answered anyway. The reply is authoritative and
                // its effects have already been applied, so completing it here is what keeps the
                // player's feedback and stamina in step with the world.
                if (!expiredCommandRequests.TryGetValue(
                        requestId,
                        out var late) || late.kind != expectedKind)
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
            ResetCollection();
            pendingSwingGroups.Clear();
            foreach (uint id in pendingCommandRequests.Keys)
                CommandRetired?.Invoke(id);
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
            modeSwitch.AcceptRemoteMode(PlayerModeState.Survival);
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
            acceptedSelections.Clear();
            SelectionGeneration = acknowledgedSelection = hostInventoryRevision = 0;
            hostSharedRevision = hostContainerRevision = 0;
            pendingLeft = pendingRight = default;
            sentHello = false;
            HasHostInventorySnapshotForSession = false;
        }

        void ClearSessionState()
        {
            localCreativeLight = null;
            modeSwitch.SwitchToSurvival(LocalInventory);
            ReleaseProfile();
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
            {
                reconnectSlot = SelectedHotbarSlotIndex;
                reconnectPair = LocalInventory.HasHandSelection;
                reconnectLeft = LocalInventory.LeftSlot;
                reconnectRight = LocalInventory.RightSlot;
            }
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
            acceptedSelections.Remove(clientId);
            ForgetPopulationClient(clientId);
            containerObservers.Remove(clientId);
            stationObservers.Remove(clientId);
            recipeObservers.Remove(clientId);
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
                if (worldManager != null && worldManager.GameMode == WorldGameMode.Survival)
                {
                    string recipient = survivalAuthGate != null && survivalAuthGate.RequiresStarterEnrollment
                        ? survivalAuthGate.StarterPrincipal(senderClientId, guid) : identityKey;
                    GrantStarterKit(ResolveWorldOrNull(), GetInventory(senderClientId), recipient);
                }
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

    }
}
