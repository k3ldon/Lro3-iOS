Shader "UI/RoundedCorners/CornerRounder"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
        _OuterUV ("OuterUV", Vector) = (0,0,1,1)
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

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

            sampler2D _MainTex;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;
            float4 _OuterUV;

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                float2 uv1      : TEXCOORD1;
                float2 uv2      : TEXCOORD2;
                float2 uv3      : TEXCOORD3;
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPos : TEXCOORD1;
                float2 halfSize : TEXCOORD2;
                float4 radii    : TEXCOORD3;
            };

            v2f vert(appdata_t v)
            {
                v2f o;
                o.worldPos = v.vertex;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.color = v.color;
                o.halfSize = v.uv1;
                o.radii = float4(v.uv2.x, v.uv2.y, v.uv3.x, v.uv3.y);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half4 c = (tex2D(_MainTex, i.texcoord) + _TextureSampleAdd) * i.color;

                if (i.halfSize.x > 0.5 && i.halfSize.y > 0.5)
                {
                    float2 span = max(_OuterUV.zw - _OuterUV.xy, 1e-5);
                    float2 normUv = (i.texcoord - _OuterUV.xy) / span;
                    float2 p = (normUv - 0.5) * (2.0 * i.halfSize);
                    // radii: x=TL, y=TR, z=BR, w=BL
                    float2 topR = (p.x > 0.0) ? i.radii.yw : i.radii.xz;
                    float r = (p.y > 0.0) ? ((p.x > 0.0) ? i.radii.y : i.radii.x)
                                          : ((p.x > 0.0) ? i.radii.z : i.radii.w);
                    float2 q = abs(p) - i.halfSize + r;
                    float d = min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
                    float aa = max(fwidth(d), 0.75);
                    c.a *= saturate(0.5 - d / aa);
                }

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
