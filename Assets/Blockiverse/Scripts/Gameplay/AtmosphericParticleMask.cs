using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Small white alpha masks for the shared URP particle material. Built
    // once per active emitter and released with it. Mips keep fine edges
    // stable across the much wider range of distances in stereo.
    static class AtmosphericParticleMask
    {
        public enum Shape { Bubble, Drop, Ripple, Mist }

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
                pixels[y * size + x] = new Color(1f, 1f, 1f, Alpha(shape, u, v));
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        static float Alpha(Shape shape, float u, float v)
        {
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
                return Mathf.Clamp01(1f - Mathf.Abs(r - .86f) / .115f);

            float ring = Mathf.Clamp01(1f - Mathf.Abs(r - .81f) / .16f);
            float glint = Mathf.Clamp01(1.4f - 32f * ((u + .32f) * (u + .32f) + (v - .44f) * (v - .44f)));
            return r > .97f ? 0f : Mathf.Clamp01(.08f + ring * (.72f + v * .20f) + glint);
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
