// Both forked ribbons and the ground glow share this additive pass.
// Preserve framebuffer alpha for XR composition. An opaque unlit variant
// would drop the ramp's alpha and reveal the entire impact quad.
Shader "Blockiverse/Lightning"
{
    Properties
    {
        [NoScaleOffset] _Ramp("Channel profile", 2D) = "white" {}
        _Opacity("Intensity", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "Lightning"
            Blend One One
            ColorMask RGB
            ZWrite Off
            ZTest LEqual
            Cull Off
            HLSLPROGRAM
            // The first frame is most of a strike. Keep this tiny pass out of
            // the Editor's cyan stand-in path when an XR variant is first seen.
            #pragma editor_sync_compilation
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Ramp);
            SAMPLER(sampler_Ramp);
            CBUFFER_START(UnityPerMaterial)
                half _Opacity;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                // Ribbon v is 0..1. The glow uses 2..3, centred at the
                // struck block. A radial falloff vanishes on every free edge.
                half4 profile = SAMPLE_TEXTURE2D(_Ramp, sampler_Ramp, half2(input.uv.x, .5h));
                half2 offset = half2(input.uv.x * 2.h - 1.h, input.uv.y - 2.h);
                half falloff = saturate(1.h - dot(offset, offset));
                half3 glow = half3(.36h, .62h, 1.h) * (.65h * falloff * falloff * falloff);
                half3 light = lerp(profile.rgb * profile.a, glow, step(1.5h, input.uv.y));
                return half4(light * _Opacity, 0);
            }
            ENDHLSL
        }
    }
}
