using Blockiverse.Core;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Blockiverse.Gameplay
{
    // A mesh collider represents an entire chunk, including ceilings and
    // vertical faces. A hit alone does not mean a body fits there.
    [DisallowMultipleComponent]
    public sealed class VoxelTeleportationArea : TeleportationArea
    {
        protected override void Awake()
        {
            base.Awake();
            matchOrientation = MatchOrientation.WorldSpaceUp;
            teleportTrigger = TeleportTrigger.OnSelectExited;
        }

        public override bool IsHoverableBy(IXRHoverInteractor interactor) =>
            base.IsHoverableBy(interactor) && HasLanding(interactor);

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            base.IsSelectableBy(interactor) && HasLanding(interactor);

        static bool HasLanding(IXRInteractor interactor) =>
            interactor is XRRayInteractor ray && ray.TryGetCurrent3DRaycastHit(out var hit) &&
            TryLanding(ray, hit, out _);

        static bool TryLanding(XRRayInteractor ray, RaycastHit hit, out Vector3 landing)
        {
            landing = hit.point;
            var body = ray.GetComponentInParent<CharacterController>();
            if (body == null || !body.enabled || hit.normal.y <= 0f ||
                hit.normal.y < Mathf.Cos(body.slopeLimit * Mathf.Deg2Rad))
                return false;

            // Match XRI's upright CharacterController. Water and walk-through
            // vegetation are valid landing sites. Only solid terrain blocks us.
            float radius = body.radius;
            if (hit.collider == null)
                return false;
            if (hit.collider.gameObject.layer == BlockiverseProject.FluidLayerIndex)
            {
                var target = hit.collider.GetComponentInParent<VoxelChunkTarget>();
                var head = BlockiverseRigPlacement.ResolveHeadCamera(body.transform);
                if (target == null || head == null || !target.TryGetHitBlock(hit, out var surface) ||
                    !FluidSubmersion.TryGetLandingBaseY(target.World, surface, landing.x, landing.z,
                        body.height, radius, body.skinWidth, head.transform.position.y - body.transform.position.y,
                        out landing.y))
                    return false;
            }
            var feet = landing + Vector3.up * body.skinWidth;
            return !Physics.CheckCapsule(
                feet + Vector3.up * radius,
                feet + Vector3.up * Mathf.Max(radius, body.height - radius),
                radius, BlockiverseProject.InteractionLayerMask, QueryTriggerInteraction.Ignore);
        }

        protected override bool GenerateTeleportRequest(IXRInteractor interactor, RaycastHit hit,
            ref TeleportRequest request)
        {
            // Changing chunks or losing headroom can also end selection.
            // Only a deliberate release over a still-valid surface may move us.
            if (interactor is not XRRayInteractor ray || ray.selectInput.ReadIsPerformed() ||
                !TryLanding(ray, hit, out var landing))
                return false;

            teleportationProvider = ray.GetComponentInParent<TeleportationProvider>();
            if (teleportationProvider == null || !teleportationProvider.isActiveAndEnabled ||
                !base.GenerateTeleportRequest(interactor, hit, ref request))
                return false;

            request.destinationPosition = landing;
            return true;
        }
    }
}
