using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Ro3Ios.Hooks;

public static class Bundles
{
    private const int TargetPlatformIos = 9;
    private static readonly HashSet<string> Untouched = new HashSet<string>();
    private static readonly Dictionary<string, object> FileLocks = new Dictionary<string, object>();
    private static readonly byte[] VersionBytes = Encoding.ASCII.GetBytes("2022.3.62f3\0");
    private static string _cacheDir;

    public static AssetBundle LoadFromFile(string path) => LoadFromFile(path, 0u, 0ul);
    public static AssetBundle LoadFromFile(string path, uint crc) => LoadFromFile(path, crc, 0ul);

    public static AssetBundle LoadFromFile(string path, uint crc, ulong offset)
    {
        var cached = Retargeted(path, offset);
        return cached != null ? AssetBundle.LoadFromFile(cached) : AssetBundle.LoadFromFile(path, crc, offset);
    }

    public static AssetBundleCreateRequest LoadFromFileAsync(string path) => LoadFromFileAsync(path, 0u, 0ul);
    public static AssetBundleCreateRequest LoadFromFileAsync(string path, uint crc) => LoadFromFileAsync(path, crc, 0ul);

    public static AssetBundleCreateRequest LoadFromFileAsync(string path, uint crc, ulong offset)
    {
        var cached = Retargeted(path, offset);
        return cached != null ? AssetBundle.LoadFromFileAsync(cached) : AssetBundle.LoadFromFileAsync(path, crc, offset);
    }

    private static string CacheDir()
    {
        if (_cacheDir != null) return _cacheDir;
        string dir = Path.Combine(Application.temporaryCachePath, "bundle-cache-v3");
        Directory.CreateDirectory(dir);

        foreach (var legacy in new[] { "bundle-cache", "bundle-cache-v2" })
        {
            try
            {
                string oldDir = Path.Combine(Application.temporaryCachePath, legacy);
                if (Directory.Exists(oldDir))
                {
                    Directory.Delete(oldDir, true);
                    Debug.Log($"[Ro3Ios.Bundles] Purged legacy {legacy} directory");
                }
            }
            catch { }
        }

        _cacheDir = dir;
        return _cacheDir;
    }

    private static ulong Fnv1a64(string text)
    {
        ulong hash = 14695981039346656037ul;
        for (int i = 0; i < text.Length; i++)
        {
            hash ^= char.ToLowerInvariant(text[i]);
            hash *= 1099511628211ul;
        }
        return hash;
    }

    private static object GetLock(string targetPath)
    {
        lock (FileLocks)
        {
            if (!FileLocks.TryGetValue(targetPath, out var obj))
            {
                obj = new object();
                FileLocks[targetPath] = obj;
            }
            return obj;
        }
    }

