using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Ro3Ios.Hooks
{
    public static class Textures
    {
        private static Texture2D _clearTile;
        private static int _diagCount;
        private static int _lightmapLogCount;
        private static byte[] _lightmapPageSrc;
        private static byte[] _lightmapPageRgba;

        [DllImport("__Internal")]
        private static extern int ro3_transcode_texture(
            int srcFmt, byte[] src, uint srcLen, int width, int height, int mipCount,
            byte[] dst, uint dstCap, out int outUnityFmt, out int outMipCount);

        public static TextureFormat GetTerrainAtlasFormat(Texture2D[] mipmaps)
        {
            if (mipmaps != null && mipmaps.Length > 0 && mipmaps[0] != null)
            {
                var fmt = mipmaps[0].format;
                int id = (int)fmt;
                if (id != 10 && id != 12 && id != 25 && id != 28 && id != 29 && SystemInfo.SupportsTextureFormat(fmt))
                    return fmt;
            }
            return TextureFormat.RGBA32;
        }

        public static TextureFormat GetSafeLightmapFormat(TextureFormat fmt)
        {
            int id = (int)fmt;
            if (id != 10 && id != 12 && id != 25 && SystemInfo.SupportsTextureFormat(fmt))
                return fmt;
            TextureFormat target = (id == 10) ? TextureFormat.ETC2_RGB : TextureFormat.ETC2_RGBA8;
            if (_lightmapLogCount++ < 5)
                Debug.Log($"[Ro3Ios.Textures] Lightmap format {fmt} ({id}) unsupported on Metal -> {target}");
            return target;
        }

        public static unsafe bool TryCopyLightmapPageRgba32(
            byte[] pageBytes, int sourceOffset, NativeArray<byte> handle, int targetOffset,
            int rowByteLengthInTexture, int rowByteLengthInPage,
            TextureFormat srcFmt, int blockWidth, int blockHeight, int blockSizeBytes, int pageBlockCountY)
        {
            int fmtId = (int)srcFmt;
            if ((fmtId != 10 && fmtId != 12 && fmtId != 25) || SystemInfo.SupportsTextureFormat(srcFmt))
                return false;

            if (pageBytes == null || blockWidth <= 0 || blockHeight <= 0 || blockSizeBytes <= 0 || pageBlockCountY <= 0)
                return false;

            int pageBlocksX = rowByteLengthInPage / blockSizeBytes;
            if (pageBlocksX <= 0) return false;

            int pageW = pageBlocksX * blockWidth;
            int pageH = pageBlockCountY * blockHeight;
            uint srcLen = (uint)(pageBlocksX * pageBlockCountY * blockSizeBytes);
            if (sourceOffset < 0 || sourceOffset + (int)srcLen > pageBytes.Length) return false;

            byte[] srcSlice = pageBytes;
            if (sourceOffset != 0)
            {
                if (_lightmapPageSrc == null || _lightmapPageSrc.Length < (int)srcLen)
                    _lightmapPageSrc = new byte[srcLen];
                Buffer.BlockCopy(pageBytes, sourceOffset, _lightmapPageSrc, 0, (int)srcLen);
                srcSlice = _lightmapPageSrc;
            }

            // ETC2_RGB (45) = 8 B/block (same as DXT1), ETC2_RGBA8 (47) = 16 B/block (same as DXT5/BC7),
            // so targetOffset and rowByteLengthInTexture match block-for-block!
            int outBpb = (fmtId == 10) ? 8 : 16;
            uint outNeed = (uint)(pageBlocksX * pageBlockCountY * outBpb);
            if (_lightmapPageRgba == null || _lightmapPageRgba.Length < (int)outNeed)
                _lightmapPageRgba = new byte[outNeed];

            int encoded = ro3_transcode_texture(fmtId, srcSlice, srcLen, pageW, pageH, 1, _lightmapPageRgba, outNeed, out _, out _);
            if (encoded <= 0) return false;

            byte* dstBase = (byte*)handle.GetUnsafePtr();
            int dstLen = handle.Length;
            int srcRowBytes = pageBlocksX * outBpb;
            for (int r = 0; r < pageBlockCountY; r++)
            {
                int dstOff = targetOffset + r * rowByteLengthInTexture;
                if (dstOff < 0 || dstOff + srcRowBytes > dstLen) break;
                Marshal.Copy(_lightmapPageRgba, r * srcRowBytes, (IntPtr)(dstBase + dstOff), srcRowBytes);
            }
            return true;
        }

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
