using System;
using System.Collections.Generic;
using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public enum AmbientGesture
    {
        None, Ponder, Query, Sigh, Cough, Sneeze, Laugh, Giggle, Greet, Snore, Hum, Grunt,
        Call, Wing, Swim, Flap, Huff, Breathe
    }

    // A clip and its envelope are one lease. Time follows the actual audio cursor,
    // including load latency, pitch, pauses and reduced-frequency pose updates.
    [Serializable]
    public sealed class NpcCall
    {
        public string key, envelope;
        public int samples;
        [NonSerialized] public string Path;
        public float Strength(int sample)
        {
            if (sample < 0 || sample >= samples) return 0;
            int i = sample / 480;
            return Mathf.Lerp(envelope[i] - 'A', envelope[i + 1] - 'A', sample % 480 / 480f) / 25;
        }
    }

    public sealed class NpcAmbientCalls
    {
        [Serializable] sealed class Bank { public NpcCall[] rows = null; }
        public const int AnimalTakes = 5, HumanTakes = 3;

        // Keep the resident auditions available for authoring. The held bank
        // cannot trigger in play. Dialogue, work audio and warnings are separate.
        public static bool Enabled(NpcKind kind) => kind.Animal();

        // The last two choices survive the refill. All animals sharing a
        // recording set share one deck, including birds' common wing strokes.
        public struct TakeDeck
        {
            int remaining, last, penultimate;

            public int Draw(int roll)
            {
                if (remaining == 0) remaining = (1 << AnimalTakes) - 1;
                int choices = remaining & ~(last | penultimate);
                int count = 0;
                for (int mask = choices; mask != 0; mask &= mask - 1) count++;
                int ordinal = roll % count;
                for (int i = 0; i < AnimalTakes; i++)
                {
                    int bit = 1 << i;
                    if ((choices & bit) == 0 || ordinal-- != 0) continue;
                    remaining &= ~bit;
                    penultimate = last;
                    last = bit;
                    return i;
                }
                throw new InvalidOperationException("Invalid animal take roll.");
            }
        }
        readonly Dictionary<string, NpcCall> index = new(StringComparer.Ordinal);
        readonly Dictionary<(NpcKind, AmbientGesture, int), NpcCall[]> sets = new();
        public int Count => index.Count;

        public NpcAmbientCalls()
        {
            var data = Resources.Load<TextAsset>("VillageCalls");
            if (!data) return;
            foreach (var call in JsonUtility.FromJson<Bank>(data.text).rows)
            {
                if (call.samples <= 0 || call.envelope.Length != (call.samples + 479) / 480 + 1)
                    throw new InvalidOperationException("Invalid ambient timing for " + call.key);
                call.Path = "VillageCalls/" + call.key;
                index.Add(call.key, call);
            }
        }

        public static int VoiceProfile(NpcKind kind, int variant) => kind switch
        {
            NpcKind.Bram => 2,
            NpcKind.Ben => 4,
            NpcKind.Owen => 0,
            NpcKind.Iri or NpcKind.Clara or NpcKind.Tess => 5,
            NpcKind.Della or NpcKind.Kate => 3,
            NpcKind.Nell or NpcKind.Mara => 1,
            _ => ((int)kind + variant) % 6
        };

        public static AmbientGesture AnimalGesture(NpcKind kind) => kind switch
        {
            NpcKind.Reedwing or NpcKind.QuartzwingMoth => AmbientGesture.Wing,
            NpcKind.Sailbill => AmbientGesture.Call,
            NpcKind.GloamSnail => AmbientGesture.Swim,
            _ => NpcCatalog.Get(kind).Family == NpcFamily.Water ? AmbientGesture.Swim : AmbientGesture.Call
        };

        public static bool HasFlap(NpcKind kind) =>
            kind is NpcKind.Sailbill or NpcKind.LanternSwift or NpcKind.Snowkite or NpcKind.Windcrest;

        public static bool FollowsMotion(AmbientGesture gesture) =>
            gesture is AmbientGesture.Swim or AmbientGesture.Wing or AmbientGesture.Flap;

        // No key formatting in the frame loop. Cache only the small timing metadata,
        // never PCM. The six-source soundscape owns the actual clip leases.
        public NpcCall Get(NpcKind kind, int variant, AmbientGesture gesture, int take)
        {
            bool animal = kind.Animal();
            int takes = animal ? AnimalTakes : HumanTakes;
            if (gesture == AmbientGesture.None || kind.Hostile() || take < 0 || take >= takes) return null;
            if (animal && gesture != AnimalGesture(kind) &&
                !(gesture == AmbientGesture.Breathe && kind.Motion() == NpcMotion.Walk && kind != NpcKind.GloamSnail) &&
                !(gesture == AmbientGesture.Huff && kind == NpcKind.SiltbackTerrapin) &&
                !(gesture == AmbientGesture.Flap && HasFlap(kind))) return null;
            if (!animal && (gesture < AmbientGesture.Ponder || gesture > AmbientGesture.Grunt)) return null;
            int profile = animal ? 0 : VoiceProfile(kind, variant);
            var id = (animal ? kind : NpcKind.Nell, gesture, profile);
            if (!sets.TryGetValue(id, out var calls))
            {
                calls = new NpcCall[takes];
                string name = gesture switch
                {
                    AmbientGesture.Breathe => "breath",
                    AmbientGesture.Huff => "terrapin_huff",
                    AmbientGesture.Flap => "flap",
                    _ => animal ? NpcCatalog.Get(kind).Id : gesture.ToString().ToLowerInvariant() + "_" + profile
                };
                for (int i = 0; i < takes; i++) index.TryGetValue(name + "_" + i, out calls[i]);
                sets.Add(id, calls);
            }
            return calls[take];
        }

        public static AmbientGesture Select(NpcKind kind, NpcAction action, bool greet, int choice, bool ashore = false)
        {
            if (kind.Hostile()) return AmbientGesture.None;
            if (kind.Animal())
            {
                if (kind == NpcKind.SiltbackTerrapin && ashore &&
                    action is NpcAction.Rest or NpcAction.Idle or NpcAction.Walk or NpcAction.Watch)
                    return AmbientGesture.Huff;
                // Stroke sounds are emitted by the actual pose, never the idle timer.
                if (FollowsMotion(AnimalGesture(kind))) return AmbientGesture.None;
                if (action == NpcAction.Rest)
                    return kind.Motion() == NpcMotion.Walk ? AmbientGesture.Breathe : AmbientGesture.None;
                return action is NpcAction.Idle or NpcAction.Walk or NpcAction.Graze or NpcAction.Dig or
                    NpcAction.Guide or NpcAction.Follow or NpcAction.Watch or NpcAction.Play
                    ? AnimalGesture(kind) : AmbientGesture.None;
            }
            if (action is NpcAction.Sleep) return AmbientGesture.Snore;
            if (action is NpcAction.Work or NpcAction.Sweep or NpcAction.Fish)
                return choice % 3 == 0 ? AmbientGesture.Hum : AmbientGesture.Grunt;
            if (action is NpcAction.Celebrate or NpcAction.Play)
                return choice % 2 == 0 ? AmbientGesture.Laugh : AmbientGesture.Giggle;
            if (action is not (NpcAction.Idle or NpcAction.Watch or NpcAction.Sit or NpcAction.Read or
                NpcAction.Rest or NpcAction.Wave or NpcAction.Walk)) return AmbientGesture.None;
            if (greet && action is not (NpcAction.Read or NpcAction.Rest)) return AmbientGesture.Greet;
            if (action == NpcAction.Read) return AmbientGesture.Ponder;
            return (choice % 16) switch
            {
                0 => AmbientGesture.Cough,
                1 => AmbientGesture.Sneeze,
                2 => AmbientGesture.Giggle,
                3 => AmbientGesture.Laugh,
                4 or 5 => AmbientGesture.Query,
                6 or 7 => AmbientGesture.Sigh,
                8 or 9 or 10 => AmbientGesture.Hum,
                _ => AmbientGesture.Ponder
            };
        }
    }
}
