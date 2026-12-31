Shader "Blockiverse/Voxel Lit"
{
    Properties
    {
        _BaseMap("Base Map", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        // Minimum sky exposure. 0 = a sealed room or deep tunnel with no emitter is truly dark;
        // raise (e.g. 0.01) for a faint "eyes adjusted" floor if true black proves unplayable.
        [HideInInspector] _TerrainHorizon("Terrain fade start squared and reciprocal span", Vector) = (0,0,0,0)
        [HideInInspector] _MovingLight("Sky blocked and signed pool", Vector) = (0,0,0,0)
        _BakedLightFloor("Baked Light Floor", Range(0, 1)) = 0.0
        // Scales realtime punctual contribution so a cluster of glowwicks does not clip to white.
        _AdditionalLightScale("Additional Light Scale", Range(0, 2)) = 1.0
        // How brightly an emitter block renders its own faces regardless of surrounding light.
        _SelfEmissionStrength("Self Emission Strength", Range(0, 2)) = 1.0

        // Per-family water look, selected per vertex from the fluid mesh's UV1 channel.
        // Unused by the opaque terrain material.
        [HideInInspector] _FluidAtlasGrid("Tile count and usable span", Vector) = (16, 10, 0.66145833, 0.66145833)
        _TintFreshwater("Freshwater Tint", Color) = (0.72, 0.92, 1.00, 0.72)
        _TintBrine("Brine Tint", Color) = (0.68, 0.92, 0.90, 0.78)
        _TintEmberflow("Emberflow Tint", Color) = (1.00, 0.86, 0.72, 1.00)
        // x = dip amplitude (blocks), y = spatial frequency (rad/block),
        // z = time speed (rad/s), w = normal amplification (visual slope multiplier).
        // x must never exceed VoxelWorldRenderer.MaxWaveDipMeters * 0.5, or troughs fall outside
        // the padded mesh bounds and pop at the edge of vision.
        //
        // WATER FAMILIES SHARE ONE WAVE. Freshwater and brine are both water, and Eric's ruling
        // (2026-08-24) is that they may look different but must MOVE the same: two bodies meeting
        // mid-surface with different frequency and speed read as a seam, because the eye tracks
        // motion far more readily than tint. Brine previously ran at its own amplitude, frequency
        // and speed (0.020 / 1.05 / 0.90), which also left its mean surface 5 mm proud of
        // freshwater â€” the levelling bias in BlockiverseVoxelLitInput.hlsl was added to hide that,
        // and with identical amplitudes it is now a no-op between these two. It stays, because it
        // is what keeps ANY future family from stepping against the others.
        //
        // Emberflow deliberately does NOT join them. It is molten rock, not water; barely moving
        // is the point, and it never shares a shoreline with a lake in a way that would show a
        // seam. Per-family TINT (above) is untouched â€” the look was never the complaint.
        _WaveFreshwater("Freshwater Wave", Vector) = (0.070, 1.14, 1.56, 3.25)
        _WaveBrine("Brine Wave", Vector) = (0.070, 1.14, 1.56, 3.25)
        _WaveEmberflow("Emberflow Wave", Vector) = (0.012, 0.45, 0.22, 3.0)
        _WaterSpecularStrength("Water Specular Strength", Range(0, 2)) = 0.35

        // Material-driven surface state (the URP Lit pattern). Defaults are OPAQUE, so terrain
        // is unaffected; BlockVisualAtlas.CreateFluidMaterial overrides them for water.
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        [HideInInspector] _Cull("__cull", Float) = 2.0

        // Alpha-cutout threshold, read only when _BLOCKIVERSE_CUTOUT is enabled by
        // BlockVisualAtlas.CreateCutoutMaterial. Terrain never enables the keyword.
        _Cutoff("Alpha Cutoff", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            // Opaque by default; the water material drives these to alpha blending. ZWrite stays
            // ON for water so a FARTHER fluid fragment can never paint over a nearer one -- the
            // sort flip that reads as a far bank sliding on top of the near surface, both between
            // chunks as the head turns and inside one fluid mesh, where a top face and a far wall
            // are submitted in voxel-traversal order rather than depth order.
            //
            // It does NOT make the blending order-independent. When the farther fragment happens
            // to be submitted first it blends and writes depth, and the nearer one then blends
            // over it, so that patch carries two layers of tint instead of one and reads slightly
            // denser; submitted the other way round the far fragment is depth-rejected and only
            // one layer lands. Triangle order is fixed by the voxel scan, so which of the two you
            // get depends on where you are standing. Removing that residue needs a depth-primed
            // second pass over fluid geometry (ColorMask 0 + ZWrite, then ZTest Equal with ZWrite
            // off) or per-frame sorting; both cost an extra pass, so they wait on the device
            // capture that can actually price them.
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]

            HLSLPROGRAM
            // 3.5 guarantees the loop/indexing features the clustered light path relies on.
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            // URP 17.5 lighting keywords, names taken from URP's own Shaders/Lit.shader.
            // _MAIN_LIGHT_SHADOWS_SCREEN is deliberately omitted: it only applies with the
            // ScreenSpaceShadows renderer feature, and this project's renderer feature list is empty.
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            // On mobile XR, URP switches off pixel lights and their shadow atlas as
            // the last lamp and last caster leave view. Keep those frame-wide switches
            // out of the graphics pipeline key. Only vertex lighting changes the layout.
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX
            #pragma dynamic_branch _ _ADDITIONAL_LIGHTS
            #pragma dynamic_branch _ _ADDITIONAL_LIGHT_SHADOWS
            // Soft shadows are a four-way keyword set in URP 17.5; declaring only _SHADOWS_SOFT
            // silently falls back to hard shadows whenever the asset picks Low/Medium/High.
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            // _FORWARD_PLUS was deprecated in URP 6.1; Core.hlsl derives USE_CLUSTER_LIGHT_LOOP
            // from this keyword and the LIGHT_LOOP_* macros switch on it.
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            // Quest-only fast paths that ship in URP 17.5. There are no spot lights in this game,
            // so the angle-attenuation branch is pure waste on device.
            #if defined(UNITY_PLATFORM_META_QUEST)
                #pragma multi_compile _ META_QUEST_LIGHTUNROLL
                #pragma multi_compile _ META_QUEST_NO_SPOTLIGHTS_LIGHT_LOOP
            #endif

            // Use URP's dynamic fog path so entering water does not require a new
            // graphics pipeline for every combination of shadows and visible materials.
            #pragma dynamic_branch _ FOG_LINEAR FOG_EXP FOG_EXP2
            // Required for OpenXR single-pass instanced/multiview stereo to resolve the per-eye
            // matrices and, once additional lights land, the per-eye light cluster.
            #pragma multi_compile_instancing

            // multi_compile_local, NOT shader_feature_local: no material ASSET in the build
            // references this shader (BlockVisualAtlas swaps it in at runtime), so a
            // shader_feature variant would be stripped from the Android player and water would
            // render as opaque terrain on device while looking correct in the editor.
            //
            // Water, cutout, sky and glass share ONE line, not independent keywords: they are
            // mutually exclusive (no material is more than one), so this compiles 5 variants
            // where separate multi_compile_local lines would compile 16.
            #pragma multi_compile_local _ _BLOCKIVERSE_WATER _BLOCKIVERSE_CUTOUT _BLOCKIVERSE_SKY _BLOCKIVERSE_GLASS
            // Faces that touch water. A separate axis because solid, cutout and glass faces can
            // all be submerged. Never fold this into dry terrain: on Quest 3 the extra attribute,
            // interpolator and branch cost 4 to 7 ms a frame over every loaded triangle.
            #pragma multi_compile_local _ _BLOCKIVERSE_SUBMERGED _BLOCKIVERSE_DISTANT
            // DistantChunkMesh: joined faces that repeat their tile, solid leaves and solid water.
            // It is only used beyond the reach of shadows and lamps, so it samples neither.

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "BlockiverseVoxelLitInput.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            // Per-world medium. RGB is in linear light, W is extinction per metre.
            #include "BlockiverseSurfaceLighting.hlsl"
            float4 _BlockiverseAir;
            float4 _BlockiverseFreshwater;
            float4 _BlockiverseBrine;
            float4 _BlockiverseEyeWater; // x: metres below the surface, y: blended extinction

            float4 _BlockiverseMoonHalo; // xyz direction toward the moon, w phase and night strength

            float WaterOpticalDepth(float wet, float density, float deepest)
            {
                // Use the deepest endpoint to ease extinction through the
                // first four metres. Long rays and deep water still attenuate.
                return density * wet * lerp(0.18, 1.0, smoothstep(0.0, 4.0, deepest));
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                #if defined(_BLOCKIVERSE_DISTANT)
                    float4 normalOS : NORMAL; // w = fluid family / 4, or (-1 - family) / 4 inside a lake.
                    float2 tile : TEXCOORD1;  // The tile's lower corner in the atlas.
                #else
                    float3 normalOS : NORMAL;
                #endif
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                #if defined(_BLOCKIVERSE_DISTANT)
                #elif defined(_BLOCKIVERSE_WATER)
                    // ChunkMeshBuilder.AddFluidFace: x = surface mask (1 on emitted +Y faces),
                    // y = FluidFamily index.
                    float2 fluidData : TEXCOORD1;
                #elif defined(_BLOCKIVERSE_SUBMERGED)
                    float2 waterContact : TEXCOORD1;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 color : COLOR;
                #if defined(_BLOCKIVERSE_SUBMERGED) && !defined(_BLOCKIVERSE_WATER) && !defined(_BLOCKIVERSE_SKY)
                    float3 fogCoord : TEXCOORD3;
                #else
                    float2 fogCoord : TEXCOORD3;
                #endif
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    half3 vertexLighting : TEXCOORD4;
                #endif
                #if defined(_BLOCKIVERSE_WATER)
                    float4 waterTint : TEXCOORD5;
                    // Tile centre, surface mask and molten family flag.
                    float4 fluid : TEXCOORD6;
                    #if defined(_BLOCKIVERSE_DISTANT)
                        half3 deep : TEXCOORD7;
                    #endif
                #elif defined(_BLOCKIVERSE_DISTANT)
                    float2 tile : TEXCOORD5;
                #elif defined(_BLOCKIVERSE_SUBMERGED)
                    half4 mediumFog : TEXCOORD5;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS.xyz);
                float3 normalWS = normalInputs.normalWS;

                #if defined(_BLOCKIVERSE_WATER)
                    #if defined(_BLOCKIVERSE_DISTANT)
                        // Waves have faded out this far away.
                        float family = round(input.normalOS.w * 127.0 / 32.0);
                        float2 fluidData = float2(step(0.5, input.normalOS.y), family < 0.0 ? -1.0 - family : family);
                    #else
                        float2 fluidData = input.fluidData;
                    #endif
                    float mask = fluidData.x;
                    float4 wave = BlockiverseSelectFluidWave(fluidData.y);

                    // Displaced through the shared helper, byte for byte the same call the depth
                    // prime pass makes, so the depth this pass is tested against is the depth that
                    // pass wrote.
                    float3 positionWS = positionInputs.positionWS;
                    float stillY = positionWS.y;
                    float3 waveNormal = float3(0, 1, 0);
                    #if !defined(_BLOCKIVERSE_DISTANT)
                        BlockiverseApplyFluidWave(mask, wave, positionWS, waveNormal);
                    #endif

                    positionInputs.positionWS = positionWS;
                    positionInputs.positionCS = TransformWorldToHClip(positionWS);

                    // Gated on the baked normal as well as the mask: a masked vertex is not always
                    // part of a surface. The foot of a side wall standing on a lower surface is
                    // masked so it MOVES with that surface, but it is still part of a vertical
                    // face, and handing it an upward wave normal would shade the bottom of the
                    // wall as though it were lying flat.
                    float upFacing = step(0.5, normalWS.y);
                    float surfaceMask = mask * upFacing;
                    // Keep the downhill normal of a shallow stream. The two
                    // passes still displace identical world-space vertices.
                    float wall = 1.0 - step(0.5, abs(normalWS.y));
                    normalWS = normalize(normalWS + (waveNormal - float3(0, 1, 0)) * surfaceMask);

                    output.waterTint = BlockiverseSelectFluidTint(fluidData.y);
                    #if defined(_BLOCKIVERSE_DISTANT)
                        // The inside of a lake has no surface, only the colour of its depth.
                        if (family < 0.0) output.waterTint.a = 0.0;
                    #endif
                    // Value follows the displaced mesh on both sides of a
                    // crest, without an extra texture sample.
                    float heightDelta = positionWS.y - stillY;
                    output.waterTint.rgb *= 1.0 + (0.052 + heightDelta * 1.12) *
                        surfaceMask * (1.0 - step(1.5, fluidData.y));
                    // The gated mask, not the raw one: downstream this means "on an animated
                    // horizontal surface", which is what the highlight wants. A wall foot moves
                    // but must not glint.
                    float lava = step(1.5, fluidData.y);
                    #if defined(_BLOCKIVERSE_DISTANT)
                        output.deep = half3(fluidData.y > 0.5 ? _BlockiverseBrine.rgb : _BlockiverseFreshwater.rgb);
                    #endif
                    float2 grid = _FluidAtlasGrid.xy;
                    #if defined(_BLOCKIVERSE_DISTANT)
                        float2 tileCenter = floor(input.tile * grid) + 0.5;
                    #else
                        float2 tileCenter = floor(input.uv * grid) + 0.5;
                    #endif
                    output.fluid = float4(tileCenter / grid, surfaceMask, lava);

                    // One texture sample. Let the same wave that bends the
                    // surface refract its pattern. Face currents pass down
                    // whole columns with a much slower rate for viscous rock.
                    #if defined(_BLOCKIVERSE_DISTANT)
                        float2 local = input.uv;
                    #else
                        float2 local = (input.uv * grid - tileCenter) / _FluidAtlasGrid.zw + 0.5;
                    #endif
                    local += waveNormal.xz * lerp(0.16, 2.0, lava) * surfaceMask;
                    // Open water uses only the refracted coordinates. Reserve the
                    // extra oscillation for falling columns and molten crust.
                    output.uv = local;
                    UNITY_BRANCH
                    if (wall > 0.0 || lava > 0.0)
                    {
                        float phase = dot(positionWS, float3(0.77, 0.58, 0.56)) + _Time.y * lerp(1.19, 0.49, lava);
                        float swell, drift;
                        sincos(phase, swell, drift);
                        local += float2(swell, drift) * (0.064 * surfaceMask * lava);
                        float fall = _Time.y * lerp(0.59, 0.081, lava);
                        float2 column = float2(positionWS.y * lerp(0.37, 0.16, lava) + frac(fall * 0.5) * 2.0,
                                               (positionWS.x + positionWS.z) * 0.60 + 0.055 * swell);
                        output.uv = lerp(local, column, wall);
                    }
                #elif defined(_BLOCKIVERSE_DISTANT)
                    output.uv = input.uv;
                    output.tile = input.tile;
                #elif defined(_BLOCKIVERSE_GLASS)
                    output.uv = input.uv;
                #else
                    output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                #endif

                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = NormalizeNormalPerVertex(normalWS);
                output.color = input.color;
                // Lantern wick tag is 252/255 in the existing vertex colour stream.
                // Shimmer only the flame. The glass, room and gameplay light stay steady.
                #if !defined(_BLOCKIVERSE_WATER) && !defined(_BLOCKIVERSE_DISTANT)
                    UNITY_BRANCH
                    if (abs(input.color.b - .988h) < .002h)
                    {
                        float phase = _Time.y * 9.0 + dot(positionInputs.positionWS.xz, float2(.81, .57));
                        // Bend the tip in local space so the same flame works on
                        // tilted handheld models and in static terrain meshes.
                        float wave = sin(phase), flutter = sin(2.37 * phase);
                        float flex = input.color.a * input.color.a;
                        float3 sway = float3(.016 * wave, .009 * flutter, .011 * flutter) * flex;
                        output.positionWS += mul((float3x3)GetObjectToWorldMatrix(), sway);
                        output.positionCS = TransformWorldToHClip(output.positionWS);
                        output.color.a = 1.0h;
                        output.color.b = lerp(.995h, .86h + .08h * wave + .05h * flutter, input.color.a);
                    }
                #endif
                output.fogCoord.x = ComputeFogFactor(positionInputs.positionCS.z);
                // Match the horizontal disc of streamed columns in both eyes. Only terrain
                // materials opt in. Other users of the atlas keep their regular weather fog.
                float2 toEye = GetCameraPositionWS().xz - positionInputs.positionWS.xz;
                output.fogCoord.y = smoothstep(0.0, 1.0, (dot(toEye, toEye) - _TerrainHorizon.x) * _TerrainHorizon.y);
                #if !defined(_BLOCKIVERSE_SKY) && !defined(_BLOCKIVERSE_SUBMERGED)
                    // A bridge or dry support extends above the waterline.
                    // Use the distance to the exit plane, not full underwater
                    // fog on every vertex up to the far clip. URP expects the
                    // square root of base-two optical depth in exp2 mode.
                    if (_BlockiverseEyeWater.y > 0.0)
                    {
                        float3 ray = positionInputs.positionWS - GetCameraPositionWS();
                        float distanceWS = length(ray);
                        float depth = _BlockiverseEyeWater.x;
                        float wet = distanceWS * saturate(depth / max(0.0001, ray.y));
                        float optical = WaterOpticalDepth(wet, _BlockiverseEyeWater.y, depth - min(0.0, ray.y));
                        float air = _BlockiverseAir.w * max(0.0, distanceWS - wet);
                        output.fogCoord.x = sqrt(1.442695 * (air + optical * optical));
                    }
                #endif

                #if defined(_BLOCKIVERSE_SUBMERGED) && !defined(_BLOCKIVERSE_WATER) && !defined(_BLOCKIVERSE_SKY)
                    output.mediumFog.a = -1.0h;
                    output.fogCoord.z = 0;
                    if (input.waterContact.y > 0.5 && _BlockiverseFreshwater.w > 0.0)
                    {
                        // Scattering softens direct sun contrast at the receiver.
                        // Anchor it to the face depth, independent of eye position.
                        output.fogCoord.z = .32 * saturate((input.waterContact.x - positionInputs.positionWS.y) * .5);
                        // Intersect the ray from this face to this eye with its waterline.
                        // Only the portion below the surface contributes water extinction.
                        // No camera depth texture or extra pass is required on Quest.
                        float3 ray = GetCameraPositionWS() - positionInputs.positionWS;
                        float distanceWS = length(ray);
                        float lowerY = min(GetCameraPositionWS().y, positionInputs.positionWS.y);
                        float wet = distanceWS * saturate((input.waterContact.x - lowerY)
                            / max(0.0001, abs(ray.y)));
                        float4 water = input.waterContact.y > 1.5 ? _BlockiverseBrine : _BlockiverseFreshwater;
                        float optical = WaterOpticalDepth(wet, water.w, input.waterContact.x - lowerY);
                        float waterT = exp(-optical * optical);
                        float airT = exp(-_BlockiverseAir.w * (distanceWS - wet));
                        output.mediumFog.rgb = water.rgb * ((1.0 - waterT) * airT)
                            + _BlockiverseAir.rgb * (1.0 - airT);
                        output.mediumFog.a = waterT * airT;
                    }
                #endif

                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    // VertexLighting must run in the vertex stage â€” that is the whole point of the
                    // per-vertex path. The project ships Per Pixel, so this variant normally gets
                    // stripped; it exists so the shader still behaves if the pipeline is switched.
                    output.vertexLighting = VertexLighting(positionInputs.positionWS, output.normalWS);
                #endif

                return output;
            }

            // One occlusion term per light, never two. A light that owns a shadow slice resolves
            // occlusion from its own cube map -- 1024 atlas, six slices on a 4x4 grid, so 256 px
            // per cube face, about 4 cm at five metres. The baked emitterReach gate resolves it at
            // one metre, because VoxelLightSampler.SampleEmitterReach returns 0 or 1 and
            // ChunkMeshBuilder samples it once per face. Multiplying the two lets the 25x coarser
            // term zero the finer one wherever it is 0, which is what put a block-aligned step
            // through a real shadow.
            half PunctualOcclusion(uint loopIndex, half emitterReach, float3 positionWS, half3 lightDirection)
            {
                // The same mapping GetAdditionalLight performs internally (RealtimeLights.hlsl):
                // the cluster iterator yields real light indices, the UBO path a loop counter.
                #if USE_CLUSTER_LIGHT_LOOP
                    int lightIndex = loopIndex;
                #else
                    int lightIndex = GetPerObjectLightIndex(loopIndex);
                #endif

                // URP returns slice -1 when this light has no map or the whole atlas
                // is inactive. In either case retain the per-face baked occlusion.
                int shadowSliceIndex = GetAdditionalLightShadowParams(lightIndex).w;

                half occlusion = emitterReach;
                UNITY_BRANCH
                if (shadowSliceIndex >= 0)
                {
                    // The RAW shadow sample, deliberately not Light.shadowAttenuation. URP has already
                    // mixed the fade into that one (MixRealtimeAndBakedShadows -> lerp(raw, 1, fade)
                    // with no lightmaps here), so a fully shadowed texel reads back as `fade` rather
                    // than 0. Crossfading two envelopes that have both been lifted by the same fade
                    // reopens pixels that BOTH terms call occluded -- min(fade, 1 - fade) peaks at 0.5
                    // mid-band, letting half the punctual light through a wall. Fetching the light
                    // without the shadowMask overload leaves shadowAttenuation at 1, so this is the
                    // only shadow sample taken, not a second one.
                    half raw = AdditionalLightRealtimeShadow(lightIndex, positionWS, lightDirection);

                    // Hand occlusion from the cube map to the bake exactly as URP retires the shadow:
                    // 0 fade is the map alone, 1 is the bake alone, and a pixel both agree is occluded
                    // stays occluded the whole way across.
                    half fade = GetAdditionalLightShadowFade(positionWS);
                    occlusion = lerp(raw, emitterReach, fade);
                }
                return occlusion;
            }

            half3 AccumulatePunctual(uint index, Light light, half3 normalWS, half emitterReach, float3 positionWS)
            {
                half nDotL = saturate(dot(normalWS, light.direction));
                // Only the direct term uses this sample. Baked fill and portable
                // lights retain their own paths even when the face is unlit.
                half3 direct = 0.0h;
                UNITY_BRANCH
                if (nDotL > 0.0h && light.distanceAttenuation > 0.0)
                {
                    half occlusion = PunctualOcclusion(index, emitterReach, positionWS, light.direction);
                    direct = light.color * (nDotL * light.distanceAttenuation * occlusion);
                }
                return direct;
            }

            half3 SurfaceFog(half3 color, Varyings input)
            {
                half3 fogged = MixFog(color, input.fogCoord.x);
                #if defined(_BLOCKIVERSE_SUBMERGED) && !defined(_BLOCKIVERSE_WATER) && !defined(_BLOCKIVERSE_SKY)
                    if (input.mediumFog.a >= 0.0h)
                        fogged = color * input.mediumFog.a + input.mediumFog.rgb;
                #endif
                return lerp(fogged, unity_FogColor.rgb, input.fogCoord.y);
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                // Without this the fragment stage's unity_StereoEyeIndex stays 0, so the right eye
                // would sample the LEFT eye's light clusters.
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                #if defined(_BLOCKIVERSE_SKY)
                    // SKY GEOMETRY -- the cloud deck and the horizon skirt -- is unlit, takes its
                    // colour STRAIGHT FROM THE VERTEX, and never samples the atlas at all.
                    //
                    // Vertex colour, because both surfaces work by becoming indistinguishable from
                    // the sky at their outer edge and that means matching an exact colour. The lit
                    // path below cannot deliver one: vertex colour there is (sky exposure, emitter
                    // reach, self emission), self emission is a SCALAR added equally to all three
                    // channels, and what lands on screen is the TEXTURE's colour at some
                    // brightness. A pale blue vertex colour renders as a slightly dimmer white.
                    // (Which is also why the deck's storm grey never reached the screen before
                    // this: every weather state drew the same white cloud, dimmer or brighter.)
                    //
                    // NO TEXTURE FETCH, and that is a correctness fix rather than an optimisation.
                    // The deck used to multiply by one hand-picked "white" texel of the atlas --
                    // and that texel is white in three of the four texture sets and (194, 204, 209)
                    // in `original`, so selecting that set tinted the whole sky 20% dark and
                    // blue. For the skirt the same tint would have been worse than cosmetic: its
                    // rim has to land on exactly the aerial colour to disappear, and a rim
                    // multiplied by 0.76 is a visible line all the way round the world. Sampling
                    // nothing makes the atlas irrelevant to the sky, which is what it should
                    // always have been.
                    //
                    // MixFog closes the last gap: fog resolves to the aerial colour and both rims
                    // are authored to that same colour, so a far rim lands on it from both
                    // directions at once whatever the current fog density is.
                    //
                    // Skipping the sample also skips a texture fetch and the entire lighting solve
                    // on the largest fill in the frame, which on a tile GPU is not nothing.
                    //
                    // sRGB -> LINEAR HERE, and this conversion is load-bearing. The project renders
                    // in linear colour space, where the two routes a colour takes into a shader
                    // disagree: Material.SetColor converts, mesh.colors does not. (That vertex
                    // colours pass through raw is not an assumption -- the lit path below packs sky
                    // exposure and emitter reach into them as unencoded 0..1 SCALARS and multiplies
                    // them linearly, which would be systematically wrong if Unity converted.)
                    //
                    // So an unconverted rim renders far brighter than the sky it must vanish into:
                    // at midday about 80% too bright in red, and at midnight over 12x, because the
                    // sRGB curve is steepest in the darks -- a lit grey sea and grey clouds under a
                    // black sky. It also defeats the deck's weather contrast, since storm grey
                    // (0.28) is meant to be linear 0.065 and would draw as a mid grey instead.
                    //
                    // Converted in the SHADER rather than in C# on purpose: mesh colours are an
                    // 8-bit stream, and 8 bits of LINEAR quantises the darks badly (a night aerial
                    // colour of 0.0057 linear rounds to 1/255, a 30% error), while 8 bits of sRGB
                    // is exactly what sRGB encoding exists to carry.
                    half3 skyColor = input.color.rgb;

                    #ifndef UNITY_COLORSPACE_GAMMA
                        skyColor = SRGBToLinear(skyColor);
                    #endif

                    float3 skyRay = normalize(input.positionWS - GetCameraPositionWS());
                    half halo = smoothstep(.95, 1.0, dot(skyRay, _BlockiverseMoonHalo.xyz));
                    skyColor += half3(.12h, .17h, .27h) *
                        (_BlockiverseMoonHalo.w * halo * halo * saturate(skyRay.y * 6.0));
                    return half4(MixFog(skyColor, input.fogCoord.x), 1.0h);
                #endif

                float2 uv = input.uv;
                #if defined(_BLOCKIVERSE_WATER)
                    // Reflect at the inset, never sampling the adjacent tile
                    // even in high-resolution custom packs.
                    float2 mirrored = 0.5 - abs(frac(uv * 0.5) * 2.0 - 1.0);
                    uv = input.fluid.xy + mirrored * (_FluidAtlasGrid.zw / _FluidAtlasGrid.xy);
                #endif
                #if defined(_BLOCKIVERSE_DISTANT) && !defined(_BLOCKIVERSE_WATER)
                    // Differentiate before wrapping, or every joint would sample the smallest mip.
                    float2 span = _FluidAtlasGrid.zw / _FluidAtlasGrid.xy;
                    half4 sampled = SampleSurfaceTextureGrad(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap),
                        input.tile + frac(uv) * span, ddx(uv) * span, ddy(uv) * span) * _BaseColor;
                    // The gaps between leaves show the dark inside of the canopy.
                    sampled = half4(sampled.rgb * lerp(0.45h, 1.0h, sampled.a), 1.0h);
                #else
                    half4 sampled = SampleSurfaceTexture(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), uv) * _BaseColor;
                #endif

                // Foliage cutout. Clip before any lighting work so discarded fragments cost as
                // little as possible; on a tile GPU the alpha test has already disabled early-Z
                // for this draw, so shading a fragment we are about to throw away is pure waste.
                BlockiverseClipFoliage(sampled.a);

                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);

                // Vertex colour carries the baked per-face light data from VoxelLightSampler:
                //   R = sky exposure (1 open sky .. 0 fully enclosed) â€” gates sun/moon/ambient so
                //       a cave stays dark at noon and a sealed room is dark;
                //   G = emitter reach â€” 1 only if some emitter in range has clear line of sight
                //       to this face. It is the occluder for punctual lights that own no shadow
                //       map (URP punctual attenuation is otherwise pure inverse-square with no
                //       occlusion at all); see PunctualOcclusion for which lights it applies to;
                //   B = the block's own emissive level, so a torch stays visible in the dark.
                //   A = attenuation from the brightest visible placed light. Each primitive
                //       has a constant tint and value. Texture alpha still controls opacity.
                half bakedSky = max(input.color.r, half(_BakedLightFloor)) * (1.0h - _MovingLight.x);
                half emitterReach = input.color.g;
                half selfEmission = input.color.b;

                // The clustered LIGHT_LOOP_BEGIN macro expands to code referencing a local named
                // exactly `inputData`, so it must exist with these two fields populated.
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);

                // No lightmaps or shadowmask in this project: fully unoccluded probe mask.
                half4 shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);

                #if defined(_BLOCKIVERSE_DISTANT)
                    Light mainLight = GetMainLight();
                #elif defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
                    // URP samples the shadow map before fading its contribution.
                    // The detailed mesh extends beyond the fade. Skip the PCF taps
                    // there and on faces with no direct sky term. Water glints
                    // still need shadowing even if diffuse lighting is zero.
                    bool sampleSun = bakedSky > 0.0h && GetMainLightShadowFade(input.positionWS) < 1.0h;
                    #if !defined(_BLOCKIVERSE_WATER)
                        sampleSun = sampleSun && dot(normalWS, half3(_MainLightPosition.xyz)) > 0.0h;
                    #endif
                    Light mainLight;
                    UNITY_BRANCH
                    if (sampleSun)
                    {
                        float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                        mainLight = GetMainLight(shadowCoord, input.positionWS, shadowMask);
                    }
                    else
                    {
                        // Retain the normal cookie, fog and baked lighting path.
                        mainLight = GetMainLight(float4(0, 0, 0, 0), input.positionWS, shadowMask, false, false);
                    }
                #else
                    Light mainLight = GetMainLight(float4(0, 0, 0, 0), input.positionWS, shadowMask, false, false);
                #endif

                // Sky-gated terms: ambient probe plus whichever of sun/moon is above the horizon.
                // Keep sky-exposed walking surfaces legible at night. Retain
                // directional shape on vertical faces and darkness under cover.
                half3 lighting = SurfaceAmbient(normalWS) * bakedSky;
                half skyShadow = mainLight.shadowAttenuation;
                #if defined(_BLOCKIVERSE_SUBMERGED) && !defined(_BLOCKIVERSE_WATER) && !defined(_BLOCKIVERSE_SKY)
                    // Redistribute some directional light into diffuse fill under water.
                    // Dry surfaces, caves without skylight and local lamps are unaffected.
                    skyShadow = lerp(skyShadow, .65h, half(input.fogCoord.z));
                #endif
                lighting += mainLight.color *
                    (saturate(dot(normalWS, mainLight.direction)) *
                     mainLight.distanceAttenuation * skyShadow * bakedSky);

                float3 eyeDelta = GetWorldSpaceViewDir(input.positionWS);
                half distant = smoothstep(64.0, 484.0, dot(eyeDelta, eyeDelta));
                half pool = min(input.color.a, 1.0h - input.color.a) * (1.0h / .48h);
                half realtimeWeight = 1.0h - distant * saturate(pool * 80.0h);

                // Realtime punctual lights (glowwick, lumen lamp, campfire, spark flare, emberflow).
                // Deliberately NOT sky-gated: an enclosed room lit by a torch must read as lit.
                half3 additional = half3(0.0h, 0.0h, 0.0h);

                #if defined(_BLOCKIVERSE_DISTANT)
                #elif !defined(_ADDITIONAL_LIGHTS_VERTEX)
                    #if USE_CLUSTER_LIGHT_LOOP
                        // Extra DIRECTIONAL lights live before the cluster structure and are never
                        // visited by the cluster iterator, so they need their own pre-loop.
                        // [loop] and the name `lightIndex` both matter: the bound is non-literal,
                        // and CLUSTER_LIGHT_LOOP_SUBTRACTIVE_LIGHT_CHECK expands to code that
                        // hard-references a variable called lightIndex.
                        [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                        {
                            // No shadowMask overload: PunctualOcclusion takes the raw shadow sample
                            // itself, so letting URP also compute a fade-mixed one would be both a
                            // second cube-map fetch and the wrong value.
                            Light light = GetAdditionalLight(lightIndex, input.positionWS);
                            additional += AccumulatePunctual(lightIndex, light, normalWS, emitterReach, input.positionWS);
                        }
                    #endif

                    uint pixelLightCount = _ADDITIONAL_LIGHTS ? GetAdditionalLightsCount() : 0u;
                    // Forward assigns lights to the whole chunk, including pixels where
                    // the baked pool already has the full weight. Avoid sampling their
                    // shadow maps there. Clustered Forward uses its own iterator.
                    #if !USE_CLUSTER_LIGHT_LOOP
                        if (realtimeWeight == 0.0h) pixelLightCount = 0u;
                    #endif
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light light = GetAdditionalLight(lightIndex, input.positionWS);
                        additional += AccumulatePunctual(lightIndex, light, normalWS, emitterReach, input.positionWS);
                    LIGHT_LOOP_END
                #else
                    // Interpolated from the vertex stage. Per-vertex lighting gives a coarse 1 m
                    // grid gradient on voxel faces and barely lights a torch alcove, which is why
                    // ConfigureQuestUrpShadowPolicy ships Per Pixel instead.
                    // Gated here rather than after the branch: vertex lighting carries no per-light
                    // shadow information, so the baked gate is the only occluder available to it,
                    // and the per-pixel path above no longer uses a shared post-loop multiply.
                    additional += input.vertexLighting * emitterReach;
                #endif

                // The light list can drop a source at either the per-object or scene limit.
                // Fade to a stable, depth-tested pool before most slot changes. A small indirect
                // floor also keeps crowded workshops readable at arm's length. Combine with
                // max before tone mapping so a lamp never adds its own contribution twice.
                // Open water and unlit ground cover large contiguous regions. Zero local
                // light stays zero through the entire blend and Reinhard compression.
                UNITY_BRANCH
                if (pool != 0.0h || _MovingLight.y != 0.0h || any(additional != 0.0h))
                {
                    half3 bakedPool = SurfacePool(input.color.a < .5h ? -pool : pool);
                    // Preserve mobile hand lights where there is no fixed light to fade to.
                    additional = max(additional * realtimeWeight,
                        max(bakedPool, SurfacePool(_MovingLight.y)) * lerp(.85h, 1.55h, distant));
                    // Per-light occlusion has already been applied. Keep the original
                    // compression near bright emitters on the non-HDR Quest renderer.
                    additional *= half(_AdditionalLightScale);
                    lighting += additional / (half3(1.0h, 1.0h, 1.0h) + .5h * additional);
                }

                // An emitter block lights its own faces. Without this a lone glowwick in a sealed
                // cave would render black inside the pool of light it casts.
                // Keep the luminous core legible as it shrinks to a few pixels. A wet
                // wick has zero emission. Weather and distance fog still apply below.
                half core = smoothstep(.20h, .32h, selfEmission);
                lighting += selfEmission * half(_SelfEmissionStrength) * (1.0h + 3.0h * distant * core);

                #if defined(_BLOCKIVERSE_GLASS)
                    // Hand-set panes. A bevel and a pair of broken highlights
                    // catch the light, leaving the middle clear at eye level.
                    // Filter the narrow lines at distance to avoid stereo shimmer.
                    float2 tileUV = input.uv;
                    float2 sides = min(tileUV, 1.0 - tileUV);
                    float edge = min(sides.x, sides.y);
                    float aa = clamp(fwidth(edge), .002, .065);
                    half frame = 1 - smoothstep(.027 - aa, .027 + aa, edge);
                    half bevel = 1 - smoothstep(.006, .012 + aa, abs(edge - .039));
                    float stripe = dot(tileUV, float2(.71, .71));
                    half glint = 1 - smoothstep(.009, .020 + aa, abs(stripe - .49));
                    glint += .70 * (1 - smoothstep(.004, .011 + aa, abs(stripe - .57)));
                    glint *= smoothstep(.06, .18, edge) * (1 - smoothstep(.35, .63, tileUV.x));
                    half3 viewDir = SafeNormalize(eyeDelta);
                    half grazing = 1 - saturate(abs(dot(normalWS, viewDir)));
                    half reflection = grazing * grazing;
                    half3 pane = lerp(half3(.32, .64, .68), half3(.81, .94, 1), reflection);
                    half3 trim = lerp(half3(.15, .22, .23), half3(.53, .46, .28),
                        smoothstep(.002, .020, edge));
                    half3 glass = lerp(pane, trim, frame) + (glint * .54 + bevel * .30);
                    glass = SurfaceFog(glass * lighting, input);
                    half opacity = .105h + .29h * reflection + .41h * glint + .43h * bevel + .84h * frame;
                    return half4(glass, saturate(opacity));
                #elif defined(_BLOCKIVERSE_WATER)
                    // Water keeps the full terrain lighting solve above -- sky gating, the sun or
                    // moon, clustered punctual lights and self emission -- because a torch-lit
                    // pool and a glowing emberflow are exactly as load-bearing as a lit wall.
                    // Only the surface treatment differs.
                    half molten = half(input.fluid.w);
                    half3 color = sampled.rgb * input.waterTint.rgb * lighting;
                    // Keep dark crust visible in daylight and preserve
                    // orange cores where several lamps reach the same face.
                    color = lerp(color, sampled.rgb * clamp(lighting, 0.82h, 1.10h), molten);

                    // The highlight comes off the wave normal itself, so it is band-limited by the
                    // one-metre vertex spacing. An independent high-frequency sparkle sine would
                    // alias past ~20 m -- and alias DIFFERENTLY in each eye, which is binocular
                    // rivalry: invisible in the flat game view, a comfort defect in the headset.
                    half3 viewDir = SafeNormalize(eyeDelta);
                    half3 halfDir = SafeNormalize(mainLight.direction + viewDir);
                    half spec = pow(saturate(dot(normalWS, halfDir)), 32.0) * half(input.fluid.z) * (1.0h - molten);
                    // Gated by the same shadow and sky terms as the diffuse sun above. Without the
                    // shadow attenuation the glint burns straight through a cliff's or a bridge's
                    // shadow, which is the one place the water is obviously not in sunlight.
                    color += mainLight.color *
                        (spec * half(_WaterSpecularStrength) * bakedSky * mainLight.shadowAttenuation);

                    // Looking along water catches a broader reflection.
                    // Looking down keeps the shallows and bed legible.
                    half edge = 1.0h - saturate(abs(dot(normalWS, viewDir)));
                    half rim = edge * edge * edge * half(input.fluid.z) * (1.0h - molten);
                    half opacity = lerp(input.waterTint.a, 0.91h, rim);
                    half crossing = smoothstep(0.0, 0.35, abs(GetCameraPositionWS().y - input.positionWS.y));
                    opacity *= lerp(1.0h, crossing, half(input.fluid.z) * (1.0h - molten));
                    #if defined(_BLOCKIVERSE_DISTANT)
                        // Nothing is drawn below this surface. Deep water has the colour of its medium.
                        color = lerp(input.deep, color, max(opacity * sampled.a, molten));
                        return half4(SurfaceFog(color, input), 1.0h);
                    #endif
                    return half4(SurfaceFog(color, input), opacity * sampled.a);
                #else
                    half3 color = sampled.rgb * lighting;
                    color = SurfaceFog(color, input);
                    return half4(color, sampled.a);
                #endif
            }
            ENDHLSL
        }

        // Depth prime for transparent water. Water is drawn as two materials on the one fluid
        // renderer: this pass first, from a material at a lower render queue, then the shading
        // pass. It writes ONLY depth, so the nearest water fragment claims each pixel and every
        // farther one -- a far wall seen through a near surface, another chunk's surface behind
        // this one -- is depth-rejected before it can blend.
        //
        // Why it exists: ZWrite alone does not make alpha blending order-independent. It decides
        // which fragments survive, not how many blend, so submission order (fixed by the voxel
        // scan, not by the camera) decided whether a patch of water carried one layer of tint or
        // two, and that changed as the player walked around a lake. Priming depth first pins it
        // at exactly one layer from every angle.
        //
        // The ordering is guaranteed by the two materials' render queues, not by URP's shader-tag
        // order, so it does not depend on an internal detail of the pipeline. Terrain and the
        // water shading material both disable this pass outright, so nothing but the prime
        // material ever runs it.
        Pass
        {
            Name "WaterDepthPrime"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            ColorMask 0
            ZWrite On
            ZTest LEqual
            Cull [_Cull]
            // Pushes the primed depth a hair away from the camera so the shading pass's own
            // fragment reliably passes ZTest LEqual. The two passes compute the same displaced
            // position through the same helper, but they are separately compiled programs and an
            // exact-equality depth test would be at the mercy of the compiler's float scheduling.
            // One depth unit is far below the metre-scale separation between water layers.
            Offset 1, 1

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex WaterPrimeVert
            #pragma fragment WaterPrimeFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BlockiverseVoxelLitInput.hlsl"

            struct WaterPrimeAttributes
            {
                float4 positionOS : POSITION;
                float2 fluidData : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct WaterPrimeVaryings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            WaterPrimeVaryings WaterPrimeVert(WaterPrimeAttributes input)
            {
                WaterPrimeVaryings output = (WaterPrimeVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 waveNormal;
                BlockiverseApplyFluidWave(
                    input.fluidData.x, BlockiverseSelectFluidWave(input.fluidData.y), positionWS, waveNormal);

                output.positionCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half4 WaterPrimeFrag(WaterPrimeVaryings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return 0;
            }
            ENDHLSL
        }

        // Lets voxel terrain CAST shadows. Without this pass chunk meshes are invisible to every
        // shadow map, so nothing the player builds ever casts a shadow.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            // Material-driven, not hardcoded Back: cutout foliage renders two-sided, and a
            // single-sided shadow pass would drop the shadow of every back-facing cross quad.
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #define BLOCKIVERSE_CASTER 1
            #pragma fragment ShadowFrag

            #pragma multi_compile_instancing
            // Directional and punctual shadow casters use different normal-bias formulas.
            #pragma multi_compile _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            // Only the cutout state matters here â€” water casts no shadow â€” so this is 2 variants,
            // not the 3 the ForwardLit pass needs.
            #pragma multi_compile_local _ _BLOCKIVERSE_CUTOUT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "BlockiverseVoxelLitInput.hlsl"

            // Engine globals set by ShadowUtils.SetupShadowCasterConstantBuffer â€” deliberately
            // outside UnityPerMaterial, exactly as URP's own ShadowCasterPass declares them.
            float3 _LightDirection;
            float3 _LightPosition;

        #if defined(_BLOCKIVERSE_CUTOUT)
            // Only the cutout variant samples anything; the opaque shadow variant stays exactly as
            // it was, with no texture fetch and no extra interpolator.
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
        #endif

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            #if defined(_BLOCKIVERSE_CUTOUT)
                float2 uv : TEXCOORD0;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // No UNITY_VERTEX_OUTPUT_STEREO here: shadow maps are rendered once, mono, and reused
            // for both eyes. URP's own ShadowCasterPass omits it too.
            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
            #if defined(_BLOCKIVERSE_CUTOUT)
                float2 uv : TEXCOORD0;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 GetShadowPositionHClip(ShadowAttributes input)
            {
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif

            #if defined(_BLOCKIVERSE_CUTOUT) || defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                positionWS = ApplyShadowBias(positionWS, normalWS, lightDirectionWS);
            #else
                // At a hard voxel corner one position has multiple normals.
                // A normal inset pulls those faces apart in the shadow map,
                // projecting moving pinholes into otherwise closed rooms.
                // Keep the pipeline's light-space depth bias on the solid mesh.
                positionWS += lightDirectionWS * _ShadowBias.x;
            #endif
                float4 positionCS = TransformWorldToHClip(positionWS);
                return ApplyShadowClamping(positionCS);
            }

            ShadowVaryings ShadowVert(ShadowAttributes input)
            {
                ShadowVaryings output = (ShadowVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                output.positionCS = GetShadowPositionHClip(input);
            #if defined(_BLOCKIVERSE_CUTOUT)
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            #endif
                return output;
            }

            half4 ShadowFrag(ShadowVaryings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
            #if defined(_BLOCKIVERSE_CUTOUT)
                // Leafmoss is the sole CutoutCube, tile 0x04 of the 16-column
                // block atlas. Other cutouts and local-light shadows stay perforated.
                #if !defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    if (all(floor(float2(input.uv.x, 1.0 - input.uv.y) * float2(16, 10)) == float2(4, 0)))
                        return 0;
                #endif
                BlockiverseClipFoliage(SampleSurfaceTexture(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), input.uv).a * _BaseColor.a);
            #endif
                return 0;
            }
            ENDHLSL
        }

        // Keeps voxel geometry present for depth-prepass / copy-depth paths.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            // Material-driven for the same reason as ShadowCaster: two-sided cutout geometry.
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ _BLOCKIVERSE_CUTOUT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "BlockiverseVoxelLitInput.hlsl"

        #if defined(_BLOCKIVERSE_CUTOUT)
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
        #endif

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
            #if defined(_BLOCKIVERSE_CUTOUT)
                float2 uv : TEXCOORD0;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
            #if defined(_BLOCKIVERSE_CUTOUT)
                float2 uv : TEXCOORD0;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            DepthVaryings DepthVert(DepthAttributes input)
            {
                DepthVaryings output = (DepthVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            #if defined(_BLOCKIVERSE_CUTOUT)
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            #endif
                return output;
            }

            half4 DepthFrag(DepthVaryings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            #if defined(_BLOCKIVERSE_CUTOUT)
                BlockiverseClipFoliage(SampleSurfaceTexture(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), input.uv).a * _BaseColor.a);
            #endif
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
