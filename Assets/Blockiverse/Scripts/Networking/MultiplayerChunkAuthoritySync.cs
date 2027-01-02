using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Blockiverse.Core;
using Blockiverse.Persistence;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using Unity.Collections;
using Unity.Netcode;
using Unity.Profiling;
using UnityEngine;
using ProfilerMarker = Unity.Profiling.ProfilerMarker;

namespace Blockiverse.Networking
{
    public enum BlockMutationSubmissionKind
    {
        CreativeDirect,
        SurvivalCommand,
        WorldSimulation,
    }

    public readonly struct ChunkAuthoritySyncDiagnostics
    {
        public ChunkAuthoritySyncDiagnostics(MultiplayerChunkAuthoritySync sync)
        {
            SentMutationRequestCount = sync.SentMutationRequestCount;
            ReceivedMutationRequestCount = sync.ReceivedMutationRequestCount;
            RateLimitedMutationRequestCount = sync.RateLimitedMutationRequestCount;
            BroadcastDeltaCount = sync.BroadcastDeltaCount;
            AppliedRemoteDeltaCount = sync.AppliedRemoteDeltaCount;
            AppliedChunkDeltaCount = sync.AppliedChunkDeltaCount;
            IgnoredOutOfOrderChunkDeltaCount = sync.IgnoredOutOfOrderChunkDeltaCount;
            SentLateJoinSnapshotCount = sync.SentLateJoinSnapshotCount;
            SentSnapshotBatchCount = sync.SentSnapshotBatchCount;
            AppliedSnapshotBatchCount = sync.AppliedSnapshotBatchCount;
            SentResyncRequestCount = sync.SentResyncRequestCount;
            ServedResyncRequestCount = sync.ServedResyncRequestCount;
            TimedOutMutationRequestCount = sync.TimedOutMutationRequestCount;
            RefusedPendingLimitMutationCount = sync.RefusedPendingLimitMutationCount;
            OutOfReachRejectedMutationCount = sync.OutOfReachRejectedMutationCount;
            SentEnvironmentSnapshotCount = sync.SentEnvironmentSnapshotCount;
            AppliedEnvironmentSnapshotCount = sync.AppliedEnvironmentSnapshotCount;
            AppliedGenerationSnapshotCount = sync.AppliedGenerationSnapshotCount;
            AppliedSnapshotBlockCount = sync.AppliedSnapshotBlockCount;
            ReceivedMutationRejectionCount = sync.ReceivedMutationRejectionCount;
            ConflictRejectedMutationCount = sync.ConflictRejectedMutationCount;
            AcceptedMutationResponseCount = sync.AcceptedMutationResponseCount;
            PendingMutationRequestCount = sync.PendingMutationRequestCount;
            LastSentMutationRequestId = sync.LastSentMutationRequestId;
            LastReceivedMutationRequestId = sync.LastReceivedMutationRequestId;
            LastCompletedMutationRequestId = sync.LastCompletedMutationRequestId;
            LastBroadcastChunkDeltaSequence = sync.LastBroadcastChunkDeltaSequence;
            LastAppliedChunkDeltaSequence = sync.LastAppliedChunkDeltaSequence;
        }

        public int SentMutationRequestCount { get; }
        public int ReceivedMutationRequestCount { get; }
        public int RateLimitedMutationRequestCount { get; }
        public int BroadcastDeltaCount { get; }
        public int AppliedRemoteDeltaCount { get; }
        public int AppliedChunkDeltaCount { get; }
        public int IgnoredOutOfOrderChunkDeltaCount { get; }
        public int SentLateJoinSnapshotCount { get; }
        public int SentSnapshotBatchCount { get; }
        public int AppliedSnapshotBatchCount { get; }
        public int SentResyncRequestCount { get; }
        public int ServedResyncRequestCount { get; }
        public int TimedOutMutationRequestCount { get; }
        public int RefusedPendingLimitMutationCount { get; }
        public int OutOfReachRejectedMutationCount { get; }
        public int SentEnvironmentSnapshotCount { get; }
        public int AppliedEnvironmentSnapshotCount { get; }
        public int AppliedGenerationSnapshotCount { get; }
        public int AppliedSnapshotBlockCount { get; }
        public int ReceivedMutationRejectionCount { get; }
        public int ConflictRejectedMutationCount { get; }
        public int AcceptedMutationResponseCount { get; }
        public int PendingMutationRequestCount { get; }
        public uint LastSentMutationRequestId { get; }
        public uint LastReceivedMutationRequestId { get; }
        public uint LastCompletedMutationRequestId { get; }
        public uint LastBroadcastChunkDeltaSequence { get; }
        public uint LastAppliedChunkDeltaSequence { get; }
    }

    [DisallowMultipleComponent]
    public sealed class MultiplayerChunkAuthoritySync : MonoBehaviour
    {
        const string MutationRequestMessage = "Blockiverse.ChunkAuthority.MutationRequest";
        const string MutationDeltaMessage = "Blockiverse.ChunkAuthority.MutationDelta";
        const string ChunkSnapshotMessage = "Blockiverse.ChunkAuthority.ChunkSnapshot";
        const string ChunkSnapshotBatchMessage = "Blockiverse.ChunkAuthority.ChunkSnapshotBatch";
        const string MutationResultMessage = "Blockiverse.ChunkAuthority.MutationResult";
        const string EnvironmentSnapshotMessage = "Blockiverse.ChunkAuthority.EnvironmentSnapshot";
        const string ResyncRequestMessage = "Blockiverse.ChunkAuthority.ResyncRequest";
        const int MutationRequestMessageBytes = 128;
        const int MutationDeltaMessageBytes = 160;
        const int MutationResultMessageBytes = 128;
        const int ResyncRequestMessageBytes = 16;
        public const int WorldSnapshotHeaderBytes = 17 * sizeof(int) + EnvironmentSnapshotBytes;
        public const int EnvironmentSnapshotBytes = 28 + 2 * sizeof(int) + sizeof(double);
        public const float EnvironmentResyncIntervalSeconds = 5.0f;
        const int SnapshotHeaderBytes = WorldSnapshotHeaderBytes;
        // The wire format is 3 ints of position plus 1 int of block id.
        // 12 (position) + 4 (block id) + 4 (block state, schema v1).
        //
        // The state is carried per block rather than as a separate sparse list because the batches
        // are ordered against the header by ReliableFragmentedSequenced, and a second message type
        // would need its own ordering guarantee against the completion routine. The cost is 25% on
        // a one-time late-join transfer whose size is already warned about above
        // LateJoinSnapshotWarningBlockCount.
        public const int SnapshotBlockBytes = 20;
        // snapshotId + batchIndex + batchCount + recordCount. Block batches precede simulation batches.
        public const int SnapshotBatchHeaderBytes = 16;

        /// <summary>
        /// Blocks per late-join batch. Unity Transport sizes its fragmentation stage to
        /// <c>MaxPayloadSize</c>, so one giant snapshot message is silently undeliverable once a
        /// played world accumulates edits — fluid flow, crop growth and snow settle all count as
        /// changed blocks. Batching keeps every message far below that ceiling regardless of how
        /// much the world has changed. 200 blocks or 125 growth markers ≈ 4 KB of payload.
        /// </summary>
        public const int SnapshotBatchMaxBlocks = 200;

        /// <summary>Changed-block count above which the host warns that late join is getting expensive (ruleset §14).</summary>
        public const int LateJoinSnapshotWarningBlockCount = 10_000;

        /// <summary>
        /// Batches queued per frame while streaming a late-join snapshot. The transport's send
        /// queue is bounded (`MaxPacketQueueSize`, 256 by default here) and each ~4 KB batch
        /// fragments into several packets, so a synchronous burst over a large world overflows
        /// the queue and *drops* batches. A dropped batch is invisible to the sender: the client
        /// simply never reaches `batchCount`, stalls, resyncs, and receives the same oversized
        /// burst again — an infinite loop rather than an error. Pacing keeps each frame's burst
        /// far below the queue and lets the transport drain between frames.
        /// </summary>
        public const int SnapshotBatchesPerFrame = 8;

        const int HostMutationRateLimitMaxRequests = 30;
        const double HostMutationRateLimitWindowSeconds = 1.0d;
        // A resync re-sends the whole world, so it is budgeted far more tightly than edits.
        const int HostResyncRateLimitMaxRequests = 2;
        const double HostResyncRateLimitWindowSeconds = 10.0d;

        /// <summary>Maximum unanswered client mutation requests before new edits are refused locally (ruleset §14).</summary>
        public const int MaxPendingMutationRequests = 64;

        /// <summary>How long a pending request may go unanswered before the client gives up on it (ruleset §7.5).</summary>
        public const float PendingMutationRequestTimeoutSeconds = 1.5f;

        /// <summary>How long a sequence gap may persist before the client asks the host to resync.</summary>
        public const float ChunkDeltaGapTimeoutSeconds = 1.5f;

        /// <summary>Minimum spacing between client-initiated resync requests.</summary>
        public const float ResyncRequestCooldownSeconds = 5.0f;

        /// <summary>
        /// How long a snapshot may sit waiting for the rest of its batches before the client gives
        /// up and asks for a fresh one. Reliable delivery makes a lost batch unlikely, but a
        /// malformed or rejected batch would otherwise leave the client waiting forever with no
        /// world and no way to ask again.
        /// </summary>
        public const float SnapshotBatchStallTimeoutSeconds = 20.0f;

        /// <summary>Buffered out-of-order deltas retained before the client gives up and resyncs.</summary>
        public const int MaxBufferedChunkDeltas = 256;

        /// <summary>
        /// Deltas kept while the joining client still builds its world. They are in order and will be
        /// applied when it is ready. A resync here would only start the same slow work again.
        /// </summary>
        public const int MaxJoiningChunkDeltas = 8192;

        static readonly ProfilerMarker TrySubmitMutationMarker = new("Blockiverse.ChunkAuthority.TrySubmitMutation");
        static readonly ProfilerMarker HandleMutationRequestMarker = new("Blockiverse.ChunkAuthority.HandleMutationRequest");
        static readonly ProfilerMarker HandleMutationDeltaMarker = new("Blockiverse.ChunkAuthority.HandleMutationDelta");
        static readonly ProfilerMarker HandleSnapshotMarker = new("Blockiverse.ChunkAuthority.HandleSnapshot");
        static readonly ProfilerMarker GenerateSnapshotWorldMarker = new("Blockiverse.ChunkAuthority.GenerateSnapshotWorld");
        static readonly ProfilerMarker FinalizeSnapshotMarker = new("Blockiverse.ChunkAuthority.FinalizeSnapshot");
        static readonly ProfilerMarker SendMutationRequestMarker = new("Blockiverse.ChunkAuthority.SendMutationRequest");
        static readonly ProfilerMarker BroadcastDeltaMarker = new("Blockiverse.ChunkAuthority.BroadcastDelta");
        static readonly ProfilerMarker SendLateJoinSnapshotMarker = new("Blockiverse.ChunkAuthority.SendLateJoinSnapshot");
        static readonly ProfilerMarker SendEnvironmentSnapshotMarker = new("Blockiverse.ChunkAuthority.SendEnvironmentSnapshot");
        static readonly ProfilerMarker BroadcastEnvironmentSnapshotMarker = new("Blockiverse.ChunkAuthority.BroadcastEnvironmentSnapshot");
        static readonly ProfilerMarker TryApplyChunkDeltaMarker = new("Blockiverse.ChunkAuthority.TryApplyChunkDelta");
        static readonly ProfilerMarker ApplyBufferedChunkDeltasMarker = new("Blockiverse.ChunkAuthority.ApplyBufferedChunkDeltas");

        // Weather state, age and RNG, effective tick, normalized phase and scale (zero freezes).
        const int EnvironmentSnapshotMessageBytes = EnvironmentSnapshotBytes;

        [SerializeField] BlockiverseNetworkSession session;
        [SerializeField] MonoBehaviour worldManagerObject;
        MultiplayerWorldReference worldReference;
        IMultiplayerWorldContext worldManager => worldReference.Resolve(worldManagerObject);

