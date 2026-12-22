using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Blockiverse.VR
{
    // XRI can deliver SelectExited after the provider has updated. A valid
    // request then belongs to the next frame, even if the ray is already off.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(XRInteractionUpdateOrder.k_LocomotionProviders)]
    public sealed class BlockiverseTeleportationProvider : TeleportationProvider
    {
        BlockiverseInputRig rig;

        // XRI places the origin directly. A gravity or movement transformation
        // can follow it in the same queue, before the next physics tick. With
        // auto-sync off, CharacterController.Move would start at the old pose.
        sealed class Landing : XRBodyGroundPosition
        {
            public override void Apply(XRMovableBody body)
            {
                base.Apply(body);
                Physics.SyncTransforms();
            }
        }

        protected override void Awake()
        {
            base.Awake();
            positionTransformation = new Landing();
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

        public override bool QueueTeleportRequest(TeleportRequest request) =>
            CanTeleport && base.QueueTeleportRequest(request);

        protected override void Update()
        {
            if (!validRequest)
                return;
            if (CanTeleport)
                base.Update();
            else
                CancelPendingTeleport();
        }

        internal void CancelPendingTeleport()
        {
            if (!validRequest)
                return;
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
