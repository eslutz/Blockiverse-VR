using System.Collections.Generic;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;

namespace Blockiverse.Tests.EditMode
{
    // Check ingredient and equipment dependencies from a fresh seed. This proves a
    // source exists, not that any particular finite deposit has a guaranteed yield.
    static class SurvivalRecipePaths
    {
        public static string[] Blocked(VoxelWorld world, NpcSimulation simulation)
        {
            var blocks = new HashSet<BlockId>();
            var bounds = world.Bounds;
            for (int y = 0; y < bounds.Height; ++y)
            for (int z = 0; z < bounds.Depth; ++z)
            for (int x = 0; x < bounds.Width; ++x)
                blocks.Add(world.GetBlock(new BlockPosition(x, y, z)));

            // Do not assume the player can dismantle the village, obtain a gift,
            // trade with a resident or defeat a hostile to start the tool chain.
            var rules = BlockHarvestRuleSet.CreateDefault().All.Where(r =>
                blocks.Contains(r.BlockId) && !StationProximity.TryGetStationForBlock(r.BlockId, out _)).ToArray();
            var resources = simulation.Gardens.Where(g => g.wild).Select(g =>
                GardenCatalog.Get(g.kind)).Where(d => !d.Decoration).ToArray();
            var known = new HashSet<ItemId>();
            var ready = new HashSet<CraftingStation> { CraftingStation.None };
            var tiers = new Dictionary<HarvestToolKind, int>();
            bool Equipped(HarvestToolKind tool, int tier) =>
                tool == HarvestToolKind.Hand || tiers.TryGetValue(tool, out int best) && best >= tier;

            var remaining = CraftingRecipeBook.Default.All.ToList();
            int before;
            do
            {
                before = known.Count;
                foreach (var id in known)
                {
                    var item = ItemRegistry.Default.Get(id);
                    if (item.BlockId.HasValue && StationProximity.TryGetStationForBlock(item.BlockId.Value, out var station))
                        ready.Add(station);
                    if (!Equipped(item.ToolClass, item.ToolTier)) tiers[item.ToolClass] = item.ToolTier;
                }
                foreach (var rule in rules)
                {
                    if (rule.HarvestTierMin > 0 && !Equipped(rule.EffectiveTool, rule.HarvestTierMin)) continue;
                    if (rule.Table == null) known.Add(rule.Drop.ItemId);
                    else for (int i = 0; i < rule.Table.EntryCount; ++i)
                    {
                        var drop = rule.Table.EntryAt(i);
                        if (drop.Chance > 0 && drop.Max > 0) known.Add(drop.ItemId);
                    }
                }
                foreach (var bed in resources)
                {
                    if (!Equipped(bed.Tool, bed.Tier)) continue;
                    known.Add(bed.Product);
                    if (bed.Plant) known.Add(bed.Stock);
                }
                if (known.Contains(ItemId.EmptyBucket))
                {
                    if (blocks.Contains(BlockRegistry.Freshwater)) known.Add(ItemId.FreshwaterBucket);
                    if (blocks.Contains(BlockRegistry.Brine)) known.Add(ItemId.BrineBucket);
                }

                bool fuel = known.Any(SmeltingModel.IsFuel);
                for (int i = remaining.Count - 1; i >= 0; --i)
                {
                    var recipe = remaining[i];
                    if (!ready.Contains(recipe.RequiredStation) || recipe.TimeTicks > 0 && !fuel ||
                        !recipe.AggregatedIngredients.All(s => known.Contains(s.ItemId))) continue;
                    known.Add(recipe.Output.ItemId);
                    foreach (var extra in recipe.Byproducts) known.Add(extra.ItemId);
                    remaining.RemoveAt(i);
                }
            } while (known.Count > before);

            var blocked = remaining.Select(r => $"{r.Output.ItemId} at {r.RequiredStation} needs " +
                string.Join(", ", r.AggregatedIngredients.Select(i => i.ItemId).Where(id => !known.Contains(id))));
            return blocked.ToArray();
        }
    }
}
