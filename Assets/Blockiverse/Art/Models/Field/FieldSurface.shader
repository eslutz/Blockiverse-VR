Shader "Blockiverse/Field Surface"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Paint", 2D) = "white" {}
        _LocalPool("Signed pool", Range(-1, 1)) = 0
        _Exposure ("Local exposure", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "FieldLight"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            // Use URP's dynamic fog path so entering water does not require a new
            // graphics pipeline for every combination of shadows and visible materials.
            #pragma dynamic_branch _ FOG_LINEAR FOG_EXP FOG_EXP2
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Assets/Blockiverse/Shaders/BlockiverseSurfaceLighting.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half _Exposure;
                half _LocalPool;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 paint : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 paint : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half3 viewWS : TEXCOORD3;
                half fog : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.uv = v.uv;
                o.paint = v.paint;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewWS = GetWorldSpaceNormalizeViewDir(world);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half3 Pigment(half3 color)
            {
                #ifdef UNITY_COLORSPACE_GAMMA
                    return color;
                #else
                    return SRGBToLinear(color);
                #endif
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // All vertices on a triangle have the same surface tag. A single draw
                // covers the fur, fabric, skin, polished metal and light-emitting details.
                half tag = i.paint.a * 255.0h;
                half3 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb * Pigment(i.paint.rgb);

                half3 n = normalize(i.normalWS);
                half3 v = normalize(i.viewWS);
                Light key = GetMainLight();
                half3 l = key.direction;
                half3 h = SafeNormalize(l + v);
                half skin = step(10.0h, tag) * (1.0h - step(52.0h,tag));
                half metallic = step(160.0h,tag);
                half glass = step(202.0h,tag);
                half lit = saturate(dot(n,l) * (.64h - skin * .17h) + (.36h + skin * .17h));
                half rim = 1.0h - saturate(dot(n,v));
                rim *= rim;
                half3 keyColor = min(key.color,half3(1.2h,1.16h,1.12h));
                half3 light = PigmentLighting(n, lit * keyColor * .703h, _Exposure, _LocalPool);

                half shine = saturate(dot(n,h));
                half s2 = shine*shine;
                half s8 = s2*s2*s2*s2;
                half s32 = s8*s8*s8*s8;
                half sheen = step(70.0h,tag) * (1.0h-metallic);
                half3 glint = s32 * (.005h + .008h*skin + .021h*sheen)
                    + metallic * (s8*.11h + s32*s32*.71h) * lerp(sqrt(albedo),1.0h,.39h);
                half3 edge = rim * (half3(.057h,.078h,.106h) + metallic*.12h) * (.3h+.7h*lit);
                half3 color = albedo * (light + glass*.17h)
                    + (glint*keyColor + edge)*saturate(light);
                color = lerp(color,albedo*1.49h,step(240.0h,tag));
                return half4(MixFog(color,i.fog),1);
            }
            ENDHLSL
        }
        // Reuse URP's opaque caster on the existing shadow atlas. The presenter
        // enables this for a small, distance-ranked set of nearby actors.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Exposure;
                half _LocalPool;
            CBUFFER_END
            ENDHLSL
        }
    }
}
