using Blockiverse.Npc;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        static float LegReach(NpcKind kind) => kind == NpcKind.Bram ? .268f : .253f;

        // A brief, infrequent check of the actual occupational prop uses
        // each role's work pose. Host work and refuelling remain authoritative.
        static float IdleGesture(NpcAction action, float time, float age, bool walking)
        {
            if (walking || action is not (NpcAction.Idle or NpcAction.Watch)) return 0;
            float cycle = Mathf.Repeat(time, 7.8f);
            return .67f * Mathf.SmoothStep(0, 1, age - .8f) * Mathf.SmoothStep(0, 1, 1 - Mathf.Abs(cycle - 1.4f) / 1.4f);
        }

        // The wrists carry the props. Keep their orientation independent of
        // elbow flexion so a lifted lamp still hangs below its handle.
        void PoseResident(NpcKind kind, NpcAction action, float time, float age, bool walking, float breath)
        {
            float ease = Mathf.SmoothStep(0, 1, age * 3.6f);
            float talk = action == NpcAction.Talk ? ease : 0;
            float work = action == NpcAction.Work ? ease : IdleGesture(action, time, age, walking);
            float warn = action == NpcAction.Warn ? ease : 0;
            float watch = action is NpcAction.Guard or NpcAction.Guide ? ease : 0;
            float rest = action == NpcAction.Rest ? ease : 0;
            float cheer = action == NpcAction.Celebrate ? Mathf.Sin(Mathf.Clamp01(age) * Mathf.PI) : 0;
            float voice = talk * (.49f + .29f * Mathf.Sin(18.2f * time) + .22f * Mathf.Sin(27 * time));
            float gaze = Mathf.Sin(time * 1.2f);
            float lift = .55f + .45f * Mathf.Sin(time * 2.94f);
            float task = work * lift;
            float phase = posingTravel ? stridePhase : time * (kind == NpcKind.Bram ? 8.76f : 9.62f);
            float weight = posingTravel ? strideWeight : walking ? 1 : 0;
            float step = weight * Mathf.Sin(phase);
            float reach = weight * LegReach(kind);
            var offset = walking ? Vector3.down * (.012f + .028f * step * step) : Vector3.zero;
            joints[(int)Joint.Root].localPosition = offset;
            Plant(Joint.LeftLeg, Joint.LeftFoot, Joint.LeftAnkle, 0, offset, phase, reach, 0, true);
            Plant(Joint.RightLeg, Joint.RightFoot, Joint.RightAnkle, 0, offset, phase + Mathf.PI, reach, 0, true);
            if (action == NpcAction.Sit) PoseSeated(ease);

            float pitch = .72f * breath + 4 * rest + 2.8f * task - 3 * warn - 2 * cheer;
            float yaw = step * 4.2f + 2 * gaze;
            float roll = .63f * gaze - 1.3f * step;
            float nod = 1.49f * breath + 2.1f * talk * Mathf.Sin(time * 4.1f) + 13 * rest - 5 * cheer;
            float turn = gaze * (5 - 4 * talk + 14 * warn);
            float tilt = -1.27f * gaze - 2 * talk;
            float gesture = talk * (.66f + .34f * Mathf.Sin(time * 4.3f));
            float signal = Mathf.Max(warn, cheer);
            bool lamp = kind is NpcKind.Nell or NpcKind.Mara or NpcKind.Owen or NpcKind.Baker or NpcKind.Porter;
            switch (kind)
            {
                case NpcKind.Nell:
                    // Lift the lamp for inspection and wave with the free hand.
                    nod += 13 * work;
                    turn -= 13 * work;
                    Carry(true, -2 * step - 6 * work, -14 * task - 9 * talk - 16 * signal, 4 * breath);
                    Free(false, gesture, signal, step);
                    break;
                case NpcKind.Bram:
                    // Draw the hands together at the bench for a short fitting motion.
                    pitch += 5 * work;
                    nod += 19 * work;
                    yaw += 7 * task;
                    Rotate(Joint.RightArm, -9 * step - 16 * work - 12 * gesture, -13 * work, 4 * work + 22 * signal);
                    Rotate(Joint.RightHand, -13 * work - 24 * task - 17 * gesture - 53 * signal, -21 * work);
                    Rotate(Joint.RightWrist, 5 * work + 11 * task, 9 * gesture);
                    Rotate(Joint.LeftArm, 11 * step - 21 * work - 7 * talk, 16 * work, -11 * gesture - 18 * signal);
                    Rotate(Joint.LeftHand, -22 * work - 28 * gesture - 38 * signal, 21 * work);
                    Rotate(Joint.LeftWrist, 11 * work, -27 * gesture);
                    break;
                case NpcKind.Iri:
                case NpcKind.Della:
                    // Read the sheet. The naturalist raises her pencil, the
                    // cartographer traces the route with his empty hand.
                    nod += 22 * work;
                    turn -= 9 * work + 5 * task;
                    Carry(true, 3 * step - 4 * talk, -6 * work - 3 * task - 7 * gesture, -7 * work);
                    if (kind == NpcKind.Iri)
                    {
                        Rotate(Joint.RightArm, -11 * step - 21 * work - 19 * gesture, -10 * work, 19 * signal);
                        Rotate(Joint.RightHand, -31 * work - 11 * task - 16 * gesture - 42 * signal, -21 * work);
                        Rotate(Joint.RightWrist, 17 * work + 11 * gesture, 9 * gesture);
                    }
                    else
                    {
                        Rotate(Joint.RightArm, -4 * step - 6 * work - 9 * gesture, -7 * task, 14 * signal);
                        Rotate(Joint.RightHand, -12 * work - 4 * gesture - 15 * signal, -6 * work);
                        Rotate(Joint.RightWrist, 7 * task - 5 * talk, 34 * task - 17 * gesture, -43 * work);
                    }
                    break;
                case NpcKind.Kate:
                    // The glove returns to its authored hip pose at rest.
                    Rotate(Joint.LeftArm);
                    Rotate(Joint.LeftHand);
                    Rotate(Joint.LeftWrist);
                    if (weight > 0) RelaxArm(true, 19 * step, weight);
                    turn += 24 * watch * Mathf.Sin(time * 1.69f);
                    // Tip her head toward the smile, then meet the player's
                    // gaze. Ease out of the pose when scanning or warning.
                    float playful = 1 - Mathf.Max(watch, warn, rest);
                    nod += 1.35f * playful - 3 * watch - 2.1f * talk;
                    tilt += 2.52f * playful + 4.75f * talk;
                    yaw -= 5 * talk;
                    Free(false, gesture + .33f * watch, Mathf.Max(signal, task), step);
                    break;
                case NpcKind.Mara:
                case NpcKind.Owen:
                case NpcKind.Porter:
                case NpcKind.Baker:
                {
                    // Carry the load level, offering the free hand to visitors.
                    bool server = kind is NpcKind.Mara or NpcKind.Owen;
                    float offer = Mathf.Max(task, server ? .72f * gesture : 0);
                    yaw -= 8 * offer;
                    nod += (server ? 7 : 13) * work;
                    tilt += (kind == NpcKind.Mara ? 5 : -2) * gesture;
                    Carry(true, -1.5f * step - 12 * offer, -6 * work + 8 * offer, 3 * gaze);
                    Free(false, server ? gesture : .42f * work, signal, .66f * step);
                    break;
                }
                case NpcKind.Tess:
                    // Look from the basket to the flower. Roll the stem between
                    // her fingers while keeping the flower and the basket upright.
                    pitch += 4 * work;
                    nod += 15 * work - 8 * task;
                    turn += 12 * work - 38 * task;
                    Carry(false, -3 * step - 5 * work, -11 * work, 4 * gaze);
                    Carry(true, 3 * step - 4 * gesture, -8 * task - 6 * gesture, 14 * task - 6 * work);
                    break;
                case NpcKind.Pondkeeper:
                case NpcKind.Netmender:
                    pitch += 15 * work;
                    nod += 14 * work;
                    turn += 15 * work;
                    Carry(false, -3 * step - 8 * task, -18 * task, 9 * work * gaze);
                    Free(true, Mathf.Max(gesture, .62f * task), signal, step);
                    if (kind == NpcKind.Netmender)
                        Rotate(Joint.RightWrist, 17 * task, -26 * work * gaze, 18 * task);
                    break;
                case NpcKind.Lamptender:
                    if (view.Refueling)
                    {
                        // Start with the oil can at the hip. The final reach is
                        // solved against the fixture after the walk pose.
                        Carry(false, -6 * step, -19, 0);
                        Free(true, 0, 0, step);
                        break;
                    }
                    // The lamp is mounted two cells above the wall base.
                    // Look up, raise the pole and trim the wick with a short
                    // stroke. Idle and blocked actors keep the tool lowered.
                    pitch -= 8 * work;
                    nod -= 31 * work;
                    turn -= 3 * work;
                    Carry(true, -4 * step - 51 * work - 10 * task, -12 * work, 3 * gaze);
                    Free(false, .72f * task, signal, step);
                    break;
                case NpcKind.Mason:
                    nod += 19 * work;
                    turn -= 12 * work;
                    Carry(true, -4 * step - 27 * task, -18 * work, 4 * gaze);
                    Free(false, .55f * task, signal, step);
                    break;
                case NpcKind.Ben:
                case NpcKind.Archivist:
                    nod += 16 * work;
                    turn -= 9 * work;
                    Carry(true, -3 * step - 6 * task, -11 * work, -5 * work);
                    Free(false, Mathf.Max(gesture, task), signal, step);
                    if (work > 0)
                        Rotate(Joint.RightHand, -62 * work + 8 * task, 37 * work);
                    break;
                case NpcKind.Artisan:
                    nod += 13 * work + 5 * task;
                    turn -= 13 * work;
                    Carry(true, 5 * step - 9 * work, -19 * task, 15 * work * gaze);
                    Free(false, task, signal, step);
                    break;
                case NpcKind.Caretaker:
                case NpcKind.Salvager:
                    lamp = kind == NpcKind.Salvager;
                    pitch += lamp ? 0 : 12 * work;
                    turn += 8 * work;
                    nod += (lamp ? 9 : 16) * work;
                    Carry(false, -6 * step - 2 * work, -(lamp ? 28 : 12) * task, 5 * gaze);
                    Free(true, .73f * work + .28f * task, signal, step);
                    break;
            }
            Rotate(Joint.Back, pitch, yaw, roll);
            Rotate(Joint.Head, nod, turn, tilt);
            Rotate(Joint.Jaw, 1.38f * voice);
            if (kind is NpcKind.Bram or NpcKind.Artisan)
                Rotate(Joint.Trim, -pitch - 2 - 15 * Mathf.Abs(step), -yaw, -roll);
            else
                Rotate(Joint.Trim, 1.18f * breath + (kind == NpcKind.Nell ? -3.28f : 3.6f) * Mathf.Abs(step),
                    2.27f * gaze, 1.64f * step);

            void Carry(bool left, float shoulder, float bend, float swivel)
            {
                float side = left ? -1 : 1;
                float wave = side * (2 + 3 * lift);
                Rotate(left ? Joint.LeftArm : Joint.RightArm, shoulder, 0, wave);
                Rotate(left ? Joint.LeftHand : Joint.RightHand, bend, swivel * .28f);
                float balance = lamp ? -pitch + 3 * step : -.36f * pitch + 1.7f * breath;
                Rotate(left ? Joint.LeftWrist : Joint.RightWrist, balance - shoulder - bend, swivel, -roll - wave);
            }

            void Free(bool left, float present, float raise, float stride)
            {
                float side = left ? -1 : 1;
                Rotate(left ? Joint.LeftArm : Joint.RightArm, -side * 16 * stride - 14 * present - 16 * raise,
                    -side * 8 * present, side * (2 + 9 * present + 52 * raise));
                Rotate(left ? Joint.LeftHand : Joint.RightHand, -29 * present - 56 * raise - 2 * breath, -side * 12 * present);
                Rotate(left ? Joint.LeftWrist : Joint.RightWrist, 11 * present, side * 38 * present, side * 12 * raise * gaze);
            }
        }
    }
}
