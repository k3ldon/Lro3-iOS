using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Ro3Ios.Hooks
{
    public static class Textures
    {
        private static Texture2D _clearTile;
        private static int _diagCount;

        public static bool CopyToAtlas(Texture src, RectInt dstRect, int width, int height, Texture2D dst)
        {
            if (src == null || dst == null) return false;

            try
            {
                if (src is Texture2D s2d && s2d.format == dst.format)
                {
                    Graphics.CopyTexture(src, 0, 0, 0, 0, width, height, dst, 0, 0, dstRect.x, dstRect.y);
                    return true;
                }

                int w = width > 0 ? width : src.width;
                int h = height > 0 ? height : src.height;
                var prevActive = RenderTexture.active;
                var rt = RenderTexture.GetTemporary(w, h, 0, dst.graphicsFormat);
                try
                {
                    RenderTexture.active = rt;
                    GL.Clear(false, true, new Color(0f, 0f, 0f, 0f));
                    Graphics.Blit(src, rt);
                    if (_diagCount < 5)
                    {
                        _diagCount++;
                        var px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                        RenderTexture.active = rt;
                        px.ReadPixels(new Rect(w / 2, h / 2, 1, 1), 0, 0);
                        px.Apply(false, false);
                        Color32 c = px.GetPixel(0, 0);
                        UnityEngine.Object.Destroy(px);
                        string fmt = (src is Texture2D t2) ? t2.format.ToString() : "?";
                        bool readable = (src is Texture2D t3) && t3.isReadable;
                        Debug.Log($"[Ro3Ios.Textures] CopyToAtlas #{_diagCount}: {src.name} {w}x{h} fmt={fmt} gf={src.graphicsFormat} readable={readable} -> dst={dst.graphicsFormat} rt={rt.graphicsFormat} centerRGBA=({c.r},{c.g},{c.b},{c.a})");
                    }
                    Graphics.CopyTexture(rt, 0, 0, 0, 0, w, h, dst, 0, 0, dstRect.x, dstRect.y);
                }
                finally
                {
                    RenderTexture.active = prevActive;
                    RenderTexture.ReleaseTemporary(rt);
                }
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError("[Ro3Ios.Textures] CopyToAtlas failed for " + src.name + ": " + ex.Message);
                return false;
            }
        }

        public static void ClearAtlas(Texture src, Texture dst)
        {
            if (dst == null) return;

            try
            {
                if (src != null && src.graphicsFormat == dst.graphicsFormat &&
                    src.width == src.height && src.width > 0 && dst.width % src.width == 0)
                {
                    int n = dst.width / src.width;
                    for (int i = 0; i < n; i++)
                        for (int j = 0; j < n; j++)
                            Graphics.CopyTexture(src, 0, 0, 0, 0, src.width, src.height, dst, 0, 0, i * src.width, j * src.height);
                    return;
                }

                if (dst is Texture2D dst2d)
                {
                    if (_clearTile == null || _clearTile.format != dst2d.format)
                    {
                        _clearTile = new Texture2D(64, 64, dst2d.format, false);
                        var zeros = new Color32[64 * 64];
                        _clearTile.SetPixels32(zeros);
                        _clearTile.Apply(false, true);
                    }

                    if (dst2d.width % 64 == 0 && dst2d.height % 64 == 0)
                    {
                        int nx = dst2d.width / 64;
                        int ny = dst2d.height / 64;
                        for (int i = 0; i < nx; i++)
                            for (int j = 0; j < ny; j++)
                                Graphics.CopyTexture(_clearTile, 0, 0, 0, 0, 64, 64, dst2d, 0, 0, i * 64, j * 64);
                        return;
                    }

                    var all = new Color32[dst2d.width * dst2d.height];
                    dst2d.SetPixels32(all);
                    dst2d.Apply(false, false);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Ro3Ios.Textures] ClearAtlas fallback failed: " + ex.Message);
            }
        }
    }
}