    private static string Retargeted(string path, ulong offset)
    {
        if (string.IsNullOrEmpty(path)) return null;

        string key = $"{path}:{offset}";
        lock (Untouched)
        {
            if (Untouched.Contains(key)) return null;
        }

        string stem = Path.GetFileNameWithoutExtension(path);
        string hashName = $"{stem}_{Fnv1a64(path):x8}_{offset:x}.bundle";
        string targetPath = Path.Combine(CacheDir(), hashName);
        if (File.Exists(targetPath)) return targetPath;

        lock (GetLock(targetPath))
        {
            if (File.Exists(targetPath)) return targetPath;

            try
            {
                if (!RetargetBundleToFile(path, offset, targetPath))
                {
                    lock (Untouched) { Untouched.Add(key); }
                    return null;
                }
                return targetPath;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Ro3Ios.Bundles] Failed to retarget {path} at 0x{offset:X}: {e.Message}");
                lock (Untouched) { Untouched.Add(key); }
                return null;
            }
        }
    }

    public static bool RetargetBundleToFile(string srcPath, ulong offset, string dstPath)
    {
        if (!File.Exists(srcPath)) return false;

        using var fs = new FileStream(srcPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        long fileLen = fs.Length;
        if (fileLen < 32) return false;

        byte[] magic = new byte[4];
        if (ReadExact(fs, magic, 0, 4) != 4) return false;
        bool isRo3v = magic[0] == 'R' && magic[1] == 'O' && magic[2] == '3' && magic[3] == 'V';

        // Critical: ONLY skip 24-byte RO3V header when offset == 0.
        // For packed VFS containers, VFSLoader passes the exact sub-bundle byte offset (> 0).
        long actualOffset = offset > 0 ? (long)offset : (isRo3v ? 24L : 0L);
        if (actualOffset < 0 || actualOffset + 32 > fileLen) return false;

        fs.Position = actualOffset;
        byte[] head = new byte[(int)Math.Min(256, fileLen - actualOffset)];
        int headRead = ReadExact(fs, head, 0, head.Length);
        if (headRead < 32) return false;

        int p = 0;
        string signature = ReadNullTerminatedAscii(head, p, headRead, out p);
        if (signature != "UnityFS") return false;
        if (p + 4 > headRead) return false;

        uint bundleVer = ReadU32BE(head, p); p += 4;
        string unityVer = ReadNullTerminatedAscii(head, p, headRead, out p);
        string unityRev = ReadNullTerminatedAscii(head, p, headRead, out p);
        if (p + 20 > headRead) return false;

        long totalSize = (long)ReadU64BE(head, p); p += 8;
        uint cMeta = ReadU32BE(head, p); p += 4;
        uint uMeta = ReadU32BE(head, p); p += 4;
        uint flags = ReadU32BE(head, p); p += 4;

        if (totalSize <= 32 || actualOffset + totalSize > fileLen) return false;

            // UnityFS v7+ always 16-byte aligns header end even without flag 0x200 (e.g. flags=0xc2).
            if (bundleVer >= 7 || (flags & 0x200u) != 0)
            {
                p = (p + 15) & ~15;
            }

        uint comp = flags & 0x3Fu;
        bool atEnd = (flags & 0x80u) != 0;

        long metaFileOffset;
        long blocksDataFileOffset;
        if (atEnd)
        {
            metaFileOffset = actualOffset + totalSize - cMeta;
            blocksDataFileOffset = actualOffset + p;
        }
        else
        {
            metaFileOffset = actualOffset + p;
            long afterMeta = p + (long)cMeta;
            if ((flags & 0x200u) != 0)
            {
                afterMeta = (afterMeta + 15) & ~15L;
            }
            blocksDataFileOffset = actualOffset + afterMeta;
        }

        // Read & decompress BlocksInfo
        byte[] metaComp = new byte[cMeta];
        fs.Position = metaFileOffset;
        if (ReadExact(fs, metaComp, 0, (int)cMeta) != (int)cMeta) return false;

        byte[] meta;
        if (comp == 2 || comp == 3)
        {
            meta = new byte[uMeta];
            int decLen = Lz4Decompress(metaComp, 0, (int)cMeta, meta, 0, (int)uMeta);
            if (decLen != (int)uMeta) return false;
        }
        else if (comp == 0)
        {
            meta = metaComp;
        }
        else
        {
            // Fallback for non-LZ4 (rare): shouldn't occur in RO3 VFS
            return false;
        }

        // Parse BlocksInfo
        if (meta.Length < 24) return false;
        byte[] guid = new byte[16];
        Buffer.BlockCopy(meta, 0, guid, 0, 16);

        uint blockCount = ReadU32BE(meta, 16);
        int mp = 20;
        var blocks = new (uint uSz, uint cSz, ushort bFlags)[blockCount];
        long totalUncompressed = 0;
        for (int i = 0; i < (int)blockCount; i++)
        {
            uint uSz = ReadU32BE(meta, mp);
            uint cSz = ReadU32BE(meta, mp + 4);
            ushort bFlags = ReadU16BE(meta, mp + 8);
            mp += 10;
            blocks[i] = (uSz, cSz, bFlags);
            totalUncompressed += uSz;
        }

        uint nodeCount = ReadU32BE(meta, mp); mp += 4;
        var nodes = new (long offset, long size, uint flags, string path)[nodeCount];
        for (int i = 0; i < (int)nodeCount; i++)
        {
            long nOff = (long)ReadU64BE(meta, mp);
            long nSz = (long)ReadU64BE(meta, mp + 8);
            uint nFlags = ReadU32BE(meta, mp + 16);
            mp += 20;
            string nPath = ReadNullTerminatedUtf8(meta, mp, meta.Length, out mp);
            nodes[i] = (nOff, nSz, nFlags, nPath);
        }

        // Build uncompressed BlocksInfo (preserving block count with bFlags=0 so uSz stays 32-bit safe)
        byte[] newMeta;
        using (var ms = new MemoryStream())
        {
            ms.Write(guid, 0, 16);
            WriteU32BE(ms, blockCount);
            for (int i = 0; i < (int)blockCount; i++)
            {
                WriteU32BE(ms, blocks[i].uSz);
                WriteU32BE(ms, blocks[i].uSz);
                WriteU16BE(ms, 0);
            }
            WriteU32BE(ms, nodeCount);
            for (int i = 0; i < (int)nodeCount; i++)
            {
                WriteU64BE(ms, (ulong)nodes[i].offset);
                WriteU64BE(ms, (ulong)nodes[i].size);
                WriteU32BE(ms, nodes[i].flags);
                byte[] pathBytes = Encoding.UTF8.GetBytes(nodes[i].path);
                ms.Write(pathBytes, 0, pathBytes.Length);
                ms.WriteByte(0);
            }
            newMeta = ms.ToArray();
        }

        // Build uncompressed UnityFS header (flags = 0x40 | (ver >= 7 ? 0x200 : 0))
        byte[] headPrefix;
        using (var ms = new MemoryStream())
        {
            byte[] sigBytes = Encoding.ASCII.GetBytes("UnityFS\0");
            byte[] uvBytes = Encoding.ASCII.GetBytes(unityVer + "\0");
            byte[] urBytes = Encoding.ASCII.GetBytes(unityRev + "\0");
            ms.Write(sigBytes, 0, sigBytes.Length);
            WriteU32BE(ms, bundleVer);
            ms.Write(uvBytes, 0, uvBytes.Length);
            ms.Write(urBytes, 0, urBytes.Length);
            headPrefix = ms.ToArray();
        }

        uint newFlags = 0x40u | (bundleVer >= 7 ? 0x200u : 0u);
        long headerLen = headPrefix.Length + 20;
        int pad1 = (newFlags & 0x200u) != 0 ? (int)(((headerLen + 15) & ~15L) - headerLen) : 0;
        long metaEnd = headerLen + pad1 + newMeta.Length;
        int pad2 = (newFlags & 0x200u) != 0 ? (int)(((metaEnd + 15) & ~15L) - metaEnd) : 0;
        long newTotalSize = metaEnd + pad2 + totalUncompressed;

        string tmpPath = $"{dstPath}.tmp.{Thread.CurrentThread.ManagedThreadId}";
        try
        {
            using (var outFs = new FileStream(tmpPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                outFs.Write(headPrefix, 0, headPrefix.Length);
                WriteU64BE(outFs, (ulong)newTotalSize);
                WriteU32BE(outFs, (uint)newMeta.Length);
                WriteU32BE(outFs, (uint)newMeta.Length);
                WriteU32BE(outFs, newFlags);
                if (pad1 > 0) outFs.Write(new byte[pad1], 0, pad1);
                outFs.Write(newMeta, 0, newMeta.Length);
                if (pad2 > 0) outFs.Write(new byte[pad2], 0, pad2);

                long blocksStartInOut = outFs.Position;

                // Stream-decompress each block one by one (peak RAM < 512 KB!)
                fs.Position = blocksDataFileOffset;
                byte[] compBuf = new byte[131072];
                byte[] decompBuf = new byte[131072];

                for (int i = 0; i < (int)blockCount; i++)
                {
                    uint uSz = blocks[i].uSz;
                    uint cSz = blocks[i].cSz;
                    uint bComp = blocks[i].bFlags & 0x3Fu;

                    if (compBuf.Length < cSz) compBuf = new byte[cSz];
                    if (ReadExact(fs, compBuf, 0, (int)cSz) != (int)cSz) return false;

                    if (bComp == 2 || bComp == 3)
                    {
                        if (decompBuf.Length < uSz) decompBuf = new byte[uSz];
                        int decLen = Lz4Decompress(compBuf, 0, (int)cSz, decompBuf, 0, (int)uSz);
                        if (decLen != (int)uSz) return false;
                        outFs.Write(decompBuf, 0, (int)uSz);
                    }
                    else if (bComp == 0)
                    {
                        outFs.Write(compBuf, 0, (int)cSz);
                    }
                    else
                    {
                        return false;
                    }
                }

                // Patch m_TargetPlatform (int32 19 -> 9) directly in the uncompressed SerializedFile node headers!
                byte[] nodeHdr = new byte[512];
                for (int i = 0; i < (int)nodeCount; i++)
                {
                    if ((nodes[i].flags & 4u) == 0) continue;
                    int scanLen = (int)Math.Min(nodes[i].size, 512);
                    if (scanLen < VersionBytes.Length + 4) continue;

                    outFs.Position = blocksStartInOut + nodes[i].offset;
                    if (ReadExact(outFs, nodeHdr, 0, scanLen) != scanLen) continue;

                    int idx = IndexOfBytes(nodeHdr, scanLen, VersionBytes);
                    if (idx >= 0 && idx + VersionBytes.Length + 4 <= scanLen)
                    {
                        int platOff = idx + VersionBytes.Length;
                        int plat = BitConverter.ToInt32(nodeHdr, platOff);
                        if (plat == 19)
                        {
                            outFs.Position = blocksStartInOut + nodes[i].offset + platOff;
                            outFs.WriteByte(TargetPlatformIos);
                            outFs.WriteByte(0);
                            outFs.WriteByte(0);
                            outFs.WriteByte(0);
                        }
                    }
                }
            }

            if (File.Exists(dstPath)) File.Delete(dstPath);
            File.Move(tmpPath, dstPath);
            return true;
        }
        finally
        {
            if (File.Exists(tmpPath))
            {
                try { File.Delete(tmpPath); } catch { }
            }
        }
    }

    private static int Lz4Decompress(byte[] src, int srcOff, int srcLen, byte[] dst, int dstOff, int dstMaxLen)
    {
        int sp = srcOff;
        int srcEnd = srcOff + srcLen;
        int dp = dstOff;
        int dstEnd = dstOff + dstMaxLen;

        while (sp < srcEnd)
        {
            int token = src[sp++];
            int litLen = token >> 4;
            if (litLen == 15)
            {
                while (sp < srcEnd)
                {
                    int b = src[sp++];
                    litLen += b;
                    if (b != 255) break;
                }
            }

            if (litLen > 0)
            {
                if (sp + litLen > srcEnd || dp + litLen > dstEnd) return -1;
                Buffer.BlockCopy(src, sp, dst, dp, litLen);
                sp += litLen;
                dp += litLen;
            }

            if (sp >= srcEnd) break;

            if (sp + 2 > srcEnd) return -1;
            int offset = src[sp] | (src[sp + 1] << 8);
            sp += 2;
            if (offset == 0 || dp - offset < dstOff) return -1;

            int matchLen = (token & 0x0F) + 4;
            if ((token & 0x0F) == 15)
            {
                while (sp < srcEnd)
                {
                    int b = src[sp++];
                    matchLen += b;
                    if (b != 255) break;
                }
            }

            if (dp + matchLen > dstEnd) return -1;
            for (int i = 0; i < matchLen; i++)
            {
                dst[dp + i] = dst[dp - offset + i];
            }
            dp += matchLen;
        }

        return dp - dstOff;
    }

    private static int IndexOfBytes(byte[] haystack, int haystackLen, byte[] needle)
    {
        int limit = haystackLen - needle.Length;
        for (int i = 0; i <= limit; i++)
        {
            if (haystack[i] != needle[0]) continue;
            bool match = true;
            for (int j = 1; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j]) { match = false; break; }
            }
            if (match) return i;
        }
        return -1;
    }

    private static int ReadExact(Stream s, byte[] buf, int offset, int count)
    {
        int total = 0;
        while (total < count)
        {
            int n = s.Read(buf, offset + total, count - total);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    private static string ReadNullTerminatedAscii(byte[] data, int start, int limit, out int nextPos)
    {
        int end = start;
        while (end < limit && data[end] != 0) end++;
        nextPos = end < limit ? end + 1 : limit;
        return Encoding.ASCII.GetString(data, start, end - start);
    }

    private static string ReadNullTerminatedUtf8(byte[] data, int start, int limit, out int nextPos)
    {
        int end = start;
        while (end < limit && data[end] != 0) end++;
        nextPos = end < limit ? end + 1 : limit;
        return Encoding.UTF8.GetString(data, start, end - start);
    }

    private static ushort ReadU16BE(byte[] b, int o) => (ushort)((b[o] << 8) | b[o + 1]);
    private static uint ReadU32BE(byte[] b, int o) => ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
    private static ulong ReadU64BE(byte[] b, int o) =>
        ((ulong)b[o] << 56) | ((ulong)b[o + 1] << 48) | ((ulong)b[o + 2] << 40) | ((ulong)b[o + 3] << 32) |
        ((ulong)b[o + 4] << 24) | ((ulong)b[o + 5] << 16) | ((ulong)b[o + 6] << 8) | b[o + 7];

    private static void WriteU16BE(Stream s, ushort v) { s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
    private static void WriteU32BE(Stream s, uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
    private static void WriteU64BE(Stream s, ulong v) { WriteU32BE(s, (uint)(v >> 32)); WriteU32BE(s, (uint)v); }
}
