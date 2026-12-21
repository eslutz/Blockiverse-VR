using System;
using Blockiverse.Survival;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        public readonly struct Barter
        {
            public readonly ItemId Cost, Goods;
            public readonly int Count, Quantity;
            public Barter(ItemId cost, int count, ItemId goods, int quantity)
            {
                Cost = cost; Count = count; Goods = goods; Quantity = quantity;
            }
            public string Label => Count + " × " + ItemRegistry.Default.Get(Cost).Name +
                " for " + Quantity + " × " + ItemRegistry.Default.Get(Goods).Name;
        }

        public static Barter Bundle(NpcKind resident, int price, bool upgraded = false)
        {
            int Tier(int wary, int usual, int close) => price < 0 ? wary : price > 0 ? close : usual;
            return resident switch
            {
                NpcKind.Nell => new(ItemId.ResinKnot, 1, ItemId.Glowwick, Tier(2, 3, 4)),
                NpcKind.Bram => new(ItemId.ClayLump, Tier(3, 2, 1), ItemId.FiredBrick, 1),
                NpcKind.Iri => new(ItemId.GlassShard, 1, ItemId.SparkFlare, Tier(1, 2, 3)),
                NpcKind.Della => new(ItemId.ReedFiber, Tier(3, 2, 1), ItemId.GrainBundle, 1),
                NpcKind.Clara => new(ItemId.GlassShard, Tier(3, 2, 1), ItemId.ClearpaneGlass, 1),
                NpcKind.Kate => new(ItemId.FiberCord, Tier(2, 1, 1), ItemId.FieldBandage, Tier(1, 1, 2)),
                NpcKind.Mara => new(ItemId.BerryCluster, Tier(4, 3, 2), upgraded ? ItemId.BerryCordial : ItemId.BerryMash, 1),
                NpcKind.Owen => new(ItemId.GrainBundle, Tier(3, 2, 1), ItemId.Flatbread, 2),
                NpcKind.Tess => new(ItemId.ReedFiber, Tier(3, 2, 1), ItemId.BrookRibbon, 1),
                NpcKind.Ben => new(ItemId.FiberCord, Tier(3, 2, 1), ItemId.NetFloat, 1),
                _ => throw new ArgumentOutOfRangeException(nameof(resident))
            };
        }

        public static string Offer(NpcKind kind, NpcProfile p = null) =>
            Bundle(kind, p?.Feelings(kind).Price ?? 0, p?.Done(NpcQuest.EmptyTable) == true).Label;

        public static Barter InnBundle(NpcKind kind, NpcProfile profile)
        {
            int price = profile.Feelings(kind).Price;
            return kind switch
            {
                NpcKind.Mara => new(ItemId.GrainBundle, price < 0 ? 3 : 2, ItemId.TrailRation, price > 0 ? 2 : 1),
                NpcKind.Owen => new(ItemId.BerryCluster, price < 0 ? 4 : price > 0 ? 2 : 3, ItemId.RawMorsel, 2),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
        }

        static NpcResult Trade(NpcKind kind, NpcProfile profile, Inventory bag, bool kitchen = false)
        {
            var offer = kitchen ? InnBundle(kind, profile)
                : Bundle(kind, profile.Feelings(kind).Price, profile.Done(NpcQuest.EmptyTable));
            var staged = bag.Copy();
            if (!staged.Remove(offer.Cost, offer.Count))
            {
                var hint = kitchen ? NpcLines.InnCost(kind) : NpcLines.TradeCost(kind);
                return NpcResult.No(hint + "\n" + offer.Label);
            }
            if (!staged.TryAddAll(new ItemStack(offer.Goods, offer.Quantity))) return NpcResult.No(NpcLines.PackFull(kind));
            bag.RestoreFrom(staged);
            return NpcResult.Yes(kitchen ? NpcLines.InnServed(kind) : NpcLines.Barter(kind), true);
        }

        NpcResult Social(NpcActor actor, NpcPlayer player, NpcProfile p, NpcRequest request)
        {
            var kind = actor.kind;
            var state = p.Feelings(kind);
            var spec = ResidentProfile.For(kind);
            NpcResult Once(Deed action, string line) => state.Apply(kind, action, day)
                ? NpcResult.Yes(line) : NpcResult.No(NpcLines.Enough(kind));
            NpcResult Give(ItemId item, Deed action, string line)
            {
                if (state.Experienced(action, day)) return NpcResult.No(NpcLines.AlreadyHelped(kind));
                if (player.Bag.CountOf(item) == 0) return NpcResult.No(NpcLines.MissingItem(kind));
                if (!state.Apply(kind, action, day)) return NpcResult.No(NpcLines.TalkFirst(kind));
                player.Bag.Remove(item, 1);
                return NpcResult.Yes(line, true);
            }
            switch (request)
            {
                case NpcRequest.GiveSpace:
                    if (!state.CanGiveSpace) return NpcResult.No(NpcLines.Enough(kind));
                    state.givingSpace = true;
                    return NpcResult.Yes(NpcLines.TakeSpace(kind));
                case NpcRequest.Gift:
                    return Give(spec.Gift, Deed.Gift, NpcLines.Gift(kind));
                case NpcRequest.Appreciate:
                    return Once(Deed.Kind, NpcLines.Appreciation(kind));
                case NpcRequest.Remember:
                    if (!state.met || !p.Started(spec.Quest)) return NpcResult.No(NpcLines.AskWork(kind));
                    return Once(Deed.Remember, NpcLines.Remember(kind));
                case NpcRequest.Insult:
                    return Once(Deed.Insult, NpcLines.Hurt(kind));
                case NpcRequest.Apologize:
                    return Once(Deed.Apology, NpcLines.Apology(kind));
                case NpcRequest.Clarify:
                    return Once(Deed.Clarify, NpcLines.AcceptClarification(kind));
                case NpcRequest.Amends:
                    return Give(ItemId.ReedFiber, Deed.Amends, NpcLines.Amends(kind));
                case NpcRequest.OfferHelp:
                    return Give(Supply(kind), Deed.Help, NpcLines.Help(kind));
                case NpcRequest.Promise:
                    if (state.promiseDue >= 0 || state.Experienced(Deed.PromiseKept, day) ||
                        state.Experienced(Deed.PromiseBroken, day)) return NpcResult.No(NpcLines.OnePromise(kind));
                    state.promiseDue = day + NpcRelationshipState.PromiseDays;
                    return NpcResult.Yes(NpcLines.Promise(kind));
                case NpcRequest.Deliver:
                    if (state.promiseDue < day) return NpcResult.No(NpcLines.NothingDue(kind));
                    var result = Give(Supply(kind), Deed.PromiseKept, NpcLines.KeptPromise(kind));
                    if (result.Accepted) state.promiseDue = -1;
                    return result;
                case NpcRequest.Confide:
                    if (state.Standing < Bond.Friendly) return NpcResult.No(NpcLines.TooSoon(kind));
                    if (state.Standing == Bond.Trusted && !state.favor)
                    {
                        if (!player.Bag.TryAddAll(new ItemStack(ItemId.TrailRation, 1)))
                            return NpcResult.No(NpcLines.PackFull(kind));
                        state.favor = true;
                        return NpcResult.Yes(NpcLines.Favor(kind), true);
                    }
                    // Sharing a confidence is the deed Ben values most.
                    state.Apply(kind, Deed.Confidence, day);
                    return NpcResult.Yes(Confidence(kind), true);
            }
            return Romance(actor, player, p, request);
        }

        public static ItemId Supply(NpcKind kind) => kind switch
        {
            NpcKind.Nell => ItemId.Glowwick, NpcKind.Bram => ItemId.FiredBrick, NpcKind.Iri => ItemId.WorkPlank,
            NpcKind.Della => ItemId.BerryCluster, NpcKind.Clara => ItemId.GlassShard, NpcKind.Kate => ItemId.TrailRation,
            NpcKind.Mara => ItemId.Flatbread, NpcKind.Owen => ItemId.GrainBundle, NpcKind.Tess => ItemId.ReedFiber,
            _ => ItemId.FiberCord
        };

        static string Confidence(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I keep a list of the people who come home by my lamps. Your name is on it.",
            NpcKind.Bram => "There’s a little box of things I can’t mend. Some days I just sit with it.",
            NpcKind.Iri => "I still get turned around. The trick is leaving a mark before you think you need one.",
            NpcKind.Della => "Clara makes a little glass bead for every calf we bring through winter.",
            NpcKind.Clara => "Della likes the little bubbles in my glass. I used to throw those pieces away.",
            NpcKind.Kate => "I count heads all the way home. Twice, if Iri is with us.",
            NpcKind.Mara => "The table by the door was mine once. Owen saved it for me every night.",
            NpcKind.Owen => "I keep a key to the first house I lost. It opens nothing, but it reminds me why I stay.",
            NpcKind.Tess => "I nearly lost the whole first planting. Now I keep two beds on different banks.",
            _ => "I learned to build a landing before I learned to swim. Tess still checks my knots."
        };
    }
}
