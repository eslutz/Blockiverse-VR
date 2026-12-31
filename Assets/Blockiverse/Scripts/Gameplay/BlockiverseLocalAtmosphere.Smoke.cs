using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public sealed partial class BlockiverseLocalAtmosphere
    {
        ParticleSystem hearthSmoke;
        bool fireplace;
        int smokeCursor, bedCount, bedCursor;
        readonly Vector3[] bed = new Vector3[HearthSmokeVolume.MaxSources];
        readonly float[] height = new float[HearthSmokeVolume.MaxSources];

        void SetHearth(HearthSmokeVolume volume)
        {
            bedCount = 0;
            if (!fireTop.HasValue) return;
            var tip = fireTop.Value;
            var fire = new BlockPosition(Mathf.FloorToInt(tip.x), Mathf.FloorToInt(tip.y), Mathf.FloorToInt(tip.z));
            for (int i = 0; i < volume.FireCount; ++i)
            {
                if (volume.Fire(i) != fire) continue;
                for (int j = 0; j < volume.FireCount; ++j)
                {
                    if (!volume.SameHearth(i, j)) continue;
                    var p = volume.Fire(j);
                    bed[bedCount] = new Vector3(p.X + .5f, tip.y, p.Z + .5f);
                    float scale = volume.FireScale(j);
                    height[bedCount++] = fireplace
                        ? (volume.FireRise(j) > 0 ? 1.55f * scale : Mathf.Min(1.15f, scale))
                        : scale;
                }
                return;
            }
        }

        // Spread the pooled animated tongues over every burning section of
        // the nearest fire. The static flame mesh continues across each seam.
        void HearthFlames(Vector3 tip, bool sparks)
        {
            float size = fireplace ? .48f : 1.55f;
            if (bedCount < 2)
            {
                Flame(campfire, tip, size * (bedCount == 1 ? height[0] : 1f), sparks);
                return;
            }
            for (int i = 0; i < (reduced ? 1 : 2); ++i)
            {
                if (bedCursor >= bedCount) bedCursor = 0;
                int section = bedCursor++;
                Flame(campfire, bed[section], size * height[section], sparks);
            }
        }

        public int SmokeParticles => Count(hearthSmoke);

        // Sample the simulated volume in world space. The same pooled soft mask
        // renders a narrow draft up the flue and denser layers under a sealed roof.
        public void RenderSmoke(HearthSmokeVolume volume, Material material, bool enclosedFlame)
        {
            fireplace = enclosedFlame;
            SetHearth(volume);
            if (viewer == null || volume.Count == 0 || material == null) return;
            if (hearthSmoke == null)
            {
                hearthSmoke = CreateSystem("Hearth smoke", material, 216, mist: true);
                hearthSmoke.GetComponent<ParticleSystemRenderer>().maxParticleSize = .33f;
            }

            int sampleLimit = reduced ? 8 : 32;
            int samples = Mathf.Min(volume.Count, sampleLimit);
            for (int i = 0; i < samples; ++i)
            {
                if (smokeCursor >= volume.Count) smokeCursor = 0;
                var cell = volume.Cell(smokeCursor++);
                var point = Center(cell) + new Vector3(Range(-.18f, .18f), -.14f, Range(-.18f, .18f));
                float d2 = (viewer.position - point).sqrMagnitude;
                if (d2 < .26f || d2 > 625f) continue;
                float amount = volume.Density(cell);
                float drift = amount > .45f ? .14f : .38f;
                float alpha = Mathf.Clamp01(amount * (.65f + volume.Count * .004f)) * (reduced ? .36f : .61f);
                Emit(hearthSmoke, point, new Vector3(Range(-.055f, .055f), drift, Range(-.055f, .055f)),
                    new Color(.255f, .239f, .22f, alpha), .56f + .95f * amount,
                    Range(.79f, 1.03f), Range(-180, 180));
            }
            for (int i = 0; i < volume.OutletCount; ++i)
            {
                var point = Center(volume.Outlet(i)) - Vector3.up * .39f;
                if ((viewer.position - point).sqrMagnitude < .25f) continue;
                int load = volume.OutletLoad(i);
                float draft = Mathf.Sqrt(load);
                for (int puff = 0; puff < (reduced ? 1 : load); ++puff)
                {
                    var jitter = puff == 0 ? Vector3.zero : new Vector3(Range(-.17f, .17f), .08f, Range(-.17f, .17f));
                    Emit(hearthSmoke, point + jitter,
                        new Vector3(.12f + .42f * breeze, Range(.94f, 1.33f) * draft, Range(-.08f, .08f)),
                        new Color(.34f, .32f, .29f, reduced ? .18f : .39f), Range(.52f, .76f) * (.55f + .45f * draft),
                        Range(1.4f, 2.05f), Range(-180, 180));
                }
            }
        }

        static Vector3 Center(BlockPosition p) => new(p.X + .5f, p.Y + .5f, p.Z + .5f);
    }
}
