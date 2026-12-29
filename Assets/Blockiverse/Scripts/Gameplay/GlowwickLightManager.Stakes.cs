using System.Collections.Generic;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;

namespace Blockiverse.Gameplay
{
    public sealed partial class GlowwickLightManager
    {
        // Stake lamps occupy a garden, not an emissive voxel. Their replicated
        // positions enter the same selection buckets and shadow competition as
        // placed lamps. The mesh bake must also know about non-shadowed slots.
        readonly HashSet<BlockPosition> stakes = new();
        readonly HashSet<BlockPosition> nextStakes = new();
        readonly List<BlockPosition> staleStakes = new();
        uint stakeRevision;
        bool stakesCurrent;

        public void RefreshStakes(uint revision, IReadOnlyList<GardenView> gardens)
        {
            if (!bound || stakesCurrent && revision == stakeRevision) return;
            nextStakes.Clear();
            for (int i = 0; i < gardens.Count; i++)
            {
                var plot = gardens[i];
                if (plot.Kind != GardenKind.WaterproofStakeLamp || plot.Dormant) continue;
                nextStakes.Add(GardenCatalog.Up(plot.Floor));
            }

            staleStakes.Clear();
            foreach (var p in stakes)
                if (!nextStakes.Contains(p) || !CanShowStake(p)) staleStakes.Add(p);
            foreach (var p in staleStakes) RemoveLight(p);
            foreach (var p in nextStakes)
            {
                if (!CanShowStake(p) || !stakes.Add(p)) continue;
                SetStakeVisible(p, true);
                AddLight(p);
            }
            stakeRevision = revision;
            stakesCurrent = true;
        }

        bool CanShowStake(BlockPosition at)
        {
            var floor = GardenCatalog.Up(at, -1);
            return world.Contains(at) && OpenStakeCell(world.GetBlock(at)) &&
                world.Contains(floor) && blockRegistry.Get(world.GetBlock(floor)).IsSolid;
        }

        static bool OpenStakeCell(BlockId id) => id == BlockRegistry.Air ||
            id == BlockRegistry.Freshwater || id == BlockRegistry.Brine;

        void SetStakeVisible(BlockPosition at, bool visible)
        {
            if (modelRenderer != null) modelRenderer.SetStakeVisible(at, visible);
            if (modelRenderer == null || modelRenderer.EmitterIndex != emitterIndex)
                emitterIndex.SetVisualStake(at, visible);
        }

        internal void ClearStakes()
        {
            stakesCurrent = false;
            staleStakes.Clear();
            foreach (var p in stakes) staleStakes.Add(p);
            foreach (var p in staleStakes) RemoveLight(p);
            nextStakes.Clear();
        }
    }
}
