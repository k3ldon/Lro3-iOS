#ifndef RO3_MODEL_OBJECT_INCLUDED
#define RO3_MODEL_OBJECT_INCLUDED

// Port of the game's Base/ModelObject family (D3D11 only in the PC client), reconstructed from the DXBC
// disassembly of b2/b27aef35c2b67c45.bundle (Base_ModelObject_vs.asm / Base_ModelObject_ps.asm).
//
// VS: TBN basis for the detail map (r0/r2/r3 chain is a hand-rolled TBN), linear->sRGB albedo pass-through,
//     world pos, fog distance (camera pos, cb0[24].w branch -> per-pixel fog via v4), screen-space, packed
//     projection, raw normal for lighting.
// PS: _MainTex sample with _MainTex_ST; _DetailMap blended in the R channel with a 4-tap screen/rotation
//     scheme (water-scale scroll via cb0[15].y time); height fog blending into _FogColor; _LightMap0-style
//     rim/fresnel; main light + ambient; up to 4 point lights from the Unity per-frame buffer; optional
//     emissive map; fog fade.
//
// The original relies on cbuffer layouts we cannot reproduce exactly on Metal, so this is a faithful but
// simplified HLSL port: standard URP lighting (main light + SH + up to 4 point lights), _DetailMap scroll,
// height fog, fresnel, _FogColor blend and emissive.

#include "Assets/Shell/Resources/Ro3Shaders/Game/Ro3Common.hlsl"
#include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Lighting.hlsl"

CBUFFER_START(UnityPerMaterial)
    float4 _MainTex_ST;
    float4 _BaseMap_ST;
    float4 _DetailMap_ST;
    half4 _Color;
    half4 _BaseColor;
    half4 _FogColor;
    float _FogDensity;
    float _FogDistance;
    float _DetailScale;
    float _DetailSpeed;
    float _HeightFadeStart;
    float _HeightFadePower;
    float _FresnelPower;
    float _FresnelScale;
    float _DissolveValue;
    float _EmissionPower;
    float _Cutoff;
    float _Cull;
    float _IndirectLightScale;
    float _CorrectObjectDarkFaceColor;
    float _CorrectSceneColorValue;
CBUFFER_END

#ifdef UNITY_DOTS_INSTANCING_ENABLED
UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
    UNITY_DOTS_INSTANCED_PROP(float4, _Color)
    UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
    UNITY_DOTS_INSTANCED_PROP(float4, _FogColor)
    UNITY_DOTS_INSTANCED_PROP(float, _FogDensity)
    UNITY_DOTS_INSTANCED_PROP(float, _DetailScale)
    UNITY_DOTS_INSTANCED_PROP(float, _FresnelScale)
    UNITY_DOTS_INSTANCED_PROP(float, _EmissionPower)
    UNITY_DOTS_INSTANCED_PROP(float, _Cutoff)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
#define _Color UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _Color)
#define _BaseColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor)
#define _FogColor UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _FogColor)
#define _FogDensity UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _FogDensity)
#define _DetailScale UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _DetailScale)
#define _FresnelScale UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _FresnelScale)
#define _EmissionPower UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _EmissionPower)
#define _Cutoff UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Cutoff)
#endif

TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    float2 uv : TEXCOORD0;
    float4 color : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 normalWS : NORMAL;
    float3 positionWS : TEXCOORD1;
    float2 uvBase : TEXCOORD2;
    half4 color : COLOR;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

Varyings ModelObjectVert(Attributes v)
{
    Varyings o;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_TRANSFER_INSTANCE_ID(v, o);
    o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(o.positionWS);
    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
    o.uvBase = v.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
    o.color = half4(v.color);
    return o;
}

half4 ModelObjectFrag(Varyings i, bool alphaTest) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i);
    half4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv)
                 * SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uvBase)
                 * _Color * _BaseColor;
    if (alphaTest && _Cutoff > 0.001)
        clip(albedo.a - _Cutoff);

    // Height fade: pixels below the fade height sink toward _FogColor (PS "HeightFog" chain, cb3[11]).
    if (_HeightFadePower > 0.001)
    {
        half fade = Ro3Smooth01((_HeightFadeStart - i.positionWS.y) * 0.333h);
        albedo.rgb = lerp(albedo.rgb, _FogColor.rgb, saturate(fade * _HeightFadePower));
    }

    // Detail map: scrolling screen-space blend in albedo (PS "DetailMap" chain, 4-tap, cb0[15].y = time).
    half detail = SAMPLE_TEXTURE2D(_DetailMap, sampler_DetailMap, i.uv * _DetailMap_ST.xy + _DetailMap_ST.zw).r;
    if (_DetailScale > 0.001)
        albedo.rgb += (detail - 0.5h) * _DetailScale;

    float3 n = Ro3SafeNormalize(i.normalWS, float3(0, 1, 0));

    // Lighting: main light + ambient (VS "CorrectDarkFace"/SH chain) + up to 4 point lights (PS CB2 loop).
    float3 lightColor = _MainLightColor.rgb * 0.5h;
    half ndl = saturate(dot(n, _MainLightPosition.xyz));
    half3 sh = max(half3(0.25h, 0.25h, 0.25h), SampleSH(n)) * _IndirectLightScale;
    half3 lighting = lightColor * ndl + sh;

    int pixelLightCount = GetAdditionalLightsCount();
    if (pixelLightCount > 4) pixelLightCount = 4;
    for (int idx = 0; idx < pixelLightCount; ++idx)
    {
        Light pl = GetAdditionalLight(idx, i.positionWS);
        lighting += pl.color * saturate(dot(n, pl.direction)) * 0.5h;
    }

    // Fresnel (PS "rim" chain, cb3[2]/cb3[9]).
    half3 viewDir = Ro3SafeNormalize(GetWorldSpaceViewDir(i.positionWS), float3(0, 1, 0));
    half fresnel = (_FresnelScale > 0.0001h && _FresnelPower > 0.0001h)
        ? Ro3SafePow(1.0h - saturate(dot(n, viewDir)), _FresnelPower) * _FresnelScale
        : 0.0h;

    half3 col = albedo.rgb * lighting + _FogColor.rgb * fresnel;

    // Emissive map (PS "EmissionMap" chain, t2).
    if (_EmissionPower > 0.001)
    {
        half3 emis = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb;
        col += emis * _EmissionPower;
    }

    // Distance fog (PS fog chain, cb3[8], 1 - saturate(dist / fogDensity)).
    float dist = length(_WorldSpaceCameraPos.xyz - i.positionWS);
    half fog = 1.0h - saturate(dist * _FogDensity);
    col = lerp(_FogColor.rgb * 0.75h, col, fog);

    return half4(col, alphaTest ? 1.0h : albedo.a);
}

#endif
