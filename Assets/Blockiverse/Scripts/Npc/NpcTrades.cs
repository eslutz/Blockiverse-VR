using Blockiverse.Survival;
using Blockiverse.WorldGen;
using I = Blockiverse.Survival.ItemId;
using K = Blockiverse.Npc.NpcKind;
using S = Blockiverse.WorldGen.SettlementFurnishings;

namespace Blockiverse.Npc
{
    // Staff implements are real inventory items, but cannot be found in a
    // player bag, a creative palette, drop table, public crate or trade offer.
    internal static class NpcTrades
    {
        static readonly I Tongs = new("glass_tongs"), Map = new("survey_map"),
            Journal = new("field_journal"), Pencil = new("graphite_pencil"),
            Frame = new("net_frame"), Needle = new("net_needle");

        public static readonly ItemRegistry Items = CreateRegistry();

        static ItemRegistry CreateRegistry()
        {
            var items = ItemRegistry.CreateDefault();
            void Add(I id, string name) => items.Register(new ItemDefinition(id, name, ItemKind.Resource, 1));
            Add(Tongs, "Glass Tongs");
            Add(Map, "Survey Map");
            Add(Journal, "Field Journal");
            Add(Pencil, "Graphite Pencil");
            Add(Frame, "Net Frame");
            Add(Needle, "Net Needle");
            return items;
        }

        public sealed class Trade
        {
            public readonly S.Post Post;
            public readonly I[] Kit;
            public readonly CraftingRecipe Product;

            public Trade(S.Post post, I product, params I[] kit)
            {
                Post = post;
                Kit = kit;
                if (!product.IsNone) Product = CraftingRecipeBook.Default.GetByOutput(product);
            }
        }

        // Each job has a designated work surface and reusable tools. Consumables
        // are calculated from the live recipe book, never from a shop's prices.
        static readonly Trade[] Jobs = CreateJobs();

        static Trade[] CreateJobs()
        {
            var jobs = new Trade[NpcCatalog.SpeciesCount];
            jobs[(int)K.Nell] = new(S.WickTable, I.Glowwick, I.LumenLamp);
            jobs[(int)K.Bram] = new(S.Workshop, I.None, I.FlintMallet);
            jobs[(int)K.Iri] = new(S.DrawingTable, I.RouteBoard, Map, Pencil, I.SparkFlare, I.LumenLamp);
            jobs[(int)K.Della] = new(S.Gardens, I.GardenCompost, Journal, Pencil, I.FlintSickle, I.ReedBasket);
            jobs[(int)K.Clara] = new(S.Furnace, I.ClearpaneGlass, Tongs);
            jobs[(int)K.Kate] = new(S.Checkpoint, I.None, I.BronzeStriker, I.BronzeGuard, I.FieldBandage, I.Glowwick);
            jobs[(int)K.Mara] = new(S.Kitchen, I.BerryCordial, I.PantryJar, I.WaterFlask);
            jobs[(int)K.Owen] = new(S.Hearth, I.Flatbread, I.LumenLamp, I.PantryJar);
            jobs[(int)K.Tess] = new(S.Landing, I.BrookRibbon, I.PondBasket, I.FlintSickle, I.ButtonLilyBud);
            jobs[(int)K.Ben] = new(S.DockTable, I.RouteBoard, I.FlintMallet, Map, I.StoutPole);
            jobs[(int)K.Caretaker] = new(S.Nursery, I.GardenKit, I.ReedwoodTiller, I.FlintSickle,
                I.MeadowSeed, I.FreshwaterBucket, I.ReedBasket);
            jobs[(int)K.Artisan] = new(S.Joinery, I.ToolRack, I.FlintMallet);
            jobs[(int)K.Salvager] = new(S.SortingTable, I.StoneRubble, I.LumenLamp, I.FlintPickaxe, I.ReedBasket);
            jobs[(int)K.Lamptender] = new(S.CampLamp, I.None, I.LumenLamp);
            jobs[(int)K.Porter] = new(S.Freight, I.None, I.StorageCrate);
            jobs[(int)K.Baker] = new(S.Oven, I.Flatbread, I.ReedBasket);
            jobs[(int)K.Pondkeeper] = new(S.Fishery, I.PondBasket, I.FlintSickle);
            jobs[(int)K.Netmender] = new(S.Nets, I.NetFloat, Frame, Needle);
            jobs[(int)K.Mason] = new(S.Quarry, I.CutstoneBlock, I.FlintMallet);
            jobs[(int)K.Archivist] = new(S.Archive, I.RouteBoard, Journal, Pencil, I.LumenLamp);
            return jobs;
        }

        public static Trade For(K kind) => Jobs[(int)kind];
    }
}
