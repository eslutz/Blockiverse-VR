using Blockiverse.Core;
using Blockiverse.Gameplay;
using UnityEngine;

namespace Blockiverse.UI
{
    // World-space placement for a UI Toolkit panel (ADR 0010 / migration matrix Phase 2:
    // the presenter's placement half, re-hosted on a UIDocument transform). All pose math
    // is BlockiversePanelPlacement, reused unchanged; this component only decides when to
    // apply it. Visibility is NOT handled here — the screen controller collapses the
    // document root and its collider (never the UIDocument) — so this component can keep
    // gliding a panel that is mid-hide without fighting the renderer.
    [DefaultExecutionOrder(BlockiverseRigPlacement.PanelUpdateOrder)]
    public sealed class WorldSpaceUiPlacementController : MonoBehaviour
    {
        // The uGUI menu constants carried over verbatim: these are headset-validated
        // physical values (metres/degrees), independent of the render framework.
        public const float MenuDistanceMeters = 0.95f;
        public const float MenuVerticalOffsetMeters = -0.38f;
        public const float MenuPitchDegrees = 10f;
        public const float HudDistanceMeters = 1.15f;
        public const float HudVerticalOffsetMeters = -0.30f;
        public const float HudPitchDegrees = 12f;

        // Project-wide world-space panel scale: 100 ppu documents at 0.1 scale, so panel
        // pixels ÷ 1000 = metres. The comfort UI scale multiplies this at apply time.
        public const float BasePanelScale = 0.1f;

        [SerializeField] float distanceMeters = MenuDistanceMeters;
        [SerializeField] float horizontalOffsetMeters;
        [SerializeField] float verticalOffsetMeters = MenuVerticalOffsetMeters;
        [SerializeField] float pitchDegrees = MenuPitchDegrees;
        [SerializeField] BlockiversePanelPlacementMode placementMode = BlockiversePanelPlacementMode.RecenterOnShow;
        [SerializeField] float followYawThresholdDegrees = BlockiversePanelPlacement.DefaultFollowYawThresholdDegrees;
        [SerializeField] float followDistanceThresholdMeters = BlockiversePanelPlacement.DefaultFollowDistanceThresholdMeters;
        [SerializeField] float followSmoothingSeconds = BlockiversePanelPlacement.DefaultFollowSmoothingSeconds;

        Transform headset;
        Transform followRig;
        float previousRigHeight;
        BlockiverseComfortSettings comfortSettings;
        Pose worldFixedPose;
        bool hasWorldFixedPose;
        bool followGliding;
        float appliedUiScale = 1.0f;
        bool poseChanged;
        Vector3? hudPosition;
        float outsideViewSeconds;
        UiToolkitScreenController screen;

        void Awake() => screen = GetComponent<UiToolkitScreenController>();

        internal void BindViewer(Transform viewer) => headset = viewer;

        bool targetLabel;

        public void ConfigureTarget(Transform head)
        {
            headset = head;
            targetLabel = true;
            SetPlacementMode(BlockiversePanelPlacementMode.WorldFixed);
        }

        // A 420 px-wide document spans 14 degrees at normal type size. Its transparent
        // centre is the hit point. The text sits above or below it, clear of the dot.
        internal bool PlaceTarget(Vector3 point)
        {
            var head = ResolveHeadset();
            if (head == null) return false;
            var toHit = point - head.position;
            if (Vector3.Dot(head.forward, toHit) <= 0f) return false;
            var distance = Mathf.Max(.5f, toHit.magnitude - .05f);
            var forward = toHit.normalized;
            var up = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > .98f ? head.up : Vector3.up;
            transform.SetPositionAndRotation(head.position + forward * distance, Quaternion.LookRotation(forward, up));
            var scale = comfortSettings != null ? comfortSettings.UiScale : 1f;
            transform.localScale = Vector3.one * (2f * Mathf.Tan(7f * Mathf.Deg2Rad) * distance * scale / 4.2f);
            return true;
        }

        // A grip hint shares the item's stereo depth. A small vertical offset
        // clears the fingers without pushing the label toward the camera.
        internal float PlaceHeldHint(Transform label, Vector3 contact)
        {
            var head = ResolveHeadset();
            if (head == null) return 0;
            var delta = contact - head.position;
            float depth = Vector3.Dot(delta, head.forward);
            if (depth <= .23f) return 0;
            float facing = depth / delta.magnitude;
            if (facing <= .64f) return 0;
            float scale = comfortSettings != null ? comfortSettings.UiScale : 1f;
            label.SetPositionAndRotation(contact + head.up * .08f, head.rotation);
            label.localScale = Vector3.one * (depth * .073f * scale);
            return Mathf.InverseLerp(.23f, .33f, depth) * Mathf.InverseLerp(.64f, .84f, facing);
        }

