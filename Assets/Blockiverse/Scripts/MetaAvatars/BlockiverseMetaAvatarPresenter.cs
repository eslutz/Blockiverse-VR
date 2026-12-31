using System;
using Blockiverse.Networking;
using UnityEngine;

namespace Blockiverse.MetaAvatars
{
    [DisallowMultipleComponent]
    public sealed class BlockiverseMetaAvatarPresenter : MonoBehaviour
    {
        [SerializeField] MonoBehaviour providerBehaviour;
        [SerializeField] BlockiverseNetworkAvatarRig fallbackRig;
        [SerializeField] MetaAvatarPresentationMode presentationMode = MetaAvatarPresentationMode.RemoteThirdPerson;
        [SerializeField] Transform headTrackingSource;
        [SerializeField] Transform leftHandTrackingSource;
        [SerializeField] Transform rightHandTrackingSource;
        [SerializeField] bool hideFirstPersonHead = true;
        [SerializeField] string lastFallbackReason = "Meta avatar provider is not configured.";

        BlockiverseXriAvatarInputManager poses;
        public void SetHeldGrip(bool left, float curl, bool block = false, bool relax = false)
        {
            if (!isActiveAndEnabled) return;
            if (poses == null) poses = GetComponent<BlockiverseXriAvatarInputManager>();
            if (poses == null) return;
            poses.SetHeldGrip(left, curl);
            if (poses.LocalEntity != null) poses.LocalEntity.SetBlockGrasp(left, block && curl > 0, relax);
        }

        IBlockiverseMetaAvatarProvider provider;
        // Cold starts and explicit provider changes may use the fallback immediately.
        // A short pose/LOD gap on an already loaded local entity should hide the
        // stale model without flashing the block hands for a frame.
        float retainLocalUntil;
        internal const float PoseGrace = .35f;

        public MetaAvatarPresentationMode PresentationMode => presentationMode;
        public bool AvatarReady => ActiveProvider?.IsAvatarReady == true;
        public string LastFallbackReason => lastFallbackReason;

        // Interface references survive destruction of the underlying Unity component.
        // Keep access to disabled providers only to hide a previously rendered entity.
        IBlockiverseMetaAvatarProvider LiveProvider =>
            provider is UnityEngine.Object obj && obj == null ? null : provider;

        IBlockiverseMetaAvatarProvider ActiveProvider
        {
            get
            {
                var current = LiveProvider;
                return !isActiveAndEnabled || (current is Behaviour component && !component.isActiveAndEnabled)
                    ? null : current;
            }
        }

        internal static BlockiverseMetaAvatarPresenter LocalFor(Transform rig)
        {
            if (rig != null && rig.TryGetComponent<BlockiverseMetaAvatarPresenter>(out var presenter) &&
                presenter.isActiveAndEnabled && presenter.presentationMode == MetaAvatarPresentationMode.LocalFirstPerson)
                return presenter;
            return null;
        }

        void Awake() => RefreshAvatarState();

        void OnDisable()
        {
            retainLocalUntil = 0;
            if (poses != null)
            {
                poses.SetHeldGrip(true, 0);
                poses.SetHeldGrip(false, 0);
                if (poses.LocalEntity != null)
                {
                    poses.LocalEntity.SetBlockGrasp(true, false, false);
                    poses.LocalEntity.SetBlockGrasp(false, false, false);
                }
            }
            LiveProvider?.SetEntityVisible(false);
            if (fallbackRig != null && fallbackRig.isActiveAndEnabled)
                fallbackRig.SetMetaAvatarAvailable(false);
        }

        void LateUpdate()
        {
            ResolveReferences();
            ActiveProvider?.TickProvider();
            ApplyAvatarState();
        }

        public void Configure(
            IBlockiverseMetaAvatarProvider avatarProvider,
            BlockiverseNetworkAvatarRig avatarFallbackRig,
            MetaAvatarTrackingSources sources,
            MetaAvatarPresentationMode mode)
        {
            if (!ReferenceEquals(provider, avatarProvider) || presentationMode != mode)
            {
                retainLocalUntil = 0;
                LiveProvider?.SetEntityVisible(false);
            }
            if (fallbackRig != null && fallbackRig != avatarFallbackRig)
                fallbackRig.SetMetaAvatarAvailable(false);
            provider = avatarProvider;
            providerBehaviour = avatarProvider as MonoBehaviour;
            fallbackRig = avatarFallbackRig;
            presentationMode = mode;
            headTrackingSource = sources.Head;
            leftHandTrackingSource = sources.LeftHand;
            rightHandTrackingSource = sources.RightHand;
            hideFirstPersonHead = mode == MetaAvatarPresentationMode.LocalFirstPerson;
            ConfigureProvider();
            RefreshAvatarState();
        }

        public void Configure(
            MonoBehaviour avatarProvider,
            BlockiverseNetworkAvatarRig avatarFallbackRig,
            Transform head,
            Transform leftHand,
            Transform rightHand,
            MetaAvatarPresentationMode mode)
        {
            Configure(
                avatarProvider as IBlockiverseMetaAvatarProvider,
                avatarFallbackRig,
                new MetaAvatarTrackingSources(head, leftHand, rightHand),
                mode);
        }

