using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Blockiverse.Core;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Networking
{
    /// <summary>
    /// Answers a join-secret challenge with the player's Meta identity proof. Implemented in
    /// Blockiverse.MetaPlatform (which may reference Networking; the reverse is layered out) and
    /// registered on <see cref="BlockiverseServerAuthGate.IdentityProofSource"/> at client boot.
    /// </summary>
    public interface IBlockiverseIdentityProofSource
    {
        /// <summary>Calls back with (metaUserId, nonce), or (0, null) when unavailable.</summary>
        void RequestProof(Action<ulong, string> completed);
    }

    /// <summary>
    /// Post-connect authentication gate. Lives on the network stack next to the other sync
    /// components and is inert until configured, so LAN sessions are byte-identical to before it
    /// existed. Two independent requirements compose:
    ///
    /// - A join secret ("are you invited"): the server sends a random nonce, the client answers
    ///   HMAC(secret, nonce || clientId) (see <see cref="BlockiverseServerAuthProtocol"/>), and
    ///   verification is constant-time. A fresh nonce prevents replay across joins. Use a
    ///   strong random secret and encrypted transport.
    /// - A platform identity ("who are you"): the client sends its Meta user id plus a one-shot
    ///   proof nonce from the Platform SDK; the server validates it against Meta's endpoint via
    ///   an injected validator, giving revocable per-account bans instead of a spoofable local
    ///   GUID.
    ///
    /// World state (late-join snapshots, survival channels) is withheld until authorization;
    /// clients that fail or stall are disconnected. The challenge is deliberately NOT in the
    /// connection-approval payload: approval is a single client-to-server message with no round
    /// trip, so a server nonce cannot reach the client before it, and a static signature over the
    /// predictable payload would be replayable.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlockiverseServerAuthGate : MonoBehaviour
    {
        const string ChallengeMessage = "Blockiverse.Auth.Challenge";
        const string ResponseMessage = "Blockiverse.Auth.Response";
        public const float DefaultResponseTimeoutSeconds = 10.0f;

        /// <summary>Disconnect reasons surfaced to the failing client.</summary>
        public const string ReasonPlayerHelloRequired = "PlayerHelloRequired";
        public const string ReasonSecretRequired = "ServerSecretRequired";
        public const string ReasonSecretRejected = "ServerSecretRejected";
        public const string ReasonIdentityRequired = "ServerIdentityRequired";
        public const string ReasonIdentityRejected = "ServerIdentityRejected";
        public const string ReasonBanned = "BannedFromServer";

        /// <summary>Server-side identity validation: (metaUserId, nonce, completed(valid)).
        /// May complete on any thread; the gate marshals back to the main thread.</summary>
        public delegate void IdentityValidator(ulong metaUserId, string nonce, Action<bool> completed);

        /// <summary>Client-side proof source, registered by the platform layer at boot.</summary>
        public static IBlockiverseIdentityProofSource IdentityProofSource;

        [SerializeField] BlockiverseNetworkSession session;

        string serverSecret = string.Empty;
        bool serverRequiresSecret;
        bool serverRequiresIdentity;
        IdentityValidator identityValidator;
        Func<string, bool> identityBanCheck;
        float responseTimeoutSeconds = DefaultResponseTimeoutSeconds;
        string clientSecret = string.Empty;
        public bool AnsweredSecretChallenge { get; private set; }
        Func<string, bool> playerAccessCheck;
        byte[] activeClientChallenge;
        bool answeredChallenge;

        sealed class PendingChallenge
        {
            public byte[] Nonce;
            public double Deadline;
            public bool AwaitingIdentityValidation;
            public bool AwaitingPlayerHello;
            public ulong ClaimedMetaUserId;
        }

        readonly Dictionary<ulong, PendingChallenge> pendingByClientId = new();
        readonly HashSet<ulong> authorizedClientIds = new();
        readonly Dictionary<ulong, ulong> metaUserIdByClientId = new();
        readonly ConcurrentQueue<Action> mainThreadActions = new();
        NetworkManager subscribedNetworkManager;
        bool messagesRegistered;

        /// <summary>Raised on the server when a client completes the challenge.</summary>
        public event Action<ulong> ClientAuthorized;

        // Inventory may request a PlayerHello before general access. Gameplay, avatar equipment
        // and chunk broadcasts still require ClientAuthorized.
        internal event Action<ulong> PlayerHelloReady;
        internal bool RequiresPlayerAccess => playerAccessCheck != null;

        bool guidEnrollment;
        internal bool RequiresStarterEnrollment => GateActive;

        public void ConfigurePlayerAccess(Func<string, bool> isAllowed, bool hasAllowlist = false)
        {
            playerAccessCheck = isAllowed ?? throw new ArgumentNullException(nameof(isAllowed));
            guidEnrollment = hasAllowlist;
        }

        /// <summary>Operator-side configuration. A required check must be usable.</summary>
        public void ConfigureServer(string secret, bool required, float timeoutSeconds = DefaultResponseTimeoutSeconds)
        {
            if (required && string.IsNullOrWhiteSpace(secret))
                throw new ArgumentException("A join secret is required.", nameof(secret));
            if (!float.IsFinite(timeoutSeconds) || timeoutSeconds <= 0)
                throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));

            serverSecret = secret ?? string.Empty;
            serverRequiresSecret = required;
            responseTimeoutSeconds = Mathf.Max(1.0f, timeoutSeconds);
        }

        /// <summary>
        /// Requires clients to prove a Meta account. The validator calls Meta's nonce-validation
        /// endpoint; the ban check (id form "meta:&lt;userId&gt;") runs after a valid proof so a
        /// banned account is named as banned, not as invalid.
        /// </summary>
        public void ConfigureIdentityRequirement(
            bool required, IdentityValidator validator, Func<string, bool> banCheck = null)
        {
            if (required && validator == null)
                throw new ArgumentNullException(nameof(validator));
            serverRequiresIdentity = required;
            identityValidator = validator;
            identityBanCheck = banCheck;
        }

        /// <summary>The secret this client presents when challenged. Empty means "none".</summary>
        public void ConfigureClientSecret(string secret)
        {
            clientSecret = secret ?? string.Empty;
        }

        bool RequiresChallenge => serverRequiresSecret || serverRequiresIdentity;
        bool GateActive => RequiresChallenge || RequiresPlayerAccess;

        /// <summary>
        /// True when this client may receive world state. Always true while the gate is disabled,
        /// so existing callers need no knowledge of whether a secret is configured.
        /// </summary>
        public bool IsClientAuthorized(ulong clientId) =>
            !GateActive || authorizedClientIds.Contains(clientId);

        internal bool MaySubmitPlayerHello(ulong clientId) =>
            IsClientAuthorized(clientId) || (pendingByClientId.TryGetValue(clientId, out PendingChallenge pending) &&
                pending.AwaitingPlayerHello && pending.Deadline > Time.unscaledTimeAsDouble);

        internal bool AdmitPlayer(ulong clientId, string guid)
        {
            if (!RequiresPlayerAccess)
                return IsClientAuthorized(clientId);
            if (!pendingByClientId.TryGetValue(clientId, out PendingChallenge pending) ||
                !pending.AwaitingPlayerHello || pending.Deadline <= Time.unscaledTimeAsDouble)
                return false;

            if (!playerAccessCheck(guid))
            {
                Reject(ResolveNetworkManagerOrNull(), clientId, ReasonBanned, "not permitted by the server's access lists");
                return false;
            }
            Authorize(clientId);
            return true;
        }

        // Called after AdmitPlayer. A shared join secret or a ban check alone
        // does not enroll a player for world-persistent starter items.
        internal string StarterPrincipal(ulong clientId, string guid)
        {
            if (!IsClientAuthorized(clientId)) return null;
            if (TryGetMetaUserId(clientId, out ulong verified) && verified != 0)
                return $"meta:{verified}";
            if (serverRequiresIdentity || !guidEnrollment ||
                !Guid.TryParseExact(guid, "N", out var player) || player == Guid.Empty ||
                !playerAccessCheck(guid)) return null;
            return $"enrolled:{player:N}";
        }

        /// <summary>Verified Meta user id for an authorized client, when identity is required.</summary>
        public bool TryGetMetaUserId(ulong clientId, out ulong metaUserId) =>
            metaUserIdByClientId.TryGetValue(clientId, out metaUserId) && IsClientAuthorized(clientId);

        void Awake()
        {
            if (session == null)
                session = GetComponent<BlockiverseNetworkSession>();
        }

        void OnDestroy() => Unsubscribe();

        void Update()
        {
            EnsureSubscribed();
            RegisterMessageHandlers();

            while (mainThreadActions.TryDequeue(out Action action))
                action();

            ExpireUnansweredChallenges();
        }

        NetworkManager ResolveNetworkManagerOrNull()
        {
            if (session == null)
                session = GetComponent<BlockiverseNetworkSession>();

            return session != null ? session.NetworkManager : null;
        }

        void EnsureSubscribed()
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || subscribedNetworkManager == networkManager)
                return;

            Unsubscribe();
            subscribedNetworkManager = networkManager;
            subscribedNetworkManager.OnClientConnectedCallback += HandleClientConnected;
            subscribedNetworkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            subscribedNetworkManager.OnServerStopped += HandleSessionStopped;
            subscribedNetworkManager.OnClientStopped += HandleSessionStopped;
        }

        void Unsubscribe()
        {
            HandleSessionStopped(false);

            if (subscribedNetworkManager == null)
                return;

            subscribedNetworkManager.OnClientConnectedCallback -= HandleClientConnected;
            subscribedNetworkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            subscribedNetworkManager.OnServerStopped -= HandleSessionStopped;
            subscribedNetworkManager.OnClientStopped -= HandleSessionStopped;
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

            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(ChallengeMessage, HandleChallengeMessage);
            networkManager.CustomMessagingManager.RegisterNamedMessageHandler(ResponseMessage, HandleResponseMessage);
            messagesRegistered = true;
        }

        void UnregisterMessageHandlers()
        {
            if (!messagesRegistered)
                return;

            messagesRegistered = false;

            if (subscribedNetworkManager == null || subscribedNetworkManager.CustomMessagingManager == null)
                return;

            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(ChallengeMessage);
            subscribedNetworkManager.CustomMessagingManager.UnregisterNamedMessageHandler(ResponseMessage);
        }

        void HandleClientConnected(ulong clientId)
        {
            RegisterMessageHandlers();

            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || !networkManager.IsServer)
                return;

            // A host's own local client is the operator; challenging it would be a lock on the
            // inside of the front door.
            if (clientId == networkManager.LocalClientId)
            {
                authorizedClientIds.Add(clientId);
                return;
            }

            if (!GateActive)
            {
                authorizedClientIds.Add(clientId);
                ClientAuthorized?.Invoke(clientId);
                return;
            }

            var pending = new PendingChallenge
            {
                Nonce = RequiresChallenge ? BlockiverseServerAuthProtocol.CreateNonce() : null,
                Deadline = Time.unscaledTimeAsDouble + responseTimeoutSeconds,
            };
            pendingByClientId[clientId] = pending;

            if (!RequiresChallenge)
            {
                CompleteChallenge(clientId, pending);
                return;
            }
            int flags = (serverRequiresSecret ? BlockiverseJoinWireCodec.SecretRequired : 0) |
                        (serverRequiresIdentity ? BlockiverseJoinWireCodec.IdentityRequired : 0);

            using var writer = new FastBufferWriter(BlockiverseJoinWireCodec.ChallengeBytes, Unity.Collections.Allocator.Temp);
            writer.WriteValueSafe(flags);
            writer.WriteValueSafe(BlockiverseServerAuthProtocol.NonceBytes);
            foreach (byte b in pending.Nonce)
                writer.WriteByteSafe(b);
            networkManager.CustomMessagingManager.SendNamedMessage(ChallengeMessage, clientId, writer);
        }

        void HandleClientDisconnected(ulong clientId)
        {
            pendingByClientId.Remove(clientId);
            authorizedClientIds.Remove(clientId);
            metaUserIdByClientId.Remove(clientId);
        }

        void HandleSessionStopped(bool _)
        {
            activeClientChallenge = null;
            answeredChallenge = false;
            AnsweredSecretChallenge = false;
            pendingByClientId.Clear();
            authorizedClientIds.Clear();
            metaUserIdByClientId.Clear();
            UnregisterMessageHandlers();
        }

        void HandleChallengeMessage(ulong senderClientId, FastBufferReader reader)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();

            if (networkManager == null || networkManager.IsServer || senderClientId != NetworkManager.ServerClientId ||
                activeClientChallenge != null || !BlockiverseJoinWireCodec.TryReadChallenge(reader, out int flags, out byte[] nonce))
                return;

            activeClientChallenge = nonce;
            bool secretWanted = (flags & BlockiverseJoinWireCodec.SecretRequired) != 0;
            bool identityWanted = (flags & BlockiverseJoinWireCodec.IdentityRequired) != 0;

            if (identityWanted && IdentityProofSource != null)
            {
                // Proof fetch is a Platform SDK round trip; answer when it lands. The source may
                // call back off the main thread, so the send is queued rather than direct.
                ulong localClientId = networkManager.LocalClientId;
                IdentityProofSource.RequestProof((metaUserId, proofNonce) =>
                    mainThreadActions.Enqueue(() =>
                        SendChallengeResponse(nonce, localClientId, secretWanted, metaUserId, proofNonce)));
                return;
            }

            SendChallengeResponse(nonce, networkManager.LocalClientId, secretWanted, 0, null);
        }

        void SendChallengeResponse(byte[] nonce, ulong localClientId, bool secretWanted, ulong metaUserId, string proofNonce)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || !networkManager.IsListening || networkManager.LocalClientId != localClientId ||
                !ReferenceEquals(nonce, activeClientChallenge) || answeredChallenge || networkManager.CustomMessagingManager == null)
                return;

            answeredChallenge = true;
            byte[] secretResponse = secretWanted
                ? BlockiverseServerAuthProtocol.ComputeResponse(clientSecret, nonce, localClientId)
                : null;

            AnsweredSecretChallenge = secretResponse != null;
            using var writer = new FastBufferWriter(BlockiverseJoinWireCodec.MaxResponseBytes, Unity.Collections.Allocator.Temp);
            if (secretResponse == null)
            {
                // No secret configured on this client. An explicit zero-length answer lets the
                // server name the real problem (secret REQUIRED) instead of timing the client out
                // into a generic disconnect.
                writer.WriteValueSafe(0);
            }
            else
            {
                writer.WriteValueSafe(secretResponse.Length);
                foreach (byte b in secretResponse)
                    writer.WriteByteSafe(b);
            }

            bool hasIdentity = metaUserId != 0 && !string.IsNullOrWhiteSpace(proofNonce) &&
                               proofNonce.Length <= BlockiverseJoinWireCodec.MaxIdentityNonceChars;
            writer.WriteValueSafe(hasIdentity);
            if (hasIdentity)
            {
                writer.WriteValueSafe(metaUserId);
                writer.WriteValueSafe(proofNonce);
            }

            networkManager.CustomMessagingManager.SendNamedMessage(
                ResponseMessage, NetworkManager.ServerClientId, writer);
        }

        void HandleResponseMessage(ulong senderClientId, FastBufferReader reader)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || !networkManager.IsServer)
                return;

            if (!pendingByClientId.TryGetValue(senderClientId, out PendingChallenge pending) ||
                pending.AwaitingIdentityValidation || pending.AwaitingPlayerHello || pending.Deadline <= Time.unscaledTimeAsDouble)
                return;

            if (!BlockiverseJoinWireCodec.TryReadResponse(reader, out byte[] response, out ulong metaUserId, out string proofNonce))
            {
                Reject(networkManager, senderClientId, serverRequiresSecret ? ReasonSecretRejected : ReasonIdentityRejected,
                    "sent an invalid join response");
                return;
            }
            if (serverRequiresSecret && !BlockiverseServerAuthProtocol.VerifyResponse(
                    serverSecret, pending.Nonce, senderClientId, response))
            {
                Reject(networkManager, senderClientId, response == null ? ReasonSecretRequired : ReasonSecretRejected,
                    "did not provide a valid join secret");
                return;
            }

            if (!serverRequiresIdentity)
            {
                CompleteChallenge(senderClientId, pending);
                return;
            }
            if (metaUserId == 0)
            {
                Reject(networkManager, senderClientId, ReasonIdentityRequired, "presented no platform identity proof");
                return;
            }

            pending.AwaitingIdentityValidation = true;
            pending.ClaimedMetaUserId = metaUserId;

            // The validator's HTTP round trip may finish on any thread and after the client
            // disconnected; the queued completion re-checks pending state on the main thread.
            identityValidator(metaUserId, proofNonce, valid =>
                mainThreadActions.Enqueue(() => CompleteIdentityValidation(senderClientId, pending, valid)));
        }

        void CompleteIdentityValidation(ulong clientId, PendingChallenge expected, bool valid)
        {
            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || !networkManager.IsServer)
                return;

            if (!pendingByClientId.TryGetValue(clientId, out PendingChallenge pending) ||
                !ReferenceEquals(pending, expected) || pending.Deadline <= Time.unscaledTimeAsDouble ||
                !pending.AwaitingIdentityValidation)
            {
                return;
            }

            pending.AwaitingIdentityValidation = false;
            if (!valid)
            {
                Reject(networkManager, clientId, ReasonIdentityRejected,
                    "presented an invalid identity proof");
                return;
            }

            if (identityBanCheck != null && identityBanCheck($"meta:{pending.ClaimedMetaUserId}"))
            {
                Reject(networkManager, clientId, ReasonBanned,
                    "is banned");
                return;
            }

            CompleteChallenge(clientId, pending);
        }

        void CompleteChallenge(ulong clientId, PendingChallenge pending)
        {
            if (RequiresPlayerAccess)
            {
                pending.AwaitingPlayerHello = true;
                pending.Deadline = Time.unscaledTimeAsDouble + responseTimeoutSeconds;
            }
            else
                Authorize(clientId);

            PlayerHelloReady?.Invoke(clientId);
        }

        void Authorize(ulong clientId)
        {
            if (!pendingByClientId.Remove(clientId, out PendingChallenge pending))
                return;
            if (pending.ClaimedMetaUserId != 0)
                metaUserIdByClientId[clientId] = pending.ClaimedMetaUserId;
            authorizedClientIds.Add(clientId);
            BlockiverseLog.Info(
                BlockiverseLogCategory.Networking,
                $"Client {clientId} passed the join challenge.");
            ClientAuthorized?.Invoke(clientId);
        }

        void ExpireUnansweredChallenges()
        {
            if (pendingByClientId.Count == 0)
                return;

            NetworkManager networkManager = ResolveNetworkManagerOrNull();
            if (networkManager == null || !networkManager.IsServer)
                return;

            double now = Time.unscaledTimeAsDouble;
            List<ulong> expired = null;
            foreach (KeyValuePair<ulong, PendingChallenge> entry in pendingByClientId)
            {
                if (entry.Value.Deadline <= now)
                    (expired ??= new List<ulong>()).Add(entry.Key);
            }

            if (expired == null)
                return;

            foreach (ulong clientId in expired)
            {
                Reject(networkManager, clientId,
                    pendingByClientId[clientId].AwaitingPlayerHello ? ReasonPlayerHelloRequired :
                    serverRequiresSecret ? ReasonSecretRequired : ReasonIdentityRequired,
                    "did not answer the join challenge in time");
            }
        }

        void Reject(NetworkManager networkManager, ulong clientId, string reason, string detail)
        {
            pendingByClientId.Remove(clientId);
            BlockiverseLog.Warning(
                BlockiverseLogCategory.Networking,
                $"Disconnecting client {clientId}: {detail}.");
            networkManager.DisconnectClient(clientId, reason);
        }
    }
}
