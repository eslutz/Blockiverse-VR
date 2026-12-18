using System;
using System.Collections.Generic;
using Blockiverse.WorldGen;

namespace Blockiverse.Npc
{
    // Serialized by the UI. Only the selected snapshot may be shared with a speaker.
    [Serializable]
    public sealed class NpcKnowledge
    {
        public const int Version = 1;
        public int version;
        public Fact[] facts;
        public Line[] lines;

        [Serializable]
        public sealed class Fact
        {
            public string id, scope, resident, truth, source, unlock, text;
        }

        [Serializable]
        public sealed class Line
        {
            public string id, resident, scene, unlock, fact, tone, text;
        }

        // Context comes from the current journal and world, never from dialogue input.
        public readonly struct Context
        {
            public readonly NpcKind Speaker;
            public readonly NpcProfile Profile;
            public readonly bool Night;
            public readonly PrecipitationKind Weather;
            public readonly string Previous;

            public Context(NpcKind speaker, NpcProfile profile, bool night = false,
                PrecipitationKind weather = PrecipitationKind.None, string previous = null)
            {
                Speaker = speaker;
                Profile = profile;
                Night = night;
                Weather = weather;
                Previous = previous;
            }

            public bool Allows(string gate)
            {
                if (Profile == null || (uint)Speaker >= NpcCatalog.SpeciesCount || !Speaker.Named() ||
                    !Profile.Knows(Speaker)) return false;
                var state = Profile.Feelings(Speaker);
                if (!state.met || state.givingSpace || state.Standing == Bond.Hostile) return false;
                var quest = ResidentProfile.For(Speaker).Quest;
                return gate switch
                {
                    "met" => true,
                    "history" => Previous == NpcCatalog.Get(Speaker).Id + ".history",
                    "active" => Profile.Started(quest) && !Profile.Done(quest),
                    "completed" => Profile.Done(quest),
                    "friendly" => state.Standing >= Bond.Friendly,
                    "partners" => Profile.Knows(NpcKind.Clara) && Profile.Knows(NpcKind.Della),
                    "rain" => Weather == PrecipitationKind.Rain,
                    "snow" => Weather == PrecipitationKind.Snow,
                    "night" => Night,
                    "grievance" => state.grievances > 0,
                    _ => false
                };
            }
        }

        public bool Knows(Context context, Fact fact)
        {
            if (version != Version || fact == null || !context.Allows(fact.unlock) ||
                fact.truth is not ("canon" or "perspective" or "rumor")) return false;
            return fact.scope switch
            {
                "common" => string.IsNullOrEmpty(fact.resident),
                "resident" or "discovery" => fact.resident == NpcCatalog.Get(context.Speaker).Id,
                _ => false
            };
        }

        // Copy a bounded set of values. Returning source objects would let callers edit canon.
        public IEnumerable<(string id, string truth, string text)> Snapshot(Context context)
        {
            if (facts == null) yield break;
            int left = 24;
            foreach (var fact in facts)
            {
                if (!Knows(context, fact)) continue;
                yield return (fact.id, fact.truth, fact.text);
                if (--left == 0) yield break;
            }
        }

        public IEnumerable<Line> Choices(Context context)
        {
            if (version != Version || lines == null || facts == null || !context.Allows("met")) yield break;
            string resident = NpcCatalog.Get(context.Speaker).Id;
            foreach (var line in lines)
            {
                if (line == null || line.resident != resident || !context.Allows(line.unlock)) continue;
                foreach (var fact in facts)
                {
                    if (fact == null || fact.id != line.fact) continue;
                    if (Knows(context, fact)) yield return line;
                    break;
                }
            }
        }

        public Line Resolve(Context context, string id)
        {
            foreach (var line in Choices(context))
                if (line.id == id) return line;
            return null;
        }
    }
}
