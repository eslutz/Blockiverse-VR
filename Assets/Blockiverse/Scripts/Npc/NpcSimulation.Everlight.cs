using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;

namespace Blockiverse.Npc
{
    // These values are persisted in a profile and packed into its private journal.
    public enum StoryAward : byte { None, Everlight, Issued, Mounted, Lumen, LumenClaimed }

    public sealed partial class NpcSimulation
    {
        public bool EverlightPerPlayer { get; private set; }
        // Only queried on a visit to Nell. Never infer that a shared item is lost
        // from a single player's bag, or from a frontier column being unloaded.
        public Func<bool> SharedEverlightExists { get; set; }

        // Dropping this record would orphan the lantern or let it be issued twice. The
        // consolation Lumen Lantern has no custody to track, so its owner can be evicted.
        static bool HoldsEverlight(NpcProfile profile) =>
            profile.award is StoryAward.Everlight or StoryAward.Issued or StoryAward.Mounted;

        NpcProfile Entitlement(string key)
        {
            if (EverlightPerPlayer) return ExistingProfile(key);
            foreach (var other in profiles.Values)
                if (HoldsEverlight(other))
                    return other;
            return null;
        }

        void ReserveStoryAward(NpcProfile profile)
        {
            // A guest's ephemeral key cannot hold a permanent world entitlement.
            if (!profile.FinishedStory || profile.award != StoryAward.None ||
                profile.key.StartsWith("guest-", StringComparison.Ordinal)) return;
            profile.award = EverlightPerPlayer || Entitlement(profile.key) == null
                ? StoryAward.Everlight : StoryAward.Lumen;
        }

        void CheckForLostEverlight(NpcProfile profile, Inventory bag)
        {
            if (profile.award is not (StoryAward.Issued or StoryAward.Mounted)) return;
            if (profile.award == StoryAward.Mounted &&
                (!world.Contains(profile.EverlightMount) ||
                 world.GetBlock(profile.EverlightMount) == BlockRegistry.EverlightLantern)) return;
            if (bag.CountOf(ItemId.EverlightLantern) != 0 ||
                (!EverlightPerPlayer && SharedEverlightExists?.Invoke() != false)) return;
            profile.award = StoryAward.Everlight;
            ProfileChanged?.Invoke(profile.key);
        }

        NpcResult ClaimStoryAward(NpcKind kind, NpcProfile p, Inventory bag)
        {
            if (kind != NpcKind.Nell || !p.FinishedStory || !p.AwardPending)
                return NpcResult.No(NpcLines.DoneAlready(kind), "No story reward is waiting.");
            bool unique = p.award == StoryAward.Everlight;
            var item = unique ? ItemId.EverlightLantern : ItemId.LumenLamp;
            if (!bag.TryAddAll(new ItemStack(item, 1))) return NpcResult.No(NpcLines.RewardSpace(kind));
            p.award = unique ? StoryAward.Issued : StoryAward.LumenClaimed;
            return NpcResult.Yes(NpcLines.Celebration(kind), true, detail: unique ?
                "Received the Everlight Lantern." : "The Everlight has a keeper. Received one Lumen Lantern.");
        }

        public bool CanMountEverlight(string key) => Entitlement(key)?.award == StoryAward.Issued;
        public bool CanRetrieveEverlight(string key, BlockPosition at) =>
            Entitlement(key) is { award: StoryAward.Mounted } owner && owner.EverlightMount.Equals(at);

        // Update custody only after the matching host block mutation commits.
        public void RecordEverlightMount(string key, BlockPosition at, bool installed)
        {
            var owner = Entitlement(key);
            if (owner == null) return;
            owner.lightX = at.X;
            owner.lightY = at.Y;
            owner.lightZ = at.Z;
            owner.award = installed ? StoryAward.Mounted : StoryAward.Issued;
            ProfileChanged?.Invoke(owner.key);
        }
    }
}
