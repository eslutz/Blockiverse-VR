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

        // The renderer uses the same sky gate and signed lamp pool as a terrain
        // face. Keep the two separate so moving the sun cannot dim a nearby fire.
        // Called on Unity's main thread only. No per-probe list or material.
        public UnityEngine.Vector2 PresentationLight(BlockPosition cell)
        {
            if (World == null || Registry == null || !World.Contains(cell))
                return new UnityEngine.Vector2(1f, 0f);

            float sky = VoxelLightSampler.SampleSkyExposure(World, Registry, cell, skyLight: SkyLight);
            const int r = VoxelLightSampler.MaxEmitterReachDistance;
            npcLightSources.Clear();
            Emitters.CollectInRange(Offset(cell, -r, -r, -r), Offset(cell, r, r, r), npcLightSources);
            VoxelLightSampler.SampleEmitterReach(World, Registry, cell, default, npcLightSources, out float pool);
            return new UnityEngine.Vector2(sky, pool);
        }

        // The three weather inputs to ambient light depend on weather state alone.
        // Altitude changes rain to snow and temperature, not intensity. Never cache
        // the per-cell sky exposure, occlusion or local emitters across edits.
        float ambientTime = float.NaN;
        long ambientDay;
        WeatherState? ambientWeather;
        int ambientLevel;

        int AmbientForNpcs()
        {
            float time = worldTimeClock != null ? worldTimeClock.NormalizedTime : 0.25f;
            long day = worldTimeClock != null ? worldTimeClock.DayIndex : 0;
            var state = weatherService?.CurrentState;
            if (time == ambientTime && day == ambientDay && state == ambientWeather) return ambientLevel;

            TryEvaluateEnvironment(WorldConstants.SeaLevel, out var weather);
            int level = EnvironmentLightComputer.GetAmbientLight(time, EnvironmentLightComputer.MoonPhaseIndexForDay(day),
                weather.CloudCoverage, weather.PrecipitationIntensity, weather.StormIntensity);
            ambientTime = time;
            ambientDay = day;
            ambientWeather = state;
            // Open sky always displaces a creature once day starts.
            return ambientLevel = WorldConstants.IsDay(time) ? Math.Max(level, NpcCatalog.Repel) : level;
        }

        // Unlike the crop sampler, encounters take the clock and weather into
        // account. No dependence on render distance, camera or the visible light cap.
        public int LightAt(BlockPosition feet)
        {
            if (World == null || !World.Contains(feet)) return 15;
            int ambient = AmbientForNpcs();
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
