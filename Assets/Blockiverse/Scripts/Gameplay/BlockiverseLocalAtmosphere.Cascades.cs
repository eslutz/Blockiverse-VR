using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public sealed partial class BlockiverseLocalAtmosphere
    {
        // One renderer per mask, independent of the number of columns. The
        // cursors visit all exposed edges even for a curtain wider than a burst.
        sealed class Spray
        {
            public ParticleSystem System;
            public CascadeImpacts.Group Hits;
            public int Revision;
            public int Cursor;
            public float NextBurst;
            public float NextWake;
        }

        readonly Spray foam = new();
        readonly Spray sparks = new();
        Texture2D sprayMask;
        Texture2D cinderMask;
        Texture2D frothMask;
        ParticleSystem froth;
        BlockiverseSurfaceRipples wake;
        VoxelSkyLightMap columns;
        WorldMediumSample waterLight;
        public int SprayParticles => Count(foam.System) + Count(sparks.System);

        void SetCascade(CascadeImpacts field, Material material)
        {
            SetSpray(foam, field?.Water, material, false);
            SetSpray(sparks, field?.Embers, material, true);
        }

        void SetSpray(Spray spray, CascadeImpacts.Group hits, Material material, bool hot)
        {
            if (hits?.Count == 0) hits = null;
            if (hits == spray.Hits && (hits == null || hits.Revision == spray.Revision)) return;
            Clear(spray.System);
            if (!hot)
            {
                wake?.Clear();
                Clear(froth);
            }
            spray.Hits = hits;
            spray.NextBurst = spray.NextWake = 0f;
            spray.Cursor = 0;
            if (hits == null) return;
            spray.Revision = hits.Revision;
            if (spray.System != null) return;
            spray.System = CreateSystem(hot ? "Cascade sparks" : "Cascade spray", material, hot ? 96 : 128);
            var main = spray.System.main;
            main.gravityModifier = .76f;
            var renderer = spray.System.GetComponent<ParticleSystemRenderer>();
            renderer.maxParticleSize = .072f;
            // Depth test against the world, sort after the transparent liquid.
            renderer.sortingOrder = 2;
            if (hot)
            {
                cinderMask = AtmosphericParticleMask.Create(AtmosphericParticleMask.Shape.Cinder);
                ApplyImpactMask(renderer, cinderMask);
                return;
            }
            wake ??= new BlockiverseSurfaceRipples(transform, material);
            sprayMask = AtmosphericParticleMask.Create(AtmosphericParticleMask.Shape.Foam);
            ApplyImpactMask(renderer, sprayMask);

            froth = CreateSystem("Whitewater", material, 32);
            var foamRenderer = froth.GetComponent<ParticleSystemRenderer>();
            foamRenderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            foamRenderer.sortingOrder = 1;
            foamRenderer.maxParticleSize = .18f;
            var size = froth.sizeOverLifetime;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, .73f, 1, 1.28f));
            frothMask = AtmosphericParticleMask.Create(AtmosphericParticleMask.Shape.Froth);
            ApplyImpactMask(foamRenderer, frothMask);
        }

        static void ApplyImpactMask(ParticleSystemRenderer renderer, Texture2D mask)
        {
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", Color.white);
            block.SetTexture("_BaseMap", mask);
            block.SetTexture("_MainTex", mask);
            renderer.SetPropertyBlock(block);
        }

        void TickSpray(float now)
        {
            TickEdges(foam, now, false);
            TickEdges(sparks, now, true);
        }

        void TickEdges(Spray spray, float now, bool hot)
        {
            int count = spray.Hits?.Count ?? 0;
            if (count == 0 || now < spray.NextBurst) return;
            spray.NextBurst = now + (hot ? Range(.104f, .146f) : Range(.067f, .091f));
            bool ripple = !hot && now >= spray.NextWake;
            if (ripple) spray.NextWake = now + Range(.14f, .19f);
            // Four faces on an isolated fall and all six on a double fall
            // erupt together. Wider shelves rotate fairly within the same cap.
            int edges = Mathf.Min(count, 8);
            for (int i = 0; i < edges; i++)
            {
                if (spray.Cursor >= count) spray.Cursor = 0;
                var hit = spray.Hits[spray.Cursor++];
                // Keep the acoustic origin and every other edge active when a
                // swimmer's eyes are right beside a landing.
                if (NearEyes(hit.Point)) continue;
                Vector3 side = Vector3.Cross(hit.Outward, Vector3.up);
                float exposure = hot || columns == null ? 1f :
                    columns.SkyTransmittance(VoxelWorldCoordinates.ToBlockPosition(hit.Point + Vector3.up * .05f));
                if (ripple && hit.Wet)
                    wake.Emit(hit.Point + side * Range(-.32f, .32f), hit.Point.y,
                        waterLight.SurfaceTint(hit.Family, exposure, false), false);

                var tint = hit.Family switch
                {
                    FluidFamily.Brine => new Color(.75f, 1f, .90f, .98f),
                    FluidFamily.Emberflow => new Color(1f, .97f, .76f),
                    _ => new Color(.87f, .96f, 1f, .97f)
                };
                if (!hot) tint = waterLight.ParticleTint(tint, exposure, true);
                if (ripple && hit.Wet)
                {
                    Vector3 surf = hit.Point + Vector3.up * .037f + side * Range(-.076f, .076f);
                    Emit(froth, surf, hit.Outward * .41f, tint, Range(1.08f, 1.24f), .46f,
                        (hit.Outward.x == 0 ? 0 : 90) + (random.Next(2) * 180) + Range(-11f, 11f), .44f);
                }
                // Split the footprint into lanes. A curtain of droplets should
                // break across its width rather than spring from each midpoint.
                for (int lane = -1; lane <= 1; lane += 2)
                {
                    Vector3 point = hit.Point + side * (lane * Range(.065f, .447f));
                    Vector3 velocity = hit.Outward * Range(.38f, 1.14f) + side * Range(-.17f, .17f) +
                        Vector3.up * (hot ? Range(1.89f, 2.98f) : Range(1.46f, 2.35f));
                    Emit(spray.System, point, velocity, tint, hot ? Range(.11f, .169f) : Range(.111f, .208f),
                        hot ? .55f : .49f, hot ? Range(-26f, 26f) : Range(-53f, 53f));
                }
            }
        }

        bool NearEyes(Vector3 point) => viewer == null || (viewer.position - point).sqrMagnitude < .25f;

        // The same event that plays the spatial pop adds an extra shower at
        // that exact landing edge. Reduced effects leave the sound independent.
        public void EmitSparkBurst(CascadeImpact hit)
        {
            if (reduced || !isActiveAndEnabled || sparks.Hits == null || sparks.System == null ||
                hit.Family != FluidFamily.Emberflow || NearEyes(hit.Point)) return;
            Vector3 side = Vector3.Cross(hit.Outward, Vector3.up);
            Vector3 point = hit.Point + Vector3.up * .045f;
            for (int i = 0; i < 5; i++)
            {
                var velocity = hit.Outward * Range(.68f, 1.60f) + side * Range(-.61f, .61f) +
                    Vector3.up * Range(2.3f, 3.66f);
                Emit(sparks.System, point, velocity, new Color(1f, Range(.87f, 1f), .66f),
                    Range(.113f, .178f), Range(.52f, .74f), Range(-30f, 30f), 1.23f);
            }
        }
    }
}
