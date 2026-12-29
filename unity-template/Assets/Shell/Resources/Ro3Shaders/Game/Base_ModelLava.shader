Shader "Base/ModelLava"
{
    Properties
    {
        _Depth_Distance ("Depth Distance", Range(0, 1)) = 0.3
        _Brightness ("Brightness", Range(0, 5)) = 1
        _Magma_Tex ("Magma Tex", 2D) = "white" {}
        _Size ("Size", Range(0, 1)) = 1
        _Flow_Tex ("Flow Tex", 2D) = "white" {}
        _Flow_Speed ("Flow Speed", Range(-1, 1)) = 0.3
        _Flow_Strength ("Flow Strength", Range(0, 1)) = 0.1
        _Distor_Tex ("Distor Tex", 2D) = "white" {}
        _Distor_Size ("Distor Size", Range(0, 1)) = 1
        _Distor_Intensity ("Distor Intensity", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "UniversalForwardOnly"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ DOTS_INSTANCING_ON

            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Depth_Distance;
                float _Brightness;
                float4 _Magma_Tex_ST;
                float _Size;
                float4 _Flow_Tex_ST;
                float _Flow_Speed;
                float _Flow_Strength;
                float4 _Distor_Tex_ST;
                float _Distor_Size;
                float _Distor_Intensity;
            CBUFFER_END

            TEXTURE2D(_Magma_Tex); SAMPLER(sampler_Magma_Tex);
            TEXTURE2D(_Flow_Tex); SAMPLER(sampler_Flow_Tex);
            TEXTURE2D(_Distor_Tex); SAMPLER(sampler_Distor_Tex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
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
                o.uv = v.uv;
                o.screenPos = ComputeScreenPos(o.positionCS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float2 distUV = i.uv * max(_Distor_Size, 0.01) + float2(0.0, _Time.y * _Flow_Speed * 0.5);
                half2 distort = (SAMPLE_TEXTURE2D(_Distor_Tex, sampler_Distor_Tex, distUV).rg - 0.5) * _Distor_Intensity * 0.15;
                float2 flowUV = TRANSFORM_TEX(i.uv, _Flow_Tex) + float2(0.0, _Time.y * _Flow_Speed) + distort;
                half2 flow = (SAMPLE_TEXTURE2D(_Flow_Tex, sampler_Flow_Tex, flowUV).rg - 0.5) * _Flow_Strength;

                float2 magmaUV = TRANSFORM_TEX(i.uv * max(_Size, 0.01), _Magma_Tex) + flow + distort;
                half4 magma = SAMPLE_TEXTURE2D(_Magma_Tex, sampler_Magma_Tex, magmaUV);

                float2 screenUV = i.screenPos.xy / max(i.screenPos.w, 0.0001);
                float sceneEyeZ = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float depthFade = saturate((sceneEyeZ - i.screenPos.w) / max(_Depth_Distance, 0.001));

                half3 col = magma.rgb * _Brightness;
                col = MixFog(col, i.fogFactor);
                return half4(col, saturate(magma.a * depthFade));
            }
            ENDHLSL
        }
    }
}
