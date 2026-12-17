using System;
using System.IO;
using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.Editor
{
    public sealed partial class FieldArtReview
    {
        // Export local transforms, including the exact offsets of each style.
        // Both WebGL and GLB can then replay these in-place game poses without
        // reimplementing the animation solver or sampling the simulation.
        void WritePoses(NpcKind kind)
        {
            const int fps = 30;
            var gestures = kind switch
            {
                NpcKind.Kate => new[] { NpcAction.Talk, NpcAction.Guard, NpcAction.Celebrate },
                _ when kind.Named() => new[] { NpcAction.Talk, NpcAction.Work, NpcAction.Celebrate },
                _ when kind.Worker() => new[] { NpcAction.Work, NpcAction.Warn, NpcAction.Rest },
                _ when kind.Hostile() => new[] { Signature(kind), NpcAction.Strike, NpcAction.Recoil, NpcAction.Retreat },
                _ => new[] { Signature(kind), NpcAction.Watch, NpcAction.Rest }
            };
            string folder = Path.Combine(Folder, "Poses");
            Directory.CreateDirectory(folder);
            string id = NpcCatalog.Get(kind).Id;
            for (int style = 0; style < kind.AppearanceCount(); style++)
            {
                Select(kind, style);
                var bones = rig.Skin.bones;
                using var writer = new BinaryWriter(File.Create(Path.Combine(folder, $"{id}_{style}.bvpose")));
                writer.Write(new byte[] { (byte)'B', (byte)'V', (byte)'P', (byte)'1' });
                writer.Write((byte)bones.Length);
                writer.Write((byte)fps);
                writer.Write((byte)(2 + gestures.Length));
                Record(NpcAction.Idle);
                Record(NpcAction.Walk);
                foreach (var action in gestures) Record(action);

                void Record(NpcAction action)
                {
                    int count = action switch
                    {
                        NpcAction.Idle => 131,
                        NpcAction.Celebrate => 30,
                        NpcAction.Strike => 18,
                        NpcAction.Recoil or NpcAction.Warn or NpcAction.Telegraph => 54,
                        _ => 90
                    };
                    writer.Write(action.ToString());
                    writer.Write((ushort)(count + 1));
                    for (int i = 0; i <= count; i++)
                    {
                        float t = i / (float)fps;
                        float age = action is NpcAction.Strike or NpcAction.Celebrate ? t :
                            Mathf.Min(i, count - i) / (float)fps;
                        rig.Pose(kind, action, t + 1.2f, age, action is NpcAction.Walk or NpcAction.Retreat);
                        foreach (var bone in bones)
                        {
                            Store(bone.localPosition);
                            Quaternion q = bone.localRotation;
                            writer.Write(q.x);
                            writer.Write(q.y);
                            writer.Write(q.z);
                            writer.Write(q.w);
                            Store(bone.localScale);
                        }
                    }
                }

                void Store(Vector3 v)
                {
                    writer.Write(v.x);
                    writer.Write(v.y);
                    writer.Write(v.z);
                }
            }
        }

        public static void ClaraMotion()
        {
            using var booth = new FieldArtReview();
            booth.Spin(NpcKind.Clara);
        }

        public static void Motion()
        {
            using var booth = new FieldArtReview();
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-fieldModels");
            string[] only = index >= 0 ? args[index + 1].Split(',') : null;
            foreach (var kind in Cast)
                if (only == null || Array.IndexOf(only, NpcCatalog.Get(kind).Id) >= 0)
                    booth.Spin(kind);
        }

        // Use a single scale across each moving shot. Sampling without
        // rendering first keeps tails in frame without a pulsing zoom.
        void Film(NpcKind kind, string path, int count, Action<int> pose)
        {
            if (kind.Animal() || kind.Hostile())
            {
                measuring = true;
                for (int i = 0; i < count; i++) pose(i);
                measuring = false;
            }
            for (int i = 0; i < count; i++)
            {
                pose(i);
                Save($"{path}-{i:000}");
            }
            sequenceSpan = 0;
        }

        void Spin(NpcKind kind)
        {
            bool human = kind.Named() || kind.Worker(), cat = kind == NpcKind.Veilpaw;
            string id = NpcCatalog.Get(kind).Id;
            Directory.CreateDirectory(Path.Combine(Folder, id));
            Select(kind);
            Format(human ? 832 : 1280, human ? 1080 : 800, 1);
            Vector3 target = Vector3.up * (.5f * NpcCatalog.Get(kind).Height);
            if (cat) target.z -= .094f;
            const int fps = 30, frames = 8 * fps;
            Film(kind, id + "/spin", frames, i =>
            {
                float t = i / (float)fps;
                Frame(0, kind, t * 45, target, Span(kind), t + 1.2f, elevation: 6);
            });
            // A short second shot keeps a fixed camera on the identifying movement.
            if (human) target = Vector3.up * (.756f * NpcCatalog.Get(kind).Height);
            else if (cat) target.z = .186f;
            const int modeFrames = 4 * fps;
            Film(kind, id + "/detail", modeFrames, i =>
            {
                float t = i / (float)fps;
                var pose = Signature(kind);
                float ramp = Mathf.Clamp(Mathf.Min(t - .55f, 3.45f - t), 0, .72f);
                float yaw = human ? Mathf.Lerp(-30, 33, i / (float)modeFrames) : cat ? 28 : -59;
                bool walking = false;
                float level = kind.Hostile() ? .43f : 1;
                if (kind.Hostile() && !cat)
                {
                    if (t >= 2.7f)
                    {
                        level = .43f + .57f * Mathf.Clamp01((t - 2.7f) * 4);
                        walking = t >= 3.1f;
                        pose = walking ? NpcAction.Retreat : NpcAction.Recoil;
                        ramp = t - (walking ? 3.1f : 2.7f);
                    }
                    else if (t >= 1.83f)
                    {
                        pose = t < 2.23f ? NpcAction.Strike : NpcAction.Recover;
                        ramp = t - (t < 2.23f ? 1.83f : 2.23f);
                    }
                }
                else if (human && kind != NpcKind.Clara)
                {
                    pose = t < 2.2f ? (kind == NpcKind.Kate ? NpcAction.Guard : NpcAction.Work) :
                        kind.Worker() ? NpcAction.Warn : NpcAction.Talk;
                    ramp = t < 2.2f ? Mathf.Min(t, 2.2f - t) : Mathf.Min(t - 2.2f, 4 - t);
                }
                float span = human ? Span(kind) * .522f : cat ? 1.13f : Span(kind) * (kind.Hostile() ? 1.12f : 1);
                Frame(0, kind, yaw, target, span, t + 1.2f, pose, ramp, walking, level, kind.Hostile() ? 9 : 3);
            });
        }
    }
}
