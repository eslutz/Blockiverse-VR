using Blockiverse.Npc;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        void PoseFieldModel(NpcKind kind, NpcAction action, float time, float age, bool walking)
        {
            // Two short asymmetric phases close and re-open the lids. Keep the
            // skeleton stable at the reduced update rate used by distant actors.
            float t = Mathf.Repeat(time, 4.37f);
            float open = Mathf.SmoothStep(.06f, 1, Mathf.Abs(t - .41f) / (t < .41f ? .078f : .123f));
            joints[(int)Joint.Eyes].localScale = new Vector3(1, open, 1);
            float breath = Mathf.Sin(time * 2.26f);
            if (kind.Animal() || kind.Hostile())
            {
                if (kind is not (NpcKind.Veilpaw or NpcKind.Tuftback))
                {
                    PoseFauna(kind, action, time, age, walking, breath);
                    if (action == NpcAction.Rest && !walking && kind.Animal() &&
                        kind.Motion() is NpcMotion.Walk or NpcMotion.Shorebird or NpcMotion.Fly &&
                        kind is not (NpcKind.GloamSnail or NpcKind.QuartzwingMoth or NpcKind.LanternSwift))
                        Settle(kind, breath, age);
                    return;
                }
                Quadruped(kind == NpcKind.Veilpaw, action, time, age, walking, breath);
                return;
            }
            if (kind != NpcKind.Clara)
            {
                PoseResident(kind, action, time, age, walking, breath);
                return;
            }
            float phase = posingTravel ? stridePhase : time * 7.9f;
            float weight = posingTravel ? strideWeight : walking ? 1 : 0;
            float step = weight * Mathf.Sin(phase);
            float talking = action == NpcAction.Talk ? Mathf.SmoothStep(0, 1, age * 4) : 0;
            float work = action == NpcAction.Work ? .53f + .47f * Mathf.Sin(time * 3.1f) :
                IdleGesture(action, time, age, walking);
            float cheer = action == NpcAction.Celebrate ? Mathf.Sin(Mathf.Clamp01(age) * Mathf.PI) : 0;
            float rest = action == NpcAction.Rest ? 1 : 0;
            float voice = talking * (.53f + .27f * Mathf.Sin(19.8f * time) + .2f * Mathf.Sin(26.1f * time));
            float sway = .95f * Mathf.Sin(time * 1.17f);
            Rotate(Joint.Back, .83f * breath + 4 * work + 4 * rest, step * 4 + 6 * work, .51f * sway);
            Rotate(Joint.Head, 1.4f * breath + 10 * work + 7 * rest + 2 * talking * Mathf.Sin(5 * time),
                sway * (walking ? 2 : 6) - 14 * work, -1.3f * sway - 2 * talking);
            Rotate(Joint.Jaw, 1.19f * voice);
            var offset = Vector3.down * (weight * .012f + .028f * step * step);
            joints[(int)Joint.Root].localPosition = offset;
            Plant(Joint.LeftLeg, Joint.LeftFoot, Joint.LeftAnkle, 0, offset, phase, weight * LegReach(kind), 0, true);
            Plant(Joint.RightLeg, Joint.RightFoot, Joint.RightAnkle, 0, offset, phase + Mathf.PI, weight * LegReach(kind), 0, true);
            if (action == NpcAction.Sit) PoseSeated(Mathf.SmoothStep(0, 1, age * 3.6f));
            Rotate(Joint.LeftArm, -14 * step - 14 * talking - 9 * work, -6 * talking, -1 - 15 * talking - 52 * cheer);
            Rotate(Joint.LeftHand, -4 - 34 * talking - 23 * work - 7 * breath * talking - 52 * cheer);
            Rotate(Joint.LeftWrist, 2 * sway + 12 * talking, -45 * talking);
            Rotate(Joint.RightArm, 6 * step - 3 * talking - 5 * work, -8 * work, .58f * breath + 2 * talking + 15 * cheer);
            Rotate(Joint.RightHand, -1.13f * breath - 8 * talking - 13 * work - 16 * cheer, -2 * sway);
            Rotate(Joint.RightWrist, .49f * breath + 6 * talking + 11 * work + 16 * cheer, 2 * breath);
        }

        void PoseSeated(float ease)
        {
            // Hip down to the plank, thighs forward, calves vertical.
            float bend = 87 * ease;
            float hips = rig.Pivots[(int)Joint.LeftLeg].y;
            joints[(int)Joint.Root].localPosition = Vector3.up * ((.57f - hips) * ease);
            Rotate(Joint.LeftLeg, -bend, -6 * ease);
            Rotate(Joint.RightLeg, -bend, 6 * ease);
            Rotate(Joint.LeftFoot, bend);
            Rotate(Joint.RightFoot, bend);
            Rotate(Joint.LeftAnkle);
            Rotate(Joint.RightAnkle);
        }

        // A cosmetic look toward the viewer does not rotate a sleeping animal's
        // footprint or change the host's decisions about danger and migration.
        public void ObserveWhileResting(Vector3 eye, float delta)
        {
            var local = Quaternion.Inverse(Root.rotation) * (eye - Root.position);
            bool near = local.sqrMagnitude <= (restAttention > 0 ? 12.25f : 9f);
            restAttention = Mathf.MoveTowards(restAttention, near ? 1 : 0, (near ? 4 : 1.2f) * delta);
            float yaw = Mathf.Atan2(local.x, Mathf.Max(.1f, local.z)) * Mathf.Rad2Deg;
            restYaw = Mathf.MoveTowards(restYaw, near ? Mathf.Clamp(yaw, -42, 42) : 0, 115 * delta);
        }

        // PoseFauna lowers the body before solving each planted leg against
        // its own bind lengths. This overlay only wakes the head and eyes.
        void Settle(NpcKind kind, float breath, float age)
        {
            float rest = Mathf.SmoothStep(0, 1, age / .74f);
            float doze = rest * (1 - restAttention);
            bool perch = kind.Motion() == NpcMotion.Fly;
            bool bill = kind == NpcKind.Sailbill;
            bool hare = kind == NpcKind.MossbackHare;
            float nod = bill ? 14 : perch ? 29 : hare ? 24 : 19;
            float tuck = bill ? 107 : perch ? 48 : hare ? 15 : 23;
            var eyes = joints[(int)Joint.Eyes];
            eyes.localScale = Vector3.Lerp(eyes.localScale, new Vector3(1, .045f, 1), doze);
            var head = joints[(int)Joint.Head];
            head.localRotation = Quaternion.Slerp(head.localRotation,
                Quaternion.Euler(nod * doze - 13 * restAttention + breath, tuck * doze + restYaw, -5 * doze), rest);
            if (hare)
            {
                Rotate(Joint.LeftEar, -58 * doze, 0, 17 * doze);
                Rotate(Joint.RightEar, -54 * doze, 0, -16 * doze);
            }
        }

        void Quadruped(bool cat, NpcAction action, float time, float age, bool walking, float breath)
        {
            float ease = Mathf.SmoothStep(0, 1, age * 3.3f);
            float graze = posingTravel ? Mathf.SmoothStep(0, 1, bow) : action == NpcAction.Graze ? Mathf.SmoothStep(0, 1, age * 1.9f) : 0;
            float warn = action is NpcAction.Telegraph or NpcAction.Warn ? ease : 0;
            float strike = action == NpcAction.Strike ? Mathf.Sin(Mathf.Clamp01(age / .35f) * Mathf.PI) : 0;
            float fear = action is NpcAction.Cower or NpcAction.Recoil ? ease : 0;
            float rest = action is NpcAction.Rest or NpcAction.Recover ? ease : 0;
            float settle = cat ? 0 : Mathf.SmoothStep(0, 1,
                posingTravel ? restFold : action == NpcAction.Rest && !walking ? age / .86f : 0);
            if (!cat) rest = settle;
            graze *= 1 - settle;
            float doze = settle * (1 - restAttention);
            if (doze > 0)
            {
                var eyes = joints[(int)Joint.Eyes];
                eyes.localScale = new Vector3(1, Mathf.Lerp(eyes.localScale.y, .035f, doze), 1);
            }
            float alert = action is NpcAction.Watch or NpcAction.Hesitate ? ease : 0;
            float flee = action == NpcAction.Retreat ? 1 : 0;
            float phase = posingTravel ? stridePhase : time * (cat ? 9.2f + 5 * flee : 7.9f);
            // The Tuftback's lowest wool is 25 cm above the ground at rest in
            // the bind pose. Lower the chest onto the grass as the knees fold.
            float duck = warn * .067f + fear * .071f + rest * .042f + graze * .031f + settle * .203f;
            var offset = new Vector3(0, .003f * breath - duck + strike * .048f, -.053f * warn + strike * .088f);
            float weight = (posingTravel ? strideWeight : walking ? 1 : 0) * (1 - settle);
            float sway = Mathf.Sin(phase) * weight;
            offset.x += .013f * sway;
            offset.y += (.011f * Mathf.Sin(phase * 2 - .45f) - .008f) * weight;
            joints[(int)Joint.Root].localPosition = offset;
            // Share the bow with the shoulders. Translating a rotated head
            // forward pulled the nape apart and carried the muzzle through
            // the front of the Tuftback's reserved cell.
            float pitch = .65f * breath + graze * (cat ? 8 : 14) + warn * 7 + 5 * rest - 4 * fear - 5 * strike;
            pitch += 1.6f * weight * Mathf.Sin(phase * 2) - settle * 4;
            Rotate(Joint.Back, pitch, 1.9f * sway, -2.4f * sway);
            joints[(int)Joint.Head].localPosition = rig.Pivots[(int)Joint.Head] - rig.Pivots[(int)Joint.Back]
                + new Vector3(0, -.022f * doze, -.061f * doze)
                + graze * (cat ? new Vector3(0, -.028f, .079f) : new Vector3(0, -.04f, -.094f * (2 - graze)));
            Rotate(Joint.Head, graze * ((cat ? 73 : 55) + 3 * Mathf.Sin(4 * time)) + 8 * rest - 11 * warn - 2.7f * weight * Mathf.Sin(phase * 2 - .6f)
                - 7 * alert - 10 * fear + 1.45f * breath + 19 * doze - 14 * settle * restAttention,
                (cat ? 3 : 6) * Mathf.Sin(1.52f * time) * (1 - settle) + settle * restYaw, alert * 6);
            Rotate(Joint.Jaw, cat ? 14 * strike + 5 * warn : graze * (3 + 2 * Mathf.Sin(8 * time)));
            float twitch = Mathf.Pow(Mathf.Max(0, Mathf.Sin(time * 3.17f)), 12);
            float fold = cat ? 61 * warn + 68 * fear + 31 * flee + 8 * strike : 6 * breath + 12 * graze;
            Rotate(Joint.LeftEar, -fold - 7 * twitch, -fold * .2f, fold * .51f + 3 * breath);
            Rotate(Joint.RightEar, -fold + 2 * breath, fold * .2f, -fold * .51f - 9 * twitch);
            Rotate(Joint.Tail, 4 * breath + 7 * strike, (cat ? 11 : 19) * Mathf.Sin(time * 2) * (1 - settle));
            Rotate(Joint.Tip, 7 * Mathf.Sin(time * 2.13f - .6f) - 13 * warn, 9 * Mathf.Sin(time * 2 - .7f));
            Rotate(Joint.Brush, 7 * Mathf.Cos(time * 2.4f - 1.1f), 14 * Mathf.Sin(time * 2.3f - 1.1f));
            float reach = weight * (cat ? .175f + .08f * flee : .13f);
            Plant(Joint.LeftArm, Joint.LeftHand, Joint.LeftWrist, pitch, offset, phase, reach, strike, !cat, settle);
            Plant(Joint.RightArm, Joint.RightHand, Joint.RightWrist, pitch, offset, phase + Mathf.PI, reach, strike, !cat, settle);
            Plant(Joint.LeftLeg, Joint.LeftFoot, Joint.LeftAnkle, 0, offset, phase + 3.49f, reach, 0, fold: settle);
            Plant(Joint.RightLeg, Joint.RightFoot, Joint.RightAnkle, 0, offset, phase + .35f, reach, 0, fold: settle);
        }

        // Solve in the sagittal plane. Keeping the planted paws at ankle height
        // lets the animal move its shoulders to graze or crouch before a pounce.
        void Plant(Joint upper, Joint lower, Joint paw, float pitch, Vector3 offset, float phase, float reach, float pounce,
            bool kneeForward = false, float fold = 0)
        {
            var p = rig.Pivots;
            Vector3 hip = p[(int)upper], knee = p[(int)lower], ankle = p[(int)paw];
            Vector3 spine = p[(int)Joint.Back];
            Vector3 start = spine + Quaternion.Euler(pitch, 0, 0) * (hip - spine);
            float lift = reach * .48f * Mathf.Max(0, Mathf.Cos(phase));
            float advance = Mathf.Sin(phase);
            if (posingTravel && (view.Kind is NpcKind.Tuftback or NpcKind.Veilpaw || view.Kind.Named() || view.Kind.Worker()))
            {
                // Retract a planted foot at ground speed over half a stride.
                // Swing the unloaded foot forward on an arc.
                float stance = Mathf.Repeat(phase - .5f * Mathf.PI, 2 * Mathf.PI) / Mathf.PI;
                if (stance <= 1) advance = 1 - 2 * stance;
            }
            Vector3 target = ankle + new Vector3(0, lift + .153f * pounce, reach * advance + .25f * pounce);
            float hoof = 80 * lift - 18 * pounce;
            if (fold > 0)
            {
                // Roll the hoof from sole to toe in front, sole to heel at
                // the back. Keep the contact edge on the floor as it rotates.
                float roll = 90 * fold;
                float edge = kneeForward ? .085f : .052f;
                target.y = ankle.y * Mathf.Cos(roll * Mathf.Deg2Rad) +
                    edge * Mathf.Sin(roll * Mathf.Deg2Rad) + lift;
                target.z = Mathf.Lerp(target.z, start.z + offset.z + (kneeForward ? -.031f : .037f), fold);
                hoof += kneeForward ? roll : -roll;
            }
            Vector3 d = target - start - offset;
            Vector3 a = knee - hip, b = ankle - knee;
            float l1 = Length(a), l2 = Length(b), length = Mathf.Max(.001f, Length(d));
            float theta = Angle(d);
            float direction = kneeForward ? -1 : 1;
            float first = theta + direction * Bend(l1, length, l2) - Angle(a);
            float second = theta - direction * Bend(l2, length, l1) - Angle(b);
            if (fold > 0)
            {
                // Spread the knees on either side of the belly. Undo the
                // outward yaw below the joint so both shins lie fore-and-aft.
                float spread = Mathf.Sign(hip.x) * (kneeForward ? 24 : -31) * fold;
                joints[(int)upper].localRotation =
                    Quaternion.Euler(-pitch, 0, 0) * Quaternion.Euler(first, spread, 0);
                joints[(int)lower].localRotation =
                    Quaternion.Euler(-first, 0, 0) * Quaternion.Euler(second, -spread, 0);
            }
            else
            {
                Rotate(upper, first - pitch);
                Rotate(lower, second - first);
            }
            Rotate(paw, -second + hoof);

            static float Length(Vector3 v) => Mathf.Sqrt(v.y * v.y + v.z * v.z);
            static float Angle(Vector3 v) => Mathf.Atan2(-v.z, -v.y) * Mathf.Rad2Deg;
            static float Bend(float link, float span, float other) => Mathf.Rad2Deg * Mathf.Acos(
                Mathf.Clamp((link * link + span * span - other * other) / (2 * link * span), -1, 1));
        }
    }
}
