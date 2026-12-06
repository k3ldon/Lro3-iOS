#ifndef RO3_COMMON_INCLUDED
#define RO3_COMMON_INCLUDED

#include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"

inline half Ro3SafePow(half baseVal, half expVal)
{
    return pow(max(baseVal, 0.0001h), max(expVal, 0.0001h));
}

inline half4 Ro3SafePow4(half4 baseVal, half expVal)
{
    return pow(max(baseVal, half4(0.0001h, 0.0001h, 0.0001h, 0.0001h)), expVal);
}

inline float3 Ro3SafeNormalize(float3 v, float3 fallback)
{
    float lenSq = dot(v, v);
    return lenSq > 1e-6 ? v * rsqrt(lenSq) : fallback;
}

inline half Ro3Smooth01(half x)
{
    x = saturate(x);
    return x * x * (3.0h - 2.0h * x);
}

inline float2 Ro3GridTexelUV(float index, float texW, float texH)
{
    float row = floor(index / texW);
    float col = index - row * texW;
    return float2((col + 0.5) / texW, (row + 0.5) / texH);
}

#endif
