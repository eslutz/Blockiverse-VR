using Blockiverse.Npc;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        // Marks are seconds into the original 24 kHz recording. Pitch, pauses
        // and the editor preview all use the same source cursor. A mark leads
        // into an audible stress and releases smoothly on the other side.
        readonly struct Phrase
        {
            readonly float seconds, ease;
            public Phrase(int sample, float ease)
            {
                seconds = sample / 24000f;
                this.ease = ease;
            }

            public float Mark(float at, float radius = .18f) =>
                ease * Mathf.SmoothStep(1, 0, Mathf.Abs(seconds - at) / radius);

            public float Hold(float from, float to, float ramp = .15f) =>
                ease * Mathf.SmoothStep(0, 1, 1 + Mathf.Min(seconds - from, to - seconds) / ramp);

            public float Wave(float hz) => Mathf.Sin(2 * Mathf.PI * hz * seconds);
        }

        // Sound level drives short articulations. Choreograph the larger
        // motions to phrases rather than shaking the whole skull with the waveform.
        // No travel, planted limb changes, attack lunges or warning postures.
        void HostileCall(NpcKind kind, NpcCall call, int sample, float ease, float voice, float sway)
        {
            var p = new Phrase(sample, ease);
            int take = call.TakeNumber;
            float body = .25f * (voice * 2 + ease * (call.Strength(sample - 960) + call.Strength(sample + 960)));
            switch (kind)
            {
                case NpcKind.Veilpaw:
                case NpcKind.RimeProwler:
                case NpcKind.Shadehorn:
                    BeastCall(kind, take, p, body, voice, sway);
                    break;
                case NpcKind.Hollowbell:
                case NpcKind.Dunewheel:
                case NpcKind.Vaultback:
                    ArmouredCall(kind, take, p, body, voice, sway);
                    break;
                case NpcKind.Rootlurker:
                case NpcKind.SlateRattler:
                    ScaledCall(kind, take, p, body, voice, sway);
                    break;
                case NpcKind.Reedcaller:
                case NpcKind.RiftSkimmer:
                case NpcKind.Saltclaw:
                case NpcKind.Siltmaw:
                    BankCall(kind, take, p, body, voice, sway);
                    break;
            }
        }

        void BeastCall(NpcKind kind, int take, Phrase p, float body, float voice, float sway)
        {
            // Positive lift raises the muzzle. The ears and distal tail follow
            // through separately. Only the cats have a long articulated tail.
            void Snarl(float lift, float turn, float roll, float gape, float pin, float lash)
            {
                Accent(Joint.Head, -lift, turn, roll);
                Accent(Joint.Jaw, gape);
                Accent(Joint.LeftEar, -pin, -.2f * pin, .35f * pin + 4 * sway);
                Accent(Joint.RightEar, -.9f * pin, .2f * pin, -.35f * pin + 4 * sway);
                Accent(Joint.Tail, -4 * body, lash);
                if (kind != NpcKind.Shadehorn) Accent(Joint.Tip, -5 * body, .5f * lash - 12 * sway);
            }

            if (kind == NpcKind.Veilpaw)
            {
                switch (take)
                {
                    case 1: // Low, sustained side glare.
                        Snarl(-7 * body, 16 * p.Hold(.21f, .70f), -6 * body, 13 * voice, 16 * body, -12 * sway);
                        break;
                    case 2: // Paired huffs.
                        float huff = p.Mark(.10f, .11f) + p.Mark(.34f, .12f);
                        Snarl(12 * huff, -9 * body, 5 * sway, 11 * voice + 7 * huff, 14 * huff, 18 * p.Mark(.46f));
                        break;
                    case 3: // Pin the ears before the bark, snap upward and lash back.
                        float bark = p.Mark(.48f, .22f), brace = p.Hold(.17f, .64f);
                        Snarl(26 * bark - 8 * p.Mark(.22f), -11 * bark, 8 * bark,
                            17 * voice + 11 * bark, 38 * brace, -32 * p.Mark(.53f, .3f) + 18 * p.Mark(.87f));
                        break;
                    case 4: // Bared teeth, then sweep the muzzle across on the second rasp.
                        float rake = p.Mark(.48f, .29f) - p.Mark(.84f, .26f);
                        float rasp = p.Hold(.29f, .92f);
                        Snarl(8 * rasp + 4 * body, 25 * rake, -12 * rake, 12 * rasp + 13 * voice,
                            41 * rasp, -29 * rake);
                        break;
                    default: // Coil on the intake, throw the head back, follow with a short snarl.
                        float coil = p.Mark(.49f, .33f), roar = p.Mark(.90f, .23f) + .67f * p.Mark(1.14f, .14f);
                        Snarl(-12 * coil + 24 * roar, 17 * coil - 16 * roar, 10 * roar,
                            15 * voice + 15 * roar, 17 * coil + 42 * p.Hold(.76f, 1.15f),
                            -22 * coil + 36 * p.Mark(1.01f, .32f));
                        break;
                }
                return;
            }
            if (kind == NpcKind.RimeProwler)
            {
                switch (take)
                {
                    case 1:
                        Snarl(-8 * body, 24 * p.Mark(1.22f, .47f), 8 * body, 18 * voice, 23 * body, -16 * sway);
                        break;
                    case 2:
                        float yowl = p.Hold(.60f, 1.26f, .35f);
                        Snarl(26 * yowl, -5 * sway, -6 * yowl, 12 * yowl + 13 * voice, 24 * yowl, 19 * sway);
                        break;
                    case 3:
                        Snarl(-10 * body, -12 * body, 3 * sway, 13 * voice, 16 * body, 30 * p.Wave(1.25f) * body);
                        break;
                    case 4:
                        float slash = p.Mark(.53f, .4f) - p.Mark(1.07f, .38f);
                        Snarl(10 * body, 26 * slash, -11 * slash, 22 * voice, 32 * body, -28 * slash);
                        break;
                    default:
                        float hiss = p.Mark(.54f, .45f);
                        Snarl(17 * hiss, 15 * sway, 11 * hiss, 12 * body + 8 * voice, 32 * hiss, -21 * body);
                        break;
                }
                return;
            }
            // Shadehorn carries its horns on the head. No pawing until a warning.
            switch (take)
            {
                case 1:
                    float call = p.Mark(.21f, .15f) + p.Mark(.42f, .14f);
                    Snarl(15 * call, 3 * sway, 4 * body, 16 * voice, 10 * call, -9 * sway);
                    break;
                case 2:
                    Snarl(-9 * p.Mark(.2f), -14 * body, -6 * sway, 10 * voice, 21 * body, 11 * body);
                    break;
                case 3:
                    Snarl(24 * p.Hold(.60f, 1.1f, .4f), 7 * sway, 0, 20 * voice, 13 * body, 19 * sway);
                    break;
                case 4:
                    Snarl(5 * body, 23 * sway, -12 * sway, 14 * voice, 14 * body, 0);
                    break;
                default:
                    float bleat = p.Mark(.4f, .11f) + p.Mark(.62f, .10f) + p.Mark(.78f, .10f);
                    Snarl(9 * bleat, 12 * body, 8 * bleat, 10 * voice + 7 * bleat, 22 * bleat, -12 * body);
                    break;
            }
        }

        void ArmouredCall(NpcKind kind, int take, Phrase p, float body, float voice, float sway)
        {
            if (kind == NpcKind.Hollowbell)
            {
                // Ring the two visible ports independently of the inner clapper.
                (float swing, float left, float right) = take switch
                {
                    1 => (24 * sway, 12 * body + 5 * sway, 12 * body - 5 * sway),
                    2 => (-27 * p.Mark(.40f, .39f), -9 * body, 16 * body),
                    3 => (23 * (p.Mark(.42f, .3f) - p.Mark(.82f, .3f)), 16 * p.Mark(.42f), 16 * p.Mark(.82f)),
                    4 => (21 * (p.Mark(.36f) - p.Mark(.66f) + p.Mark(1.39f)), 12 * sway, 12 * voice),
                    _ => (19 * p.Wave(2) * body, 16 * p.Mark(.12f) - 8 * body, -12 * sway)
                };
                Accent(Joint.Trim, swing, 0, 9 * body);
                Accent(Joint.LeftEar, 0, left / 2, left);
                Accent(Joint.RightEar, 0, -right / 2, -right);
                return;
            }
            if (kind == NpcKind.Dunewheel)
            {
                // No jaw or moving crest on this rig. Use snout, ears and segmented tail.
                float shake = p.Wave(5) * body;
                (float lift, float turn, float ear, float curl) = take switch
                {
                    1 => (15 * p.Mark(.4f), 5 * sway, 10 * body, -12 * body),
                    2 => (5 * body, -20 * p.Mark(.2f), 14 * sway, 17 * shake),
                    3 => (17 * p.Mark(.2f), 9 * body, 20 * shake, 15 * sway),
                    4 => (-9 * (p.Mark(.30f) + p.Mark(.48f)), 12 * sway, 18 * sway, 9 * body),
                    _ => (6 * shake, 11 * body, 12 * voice, -23 * p.Mark(.52f, .42f))
                };
                Accent(Joint.Head, -lift, turn, -turn * .4f);
                Accent(Joint.LeftEar, -ear, 0, 7 * voice);
                Accent(Joint.RightEar, -ear * .6f, 0, -8 * body);
                Accent(Joint.Tail, 0, curl);
                Accent(Joint.Tip, -8 * body, -curl * .7f);
                Accent(Joint.Brush, 0, 12 * shake);
                return;
            }
            // Vaultback. The mask hinges above a separate grinding jaw.
            float ticks = p.Mark(.44f) + p.Mark(.86f) + p.Mark(1.28f);
            (float mask, float yaw, float clench) = take switch
            {
                1 => (15 * p.Mark(.38f), 7 * sway, 15 * p.Mark(.56f)),
                2 => (9 * ticks, -13 * ticks, 13 * ticks),
                3 => (-8 * p.Hold(.39f, .66f), 15 * body, 8 * voice),
                4 => (14 * p.Hold(.9f, 1.12f), 21 * sway, 18 * body),
                _ => (19 * p.Mark(.14f, .33f), -10 * body, 17 * voice)
            };
            Accent(Joint.Head, -mask, yaw, yaw * .36f);
            Accent(Joint.Trim, -mask * .4f, 0, 4 * voice);
            Accent(Joint.Jaw, clench + 4 * voice);
            Accent(Joint.LeftEar, -clench, 0, 4 * sway);
            Accent(Joint.RightEar, -clench, 0, -4 * sway);
        }

        void ScaledCall(NpcKind kind, int take, Phrase p, float body, float voice, float sway)
        {
            // Small, opposed angles keep the overlapping plates connected.
            float rattle = body * p.Wave(5);
            if (kind == NpcKind.SlateRattler)
            {
                (float yaw, float jaw, float wave, float tip) = take switch
                {
                    1 => (-6 * body, 19 * p.Mark(.68f), 8 * rattle, 20 * rattle),
                    2 => (10 * sway, 8 * voice, 14 * (p.Mark(.27f) - p.Mark(.50f)), -10 * sway),
                    3 => (-15 * body, 18 * (p.Mark(.1f) + p.Mark(.48f)), 5 * sway, 7 * body),
                    4 => (17 * p.Mark(.3f), 12 * voice, -9 * rattle, 15 * rattle),
                    _ => (16 * body, 14 * voice, -14 * p.Hold(.54f, .76f, .31f), -13 * sway)
                };
                Accent(Joint.Head, -5 * body, yaw, take == 4 ? -10 * body : 0);
                Accent(Joint.Jaw, jaw);
                Accent(Joint.Tail, 0, wave);
                Accent(Joint.Tip, 0, -1.45f * wave);
                Accent(Joint.Brush, 0, tip);
                return;
            }
            // Rootlurker. Run a ripple from the tail to the front or back again.
            float clicks = p.Mark(.16f, .1f) + p.Mark(.36f, .1f) + p.Mark(.60f, .11f);
            (float turn, float gape, float front, float mid, float rear) = take switch
            {
                1 => (6 * sway, 16 * clicks, 13 * clicks, 5 * body, 6 * sway),
                2 => (-12 * body, 12 * voice, 11 * p.Mark(.56f), 10 * p.Mark(.43f), 10 * p.Mark(.3f)),
                3 => (19 * (p.Mark(.46f) - p.Mark(.66f)), 9 * voice, 7 * rattle, -8 * rattle, 6 * body),
                4 => (13 * body, 19 * p.Mark(.46f), 11 * rattle, 6 * body, -9 * rattle),
                _ => (9 * sway, 14 * body, 12 * p.Mark(.14f), 10 * p.Mark(.30f), 10 * p.Mark(.46f))
            };
            Accent(Joint.Head, take == 5 ? -13 * body : -4 * body, turn, turn * .4f);
            Accent(Joint.Jaw, gape);
            Accent(Joint.Trim, -front);
            Accent(Joint.Tail, 0, mid);
            Accent(Joint.Tip, 0, -rear);
            Accent(Joint.Brush, 0, rear * .8f);
        }

        void BankCall(NpcKind kind, int take, Phrase p, float body, float voice, float sway)
        {
            if (kind == NpcKind.Reedcaller)
            {
                // The cheek fans trail the jaw. Keep them well inside the warning flare.
                float trill = p.Wave(5) * body;
                (float lift, float turn, float a, float b) = take switch
                {
                    1 => (14 * (p.Mark(.18f) + p.Mark(.34f)), 2 * sway, 9 * voice, 9 * voice),
                    2 => (7 * voice, 10 * sway, 21 * (p.Mark(.10f) + p.Mark(.48f)), 21 * p.Mark(.28f)),
                    3 => (4 * trill, -10 * body, 15 * body + 6 * trill, 15 * body - 6 * trill),
                    4 => (8 * voice, 19 * (p.Mark(.26f, .30f) - p.Mark(.90f, .28f)), 14 * body, 8 * body),
                    _ => (18 * p.Mark(.67f, .46f), 8 * body, 19 * p.Mark(.72f), 21 * p.Mark(.59f))
                };
                Accent(Joint.Head, -lift, turn);
                Accent(Joint.Jaw, 16 * voice);
                Accent(Joint.Trim, 7 * voice + 6 * trill);
                Accent(Joint.LeftEar, 0, a);
                Accent(Joint.RightEar, 0, -b);
                return;
            }
            if (kind == NpcKind.RiftSkimmer)
            {
                // Only the outer wings answer the call. The flight stroke continues.
                (float nod, float look, float left, float right) = take switch
                {
                    1 => (15 * p.Mark(.36f), 4 * sway, 14 * p.Mark(.44f), 14 * p.Mark(.44f)),
                    2 => (6 * body, 13 * body, 18 * p.Mark(.57f, .35f), -7 * body),
                    3 => (10 * (p.Mark(.12f) + p.Mark(.34f)), -14 * sway, 4 * voice, 9 * body),
                    4 => (4 * voice, -22 * p.Mark(.42f), -8 * body, 12 * voice),
                    _ => (10 * body, 12 * sway, 12 * p.Mark(.24f), 18 * p.Mark(.62f))
                };
                Accent(Joint.Head, -nod, look, -.5f * look);
                Accent(Joint.Jaw, 15 * voice);
                Accent(Joint.LeftHand, 0, 0, left);
                Accent(Joint.RightHand, 0, 0, -right);
                Accent(Joint.Tail, 0, -look);
                return;
            }
            if (kind == NpcKind.Saltclaw)
            {
                // Whole pincers click at the wrists. The ear bones are antennae.
                (float l, float r, float feelers) = take switch
                {
                    1 => (21 * p.Mark(.26f), 3 * voice, 16 * p.Mark(.45f)),
                    2 => (17 * (p.Mark(.07f, .12f) + p.Mark(.46f, .12f)), 17 * p.Mark(.28f), -10 * sway),
                    3 => (4 * voice, 22 * p.Mark(.26f), -17 * p.Mark(.38f)),
                    4 => (23 * p.Mark(.16f), 9 * body, 14 * p.Wave(4) * body),
                    _ => (15 * p.Mark(.40f), 11 * p.Mark(.12f) + 18 * p.Mark(.40f), 11 * body)
                };
                Accent(Joint.LeftHand, -l, 0, .5f * l);
                Accent(Joint.RightHand, -r, 0, -.5f * r);
                Accent(Joint.LeftEar, -feelers, 7 * voice);
                Accent(Joint.RightEar, feelers, -8 * body);
                Accent(Joint.Tail, 0, take == 3 ? 16 * sway : 5 * body);
                return;
            }
            // Siltmaw. Support the opening jaw with a chin lift even ashore.
            (float y, float roll, float lower, float tail) = take switch
            {
                1 => (4 * sway, 0f, 12 * p.Mark(.12f) + 9 * p.Mark(.40f), 8 * body),
                2 => (17 * p.Mark(.35f), -7 * body, 10 * voice, -8 * body),
                3 => (-8 * body, 3 * sway, 13 * p.Hold(.36f, .68f), 18 * p.Mark(.72f, .31f)),
                4 => (8 * sway, 14 * p.Mark(.46f, .3f), 11 * body, -14 * sway),
                _ => (-14 * p.Mark(.22f), -4 * voice, 13 * (p.Mark(.14f, .08f) + p.Mark(.27f, .09f)), -18 * p.Mark(.62f))
            };
            Accent(Joint.Head, -.64f * lower - 3 * body, y, roll);
            Accent(Joint.Jaw, lower + 2 * voice);
            Accent(Joint.Tail, 0, tail);
            Accent(Joint.Tip, 0, -.68f * tail);
        }
    }
}
