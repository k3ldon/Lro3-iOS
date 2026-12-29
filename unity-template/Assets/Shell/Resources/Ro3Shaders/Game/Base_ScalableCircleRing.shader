Shader "Base/ScalableCircleRing"
{
    Properties
    {
        _MainTex ("Main Tex", 2D) = "white" {}
        _MaxOutsideColor ("Max Outside Color", Color) = (1, 1, 1, 1)
        _MaxInsideColor ("Max Inside Color", Color) = (1, 1, 1, 1)
        _max ("Max", Range(0, 2)) = 0
        _maxWidth ("Max Width", Range(0, 2)) = 0
        _MinOutsideColor ("Min Outside Color", Color) = (1, 1, 1, 1)
        _MinInsideColor ("Min Inside Color", Color) = (1, 1, 1, 1)
        _minOffset ("Min Offset", Range(0, 1)) = 0
        _minWidth ("Min Width", Range(0, 1)) = 0
        _soft ("Soft", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }

        Pass
        {
            Name "UniversalForward"
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _MaxOutsideColor;
                half4 _MaxInsideColor;
                float _max;
                float _maxWidth;
                half4 _MinOutsideColor;
                half4 _MinInsideColor;
                float _minOffset;
                float _minWidth;
                float _soft;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                float dist = length(i.uv - 0.5) * 2.0;
                float soft = max(_soft, 0.01);

                float outerR = max(_max, 0.5);
                float outerInner = max(outerR - max(_maxWidth, 0.05), 0.0);
                half outerRing = smoothstep(outerInner - soft, outerInner, dist) * (1.0 - smoothstep(outerR, outerR + soft, dist));
                half4 maxCol = lerp(_MaxInsideColor, _MaxOutsideColor, saturate((dist - outerInner) / max(outerR - outerInner, 0.001)));

                float innerR = saturate(_minOffset + 0.35);
                float innerStart = max(innerR - max(_minWidth, 0.05), 0.0);
                half innerRing = smoothstep(innerStart - soft, innerStart, dist) * (1.0 - smoothstep(innerR, innerR + soft, dist));
                half4 minCol = lerp(_MinInsideColor, _MinOutsideColor, saturate((dist - innerStart) / max(innerR - innerStart, 0.001)));

                half4 col = maxCol * outerRing + minCol * innerRing;
                col *= tex * i.color;
                return col;
            }
            ENDHLSL
        }
    }
}
