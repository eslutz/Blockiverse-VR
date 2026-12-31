using Blockiverse.Npc;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        const int FaceControls = 9;
        bool facialControls, expressionApplied;

        void ResetExpression(bool force = false)
        {
            if (facialControls && (force || expressionApplied))
                for (int i = 0; i < FaceControls; i++) Skin.SetBlendShapeWeight(i, 0);
            expressionApplied = false;
        }

        void Shape(int control, float amount)
        {
            if (!facialControls || amount == 0) return;
            Skin.SetBlendShapeWeight(control, 100 * Mathf.Clamp01(amount));
            expressionApplied = true;
        }

        public Vector3 HeadPosition => joints[(int)Joint.Head].position;

        // Add once after Pose, which resets the local rotations and the eyelids.
        // The same pose layer is used by the near rig and the review camera.
        public void Express(NpcMood mood)
        {
            var (incline, tilt, lids, lean) = mood switch
            {
                NpcMood.Grateful => (3f, -3f, .93f, 2f),
                NpcMood.Delighted => (-4f, 4f, .91f, -2f),
                NpcMood.Reflective => (5f, 5f, .96f, 0f),
                NpcMood.Hurt => (7f, -5f, .85f, -3f),
                NpcMood.Angry => (4f, 0f, .80f, 3f),
                NpcMood.Uneasy => (2f, -5f, 1.03f, -3f),
                NpcMood.Playful => (-2f, -7f, .90f, 2f),
                _ => (0f, 0f, 1f, 0f)
            };
            switch (mood)
            {
                case NpcMood.Hurt: Shape(0, 1); Shape(1, .96f); break;
                case NpcMood.Uneasy: Shape(0, .79f); Shape(1, .64f); break;
                case NpcMood.Angry: Shape(0, .94f); Shape(2, 1); break;
                case NpcMood.Reflective: Shape(0, .53f); Shape(1, .29f); break;
                case NpcMood.Playful: Shape(3, 1); break;
                case NpcMood.Delighted: Shape(3, .63f); break;
                case NpcMood.Grateful: Shape(3, .24f); break;
            }
            joints[(int)Joint.Eyes].localScale = Vector3.Scale(joints[(int)Joint.Eyes].localScale, new Vector3(1, lids, 1));
            joints[(int)Joint.Head].localRotation *= Quaternion.Euler(incline, 0, tilt);
            joints[(int)Joint.Back].localRotation *= Quaternion.Euler(lean, 0, 0);
        }

        public void Converse(NpcKind kind, Vector3 listener, float time, float age,
            NpcMood mood, string gesture, float mouth, float delta) =>
            Converse(kind, listener, time, age, mood, gesture, new NpcMouthPose(mouth), delta);

        // Nonverbal turn taking. Keep the idle hands and the resident's current mood.
        public void Attend(NpcKind kind, Vector3 viewer, float time, float age, NpcMood mood,
            bool hearing, bool thinking, float delta)
        {
            if (view.Action == NpcAction.Sleep) return;
            if (bedTransition)
            {
                PoseBody(time, delta);
                return;
            }
            PoseConversation(kind, viewer, time, age, mood, "still", NpcMouthPose.Rest);
            float onset = Mathf.SmoothStep(0, 1, age / .32f);
            float glance = thinking ? onset * (1 - Mathf.SmoothStep(0, 1, (age - .55f) / .65f)) : 0;
            float cycle = Mathf.Repeat(age, 3.7f + ((int)kind % 5) * .23f);
            float nod = hearing ? Mathf.Sin(Mathf.PI * Mathf.Clamp01((cycle - .48f) / .58f)) : 0;
            float side = ((int)kind & 1) == 0 ? 1 : -1;
            joints[(int)Joint.Head].localRotation *= Quaternion.Euler(
                4.2f * nod - 3 * glance, 9 * side * glance, side * (4 * glance + (hearing ? 2 * onset : 0)));
            joints[(int)Joint.Back].localRotation *= Quaternion.Euler(hearing ? 1.6f * onset : 0, 0, 0);
            if (thinking)
            {
                var hand = kind == NpcKind.Clara ? Joint.LeftHand : Joint.RightHand;
                if (kind is not (NpcKind.Della or NpcKind.Tess))
                    joints[(int)hand].localRotation *= Quaternion.Euler(-7 * glance, 0, 0);
                Shape(1, .22f * glance);
            }
            else if (hearing && mood is not (NpcMood.Hurt or NpcMood.Angry or NpcMood.Uneasy))
                Shape(3, .16f * nod);
            FinishPose(delta, age);
        }

        public void CloseMouth()
        {
            if (facialControls)
                for (int i = 4; i < FaceControls; ++i) Skin.SetBlendShapeWeight(i, 0);
            Rotate(Joint.Jaw);
        }

        public void Converse(NpcKind kind, Vector3 listener, float time, float age,
            NpcMood mood, string gesture, NpcMouthPose mouth, float delta)
        {
            PoseConversation(kind, listener, time, age, mood, gesture, mouth);
            FinishPose(delta, age);
        }

        void PoseConversation(NpcKind kind, Vector3 listener, float time, float age,
            NpcMood mood, string gesture, NpcMouthPose mouth)
        {
            // Move owns root motion. Derive gaze from the neutral pivot, never
            // last frame's already-animated head or a second root rotation.
            Vector3 aim = listener - Root.TransformPoint(rig.Pivots[(int)Joint.Head]);
            Vector3 flat = new Vector3(aim.x, 0, aim.z);
            bool seated = view.Action is NpcAction.Sit or NpcAction.Sleep;
            posingTravel = distanceDriven;
            var action = seated || gesture == "still" ? view.Action : NpcAction.Talk;
            // Listening time belongs to the nod/glance layer. It must not
            // also start an idle tool inspection in the middle of a greeting.
            float poseAge = action is NpcAction.Idle or NpcAction.Watch ? 0 : age;
            Pose(kind, action, time, poseAge, moveWalking);
            posingTravel = false;
            if (view.Action == NpcAction.Sleep || bedTransition) return;
            var local = Root.InverseTransformDirection(aim);
            // Ignore sub-degree tracking and breathing noise near straight
            // ahead. Subtract the dead band continuously on either side.
            float yaw = Mathf.Clamp(Mathf.MoveTowards(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, 0, .6f), -31, 31);
            float pitch = Mathf.Clamp(Mathf.MoveTowards(-Mathf.Atan2(local.y, flat.magnitude) * Mathf.Rad2Deg, 0, .6f), -16, 18);
            float beat = Mathf.Sin(Mathf.PI * Mathf.Clamp01(age / 1.12f));
            float lean = 0, tip = 0;
            switch (gesture)
            {
                case "nod": pitch += beat * 7 * Mathf.Sin(age * 10); break;
                case "consider": tip = 6 * beat; pitch += 4 * beat; break;
                case "smile": tip = -3 * beat; lean = 3 * beat; break;
                case "shrug": lean = -5 * beat; tip = 5 * beat; break;
                case "wave":
                    // Della and Tess have both hands full. Greet with a tip of
                    // the head. Clara carries the glass in her right hand and the
                    // inn staff, Nell, Ben and Iri carry their loads in the left.
                    if (kind is NpcKind.Della or NpcKind.Tess)
                    {
                        tip = 7 * beat;
                        pitch += 5 * beat;
                        break;
                    }
                    bool left = kind == NpcKind.Clara;
                    joints[(int)(left ? Joint.LeftArm : Joint.RightArm)].localRotation *=
                        Quaternion.Euler(-18 * beat, 0, (left ? -19 : 19) * beat);
                    joints[(int)(left ? Joint.LeftHand : Joint.RightHand)].localRotation *=
                        Quaternion.Euler(-31 * beat, beat * 11 * Mathf.Sin(age * 14), 0);
                    break;
            }
            joints[(int)Joint.Back].localRotation *= Quaternion.Euler(lean, yaw * .25f, 0);
            joints[(int)Joint.Head].localRotation *= Quaternion.Euler(pitch, yaw * .75f, tip);
            Express(mood);
            Articulate(mouth);
        }

        // Apply once per Pose. The review camera also calls this on a neutral rig.
        public void Articulate(NpcMouthPose mouth)
        {
            // Only a recorded performance overrides the rig’s own expression.
            if (mouth.Open >= 0)
            {
                Shape(4, mouth.Open);
                Shape(5, mouth.Round);
                Shape(6, mouth.Wide);
                Shape(7, mouth.Press);
                Shape(8, 1);
                Rotate(Joint.Jaw, Mathf.Clamp01(mouth.Open) * 2.35f);
            }
        }
    }
}
