// Port of the game's Base/ModelObjectAlpha (D3D11 only in the PC client): the transparent/alpha-tested variant
// of Base/ModelObject. 58 stand-ins in the v1.0.64 Prontera log. Blend state from the client: alpha blend,
// ZWrite off, queue Transparent (the game uses alpha-test for foliage with ZWrite on in some materials, which
// the _Cutoff property preserves).
Shader "Base/ModelObjectAlpha"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _DetailMap ("Detail", 2D) = "black" {}
        _EmissionMap ("Emission", 2D) = "black" {}
        _Color ("Color", Color) = (1,1,1,1)
        _FogColor ("Fog Color", Color) = (0.7,0.8,0.9,1)
        _FogDensity ("Fog Density", Float) = 0.0005
        _DetailScale ("Detail Scale", Float) = 0.2
        _HeightFadePower ("Height Fade Power", Float) = 0
        _FresnelPower ("Fresnel Power", Float) = 3
        _FresnelScale ("Fresnel Scale", Float) = 0.1
        _EmissionPower ("Emission Power", Float) = 0
        _Cutoff ("Alpha Cutoff", Float) = 0.4
        _Cull ("Cull", Float) = 2
        _IndirectLightScale ("Indirect Light Scale", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull [_Cull]
            ZWrite On
            AlphaToMask On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile_fog
            #pragma vertex ModelObjectVert
            #pragma fragment frag
            #include "Assets/Shell/Resources/Ro3Shaders/Game/ModelObject.hlsl"
            half4 frag(Varyings i) : SV_Target { return ModelObjectFrag(i, true); }
            ENDHLSL
        }
    }
}
