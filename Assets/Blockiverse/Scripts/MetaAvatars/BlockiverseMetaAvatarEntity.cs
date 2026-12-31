using System.Collections.Generic;
using Oculus.Avatar2;
using UnityEngine;

namespace Blockiverse.MetaAvatars
{
    /// <summary>
    /// Configures and owns an <see cref="OvrAvatarEntity"/> for Blockiverse VR.
    ///
    /// Local first-person mode: FirstPerson view with Full manifestation — the player sees
    /// their own hands, arms, and torso (the SDK's first-person geometry has no head and no
    /// legs by design; there is no supported way to show the local player their own legs).
    /// Remote third-person mode: ThirdPerson view with Full manifestation — the complete
    /// body including legs.
    ///
    /// The entity transform is the SDK's tracking-space root. It must stay at an identity
    /// local pose under the rig root (local player) or the network player object (remote),
    /// both of which represent the floor-level tracking origin. It must never be moved to
    /// the head: the SDK positions every joint relative to this root.
    ///
    /// Lifecycle:
    ///   1. MetaHorizonAvatarProvider creates the entity object inactive.
    ///   2. ConfigurePresentation() stages creation flags (view/manifestation/features).
    ///   3. EnsureInputManager() wires the rig's avatar input manager.
    ///   4. The provider activates the object so Awake() runs SDK setup.
    ///   5. CreateConfiguredEntity() creates the native entity with staged flags and input.
    ///   6. TryLoadUserAvatar(userId) starts the CDN load once platform auth resolves.
    /// </summary>
    public sealed class BlockiverseMetaAvatarEntity : OvrAvatarEntity
    {
        static readonly CAPI.ovrAvatar2JointType[] ArmJoints =
        {
            CAPI.ovrAvatar2JointType.LeftArmUpper, CAPI.ovrAvatar2JointType.LeftArmLower,
            CAPI.ovrAvatar2JointType.LeftHandWrist, CAPI.ovrAvatar2JointType.RightArmUpper,
            CAPI.ovrAvatar2JointType.RightArmLower, CAPI.ovrAvatar2JointType.RightHandWrist
        };

        readonly List<OvrAvatarRenderable> bodyParts = new();
        [SerializeField] OvrAvatarCustomHandPose leftBlockPose, rightBlockPose;
        BlockGrasp leftGrasp, rightGrasp;

        internal void SetBlockGrasp(bool left, bool holding, bool relax)
        {
            var pose = left ? leftBlockPose : rightBlockPose;
            if (pose == null || configuredMode != MetaAvatarPresentationMode.LocalFirstPerson) return;
            bool available = isActiveAndEnabled && IsCreated && !IsApplyingModels && HasJoints &&
                CurrentState is AvatarState.UserAvatar or AvatarState.FastLoad or AvatarState.DefaultAvatar;
            ref var grasp = ref (left ? ref leftGrasp : ref rightGrasp);
            grasp.Set(pose, left, available && holding, available && relax, CurrentState, Time.unscaledDeltaTime);
        }
        AvatarLOD localLod;
        Shader errorShader;
        bool loadEventsSubscribed;
        public CAPI.ovrAvatar2LoadRequestFailure LastFailure { get; private set; }
        public long LastResponseCode { get; private set; }
        public CAPI.ovrAvatar2EntityViewFlags PresentationView =>
            configuredMode == MetaAvatarPresentationMode.LocalFirstPerson
                ? CAPI.ovrAvatar2EntityViewFlags.FirstPerson
                : CAPI.ovrAvatar2EntityViewFlags.ThirdPerson;

        internal bool IsMirrorCopy { get; set; }

