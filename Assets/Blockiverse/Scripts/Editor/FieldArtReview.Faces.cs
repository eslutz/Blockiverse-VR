using System;
using System.IO;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Editor
{
    public sealed partial class FieldArtReview
    {
        // Align the eyes in authoring space. A taller resident or a taller
        // hairstyle must not appear to have a larger mouth in the comparison.
        public static void Faces()
        {
            using var booth = new FieldArtReview();
            booth.Format(756, 840, 1);
            foreach (var kind in Cast)
            {
                if (!kind.Named() && !kind.Worker()) continue;
                for (int style = 0; style < kind.AppearanceCount(); ++style)
                {
                    booth.Select(kind, style);
                    booth.FaceViews(kind, style);
                }
            }
        }

        // Record the previous version in a separate checkout first. Both columns
        // show the imported character, including its own authored speech controls.
        public static void MouthReference() => ReadSmiles(true);
        public static void MouthWidths() => ReadSmiles(false);

        static void ReadSmiles(bool reference)
        {
            string folder = Path.Combine(Folder, "MouthWidths");
            var room = JsonUtility.FromJson<ListeningRoom>(File.ReadAllText(Path.Combine(folder, "takes.json")));
            using var booth = new FieldArtReview();
            booth.Format(810, 600, reference ? 1 : 2);
            foreach (var take in room.takes)
            {
                if (!Enum.TryParse(take.kind, out NpcKind kind) || !kind.Named() ||
                    !System.Text.RegularExpressions.Regex.IsMatch(take.key, @"\A[a-z_]+\z"))
                    throw new InvalidDataException("Unknown portrait study.");
                booth.Select(kind);
                booth.CaptureWidths(take, kind, reference);
            }
        }

        void CaptureWidths(Reading take, NpcKind kind, bool reference)
        {
            Vector3 center = PortraitCenter(kind, out float unit);
            string path = NpcWorldPresenter.RecordingPath(kind, take.text);
            var clip = Resources.Load<AudioClip>(path);
            var track = clip == null ? null : NpcSpeechMotion.Recording(path, clip.samples, clip.frequency);
            if (track == null) throw new InvalidDataException("Missing recording or cues for " + take.key);
            string folder = Path.Combine("MouthWidths", take.key);
            Directory.CreateDirectory(Path.Combine(Folder, folder));
            const int frame = NpcSpeechMotion.Frequency / 30;
            const int hold = 12;
            int length = (track.SampleCount + frame - 1) / frame;
            var before = reference ? null : new Texture2D(810, 600, TextureFormat.RGB24, false);
            try
            {
                for (int i = 0; i < length + 2 * hold; i++)
                {
                    int time = i - hold;
                    rig.CloseMouth();
                    if (time >= 0 && time < length) rig.Articulate(track.At(time * frame));
                    float yaw = kind == NpcKind.Nell ? (take.key.EndsWith("_turn", StringComparison.Ordinal) ? 33 : 0)
                        : Mathf.SmoothStep(0, 33, Mathf.InverseLerp(length * .33f, length * .72f, time));
                    string original = Path.Combine(folder, $"before-{i:000}");
                    if (!reference)
                    {
                        if (!before.LoadImage(File.ReadAllBytes(Path.Combine(Folder, original + ".png"))) ||
                            before.width != target.width || before.height != target.height)
                            throw new InvalidDataException("Wrong reference resolution for " + take.key);
                        sheet.SetPixels32(0, 0, before.width, before.height, before.GetPixels32());
                    }
                    DrawPose(reference ? 0 : 1, kind, yaw, center, 32.4f * unit, 0);
                    Save(reference ? original : Path.Combine(folder, $"take-{i:000}"));
                }
            }
            finally
            {
                if (before) UnityEngine.Object.DestroyImmediate(before);
            }
            Debug.Log($"Reviewed {kind} · {length + 2 * hold} frames");
        }

        Vector3 PortraitCenter(NpcKind kind, out float unit)
        {
            var skin = rig.Skin;
            var bones = skin.bones;
            var bind = skin.sharedMesh.bindposes;
            Vector3 eye = -bind[(int)Joint.Eyes].GetColumn(3);
            Vector3 jaw = -bind[(int)Joint.Jaw].GetColumn(3);
            unit = (eye.y - jaw.y) / (kind == NpcKind.Clara ? 4.43f : 6.25f);
            rig.SetLight(1);
            rig.Pose(kind, NpcAction.Idle, 2, 0, false);
            foreach (var bone in bones)
            {
                bone.localScale = Vector3.one;
                bone.localRotation = Quaternion.identity;
            }

            // Orbit villagers around the head joint, not the front of the
            // face. The nape and the full brim then stay in frame in profile.
            if (kind.Worker()) eye.z = -bind[(int)Joint.Head].GetColumn(3).z;
            else eye.y -= .48f * unit;
            return eye;
        }

        static float HairSpan(NpcKind kind) => kind == NpcKind.Caretaker ? 45.5f : 41f;

        void FaceViews(NpcKind kind, int style)
        {
            string id = NpcCatalog.Get(kind).Id;
            Directory.CreateDirectory(Path.Combine(Folder, "Faces", id));
            var center = PortraitCenter(kind, out float unit);
            float span = (kind.Worker() ? HairSpan(kind) : 32.4f) * unit;
            void Take(string pose, float yaw = 0)
            {
                DrawPose(0, kind, yaw, center, span, 0);
                Save($"Faces/{id}/{style}-{pose}");
            }

            Take("front");
            Take("turn", 33);
            if (kind.Worker())
            {
                Take("side", -71);
                Take("back", 153);
                return;
            }
            if (style != 0) return;
            void Sound(string label, float open, float round, float wide, float press)
            {
                rig.CloseMouth();
                rig.Articulate(new NpcMouthPose(open, round, wide, press));
                Take(label);
            }
            Sound("closed", 0, 0, 0, 1);
            Sound("ee", .50f, 0, .93f, 0);
            Sound("oo", .58f, .97f, 0, 0);
            Sound("ah", .95f, 0, .12f, 0);
            rig.CloseMouth();
        }

        // The artisan exposes the entire hairline. The same six people wear a
        // gathered cap in the bakery and a straw hat in the caretaker role.
        static readonly NpcKind[] HairRoles = { NpcKind.Artisan, NpcKind.Baker, NpcKind.Caretaker };

        public static void HairCheck()
        {
            using var booth = new FieldArtReview();
            foreach (var kind in HairRoles)
            {
                string id = NpcCatalog.Get(kind).Id;
                for (int lod = 0; lod < 3; ++lod)
                {
                    booth.Format(420, 470, kind.AppearanceCount());
                    foreach (int yaw in new[] { 0, 46, -63, 101, 176 })
                    {
                        for (int style = 0; style < kind.AppearanceCount(); ++style)
                        {
                            booth.Select(kind, style, lod);
                            var center = booth.PortraitCenter(kind, out float unit);
                            booth.DrawPose(style, kind, yaw, center, HairSpan(kind) * unit, yaw == 101 ? 16 : 0);
                        }
                        booth.Save($"{id}-hair-{lod}-{yaw}");
                    }
                }
            }
        }

        public static void HairTurns()
        {
            using var booth = new FieldArtReview();
            booth.Format(540, 600, 1);
            foreach (var kind in HairRoles)
            {
                for (int style = 0; style < kind.AppearanceCount(); ++style)
                {
                    string path = Path.Combine("HairTurns", NpcCatalog.Get(kind).Id, style.ToString());
                    Directory.CreateDirectory(Path.Combine(Folder, path));
                    booth.Select(kind, style);
                    var center = booth.PortraitCenter(kind, out float unit);
                    for (int i = 0; i < 144; ++i)
                    {
                        float t = Mathf.InverseLerp(8, 136, i);
                        float yaw = 360 * t - 19 * Mathf.Sin(2 * Mathf.PI * t);
                        float elevation = 12 * Mathf.Pow(Mathf.Sin(Mathf.PI * t), 2);
                        booth.DrawPose(0, kind, yaw, center, HairSpan(kind) * unit, elevation);
                        booth.Save(Path.Combine(path, $"turn-{i:000}"));
                    }
                }
            }
        }
    }
}
