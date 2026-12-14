using Blockiverse.Networking;
using Oculus.Avatar2;
using UnityEngine;
using UnityEngine.Rendering.Universal;
#if UNITY_ANDROID && !UNITY_EDITOR
using Blockiverse.MetaPlatform;
#endif

namespace Blockiverse.MetaAvatars
{
    /// <summary>
    /// The mirror "studio" (issue #340): a pocket, on its own render layer, holding a
    /// loopback copy of the local player's Meta avatar and the small camera that renders
    /// it to the mirror pane's texture.
    ///
    /// The loopback entity is a remote-style avatar (ThirdPerson view, Full manifestation
    /// — the configuration that includes legs) posed by the same stream recording the
    /// local first-person avatar already supports. No second scene render happens: the
    /// studio camera sees only this layer, and the main camera culls it.
    ///
    /// The entity itself exists only on device, like every avatar entity in this project;
    /// a separate block mesh follows the same tracked body until a Horizon pose is ready.
    /// </summary>
    public sealed class BlockiverseMirrorAvatarView : MonoBehaviour
    {
        public const int TextureSize = 512;
        const float StreamRecordRateHz = 24.0f;
        const float StreamStaleSeconds = 3.0f;
        public const float CameraFieldOfViewDegrees = 60.0f;

        Camera studioCamera;
        AvatarLODManager registeredLodManager;
        RenderTexture texture;
        Transform entityRoot;
        bool mirrorActive;
        bool needsBackdrop;
        bool showingPose;
        TrackedBlockBody blockBody;
        float nextRecordTime;
#if UNITY_ANDROID && !UNITY_EDITOR
        BlockiverseMetaAvatarPresenter localPresenter;
        MetaHorizonAvatarProvider loopback;
        float lastStreamAppliedTime = float.NegativeInfinity;
#endif

        public RenderTexture Texture => texture;
        public Transform StudioRoot => transform;

        /// <summary>Create the studio. All of its objects live on <paramref name="studioLayer"/>,
        /// which the caller must cull from the main camera.</summary>
        public static BlockiverseMirrorAvatarView Create(int studioLayer)
        {
            var studioObject = new GameObject("Mirror Avatar Studio");
            studioObject.layer = studioLayer;
            var view = studioObject.AddComponent<BlockiverseMirrorAvatarView>();
            view.Build(studioLayer);
            return view;
        }

        void Build(int studioLayer)
        {
            texture = new RenderTexture(TextureSize, TextureSize, 16, RenderTextureFormat.Default)
            {
                name = "Blockiverse Mirror",
                useMipMap = false,
                autoGenerateMips = false,
            };

            // The camera sits at the pane's position in studio space and looks into the
            // reflected half-space, so it shows what the mirror would.
            var cameraObject = new GameObject("Mirror Camera");
            cameraObject.layer = studioLayer;
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.SetLocalPositionAndRotation(
                new Vector3(0.0f, 0.0f, 0.0f), Quaternion.LookRotation(Vector3.back, Vector3.up));

            studioCamera = cameraObject.AddComponent<Camera>();
            studioCamera.cullingMask = 1 << studioLayer;
            studioCamera.clearFlags = CameraClearFlags.SolidColor;
            studioCamera.backgroundColor = new Color(0.16f, 0.18f, 0.21f, 1.0f);
            studioCamera.fieldOfView = CameraFieldOfViewDegrees;
            studioCamera.nearClipPlane = 0.05f;
            studioCamera.farClipPlane = 30.0f;
            studioCamera.allowHDR = false;
            studioCamera.allowMSAA = false;
            studioCamera.targetTexture = texture;
            studioCamera.enabled = false;
            studioCamera.stereoTargetEye = StereoTargetEyeMask.None;

            UniversalAdditionalCameraData cameraData = studioCamera.GetUniversalAdditionalCameraData();
            if (cameraData != null)
            {
                cameraData.allowXRRendering = false;
                cameraData.renderShadows = false;
                cameraData.renderPostProcessing = false;
                cameraData.antialiasing = AntialiasingMode.None;
            }

            var entityRootObject = new GameObject("Mirror Avatar Root");
            entityRootObject.layer = studioLayer;
            entityRootObject.transform.SetParent(transform, false);
            entityRoot = entityRootObject.transform;
#if UNITY_ANDROID && !UNITY_EDITOR
            // Reuse the remote provider, including manager readiness, the age gate,
            // entitlement, load timeouts and retry policy. It owns the SDK entity.
            loopback = entityRootObject.AddComponent<MetaHorizonAvatarProvider>();
            loopback.IsMirrorCopy = true;
#endif
        }

