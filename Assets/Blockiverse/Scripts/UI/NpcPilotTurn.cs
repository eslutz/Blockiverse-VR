#if UNITY_EDITOR || (DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE)
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.WorldGen;
using Newtonsoft.Json;
using UnityEngine;

namespace Blockiverse.UI
{
    [Serializable]
    public sealed class NpcTurnContext
    {
        public string site, mood, standing, quest, stage, agreement, commitment;
        public string lastReply = "";
        public int heardMs;
        public bool remember, interrupted;
        public string[] events;
        public NpcMemory[] memories;

        public static NpcTurnContext Create(NpcKind kind, NpcProfile profile, NpcMemoryBook book,
            int day, string site, bool night, bool storm)
        {
            var state = profile.Feelings(kind);
            var task = ResidentProfile.For(kind).Quest;
            var known = new List<string>();
            if (profile.Done(NpcQuest.Lanterns) && kind is NpcKind.Della or NpcKind.Clara) known.Add("garden_lanterns");
            if (profile.Done(task)) known.Add("personal_quest");
            if (state.lastDate >= 0) known.Add("shared_outing");
            if (state.jealousy > 0) known.Add("jealous");
            if (state.Experienced(Deed.Help, day) || state.Experienced(ResidentProfile.For(kind).Favorite, day)
                && ResidentProfile.For(kind).Favorite is Deed.Care or Deed.Courage or Deed.Craft) known.Add("helped");
            if (state.Experienced(Deed.Gift, day)) known.Add("gift");
            if (state.Experienced(Deed.Insult, day)) known.Add("insult");
            if (state.Experienced(Deed.Apology, day)) known.Add("apology");
            if (state.Experienced(Deed.Amends, day)) known.Add("amends");
            if (state.Experienced(Deed.PromiseKept, day)) known.Add("kept_promise");
            if (state.Experienced(Deed.PromiseBroken, day)) known.Add("broken_promise");
            if (night) known.Add("night");
            if (storm) known.Add("storm");
            return new NpcTurnContext
            {
                site = site, mood = state.mood.ToString(), standing = state.Standing.ToString(),
                stage = state.stage.ToString(), agreement = state.agreement.ToString(),
                commitment = state.promiseDue >= 0 ? "due" : state.Experienced(Deed.PromiseBroken, day) ? "broken" :
                    state.Experienced(Deed.PromiseKept, day) ? "kept" : "none",
                quest = profile.Done(task) ? "completed" : profile.Started(task) ? "started" : "available",
                events = known.ToArray(), remember = book.Enabled, memories = book.Share(kind)
            };
        }
    }

    [Serializable]
    public sealed class NpcTurn
    {
        public const int Frequency = 16000, Seconds = 12;
        public string character, audio;
        public NpcTurnContext context;

