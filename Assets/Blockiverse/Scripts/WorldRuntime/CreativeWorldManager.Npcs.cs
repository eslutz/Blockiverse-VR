using System;
using System.Collections.Generic;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Gameplay
{
    public sealed partial class CreativeWorldManager
    {
        VoxelEmitterIndex emitters;
        // One index for mesh lighting, visual quest details and the server's light probes.
        public VoxelEmitterIndex Emitters => World == null ? null : emitters ??= new VoxelEmitterIndex(World, Registry);
        NpcNavigation npcLightRays;
        readonly List<BlockPosition> npcLightSources = new(48);

        // Unlike the crop sampler, encounters take the clock and weather into
        // account. No dependence on render distance, camera or the visible light cap.
        public int LightAt(BlockPosition feet)
        {
            if (World == null || !World.Bounds.Contains(feet)) return 15;
            float time = worldTimeClock != null ? worldTimeClock.NormalizedTime : 0.25f;
            long day = (worldTimeClock != null ? worldTimeClock.TotalElapsedTicks : 0) / WorldConstants.TicksPerDay;
            TryEvaluateEnvironment(feet.Y, out var weather);
            int ambient = EnvironmentLightComputer.GetAmbientLight(time, EnvironmentLightComputer.MoonPhaseIndexForDay(day),
                weather.CloudCoverage, weather.PrecipitationIntensity, weather.StormIntensity);
            // The weather curve can dip below the threshold at the edges of
            // daylight. Open sky always displaces a creature once day starts.
            if (WorldConstants.IsDay(time)) ambient = Math.Max(ambient, NpcCatalog.Repel);
            float sky = VoxelLightSampler.SampleSkyExposure(World, Registry, feet, skyLight: SkyLight);
            int max = (int)Math.Round(ambient * sky);
            if (max >= 15) return max;

            npcLightRays ??= new NpcNavigation(World, Registry);
            npcLightSources.Clear();
            Emitters.CollectInRange(Offset(feet, -14, -14, -14), Offset(feet, 14, 14, 14), npcLightSources);
            foreach (var p in npcLightSources)
            {
                int level = Registry.Get(World.GetBlock(p)).EmissiveLight - (int)Math.Ceiling(Math.Sqrt(Distance2(p, feet)));
                if (level > max && npcLightRays.Clear(p, feet, true)) max = level;
            }
            return max;
        }
    }
}
