using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    // Where a task leads and which of its path lights are lit. State-free, so
    // the journal and the waymarks can read them on any peer (#63).
    public static class NpcQuestMarkers
    {
        public static BlockPosition Marker(BlockPosition center, NpcQuest quest, int index) =>
            WorldSites.LightMarker(center, HasLightPath(quest) ? Destination(quest) : WorldSites.Shelter, index);

        public static string Destination(NpcQuest quest) => quest switch
        {
            NpcQuest.EmptyTable => WorldSites.LostPack,
            NpcQuest.Windows => WorldSites.Inn,
            NpcQuest.Waterline => WorldSites.Landing,
            NpcQuest.Passage => WorldSites.Dock,
            NpcQuest.Sundown => WorldSites.Shelter,
            NpcQuest.Lanterns or NpcQuest.Home => WorldSites.Village,
            NpcQuest.Forge or NpcQuest.Beneath or NpcQuest.Light or NpcQuest.Rescue => WorldSites.Kiln,
            _ => throw new ArgumentOutOfRangeException(nameof(quest))
        };

        public static bool HasLightPath(NpcQuest quest) =>
            quest == NpcQuest.Lanterns || quest == NpcQuest.Sundown || quest == NpcQuest.Rescue ||
            quest == NpcQuest.Windows || quest == NpcQuest.Passage;

        // Generated lamps and carried light never substitute for the three placed path lights.
        public static bool MarkerLit(VoxelWorld world, BlockPosition marker, int radius = 1,
            System.Collections.Generic.IReadOnlyList<GardenView> visibleBeds = null)
        {
            if (visibleBeds != null)
                for (int i = 0; i < visibleBeds.Count; i++)
                {
                    var bed = visibleBeds[i];
                    if (bed.Kind == GardenKind.WaterproofStakeLamp && StakeAt(GardenCatalog.Up(bed.Floor), marker, radius))
                        return true;
                }
            for (int x = -radius; x <= radius; x++)
            for (int z = -radius; z <= radius; z++)
            for (int y = -1; y <= 2; y++)
            {
                var at = Offset(marker, x, y, z);
                if (!world.Contains(at) || !world.HasBlockChange(at)) continue;
                var b = world.GetBlock(at);
                int state = world.GetBlockState(at);
                if (LightSources.IsFixture(b) && (state & LightSources.Generated) != 0) continue;
                if (b == BlockRegistry.Lantern && LanternFuel.IsEmpty(state)) continue;
                if (!LightSources.IsFixture(b) &&
                    b != BlockRegistry.Campfire && b != BlockRegistry.SparkFlare) continue;
                if (b == BlockRegistry.Glowwick && at.Y + 1 < world.Bounds.Height &&
                    FluidBlocks.IsFluid(world.GetBlock(Offset(at, 0, 1, 0)))) continue;
                return true;
            }
            return false;
        }

        internal static bool StakeAt(BlockPosition p, BlockPosition marker, int radius) =>
            Math.Abs(p.X - marker.X) <= radius && Math.Abs(p.Z - marker.Z) <= radius &&
            p.Y >= marker.Y - 1 && p.Y <= marker.Y + 2;
    }
}
