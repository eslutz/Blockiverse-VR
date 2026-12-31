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
        int sequence, beadsLeft;
        float nextVent;
        Vector3 vent;
        bool farVent;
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
            sequence = beadsLeft = 0;
            nextVent = 0f;
            farVent = false;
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

        // Only search when a new cluster is due. One jittered source per
        // three-metre tile, anchored to the bed of the actual water column.
        // Looking around during a burst never moves its source.
        bool TryFindVent(Vector3 eye, out Vector3 source)
        {
            source = default;
            int seed = worldManager.World.Seed;
            int cx = Mathf.FloorToInt(eye.x / 3f), cz = Mathf.FloorToInt(eye.z / 3f);
            float best = float.NegativeInfinity;
            for (int i = cx - 3; i <= cx + 3; i++)
            for (int j = cz - 3; j <= cz + 3; j++)
            {
                uint hash = DeterministicHash.Hash(seed, i, 0, j, 57064);
                float x = i * 3 + 1.25f + (hash & 255) / 510f;
                float z = j * 3 + 1.25f + ((hash >> 8) & 255) / 510f;
                var delta = new Vector3(x - eye.x, 0f, z - eye.z);
                float r2 = delta.sqrMagnitude;
                if (farVent ? r2 < 27f || r2 > 64f : r2 < 4f || r2 > 14f) continue;

                // Prefer one visible distant source, with quieter, scattered
                // activity elsewhere. No transforms follow the swimmer.
                uint roll = DeterministicHash.Hash(seed, i, sequence, j, 57065);
                float score = (roll & 255) / 255f;
                if (farVent) score += 2f * Vector3.Dot(head.forward, delta.normalized);
                if (score <= best) continue;
                int y = Mathf.FloorToInt(eye.y);
                var world = worldManager.World;
                for (int depth = 0; depth <= 12 && y > 0; depth++, y--)
                {
                    var below = new BlockPosition(Mathf.FloorToInt(x), y - 1, Mathf.FloorToInt(z));
                    if (!world.Contains(below)) break;
                    var bottom = world.GetBlock(below);
                    if (FluidBlocks.IsFluid(bottom)) continue;
                    if (!BlockRegistry.Default.Get(bottom).HasGroundCollider) break;
                    var point = new Vector3(x, y + .10f, z);
                    if (!InWater(point, eye)) break;
                    source = point;
                    best = score;
                    break;
                }
            }
            return best > float.NegativeInfinity;
        }

        void EmitAmbient(Vector3 eye)
        {
            if (beadsLeft == 0)
            {
                if (nextVent > 0f)
                {
                    nextVent -= Time.deltaTime;
                    return;
                }
                bool found = TryFindVent(eye, out vent);
                nextVent = farVent ? 5f + (DeterministicHash.Hash(worldManager.World.Seed,
                    Mathf.FloorToInt(eye.x), sequence, Mathf.FloorToInt(eye.z), 57066) & 255) / 85f : .31f;
                farVent = !farVent;
                sequence++;
                if (!found) return;
                beadsLeft = reduced ? 1 : activeFamily == FluidFamily.Emberflow ? 2 : 4;
            }

            spawnCredit += currentRate * Time.deltaTime;
            if (spawnCredit < 1f) return;
            spawnCredit = 0f;
            uint roll = DeterministicHash.Hash(worldManager.World.Seed, sequence, beadsLeft--, 0, 57067);
            float size = (roll >> 24) / 255f;
            var point = vent + new Vector3((roll & 255) / 1800f, 0f, ((roll >> 8) & 255) / 1800f);
            if (!InWater(point, eye)) return;
            float speed = RiseSpeedMetersPerSecond * (.8f + .4f * size);
            particles.Emit(new ParticleSystem.EmitParams
            {
                position = point,
                velocity = Vector3.up * (activeFamily == FluidFamily.Emberflow ? speed * .45f : speed),
                startSize = .034f + .051f * size,
                randomSeed = roll | 1u
            }, 1);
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
            EmitAmbient(eye);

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
