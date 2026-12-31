using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Nearby fixtures share one campfire particle system. Carried flames
    // simulate in local space so wrist movement cannot leave a trail.
    [DefaultExecutionOrder(135)]
    public sealed class FixtureFlames : MonoBehaviour
    {
        const int Lamps = 16;
        const int Fires = HearthSmokeVolume.MaxSources;
        readonly Vector3[] wicks = new Vector3[Lamps];
        readonly Vector3[] beds = new Vector3[Fires];
        readonly float[] heights = new float[Fires];
        readonly int[] links = new int[Fires];
        readonly System.Random rng = new(51837);
        readonly ParticleSystem[] carried = new ParticleSystem[2];
        int lamps, fires, hands;
        Transform eye;
        GlowwickLightManager lights;
        ParticleSystem batch;
        Material material;
        bool reduced, emit, sparks;
        float next, nextSpark, lastPreview;
        int cycle;

        public void Configure(Transform viewer, Material particles, bool simplify, GlowwickLightManager manager = null)
        {
            ResetSources();
            if (!Application.isPlaying) lastPreview = -1;
            eye = viewer;
            lights = manager;
            material = particles;
            reduced = simplify;
        }

        public void ResetSources()
        {
            lamps = fires = 0;
            eye = null;
            lights = null;
        }

        public void AddLantern(VoxelWorld world, BlockPosition cell, Vector3 listener)
        {
            var id = BlockRegistry.Lantern;
            var support = ChunkMeshBuilder.LightSupport(world, BlockRegistry.Default, cell, id);
            var p = new Vector3(cell.X + .5f + support.X * ChunkMeshBuilder.WallLightOffset,
                cell.Y + ChunkMeshBuilder.LightBottom(id, support) + .072f,
                cell.Z + .5f + support.Z * ChunkMeshBuilder.WallLightOffset);
            float distance = (p - listener).sqrMagnitude;
            int i = lamps;
            while (i > 0 && (wicks[i - 1] - listener).sqrMagnitude > distance)
            {
                if (i < Lamps) wicks[i] = wicks[i - 1];
                i--;
            }
            if (i < Lamps) wicks[i] = p;
            lamps = Mathf.Min(Lamps, lamps + 1);
        }

        public void AddHearth(BlockPosition cell, int connections, int rise)
        {
            if (fires == Fires) return;
            float scale = HearthLayout.Scale(connections);
            beds[fires] = new Vector3(cell.X + .5f, cell.Y + .308f, cell.Z + .5f);
            heights[fires] = rise > 0 ? Mathf.Min(.94f, .68f * scale) + .18f * Mathf.Min(2, rise - 1)
                : Mathf.Min(.36f, .32f * scale);
            links[fires++] = connections;
        }

        void LateUpdate() => Sample(Time.time);

        public void Sample(float seconds)
        {
            float step = seconds - lastPreview;
            lastPreview = seconds;
            if (!Application.isPlaying && (step < 0 || step > .5f))
            {
                // Prewarm isolated editor shots, including the first frame of a movie.
                if (batch != null) batch.Clear();
                next = nextSpark = 0;
                for (int tick = 30; tick > 0; --tick)
                    UpdateFire(seconds - tick / 30f, 1f / 30f);
                step = 1f / 30f;
            }
            UpdateFire(seconds, step);
        }

        void UpdateFire(float seconds, float step)
        {
            hands = 0;
            emit = seconds >= next;
            sparks = seconds >= nextSpark;
            if (emit)
            {
                next = seconds + (reduced ? .115f : .05f);
                if (sparks) nextSpark = seconds + .24f;
                cycle++;
            }
            if (eye != null && lights != null) lights.AddHeldLanterns(this);
            for (int i = hands; i < carried.Length; i++)
                if (carried[i] != null && carried[i].particleCount > 0) carried[i].Clear();
            if (eye == null || material == null || lamps + fires == 0)
            {
                if (batch != null && batch.particleCount > 0) batch.Clear();
                if (hands == 0) next = 0;
                return;
            }
            if (batch == null)
                batch = BlockiverseLocalAtmosphere.CreateFireParticles(gameObject, material, 640);
            if (emit)
            {
                for (int i = 0; i < fires; i++) Blaze(beds[i], heights[i], links[i]);
                for (int i = 0; i < lamps; i++)
                {
                    float d = (wicks[i] - eye.position).sqrMagnitude;
                    if (d >= .0225f && d < 144 && (d < 36 || (cycle + i) % 2 == 0))
                        Wick(batch, wicks[i], d > 36);
                }
            }
            if (!Application.isPlaying && step > 0) batch.Simulate(step, false, false, false);
        }

        internal void AddHeld(Transform model)
        {
            if (hands == carried.Length || material == null) return;
            var point = model.TransformPoint(Vector3.down * (.14f * 4.4f / 16f));
            float distance = (point - eye.position).sqrMagnitude;
            if (distance < .0225f || distance > 144) return;
            ref var system = ref carried[hands++];
            if (system == null)
            {
                var host = new GameObject("Carried wick");
                host.transform.SetParent(transform, false);
                system = BlockiverseLocalAtmosphere.CreateFireParticles(host, material, 40);
                var main = system.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
            }
            system.transform.SetPositionAndRotation(point, model.rotation);
            if (emit) Wick(system, Vector3.zero, false);
        }

        void Wick(ParticleSystem system, Vector3 p, bool distant) =>
            BlockiverseLocalAtmosphere.EmitFire(system, p, .135f, false, true, reduced || distant, 0, rng, .05f);

        void Blaze(Vector3 p, float h, int connections)
        {
            float distance = (p - eye.position).sqrMagnitude;
            if (distance > 400) return;
            bool simple = reduced || distance > 81;
            bool alongZ = (connections & 3) == 0 && (connections & 12) != 0;
            int pair = alongZ ? connections >> 2 : connections;
            float low = (pair & 1) != 0 ? -.5f : -.255f;
            float high = (pair & 2) != 0 ? .5f : .255f;
            float offset = Mathf.Lerp(low, high, (float)rng.NextDouble());
            var foot = p + (alongZ ? Vector3.forward : Vector3.right) * offset;
            BlockiverseLocalAtmosphere.EmitFire(batch, foot, h * 1.42f, !simple && sparks,
                true, simple, 0, rng, .65f);
        }
    }
}
