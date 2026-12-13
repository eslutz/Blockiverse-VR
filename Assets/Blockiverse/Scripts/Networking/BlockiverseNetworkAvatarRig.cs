using System;
using System.Collections.Generic;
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
        const string BodyName = "Fallback Body";
        const string HeadAnchorName = "Fallback Head Anchor";
        const string LeftHandAnchorName = "Fallback Left Hand Anchor";
        const string RightHandAnchorName = "Fallback Right Hand Anchor";
        const string HeadVisualName = "Fallback Head";
        const string LeftHandVisualName = "Fallback Left Hand";
        const string RightHandVisualName = "Fallback Right Hand";
        const string CameraOffsetName = "Camera Offset";
        const string LeftControllerName = "Left Controller";
        const string RightControllerName = "Right Controller";

        // The shadow body: a full articulated block body (head, torso, arms, hands, legs) that is
        // never seen directly — every renderer under it is ShadowsOnly — and exists so the player
        // casts a body-shaped shadow in BOTH avatar modes (Eric's design, 2026-08-24). The Meta
        // avatar cannot cast (its shaders have no ShadowCaster pass), and the visible proxy is
        // just hands in first person; this rig is the one silhouette both modes share.
        const string ShadowBodyRootName = "Shadow Body";
        const string ShadowHeadName = "Shadow Head";
        const string ShadowTorsoName = "Shadow Torso";
        const string ShadowLeftArmName = "Shadow Left Arm";
        const string ShadowRightArmName = "Shadow Right Arm";
        const string ShadowLeftHandName = "Shadow Left Hand";
        const string ShadowRightHandName = "Shadow Right Hand";
        const string ShadowLeftLegName = "Shadow Left Leg";
        const string ShadowRightLegName = "Shadow Right Leg";
        const float TrackingFallbackSearchIntervalSeconds = 1.0f;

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

        // Runtime-ensured (found or created by name), like the proxy children — not serialized,
        // so EXISTING prefabs pick the body up without an edit. A fresh bootstrapper regeneration
        // does bake the parts into the prefab (its Configure* calls run the ensure at authoring
        // time); that is fine — generated prefab, and the ensure path re-finds baked parts by
        // name, re-asserting ShadowsOnly and the material rather than duplicating them.
        Transform shadowBodyRoot;
        Transform shadowHead;
        Transform shadowTorso;
        Transform shadowLeftArm;
        Transform shadowRightArm;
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
        float nextPoseSendTime;
        float nextTrackingFallbackSearchTime;

        internal struct EquippedTool : INetworkSerializable
        {
            public FixedString64Bytes Id;
            public bool Left;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Id);
                serializer.SerializeValue(ref Left);
            }
        }

        EquippedTool equippedTool;
        MultiplayerSurvivalSync survivalSync;
        BlockiverseServerAuthGate authGate;
        const byte LeftTracked = 1, RightTracked = 2;
        byte remoteTrackedHands;
        int requestedToolSlot = -1;
        bool requestedToolLeft;
        int lastSentToolSlot = int.MinValue;
        bool lastSentToolLeft;

        public static event Action<BlockiverseNetworkAvatarRig> RemoteClientRigSpawned;
        public event Action RigDespawned;
        public string EquippedToolId { get; private set; }
        public bool EquippedToolIsLeft => equippedTool.Left;
        public bool HasFreshRemotePose => hasRemotePose && !IsPoseStale;

        public bool FallbackProxyEnabled => fallbackProxyEnabled;
        public bool FirstPersonFallbackVisualsEnabled => firstPersonFallbackVisualsEnabled;
        public bool FirstPersonFallbackVisualsSuppressed => firstPersonFallbackVisualsSuppressed;
        public bool MetaAvatarAvailable => metaAvatarAvailable;
        public bool IsUsingFallbackProxy { get; private set; }
        public bool FallbackRenderersVisible { get; private set; }
        public float RemotePoseInterpolationSpeed => remotePoseInterpolationSpeed;
        public Transform FallbackRoot => fallbackRoot;
        public Transform HeadAnchor => headAnchor;
        public Transform LeftHandAnchor => leftHandAnchor;
        public Transform RightHandAnchor => rightHandAnchor;
        public Transform ShadowBodyRoot => shadowBodyRoot;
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

        void Awake()
        {
            EnsureFallbackProxy();
            RefreshAvatarMode();
        }

        public override void OnNetworkSpawn()
        {
            survivalSync = NetworkManager.GetComponent<MultiplayerSurvivalSync>();
            authGate = IsServer ? NetworkManager.GetComponent<BlockiverseServerAuthGate>() : null;
            requestedToolSlot = -1;
            remoteTrackedHands = 0;
            lastSentToolSlot = int.MinValue;
            if (authGate != null)
                authGate.ClientAuthorized += SendEquipmentTo;
            EnsureFallbackProxy();
            RefreshAvatarMode();
            ApplyFallbackPalette();

            if (IsOwner)
            {
                PublishPose();
            }
            else
            {
                LastRemotePoseTime = Time.unscaledTime;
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
            hasRemotePose = false;
            IsPoseStale = false;
            IsStreamStale = false;
            lastAppliedPoseSequence = 0;
            targetRemotePose = smoothedRemotePose = AvatarPose.Default;
        }

        void ApplyEquippedTool(EquippedTool current)
        {
            equippedTool = current;
            EquippedToolId = current.Id.Length == 0 ? null : current.Id.ToString();
        }

        // NGO synchronizes the avatar as soon as the transport connects, before a dedicated
        // server's post-connect challenge completes. Equipment reveals inventory contents,
        // so filter the initial snapshot per recipient as well as every later update.
        protected override void OnSynchronize<T>(ref BufferSerializer<T> serializer)
        {
            EquippedTool initial = default;
            if (serializer.IsWriter && CanDiscloseEquipment(m_TargetIdBeingSynchronized))
                initial = equippedTool;
            initial.NetworkSerialize(serializer);
            if (serializer.IsReader)
                ApplyEquippedTool(initial);
        }

        bool CanDiscloseEquipment(ulong recipient) => authGate == null || authGate.IsClientAuthorized(recipient);

        void SendEquipmentTo(ulong recipient)
        {
            if (recipient == NetworkManager.ServerClientId || !NetworkObject.IsNetworkVisibleTo(recipient) ||
                !CanDiscloseEquipment(recipient))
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

            if (IsOwner && IsClient)
            {
                int slot = survivalSync.LocalToolHandTracked ? survivalSync.SelectedHotbarSlotIndex : -1;
                bool left = slot >= 0 && survivalSync.LocalToolHandIsLeft;
                if (slot != lastSentToolSlot || left != lastSentToolLeft)
                {
                    lastSentToolSlot = slot;
                    lastSentToolLeft = left;
                    SubmitToolSlotRpc(slot, left);
                }
            }

            if (!IsServer)
                return;

            string id = requestedToolSlot >= 0 && (authGate == null || authGate.IsClientAuthorized(OwnerClientId))
                ? survivalSync.ResolveEquippedToolId(OwnerClientId, requestedToolSlot) : null;
            bool showLeft = id != null && requestedToolLeft;
            if (id == EquippedToolId && showLeft == EquippedToolIsLeft)
                return;
            ApplyEquippedTool(new EquippedTool { Id = new FixedString64Bytes(id ?? string.Empty), Left = showLeft });
            foreach (ulong recipient in NetworkManager.ConnectedClientsIds)
                SendEquipmentTo(recipient);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SubmitToolSlotRpc(int slot, bool left)
        {
            requestedToolSlot = slot;
            requestedToolLeft = left;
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
                bool poseStale = hasRemotePose && (Time.unscaledTime - LastRemotePoseTime) > stalenessThreshold;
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
            IsUsingFallbackProxy = fallbackProxyEnabled && !metaAvatarAvailable;

            UpdateStalenessVisibility();
        }

        void PublishPose()
        {
            float minInterval = poseSendRateHz <= 0.0f ? 0.0f : 1.0f / poseSendRateHz;

            if (minInterval > 0.0f && Time.unscaledTime < nextPoseSendTime)
                return;

            nextPoseSendTime = Time.unscaledTime + minInterval;
            AvatarPose pose = AvatarPose.FromTransforms(
                transform,
                headAnchor,
                leftHandAnchor,
                rightHandAnchor);
            pose.Sequence = AllocatePoseSequence();

            byte hands = 0;
            if (IsControllerTracked(leftHandTrackingSource)) hands |= LeftTracked;
            if (IsControllerTracked(rightHandTrackingSource)) hands |= RightTracked;
            SubmitAvatarPoseRpc(pose, hands);
        }

        internal static bool IsControllerTracked(Transform controller) =>
            controller != null && controller.gameObject.activeInHierarchy &&
            controller.TryGetComponent(out Blockiverse.Core.IControllerTrackingState state) && state.IsTracked;

        internal static Transform FindController(Transform parent, bool left) =>
            parent.Find(left ? LeftControllerName : RightControllerName);

        internal bool TryResolveRemoteSwing(bool left, int slot, bool tool, out Vector3 head, out Vector3 hand)
        {
            head = hand = default;
            // Rendering may continue interpolating through a short network stall.
            // Interaction needs a recent authenticated sample, never the displayed fallback.
            if (!isActiveAndEnabled || !HasFreshRemotePose || Time.unscaledTime - LastRemotePoseTime > .25f ||
                (remoteTrackedHands & (left ? LeftTracked : RightTracked)) == 0 ||
                requestedToolSlot != slot || (tool && requestedToolLeft != left))
                return false;
            var pose = targetRemotePose;
            head = pose.RootPosition + pose.RootRotation * pose.HeadLocalPosition;
            hand = pose.RootPosition + pose.RootRotation * (left ? pose.LeftHandLocalPosition : pose.RightHandLocalPosition);
            return true;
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
        void SubmitAvatarPoseRpc(AvatarPose pose, byte trackedHands)
        {
            if (trackedHands > (LeftTracked | RightTracked)) return;
            remoteTrackedHands = trackedHands;
            // No explicit server-side apply here, and do not add one back.
            //
            // The fan-out below already applies the pose on a dedicated server. SendTo.NotOwner
            // does not mean "clients other than the owner" -- NotOwnerRpcTarget re-adds the server
            // whenever the owner is not the server, ServerRpcTarget selects LocalSendRpcTarget when
            // IsServer, and that invokes the handler in-process. So ReceiveAvatarPoseRpc runs here
            // on host AND dedicated server alike, and IsOwner is false for a remote player's rig.
            //
            // An earlier version added `if (IsServer && !IsHost) ApplyRemotePose(pose);` on the
            // belief that a dedicated server never received this leg. It did receive it; the extra
            // call was discarded by the pose-sequence guard in ApplyRemotePose, so the line was a
            // no-op whose comment was the actual harm -- it was quoted as evidence elsewhere that
            // server-side head positions go stale, which they do not.
            ReceiveAvatarPoseRpc(pose);
        }

        public void ApplyRemotePose(AvatarPose pose)
        {
            // Poses travel unreliably, so they can arrive out of order. Applying an older pose
            // after a newer one snaps a remote head backwards — the kind of jitter VR punishes
            // hardest. Sequence 0 means "unsequenced" (a directly applied pose) and is accepted.
            if (pose.Sequence != 0)
            {
                if (hasRemotePose && lastAppliedPoseSequence != 0 && !IsNewerPoseSequence(pose.Sequence, lastAppliedPoseSequence))
                    return;

                lastAppliedPoseSequence = pose.Sequence;
            }

            targetRemotePose = pose;
            LastRemotePoseTime = Time.unscaledTime;
            if (IsPoseStale)
            {
                IsPoseStale = false;
                UpdateStalenessVisibility();
            }
            if (!hasRemotePose)
            {
                smoothedRemotePose = pose;
                hasRemotePose = true;
                ApplyPose(smoothedRemotePose);
            }
        }

        // SendTo.NotOwner reproduces the old hand-built recipient list (every connected client
        // except the owner, host included) without the per-send list rebuild.
        [Rpc(SendTo.NotOwner, Delivery = RpcDelivery.Unreliable)]
        void ReceiveAvatarPoseRpc(AvatarPose pose)
        {
            if (IsOwner)
                return;

            ApplyRemotePose(pose);
        }

        // Serial-number comparison: correct across the uint wrap, unlike a plain '>'.
        static bool IsNewerPoseSequence(uint incoming, uint lastApplied) =>
            (int)(incoming - lastApplied) > 0;

        public void SetStreamStale(bool stale)
        {
            if (IsStreamStale != stale)
            {
                IsStreamStale = stale;
                UpdateStalenessVisibility();
            }
        }

        public static bool TryResolvePlayerHeadWorldPosition(NetworkObject playerObject, out Vector3 position)
        {
            position = default;
            if (playerObject == null)
                return false;

            BlockiverseNetworkAvatarRig avatarRig = playerObject.GetComponent<BlockiverseNetworkAvatarRig>();
            Transform headTransform = avatarRig?.HeadAnchor != null ? avatarRig.HeadAnchor : playerObject.transform;
            position = headTransform.position;
            return true;
        }

        public void UpdateStalenessVisibility()
        {
            // Meta entity visibility is presenter-owned (BlockiverseMetaAvatarPresenter ->
            // provider -> entity view flags). The rig must never SetActive the entity node:
            // the Avatar SDK only advances an entity's load pipeline while the behaviour is
            // active, so deactivating a not-yet-renderable entity deadlocks it — it can
            // never load, so it can never become available, so it is never reactivated.
            bool fallbackVisible = fallbackProxyEnabled && (IsStreamStale || !metaAvatarAvailable) && !IsPoseStale;

            if (fallbackRoot != null)
            {
                fallbackRoot.gameObject.SetActive(fallbackVisible);
            }

            // The SHADOW BODY is what casts the player's shadow, in every avatar mode — the
            // visible proxy above and the Meta avatar both cast nothing (the proxy by renderer
            // setting, the avatar because its shaders have no ShadowCaster pass). It stays active
            // regardless of which body is on screen; only two things turn it off:
            //  - a stale pose, because a shadow standing where a player no longer is, is worse
            //    than none; and
            //  - the OWNER'S OWN spawned network mirror. The local unspawned rig already casts
            //    the local player's shadow, and the mirror would stack a second, fighting caster
            //    on exactly the same spot (the relay hides the mirror's visuals for the same
            //    reason — see MetaAvatarStreamRelay).
            bool ownerMirror = IsSpawned && IsOwner && !IsSpawnedForTest;
            bool shadowBodyActive = fallbackProxyEnabled && !IsPoseStale && !ownerMirror;

            if (shadowBodyRoot != null)
            {
                shadowBodyRoot.gameObject.SetActive(shadowBodyActive);
            }

            // The fallback proxy serves both the never-available and the stale-stream
            // cases; keep the renderer state in lockstep with the root, otherwise a
            // stale Meta stream activates a root whose renderers were disabled when
            // the Meta avatar first became available and the player disappears.
            IsUsingFallbackProxy = fallbackVisible;

            if (IsPoseStale)
            {
                // Everything is hidden while the pose itself is stale; the fallback
                // root is inactive so no renderer state needs to change.
                FallbackRenderersVisible = false;
            }
            else
            {
                ApplyFallbackRendererVisibility();
            }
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

            // Every pose path — local tracking, test injection, relayed remote — ends here, so
            // the shadow body follows whichever body is being driven. This is also what fixes the
            // old single-capsule caster being pinned to the play-space origin: the layout is
            // rebuilt from the head pose, roomscale offset included.
            ApplyShadowBodyLayout(headPose, leftHandPose, rightHandPose);
        }

        void EnsureFallbackProxy()
        {
            fallbackRoot = EnsureChild(transform, fallbackRoot, FallbackRootName);
            headAnchor = EnsureChild(fallbackRoot, headAnchor, HeadAnchorName);
            leftHandAnchor = EnsureChild(fallbackRoot, leftHandAnchor, LeftHandAnchorName);
            rightHandAnchor = EnsureChild(fallbackRoot, rightHandAnchor, RightHandAnchorName);

            headAnchor.SetLocalPositionAndRotation(DefaultHeadLocalPosition, Quaternion.identity);
            leftHandAnchor.SetLocalPositionAndRotation(DefaultLeftHandLocalPosition, Quaternion.identity);
            rightHandAnchor.SetLocalPositionAndRotation(DefaultRightHandLocalPosition, Quaternion.identity);

            // VISIBLE parts never cast (ShadowCastingMode.Off): the shadow body below is the one
            // and only shadow source, so both avatar modes throw the identical full-body
            // silhouette and nothing can double-cast against it.
            EnsurePrimitive(
                fallbackRoot,
                BodyName,
                PrimitiveType.Capsule,
                new Vector3(0.0f, 0.85f, 0.0f),
                Quaternion.identity,
                new Vector3(0.36f, 0.72f, 0.36f),
                ShadowCastingMode.Off);

            EnsurePrimitive(
                headAnchor,
                HeadVisualName,
                PrimitiveType.Cube,
                Vector3.zero,
                Quaternion.identity,
                new Vector3(0.28f, 0.24f, 0.28f),
                ShadowCastingMode.Off);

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
        // palette's URP/Lit (via Shader.Find) is proven to survive Quest shader stripping because
        // the visible hands ship on it. CreatePrimitive's default material is NOT safe to rely on
        // — URP's pipeline defaultMaterial is editor-only, so a player build falls back to the
        // built-in Standard shader, which a URP Android build strips: the shadow would vanish on
        // device only, silently.
        void EnsureShadowBody()
        {
            shadowBodyRoot = EnsureChild(transform, shadowBodyRoot, ShadowBodyRootName);

            shadowHead = EnsureShadowPart(shadowHead, ShadowHeadName);
            shadowTorso = EnsureShadowPart(shadowTorso, ShadowTorsoName);
            shadowLeftArm = EnsureShadowPart(shadowLeftArm, ShadowLeftArmName);
            shadowRightArm = EnsureShadowPart(shadowRightArm, ShadowRightArmName);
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

        // Lays the block body out from the same three poses that drive the anchors — local
        // tracking and relayed remote poses both funnel through ApplyLocalPose, so this is the
        // single seam through which every mode's movement reaches the shadow.
        void ApplyShadowBodyLayout(Pose headPose, Pose leftHandPose, Pose rightHandPose)
        {
            if (shadowBodyRoot == null)
                return;

            ShadowBodyLayout layout = BlockiverseShadowBodySolver.Solve(headPose, leftHandPose, rightHandPose);
            ApplyShadowPart(shadowHead, layout.Head);
            ApplyShadowPart(shadowTorso, layout.Torso);
            ApplyShadowPart(shadowLeftArm, layout.LeftArm);
            ApplyShadowPart(shadowRightArm, layout.RightArm);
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
            ApplyFallbackMaterialColor(fallbackMaterial, color);

            foreach (Renderer fallbackRenderer in fallbackRenderers)
            {
                if (fallbackRenderer == null)
                    continue;

                fallbackRenderer.sharedMaterial = fallbackMaterial;
            }

            // The shadow body gets the same material, and NOT because of its colour (a
            // ShadowsOnly renderer is never seen): the material's shader is what supplies the
            // ShadowCaster pass, and this one — URP/Lit via Shader.Find in
            // CreateFallbackMaterial — is proven to survive Quest shader stripping because the
            // visible hands ship on it. CreatePrimitive's default material carries no such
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
            bool showThirdPersonProxy = IsUsingFallbackProxy && ShouldRenderThirdPersonFallbackVisuals();
            bool showFirstPersonHands = IsUsingFallbackProxy &&
                firstPersonFallbackVisualsEnabled &&
                !firstPersonFallbackVisualsSuppressed;
            bool anyVisible = false;

            if (fallbackRenderers == null)
                return;

            foreach (Renderer fallbackRenderer in fallbackRenderers)
            {
                if (fallbackRenderer == null)
                    continue;

                bool visible = showThirdPersonProxy ||
                    (showFirstPersonHands && IsFirstPersonFallbackRenderer(fallbackRenderer));
                fallbackRenderer.enabled = visible;

                // Never casts — re-asserted here so a stray write elsewhere self-heals. The
                // player's shadow comes from the dedicated Shadow Body rig instead (Eric's
                // design, 2026-08-24): a full block body, ShadowsOnly, driven by the same poses,
                // so BOTH avatar modes throw one identical full-body silhouette. This line has
                // flip-flopped twice before (no-shadow when hands were all a player had, then
                // cast-everything once full avatars worked); the shadow body is what ended the
                // oscillation by splitting "what you see" from "what casts".
                fallbackRenderer.shadowCastingMode = ShadowCastingMode.Off;

                anyVisible |= visible;
            }

            FallbackRenderersVisible = anyVisible;
        }

        bool ShouldRenderThirdPersonFallbackVisuals()
        {
            return IsSpawned && !IsOwner;
        }

        static bool IsFirstPersonFallbackRenderer(Renderer fallbackRenderer)
        {
            return fallbackRenderer.transform.name == LeftHandVisualName ||
                fallbackRenderer.transform.name == RightHandVisualName;
        }

        void ResolveTrackingSources()
        {
            if (headTrackingSource == null && Camera.main != null)
                headTrackingSource = Camera.main.transform;

            ResolveHandSourcesFromKnownRig();

            if ((leftHandTrackingSource == null || rightHandTrackingSource == null) &&
                Time.unscaledTime >= nextTrackingFallbackSearchTime)
            {
                nextTrackingFallbackSearchTime = Time.unscaledTime + TrackingFallbackSearchIntervalSeconds;

                if (leftHandTrackingSource == null)
                    leftHandTrackingSource = FindNamedTransformGlobally(LeftControllerName);

                if (rightHandTrackingSource == null)
                    rightHandTrackingSource = FindNamedTransformGlobally(RightControllerName);
            }

            if (rootTrackingSource == null)
                rootTrackingSource = InferTrackingRootSource();
        }

        void ResolveHandSourcesFromKnownRig()
        {
            Transform cameraOffset = ResolveCameraOffset();

            if (leftHandTrackingSource == null)
                leftHandTrackingSource = cameraOffset != null ? cameraOffset.Find(LeftControllerName) : null;

            if (rightHandTrackingSource == null)
                rightHandTrackingSource = cameraOffset != null ? cameraOffset.Find(RightControllerName) : null;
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
            Transform source = headTrackingSource ?? leftHandTrackingSource ?? rightHandTrackingSource;
            Transform root = source != null ? source.root : null;
            return root != null && root != source && root != transform ? root : null;
        }

        static Transform FindNamedTransformGlobally(string targetName)
        {
            foreach (Transform candidate in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (candidate.name == targetName)
                    return candidate;
            }

            return null;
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
        // VISIBLE proxy parts (Off — they must never cast, the shadow body is the single caster)
        // and the SHADOW BODY parts (ShadowsOnly — they must never be seen). A default here would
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
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");

            if (shader == null)
                shader = Shader.Find("Standard");

            if (shader == null)
                shader = Shader.Find("Sprites/Default");

            var material = new Material(shader)
            {
                name = "Blockiverse Fallback Proxy Avatar",
            };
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
            /// costs nothing because q and -q are the same rotation — the whole quaternion is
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
