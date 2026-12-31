using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Blockiverse.Networking;

namespace Blockiverse.Gameplay
{
    public static class BlockiverseLightingRuntime
    {
        public const string SunObjectName = "Blockiverse Sun";

        // URP treats a light without additional data as low quality even when the
        // pipeline requests a wider filter. Configure both Boot and runtime suns.
        public static void ApplySunShadowSettings(Light sun)
        {
            var settings = sun.GetUniversalAdditionalLightData();
            settings.usePipelineSettings = true;
            settings.softShadowQuality = SoftShadowQuality.UsePipelineSettings;
        }

        public static BlockiverseLightingCycleController EnsureSceneLighting(
            CreativeWorldManager environment = null, BlockiverseLightingCycleController existing = null)
        {
            Scene scene = environment != null ? environment.gameObject.scene : SceneManager.GetActiveScene();
            GameObject sunObject = existing != null && existing.gameObject.scene == scene
                ? existing.gameObject : FindSun(scene);
            if (sunObject == null)
            {
                sunObject = new GameObject(SunObjectName);
                if (scene.IsValid() && scene != sunObject.scene)
                    SceneManager.MoveGameObjectToScene(sunObject, scene);
            }

            sunObject.name = SunObjectName;

            Light sun = sunObject.GetComponent<Light>();
            if (sun == null)
                sun = sunObject.AddComponent<Light>();
            ApplySunShadowSettings(sun);

            WorldTimeClock clock = environment != null ? environment.GetComponent<WorldTimeClock>() : null;
            if (clock == null)
                clock = sunObject.GetComponent<WorldTimeClock>();
            if (clock == null)
                clock = sunObject.AddComponent<WorldTimeClock>();

            BlockiverseLightingCycleController controller = sunObject.GetComponent<BlockiverseLightingCycleController>();
            if (controller == null)
                controller = sunObject.AddComponent<BlockiverseLightingCycleController>();

            controller.Configure(clock, sun, environment);
            return controller;
        }

        // Boot supplies the sun directly, also during Awake before the scene finishes loading.
        // Runtime-created worlds can have identically named suns in other additive scenes.
        static GameObject FindSun(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
                return null;
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == SunObjectName)
                    return root;
            return null;
        }
    }
}
