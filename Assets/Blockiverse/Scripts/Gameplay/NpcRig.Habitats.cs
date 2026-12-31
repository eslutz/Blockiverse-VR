using Blockiverse.Npc;
using Blockiverse.Voxel;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        bool ashore, wet;

        static bool WaterAt(VoxelWorld world, BlockPosition cell) =>
            world != null && world.Contains(cell) && FluidBlocks.TryGetFamily(world.GetBlock(cell), out var family)
            && FluidBlocks.IsWater(family);

        // The snail crawls on land. Its quiet wet rustle belongs only at a water's edge.
        static bool WetEdge(VoxelWorld world, BlockPosition cell)
        {
            for (int y = 0; y >= -1; y--)
                if (WaterAt(world, NpcNavigation.Offset(cell, 1, y, 0)) ||
                    WaterAt(world, NpcNavigation.Offset(cell, -1, y, 0)) ||
                    WaterAt(world, NpcNavigation.Offset(cell, 0, y, 1)) ||
                    WaterAt(world, NpcNavigation.Offset(cell, 0, y, -1))) return true;
            return false;
        }

        // The network cell is a floor for walkers, but a volume for swimmers
        // and fliers. Move the visual anchor only. Keep selection, navigation
        // and the host's light sample in the original cell.
        float HabitatHeight(NpcView next, VoxelWorld world)
        {
            var motion = next.Kind.Motion();
            ashore = false;
            wet = next.Kind.Animal() && NpcAmbientCalls.AnimalGesture(next.Kind) == AmbientGesture.Swim &&
                (WaterAt(world, next.Feet) || next.Kind == NpcKind.GloamSnail && WetEdge(world, next.Feet));
            if (motion == NpcMotion.Walk) return 0;
            float height = NpcCatalog.Get(next.Kind).Height;
            if (motion == NpcMotion.Fly)
                return next.Action == NpcAction.Rest ? 0 : Mathf.Max(.42f, (1 - height) * .5f);
            if (motion == NpcMotion.Glide) return 1 - height * .5f;
            if (motion is NpcMotion.FreshBank or NpcMotion.BrineBank or NpcMotion.Shorebird)
            {
                // An amphibian uses one rig on the bank and in the pond.
                ashore = world != null && world.Contains(next.Feet) &&
                    !FluidBlocks.IsFluid(world.GetBlock(next.Feet));
                if (ashore) return 0;
                if (motion == NpcMotion.Shorebird) return .62f;
            }
            if (next.Kind == NpcKind.SaltfanShrimp) return .24f;
            if (next.Kind == NpcKind.Saltclaw) return .108f;
            return (1 - height) * .5f;
        }

        // All dimensions below are in units of the animal's standing height.
        // No additional colliders or network state are needed to play these poses.
        void PoseHabitat(NpcKind kind, float time, bool moving, float breath, float warn, float hit,
            float fear, float flee, float rest, float feed, float alert)
        {
            float h = NpcCatalog.Get(kind).Height;
            float phase = posingTravel ? stridePhase : time * (kind switch
            {
                NpcKind.MossbackHare or NpcKind.Sunpelt => 13,
                NpcKind.Frostpad or NpcKind.RimeProwler => 8,
                NpcKind.GloamSnail => 2,
                NpcKind.Reedwing => 36,
                NpcKind.QuartzwingMoth => 16,
                NpcKind.LanternSwift or NpcKind.SaltfanShrimp => 14,
                NpcKind.Snowkite or NpcKind.KelpbackRay => 4,
                NpcKind.Ribbonfin or NpcKind.GlassMinnow => 12,
                _ => 7
            } + flee * 4);
            float bob = Mathf.Sin(phase);
            float stride = moving ? bob : 0;
            float gaze = Mathf.Sin(time * 1.37f);
            float tremor = Mathf.Sin(26 * time) * warn;
            float pitch = breath - alert * 7 - hit * 13;
            float nod = 2 * breath + 8 * rest - 6 * alert;
            float tilt = 0, swivel = 5 * gaze, curl = 9 * gaze;
            float open = 2 * (1 + bob) * feed + 13 * warn + 21 * hit;
            float tuck = 41 * fear + 21 * flee;
            Vector3 delta = new Vector3(0, -.038f * rest, .098f * hit - .047f * warn);
            var root = joints[(int)Joint.Root];
            switch (kind)
            {
                case NpcKind.GloamSnail:
                    Stroke(AmbientGesture.Swim, moving && wet, bob);
                    // Feelers recoil first, the head draws back under the shell.
                    float hide = Mathf.Max(fear, Mathf.Max(alert, rest));
                    delta.y = .004f * Mathf.Abs(stride);
                    pitch = 0;
                    nod = 2 * breath + 11 * feed + 15 * hide;
                    tuck = 45 * hide;
                    joints[(int)Joint.Head].localPosition = BindOffset(Joint.Head)
                        + h * new Vector3(0, -.031f, -.275f) * hide;
                    var stalk = Vector3.one * (1 - .94f * Mathf.Min(1, hide * 1.45f));
                    joints[(int)Joint.LeftEar].localScale = joints[(int)Joint.RightEar].localScale = stalk;
                    break;

                case NpcKind.Ribbonfin:
                case NpcKind.GlassMinnow:
                case NpcKind.Duskfin:
                case NpcKind.KelpbackRay:
                case NpcKind.SaltfanShrimp:
                case NpcKind.Saltclaw:
                case NpcKind.Siltmaw:
                case NpcKind.SiltbackTerrapin:
                    Stroke(AmbientGesture.Swim, moving && wet, bob);
                    float speed = moving ? 1 : .36f;
                    float wave = speed * bob;
                    delta.y += .038f * breath + .025f * wave;
                    swivel = 6 * wave;
                    curl = 19 * wave;
                    pitch += 3 * breath + 22 * feed - 12 * warn;
                    nod += 8 * feed;
                    float paddle = 31 * wave;
                    bool ray = kind == NpcKind.KelpbackRay;
                    if (kind == NpcKind.Saltclaw)
                    {
                        // Keep the outer feet on the seabed while the claws lift.
                        pitch *= .46f;
                        paddle *= .27f;
                        // Spread the claws, then close them across the warning arc.
                        Rotate(Joint.LeftArm, -37 * warn, 27 * warn - 41 * hit + paddle, 4 * tremor);
                        Rotate(Joint.RightArm, -32 * warn, -18 * warn + 33 * hit - paddle, -4 * tremor);
                        Rotate(Joint.LeftHand, 17 * hit, 24 * warn - 31 * hit);
                        Rotate(Joint.RightHand, 17 * hit, -24 * warn + 31 * hit);
                    }
                    else if (kind is NpcKind.Siltmaw or NpcKind.SiltbackTerrapin)
                    {
                        pitch *= .43f;
                        delta.y -= .045f * warn;
                        open += 16 * warn;
                        Rotate(Joint.LeftArm, 5 * wave, paddle - 28 * hit, -9 * wave);
                        Rotate(Joint.RightArm, -5 * wave, paddle + 28 * hit, 9 * wave);
                        Rotate(Joint.LeftHand, -15 * wave, -12 * warn);
                        Rotate(Joint.RightHand, 15 * wave, 12 * warn);
                    }
                    else
                    {
                        // The long fin tips must clear the bed and waterline
                        // even in the top or bottom cell of a two-deep channel.
                        float roll = 11 * bob;
                        Rotate(Joint.LeftArm, 0, 6 * wave, roll);
                        Rotate(Joint.RightArm, 0, -6 * wave, -roll);
                        float tip = (ray ? 8 : 11) * Mathf.Sin(phase - 1.2f);
                        Rotate(Joint.LeftHand, 0, 0, tip);
                        Rotate(Joint.RightHand, 0, 0, -tip);
                    }
                    Rotate(Joint.LeftLeg, 12 * wave, -paddle);
                    Rotate(Joint.RightLeg, -12 * wave, -paddle);
                    Rotate(Joint.Trim, 6 * breath + 7 * warn, 4 * wave);
                    if (ashore)
                    {
                        // Stop bobbing and paddling once the forefeet reach dry land.
                        delta.y = .012f;
                        pitch *= .13f;
                        if (kind == NpcKind.Saltclaw)
                            delta.y += .012f + .028f * warn + .048f * hit;
                        if (kind == NpcKind.Siltmaw)
                        {
                            // Raise the snout to clear the lower jaw on dry ground.
                            nod -= 6 * warn;
                            // The forefins push back horizontally on the bank.
                            Rotate(Joint.LeftArm, 0, 18 * stride - 28 * hit);
                            Rotate(Joint.RightArm, 0, 18 * stride + 28 * hit);
                            Rotate(Joint.LeftHand, 0, -12 * warn);
                            Rotate(Joint.RightHand, 0, 12 * warn);
                        }
                        if (kind == NpcKind.SiltbackTerrapin)
                        {
                            Rotate(Joint.LeftArm, 0, 18 * stride);
                            Rotate(Joint.RightArm, 0, 18 * stride);
                            Rotate(Joint.LeftHand);
                            Rotate(Joint.RightHand);
                        }
                        Rotate(Joint.LeftLeg, 0, -15 * stride);
                        Rotate(Joint.RightLeg, 0, -15 * stride);
                    }
                    break;

                case NpcKind.Windcrest:
                case NpcKind.Reedwing:
                case NpcKind.QuartzwingMoth:
                case NpcKind.Snowkite:
                case NpcKind.LanternSwift:
                case NpcKind.RiftSkimmer:
                    bool insect = kind is NpcKind.Reedwing or NpcKind.QuartzwingMoth;
                    float glide = kind == NpcKind.Snowkite ? .17f + .83f * Mathf.Pow(Mathf.Max(0, gaze), 2) : 1;
                    // Fold above the perch and stop banking as the feet settle.
                    // A diving skimmer fits a two-cell-high tunnel. It draws
                    // its tips in during the warning and downward stroke.
                    if (!insect && kind != NpcKind.RiftSkimmer)
                        glide *= Mathf.Lerp(.08f, 1, Mathf.SmoothStep(0, 1, .72f + .75f * Mathf.Sin(time * 2.35f)));
                    float flap = (1 - rest) * glide;
                    Stroke(insect ? AmbientGesture.Wing : AmbientGesture.Flap,
                        kind.Animal() && rest == 0 && flap >= .35f, bob);
                    if (kind == NpcKind.RiftSkimmer) flap *= .81f - .22f * warn - .11f * hit;
                    float stroke = (insect ? 48 : 29) * bob * flap + 18 * warn - 10 * hit + 10 * rest;
                    float lag = 23 * Mathf.Sin(phase - 1.21f) * flap;
                    delta.y += .091f * breath - .051f * bob * flap + .095f * warn - .18f * hit;
                    delta.y = Mathf.Lerp(delta.y, 0, rest);
                    pitch = (pitch + 23 * hit - 7 * warn) * (1 - rest);
                    nod -= pitch * .56f;
                    tilt = (bank + (insect ? 3 : 4) * Mathf.Sin(1.82f * time)) * (1 - rest);
                    curl = 4 * gaze;
                    Rotate(Joint.LeftArm, 0, 39 * rest, stroke);
                    Rotate(Joint.RightArm, 0, -39 * rest, -stroke);
                    Rotate(Joint.LeftHand, 0, 18 * rest, lag);
                    Rotate(Joint.RightHand, 0, -18 * rest, -lag);
                    Rotate(Joint.LeftLeg, insect ? 21 * rest : -6 * rest, 0, insect ? stroke - lag : 0);
                    Rotate(Joint.RightLeg, insect ? 21 * rest : -6 * rest, 0, insect ? -stroke + lag : 0);
                    Rotate(Joint.Trim, 14 * breath - 16 * warn);
                    break;

                default:
                    bool spring = kind == NpcKind.MossbackHare;
                    // The hare's belly clears the grass by just 37 mm in
                    // the bind pose. The tall ibex can crouch much farther.
                    // The remaining ground species already crouch in delta.
                    if (!moving && (spring || kind == NpcKind.IroncrestIbex))
                        delta.y -= (spring ? .008f : .028f) * rest;
                    bool lunge = kind is NpcKind.Shadehorn or NpcKind.RimeProwler;
                    bool crawl = kind is NpcKind.SlateRattler or NpcKind.Rootlurker;
                    float bounce = spring ? .128f * Mathf.Max(0, stride) : .016f * Mathf.Abs(stride);
                    delta.y += bounce - .065f * warn - .049f * fear - .014f * Mathf.Abs(stride);
                    pitch += (spring ? -9 : 3) * stride + (crawl ? -9 : 6) * warn + 14 * feed;
                    if (crawl)
                    {
                        // The low shell must clear the ground as the head rears up.
                        pitch = Mathf.Max(-3, pitch);
                        delta.y = Mathf.Max(-.037f, delta.y);
                    }
                    float dip = kind switch
                    {
                        NpcKind.Brambleback => 9,
                        NpcKind.Sunpelt => 36,
                        NpcKind.Frostpad => 29,
                        NpcKind.MossbackHare => 36,
                        _ => crawl ? 8 : 42
                    };
                    nod += (lunge ? 19 : -22) * warn + dip * feed + (spring ? -4 * stride : 0);
                    if (kind == NpcKind.Brambleback) nod += 7 * Mathf.Sin(time * 11) * feed;
                    if (kind == NpcKind.Rootlurker) swivel += 36 * warn - 52 * hit;
                    if (kind == NpcKind.SlateRattler) curl += 14 * tremor;
                    if (kind == NpcKind.Shadehorn) nod += 11 * hit;
                    tuck += (spring ? 26 : 7) * Mathf.Abs(stride) + 19 * warn;
                    float step = moving ? h * (crawl ? .064f : spring ? .122f : .099f) : 0;
                    float paw = kind == NpcKind.Shadehorn ? warn * .33f * (.5f + .5f * Mathf.Sin(12 * time)) : 0;
                    var displacement = (delta - Vector3.up * (bounce * .86f)) * h;
                    if (posingTravel) step *= strideWeight;
                    float pair = spring ? .31f : Mathf.PI;
                    Plant(Joint.LeftArm, Joint.LeftHand, Joint.LeftWrist, pitch, displacement, phase, step, hit * .59f + paw);
                    Plant(Joint.RightArm, Joint.RightHand, Joint.RightWrist, pitch, displacement, phase + pair, step, hit * .59f);
                    Plant(Joint.LeftLeg, Joint.LeftFoot, Joint.LeftAnkle, 0, displacement, phase + 3.4f, step, 0, true);
                    Plant(Joint.RightLeg, Joint.RightFoot, Joint.RightAnkle, 0, displacement, phase + 3.4f + pair, step, 0, true);
                    Rotate(Joint.Trim, -19 * warn + 6 * tremor);
                    break;
            }
            root.localPosition = delta * h;
            Rotate(Joint.Back, pitch, -swivel * .31f, tilt);
            Rotate(Joint.Head, nod, swivel, -tilt * .62f);
            Rotate(Joint.Jaw, open);
            Rotate(Joint.LeftEar, -tuck + 7 * Mathf.Sin(phase * .52f), 0, 7 * gaze);
            Rotate(Joint.RightEar, -tuck + 5 * breath, 0, -7 * gaze);
            Rotate(Joint.Tail, 6 * breath, curl);
            Rotate(Joint.Tip, 3 * breath, .7f * curl - 5 * Mathf.Cos(phase));
            Rotate(Joint.Brush, 3 * bob, .43f * curl - 7 * Mathf.Cos(phase - .79f));
        }
    }
}
