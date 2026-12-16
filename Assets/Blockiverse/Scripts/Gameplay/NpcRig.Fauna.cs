using Blockiverse.Npc;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        Vector3 BindOffset(Joint bone) =>
            rig.Pivots[(int)bone] - rig.Pivots[(int)NpcRigArt.Parent[(int)bone]];

        // The host decides when to warn, strike and retreat. Keep all posing
        // local to the renderer so an interrupted warning stops immediately.
        void PoseFauna(NpcKind kind, NpcAction action, float time, float age, bool walking, float breath)
        {
            float ease = Mathf.SmoothStep(0, 1, age * 3.5f);
            float warn = action is NpcAction.Telegraph or NpcAction.Warn ? ease : 0;
            float strike = action == NpcAction.Strike ? Mathf.Sin(Mathf.Clamp01(age / .36f) * Mathf.PI) : 0;
            float fear = action is NpcAction.Cower or NpcAction.Recoil ? ease : 0;
            float flee = action == NpcAction.Retreat ? 1 : 0;
            float rest = action is NpcAction.Rest or NpcAction.Recover ? ease : 0;
            float feed = action is NpcAction.Graze or NpcAction.Dig ? Mathf.SmoothStep(0, 1, age * 2.1f) : 0;
            float startle = action is NpcAction.Hesitate or NpcAction.Watch ? ease : 0;
            float phase = time * (kind switch
            {
                NpcKind.Vaultback => 5.23f,
                NpcKind.Sailbill => 10.4f,
                NpcKind.Siftfoot => 12.5f,
                _ => 8.2f
            } + flee * 4);
            float swing = walking ? Mathf.Sin(phase) : 0;
            if (kind == NpcKind.Hollowbell)
            {
                Bell(time, breath, swing, warn, strike, fear, flee);
                return;
            }

            var root = joints[(int)Joint.Root];
            float reach = 0, lift = 0;
            float pitch = .57f * breath;
            float head = 1.47f * breath - 9 * startle;
            float yaw = (walking ? 2 : 5) * Mathf.Sin(1.38f * time);
            float scratch = 0;
            float ear = 0;
            var delta = new Vector3(0, .0027f * breath - .022f * rest, 0);
            switch (kind)
            {
                case NpcKind.Sailbill:
                    pitch += 22 * feed;
                    head += 31 * feed + 6 * feed * Mathf.Sin(7.2f * time) + 5 * swing;
                    yaw += 114 * rest;
                    reach = .074f;
                    ear = 4 * breath + 21 * (rest + flee);
                    float wing = 3 * breath + 5 * Mathf.Abs(swing) + 18 * flee;
                    Rotate(Joint.LeftArm, 3 * swing, 0, wing);
                    Rotate(Joint.RightArm, -3 * swing, 0, -wing);
                    Rotate(Joint.Jaw, feed * (7 + 7 * Mathf.Sin(11 * time)));
                    Rotate(Joint.Tail, -7 * breath, 7 * swing);
                    break;
                case NpcKind.Siftfoot:
                    float digging = action == NpcAction.Dig ? ease : 0;
                    scratch = digging * Mathf.Sin(time * 22);
                    head += 31 * feed + 6 * scratch + 16 * rest;
                    pitch += 15 * feed;
                    ear = 5 * breath + 28 * rest + 48 * flee - 12 * digging;
                    delta.y -= .026f * feed;
                    reach = .061f;
                    Rotate(Joint.Jaw, feed * (3 + 3 * Mathf.Sin(time * 16)));
                    Rotate(Joint.Tail, 6 * breath + swing * 9);
                    break;
                case NpcKind.Chimehorn:
                    pitch += 12 * feed - 3 * warn;
                    head += 57 * feed - 18 * warn + 11 * rest;
                    yaw += 14 * warn * Mathf.Sin(9 * time);
                    ear = 9 * breath + 33 * flee;
                    delta.y -= .04f * feed;
                    reach = .143f;
                    Rotate(Joint.Jaw, feed * (4 + 3 * Mathf.Sin(8 * time)) + warn * 13);
                    Rotate(Joint.Tail, 4 * breath, 25 * Mathf.Sin(4 * time));
                    break;
                case NpcKind.Reedcaller:
                    pitch -= 5 * warn + 6 * fear;
                    head += -6 * warn + 9 * strike;
                    delta.z += .105f * strike;
                    delta.y += .037f * warn - .045f * fear;
                    reach = .095f;
                    // The folded membranes trail the cheeks. Rotate out at
                    // the hinges during the call and pulse the vocal sac.
                    float fold = 64 - 62 * warn + 8 * (fear + flee);
                    Rotate(Joint.LeftEar, 0, -fold);
                    Rotate(Joint.RightEar, 0, fold);
                    float pulse = warn * (.8f + .2f * Mathf.Sin(time * 25));
                    joints[(int)Joint.Trim].localScale = Vector3.one * (.8f + .035f * breath + .48f * pulse);
                    Rotate(Joint.Jaw, 11 * pulse + 19 * strike);
                    break;
                case NpcKind.Dunewheel:
                    // Tuck the extremities beneath the shell, then rotate the
                    // root about the shell centre for the straight rush.
                    float fraction = action == NpcAction.Strike ? Mathf.Clamp01(age / .36f) : 0;
                    float tuck = action == NpcAction.Strike ? 1 - Mathf.SmoothStep(0, 1, (fraction - .77f) * 4.35f) : warn;
                    joints[(int)Joint.Head].localPosition = BindOffset(Joint.Head) + tuck * new Vector3(0, -.031f, -.213f);
                    Rotate(Joint.Tail, -52 * tuck, 7 * breath);
                    Rotate(Joint.Tip, -18 * tuck);
                    Rotate(Joint.Brush, -15 * tuck);
                    if (tuck == 0)
                    {
                        Rotate(Joint.Root);
                        reach = .095f;
                        head += 7 * fear;
                        break;
                    }
                    var center = Vector3.up * (NpcCatalog.Get(kind).Height * .51f);
                    Rotate(Joint.Root, 360 * fraction);
                    delta += center - root.localRotation * center;
                    // The claws retract slightly inside the shell's rolling radius.
                    delta.y -= .035f * tuck * tuck * Mathf.Max(0, Mathf.Cos(2 * Mathf.PI * fraction));
                    root.localPosition = delta;
                    Rotate(Joint.Back, pitch * (1 - tuck));
                    Rotate(Joint.Head, head * (1 - tuck) + 29 * tuck, yaw * (1 - tuck));
                    Rotate(Joint.LeftEar, -42 * tuck);
                    Rotate(Joint.RightEar, -42 * tuck);
                    for (int side = 0; side < 2; side++)
                    {
                        Rotate(side == 0 ? Joint.LeftArm : Joint.RightArm, 56 * tuck);
                        Rotate(side == 0 ? Joint.LeftHand : Joint.RightHand, -14 * tuck);
                        Rotate(side == 0 ? Joint.LeftWrist : Joint.RightWrist, -9 * tuck);
                        Rotate(side == 0 ? Joint.LeftLeg : Joint.RightLeg, -56 * tuck);
                        Rotate(side == 0 ? Joint.LeftAnkle : Joint.RightAnkle);
                        Rotate(side == 0 ? Joint.LeftFoot : Joint.RightFoot, 14 * tuck);
                    }
                    return;
                case NpcKind.Vaultback:
                    pitch += 5 * warn + 13 * strike - 7 * fear;
                    head += -10 * warn + 7 * strike + 6 * fear;
                    reach = .158f;
                    lift = warn * .92f;
                    delta.z += .103f * strike - .038f * warn;
                    delta.y -= .062f * warn + .028f * strike;
                    ear = 25 * fear + 15 * warn;
                    Rotate(Joint.Jaw, 12 * warn + 17 * strike);
                    break;
            }
            root.localPosition = delta;
            Rotate(Joint.Back, pitch);
            Rotate(Joint.Head, head, yaw, startle * 6);
            if (kind != NpcKind.Reedcaller)
            {
                float twitch = Mathf.Pow(Mathf.Max(0, Mathf.Sin(time * 3.26f)), 14);
                Rotate(Joint.LeftEar, -ear - 9 * twitch, 0, 4 * breath);
                Rotate(Joint.RightEar, -ear + 2 * breath, 0, -5 * breath);
            }
            if (!walking) reach = 0;
            if (kind != NpcKind.Sailbill)
            {
                float strokes = Mathf.Abs(scratch) * .119f;
                Plant(Joint.LeftArm, Joint.LeftHand, Joint.LeftWrist, pitch, delta, phase, reach, lift + Mathf.Max(0, scratch) * .32f);
                Plant(Joint.RightArm, Joint.RightHand, Joint.RightWrist, pitch, delta, phase + Mathf.PI, reach,
                    kind == NpcKind.Vaultback ? lift * .22f : strokes + Mathf.Max(0, -scratch) * .32f);
            }
            Plant(Joint.LeftLeg, Joint.LeftFoot, Joint.LeftAnkle, 0, delta, phase + 3.48f, reach, 0);
            Plant(Joint.RightLeg, Joint.RightFoot, Joint.RightAnkle, 0, delta, phase + .34f, reach, 0);
        }

        void Bell(float time, float breath, float stride, float warn, float strike, float fear, float flee)
        {
            float sound = warn * Mathf.Sin(24 * time);
            float shift = .093f * strike + .037f * fear - .056f * warn;
            var body = joints[(int)Joint.Back];
            body.localPosition = BindOffset(Joint.Back) - Vector3.up * (shift - breath * .015f);
            Rotate(Joint.Head);
            Rotate(Joint.Trim, 9 * breath + 35 * sound + 43 * strike, 0, .42f + 6 * stride);
            Rotate(Joint.LeftEar, 0, 0, 3 * breath + warn * 19 - fear * 14);
            Rotate(Joint.RightEar, 0, 0, -3 * breath - warn * 19 + fear * 14);
            Rotate(Joint.LeftArm, 12 * stride, 0, shift * 81);
            Rotate(Joint.LeftHand, -10 * stride - 14 * flee, 0, -shift * 150);
            Rotate(Joint.RightArm, -12 * stride, 0, -shift * 81);
            Rotate(Joint.RightHand, 10 * stride - 14 * flee, 0, shift * 150);
            Rotate(Joint.LeftLeg, 10 * stride - shift * 73);
            Rotate(Joint.LeftFoot, -15 * stride + shift * 110);
        }
    }
}
