#ifndef RTCG_COMMON_INCLUDED
#define RTCG_COMMON_INCLUDED

// HDRP core includes: matrices, TransformObjectToWorld (camera-relative), exposure, etc.
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

// ---------- 3D value noise + fBm (used instead of a noise texture, because the
// scanned monkey's UVs are a chopped-up photogrammetry atlas) ----------
float rtcg_hash31(float3 p)
{
    p = frac(p * 0.1031);
    p += dot(p, p.zyx + 31.32);
    return frac((p.x + p.y) * p.z);
}

float rtcg_valueNoise(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float n000 = rtcg_hash31(i + float3(0, 0, 0));
    float n100 = rtcg_hash31(i + float3(1, 0, 0));
    float n010 = rtcg_hash31(i + float3(0, 1, 0));
    float n110 = rtcg_hash31(i + float3(1, 1, 0));
    float n001 = rtcg_hash31(i + float3(0, 0, 1));
    float n101 = rtcg_hash31(i + float3(1, 0, 1));
    float n011 = rtcg_hash31(i + float3(0, 1, 1));
    float n111 = rtcg_hash31(i + float3(1, 1, 1));
    float nx00 = lerp(n000, n100, f.x);
    float nx10 = lerp(n010, n110, f.x);
    float nx01 = lerp(n001, n101, f.x);
    float nx11 = lerp(n011, n111, f.x);
    return lerp(lerp(nx00, nx10, f.y), lerp(nx01, nx11, f.y), f.z);
}

float rtcg_fbm(float3 p)
{
    float amp = 0.5;
    float sum = 0.0;
    [unroll] for (int k = 0; k < 4; k++)
    {
        sum += amp * rtcg_valueNoise(p);
        p *= 2.03;
        amp *= 0.5;
    }
    return sum / 0.9375; // normalise to ~0..1
}

// Cheap fixed "studio" lighting for the unlit code shaders:
// wrapped Lambert from one direction plus a constant ambient term.
float3 rtcg_SimpleLight(float3 normalWS, float3 albedo, float3 lightDir)
{
    float ndl = dot(normalWS, normalize(lightDir));
    float wrapped = saturate(ndl * 0.6 + 0.4);
    return albedo * (0.25 + 0.85 * wrapped);
}

#endif