        readonly Dictionary<uint, PendingMutationRequest> pendingMutationRequests = new();
        readonly List<uint> expiredMutationRequestScratch = new();
        readonly PerClientRequestRateLimiter hostMutationRateLimiter =
            new(HostMutationRateLimitMaxRequests, HostMutationRateLimitWindowSeconds);
        readonly PerClientRequestRateLimiter hostResyncRateLimiter =
            new(HostResyncRateLimitMaxRequests, HostResyncRateLimitWindowSeconds);
        readonly List<PendingChunkDeltaMessage> bufferedChunkDeltas = new();
        // Reliable edits following a snapshot can arrive while its world is still generating.
        // This ordered run has no sequence gap. Bound it to one host log of live changes.
        readonly List<PendingChunkDeltaMessage> snapshotEdits = new();
        // Reused by SendToRemoteClients so each broadcast avoids a per-delta list allocation.
        readonly List<ulong> remoteClientIdsScratch = new();
        readonly ChunkDeltaLog chunkDeltaLog = new();
        // In-flight paced snapshot sends, keyed by receiving client so a resync supersedes the
        // stream it replaces instead of interleaving two snapshots on the same connection.
        readonly Dictionary<ulong, Coroutine> snapshotSendRoutines = new();
        NetworkManager subscribedNetworkManager;
        BlockMutationAuthority mutationAuthority;
        // Only host-observed fixture removals grant permission to restore provenance.
        // Keep the exact inverses, separately for each authenticated sender.
        readonly Dictionary<ulong, List<BlockMutationRequest>> fixtureRestores = new();
        MultiplayerSurvivalSync playerOccupancy;
        uint nextMutationRequestId = 1;
        uint nextSnapshotId = 1;
        bool messagesRegistered;
        bool hasHostGenerationSnapshotForSession;
        float environmentResyncTimer;
        uint sentControlRevision;
        float chunkDeltaGapTimer;
        float resyncRequestCooldownTimer;
        bool needsSimulationResync;
        float clientRecoveryElapsedSeconds;
        Func<double> hostMutationTimeProvider;

        public ChunkAuthorityBoundary CurrentBoundary { get; private set; } = ChunkAuthorityBoundary.ForHost();
        public BlockMutationAuthority MutationAuthority => ResolveMutationAuthority();
        public BlockMutationResult LastMutationResult { get; private set; }
        // Fired only after a matching request completes, including rejection or timeout.
        public event Action<uint, bool, BlockChange> LocalMutationCompleted;
        public event Action LocalMutationsReset;
        public bool IsClientRequestMode => IsActiveClientOnly() && CurrentBoundary.MustRequestMutations;
        public ChunkAuthoritySyncDiagnostics Diagnostics => new(this);
        // Receiving the world and admitting the player do not require distant
        // terrain to be visible. The menu waits for it before releasing input.
        public bool InitialViewPending => worldManager != null && worldManager.Renderer is { InitialViewReady: false };
        internal int SentMutationRequestCount { get; private set; }
        internal int ReceivedMutationRequestCount { get; private set; }
        internal int RateLimitedMutationRequestCount { get; private set; }
        internal int BroadcastDeltaCount { get; private set; }
        internal int AppliedRemoteDeltaCount { get; private set; }
        internal int AppliedChunkDeltaCount { get; private set; }
        internal int IgnoredOutOfOrderChunkDeltaCount { get; private set; }
        internal int SentLateJoinSnapshotCount { get; private set; }
        internal int SentSnapshotBatchCount { get; private set; }
        internal int AppliedSnapshotBatchCount { get; private set; }
        internal int SentResyncRequestCount { get; private set; }
        internal int ServedResyncRequestCount { get; private set; }
        internal int TimedOutMutationRequestCount { get; private set; }
        internal int RefusedPendingLimitMutationCount { get; private set; }
        internal int OutOfReachRejectedMutationCount { get; private set; }
        internal int SentEnvironmentSnapshotCount { get; private set; }
        internal int AppliedEnvironmentSnapshotCount { get; private set; }
        internal int AppliedGenerationSnapshotCount { get; private set; }
        internal int AppliedSnapshotBlockCount { get; private set; }
        internal int ReceivedMutationRejectionCount { get; private set; }
        internal int ConflictRejectedMutationCount { get; private set; }
        internal int AcceptedMutationResponseCount { get; private set; }
        internal int PendingMutationRequestCount => pendingMutationRequests.Count;
        internal uint LastSentMutationRequestId { get; private set; }
        internal uint LastReceivedMutationRequestId { get; private set; }
        internal uint LastCompletedMutationRequestId { get; private set; }
        internal uint LastBroadcastChunkDeltaSequence { get; private set; }
        internal uint LastAppliedChunkDeltaSequence { get; private set; }
        public IReadOnlyList<ChunkDelta> RecordedChunkDeltas => chunkDeltaLog.Deltas;
        public bool HasHostGenerationSnapshotForSession => hasHostGenerationSnapshotForSession;
        double HostMutationTimeSeconds => hostMutationTimeProvider?.Invoke() ?? Time.unscaledTimeAsDouble;

        enum ChunkDeltaApplyState
        {
            Applied,
            IgnoredStale,
            WaitingForEarlierDelta
        }

        public readonly struct WorldSnapshotHeader
        {
            public WorldSnapshotHeader(
                CreativeWorldGenerationPreset generationPreset,
                int width,
                int height,
                int depth,
                int chunkSize,
                int seed,
                int groundHeight,
                BlockPosition spawnPosition,
                uint hostDeltaSequence,
                int changedBlockCount,
                uint snapshotId = 0,
                int batchCount = 0,
                WorldGameMode gameMode = WorldGameMode.Survival,
                int markerCount = 0,
                EnvironmentSnapshotState environment = default, WorldCreationOptions options = default)
            {
                Options = options;
                MarkerCount = markerCount;
                Environment = environment;
                GameMode = gameMode;
                GenerationPreset = generationPreset;
                Width = width;
                Height = height;
                Depth = depth;
                ChunkSize = chunkSize;
                Seed = seed;
                GroundHeight = groundHeight;
                SpawnPosition = spawnPosition;
                HostDeltaSequence = hostDeltaSequence;
                ChangedBlockCount = changedBlockCount;
                SnapshotId = snapshotId;
                BatchCount = batchCount;
            }

            public WorldGameMode GameMode { get; }
            public int MarkerCount { get; }
            public EnvironmentSnapshotState Environment { get; }
            public WorldCreationOptions Options { get; }
            public CreativeWorldGenerationPreset GenerationPreset { get; }
            public int Width { get; }
            public int Height { get; }
            public int Depth { get; }
            public int ChunkSize { get; }
            public int Seed { get; }
            public int GroundHeight { get; }
            public BlockPosition SpawnPosition { get; }
            public uint HostDeltaSequence { get; }
            public int ChangedBlockCount { get; }

            /// <summary>Identifies this snapshot so batches from a superseded one can be discarded.</summary>
            public uint SnapshotId { get; }

            /// <summary>How many <c>ChunkSnapshotBatch</c> messages follow this header.</summary>
            public int BatchCount { get; }
        }

        public readonly struct EnvironmentSnapshotState
        {
            public EnvironmentSnapshotState(
                WeatherState weatherState,
                int weatherTicks,
                uint weatherRngState,
                long worldTimeTicks,
                float normalizedPhase = WorldTimeClock.DefaultStartNormalizedTime,
                float timeScale = 1f,
                WorldCalendar calendar = WorldCalendar.Dawn, double fraction = 0,
                WorldDifficulty difficulty = WorldDifficulty.Normal)
            {
                Difficulty = difficulty;
                Calendar = new CalendarState
                {
                    Kind = calendar, Fraction = fraction, HasControls = true, Phase = normalizedPhase, Scale = timeScale
                };
                NormalizedPhase = normalizedPhase;
                TimeScale = timeScale;
                WeatherState = weatherState;
                WeatherTicks = weatherTicks;
                WeatherRngState = weatherRngState;
                WorldTimeTicks = worldTimeTicks;
            }

            public WeatherState WeatherState { get; }
            public int WeatherTicks { get; }
            public uint WeatherRngState { get; }
            public long WorldTimeTicks { get; }
            public float NormalizedPhase { get; }
            public float TimeScale { get; }
            public CalendarState Calendar { get; }
            public WorldDifficulty Difficulty { get; }
        }

        public void Configure(BlockiverseNetworkSession targetSession, IMultiplayerWorldContext targetWorldManager)
        {
            UnsubscribeNetworkCallbacks();
            if (!ReferenceEquals(session, targetSession) || !ReferenceEquals(worldManager, targetWorldManager))
            {
                fixtureRestores.Clear();
                ResetClientTransfer();
                StopAllSnapshotSends();
                ResetHostChunkDeltaLog();
                environmentResyncTimer = 0f;
            }
            session = targetSession;
            worldReference.Bind(ref worldManagerObject, targetWorldManager);
            if (worldManager != null)
                worldManager.ConfigureAuthoritySync(this);
            SubscribeNetworkCallbacks();
            RefreshAuthorityBoundary();
        }

        void Awake()
        {
            ResolveReferences();
        }

        void OnEnable()
        {
            ResolveReferences();
            SubscribeNetworkCallbacks();
            RefreshAuthorityBoundary();

            // Resume polling a snapshot that was still in flight when the component was disabled.
            if (pendingSnapshot != null && snapshotRoutine == null)
                snapshotRoutine = StartCoroutine(CompleteSnapshotWhenReady());
        }

        void OnDisable()
        {
            StopAllSnapshotSends();

            // Stop the snapshot poll explicitly and clear the handle: a stale non-null handle
            // would block StartSnapshotGeneration's null-check forever after a re-enable.
            if (snapshotRoutine != null)
            {
                StopCoroutine(snapshotRoutine);
                snapshotRoutine = null;
            }

            UnsubscribeNetworkCallbacks();
        }

        void OnDestroy()
        {
            ResetClientTransfer();
            UnsubscribeNetworkCallbacks();

            if (authGate != null && authGateSubscribed)
            {
                authGate.ClientAuthorized -= HandleClientAuthorized;
                authGateSubscribed = false;
            }
        }

        void Update()
        {
            TickEnvironmentResync(Time.unscaledDeltaTime);
            TickChunkDeltaRecovery(Time.unscaledDeltaTime);
        }

        public void TickEnvironmentResync(float deltaSeconds)
        {
            if (worldManager != null && worldManager.WorldTimeClock != null && worldManager.WorldTimeClock.Sleeping) return;
            RefreshAuthorityBoundary();
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null ||
                !networkManager.IsListening ||
                !networkManager.IsServer ||
                !CurrentBoundary.CanServeLateJoinSync ||
                // Count REMOTE peers, not entries. A host appears in its own ConnectedClientsIds,
                // a dedicated server does not, so `<= 1` silently means "never resync" for a
                // server with exactly one player -- weather and time then drift uncorrected.
                CountRemoteClients(networkManager) < 1)
            {
                environmentResyncTimer = 0.0f;
                return;
            }

            environmentResyncTimer += Mathf.Max(0.0f, deltaSeconds);
            uint revision = worldManager != null && worldManager.WorldTimeClock != null ? worldManager.WorldTimeClock.ControlRevision : 0;
            if (environmentResyncTimer < EnvironmentResyncIntervalSeconds && revision == sentControlRevision)
                return;

            environmentResyncTimer = 0.0f;
            sentControlRevision = revision;
            BroadcastEnvironmentSnapshot();
        }

        public BlockMutationResult TrySubmitMutation(
            BlockMutationRequest request,
            out SetBlockCommand appliedCommand,
            out bool requestSentToHost,
            BlockMutationSubmissionKind submissionKind = BlockMutationSubmissionKind.CreativeDirect)
        {
            using ProfilerMarker.AutoScope scope = TrySubmitMutationMarker.Auto();

            appliedCommand = null;
            requestSentToHost = false;
            RefreshAuthorityBoundary();

            if (worldManager == null)
                return RejectMissingWorld(request.Position);

            if (submissionKind == BlockMutationSubmissionKind.CreativeDirect &&
                !CreativePermissionPolicy.CanSubmitDirectCreativeMutation(worldManager.GameMode))
            {
                LastMutationResult = BlockMutationResult.Reject(
                    BlockMutationRejectionReason.GameModeForbidsDirectMutation,
                    ChunkCoordinate.FromBlockPosition(request.Position, ResolveMutationChunkSize()),
                    "Survival worlds accept block edits only through validated survival commands.");
                return LastMutationResult;
            }

            if (IsClientRequestMode)
            {
                if (!hasHostGenerationSnapshotForSession)
                {
                    int chunkSize = worldManager != null && worldManager.World != null
                        ? worldManager.World.ChunkSize
                        : 16;
                    LastMutationResult = BlockMutationResult.Reject(
                        BlockMutationRejectionReason.HostOnlyAuthorityOperation,
                        ChunkCoordinate.FromBlockPosition(request.Position, chunkSize),
                        "Client is waiting for the host-owned world generation snapshot before sending chunk mutations.");
                    return LastMutationResult;
                }

                // Ruleset §14: a client that keeps editing while the host is unreachable would
                // otherwise grow an unbounded pending set that no reply will ever drain.
                if (pendingMutationRequests.Count >= MaxPendingMutationRequests)
                {
                    RefusedPendingLimitMutationCount++;
                    LastMutationResult = BlockMutationResult.Reject(
                        BlockMutationRejectionReason.PendingRequestLimitReached,
                        ChunkCoordinate.FromBlockPosition(request.Position, ResolveMutationChunkSize()),
                        "Too many block edits are still awaiting host validation.");
                    return LastMutationResult;
                }

                uint requestId = AllocateMutationRequestId();
                SendMutationRequest(requestId, request);
                requestSentToHost = true;
                LastMutationResult = BlockMutationResult.RequestSent(
                    ChunkCoordinate.FromBlockPosition(request.Position, ResolveWorld().ChunkSize),
                    requestId);
                return LastMutationResult;
            }

            BlockMutationResult result;
            committingPlayerEdit = true;
            try
            {
                result = submissionKind == BlockMutationSubmissionKind.CreativeDirect
                    ? CommitCreative(request, out appliedCommand)
                    : ResolveMutationAuthority().TryCommit(request, out appliedCommand);
                LastMutationResult = result;

                if (result.Accepted)
                    BroadcastDelta(result.Change);
            }
            finally
            {
                committingPlayerEdit = false;
                FlushFrontierFalls();
            }

            return result;
        }

