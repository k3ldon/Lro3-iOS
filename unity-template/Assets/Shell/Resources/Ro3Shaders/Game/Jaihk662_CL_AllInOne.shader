Shader "Jaihk662/CL/AllInOne"
{
    Properties
    {
        _MainTex ("Main Tex", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MSE ("MSE", Float) = 0
        _MSETex ("MSE Tex", 2D) = "black" {}
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0
        _Specular ("Specular", Range(0, 1)) = 0
        _Emission ("Emission", Range(0, 1)) = 0
        _AlphaMode ("Alpha Mode", Float) = 0
        _Opacity ("Opacity", Range(0, 1)) = 1
        _Cutoff ("Cutoff", Range(0, 1)) = 0.5
        _Cull ("Cull", Float) = 2
        _SrcBlend ("Src Blend", Float) = 1
        _DstBlend ("Dst Blend", Float) = 0
        _ZWrite ("ZWrite", Float) = 1
        _NORMALMAP ("Normal Map Toggle", Float) = 0
        _BumpMap ("Bump Map", 2D) = "bump" {}
        _SpecTex ("Spec Tex", 2D) = "white" {}
        _BumpIntense ("Bump Intense", Range(0, 10)) = 1
        _SpecIntense ("Spec Intense", Range(1, 20)) = 1
        _LightColor ("Light Color", Color) = (1, 1, 1, 1)
        _BackLightColor ("Back Light Color", Color) = (0, 0, 0, 1)
        _GIColor ("GI Color", Color) = (1, 1, 1, 1)
        _DiffusePow ("Diffuse Pow", Range(0.1, 4)) = 1
        _ShadowPower ("Shadow Power", Range(0, 1)) = 1
        _AOPower ("AO Power", Range(0, 1)) = 0
        _AOColor ("AO Color", Color) = (0, 0, 0, 1)
        _AOPow ("AO Pow", Range(0.1, 4)) = 1
        _FresnelLightColor ("Fresnel Light Color", Color) = (0, 0, 0, 1)
        _FresnelWidth ("Fresnel Width", Range(0.1, 16)) = 4
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite [_ZWrite]
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ DOTS_INSTANCING_ON

            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                float _MSE;
                float4 _MSETex_ST;
                float _Metallic;
                float _Smoothness;
                float _Specular;
                float _Emission;
                float _AlphaMode;
                float _Opacity;
                float _Cutoff;
                float _Cull;
                float _SrcBlend;
                float _DstBlend;
                float _ZWrite;
                float _NORMALMAP;
                float4 _BumpMap_ST;
                float4 _SpecTex_ST;
                float _BumpIntense;
                float _SpecIntense;
                half4 _LightColor;
                half4 _BackLightColor;
                half4 _GIColor;
                float _DiffusePow;
                float _ShadowPower;
                float _AOPower;
                half4 _AOColor;
                float _AOPow;
                half4 _FresnelLightColor;
                float _FresnelWidth;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_MSETex); SAMPLER(sampler_MSETex);
            TEXTURE2D(_SpecTex); SAMPLER(sampler_SpecTex);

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
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * _Color;
                if (_AlphaMode > 0.5 && _AlphaMode < 1.5)
                    clip(tex.a - _Cutoff);

                float3 N = normalize(i.normalWS);
                float3 V = normalize(i.viewDirWS);
                Light mainLight = GetMainLight();
                half NdotL = pow(saturate(dot(N, mainLight.direction) * 0.5 + 0.5), _DiffusePow);
                half3 lit = tex.rgb * (_GIColor.rgb * 0.35 + mainLight.color * _LightColor.rgb * NdotL);
                half fresnel = pow(saturate(1.0 - dot(N, V)), _FresnelWidth);
                lit += fresnel * _FresnelLightColor.rgb;
                if (_MSE > 0.5)
                {
                    half3 mse = SAMPLE_TEXTURE2D(_MSETex, sampler_MSETex, i.uv).rgb;
                    lit += tex.rgb * mse.b * _Emission;
                }
                lit = MixFog(lit, i.fogFactor);
                return half4(lit, tex.a * _Opacity);
            }
            ENDHLSL
        }
    }
}
