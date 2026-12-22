using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    // Named windows of the day, so schedules read as words instead of fractions.
    // Times are the world clock's normalized phase.
    public enum NpcSlot : byte { Night, Dawn, Morning, Midday, Afternoon, Evening }

    public static class NpcSchedule
    {
        public const float DawnStart = WorldConstants.DayStartNormalizedTime, MorningStart = .09f,
            MiddayStart = .25f, AfternoonStart = .35f, EveningStart = .44f, NightStart = .62f;

        public static NpcSlot Slot(float t) => t switch
        {
            _ when t >= NightStart || t < DawnStart => NpcSlot.Night,
            < MorningStart => NpcSlot.Dawn,
            < MiddayStart => NpcSlot.Morning,
            < AfternoonStart => NpcSlot.Midday,
            < EveningStart => NpcSlot.Afternoon,
            _ => NpcSlot.Evening
        };

        public static bool Rest(float t) => Slot(t) == NpcSlot.Night;
        public static bool Gardens(float t) => t >= EveningStart && t < .61f;
        public static bool Lunch(float t) => t >= .30f && t < AfternoonStart;
    }

    // What a resident does once they reach the place their routine picked.
    // Where they go stays with the routine; the activity chooses how they
    // spend the time there, and with whom.
    public readonly struct NpcActivity
    {
        public readonly string Id, Duty;
        public readonly NpcSlot Slot;
        public readonly NpcAction Action;
        public readonly int Weight, Ticks;
        public readonly NpcPlace Place;
        public readonly bool Dry, Partner;
        readonly NpcKind[] who;

        public NpcActivity(string id, NpcSlot slot, NpcAction action, int weight, int ticks, NpcPlace place,
            bool dry, bool partner, params NpcKind[] who)
        {
            Id = id;
            Duty = "activity_" + id;
            Slot = slot;
            Action = action;
            Weight = weight;
            Ticks = ticks;
            Place = place;
            Dry = dry;
            Partner = partner;
            this.who = who;
        }

        public bool For(NpcKind kind) => who.Length == 0 ? kind.Named() || kind.Worker() : Array.IndexOf(who, kind) >= 0;
    }

    // A place query relative to where the resident already stands.
    public enum NpcPlace : byte { Here, FacingWater, BesideCompanion, OpenGround }

    public static class NpcActivities
    {
        const NpcKind Nell = NpcKind.Nell, Bram = NpcKind.Bram, Iri = NpcKind.Iri, Della = NpcKind.Della,
            Clara = NpcKind.Clara, Mara = NpcKind.Mara, Owen = NpcKind.Owen, Tess = NpcKind.Tess, Ben = NpcKind.Ben;

        // Ordered by slot. Weights compare only within a slot; a zero total means
        // the routine's own pose stands. Kate keeps her patrol and is never listed.
        public static readonly NpcActivity[] All =
        {
            new("stretch", NpcSlot.Dawn, NpcAction.Celebrate, 2, 24, NpcPlace.Here, false, false),
            new("sweep_step", NpcSlot.Morning, NpcAction.Sweep, 3, 80, NpcPlace.OpenGround, true, false,
                Della, Clara, Mara, Owen, NpcKind.Caretaker, NpcKind.Baker),
            new("study_map", NpcSlot.Morning, NpcAction.Read, 3, 80, NpcPlace.Here, false, false, Iri, NpcKind.Archivist),
            new("point_out", NpcSlot.Morning, NpcAction.Point, 1, 40, NpcPlace.Here, true, false, Nell, Iri, Ben),
            new("lunch", NpcSlot.Midday, NpcAction.Eat, 4, 100, NpcPlace.Here, false, false),
            new("lunch_talk", NpcSlot.Midday, NpcAction.Talk, 2, 60, NpcPlace.BesideCompanion, false, true),
            new("fish", NpcSlot.Afternoon, NpcAction.Fish, 5, 160, NpcPlace.FacingWater, true, false,
                Ben, Tess, NpcKind.Netmender, NpcKind.Pondkeeper),
            new("read", NpcSlot.Afternoon, NpcAction.Read, 3, 120, NpcPlace.Here, false, false,
                Iri, Mara, NpcKind.Archivist, NpcKind.Salvager),
            new("chat", NpcSlot.Afternoon, NpcAction.Talk, 1, 60, NpcPlace.BesideCompanion, false, true),
            new("music", NpcSlot.Evening, NpcAction.Play, 2, 120, NpcPlace.Here, true, false, Owen, Bram, Ben, NpcKind.Artisan),
            new("cheer", NpcSlot.Evening, NpcAction.Celebrate, 1, 40, NpcPlace.BesideCompanion, true, true),
            new("evening_talk", NpcSlot.Evening, NpcAction.Talk, 3, 80, NpcPlace.BesideCompanion, false, true),
        };

        // Pure and seed-stable: the same actor, day and slot always pick the same entry.
        public static int Choose(int seed, int day, int actor, NpcKind kind, NpcSlot slot, bool wet, Func<NpcActivity, bool> usable) =>
            Choose(seed, day, actor, kind, slot, wet, usable, static (test, act) => test(act));

        internal static int Choose<T>(int seed, int day, int actor, NpcKind kind, NpcSlot slot, bool wet,
            T state, Func<T, NpcActivity, bool> usable)
        {
            int total = 0;
            for (int i = 0; i < All.Length; i++)
                if (Eligible(All[i], kind, slot, wet) && usable(state, All[i])) total += All[i].Weight;
            if (total == 0) return -1;
            int roll = (int)(DeterministicHash.Hash(seed, day, actor, (int)slot, 8823) % (uint)total);
            for (int i = 0; i < All.Length; i++)
            {
                if (!Eligible(All[i], kind, slot, wet) || !usable(state, All[i])) continue;
                roll -= All[i].Weight;
                if (roll < 0) return i;
            }
            return -1;
        }

        static bool Eligible(NpcActivity a, NpcKind kind, NpcSlot slot, bool wet) =>
            a.Slot == slot && a.For(kind) && kind != NpcKind.Kate && !(a.Dry && wet);
    }

    public sealed partial class NpcSimulation
    {
        // Brief, never saved. A resident restored from a save picks its activity again.
        const int GreetRange2 = 16;

        // Try to spend the resident's time at their current spot on the day plan.
        // Returns true when an activity now owns this decision.
        bool Pastime(NpcActor a, BlockPosition spot)
        {
            if (a.pastimeUntil > now && a.pastime >= 0)
            {
                var current = NpcActivities.All[a.pastime];
                if (current.Partner && !CompanionNear(a, out _)) a.pastimeUntil = 0;
                else
                {
                    Hold(a, current);
                    return true;
                }
            }
            var slot = NpcSchedule.Slot(phase);
            if (slot == NpcSlot.Night || a.Feet != spot && Distance2(a.Feet, spot) > 2) return false;
            // One pick per slot keeps the choice stable across decisions.
            if (a.pastimeSlot == (byte)slot && a.pastimeDay == day) return false;
            a.pastimeSlot = (byte)slot;
            a.pastimeDay = day;
            int pick = NpcActivities.Choose(world.Seed, day, a.id, a.kind, slot, Wet, (host: this, actor: a),
                static (state, act) => state.host.Usable(state.actor, act));
            a.pastime = pick;
            if (pick < 0) return false;
            var chosen = NpcActivities.All[pick];
            a.pastimeUntil = now + chosen.Ticks;
            Hold(a, chosen);
            RecordDuty(a, chosen.Duty, a.Feet);
            return true;
        }

        void Hold(NpcActor a, NpcActivity act)
        {
            a.action = act.Action;
            switch (act.Place)
            {
                case NpcPlace.FacingWater when FindWater(a.Feet, out var water):
                    a.facing = (byte)Facing(a.Feet, water, a.facing);
                    break;
                case NpcPlace.BesideCompanion when CompanionNear(a, out var other):
                    a.facing = (byte)Facing(a.Feet, other.Feet, a.facing);
                    if (act.Action == NpcAction.Talk)
                    {
                        // Alternate speaker and listener on a shared clock, like delivery pairs.
                        bool speak = (now / 60 & 1) == 0;
                        a.action = speak == (a.id < other.id) ? NpcAction.Talk : NpcAction.Watch;
                    }
                    break;
            }
            a.nextMove = now + Period * 4;
        }

        bool Usable(NpcActor a, NpcActivity act) => act.Place switch
        {
            NpcPlace.FacingWater => FindWater(a.Feet, out _),
            NpcPlace.BesideCompanion => CompanionNear(a, out _),
            NpcPlace.OpenGround => nav.Walkable(a.Feet),
            _ => true
        };

        bool FindWater(BlockPosition feet, out BlockPosition water)
        {
            for (int r = 1; r <= 3; r++)
            for (int dx = -r; dx <= r; dx++)
            for (int dz = -r; dz <= r; dz++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                for (int dy = -1; dy <= 0; dy++)
                {
                    var p = Offset(feet, dx, dy, dz);
                    if (!world.Contains(p)) continue;
                    var b = world.GetBlock(p);
                    if (b != BlockRegistry.Freshwater && b != BlockRegistry.Brine) continue;
                    water = p;
                    return true;
                }
            }
            water = default;
            return false;
        }

        // Another person, not busy elsewhere, within easy talking distance and in clear view.
        bool CompanionNear(NpcActor a, out NpcActor companion)
        {
            companion = null;
            int best = 10;
            foreach (var other in actors)
            {
                if (other == a || !(other.kind.Named() || other.kind.Worker()) || other.kind == NpcKind.Kate ||
                    other.action is NpcAction.Walk or NpcAction.Sleep or NpcAction.Warn or NpcAction.Work) continue;
                int d = Distance2(a.Feet, other.Feet);
                if (d >= best || d == 0 || !nav.Clear(Offset(a.Feet, 0, 1, 0), Offset(other.Feet, 0, 1, 0))) continue;
                best = d;
                companion = other;
            }
            return companion != null;
        }

        // A short, cheap reaction to a player passing close by: look at them, and
        // wave once to a player this resident likes.
        bool Greet(NpcActor a)
        {
            if (a.action is NpcAction.Work or NpcAction.Sleep or NpcAction.Sit or NpcAction.Warn) return false;
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                if (Distance2(a.Feet, player.Feet) > GreetRange2 ||
                    !nav.Clear(Offset(a.Feet, 0, 1, 0), Offset(player.Feet, 0, 1, 0))) continue;
                a.facing = (byte)Facing(a.Feet, player.Feet, a.facing);
                if (a.kind.Named() && a.wavedDay != day && Likes(player.Key, a.kind))
                {
                    a.wavedDay = day;
                    a.action = NpcAction.Wave;
                    a.nextMove = now + 30;
                    RecordDuty(a, DutyReason.Greeting, player.Feet);
                    return true;
                }
                return false;
            }
            return false;
        }

        bool Likes(string key, NpcKind kind)
        {
            if (!profiles.TryGetValue(key ?? string.Empty, out var p)) return false;
            var state = p.Feelings(kind);
            return state.met && state.Standing >= Bond.Friendly;
        }

        // Turn toward fresh noise from a player working nearby, and watch.
        bool NoticeNoise(NpcActor a)
        {
            foreach (var pair in noise)
            {
                if (!noiseExpiry.TryGetValue(pair.Key, out long until) || until <= now ||
                    Distance2(a.Feet, pair.Value) > 144) continue;
                a.facing = (byte)Facing(a.Feet, pair.Value, a.facing);
                if (a.action is NpcAction.Idle or NpcAction.Watch or NpcAction.Rest) a.action = NpcAction.Watch;
                return true;
            }
            return false;
        }
    }
}
