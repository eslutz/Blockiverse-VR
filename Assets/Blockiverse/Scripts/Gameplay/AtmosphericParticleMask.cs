using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Small white alpha masks for the shared URP particle material. Built
    // once per active emitter and released with it. Mips keep fine edges
    // stable across the much wider range of distances in stereo.
    static class AtmosphericParticleMask
    {
        public enum Shape { Bubble, Drop, Ripple, Mist, Flame, Foam, Froth, Cinder }

        public static Texture2D Create(Shape shape)
        {
            // EditMode asset validation configures renderers before any
            // runtime lifecycle events. Avoid allocating an unowned native texture.
            if (!Application.isPlaying)
                return Texture2D.whiteTexture;

            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = $"Blockiverse {shape}",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + .5f) * (2f / size) - 1f;
                float v = (y + .5f) * (2f / size) - 1f;
                pixels[y * size + x] = shape == Shape.Cinder
                    ? Cinder(u, v) : new Color(1f, 1f, 1f, Alpha(shape, u, v));
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        static Color Cinder(float u, float v)
        {
            // A cooling, oxidized skin reads against the brightest liquid.
            // A white core keeps the same fragment visible against basalt.
            float rim = Mathf.Max(Mathf.Abs(u) * 1.38f + v * .13f,
                Mathf.Abs(v) + Mathf.Abs(u) * .43f);
            Color tint = rim < .54f ? new Color(1, 1, .95f) :
                rim < .68f ? new Color(1, .40f, .055f) : new Color(.16f, .027f, .019f);
            tint.a = Mathf.Clamp01(14f * (.92f - rim));
            return tint;
        }

        static float Alpha(Shape shape, float u, float v)
        {
            if (shape == Shape.Flame)
            {
                // A squat foot tapering into a bent wick. Keep a soft one-texel
                // edge on the voxel silhouette to suppress distant shimmer.
                float height = (v + 1f) * .5f;
                float halfWidth = Mathf.Min(.83f * (1f - height * height), .17f + 2.9f * height);
                float centre = .24f * height * height - .07f;
                return Mathf.Clamp01(10f * (halfWidth - Mathf.Abs(u - centre))) *
                    Mathf.Clamp01(height * 15f);
            }
            if (shape == Shape.Drop)
            {
                float profile = Mathf.Clamp01(1f - (u * u + v * v));
                return profile * profile;
            }

            // Octagonal highlights echo the voxel surfaces.
            float r = Mathf.Max(Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)), (Mathf.Abs(u) + Mathf.Abs(v)) * .7071f);
            if (shape == Shape.Mist)
                return Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.20f, .97f, r));

            if (shape == Shape.Ripple)
            {
                float crest = Mathf.SmoothStep(1f, 0f, Mathf.Abs(r - .81f) / .17f);
                float wake = Mathf.SmoothStep(1f, 0f, Mathf.Abs(r - .53f) / .12f);
                return crest * (.78f + .22f * v) + wake * .18f;
            }
            if (shape == Shape.Froth)
            {
                // Broken patches of whitewater. All noise is evaluated once on
                // a tiny mask, with no extra shader pass on the water itself.
                float lobes = Mathf.PerlinNoise(7.7f + u * 4.5f, 22f + v * 2.7f);
                float flecks = Mathf.PerlinNoise(9f + u * 13f, 4.7f + v * 8.5f);
                float edge = Mathf.Clamp01((.96f - r) * 8f);
                float churn = lobes * .57f + flecks * .43f - .22f * r;
                return edge * (.10f + .82f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.24f, .44f, churn)));
            }
            if (shape == Shape.Foam)
            {
                // A short, irregular fan and a small detached droplet. Each
                // is tilted with its own initial direction of travel.
                float bias = u - .2f * v;
                float blade = Mathf.Clamp01(6f * (.49f - Mathf.Abs(bias) - .28f * Mathf.Abs(v)));
                float taper = Mathf.Clamp01(7f * (.87f - Mathf.Abs(v + .04f)));
                float fleck = Mathf.Clamp01(1.4f - 36f * ((u + .51f) * (u + .51f) + (v - .49f) * (v - .49f)));
                return Mathf.Clamp01(blade * taper * (.84f + .15f * v) + fleck);
            }

            float ring = Mathf.Clamp01(1f - Mathf.Abs(r - .81f) / .16f);
            float glint = Mathf.Clamp01(1.4f - 32f * ((u + .32f) * (u + .32f) + (v - .44f) * (v - .44f)));
            float caustic = Mathf.Clamp01(1f - Mathf.Abs(r - .64f) / .08f) *
                Mathf.Clamp01(-v - .18f + u * .28f);
            return r > .97f ? 0f : Mathf.Clamp01(.065f + ring * (.72f + v * .26f) + glint + caustic);
        }

        public static void Release(Texture2D mask)
        {
            if (mask == null || mask == Texture2D.whiteTexture)
                return;

            if (Application.isPlaying)
                Object.Destroy(mask);
            else
                Object.DestroyImmediate(mask);
        }
    }
}
