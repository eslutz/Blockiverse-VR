// The sky the day/night cycle actually owns.
//
// The project shipped Unity's stock Skybox/Procedural, whose only scene input is the direction of
// RenderSettings.sun. Blockiverse uses ONE directional light for both sun and moon and rotates it
// to come from overhead at night so the ground stays lit -- so that skybox saw a light above the
// horizon at midnight and dutifully drew a noon sky behind a night-lit world. It also had nowhere
// to put clouds, which is why every weather state changed the light and left the sky untouched.
//
// Everything here is driven from BlockiverseLightingCycleController, in the same LateUpdate pass
// that already owns the sun, the ambient and the fog.
Shader "Blockiverse/Sky"
{
    Properties
    {
        _ZenithColor("Zenith Color", Color) = (0.16, 0.33, 0.62, 1)
        _HorizonColor("Horizon Color", Color) = (0.62, 0.74, 0.88, 1)
        _GroundColor("Ground Color", Color) = (0.14, 0.15, 0.17, 1)
        _HorizonSharpness("Horizon Sharpness", Range(0.5, 8)) = 2.2

        [HideInInspector] _LunarLight("Lunar Light", Vector) = (0, 0, 0, 1)
        _SunDirection("Sun Direction", Vector) = (0, 1, 0, 0)
        _SunColor("Sun Color", Color) = (1, 0.96, 0.86, 1)
        _SunSize("Sun Size", Range(0.9, 0.9999)) = 0.9975
        _SunGlow("Sun Glow", Range(0, 200)) = 40

        _StarVisibility("Star Visibility", Range(0, 1)) = 0
        _CloudColor("Cloud Color", Color) = (1, 1, 1, 1)
        _CloudCoverage("Cloud Coverage", Range(0, 1)) = 0
        _CloudScale("Cloud Scale", Range(0.2, 8)) = 2.2
        _CloudScroll("Cloud Scroll", Vector) = (0, 0, 0, 0)
        _CloudSoftness("Cloud Softness", Range(0.01, 0.6)) = 0.22
    }

    SubShader
    {
        // Background queue, depth-test off: standard skybox state. It shades only the pixels
        // opaque geometry did not already cover, so the cloud noise below is paid for sky only.
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest LEqual

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 directionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half _HorizonSharpness;
                float4 _SunDirection;
                float4 _LunarLight;
                half4 _SunColor;
                float _SunSize;
                half _SunGlow;
                half _StarVisibility;
                half4 _CloudColor;
                half _CloudCoverage;
                half _CloudScale;
                float4 _CloudScroll;
                half _CloudSoftness;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.directionWS = input.positionOS.xyz;
                return output;
            }

            // Cheap hash-based value noise. Generated rather than sampled from a texture on
            // purpose: a cloud texture would mean a new authored art asset plus its whole
            // validation tail, and this project generates everything else it draws.
            // 127.1 / 311.7 are the constants from the SINE hash idiom
            // frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453), where they live inside a dot
            // product before a sin. Dropped into a frac-multiply hash instead, only the FRACTIONAL
            // part of each multiplier survives -- and ValueNoise only ever calls this on integer
            // lattice points (i = floor(p)), so frac(n * 127.1) == frac(n * 0.1) and
            // frac(n * 311.7) == frac(n * 0.7). Both are near-exact tenths, so the field very
            // nearly repeated every 10 units on both axes, and `frac(p.x * p.y)` is symmetric in x
            // and y, which mirrored the tile across its diagonal on top of that.
            //
            // Measured in float32 over a 60x60 lattice: 715 distinct values out of 3600, with
            // 180 of 400 cells matching under a +10 shift. That is the tiled sky with repeating
            // motifs and diagonal seams. A correct hash gives 3600 of 3600.
            //
            // This is Dave Hoskins' hash12: three decorrelated irrational-ish multipliers, mixed
            // through a dot product so no single axis can dominate the result.
            float Hash2(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float a = Hash2(i);
                float b = Hash2(i + float2(1, 0));
                float c = Hash2(i + float2(0, 1));
                float d = Hash2(i + float2(1, 1));

                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Two octaves. Enough to read as cloud rather than as a blob, cheap enough that the
            // sky stays a trivial fragment on a tile GPU.
            float CloudNoise(float2 p)
            {
                return ValueNoise(p) * 0.65 + ValueNoise(p * 2.17 + 41.3) * 0.35;
            }

            // Equal area upper hemisphere. Project the same world direction in both
            // eyes. Static centres and pixel-footprint filtering avoid twinkle.
            half3 Stars(float3 dir)
            {
                float2 uv = dir.xz * (32.0 * rsqrt(1.0 + max(0.0, dir.y)));
                float2 cell = floor(uv);
                float seed = Hash2(cell);
                float2 centre = .22 + .56 * frac(seed * float2(175.13, 23.72));
                float2 local = frac(uv) - centre;
                float size = lerp(.026, .057, frac(seed * 87.51));
                float pixel = clamp(max(fwidth(uv.x), fwidth(uv.y)), .005, .16);
                float alpha = 1.0 - smoothstep(size - .62 * pixel, size + .62 * pixel, length(local));
                float fade = smoothstep(.035, .32, dir.y) * step(.82, seed);
                half3 tint = lerp(half3(.50h, .68h, 1.0h), half3(1.0h, .90h, .72h), frac(seed * 51.3));
                return tint * (half)(alpha * fade * lerp(.27, .88, frac(seed * 12.3)));
            }

            float4 _BlockiverseMoonHalo;

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 dir = normalize(input.directionWS);

                // Gradient. The sharpness term keeps the horizon a band rather than a linear
                // wash, which is what makes it read as atmosphere.
                half up = saturate(dir.y);
                half sky = pow(up, 1.0h / max(_HorizonSharpness, 0.001h));
                half3 color = lerp(_HorizonColor.rgb, _ZenithColor.rgb, sky);

                // Below the horizon. Blended rather than hard-cut so the seam is not a visible
                // line when the player looks down off a cliff.
                half below = saturate(-dir.y * 6.0h);
                color = lerp(color, _GroundColor.rgb, below);

                // Sun or moon disk, plus a glow that keeps a low sun from looking pasted on.
                // Keep the small angular radius in float on mobile. On a
                // mediump dot product the crescent breaks into visible steps.
                float alignment = saturate(dot(dir, normalize(_SunDirection.xyz)));
                // A fixed percentage of the radius blurs a wider band in the
                // high-density centre of the eye and erases part of a full moon.
                // Filter the limb over roughly one projected pixel in either eye.
                float limb = clamp(.8 * fwidth(alignment), 1e-6, .25 * (1.0 - _SunSize));
                half disk = smoothstep(_SunSize, _SunSize + limb, alignment);
                float haze = smoothstep(.05, .65, _CloudCoverage);
                half glow = pow(alignment, max(_SunGlow, 1.0h) * lerp(7.0, 1.6, haze)) * lerp(.17h, .32h, haze);
                half3 diskTint = half3(1.12h, .92h, .65h);
                half lit = 1.0h;
                UNITY_BRANCH
                if (_SunDirection.w > .5)
                {
                    // One angular silhouette for every phase, including full.
                    // Only the lighting within it moves with the terminator.
                    diskTint = half3(.75h, .85h, 1.0h);
                    glow *= saturate(.5 * (_LunarLight.w + 1.0));
                    if (alignment > _SunSize)
                    {
                        float radiusSq = max(1e-6, 1.0 - _SunSize * _SunSize);
                        float r2 = (1.0 - alignment * alignment) / radiusSq;
                        float side = dot(dir, _LunarLight.xyz) * rsqrt(radiusSq);
                        float normalLight = side + _LunarLight.w * sqrt(saturate(1.0 - r2));
                        // Earthshine keeps the unlit limb faintly legible, even at new moon.
                        lit = lerp(.12h, 1.0h, smoothstep(-.055, .055, normalLight));
                        // Surface markings shade the disc, never the surrounding halo.
                        float3 local = (dir - normalize(_SunDirection.xyz)) * rsqrt(radiusSq);
                        float basins = sin(7 * local.x + 3 * local.y) * sin(6 * local.z - 5 * local.y);
                        lit *= 1.0h - .13h * smoothstep(.16, .61, basins);
                    }
                }
                color += _SunColor.rgb * diskTint * (disk * lit + glow);

                UNITY_BRANCH
                if (_StarVisibility > .001h)
                    color += Stars(dir) * (_StarVisibility * (1.0h - disk));

                // Clouds, on the visible hemisphere only. Direction is projected onto a plane
                // overhead, so they converge toward the horizon the way a real cloud deck does
                // rather than sliding across the sky at a constant rate.
                UNITY_BRANCH
                if (_CloudCoverage > 0.001h)
                {
                    float horizon = max(dir.y, 0.08);
                    float2 planar = (dir.xz / horizon) * _CloudScale + _CloudScroll.xy;

                    float density = CloudNoise(planar);

                    // Coverage drives a THRESHOLD, not an opacity: at low coverage a few small
                    // clouds appear, and as it rises they grow and join up. Fading a full-sky
                    // sheet in and out instead would read as haze, not weather.
                    half threshold = 1.0h - _CloudCoverage;
                    half amount = smoothstep(threshold, threshold + _CloudSoftness, (half)density);

                    // Faded out near the horizon, where the projection stretches the noise into
                    // streaks and where terrain and fog would occlude a real deck anyway.
                    // Fade must reach ZERO by the projection clamp above (dir.y = 0.08), or the
                    // frozen smear at the clamp stays visible as a hard band of streaks along the
                    // horizon. saturate(dir.y * 4) is still 0.32 there, which is what drew the
                    // picket fence. Remap so the fade starts at the clamp and eases in.
                    half horizonFade = saturate((dir.y - 0.08h) * 5.0h);
                    amount *= horizonFade * horizonFade * (3.0h - 2.0h * horizonFade);

                    color = lerp(color, _CloudColor.rgb, amount * _CloudColor.a);
                }

                // Earthshine preserves the silhouette at new moon. The soft
                // halo remains after the veil, including at complete coverage.
                float moon = _BlockiverseMoonHalo.w;
                half halo = smoothstep(.95, 1.0, alignment);
                color += half3(.12h, .17h, .27h) * moon * halo * halo;
                return half4(color, 1.0h);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