        public BlockMutationResult TrySubmitMutation(
            BlockPosition position,
            BlockId newBlock,
            out SetBlockCommand appliedCommand,
            out bool requestSentToHost,
            BlockMutationSubmissionKind submissionKind = BlockMutationSubmissionKind.CreativeDirect)
        {
            RefreshAuthorityBoundary();
            if (worldManager == null)
            {
                appliedCommand = null;
                requestSentToHost = false;
                return RejectMissingWorld(position);
            }

            VoxelWorld world = ResolveWorld();
            var request = world.Contains(position)
                ? new BlockMutationRequest(CurrentBoundary.LocalClientId, position, newBlock, world.GetBlock(position))
                : new BlockMutationRequest(CurrentBoundary.LocalClientId, position, newBlock);
            return TrySubmitMutation(request, out appliedCommand, out requestSentToHost, submissionKind);
        }

        // Never resolve or create a default world for a delayed environment tick. Only a
        // live, matching world on the authority may accept a simulation mutation.
        BlockMutationResult RejectMissingWorld(BlockPosition position)
        {
            LastMutationResult = BlockMutationResult.Reject(
                BlockMutationRejectionReason.WorldInputBlocked,
                ChunkCoordinate.FromBlockPosition(position, ResolveMutationChunkSize()),
                "The session world is unavailable.");
            return LastMutationResult;
        }

        public bool CanSimulateWorld(VoxelWorld world) =>
            world != null && worldManager != null && ReferenceEquals(worldManager.World, world) &&
            CurrentBoundary.CanCommitMutations && !IsActiveClientOnly();

        public bool CanSaveMultiplayerWorld()
        {
            RefreshAuthorityBoundary();
            return CurrentBoundary.CanSaveMultiplayerWorld;
        }

        void HandleServerStarted()
        {
            RefreshAuthorityBoundary();
            hostMutationRateLimiter.Clear();
            hostResyncRateLimiter.Clear();
            ResetHostChunkDeltaLog();
            RegisterMessageHandlers();
        }

        void HandleClientStarted()
        {
            RefreshAuthorityBoundary();

            if (CurrentBoundary.MustRequestMutations)
                ResetClientTransfer();

            RegisterMessageHandlers();
        }

        void HandleClientConnected(ulong clientId)
        {
            RefreshAuthorityBoundary();
            RegisterMessageHandlers();

            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null ||
                !networkManager.IsServer ||
                clientId == networkManager.LocalClientId ||
                !CurrentBoundary.CanServeLateJoinSync)
            {
                return;
            }

            // On a secret-protected server the world snapshot is withheld until the client passes
            // the join-secret challenge -- otherwise an unauthenticated connection receives the
            // entire world before being disconnected, and the secret protects nothing that
            // matters. The gate raises ClientAuthorized (subscribed below) once the challenge
            // completes, and disconnects the client itself on failure or timeout.
            BlockiverseServerAuthGate gate = ResolveAuthGateOrNull();
            if (gate != null && !gate.IsClientAuthorized(clientId))
                return;

