using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Blockiverse.VR
{
    /// <summary>
    /// Controls the teleport arc for one controller hand. In <see cref="BlockiverseLocomotionMode.Teleport"/>
    /// mode, pushing the thumbstick forward activates the arc; releasing teleports. In Glide mode
    /// (or whenever the rig is in Glide locomotion) the teleport ray stays inactive so the
    /// thumbstick forward movement is available for walking. The interaction ray (UI + block
    /// targeting) is disabled while the teleport arc is showing so the trigger cannot also break
    /// blocks or click menus.
    /// </summary>
    [DefaultExecutionOrder(XRInteractionUpdateOrder.k_LocomotionProviders + 1)]
    public sealed class BlockiverseLocomotionRayMediator : MonoBehaviour
    {
        [SerializeField] BlockiverseInputRig inputRig;
        [SerializeField] BlockiverseComfortSettings comfortSettings;
        [SerializeField] XRRayInteractor interactionRay;
        [SerializeField] XRRayInteractor teleportRay;
        [SerializeField] BlockiverseControllerAnchor controllerAnchor;
        [SerializeField] BlockiverseControllerRole hand = BlockiverseControllerRole.Right;

        InputAction teleportModeAction;
        Coroutine releaseFrameRoutine;
        bool teleportActive;
        bool waitForRelease;
        uint aimGeneration, aimContext;
        uint CurrentContext => inputRig.TeleportationProvider is BlockiverseTeleportationProvider provider
            ? provider.Context : 0;
        bool SameGesture => aimContext == CurrentContext &&
            aimGeneration == inputRig.InteractionGeneration(hand);
        int previewFrame = -1, releaseFrame = -1;
        RaycastHit preview;
        XRInteractorLineVisual arc;
        Transform launch;
        LineRenderer guide;
        MaterialPropertyBlock tint;
        bool? allowed;

        public bool TeleportActive => teleportActive;
        public XRRayInteractor InteractionRay => interactionRay;
        public XRRayInteractor TeleportRay => teleportRay;
        public BlockiverseControllerAnchor ControllerAnchor => controllerAnchor;
        public BlockiverseControllerRole Hand => hand;

        public void Configure(
            BlockiverseInputRig rig,
            BlockiverseComfortSettings settings,
            XRRayInteractor interaction,
            XRRayInteractor teleport,
            BlockiverseControllerRole controllerRole,
            BlockiverseControllerAnchor anchor = null)
        {
            inputRig = rig;
            comfortSettings = settings;
            interactionRay = interaction;
            teleportRay = teleport;
            arc = teleport != null ? teleport.GetComponent<XRInteractorLineVisual>() : null;
            guide = teleport != null ? teleport.GetComponent<LineRenderer>() : null;
            allowed = null;
            if (Application.isPlaying && arc != null)
            {
                BlockiverseRayDefaults.StyleTeleport(arc);
                tint ??= new MaterialPropertyBlock();
            }
            controllerAnchor = anchor != null ? anchor : controllerAnchor != null ? controllerAnchor : GetComponent<BlockiverseControllerAnchor>();
            hand = controllerRole;
            teleportModeAction = null;
            CancelAim(enableInteractionRay: true);
        }

        void OnEnable()
        {
            CancelReleaseFrameRoutine();
            SetTeleportActiveImmediate(false, enableInteractionRay: true);
        }

        void OnDisable()
        {
            CancelAim(enableInteractionRay: true);
        }

        // Unregister an aimed teleport immediately. Waiting the usual extra
        // release frame can submit a destination as the user opens system UI.
        internal void SuspendRays() => CancelAim(enableInteractionRay: false);

        void CancelAim(bool enableInteractionRay)
        {
            if (teleportActive) Trace("cancel");
            waitForRelease |= teleportActive;
            releaseFrame = previewFrame = -1;
            teleportActive = false;
            CancelReleaseFrameRoutine();
            SetTeleportActiveImmediate(false, enableInteractionRay);
        }

        void Update()
        {
            if (inputRig != null && inputRig.InputSuspended)
                return;
            bool held = IsTeleportModeHeld();
            if (!held && teleportModeAction?.enabled == true) waitForRelease = false;
            if (!held && !teleportActive)
            {
                SetTeleportActive(false);
                return;
            }

            // Losing permission is cancellation, never an XRI select release.
            // A single-controller stick returns to neutral on a real release,
            // so only require its Move intent while the button is still held.
            if (waitForRelease || !CanSubmitAim() || teleportModeAction?.enabled != true ||
                (held && !inputRig.AllowsTeleport(hand)) ||
                (teleportActive && !SameGesture))
            {
                CancelAim(enableInteractionRay: true);
                waitForRelease = held;
                return;
            }
            if (!teleportActive)
            {
                aimGeneration = inputRig.InteractionGeneration(hand);
                aimContext = CurrentContext;
                previewFrame = releaseFrame = -1;
                Trace("aim");
            }
            var aim = teleportRay.rayOriginTransform;
            if (launch == null) launch = new GameObject("Teleport launch").transform;
            if (aim == launch) aim = launch.parent;
            if (aim == null) aim = teleportRay.transform;
            if (launch.parent != aim) launch.SetParent(aim, false);
            BlockiverseRayDefaults.AlignTeleportRay(teleportRay, aim, launch);
            if (!held) releaseFrame = Time.frameCount;
            SetTeleportActive(held);
        }

        void LateUpdate()
        {
            // Only a destination selected and presented before the release
            // frame can be confirmed. XRI may reselect another chunk mid-aim.
            if (!teleportActive || teleportRay == null) return;
            bool contact = teleportRay.TryGetCurrent3DRaycastHit(out preview);
            bool valid = contact && teleportRay.hasSelection &&
                VoxelTeleportationArea.TryAimLanding(teleportRay, preview, out _);
            previewFrame = valid ? Time.frameCount : -1;
            if (arc == null) return;
            if (allowed != valid)
            {
                allowed = valid;
                arc.widthCurve = valid ? BlockiverseRayDefaults.AllowedWidth : BlockiverseRayDefaults.InterruptedWidth;
                if (guide != null)
                    BlockiverseRayDefaults.SetPointerTint(guide, valid ? Color.white : BlockiverseRayDefaults.BlockedTint, tint);
            }
            // XRI normally reserves its blocked reticle for hoverable targets.
            // Trees and bodies correctly reject hover. Reuse the same marker
            // at the rejected contact without adding a selectable surface.
            var blocked = arc.blockedReticle;
            if (blocked == null) return;
            bool show = !valid && contact;
            if (show)
            {
                var up = preview.normal;
                var along = Vector3.ProjectOnPlane(teleportRay.rayOriginTransform.forward, up);
                if (along.sqrMagnitude < .001f)
                    along = Vector3.ProjectOnPlane(teleportRay.rayOriginTransform.up, up);
                blocked.transform.SetPositionAndRotation(preview.point + .017f * up, Quaternion.LookRotation(along, up));
            }
            if (blocked.activeSelf != show) blocked.SetActive(show);
        }

        internal bool ConfirmRelease(XRRayInteractor ray, RaycastHit hit)
        {
            if (ray != teleportRay || releaseFrame != Time.frameCount || previewFrame < 0 ||
                previewFrame != releaseFrame - 1 || preview.collider != hit.collider ||
                !CanSubmitAim() || !SameGesture || inputRig.CharacterController == null)
                return false;
            float radius = inputRig.CharacterController.radius;
            bool confirmed = (hit.point - preview.point).sqrMagnitude <= radius * radius;
            releaseFrame = -1;
            Trace(confirmed ? "release" : "destination_changed");
            return confirmed;
        }

        void ResolveControllerAnchor()
        {
            if (controllerAnchor == null)
                controllerAnchor = GetComponent<BlockiverseControllerAnchor>();
        }

        internal bool CanSubmitAim()
        {
            if (!isActiveAndEnabled || inputRig == null || hand != inputRig.ActiveMoveHand ||
                !inputRig.CanBeginTeleport(comfortSettings) || !HasUsableRayPose() || teleportRay == null)
                return false;
            // A runtime may continue to report full tracking behind the
            // player. Aiming from behind the head is never a deliberate arc.
            var head = inputRig.HeadPoseDriver;
            if (head == null) return true;
            var origin = teleportRay.rayOriginTransform;
            if (origin == null) return false;
            var forward = Vector3.Cross(head.transform.right, Vector3.up);
            return Vector3.Dot(origin.position - head.transform.position, forward.normalized) >= -.1f;
        }

        void Trace(string action)
        {
            if (BlockiverseTrace.Enabled)
                BlockiverseTrace.Write("locomotion", action,
                    $"{{\"hand\":\"{hand}\",\"generation\":{aimGeneration},\"tracked\":{(HasUsableRayPose() ? "true" : "false")},\"previewFrame\":{previewFrame}}}");
        }

        bool IsTeleportModeHeld()
        {
            ResolveTeleportModeAction();
            return teleportModeAction != null && teleportModeAction.IsPressed();
        }

        void ResolveTeleportModeAction()
        {
            if (inputRig == null || inputRig.InputActions == null)
                return;
            if (teleportModeAction != null && (teleportModeAction.actionMap == null ||
                teleportModeAction.actionMap.asset == inputRig.InputActions)) return;

            string mapName = hand == BlockiverseControllerRole.Left
                ? BlockiverseInputActionNames.LeftHandMap
                : BlockiverseInputActionNames.RightHandMap;

            InputActionMap map = inputRig.InputActions.FindActionMap(mapName, throwIfNotFound: false);
            teleportModeAction = map?.FindAction(BlockiverseInputActionNames.TeleportMode, throwIfNotFound: false);
        }

        void SetTeleportActive(bool active)
        {
            teleportActive = active;

            if (active)
            {
                CancelReleaseFrameRoutine();
                SetTeleportActiveImmediate(true, enableInteractionRay: false);
                return;
            }

            if (!Application.isPlaying ||
                teleportRay == null ||
                !teleportRay.gameObject.activeSelf)
            {
                CancelReleaseFrameRoutine();
                SetTeleportActiveImmediate(false, enableInteractionRay: true);
                return;
            }

            if (releaseFrameRoutine == null)
                releaseFrameRoutine = StartCoroutine(DisableTeleportAfterReleaseFrame());
        }

        IEnumerator DisableTeleportAfterReleaseFrame()
        {
            yield return null;

            releaseFrameRoutine = null;
            if (!teleportActive)
                SetTeleportActiveImmediate(false, enableInteractionRay: true);
        }

        void SetTeleportActiveImmediate(bool active, bool enableInteractionRay)
        {
            // Toggle whole GameObjects so each ray's interactor and its line visual show/hide
            // together. On release, keep the teleport ray alive for one frame so XRI can deliver
            // SelectExited to the TeleportationArea before regular UI/block interaction resumes.
            bool hasTrackedPose = HasUsableRayPose();
            bool showTeleportRay = active && hasTrackedPose;
            bool showInteractionRay = enableInteractionRay && hasTrackedPose && IsActiveInteractionHand();
            if (!showTeleportRay && arc != null && arc.blockedReticle != null && arc.blockedReticle.activeSelf)
                arc.blockedReticle.SetActive(false);

            if (teleportRay != null && teleportRay.gameObject.activeSelf != showTeleportRay)
                teleportRay.gameObject.SetActive(showTeleportRay);

            if (!showTeleportRay && launch != null && teleportRay != null && teleportRay.rayOriginTransform == launch)
            {
                teleportRay.rayOriginTransform = launch.parent;
                teleportRay.velocity = BlockiverseRayDefaults.TeleportSpeed;
            }

            if (interactionRay != null && interactionRay.gameObject.activeSelf != showInteractionRay)
                interactionRay.gameObject.SetActive(showInteractionRay);
        }

        bool HasUsableRayPose()
        {
            if (inputRig != null && inputRig.InputSuspended)
                return false;
            if (!Application.isPlaying)
                return true;

            ResolveControllerAnchor();
            return controllerAnchor == null || controllerAnchor.IsTracked;
        }

        bool IsActiveInteractionHand()
        {
            return inputRig == null || !Application.isPlaying || inputRig.CanPoint(hand);
        }

        void CancelReleaseFrameRoutine()
        {
            if (releaseFrameRoutine == null)
                return;

            StopCoroutine(releaseFrameRoutine);
            releaseFrameRoutine = null;
        }
    }
}
