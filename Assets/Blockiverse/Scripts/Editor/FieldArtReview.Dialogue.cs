using System;
using System.IO;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.Editor
{
    public sealed partial class FieldArtReview
    {
        [Serializable]
        sealed class ListeningRoom
        {
            public Reading[] takes = Array.Empty<Reading>();
        }

        [Serializable]
        sealed class Reading
        {
            public string key = "", text = "", kind = "", emotion = "";
        }

        // The review directory is outside Assets. Timing tracks are local test
        // inputs, never imported into a build or counted as final recordings.
        public static void Dialogue() => ReadTakes("Readings", false);
        public static void SpeechProof() => ReadTakes("SpeechProof", true);

        static void ReadTakes(string directory, bool synthesized)
        {
            string folder = Path.Combine(Folder, directory);
            var script = JsonUtility.FromJson<ListeningRoom>(File.ReadAllText(Path.Combine(folder, "takes.json")));
            using var booth = new FieldArtReview();
            booth.Format(912, 960, 1);
            foreach (var take in script.takes)
            {
                if (string.IsNullOrWhiteSpace(take.key) ||
                    !System.Text.RegularExpressions.Regex.IsMatch(take.key, @"\A[a-z_]+\z") ||
                    !Enum.TryParse(take.kind, out NpcKind kind) || !kind.Named())
                    throw new InvalidDataException("Unknown review take.");
                string track = Path.Combine(folder, take.key + ".pcm");
                using var input = new BinaryReader(File.OpenRead(track));
                if (input.BaseStream.Length is < 9600 or > 864000 || input.BaseStream.Length % 2 != 0)
                    throw new InvalidDataException("Expected 24 kHz mono PCM16.");
                int count = (int)input.BaseStream.Length / 2;
                float[] samples = new float[count];
                for (int i = 0; i < samples.Length; i++) samples[i] = input.ReadInt16() / 32768f;
                var motion = synthesized
                    ? new NpcSpeechMotion(samples, File.ReadAllText(Path.ChangeExtension(track, ".mouth")).TrimEnd())
                    : null;
                booth.ReadingTest(take, kind, samples, directory, motion);
            }
        }

        void ReadingTest(Reading take, NpcKind kind, float[] audio, string directory, NpcSpeechMotion motion)
        {
            const int fps = 30;
            const int samplesPerFrame = 24000 / fps;
            int last = (audio.Length + samplesPerFrame - 1) / samplesPerFrame + 9;
            Select(kind);
            rig.SetLight(1);
            float height = NpcCatalog.Get(kind).Height;
            var focus = Vector3.up * (height * (motion != null ? .895f : .813f));
            var mood = NpcMood.Calm;
            string gesture = "still";
            string recording = NpcWorldPresenter.RecordingPath(kind, take.text);
            if (motion != null)
            {
                mood = NpcWorldPresenter.VoiceMood(take.emotion);
                gesture = mood == NpcMood.Reflective ? "consider" : "smile";
            }
            else if (!NpcWorldPresenter.TryDirection(recording, ref mood, ref gesture))
                throw new InvalidDataException("Missing reading for " + take.key);
            bool closeUp = motion != null;
            motion ??= NpcSpeechMotion.Recording(recording, audio.Length, NpcSpeechMotion.Frequency);
            Directory.CreateDirectory(Path.Combine(Folder, directory, take.key));
            float envelope = 0;
            var window = new float[240];
            Vector3 listener = Vector3.up * (.925f * height) + Vector3.forward * 2;
            for (int i = 0; i < last; i++)
            {
                float t = i / (float)fps;
                int start = i * samplesPerFrame;
                NpcMouthPose pose;
                if (motion != null) pose = motion.At(start);
                else
                {
                    int valid = Mathf.Clamp(audio.Length - start, 0, window.Length);
                    Array.Clear(window, 0, window.Length);
                    if (valid > 0) Array.Copy(audio, start, window, 0, valid);
                    envelope = NpcWorldPresenter.FollowSpeech(envelope, NpcWorldPresenter.SpeechLevel(window), 1f / fps);
                    pose = new NpcMouthPose(envelope);
                }
                rig.Converse(kind, listener, t + 1.73f, t, mood, gesture, pose, 1f / fps);
                DrawPose(0, kind, -7, focus, (closeUp ? .297f : .475f) * height, 1);
                Save($"{directory}/{take.key}/take-{i:000}");
            }
            Debug.Log($"Reviewed {kind} · {mood} · {gesture} · {last} frames");
        }
    }
}
