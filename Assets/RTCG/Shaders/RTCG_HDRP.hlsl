// Shared setup for the hand-written RTCG shaders in HDRP.
// HDRP renders camera-relative: TransformObjectToWorld returns a position relative to the camera,
// so the camera is at 0 and GetAbsolutePositionWS gives the real world position.
#ifndef RTCG_HDRP_INCLUDED
#define RTCG_HDRP_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

// Set by RtcgShaderLight.cs (HDRP has no GetMainLight for custom shaders).
float3 _RTCG_LightDir;
float4 _RTCG_LightColor;
float4 _RTCG_FogColor;
float4 _RTCG_Fog;   // start, end, on

float3 RtcgFog(float3 colour, float3 positionRWS)
{
    if (_RTCG_Fog.z < 0.5) return colour;
    float f = saturate((length(positionRWS) - _RTCG_Fog.x) / (_RTCG_Fog.y - _RTCG_Fog.x));
    return lerp(colour, _RTCG_FogColor.rgb, f);
}

// HDRP pre-exposes everything it renders; an unlit shader has to do the same.
float4 RtcgOutput(float3 colour)
{
    return float4(colour * GetCurrentExposureMultiplier(), 1);
}
#endif
