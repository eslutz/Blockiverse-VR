using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Gameplay
{
    /// <summary>
    /// A single short-lived ring system shared by rain, shallow steps and
    /// surface strokes. The water mesh has no collider. Resolve the first
    /// fluid cell a sampled drop actually reaches, before it hits the bed.
    /// </summary>
    sealed class BlockiverseSurfaceRipples
    {
        readonly ParticleSystem rings;
        const int Capacity = 24;
        readonly ParticleSystem.Particle[] nearby = new ParticleSystem.Particle[Capacity];
        readonly Texture2D mask;
        public int Count => rings != null ? rings.particleCount : 0;

        public BlockiverseSurfaceRipples(Transform parent, Material material)
        {
            var host = new GameObject("Surface Ripples");
            host.transform.SetParent(parent, false);
            rings = host.AddComponent<ParticleSystem>();
            rings.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = rings.main;
            main.playOnAwake = false;
            main.maxParticles = Capacity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = rings.emission;
            emission.enabled = false;
            var shape = rings.shape;
            shape.enabled = false;
            var size = rings.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, .14f, 0f, 1.6f), new Keyframe(1f, 1f, .12f, 0f)));
            var color = rings.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(.55f, 0f), new GradientAlphaKey(1f, .14f), new GradientAlphaKey(.46f, .53f),
                    new GradientAlphaKey(0f, 1f) });
            color.color = gradient;

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            renderer.sortingOrder = 1;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            mask = AtmosphericParticleMask.Create(AtmosphericParticleMask.Shape.Ripple);
            var block = new MaterialPropertyBlock();
            block.SetTexture("_BaseMap", mask);
            block.SetTexture("_MainTex", mask);
            renderer.SetPropertyBlock(block);
        }

        public void Clear()
        {
            if (rings != null && (rings.isPlaying || rings.particleCount != 0))
                rings.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public void Release()
        {
            AtmosphericParticleMask.Release(mask);
            if (rings != null)
                Object.Destroy(rings.gameObject);
        }

        bool Crowded(Vector3 surface)
        {
            int count = rings.GetParticles(nearby);
            int neighbours = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 delta = nearby[i].position - surface;
                if (Mathf.Abs(delta.y) < .25f && delta.x * delta.x + delta.z * delta.z < .6f * .6f &&
                    ++neighbours >= 2)
                    return true;
            }
            return false;
        }

        public void Emit(Vector3 point, float surfaceY, Color32 tint, bool rain, ParticleSystem spray = null)
        {
            // Approximate the near-field freshwater/brine wave at impact
            // (BlockiverseVoxelLitInput.hlsl). The small bias covers the
            // residual slope and crest motion during a ring's brief life.
            float t = Time.timeSinceLevelLoad * 1.10f;
            float wave = .0125f * (Mathf.Sin(point.x * .90f + t) +
                Mathf.Sin(point.z * (.90f * .83f) + t * 1.17f));
            point.y = surfaceY - .025f + wave + .014f;
            // Keep dense rain from piling up highlights over a single patch
            // while allowing deliberate strokes and steps to make contact.
            if (rain && Crowded(point)) return;
            var particle = new ParticleSystem.EmitParams
            {
                position = point,
                velocity = Vector3.zero,
                startColor = tint,
                startSize = rain ? .41f : .65f,
                startLifetime = rain ? .39f : .4f
            };
            rings.Emit(particle, 1);
            if (!rain || spray == null) return;
            // Fluid cells have no solid collider. Emit a pair of ballistic flecks
            // from the same displaced surface as the ring, never the lake bed.
            particle.startSize = .049f;
            particle.startLifetime = BlockiverseWeatherVolume.SplashLifetimeSeconds;
            particle.velocity = new Vector3(.24f, BlockiverseWeatherVolume.SplashRiseSpeedMax, -.18f);
            spray.Emit(particle, 1);
            particle.velocity = new Vector3(-.17f, BlockiverseWeatherVolume.SplashRiseSpeedMin, .22f);
            spray.Emit(particle, 1);
        }
    }
}
