Shader "Shader Graphs/ArnoldStandardSurface"
{
    Properties
    {
        _BASE_COLOR_MAP ("Base Color Map", 2D) = "white" {}
        _BASE_COLOR ("Base Color", Color) = (1, 1, 1, 1)
        _EMISSION_COLOR_MAP ("Emission Color Map", 2D) = "black" {}
        _EMISSION_COLOR ("Emission Color", Color) = (0, 0, 0, 1)
        _METALNESS_MAP ("Metalness Map", 2D) = "black" {}
        _NORMAL_MAP ("Normal Map", 2D) = "bump" {}
        _SPECULAR_COLOR_MAP ("Specular Color Map", 2D) = "white" {}
        _SPECULAR_COLOR ("Specular Color", Color) = (1, 1, 1, 1)
        _SPECULAR_ROUGHNESS_MAP ("Specular Roughness Map", 2D) = "white" {}
        _SPECULAR_IOR_MAP ("Specular IOR Map", 2D) = "white" {}
        _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Cutoff", Range(0, 1)) = 0.5
        _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ DOTS_INSTANCING_ON

            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BASE_COLOR_MAP_ST;
                half4 _BASE_COLOR;
                float4 _EMISSION_COLOR_MAP_ST;
                half4 _EMISSION_COLOR;
                float4 _METALNESS_MAP_ST;
                float4 _NORMAL_MAP_ST;
                float4 _SPECULAR_COLOR_MAP_ST;
                half4 _SPECULAR_COLOR;
                float4 _SPECULAR_ROUGHNESS_MAP_ST;
                float4 _SPECULAR_IOR_MAP_ST;
                float _AlphaClip;
                float _Cutoff;
                float _Cull;
            CBUFFER_END

            TEXTURE2D(_BASE_COLOR_MAP); SAMPLER(sampler_BASE_COLOR_MAP);
            TEXTURE2D(_EMISSION_COLOR_MAP); SAMPLER(sampler_EMISSION_COLOR_MAP);
            TEXTURE2D(_NORMAL_MAP); SAMPLER(sampler_NORMAL_MAP);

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
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
                float fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                VertexPositionInputs posInputs = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = posInputs.positionCS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                o.uv = TRANSFORM_TEX(v.uv, _BASE_COLOR_MAP);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 baseTex = SAMPLE_TEXTURE2D(_BASE_COLOR_MAP, sampler_BASE_COLOR_MAP, i.uv);
                half4 albedo = baseTex * _BASE_COLOR;
                if (_AlphaClip > 0.5)
                    clip(albedo.a - _Cutoff);

                half3 emission = SAMPLE_TEXTURE2D(_EMISSION_COLOR_MAP, sampler_EMISSION_COLOR_MAP, i.uv).rgb * _EMISSION_COLOR.rgb;
                Light mainLight = GetMainLight();
                float3 N = normalize(i.normalWS);
                half NdotL = saturate(dot(N, mainLight.direction));
                half3 lit = albedo.rgb * (mainLight.color * NdotL + half3(0.35, 0.35, 0.35)) + emission;
                lit = MixFog(lit, i.fogFactor);
                return half4(lit, albedo.a);
            }
            ENDHLSL
        }
    }
}
