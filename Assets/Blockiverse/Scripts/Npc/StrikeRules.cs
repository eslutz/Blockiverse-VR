using Blockiverse.Survival;

namespace Blockiverse.Npc
{
    public enum StrikeRefusal { None, Retreating, TooFar, Recovering, NeedsStriker }

    public static class StrikeRules
    {
        public const int CooldownTicks = 12;
        public static StrikeRefusal Check(bool hostile, bool fleeing, NpcAction action, int light,
            int distanceSquared, bool coolingDown, ItemStack hand)
        {
            if (!hostile || fleeing || action == NpcAction.Retreat || light >= NpcCatalog.Repel)
                return StrikeRefusal.Retreating;
            if (distanceSquared > 6) return StrikeRefusal.TooFar;
            if (coolingDown) return StrikeRefusal.Recovering;
            return !hand.IsEmpty && FieldGear.Power(hand.ItemId) != 0 && hand.Durability > 0
                ? StrikeRefusal.None : StrikeRefusal.NeedsStriker;
        }
    }
}
