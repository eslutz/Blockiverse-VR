using Blockiverse.Voxel;

namespace Blockiverse.Survival
{
    // Side-effect-free predicates shared by the aim preview and host handlers.
    // The host always supplies its own inventory, target and neighbours.
    public static class BlockUseRules
    {
        public static bool CanStrip(HarvestToolKind tool, BlockId block) =>
            tool == HarvestToolKind.Axe && block == BlockRegistry.BranchwoodLog;

        public static bool CanTill(HarvestToolKind tool, BlockId block, bool water) =>
            tool == HarvestToolKind.Tiller && FarmingService.IsTillableBlock(block) && water;

        public static bool CanPlant(ItemId seed, BlockId soil, bool spaceAbove, out BlockId crop)
        {
            crop = default;
            return soil == BlockRegistry.TendedSoil && spaceAbove &&
                FarmingService.TryGetCropForSeed(seed, out crop);
        }

        public static bool CanFill(ItemId held, BlockId source, out ItemId filled)
        {
            filled = source == BlockRegistry.Freshwater ? ItemId.FreshwaterBucket
                : source == BlockRegistry.Brine ? ItemId.BrineBucket : ItemId.None;
            return held == ItemId.EmptyBucket && !filled.IsNone;
        }

        public static bool CanPour(ItemId held, bool emptyCell, out BlockId fluid)
        {
            fluid = held == ItemId.FreshwaterBucket ? BlockRegistry.Freshwater
                : held == ItemId.BrineBucket ? BlockRegistry.Brine : BlockRegistry.Air;
            return emptyCell && fluid != BlockRegistry.Air;
        }
    }
}
