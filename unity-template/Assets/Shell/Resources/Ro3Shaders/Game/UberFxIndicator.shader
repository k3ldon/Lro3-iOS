// Port of the game's HappyEngine/UberFx/Indicator (D3D11 only in the PC client), from HappyEngine_UberFx_Indicator_{vs,ps}.asm.
// VS: object-to-world, clip, screen-space UV, view vectors for the radial/perspective fade. The PS is the ground
// target-circle indicator: computes the pixel's polar angle around the indicator center (v4.zw = centered UV),
// keeps only the angular sector and radial band, blends _IndicatorColor at the band edges with smoothsteps,
// optionally rotates the sector (cb1[5] = _FillOrigin/_FillAngle/_Radius style) and applies a texture in the
// sector; the final output is pow(color, 1.3).
Shader "HappyEngine/UberFx/Indicator"
{
    Properties
    {
        _MainTex ("Indicator Texture", 2D) = "white" {}
        _IndicatorColor ("Indicator Color", Color) = (1,0.9,0.3,1)
        _InnerColor ("Inner Color", Color) = (1,1,1,0)
        _OuterColor ("Outer Color", Color) = (1,1,1,0)
        _FillOriginAngle ("Fill Origin Angle", Float) = 0
        _FillAngle ("Fill Angle", Float) = 360
        _InnerRadius ("Inner Radius", Float) = 0.6
        _OuterRadius ("Outer Radius", Float) = 1.0
        _Fill ("Fill", Range(0,1)) = 1
        _RotatorAngle ("Rotator Angle", Float) = 0
        _TextureScale ("Texture Scale", Float) = 1
        _WorldPosScale ("World Pos Scale", Float) = 1
        _Radius ("Radius", Float) = 1
        _SoftEdge ("Soft Edge", Float) = 0.05
        _Opacity ("Opacity", Float) = 1
        _MainTex_ST ("MainTex ST", Vector) = (1,1,0,0)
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
                float4 _MainTex_ST;
                half4 _IndicatorColor;
                half4 _InnerColor;
                half4 _OuterColor;
                float _FillOriginAngle;
                float _FillAngle;
                float _InnerRadius;
                float _OuterRadius;
                float _Fill;
                float _RotatorAngle;
                float _TextureScale;
                float _WorldPosScale;
                float _Radius;
                float _SoftEdge;
                float _Opacity;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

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
                float4 raw : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                o.positionWS = world;
                o.positionCS = TransformWorldToHClip(world);
                o.uv = v.texcoord0.xy * _MainTex_ST.xy + _MainTex_ST.zw;
                o.centeredUV = v.texcoord1.xy - 0.5;
                o.raw = v.texcoord1;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 centered = i.centeredUV;
                float dist = length(centered);

                // Polar angle in [0,360) mapped to [0,1), origin at +Y (atan2 chain in the PS).
                float angle = atan2(centered.x, centered.y) * 57.29578 - _FillOriginAngle + 180.0;
                angle = frac(abs(angle) / 360.0) * 360.0 - 180.0;

                // Angular sector mask with soft edges.
                float halfFill = 0.5 * _FillAngle;
                float angular = smoothstep(-halfFill, -halfFill + max(_SoftEdge * 360.0, 1.0), angle)
                              * (1.0 - smoothstep(halfFill - max(_SoftEdge * 360.0, 1.0), halfFill, angle));

                // Radial band between inner and outer radius with soft edges.
                float soft = max(_SoftEdge, 0.001);
                float radial = smoothstep(_InnerRadius - soft, _InnerRadius + soft, dist)
                             * (1.0 - smoothstep(_OuterRadius - soft, _OuterRadius + soft, dist));

                half4 color = _IndicatorColor * _IndicatorColor.a;
                color.rgb += _InnerColor.rgb * _InnerColor.a * (1.0 - saturate((dist - _InnerRadius * 0.5) / max(_InnerRadius, 0.001)));

                // Fill: fraction of the sector from the origin.
                float fillMask = 1.0 - saturate((abs(angle) - halfFill * _Fill) / max(halfFill, 0.001));

                // Optional rotating texture in the sector (PS "Rotator" branch, cb1[13]).
                half3 texCol = 0;
                float texMask = 0;
                if (_TextureScale > 0.01 && _Fill > 0.5)
                {
                    float ca = cos(_RotatorAngle * 0.017453);
                    float2 rotated = float2(centered.y * ca - centered.x, centered.x * ca + centered.y);
                    float2 uvT = rotated / max(_Radius * _TextureScale, 0.001);
                    uvT = saturate(uvT * 0.5 + 0.5);
                    half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvT);
                    texCol = t.rgb * t.a;
                    texMask = t.a;
                }

                half alpha = max(radial * angular, radial * fillMask) * _Opacity;
                half3 rgb = color.rgb + texCol * texMask;

                half4 o = half4(rgb, alpha);
                half4 safeO = max(o, half4(0.0h, 0.0h, 0.0h, 0.0h));
                o = Ro3SafePow4(safeO, 1.3h) * step(half4(0.0001h, 0.0001h, 0.0001h, 0.0001h), safeO); // PS final pow(color, 1.3)
                o.a = saturate(o.a);
                return o;
            }
            ENDHLSL
        }
    }
}
