Shader "Base/ModelObjectAlphaSkin4"
{
    Properties
    {
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        _Cull ("Cull", Float) = 2
        _GPUSkinning_TextureMatrix ("_GPUSkinning_TextureMatrix", 2D) = "white" {}
        _GPUSkinning_TextureSize_NumPixelsPerFrame ("_GPUSkinning_TextureSize_NumPixelsPerFrame", Vector) = (0,0,0,0)
        _GPUSkinning_FrameIndex_PixelSegmentation ("_GPUSkinning_FrameIndex_PixelSegmentation", Vector) = (0,0,0,0)
        _GPUSkinning_FrameIndex_PixelSegmentation_Blend_CrossFade ("_GPUSkinning_FrameIndex_PixelSegmentation_Blend_CrossFade", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="AlphaTest" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SkinVert
            #pragma fragment SkinFrag
            #pragma multi_compile_instancing
            #pragma multi_compile _ ROOTOFF_BLENDOFF ROOTOFF_BLENDON_CROSSFADEROOTOFF ROOTOFF_BLENDON_CROSSFADEROOTON ROOTON_BLENDOFF ROOTON_BLENDON_CROSSFADEROOTOFF ROOTON_BLENDON_CROSSFADEROOTON
            #include "Assets/Shell/Resources/Ro3Shaders/Game/ModelObjectSkin.hlsl"
            ENDHLSL
        }
    }
}
