Shader "Blockiverse/Living Palette"
{
    Properties
    {
        _LocalPool("Signed pool", Range(-1, 1)) = 0
        _Exposure("Local exposure", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "FieldLight"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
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

            CBUFFER_START(UnityPerMaterial)
                half _Exposure;
                half _LocalPool;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 paint : COLOR;
                half2 shade : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 lit : COLOR;
                half fog : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                half3 normal = TransformObjectToWorldNormal(v.normalOS);
                Light key = GetMainLight();
                half warmth = saturate(dot(normal,key.direction) * .55h + .45h);
                half rim = 1.0h - saturate(dot(normal, GetWorldSpaceNormalizeViewDir(positionWS)));
                rim *= rim;
                half sky = saturate(_Exposure - v.shade.x);
                half3 direct = warmth * min(key.color, half3(1.2h,1.15h,1.1h)) * .72h;
                half3 light = PigmentLighting(normal, direct, sky, _LocalPool + v.shade.y);
                half3 pigment = v.paint.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment = SRGBToLinear(pigment);
                #endif
                o.lit = pigment * (light + (1.0h-v.paint.a)*1.35h) + half3(.06h,.08h,.10h)*rim*light;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                return half4(MixFog(i.lit, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
