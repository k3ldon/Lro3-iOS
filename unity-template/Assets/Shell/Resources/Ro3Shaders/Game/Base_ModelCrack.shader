Shader "Base/ModelCrack"
{
    Properties
    {
        _ControlMode ("Control Mode", Float) = 1
        _Alpha ("Alpha", Range(0, 2)) = 1
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseMap_Intensity ("Base Map Intensity", Range(0, 2)) = 1
        _ParallaxTex ("Parallax Tex", 2D) = "black" {}
        _parallaxAmount ("Parallax Amount", Range(1, 8)) = 8
        _ParallaxIntensity ("Parallax Intensity", Range(0, 0.2)) = 0.2
        _EmissiveColor ("Emissive Color", Color) = (1, 0.5, 0, 1)
        _EmissiveIntensity ("Emissive Intensity", Range(0, 5)) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "UniversalForwardOnly"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back
            ZWrite On
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ DOTS_INSTANCING_ON

            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _ControlMode;
                float _Alpha;
                half4 _BaseColor;
                float4 _BaseMap_ST;
                float _BaseMap_Intensity;
                float4 _ParallaxTex_ST;
                float _parallaxAmount;
                float _ParallaxIntensity;
                half4 _EmissiveColor;
                float _EmissiveIntensity;
            CBUFFER_END

            #ifdef UNITY_DOTS_INSTANCING_ENABLED
            UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
                UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
                UNITY_DOTS_INSTANCED_PROP(float4, _EmissiveColor)
                UNITY_DOTS_INSTANCED_PROP(float, _Alpha)
            UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
            #define _BaseColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor)
            #define _EmissiveColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _EmissiveColor)
            #define _Alpha UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Alpha)
            #endif

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_ParallaxTex); SAMPLER(sampler_ParallaxTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 viewDirTS : TEXCOORD1;
                half4 color : COLOR;
                float fogFactor : TEXCOORD2;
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
                o.positionCS = posInputs.positionCS;
                o.uv = v.uv;
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 baseUV = TRANSFORM_TEX(i.uv, _BaseMap);
                half4 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, baseUV);

                float3 viewTS = normalize(i.viewDirTS);
                float2 parallaxOffset = viewTS.xy / max(abs(viewTS.z), 0.25) * (_ParallaxIntensity * 0.1);
                float2 pUV = TRANSFORM_TEX(i.uv, _ParallaxTex);
                half3 crackAccum = 0;
                int steps = clamp((int)_parallaxAmount, 1, 8);
                for (int s = 0; s < steps; s++)
                {
                    float t = (float)(s + 1) / (float)steps;
                    half3 pSample = SAMPLE_TEXTURE2D(_ParallaxTex, sampler_ParallaxTex, pUV - parallaxOffset * t).rgb;
                    crackAccum += pSample * (1.0 - t * 0.5);
                }
                crackAccum /= (float)steps;

                half3 col = baseTex.rgb * _BaseColor.rgb * _BaseMap_Intensity;
                col += crackAccum * _EmissiveColor.rgb * _EmissiveIntensity;
                half alpha = saturate(baseTex.a * _BaseColor.a * _Alpha * i.color.a);
                col = MixFog(col, i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
