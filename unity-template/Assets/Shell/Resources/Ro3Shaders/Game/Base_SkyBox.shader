Shader "Base/SkyBox"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.18, 0.42, 0.78, 1)
        _SkyColor ("Sky Color", Color) = (0.45, 0.70, 0.92, 1)
        _HorizonColor ("Horizon Color", Color) = (0.82, 0.90, 0.96, 1)
        _ZenithPos ("Zenith Pos", Float) = 0.6
        _HorizonPos ("Horizon Pos", Float) = 0.0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "SkyBox"
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex SkyVert
            #pragma fragment SkyFrag
            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _SkyColor;
                half4 _HorizonColor;
                float _ZenithPos;
                float _HorizonPos;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirOS : TEXCOORD0;
            };

            Varyings SkyVert(Attributes v)
            {
                Varyings o;
                float3 pos = v.positionOS.xyz * 70.0;
                o.positionCS = TransformObjectToHClip(pos);
                o.dirOS = normalize(v.positionOS.xyz);
                return o;
            }

            half4 SkyFrag(Varyings i) : SV_Target
            {
                float y = normalize(i.dirOS).y;
                float denom = max(0.0001, _ZenithPos - _HorizonPos);
                float t = saturate((y - _HorizonPos) / denom);
                t = t * t * (3.0 - 2.0 * t);
                half3 mid = lerp(_HorizonColor.rgb, _SkyColor.rgb, t);
                half3 top = lerp(_SkyColor.rgb, _ZenithColor.rgb, t);
                return half4(lerp(mid, top, t), 1.0h);
            }
            ENDHLSL
        }
    }
}