            SendLateJoinSnapshot(clientId);
        }

        BlockiverseServerAuthGate authGate;
        bool authGateSubscribed;

        /// <summary>Server-side only: a client mid-challenge (or failed) may not act.</summary>
        bool IsSenderUnauthorized(ulong senderClientId)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || !networkManager.IsServer)
                return false;

            BlockiverseServerAuthGate gate = ResolveAuthGateOrNull();
            return gate != null && !gate.IsClientAuthorized(senderClientId);
        }

        BlockiverseServerAuthGate ResolveAuthGateOrNull()
        {
            if (authGate == null)
                authGate = GetComponent<BlockiverseServerAuthGate>();

            if (authGate != null && !authGateSubscribed)
            {
                authGate.ClientAuthorized += HandleClientAuthorized;
                authGateSubscribed = true;
            }

            return authGate;
        }

        void HandleClientAuthorized(ulong clientId)
        {
            RefreshAuthorityBoundary();

            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null ||
                !networkManager.IsServer ||
                clientId == networkManager.LocalClientId ||
                !CurrentBoundary.CanServeLateJoinSync ||
                !IsClientConnected(networkManager, clientId) || IsSenderUnauthorized(clientId))
            {
                return;
            }

            SendLateJoinSnapshot(clientId);
        }

        void HandleServerStopped(bool wasHost)
        {
            fixtureRestores.Clear();
            StopAllSnapshotSends();
            hostMutationRateLimiter.Clear();
            hostResyncRateLimiter.Clear();
            UnregisterMessageHandlers();
            RefreshAuthorityBoundary();
        }

        // One transfer owns its terrain, pending time and weather, and buffered
        // edits. A stopped or replaced session cannot publish into the next one.
        void ResetClientTransfer()
        {
            hasHostGenerationSnapshotForSession = false;
            if (snapshotRoutine != null)
                StopCoroutine(snapshotRoutine);
            snapshotRoutine = null;
            ObserveAbandonedSnapshotTask(pendingSnapshot);
            pendingSnapshot = null;
            ResetClientChunkDeltaState();
            nextMutationRequestId = 1;
            ResetPendingMutationRequests();
            ResetClientRecoveryState();
        }

        void HandleClientStopped(bool wasHost)
        {
            ResetClientTransfer();
            StopAllSnapshotSends();
            hostMutationRateLimiter.Clear();
            hostResyncRateLimiter.Clear();
            UnregisterMessageHandlers();
            RefreshAuthorityBoundary();
        }

        void HandleClientDisconnected(ulong clientId)
        {
            fixtureRestores.Remove(clientId);
            hostMutationRateLimiter.RemoveClient(clientId);
            hostResyncRateLimiter.RemoveClient(clientId);
            StopSnapshotSend(clientId);
        }

        void StopSnapshotSend(ulong clientId)
        {
            if (!snapshotSendRoutines.TryGetValue(clientId, out Coroutine routine))
                return;

            if (routine != null)
                StopCoroutine(routine);

            snapshotSendRoutines.Remove(clientId);
        }

        // Paced sends outlive a single frame, so every path that ends the session has to stop
        // them; otherwise a coroutine keeps writing to a transport that is shutting down.
        void StopAllSnapshotSends()
        {
            foreach (KeyValuePair<ulong, Coroutine> pending in snapshotSendRoutines)
            {
                if (pending.Value != null)
                    StopCoroutine(pending.Value);
            }

            snapshotSendRoutines.Clear();
        }

        void HandleMutationRequestMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (worldManager == null)
                return;

            using ProfilerMarker.AutoScope scope = HandleMutationRequestMarker.Auto();

            // A client that has not passed the join-secret challenge gets no say in the world.
            // Silent drop, not a response: the gate is about to disconnect it anyway, and a reply
            // channel to an unauthenticated peer is attack surface.
            if (IsSenderUnauthorized(senderClientId))
                return;

            RefreshAuthorityBoundary();

            if (!CurrentBoundary.OwnsMutationValidation)
            {
                LastMutationResult = BlockMutationResult.Reject(
                    BlockMutationRejectionReason.HostOnlyAuthorityOperation,
                    default,
                    "Only the host can validate client block mutation requests.");
                return;
            }

            if (!hostMutationRateLimiter.TryConsume(senderClientId, HostMutationTimeSeconds))
            {
                RateLimitedMutationRequestCount++;
                return;
            }

            // Malformed payloads (negative block ids) are dropped — the same posture as an
            // unregistered message; nothing legitimate sends them.
            if (!TryReadMutationRequest(senderClientId, ref reader, out uint requestId, out BlockMutationRequest request))
                return;

            ReceivedMutationRequestCount++;
            LastReceivedMutationRequestId = requestId;

            // Survival worlds accept edits only through validated survival commands
            // (harvest/place/till/…). The raw creative channel would bypass inventory,
            // tool-tier, durability, and world-mode permissions, so it is denied for
            // everyone, including the host.
            if (!CreativePermissionPolicy.CanSubmitDirectCreativeMutation(worldManager.GameMode))
            {
                BlockMutationResult gameModeRejection = BlockMutationResult.Reject(
                    BlockMutationRejectionReason.GameModeForbidsDirectMutation,
                    ChunkCoordinate.FromBlockPosition(request.Position, ResolveWorld().ChunkSize),
                    "Survival worlds accept block edits only through validated survival commands.",
                    requestId);
                LastMutationResult = gameModeRejection;
                SendMutationResult(senderClientId, requestId, request, gameModeRejection);
                return;
            }
            // Ruleset §16: the host does not take a client's word for where it is standing. A
            // modified client could otherwise edit anywhere in the world from spawn.
            if (!IsWithinHostValidatedReach(senderClientId, request.Position))
            {
                OutOfReachRejectedMutationCount++;
                BlockMutationResult reachRejection = BlockMutationResult.Reject(
                    BlockMutationRejectionReason.OutOfReach,
                    ChunkCoordinate.FromBlockPosition(request.Position, ResolveWorld().ChunkSize),
                    "Block is out of the requesting player's interaction reach.",
                    requestId);
                LastMutationResult = reachRejection;
                SendMutationResult(senderClientId, requestId, request, reachRejection);
                return;
            }

            committingPlayerEdit = true;
            BlockMutationResult result;
            try
            {
                result = CommitCreative(request, out _).WithRpcRequestId(requestId);
                LastMutationResult = result;

                if (result.Accepted)
                    BroadcastDelta(result.Change, request.RequestingClientId, requestId);
            }
            finally
            {
                committingPlayerEdit = false;
                FlushFrontierFalls();
            }

            if (!result.Accepted)
            {
                if (result.RejectionReason == BlockMutationRejectionReason.ExpectedBlockMismatch)
                    ConflictRejectedMutationCount++;

                SendMutationResult(senderClientId, requestId, request, result);
            }
        }

        void HandleMutationDeltaMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (worldManager == null)
                return;

            using ProfilerMarker.AutoScope scope = HandleMutationDeltaMarker.Auto();

            RefreshAuthorityBoundary();

            if (senderClientId != CurrentBoundary.HostClientId || !CurrentBoundary.MustRequestMutations)
                return;

            ChunkDelta delta = ReadMutationDelta(ref reader, out ulong requestingClientId, out uint requestId);

            if (delta.Change.NewBlock == BlockRegistry.Fireplace && !FireplaceFuel.IsValid(delta.NewBlockState))
                return;
            if (!hasHostGenerationSnapshotForSession)
            {
                BufferChunkDeltaMessage(new PendingChunkDeltaMessage(requestingClientId, requestId, delta));
                return;
            }

            ApplyChunkDeltaMessageOrBuffer(new PendingChunkDeltaMessage(requestingClientId, requestId, delta));
            ApplyBufferedChunkDeltas();
        }

        void HandleChunkSnapshotMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (worldManager == null)
                return;

            using ProfilerMarker.AutoScope scope = HandleSnapshotMarker.Auto();

            RefreshAuthorityBoundary();

            if (senderClientId != CurrentBoundary.HostClientId || !CurrentBoundary.MustRequestMutations)
                return;

            // The header arrives on its own; changed blocks follow as bounded batch messages.
            // World generation starts immediately and runs on a background task — regenerating a
            // full survival world synchronously would stall the VR main thread for seconds — so
            // generation and batch transfer overlap.
            if (!TryReadWorldSnapshotHeader(ref reader, out WorldSnapshotHeader header))
                return;

            var settings = new WorldGenerationSettings(
                header.Width,
                header.Height,
                header.Depth,
                header.ChunkSize,
                header.Seed,
                header.GroundHeight,
                header.SpawnPosition, header.Options);
            StartSnapshotGeneration(header, settings);
        }

        void HandleChunkSnapshotBatchMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (worldManager == null)
                return;

            using ProfilerMarker.AutoScope scope = HandleSnapshotMarker.Auto();

            RefreshAuthorityBoundary();

            if (senderClientId != CurrentBoundary.HostClientId || !CurrentBoundary.MustRequestMutations)
                return;

            if (reader.Length - reader.Position < SnapshotBatchHeaderBytes)
                return;

            reader.ReadValueSafe(out uint snapshotId);
            reader.ReadValueSafe(out int batchIndex);
            reader.ReadValueSafe(out int batchCount);
            reader.ReadValueSafe(out int recordCount);

            PendingWorldSnapshot snapshot = pendingSnapshot;

            // Batches from a superseded snapshot (or arriving with no snapshot in flight) are
            // dropped: the header that replaced it also reset the block set they belong to.
            if (snapshot == null || snapshot.SnapshotId != snapshotId)
                return;

            // ReliableFragmentedSequenced sends exactly one contiguous run.
            // A duplicate must never advance the completion counter.
            if (batchIndex != snapshot.ReceivedBatchCount || batchIndex >= snapshot.BatchCount ||
                batchCount != snapshot.BatchCount)
                return;

            int remaining = snapshot.ChangedBlockCount - snapshot.Blocks.Count;
            if (remaining > 0)
            {
                if (recordCount != Math.Min(SnapshotBatchMaxBlocks, remaining) ||
                    !TryReadBlockBatch(snapshot, ref reader, recordCount))
                    return;
            }
            else
            {
                if (recordCount != Math.Min(SimulationSnapshotCodec.MaxRecords, snapshot.RemainingMarkers) ||
                    !snapshot.Simulation.TryRead(ref reader, snapshot.Settings.Bounds, recordCount))
                    return;
                snapshot.RemainingMarkers -= recordCount;
            }

            snapshot.ReceivedBatchCount++;
            snapshot.WaitingForBatchesSeconds = 0.0f;
            AppliedSnapshotBatchCount++;
        }

        static bool TryReadBlockBatch(PendingWorldSnapshot snapshot, ref FastBufferReader reader, int blockCount)
        {
            if (reader.Length - reader.Position != blockCount * SnapshotBlockBytes)
                return false;
            int beforeBatch = snapshot.Blocks.Count;
            for (int index = 0; index < blockCount; index++)
            {
                BlockPosition position = ReadBlockPosition(ref reader);
                reader.ReadValueSafe(out int blockId);
                reader.ReadValueSafe(out int blockState);
                if (!snapshot.Settings.Bounds.WithinLimit(position) ||
                    blockId < 0 || !BlockRegistry.Default.TryGet(new BlockId(blockId), out _) ||
                    blockId == BlockRegistry.Fireplace.Value && !FireplaceFuel.IsValid(blockState))
                {
                    snapshot.Blocks.RemoveRange(beforeBatch, snapshot.Blocks.Count - beforeBatch);
                    return false;
                }
                snapshot.Blocks.Add((position, blockId, blockState));
            }
            return true;
        }

        // The in-flight late-join snapshot. Only the newest one matters: a fresh snapshot
        // replaces the pending entry and the completion routine drops superseded results.
        sealed class PendingWorldSnapshot
        {
            public CreativeWorldGenerationPreset Preset;
            public WorldGameMode GameMode;
            public WorldGenerationSettings Settings;
            public uint HostDeltaSequence;
            public uint SnapshotId;
            public int BatchCount;
            public int ChangedBlockCount;
            public int RemainingMarkers;
            public EnvironmentSnapshotState Environment;
            public readonly SimulationSnapshotCodec Simulation = new();
            public int ReceivedBatchCount;
            public float WaitingForBatchesSeconds;
            public List<(BlockPosition position, int blockId, int blockState)> Blocks;
            public Task<GeneratedSnapshotWorld> GenerationTask;

            public bool HasAllBatches => ReceivedBatchCount == BatchCount &&
                Blocks.Count == ChangedBlockCount && RemainingMarkers == 0;
        }

        sealed class GeneratedSnapshotWorld
        {
            public BlockRegistry Registry;
            public VoxelWorld World;
            public IReadOnlyList<StructureContainerLoot> ContainerLoot;
            public WorldSites Sites;
        }

        PendingWorldSnapshot pendingSnapshot;
        EnvironmentSnapshotState? pendingEnvironment;
        Coroutine snapshotRoutine;

        void StartSnapshotGeneration(WorldSnapshotHeader header, WorldGenerationSettings settings)
        {
            // A newer snapshot supersedes any in-flight generation; observe the abandoned
            // task so a failed run cannot surface later as an UnobservedTaskException.
            ObserveAbandonedSnapshotTask(pendingSnapshot);

            hasHostGenerationSnapshotForSession = false;
            pendingEnvironment = null;
            snapshotEdits.Clear();
            pendingSnapshot = new PendingWorldSnapshot
            {
                Preset = header.GenerationPreset,
                GameMode = header.GameMode,
                Settings = settings,
                HostDeltaSequence = header.HostDeltaSequence,
                SnapshotId = header.SnapshotId,
                BatchCount = header.BatchCount,
                RemainingMarkers = header.MarkerCount,
                Environment = header.Environment,
                ChangedBlockCount = header.ChangedBlockCount,
                Blocks = new List<(BlockPosition position, int blockId, int blockState)>(Math.Min(header.ChangedBlockCount, 4096)),
                // World generation is pure C# over engine-free types, safe off the main thread.
                GenerationTask = Task.Run(() => GenerateSnapshotWorld(header.GenerationPreset, settings)),
            };

            if (snapshotRoutine == null)
                snapshotRoutine = StartCoroutine(CompleteSnapshotWhenReady());
        }

        static void ObserveAbandonedSnapshotTask(PendingWorldSnapshot snapshot)
        {
            if (snapshot == null || snapshot.GenerationTask == null)
                return;

            // The continuation runs on a thread pool thread; the Unity debug sink is thread-safe.
            _ = snapshot.GenerationTask.ContinueWith(
                task => BlockiverseLog.Warning(
                    BlockiverseLogCategory.Bootstrap,
                    $"Abandoned world snapshot generation faulted: {task.Exception?.GetBaseException()}"),
                TaskContinuationOptions.OnlyOnFaulted);
        }

        static GeneratedSnapshotWorld GenerateSnapshotWorld(
            CreativeWorldGenerationPreset preset,
            WorldGenerationSettings settings)
        {
            using ProfilerMarker.AutoScope scope = GenerateSnapshotWorldMarker.Auto();

            BlockRegistry registry = BlockRegistry.Default;
            GeneratedCreativeWorld generated = WorldSaveGeneration.GenerateWorld(preset, registry, settings);
            return new GeneratedSnapshotWorld
            {
                Registry = generated.Registry,
                World = generated.World,
                ContainerLoot = generated.ContainerLoot,
                Sites = generated.Sites,
            };
        }

        IEnumerator CompleteSnapshotWhenReady()
        {
            while (true)
            {
                PendingWorldSnapshot current = pendingSnapshot;

                if (current == null)
                {
                    snapshotRoutine = null;
                    yield break;
                }

                // Both halves must land: the regenerated base world and every changed-block batch.
                // Finalizing on generation alone would apply a partial delta set and leave the
                // client quietly diverged from the host.
                if (current.GenerationTask.IsCompleted && current.HasAllBatches)
                {
                    pendingSnapshot = null;
                    snapshotRoutine = null;
                    FinalizeSnapshot(current);
                    yield break;
                }

                yield return null;
            }
        }

        void FinalizeSnapshot(PendingWorldSnapshot snapshot)
        {
            using ProfilerMarker.AutoScope scope = FinalizeSnapshotMarker.Auto();

            if (worldManager == null)
            {
                ObserveAbandonedSnapshotTask(snapshot);
                return;
            }

            if (snapshot.GenerationTask.IsFaulted)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Bootstrap,
                    "Failed to regenerate the host world snapshot on the client.",
                    snapshot.GenerationTask.Exception?.GetBaseException(),
                    this);
                return;
            }

            // Textures are NOT part of the snapshot and never travel over the wire, so a joining
            // client has nothing from the host to apply. Setting its own preference here is what
            // makes that deliberate: before this, a client rendered with whatever the world
            // manager's field happened to hold -- its serialized default, or a leftover from a
            // single-player session earlier in the same process.
            //
            // Each peer resolving locally is also what keeps pack FILES off the wire: there is no
            // point at which a host would need to send one.
            worldManager.SetTextureSet(BlockiverseTexturePackPreferences.Token);

            GeneratedSnapshotWorld generated = snapshot.GenerationTask.Result;
            // Apply mode together with the accepted snapshot. A cancelled generation must
            // never switch an active world to the mode of an abandoned join.
            worldManager.SetGameMode(snapshot.GameMode);
            worldManager.InitializeGeneratedWorld(
                generated.Registry,
                snapshot.Settings,
                generated.World,
                snapshot.Preset,
                generated.ContainerLoot, generated.Sites, deferInitialRendererRebuild: Application.isPlaying);

            // Batch the renderer rebuild: applying the snapshot block-by-block would otherwise
            // rebuild every dirty chunk mesh once per block (O(blocks × rebuild)).
            worldManager.ReplayingRecordedChanges = true;
            try
            {
                foreach ((BlockPosition position, int blockId, int blockState) in snapshot.Blocks)
                {
                    if (blockId < 0)
                        continue;

                    ApplyAuthoritativeBlock(
                        position, new BlockId(blockId), trackChange: false, rebuildRenderer: false,
                        blockState: blockState);
                    AppliedSnapshotBlockCount++;
                }
            }
            finally
            {
                worldManager.ReplayingRecordedChanges = false;
            }

            // Replaying blocks raises ordinary harvest and placement events. Replace those
            // provisional queues (including empty ones) with the exact save-format progress.
            // Flare fuel is cell state. Restoring the clock also anchors the fluid queue.
            worldManager.RestoreSimulationState(snapshot.Simulation.ToSaveData(snapshot.Environment));
            worldManager.RestoreWorldTimeTicks(snapshot.Environment.WorldTimeTicks);
            ApplyClockControls(snapshot.Environment);
            AppliedEnvironmentSnapshotCount++;

            // The host may have changed the ground under a joining player. Finish that
            // neighbourhood before releasing input, even with many distant edits queued.
            if (snapshot.Blocks.Count > 0 && worldManager.Renderer != null)
                worldManager.Renderer.RebuildSpawnRegion(snapshot.Settings.SpawnPosition);

            LastAppliedChunkDeltaSequence = snapshot.HostDeltaSequence;
            AppliedGenerationSnapshotCount++;
            CompleteGenerationSnapshot();
            if (hasHostGenerationSnapshotForSession && worldManager.SurvivalSession != null)
                worldManager.SurvivalSession.AcceptWorldMode();
        }

        void HandleMutationResultMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (worldManager == null)
                return;

            RefreshAuthorityBoundary();

            if (senderClientId != CurrentBoundary.HostClientId || !CurrentBoundary.MustRequestMutations)
                return;

            reader.ReadValueSafe(out uint requestId);
            BlockPosition position = ReadBlockPosition(ref reader);
            reader.ReadValueSafe(out int rejectionReason);
            reader.ReadValueSafe(out bool hasAuthoritativeBlock);
            reader.ReadValueSafe(out int authoritativeBlock);
            reader.ReadValueSafe(out int authoritativeBlockState);

            // A timed-out or superseded request cannot correct a later world, nor
            // can a duplicate overwrite a delta that was accepted after this reply.
            if (!hasHostGenerationSnapshotForSession ||
                !pendingMutationRequests.TryGetValue(requestId, out PendingMutationRequest waiting) ||
                waiting.Request.Position != position ||
                hasAuthoritativeBlock && (authoritativeBlock < 0 ||
                    !worldManager.Registry.TryGet(new BlockId(authoritativeBlock), out _) ||
                    authoritativeBlock == BlockRegistry.Fireplace.Value && !FireplaceFuel.IsValid(authoritativeBlockState)))
                return;

            ChunkCoordinate chunk = ChunkCoordinate.FromBlockPosition(position, ResolveWorld().ChunkSize);
            LastMutationResult = BlockMutationResult.Reject(
                (BlockMutationRejectionReason)rejectionReason,
                chunk,
                "Host rejected the block mutation request.",
                requestId);
            ReceivedMutationRejectionCount++;
            bool local = TryCompletePendingMutationRequest(CurrentBoundary.LocalClientId, requestId);

            if (hasAuthoritativeBlock)
            {
                // The rejection correction is the third path that overwrites a client block, and it
                // must carry state for the same reason the other two do — otherwise a rejected
                // request silently strips the Persistent bit off whatever was already there.
                ApplyAuthoritativeBlock(
                    position, new BlockId(authoritativeBlock), trackChange: false,
                    blockState: authoritativeBlockState);
            }
            if (local) LocalMutationCompleted?.Invoke(requestId, false, default);
        }

        void SendMutationRequest(uint requestId, BlockMutationRequest request)
        {
            using ProfilerMarker.AutoScope scope = SendMutationRequestMarker.Auto();

            NetworkManager networkManager = ResolveNetworkManager();
            RegisterMessageHandlers();
            pendingMutationRequests[requestId] = new PendingMutationRequest(request, clientRecoveryElapsedSeconds);
            LastSentMutationRequestId = requestId;

            var writer = new FastBufferWriter(MutationRequestMessageBytes, Allocator.Temp);

            try
            {
                writer.WriteValueSafe(requestId);
                WriteBlockPosition(ref writer, request.Position);
                writer.WriteValueSafe(request.NewBlock.Value);
                writer.WriteValueSafe(request.HasExpectedCurrentBlock);
                writer.WriteValueSafe(request.ExpectedCurrentBlock.Value);
                writer.WriteValueSafe(request.ExpectedState);
                writer.WriteValueSafe(request.NewState);
                networkManager.CustomMessagingManager.SendNamedMessage(
                    MutationRequestMessage,
                    NetworkManager.ServerClientId,
                    writer);
                SentMutationRequestCount++;
            }
            finally
            {
                writer.Dispose();
            }
        }

        bool committingPlayerEdit;
        readonly Queue<(BlockPosition Hole, Action<BlockPosition> Settle)> frontierFalls = new();

        // A find can land in the cell the player just mined. Finish recording
        // the removal (including its state) before either settlement write.
        public bool DeferFrontierFall(BlockPosition hole, Action<BlockPosition> settle)
        {
            if (!committingPlayerEdit) return false;
            frontierFalls.Enqueue((hole, settle));
            return true;
        }

        void FlushFrontierFalls()
        {
            while (frontierFalls.Count > 0)
            {
                var fall = frontierFalls.Dequeue();
                fall.Settle(fall.Hole);
            }
        }

        /// <summary>ADR 0013: on a host, sends any change in a frontier column that a player edit
        /// did not already send, so clients (which do not simulate the frontier) mirror the host's
        /// growth, decay and flow there. A redundant delta for a block a client already holds is a
        /// no-op on that client.</summary>
        public void BroadcastFrontierChange(BlockChange change)
        {
            if (committingPlayerEdit || ResolveWorld().Bounds.Contains(change.Position))
                return;
            BroadcastDelta(change);
        }

        public void BroadcastLanternState(BlockChange change)
        {
            if (!committingPlayerEdit && change.PreviousBlock == change.NewBlock &&
                (change.NewBlock == BlockRegistry.Lantern || change.NewBlock == BlockRegistry.Fireplace))
                BroadcastDelta(change);
        }

        void BroadcastDelta(BlockChange change, ulong requestingClientId = 0, uint requestId = 0)
        {
            using ProfilerMarker.AutoScope scope = BroadcastDeltaMarker.Auto();

            RefreshAuthorityBoundary();

            if (!CurrentBoundary.CanBroadcastDeltas)
                return;

            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null || !networkManager.IsListening || !networkManager.IsServer)
                return;

            RegisterMessageHandlers();

            var writer = new FastBufferWriter(MutationDeltaMessageBytes, Allocator.Temp);

            try
            {
                VoxelWorld world = ResolveWorld();
                ChunkDelta delta = chunkDeltaLog.Record(
                    change, world.ChunkSize, world.GetBlockState(change.Position));
                LastBroadcastChunkDeltaSequence = delta.SequenceId;
                writer.WriteValueSafe(requestingClientId);
                writer.WriteValueSafe(requestId);
                WriteChunkDelta(ref writer, delta);
                SendToRemoteClients(MutationDeltaMessage, writer);
                BroadcastDeltaCount++;
            }
            finally
            {
                writer.Dispose();
            }
        }

        void SendMutationResult(ulong clientId, uint requestId, BlockMutationRequest request, BlockMutationResult result)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null ||
                !networkManager.IsListening ||
                !networkManager.IsServer ||
                clientId == networkManager.LocalClientId)
            {
                return;
            }

            RegisterMessageHandlers();
            VoxelWorld world = ResolveWorld();
            BlockPosition position = request.Position;
            bool hasAuthoritativeBlock = world.Contains(position);
            BlockId authoritativeBlock = hasAuthoritativeBlock ? world.GetBlock(position) : default;
            int authoritativeBlockState = hasAuthoritativeBlock ? world.GetBlockState(position) : BlockState.Default;
            var writer = new FastBufferWriter(MutationResultMessageBytes, Allocator.Temp);

            try
            {
                writer.WriteValueSafe(requestId);
                WriteBlockPosition(ref writer, position);
                writer.WriteValueSafe((int)result.RejectionReason);
                writer.WriteValueSafe(hasAuthoritativeBlock);
                writer.WriteValueSafe(authoritativeBlock.Value);
                writer.WriteValueSafe(authoritativeBlockState);
                networkManager.CustomMessagingManager.SendNamedMessage(MutationResultMessage, clientId, writer);
            }
            finally
            {
                writer.Dispose();
            }
        }

        uint AllocateMutationRequestId()
        {
            uint requestId = nextMutationRequestId++;

            if (nextMutationRequestId == 0)
                nextMutationRequestId = 1;

            return requestId;
        }

        bool TryCompletePendingMutationRequest(ulong requestingClientId, uint requestId)
        {
            if (requestId == 0 || requestingClientId != CurrentBoundary.LocalClientId)
                return false;
            if (!pendingMutationRequests.Remove(requestId))
                return false;

            LastCompletedMutationRequestId = requestId;
            return true;
        }

        // Cleared alongside the delta bookkeeping whenever a session starts or ends, so a stale
        // resync cooldown from a previous session cannot suppress the first recovery of the next.
        void ResetClientRecoveryState()
        {
            clientRecoveryElapsedSeconds = 0.0f;
            resyncRequestCooldownTimer = 0.0f;
            chunkDeltaGapTimer = 0.0f;
        }

        void ResetPendingMutationRequests()
        {
            pendingMutationRequests.Clear();
            LocalMutationsReset?.Invoke();
            // Keep request IDs unique across resyncs until this connection closes.
            LastSentMutationRequestId = 0;
            LastCompletedMutationRequestId = 0;
        }

        void ResetClientChunkDeltaState()
        {
            pendingEnvironment = null;
            needsSimulationResync = false;
            bufferedChunkDeltas.Clear();
            snapshotEdits.Clear();
            LastAppliedChunkDeltaSequence = 0;
            chunkDeltaGapTimer = 0.0f;
        }

        /// <summary>
        /// Client-side recovery clock (ruleset §7.5 "Missing sequence recovery"). Advances the
        /// pending-request ages and the sequence-gap timer, and asks the host for a fresh world
        /// snapshot when either stalls. Exposed and driven by an explicit delta so tests can run
        /// it deterministically, mirroring <see cref="TickEnvironmentResync"/>.
        /// </summary>
        public void TickChunkDeltaRecovery(float deltaSeconds)
        {
            float step = Mathf.Max(0.0f, deltaSeconds);
            clientRecoveryElapsedSeconds += step;

            if (resyncRequestCooldownTimer > 0.0f)
                resyncRequestCooldownTimer = Mathf.Max(0.0f, resyncRequestCooldownTimer - step);

            RefreshAuthorityBoundary();

            if (!IsActiveClientOnly() || !CurrentBoundary.MustRequestMutations)
            {
                chunkDeltaGapTimer = 0.0f;
                return;
            }

            // Both are evaluated: || would short-circuit and leave the stall timer frozen for as
            // long as requests keep ageing out.
            bool requestsTimedOut = ExpireTimedOutMutationRequests();
            bool snapshotStalled = HasStalledSnapshotTransfer(step);
            bool needsResync = requestsTimedOut || snapshotStalled || needsSimulationResync;

            // A buffered delta means an earlier sequence never arrived. Reliable delivery makes
            // that rare, but a handler that threw on the host, or a snapshot that landed stale,
            // leaves the client permanently one sequence behind with no way back on its own.
            if (hasHostGenerationSnapshotForSession && bufferedChunkDeltas.Count > 0)
            {
                chunkDeltaGapTimer += step;
                if (chunkDeltaGapTimer >= ChunkDeltaGapTimeoutSeconds)
                    needsResync = true;
            }
            else
            {
                chunkDeltaGapTimer = 0.0f;
            }

            if (needsResync)
                RequestWorldResync();
        }

        // A snapshot whose generation has finished but whose batches stopped arriving will never
        // complete on its own — the completion routine waits on both halves by design.
        bool HasStalledSnapshotTransfer(float deltaSeconds)
        {
            PendingWorldSnapshot snapshot = pendingSnapshot;

            if (snapshot == null || snapshot.HasAllBatches)
                return false;

            snapshot.WaitingForBatchesSeconds += deltaSeconds;

            if (snapshot.WaitingForBatchesSeconds < SnapshotBatchStallTimeoutSeconds)
                return false;

            BlockiverseLog.Warning(
                BlockiverseLogCategory.Networking,
                $"World snapshot {snapshot.SnapshotId} stalled after {snapshot.ReceivedBatchCount}/{snapshot.BatchCount} batches; requesting a fresh one.",
                this);

            ObserveAbandonedSnapshotTask(snapshot);
            pendingSnapshot = null;
            return true;
        }

        // Returns true when at least one request aged out, which is treated as evidence that the
        // client's view may have drifted from the host's.
        bool ExpireTimedOutMutationRequests()
        {
            if (pendingMutationRequests.Count == 0)
                return false;

            expiredMutationRequestScratch.Clear();

            foreach (KeyValuePair<uint, PendingMutationRequest> pending in pendingMutationRequests)
            {
                if (clientRecoveryElapsedSeconds - pending.Value.CreatedAtSeconds >= PendingMutationRequestTimeoutSeconds)
                    expiredMutationRequestScratch.Add(pending.Key);
            }

            if (expiredMutationRequestScratch.Count == 0)
                return false;

            foreach (uint requestId in expiredMutationRequestScratch)
            {
                pendingMutationRequests.Remove(requestId);
                LocalMutationCompleted?.Invoke(requestId, false, default);
                TimedOutMutationRequestCount++;
            }

            expiredMutationRequestScratch.Clear();
            return true;
        }

        /// <summary>
        /// Asks the host to re-send the authoritative world. The client discards its own delta
        /// bookkeeping and stops accepting local edits until the replacement snapshot lands, so
        /// nothing is applied on top of a world it can no longer prove is in sync.
        /// </summary>
        public void RequestWorldResync()
        {
            if (resyncRequestCooldownTimer > 0.0f)
                return;

            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null || !networkManager.IsListening || networkManager.IsServer)
                return;

            // Captured before the reset below zeroes it — it tells the host how far this client
            // had actually got, which is the useful number in a desync report.
            uint lastAppliedSequence = LastAppliedChunkDeltaSequence;

            resyncRequestCooldownTimer = ResyncRequestCooldownSeconds;
            hasHostGenerationSnapshotForSession = false;
            ResetClientChunkDeltaState();
            ResetPendingMutationRequests();
            RegisterMessageHandlers();

            var writer = new FastBufferWriter(ResyncRequestMessageBytes, Allocator.Temp);

            try
            {
                writer.WriteValueSafe(lastAppliedSequence);
                networkManager.CustomMessagingManager.SendNamedMessage(
                    ResyncRequestMessage,
                    NetworkManager.ServerClientId,
                    writer,
                    NetworkDelivery.ReliableFragmentedSequenced);
                SentResyncRequestCount++;
            }
            finally
            {
                writer.Dispose();
            }

            BlockiverseLog.Warning(
                BlockiverseLogCategory.Networking,
                "Requested a world resync from the host after a chunk delta gap or repeated request timeouts.",
                this);
        }

        void HandleResyncRequestMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (worldManager == null)
                return;

            if (IsSenderUnauthorized(senderClientId))
                return;

            RefreshAuthorityBoundary();

            if (!CurrentBoundary.CanServeLateJoinSync)
                return;

            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null || !networkManager.IsServer || senderClientId == networkManager.LocalClientId)
                return;

            uint clientLastAppliedSequence = 0;
            if (reader.Length - reader.Position >= sizeof(uint))
                reader.ReadValueSafe(out clientLastAppliedSequence);

            // Resending the world is far more expensive than an edit, so it gets its own, much
            // tighter budget than the mutation limiter.
            if (!hostResyncRateLimiter.TryConsume(senderClientId, HostMutationTimeSeconds))
                return;

            BlockiverseLog.Warning(
                BlockiverseLogCategory.Networking,
                $"Serving a world resync clientId={senderClientId} clientSequence={clientLastAppliedSequence} hostSequence={chunkDeltaLog.LastSequenceId}",
                this);

            SendLateJoinSnapshot(senderClientId);
            ServedResyncRequestCount++;
        }

        void ResetHostChunkDeltaLog()
        {
            chunkDeltaLog.Clear();
            LastBroadcastChunkDeltaSequence = 0;
        }

        // Sends the header first, then the changed blocks as a sequence of bounded batches.
        // ReliableFragmentedSequenced preserves order, so the client always sees the header
        // before the batches it describes.
        void SendLateJoinSnapshot(ulong clientId)
        {
            if (worldManager == null)
                return;

            using ProfilerMarker.AutoScope scope = SendLateJoinSnapshotMarker.Auto();

            // Freeze both IDs and state before announcing counts. The paced send
            // spans frames while players and simulation keep changing the world.
            VoxelWorld snapshotWorld = ResolveWorld();
            var blocks = new List<(BlockChange Change, int State)>(snapshotWorld.GetChangedBlocks().Count);
            foreach (BlockChange changed in snapshotWorld.SnapshotChanges())
                blocks.Add((changed, snapshotWorld.GetBlockState(changed.Position)));
            int blockCount = blocks.Count;
            var simulation = new WorldSaveExtras();
            worldManager.FillSaveExtras(simulation);
            int markers = SimulationSnapshotCodec.Count(simulation);
            int batchCount = BlockBatches(blockCount) + SimulationSnapshotCodec.Batches(markers);
            uint snapshotId = AllocateSnapshotId();

            if (blockCount > LateJoinSnapshotWarningBlockCount)
            {
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Networking,
                    $"Late-join snapshot is large: changedBlocks={blockCount} batches={batchCount} clientId={clientId}. " +
                    "Consider compacting the world delta set.",
                    this);
            }

            NetworkManager networkManager = ResolveNetworkManager();
            var headerWriter = new FastBufferWriter(SnapshotHeaderBytes, Allocator.Temp);

            try
            {
                WriteWorldSnapshotHeader(ref headerWriter, blockCount, snapshotId, batchCount, markers);
                networkManager.CustomMessagingManager.SendNamedMessage(
                    ChunkSnapshotMessage,
                    clientId,
                    headerWriter,
                    NetworkDelivery.ReliableFragmentedSequenced);
                SentLateJoinSnapshotCount++;
                SentEnvironmentSnapshotCount++;
            }
            finally
            {
                headerWriter.Dispose();
            }

            if (snapshotSendRoutines.Remove(clientId, out Coroutine existing) && existing != null)
                StopCoroutine(existing);
            if (batchCount == 0) return;

            snapshotSendRoutines[clientId] = StartCoroutine(
                SendSnapshotBatches(clientId, snapshotId, batchCount, blocks, simulation, worldManager.Registry));
        }

        // Paced so a large world cannot overflow the transport's send queue in one frame; see
        // SnapshotBatchesPerFrame for why a dropped batch is worse than a slow one.
        IEnumerator SendSnapshotBatches(
            ulong clientId, uint snapshotId, int batchCount, List<(BlockChange Change, int State)> blocks,
            WorldSaveExtras simulation, BlockRegistry registry)
        {
            int blockBatches = BlockBatches(blocks.Count);
            int markerCount = SimulationSnapshotCodec.Count(simulation);
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            int sentThisFrame = 0;

            for (int batchIndex = 0; batchIndex < batchCount; batchIndex++)
            {
                // The client can leave mid-stream; sending to a gone client is pointless and
                // the remaining batches belong to nobody.
                if (networkManager == null ||
                    !networkManager.IsListening ||
                    !networkManager.IsServer ||
                    !IsClientConnected(networkManager, clientId) || IsSenderUnauthorized(clientId))
                {
                    break;
                }

                bool markers = batchIndex >= blockBatches;
                int capacity = markers ? SimulationSnapshotCodec.MaxRecords : SnapshotBatchMaxBlocks;
                int recordBytes = markers ? SimulationSnapshotCodec.RecordBytes : SnapshotBlockBytes;
                int offset = (markers ? batchIndex - blockBatches : batchIndex) * capacity;
                int count = Math.Min(capacity, (markers ? markerCount : blocks.Count) - offset);
                var writer = new FastBufferWriter(
                    SnapshotBatchHeaderBytes + count * recordBytes,
                    Allocator.Temp);

                try
                {
                    writer.WriteValueSafe(snapshotId);
                    writer.WriteValueSafe(batchIndex);
                    writer.WriteValueSafe(batchCount);
                    writer.WriteValueSafe(count);

                    if (markers)
                        SimulationSnapshotCodec.Write(ref writer, simulation, registry, offset, count);
                    else
                    {
                        for (int index = offset; index < offset + count; index++)
                        {
                            WriteBlockPosition(ref writer, blocks[index].Change.Position);
                            writer.WriteValueSafe(blocks[index].Change.NewBlock.Value);
                            writer.WriteValueSafe(blocks[index].State);
                        }
                    }

                    networkManager.CustomMessagingManager.SendNamedMessage(
                        ChunkSnapshotBatchMessage,
                        clientId,
                        writer,
                        NetworkDelivery.ReliableFragmentedSequenced);
                    SentSnapshotBatchCount++;
                }
                finally
                {
                    writer.Dispose();
                }

                if (++sentThisFrame < SnapshotBatchesPerFrame)
                    continue;

                sentThisFrame = 0;
                yield return null;
            }

            snapshotSendRoutines.Remove(clientId);
        }

        /// <summary>
        /// A remote edit needs a connected player with a resolved head position.
        /// Local edits already use the local interaction limits.
        /// </summary>
        bool IsWithinHostValidatedReach(ulong clientId, BlockPosition position)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null || clientId == networkManager.LocalClientId)
                return true;

            if (session == null || !session.TryResolvePlayerHeadWorldPosition(clientId, out Vector3 headPosition))
                return false;

            return BlockiverseInteractionLimits.IsWithinReach(
                headPosition.x,
                headPosition.y,
                headPosition.z,
                position.X,
                position.Y,
                position.Z,
                BlockiverseInteractionLimits.MaxHostValidatedReachMeters);
        }

        static bool IsClientConnected(NetworkManager networkManager, ulong clientId)
        {
            foreach (ulong connected in networkManager.ConnectedClientsIds)
            {
                if (connected == clientId)
                    return true;
            }

            return false;
        }

        uint AllocateSnapshotId()
        {
            uint snapshotId = nextSnapshotId++;

            if (nextSnapshotId == 0)
                nextSnapshotId = 1;

            return snapshotId;
        }

        void SendEnvironmentSnapshot(ulong clientId)
        {
            if (worldManager == null) return;

            using ProfilerMarker.AutoScope scope = SendEnvironmentSnapshotMarker.Auto();

            var writer = new FastBufferWriter(EnvironmentSnapshotMessageBytes, Allocator.Temp);
            try
            {
                WriteEnvironmentSnapshot(ref writer, BuildEnvironmentSnapshot());

                ResolveNetworkManager().CustomMessagingManager.SendNamedMessage(
                    EnvironmentSnapshotMessage,
                    clientId,
                    writer);
                SentEnvironmentSnapshotCount++;
            }
            finally
            {
                writer.Dispose();
            }
        }

        internal void BroadcastEnvironmentSnapshot()
        {
            using ProfilerMarker.AutoScope scope = BroadcastEnvironmentSnapshotMarker.Auto();

            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || !networkManager.IsServer)
                return;

            remoteClientIdsScratch.Clear();
            foreach (ulong clientId in networkManager.ConnectedClientsIds)
            {
                if (clientId != networkManager.LocalClientId && !IsSenderUnauthorized(clientId))
                    remoteClientIdsScratch.Add(clientId);
            }

            foreach (ulong clientId in remoteClientIdsScratch)
                SendEnvironmentSnapshot(clientId);
        }

        EnvironmentSnapshotState BuildEnvironmentSnapshot()
        {
            WeatherSyncState weather = worldManager.GetWeatherSyncState();
            WorldTimeClock clock = worldManager.WorldTimeClock;
            return new EnvironmentSnapshotState(weather.State, weather.Ticks, weather.RngState,
                clock != null ? clock.TotalElapsedTicks : 0L,
                clock != null ? clock.NormalizedTime : WorldTimeClock.DefaultStartNormalizedTime,
                clock != null ? clock.TimeScale : 1f,
                clock != null ? clock.Calendar : WorldCalendar.Dawn, clock != null ? clock.Fraction : 0,
                worldManager.World?.Difficulty ?? WorldDifficulty.Normal);
        }

        void ApplyClockControls(EnvironmentSnapshotState snapshot)
        {
            if (worldManager.World != null) worldManager.World.Difficulty = snapshot.Difficulty;
            WorldTimeClock clock = worldManager.WorldTimeClock;
            if (clock == null) return;
            if (clock.Calendar != snapshot.Calendar.Kind)
            {
                clock.RestoreCalendar(snapshot.Calendar, snapshot.WorldTimeTicks);
                if (worldManager.World != null) worldManager.World.Calendar = snapshot.Calendar.Kind;
            }
            else
                clock.ApplyHostControls(snapshot.NormalizedPhase, snapshot.TimeScale,
                    snapshot.WorldTimeTicks, snapshot.Calendar.Fraction);
        }

        void HandleEnvironmentSnapshotMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (worldManager == null)
                return;

            if (senderClientId != CurrentBoundary.HostClientId || !CurrentBoundary.MustRequestMutations)
                return;

            if (!TryReadEnvironmentSnapshot(ref reader, out EnvironmentSnapshotState snapshot))
                return;

            if (!hasHostGenerationSnapshotForSession || pendingSnapshot != null)
            {
                // Generation can still be running on a worker. Keep time and weather together,
                // without changing the current world or queuing work on a shared scene clock.
                pendingEnvironment = snapshot;
                return;
            }

            ApplyEnvironmentSnapshot(snapshot);
        }

        void CompleteGenerationSnapshot()
        {
            if (pendingEnvironment is EnvironmentSnapshotState snapshot)
            {
                pendingEnvironment = null;
                if (!ApplyEnvironmentSnapshot(snapshot))
                    return;
            }
            foreach (PendingChunkDeltaMessage edit in snapshotEdits)
                ApplyChunkDeltaMessageOrBuffer(edit);
            snapshotEdits.Clear();
            ApplyBufferedChunkDeltas();
            hasHostGenerationSnapshotForSession = true;
        }

        bool ApplyEnvironmentSnapshot(EnvironmentSnapshotState snapshot)
        {
            if (worldManager == null)
                return false;

            WorldTimeClock clock = worldManager.WorldTimeClock;
            if (clock != null && AppliedGenerationSnapshotCount > 0)
            {
                if (clock.Calendar != snapshot.Calendar.Kind)
                {
                    // An environment correction alone cannot retime growth markers.
                    needsSimulationResync = true;
                    hasHostGenerationSnapshotForSession = false;
                    RequestWorldResync();
                    return false;
                }
                long difference = snapshot.WorldTimeTicks - clock.TotalElapsedTicks;
                // The reliable rest stream supplies the exact first/end pair for
                // each accelerated batch. A periodic clock packet must not turn
                // any pending sleep ticks into ordinary activity.
                if (clock.Sleeping && difference > 0) return true;
                // Normally the guest can wait out a small lead. When the host freezes
                // it will never catch up. Rebuild the authoritative markers instead of
                // rewinding ticks in-place and running growth or fluid events twice.
                bool frozenAhead = snapshot.TimeScale == 0f && difference < 0;
                if (frozenAhead)
                    ApplyClockControls(snapshot);
                if (frozenAhead || Math.Abs(difference) > SnapshotBatchStallTimeoutSeconds * WorldConstants.TicksPerSecond)
                {
                    // A long suspension also needs fresh markers instead of unbounded catch-up.
                    // Keep the request queued if the previous resync is still cooling down.
                    needsSimulationResync = true;
                    hasHostGenerationSnapshotForSession = false;
                    RequestWorldResync();
                    return false;
                }
                clock.FollowHostTicks((int)difference);
            }
            else
                worldManager.RestoreWorldTimeTicks(snapshot.WorldTimeTicks);

            ApplyClockControls(snapshot);
            if (clock == null || clock.TotalElapsedTicks == snapshot.WorldTimeTicks)
                worldManager.RestoreWeatherSyncState(
                    new WeatherSyncState(snapshot.WeatherState, snapshot.WeatherTicks, snapshot.WeatherRngState));
            AppliedEnvironmentSnapshotCount++;
            return true;
        }

        void ApplyAuthoritativeBlock(
            BlockPosition position,
            BlockId block,
            bool trackChange = true,
            bool rebuildRenderer = true,
            int blockState = BlockState.Default,
            BlockChange? liveEdit = null)
        {
            VoxelWorld world = ResolveWorld();

            if (!world.Contains(position))
            {
                // ADR 0013: an edit in a frontier column this peer has not loaded waits in the
                // change log, with its state, and lands when the column generates here.
                if (!world.Bounds.WithinLimit(position))
                    return;
                if (liveEdit.HasValue)
                    world.RecordUnloadedPlayerEdit(liveEdit.Value);
                else
                    world.RecordUnloadedChange(position, block);
                world.SetBlockState(position, blockState);
                return;
            }

            // A frontier column regenerates from the seed when it reloads, so its edits must stay
            // in the change log on every peer, even where core edits are applied untracked.
            if (!world.Bounds.Contains(position))
                trackChange = true;

            if (liveEdit.HasValue)
                world.ApplyPlayerEdit(liveEdit.Value, trackChange);
            else if (BlockState.Directional(block) || BlockState.CanSurface(block) ||
                block == BlockRegistry.Lantern || block == BlockRegistry.Fireplace)
                world.SetBlock(position, block, trackChange, blockState);
            else
            {
                world.SetBlock(position, block, trackChange);
                // Matching IDs leave the cell untouched. A snapshot or rejection
                // must clear stale state just as reliably as it sets nonzero state.
                world.SetBlockState(position, blockState);
            }
            if (rebuildRenderer && worldManager.Renderer != null)
                worldManager.Renderer.RebuildDirty();
        }

        ChunkDeltaApplyState TryApplyChunkDelta(ChunkDelta delta)
        {
            using ProfilerMarker.AutoScope scope = TryApplyChunkDeltaMarker.Auto();

            if (delta.SequenceId == NextChunkDeltaSequence(LastAppliedChunkDeltaSequence))
            {
                ApplyAuthoritativeBlock(
                    delta.Change.Position, delta.Change.NewBlock, trackChange: false,
                    blockState: delta.NewBlockState, liveEdit: delta.Change);
                LastAppliedChunkDeltaSequence = delta.SequenceId;
                AppliedChunkDeltaCount++;
                return ChunkDeltaApplyState.Applied;
            }

            if (delta.SequenceId == LastAppliedChunkDeltaSequence ||
                (LastAppliedChunkDeltaSequence != uint.MaxValue &&
                 delta.SequenceId < LastAppliedChunkDeltaSequence))
            {
                IgnoredOutOfOrderChunkDeltaCount++;
                return ChunkDeltaApplyState.IgnoredStale;
            }

            return ChunkDeltaApplyState.WaitingForEarlierDelta;
        }

        void ApplyChunkDeltaMessageOrBuffer(PendingChunkDeltaMessage message)
        {
            ChunkDeltaApplyState applyState = TryApplyChunkDelta(message.Delta);

            if (applyState == ChunkDeltaApplyState.WaitingForEarlierDelta)
            {
                BufferChunkDeltaMessage(message);
                return;
            }

            if (applyState == ChunkDeltaApplyState.IgnoredStale)
                return;

            CompleteAppliedChunkDeltaMessage(message);
        }

        void CompleteAppliedChunkDeltaMessage(PendingChunkDeltaMessage message)
        {
            bool completedLocalRequest = TryCompletePendingMutationRequest(message.RequestingClientId, message.RequestId);
            LastMutationResult = BlockMutationResult.Accept(
                message.Delta.Change,
                message.Delta.Chunk,
                completedLocalRequest ? message.RequestId : 0);
            AppliedRemoteDeltaCount++;

            if (completedLocalRequest)
            {
                AcceptedMutationResponseCount++;
                LocalMutationCompleted?.Invoke(message.RequestId, true, message.Delta.Change);
            }
        }

        void ApplyBufferedChunkDeltas()
        {
            if (bufferedChunkDeltas.Count == 0)
                return;

            using ProfilerMarker.AutoScope scope = ApplyBufferedChunkDeltasMarker.Auto();

            bool madeProgress;

            do
            {
                madeProgress = false;

                for (int index = 0; index < bufferedChunkDeltas.Count; index++)
                {
                    PendingChunkDeltaMessage message = bufferedChunkDeltas[index];
                    ChunkDeltaApplyState applyState = TryApplyChunkDelta(message.Delta);

                    if (applyState == ChunkDeltaApplyState.WaitingForEarlierDelta)
                        continue;

                    bufferedChunkDeltas.RemoveAt(index);
                    madeProgress = true;

                    if (applyState == ChunkDeltaApplyState.Applied)
                        CompleteAppliedChunkDeltaMessage(message);

                    break;
                }
            }
            while (madeProgress && bufferedChunkDeltas.Count > 0);
        }

        void BufferChunkDeltaMessage(PendingChunkDeltaMessage message)
        {
            if (pendingSnapshot != null)
            {
                int count = snapshotEdits.Count;
                uint last = count == 0 ? pendingSnapshot.HostDeltaSequence : snapshotEdits[count - 1].Delta.SequenceId;
                if (message.Delta.SequenceId == NextChunkDeltaSequence(last))
                {
                    if (count >= ChunkDeltaLog.MaxRetainedDeltas)
                        RequestWorldResync();
                    else
                        snapshotEdits.Add(message);
                    return;
                }
            }

            for (int index = 0; index < bufferedChunkDeltas.Count; index++)
            {
                if (bufferedChunkDeltas[index].Delta.SequenceId == message.Delta.SequenceId)
                    return;
            }

            // A buffer this deep means the missing sequence is never going to arrive on its own.
            // Drop the backlog and go straight to a resync rather than growing without bound.
            int limit = hasHostGenerationSnapshotForSession ? MaxBufferedChunkDeltas : MaxJoiningChunkDeltas;
            if (bufferedChunkDeltas.Count >= limit)
            {
                RequestWorldResync();
                return;
            }

            bufferedChunkDeltas.Add(message);
        }

        // Remote peers only: excludes this process's own client id, which exists on a host and
        // does not on a dedicated server.
        static int CountRemoteClients(NetworkManager networkManager)
        {
            if (networkManager == null)
                return 0;

            int remote = 0;
            foreach (ulong clientId in networkManager.ConnectedClientsIds)
            {
                if (clientId != networkManager.LocalClientId)
                    remote++;
            }

            return remote;
        }

        void SendToRemoteClients(string messageName, FastBufferWriter writer)
        {
            NetworkManager networkManager = ResolveNetworkManager();
            remoteClientIdsScratch.Clear();

            foreach (ulong clientId in networkManager.ConnectedClientsIds)
            {
                if (clientId != networkManager.LocalClientId && !IsSenderUnauthorized(clientId))
                    remoteClientIdsScratch.Add(clientId);
            }

            if (remoteClientIdsScratch.Count > 0)
                networkManager.CustomMessagingManager.SendNamedMessage(messageName, remoteClientIdsScratch, writer);
        }

        void RefreshAuthorityBoundary()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager != null &&
                networkManager.IsListening &&
                networkManager.IsClient &&
                !networkManager.IsServer)
            {
                ulong localClientId = networkManager.LocalClientId != NetworkManager.ServerClientId
                    ? networkManager.LocalClientId
                    : NetworkManager.ServerClientId + 1;
                CurrentBoundary = ChunkAuthorityBoundary.ForClient(localClientId, NetworkManager.ServerClientId);
            }
            else
            {
                ulong hostClientId = networkManager != null ? networkManager.LocalClientId : 0;
                CurrentBoundary = ChunkAuthorityBoundary.ForHost(hostClientId);
            }

            if (mutationAuthority != null && !MatchesCurrentWorld())
                mutationAuthority = null;
        }

        bool MatchesCurrentWorld()
        {
            var current = worldManager;
            return current != null &&
                mutationAuthority.IsBoundTo(current.World, current.Registry, CurrentBoundary);
        }

        internal void BindPlayerOccupancy(MultiplayerSurvivalSync players) => playerOccupancy = players;

        // Both host-local edits and guest requests, including undo and redo, must
        // recheck every cell against the host's latest accepted bodies at commit.
        BlockMutationResult CommitCreative(BlockMutationRequest request, out SetBlockCommand command)
        {
            var authority = ResolveMutationAuthority();
            ulong sender = request.RequestingClientId;
            bool restore = (request.NewState & LightSources.Generated) != 0;
            fixtureRestores.TryGetValue(sender, out var permitted);
            int index = restore && permitted != null ? permitted.IndexOf(request) : -1;
            if (restore && index < 0)
            {
                command = null;
                return BlockMutationResult.Reject(BlockMutationRejectionReason.ExpectedBlockMismatch,
                    ChunkCoordinate.FromBlockPosition(request.Position, ResolveMutationChunkSize()),
                    "Cannot create a generated fixture.");
            }
            if (playerOccupancy == null) playerOccupancy = GetComponent<MultiplayerSurvivalSync>();
            if (playerOccupancy != null && request.NewBlock != BlockRegistry.Air && !Furniture.IsOpen(request.NewBlock) &&
                (playerOccupancy.AnyPlayerOccupies(request.Position, request.NewBlock, request.NewState) ||
                 Furniture.TryPartner(request.Position, request.NewBlock, out var partner, out _, request.NewState) &&
                 playerOccupancy.AnyPlayerOccupies(partner)))
            {
                command = null;
                return BlockMutationResult.Reject(BlockMutationRejectionReason.PlayerOccupied,
                    ChunkCoordinate.FromBlockPosition(request.Position, ResolveMutationChunkSize()),
                    "A player occupies this space.");
            }

            // The authority still compares the live block and state. A failed
            // replay (for example occupancy) must leave the undo available.
            var result = authority.TryCommit(request, out command);
            if (!result.Accepted) return result;
            if (restore) permitted.RemoveAt(index);
            if ((result.Change.PreviousState & LightSources.Generated) != 0)
            {
                permitted ??= fixtureRestores[sender] = new List<BlockMutationRequest>();
                // This network bound covers the full 50-edit Creative undo window.
                if (permitted.Count >= MaxPendingMutationRequests) permitted.RemoveAt(0);
                permitted.Add(new BlockMutationRequest(sender, result.Change.Reverse()));
            }
            return result;
        }

        BlockMutationAuthority ResolveMutationAuthority()
        {
            if (mutationAuthority == null || !MatchesCurrentWorld())
            {
                fixtureRestores.Clear();
                mutationAuthority = new BlockMutationAuthority(ResolveWorld(), ResolveRegistry(), CurrentBoundary);
            }

            return mutationAuthority;
        }

        VoxelWorld ResolveWorld()
        {
            ResolveWorldManager();
            if (worldManager == null)
                throw new InvalidOperationException("Multiplayer chunk authority has no bound world manager.");

            if (worldManager.World == null)
            {
                if (CurrentBoundary.MustRequestMutations)
                    throw new InvalidOperationException("Client chunk state must be received from the host before authoritative chunk operations.");

                worldManager.InitializeDefaultWorld();
            }

            return worldManager.World ?? throw new InvalidOperationException("Multiplayer chunk authority requires a voxel world.");
        }

        int ResolveMutationChunkSize()
        {
            return worldManager != null && worldManager.World != null
                ? worldManager.World.ChunkSize
                : 16;
        }

        BlockRegistry ResolveRegistry()
        {
            ResolveWorldManager();
            if (worldManager == null)
                throw new InvalidOperationException("Multiplayer chunk authority has no bound block registry.");

            if (worldManager.Registry == null)
            {
                if (CurrentBoundary.MustRequestMutations)
                    return BlockRegistry.Default;

                worldManager.InitializeDefaultWorld();
            }

            return worldManager.Registry ?? throw new InvalidOperationException("Multiplayer chunk authority requires a block registry.");
        }

        void ResolveReferences()
        {
            if (session == null)
                session = GetComponent<BlockiverseNetworkSession>();

            ResolveWorldManager();
        }

        void ResolveWorldManager()
        {
            if (worldManager != null)
                worldManager.ConfigureAuthoritySync(this);
        }

        bool IsActiveClientOnly()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            return networkManager != null &&
                   networkManager.IsListening &&
                   networkManager.IsClient &&
                   !networkManager.IsServer;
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

        void UnsubscribeNetworkCallbacks()
        {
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

            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(MutationRequestMessage, HandleMutationRequestMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(MutationDeltaMessage, HandleMutationDeltaMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(ChunkSnapshotMessage, HandleChunkSnapshotMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(ChunkSnapshotBatchMessage, HandleChunkSnapshotBatchMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(MutationResultMessage, HandleMutationResultMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(EnvironmentSnapshotMessage, HandleEnvironmentSnapshotMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(ResyncRequestMessage, HandleResyncRequestMessage);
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

            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(MutationRequestMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(MutationDeltaMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(ChunkSnapshotMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(ChunkSnapshotBatchMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(MutationResultMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(EnvironmentSnapshotMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(ResyncRequestMessage);
            messagesRegistered = false;
        }

        NetworkManager ResolveNetworkManager()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null)
                throw new InvalidOperationException("Multiplayer chunk authority requires a network session.");

            return networkManager;
        }

        NetworkManager ResolveNetworkManagerOrNull()
        {
            if (session == null)
                session = GetComponent<BlockiverseNetworkSession>();

            return session != null ? session.NetworkManager : null;
        }

        static void WriteBlockPosition(ref FastBufferWriter writer, BlockPosition position)
        {
            writer.WriteValueSafe(position.X);
            writer.WriteValueSafe(position.Y);
            writer.WriteValueSafe(position.Z);
        }

        static BlockPosition ReadBlockPosition(ref FastBufferReader reader)
        {
            reader.ReadValueSafe(out int x);
            reader.ReadValueSafe(out int y);
            reader.ReadValueSafe(out int z);
            return new BlockPosition(x, y, z);
        }

        static void WriteBlockChange(ref FastBufferWriter writer, BlockChange change)
        {
            WriteBlockPosition(ref writer, change.Position);
            writer.WriteValueSafe(change.PreviousBlock.Value);
            writer.WriteValueSafe(change.NewBlock.Value);
            writer.WriteValueSafe(change.PreviousState);
        }

        static uint NextChunkDeltaSequence(uint sequenceId)
        {
            using ProfilerMarker.AutoScope scope = TryApplyChunkDeltaMarker.Auto();
            uint nextSequenceId = sequenceId + 1;
            return nextSequenceId == 0 ? 1 : nextSequenceId;
        }

        static int BlockBatches(int count) => (count + SnapshotBatchMaxBlocks - 1) / SnapshotBatchMaxBlocks;

        void WriteWorldSnapshotHeader(
            ref FastBufferWriter writer,
            int changedBlockCount,
            uint snapshotId,
            int batchCount,
            int markerCount)
        {
            VoxelWorld world = ResolveWorld();
            WorldGenerationSettings settings = worldManager.Settings;
            int groundHeight = settings != null
                ? settings.GroundHeight
                : Math.Max(1, Math.Min(world.Bounds.Height - 1, world.Bounds.Height / 2));
            BlockPosition spawnPosition = settings != null
                ? settings.SpawnPosition
                : new BlockPosition(world.Bounds.Width / 2, Math.Min(world.Bounds.Height - 1, groundHeight + 1), world.Bounds.Depth / 2);

            WriteWorldSnapshotHeader(
                ref writer,
                new WorldSnapshotHeader(
                    worldManager.GenerationPreset,
                    world.Bounds.Width,
                    world.Bounds.Height,
                    world.Bounds.Depth,
                    world.ChunkSize,
                    world.Seed,
                    groundHeight,
                    spawnPosition,
                    chunkDeltaLog.LastSequenceId,
                    changedBlockCount,
                    snapshotId,
                    batchCount,
                    worldManager.GameMode,
                    markerCount,
                    BuildEnvironmentSnapshot(), world.CreationOptions));
        }

        public static void WriteWorldSnapshotHeader(ref FastBufferWriter writer, WorldSnapshotHeader header)
        {
            writer.WriteValueSafe((int)header.GenerationPreset);
            writer.WriteValueSafe(header.Width);
            writer.WriteValueSafe(header.Height);
            writer.WriteValueSafe(header.Depth);
            writer.WriteValueSafe(header.ChunkSize);
            writer.WriteValueSafe(header.Seed);
            writer.WriteValueSafe(header.GroundHeight);
            WriteBlockPosition(ref writer, header.SpawnPosition);
            writer.WriteValueSafe(header.HostDeltaSequence);
            writer.WriteValueSafe(header.ChangedBlockCount);
            writer.WriteValueSafe(header.SnapshotId);
            writer.WriteValueSafe(header.BatchCount);
            writer.WriteValueSafe((int)header.GameMode);
            writer.WriteValueSafe(header.MarkerCount);
            writer.WriteValueSafe(header.Options.Packed);
            WriteEnvironmentSnapshot(ref writer, header.Environment);
        }

        public static bool TryReadWorldSnapshotHeader(ref FastBufferReader reader, out WorldSnapshotHeader header)
        {
            header = default;

            // Bind the environment and all marker batches to this same sequence.
            if (reader.Length - reader.Position != WorldSnapshotHeaderBytes)
                return false;

            reader.ReadValueSafe(out int generationPreset);
            reader.ReadValueSafe(out int width);
            reader.ReadValueSafe(out int height);
            reader.ReadValueSafe(out int depth);
            reader.ReadValueSafe(out int chunkSize);
            reader.ReadValueSafe(out int seed);
            reader.ReadValueSafe(out int groundHeight);
            BlockPosition spawnPosition = ReadBlockPosition(ref reader);
            reader.ReadValueSafe(out uint hostDeltaSequence);
            reader.ReadValueSafe(out int changedBlockCount);
            reader.ReadValueSafe(out uint snapshotId);
            reader.ReadValueSafe(out int batchCount);
            reader.ReadValueSafe(out int gameMode);
            reader.ReadValueSafe(out int markerCount);
            reader.ReadValueSafe(out int packed);
            if (!WorldCreationOptions.TryDecode(packed, out var options)) return false;
            if (!TryReadEnvironmentSnapshot(ref reader, out var environment))
                return false;

            if ((gameMode != (int)WorldGameMode.Survival && gameMode != (int)WorldGameMode.Creative) ||
                generationPreset < 0 ||
                generationPreset > (int)CreativeWorldGenerationPreset.SurvivalGradedSettlements ||
                !WorldBounds.FitsRuntimeBudget(width, height, depth) ||
                chunkSize <= 0 || chunkSize > WorldConstants.ChunkSize ||
                groundHeight < 1 ||
                groundHeight >= height ||
                changedBlockCount < 0 ||
                changedBlockCount > width * height * depth ||
                markerCount < 0 || markerCount > width * height * depth ||
                batchCount != BlockBatches(changedBlockCount) + SimulationSnapshotCodec.Batches(markerCount))
            {
                return false;
            }

            var bounds = new WorldBounds(width, height, depth);
            if (!bounds.Contains(spawnPosition))
                return false;

            header = new WorldSnapshotHeader(
                (CreativeWorldGenerationPreset)generationPreset,
                width,
                height,
                depth,
                chunkSize,
                seed,
                groundHeight,
                spawnPosition,
                hostDeltaSequence,
                changedBlockCount,
                snapshotId,
                batchCount,
                (WorldGameMode)gameMode,
                markerCount,
                environment, options);
            return true;
        }

        public static void WriteEnvironmentSnapshot(ref FastBufferWriter writer, EnvironmentSnapshotState snapshot)
        {
            writer.WriteValueSafe((int)snapshot.WeatherState);
            writer.WriteValueSafe(snapshot.WeatherTicks);
            writer.WriteValueSafe(snapshot.WeatherRngState);
            writer.WriteValueSafe(snapshot.WorldTimeTicks);
            writer.WriteValueSafe(snapshot.NormalizedPhase);
            writer.WriteValueSafe(snapshot.TimeScale);
            writer.WriteValueSafe((int)snapshot.Calendar.Kind);
            writer.WriteValueSafe(snapshot.Calendar.Fraction);
            writer.WriteValueSafe((int)snapshot.Difficulty);
        }

        public static bool TryReadEnvironmentSnapshot(ref FastBufferReader reader, out EnvironmentSnapshotState snapshot)
        {
            snapshot = default;

            if (reader.Length - reader.Position != EnvironmentSnapshotBytes)
                return false;

            reader.ReadValueSafe(out int weatherState);
            reader.ReadValueSafe(out int weatherTicks);
            reader.ReadValueSafe(out uint weatherRngState);
            reader.ReadValueSafe(out long worldTimeTicks);
            reader.ReadValueSafe(out float phase);
            reader.ReadValueSafe(out float scale);
            reader.ReadValueSafe(out int calendar);
            reader.ReadValueSafe(out double fraction);
            reader.ReadValueSafe(out int difficulty);

            if (difficulty < 0 || difficulty > (int)WorldDifficulty.Hard ||
                weatherState < 0 ||
                weatherState > (int)WeatherState.Fog ||
                weatherTicks < 0 ||
                worldTimeTicks < 0)
            {
                return false;
            }

            snapshot = new EnvironmentSnapshotState(
                (WeatherState)weatherState,
                weatherTicks,
                weatherRngState,
                worldTimeTicks,
                phase,
                scale, (WorldCalendar)calendar, fraction, (WorldDifficulty)difficulty);
            if (snapshot.Calendar.IsValid) return true;
            snapshot = default;
            return false;
        }

        static ChunkDelta ReadMutationDelta(ref FastBufferReader reader, out ulong requestingClientId, out uint requestId)
        {
            reader.ReadValueSafe(out requestingClientId);
            reader.ReadValueSafe(out requestId);
            return ReadChunkDelta(ref reader);
        }

        static void WriteChunkCoordinate(ref FastBufferWriter writer, ChunkCoordinate chunk)
        {
            writer.WriteValueSafe(chunk.X);
            writer.WriteValueSafe(chunk.Y);
            writer.WriteValueSafe(chunk.Z);
        }

        static ChunkCoordinate ReadChunkCoordinate(ref FastBufferReader reader)
        {
            reader.ReadValueSafe(out int x);
            reader.ReadValueSafe(out int y);
            reader.ReadValueSafe(out int z);
            return new ChunkCoordinate(x, y, z);
        }

        static void WriteChunkDelta(ref FastBufferWriter writer, ChunkDelta delta)
        {
            writer.WriteValueSafe(delta.SequenceId);
            WriteChunkCoordinate(ref writer, delta.Chunk);
            WriteBlockChange(ref writer, delta.Change);
            // The current state can also come from a simulation update.
            writer.WriteValueSafe(delta.NewBlockState);
        }

        static ChunkDelta ReadChunkDelta(ref FastBufferReader reader)
        {
            reader.ReadValueSafe(out uint sequenceId);
            ChunkCoordinate chunk = ReadChunkCoordinate(ref reader);
            BlockChange change = ReadBlockChange(ref reader);
            return new ChunkDelta(sequenceId, chunk, change, change.NewState);
        }

        static BlockChange ReadBlockChange(ref FastBufferReader reader)
        {
            BlockPosition position = ReadBlockPosition(ref reader);
            reader.ReadValueSafe(out int previousBlock);
            reader.ReadValueSafe(out int newBlock);
            reader.ReadValueSafe(out int previousState);
            reader.ReadValueSafe(out int newState);
            return new BlockChange(position, new BlockId(previousBlock), new BlockId(newBlock), previousState, newState);
        }

        // Returns false (and a default request) when the payload carries negative block ids —
        // the BlockId constructor would throw inside the message pump otherwise.
        static bool TryReadMutationRequest(
            ulong requestingClientId,
            ref FastBufferReader reader,
            out uint requestId,
            out BlockMutationRequest request)
        {
            reader.ReadValueSafe(out requestId);
            BlockPosition position = ReadBlockPosition(ref reader);
            reader.ReadValueSafe(out int newBlock);
            reader.ReadValueSafe(out bool hasExpectedCurrentBlock);
            reader.ReadValueSafe(out int expectedCurrentBlock);

            reader.ReadValueSafe(out int expectedState);
            reader.ReadValueSafe(out int state);
            if (newBlock < 0 || (hasExpectedCurrentBlock && expectedCurrentBlock < 0) ||
                expectedState < -1 || (expectedState >= 0 && !hasExpectedCurrentBlock))
            {
                request = default;
                return false;
            }

            request = expectedState >= 0
                ? new BlockMutationRequest(requestingClientId, new BlockChange(position, new BlockId(expectedCurrentBlock),
                    new BlockId(newBlock), expectedState, state))
                : hasExpectedCurrentBlock
                ? new BlockMutationRequest(requestingClientId, position, new BlockId(newBlock), new BlockId(expectedCurrentBlock))
                : new BlockMutationRequest(requestingClientId, position, new BlockId(newBlock));
            return true;
        }

        // A client mutation request awaiting a host answer. The timestamp is measured against the
        // client's own recovery clock (advanced by TickChunkDeltaRecovery) rather than wall time,
        // so timeout behaviour is deterministic and testable without a live session.
        readonly struct PendingMutationRequest
        {
            public PendingMutationRequest(BlockMutationRequest request, float createdAtSeconds)
            {
                Request = request;
                CreatedAtSeconds = createdAtSeconds;
            }

            public BlockMutationRequest Request { get; }
            public float CreatedAtSeconds { get; }
        }

        readonly struct PendingChunkDeltaMessage
        {
            public PendingChunkDeltaMessage(ulong requestingClientId, uint requestId, ChunkDelta delta)
            {
                RequestingClientId = requestingClientId;
                RequestId = requestId;
                Delta = delta;
            }

            public ulong RequestingClientId { get; }
            public uint RequestId { get; }
            public ChunkDelta Delta { get; }
        }
    }
}