        public void SetMirrorActive(bool active)
        {
            if (mirrorActive == active)
                return;

            mirrorActive = active;
            UpdateLodCamera();
            needsBackdrop = active;
            showingPose = false;
            studioCamera.enabled = false;
            nextRecordTime = 0f;
            if (blockBody != null)
                blockBody.gameObject.SetActive(false);
#if UNITY_ANDROID && !UNITY_EDITOR
            localPresenter = null;
            loopback.SetEntityVisible(false);
            lastStreamAppliedTime = float.NegativeInfinity;
#endif
        }

        /// <summary>The caller supplies the reflected pose in studio space in LateUpdate.
        /// Keep the previous texture between samples, including the static editor backdrop.</summary>
        public void TickMirror(Vector3 entityStudioPosition, Quaternion entityStudioRotation,
            BlockiverseNetworkAvatarRig localRig = null)
        {
            if (!mirrorActive || !isActiveAndEnabled)
                return;

            UpdateLodCamera();
            float now = Time.unscaledTime;
            bool sample = now >= nextRecordTime;
            if (sample)
                nextRecordTime = now + 1f / StreamRecordRateHz;
            bool poseUpdated = false;
            bool visible = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            var presenter = localRig != null && localRig.isActiveAndEnabled
                ? BlockiverseMetaAvatarPresenter.LocalFor(localRig.transform) : null;
            if (localPresenter != presenter)
            {
                localPresenter = presenter;
                lastStreamAppliedTime = float.NegativeInfinity;
            }
            if (BlockiverseMetaPlatformRuntime.CanUseProfile && localPresenter != null &&
                localPresenter.TryGetLocalMetaUserId(out var userId))
            {
                if (loopback.RemoteUserId != userId)
                    lastStreamAppliedTime = float.NegativeInfinity;
                if (sample && FeedLoopbackEntity(userId))
                {
                    entityRoot.SetPositionAndRotation(entityStudioPosition, entityStudioRotation);
                    lastStreamAppliedTime = now;
                    poseUpdated = true;
                }

                visible = now - lastStreamAppliedTime < StreamStaleSeconds && loopback.IsAvatarReady;
            }
            else
            {
                lastStreamAppliedTime = float.NegativeInfinity;
            }

            // Do not deactivate the SDK object. It must keep advancing the load pipeline.
            loopback.SetEntityVisible(visible);
#endif
            bool fallback = !visible && localRig != null && localRig.isActiveAndEnabled &&
                localRig.ShadowBodyRoot != null && localRig.ShadowBodyRoot.gameObject.activeInHierarchy &&
                localRig.TrackedBody.Head.LocalScale.y > 0f;
            bool wasFallback = blockBody != null && blockBody.gameObject.activeSelf;
            if (fallback && (sample || !wasFallback))
            {
                if (blockBody == null)
                    blockBody = TrackedBlockBody.CreateForMirror(transform);
                blockBody.Apply(localRig.TrackedBody, entityStudioPosition, entityStudioRotation);
                poseUpdated = true;
            }
            if (fallback != wasFallback)
                blockBody.gameObject.SetActive(fallback);

            studioCamera.enabled = needsBackdrop || visible != showingPose || fallback != wasFallback
                || poseUpdated || !texture.IsCreated();
            showingPose = visible;
            needsBackdrop = false;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        bool FeedLoopbackEntity(ulong userId)
        {
            loopback.ConfigureRemoteUserAvatar(userId);
            loopback.TickProvider();
            return localPresenter.TryRecordLocalStream(out byte[] streamData)
                && loopback.TryApplyStreamData(streamData);
        }
#endif

        // The manager can start after the mirror or be replaced between sessions.
        // Never instantiate it to register a camera for a block-only mirror.
        void UpdateLodCamera()
        {
            var next = mirrorActive && isActiveAndEnabled && AvatarLODManager.hasInstance
                ? AvatarLODManager.Instance : null;
            if (registeredLodManager == next)
                return;
            if (registeredLodManager != null)
                registeredLodManager.RemoveExtraCamera(studioCamera);
            registeredLodManager = next;
            if (registeredLodManager != null)
                registeredLodManager.AddExtraCamera(studioCamera, affectsLod: true, affectsCulling: true);
        }

        void OnDisable() => SetMirrorActive(false);

        void OnDestroy()
        {
            if (studioCamera != null)
                studioCamera.targetTexture = null;

            if (texture != null)
            {
                texture.Release();
                Destroy(texture);
                texture = null;
            }
        }
    }
}
