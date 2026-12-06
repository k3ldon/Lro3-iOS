// Port of the game's HappyEngine/UberFx/IndicatorRectangle (D3D11 only in the PC client), from
// HappyEngine_UberFx_IndicatorRectangle_{vs,ps}.asm. Rectangular target indicator: the PS builds a signed
// distance field from the centered UV (|u|,|v| with 0.5 half-extents), computes a diamond/corner mask with the
// v4.z half-size scaling, and produces a hard border with soft inner/outer falloffs; colours come from two
// lerp pairs (cb1[0..1] and cb1[4..5]) that we expose as _IndicatorColor -> _InnerColor.
Shader "HappyEngine/UberFx/IndicatorRectangle"
{
    Properties
    {
        _IndicatorColor ("Indicator Color", Color) = (1,0.9,0.3,1)
        _InnerColor ("Inner Color", Color) = (0,0,0,0)
        _Size ("Size", Vector) = (1,1,0,0)
        _Radius ("Radius", Float) = 0.05
        _Thickness ("Thickness", Float) = 0.1
        _SoftEdge ("Soft Edge", Float) = 0.05
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+100" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Shell/Resources/Ro3Shaders/Game/Ro3Common.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _IndicatorColor;
                half4 _InnerColor;
                float4 _Size;
                float _Radius;
                float _Thickness;
                float _SoftEdge;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 texcoord0 : TEXCOORD0;
                float4 texcoord1 : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float2 centeredUV : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                o.positionWS = world;
                o.positionCS = TransformWorldToHClip(world);
                o.uv = v.texcoord0.xy;
                o.centeredUV = v.texcoord1.xy - 0.5;
                return o;
            }

            // Rectangle signed distance: distance to the half-size box border.
            float BoxSDF(float2 p, float2 halfSize)
            {
                float2 d = abs(p) - halfSize;
                return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 centered = i.centeredUV;
                float2 halfSize = clamp(_Size.xy, 0.01, 1.0) * 0.5;
                float d = BoxSDF(centered, halfSize);

                // Border band: |d| < thickness, soft on both sides.
                float soft = max(_SoftEdge, 0.001);
                float border = 1.0 - saturate((abs(d) - _Thickness * 0.5) / soft);
                border = saturate(border * border * (3.0 - 2.0 * border) * 1.2);

                // Corner rounding (PS "corner" mask, r3.x = |2*|u|| - v4.z).
                float corner = saturate(1.0 - saturate((abs(d) - _Radius) / max(_Radius, 0.001)));

                half4 col = _IndicatorColor;
                col.rgb = lerp(_InnerColor.rgb, _IndicatorColor.rgb, border);
                col.a = _IndicatorColor.a * border * lerp(1.0, corner, saturate(_Radius));
                return col;
            }
            ENDHLSL
        }
    }
}
