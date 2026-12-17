#ifndef BLOCKIVERSE_VOXEL_LIT_INPUT_INCLUDED
#define BLOCKIVERSE_VOXEL_LIT_INPUT_INCLUDED

// Shared material constant buffer. The SRP Batcher requires an IDENTICAL UnityPerMaterial
// layout in EVERY pass of the shader — if the blocks drift apart the whole shader falls out
// of the batch and each chunk costs a SetPass call on Quest. Keeping it in one include is what
// makes that impossible to get wrong.
CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST;
    float4 _BaseColor;
    float _BakedLightFloor;
    float _AdditionalLightScale;
    float _SelfEmissionStrength;

    // Water. Present in every variant because the SRP Batcher demands one layout, but read only
    // by the _BLOCKIVERSE_WATER pass -- the opaque terrain material leaves them at their defaults.
    float4 _FluidAtlasGrid;
    float4 _TintFreshwater;
    float4 _TintBrine;
    float4 _TintEmberflow;
    // x = dip amplitude (blocks), y = spatial frequency (rad/block),
    // z = time speed (rad/s), w = normal amplification (visual slope multiplier)
    float4 _WaveFreshwater;
    float4 _WaveBrine;
    float4 _WaveEmberflow;
    float _WaterSpecularStrength;

    // Material-driven surface state, the URP Lit pattern. Defaults are opaque, so the terrain
    // material renders byte-identically to before water existed.
    float _SrcBlend;
    float _DstBlend;
    float _ZWrite;
    float _Cull;

    // Alpha-cutout threshold for foliage (_BLOCKIVERSE_CUTOUT). Lives here rather than in the
    // ForwardLit pass because the ShadowCaster and DepthOnly passes clip against the same value —
    // and because this CBUFFER must be identical in every pass regardless of which ones read it.
    // Default 0.5 with the opaque terrain material never enabling the keyword, so terrain is
    // untouched.
    float _Cutoff;
CBUFFER_END

// Alpha cutout, shared by every pass that can draw foliage. ForwardLit clips so gaps are see
// through; ShadowCaster clips so a lacy canopy does not cast a solid cube shadow inside the
// 30 m shadow band, which would look worse than the opaque leaves it replaced.
void BlockiverseClipFoliage(float alpha)
{
#if defined(_BLOCKIVERSE_CUTOUT)
    clip(alpha - _Cutoff);
#endif
}

// Water look and wave selection live here, in the shared include, because the ForwardLit water
// variant and the depth-prime pass MUST compute the same displaced position. The prime exists to
// make water blending order-independent, and that only holds if the depth it writes matches the
// depth the shading pass tests against.
float4 BlockiverseSelectFluidWave(float familyIndex)
{
    float isEmberflow = step(1.5, familyIndex);
    float isBrine = step(0.5, familyIndex) - isEmberflow;
    float isFresh = 1.0 - isBrine - isEmberflow;

    return _WaveFreshwater * isFresh + _WaveBrine * isBrine + _WaveEmberflow * isEmberflow;
}

float4 BlockiverseSelectFluidTint(float familyIndex)
{
    float isEmberflow = step(1.5, familyIndex);
    float isBrine = step(0.5, familyIndex) - isEmberflow;
    float isFresh = 1.0 - isBrine - isEmberflow;

    return _TintFreshwater * isFresh + _TintBrine * isBrine + _TintEmberflow * isEmberflow;
}

// Displaces positionWS in place and returns the analytic surface normal for the displaced point.
// Chunk vertices are absolute voxel coordinates and the world root is pinned to identity, so a
// world-space wave is continuous across every chunk border with no per-chunk uniform.
// How far from the camera the wave keeps its full amplitude, and where it has faded out entirely.
// Ripples on a lake two hundred metres away carry no information -- from an elevated vantage they
// read as noise across the whole surface, and every one of them is a sin/cos pair plus a normal
// rebuild. Fading them out is mostly a LOOK fix; the honest performance note is that the vertex is
// transformed either way, so this saves shader work but no vertices. Cutting the vertices needs a
// fluid LOD, which is a different job.
//
// It also buys headroom for the near field: with the far field quiet, close-up amplitude can rise
// without the horizon turning into static.
#define BLOCKIVERSE_WAVE_FULL_DISTANCE 28.0
#define BLOCKIVERSE_WAVE_FADE_DISTANCE 90.0

// Shared freshwater/brine height field. Its trough fits both the
// mesh bounds and the thinnest sheet of flow (1.5 / 8.5 m).
#define BLOCKIVERSE_WAVE_REFERENCE_AMPLITUDE 0.070

void BlockiverseApplyFluidWave(float mask, float4 wave, inout float3 positionWS, out float3 waveNormal)
{
    float cameraDistance = distance(positionWS, GetCameraPositionWS());
    float distanceFade = 1.0 - smoothstep(
        BLOCKIVERSE_WAVE_FULL_DISTANCE, BLOCKIVERSE_WAVE_FADE_DISTANCE, cameraDistance);

    // Everything that displaces this vertex is multiplied by the same gate, so an unmasked vertex
    // (a side wall that is not riding a surface) and a far-field vertex stay exactly where the CPU
    // put them — the levelling bias below must not be an exception to that.
    float gate = mask * distanceFade;
    float amp = wave.x * gate;
    float k = wave.y;
    float t = _Time.y * wave.z;

    // Oblique swells meet at right angles. Their wavelengths are long
    // enough for the one-metre mesh, with identical phases on each chunk.
    float2 swell = float2(0.8, 0.6);
    float2 crossing = float2(-0.6, 0.8) * 1.28;
    float sinX, cosX, sinZ, cosZ;
    sincos(dot(positionWS.xz, swell) * k + t, sinX, cosX);
    sincos(dot(positionWS.xz, crossing) * k + t * 1.29, sinZ, cosZ);
    float s = 0.68 * sinX + 0.32 * sinZ;
    // Retain the low amplitude and original level of molten rock.
    float mean = wave.x < 0.02 ? 0.025 : BLOCKIVERSE_WAVE_REFERENCE_AMPLITUDE;
    positionWS.y += amp * s - mean * gate;
    float2 slope = amp * k * wave.w * (0.68 * cosX * swell + 0.32 * cosZ * crossing);
    waveNormal = normalize(float3(-slope.x, 1.0, -slope.y));
}

#endif