        bool firstPersonVisualsSuppressed;

        /// <summary>Pause hands and outgoing poses while a system overlay owns input.
        /// The SDK must stay active so it can finish loading the entity.</summary>
        public void SetFirstPersonVisualsSuppressed(bool suppressed)
        {
            if (firstPersonVisualsSuppressed == suppressed)
                return;

            firstPersonVisualsSuppressed = suppressed;
            RefreshAvatarState();
        }

        public void RefreshAvatarState()
        {
            ResolveReferences();

            ApplyAvatarState();
        }

        void ApplyAvatarState()
        {
            bool avatarReady = AvatarReady;
            if (fallbackRig != null)
            {
                fallbackRig.ConfigureFallbackProxy(true);
                bool local = presentationMode == MetaAvatarPresentationMode.LocalFirstPerson && ActiveProvider != null;
                if (!local) retainLocalUntil = 0;
                else if (avatarReady) retainLocalUntil = Time.unscaledTime + PoseGrace;
                fallbackRig.SetMetaAvatarAvailable(avatarReady || Time.unscaledTime < retainLocalUntil);
                if (avatarReady && ActiveProvider is MetaHorizonAvatarProvider horizon)
                    horizon.SetLocalExposure(fallbackRig.GripExposure, fallbackRig.GripRadiance);
            }

            // The presenter owns entity visibility (via view flags, never the GameObject:
            // an inactive entity can never finish loading). Staleness comes from the rig;
            // the owner's own SPAWNED network player object never shows its meta entity —
            // the owner is represented by the local first-person avatar, and the network
            // object's remote entity receives no stream on the owner's machine (streams
            // relay to NotOwner), so it would stand un-posed in the player's face.
            bool streamStale = fallbackRig != null && (fallbackRig.IsStreamStale || fallbackRig.IsPoseStale);
            bool ownedNetworkObject = fallbackRig != null &&
                (fallbackRig.IsSpawned || fallbackRig.IsSpawnedForTest) &&
                fallbackRig.IsOwner && !fallbackRig.IsSpawnedForTest;
            LiveProvider?.SetEntityVisible(
                avatarReady && !streamStale && !ownedNetworkObject && !firstPersonVisualsSuppressed);

            lastFallbackReason = avatarReady
                ? string.Empty
                : ActiveProvider?.FallbackReason ?? "Meta avatar provider is not configured.";
        }

        public bool TryRecordLocalStream(out byte[] streamData)
        {
            ResolveReferences();
            streamData = Array.Empty<byte>();

            var current = ActiveProvider;
            return !firstPersonVisualsSuppressed && presentationMode == MetaAvatarPresentationMode.LocalFirstPerson &&
                current != null && current.TryRecordStream(out streamData);
        }

        public void ApplyRemoteStream(byte[] streamData)
        {
            ResolveReferences();
            var current = ActiveProvider;
            if (presentationMode != MetaAvatarPresentationMode.RemoteThirdPerson || current == null)
                return;

            current.ApplyStreamData(streamData ?? Array.Empty<byte>());
            ApplyAvatarState();
        }

        /// <summary>The signed-in Meta user id, once the local profile chain has resolved it.</summary>
        public bool TryGetLocalMetaUserId(out ulong userId)
        {
            ResolveReferences();
            userId = 0;
            var current = ActiveProvider;
            return !firstPersonVisualsSuppressed && current != null && current.TryGetLocalUserId(out userId);
        }

        /// <summary>Ask the remote provider to load this peer's real profile avatar.</summary>
        public void ConfigureRemoteUserAvatar(ulong userId)
        {
            ResolveReferences();

            if (presentationMode != MetaAvatarPresentationMode.RemoteThirdPerson)
                return;

            LiveProvider?.ConfigureRemoteUserAvatar(userId);
        }

        void ResolveReferences()
        {
            if (fallbackRig == null)
                fallbackRig = GetComponent<BlockiverseNetworkAvatarRig>();

            if (LiveProvider != null)
                return;

            provider = providerBehaviour != null && providerBehaviour is IBlockiverseMetaAvatarProvider configured
                ? configured : GetComponent<IBlockiverseMetaAvatarProvider>();
            if (provider == null)
                return;
            providerBehaviour = provider as MonoBehaviour;
            ConfigureProvider();
        }

        void ConfigureProvider()
        {
            ResolveTrackingSources();
            LiveProvider?.Configure(
                new MetaAvatarTrackingSources(headTrackingSource, leftHandTrackingSource, rightHandTrackingSource),
                presentationMode,
                hideFirstPersonHead && presentationMode == MetaAvatarPresentationMode.LocalFirstPerson);
        }

        void ResolveTrackingSources()
        {
            if (headTrackingSource != null || presentationMode != MetaAvatarPresentationMode.LocalFirstPerson)
                return;

            Transform cameraOffset = transform.Find("Camera Offset");
            if (cameraOffset == null)
                return;

            headTrackingSource = cameraOffset.Find("Main Camera");
            leftHandTrackingSource = cameraOffset.Find("Left Controller");
            rightHandTrackingSource = cameraOffset.Find("Right Controller");
        }
    }
}
