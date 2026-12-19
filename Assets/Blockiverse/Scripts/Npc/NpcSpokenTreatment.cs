using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    // These classifications are deliberately absent from NpcRequest. No RPC
    // accepts a voice event, free-form text, a mood, a score or a reward.
    public enum SpokenIntent : byte
    {
        Neutral, Kindness, Gratitude, Teasing, Disrespect, Apology, BrokenCommitment,
        Clarification, Reassurance, Confidence
    }

    public sealed partial class NpcSimulation
    {
        public bool CanSpeak(NpcPlayer player, int id, NpcKind kind)
        {
            if (!EligibleSolo(player) || !profiles.ContainsKey(player.Key) ||
                (int)kind >= NpcCatalog.SpeciesCount || !kind.Named()) return false;
            foreach (var actor in actors)
                if (actor.id == id && actor.kind == kind)
                    return Distance2(actor.InteractionCell, player.Feet) <= NpcCatalog.Reach * NpcCatalog.Reach &&
                        nav.Clear(Offset(player.Feet, 0, 1, 0), Offset(actor.InteractionCell, 0, 1, 0));
            return false;
        }

        public bool ApplySpokenTreatment(NpcPlayer player, int id, NpcKind kind, SpokenIntent intent,
            bool clear, bool confirmed)
        {
            if (intent == SpokenIntent.Neutral || !NpcDialogueTurn.Allows(intent, clear, confirmed) ||
                !CanSpeak(player, id, kind)) return false;
            var state = profiles[player.Key].Feelings(kind);
            state.AdvanceDay(kind, day);
            Deed action;
            switch (intent)
            {
                case SpokenIntent.Kindness: action = Deed.Kind; break;
                case SpokenIntent.Gratitude: action = Deed.Thanks; break;
                case SpokenIntent.Teasing: action = Deed.Tease; break;
                case SpokenIntent.Confidence: action = Deed.Confidence; break;
                case SpokenIntent.Apology: action = Deed.Apology; break;
                case SpokenIntent.Clarification: action = Deed.Clarify; break;
                case SpokenIntent.Reassurance: action = Deed.Reassure; break;
                case SpokenIntent.Disrespect when confirmed: action = Deed.Insult; break;
                case SpokenIntent.BrokenCommitment when confirmed && state.promiseDue >= day:
                    action = Deed.PromiseBroken;
                    break;
                default: return false;
            }
            if (!state.Apply(kind, action, day)) return false;
            if (action == Deed.PromiseBroken) state.promiseDue = -1;
            state.givingSpace = false;
            Reconsider(profiles[player.Key], kind);
            ProfileChanged?.Invoke(player.Key);
            return true;
        }
    }
}
