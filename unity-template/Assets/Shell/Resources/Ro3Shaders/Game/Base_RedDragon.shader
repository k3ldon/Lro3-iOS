Shader "Base/RedDragon"
{
    Properties
    {
        _MainTex ("Main Tex", 2D) = "white" {}
        _CorrectSceneColorValue ("Correct Scene Color Value", Range(0, 1)) = 0
        _GIColor ("GI Color", Color) = (1, 1, 1, 1)
        _specularColor ("Specular Color", Color) = (1, 1, 1, 0)
        _smoothness ("Smoothness", Float) = 20
        _IceTex ("Ice Tex", 2D) = "black" {}
        _multiplyColor ("Multiply Color", Color) = (1, 1, 1, 0)
        _rampmax ("Ramp Max", Float) = 1
        _rampmin ("Ramp Min", Float) = 0
        _FreezeColor ("Freeze Color", Color) = (1, 1, 1, 0)
        _FreezeIntensity ("Freeze Intensity", Range(0, 1)) = 0
        _FreezeDetailIntensity ("Freeze Detail Intensity", Range(0, 1)) = 1
        _FreezeThickness ("Freeze Thickness", Float) = 1
        _FreezeAlpha ("Freeze Alpha", Range(0, 1)) = 1
        _FreezeTransparent ("Freeze Transparent", Range(0, 1)) = 0
        _FreezeLineColor ("Freeze Line Color", Color) = (1, 1, 1, 0)
        _FreezeEdgeOut ("Freeze Edge Out", Range(0, 1)) = 0
        _LavaTex ("Lava Tex", 2D) = "white" {}
        _LavaColor ("Lava Color", Color) = (1, 1, 1, 0)
        _LavaSpeed ("Lava Speed", Range(0, 1)) = 0.1
        _LavaHighColor ("Lava High Color", Color) = (1, 1, 1, 0)
        _LavaEdgeMin ("Lava Edge Min", Range(0, 1)) = 1
        _LavaEdgeMax ("Lava Edge Max", Range(0, 1)) = 0
        LavaLuminance ("Lava Luminance", Range(0, 1)) = 0.5
        _DistortNoise ("Distort Noise", 2D) = "black" {}
        _DistortMask ("Distort Mask", 2D) = "white" {}
        _FresnelColor ("Fresnel Color", Color) = (1, 1, 1, 0)
        _FresnelOffset ("Fresnel Offset", Range(-1, 1)) = 0
        _FresnelScale ("Fresnel Scale", Range(0, 1)) = 0.74
        _HitedColor ("Hit Color", Color) = (1, 1, 1, 1)
        _HitedIntensity ("Hit Intensity", Range(0, 1)) = 0
        DitherItensity ("Dither Intensity", Range(0, 1)) = 0
        _AlphaTest ("Alpha Test", Float) = 0
        _OutlineDist ("Outline Dist", Range(0, 1)) = 0
        _Dissolve ("Dissolve", Float) = 0
        _DissolveTex ("Dissolve Tex", 2D) = "black" {}
        _DissolveOffsetScale ("Dissolve Offset Scale", Vector) = (0, 0, 1, 1)
        _DissolveColor ("Dissolve Color", Color) = (1, 1, 1, 1)
        _DissolveSmooth ("Dissolve Smooth", Range(0.01, 2)) = 0.01
        _DissolveWidth ("Dissolve Width", Range(0.01, 1)) = 0.01
        _DissolveStrength ("Dissolve Strength", Range(0, 2)) = 0.5
        _OutlineColor ("Outline Color", Color) = (0, 0, 0, 1)
        _OutlineWidth ("Outline Width", Range(0, 1)) = 0.1
    }

    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }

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
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ DOTS_INSTANCING_ON

            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _CorrectSceneColorValue;
                half4 _GIColor;
                half4 _specularColor;
                float _smoothness;
                float4 _IceTex_ST;
                half4 _multiplyColor;
                float _rampmax;
                float _rampmin;
                half4 _FreezeColor;
                float _FreezeIntensity;
                float _FreezeDetailIntensity;
                float _FreezeThickness;
                float _FreezeAlpha;
                float _FreezeTransparent;
                half4 _FreezeLineColor;
                float _FreezeEdgeOut;
                float4 _LavaTex_ST;
                half4 _LavaColor;
                float _LavaSpeed;
                half4 _LavaHighColor;
                float _LavaEdgeMin;
                float _LavaEdgeMax;
                float LavaLuminance;
                float4 _DistortNoise_ST;
                float4 _DistortMask_ST;
                half4 _FresnelColor;
                float _FresnelOffset;
                float _FresnelScale;
                half4 _HitedColor;
                float _HitedIntensity;
                float DitherItensity;
                float _AlphaTest;
                float _OutlineDist;
                float _Dissolve;
                float4 _DissolveTex_ST;
                float4 _DissolveOffsetScale;
                half4 _DissolveColor;
                float _DissolveSmooth;
                float _DissolveWidth;
                float _DissolveStrength;
                half4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_IceTex); SAMPLER(sampler_IceTex);
            TEXTURE2D(_LavaTex); SAMPLER(sampler_LavaTex);
            TEXTURE2D(_DissolveTex); SAMPLER(sampler_DissolveTex);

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
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                if (_AlphaTest > 0.5)
                    clip(tex.a - 0.5);

                if (_Dissolve > 0.001)
                {
                    float2 dUV = i.uv * _DissolveOffsetScale.zw + _DissolveOffsetScale.xy;
                    half dVal = SAMPLE_TEXTURE2D(_DissolveTex, sampler_DissolveTex, dUV).r;
                    clip(dVal - _Dissolve);
                }

                float3 N = normalize(i.normalWS);
                float3 V = normalize(i.viewDirWS);
                Light mainLight = GetMainLight();
                half NdotL = smoothstep(_rampmin, max(_rampmax, _rampmin + 0.001), dot(N, mainLight.direction) * 0.5 + 0.5);
                half3 H = normalize(mainLight.direction + V);
                half spec = pow(saturate(dot(N, H)), max(_smoothness, 1.0)) * 0.35;

                half3 col = tex.rgb * _multiplyColor.rgb * (_GIColor.rgb * 0.45 + mainLight.color * NdotL) + spec * _specularColor.rgb;

                half3 lava = SAMPLE_TEXTURE2D(_LavaTex, sampler_LavaTex, TRANSFORM_TEX(i.uv, _LavaTex) + float2(0.0, _Time.y * _LavaSpeed)).rgb;
                col += lava * _LavaColor.rgb * LavaLuminance * 0.25;

                if (_FreezeIntensity > 0.001)
                {
                    half3 ice = SAMPLE_TEXTURE2D(_IceTex, sampler_IceTex, TRANSFORM_TEX(i.uv, _IceTex)).rgb;
                    col = lerp(col, ice * _FreezeColor.rgb * _FreezeDetailIntensity, _FreezeIntensity);
                }

                half fresnel = pow(saturate(1.0 - dot(N, V) + _FresnelOffset), 3.0) * _FresnelScale;
                col += fresnel * _FresnelColor.rgb;
                col = lerp(col, _HitedColor.rgb, _HitedIntensity);

                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