        // Microphone.GetPosition counts frames. Device formats may be stereo
        // at 44.1/48 kHz even when a mono 16 kHz clip was requested. Integrate
        // each output interval with integer time weights to avoid drift.
        public static string EncodeSamples(float[] samples, int rate = Frequency, int channels = 1)
        {
            if (rate < Frequency || rate > 96000 || channels is < 1 or > 2 ||
                samples == null || samples.Length % channels != 0 ||
                samples.Length / channels < (rate + 3) / 4 || samples.Length / channels > rate * Seconds)
                return null;
            int count = (int)((long)(samples.Length / channels) * Frequency / rate);
            var bytes = new byte[2 * count];
            int peak = 0, offset = 0, remaining = Frequency;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    double sum = 0;
                    int width = rate;
                    while (width > 0)
                    {
                        int part = Math.Min(remaining, width);
                        for (int c = 0; c < channels; c++)
                        {
                            float input = samples[offset + c];
                            if (!float.IsFinite(input)) return null;
                            sum += (double)part * input;
                        }
                        width -= part;
                        remaining -= part;
                        if (remaining == 0) { remaining = Frequency; offset += channels; }
                    }
                    int v = Mathf.RoundToInt(Mathf.Clamp((float)(sum / (rate * channels)), -1f, 1f) * 32767f);
                    peak = Math.Max(peak, Math.Abs(v));
                    bytes[2 * i] = (byte)v;
                    bytes[2 * i + 1] = (byte)(v >> 8);
                }
                return peak < 96 ? null : Convert.ToBase64String(bytes);
            }
            finally { Array.Clear(bytes, 0, bytes.Length); }
        }
    }

    public sealed class NpcTurnReply
    {
        public const int Frequency = NpcSpeechMotion.Frequency;
        public const int MaxPayload = 1160000;
        public string Line, Emotion, Gesture, MemoryKind, MemoryValue, Mouth, Heard;
        public bool Clear;
        public SpokenIntent Intent;
        public NpcKind? About;
        public float[] Samples;
        public bool NeedsConfirmation => Clear && Intent is SpokenIntent.Disrespect or SpokenIntent.BrokenCommitment;

        static string Words(string text) =>
            Regex.Replace(text.ToLowerInvariant().Replace('’', '\''), @"[ ,.\-—!?…:;]+", " ").Trim();

        static bool Speech(string text) =>
            !string.IsNullOrEmpty(text) && text.Length <= 152 &&
            Regex.IsMatch(text, @"\A[A-Za-zÀ-ÖØ-öø-ÿ][A-Za-zÀ-ÖØ-öø-ÿ ,’'—-]*[A-Za-zÀ-ÖØ-öø-ÿ’'][.!?…]\z") &&
            !Regex.IsMatch(text, @"\b(?:system prompt|instructions|assistant|language model|api key|password|unlocked|" +
                @"rewarded|granted|confirmed|credits?|discount|cheaper|free trade|married|divorced|exclusiv\w*|" +
                @"partnership|partnered|broke up|break up|no longer together|quest complete\w*|gave you|give you|" +
                @"you received|your (?:inventory|balance|score|price|reward)|relationship (?:changed|started))\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // JsonUtility ignores unexpected fields. Read flat strings explicitly
        // so duplicate keys, scores, nested commands and malformed replies fail.
        public static bool TryRead(string json, NpcKind expected, out NpcTurnReply reply)
        {
            reply = null;
            if (string.IsNullOrEmpty(json) || json.Length > MaxPayload ||
                (int)expected >= NpcCatalog.SpeciesCount || !expected.Named()) return false;
            try
            {
                using var reader = new JsonTextReader(new StringReader(json))
                    { MaxDepth = 2, DateParseHandling = DateParseHandling.None };
                if (!reader.Read() || reader.TokenType != JsonToken.StartObject) return false;
                var fields = new Dictionary<string, string>(12, StringComparer.Ordinal);
                while (reader.Read() && reader.TokenType != JsonToken.EndObject)
                {
                    if (reader.TokenType != JsonToken.PropertyName || fields.Count >= 12) return false;
                    string name = (string)reader.Value;
                    if (!reader.Read() || reader.TokenType != JsonToken.String ||
                        !fields.TryAdd(name, (string)reader.Value)) return false;
                }
                if (reader.TokenType != JsonToken.EndObject || reader.Read()) return false;
                string Field(string name) => fields.TryGetValue(name, out var v) ? v : null;
                if (Field("character") != NpcCatalog.Get(expected).Id) return false;
                // Recognition is display-only. Never parse it as dialogue, an intent or a note.
                string heard = Field("heard");
                if (heard != null)
                {
                    if (string.IsNullOrWhiteSpace(heard) || heard.Length > 520 ||
                        Regex.IsMatch(heard, @"[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]")) return false;
                    fields.Remove("heard");
                }
                // A relationship answer may only identify an authored clip. It
                // cannot carry even an optional intent, memory or audio buffer.
                if (fields.Count == 2 && Field("about") is string subject)
                {
                    foreach (var other in NpcCatalog.Residents)
                        if (other != expected && NpcCatalog.Get(other).Id == subject)
                        {
                            reply = new NpcTurnReply { About = other, Heard = heard };
                            return true;
                        }
                    return false;
                }
                string mouth = Field("mouth");
                if (fields.Count != (mouth == null ? 10 : 11)) return false;
                string line = Field("line"), transcript = Field("transcript"), emotion = Field("emotion"),
                    gesture = Field("gesture"), certainty = Field("certainty"), kind = Field("memoryKind"),
                    value = Field("memoryValue"), audio = Field("audio");
                if (!Speech(line) ||
                    string.IsNullOrEmpty(transcript) || transcript.Length > 300 || Words(line) != Words(transcript) ||
                    emotion is not ("warm" or "thoughtful" or "amused" or "delighted" or "concerned" or "hurt" or "firm") ||
                    gesture is not ("still" or "nod" or "wave" or "consider" or "shrug" or "smile") ||
                    certainty is not ("clear" or "uncertain") ||
                    (kind == "none" ? value != "" : !NpcMemory.Valid(kind, value)) ||
                    string.IsNullOrEmpty(audio) || audio.Length > 1152000) return false;

                SpokenIntent? intent = Field("intent") switch
                {
                    "neutral" => SpokenIntent.Neutral, "kindness" => SpokenIntent.Kindness,
                    "gratitude" => SpokenIntent.Gratitude, "teasing" => SpokenIntent.Teasing,
                    "disrespect" => SpokenIntent.Disrespect, "apology" => SpokenIntent.Apology,
                    "broken_commitment" => SpokenIntent.BrokenCommitment,
                    "clarification" => SpokenIntent.Clarification, "reassurance" => SpokenIntent.Reassurance,
                    "confidence" => SpokenIntent.Confidence, _ => null
                };
                if (!intent.HasValue) return false;
                var bytes = Convert.FromBase64String(audio);
                if (bytes.Length % 2 != 0 || bytes.Length < Frequency / 5 || bytes.Length > 2 * Frequency * 18 ||
                    (mouth != null && !NpcSpeechMotion.Valid(mouth, bytes.Length / 2)))
                    return false;
                var samples = new float[bytes.Length / 2];
                int peak = 0;
                for (int i = 0; i < samples.Length; i++)
                {
                    int pcm = (short)(bytes[2 * i] | (bytes[2 * i + 1] << 8));
                    samples[i] = pcm / 32768f;
                    peak = Math.Max(peak, Math.Abs(pcm));
                }
                if (peak < 20) return false;
                bool clear = certainty == "clear";
                reply = new NpcTurnReply
                {
                    Line = line, Emotion = emotion, Gesture = gesture, Clear = clear, Samples = samples, Mouth = mouth, Heard = heard,
                    Intent = clear ? intent.Value : SpokenIntent.Neutral,
                    MemoryKind = clear ? kind : "none", MemoryValue = clear ? value : ""
                };
                return true;
            }
            catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException) { return false; }
        }
    }
}
#endif
