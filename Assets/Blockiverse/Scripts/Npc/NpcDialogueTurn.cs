using System;

namespace Blockiverse.Npc
{
    // A local, single-use permission to present a reply. There is no network
    // command for a proposal. The host must still validate any actual action.
    public sealed class NpcDialogueTurn
    {
        public const int Version = 1;
        public enum Gesture : byte { Still, Nod, Wave, Consider, Shrug, Smile }

        // A new visit receives a fresh identity. Its owner invalidates the turn on
        // departure, correction or cancellation, including while speech is buffered.
        public readonly struct Identity : IEquatable<Identity>
        {
            public readonly string App, Player;
            public readonly Guid Visit;
            public readonly int Actor;
            public readonly NpcKind Speaker;
            public readonly long Turn, Revision;

            public Identity(string app, string player, Guid visit, int actor, NpcKind speaker, long turn, long revision)
            {
                App = app;
                Player = player;
                Visit = visit;
                Actor = actor;
                Speaker = speaker;
                Turn = turn;
                Revision = revision;
            }

            public bool Equals(Identity other) => App == other.App && Player == other.Player &&
                Visit == other.Visit && Actor == other.Actor && Speaker == other.Speaker &&
                Turn == other.Turn && Revision == other.Revision;
        }

        public readonly struct Proposal
        {
            public readonly Identity Target;
            public readonly string LineId;
            public readonly Gesture Pose;
            public readonly SpokenIntent Intent;

            public Proposal(Identity target, string lineId, Gesture pose, SpokenIntent intent = SpokenIntent.Neutral)
            {
                Target = target;
                LineId = lineId;
                Pose = pose;
                Intent = intent;
            }
        }

        readonly Identity expected;
        bool finished;

        public NpcDialogueTurn(Identity expected)
        {
            this.expected = expected;
            finished = expected.Visit == Guid.Empty || expected.Actor <= 0 || expected.Turn <= 0 ||
                expected.Revision < 0 || string.IsNullOrWhiteSpace(expected.App) || string.IsNullOrWhiteSpace(expected.Player);
        }

        public void Cancel() => finished = true;
        public bool Finished => finished;

        public bool TryConsume(Identity current, Proposal proposal, bool eligible, bool clear, bool confirmed)
        {
            if (finished || !eligible || !expected.Equals(current) || !expected.Equals(proposal.Target) ||
                (uint)current.Speaker >= NpcCatalog.SpeciesCount || !current.Speaker.Named() ||
                (uint)proposal.Pose > (uint)Gesture.Smile || !Allows(proposal.Intent, clear, confirmed)) return false;
            finished = true;
            return true;
        }

        // Authored questions can only select existing, known lines. Even a valid
        // emotional response from a resident is never a standing change.
        public NpcKnowledge.Line Read(Identity current, Proposal proposal, NpcKnowledge book, NpcKnowledge.Context context)
        {
            if (context.Speaker != expected.Speaker || context.Profile == null ||
                (context.Profile.key ?? "local") != expected.Player || proposal.Intent != SpokenIntent.Neutral ||
                !TryConsume(current, proposal, true, true, false)) return null;
            return book?.Resolve(context, proposal.LineId);
        }

        public static bool Allows(SpokenIntent intent, bool clear, bool confirmed) => intent switch
        {
            SpokenIntent.Neutral => true,
            SpokenIntent.Disrespect or SpokenIntent.BrokenCommitment => clear && confirmed,
            SpokenIntent.Kindness or SpokenIntent.Gratitude or SpokenIntent.Teasing or SpokenIntent.Apology or
                SpokenIntent.Clarification or SpokenIntent.Reassurance or SpokenIntent.Confidence => clear,
            _ => false
        };
    }
}
