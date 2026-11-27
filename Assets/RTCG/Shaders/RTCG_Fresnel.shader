// Shader 2 — Fresnel rim (after Ronja Böhringer's "Fresnel" tutorial, ronja-tutorials.com)
// Ronja computes fresnel = pow(1 - saturate(dot(normal, viewDir)), exponent) and adds
// fresnel * _FresnelColor to the emission, so silhouettes glow.
// Adapted for HDRP: HLSL with HDRP's shader library; positions are camera-relative
// (HDRP's TransformObjectToWorld returns camera-relative world space), so the view
// direction comes from GetWorldSpaceNormalizeViewDir().
Shader "RTCG/Fresnel"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        [HDR] _FresnelColor ("Fresnel Color", Color) = (0.3, 1.2, 3.0, 1)
        _FresnelExponent ("Fresnel Exponent", Range(0.25, 8)) = 2.5
        _Pulse ("Pulse Speed", Float) = 1.5
        _LightDir ("Light Direction (WS)", Vector) = (0.4, 0.8, -0.5, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag

            #include "RTCGCommon.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _Tint;
                float4 _FresnelColor;
                float _FresnelExponent;
                float _Pulse;
                float4 _LightDir;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float3 positionRWS : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionRWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionRWS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionRWS);

                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _Tint.rgb;
                float3 col = rtcg_SimpleLight(n, albedo, _LightDir.xyz);

                // Ronja: fresnel = pow(1 - saturate(dot(normal, viewDir)), _FresnelExponent)
                float fresnel = pow(1.0 - saturate(dot(n, v)), _FresnelExponent);
                float pulse = 0.75 + 0.25 * sin(_TimeParameters.x * _Pulse);
                col += fresnel * _FresnelColor.rgb * pulse;
                return float4(col, 1);
            }
            ENDHLSL
        }
    }
}
