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
            npcLightSources.Clear();
            Emitters.CollectVisualSources(cell, cell, npcLightSources);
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

        // Natural light only. Artificial emitters must never turn one another off.
        public int LanternDaylight(BlockPosition cell)
        {
            if (World == null || !World.Contains(cell)) return 7;
            AmbientForNpcs();
            if (naturalLevel <= 6) return naturalLevel;
            float sky = VoxelLightSampler.SampleSkyExposure(World, Registry, cell, skyLight: SkyLight, simulation: true);
            int value = (int)Math.Round(naturalLevel * sky);
            for (int depth = 1; value > 6 && depth <= 6; depth++)
            {
                var p = Offset(cell, 0, depth, 0);
                if (!World.Contains(p) || !FluidBlocks.TryGetFamily(World.GetBlock(p), out var family) ||
                    !FluidBlocks.IsWater(family)) break;
                value -= 2;
            }
            return value;
        }
        int naturalLevel;
        int AmbientForNpcs()
        {
            float time = worldTimeClock != null ? worldTimeClock.NormalizedTime : 0.25f;
            long day = worldTimeClock != null ? worldTimeClock.DayIndex : 0;
            var state = weatherService?.CurrentState;
            if (time == ambientTime && day == ambientDay && state == ambientWeather) return ambientLevel;

            TryEvaluateEnvironment(WorldConstants.SeaLevel, out var weather);
            int level = EnvironmentLightComputer.GetAmbientLight(time, EnvironmentLightComputer.MoonPhaseIndexForDay(day),
                weather.CloudCoverage, weather.PrecipitationIntensity, weather.StormIntensity);
            naturalLevel = level;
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
            return WithLocalLight(feet, max);
        }

        int WithLocalLight(BlockPosition feet, int max, bool simulation = false)
        {
            if (max >= LightSources.GameplayMax) return LightSources.GameplayMax;

            npcLightRays ??= new NpcNavigation(World, Registry);
            npcLightSources.Clear();
            int r = LightSources.Everlight.Level - (simulation ? 0 : 1);
            Emitters.CollectInRange(Offset(feet, -r, -r, -r), Offset(feet, r, r, r), npcLightSources);
            foreach (var p in npcLightSources)
            {
                float distance = (float)Math.Sqrt(Distance2(p, feet));
                var id = World.GetBlock(p);
                int level = simulation ? LightSources.CropLight(id, distance) : LightSources.Gameplay(id, distance);
                if (level > max && (!simulation || World.SimSees(feet, p)) && npcLightRays.Clear(p, feet, true)) max = level;
            }
            return max;
        }
    }
}
