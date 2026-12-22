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
