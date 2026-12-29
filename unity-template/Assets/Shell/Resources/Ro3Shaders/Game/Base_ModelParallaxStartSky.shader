Shader "Base/ModelParallaxStartSky"
{
    Properties
    {
        _Cull ("Cull", Float) = 2
        _ShadowInstensity ("Shadow Intensity", Range(0, 1)) = 1
        _BaseDepth ("Base Depth", Range(0, 3)) = 1
        _Depth ("Depth", Range(0, 1)) = 0.4
        _MainTex ("Main Tex", 2D) = "black" {}
        _GlassDensity ("Glass Density", Float) = 12
        _GlassStrength ("Glass Strength", Range(0, 1)) = 0.05
        _BrightnessAlpha ("Brightness Alpha", Range(0, 1)) = 0.5
        _DarkAlpha ("Dark Alpha", Range(0, 1)) = 0.5
        _GlitterMap ("Glitter Map", 2D) = "white" {}
        _MainHeighmapStrength ("Main Heightmap Strength", Range(0, 1)) = 0.5
        _GlitterBaseDepth ("Glitter Base Depth", Range(0, 3)) = 1
        _GlitterDepth ("Glitter Depth", Range(0, 1)) = 0.1
        _GlitterDensityFactor ("Glitter Density Factor", Range(-50, 0)) = -50
        _GlitterFrequency ("Glitter Frequency", Range(0, 16)) = 2.6
        _GlitterEdgesFalloff ("Glitter Edges Falloff", Range(0, 5)) = 0.12
        _GlitterColor ("Glitter Color", Color) = (1, 1, 1, 1)
        _skyboxMap ("Skybox Map", Cube) = "black" {}
        _ReflectionMapAlpha ("Reflection Map Alpha", Range(0, 1)) = 1
        _MipMapStrength ("MipMap Strength", Range(0, 10)) = 1
        _SkyboxRotation ("Skybox Rotation", Float) = 0
        _SkyboxRotSinCos ("Skybox Rot SinCos", Vector) = (0, 1, 0, 0)
        _SkyboxOffsetY ("Skybox Offset Y", Float) = 0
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

            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Cull;
                float _ShadowInstensity;
                float _BaseDepth;
                float _Depth;
                float4 _MainTex_ST;
                float _GlassDensity;
                float _GlassStrength;
                float _BrightnessAlpha;
                float _DarkAlpha;
                float4 _GlitterMap_ST;
                float _MainHeighmapStrength;
                float _GlitterBaseDepth;
                float _GlitterDepth;
                float _GlitterDensityFactor;
                float _GlitterFrequency;
                float _GlitterEdgesFalloff;
                half4 _GlitterColor;
                float _ReflectionMapAlpha;
                float _MipMapStrength;
                float _SkyboxRotation;
                float4 _SkyboxRotSinCos;
                float _SkyboxOffsetY;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_GlitterMap); SAMPLER(sampler_GlitterMap);
            TEXTURECUBE(_skyboxMap); SAMPLER(sampler_skyboxMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 viewDirTS : TEXCOORD1;
                float3 reflWS : TEXCOORD2;
                float fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                VertexPositionInputs posInputs = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                o.viewDirTS = float3(
                    dot(viewDirWS, normInputs.tangentWS),
                    dot(viewDirWS, normInputs.bitangentWS),
                    dot(viewDirWS, normInputs.normalWS)
                );
                o.reflWS = reflect(-viewDirWS, normInputs.normalWS);
                o.positionCS = posInputs.positionCS;
                o.uv = v.uv;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 viewTS = normalize(i.viewDirTS);
                float2 pOff = viewTS.xy / max(abs(viewTS.z), 0.25) * (_Depth * 0.1 * _BaseDepth);
                float2 mainUV = TRANSFORM_TEX(i.uv, _MainTex) - pOff;
                half4 baseTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, mainUV);

                float2 gOff = viewTS.xy / max(abs(viewTS.z), 0.25) * (_GlitterDepth * 0.1 * _GlitterBaseDepth);
                float2 glitterUV = TRANSFORM_TEX(i.uv, _GlitterMap) - gOff;
                half glitter = SAMPLE_TEXTURE2D(_GlitterMap, sampler_GlitterMap, glitterUV).r;
                float sparkle = pow(saturate(glitter), max(_GlitterEdgesFalloff, 0.05)) * (0.5 + 0.5 * sin(_Time.y * _GlitterFrequency + i.uv.x * 20.0));

                float3 r = i.reflWS;
                r.y += _SkyboxOffsetY;
                float2 rotXZ = float2(r.x * _SkyboxRotSinCos.y - r.z * _SkyboxRotSinCos.x, r.x * _SkyboxRotSinCos.x + r.z * _SkyboxRotSinCos.y);
                r.xz = rotXZ;
                half3 sky = SAMPLE_TEXTURECUBE_LOD(_skyboxMap, sampler_skyboxMap, normalize(r), _MipMapStrength * 0.5).rgb;

                half3 col = lerp(baseTex.rgb * _DarkAlpha, sky * _ReflectionMapAlpha, _BrightnessAlpha);
                col += sparkle * _GlitterColor.rgb;
                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
