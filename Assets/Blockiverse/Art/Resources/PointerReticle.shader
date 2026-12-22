Shader "Blockiverse/Pointer Reticle"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Overlay+100" }
        Pass
        {
            Name "Pointer"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 mark : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 mark : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.mark = v.mark;
                return o;
            }

            // Signed distance in a unit disc. The four shapes are distinguishable
            // without colour, and share the reticle's high-contrast backing.
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = i.mark.xy;
                float radius = length(p);
                float edge = max(.01, fwidth(radius) * .5);
                float ink = radius - .63;
                half3 tint = 1;
                if (i.mark.z > .5 && i.mark.z < 1.5) // heart
                {
                    ink = length(float2(abs(p.x) - .26, p.y - .15)) - .32;
                    ink = min(ink, max(abs(p.x) - (p.y + .58) * .9, p.y));
                    tint = half3(1, .18, .13);
                }
                else if (i.mark.z > 1.5 && i.mark.z < 2.5) // fruit and leaf
                {
                    ink = min(length(float2(p.x, p.y + .13)) - .43,
                              length(float2(p.x - .14, p.y - .47)) - .17);
                    tint = half3(1, .55, .10);
                }
                else if (i.mark.z > 2.5 && i.mark.z < 3.5) // droplet
                {
                    ink = min(length(float2(p.x, p.y + .21)) - .37,
                              max(abs(p.x) + .48 * p.y - .31, -.23 - p.y));
                    tint = half3(.16, .68, 1);
                }
                else if (i.mark.z > 3.5) // lightning
                {
                    float x = p.x - .56 * p.y;
                    ink = min(max(abs(x + .13) + .17 * p.y - .24, max(-.09 - p.y, p.y - .63)),
                              max(abs(x - .13) - .17 * p.y - .24, max(p.y - .09, -.63 - p.y)));
                    tint = half3(.6, .97, .25);
                }
                half3 paint = lerp(tint, half3(.007, .015, .02), smoothstep(-edge, edge, ink));
                return half4(paint, 1 - smoothstep(.9 - edge, .9 + edge, radius));
            }
            ENDHLSL
        }
    }
}
