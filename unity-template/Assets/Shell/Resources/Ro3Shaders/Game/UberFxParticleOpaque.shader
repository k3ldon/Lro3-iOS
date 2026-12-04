// Port of the game's HappyEngine/UberFx/ParticleOpaque (D3D11 only in the PC client), from
// HappyEngine_UberFx_ParticleOpaque_{vs,ps}.asm. Opaque particle pass: the PS builds polar UVs around the
// sprite center (cb2[9]), scrolls with time (cb0[15].y), applies a channel selector (icb dp4 = grayscale of a
// chosen channel), tints with cb2[5] and the vertex colour, then samples an environment ramp (t1) with a
// normal-based lerp between two ambient colours (cb2[38]/cb2[39]) and adds a saturation control plus a
// screen-space dither discard.
Shader "HappyEngine/UberFx/ParticleOpaque"
{
    Properties
    {
        _MainTex ("Particle Texture", 2D) = "white" {}
        _EnvRamp ("Environment Ramp", 2D) = "white" {}
        _TintColor ("Tint Color", Color) = (1,1,1,1)
        _AmbientA ("Ambient A", Color) = (0.5,0.5,0.5,1)
        _AmbientB ("Ambient B", Color) = (1,1,1,1)
        _Saturation ("Saturation", Range(0,2)) = 1
        _Exposure ("Exposure", Float) = 1
        _Channel ("Channel (0=R,1=G,2=B,3=A)", Float) = 0
        _ScrollSpeed ("Scroll Speed", Vector) = (0,0,0,0)
        _PolarScale ("Polar Scale", Vector) = (1,1,0,0)
        _PolarCenter ("Polar Center", Vector) = (0,0,0,0)
        _RotationAngle ("Rotation Angle", Float) = 0
        _DitherThreshold ("Dither Threshold", Float) = 0.5
        _DitherScale ("Dither Scale", Float) = 1
        _DistFade ("Distance Fade", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Ro3Shaders/Lib/universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _TintColor;
                half4 _AmbientA;
                half4 _AmbientB;
                float _Saturation;
                float _Exposure;
                float _Channel;
                float4 _ScrollSpeed;
                float4 _PolarScale;
                float4 _PolarCenter;
                float _RotationAngle;
                float _DitherThreshold;
                float _DitherScale;
                float _DistFade;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_EnvRamp); SAMPLER(sampler_EnvRamp);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                float3 normalWS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 color : COLOR;
                float3 normalWS : NORMAL;
                float4 screenUV : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                o.color = v.color.rgb;
                o.normalWS = TransformObjectToWorldNormal(v.normalWS);
                o.screenUV = ComputeScreenPos(o.positionCS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Polar UVs around the sprite center (PS atan2 chain, cb2[9]).
                float2 centered = i.uv - 0.5 - _PolarCenter.xy;
                float angle = atan2(centered.y, centered.x) * 0.159236 + 0.5;
                float radius = length(centered) * 2.0;
                float2 uvP = float2(radius * _PolarScale.x, angle * _PolarScale.y) + _PolarCenter.zw;

                // Time scroll (cb0[15].y * 0.016667, frac * 60).
                float t = frac(_Time.y * 0.016667) * 60.0;
                float2 uvFinal = uvP + _ScrollSpeed.xy * t;

                // Optional rotation (PS sincos branch, cb2[11]).
                if (_RotationAngle != 0.0)
                {
                    float c = cos(_RotationAngle * 6.283184);
                    float s = sin(_RotationAngle * 6.283184);
                    float2 rc = uvFinal - 0.5;
                    uvFinal = float2(dot(rc, float2(c, s)), dot(rc, float2(-s, c))) + 0.5;
                }
                uvFinal = saturate(uvFinal);

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvFinal);

                // Channel select (PS icb dp4 with cb2[10].z - 1 selector).
                half sel;
                if (_Channel < 0.5) sel = tex.r;
                else if (_Channel < 1.5) sel = tex.g;
                else if (_Channel < 2.5) sel = tex.b;
                else sel = tex.a;
                half mask = lerp(sel.xxx, tex.rgb, saturate(step(2.0, _Channel) * 0.0));

                half3 albedo = mask * _TintColor.rgb * i.color;

                // Environment ramp sampled with the normal's Y (PS t1 sample at (ndl*0.5+0.5, 0.5)).
                float ndl = dot(normalize(i.normalWS), float3(0.2126, 0.7152, 0.0722));
                // Note: the PS uses cb2[40] as the light direction; approximate with world up.
                ndl = dot(normalize(i.normalWS), float3(0, 1, 0));
                half ramp = SAMPLE_TEXTURE2D(_EnvRamp, sampler_EnvRamp, float2(ndl * 0.5 + 0.5, 0.5)).r;
                half3 ambient = lerp(_AmbientB.rgb, _AmbientA.rgb, ramp);

                half3 col = albedo * ambient;

                // Saturation (PS dp3 luminance chain, cb1[8].y).
                half lum = dot(col, half3(0.2125, 0.7154, 0.0721));
                col = lerp(col, lerp(lum.xxx, col, _Saturation), _Saturation);

                col *= _Exposure;

                // Screen-space dither discard (PS v5.xy * dp3 + frc chain, cb2[6]).
                float2 screenUV = i.screenUV.xy / max(i.screenUV.w, 0.0001);
                float dither = frac(dot(float3(screenUV, 0.5), float3(0.40625, 0.15625, 0.46875)));
                dither = frac(dither + _DitherScale * (dither - 0.5) + 0.5);
                if (_DitherThreshold - dither < 0.0) discard;

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
