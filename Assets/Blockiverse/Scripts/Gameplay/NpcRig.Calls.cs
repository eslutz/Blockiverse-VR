using Blockiverse.Npc;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        // Some species animate only a subset of joints each tick. Undo just
        // these offsets before the next normal pose, even on an interrupted call.
        // Room for a six-joint howl or a bird calling while beating both wings.
        readonly (Joint joint, Quaternion rotation)[] beforeCall = new (Joint, Quaternion)[6];
        int offsets;

        public AmbientGesture MotionSound { get; private set; }
        public bool StrokeStarted { get; private set; }
        internal bool Ashore => ashore;
        bool downstroke;

        // Follow the same phase sampled by the skeleton at every detail tier.
        // A swimmer can start a short burst partway through a tail sweep.
        void Stroke(AmbientGesture gesture, bool active, float wave)
        {
            bool down = active && wave >= 0;
            StrokeStarted = down && !downstroke ||
                active && gesture == AmbientGesture.Swim && MotionSound == AmbientGesture.None;
            downstroke = down;
            MotionSound = active ? gesture : AmbientGesture.None;
        }

        void UndoCall()
        {
            while (offsets > 0)
            {
                var entry = beforeCall[--offsets];
                joints[(int)entry.joint].localRotation = entry.rotation;
            }
        }

        void Accent(Joint joint, float x, float y = 0, float z = 0)
        {
            var bone = joints[(int)joint];
            beforeCall[offsets++] = (joint, bone.localRotation);
            bone.localRotation *= Quaternion.Euler(x, y, z);
        }

        // A howl can start halfway into feeding. Recover the downward pitch
        // of each joint separately so the neck needn't undo the whole bow.
        float DownwardPitch(Joint joint) =>
            Mathf.Max(0, Mathf.DeltaAngle(0, joints[(int)joint].localEulerAngles.x));

        // Accent only the sound-producing parts, leaving the root, feet and
        // combat silhouettes to the locomotion and encounter controllers.
        void CreatureCall(NpcKind kind, NpcCall call, float voice, float beat, float time)
        {
            if (call.performance == "howl")
            {
                // Raise the muzzle once, sustain through vowel changes, then
                // settle slowly. Follow the sound envelope only with the jaw.
                float lift = Mathf.SmoothStep(0, 1, Mathf.Min(time / .21f, (1 - time) / .23f));
                Accent(Joint.Back, -DownwardPitch(Joint.Back) * lift);
                Accent(Joint.Head, -(53 + DownwardPitch(Joint.Head)) * lift - 3 * beat, 4 * beat, -3 * lift);
                Accent(Joint.Jaw, 11 * lift + 12 * voice);
                Accent(Joint.LeftEar, -24 * lift, 0, 9 * lift);
                Accent(Joint.RightEar, -24 * lift, 0, -9 * lift);
                Accent(Joint.Tail, -5 * lift, 8 * beat);
                return;
            }
            if (call.performance == "growl")
            {
                Accent(Joint.Head, 7 * voice, 4 * beat);
                Accent(Joint.Jaw, 8 * voice);
                Accent(Joint.LeftEar, -22 * voice);
                Accent(Joint.RightEar, -22 * voice);
                return;
            }
            float pulse = voice * Mathf.Sin(10 * Mathf.PI * time);
            switch (kind)
            {
                case NpcKind.Hollowbell:
                    Accent(Joint.Trim, 10 * beat + 4 * pulse, 0, 5 * voice);
                    Accent(Joint.LeftEar, 0, 0, 7 * voice);
                    Accent(Joint.RightEar, 0, 0, -7 * voice);
                    return;
                case NpcKind.SlateRattler:
                    Accent(Joint.Tail, 0, 8 * pulse);
                    Accent(Joint.Tip, 0, -14 * pulse);
                    Accent(Joint.Brush, 0, 17 * pulse);
                    Accent(Joint.Head, -3 * voice, 3 * beat);
                    return;
                case NpcKind.Reedcaller:
                    Accent(Joint.Head, -8 * voice);
                    Accent(Joint.Jaw, 14 * voice);
                    Accent(Joint.Trim, 6 * voice);
                    Accent(Joint.LeftEar, -6 * voice, 0, 8 * voice);
                    Accent(Joint.RightEar, -6 * voice, 0, -8 * voice);
                    return;
                case NpcKind.RiftSkimmer:
                    Accent(Joint.Head, -7 * voice, 5 * beat);
                    Accent(Joint.Jaw, 9 * voice);
                    Accent(Joint.LeftHand, 0, 0, 5 * pulse);
                    Accent(Joint.RightHand, 0, 0, -5 * pulse);
                    return;
                case NpcKind.Rootlurker:
                    Accent(Joint.Trim, -6 * pulse);
                    Accent(Joint.Head, -4 * voice, 9 * beat);
                    Accent(Joint.Jaw, 7 * voice);
                    return;
                case NpcKind.Dunewheel:
                case NpcKind.Vaultback:
                    Accent(Joint.Trim, 5 * voice, 0, 3 * pulse);
                    Accent(Joint.Head, -6 * voice, 4 * beat);
                    Accent(Joint.Jaw, 6 * voice);
                    return;
                case NpcKind.Siltmaw:
                case NpcKind.Saltclaw:
                    Accent(Joint.Head, -6 * voice, 4 * beat);
                    Accent(Joint.Jaw, 15 * voice);
                    Accent(Joint.Tail, 0, 6 * pulse);
                    return;
                case NpcKind.Shadehorn:
                    Accent(Joint.Head, -5 * voice, 5 * beat, 4 * pulse);
                    Accent(Joint.Jaw, 9 * voice);
                    Accent(Joint.LeftEar, -7 * voice);
                    Accent(Joint.RightEar, -7 * voice);
                    return;
                case NpcKind.Veilpaw:
                case NpcKind.RimeProwler:
                    Accent(Joint.Head, 3 * voice, 6 * beat);
                    Accent(Joint.Jaw, 12 * voice);
                    Accent(Joint.LeftEar, -12 * voice);
                    Accent(Joint.RightEar, -10 * voice);
                    Accent(Joint.Tail, 0, 8 * beat);
                    return;
            }
            bool bark = call.performance == "bark";
            Accent(Joint.Jaw, (bark ? 19 : 12) * voice);
            Accent(Joint.Head, (bark ? -13 : -7) * voice, 0, 3 * beat);
            Accent(Joint.LeftEar, -8 * voice);
            Accent(Joint.RightEar, -6 * voice);
        }

        // One layer after locomotion and mood. Never displace feet, move a
        // root, or open a sleeping actor's eyelids. See FieldArtReview.Calls.
        public void PerformCall(NpcKind kind, AmbientGesture gesture, NpcCall call, int sample)
        {
            if (call == null || sample < 0 || sample >= call.samples || bedTransition ||
                gesture == AmbientGesture.None) return;
            float ease = Mathf.SmoothStep(0, 1, Mathf.Min(sample, call.samples - sample) / 2400f);
            float voice = call.Strength(sample) * ease;
            float beat = Mathf.Sin(2 * Mathf.PI * sample / call.samples) * ease;
            if (kind.Animal() || kind.Hostile())
            {
                switch (gesture)
                {
                    case AmbientGesture.Swim:
                        Accent(Joint.Back, -3 * voice, 3 * beat);
                        Accent(Joint.Tail, 0, 7 * beat);
                        Accent(Joint.Head, -5 * voice);
                        break;
                    case AmbientGesture.Wing:
                        Accent(Joint.Back, -4 * voice);
                        Accent(Joint.LeftArm, 0, 0, -17 * voice);
                        Accent(Joint.RightArm, 0, 0, 17 * voice);
                        break;
                    case AmbientGesture.Flap:
                        Accent(Joint.LeftArm, 0, 0, 7 * voice);
                        Accent(Joint.RightArm, 0, 0, -7 * voice);
                        break;
                    case AmbientGesture.Huff:
                        // Quick closed-mouth exhale through the nostrils.
                        Accent(Joint.Head, 6 * voice - 2 * beat);
                        Accent(Joint.Back, 1.1f * voice);
                        break;
                    default:
                        CreatureCall(kind, call, voice, beat, sample / (float)call.samples);
                        break;
                }
                return;
            }
            float pitch = 0, tilt = 0, lean = 0;
            float open = .8f * voice, press = 0, smile = 0;
            switch (gesture)
            {
                case AmbientGesture.Snore:
                    lean = -1.3f * voice;
                    pitch = -.9f * voice;
                    open *= .34f;
                    break;
                case AmbientGesture.Grunt:
                    lean = 5 * voice;
                    pitch = 3 * voice;
                    break;
                case AmbientGesture.Cough:
                case AmbientGesture.Sneeze:
                    bool sneeze = gesture == AmbientGesture.Sneeze;
                    lean = (sneeze ? 10 : 6) * voice;
                    pitch = (sneeze ? 13 : 9) * voice - 4 * beat;
                    Shape(1, voice);
                    break;
                case AmbientGesture.Greet:
                    pitch = voice * 6;
                    tilt = -3 * ease;
                    smile = .78f * ease;
                    // Keep workers' tools and both hands of the bow and
                    // basket carriers in their usual grips.
                    if (!kind.Worker() && kind is not (NpcKind.Della or NpcKind.Tess))
                    {
                        bool left = kind == NpcKind.Clara;
                        Accent(left ? Joint.LeftArm : Joint.RightArm, -18 * ease, 0, (left ? -19 : 19) * ease);
                        Accent(left ? Joint.LeftHand : Joint.RightHand, -31 * ease, beat * 11);
                    }
                    break;
                case AmbientGesture.Laugh:
                case AmbientGesture.Giggle:
                    smile = ease;
                    lean = (gesture == AmbientGesture.Laugh ? -6 : 3) * voice;
                    pitch = -5 * voice;
                    tilt = 4 * beat;
                    break;
                case AmbientGesture.Hum:
                case AmbientGesture.Ponder:
                    open = 0;
                    press = voice;
                    tilt = gesture == AmbientGesture.Hum ? 4 * beat : 5 * ease;
                    pitch = voice * 3;
                    break;
                case AmbientGesture.Query:
                    pitch = -7 * voice;
                    tilt = 7 * ease;
                    Shape(1, .45f * voice);
                    break;
                case AmbientGesture.Sigh:
                    lean = 4 * ease;
                    pitch = 6 * voice;
                    break;
            }
            Accent(Joint.Back, lean);
            Accent(Joint.Head, pitch, 0, tilt);
            Shape(3, smile);
            Articulate(new NpcMouthPose(open, .25f * open, smile * voice, press));
        }
    }
}
