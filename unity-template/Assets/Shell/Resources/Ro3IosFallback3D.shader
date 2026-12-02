Shader "Hidden/Ro3Ios/Fallback3D"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0
        _HeightMap ("HeightMap", 2D) = "white" {}
        _NormalMap ("NormalMap", 2D) = "white" {}
        _SplatAtlas ("SplatAtlas", 2D) = "black" {}
        _Control ("Control", 2D) = "white" {}
        _Control2 ("Control2", 2D) = "black" {}
        _Control3 ("Control3", 2D) = "white" {}
        _Control4 ("Control4", 2D) = "black" {}
        _Index ("Index", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #pragma multi_compile_local _ GPUSKIN_ON
            #pragma multi_compile_local _ _ALPHATEST_ON

            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _MainTex_ST;
                half4 _BaseColor;
                half4 _Color;
                half _Cutoff;
            CBUFFER_END

            #ifdef UNITY_DOTS_INSTANCING_ENABLED
            UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
                UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
                UNITY_DOTS_INSTANCED_PROP(float4, _Color)
            UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
            #define _BaseColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor)
            #define _Color UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _Color)
            #endif

            #ifdef GPUSKIN_ON
            TEXTURE2D_FLOAT(_GlobalBoneMatricesTexture);
            float4 _GlobalBoneMatricesTextureSize;

            float3x4 BoneMatrix(int index)
            {
                int width = (int)_GlobalBoneMatricesTextureSize.x;
                int groupHeight = (int)_GlobalBoneMatricesTextureSize.w;
                int perGroup = groupHeight * width / 3;
                int group = index / perGroup;
                int rest = index % perGroup;
                int2 texel = int2(rest / groupHeight * 3, rest % groupHeight + group * groupHeight);
                return float3x4(LOAD_TEXTURE2D(_GlobalBoneMatricesTexture, texel),
                                LOAD_TEXTURE2D(_GlobalBoneMatricesTexture, texel + int2(1, 0)),
                                LOAD_TEXTURE2D(_GlobalBoneMatricesTexture, texel + int2(2, 0)));
            }

            float3x4 SkinMatrix(int first, uint4 indices, float4 weights)
            {
                float3x4 skin = BoneMatrix(first + indices.x) * weights.x;
                if (weights.y > 0.001) skin += BoneMatrix(first + indices.y) * weights.y;
                if (weights.x + weights.y < 0.999)
                {
                    if (weights.z > 0.001) skin += BoneMatrix(first + indices.z) * weights.z;
                    if (weights.w > 0.001) skin += BoneMatrix(first + indices.w) * weights.w;
                }
                return skin;
            }
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            #ifdef GPUSKIN_ON
                float4 weights : BLENDWEIGHTS;
                uint4 indices : BLENDINDICES;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert (Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float3 position = input.positionOS.xyz;
                float3 normal = input.normalOS;
            #ifdef GPUSKIN_ON
                if (unity_LightmapST.y < 0.5 && _GlobalBoneMatricesTextureSize.w > 0 && dot(input.weights, 1) > 0.001)
                {
                    float3x4 skin = SkinMatrix((int)unity_LightmapST.x, input.indices, input.weights);
                    position = mul(skin, float4(position, 1));
                    normal = mul((float3x3)skin, normal);
                }
            #endif
                o.positionCS = TransformObjectToHClip(position);
                o.uv = input.uv;
                o.normalWS = TransformObjectToWorldNormal(normal);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw)
                        * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv * _MainTex_ST.xy + _MainTex_ST.zw)
                        * _BaseColor * _Color;
            #ifdef _ALPHATEST_ON
                clip(c.a - (_Cutoff > 0 ? _Cutoff : 0.5));
            #endif
                Light light = GetMainLight();
                half ndl = saturate(dot(normalize(i.normalWS), light.direction));
                c.rgb *= 0.45 + 0.75 * ndl * max(light.color, half3(0.6, 0.6, 0.6));
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }
    }
}
