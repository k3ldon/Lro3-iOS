Shader "Hidden/Ro3Ios/Invisible"
{
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            ColorMask 0
            ZWrite Off
            ZTest Never
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 vert (float4 v : POSITION) : SV_POSITION { return float4(2, 2, 2, 1); }
            fixed4 frag () : SV_Target { return 0; }
            ENDCG
        }
    }
}
