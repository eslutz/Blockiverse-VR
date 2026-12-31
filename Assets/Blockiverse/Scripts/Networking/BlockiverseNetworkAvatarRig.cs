using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Networking
{
    // Used in two modes:
    // - On the local XR rig prefab as an unspawned pose/fallback-avatar proxy; do not add a
    //   NetworkObject to BlockiverseXRRig just to satisfy the NetworkBehaviour base type.
    // - On the spawned network player prefab with a NetworkObject, where RPC pose relay runs.
    [DisallowMultipleComponent]
    public sealed class BlockiverseNetworkAvatarRig : NetworkBehaviour
    {
        const string FallbackRootName = "Fallback Proxy Avatar";
        const string HeadAnchorName = "Fallback Head Anchor";
        const string LeftHandAnchorName = "Fallback Left Hand Anchor";
        const string RightHandAnchorName = "Fallback Right Hand Anchor";
        const string LeftHandVisualName = "Fallback Left Hand";
        const string RightHandVisualName = "Fallback Right Hand";
        const string CameraOffsetName = "Camera Offset";
        const string LeftControllerName = "Left Controller";
        const string RightControllerName = "Right Controller";

        // The shadow body: a full articulated block body (head, torso, arms, hands, legs) that is
        // never seen directly â€” every renderer under it is ShadowsOnly â€” and exists so the player
        // casts a body-shaped shadow in BOTH avatar modes (Eric's design, 2026-08-24). The Meta
        // avatar cannot cast (its shaders have no ShadowCaster pass), and the visible proxy is
        // just hands in first person; this rig is the one silhouette both modes share.
        const string ShadowBodyRootName = "Shadow Body";
        const string ShadowHeadName = "Shadow Head";
        const string ShadowTorsoName = "Shadow Torso";
        const string ShadowLeftArmName = "Shadow Left Arm";
        const string ShadowRightArmName = "Shadow Right Arm";
        const string ShadowLeftForearmName = "Shadow Left Forearm";
        const string ShadowRightForearmName = "Shadow Right Forearm";
        const string ShadowLeftHandName = "Shadow Left Hand";
        const string ShadowRightHandName = "Shadow Right Hand";
        const string ShadowLeftLegName = "Shadow Left Leg";
        const string ShadowRightLegName = "Shadow Right Leg";

        static readonly Vector3 DefaultHeadLocalPosition = new(0.0f, 1.62f, 0.0f);
        static readonly Vector3 DefaultLeftHandLocalPosition = new(-0.38f, 1.18f, 0.28f);
        static readonly Vector3 DefaultRightHandLocalPosition = new(0.38f, 1.18f, 0.28f);

        [SerializeField] bool fallbackProxyEnabled = true;
        [SerializeField] bool firstPersonFallbackVisualsEnabled;
        [SerializeField] bool firstPersonFallbackVisualsSuppressed;
        [SerializeField] bool metaAvatarAvailable;
        [SerializeField] float poseSendRateHz = 30.0f;
        [SerializeField] float remotePoseInterpolationSpeed = 18.0f;
        [SerializeField] float stalenessThreshold = 3.0f;
        [SerializeField] Transform rootTrackingSource;
        [SerializeField] Transform headTrackingSource;
        [SerializeField] Transform leftHandTrackingSource;
        [SerializeField] Transform rightHandTrackingSource;
        [SerializeField] Transform fallbackRoot;
        [SerializeField] Transform headAnchor;
        [SerializeField] Transform leftHandAnchor;
        [SerializeField] Transform rightHandAnchor;
        // One colour for every player, deliberately. There used to be an owner/remote split, but
        // it disambiguated nothing: your own hands are always the pair attached to your view, and
        // you only ever see someone else's from across the room. A warm tone reads as a hand; the
        // blue that the owner half used did not.
        [SerializeField] Color fallbackColor = new(0.94f, 0.62f, 0.22f, 1.0f);

        Renderer[] fallbackRenderers = Array.Empty<Renderer>();
        Material fallbackMaterial;
        TrackedBlockBody peerBody;

        // Runtime-ensured (found or created by name), like the proxy children â€” not serialized,
        // so EXISTING prefabs pick the body up without an edit. A fresh bootstrapper regeneration
        // does bake the parts into the prefab (its Configure* calls run the ensure at authoring
        // time); that is fine â€” generated prefab, and the ensure path re-finds baked parts by
        // name, re-asserting ShadowsOnly and the material rather than duplicating them.
        Transform shadowBodyRoot;
        Transform shadowHead;
        Transform shadowTorso;
        Transform shadowLeftArm;
        Transform shadowRightArm;
        Transform shadowLeftForearm;
        Transform shadowRightForearm;
        Transform shadowLeftHand;
        Transform shadowRightHand;
        Transform shadowLeftLeg;
        Transform shadowRightLeg;
        Renderer[] shadowBodyRenderers = Array.Empty<Renderer>();
        uint nextPoseSequence = 1;
        uint lastAppliedPoseSequence;
        AvatarPose targetRemotePose = AvatarPose.Default;
        AvatarPose smoothedRemotePose = AvatarPose.Default;
        bool hasRemotePose;
        // Keep sending, admission and contact freshness on the same unscaled clock.
        Func<double> poseTimeProvider = null;
        double PoseTimeSeconds => poseTimeProvider?.Invoke() ?? Time.unscaledTimeAsDouble;
        float nextPoseSendTime;
        readonly PerClientRequestRateLimiter poseRate = new(60, 1d);

        internal struct EquippedTool : INetworkSerializable
        {
            public FixedString64Bytes Id, OtherId;
            public bool OtherHidden, Empty, OtherEmpty;
            public bool Left;
            public bool Hidden;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Id);
                serializer.SerializeValue(ref OtherId);
                serializer.SerializeValue(ref OtherHidden);
                serializer.SerializeValue(ref Empty);
                serializer.SerializeValue(ref OtherEmpty);
                serializer.SerializeValue(ref Left);
                serializer.SerializeValue(ref Hidden);
            }
        }

        EquippedTool equippedTool;
        MultiplayerSurvivalSync survivalSync;
        BlockiverseServerAuthGate authGate;
        const byte LeftTracked = 1, RightTracked = 2;
        byte remoteTrackedHands;
        float remoteBodyHeight;
        CharacterController localBody;
        int requestedToolSlot = -1, requestedOtherSlot = -1;
        int lastOtherSlot = int.MinValue;
        ulong lastEquipmentRevision, lastSelectionGeneration;
        bool requestedOtherHidden, lastOtherHidden;
        bool requestedToolLeft, requestedToolHidden;
        int lastSentToolSlot = int.MinValue;
        bool lastSentToolLeft, lastSentToolHidden;

        public static event Action<BlockiverseNetworkAvatarRig> RemoteClientRigSpawned;
        public event Action RigDespawned;
        public event Action<AvatarPose> RemotePoseAccepted;
        public string EquippedToolId { get; private set; }
        public bool EquippedToolIsLeft => equippedTool.Left;
        public bool EquippedToolHidden => equippedTool.Hidden;
        public string OtherToolId { get; private set; }
        public bool OtherToolHidden => equippedTool.OtherHidden;
        public bool EquippedLanternEmpty => equippedTool.Empty;
        public bool OtherLanternEmpty => equippedTool.OtherEmpty;
        bool RemotePoseExpired => (float)PoseTimeSeconds - LastRemotePoseTime > stalenessThreshold;
        public bool HasFreshRemotePose => hasRemotePose && !IsPoseStale && !RemotePoseExpired;

        public bool FallbackProxyEnabled => fallbackProxyEnabled;
        public bool FirstPersonFallbackVisualsEnabled => firstPersonFallbackVisualsEnabled;
        public bool FirstPersonFallbackVisualsSuppressed => firstPersonFallbackVisualsSuppressed;
        public bool MetaAvatarAvailable => metaAvatarAvailable;
        public bool IsUsingFallbackProxy { get; private set; }
        public bool FallbackRenderersVisible { get; private set; }
        public float RemotePoseInterpolationSpeed => remotePoseInterpolationSpeed;
        public Transform FallbackRoot => fallbackRoot;
        public Transform TrackingRoot => rootTrackingSource;
        public Transform HeadAnchor => headAnchor;
        // A single skinned avatar can have both hands in the same draw. The
        // provider consumes one exposure while separate held meshes retain both.
        public float GripExposure { get; private set; } = 1f;

        public Color GripRadiance { get; private set; }
        public void SetGripExposure(float sky, float local, Color radiance = default)
        {
            GripRadiance = radiance;
            GripExposure = Mathf.Clamp(sky + 2f * local, .1f, 2f);
        }

        public Transform LeftHandAnchor => leftHandAnchor;
        public Transform RightHandAnchor => rightHandAnchor;
        public Transform ShadowBodyRoot => shadowBodyRoot;
        // The mirror reuses the local pose, even when there is no profile or connection.
        public ShadowBodyLayout TrackedBody { get; private set; }
        public float LastRemotePoseTime { get; private set; }
        public bool IsPoseStale { get; private set; }
        public bool IsStreamStale { get; private set; }
        public bool IsSpawnedForTest { get; set; }

        public void ConfigureTrackingSources(Transform head, Transform leftHand, Transform rightHand)
        {
            ConfigureTrackingSources(null, head, leftHand, rightHand);
        }

        public void ConfigureTrackingSources(Transform root, Transform head, Transform leftHand, Transform rightHand)
        {
            rootTrackingSource = root;
            headTrackingSource = head;
            leftHandTrackingSource = leftHand;
            rightHandTrackingSource = rightHand;
        }

        // NGO assigns roles after Awake. Until spawn only the standalone XR rig may
        // render. Servers still need live pose anchors for reach and lightning checks.