        internal void ConfigureCaption(Transform head)
        {
            abovePanel = false;
            Configure(head, 1f, 0f, -.285f, 16f);
            followYawThresholdDegrees = 12f;
            followDistanceThresholdMeters = .24f;
            followSmoothingSeconds = .14f;
            SetPlacementMode(BlockiversePanelPlacementMode.LazyFollow);
        }

        bool abovePanel;

        // Put passive text above the controls while a panel occupies the lower view.
        // Both poses follow the headset with the same angular and distance thresholds.
        internal void PlaceCaptions(bool above)
        {
            if (abovePanel == above) return;
            abovePanel = above;
            verticalOffsetMeters = above ? .245f : -.285f;
            pitchDegrees = above ? -14f : 16f;
            Recenter();
        }

        internal bool ShouldDismiss(float deltaTime)
        {
            Transform head = ResolveHeadset();
            if (head == null) return false;
            return BlockiversePanelPlacement.ShouldDismiss(head.position, head.forward,
                transform.position, deltaTime, ref outsideViewSeconds);
        }

        // In-world books rest below the horizon. Title fixtures retain their own pose.
        internal void SetReadingDistance(bool inWorld)
        {
            distanceMeters = inWorld ? 1.19f : MenuDistanceMeters;
            verticalOffsetMeters = inWorld ? -.50f : MenuVerticalOffsetMeters;
            pitchDegrees = inWorld ? 22f : MenuPitchDegrees;
        }

        internal void PlaceConversation(bool consent)
        {
            distanceMeters = consent ? .96f : .86f;
            verticalOffsetMeters = consent ? -.41f : -.48f;
            pitchDegrees = consent ? 23f : 29f;
            Recenter();
        }

        public BlockiversePanelPlacementMode PlacementMode => placementMode;
        public bool HasWorldFixedPose => hasWorldFixedPose;
        public Pose WorldFixedPose => worldFixedPose;
        public bool IsFollowGliding => followGliding;
        internal Vector3? HudPosition => hudPosition;

        public void Configure(
            Transform headsetTransform,
            float distance,
            float horizontalOffset,
            float verticalOffset,
            float pitch)
        {
            headset = headsetTransform;
            distanceMeters = distance;
            horizontalOffsetMeters = horizontalOffset;
            verticalOffsetMeters = verticalOffset;
            pitchDegrees = pitch;
        }

        public void ConfigureComfortSettings(BlockiverseComfortSettings settings) => comfortSettings = settings;

        // Keep the HUD layout proportional while preserving viewing distance.
        // Resizing only the surfaces makes adjacent panels overlap at large scales.
        public void SetHudPosition(Vector3 localPosition)
        {
            hudPosition = localPosition;
            ApplyScale();
        }

        public void SetPlacementMode(BlockiversePanelPlacementMode mode)
        {
            placementMode = mode;
            followRig = null;
            followGliding = false;
        }

        public void SetWorldFixedPose(Pose pose)
        {
            worldFixedPose = pose;
            hasWorldFixedPose = true;
        }

        // Called by the host when this panel's screen becomes the routed one. recenter=false
        // preserves the shared menu anchor: navigating between menus must never jump the
        // panel (matrix §4 item 11).
        public void OnShown(bool recenter)
        {
            outsideViewSeconds = 0;
            ApplyScale();

            if (placementMode == BlockiversePanelPlacementMode.WorldFixed)
            {
                if (hasWorldFixedPose)
                    ApplyPose(worldFixedPose);
                else if (recenter)
                    Recenter();
                return;
            }

            if (placementMode == BlockiversePanelPlacementMode.LazyFollow)
            {
                if (recenter)
                    Recenter();
                else if (followRig == null)
                    TrackRigHeight(ResolveHeadset());
                followGliding = false;
                return;
            }

            if (recenter)
                Recenter();
        }

