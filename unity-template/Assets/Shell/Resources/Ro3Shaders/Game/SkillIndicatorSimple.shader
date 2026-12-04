// Port of the game's UI/InGame/SkillIndicatorSimple (D3D11 only in the PC client), from
// UI_InGame_SkillIndicatorSimple_{vs,ps}.asm. Ground skill indicator: the VS projects the quad with a
// projector matrix (cb1/cb2 chain) and passes screen UV + view-space data; the PS discards outside the
// progress wedge (1-y < 2*progress), does an elliptical radial distance, multiplies three smoothstep bands
// (edge fade cb1[2], progress cb1[1], gradient cb1[3]), samples t0 and tints with cb1[0], then adds the
// _HighLight gradient (cb1[5]) scaled by the band value.
Shader "UI/InGame/SkillIndicatorSimple"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _TintColor ("Tint", Color) = (1,1,1,1)
        _HighLight ("HighLight Color", Color) = (1,1,1,0)
        _Progress ("Progress", Range(0,1)) = 1
        _Round ("Round", Range(0,1)) = 1
        _EdgeFade ("Edge Fade", Range(0,1)) = 0.1
        _Gradient ("Gradient", Range(0,1)) = 1
        _FogColor ("Fog Color", Color) = (0.5,0.6,0.7,0)
        _FogDensity ("Fog Density", Range(0,1)) = 0
        _ProjectorSize ("Projector Size", Vector) = (1,1,0,0)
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
            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _TintColor;
                half4 _HighLight;
                float _Progress;
                float _Round;
                float _EdgeFade;
                float _Gradient;
                half4 _FogColor;
                float _FogDensity;
                float4 _ProjectorSize;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 centeredUV : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.centeredUV = v.uv - 0.5;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Discard outside the progress wedge (PS: 1-y < 2*progress discards).
                if ((1.0 - i.uv.y) > 2.0 * _Progress)
                    discard;

                // Elliptical radial distance from center (PS dp2/sqrt on centered UV).
                float2 centered = i.centeredUV * 2.0;
                float radial = 1.0 - length(centered) * 0.5;

                // Edge fade band.
                float edge = smoothstep(0.0, max(_EdgeFade, 0.001), radial);

                // Gradient band (PS r0.y chain).
                float grad = saturate((radial - _Round * _Gradient) / max(_Gradient, 0.001));
                grad = saturate(grad * grad * (3.0 - 2.0 * grad));

                // Progress fade (PS r0.z chain).
                float prog = saturate((radial - _Progress * 0.5) / max(_Progress, 0.001));
                prog = saturate(prog * 0.5);
                prog = saturate(prog * prog * (3.0 - 2.0 * prog) * 2.0);

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * _TintColor;
                tex.a *= prog;

                half4 col = tex;
                col.rgb += _HighLight.rgb * grad * _HighLight.a;
                col.rgb += _FogColor.rgb * _FogDensity;
                col.a *= edge;
                return col;
            }
            ENDHLSL
        }
    }
}
