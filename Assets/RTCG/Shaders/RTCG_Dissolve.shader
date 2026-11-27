// Shader 1 — Dissolve (after Ronja Böhringer's "Dissolve" tutorial, ronja-tutorials.com)
// Ronja's version samples a noise texture with the mesh UVs and clips pixels whose
// noise value is below _DissolveAmount, adding a glow band right at the cut edge.
// Adapted for HDRP + a photogrammetry scan:
//  * noise is procedural 3D fBm in object space (the scan's UV atlas would make
//    a texture-based dissolve look patchy and broken along UV seams),
//  * written as plain HLSL with the HDRP shader library (no Built-in RP UnityCG.cginc),
//  * rendered in HDRP's "SRPDefaultUnlit" pass.
Shader "RTCG/Dissolve"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _DissolveAmount ("Dissolve Amount", Range(0, 1)) = 0.35
        _NoiseScale ("Noise Scale", Float) = 28
        _GlowRange ("Glow Range", Range(0, 0.3)) = 0.05
        _GlowFalloff ("Glow Falloff", Range(0.001, 0.3)) = 0.05
        [HDR] _GlowColor ("Glow Color", Color) = (6, 2, 0.4, 1)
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
                float _GlowRange;
                float _GlowFalloff;
                float4 _GlowColor;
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
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionRWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(positionRWS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.positionOS = input.positionOS;
                return o;
            }

            float4 frag(Varyings i, FRONT_FACE_TYPE isFront : FRONT_FACE_SEMANTIC) : SV_Target
            {
                // Ronja: "float dissolve = tex2D(_DissolveTex, uv).r; clip(dissolve - _DissolveAmount);"
                float noise = rtcg_fbm(i.positionOS * _NoiseScale);
                float threshold = lerp(-0.05, 1.05, _DissolveAmount);
                float d = noise - threshold;
                clip(d);

                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _Tint.rgb;
                float3 n = normalize(i.normalWS) * (IS_FRONT_VFACE(isFront, 1.0, -1.0));
                float3 col = rtcg_SimpleLight(n, albedo, _LightDir.xyz);

                // Ronja: glow where we are close to the cut-off
                float glow = smoothstep(_GlowRange + _GlowFalloff, _GlowRange, d);
                col = lerp(col, _GlowColor.rgb, glow);
                return float4(col, 1);
            }
            ENDHLSL
        }
    }
}
