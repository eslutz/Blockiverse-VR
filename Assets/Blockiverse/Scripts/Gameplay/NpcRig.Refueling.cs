using Blockiverse.Npc;
using Blockiverse.Voxel;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        static readonly Vector3 OilHandle = new(.009f, -.073f, .02f);
        Vector3 filler;
        float refuelTime, refuelPhase;
        bool serviceSpout, hanging, raisedPost;
        float SpoutDrop => hanging ? .024f : .05f;

        // Resolve the physical cap on the same support used by the terrain mesh.
        // Work samples give observers joining mid-pour the current phase.
        void RefuelSample(NpcView next, float time, VoxelWorld world)
        {
            foreach (var grip in grips)
                if (grip != null) grip.renderer.enabled = !next.Refueling && grip.filter.sharedMesh != null;
            if (!next.Refueling)
            {
                OilPour(default, default, 0);
                OilNozzle(default, default, 0);
                return;
            }
            var lamp = next.RefuelTarget;
            var support = world != null && world.Contains(lamp) ?
                LightSources.Support(world, BlockRegistry.Default, lamp) : default;
            var axis = new Vector3(support.X, 0, support.Z);
            var top = LightSources.Bottom(BlockRegistry.Lantern, support) + LightSources.Lantern.Height * (11.5f / 16f);
            filler = new Vector3(lamp.X + .5f, lamp.Y + top, lamp.Z + .5f) + axis * LightSources.WallOffset;
            // Keep the oil off the bail across the middle of the cap.
            filler += new Vector3(.032f, 0, next.Feet.Z > lamp.Z ? .048f : -.048f);
            // Both a ceiling and a post leave limited room above the bail.
            hanging = support.Y != 0;
            raisedPost = support == default && lamp.Y - next.Feet.Y == 2;
            serviceSpout = top + lamp.Y - next.Feet.Y > 1.48f || support != default;
            // Rebinding a model or refreshing local discovery can repeat the
            // same sample. Keep its original time so the hand never jumps back.
            if (initialized && view.Refueling && next.Id == view.Id && next.Feet == view.Feet &&
                next.Facing == view.Facing && next.ActionDetail == view.ActionDetail) return;
            refuelTime = time;
            refuelPhase = next.RefuelProgress;
        }

        void AdvanceRefuelPose(float time)
        {
            // Cover the interval between replicated poses without predicting
            // a refill beyond the authority's last confirmed pour.
            float limit = view.RefuelProgress < (float)NpcView.PourTick / NpcView.RefuelTicks
                ? (float)NpcView.PourTick / NpcView.RefuelTicks : 1;
            float ticks = Mathf.Clamp((time - refuelTime) * SimulationTime.TicksPerSecond, 0, 4);
            refuelPhase = Mathf.Min(limit, view.RefuelProgress + ticks / NpcView.RefuelTicks);
        }

        // One stroke per visit. The flask stays parented to the hand. Only
        // the oil and the high-fixture pump nozzle connect two world points.
        void PourLanternOil()
        {
            float t = refuelPhase;
            static float Ramp(float t, float a, float b) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));
            float lean = Ramp(t, 0, .34f) * (1 - Ramp(t, .77f, 1));
            float reach = Ramp(t, .04f, .36f) * (1 - Ramp(t, .81f, .99f));
            float tip = Ramp(t, .28f, .47f) * (1 - Ramp(t, .73f, .84f));
            float flow = Ramp(t, .46f, .49f) * (1 - Ramp(t, .69f, (float)NpcView.PourTick / NpcView.RefuelTicks));
            float height = filler.y - Root.position.y;
            float low = 1 - Mathf.InverseLerp(.28f, 1.18f, height);
            float high = Mathf.InverseLerp(1.32f, 2.1f, height);

            // Settle into a squat for a roadside light. Flex the knees while
            // solving to the original ankle contacts, including the return.
            Vector3 shift = new Vector3(0, -.21f * low - .022f, .08f - .109f * low) * lean;
            joints[(int)Joint.Root].localPosition = shift;
            Plant(Joint.LeftLeg, Joint.LeftFoot, Joint.LeftAnkle, 0, shift, 0, 0, 0, true);
            Plant(Joint.RightLeg, Joint.RightFoot, Joint.RightAnkle, 0, shift, 0, 0, 0, true);
            float pitch = (21 + 28 * low - 26 * high) * lean;
            Rotate(Joint.Back, pitch, -16 * reach, -3 * reach);
            Rotate(Joint.Head, (15 - 6 * low - 50 * high) * lean, 12 * reach);
            Rotate(Joint.LeftArm, -pitch - 15 * lean, -8 * lean, -14 * lean);
            Rotate(Joint.LeftHand, (raisedPost ? -8 : -26) * lean);
            Rotate(Joint.LeftWrist, 4 * lean);

            var hand = joints[(int)Joint.RightWrist];
            var flask = workshopFilter.transform;
            var local = Root.InverseTransformPoint(filler);
            var aim = Quaternion.LookRotation(Root.TransformDirection(new Vector3(local.x - .18f, 0, local.z)));
            // A reachable cap gets a free pour. A high or inset cap uses a
            // brass pump spout while the worker lifts the can in two stages.
            float tilt = serviceSpout ? -26 * high * reach + 14 * tip : 68 * tip;
            Quaternion upright = aim * Quaternion.Euler(tilt, 0, 0);
            Vector3 target = filler + Vector3.up * .105f - upright * OilSpout;
            // A tall stone base fills the cell up to the lantern. Keep the
            // flask on this side and raise the nozzle before extending it.
            if (raisedPost) target = Root.TransformPoint(new Vector3(.205f, 1.8f, .213f));
            else if (serviceSpout)
                target = Root.TransformPoint(new Vector3(.185f, Mathf.Min(1.72f, height * .82f + .32f), .64f - .22f * high));
            var rest = Root.TransformPoint(new Vector3(.27f, .82f, .205f));
            var handle = Vector3.Lerp(rest, target, reach) + Vector3.up * (.12f * reach * (1 - reach) * 4);
            var wristAim = aim * Quaternion.Euler(-26 - (44 + 53 * high - 30 * low) * reach, 0, 0);
            // Seed the elbow outwards to keep the forearm clear of the chest.
            Rotate(Joint.RightArm, -pitch + 10, 0, 23);
            Rotate(Joint.RightHand, -56);
            ReachForProp(hand, handle - wristAim * OilHandle, 1);
            hand.rotation = wristAim;
            flask.rotation = upright;
            Vector3 outlet = flask.TransformPoint(OilSpout);
            // Keep the nozzle below the crossarm and clear of the bail.
            var nozzle = filler + Vector3.up * (hanging ? .055f : .14f);
            float extend = serviceSpout ? Ramp(t, .18f, .42f) * (1 - Ramp(t, .74f, .88f)) : 0;
            OilNozzle(outlet, nozzle, extend);
            OilPour(serviceSpout ? nozzle - Vector3.up * SpoutDrop : outlet, filler, flow);
        }
    }
}
