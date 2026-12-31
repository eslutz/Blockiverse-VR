using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Shared optical inputs for camera clear, URP fog and the voxel lit pass.
    // A face's baked sky exposure gates the diffuse floor. The skybox, local
    // lights, closed rooms and the simulation's spawn/light ladder are unchanged.
    public readonly struct WorldMediumSample
    {
        public static readonly WorldMediumSample Daylight = new(
            LightingCycleEvaluator.Evaluate(.25f), 1f);

        public readonly Vector3 DiffuseFloor;
        public readonly float ScatteredLight;

        public WorldMediumSample(LightingCycleState cycle, float weatherFactor)
        {
            float day = Mathf.Clamp01(LightingCycleEvaluator.LinearLuminance(cycle.AmbientColor) /
                LightingCycleEvaluator.LinearLuminance(LightingCycleEvaluator.DayAmbientColor));
            float weather = Mathf.Clamp01(weatherFactor);
            // At the horizon both key lights are at zero. Hold the outdoor floor
            // through twilight, then ease it out as the sun takes over.
            float night = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, .95f, day));
            DiffuseFloor = new Vector3(.025f, .033f, .045f) * (night * Mathf.Lerp(.85f, 1f, weather));
            ScatteredLight = Mathf.Lerp(.14f, 1f, day * weather);
        }

        // Particles use unlit, premultiplied artwork. Apply the receiver's
        // exposure once to its authored tint, never to a previous frame's result.
        public Color32 ParticleTint(Color tint, float exposure, bool impact)
        {
            float incoming = Mathf.Clamp01(exposure) * ScatteredLight;
            return Lit(tint, impact ? .12f : .32f, incoming);
        }

        static Color32 Lit(Color tint, float unlit, float incoming)
        {
            float brightness = Mathf.Lerp(unlit, 1f, incoming);
            return new Color(tint.r * brightness, tint.g * brightness, tint.b * brightness, tint.a);
        }

        public Color32 SurfaceTint(FluidFamily family, float exposure, bool rain)
        {
            // A ring is a small tilted facet that reflects the open sky. Its
            // glint falls off more slowly at night than the diffuse water
            // around it, or both reach the same value and the ring disappears.
            // Cover still removes the reflection in proportion to the sky.
            var tint = Color.Lerp(BlockiverseWaterView.FogColorFor(family), Color.white, rain ? .47f : .55f);
            tint.a = rain ? .51f : .62f;
            return Lit(tint, .12f, Mathf.Clamp01(exposure) * Mathf.Pow(ScatteredLight, .6f));
        }

        public Color WaterColor(FluidFamily family)
        {
            Color color = BlockiverseWaterView.FogColorFor(family);
            return family == FluidFamily.Emberflow
                ? color : LightingCycleEvaluator.ScaleRadiance(color, ScatteredLight);
        }

        public Vector4 WaterParameters(FluidFamily family)
        {
            var linear = WaterColor(family).linear;
            return new Vector4(linear.r, linear.g, linear.b, BlockiverseWaterView.FogDensityFor(family));
        }
    }
}