#if !UNITY_SERVER || UNITY_EDITOR
        bool? standaloneRig;
#endif

        bool CanPresent
        {
            get
            {
#if UNITY_SERVER && !UNITY_EDITOR
                return false;
#else
                if (IsSpawned)
                    return IsClient;

                standaloneRig ??= !Application.isPlaying || !TryGetComponent<NetworkObject>(out _);
                return standaloneRig.Value;
#endif
            }
        }

        void Awake()
        {
            RefreshAvatarMode();
        }

        public override void OnNetworkSpawn()
        {
            survivalSync = NetworkManager.GetComponent<MultiplayerSurvivalSync>();
            authGate = IsServer ? NetworkManager.GetComponent<BlockiverseServerAuthGate>() : null;
            poseRate.Clear();
            requestedToolSlot = requestedOtherSlot = -1;
            remoteTrackedHands = 0;
            remoteBodyHeight = 0f;
            lastSentToolSlot = int.MinValue;
            if (authGate != null)
                authGate.ClientAuthorized += SendEquipmentTo;
            RefreshAvatarMode();

            if (IsOwner)
            {
                ApplyTrackingSources();
                PublishPose();
            }
            else
            {
                LastRemotePoseTime = (float)PoseTimeSeconds;
                ApplySmoothedRemotePose(snap: true);
                if (IsClient)
                    RemoteClientRigSpawned?.Invoke(this);
            }
        }

        public override void OnNetworkDespawn()
        {
            RigDespawned?.Invoke();
            if (authGate != null)
                authGate.ClientAuthorized -= SendEquipmentTo;
            ApplyEquippedTool(default);
            survivalSync = null;
            ConfigureTrackingSources(null, null, null, null);
            hasRemotePose = false;
            IsPoseStale = false;
            IsStreamStale = false;
            lastAppliedPoseSequence = 0;
            targetRemotePose = smoothedRemotePose = AvatarPose.Default;
            IsUsingFallbackProxy = FallbackRenderersVisible = false;
            if (fallbackRoot != null)
                fallbackRoot.gameObject.SetActive(false);
            if (shadowBodyRoot != null)
                shadowBodyRoot.gameObject.SetActive(false);
        }

        void ApplyEquippedTool(EquippedTool current)
        {
            equippedTool = current;
            EquippedToolId = current.Id.Length == 0 ? null : current.Id.ToString();
            OtherToolId = current.OtherId.Length == 0 ? null : current.OtherId.ToString();
        }

        // NGO synchronizes the avatar as soon as the transport connects, before a dedicated
        // server's post-connect challenge completes. Equipment reveals inventory contents,
        // so filter the initial snapshot per recipient as well as every later update.
        protected override void OnSynchronize<T>(ref BufferSerializer<T> serializer)
        {
            EquippedTool initial = default;
            if (serializer.IsWriter && CanShareAvatarWith(m_TargetIdBeingSynchronized))
                initial = equippedTool;
            initial.NetworkSerialize(serializer);
            if (serializer.IsReader)
                ApplyEquippedTool(initial);
        }

        bool CanShareAvatarWith(ulong recipient) => authGate == null || authGate.IsClientAuthorized(recipient);

        void SendEquipmentTo(ulong recipient)
        {
            if (recipient == NetworkManager.ServerClientId || !NetworkObject.IsNetworkVisibleTo(recipient) ||
                !CanShareAvatarWith(recipient))
                return;
            ReceiveEquipmentRpc(equippedTool, RpcTarget.Single(recipient, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void ReceiveEquipmentRpc(EquippedTool current, RpcParams rpcParams = default) => ApplyEquippedTool(current);

        // Selection changes reliably, independently of the unreliable 30 Hz pose stream.
        // The owner sends only a slot and hand. Re-read the host's stack even when the slot
        // stays selected: wear, transfers and reconnect restores can all replace its contents.
        void UpdateEquippedTool()
        {
            if (survivalSync == null)
                return;

            if (IsOwner && IsClient && !survivalSync.AwaitingEquipment)
            {
                ulong revision = survivalSync.EquipmentRevision;
                ulong generation = survivalSync.SelectionGeneration;
                bool left = survivalSync.LocalToolHandIsLeft;
                // All of the host's portable catalog lights follow the acting
                // hand, even if Survival belt focus was on the opposite hand.
                bool catalog = IsServer && survivalSync.CurrentMode == PlayerModeState.Creative;
                int slot = catalog ? survivalSync.SelectedHotbarSlotIndex : survivalSync.HandSlot(left);
                int other = catalog ? -1 : survivalSync.HandSlot(!left);
                bool hidden = !survivalSync.LocalToolHandTracked;
                bool otherHidden = !survivalSync.OtherHandTracked;
                if (slot != lastSentToolSlot || left != lastSentToolLeft || hidden != lastSentToolHidden ||
                    other != lastOtherSlot || otherHidden != lastOtherHidden || revision != lastEquipmentRevision ||
                    generation != lastSelectionGeneration)
                {
                    lastSentToolSlot = slot;
                    lastSentToolLeft = left;
                    lastSentToolHidden = hidden;
                    lastOtherSlot = other;
                    lastOtherHidden = otherHidden;
                    lastEquipmentRevision = revision;
                    lastSelectionGeneration = generation;
                    SubmitToolSlotRpc(slot, left, hidden, other, otherHidden, revision, generation);
                }
            }

            if (!IsServer) return;
            bool allowed = authGate == null || authGate.IsClientAuthorized(OwnerClientId);
            if (allowed && !IsOwner)
            {
                InventorySlotsFromAuthority();
            }
            string id = allowed && requestedToolSlot >= 0
                ? survivalSync.ResolveEquippedItemId(OwnerClientId, requestedToolSlot) : null;
            string secondary = allowed && requestedOtherSlot >= 0
                ? survivalSync.ResolveEquippedItemId(OwnerClientId, requestedOtherSlot) : null;
            bool empty = id != null && survivalSync.LanternEmpty(OwnerClientId, requestedToolSlot);
            bool otherEmpty = secondary != null && survivalSync.LanternEmpty(OwnerClientId, requestedOtherSlot);
            if (empty == EquippedLanternEmpty && otherEmpty == OtherLanternEmpty &&
                id == EquippedToolId && requestedToolLeft == EquippedToolIsLeft &&
                requestedToolHidden == EquippedToolHidden && secondary == OtherToolId &&
                requestedOtherHidden == OtherToolHidden) return;
            ApplyEquippedTool(new EquippedTool
            {
                Id = new FixedString64Bytes(id ?? string.Empty),
                OtherId = new FixedString64Bytes(secondary ?? string.Empty),
                Empty = empty, OtherEmpty = otherEmpty,
                Left = requestedToolLeft, Hidden = requestedToolHidden, OtherHidden = requestedOtherHidden
            });
            foreach (ulong recipient in NetworkManager.ConnectedClientsIds)
                SendEquipmentTo(recipient);
        }

        void InventorySlotsFromAuthority()
        {
            var bag = survivalSync.GetInventory(OwnerClientId);
            if (!bag.HasHandSelection) return;
            requestedToolSlot = requestedToolLeft ? bag.LeftSlot : bag.RightSlot;
            requestedOtherSlot = requestedToolLeft ? bag.RightSlot : bag.LeftSlot;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitToolSlotRpc(int slot, bool left, bool hidden, int other, bool otherHidden, ulong revision, ulong generation)
        {
            if (survivalSync == null || (authGate != null && !authGate.IsClientAuthorized(OwnerClientId))) return;
            if (!survivalSync.TryAcceptEquipment(OwnerClientId, revision, generation,
                left ? slot : other, left ? other : slot)) return;
            requestedOtherSlot = other;
            requestedOtherHidden = otherHidden;
            requestedToolSlot = slot;
            requestedToolLeft = left;
            requestedToolHidden = hidden;
        }

        void LateUpdate()
        {
            bool isSpawned = IsSpawned || IsSpawnedForTest;
            if (!isSpawned)
            {
                RefreshLocalTrackingPose();
                return;
            }

            bool isOwner = IsOwner && !IsSpawnedForTest;
            if (IsSpawned)
                UpdateEquippedTool();
            if (isOwner)
            {
                ApplyTrackingSources();
                PublishPose();
            }
            else
            {
                ApplySmoothedRemotePose();
                bool poseStale = hasRemotePose && RemotePoseExpired;
                if (poseStale != IsPoseStale)
                {
                    IsPoseStale = poseStale;
                    UpdateStalenessVisibility();
                }
            }
        }

        public override void OnDestroy()
        {
            if (fallbackMaterial != null)
                DestroyUnityObject(fallbackMaterial);

            base.OnDestroy();
        }

        public void ConfigureFallbackProxy(bool enabled)
        {
            if (fallbackProxyEnabled == enabled && fallbackRoot != null)
                return;

            fallbackProxyEnabled = enabled;
            RefreshAvatarMode();
        }

        public void ConfigureFirstPersonFallbackVisuals(bool enabled)
        {
            if (firstPersonFallbackVisualsEnabled == enabled && fallbackRoot != null)
                return;

            firstPersonFallbackVisualsEnabled = enabled;
            RefreshAvatarMode();
        }

        public void SetFirstPersonFallbackVisualsSuppressed(bool suppressed)
        {
            if (firstPersonFallbackVisualsSuppressed == suppressed && fallbackRoot != null)
                return;

            firstPersonFallbackVisualsSuppressed = suppressed;
            ApplyFallbackRendererVisibility();
        }

        public void SetMetaAvatarAvailable(bool available)
        {
            if (metaAvatarAvailable == available && fallbackRoot != null)
                return;

            metaAvatarAvailable = available;
            RefreshAvatarMode();
        }

        public void SetLocalRigPose(Pose headPose, Pose leftHandPose, Pose rightHandPose)
        {
            EnsureFallbackProxy();
            ApplyLocalPose(headPose, leftHandPose, rightHandPose);

            if (IsSpawned && IsOwner)
                PublishPose();
        }

        public void RefreshLocalTrackingPose()
        {
            EnsureFallbackProxy();
            ApplyTrackingSources();
        }

        public void RefreshAvatarMode()
        {
            EnsureFallbackProxy();
            UpdateStalenessVisibility();
        }

        void PublishPose()
        {
            float minInterval = poseSendRateHz <= 0.0f ? 0.0f : 1.0f / poseSendRateHz;

            float now = (float)PoseTimeSeconds;
            if (minInterval > 0.0f && now < nextPoseSendTime)
                return;

            nextPoseSendTime = now + minInterval;
            AvatarPose pose = AvatarPose.FromTransforms(
                transform,
                headAnchor,
                leftHandAnchor,
                rightHandAnchor);
            pose.Sequence = AllocatePoseSequence();

            // The owner reports valid controllers with this pose. Fallback transforms
            // may remain visible to peers but never count as a tracked contact.
            byte hands = 0;
            if (IsControllerTracked(leftHandTrackingSource)) hands |= LeftTracked;
            if (IsControllerTracked(rightHandTrackingSource)) hands |= RightTracked;
            if (rootTrackingSource != null && (localBody == null || localBody.transform != rootTrackingSource))
                localBody = rootTrackingSource.GetComponent<CharacterController>();
            SubmitAvatarPoseRpc(pose, hands, localBody != null ? localBody.height : PlayerCapsule.StandingHeight);
        }

        uint AllocatePoseSequence()
        {
            unchecked
            {
                nextPoseSequence++;
            }

            // Zero marks an unsequenced pose (a directly applied local/test pose), so it is
            // never handed out as a real sequence number.
            if (nextPoseSequence == 0)
                nextPoseSequence = 1;

            return nextPoseSequence;
        }

        // InvokePermission.Owner preserves the old [ServerRpc] default (which required
        // ownership): only the player this rig belongs to may publish its pose.
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitAvatarPoseRpc(AvatarPose pose, byte trackedHands, float bodyHeight)
        {
            if (!float.IsFinite(bodyHeight) || bodyHeight < PlayerCapsule.Radius * 2f ||
                bodyHeight > PlayerCapsule.MaximumHeight ||
                trackedHands > (LeftTracked | RightTracked) || !CanShareAvatarWith(OwnerClientId) ||
                pose.Sequence == 0 || !pose.IsUsable ||
                !poseRate.TryConsume(OwnerClientId, PoseTimeSeconds))
                return;

            // A headless server also needs the latest report for reach checks. Drop
            // reordered packets before forwarding them to observers who just joined.
            if (!IsOwner && !TryApplyRemotePose(pose))
                return;
            remoteTrackedHands = trackedHands;
            remoteBodyHeight = bodyHeight;
            foreach (ulong clientId in NetworkManager.ConnectedClientsIds)
            {
                if (clientId == NetworkManager.ServerClientId || clientId == OwnerClientId ||
                    !CanShareAvatarWith(clientId) || !NetworkObject.IsNetworkVisibleTo(clientId))
                    continue;
                ReceiveAvatarPoseRpc(pose, RpcTarget.Single(clientId, RpcTargetUse.Temp));
            }
        }

        public void ApplyRemotePose(AvatarPose pose)
        {
            if (pose.IsUsable)
                TryApplyRemotePose(pose);
        }

        bool TryApplyRemotePose(AvatarPose pose)
        {
            // Poses travel unreliably, so they can arrive out of order. Applying an older pose
            // after a newer one snaps a remote head backwards â€” the kind of jitter VR punishes
            // hardest. Sequence 0 means "unsequenced" (a directly applied pose) and is accepted.
            if (pose.Sequence != 0)
            {
                if (hasRemotePose && lastAppliedPoseSequence != 0 && !IsNewerPoseSequence(pose.Sequence, lastAppliedPoseSequence))
                    return false;

                lastAppliedPoseSequence = pose.Sequence;
            }

            bool resume = !HasFreshRemotePose;
            targetRemotePose = pose;
            LastRemotePoseTime = (float)PoseTimeSeconds;
            if (resume)
            {
                // Restore the hands at the new position before showing an equipped item.
                smoothedRemotePose = pose;
                hasRemotePose = true;
                ApplyPose(smoothedRemotePose);
                IsPoseStale = false;
                UpdateStalenessVisibility();
            }
            if (IsSpawned && IsClient && !IsOwner)
                RemotePoseAccepted?.Invoke(pose);
            return true;
        }

        [Rpc(SendTo.SpecifiedInParams, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        void ReceiveAvatarPoseRpc(AvatarPose pose, RpcParams rpcParams = default)
        {
            if (IsOwner)
                return;

            ApplyRemotePose(pose);
        }

        // Serial-number comparison: correct across the uint wrap, unlike a plain '>'.
        static bool IsNewerPoseSequence(uint incoming, uint lastApplied) =>
            unchecked((int)(incoming - lastApplied)) > 0;

        public void SetStreamStale(bool stale)
        {
            if (IsStreamStale != stale)
            {
                IsStreamStale = stale;
                UpdateStalenessVisibility();
            }
        }

        internal static bool IsControllerTracked(Transform controller) =>
            controller != null && controller.gameObject.activeInHierarchy &&
            controller.TryGetComponent(out Blockiverse.Core.IControllerTrackingState state) && state.IsTracked;

        internal static Transform FindController(Transform parent, bool left) =>
            parent.Find(left ? LeftControllerName : RightControllerName);

        internal bool TryEquippedPose(out int slot, out Pose grip, bool other = false)
        {
            bool left = requestedToolLeft != other;
            slot = other ? requestedOtherSlot : requestedToolSlot;
            grip = default;
            if (slot < 0 || !TryResolveRemoteSwing(left, slot, out var head, out var hand) ||
                (hand - head).sqrMagnitude > 2.25f) return false;
            var rotation = left ? targetRemotePose.LeftHandLocalRotation : targetRemotePose.RightHandLocalRotation;
            grip = new Pose(hand, targetRemotePose.RootRotation * rotation);
            return true;
        }

        internal bool TryResolveRemoteSwing(bool left, int slot, out Vector3 head, out Vector3 hand)
        {
            head = hand = default;
            // Rendering may continue interpolating through a short network stall.
            // Interaction needs a recent authenticated sample, never the displayed fallback.
            if (!isActiveAndEnabled || !HasFreshRemotePose || (float)PoseTimeSeconds - LastRemotePoseTime > .25f ||
                (remoteTrackedHands & (left ? LeftTracked : RightTracked)) == 0 ||
                (left == requestedToolLeft ? requestedToolHidden || requestedToolSlot != slot :
                    requestedOtherHidden || requestedOtherSlot != slot))
                return false;
            var pose = targetRemotePose;
            head = pose.RootPosition + pose.RootRotation * pose.HeadLocalPosition;
            hand = pose.RootPosition + pose.RootRotation * (left ? pose.LeftHandLocalPosition : pose.RightHandLocalPosition);
            return true;
        }

        public static PlayerCapsule LocalCapsule(Vector3 head, CharacterController body, bool crouching)
        {
            // Head-only rigs (including the desktop simulator) have no XR body.
            float height = body != null ? body.height :
                crouching ? PlayerCapsule.CrouchHeight : PlayerCapsule.StandingHeight;
            float feet = body != null ? body.transform.TransformPoint(body.center).y - height * .5f :
                head.y - height + .1f;
            return new PlayerCapsule(head.x, feet, head.z, Mathf.Max(height, head.y - feet));
        }

        internal bool RemoteBodyOccupies(BlockPosition cell, bool crouching) =>
            RemoteCapsule(crouching)?.Intersects(cell) == true;

        internal PlayerCapsule? RemoteCapsule(bool crouching)
        {
            // Protect the last accepted pose even while packets are delayed. Rendering
            // interpolates, and a placement request must never shrink this body.
            if (!hasRemotePose)
                return null;
            AvatarPose pose = targetRemotePose;
            Vector3 head = pose.RootPosition + pose.RootRotation * pose.HeadLocalPosition;
            float feet = pose.RootPosition.y;
            float height = remoteBodyHeight > 0f ? remoteBodyHeight :
                crouching ? PlayerCapsule.CrouchHeight : PlayerCapsule.StandingHeight;
            return new PlayerCapsule(head.x, feet, head.z, Mathf.Max(height, head.y - feet));
        }

        public static bool TryResolvePlayerHeadWorldPosition(NetworkObject playerObject, out Vector3 position)
        {
            bool found = TryResolvePlayerHeadWorldPose(playerObject, out Pose head);
            position = head.position;
            return found;
        }

        internal static bool TryResolvePlayerHeadWorldPose(NetworkObject playerObject, out Pose head)
        {
            head = default;
            if (playerObject == null)
                return false;

            var rig = playerObject.GetComponent<BlockiverseNetworkAvatarRig>();
            if ((playerObject.IsSpawned && !playerObject.IsOwner) || (rig != null && rig.IsSpawnedForTest))
            {
                // Rendering interpolates between reports. Interaction and environmental
                // checks must never use the spawn placeholder or a point in mid-teleport.
                if (rig == null || !rig.isActiveAndEnabled || !rig.HasFreshRemotePose)
                    return false;
                AvatarPose pose = rig.targetRemotePose;
                head = new Pose(pose.RootPosition + pose.RootRotation * pose.HeadLocalPosition,
                    pose.RootRotation * pose.HeadLocalRotation);
            }
            else
            {
                Transform tracked = rig != null && rig.HeadAnchor != null ? rig.HeadAnchor : playerObject.transform;
                head = new Pose(tracked.position, tracked.rotation);
            }
            return float.IsFinite(head.position.sqrMagnitude);
        }

        public void UpdateStalenessVisibility()
        {
            // Meta entity visibility is presenter-owned (BlockiverseMetaAvatarPresenter ->
            // provider -> entity view flags). The rig must never SetActive the entity node:
            // the Avatar SDK only advances an entity's load pipeline while the behaviour is
            // active, so deactivating a not-yet-renderable entity deadlocks it â€” it can
            // never load, so it can never become available, so it is never reactivated.
            bool present = CanPresent && fallbackProxyEnabled;
            bool fallbackVisible = present && (IsStreamStale || !metaAvatarAvailable) && !IsPoseStale;

            if (fallbackRoot != null)
            {
                fallbackRoot.gameObject.SetActive(fallbackVisible);
            }

            // The standalone rig casts the owner's shadow. A remote rig only
            // has a location after its first pose and until tracking times out.
            bool ownerMirror = IsSpawned && IsOwner && !IsSpawnedForTest;
            bool shadowBodyActive = present && !IsPoseStale && !ownerMirror && (!IsSpawned || hasRemotePose);

            if (shadowBodyRoot != null)
            {
                shadowBodyRoot.gameObject.SetActive(shadowBodyActive);
            }

            IsUsingFallbackProxy = fallbackVisible;
            ApplyFallbackRendererVisibility();
        }

        void ApplyTrackingSources()
        {
            ResolveTrackingSources();

            if (headTrackingSource == null && leftHandTrackingSource == null && rightHandTrackingSource == null)
                return;

            ApplyRootTrackingSource();
            ApplyLocalPose(
                ToLocalPose(headTrackingSource, DefaultHeadLocalPosition),
                ToLocalPose(leftHandTrackingSource, DefaultLeftHandLocalPosition),
                ToLocalPose(rightHandTrackingSource, DefaultRightHandLocalPosition));
        }

        void ApplyRootTrackingSource()
        {
            if (rootTrackingSource == null || rootTrackingSource == transform)
                return;

            transform.SetPositionAndRotation(rootTrackingSource.position, rootTrackingSource.rotation);
        }

        Pose ToLocalPose(Transform source, Vector3 fallbackPosition)
        {
            if (source == null)
                return new Pose(fallbackPosition, Quaternion.identity);

            return new Pose(
                transform.InverseTransformPoint(source.position),
                Quaternion.Inverse(transform.rotation) * source.rotation);
        }

        void ApplyPose(AvatarPose pose)
        {
            transform.SetPositionAndRotation(pose.RootPosition, pose.RootRotation);
            ApplyLocalPose(
                new Pose(pose.HeadLocalPosition, pose.HeadLocalRotation),
                new Pose(pose.LeftHandLocalPosition, pose.LeftHandLocalRotation),
                new Pose(pose.RightHandLocalPosition, pose.RightHandLocalRotation));
        }

        void ApplySmoothedRemotePose(bool snap = false)
        {
            if (!hasRemotePose)
            {
                smoothedRemotePose = targetRemotePose;
                ApplyPose(smoothedRemotePose);
                return;
            }

            float t = snap
                ? 1.0f
                : 1.0f - Mathf.Exp(-Mathf.Max(0.0f, remotePoseInterpolationSpeed) * Time.deltaTime);
            smoothedRemotePose = AvatarPose.Lerp(smoothedRemotePose, targetRemotePose, t);
            ApplyPose(smoothedRemotePose);
        }

        void ApplyLocalPose(Pose headPose, Pose leftHandPose, Pose rightHandPose)
        {
            if (headAnchor != null)
                headAnchor.SetLocalPositionAndRotation(headPose.position, headPose.rotation);

            if (leftHandAnchor != null)
                leftHandAnchor.SetLocalPositionAndRotation(leftHandPose.position, leftHandPose.rotation);

            if (rightHandAnchor != null)
                rightHandAnchor.SetLocalPositionAndRotation(rightHandPose.position, rightHandPose.rotation);

            // Every pose path â€” local tracking, test injection, relayed remote â€” ends here, so
            // the shadow body follows whichever body is being driven. This is also what fixes the
            // old single-capsule caster being pinned to the play-space origin: the layout is
            // rebuilt from the head pose, roomscale offset included.
            ApplyShadowBodyLayout(headPose, leftHandPose, rightHandPose);
        }

        void EnsureFallbackProxy()
        {
            // A local pose arrives every frame. Keep the existing anchors and renderers
            // intact when the rig is ready, including while switching avatar providers.
            if (fallbackRoot != null && headAnchor != null && leftHandAnchor != null &&
                rightHandAnchor != null && (!CanPresent || (shadowBodyRoot != null &&
                fallbackRenderers.Length > 0 && shadowBodyRenderers.Length > 0)))
                return;

            fallbackRoot = EnsureChild(transform, fallbackRoot, FallbackRootName);
            headAnchor = EnsureChild(fallbackRoot, headAnchor, HeadAnchorName);
            leftHandAnchor = EnsureChild(fallbackRoot, leftHandAnchor, LeftHandAnchorName);
            rightHandAnchor = EnsureChild(fallbackRoot, rightHandAnchor, RightHandAnchorName);

            headAnchor.SetLocalPositionAndRotation(DefaultHeadLocalPosition, Quaternion.identity);
            leftHandAnchor.SetLocalPositionAndRotation(DefaultLeftHandLocalPosition, Quaternion.identity);
            rightHandAnchor.SetLocalPositionAndRotation(DefaultRightHandLocalPosition, Quaternion.identity);

            if (!CanPresent)
                return;

            // VISIBLE parts never cast (ShadowCastingMode.Off): the shadow body below is the one
            // and only shadow source, so both avatar modes throw the identical full-body
            // silhouette and nothing can double-cast against it.
            EnsurePrimitive(
                leftHandAnchor,
                LeftHandVisualName,
                PrimitiveType.Cube,
                Vector3.zero,
                Quaternion.identity,
                new Vector3(0.16f, 0.16f, 0.16f),
                ShadowCastingMode.Off);

            EnsurePrimitive(
                rightHandAnchor,
                RightHandVisualName,
                PrimitiveType.Cube,
                Vector3.zero,
                Quaternion.identity,
                new Vector3(0.16f, 0.16f, 0.16f),
                ShadowCastingMode.Off);

            fallbackRenderers = fallbackRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
            EnsureShadowBody();
            ApplyFallbackPalette();
        }

        // The shadow body's material is assigned in ApplyFallbackPalette, and that assignment is
        // LOAD-BEARING: a ShadowsOnly renderer needs a shader with a ShadowCaster pass, and the
        // tracked shader includes URP's caster pass and is packed in Resources.
        // CreatePrimitive's default material is NOT safe to rely on
        // â€” URP's pipeline defaultMaterial is editor-only, so a player build falls back to the
        // built-in Standard shader, which a URP Android build strips: the shadow would vanish on
        // device only, silently.
        void EnsureShadowBody()
        {
            shadowBodyRoot = EnsureChild(transform, shadowBodyRoot, ShadowBodyRootName);

            shadowHead = EnsureShadowPart(shadowHead, ShadowHeadName);
            shadowTorso = EnsureShadowPart(shadowTorso, ShadowTorsoName);
            shadowLeftArm = EnsureShadowPart(shadowLeftArm, ShadowLeftArmName);
            shadowRightArm = EnsureShadowPart(shadowRightArm, ShadowRightArmName);
            shadowLeftForearm = EnsureShadowPart(shadowLeftForearm, ShadowLeftForearmName);
            shadowRightForearm = EnsureShadowPart(shadowRightForearm, ShadowRightForearmName);
            shadowLeftHand = EnsureShadowPart(shadowLeftHand, ShadowLeftHandName);
            shadowRightHand = EnsureShadowPart(shadowRightHand, ShadowRightHandName);
            shadowLeftLeg = EnsureShadowPart(shadowLeftLeg, ShadowLeftLegName);
            shadowRightLeg = EnsureShadowPart(shadowRightLeg, ShadowRightLegName);

            if (shadowBodyRenderers.Length == 0)
                shadowBodyRenderers = shadowBodyRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
        }

        Transform EnsureShadowPart(Transform current, string name)
        {
            if (current != null)
                return current;

            GameObject part = EnsurePrimitive(
                shadowBodyRoot,
                name,
                PrimitiveType.Cube,
                Vector3.zero,
                Quaternion.identity,
                Vector3.one,
                ShadowCastingMode.ShadowsOnly);
            return part.transform;
        }

        // Lays the block body out from the same three poses that drive the anchors â€” local
        // tracking and relayed remote poses both funnel through ApplyLocalPose, so this is the
        // single seam through which every mode's movement reaches the shadow.
        void ApplyShadowBodyLayout(Pose headPose, Pose leftHandPose, Pose rightHandPose)
        {
            if (shadowBodyRoot == null)
                return;

            ShadowBodyLayout layout = BlockiverseShadowBodySolver.Solve(headPose, leftHandPose, rightHandPose);
            TrackedBody = layout;
            if (peerBody != null && peerBody.gameObject.activeInHierarchy)
                peerBody.Apply(layout);
            ApplyShadowPart(shadowHead, layout.Head);
            ApplyShadowPart(shadowTorso, layout.Torso);
            ApplyShadowPart(shadowLeftArm, layout.LeftArm);
            ApplyShadowPart(shadowRightArm, layout.RightArm);
            ApplyShadowPart(shadowLeftForearm, layout.LeftForearm);
            ApplyShadowPart(shadowRightForearm, layout.RightForearm);
            ApplyShadowPart(shadowLeftHand, layout.LeftHand);
            ApplyShadowPart(shadowRightHand, layout.RightHand);
            ApplyShadowPart(shadowLeftLeg, layout.LeftLeg);
            ApplyShadowPart(shadowRightLeg, layout.RightLeg);
        }

        static void ApplyShadowPart(Transform part, ShadowBodyPart layout)
        {
            if (part == null)
                return;

            part.SetLocalPositionAndRotation(layout.LocalPosition, layout.LocalRotation);
            part.localScale = layout.LocalScale;
        }

        void ApplyFallbackPalette()
        {
            if (fallbackRenderers == null || fallbackRenderers.Length == 0)
                return;

            Color color = fallbackColor;
            fallbackMaterial ??= CreateFallbackMaterial(color);
            if (fallbackMaterial == null)
                return;

            ApplyFallbackMaterialColor(fallbackMaterial, color);

            foreach (Renderer fallbackRenderer in fallbackRenderers)
            {
                if (fallbackRenderer == null)
                    continue;

                fallbackRenderer.sharedMaterial = fallbackMaterial;
            }

            // The shadow body gets the same material, and NOT because of its colour (a
            // ShadowsOnly renderer is never seen): the material's shader is what supplies the
            // ShadowCaster pass. CreatePrimitive's default material carries no such
            // guarantee on a stripped Android build, and a shadow body whose shader lost its
            // caster pass would fail the way this codebase always fails: silently.
            foreach (Renderer shadowRenderer in shadowBodyRenderers)
            {
                if (shadowRenderer != null)
                    shadowRenderer.sharedMaterial = fallbackMaterial;
            }

            ApplyFallbackRendererVisibility();
        }

        void ApplyFallbackRendererVisibility()
        {
            // The hand renderers (and old prefab head/body) are cached before
            // creating the peer mesh. None should draw over its tracked parts.
            bool showPeer = IsUsingFallbackProxy && IsSpawned && IsClient && !IsOwner && HasFreshRemotePose;
            if (showPeer && peerBody == null)
                peerBody = TrackedBlockBody.CreateForPeer(fallbackRoot);
            if (peerBody != null)
            {
                if (showPeer)
                    peerBody.Apply(TrackedBody);
                peerBody.gameObject.SetActive(showPeer);
            }

            bool showHands = IsUsingFallbackProxy && !IsSpawned &&
                firstPersonFallbackVisualsEnabled && !firstPersonFallbackVisualsSuppressed;
            FallbackRenderersVisible = showPeer;
            foreach (Renderer renderer in fallbackRenderers)
            {
                if (renderer == null)
                    continue;
                renderer.enabled = showHands && IsFirstPersonFallbackRenderer(renderer);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                FallbackRenderersVisible |= renderer.enabled;
            }
        }

        static bool IsFirstPersonFallbackRenderer(Renderer fallbackRenderer)
        {
            return fallbackRenderer.transform.name == LeftHandVisualName ||
                fallbackRenderer.transform.name == RightHandVisualName;
        }

        void ResolveTrackingSources()
        {
            // The local input bridge knows the player's head even while an additive
            // scene has another MainCamera. Switch both hands with that head.
            if (IsSpawned && IsOwner && survivalSync != null && survivalSync.LocalTrackedHead != null &&
                headTrackingSource != survivalSync.LocalTrackedHead)
                ConfigureTrackingSources(survivalSync.LocalTrackedHead, null, null);

            if (headTrackingSource == null && rootTrackingSource == null && IsSpawned && IsOwner &&
                Blockiverse.Core.BlockiversePlayerRigAnchor.TryGetRigTransform(out var rig))
                rootTrackingSource = rig;
            if (headTrackingSource == null && rootTrackingSource != null)
                headTrackingSource = rootTrackingSource.Find(CameraOffsetName + "/Main Camera");
            if (headTrackingSource == null)
            {
                Camera camera = Camera.main;
                if (camera != null && (rootTrackingSource == null || camera.transform.IsChildOf(rootTrackingSource)))
                    headTrackingSource = camera.transform;
            }

            if (rootTrackingSource == null)
                rootTrackingSource = InferTrackingRootSource();

            if (leftHandTrackingSource != null && rightHandTrackingSource != null)
                return;

            // Only resolve siblings of this player's tracked head. Scanning every Transform in
            // the world can capture another rig's controller during a one-handed session.
            Transform parent = ResolveCameraOffset();
            if (parent == null)
                parent = rootTrackingSource;
            if (parent == null)
                return;

            if (leftHandTrackingSource == null)
                leftHandTrackingSource = FindController(parent, true);
            if (rightHandTrackingSource == null)
                rightHandTrackingSource = FindController(parent, false);
        }

        Transform ResolveCameraOffset()
        {
            if (rootTrackingSource != null)
            {
                Transform cameraOffset = rootTrackingSource.Find(CameraOffsetName);
                if (cameraOffset != null)
                    return cameraOffset;
            }

            if (headTrackingSource != null && headTrackingSource.parent != null)
            {
                Transform parent = headTrackingSource.parent;
                if (parent.name == CameraOffsetName)
                    return parent;
            }

            return null;
        }

        Transform InferTrackingRootSource()
        {
            Transform source = headTrackingSource != null ? headTrackingSource
                : leftHandTrackingSource != null ? leftHandTrackingSource : rightHandTrackingSource;
            if (source == null)
                return null;
            if (source.IsChildOf(transform))
                return transform;

            var parent = source.parent;
            if (parent != null && parent.name == CameraOffsetName && parent.parent != null)
                return parent.parent;
            return parent;
        }

        static Transform EnsureChild(Transform parent, Transform current, string name)
        {
            if (current != null)
                return current;

            Transform existing = parent.Find(name);

            if (existing != null)
                return existing;

            GameObject child = new(name);
            child.transform.SetParent(parent, worldPositionStays: false);
            return child.transform;
        }

        // shadowCastingMode is a required argument on purpose: this method builds both the
        // VISIBLE proxy parts (Off â€” they must never cast, the shadow body is the single caster)
        // and the SHADOW BODY parts (ShadowsOnly â€” they must never be seen). A default here would
        // be an invitation to add a part that silently does the wrong one.
        static GameObject EnsurePrimitive(
            Transform parent,
            string name,
            PrimitiveType primitiveType,
            Vector3 localPosition,
            Quaternion localRotation,
            Vector3 localScale,
            ShadowCastingMode shadowCastingMode)
        {
            Transform existing = parent.Find(name);
            GameObject primitive = existing != null ? existing.gameObject : GameObject.CreatePrimitive(primitiveType);
            primitive.name = name;
            primitive.transform.SetParent(parent, worldPositionStays: false);
            primitive.transform.SetLocalPositionAndRotation(localPosition, localRotation);
            primitive.transform.localScale = localScale;

            Collider collider = primitive.GetComponent<Collider>();

            if (collider != null)
                DestroyUnityObject(collider);

            Renderer primitiveRenderer = primitive.GetComponent<Renderer>();

            if (primitiveRenderer != null)
                primitiveRenderer.shadowCastingMode = shadowCastingMode;

            return primitive;
        }

        static Material CreateFallbackMaterial(Color color)
        {
            // LIT. An earlier pass moved this to Unlit to kill the directional gradient that gave
            // away hands being brightly shaded inside a pitch-black cave -- but that gradient is
            // also what makes them read as objects rather than as flat cut-outs, and losing it was
            // immediately obvious.
            //
            // Keeping Lit is fine now: BlockiverseHandLightDriver scales the ALBEDO by the voxel
            // light sampled at each hand, so in a sealed room the albedo is near black and the lit
            // result is dark however bright the scene's directional light happens to be. The
            // shading survives; the cave gate comes from the multiply.
            Shader shader = TrackedBlockBody.WorldShader;

            if (shader == null)
                shader = Shader.Find("Standard");

            if (shader == null)
                shader = Shader.Find("Sprites/Default");

            // A player with stripped shaders can retain the prefab's materials.
            if (shader == null)
                return null;

            var material = new Material(shader)
            {
                name = "Blockiverse Fallback Proxy Avatar",
            };
            // URP needs the keyword on the shared material before the grip's
            // property block can supply the local light reflected by the palm.
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Color.black);
            }
            ApplyFallbackMaterialColor(material, color);
            return material;
        }

        static void ApplyFallbackMaterialColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            else
                material.color = color;
        }

        static void DestroyUnityObject(UnityEngine.Object target)
        {
            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }

        public struct AvatarPose : INetworkSerializable, IEquatable<AvatarPose>
        {
            /// <summary>Range, in metres, of the quantized head/hand offsets from the rig root.</summary>
            const float LocalOffsetRangeMeters = 4.0f;

            /// <summary>Largest magnitude any component of a unit quaternion's smallest three can take.</summary>
            const float SmallestThreeRange = 0.70710678f;

            /// <summary>
            /// Monotonic per-owner send counter. Poses go out unreliably, so this is what lets a
            /// receiver discard one that overtook a newer pose in flight. Zero means unsequenced.
            /// Deliberately excluded from <see cref="Equals(AvatarPose)"/>: it is transport
            /// metadata, not part of the pose itself.
            /// </summary>
            public uint Sequence;

            public Vector3 RootPosition;
            public Quaternion RootRotation;
            public Vector3 HeadLocalPosition;
            public Quaternion HeadLocalRotation;
            public Vector3 LeftHandLocalPosition;
            public Quaternion LeftHandLocalRotation;
            public Vector3 RightHandLocalPosition;
            public Quaternion RightHandLocalRotation;

            // Root coordinates are the only unquantized position on the network. Reject
            // non-finite transforms before smoothing or resolving a player's interaction reach.
            public bool IsUsable =>
                float.IsFinite(RootPosition.sqrMagnitude) && float.IsFinite(HeadLocalPosition.sqrMagnitude) &&
                float.IsFinite(LeftHandLocalPosition.sqrMagnitude) && float.IsFinite(RightHandLocalPosition.sqrMagnitude) &&
                IsRotation(RootRotation) && IsRotation(HeadLocalRotation) &&
                IsRotation(LeftHandLocalRotation) && IsRotation(RightHandLocalRotation);

            static bool IsRotation(Quaternion value) => Mathf.Abs(Quaternion.Dot(value, value) - 1f) < 0.01f;

            public static AvatarPose Default => new()
            {
                RootPosition = Vector3.zero,
                RootRotation = Quaternion.identity,
                HeadLocalPosition = DefaultHeadLocalPosition,
                HeadLocalRotation = Quaternion.identity,
                LeftHandLocalPosition = DefaultLeftHandLocalPosition,
                LeftHandLocalRotation = Quaternion.identity,
                RightHandLocalPosition = DefaultRightHandLocalPosition,
                RightHandLocalRotation = Quaternion.identity
            };

            public static AvatarPose FromTransforms(
                Transform root,
                Transform head,
                Transform leftHand,
                Transform rightHand)
            {
                return new AvatarPose
                {
                    RootPosition = root != null ? root.position : Vector3.zero,
                    RootRotation = root != null ? root.rotation : Quaternion.identity,
                    HeadLocalPosition = head != null ? head.localPosition : DefaultHeadLocalPosition,
                    HeadLocalRotation = head != null ? head.localRotation : Quaternion.identity,
                    LeftHandLocalPosition = leftHand != null ? leftHand.localPosition : DefaultLeftHandLocalPosition,
                    LeftHandLocalRotation = leftHand != null ? leftHand.localRotation : Quaternion.identity,
                    RightHandLocalPosition = rightHand != null ? rightHand.localPosition : DefaultRightHandLocalPosition,
                    RightHandLocalRotation = rightHand != null ? rightHand.localRotation : Quaternion.identity
                };
            }

            public static AvatarPose Lerp(AvatarPose from, AvatarPose to, float t)
            {
                t = Mathf.Clamp01(t);
                return new AvatarPose
                {
                    RootPosition = Vector3.LerpUnclamped(from.RootPosition, to.RootPosition, t),
                    RootRotation = Quaternion.SlerpUnclamped(from.RootRotation, to.RootRotation, t),
                    HeadLocalPosition = Vector3.LerpUnclamped(from.HeadLocalPosition, to.HeadLocalPosition, t),
                    HeadLocalRotation = Quaternion.SlerpUnclamped(from.HeadLocalRotation, to.HeadLocalRotation, t),
                    LeftHandLocalPosition = Vector3.LerpUnclamped(from.LeftHandLocalPosition, to.LeftHandLocalPosition, t),
                    LeftHandLocalRotation = Quaternion.SlerpUnclamped(from.LeftHandLocalRotation, to.LeftHandLocalRotation, t),
                    RightHandLocalPosition = Vector3.LerpUnclamped(from.RightHandLocalPosition, to.RightHandLocalPosition, t),
                    RightHandLocalRotation = Quaternion.SlerpUnclamped(from.RightHandLocalRotation, to.RightHandLocalRotation, t),
                };
            }

            // 50 bytes on the wire instead of 112. Poses are sent per player at 30 Hz for the
            // whole session, so the shape of this method is the avatar system's entire bandwidth
            // cost. The root keeps full float precision because it carries world coordinates that
            // reach the far side of a 256-block world; everything else is body-scale and is
            // quantized: offsets to 16-bit fixed point over +/-4 m (~0.12 mm), rotations to a
            // 32-bit smallest-three packing (~0.16 degrees).
            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Sequence);
                serializer.SerializeValue(ref RootPosition);

                if (serializer.IsWriter)
                {
                    uint rootRotation = CompressRotation(RootRotation);
                    uint headRotation = CompressRotation(HeadLocalRotation);
                    uint leftRotation = CompressRotation(LeftHandLocalRotation);
                    uint rightRotation = CompressRotation(RightHandLocalRotation);
                    serializer.SerializeValue(ref rootRotation);
                    serializer.SerializeValue(ref headRotation);
                    serializer.SerializeValue(ref leftRotation);
                    serializer.SerializeValue(ref rightRotation);

                    WriteOffset(serializer, ref HeadLocalPosition);
                    WriteOffset(serializer, ref LeftHandLocalPosition);
                    WriteOffset(serializer, ref RightHandLocalPosition);
                    return;
                }

                uint packedRoot = 0;
                uint packedHead = 0;
                uint packedLeft = 0;
                uint packedRight = 0;
                serializer.SerializeValue(ref packedRoot);
                serializer.SerializeValue(ref packedHead);
                serializer.SerializeValue(ref packedLeft);
                serializer.SerializeValue(ref packedRight);
                RootRotation = DecompressRotation(packedRoot);
                HeadLocalRotation = DecompressRotation(packedHead);
                LeftHandLocalRotation = DecompressRotation(packedLeft);
                RightHandLocalRotation = DecompressRotation(packedRight);

                HeadLocalPosition = ReadOffset(serializer);
                LeftHandLocalPosition = ReadOffset(serializer);
                RightHandLocalPosition = ReadOffset(serializer);
            }

            static void WriteOffset<T>(BufferSerializer<T> serializer, ref Vector3 offset) where T : IReaderWriter
            {
                short x = QuantizeOffset(offset.x);
                short y = QuantizeOffset(offset.y);
                short z = QuantizeOffset(offset.z);
                serializer.SerializeValue(ref x);
                serializer.SerializeValue(ref y);
                serializer.SerializeValue(ref z);
            }

            static Vector3 ReadOffset<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                short x = 0;
                short y = 0;
                short z = 0;
                serializer.SerializeValue(ref x);
                serializer.SerializeValue(ref y);
                serializer.SerializeValue(ref z);
                return new Vector3(DequantizeOffset(x), DequantizeOffset(y), DequantizeOffset(z));
            }

            static short QuantizeOffset(float value)
            {
                float clamped = Mathf.Clamp(value, -LocalOffsetRangeMeters, LocalOffsetRangeMeters);
                return (short)Mathf.RoundToInt(clamped / LocalOffsetRangeMeters * short.MaxValue);
            }

            static float DequantizeOffset(short value) =>
                value / (float)short.MaxValue * LocalOffsetRangeMeters;

            /// <summary>
            /// Smallest-three packing: 2 bits naming the largest component, then the other three
            /// at 10 bits each. The dropped component is rebuilt from unit length, and its sign
            /// costs nothing because q and -q are the same rotation â€” the whole quaternion is
            /// negated so the dropped one is always positive.
            /// </summary>
            public static uint CompressRotation(Quaternion rotation)
            {
                float x = rotation.x;
                float y = rotation.y;
                float z = rotation.z;
                float w = rotation.w;

                float magnitude = Mathf.Sqrt(x * x + y * y + z * z + w * w);
                if (magnitude < 1e-6f)
                {
                    x = 0.0f;
                    y = 0.0f;
                    z = 0.0f;
                    w = 1.0f;
                }
                else
                {
                    x /= magnitude;
                    y /= magnitude;
                    z /= magnitude;
                    w /= magnitude;
                }

                int largest = 0;
                float largestAbs = Mathf.Abs(x);

                if (Mathf.Abs(y) > largestAbs)
                {
                    largest = 1;
                    largestAbs = Mathf.Abs(y);
                }

                if (Mathf.Abs(z) > largestAbs)
                {
                    largest = 2;
                    largestAbs = Mathf.Abs(z);
                }

                if (Mathf.Abs(w) > largestAbs)
                    largest = 3;

                float largestValue = largest switch
                {
                    0 => x,
                    1 => y,
                    2 => z,
                    _ => w,
                };

                if (largestValue < 0.0f)
                {
                    x = -x;
                    y = -y;
                    z = -z;
                    w = -w;
                }

                (float a, float b, float c) = largest switch
                {
                    0 => (y, z, w),
                    1 => (x, z, w),
                    2 => (x, y, w),
                    _ => (x, y, z),
                };

                return ((uint)largest << 30) |
                       ((uint)QuantizeRotationComponent(a) << 20) |
                       ((uint)QuantizeRotationComponent(b) << 10) |
                       (uint)QuantizeRotationComponent(c);
            }

            public static Quaternion DecompressRotation(uint packed)
            {
                int largest = (int)(packed >> 30);
                float a = DequantizeRotationComponent((int)((packed >> 20) & 0x3FFu));
                float b = DequantizeRotationComponent((int)((packed >> 10) & 0x3FFu));
                float c = DequantizeRotationComponent((int)(packed & 0x3FFu));
                float d = Mathf.Sqrt(Mathf.Max(0.0f, 1.0f - (a * a + b * b + c * c)));

                return largest switch
                {
                    0 => new Quaternion(d, a, b, c),
                    1 => new Quaternion(a, d, b, c),
                    2 => new Quaternion(a, b, d, c),
                    _ => new Quaternion(a, b, c, d),
                };
            }

            static int QuantizeRotationComponent(float value)
            {
                float normalized = Mathf.Clamp(value / SmallestThreeRange, -1.0f, 1.0f);
                return Mathf.Clamp(Mathf.RoundToInt((normalized * 0.5f + 0.5f) * 1023.0f), 0, 1023);
            }

            static float DequantizeRotationComponent(int quantized) =>
                (quantized / 1023.0f * 2.0f - 1.0f) * SmallestThreeRange;

            public bool Equals(AvatarPose other)
            {
                return RootPosition == other.RootPosition &&
                       RootRotation == other.RootRotation &&
                       HeadLocalPosition == other.HeadLocalPosition &&
                       HeadLocalRotation == other.HeadLocalRotation &&
                       LeftHandLocalPosition == other.LeftHandLocalPosition &&
                       LeftHandLocalRotation == other.LeftHandLocalRotation &&
                       RightHandLocalPosition == other.RightHandLocalPosition &&
                       RightHandLocalRotation == other.RightHandLocalRotation;
            }

            public override bool Equals(object obj)
            {
                return obj is AvatarPose other && Equals(other);
            }

            public override int GetHashCode()
            {
                return HashCode.Combine(
                    RootPosition,
                    RootRotation,
                    HeadLocalPosition,
                    HeadLocalRotation,
                    LeftHandLocalPosition,
                    LeftHandLocalRotation,
                    RightHandLocalPosition,
                    RightHandLocalRotation);
            }
        }
    }
}
