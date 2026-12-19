// Port of the game's Base/URPTerrain (D3D11 only in the PC client). Only one material uses it in
// practice (e.g. MetaTerrainLit); the PC shader is a URP terrain lit pass with up to 4 splat layers.
// This is a simplified Metal port: splat-blended albedo, main light + SH, height fog into _FogColor.
Shader "Base/URPTerrain"
{
    Properties
    {
        _Control ("Splat Control (RGBA weights)", 2D) = "red" {}
        _Splat0 ("Layer 0", 2D) = "white" {}
        _Splat1 ("Layer 1", 2D) = "black" {}
        _Splat2 ("Layer 2", 2D) = "black" {}
        _Splat3 ("Layer 3", 2D) = "black" {}
        _Normal0 ("Normal 0", 2D) = "bump" {}
        _Normal1 ("Normal 1", 2D) = "bump" {}
        _Normal2 ("Normal 2", 2D) = "bump" {}
        _Normal3 ("Normal 3", 2D) = "bump" {}
        [HideInInspector] _TerrainHolesTexture ("Holes", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _FogColor ("Fog Color", Color) = (0.7,0.8,0.9,1)
        _FogDensity ("Fog Density", Float) = 0
        _FogDistance ("Fog Distance", Float) = 500
        _Smoothness0 ("Smoothness 0", Range(0, 1)) = 0
        _Smoothness1 ("Smoothness 1", Range(0, 1)) = 0
        _Smoothness2 ("Smoothness 2", Range(0, 1)) = 0
        _Smoothness3 ("Smoothness 3", Range(0, 1)) = 0
        _IndirectLightScale ("Indirect Light Scale", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry-100" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile_fog
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Shell/Resources/Ro3Shaders/Game/Ro3Common.hlsl"
            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _FogColor;
                float _FogDensity;
                float _FogDistance;
                half _Smoothness0;
                half _Smoothness1;
                half _Smoothness2;
                half _Smoothness3;
                float _IndirectLightScale;
            CBUFFER_END

            TEXTURE2D(_Control); SAMPLER(sampler_Control);
            TEXTURE2D(_Splat0); SAMPLER(sampler_Splat0);
            TEXTURE2D(_Splat1); SAMPLER(sampler_Splat1);
            TEXTURE2D(_Splat2); SAMPLER(sampler_Splat2);
            TEXTURE2D(_Splat3); SAMPLER(sampler_Splat3);
            TEXTURE2D(_Normal0); SAMPLER(sampler_Normal0);
            TEXTURE2D(_Normal1); SAMPLER(sampler_Normal1);
            TEXTURE2D(_Normal2); SAMPLER(sampler_Normal2);
            TEXTURE2D(_Normal3); SAMPLER(sampler_Normal3);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : NORMAL;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 weights = SAMPLE_TEXTURE2D(_Control, sampler_Control, i.uv);
                half4 splat0 = SAMPLE_TEXTURE2D(_Splat0, sampler_Splat0, i.uv);
                half4 splat1 = SAMPLE_TEXTURE2D(_Splat1, sampler_Splat1, i.uv);
                half4 splat2 = SAMPLE_TEXTURE2D(_Splat2, sampler_Splat2, i.uv);
                half4 splat3 = SAMPLE_TEXTURE2D(_Splat3, sampler_Splat3, i.uv);
                half4 albedo = weights.r * splat0 + weights.g * splat1 + weights.b * splat2 + weights.a * splat3;
                albedo *= _Color;

                half3 bump0 = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal0, sampler_Normal0, i.uv), 1);
                half3 bump1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal1, sampler_Normal1, i.uv), 1);
                half3 bump2 = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal2, sampler_Normal2, i.uv), 1);
                half3 bump3 = UnpackNormalScale(SAMPLE_TEXTURE2D(_Normal3, sampler_Normal3, i.uv), 1);
                float3 n = Ro3SafeNormalize(i.normalWS, float3(0, 1, 0));
                float3 t = Ro3SafeNormalize(cross(n, float3(0, 0, 1)), float3(1, 0, 0));
                float3 b = cross(n, t);
                n = normalize(t * (weights.r * bump0.x + weights.g * bump1.x + weights.b * bump2.x + weights.a * bump3.x)
                    + b * (weights.r * bump0.y + weights.g * bump1.y + weights.b * bump2.y + weights.a * bump3.y)
                    + n);

                half smoothness = weights.r * _Smoothness0 + weights.g * _Smoothness1
                    + weights.b * _Smoothness2 + weights.a * _Smoothness3;

                // Lighting like ModelObject: main light + SH ambient + up to 4 point lights.
                half3 lighting = _MainLightColor.rgb * 0.5h * saturate(dot(n, _MainLightPosition.xyz));
                lighting += max(half3(0.25h, 0.25h, 0.25h), SampleSH(n)) * _IndirectLightScale;
                int pixelLightCount = GetAdditionalLightsCount();
                if (pixelLightCount > 4) pixelLightCount = 4;
                for (int idx = 0; idx < pixelLightCount; ++idx)
                {
                    Light pl = GetAdditionalLight(idx, i.positionWS);
                    lighting += pl.color * saturate(dot(n, pl.direction)) * 0.5h;
                }

                half3 color = albedo.rgb * lighting + albedo.rgb * smoothness * lighting * 0.5h;

                // Distance fog like ModelObject (1 - saturate(dist / fogDensity)).
                float dist = length(_WorldSpaceCameraPos.xyz - i.positionWS);
                half fog = 1.0h - saturate(dist * _FogDensity);
                color = lerp(_FogColor.rgb * 0.75h, color, fog);

                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
