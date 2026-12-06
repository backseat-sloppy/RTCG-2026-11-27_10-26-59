// Shader for the 12 Nov mesh analysis scene.
// The colours come from Python as vertex colours. The shader adds simple lighting,
// a plane cut and a sphere cut (with clip), and the morph into the RGB cube (UV2).
Shader "RTCG/MeshAnalysisView"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _UseTexture ("Use texture", Float) = 0
        _Unlit ("Unlit", Float) = 0
        _Morph ("Morph to RGB cube", Range(0, 1)) = 0
        _PlaneOn ("Plane cut", Float) = 0
        _PlaneHeight ("Plane height", Float) = 0.1
        _SphereOn ("Sphere cut", Float) = 0
        _SphereCenter ("Sphere centre", Vector) = (0, 0.08, 0.08, 0)
        _SphereRadius ("Sphere radius", Float) = 0.04
        _CutColor ("Cut edge colour", Color) = (1, 0.8, 0.2, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Opaque" }

        Pass
        {
            Tags { "LightMode" = "ForwardOnly" }
            Cull Off   // the scan is an open shell, so we want to see the inside when it is cut

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "RTCG_HDRP.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float _UseTexture, _Unlit, _Morph;
                float _PlaneOn, _PlaneHeight;
                float _SphereOn, _SphereRadius;
                float4 _SphereCenter;
                half4 _CutColor;
            CBUFFER_END

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float3 cubePos : TEXCOORD2;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half3 color : COLOR;
            };

            v2f vert(appdata v)
            {
                v2f o;
                float3 p = lerp(v.vertex.xyz, v.cubePos, smoothstep(0, 1, _Morph));
                o.worldPos = TransformObjectToWorld(p);
                o.pos = TransformWorldToHClip(o.worldPos);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.color = SRGBToLinear(v.color.rgb);   // python colours are sRGB, the project is linear
                return o;
            }

            half4 frag(v2f i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 world = GetAbsolutePositionWS(i.worldPos);   // HDRP works relative to the camera
                float planeDist = _PlaneHeight - world.y;
                float sphereDist = distance(world, _SphereCenter.xyz) - _SphereRadius;
                if (_PlaneOn > 0.5) clip(planeDist);
                if (_SphereOn > 0.5) clip(sphereDist);

                half3 col = _UseTexture > 0.5 ? SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb : i.color;

                if (_Unlit < 0.5)
                {
                    float3 n = normalize(i.normal) * (front ? 1 : -1);
                    half light = dot(n, _RTCG_LightDir) * 0.5 + 0.5;   // half lambert
                    col *= 0.4 + 0.7 * light;
                }
                if (!front) col *= 0.3;   // inside of the shell is darker

                // coloured line where the plane / sphere cuts the mesh
                if (_PlaneOn > 0.5 && planeDist < 0.002) col = _CutColor.rgb;
                if (_SphereOn > 0.5 && sphereDist < 0.002) col = _CutColor.rgb;

                return RtcgOutput(col);
            }
            ENDHLSL
        }
    }
}
