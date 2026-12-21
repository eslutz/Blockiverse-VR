using System;
using Blockiverse.Survival;
using Barter = Blockiverse.Npc.NpcSimulation.Barter;

namespace Blockiverse.Npc
{
    // What each resident barters and what they ask you to bring. State-free,
    // so the journal labels its buttons with the same numbers the host uses (#63).
    public static class NpcGoods
    {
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

        // The item a resident asks for when you help or deliver.
        public static ItemId Supply(NpcKind kind) => kind switch
        {
            NpcKind.Nell => ItemId.Glowwick, NpcKind.Bram => ItemId.FiredBrick, NpcKind.Iri => ItemId.WorkPlank,
            NpcKind.Della => ItemId.BerryCluster, NpcKind.Clara => ItemId.GlassShard, NpcKind.Kate => ItemId.TrailRation,
            NpcKind.Mara => ItemId.Flatbread, NpcKind.Owen => ItemId.GrainBundle, NpcKind.Tess => ItemId.ReedFiber,
            _ => ItemId.FiberCord
        };
    }
}
