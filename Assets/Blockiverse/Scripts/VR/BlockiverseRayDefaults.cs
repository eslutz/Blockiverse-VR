using Blockiverse.Core;
using Blockiverse.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Blockiverse.VR
{
    public static class BlockiverseRayDefaults
    {
        public const float PointerLineWidthMeters = 0.01f;
        public const float PointerMinimumLineLengthMeters = 0.75f;
        const float OriginalTeleportSpeed = 8.5f;
        public const float TeleportSpeed = OriginalTeleportSpeed * 1.5f;
        public const float TeleportAcceleration = 12f;
        public const int TeleportSamples = 32;
        public const int DefaultXriInteractionLayerMask = 1;

        public readonly struct PointerHit
        {
            public readonly RaycastHit Contact;
            public bool Found => Contact.collider != null;
            public bool OnPanel => Found && Contact.collider.gameObject.layer == BlockiverseProject.PanelLayerIndex;
            internal PointerHit(RaycastHit hit) => Contact = hit;

            // XRI owns the target. A panel can move in LateUpdate between its
            // physics sample and rendering. Re-intersect only that document
            // with the current aim, without casting through it or acquiring
            // another target. UI Toolkit's surface is at local z = 0.
            public bool TryPanelPoint(XRRayInteractor ray, out Vector3 point)
            {
                point = default;
                if (ray == null || !ray.isActiveAndEnabled || !OnPanel) return false;
                var surface = Contact.collider;
                if (!surface.enabled || !surface.gameObject.activeInHierarchy ||
                    (ray.raycastMask.value & (1 << surface.gameObject.layer)) == 0) return false;
                // The UI layer also hosts physical targets. A plain box's
                // contact sits on its front face, not its transform origin.
                if (surface is not BoxCollider box ||
                    !surface.TryGetComponent<UnityEngine.UIElements.UIDocument>(out _))
                {
                    point = Contact.point;
                    return true;
                }
                var panel = box.transform;
                var origin = ray.rayOriginTransform != null ? ray.rayOriginTransform : ray.transform;
                var path = new Ray(origin.position, origin.forward);
                var plane = new Plane(panel.forward, panel.position);
                if (!plane.Raycast(path, out float depth) || depth > ray.maxRaycastDistance) return false;
                var candidate = path.GetPoint(depth);
                var local = panel.InverseTransformPoint(candidate) - box.center;
                var size = box.size;
                if (Mathf.Abs(local.x) > size.x * .5f || Mathf.Abs(local.y) > size.y * .5f) return false;
                point = candidate;
                return true;
            }
        }

        // XRI owns the physical cast. All consumers read the same cached contact.
        public static PointerHit ReadHit(XRRayInteractor ray)
        {
            if (ray == null || !ray.isActiveAndEnabled || !ray.TryGetCurrent3DRaycastHit(out var hit))
                return default;
            // A UI callback can close or replace a surface after XRI sampled
            // it. Never carry a contact across a mask or visibility change.
            var target = hit.collider;
            if (target == null || !target.enabled || !target.gameObject.activeInHierarchy ||
                (ray.raycastMask.value & (1 << target.gameObject.layer)) == 0)
                return default;
            return new PointerHit(hit);
        }

        // XRI owns physical contact. Other target volumes (e.g. an item
        // with no collider) may only shorten that same straight ray.
        public struct PointerTrace
        {
            public readonly Ray Path;
            public float Range { get; private set; }
            public Vector3? Point { get; private set; }

            public PointerTrace(Ray ray, float reach, in PointerHit first)
            {
                Path = ray;
                Range = first.Found ? first.Contact.distance : reach;
                Point = first.Found ? first.Contact.point : null;
            }

            public void FollowSurface(RaycastHit contact)
            {
                Range = contact.distance;
                Point = contact.point;
            }

            public bool Consider(Vector3 position, float radius = .001f)
            {
                float depth = Vector3.Dot(position - Path.origin, Path.direction);
                if (!(depth > 0 && depth <= Range)) return false;
                Vector3 projected = Path.GetPoint(depth);
                if ((projected - position).sqrMagnitude > radius * radius) return false;
                Range = depth;
                Point = projected;
                return true;
            }
        }

        public static void ConfigureInteractionRay(
            XRRayInteractor ray,
            Transform rayOrigin,
            LayerMask raycastMask)
        {
            if (ray == null)
                return;

            ConfigureCommonRay(ray, rayOrigin, raycastMask);
            ray.lineType = XRRayInteractor.LineType.StraightLine;
            ray.enableUIInteraction = true;
            ray.blockUIOnInteractableSelection = false;
            ray.maxRaycastDistance = CreativeInteractionController.MaxBlockInteractionReachMeters;
            ray.manipulateAttachTransform = false;
            // XRI UI mirroring still requires layer overlap with XRSimpleInteractable surfaces.
            // Selection/activation bindings remain unused so the ray does not select 3D tools.
            ray.interactionLayers = DefaultXriInteractionLayerMask;
        }

        public static void ConfigureTeleportRay(
            XRRayInteractor ray,
            Transform rayOrigin,
            LayerMask raycastMask)
        {
            if (ray == null)
                return;

            ConfigureCommonRay(ray, rayOrigin, raycastMask);
            ray.lineType = XRRayInteractor.LineType.ProjectileCurve;
            // A level waist-high aim lands around 5.2 m out. A raised aim
            // reaches across a clearing without resembling the straight ray.
            ray.velocity = TeleportSpeed;
            ray.acceleration = TeleportAcceleration;
            ray.additionalGroundHeight = 16f;
            ray.sampleFrequency = TeleportSamples;
            // The same stick enables this ray and selects. Its press edge can
            // precede the first valid hit. Track the current chunk while held.
            ray.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.State;
            ray.keepSelectedTargetValid = false;
            ray.enableUIInteraction = false;
            ray.manipulateAttachTransform = false;
        }

        // Stretch the existing trajectory horizontally. Scaling the full velocity
        // would also change flight time and peak height whenever the hand tilts.
        // A separate child keeps XRI's physical cast and line on the same arc
        // without moving the shared OpenXR aim pose or the ordinary pointer.
        public static void AlignTeleportRay(XRRayInteractor ray, Transform aim, Transform launch)
        {
            var forward = aim.forward;
            var velocity = forward * TeleportSpeed;
            velocity.y = forward.y * OriginalTeleportSpeed;
            launch.rotation = Quaternion.FromToRotation(forward, velocity) * aim.rotation;
            ray.velocity = velocity.magnitude;
            ray.rayOriginTransform = launch;
        }

        public static void ConfigureLineVisual(
            LineRenderer lineRenderer,
            XRInteractorLineVisual lineVisual,
            Material pointerMaterial,
            Color? pointerColor)
        {
            if (lineRenderer != null)
            {
                lineRenderer.useWorldSpace = true;
                lineRenderer.shadowCastingMode = ShadowCastingMode.Off;
                lineRenderer.receiveShadows = false;

                if (pointerMaterial != null)
                    lineRenderer.sharedMaterial = pointerMaterial;

                if (pointerColor.HasValue)
                {
                    lineRenderer.startColor = pointerColor.Value;
                    lineRenderer.endColor = pointerColor.Value;
                }
            }

            if (lineVisual == null)
                return;

            lineVisual.lineWidth = PointerLineWidthMeters;
            lineVisual.overrideInteractorLineLength = false;
            lineVisual.autoAdjustLineLength = true;
            lineVisual.minLineLength = PointerMinimumLineLengthMeters;
            lineVisual.stopLineAtFirstRaycastHit = true;
            // Controller poses are already updated in Update + BeforeRender. XRI line smoothing
            // can retain pre-tracking/menu-start points for a few frames on Quest, which looks
            // like a drifting ribbon before gameplay starts.
            lineVisual.smoothMovement = false;
            lineVisual.overrideInteractorLineOrigin = false;
            lineVisual.lineOriginTransform = null;
        }

        public static void ConfigureLineVisual(XRRayInteractor ray)
        {
            if (ray == null)
                return;

            ConfigureLineVisual(
                ray.GetComponent<LineRenderer>(),
                ray.GetComponent<XRInteractorLineVisual>(),
                null,
                null);
        }

        public const float PointerLength = .18f;

        internal static readonly Color BlockedTint = new(1f, .34f, .13f);
        internal static readonly AnimationCurve AllowedWidth = AnimationCurve.Linear(0, .6f, 1, .35f);
        internal static readonly AnimationCurve InterruptedWidth = new(
            new Keyframe(0, .6f), new Keyframe(.46f, .55f), new Keyframe(.5f, 0),
            new Keyframe(.6f, 0), new Keyframe(.64f, .5f), new Keyframe(.76f, .45f),
            new Keyframe(.8f, 0), new Keyframe(.9f, 0), new Keyframe(.94f, .42f), new Keyframe(1, .35f));

        public static void StyleTeleport(XRInteractorLineVisual visual)
        {
            if (visual == null) return;
            visual.widthCurve = AllowedWidth;
            visual.stopLineAtSelection = false;
            visual.treatSelectionAsValidState = false;
            visual.setLineColorGradient = true;
            visual.validColorGradient = Tint(Color.white);
            visual.invalidColorGradient = visual.blockedColorGradient = Tint(BlockedTint);
            if (!Application.isPlaying) return;
            if (visual.reticle != null && visual.reticle.TryGetComponent<LineRenderer>(out var ring))
                SetPointerTint(ring, Color.white);
            if (visual.blockedReticle != null && visual.blockedReticle.TryGetComponent<LineRenderer>(out var cross))
                SetPointerTint(cross, BlockedTint);

            static Gradient Tint(Color color)
            {
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(color, 0), new GradientColorKey(color, 1) },
                    new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
                return gradient;
            }
        }

        public static void StylePointer(XRRayInteractor ray)
        {
            if (!ray.TryGetComponent<XRInteractorLineVisual>(out var visual) ||
                !ray.TryGetComponent<LineRenderer>(out var line)) return;
            visual.overrideInteractorLineLength = true;
            visual.autoAdjustLineLength = false;
            visual.lineLength = PointerLength;
            visual.lineWidth = .003f;
            visual.widthCurve = AnimationCurve.Linear(0, 1, 1, .04f);
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            visual.setLineColorGradient = true;
            visual.validColorGradient = visual.invalidColorGradient = visual.blockedColorGradient = fade;
            SetPointerTint(line, Color.white);
        }

        internal static void SetPointerTint(Renderer renderer, Color color)
        {
            var properties = new MaterialPropertyBlock();
            SetPointerTint(renderer, color, properties);
        }

        internal static void SetPointerTint(Renderer renderer, Color color, MaterialPropertyBlock properties)
        {
            renderer.GetPropertyBlock(properties);
            properties.SetColor("_BaseColor", color);
            properties.SetColor("_Color", color);
            renderer.SetPropertyBlock(properties);
        }

        static void ConfigureCommonRay(
            XRRayInteractor ray,
            Transform rayOrigin,
            LayerMask raycastMask)
        {
            ray.rayOriginTransform = rayOrigin;
            ray.raycastMask = raycastMask;
            ray.hitDetectionType = XRRayInteractor.HitDetectionType.Raycast;
            ray.hitClosestOnly = true;
            ray.blendVisualLinePoints = true;
            ray.raycastSnapVolumeInteraction = XRRayInteractor.QuerySnapVolumeInteraction.Ignore;
        }
    }
}
