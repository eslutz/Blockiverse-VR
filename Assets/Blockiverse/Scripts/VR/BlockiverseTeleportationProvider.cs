using Blockiverse.Core;
using Blockiverse.Gameplay;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Blockiverse.VR
{
    // XRI can deliver SelectExited after the provider has updated. A valid
    // request then belongs to the next frame, even if the ray is already off.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(XRInteractionUpdateOrder.k_LocomotionProviders)]
    public sealed class BlockiverseTeleportationProvider : TeleportationProvider, ITeleportAimGuard
    {
        BlockiverseInputRig rig;
        BlockiverseLocomotionRayMediator releasingRay;
        RaycastHit releasedSurface;
        uint context;
        internal uint Context => context;
        RequestGuard queued;

        // XRI submits a request on SelectExited and applies it later. Preserve
        // the original input context across both queues, including delayTime.
        readonly struct RequestGuard
        {
            readonly uint context, generation;
            readonly BlockiverseControllerRole hand;
            readonly BlockiverseLocomotionRayMediator source;
            readonly RaycastHit surface;

            public RequestGuard(BlockiverseTeleportationProvider provider)
            {
                context = provider.context;
                hand = provider.rig.ActiveMoveHand;
                generation = provider.rig.InteractionGeneration(hand);
                source = provider.releasingRay;
                surface = provider.releasedSurface;
            }

            public bool Valid(BlockiverseTeleportationProvider provider, Vector3 destination)
            {
                var rig = provider.rig;
                if (context != provider.context || !provider.CanTeleport ||
                    hand != rig.ActiveMoveHand || generation != rig.InteractionGeneration(hand))
                    return false;
                // Direct requests and short ground steps have no ray. A destroyed
                // source must never silently turn an aimed request into a step.
                if (ReferenceEquals(source, null))
                    return rig.CharacterController == null ||
                        VoxelTeleportationArea.HasClearance(rig.CharacterController, destination);
                if (source == null || !source.CanSubmitAim() || surface.collider == null) return false;
                var probe = new Ray(surface.point + Vector3.up * .02f, Vector3.down);
                return surface.collider.Raycast(probe, out var hit, .04f) &&
                    VoxelTeleportationArea.TryAimLanding(source.TeleportRay, hit, out var landing) &&
                    (landing - destination).sqrMagnitude < .0001f;
            }
        }

        // XRI places the origin directly. A gravity or movement transformation
        // can follow it in the same queue, before the next physics tick. With
        // auto-sync off, CharacterController.Move would start at the old pose.
        sealed class Landing : XRBodyGroundPosition
        {
            readonly BlockiverseTeleportationProvider owner;
            public RequestGuard Guard;

            public Landing(BlockiverseTeleportationProvider provider) => owner = provider;

            public override void Apply(XRMovableBody body)
            {
                if (!Guard.Valid(owner, targetPosition)) return;
                base.Apply(body);
                Physics.SyncTransforms();
            }
        }

        protected override void Awake()
        {
            base.Awake();
            positionTransformation = new Landing(this);
        }

        bool CanTeleport
        {
            get
            {
                if (rig == null)
                    rig = GetComponent<BlockiverseInputRig>();
                return isActiveAndEnabled && rig != null && rig.CanBeginTeleport(rig.ComfortSettings);
            }
        }

        // XRI calls QueueTeleportRequest synchronously after GenerateTeleportRequest.
        bool ITeleportAimGuard.ConfirmRelease(XRRayInteractor ray, RaycastHit hit)
        {
            var source = ray.GetComponentInParent<BlockiverseLocomotionRayMediator>();
            if (source == null || !source.ConfirmRelease(ray, hit)) return false;
            releasingRay = source;
            releasedSurface = hit;
            return true;
        }

        public override bool QueueTeleportRequest(TeleportRequest request)
        {
            bool accepted = CanTeleport && !validRequest && base.QueueTeleportRequest(request);
            if (accepted) queued = new RequestGuard(this);
            releasingRay = null;
            releasedSurface = default;
            return accepted;
        }

        protected override void Update()
        {
            if (!validRequest)
                return;
            if (positionTransformation is Landing landing && queued.Valid(this, currentRequest.destinationPosition))
            {
                landing.Guard = queued;
                base.Update();
            }
            else
                CancelPendingTeleport();
        }

        internal void CancelPendingTeleport()
        {
            context++;
            queued = default;
            if (!validRequest)
                return;
            if (BlockiverseTrace.Enabled)
                BlockiverseTrace.Write("locomotion", "cancel_pending", "{}");
            validRequest = false;
            currentRequest = default;
            if (locomotionState is LocomotionState.Preparing or LocomotionState.Moving)
                TryEndLocomotion();
        }

        protected override void OnDisable()
        {
            CancelPendingTeleport();
            base.OnDisable();
        }
    }
}
