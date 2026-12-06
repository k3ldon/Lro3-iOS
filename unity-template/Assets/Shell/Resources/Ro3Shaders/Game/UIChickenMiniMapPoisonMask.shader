// Port of the game's UI/UIChickenMiniMapPoisonMask (D3D11 only in the PC client), from
// UI_UIChickenMiniMapPoisonMask_{vs,ps}.asm. The VS is a plain MVP with a second output carrying the raw
// object-space position. The PS computes concentric soft rings around a center (cb0[9]) using three
// smoothstep-banded distances (outer/inner/center at cb0[6]/cb0[7]), then lerps two colour pairs (cb0[2]->
// cb0[5] then -> cb0[8] then -> cb0[10]) with the combined ring masks.
Shader "UI/UIChickenMiniMapPoisonMask"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Center ("Center", Vector) = (0.5,0.5,0,0)
        _Inner ("Inner", Vector) = (0.1,0.1,0.1,0.1)
        _Outer ("Outer", Vector) = (0.4,0.4,0.5,0.5)
        _InnerColor ("Inner Color", Color) = (1,0,0,0.3)
        _MidColor ("Mid Color", Color) = (1,0.5,0,0.5)
        _OuterColor ("Outer Color", Color) = (0,0,0,0)
        _Width ("Width", Float) = 0.02
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Shell/Resources/Ro3Shaders/Game/Ro3Common.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Center;
                float4 _Inner;
                float4 _Outer;
                half4 _InnerColor;
                half4 _MidColor;
                half4 _OuterColor;
                float _Width;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 d = i.uv - _Center.xy;
                float dist = length(d);
                float width = max(_Width, 0.001);

                // Three concentric soft bands (PS chains around cb0[6]/cb0[7]/cb0[9]).
                float bandOuter = saturate((dist - _Outer.x) / max(_Outer.z - _Outer.x, 0.001));
                bandOuter = saturate(bandOuter * bandOuter * (3.0 - 2.0 * bandOuter));

                float bandMid = saturate((dist - _Inner.w) / max(_Outer.y - _Inner.w, 0.001));
                bandMid = saturate(bandMid * bandMid * (3.0 - 2.0 * bandMid));

                float bandInner = saturate((dist - _Inner.x) / max(_Inner.w - _Inner.x, 0.001));
                bandInner = saturate(bandInner * bandInner * (3.0 - 2.0 * bandInner));

                // Hard edge at the mask boundary (PS saturate(x*200)).
                float edge = saturate((dist - _Center.z) * 200.0);
                edge = saturate(edge * edge * (3.0 - 2.0 * edge));

                // Progressive lerp chain: inner -> mid -> outer -> fade out.
                half4 col = _InnerColor;
                col = lerp(col, _MidColor, bandInner);
                col = lerp(col, _OuterColor, bandMid);
                col.a *= 1.0 - bandOuter;
                col.a *= saturate(1.0 - edge);
                return col;
            }
            ENDHLSL
        }
    }
}
