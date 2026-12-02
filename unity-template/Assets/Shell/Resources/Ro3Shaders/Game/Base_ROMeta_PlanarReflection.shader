Shader "Base/ROMeta_PlanarReflection"
{
    Properties
    {
        _MainTex ("MainTex", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (0.25, 0.22, 0.45, 0.55)
        _DistortMap ("Distort Map", 2D) = "gray" {}
        _skyboxMap ("Skybox Map", CUBE) = "" {}
        _ReflectionAlpha ("Reflection Alpha", Range(0, 1)) = 0.65
        _ReflectionDistort ("Reflection Distort", Float) = 0.08
        _GlassDistort ("Glass Distort", Float) = 0.05
        _GlassScale ("Glass Scale", Float) = 1.0
        _MipMapStrength ("MipMap Strength", Float) = 1.0
        _Cutoff ("Cutoff", Range(0, 1)) = 0.0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "PlanarReflection"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _DistortMap_ST;
                half4 _BaseColor;
                float _ReflectionAlpha;
                float _ReflectionDistort;
                float _GlassDistort;
                float _GlassScale;
                float _MipMapStrength;
                float _Cutoff;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_DistortMap); SAMPLER(sampler_DistortMap);
            TEXTURECUBE(_skyboxMap); SAMPLER(sampler_skyboxMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                VertexPositionInputs vpi = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = vpi.positionCS;
                o.positionWS = vpi.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 n = normalize(i.normalWS);
                float3 v = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);
                float2 distortUv = i.uv * max(_GlassScale, 0.25) + _Time.y * float2(0.015, 0.01);
                half2 d = SAMPLE_TEXTURE2D(_DistortMap, sampler_DistortMap, distortUv).xy * 2.0h - 1.0h;
                float3 r = normalize(reflect(-v, n) + float3(d.x, 0.0, d.y) * max(_ReflectionDistort, _GlassDistort));
                half4 sky = SAMPLE_TEXTURECUBE_LOD(_skyboxMap, sampler_skyboxMap, r, clamp(_MipMapStrength, 0.0, 4.0));
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half fresnel = pow(1.0h - saturate(dot(n, v)), 2.5h);
                half3 tint = lerp(half3(0.18h, 0.16h, 0.34h), _BaseColor.rgb * 0.55h, 0.5h);
                half3 col = lerp(tint * tex.rgb, sky.rgb, saturate(0.55h + fresnel * 0.45h));
                half alpha = saturate(_ReflectionAlpha * (0.45h + fresnel * 0.55h) * max(_BaseColor.a, 0.35h));
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
