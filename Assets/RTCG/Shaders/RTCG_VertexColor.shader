// Vertex-colour shader for the mesh-analysis scene (octree regions, voxels, PCA axes,
// bounding boxes). Meshes with normals get simple wrapped-Lambert shading; line meshes
// (no normals) are drawn flat. _Emission > 1 pushes lines into HDR so they bloom.
Shader "RTCG/VertexColor"
{
    Properties
    {
        _Emission ("Emission Multiplier", Float) = 1
        _LightDir ("Light Direction (WS)", Vector) = (0.4, 0.8, -0.5, 0)
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull [_Cull]
            ZWrite On
            ZTest [_ZTest]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag

            #include "RTCGCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Emission;
                float4 _LightDir;
                float _ZTest;
                float _Cull;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                float4 color      : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 positionRWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(positionRWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.color = input.color;
                return o;
            }

            float4 frag(Varyings i) : SV_Target
            {
                float3 col = i.color.rgb;
                float len2 = dot(i.normalWS, i.normalWS);
                if (len2 > 1e-6)
                    col = rtcg_SimpleLight(i.normalWS * rsqrt(len2), col, _LightDir.xyz);
                return float4(col * _Emission, 1);
            }
            ENDHLSL
        }
    }
}
