Shader "HappyEngine/EnvReflection/ReflectionPlane"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _ReflectionAlpha ("Reflection Alpha", Range(0, 1)) = 0.5
        _TransitionScale ("Transition Scale", Range(1, 6)) = 5
        _TransitionOffset ("Transition Offset", Range(0, 0.3)) = 0.1
        _DistortMap ("Distort Map", 2D) = "white" {}
        _Speed_X ("Speed X", Float) = 0
        _Speed_Y ("Speed Y", Float) = 0
        _ReflectionDistort ("Reflection Distort", Range(0, 0.2)) = 0.01
        _DistortOffset ("Distort Offset", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "UniversalForward"
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _ReflectionAlpha;
                float _TransitionScale;
                float _TransitionOffset;
                float4 _DistortMap_ST;
                float _Speed_X;
                float _Speed_Y;
                float _ReflectionDistort;
                float _DistortOffset;
            CBUFFER_END

            TEXTURE2D(_DistortMap); SAMPLER(sampler_DistortMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _DistortMap);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 dUV = i.uv + float2(_Speed_X, _Speed_Y) * _Time.y;
                half distort = SAMPLE_TEXTURE2D(_DistortMap, sampler_DistortMap, dUV).r;
                half fade = saturate((distort + _TransitionOffset) * _ReflectionAlpha * _Color.a);
                return half4(_Color.rgb, fade * 0.35h);
            }
            ENDHLSL
        }
    }
}
