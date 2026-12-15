using System;
using System.Collections.Generic;
using Blockiverse.Networking;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.MetaAvatars
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject))]
    public sealed class MetaAvatarStreamRelay : NetworkBehaviour
    {
        [SerializeField] BlockiverseMetaAvatarPresenter remotePresenter;
        [SerializeField] float streamSendRateHz = 15.0f;

        // Do not put a profile ID in a public NetworkVariable. NGO synchronizes variables
        // before the dedicated server's admission checks have run.
        BlockiverseServerAuthGate gate;
        ulong requestedProfile;
        ulong approvedProfile;
        ulong sentProfile;
        readonly PerClientRequestRateLimiter streamRate = new(20 * MetaAvatarStreamMessage.MaxFragments, 1d);

        BlockiverseNetworkAvatarRig ownerNetworkFallbackRig;
        readonly List<MetaAvatarStreamMessage> _sendBuffer = new();
        readonly MetaAvatarStreamReassembler _reassembler = new();
        double nextSendTime;
        uint localFrameSequence;
        double nextOversizeWarningTime;
        double LastRemoteStreamTime;

        const double OversizeWarningIntervalSeconds = 5.0;

        void Awake()
        {
            if (remotePresenter == null)
                remotePresenter = GetComponent<BlockiverseMetaAvatarPresenter>();
            ownerNetworkFallbackRig = GetComponent<BlockiverseNetworkAvatarRig>();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            gate = IsServer ? NetworkManager.GetComponent<BlockiverseServerAuthGate>() : null;
            if (gate != null)
                gate.ClientAuthorized += HandleAuthorized;
            if (!IsOwner && IsClient)
                ApplyOwnerMetaUserId(approvedProfile);
        }

        public override void OnNetworkDespawn()
        {
            if (gate != null)
                gate.ClientAuthorized -= HandleAuthorized;
            gate = null;
            requestedProfile = approvedProfile = 0;
            sentProfile = 0;
            nextSendTime = 0d;
            _sendBuffer.Clear();
            if (remotePresenter != null)
                remotePresenter.ConfigureRemoteUserAvatar(0);
            LastRemoteStreamTime = 0d;
            streamRate.Clear();
            _reassembler.Clear();
            base.OnNetworkDespawn();
        }

        protected override void OnSynchronize<T>(ref BufferSerializer<T> serializer)
        {
            ulong initial = serializer.IsWriter && IsAdmitted(m_TargetIdBeingSynchronized) ? approvedProfile : 0UL;
            serializer.SerializeValue(ref initial);
            if (serializer.IsReader)
                approvedProfile = initial;
        }

        bool IsAdmitted(ulong id) => gate == null || gate.IsClientAuthorized(id);

        bool IsRecipient(ulong id) => id != OwnerClientId && IsAdmitted(id) &&
            (id == Unity.Netcode.NetworkManager.ServerClientId ? IsClient : NetworkObject.IsNetworkVisibleTo(id));

        void HandleAuthorized(ulong id)
        {
            if (id == OwnerClientId)
                PublishProfile();
            else if (approvedProfile != 0 && IsRecipient(id))
                ReceiveProfileRpc(approvedProfile, RpcTarget.Single(id, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitProfileRpc(ulong userId)
        {
            if (requestedProfile != 0 || userId == 0)
                return;
            requestedProfile = userId;
            PublishProfile();
        }

        void PublishProfile()
        {
            if (approvedProfile != 0 || requestedProfile == 0 || !IsAdmitted(OwnerClientId))
                return;
            if (gate != null && gate.TryGetMetaUserId(OwnerClientId, out ulong verified) && verified != requestedProfile)
                return;

            approvedProfile = requestedProfile;
            foreach (ulong id in NetworkManager.ConnectedClientsIds)
            {
                if (IsRecipient(id))
                    ReceiveProfileRpc(approvedProfile, RpcTarget.Single(id, RpcTargetUse.Temp));
            }
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void ReceiveProfileRpc(ulong id, RpcParams rpcParams = default)
        {
            approvedProfile = id;
            ApplyOwnerMetaUserId(id);
        }

        void ApplyOwnerMetaUserId(ulong userId)
        {
            if (userId == 0)
                return;

            if (remotePresenter == null)
                remotePresenter = GetComponent<BlockiverseMetaAvatarPresenter>();
            if (remotePresenter != null)
                remotePresenter.ConfigureRemoteUserAvatar(userId);
        }

        public override void OnDestroy()
        {
            if (gate != null)
                gate.ClientAuthorized -= HandleAuthorized;
            _reassembler.Clear();
            base.OnDestroy();
        }

        void LateUpdate()
        {
            if (!IsSpawned)
                return;

            if (!IsOwner)
            {
                if (LastRemoteStreamTime > 0.0)
                {
                    double now = Time.unscaledTimeAsDouble;
                    bool streamStale = (now - LastRemoteStreamTime) > 3.0;
                    if (ownerNetworkFallbackRig != null)
                        ownerNetworkFallbackRig.SetStreamStale(streamStale);
                }
                return;
            }

            if (ownerNetworkFallbackRig == null || NetworkManager == null)
                return;

            // A preview rig in an additive scene must never supply the player's profile or poses.
            var presenter = BlockiverseMetaAvatarPresenter.LocalFor(ownerNetworkFallbackRig.TrackingRoot);
            ownerNetworkFallbackRig.ConfigureFallbackProxy(true);
            ownerNetworkFallbackRig.ConfigureFirstPersonFallbackVisuals(false);
            ownerNetworkFallbackRig.SetMetaAvatarAvailable(presenter != null && presenter.AvatarReady);

            double nowLocal = Time.unscaledTimeAsDouble;
            if (presenter == null || nowLocal < nextSendTime)
                return;
            nextSendTime = nowLocal + (streamSendRateHz > 0f ? 1.0 / streamSendRateHz : 0.0);

            // Default avatars may stream before a profile is available. A different
            // account must start a new session to publish under its own identity.
            if (presenter.TryGetLocalMetaUserId(out var userId))
            {
                if (sentProfile != 0 && sentProfile != userId)
                    return;
                if (sentProfile == 0 && userId != 0)
                {
                    sentProfile = userId;
                    SubmitProfileRpc(userId);
                }
            }
            else if (sentProfile != 0)
                return;

            if (!presenter.TryRecordLocalStream(out byte[] streamData) ||
                streamData == null ||
                streamData.Length == 0)
            {
                // Empty captures are normal (avatar not rendering yet): nothing to send.
                return;
            }

            if (streamData.Length > MetaAvatarStreamMessage.MaxStreamBytes)
            {
                if (nowLocal >= nextOversizeWarningTime)
                {
                    nextOversizeWarningTime = nowLocal + OversizeWarningIntervalSeconds;
                    Debug.LogWarning($"[MetaAvatarStreamRelay] Dropping avatar stream of {streamData.Length} bytes (exceeds MaxStreamBytes={MetaAvatarStreamMessage.MaxStreamBytes}).");
                }

                return;
            }

            unchecked
            {
                localFrameSequence++;
            }

            int fragmentCount = MetaAvatarStreamReassembler.Fragment(
                OwnerClientId, nowLocal, localFrameSequence, streamData, _sendBuffer);
            if (fragmentCount == 0)
                return;

            for (int i = 0; i < _sendBuffer.Count; i++)
                SubmitAvatarStreamRpc(_sendBuffer[i]);
        }

        // InvokePermission.Owner preserves the old [ServerRpc] default (which required
        // ownership): only the player this relay belongs to may push its avatar stream.
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitAvatarStreamRpc(MetaAvatarStreamMessage message)
        {
            if (!message.HasValidPayload || !IsAdmitted(OwnerClientId) ||
                !streamRate.TryConsume(OwnerClientId, Time.unscaledTimeAsDouble))
                return;

            // Re-stamp the sender id server-side: a modified client could spoof any identity.
            // Reconstruct so the fragment routing fields are preserved unchanged.
            var stamped = new MetaAvatarStreamMessage(
                OwnerClientId,
                message.SentTime,
                message.FrameSequence,
                message.FragmentIndex,
                message.FragmentCount,
                message.Payload);

            foreach (ulong id in NetworkManager.ConnectedClientsIds)
            {
                if (IsRecipient(id))
                    ReceiveAvatarStreamRpc(stamped, RpcTarget.Single(id, RpcTargetUse.Temp));
            }
        }

        [Rpc(SendTo.SpecifiedInParams, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        void ReceiveAvatarStreamRpc(MetaAvatarStreamMessage message, RpcParams rpcParams = default)
        {
            if (!message.HasValidPayload)
                return;

            if (IsOwner || (NetworkManager != null && message.SenderClientId == NetworkManager.LocalClientId))
                return;

            if (!_reassembler.TryReassemble(message, out byte[] complete, out _))
                return;

            // Stored for Step 12 (staleness/hiding). Stamp receiver-local time: the
            // message's SentTime is the sender's process clock, which is unrelated to
            // this peer's clock, so comparing it against our unscaled time would mark
            // healthy streams stale (or mask stopped ones) by the uptime difference.
            LastRemoteStreamTime = Time.unscaledTimeAsDouble;
            if (ownerNetworkFallbackRig != null)
                ownerNetworkFallbackRig.SetStreamStale(false);

            // Availability is NOT forced true here: ApplyRemoteStream -> RefreshAvatarState
            // asks the provider, which also requires the entity to be renderable. Forcing it
            // used to hide the proxy while the entity had no drawable model yet, leaving the
            // remote player invisible.
            if (remotePresenter == null)
                remotePresenter = GetComponent<BlockiverseMetaAvatarPresenter>();
            if (remotePresenter != null)
                remotePresenter.ApplyRemoteStream(complete);
        }

    }
}
