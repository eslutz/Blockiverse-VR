using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // World-space vents in the surrounding fluid. Head pose can exclude
    // particles or change which cells we visit, never move an existing vent.
    [DisallowMultipleComponent]
    public sealed class BlockiverseBubbleVolume : MonoBehaviour
    {
        // This sphere around the centre eye includes clearance for both
        // individual eyes, particle radius and a frame of upward travel.
        const float EyeClearance = 1.3f;

        public const float MaxBubblesPerSecond = 14.0f;
        public const float RiseSpeedMetersPerSecond = 0.75f;

        // Enough for an ambient bubble to rise through three metres of water.
        public const float LifetimeSeconds = 4.2f;

        public const float RampSeconds = 0.6f;

        // Emberflow is molten rock. Bubbles in it are sparse, slow and wrong-looking if they are
        // the same cheerful stream freshwater gets.
        public const float EmberflowRateScale = 0.35f;

        const int Capacity = 96;
        float spawnCredit;
        int sequence;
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
            Vector3 origin = head.position + forward * 1.32f + outward * .43f - Vector3.up * .38f;
            for (int i = 0; i < 6; i++)
            {
                // Scatter the six bubbles along the stroke. Larger ones
                // overtake the trailing beads on their way to the surface.
                float size = ((i * 5 + 1) % 6) / 5f;
                var point = origin + forward * (i * .073f) + outward * (.127f * Mathf.Sin(i * 2.25f))
                    + Vector3.up * (.064f * Mathf.Cos(i * 2.7f));
                if (!InWater(point, head.position)) continue;
                var particle = new ParticleSystem.EmitParams
                {
                    position = point,
                    velocity = Vector3.up * (.43f + size * .46f) - forward * .12f + outward * (.08f + size * .08f),
                    startSize = .026f + size * .05f,
                    startLifetime = 1.17f + size * .38f
                };
                particles.Emit(particle, 1);
            }
        }

        public void StopImmediately()
        {
            spawnCredit = currentRate = targetRate = 0f;
            sequence = 0;
            if (particles == null || (particles.isStopped && particles.particleCount == 0))
                return;
            particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        void OnDisable() => StopImmediately();

        void OnDestroy() => AtmosphericParticleMask.Release(bubbleTexture);

        bool InWater(Vector3 point, Vector3 eye)
        {
            if ((eye - point).sqrMagnitude < EyeClearance * EyeClearance || worldManager == null ||
                !worldManager.TryGetFluidFamilyAt(point, out var family) || family != activeFamily)
                return false;
            // The top of the billboard should disappear at the actual fluid
            // surface, including a sloping flow or a freshly edited ceiling.
            return worldManager.TryGetFluidFamilyAt(point + Vector3.up * .045f, out var top) && top == family;
        }

        void EmitAmbient(Vector3 eye)
        {
            Vector3Int cell = Vector3Int.FloorToInt(eye);
            int seed = worldManager.World.Seed;
            int sample = sequence++;
            // Rotate through three distance bands. Vents are anchored by
            // world coordinates, even if the camera crosses a cell boundary.
            // The final attempts stay in nearby shallows for small pools.
            for (int attempt = 0; attempt < 9; attempt++)
            {
                int band = attempt < 6 ? (sample + attempt) % 3 : 0;
                int reach = 2 + band * 2;
                uint roll = DeterministicHash.Hash(seed, cell.x, sample, cell.z, attempt);
                int along = (roll & 1) == 0 ? reach : -reach;
                int across = (int)((roll >> 2) % (2 * reach + 1)) - reach;
                int x = cell.x + ((roll & 2) == 0 ? along : across);
                int z = cell.z + ((roll & 2) == 0 ? across : along);
                int y = cell.y - (attempt < 6 ? (int)(roll >> 30) : 0);
                uint vent = DeterministicHash.Hash(seed, x, y, z, 57064);
                var point = new Vector3(x + .17f + .66f * ((vent & 255) / 255f),
                    y + .12f + .18f * (((vent >> 8) & 255) / 255f),
                    z + .17f + .66f * (((vent >> 16) & 255) / 255f));
                if (!InWater(point, eye)) continue;
                float size = (vent >> 24) / 255f;
                float speed = RiseSpeedMetersPerSecond * (.8f + .4f * size);
                particles.Emit(new ParticleSystem.EmitParams
                {
                    position = point,
                    velocity = Vector3.up * (activeFamily == FluidFamily.Emberflow ? speed * .45f : speed),
                    startSize = .034f + .051f * size,
                    randomSeed = roll | 1u
                }, 1);
                break;
            }
        }

        void LateUpdate()
        {
            if (particles == null || targetRate <= 0f)
                return;
            if (head == null || worldManager == null || worldManager.World == null)
            {
                StopImmediately();
                return;
            }
            Vector3 eye = head.position;
            currentRate = Mathf.MoveTowards(currentRate, targetRate, (MaxBubblesPerSecond / RampSeconds) * Time.deltaTime);
            if (!particles.isPlaying)
                particles.Play(false);
            spawnCredit += currentRate * Time.deltaTime;
            int due = Mathf.FloorToInt(spawnCredit);
            spawnCredit -= due;
            for (int i = 0; i < Mathf.Min(due, 4); i++) EmitAmbient(eye);

            // Pop at the real surface or a solid boundary. Do not let a large
            // billboard intersect either eye. A single fixed buffer covers all bubbles.
            int count = particles.GetParticles(buffer);
            bool changed = false;
            for (int i = 0; i < count; i++)
            {
                Vector3 point = buffer[i].position;
                if (InWater(point, eye))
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
            // Let a bounded set of vents behind the viewer continue rising.
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            // WORLD. In Local space every bubble is welded to the rig and rises with the player
            // rather than past them, which is the opposite of the cue.
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Capacity;
            main.gravityModifier = 0.0f;
            main.startLifetime = LifetimeSeconds;

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.enabled = false;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.enabled = false;

            // Bubbles wobble on their way up. Without it a vertical stream of dots reads as rain
            // running backwards.
            ParticleSystem.NoiseModule noise = particles.noise;
            noise.enabled = true;
            noise.strength = .08f;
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
