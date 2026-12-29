Shader "Base/ModelSkyboxWithFog"
{
    Properties
    {
        _MainTex ("Main Tex", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _Emission ("Emission", Float) = 0
        _EmissionMap ("Emission Map", 2D) = "black" {}
        _EmissionPower ("Emission Power", Float) = 1
        _UVoffset ("UV Offset", Float) = 0
        _UVoffsetIntensity ("UV Offset Intensity", Vector) = (0, 0, 0, 0)
        _Cull ("Cull", Float) = 2
        _CorrectSceneColorValue ("Correct Scene Color Value", Range(0, 1)) = 0
        _RECEIVE_SHADOWS ("Receive Shadows", Float) = 0
        _RimColor ("Rim Color", Color) = (0, 0, 0, 0)
        _Rim2Color ("Rim2 Color", Color) = (0, 0, 0, 0)
        _BrightColor ("Bright Color", Color) = (0, 0, 0, 0)
        _RimLightColor ("Rim Light Color", Color) = (1, 1, 1, 1)
        _Rim2LightColor ("Rim2 Light Color", Color) = (1, 1, 1, 1)
        _RimMin ("Rim Min", Range(0, 1)) = 0
        _RimMax ("Rim Max", Range(0, 1)) = 1
        _RimReverse ("Rim Reverse", Float) = 0
        _DissolveValue ("Dissolve Value", Float) = 0
        _DissolveIntenstiy ("Dissolve Intensity", Float) = 0
        _LocalPosition ("Local Position", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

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
                float4 _MainTex_ST;
                half4 _Color;
                float _Emission;
                float4 _EmissionMap_ST;
                float _EmissionPower;
                float _UVoffset;
                float4 _UVoffsetIntensity;
                float _Cull;
                float _CorrectSceneColorValue;
                float _RECEIVE_SHADOWS;
                half4 _RimColor;
                half4 _Rim2Color;
                half4 _BrightColor;
                half4 _RimLightColor;
                half4 _Rim2LightColor;
                float _RimMin;
                float _RimMax;
                float _RimReverse;
                float _DissolveValue;
                float _DissolveIntenstiy;
                float4 _LocalPosition;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);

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
                o.uv = TRANSFORM_TEX(v.uv, _MainTex) + _UVoffset * _UVoffsetIntensity.xy * _Time.y;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half3 em = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb;
                half3 col = tex.rgb * _Color.rgb + em * (_Emission * _EmissionPower);

                half ndv = saturate(dot(normalize(i.normalWS), normalize(i.viewDirWS)));
                half rimBase = _RimReverse > 0.5 ? ndv : (1.0 - ndv);
                half rim = smoothstep(_RimMin, max(_RimMax, _RimMin + 0.001), rimBase);
                col += rim * _RimColor.rgb * _RimLightColor.rgb * _RimColor.a;

                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
