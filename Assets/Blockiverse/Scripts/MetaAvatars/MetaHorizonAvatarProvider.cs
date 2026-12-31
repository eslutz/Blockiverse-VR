using System;
using Blockiverse.MetaPlatform;
using Oculus.Avatar2;
using Oculus.Platform;
using Oculus.Platform.Models;
using UnityEngine;

namespace Blockiverse.MetaAvatars
{
    /// <summary>
    /// Loads and presents the Meta Horizon avatar on Quest.
    ///
    /// Acquire a signed-in model only after both live gates pass. Keep block
    /// hands or the network proxy until a drawable, tracked model is available.
    /// Each client fetches peer models with its own token and applies network poses.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MetaHorizonAvatarProvider : MonoBehaviour, IBlockiverseMetaAvatarProvider
    {
        /// <summary>Root object the bootstrapper authors into the Boot scene: an inactive,
        /// fully-configured Avatar SDK manager (shader configs, GPU skinning shaders, LOD
        /// manager). It stays inactive in the editor so desktop tests never load avatar
        /// native libraries; the provider activates it on Quest.</summary>
        public const string SdkManagerObjectName = "Meta Avatar SDK Manager";

        const string AvatarEntityName = "Meta Horizon Avatar Entity";
#if UNITY_ANDROID && !UNITY_EDITOR
        const int AvatarManagerMaxConcurrentAvatarsLoading = 4;
        const int AvatarManagerMaxConcurrentResourcesLoading = 2;
#endif

        [SerializeField] BlockiverseMetaAvatarEntity avatarEntity;
        [SerializeField] OvrAvatarEntity.StreamLOD streamLod = OvrAvatarEntity.StreamLOD.Medium;
        [SerializeField] bool preferLoggedInUserAvatar = true;
        [SerializeField] bool loadFallbackPreset;
        [SerializeField] string fallbackPresetPath = "0";
        [SerializeField] string fallbackReason = "Meta Horizon avatar has not loaded yet.";

        byte[] streamBuffer = Array.Empty<byte>();
        byte[] recordedStreamData = Array.Empty<byte>();
        int recordedFrame = -1;
        internal bool IsMirrorCopy { get; set; }
        MetaAvatarPresentationMode mode = MetaAvatarPresentationMode.RemoteThirdPerson;
        bool hasAppliedRemoteStream;
        bool avatarPresentationUnlocked;
#if UNITY_ANDROID && !UNITY_EDITOR
        bool lastPresentation;
        BlockiverseXriAvatarInputManager tracking;
        string lastStage;
        AvatarLoadRetry retries;
#endif
        ulong localUserId;
        ulong remoteUserId;

#if UNITY_ANDROID && !UNITY_EDITOR
        enum LocalLoadPhase
        {
            NotStarted,
            RequestingAccessToken,
            RequestingLoggedInUser,
            LoadingUserAvatar,
            Loaded,
            FailedWaitingForRetry,
            Stopped,
            PresetRequested
        }

        LocalLoadPhase localLoadPhase = LocalLoadPhase.NotStarted;
        float phaseStartedTime;
        bool presetStopgapRequested;
        // Platform callbacks cannot be cancelled; a timed-out attempt's late callback must
        // not re-enter the machine (it could clobber a healthy successor chain, or restart
        // a settled one and wedge on the SDK's first-time-only success event). Every issued
        // request captures the generation; stale generations are dropped.
        int platformAttemptGeneration;
        bool hideLocalHead;
        float nextCreationTime;
        bool remoteRequestPending;
        float remoteLoadStartedTime;

        const float PlatformCallbackTimeoutSeconds = 30.0f;
        const float UserAvatarLoadTimeoutSeconds = 90.0f;
#endif

        public bool PreferLoggedInUserAvatar => preferLoggedInUserAvatar;
        public bool LoadFallbackPresetEnabled => loadFallbackPreset;
        public string FallbackPresetPath => fallbackPresetPath;
        public ulong RemoteUserId => remoteUserId;

        public bool IsAvatarReady
        {
            get
            {
                if (avatarEntity == null)
                    return false;
#if UNITY_ANDROID && !UNITY_EDITOR
                if (!BlockiverseMetaPlatformRuntime.CanUseProfile)
                    return false;
#endif
                return avatarPresentationUnlocked && isActiveAndEnabled;
            }
        }

        public string FallbackReason => IsAvatarReady ? string.Empty : fallbackReason;

        public void Configure(MetaAvatarTrackingSources sources, MetaAvatarPresentationMode presentationMode, bool hideFirstPersonHead)
        {
            mode = presentationMode;
#if UNITY_ANDROID && !UNITY_EDITOR
            hideLocalHead = hideFirstPersonHead;
            // The manager and live policy must be ready before an entity's Awake.
            if (avatarEntity == null || !BlockiverseMetaPlatformRuntime.CanUseProfile)
                return;
#else
            EnsureAvatarEntity(presentationMode, hideFirstPersonHead);
#endif

            if (avatarEntity == null)
                return;

            // For a pre-existing entity (e.g. from a previous Configure call), update its
            // presentation and tracking. For newly-created entities these calls already ran
            // inside EnsureAvatarEntity(), so they are idempotent here.
            OvrAvatarInputManagerBehavior inputManager = ResolveInputManager();
            avatarEntity.ConfigurePresentation(presentationMode, hideFirstPersonHead);
            avatarEntity.EnsureInputManager(inputManager);
            _ = sources;
        }

        void OnDisable()
        {
            SetEntityVisible(false);
            avatarPresentationUnlocked = false;
            hasAppliedRemoteStream = false;
            recordedFrame = -1;
#if UNITY_ANDROID && !UNITY_EDITOR
            // A callback may arrive after a rig was disabled and re-enabled.
            platformAttemptGeneration++;
            if (localLoadPhase is LocalLoadPhase.RequestingAccessToken or LocalLoadPhase.RequestingLoggedInUser)
                localLoadPhase = LocalLoadPhase.NotStarted;
#endif
        }

        static readonly int Exposure = Shader.PropertyToID("u_Exposure");
        BlockiverseMetaAvatarEntity litEntity;
        static readonly int LocalLight = Shader.PropertyToID("_BvGripRadiance");
        Color appliedLight;
        float appliedExposure;

        // Use the Style 2 entity material API. The SDK owns its property blocks
        // (including skinning data) and reapplies these values on LOD switches.
        internal void SetLocalExposure(float value, Color light)
        {
            if (avatarEntity == null || avatarEntity.Material == null) return;
            if (litEntity == avatarEntity && Mathf.Abs(appliedExposure - value) < .015f &&
                ((Vector4)(appliedLight - light)).sqrMagnitude < .0002f) return;
            avatarEntity.Material.SetVector(LocalLight, (Vector4)light);
            appliedLight = light;
            avatarEntity.Material.SetFloat(Exposure, value);
            avatarEntity.ApplyMaterial();
            litEntity = avatarEntity;
            appliedExposure = value;
        }

        public void TickProvider()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!BlockiverseMetaPlatformRuntime.CanUseProfile)
            {
                fallbackReason = !BlockiverseMetaPlatformRuntime.IsEntitled
                    ? "Meta Horizon avatar is waiting for application entitlement."
                    : BlockiversePlatformFeaturePolicy.AvatarFallbackReason(BlockiverseUserAgeCategoryService.Current);
                avatarPresentationUnlocked = false;
                hasAppliedRemoteStream = false;
                SetEntityVisible(false);
                ReportStage("Waiting for platform eligibility");
                return;
            }