        // Inherit another panel's pose so a navigation step keeps the stack's shared anchor.
        public void ApplyPlacementFrom(WorldSpaceUiPlacementController source)
        {
            if (source == null)
                return;

            ApplyPose(new Pose(source.transform.position, source.transform.rotation));
            followRig = source.followRig;
            previousRigHeight = source.previousRigHeight;
            ApplyScale();
        }

        public void Recenter()
        {
            outsideViewSeconds = 0;
            Transform head = ResolveHeadset();
            if (head == null)
                return;

            if (placementMode == BlockiversePanelPlacementMode.LazyFollow)
                TrackRigHeight(head);
            Pose target = BlockiversePanelPlacement.FollowTargetPose(
                head.position,
                head.forward,
                distanceMeters,
                horizontalOffsetMeters,
                verticalOffsetMeters);
            ApplyPose(new Pose(target.position, target.rotation * Quaternion.Euler(pitchDegrees, 0f, 0f)));
        }

        void TrackRigHeight(Transform head)
        {
            var anchor = head != null ? head.GetComponentInParent<BlockiversePlayerRigAnchor>() : null;
            followRig = anchor != null ? anchor.transform : null;
            previousRigHeight = followRig != null ? followRig.position.y : 0f;
        }

        void Update()
        {
            if (targetLabel || screen != null && !screen.IsVisible) return;
            float uiScale = comfortSettings != null ? comfortSettings.UiScale : 1f;
            if (!Mathf.Approximately(uiScale, appliedUiScale))
                ApplyScale();

            if (placementMode == BlockiversePanelPlacementMode.LazyFollow)
                FollowViewer();

            // With manual transform sync, a glide can otherwise leave the
            // physical hit at the previous pose for the rendered frame.
            if (!poseChanged) return;
            if (screen != null && screen.AcceptsInput) Physics.SyncTransforms();
            poseChanged = false;
        }

        void FollowViewer()
        {
            Transform head = ResolveHeadset();
            if (head == null)
                return;

            // Flight, falling and negative swim buoyancy move the whole rig under the
            // player. Preserve the ray target through that translation, independently
            // of headset pitch, walk bob and physical motion inside the play space.
            if (followRig != null)
            {
                float height = followRig.position.y;
                float delta = height - previousRigHeight;
                previousRigHeight = height;
                if (delta != 0f)
                {
                    transform.position += Vector3.up * delta;
                    poseChanged = true;
                }
            }

            Pose ideal = BlockiversePanelPlacement.FollowTargetPose(
                head.position,
                head.forward,
                distanceMeters,
                horizontalOffsetMeters,
                verticalOffsetMeters);
            var target = new Pose(ideal.position, ideal.rotation * Quaternion.Euler(pitchDegrees, 0f, 0f));

            if (!followGliding &&
                BlockiversePanelPlacement.ShouldRecenter(
                    new Pose(transform.position, transform.rotation),
                    head.position,
                    head.forward,
                    distanceMeters,
                    followYawThresholdDegrees,
                    followDistanceThresholdMeters,
                    verticalOffsetMeters))
            {
                followGliding = true;
            }

            if (!followGliding)
                return;

            Pose next = BlockiversePanelPlacement.SmoothToward(
                new Pose(transform.position, transform.rotation),
                target,
                followSmoothingSeconds,
                Time.unscaledDeltaTime);
            ApplyPose(next);

            if (Vector3.Distance(next.position, target.position) < 0.01f &&
                Quaternion.Angle(next.rotation, target.rotation) < 0.5f)
            {
                ApplyPose(target);
                followGliding = false;
            }
        }

        void ApplyPose(Pose pose)
        {
            // World poses only: a panel parented under the rig would be dragged around by
            // locomotion (matrix §4 item 13 — the uGUI presenter reparents to null for the
            // same reason).
            if (transform.parent != null)
                transform.SetParent(null, worldPositionStays: true);

            transform.SetPositionAndRotation(pose.position, pose.rotation);
            poseChanged = true;
        }

        void ApplyScale()
        {
            appliedUiScale = comfortSettings != null ? comfortSettings.UiScale : 1.0f;
            poseChanged = true;
            transform.localScale = Vector3.one * (BasePanelScale * appliedUiScale);
            if (hudPosition is Vector3 offset)
                transform.localPosition = new Vector3(offset.x * appliedUiScale, offset.y * appliedUiScale, offset.z);
        }

        Transform ResolveHeadset()
        {
            if (headset == null && Camera.main != null)
                headset = Camera.main.transform;
            return headset;
        }
    }
}
