#ifndef BLOCKIVERSE_SURFACE_LIGHTING_INCLUDED
#define BLOCKIVERSE_SURFACE_LIGHTING_INCLUDED

float3 _BlockiverseDiffuseFloor;

half3 SurfaceAmbient(half3 normalWS)
{
    half3 floorLight = _BlockiverseDiffuseFloor * (0.55h + 0.45h * saturate(normalWS.y));
    return max(SampleSH(normalWS), floorLight);
}

half3 SurfacePool(half pool)
{
    return abs(pool) * (pool < 0.0h ? half3(.53h, .83h, 1.0h) : half3(1.0h, .47h, .13h));
}

// Actor, fixture and garden pigments share the terrain's light sources. Their
// stylized direct response is independent from authored luminous details.
half3 PigmentLighting(half3 normalWS, half3 direct, half sky, half pool)
{
    return max((SurfaceAmbient(normalWS) + direct) * sky, SurfacePool(pool));
}

#endif