            bool local = mode == MetaAvatarPresentationMode.LocalFirstPerson;
            if (!local && remoteUserId == 0)
                return;
            if (local && tracking == null)
                tracking = ResolveInputManager() as BlockiverseXriAvatarInputManager;
            if (local && (tracking == null || !tracking.HasUsableTracking))
            {
                avatarPresentationUnlocked = false;
                recordedFrame = -1;
                fallbackReason = "Meta avatar is waiting for headset and grip tracking.";
                SetEntityVisible(false);
                ReportStage("Waiting for XRI tracking");
                return;
            }

            if (avatarEntity == null || !avatarEntity.IsCreated)
            {
                if (Time.unscaledTime < nextCreationTime)
                    return;

                nextCreationTime = Time.unscaledTime + 1f;
                if (!EnsureAvatarManager())
                {
                    fallbackReason = "Meta Horizon avatar is waiting for the configured SDK manager.";
                    ReportStage("Waiting for configured manager");
                    return;
                }

                EnsureAvatarEntity(mode, hideLocalHead);
                var input = local ? tracking : null;
                if (mode == MetaAvatarPresentationMode.LocalFirstPerson &&
                    (input == null || input.InputTrackingProvider == null || input.InputControlProvider == null))
                {
                    fallbackReason = "Meta Horizon avatar is waiting for XRI tracking and control providers.";
                    ReportStage("Waiting for XRI providers");
                    return;
                }

                if (avatarEntity == null || !avatarEntity.CreateConfiguredEntity(input))
                {
                    fallbackReason = "Meta Horizon avatar entity could not be created.";
                    ReportStage("Entity creation failed");
                    return;
                }

                ReportStage(local ? "Configured manager, XRI and local entity ready" : "Remote entity ready");
            }

