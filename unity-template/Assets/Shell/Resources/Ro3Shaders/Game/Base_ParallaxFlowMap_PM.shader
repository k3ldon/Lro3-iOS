Shader "Base/ParallaxFlowMap_PM"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _Brightness ("Brightness", Float) = 1
        _Contrast ("Contrast", Float) = 1
        _HeightDisplacement ("Height Displacement", Range(0, 1)) = 0.15
        _HeightAmount ("Height Amount", Range(0, 2)) = 1
        _HeightTileSpeed ("Height Tile Speed", Vector) = (1, 1, 0.05, 0)
        _ViewRayOffest ("View Ray Offset", Range(0, 0.42)) = 0.2
        _FlowMap ("Flow Map", 2D) = "white" {}
        _flowSpeed ("Flow Speed", Range(0, 2)) = 0.5
        _Alpha ("Alpha", Range(0, 1)) = 0.7
        _Transparency ("Transparency", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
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
                float4 _BaseMap_ST;
                float _Brightness;
                float _Contrast;
                float _HeightDisplacement;
                float _HeightAmount;
                float4 _HeightTileSpeed;
                float _ViewRayOffest;
                float4 _FlowMap_ST;
                float _flowSpeed;
                float _Alpha;
                float _Transparency;
            CBUFFER_END

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_FlowMap); SAMPLER(sampler_FlowMap);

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
                float2 flowUV = TRANSFORM_TEX(i.uv, _FlowMap) + _HeightTileSpeed.zw * _Time.y;
                half2 flowVec = (SAMPLE_TEXTURE2D(_FlowMap, sampler_FlowMap, flowUV).rg - 0.5) * _flowSpeed;

                float3 viewTS = normalize(i.viewDirTS);
                float2 pOff = viewTS.xy / max(abs(viewTS.z), 0.25) * (_HeightDisplacement * _ViewRayOffest * _HeightAmount);
                float2 baseUV = TRANSFORM_TEX(i.uv * _HeightTileSpeed.xy, _BaseMap) + flowVec * 0.2 - pOff;
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, baseUV);

                half3 col = pow(max(tex.rgb, 0.0001), _Contrast) * _Brightness * i.color.rgb;
                half alpha = saturate(tex.a * _Alpha * _Transparency * i.color.a);
                col = MixFog(col, i.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
