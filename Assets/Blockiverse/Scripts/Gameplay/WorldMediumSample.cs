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
        readonly float scatteredLight;

        public WorldMediumSample(LightingCycleState cycle, float weatherFactor)
        {
            float day = Mathf.Clamp01(LightingCycleEvaluator.LinearLuminance(cycle.AmbientColor) /
                LightingCycleEvaluator.LinearLuminance(LightingCycleEvaluator.DayAmbientColor));
            float weather = Mathf.Clamp01(weatherFactor);
            // At the horizon both key lights are at zero. Hold the outdoor floor
            // through twilight, then ease it out as the sun takes over.
            float night = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, .95f, day));
            DiffuseFloor = new Vector3(.029f, .038f, .052f) * (night * Mathf.Lerp(.85f, 1f, weather));
            scatteredLight = Mathf.Lerp(.14f, 1f, day * weather);
        }

        public Color WaterColor(FluidFamily family)
        {
            Color color = BlockiverseWaterView.FogColorFor(family);
            return family == FluidFamily.Emberflow
                ? color : LightingCycleEvaluator.ScaleRadiance(color, scatteredLight);
        }

        public Vector4 WaterParameters(FluidFamily family)
        {
            var linear = WaterColor(family).linear;
            return new Vector4(linear.r, linear.g, linear.b, BlockiverseWaterView.FogDensityFor(family));
        }
    }
}
