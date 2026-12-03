Shader "Base/ModelCrystal"
{
    Properties
    {
        _Mix_tex ("Mix Tex", 2D) = "white" {}
        _Normal_Tex ("Normal Tex", 2D) = "bump" {}
        _Nebula_tex ("Nebula Tex", 2D) = "black" {}
        _Fresnel_Col ("Fresnel Color", Color) = (0.6, 0.7, 1, 1)
        _Fresnel_Intensity ("Fresnel Intensity", Float) = 1.0
        _Fresnel_Pow ("Fresnel Power", Float) = 3.0
        _Translucent_Col ("Translucent Color", Color) = (0.3, 0.4, 0.8, 1)
        _Translucent_Intensity ("Translucent Intensity", Float) = 0.5
        _Nebula_Distortion ("Nebula Distortion", Float) = 0.1
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Mix_tex_ST;
                float4 _Normal_Tex_ST;
                float4 _Nebula_tex_ST;
                half4 _Fresnel_Col;
                float _Fresnel_Intensity;
                float _Fresnel_Pow;
                half4 _Translucent_Col;
                float _Translucent_Intensity;
                float _Nebula_Distortion;
            CBUFFER_END

            TEXTURE2D(_Mix_tex); SAMPLER(sampler_Mix_tex);
            TEXTURE2D(_Normal_Tex); SAMPLER(sampler_Normal_Tex);
            TEXTURE2D(_Nebula_tex); SAMPLER(sampler_Nebula_tex);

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
                o.uv = TRANSFORM_TEX(v.uv, _Mix_tex);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 n = normalize(i.normalWS);
                float3 v = normalize(_WorldSpaceCameraPos.xyz - i.positionWS);
                half4 mixTex = SAMPLE_TEXTURE2D(_Mix_tex, sampler_Mix_tex, i.uv);
                half2 nrm = SAMPLE_TEXTURE2D(_Normal_Tex, sampler_Normal_Tex, i.uv * _Normal_Tex_ST.xy + _Normal_Tex_ST.zw).xy * 2.0h - 1.0h;
                float2 nebUv = i.uv * _Nebula_tex_ST.xy + _Nebula_tex_ST.zw + nrm * _Nebula_Distortion;
                half3 neb = SAMPLE_TEXTURE2D(_Nebula_tex, sampler_Nebula_tex, nebUv).rgb;
                half fres = pow(1.0h - saturate(dot(n, v)), max(_Fresnel_Pow, 0.5)) * _Fresnel_Intensity;
                float ndl = saturate(dot(n, normalize(_MainLightPosition.xyz)));
                half3 lit = mixTex.rgb * (max(half3(0.35h, 0.35h, 0.35h), SampleSH(n)) + _MainLightColor.rgb * ndl * 0.65h);
                half3 col = lit + neb * 0.5h + _Fresnel_Col.rgb * fres * 0.4h + _Translucent_Col.rgb * _Translucent_Intensity * 0.25h;
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
