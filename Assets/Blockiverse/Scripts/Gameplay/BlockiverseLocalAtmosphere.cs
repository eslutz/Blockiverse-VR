using Blockiverse.Survival;
using Blockiverse.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Gameplay
{
    public enum ThermalEffect { None, WarmDust, ColdBreath }

    /// <summary>
    /// Sparse, world-space particles for nearby fires and ambient temperature.
    /// No camera motion, screen overlay, extra lights or per-particle objects.
    /// An emitter stays dormant between bursts. All sources are owned by the
    /// weather presenter and share the game's URP particle material.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlockiverseLocalAtmosphere : MonoBehaviour
    {
        public const float WarmDustTemperatureC = 30f;

        // Presentation only. Never advance the simulation RNG for cosmetics.
        readonly System.Random random = new(51837);
        ParticleSystem campfire;
        ParticleSystem torch;
        ParticleSystem thermal;
        Texture2D mistMask;
        ParticleSystem steam;
        ParticleSystem quench;
        Vector3? wetStone;
        float nextSteam;
        Transform viewer;
        Vector3? fireTop;
        Vector3? torchTop;
        float nextFlame;
        float nextSmoke;
        float nextThermal;
        int breathPairsLeft;
        float breeze;
        bool reduced;

        public ThermalEffect TemperatureEffect { get; private set; }
        public bool HasSources => viewer != null || Quenching;
        public bool Quenching => Count(quench) > 0;
        public int SteamParticles => Count(steam) + Count(quench);
        public int FireParticles => Count(campfire) + Count(torch);
        public int ThermalParticles => Count(thermal);
        static int Count(ParticleSystem system) => system != null ? system.particleCount : 0;

        public static ThermalEffect SelectTemperatureEffect(EnvironmentState environment,
            WeatherExposure exposure, bool daylight)
        {
            if (!exposure.IsOpen)
                return ThermalEffect.None;
            if (environment.Temperature <= SurvivalVitals.ColdExposureTemperatureThresholdC)
                return ThermalEffect.ColdBreath;
            if (daylight && environment.Temperature >= WarmDustTemperatureC &&
                environment.Precipitation == PrecipitationKind.None && environment.CloudCoverage < .55f)
                return ThermalEffect.WarmDust;
            return ThermalEffect.None;
        }

        public void SetSources(Transform head, Material material, Vector3? fire, Vector3? wick,
            ThermalEffect temperature, float wind, bool reduceParticles, Vector3? rainOnEmberflow = null)
        {
            if (head == null || material == null)
            {
                StopImmediately();
                return;
            }

            if (reduceParticles && !reduced)
                StopImmediately();
            viewer = head;
            reduced = reduceParticles;
            breeze = Mathf.Clamp01(wind);
            SetFlame(ref fireTop, fire, ref campfire, "Campfire plume", material);
            SetFlame(ref torchTop, wick, ref torch, "Glowwick flame", material);

            Vector3? wet = reduced ? null : rainOnEmberflow;
            if (wet != wetStone)
            {
                Clear(steam);
                wetStone = wet;
                nextSteam = 0f;
                if (wet.HasValue && steam == null)
                    steam = CreateSystem("Emberflow steam", material, 16, mist: true);
            }

            // Keep the tiny flames as a state cue in reduced mode. Remove
            // nonessential near-eye particles and the secondary smoke layer.
            var desired = reduced ? ThermalEffect.None : temperature;
            if (desired != TemperatureEffect)
            {
                Clear(thermal);
                nextThermal = 0f;
                breathPairsLeft = 0;
                TemperatureEffect = desired;
                if (desired != ThermalEffect.None && thermal == null)
                {
                    thermal = CreateSystem("Air temperature", material, 32, mist: true);
                    // The viewer may walk through a world-space wisp. Limit its
                    // apparent size even when it approaches the near plane.
                    thermal.GetComponent<ParticleSystemRenderer>().maxParticleSize = .09f;
                }
            }
        }

        void SetFlame(ref Vector3? previous, Vector3? source, ref ParticleSystem system, string label, Material material)
        {
            if (previous == source)
                return;
            Clear(system);
            previous = source;
            if (source.HasValue && system == null)
                system = CreateSystem(label, material, 48);
            nextFlame = 0f;
        }

        public void StopImmediately()
        {
            Clear(campfire);
            Clear(torch);
            Clear(thermal);
            Clear(steam);
            Clear(quench);
            nextSteam = 0f;
            wetStone = null;
            fireTop = torchTop = null;
            viewer = null;
            TemperatureEffect = ThermalEffect.None;
            breathPairsLeft = 0;
            nextFlame = nextSmoke = nextThermal = 0f;
        }

        void OnDisable() => StopImmediately();
        void OnDestroy() => AtmosphericParticleMask.Release(mistMask);

        void LateUpdate()
        {
            if (viewer == null || Time.deltaTime <= 0f)
                return;

            float now = Time.time;
            if ((fireTop.HasValue || torchTop.HasValue) && now >= nextFlame)
            {
                nextFlame = now + (reduced ? .115f : .05f);
                if (fireTop.HasValue)
                    Flame(campfire, fireTop.Value, 1f, now >= nextSmoke);
                if (torchTop.HasValue)
                    Flame(torch, torchTop.Value, .55f, false);
                if (now >= nextSmoke)
                    nextSmoke = now + .24f;
            }

            if (wetStone.HasValue && now >= nextSteam)
            {
                nextSteam = now + Range(.12f, .24f);
                Steam(steam, wetStone.Value, false);
            }

            if (TemperatureEffect == ThermalEffect.None || now < nextThermal)
                return;
            // Looking straight up or down collapses the projected gaze. Keep all
            // newly spawned effects at their normal distance from the viewer.
            Vector3 forward = Vector3.ProjectOnPlane(viewer.forward, Vector3.up);
            if (forward.sqrMagnitude < .01f)
                forward = Vector3.Cross(viewer.right, Vector3.up);
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            if (TemperatureEffect == ThermalEffect.ColdBreath)
            {
                // Detach each exhale from the player. Never move the cloud when
                // the player turns their head, even on an instantaneous snap turn.
                // Stagger the same eight billboards across one exhale. A single
                // coincident burst becomes a bright disk over dark terrain.
                const int pairs = 4;
                if (breathPairsLeft == 0)
                    breathPairsLeft = pairs;
                float progress = (pairs - breathPairsLeft) / (pairs - 1f);
                breathPairsLeft--;
                nextThermal = now + (breathPairsLeft == 0 ? Range(2.65f, 3.55f) : .08f);
                Vector3 start = viewer.position + forward * .73f - Vector3.up * .245f;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 offset = right * (side * Range(.024f, .062f)) + Vector3.up * Range(-.022f, .022f);
                    Vector3 velocity = forward * Range(.26f, .55f) + Vector3.up * Range(.09f, .21f) +
                        Vector3.right * (.08f + breeze * .23f) + right * (side * Range(.055f, .145f));
                    Emit(thermal, start + offset, velocity, new Color(.76f, .89f, .95f, Mathf.Lerp(.135f, .078f, progress)),
                        Range(.083f, .139f), Range(.51f, .89f));
                }
            }
            else
            {
                nextThermal = now + .22f;
                Vector3 ground = viewer.position + forward * Range(2.3f, 5f) +
                    right * Range(-2.6f, 2f) - Vector3.up * Range(.90f, 1.46f);
                // A soft wisp carries two smaller motes. Keep the same three billboards
                // per gust as the tiny points that vanished against bright terrain.
                for (int i = 0; i < 3; i++)
                {
                    bool wisp = i == 0;
                    Emit(thermal, ground + right * Range(-.19f, .19f),
                        new Vector3(.23f + breeze * .48f, Range(.28f, .58f), Range(-.06f, .06f)),
                        new Color(1f, .74f, .34f, wisp ? .28f : .72f),
                        wisp ? Range(.16f, .28f) : Range(.046f, .083f), Range(.8f, 1.5f));
                }
            }
        }

        // Brief burst at the old fluid cell. Keep this separate from rain
        // so removing the molten source does not erase its last reaction.
        public void EmitQuench(Vector3 point, Material material)
        {
            if (material == null || !isActiveAndEnabled)
                return;
            if (quench == null)
                quench = CreateSystem("Freshwater quench", material, 24, mist: true);
            for (int i = 0; i < 13; ++i)
                Steam(quench, point, true);
        }

        void Steam(ParticleSystem system, Vector3 point, bool burst)
        {
            Vector3 offset = new(Range(-.4f, .4f), .03f, Range(-.4f, .4f));
            Vector3 velocity = Vector3.up * Range(.65f, 1.24f) + Vector3.right * (.18f * breeze);
            if (burst)
                velocity += offset * .72f;
            Emit(system, point + offset, velocity, new Color(.91f, .94f, .98f, burst ? .55f : .38f),
                Range(.16f, .36f), Range(.62f, 1.04f));
        }

        void Flame(ParticleSystem system, Vector3 basePoint, float size, bool smoke)
        {
            Vector3 lift = Vector3.up * size;
            Vector3 wind = Vector3.right * (.04f + .31f * breeze);
            var offset = new Vector3(Range(-.16f, .16f), .04f, Range(-.16f, .16f)) * size;
            Emit(system, basePoint + offset, lift * Range(.70f, 1.08f) + wind,
                new Color(1f, Range(.22f, .48f), .025f), Range(.16f, .27f) * size, Range(.30f, .52f));
            Emit(system, basePoint - offset * .65f + lift * .10f, lift * .68f + wind,
                new Color(1f, .85f, .25f), .17f * size, .32f);

            if (reduced || !smoke)
                return;
            Emit(system, basePoint + offset + lift * .28f, lift * .77f + wind * 1.6f,
                new Color(.29f, .27f, .28f, .46f), Range(.16f, .24f), 1.53f);
            Emit(system, basePoint - offset + lift * .14f, lift * 1.22f + wind +
                new Vector3(Range(-.25f, .25f), 0f, Range(-.20f, .20f)),
                new Color(1f, .52f, .10f), .038f, .93f);
        }

        float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        static void Emit(ParticleSystem system, Vector3 point, Vector3 velocity, Color color, float size, float lifetime)
        {
            if (!system.isPlaying)
                system.Play(false);
            var particle = new ParticleSystem.EmitParams
            {
                position = point,
                velocity = velocity,
                startColor = color,
                startSize = size,
                startLifetime = lifetime
            };
            system.Emit(particle, 1);
        }

        static void Clear(ParticleSystem system)
        {
            if (system != null)
                system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        ParticleSystem CreateSystem(string label, Material material, int capacity, bool mist = false)
        {
            var host = new GameObject(label);
            host.transform.SetParent(transform, false);
            var system = host.AddComponent<ParticleSystem>();
            Clear(system);
            var main = system.main;
            main.playOnAwake = false;
            main.maxParticles = capacity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, mist
                ? AnimationCurve.EaseInOut(0f, .74f, 1f, 1.34f)
                : AnimationCurve.EaseInOut(0f, 1f, 1f, .18f));
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .15f),
                        new GradientAlphaKey(.76f, .52f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            if (mist)
            {
                if (mistMask == null)
                    mistMask = AtmosphericParticleMask.Create(AtmosphericParticleMask.Shape.Mist);
                var block = new MaterialPropertyBlock();
                block.SetTexture("_BaseMap", mistMask);
                block.SetTexture("_MainTex", mistMask);
                renderer.SetPropertyBlock(block);
            }
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            return system;
        }
    }
}
