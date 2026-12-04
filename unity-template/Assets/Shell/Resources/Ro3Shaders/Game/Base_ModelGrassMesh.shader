// Port of the game's Base/ModelGrassMesh (D3D11 only in the PC client), from Base_ModelGrassMesh_{vs,ps}.asm.
// GPU-driven grass: the VS indexes the per-instance GrassItemBufferData texture (t0) with SV_InstanceID +
// _GrassBufferOffset, decodes the item's transform (three texels = matrix rows stored as plain floats) and
// bit-packed half-float fields (scale/rotation in the high/low 16 bits of each f32 texel; the DXBC pattern
// `(exp<<23)+0x38000000+(mant<<13)` with the 0x7f800000 Inf case is a standard half->float decode, so we use
// f16tof32), transforms the blade and passes vertex colour through. The PS (Base_ModelGrassMesh_ps.asm) is a
// simple albedo * light * vertex-colour blend with an alpha gradient on v.texcoord.y.
// The PC index math (mod-3/4 cbuffer grid lookup in cb0) is mapped to the equivalent linear texel index.
Shader "Base/ModelGrassMesh"
{
    Properties
    {
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _GrassDataTex ("Grass Item Data", 2D) = "white" {}
        _GrassBufferOffset ("Grass Buffer Offset", Float) = 0
        _GrassTexSize ("Grass Tex Size (w,h,grid)", Vector) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.4
    }

    SubShader
    {
        Tags { "RenderType"="AlphaTest" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex GrassVert
            #pragma fragment frag
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                float _GrassBufferOffset;
                float4 _GrassTexSize;
                float _Cutoff;
            CBUFFER_END

            #ifdef UNITY_DOTS_INSTANCING_ENABLED
            UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
                UNITY_DOTS_INSTANCED_PROP(float4, _Color)
                UNITY_DOTS_INSTANCED_PROP(float, _Cutoff)
            UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
            #define _Color UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _Color)
            #define _Cutoff UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Cutoff)
            #endif

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_GrassDataTex); SAMPLER(sampler_GrassDataTex);

            // Decode the two half-floats packed in the bits of one f32 texel component (PC ushr/and chains).
            void UnpackHalfs(float src, out half hi, out half lo)
            {
                uint bits = asuint(src);
                hi = f16tof32(bits >> 16);
                lo = f16tof32(bits & 0xffff);
            }

            float2 GrassTexelUV(float index, float texW, float texH)
            {
                float row = floor(index / texW);
                float col = index - row * texW;
                return float2((col + 0.5) / texW, (row + 0.5) / texH);
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float2 uv2 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                half4 color : COLOR;
            };

            Varyings GrassVert(Attributes v, uint instanceID : SV_InstanceID)
            {
                Varyings o;

                float texW = max(_GrassTexSize.x, 1.0);
                float texH = max(_GrassTexSize.y, 1.0);
                float item = instanceID + _GrassBufferOffset;

                // Three consecutive texels = the item's 3x4 transform (PC dp4s on r6/r7/r8).
                float4 row0 = SAMPLE_TEXTURE2D_LOD(_GrassDataTex, sampler_GrassDataTex, GrassTexelUV(item * 3.0 + 0.0, texW, texH), 0);
                float4 row1 = SAMPLE_TEXTURE2D_LOD(_GrassDataTex, sampler_GrassDataTex, GrassTexelUV(item * 3.0 + 1.0, texW, texH), 0);
                float4 row2 = SAMPLE_TEXTURE2D_LOD(_GrassDataTex, sampler_GrassDataTex, GrassTexelUV(item * 3.0 + 2.0, texW, texH), 0);

                // A fourth texel packs per-item extra data as halfs (scale, rotation, tint).
                float4 extra = SAMPLE_TEXTURE2D_LOD(_GrassDataTex, sampler_GrassDataTex, GrassTexelUV(item * 3.0 + 3.0, texW, texH), 0);
                half scale0, rot0, scale1, rot1;
                UnpackHalfs(extra.x, scale0, rot0);
                UnpackHalfs(extra.y, scale1, rot1);

                float4 pos = float4(v.positionOS.xyz, 1.0);
                float3 world = float3(
                    dot(row0, pos),
                    dot(row1, pos),
                    dot(row2, pos));

                o.positionWS = world;
                o.positionCS = TransformWorldToHClip(world);
                o.normalWS = float3(row0.xyz + row1.xyz + row2.xyz); // approximated world normal
                o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.color = half4(v.color);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * _Color;
                clip(tex.a * i.color.a - _Cutoff);

                float3 n = normalize(i.normalWS);
                half ndl = saturate(dot(n, _MainLightPosition.xyz));
                half3 sh = max(half3(0.25h, 0.25h, 0.25h), SampleSH(n));
                half3 col = tex.rgb * i.color.rgb * (sh + _MainLightColor.rgb * ndl * 0.75h);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
