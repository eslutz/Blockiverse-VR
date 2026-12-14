using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Bubbles rising past a submerged player.
    // A world-space column rises past the viewer. Its particles stay put when
    // the head or the XR origin turns.
    [DisallowMultipleComponent]
    public sealed class BlockiverseBubbleVolume : MonoBehaviour
    {
        // Bubbles start below and beside the player and rise through their view. Narrow, because a
        // wide column reads as a curtain rather than as something coming off you.
        public const float VolumeWidthMeters = 2.6f;
        public const float VolumeDepthMeters = 2.6f;
        public const float SpawnDepthMeters = 1.05f;

        public const float MaxBubblesPerSecond = 14.0f;
        public const float RiseSpeedMetersPerSecond = 0.75f;

        // Long enough to travel well past the head from below, so they read as continuous rather
        // than as popping into existence at eye level.
        public const float LifetimeSeconds = 4.2f;

        public const float RampSeconds = 0.6f;

        // Emberflow is molten rock. Bubbles in it are sparse, slow and wrong-looking if they are
        // the same cheerful stream freshwater gets.
        public const float EmberflowRateScale = 0.35f;

        const int Capacity = 96;
        const float SpawnBandThickness = .40f;
        readonly ParticleSystem.Particle[] buffer = new ParticleSystem.Particle[Capacity];
        ParticleSystem particles;
        Transform head;
        CreativeWorldManager worldManager;
        Texture2D bubbleTexture;
        float targetRate;
        float currentRate;
        bool reduced;
        FluidFamily activeFamily;
        bool leftStroke;

        public float CurrentEmissionRate => currentRate;
        public int LiveCount => particles != null ? particles.particleCount : 0;

        public void Configure(Transform headTransform, Material particleMaterial, CreativeWorldManager manager)
        {
            if (headTransform != head || worldManager != manager)
                StopImmediately();
            head = headTransform;
            worldManager = manager;
            EnsureParticles(particleMaterial);
        }

        public void SetSubmerged(float submergedBlend, FluidFamily family, bool reduceParticles = false)
        {
            if (submergedBlend <= 0f || family != activeFamily || (reduceParticles && !reduced))
                StopImmediately();
            if (family != activeFamily)
            {
                activeFamily = family;
                ApplyFamily(family);
            }

            reduced = reduceParticles;
            float scale = family == FluidFamily.Emberflow ? EmberflowRateScale : 1f;
            targetRate = MaxBubblesPerSecond * Mathf.Clamp01(submergedBlend) * scale * (reduced ? .25f : 1f);
        }

        public void Stroke()
        {
            if (particles == null || head == null || targetRate <= 0f || reduced || activeFamily == FluidFamily.Emberflow)
                return;
            // Alternate sides outside the central sightline. Leave the burst in
            // the water when the player moves away.
            leftStroke = !leftStroke;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (forward.sqrMagnitude < .01f)
                forward = Vector3.Cross(head.right, Vector3.up);
            forward.Normalize();
            var outward = Vector3.Cross(Vector3.up, forward) * (leftStroke ? -1f : 1f);
            Vector3 origin = head.position + forward * .92f + outward * .43f - Vector3.up * .38f;
            for (int i = 0; i < 6; i++)
            {
                // Scatter the six bubbles along the stroke. Larger ones
                // overtake the trailing beads on their way to the surface.
                float size = ((i * 5 + 1) % 6) / 5f;
                var particle = new ParticleSystem.EmitParams
                {
                    position = origin + forward * (i * .073f) + outward * (.127f * Mathf.Sin(i * 2.25f))
                        + Vector3.up * (.064f * Mathf.Cos(i * 2.7f)),
                    velocity = Vector3.up * (.43f + size * .46f) - forward * .12f + outward * (.08f + size * .08f),
                    startSize = .026f + size * .05f,
                    startLifetime = 1.17f + size * .38f
                };
                particles.Emit(particle, 1);
            }
        }

        public void StopImmediately()
        {
            currentRate = targetRate = 0f;
            if (particles == null || (particles.isStopped && particles.particleCount == 0))
                return;
            var emission = particles.emission;
            emission.rateOverTime = 0f;
            particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void OnDisable() => StopImmediately();

        void OnDestroy() => AtmosphericParticleMask.Release(bubbleTexture);

        void LateUpdate()
        {
            if (particles == null || targetRate <= 0f)
                return;
            if (head == null || worldManager == null || worldManager.World == null)
            {
                StopImmediately();
                return;
            }
            // Keep the emitter above the bed even when the listener ducks in
            // one block of water. Otherwise all bubbles spawn inside terrain
            // and the family check removes every one on the next frame.
            Vector3 eye = head.position;
            float bottom = Mathf.Floor(eye.y);
            if (worldManager.TryGetFluidFamilyAt(new Vector3(eye.x, bottom - .5f, eye.z), out var below) &&
                below == activeFamily)
                bottom -= 1f;
            float minimum = bottom + .05f + SpawnBandThickness * .5f + SpawnDepthMeters;
            transform.position = new Vector3(eye.x, Mathf.Max(eye.y, minimum), eye.z);
            currentRate = Mathf.MoveTowards(currentRate, targetRate, (MaxBubblesPerSecond / RampSeconds) * Time.deltaTime);
            var emission = particles.emission;
            emission.rateOverTime = currentRate;
            if (!particles.isPlaying)
                particles.Play(false);

            // Pop at the real surface or a solid boundary. Do not let a large
            // billboard intersect either eye. A single fixed buffer covers all bubbles.
            int count = particles.GetParticles(buffer);
            bool changed = false;
            for (int i = 0; i < count; i++)
            {
                Vector3 point = buffer[i].position;
                if ((eye - point).sqrMagnitude >= .45f * .45f &&
                    worldManager.TryGetFluidFamilyAt(point, out var family) && family == activeFamily)
                    continue;
                buffer[i].remainingLifetime = -1f;
                changed = true;
            }
            if (changed)
                particles.SetParticles(buffer, count);
        }

        void ApplyFamily(FluidFamily family)
        {
            if (particles == null)
                return;

            ParticleSystem.MainModule main = particles.main;

            main.startColor = family switch
            {
                // Bright and lightly tinted by the fluid they are rising through, so they read
                // against the fog rather than disappearing into it.
                FluidFamily.Brine => new Color(0.78f, 0.95f, 0.92f, 0.90f),
                FluidFamily.Emberflow => new Color(1.0f, 0.72f, 0.42f, 0.55f),
                _ => new Color(0.82f, 0.93f, 1.0f, 0.90f),
            };

            main.startSpeed = family == FluidFamily.Emberflow
                ? RiseSpeedMetersPerSecond * 0.45f
                : RiseSpeedMetersPerSecond;
        }

        void EnsureParticles(Material particleMaterial)
        {
            if (particles != null)
                return;

            particles = GetComponent<ParticleSystem>();
            if (particles == null)
                particles = gameObject.AddComponent<ParticleSystem>();
            particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = particles.main;
            main.playOnAwake = false;
            main.loop = true;
            // The small emitter starts below and often just behind both eyes.
            // Simulate the bounded stream until it rises into the frustum.
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            // WORLD. In Local space every bubble is welded to the rig and rises with the player
            // rather than past them, which is the opposite of the cue.
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Capacity;
            main.gravityModifier = 0.0f;
            main.startLifetime = LifetimeSeconds;
            main.startSize = new ParticleSystem.MinMaxCurve(0.034f, 0.085f);

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(VolumeWidthMeters, VolumeDepthMeters, SpawnBandThickness);
            shape.position = new Vector3(0.0f, -SpawnDepthMeters, 0.0f);
            // Straight up. The default cone fires along local +Z, i.e. sideways.
            shape.rotation = new Vector3(-90.0f, 0.0f, 0.0f);

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = true;
            emission.rateOverTime = 0.0f;

            // Bubbles wobble on their way up. Without it a vertical stream of dots reads as rain
            // running backwards.
            ParticleSystem.NoiseModule noise = particles.noise;
            noise.enabled = true;
            noise.strength = 0.22f;
            noise.frequency = 0.6f;

            var particleRenderer = gameObject.GetComponent<ParticleSystemRenderer>();
            if (particleRenderer != null)
            {
                if (particleMaterial != null)
                    particleRenderer.sharedMaterial = particleMaterial;

                particleRenderer.renderMode = ParticleSystemRenderMode.Billboard;
                particleRenderer.alignment = ParticleSystemRenderSpace.View;
                particleRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                particleRenderer.receiveShadows = false;

                bubbleTexture = AtmosphericParticleMask.Create(AtmosphericParticleMask.Shape.Bubble);
                var block = new MaterialPropertyBlock();
                block.SetTexture(BaseMapId, bubbleTexture);
                block.SetTexture(MainTexId, bubbleTexture);
                particleRenderer.SetPropertyBlock(block);
            }
            ApplyFamily(activeFamily);
        }

        // One small, mip-filtered faceted ring. A soft body, a bright inner
        // edge and an off-centre glint read as air against both rock and sky.
        static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    }
}
