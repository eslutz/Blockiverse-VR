// Runtime-created fallback hands and remote bodies use the same opaque URP pass.
Shader "Blockiverse/Tracked Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Palette", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _Smoothness("Smoothness", Range(0,1)) = 0.5
        _Metallic("Metallic", Range(0,1)) = 0
        [HDR] _EmissionColor("Local light", Color) = (0,0,0,0)
        [HideInInspector] _EmissionMap("Emission", 2D) = "white" {}
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "UniversalMaterialType"="Lit" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment LitPassFragment
            #pragma multi_compile_instancing
            // Keep the same material layout and resource bindings when the
            // hand-light driver enables the per-palm property block.
            #pragma dynamic_branch_local _ _EMISSION
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX
            #pragma dynamic_branch _ FOG_LINEAR FOG_EXP FOG_EXP2

            // Mobile Forward switches the global pixel-light keyword at zero
            // visible lights. Keep URP's per-object loop in the same program
            // across the last lamp. GetAdditionalLightsCount() returns zero
            // when no lights are visible. Keep both fog curves dynamic too.
            #if !defined(_ADDITIONAL_LIGHTS_VERTEX)
                #define _ADDITIONAL_LIGHTS 1
            #endif
            #define _FOG_ANALYTIC 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/SHADOWCASTER"
        UsePass "Universal Render Pipeline/Lit/DEPTHONLY"
        UsePass "Universal Render Pipeline/Lit/DEPTHNORMALS"
        UsePass "Universal Render Pipeline/Lit/MOTIONVECTORS"
        UsePass "Universal Render Pipeline/Lit/XRMOTIONVECTORS"
    }
}
