Shader "UI/UIFillSoft"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Progress ("Progress", Range(0, 1)) = 0.5
        _StartAngle ("Start Angle", Range(0, 360)) = 90
        _Clockwise ("Clockwise", Float) = 1
        _SoftEdge ("Soft Edge", Range(0, 0.5)) = 0.05
        _StartSoft ("Start Soft", Float) = 1
        _EndSoft ("End Soft", Float) = 1
        _ProgressMode ("Progress Mode", Float) = 0
        _LinearDirection ("Linear Direction", Float) = 0
        _UseGradient ("Use Gradient", Float) = 0
        _GradientTex ("Gradient Texture", 2D) = "white" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            sampler2D _MainTex, _GradientTex;
            fixed4 _Color, _TextureSampleAdd;
            float4 _ClipRect, _MainTex_ST;
            float _Progress, _StartAngle, _Clockwise, _SoftEdge, _StartSoft, _EndSoft;
            float _ProgressMode, _LinearDirection, _UseGradient;

            struct appdata_t { float4 vertex : POSITION; float4 color : COLOR; float2 texcoord : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float4 worldPos : TEXCOORD1; };

            v2f vert(appdata_t v)
            {
                v2f o;
                o.worldPos = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half4 c = (tex2D(_MainTex, i.uv) + _TextureSampleAdd) * i.color;
                float t = 0.0;
                if (_ProgressMode < 0.5)
                {
                    float2 d = i.uv - 0.5;
                    float ang = degrees(atan2(d.y, d.x));
                    float rel = (_Clockwise > 0.5) ? (_StartAngle - ang) : (ang - _StartAngle);
                    t = frac(rel / 360.0);
                }
                else
                {
                    t = (_LinearDirection < 0.5) ? i.uv.x
                      : (_LinearDirection < 1.5) ? (1.0 - i.uv.x)
                      : (_LinearDirection < 2.5) ? i.uv.y
                      : (1.0 - i.uv.y);
                }

                float soft = max(_SoftEdge, 1e-4);
                float mask = (_Progress <= 0.0001) ? 0.0 : (_Progress >= 0.9999) ? 1.0 : 1.0;
                if (_Progress > 0.0001 && _Progress < 0.9999)
                {
                    float endMask = (_EndSoft > 0.5) ? (1.0 - smoothstep(_Progress - soft, _Progress, t)) : step(t, _Progress);
                    float startMask = (_StartSoft > 0.5) ? smoothstep(0.0, soft, t) : 1.0;
                    mask = endMask * startMask;
                }
                if (_UseGradient > 0.5)
                {
                    c.rgb *= tex2D(_GradientTex, float2(saturate(t), 0.5)).rgb;
                }
                c.a *= mask;

                #ifdef UNITY_UI_CLIP_RECT
                c.a *= UnityGet2DClipping(i.worldPos.xy, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(c.a - 0.001);
                #endif
                return c;
            }
            ENDCG
        }
    }
}
