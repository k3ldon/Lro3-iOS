Shader "Base/Gpu Instancing Ground Blend Grass"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _GroundMap ("Ground Map", 2D) = "white" {}
        _worldEndPos ("World End Pos", Vector) = (0, 0, 0, 0)
        _worldBeginPos ("World Begin Pos", Vector) = (0, 0, 0, 0)
        _Cutoff ("Cutoff", Range(0, 1)) = 0
        _cohesionStrength ("Cohesion Strength", Range(0, 5)) = 0
        _emissionStrength ("Emission Strength", Range(0, 2)) = 1
        _grassSaturation ("Grass Saturation", Float) = 0
        _hmin ("H Min", Range(0, 1)) = 0
        _hmax ("H Max", Range(0, 1)) = 1
        _hOffset ("H Offset", Range(-1, 1)) = 0
        _vmin ("V Min", Range(0, 1)) = 0
        _vmax ("V Max", Range(0, 1)) = 1
        _vOffset ("V Offset", Range(-5, 5)) = 0
        _WindStrength ("Wind Strength", Float) = 0.1
        _WindFrequency ("Wind Frequency", Float) = 1
        _WindSpeed ("Wind Speed", Float) = 1
    }

    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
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
                float4 _GroundMap_ST;
                float4 _worldEndPos;
                float4 _worldBeginPos;
                float _Cutoff;
                float _cohesionStrength;
                float _emissionStrength;
                float _grassSaturation;
                float _hmin;
                float _hmax;
                float _hOffset;
                float _vmin;
                float _vmax;
                float _vOffset;
                float _WindStrength;
                float _WindFrequency;
                float _WindSpeed;
            CBUFFER_END

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_GroundMap); SAMPLER(sampler_GroundMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                half4 color : COLOR;
                float fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);

                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                float windPhase = _Time.y * _WindSpeed + (posWS.x + posWS.z) * _WindFrequency;
                float sway = sin(windPhase) * _WindStrength * saturate(v.uv.y);
                posWS.xz += float2(sway, sway * 0.5);

                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.color = v.color;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                clip(tex.a - _Cutoff);

                float2 span = max(_worldEndPos.xz - _worldBeginPos.xz, float2(0.001, 0.001));
                float2 groundUV = saturate((i.positionWS.xz - _worldBeginPos.xz) / span);
                half3 ground = SAMPLE_TEXTURE2D(_GroundMap, sampler_GroundMap, groundUV).rgb;

                half blendT = saturate(_cohesionStrength * 0.25 * (1.0 - saturate(i.uv.y)));
                half3 albedo = lerp(tex.rgb * i.color.rgb, ground, blendT);

                Light mainLight = GetMainLight();
                half NdotL = saturate(dot(normalize(i.normalWS), mainLight.direction) * 0.5 + 0.5);
                half3 col = albedo * (mainLight.color * NdotL + half3(0.35, 0.35, 0.35)) * _emissionStrength;
                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
