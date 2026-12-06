// Port of the game's Base/ModelUnlit (D3D11 only in the PC client).
// Used for SelectRole skybox/backdrop sprites (e.g. sc_creator_skybox_01 with _BaseMap=sc_creator_beijing_01)
// and unlit scene props across maps. Supports both _MainTex and _BaseMap, DOTS_INSTANCING_ON, and optional
// alpha-test cutoff (_Cutoff).
Shader "Base/ModelUnlit"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _BaseMap ("Base Map", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0
        _Cull ("Cull", Float) = 2
        _FogColor ("Fog Color", Color) = (0.7,0.8,0.9,1)
        _FogDensity ("Fog Density", Float) = 0
        _IndirectLightScale ("Indirect Light Scale", Float) = 1
        _CorrectObjectDarkFaceColor ("Correct Object Dark Face Color", Float) = 0
        _CorrectSceneColorValue ("Correct Scene Color Value", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #pragma multi_compile_local _ _ALPHATEST_ON _ALPHATEST
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Shell/Resources/Ro3Shaders/Game/Ro3Common.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _BaseMap_ST;
                half4 _Color;
                half4 _BaseColor;
                float _Cutoff;
                float _Cull;
                half4 _FogColor;
                float _FogDensity;
                float _IndirectLightScale;
                float _CorrectObjectDarkFaceColor;
                float _CorrectSceneColorValue;
            CBUFFER_END

            #ifdef UNITY_DOTS_INSTANCING_ENABLED
            UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
                UNITY_DOTS_INSTANCED_PROP(float4, _Color)
                UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
                UNITY_DOTS_INSTANCED_PROP(float, _Cutoff)
                UNITY_DOTS_INSTANCED_PROP(float, _FogDensity)
            UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
            #define _Color UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _Color)
            #define _BaseColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor)
            #define _Cutoff UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Cutoff)
            #define _FogDensity UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _FogDensity)
            #endif

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 uvBase : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.uvBase = v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 mainTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half4 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uvBase);
                half4 col = mainTex * baseTex * _Color * _BaseColor * i.color;
            #if defined(_ALPHATEST_ON) || defined(_ALPHATEST)
                clip(col.a - (_Cutoff > 0.001 ? _Cutoff : 0.5));
            #else
                if (_Cutoff > 0.001)
                    clip(col.a - _Cutoff);
            #endif
                if (_FogDensity > 0.00001)
                {
                    float dist = length(_WorldSpaceCameraPos.xyz - i.positionWS);
                    half fog = 1.0h - saturate(dist * _FogDensity);
                    col.rgb = lerp(_FogColor.rgb, col.rgb, fog);
                }
                return half4(col.rgb, 1.0h);
            }
            ENDHLSL
        }
    }
}
