using UnityEngine;

namespace Ro3Ios.Shell
{
    public static class ShellProbe
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Log()
        {
            Debug.Log($"[Ro3Ios] probe: os='{SystemInfo.operatingSystem}' device='{SystemInfo.deviceModel}' "
                + $"gpu='{SystemInfo.graphicsDeviceName}' ({SystemInfo.graphicsDeviceType}) "
                + $"ver='{SystemInfo.graphicsDeviceVersion}' maxTex={SystemInfo.maxTextureSize} "
                + $"astc={SystemInfo.SupportsTextureFormat(TextureFormat.ASTC_6x6)} "
                + $"dxt1={SystemInfo.SupportsTextureFormat(TextureFormat.DXT1)} "
                + $"dxt5={SystemInfo.SupportsTextureFormat(TextureFormat.DXT5)} "
                + $"bc7={SystemInfo.SupportsTextureFormat(TextureFormat.BC7)} "
                + $"screen={Screen.width}x{Screen.height}");
        }
    }
}
