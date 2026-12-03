#ifndef RO3_MODEL_OBJECT_SKIN_INCLUDED
#define RO3_MODEL_OBJECT_SKIN_INCLUDED

#include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"
#include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Lighting.hlsl"

CBUFFER_START(UnityPerMaterial)
    float4 _MainTex_ST;
    float4 _FlowMap_ST;
    half4 _Color;
    half4 _Emission;
    float _Cutoff;
    float _Cull;
    float _EmissionPower;
    float _EmissionSpeed;
    float _EmissionAmplitude;
    float _CorrectObjectDarkFaceColor;
    float _CorrectSceneColorValue;
    float _IndirectLightScale;
CBUFFER_END

TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
TEXTURE2D(_GPUSkinning_TextureMatrix); SAMPLER(sampler_GPUSkinning_TextureMatrix);
float4 _GPUSkinning_TextureSize_NumPixelsPerFrame;

UNITY_INSTANCING_BUFFER_START(GPUSkinningProperties0)
    UNITY_DEFINE_INSTANCED_PROP(float4, _GPUSkinning_FrameIndex_PixelSegmentation)
    UNITY_DEFINE_INSTANCED_PROP(float4, _GPUSkinning_FrameIndex_PixelSegmentation_Blend_CrossFade)
UNITY_INSTANCING_BUFFER_END(GPUSkinningProperties0)

inline float3x4 GPUSkinLoadBone(float framePixelBase, float boneIndex)
{
    float p = floor(framePixelBase) + boneIndex * 3.0;
    float texW = max(_GPUSkinning_TextureSize_NumPixelsPerFrame.x, 1.0);
    float texH = max(_GPUSkinning_TextureSize_NumPixelsPerFrame.y, 1.0);

    float row0 = floor(p / texW);
    float col0 = p - row0 * texW;
    float p1 = p + 1.0;
    float row1 = floor(p1 / texW);
    float col1 = p1 - row1 * texW;
    float p2 = p + 2.0;
    float row2 = floor(p2 / texW);
    float col2 = p2 - row2 * texW;

    float4 m0 = SAMPLE_TEXTURE2D_LOD(_GPUSkinning_TextureMatrix, sampler_GPUSkinning_TextureMatrix, float2((col0 + 0.5) / texW, (row0 + 0.5) / texH), 0);
    float4 m1 = SAMPLE_TEXTURE2D_LOD(_GPUSkinning_TextureMatrix, sampler_GPUSkinning_TextureMatrix, float2((col1 + 0.5) / texW, (row1 + 0.5) / texH), 0);
    float4 m2 = SAMPLE_TEXTURE2D_LOD(_GPUSkinning_TextureMatrix, sampler_GPUSkinning_TextureMatrix, float2((col2 + 0.5) / texW, (row2 + 0.5) / texH), 0);
    return float3x4(m0, m1, m2);
}

inline void GPUSkinTransform(float framePixelBase, float4 posOS, float3 normOS, float4 bw01, float4 bw23, out float3 outPos, out float3 outNorm)
{
    float3x4 b0 = GPUSkinLoadBone(framePixelBase, bw01.x);
    outPos  = mul(b0, posOS) * bw01.y;
    outNorm = mul((float3x3)b0, normOS) * bw01.y;

    if (bw01.w > 0.0001)
    {
        float3x4 b1 = GPUSkinLoadBone(framePixelBase, bw01.z);
        outPos  += mul(b1, posOS) * bw01.w;
        outNorm += mul((float3x3)b1, normOS) * bw01.w;
    }
    if (bw23.y > 0.0001)
    {
        float3x4 b2 = GPUSkinLoadBone(framePixelBase, bw23.x);
        outPos  += mul(b2, posOS) * bw23.y;
        outNorm += mul((float3x3)b2, normOS) * bw23.y;
    }
    if (bw23.w > 0.0001)
    {
        float3x4 b3 = GPUSkinLoadBone(framePixelBase, bw23.z);
        outPos  += mul(b3, posOS) * bw23.w;
        outNorm += mul((float3x3)b3, normOS) * bw23.w;
    }
}

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 uv         : TEXCOORD0;
    float4 color      : COLOR;
    float4 uv2        : TEXCOORD2;
    float4 uv3        : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv         : TEXCOORD0;
    float3 normalWS   : TEXCOORD1;
    half4  color      : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

Varyings SkinVert(Attributes v)
{
    Varyings o;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);

    float3 posOS = v.positionOS.xyz;
    float3 normOS = v.normalOS;

    if (_GPUSkinning_TextureSize_NumPixelsPerFrame.x > 0.5 && (v.uv2.y + v.uv2.w + v.uv3.y + v.uv3.w) > 0.01)
    {
        float4 frameSeg = UNITY_ACCESS_INSTANCED_PROP(GPUSkinningProperties0, _GPUSkinning_FrameIndex_PixelSegmentation);
        float base0 = frameSeg.x * _GPUSkinning_TextureSize_NumPixelsPerFrame.z + frameSeg.y;
        float3 p0, n0;
        GPUSkinTransform(base0, v.positionOS, v.normalOS, v.uv2, v.uv3, p0, n0);

        #if defined(ROOTOFF_BLENDON_CROSSFADEROOTOFF) || defined(ROOTOFF_BLENDON_CROSSFADEROOTON) || defined(ROOTON_BLENDON_CROSSFADEROOTOFF) || defined(ROOTON_BLENDON_CROSSFADEROOTON)
            float4 cfSeg = UNITY_ACCESS_INSTANCED_PROP(GPUSkinningProperties0, _GPUSkinning_FrameIndex_PixelSegmentation_Blend_CrossFade);
            if (cfSeg.z > 0.001 && cfSeg.z < 0.999)
            {
                float base1 = cfSeg.x * _GPUSkinning_TextureSize_NumPixelsPerFrame.z + cfSeg.y;
                float3 p1, n1;
                GPUSkinTransform(base1, v.positionOS, v.normalOS, v.uv2, v.uv3, p1, n1);
                p0 = lerp(p1, p0, cfSeg.z);
                n0 = lerp(n1, n0, cfSeg.z);
            }
        #endif

        posOS = p0;
        normOS = n0;
    }

    o.positionCS = TransformObjectToHClip(posOS);
    o.normalWS = TransformObjectToWorldNormal(normOS);
    o.uv = TRANSFORM_TEX(v.uv, _MainTex);
    o.color = half4(v.color);
    return o;
}

half4 SkinFrag(Varyings i) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i);
    half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * _Color;
    if (_Cutoff > 0.001)
        clip(tex.a - _Cutoff);

    float3 n = normalize(i.normalWS);
    float3 lightDir = normalize(_MainLightPosition.xyz);
    float ndl = saturate(dot(n, lightDir));
    half3 sh = max(half3(0.25, 0.25, 0.25), SampleSH(n));
    half3 col = tex.rgb * (sh + _MainLightColor.rgb * ndl * 0.75h);
    return half4(col, 1.0h);
}

#endif
