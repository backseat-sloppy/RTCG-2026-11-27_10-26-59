// Combined shader — Dissolve + Fresnel (both after Ronja Böhringer's tutorials).
// The two effects are merged in one fragment function:
//   1. Dissolve clips pixels with 3D fBm noise and paints a hot glow band at the cut.
//   2. Fresnel adds a cold rim light on the silhouette.
//   3. Extra: the rim colour bleeds into the dissolve edge, and the dissolve sweeps
//      upward (noise is biased by object-space height) so the monkey "evaporates"
//      from the feet up.
Shader "RTCG/DissolveFresnel"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _Tint ("Tint", Color) = (1,1,1,1)

        [Header(Dissolve)]
        _DissolveAmount ("Dissolve Amount", Range(0, 1)) = 0.35
        _NoiseScale ("Noise Scale", Float) = 28
        _HeightBias ("Height Bias", Range(0, 1)) = 0.6
        _HeightRange ("Height Range (min, max in OS)", Vector) = (0.37, 0.52, 0, 0)
        _GlowRange ("Glow Range", Range(0, 0.3)) = 0.05
        _GlowFalloff ("Glow Falloff", Range(0.001, 0.3)) = 0.06
        [HDR] _GlowColor ("Glow Color", Color) = (6, 2, 0.4, 1)

        [Header(Fresnel)]
        [HDR] _FresnelColor ("Fresnel Color", Color) = (0.3, 1.2, 3.0, 1)
        _FresnelExponent ("Fresnel Exponent", Range(0.25, 8)) = 3

        _LightDir ("Light Direction (WS)", Vector) = (0.4, 0.8, -0.5, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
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
                float _DissolveAmount;
                float _NoiseScale;
                float _HeightBias;
                float4 _HeightRange;
                float _GlowRange;
                float _GlowFalloff;
                float4 _GlowColor;
                float4 _FresnelColor;
                float _FresnelExponent;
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
                float3 positionOS  : TEXCOORD3;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionRWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionRWS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.positionOS = input.positionOS;
                return o;
            }

            float4 frag(Varyings i, FRONT_FACE_TYPE isFront : FRONT_FACE_SEMANTIC) : SV_Target
            {
                // --- Dissolve (shader 1) ---
                float noise = rtcg_fbm(i.positionOS * _NoiseScale);
                float h = saturate((i.positionOS.y - _HeightRange.x) / max(1e-4, _HeightRange.y - _HeightRange.x));
                noise = lerp(noise, noise * 0.4 + h * 0.6, _HeightBias);   // sweep from the bottom up
                float threshold = lerp(-0.05, 1.05, _DissolveAmount);
                float d = noise - threshold;
                clip(d);

                float3 n = normalize(i.normalWS) * (IS_FRONT_VFACE(isFront, 1.0, -1.0));
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionRWS);

                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _Tint.rgb;
                float3 col = rtcg_SimpleLight(n, albedo, _LightDir.xyz);

                // --- Fresnel (shader 2) ---
                float fresnel = pow(1.0 - saturate(dot(n, v)), _FresnelExponent);
                col += fresnel * _FresnelColor.rgb;

                // --- Combination: glow band at the cut, tinted by the rim colour ---
                float glow = smoothstep(_GlowRange + _GlowFalloff, _GlowRange, d);
                float3 edge = lerp(_GlowColor.rgb, _FresnelColor.rgb * 2.0, fresnel);
                col = lerp(col, edge, glow);
                return float4(col, 1);
            }
            ENDHLSL
        }
    }
}
