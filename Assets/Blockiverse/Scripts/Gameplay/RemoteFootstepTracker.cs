using Blockiverse.Networking;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    /// <summary>One cadence per remote avatar. Sample accepted network poses
    /// directly so interpolation after a stop or relocation cannot produce steps.</summary>
    public sealed class RemoteFootstepTracker
    {
        const double MaxSampleGap = .25;
        const float FootRadius = .3f;
        const float FloorTolerance = .14f;

        VoxelWorld previousWorld;
        Vector3 previousFoot;
        Vector3 previousRoot;
        double previousTime;
        double nextContact;
        float progress;

        public void Reset()
        {
            previousWorld = null;
            progress = .5f;
        }

        public bool TryContact(VoxelWorld world, Vector3 listener, in BlockiverseNetworkAvatarRig.AvatarPose pose,
            double time, out BlockiverseSurfaceFamily surface, out Vector3 foot)
        {
            surface = default;
            foot = default;
            if (world == null || !pose.IsUsable || !double.IsFinite(time))
            {
                Reset();
                return false;
            }

            // The XR origin is on the floor. Room-scale and snap turns move the
            // tracked head relative to it. Sample below the walker, not the origin.
            Vector3 head = pose.RootPosition + pose.RootRotation * pose.HeadLocalPosition;
            foot = new Vector3(head.x, pose.RootPosition.y, head.z);
            const float range = BlockiverseAudioCuePlayer.FootstepDistanceMeters;
            bool inWorld = foot.x >= 0 && foot.x < world.Bounds.Width && foot.z >= 0 && foot.z < world.Bounds.Depth &&
                foot.y >= 0 && foot.y <= world.Bounds.Height + FloorTolerance;
            if (!inWorld || !float.IsFinite(listener.sqrMagnitude) || (listener - foot).sqrMagnitude >= range * range ||
                Mathf.Abs(foot.y - Mathf.Round(foot.y)) > FloorTolerance)
            {
                Reset();
                return false;
            }

            double elapsed = time - previousTime;
            // A burst can deliver several samples in one game frame. Measure
            // the next distinct interval from the first sample in this frame.
            if (previousWorld == world && elapsed <= 0)
                return false;

            var eye = VoxelWorldCoordinates.ToBlockPosition(head);
            var capsule = new Bounds(foot + Vector3.up * .5f, new Vector3(2f * FootRadius, 1f, 2f * FootRadius));
            if ((world.Bounds.Contains(eye) && FluidBlocks.TryGetFamily(world.GetBlock(eye), out _)) ||
                !BlockiverseLocomotionFeedback.TryResolveSurface(world, capsule, out surface))
            {
                Reset();
                return false;
            }

            bool start = previousWorld != world || elapsed > MaxSampleGap;
            Vector3 delta = foot - previousFoot;
            Vector3 rootDelta = pose.RootPosition - previousRoot;
            previousRoot = pose.RootPosition;
            previousWorld = world;
            previousFoot = foot;
            previousTime = time;
            // A stationary lean only moves the head. A snap turn about the head
            // only moves the origin. Neither advances the walking cycle.
            float travel = Mathf.Min(new Vector2(delta.x, delta.z).magnitude,
                new Vector2(rootDelta.x, rootDelta.z).magnitude);
            float speed = start ? 0f : travel / (float)elapsed;
            if (start || travel > BlockiverseGaitCycle.TeleportResetMeters ||
                speed > BlockiverseGaitCycle.MaxStrideSpeedMetersPerSecond || Mathf.Abs(delta.y) > FloorTolerance)
            {
                progress = .5f;
                return false;
            }
            if (speed <= BlockiverseGaitCycle.MinStepSpeed)
                return false;

            progress += travel / BlockiverseGaitCycle.ResolveStepLengthMeters(
                BlockiverseGaitCycle.DefaultStepLengthMeters, speed);
            if (progress < 1f)
                return false;
            progress -= Mathf.Floor(progress);
            if (time < nextContact)
                return false;
            nextContact = time + BlockiverseGaitCycle.MinFootfallIntervalSeconds;
            return true;
        }
    }
}
