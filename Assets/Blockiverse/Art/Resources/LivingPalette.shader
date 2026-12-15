Shader "Blockiverse/Living Palette"
{
    Properties
    {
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
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Exposure;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 paint : COLOR;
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
                half3 bounce = lerp(half3(.23h,.19h,.18h), half3(.52h,.57h,.69h), normal.y*.5h+.5h);
                half3 daylight = bounce + warmth * min(key.color, half3(1.2h,1.15h,1.1h)) * .72h;
                half3 light = lerp(half3(.045h,.07h,.12h), daylight, _Exposure);
                half3 pigment = v.paint.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    pigment = SRGBToLinear(pigment);
                #endif
                o.lit = pigment * (light + (1.0h-v.paint.a)*1.35h) + half3(.06h,.08h,.10h)*rim*(.25h+_Exposure);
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
