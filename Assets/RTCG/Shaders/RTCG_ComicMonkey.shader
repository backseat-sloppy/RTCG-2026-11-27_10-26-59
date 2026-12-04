// Comic-book monkey: two shaders from the exercise sources, rewritten for URP and combined.
//
//  1. Halftone shading, after Ronja Böhringer (ronja-tutorials.com/post/040-halftone-shading)
//     Lighting is not drawn as a smooth gradient but as a grid of ink dots whose size follows
//     the light intensity, like print. Original: built-in pipeline surface shader with a custom
//     lighting function and a pattern texture made in Shadron.
//
//  2. Camera Based Outline + stepped specular, after Adrian Miasik (github.com/adrian-miasik/unity-shaders)
//     An inverted-hull outline whose thickness grows with camera distance so it stays the same
//     width on screen, plus a Phong highlight cut with step() into a hard cel-shaded shape.
//
// How they are combined: the forward pass lights the monkey with Ronja's halftone dots and adds
// Adrian's hard specular on top; a second pass draws Adrian's outline. Both effects reuse the same
// "distance to camera" idea: the outline uses it for constant line width, and the halftone uses it
// to keep the dots glued to the monkey instead of sliding across it.
Shader "RTCG/ComicMonkey"
{
    Properties
    {
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor ("Tint", Color) = (1, 1, 1, 1)

        [Header(Halftone  after Ronja Boehringer)]
        [Toggle(_HALFTONE_ON)] _Halftone ("Halftone shading", Float) = 1
        _DotDensity ("Dot density", Float) = 70
        _DotAngle ("Screen angle (degrees)", Range(0, 90)) = 45
        [ToggleUI] _AnchorDots ("Anchor dots to the object", Float) = 1
        _ReferenceDistance ("Anchor reference distance", Float) = 4
        [ToggleUI] _WorldDots ("Print dots on the ground plane (world XZ, dots per metre)", Float) = 0
        _ShadowLift ("Light left in cast shadow (dotted instead of solid)", Range(0, 1)) = 0
        _Saturation ("Albedo saturation", Range(0, 2)) = 1
        _Posterize ("Posterize steps (0 = off)", Float) = 0
        _RemapMin ("Dot remap min", Range(0, 1)) = 0.1
        _RemapMax ("Dot remap max", Range(0, 1)) = 0.9
        _InkColor ("Ink colour (multiplies albedo)", Color) = (0.16, 0.1, 0.2, 1)
        _InkTint ("Ink: multiply albedo (0) or flat ink (1)", Range(0, 1)) = 0

        [Header(Cel shading and outline  after Adrian Miasik)]
        _LightStep ("Light step (halftone off)", Range(0, 1)) = 0.35
        _AmbientLight ("Ambient light", Color) = (0.0, 0.075, 0.15, 1)
        _Gloss ("Gloss", Float) = 40
        _GlossStep ("Gloss step", Range(0, 1)) = 0.45
        _SpecularColor ("Specular colour", Color) = (1, 0.97, 0.9, 1)
        _OutlineColor ("Outline colour", Color) = (0.05, 0.03, 0.07, 1)
        _OutlineWidth ("Outline width", Range(0, 1)) = 0.3
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // Every material property in one constant buffer keeps the shader SRP Batcher compatible.
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _DotDensity;
            float _DotAngle;
            float _AnchorDots;
            float _ReferenceDistance;
            float _WorldDots;
            half _ShadowLift;
            half _Saturation;
            float _Posterize;
            float _RemapMin;
            float _RemapMax;
            half4 _InkColor;
            half _InkTint;
            float _LightStep;
            half4 _AmbientLight;
            float _Gloss;
            float _GlossStep;
            half4 _SpecularColor;
            half4 _OutlineColor;
            float _OutlineWidth;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        ENDHLSL

        // ------------------------------------------------------------------ 1. lit pass
        Pass
        {
            Name "ComicForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _HALFTONE_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
                float fogFactor : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = position.positionCS;
                o.positionWS = position.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.screenPos = ComputeScreenPos(position.positionCS);
                o.fogFactor = ComputeFogFactor(position.positionCS.z);
                return o;
            }

            // Where on the dot grid this pixel is.
            float2 DotCoordinates(Varyings i)
            {
                // Ground mode: the dots are printed on the floor itself, so they move and shrink with
                // perspective instead of floating on the screen (screen-space dots on a floor you can orbit
                // look like a dotted window in front of the scene).
                if (_WorldDots > 0.5)
                {
                    float a = radians(_DotAngle), sw, cw;
                    sincos(a, sw, cw);
                    float2 p = i.positionWS.xz;
                    return float2(cw * p.x - sw * p.y, sw * p.x + cw * p.y) * _DotDensity;
                }

                // Ronja: plain screen space, 0..1 across the screen.
                float2 screen = i.screenPos.xy / i.screenPos.w;

                // Quirk fix: pure screen-space dots stay still while the monkey turns or the camera
                // dollies ("shower door" effect). Measuring from the object's pivot on screen and
                // scaling by its distance makes the dot grid travel and zoom with the object.
                if (_AnchorDots > 0.5)
                {
                    float3 pivotWS = TransformObjectToWorld(float3(0, 0, 0));
                    float4 pivotCS = TransformWorldToHClip(pivotWS);
                    float4 pivotScreen = ComputeScreenPos(pivotCS);
                    float distanceScale = distance(pivotWS, GetCameraPositionWS()) / _ReferenceDistance;
                    screen = (screen - pivotScreen.xy / pivotScreen.w) * distanceScale;
                }

                // Ronja: stretch x by the aspect ratio so the dots stay round on a wide screen.
                screen.x *= _ScreenParams.x / _ScreenParams.y;

                // Print screens are rotated (black is usually at 45 degrees) so the grid reads less mechanically.
                float angle = radians(_DotAngle);
                float s, c;
                sincos(angle, s, c);
                screen = float2(c * screen.x - s * screen.y, s * screen.x + c * screen.y);
                return screen * _DotDensity;
            }

            // Ronja samples a texture of soft circles; here the same circular gradient is computed:
            // 0 in the middle of a cell, 1 in its corners.
            float HalftonePattern(float2 dotCoordinates)
            {
                float2 cell = frac(dotCoordinates) - 0.5;
                return saturate(length(cell) * 1.41421356);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                // Pop-art print: boost saturation, then posterize the *brightness* into a few flat tones.
                // (Posterizing r, g and b separately broke the hue: brown wood turned green and magenta.)
                half luma = dot(albedo, half3(0.2126, 0.7152, 0.0722));
                albedo = max(0, lerp(luma.xxx, albedo, _Saturation));
                if (_Posterize > 0.5)
                {
                    half s = sqrt(max(luma, 1e-4));                    // sqrt: steps evenly spaced to the eye
                    half stepped = max(floor(s * _Posterize + 0.5), 1) / _Posterize;
                    albedo *= (stepped * stepped) / max(luma, 1e-4);
                }
                float3 normal = normalize(i.normalWS);

                // URP replaces the built-in _WorldSpaceLightPos0 / _LightColor0 / atten with GetMainLight.
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float shadow = light.shadowAttenuation * light.distanceAttenuation;

            #if defined(_HALFTONE_ON)
                // Ronja: half-Lambert (-1..1 remapped to 0..1) times shadowing is the light intensity...
                float intensity = saturate((dot(normal, light.direction) * 0.5 + 0.5) * lerp(_ShadowLift, 1, shadow));
                // ...and the dot pattern is the threshold it is compared against, remapped like Photoshop levels.
                float2 dots = DotCoordinates(i);
                float threshold = lerp(_RemapMin, _RemapMax, HalftonePattern(dots));
                // fwidth = how much the threshold changes to the neighbouring pixel: a one-pixel soft edge
                // instead of the aliased, "choppy" edge a plain step() gives.
                float edge = fwidth(threshold) * 0.5;
                float lit = smoothstep(threshold - edge, threshold + edge, intensity);
                // Far away on the floor a dot shrinks below a few pixels and aliases into moire stripes.
                // Like a printer at its limit, fade the dots out once a cell is smaller than ~4 pixels.
                if (_WorldDots > 0.5)
                {
                    float cellsPerPixel = max(length(ddx(dots)), length(ddy(dots)));
                    lit = lerp(lit, max(lit, step(0.5, intensity)), saturate(cellsPerPixel * 6 - 0.5));
                }
            #else
                // Adrian: plain cel shading, Lambert cut at a step (anti-aliased the same way).
                float lambert = saturate(dot(normal, light.direction)) * shadow;
                float edge = fwidth(lambert) * 0.5;
                float lit = smoothstep(_LightStep - edge, _LightStep + edge, lambert);
            #endif

                // Adrian: Phong highlight, cut into a hard shape with a step.
                float3 viewDirection = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 reflected = reflect(-viewDirection, normal);
                float specular = pow(saturate(dot(reflected, light.direction)), _Gloss);
                float specularEdge = fwidth(specular) * 0.5;
                specular = smoothstep(_GlossStep - specularEdge, _GlossStep + specularEdge, specular) * shadow;

                // 0: shadow = albedo darkened by the ink (wood stays wood). 1: flat printed ink (pop-art Ben-Day dots).
                half3 ink = lerp(albedo * (_InkColor.rgb + _AmbientLight.rgb), _InkColor.rgb, _InkTint);
                half3 paper = albedo * light.color;
                half3 colour = lerp(ink, paper, lit) + specular * _SpecularColor.rgb * light.color;
                // Fog per pixel, not per vertex: the floor is a few huge quads, and per-vertex fog is
                // interpolated across 20 m triangles, so the fade to the backdrop came out as a hard edge.
                colour = MixFog(colour, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return half4(colour, 1);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------ 2. outline pass
        // URP draws one UniversalForward pass and one SRPDefaultUnlit pass per object, so the outline
        // gets that tag. (Adrian's file puts the outline in a URP pass and the lighting in a CGPROGRAM
        // pass with no LightMode; URP never runs that second pass.)
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front   // inverted hull: only the back faces of the inflated copy show, as a rim around the model
            ZWrite On

            HLSLPROGRAM
            #pragma vertex OutlineVert
            #pragma fragment OutlineFrag
            #pragma multi_compile_fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 smoothNormalOS : TEXCOORD3; // baked by the scene builder, w = 1 when present
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float fogFactor : TEXCOORD0;
            };

            Varyings OutlineVert(Attributes input)
            {
                Varyings o;
                // Quirk: a photogrammetry mesh has split normals along every UV seam, so pushing vertices
                // out along their own normals tears the hull open. Averaged normals keep it closed.
                float3 normalOS = input.smoothNormalOS.w > 0.5 ? input.smoothNormalOS.xyz : input.normalOS;

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = normalize(TransformObjectToWorldNormal(normalOS));
                // Adrian scales the push by the camera distance so the line keeps its width on screen.
                // Fix: his version measured the distance from a clip-space position; this uses world space.
                float distanceToCamera = distance(positionWS, GetCameraPositionWS());
                positionWS += normalWS * _OutlineWidth * 0.01 * distanceToCamera;

                o.positionCS = TransformWorldToHClip(positionWS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 OutlineFrag(Varyings i) : SV_Target
            {
                clip(_OutlineWidth - 0.001); // width 0 = no outline
                return half4(MixFog(_OutlineColor.rgb, i.fogFactor), 1);
            }
            ENDHLSL
        }

        // ------------------------------------------------------------------ 3. shadows and depth
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            float4 ShadowVert(Attributes input) : SV_POSITION
            {
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 lightDirection = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirection = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                return positionCS;
            }

            half4 ShadowFrag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            float4 DepthVert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half DepthFrag(float4 positionCS : SV_POSITION) : SV_Target
            {
                return positionCS.z;
            }
            ENDHLSL
        }
    }
}
