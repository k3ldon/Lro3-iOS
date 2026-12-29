Shader "ROMeta/3DCharacter/Fur"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _Brightness ("Brightness", Range(1, 2)) = 1
        _FurTex ("Fur Tex", 2D) = "white" {}
        _DirectionControl ("Direction Control", Vector) = (-1, 0.5, 0, 1)
        _LightingThr ("Lighting Threshold", Range(-1, 1)) = 0.5
        _SoftEdge ("Soft Edge", Range(0, 1)) = 0
        _ShadowColor ("Shadow Color", Color) = (0, 0, 0, 0)
        _SmoothSWitch ("Smooth Switch", Float) = 0
        _WidthFactor ("Width Factor", Range(-1, 1)) = 0.5
        _FurLength ("Fur Length", Range(0.0002, 0.2)) = 0.0333
        _Cutoff ("Cutoff", Range(0, 1)) = 0.5
        _CutoffEnd ("Cutoff End", Range(0, 1)) = 0.5
        _EdgeFade ("Edge Fade", Range(0, 1)) = 0.4
        _Gravity ("Gravity", Vector) = (0, -1, 0, 0)
        _GravityStrength ("Gravity Strength", Range(0, 1)) = 0.25
        _Distortedscale ("Distorted Scale", Range(0.1, 2)) = 1
        _DistortedSpeed ("Distorted Speed", Range(0, 0.5)) = 0.05
        _UVOffset ("UV Offset", Range(0, 1)) = 0
        _AOColor ("AO Color", Color) = (0, 0, 0, 0)
        _ShadowLerp ("Shadow Lerp", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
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
                float4 _BaseMap_ST;
                float _Brightness;
                float4 _FurTex_ST;
                float4 _DirectionControl;
                float _LightingThr;
                float _SoftEdge;
                half4 _ShadowColor;
                float _SmoothSWitch;
                float _WidthFactor;
                float _FurLength;
                float _Cutoff;
                float _CutoffEnd;
                float _EdgeFade;
                float4 _Gravity;
                float _GravityStrength;
                float _Distortedscale;
                float _DistortedSpeed;
                float _UVOffset;
                half4 _AOColor;
                float _ShadowLerp;
            CBUFFER_END

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_FurTex); SAMPLER(sampler_FurTex);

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
                float fogFactor : TEXCOORD2;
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
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half furMask = SAMPLE_TEXTURE2D(_FurTex, sampler_FurTex, TRANSFORM_TEX(i.uv, _FurTex)).r;

                Light mainLight = GetMainLight();
                half NdotL = dot(normalize(i.normalWS), normalize(_DirectionControl.xyz + mainLight.direction));
                half ramp = smoothstep(_LightingThr - _SoftEdge, _LightingThr + _SoftEdge + 0.001, NdotL);
                half3 lit = lerp(lerp(baseTex.rgb * 0.65, _ShadowColor.rgb, _ShadowColor.a * _ShadowLerp), baseTex.rgb, ramp);
                lit *= _Brightness * lerp(1.0, 0.85 + 0.15 * furMask, 0.5);
                lit = MixFog(lit, i.fogFactor);
                return half4(lit, 1.0h);
            }
            ENDHLSL
        }
    }
}
