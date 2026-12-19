// Port of the game's Base/CloudSea (D3D11 only in the PC client). The PC shader is the cloud-sea plane
// the world floats on: two scrolling cloud layers driven by _CloudTexUVTillingOffset/_CloudTexSpeedDarkness
// (globals fed by RD_RenderEffectController), height fade and distance fog. Optional per-position holes
// (_HolePositionIntensity/_HoleAlpha/_HoleCount/_isHole globals from RD_CloudSeaHoleController).
Shader "Base/CloudSea"
{
    Properties
    {
        _MainTex ("Cloud Tex", 2D) = "white" {}
        _CloudTex ("Cloud Detail", 2D) = "black" {}
        _CloudShadowTex ("Cloud Shadow", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _FogColor ("Fog Color", Color) = (0.7,0.8,0.9,1)
        _FogDensity ("Fog Density", Float) = 0
        _FogDistance ("Fog Distance", Float) = 500
        _HeightFadeStart ("Height Fade Start", Float) = 0
        _HeightFadePower ("Height Fade Power", Float) = 0
        _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile_fog
            #pragma vertex vert
            #pragma fragment frag
            #include "Assets/Shell/Resources/Ro3Shaders/Game/Ro3Common.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _FogColor;
                float _FogDensity;
                float _FogDistance;
                float _HeightFadeStart;
                float _HeightFadePower;
                float _Cull;
            CBUFFER_END

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_CloudTex); SAMPLER(sampler_CloudTex);
            TEXTURE2D(_CloudShadowTex); SAMPLER(sampler_CloudShadowTex);

            // Globals fed by the game's render effect controllers.
            float4 _CloudTexUVTillingOffset;
            float4 _CloudTexSpeedDarkness;
            float _isHole;
            int _HoleCount;
            float4 _HolePositionIntensity[8];
            float _HoleAlpha[8];

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float2 tiling = max(_CloudTexUVTillingOffset.xy, float2(0.001, 0.001));
                float2 offset = _CloudTexUVTillingOffset.zw;
                float2 speed = _CloudTexSpeedDarkness.xy;

                // Two scrolling cloud layers, world-space so the sea stays stable as the camera moves.
                float2 baseUV = i.positionWS.xz * tiling + offset;
                half4 layer1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, baseUV + t * speed);
                half4 layer2 = SAMPLE_TEXTURE2D(_CloudTex, sampler_CloudTex, baseUV * 1.7 - t * speed.yx);
                half4 cloud = layer1 * _Color + layer2 * _CloudTexSpeedDarkness.z;

                // Optional holes (islands seen through the sea) from RD_CloudSeaHoleController.
                if (_isHole > 0.5)
                {
                    for (int h = 0; h < 8; ++h)
                    {
                        if (h >= _HoleCount) break;
                        float4 hp = _HolePositionIntensity[h];
                        float d = distance(i.positionWS, hp.xyz);
                        float hole = Ro3Smooth01(saturate((d / max(hp.w, 0.001) - (1 - _HoleAlpha[h])) / max(_HoleAlpha[h], 0.001)));
                        cloud.a = lerp(cloud.a, 0, hole);
                    }
                    if (cloud.a < 0.01) discard;
                }

                // Height fade like ModelObject: pixels below the fade height sink toward _FogColor.
                if (_HeightFadePower > 0.001)
                {
                    half fade = Ro3Smooth01((_HeightFadeStart - i.positionWS.y) * 0.333h);
                    cloud.rgb = lerp(cloud.rgb, _FogColor.rgb, saturate(fade * _HeightFadePower));
                }

                // Distance fog like ModelObject.
                float dist = length(_WorldSpaceCameraPos.xyz - i.positionWS);
                half fog = 1.0h - saturate(dist * _FogDensity);
                cloud.rgb = lerp(_FogColor.rgb * 0.75h, cloud.rgb, fog);

                return half4(cloud.rgb, 1);
            }
            ENDHLSL
        }
    }
}