        protected override void OnRenderableCreated(OvrAvatarRenderable newRenderable)
        {
            base.OnRenderableCreated(newRenderable);
            // Preserve controller meshes hidden by the SDK. Only the application's
            // body meshes should be revealed when the fallback hands are retired.
            if (!newRenderable.IsHidden)
            {
                bodyParts.Add(newRenderable);
                newRenderable.IsHidden = !presentationVisible;
            }
            if (!IsMirrorCopy)
                return;

            // Avatar SDK creates new renderer objects for each model and LOD. A Unity
            // child does not inherit its parent's layer when SetParent is called.
            newRenderable.gameObject.layer = gameObject.layer;
            if (newRenderable.rendererComponent != null)
                newRenderable.rendererComponent.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        protected override void OnRenderableDisposed(OvrAvatarRenderable disposedRenderable)
        {
            bodyParts.Remove(disposedRenderable);
            base.OnRenderableDisposed(disposedRenderable);
        }

        protected override void ConfigureEntity()
        {
            base.ConfigureEntity();
            errorShader = Shader.Find("Hidden/InternalErrorShader");
            SetActiveView(PresentationView);
            if (configuredMode == MetaAvatarPresentationMode.LocalFirstPerson && AvatarLODManager.hasInstance)
            {
                // The XR camera is a sibling of the avatar. The SDK only auto-detects children.
                localLod = AvatarLOD;
                AvatarLODManager.Instance.firstPersonAvatarLod = localLod;
            }
        }

        protected override void OnDestroyCalled()
        {
            if (!ReferenceEquals(localLod, null) && AvatarLODManager.hasInstance &&
                ReferenceEquals(AvatarLODManager.Instance.firstPersonAvatarLod, localLod))
                AvatarLODManager.Instance.firstPersonAvatarLod = null;
            localLod = null;
            bodyParts.Clear();
            if (Blockiverse.Core.WristHand.LocalJoint == WristPosition)
                Blockiverse.Core.WristHand.LocalJoint = null;
            base.OnDestroyCalled();
        }

        // Disable the default CreateEntity-on-Awake behavior so MetaHorizonAvatarProvider can
        // set _creationInfo flags and wire the InputManager before the entity is created.
        protected override bool CreateEntityOnAwake => false;

        /// <summary>A model (default or user) is loaded and drawable. Policy about *which*
        /// model is acceptable to present lives in the provider, not here.</summary>
        public bool IsRenderableReady =>
            IsCreated &&
            CurrentState >= AvatarState.DefaultAvatar &&
            !IsApplyingModels && GetActiveView() == PresentationView &&
            GetActiveManifestation() == CAPI.ovrAvatar2EntityManifestationFlags.Full &&
            HasDrawableParts();

        bool HasDrawableParts()
        {
            // Visible is the native node selection. Renderer.isVisible would deadlock
            // while the proxy is on screen or the user is looking away.
            bool found = false;
            foreach (var part in bodyParts)
            {
                if (part == null || !part.Visible)
                    continue;
                Renderer target = part.rendererComponent;
                if (target == null)
                    return false;
                Material material = target.sharedMaterial;
                Shader shader = material != null ? material.shader : null;
                if (shader == null || shader == errorShader || !shader.isSupported)
                    return false;
                found = true;
            }
            return found;
        }

        /// <summary>True from TryLoadUserAvatar until the SDK reports success or failure.</summary>
        public bool UserAvatarLoadInFlight { get; private set; }

        /// <summary>True when the most recent user-avatar load attempt failed.</summary>
        public bool UserAvatarLoadFailed { get; private set; }

        /// <summary>The user id handed to the most recent TryLoadUserAvatar call.</summary>
        public ulong RequestedUserId { get; private set; }

        /// <summary>A CDN/preset avatar (not the generic default) is loaded and drawable.
        /// Poll this alongside the events: the SDK's OnUserAvatarLoadedEvent fires only on
        /// the FIRST transition into the UserAvatar state, so a second successful load on
        /// the same entity completes without any event.</summary>
        public bool HasUserAvatarModel => CurrentState == AvatarState.UserAvatar;

        bool presentationVisible = true;
        MetaAvatarPresentationMode configuredMode = MetaAvatarPresentationMode.RemoteThirdPerson;

        /// <summary>
        /// Share render filters across every instance. The SDK caches the model
        /// by identity, while the input source and active view belong to the instance.
        /// </summary>
        public void ConfigurePresentation(MetaAvatarPresentationMode mode, bool hideHeadForFirstPerson)
        {
            // hideHeadForFirstPerson is retained for interface stability but unused: the
            // SDK's FirstPerson view geometry has no head at all.
            _ = hideHeadForFirstPerson;

            bool isLocal = mode == MetaAvatarPresentationMode.LocalFirstPerson;

            if (IsCreated)
            {
                if (mode != configuredMode)
                {
                    Debug.LogWarning(
                        $"[BlockiverseMetaAvatarEntity] Refusing to switch presentation mode from {configuredMode} " +
                        $"to {mode} on a created entity. Recreate it to change the tracking source.", this);
                }
                return;
            }

            configuredMode = mode;
            // GPU skinning doesn't expose bone transforms by default.
            // Register the six monitored joints before native creation.
            if (isLocal) _criticalJointTypes = (CAPI.ovrAvatar2JointType[])ArmJoints.Clone();
            // Includes both views, Full body, all LODs/submeshes and Light quality.
            _creationInfo.renderFilters = CAPI.OvrAvatar2_DefaultLoadFiltersFullManifestation;
            SetActiveManifestation(_creationInfo.renderFilters.manifestationFlags);
            // Local avatars animate from live tracking (Preset_Default includes the
            // Animation feature); remote avatars are posed purely by ApplyStreamData.
            _creationInfo.features = isLocal
                ? CAPI.ovrAvatar2EntityFeatures.Preset_Default
                : CAPI.ovrAvatar2EntityFeatures.Preset_Remote;

            if (!isLocal && InputManager != null)
                SetInputManager(null);
            SetIsLocal(isLocal);
        }

        /// <summary>
        /// Keep the selected native view, pose processing and model loading active.
        /// Hiding the whole view can suppress the very renderables we must inspect.
        /// </summary>
        public void SetPresentationVisible(bool visible)
        {
            if (presentationVisible == visible)
                return;

            presentationVisible = visible;
            foreach (var renderable in bodyParts)
                if (renderable != null)
                    renderable.IsHidden = !visible;

            if (visible && IsCreated)
            {
                if (GetActiveView() != PresentationView)
                    SetActiveView(PresentationView);
                ApplyShadowCasting();
            }
        }

        public bool CreateConfiguredEntity(OvrAvatarInputManagerBehavior inputManager = null)
        {
            EnsureInputManager(inputManager);

            if (IsCreated)
                return true;

            if (!OvrAvatarManager.hasInstance || !OvrAvatarManager.initialized)
                return false;

            SubscribeLoadEvents();
            CreateEntity();

            return IsCreated;
        }

        public void EnsureInputManager(OvrAvatarInputManagerBehavior inputManager = null)
        {
            // A mirror or a peer can share a parent with the XRI rig. It must never
            // bind to that rig's live input in place of its received pose stream.
            if (configuredMode != MetaAvatarPresentationMode.LocalFirstPerson)
                return;
            Blockiverse.Core.WristHand.LocalJoint = WristPosition;
            OvrAvatarInputManagerBehavior resolvedInputManager = inputManager ?? ResolveInputManager();
            if (resolvedInputManager is BlockiverseXriAvatarInputManager rig)
                rig.LocalEntity = this;
            if (resolvedInputManager != null)
                SetInputManager(resolvedInputManager);
        }

        Vector3? WristPosition(bool left)
        {
            if (!TryArm(left, out var arm)) return null;
            return transform.TransformPoint(arm.Wrist);
        }

        internal bool TryArm(bool left, out AvatarArmReach arm)
        {
            arm = default;
            if (!isActiveAndEnabled || !IsCreated || !HasJoints ||
                configuredMode != MetaAvatarPresentationMode.LocalFirstPerson) return false;
            int index = left ? 0 : 3;
            var shoulder = GetSkeletonTransformByType(ArmJoints[index]);
            var elbow = GetSkeletonTransformByType(ArmJoints[index + 1]);
            var wrist = GetSkeletonTransformByType(ArmJoints[index + 2]);
            if (shoulder == null || elbow == null || wrist == null) return false;
            var space = transform;
            arm = new AvatarArmReach(space.InverseTransformPoint(shoulder.position),
                space.InverseTransformPoint(elbow.position), space.InverseTransformPoint(wrist.position));
            return arm.Valid;
        }

        public bool TryLoadUserAvatar(ulong userId)
        {
            if (!IsCreated || userId == 0 || UserAvatarLoadInFlight)
                return false;

            SubscribeLoadEvents();
            LastFailure = CAPI.ovrAvatar2LoadRequestFailure.None;
            LastResponseCode = 0;
            RequestedUserId = userId;
            _userId = userId;

            // A synchronous rejection has no later failure event. Mark the attempt
            // before calling native code and roll it back if the request is rejected.
            UserAvatarLoadInFlight = true;
            UserAvatarLoadFailed = false;
            try
            {
                if (LoadUserWithFilters(in _creationInfo.renderFilters))
                    return true;
            }
            catch
            {
                AbandonUserAvatarLoadTracking();
                throw;
            }
            AbandonUserAvatarLoadTracking();
            return false;
        }

        /// <summary>
        /// Abandon tracking of an in-flight user-avatar load (the SDK never reports
        /// cancelled requests, and success events fire only once per entity). Marks the
        /// attempt failed so retry logic re-engages.
        /// </summary>
        public void AbandonUserAvatarLoadTracking()
        {
            if (!UserAvatarLoadInFlight)
                return;

            UserAvatarLoadInFlight = false;
            UserAvatarLoadFailed = true;
        }

        public bool ConfirmUserModel(ulong expectedUser)
        {
            // The SDK fires OnUserAvatarLoadedEvent only on the initial transition.
            if (expectedUser == 0 || RequestedUserId != expectedUser || UserAvatarLoadFailed ||
                !HasUserAvatarModel || IsApplyingModels)
                return false;
            UserAvatarLoadInFlight = false;
            return true;
        }

        public bool TryLoadPresetAvatar(string presetPath)
        {
            if (!IsCreated || string.IsNullOrWhiteSpace(presetPath))
                return false;

            return LoadAssets(new[] { presetPath }, AssetSource.Zip);
        }

        void SubscribeLoadEvents()
        {
            if (loadEventsSubscribed)
                return;

            loadEventsSubscribed = true;
            OnUserAvatarLoadedEvent.AddListener(HandleUserAvatarLoaded);
            OnLoadFailedEvent.AddListener(HandleLoadFailed);
        }

        void HandleUserAvatarLoaded(OvrAvatarEntity entity)
        {
            if (UserAvatarLoadInFlight)
            {
                UserAvatarLoadInFlight = false;
                UserAvatarLoadFailed = false;
                Debug.Log($"[Avatar] Model callback at {Time.realtimeSinceStartupAsDouble:0.00}s.", this);
            }
            ApplyShadowCasting();
        }

        /// <summary>
        /// Keep renderer shadow flags correct across LOD changes. The SDK shaders
        /// lack ShadowCaster passes, so the proxy provides the actual body shadow.
        /// </summary>
        public void ApplyShadowCasting()
        {
            if (IsMirrorCopy)
                return;

            foreach (Renderer avatarRenderer in GetComponentsInChildren<Renderer>(includeInactive: true))
                avatarRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        void HandleLoadFailed(OvrAvatarEntity entity, CAPI.ovrAvatar2LoadRequestInfo requestInfo)
        {
            // Only user (CDN) request failures end the tracked attempt: the SDK raises this
            // event for every failed load request on the entity, including preset zips and
            // asset requests, and attributing those to the profile load schedules spurious
            // retries. The provider owns retry policy and backoff.
            if (!UserAvatarLoadInFlight || requestInfo.type != CAPI.ovrAvatar2LoadRequestType.User)
                return;

            Debug.LogWarning($"[Avatar] Model failure at {Time.realtimeSinceStartupAsDouble:0.00}s " +
                $"({requestInfo.failedReason}, response {requestInfo.responseCode}).", this);
            LastFailure = requestInfo.failedReason;
            LastResponseCode = requestInfo.responseCode;
            UserAvatarLoadInFlight = false;
            UserAvatarLoadFailed = true;
        }

        OvrAvatarInputManagerBehavior ResolveInputManager()
        {
            return GetComponent<OvrAvatarInputManagerBehavior>()
                ?? GetComponentInParent<OvrAvatarInputManagerBehavior>(true)
                ?? GetComponentInChildren<OvrAvatarInputManagerBehavior>(true);
        }
    }
}
