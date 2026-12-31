using Blockiverse.Core;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace Blockiverse.Gameplay
{
    // The provider owns gesture lifetime. Keep controller routing out of terrain.
    public interface ITeleportAimGuard
    {
        bool ConfirmRelease(XRRayInteractor ray, RaycastHit hit);
    }

    // A remote avatar may not have a local collider. The network bridge
    // supplies the same accepted body volume used for remote edits.
    public interface ITeleportOccupancy
    {
        bool Occupied(in PlayerCapsule destination);
    }

    // A mesh collider represents an entire chunk, including ceilings and
    // vertical faces. A hit alone does not mean a body fits there.
    [DisallowMultipleComponent]
    public sealed class VoxelTeleportationArea : TeleportationArea
    {
        protected override void Awake()
        {
            // XRI discovers child colliders when this list is empty. A chunk's
            // water and vegetation have their own, different targeting rules.
            if (colliders.Count == 0 && TryGetComponent(out MeshCollider surface))
                colliders.Add(surface);
            base.Awake();
            matchOrientation = MatchOrientation.WorldSpaceUp;
            teleportTrigger = TeleportTrigger.OnSelectExited;
        }

        public override bool IsHoverableBy(IXRHoverInteractor interactor) =>
            base.IsHoverableBy(interactor) && HasLanding(interactor);

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            base.IsSelectableBy(interactor) && HasLanding(interactor);

        bool HasLanding(IXRInteractor interactor) =>
            interactor is XRRayInteractor ray && ray.TryGetCurrent3DRaycastHit(out var hit) &&
            colliders.Contains(hit.collider) && TryAimLanding(ray, hit, out _);

        public const float StepDistance = .8f;
        const float MaxStepHeight = 1f;

        public static bool TryStep(CharacterController body, Vector2 input, float? waterSurface, out Vector3 landing)
        {
            landing = default;
            if (body == null || !body.enabled || input.sqrMagnitude < .01f) return false;
            var head = BlockiverseRigPlacement.ResolveHeadCamera(body.transform);
            if (head == null) return false;
            Vector3 forward = Vector3.ProjectOnPlane(head.transform.forward, Vector3.up);
            if (forward.sqrMagnitude < .001f)
                forward = Vector3.Cross(head.transform.right, Vector3.up);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 offset = (input.x * right + input.y * forward).normalized * StepDistance;
            var feet = body.transform.TransformPoint(body.center) - Vector3.up * (.5f * body.height);
            float surface = waterSurface ?? feet.y;
            Vector3 target = feet + offset;
            float range = MaxStepHeight + body.skinWidth + .001f;
            target.y = surface + range;
            if (!Physics.Raycast(target, Vector3.down, out var hit, 2 * range,
                    BlockiverseProject.TeleportRaycastLayerMask, QueryTriggerInteraction.Ignore) ||
                !TryLanding(body, hit, out landing)) return false;

            // Require a clear corridor at the higher end of the step, even for
            // a thin fence between two otherwise clear standing positions.
            float radius = body.radius;
            feet.y = Mathf.Max(feet.y, landing.y) + body.skinWidth;
            return !Physics.CapsuleCast(feet + Vector3.up * radius,
                feet + Vector3.up * Mathf.Max(radius, body.height - radius),
                radius, offset.normalized, StepDistance, BlockiverseProject.VoxelGroundLayerMask,
                QueryTriggerInteraction.Ignore);
        }

        // Validate the surface the player can see. For water the final body
        // position may be below that surface. Short stick steps use TryStep.
        public static bool TryAimLanding(XRRayInteractor ray, RaycastHit hit, out Vector3 landing)
        {
            landing = default;
            var body = ray.GetComponentInParent<CharacterController>();
            if (body == null) return false;
            var head = BlockiverseRigPlacement.ResolveHeadCamera(body.transform);
            if (head == null) return false;
            Vector3 view = head.WorldToViewportPoint(hit.point);
            if (view.z < head.nearClipPlane || view.x < 0f || view.x > 1f || view.y < 0f || view.y > 1f)
                return false;
            // Horizontal scaling changes the launch angle, but the vertical
            // velocity (and therefore the height limit) stays unchanged.
            float up = Mathf.Clamp(ray.velocity * ray.rayOriginTransform.forward.y, 0f, 8.5f);
            float rise = up * up / (2f * 12f);
            float floor = body.transform.TransformPoint(body.center).y - body.height * .5f;
            if (hit.point.y > ray.rayOriginTransform.position.y + rise + .01f || hit.point.y < floor - 16f)
                return false;
            return !Physics.Linecast(head.transform.position, hit.point + hit.normal * .01f,
                BlockiverseProject.VoxelGroundLayerMask, QueryTriggerInteraction.Ignore) &&
                TryLanding(body, hit, out landing);
        }

        static bool TryLanding(CharacterController body, RaycastHit hit, out Vector3 landing)
        {
            landing = hit.point;
            if (body == null || !body.enabled || hit.normal.y <= 0f ||
                hit.normal.y < Mathf.Cos(body.slopeLimit * Mathf.Deg2Rad))
                return false;

            // Match XRI's upright CharacterController. Never accept a stale
            // collider from a column unloaded during a held teleport.
            float radius = body.radius;
            if (hit.collider == null || !hit.collider.enabled || !hit.collider.gameObject.activeInHierarchy ||
                hit.collider.TryGetComponent<NpcContactBody>(out _))
                return false;
            var target = hit.collider.GetComponentInParent<VoxelChunkTarget>();
            if (target != null && !target.TryGetHitBlock(hit, out _)) return false;
            if (hit.collider.gameObject.layer == BlockiverseProject.FluidLayerIndex)
            {
                var head = BlockiverseRigPlacement.ResolveHeadCamera(body.transform);
                if (target == null || head == null || !target.TryGetHitBlock(hit, out var surface) ||
                    !FluidSubmersion.TryGetLandingBaseY(target.World, surface, landing.x, landing.z,
                        body.height, radius, body.skinWidth, head.transform.position.y - body.transform.position.y,
                        out landing.y))
                    return false;
            }
            return HasClearance(body, landing);
        }

        public static bool HasClearance(CharacterController body, Vector3 landing)
        {
            if (body == null || !body.enabled) return false;
            if (body.TryGetComponent<ITeleportOccupancy>(out var people) &&
                people.Occupied(new PlayerCapsule(landing.x, landing.y, landing.z, body.height))) return false;
            float radius = body.radius;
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
                !colliders.Contains(hit.collider) || !TryAimLanding(ray, hit, out var landing))
                return false;

            teleportationProvider = ray.GetComponentInParent<TeleportationProvider>();
            if (teleportationProvider == null || !teleportationProvider.isActiveAndEnabled ||
                !base.GenerateTeleportRequest(interactor, hit, ref request) ||
                teleportationProvider is not ITeleportAimGuard guard || !guard.ConfirmRelease(ray, hit))
                return false;

            request.destinationPosition = landing;
            return true;
        }
    }
}