            if (mode == MetaAvatarPresentationMode.LocalFirstPerson)
                TickLocalAvatarLoad();
            else
                TickRemoteAvatarLoad();
#endif

            RefreshPresentationUnlock();
        }

        public bool TryRecordStream(out byte[] streamData)
        {
            streamData = Array.Empty<byte>();

            if (mode != MetaAvatarPresentationMode.LocalFirstPerson || avatarEntity == null || !IsAvatarReady)
                return false;

            // A nearby mirror and the LAN relay can sample the same local pose.
            if (recordedFrame == Time.frameCount)
            {
                streamData = recordedStreamData;
                return true;
            }

            uint byteCount = avatarEntity.RecordStreamData_AutoBuffer(streamLod, ref streamBuffer);
            if (byteCount == 0)
                return false;

            int streamLength = checked((int)byteCount);
            if (recordedStreamData.Length != streamLength)
                recordedStreamData = new byte[streamLength];

            Array.Copy(streamBuffer, recordedStreamData, streamLength);
            recordedFrame = Time.frameCount;
            streamData = recordedStreamData;
            return true;
        }

        public void ApplyStreamData(byte[] streamData) => TryApplyStreamData(streamData);

        internal bool TryApplyStreamData(byte[] streamData)
        {
            if (mode != MetaAvatarPresentationMode.RemoteThirdPerson)
                return false;

            if (avatarEntity == null || !isActiveAndEnabled || !BlockiverseMetaPlatformRuntime.CanUseProfile ||
                !avatarEntity.IsCreated || !avatarEntity.ConfirmUserModel(remoteUserId) ||
                !avatarEntity.VerifyCanApplyStreaming() || streamData == null || streamData.Length == 0)
            {
                hasAppliedRemoteStream = false;
                avatarPresentationUnlocked = false;
                SetEntityVisible(false);
                return false;
            }

            hasAppliedRemoteStream = avatarEntity.ApplyStreamData(streamData);
            if (!hasAppliedRemoteStream)
                fallbackReason = "Remote Meta Horizon avatar stream is waiting for a ready entity.";

            RefreshPresentationUnlock();
            return hasAppliedRemoteStream;
        }

        public bool TryGetLocalUserId(out ulong userId)
        {
            userId = BlockiverseMetaPlatformRuntime.CanUseProfile ? localUserId : 0;
            return userId != 0;
        }

        public void ConfigureRemoteUserAvatar(ulong userId)
        {
            if (remoteUserId == userId)
                return;

            // A user-model event identifies the entity, not its previous owner.
            // Retire the old instance so a late callback cannot attach a previous face.
            hasAppliedRemoteStream = false;
            avatarPresentationUnlocked = false;
            SetEntityVisible(false);
#if UNITY_ANDROID && !UNITY_EDITOR
            if (avatarEntity != null && avatarEntity.transform.parent == transform)
            {
                avatarEntity.name = "Retired avatar";
                Destroy(avatarEntity.gameObject);
                avatarEntity = null;
            }
#endif
            remoteUserId = userId;
#if UNITY_ANDROID && !UNITY_EDITOR
            // A new peer identity deserves a fresh retry budget.
            retries = default;
            remoteRequestPending = false;
            nextCreationTime = 0;
#endif
        }

        /// <summary>
        /// Presentation-owned visibility for the avatar entity. Never toggles the entity's
        /// GameObject: the SDK only advances loading while the behaviour is active, so
        /// deactivating a not-yet-ready entity deadlocks it into never becoming ready.
        /// </summary>
        public void SetEntityVisible(bool visible)
        {
            bool show = visible && IsAvatarReady;
            if (avatarEntity != null)
                avatarEntity.SetPresentationVisible(show);
#if UNITY_ANDROID && !UNITY_EDITOR
            if (show != lastPresentation)
            {
                lastPresentation = show;
                ReportStage(show ? "Avatar presentation enabled" : "Avatar presentation hidden");
            }
#endif
        }

        void RefreshPresentationUnlock()
        {
            // Re-evaluate on mesh replacement, lost tracking and failed stream application.
            avatarPresentationUnlocked = false;
            if (avatarEntity == null || !avatarEntity.IsRenderableReady)
                return;
            if (mode == MetaAvatarPresentationMode.RemoteThirdPerson)
                avatarPresentationUnlocked = hasAppliedRemoteStream && avatarEntity.ConfirmUserModel(remoteUserId);
#if UNITY_ANDROID && !UNITY_EDITOR
            else if (tracking != null && tracking.HasUsableTracking)
                avatarPresentationUnlocked = localLoadPhase == LocalLoadPhase.PresetRequested ||
                    (localLoadPhase == LocalLoadPhase.Loaded && avatarEntity.ConfirmUserModel(localUserId));
#endif
        }

        void EnsureAvatarEntity(
            MetaAvatarPresentationMode presentationMode = MetaAvatarPresentationMode.RemoteThirdPerson,
            bool hideFirstPersonHead = false)
        {
            if (avatarEntity != null)
                return;

            // A newly created entity needs a fresh stream and its own load chain.
            recordedFrame = -1;
            hasAppliedRemoteStream = false;
            avatarPresentationUnlocked = false;
            localUserId = 0;
#if UNITY_ANDROID && !UNITY_EDITOR
            platformAttemptGeneration++;
            localLoadPhase = LocalLoadPhase.NotStarted;
            retries = default;
            remoteRequestPending = false;
            presetStopgapRequested = false;
#endif
            Transform existing = transform.Find(AvatarEntityName);
            if (existing != null)
                avatarEntity = existing.GetComponent<BlockiverseMetaAvatarEntity>();

            if (avatarEntity != null)
                return;

#if UNITY_ANDROID && !UNITY_EDITOR
            // Create inactive so OvrAvatarEntity.Awake() cannot create the SDK entity before
            // Blockiverse has staged creation flags and the avatar input manager. The entity
            // stays at an identity local pose under this provider's transform — the rig root
            // locally, the network player object remotely — which is the tracking-space
            // origin the SDK expects as the avatar root.
            // The local-only template wires Meta's two disabled custom hand pose
            // components before activation. Mirrors and guests consume the stream.
            var template = presentationMode == MetaAvatarPresentationMode.LocalFirstPerson
                ? Resources.Load<GameObject>("BlockiverseLocalAvatar") : null;
            var entityObject = template != null ? Instantiate(template) : new GameObject(AvatarEntityName);
            entityObject.name = AvatarEntityName;
            entityObject.SetActive(false);
            entityObject.transform.SetParent(transform, false);
            if (!entityObject.TryGetComponent(out avatarEntity))
                avatarEntity = entityObject.AddComponent<BlockiverseMetaAvatarEntity>();
            if (IsMirrorCopy)
            {
                entityObject.layer = gameObject.layer;
                avatarEntity.IsMirrorCopy = true;
            }
            avatarEntity.SetPresentationVisible(false);

            avatarEntity.ConfigurePresentation(presentationMode, hideFirstPersonHead);
            if (presentationMode == MetaAvatarPresentationMode.LocalFirstPerson)
                avatarEntity.EnsureInputManager(tracking);
            entityObject.SetActive(true);
#else
            _ = presentationMode;
            _ = hideFirstPersonHead;
            fallbackReason = "Meta Horizon avatar entity is only created in Quest runtime.";
#endif
        }

        OvrAvatarInputManagerBehavior ResolveInputManager()
        {
            return GetComponent<OvrAvatarInputManagerBehavior>()
                ?? GetComponentInParent<OvrAvatarInputManagerBehavior>(true)
                ?? GetComponentInChildren<OvrAvatarInputManagerBehavior>(true);
        }

        public bool CanRequestLoggedInUserAvatarForCurrentAgeCategory(out string ageGateFallbackReason)
        {
            BlockiverseUserAgeCategoryState ageState = BlockiverseUserAgeCategoryService.Current;
            if (BlockiversePlatformFeaturePolicy.CanUseProfile(ageState))
            {
                ageGateFallbackReason = string.Empty;
                return true;
            }

            ageGateFallbackReason = BlockiversePlatformFeaturePolicy.AvatarFallbackReason(ageState);
            return false;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        void ReportStage(string stage)
        {
            if (lastStage == stage)
                return;
            lastStage = stage;
            string role = IsMirrorCopy ? "Mirror" : mode == MetaAvatarPresentationMode.LocalFirstPerson ? "Local" : "Peer";
            Debug.Log($"[Avatar] {role} at {Time.realtimeSinceStartupAsDouble:0.00}s. {stage}.", this);
        }

        static bool IsConfiguredManager(OvrAvatarManager manager) =>
            manager != null && manager.name == SdkManagerObjectName && manager.ShaderManager != null &&
            manager.TryGetComponent<AvatarLODManager>(out _) &&
            manager.TryGetComponent<GpuSkinningConfiguration>(out _);

        static bool EnsureAvatarManager()
        {
            if (!OvrAvatarManager.hasInstance)
            {
                foreach (var candidate in FindObjectsByType<OvrAvatarManager>(FindObjectsInactive.Include))
                {
                    if (!IsConfiguredManager(candidate))
                        continue;
                    if (!candidate.gameObject.activeSelf)
                        candidate.gameObject.SetActive(true);
                    break;
                }
            }

            if (!OvrAvatarManager.hasInstance || !IsConfiguredManager(OvrAvatarManager.Instance))
                return false;

            OvrAvatarManager manager = OvrAvatarManager.Instance;
            manager.MaxConcurrentAvatarsLoading = AvatarManagerMaxConcurrentAvatarsLoading;
            manager.MaxConcurrentResourcesLoading = AvatarManagerMaxConcurrentResourcesLoading;
            return OvrAvatarManager.initialized;
        }

        void TickLocalAvatarLoad()
        {
            if (avatarEntity == null || !avatarEntity.IsCreated)
            {
                fallbackReason = "Meta Horizon avatar entity is waiting for Avatar SDK initialization.";
                return;
            }

            switch (localLoadPhase)
            {
                case LocalLoadPhase.NotStarted:
                    StartLocalAvatarLoad();
                    break;

                case LocalLoadPhase.RequestingAccessToken:
                case LocalLoadPhase.RequestingLoggedInUser:
                    // A platform callback that never arrives must not hang the chain forever.
                    if (Time.unscaledTime - phaseStartedTime > PlatformCallbackTimeoutSeconds)
                        ScheduleRetry("Meta Platform request timed out.");
                    break;

                case LocalLoadPhase.LoadingUserAvatar:
                    // State poll first: the SDK's success event fires only on the FIRST
                    // transition into UserAvatar, so a re-load after an earlier success (or
                    // a race with a preset) completes eventlessly.
                    if (avatarEntity.ConfirmUserModel(localUserId) && avatarEntity.IsRenderableReady)
                    {
                        localLoadPhase = LocalLoadPhase.Loaded;
                        fallbackReason = string.Empty;
                        ReportStage("Signed-in model applied with supported materials");
                    }
                    else if (avatarEntity.UserAvatarLoadFailed)
                    {
                        ScheduleRetry("Meta Horizon avatar download failed.", true);
                    }
                    else if (Time.unscaledTime - phaseStartedTime > UserAvatarLoadTimeoutSeconds)
                    {
                        // The SDK never reports cancelled load requests; without this the
                        // machine waits on a dead flag for the whole session.
                        avatarEntity.AbandonUserAvatarLoadTracking();
                        ScheduleRetry("Meta Horizon avatar download timed out.");
                    }
                    break;

                case LocalLoadPhase.FailedWaitingForRetry:
                    if (retries.CanAttempt(Time.unscaledTime))
                        StartLocalAvatarLoad();
                    break;
            }
        }

        void StartLocalAvatarLoad()
        {
            if (!preferLoggedInUserAvatar)
            {
                // Profile avatar disabled: settle immediately so the preset (if enabled)
                // or the SDK default avatar presents instead of the proxy.
                TryStartPresetStopgap();
                localLoadPhase = LocalLoadPhase.PresetRequested;
                fallbackReason = "Meta Horizon profile avatar is disabled.";
                return;
            }

            try
            {
                localLoadPhase = LocalLoadPhase.RequestingAccessToken;
                phaseStartedTime = Time.unscaledTime;
                fallbackReason = "Meta Horizon avatar is waiting for the signed-in Quest profile.";
                int generation = ++platformAttemptGeneration;
                ReportStage("Requesting avatar access");
                var request = Users.GetAccessToken();
                if (request == null)
                {
                    ScheduleRetry("Meta Platform did not start an access token request.");
                    return;
                }
                request.OnComplete(message => OnAccessTokenResolved(message, generation));
            }
            catch (Exception exception)
            {
                ScheduleRetry($"Meta Platform token request failed ({exception.GetType().Name}).");
            }
        }

        void ScheduleRetry(string reason, bool nativeFailure = false)
        {
            fallbackReason = reason;
            avatarPresentationUnlocked = false;
            hasAppliedRemoteStream = false;
            platformAttemptGeneration++;
            var failure = nativeFailure ? avatarEntity.LastFailure : Oculus.Avatar2.CAPI.ovrAvatar2LoadRequestFailure.None;
            long response = nativeFailure ? avatarEntity.LastResponseCode : 0;
            bool retry = retries.Schedule(Time.unscaledTime, failure, response);
            localLoadPhase = retry ? LocalLoadPhase.FailedWaitingForRetry : LocalLoadPhase.Stopped;
            string action = retry ? $"Retry {retries.Count} in {retries.NextAttempt - Time.unscaledTime:0}s."
                : "Using block avatar for this session.";
            Debug.LogWarning($"[Avatar] At {Time.realtimeSinceStartupAsDouble:0.00}s. {reason} {action}", this);
        }

        void TryStartPresetStopgap()
        {
            // Deliberately only used when the profile avatar is disabled outright: a preset
            // load races the profile chain otherwise — presets transition the entity to the
            // same UserAvatar state and share its load-event channel, corrupting the
            // profile-load tracking.
            if (!loadFallbackPreset || presetStopgapRequested || avatarEntity == null)
                return;

            presetStopgapRequested = avatarEntity.TryLoadPresetAvatar(fallbackPresetPath);
        }

        bool IsCurrentRequest(int generation, LocalLoadPhase expected)
        {
            return this != null && isActiveAndEnabled && avatarEntity != null && generation == platformAttemptGeneration &&
                localLoadPhase == expected && mode == MetaAvatarPresentationMode.LocalFirstPerson &&
                BlockiverseMetaPlatformRuntime.CanUseProfile;
        }

        void OnAccessTokenResolved(Message<string> message, int generation)
        {
            if (!IsCurrentRequest(generation, LocalLoadPhase.RequestingAccessToken))
                return;

            if (message == null || message.IsError || string.IsNullOrWhiteSpace(message.Data))
            {
                ScheduleRetry($"Meta Platform access token unavailable (code {message?.GetError()?.Code ?? 0}).");
                return;
            }

            try
            {
                OvrAvatarEntitlement.SetAccessToken(message.Data);
                if (!OvrAvatarEntitlement.AccessTokenIsValid())
                {
                    ScheduleRetry("Avatar SDK rejected the platform access token.");
                    return;
                }

                ReportStage("SDK accepted platform token");
                localLoadPhase = LocalLoadPhase.RequestingLoggedInUser;
                phaseStartedTime = Time.unscaledTime;
                var request = Users.GetLoggedInUser();
                if (request == null)
                {
                    ScheduleRetry("Meta Platform did not start the signed-in user request.");
                    return;
                }
                request.OnComplete(userMessage => OnLoggedInUserResolved(userMessage, generation));
            }
            catch (Exception error)
            {
                ScheduleRetry($"Meta Platform profile request failed ({error.GetType().Name}).");
            }
        }

        void OnLoggedInUserResolved(Message<User> message, int generation)
        {
            if (!IsCurrentRequest(generation, LocalLoadPhase.RequestingLoggedInUser))
                return;

            if (message == null || message.IsError || message.Data == null)
            {
                ScheduleRetry($"Meta Platform user unavailable (code {message?.GetError()?.Code ?? 0}).");
                return;
            }

            if (message.Data.ID == 0)
            {
                ScheduleRetry("Meta Platform returned no user id (check User ID access, Data Use Checkup and account entitlement).");
                return;
            }

            try
            {
                ulong userId = message.Data.ID;
                if (!avatarEntity.TryLoadUserAvatar(userId) || avatarEntity.RequestedUserId != userId)
                {
                    ScheduleRetry("Avatar SDK rejected the profile load request.");
                    return;
                }

                localUserId = userId;
                localLoadPhase = LocalLoadPhase.LoadingUserAvatar;
                phaseStartedTime = Time.unscaledTime;
                fallbackReason = "Meta Horizon avatar is loading from the signed-in Quest profile.";
                ReportStage("Nonzero account resolved and profile load accepted");
            }
            catch (Exception error)
            {
                ScheduleRetry($"Avatar SDK could not load the signed-in profile ({error.GetType().Name}).");
            }
        }

        void TickRemoteAvatarLoad()
        {
            if (remoteUserId == 0 || retries.Stopped || !BlockiverseMetaPlatformRuntime.CanUseProfile)
                return;
            if (remoteRequestPending)
            {
                // A completed model may need a stream pose before any part is visible.
                if (avatarEntity.ConfirmUserModel(remoteUserId))
                {
                    remoteRequestPending = false;
                    ReportStage("Peer model applied");
                }
                else if (avatarEntity.UserAvatarLoadFailed)
                {
                    remoteRequestPending = false;
                    ScheduleRetry("Remote avatar load failed.", true);
                }
                else if (Time.unscaledTime - remoteLoadStartedTime > UserAvatarLoadTimeoutSeconds)
                {
                    avatarEntity.AbandonUserAvatarLoadTracking();
                    remoteRequestPending = false;
                    ScheduleRetry("Remote avatar load timed out.");
                }
                return;
            }
            if (!retries.CanAttempt(Time.unscaledTime) || avatarEntity.ConfirmUserModel(remoteUserId) ||
                !OvrAvatarEntitlement.AccessTokenIsValid())
                return;
            try
            {
                remoteRequestPending = avatarEntity.TryLoadUserAvatar(remoteUserId);
                if (!remoteRequestPending)
                {
                    ScheduleRetry("Remote avatar profile request rejected.");
                    return;
                }
                remoteLoadStartedTime = Time.unscaledTime;
                ReportStage("Peer profile load accepted using local access");
            }
            catch (Exception error)
            {
                ScheduleRetry($"Remote avatar request failed ({error.GetType().Name}).");
            }
        }
#endif
    }
}
