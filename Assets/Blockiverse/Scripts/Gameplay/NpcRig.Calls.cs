using Blockiverse.Npc;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        // Some species animate only a subset of joints each tick. Undo just
        // these offsets before the next normal pose, even on an interrupted call.
        // A bird can call (four joints) and beat both wings on the same pose.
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

        // One layer after locomotion and mood. Never displace feet, move a
        // root, or open a sleeping actor's eyelids. See FieldArtReview.Calls.
        public void PerformCall(NpcKind kind, AmbientGesture gesture, NpcCall call, int sample)
        {
            if (call == null || sample < 0 || sample >= call.samples || bedTransition ||
                gesture == AmbientGesture.None || kind.Hostile()) return;
            float ease = Mathf.SmoothStep(0, 1, Mathf.Min(sample, call.samples - sample) / 2400f);
            float voice = call.Strength(sample) * ease;
            float beat = Mathf.Sin(2 * Mathf.PI * sample / call.samples) * ease;
            if (kind.Animal())
            {
                switch (gesture)
                {
                    case AmbientGesture.Breathe:
                        Accent(Joint.Back, -.95f * voice);
                        Accent(Joint.Head, 1.3f * voice);
                        break;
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
                        Accent(Joint.Jaw, 6 * voice);
                        Accent(Joint.Head, -5 * voice);
                        Accent(Joint.Back, 1.5f * voice);
                        break;
                    default:
                        Accent(Joint.Jaw, 12 * voice);
                        Accent(Joint.Head, -7 * voice, 0, 3 * beat);
                        Accent(Joint.LeftEar, -8 * voice);
                        Accent(Joint.RightEar, -6 * voice);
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
