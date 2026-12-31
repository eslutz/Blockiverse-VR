using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEditor;
using UnityEngine;

namespace Blockiverse.Editor
{
    // The player wiki, printed guide and searchable Journal share the same
    // inventory and simulation definitions. No editor asset mutation here.
    public static class FieldGuideExport
    {
        [Serializable] sealed class Registry
        {
            public Actor[] actors;
            public Craft[] recipes;
            public Item[] items;
            public Mine[] deposits;
            public Garden[] gardens;
            public int interval, legacyInterval, stages;
        }

        [Serializable] sealed class Actor
        {
            public string id, name, family, habitat, description;
            public int health, damage;
        }

        [Serializable] sealed class Item
        {
            public string id, name, kind, tool, block;
            public int tier, durability;
        }

        [Serializable] sealed class Stack
        {
            public string id;
            public int min, max;
            public float chance;
            public Stack(ItemId item, int min, int max, float chance)
            {
                id = item.Value;
                this.min = min;
                this.max = max;
                this.chance = chance;
            }
            public Stack(ItemStack x) : this(x.ItemId, x.Count, x.Count, 1) { }
        }

        [Serializable] sealed class Craft
        {
            public Stack output;
            public Stack[] ingredients, extras;
            public string station;
            public float seconds;
        }

        [Serializable] sealed class Mine
        {
            public string id, name, tool;
            public int tier, minY, maxY;
            public Stack[] drops;
        }

        [Serializable] sealed class Garden
        {
            public string kind, group, stock, product, anchor, alternate, tool;
            public int tier, depth, maxDepth, light, maxLight, height;
            public bool regrows;
        }

        static string Substrate(BlockId id) => id == BlockRegistry.Air ? "" : BlockRegistry.Default.Get(id).Name;

        static Mine Extract(BlockHarvestRule rule, Dictionary<BlockId, ResourceVeinTuning> veins)
        {
            var block = BlockRegistry.Default.Get(rule.BlockId);
            bool band = veins.TryGetValue(block.Id, out var vein);
            var drops = new List<Stack>();
            if (rule.Table != null)
            {
                for (int i = 0; i < rule.Table.EntryCount; ++i)
                {
                    var x = rule.Table.EntryAt(i);
                    drops.Add(new Stack(x.ItemId, x.Min, x.Max, x.Chance));
                }
            }
            else if (!rule.Drop.ItemId.IsNone) drops.Add(new Stack(rule.Drop));
            return new Mine
            {
                id = block.CanonicalId, name = block.Name,
                tool = rule.EffectiveTool.ToString(), tier = rule.HarvestTierMin,
                minY = band ? vein.MinY : -1, maxY = band ? Math.Min(vein.MaxY, WorldConstants.WorldMaxY - 3) : -1,
                drops = drops.ToArray()
            };
        }

        public static string Snapshot()
        {
            var veins = SurvivalResourceTuning.CreateDefault().ResourceVeins.ToDictionary(t => t.ResourceBlock);
            var actors = Enum.GetValues(typeof(NpcKind)).Cast<NpcKind>()
                .Select(NpcCatalog.Get).Select(a => new Actor
                {
                    id = a.Id, name = a.Name, family = a.Family.ToString(),
                    habitat = a.Habitat, description = a.Description, health = a.Health, damage = a.Damage
                }).ToArray();
            var data = new Registry
            {
                actors = actors,
                items = ItemRegistry.Default.All.Where(i => !i.Id.IsNone)
                    .OrderBy(i => i.CanonicalId, StringComparer.Ordinal)
                    .Select(i => new Item
                    {
                        id = i.CanonicalId, name = i.Name, kind = i.Kind.ToString(),
                        tool = i.ToolClass.ToString(), tier = i.ToolTier, durability = i.MaxDurability,
                        block = i.BlockId.HasValue ? BlockRegistry.Default.Get(i.BlockId.Value).CanonicalId : ""
                    }).ToArray(),
                recipes = CraftingRecipeBook.Default.All.Select(r => new Craft
                {
                    output = new Stack(r.Output), station = CraftingStationNames.DisplayName(r.RequiredStation),
                    ingredients = r.AggregatedIngredients.Select(x => new Stack(x)).ToArray(),
                    extras = r.Byproducts.Select(x => new Stack(x)).ToArray(),
                    seconds = r.TimeTicks / (float)SmeltingModel.TicksPerSecond
                }).ToArray(),
                deposits = BlockHarvestRuleSet.CreateDefault().All.Select(r => Extract(r, veins))
                    .OrderBy(d => d.id, StringComparer.Ordinal).ToArray(),
                gardens = GardenCatalog.All.Select(g => new Garden
                {
                    kind = g.Kind.ToString(), group = g.Group.ToString(),
                    stock = g.Stock.Value, product = g.Product.Value, anchor = Substrate(g.Anchor),
                    alternate = Substrate(g.Alternate), depth = g.MinDepth, maxDepth = g.MaxDepth,
                    light = g.MinLight, maxLight = g.MaxLight, height = g.Height, regrows = g.Regrows,
                    tool = g.Tool.ToString(), tier = g.Tier
                }).ToArray(),
                interval = FarmingService.GrowthIntervalTicks / WorldConstants.TicksPerSecond,
                legacyInterval = SimulationTime.DayTicks(WorldCalendar.Legacy) /
                    SimulationTime.GrowthPeriodsPerDay / WorldConstants.TicksPerSecond,
                stages = GardenCatalog.Mature
            };
            return JsonUtility.ToJson(data, true) + "\n";
        }

        [MenuItem("Blockiverse/Review/Field Guide registry")]
        public static void BootstrapAndExport()
        {
            BlockiverseProjectBootstrapper.Run();
            Export();
        }

        public static void Export()
        {
            const string folder = "TestResults/Unity/FieldGuide";
            Directory.CreateDirectory(folder);
            File.WriteAllText(folder + "/Registry.json", Snapshot());
        }
    }
}
