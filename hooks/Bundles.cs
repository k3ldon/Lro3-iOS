using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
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
    private static int _transcodeLogs;

    [DllImport("__Internal")]
    private static extern uint ro3_calc_out_size(int srcFmt, int width, int height, int mipCount, out int outUnityFmt);

    [DllImport("__Internal")]
    private static extern int ro3_transcode_texture(
        int srcFmt, byte[] src, uint srcLen, int width, int height, int mipCount,
        byte[] dst, uint dstCap, out int outUnityFmt, out int outMipCount);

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
        string dir = Path.Combine(Application.temporaryCachePath, "bundle-cache-v7");
        Directory.CreateDirectory(dir);

        foreach (var legacy in new[] { "bundle-cache", "bundle-cache-v2", "bundle-cache-v3", "bundle-cache-v4", "bundle-cache-v5", "bundle-cache-v6" })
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

    private static string NormalizeCachePath(string path)
    {
        string norm = path.Replace('\\', '/');
        foreach (var marker in new[] { "/Documents/", "/Library/", "/tmp/", ".app/" })
        {
            int idx = norm.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0) return norm.Substring(idx);
        }
        return norm;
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

        string normPath = NormalizeCachePath(path);
        string key = $"{normPath}:{offset}";
        lock (Untouched)
        {
            if (Untouched.Contains(key)) return null;
        }

        string stem = Path.GetFileNameWithoutExtension(path);
        string hashName = $"{stem}_{Fnv1a64(normPath):x8}_{offset:x}.bundle";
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

    // Pre-warms the retarget cache for a bundle (background prefetch). Unlike Retargeted it
    // does not consult/mark Untouched and returns plain success/failure for the prefetch worker.
    public static bool Warm(string path, ulong offset)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
        string normPath = NormalizeCachePath(path);
        string stem = Path.GetFileNameWithoutExtension(path);
        string hashName = $"{stem}_{Fnv1a64(normPath):x8}_{offset:x}.bundle";
        string targetPath = Path.Combine(CacheDir(), hashName);
        if (File.Exists(targetPath)) return true;
        try
        {
            return RetargetBundleToFile(path, offset, targetPath);
        }
        catch
        {
            return false;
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

        // Write uncompressed UnityFS with BlocksInfoAtEnd (0x80) so .resS can grow cleanly when transcoding DXT/BC7/Crunch -> RGBA32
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

        uint newFlags = 0x40u | 0x80u | (bundleVer >= 7 ? 0x200u : 0u);
        long headerLen = headPrefix.Length + 20;
        int pad1 = (newFlags & 0x200u) != 0 ? (int)(((headerLen + 15) & ~15L) - headerLen) : 0;

        string tmpPath = $"{dstPath}.tmp.{Thread.CurrentThread.ManagedThreadId}";
        try
        {
            using (var outFs = new FileStream(tmpPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                outFs.Write(headPrefix, 0, headPrefix.Length);
                outFs.Write(new byte[20], 0, 20); // placeholder for totalSize, cMeta, uMeta, flags
                if (pad1 > 0) outFs.Write(new byte[pad1], 0, pad1);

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

                // Also retarget Texture2D BCn/Crunch formats -> RGBA32 inside .resS before writing meta.
                int resIdx = -1;
                for (int i = 0; i < (int)nodeCount; i++)
                    if (nodes[i].path.EndsWith(".resS", StringComparison.OrdinalIgnoreCase)) resIdx = i;

                long resSAppended = 0;
                int convertedTex = 0;
                if (resIdx >= 0 && resIdx == (int)nodeCount - 1)
                {
                    for (int i = 0; i < (int)nodeCount; i++)
                    {
                        if ((nodes[i].flags & 4u) == 0) continue;
                        convertedTex += TranscodeSerializedFileTextures(
                            outFs,
                            blocksStartInOut + nodes[i].offset,
                            nodes[i].size,
                            blocksStartInOut + nodes[resIdx].offset,
                            nodes[resIdx].size,
                            ref resSAppended);
                    }
                    if (resSAppended > 0)
                    {
                        nodes[resIdx].size += resSAppended;
                        if (_transcodeLogs < 15)
                        {
                            _transcodeLogs++;
                            Debug.Log($"[Ro3Ios.Bundles] Transcoded {convertedTex} BC/Crunch textures -> ETC2/RGBA32 (+{resSAppended / 1024} KB) in {Path.GetFileName(srcPath)}");
                        }
                    }
                }

                long totalDataLen = totalUncompressed + resSAppended;
                const long MaxBlockChunk = 16L * 1024 * 1024;
                uint outBlockCount = (uint)Math.Max(1, (totalDataLen + MaxBlockChunk - 1) / MaxBlockChunk);

                byte[] newMeta;
                using (var ms = new MemoryStream())
                {
                    ms.Write(guid, 0, 16);
                    WriteU32BE(ms, outBlockCount);
                    long rem = totalDataLen;
                    for (uint bi = 0; bi < outBlockCount; bi++)
                    {
                        uint chunk = (uint)Math.Min(MaxBlockChunk, rem);
                        WriteU32BE(ms, chunk);
                        WriteU32BE(ms, chunk);
                        WriteU16BE(ms, 0);
                        rem -= chunk;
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

                outFs.Position = blocksStartInOut + totalDataLen;
                outFs.Write(newMeta, 0, newMeta.Length);
                long newTotalSize = outFs.Position;

                outFs.Position = headPrefix.Length;
                WriteU64BE(outFs, (ulong)newTotalSize);
                WriteU32BE(outFs, (uint)newMeta.Length);
                WriteU32BE(outFs, (uint)newMeta.Length);
                WriteU32BE(outFs, newFlags);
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

    private static int TranscodeSerializedFileTextures(
        FileStream outFs, long sfOffset, long sfSize, long resSBase, long origResSSize, ref long resSAppended)
    {
        if (sfSize < 64) return 0;
        byte[] hdr = new byte[48];
        outFs.Position = sfOffset;
        if (ReadExact(outFs, hdr, 0, 48) != 48) return 0;

        uint sVer = ReadU32BE(hdr, 8);
        if (sVer < 22) return 0;
        if (hdr[16] != 0) return 0; // little-endian only (all PC bundles)

        long dataOff = (long)ReadU64BE(hdr, 32);
        if (dataOff <= 48 || dataOff > sfSize || dataOff > 32 * 1024 * 1024) return 0;

        byte[] meta = new byte[(int)dataOff];
        outFs.Position = sfOffset;
        if (ReadExact(outFs, meta, 0, meta.Length) != meta.Length) return 0;

        int p = 48;
        while (p < meta.Length && meta[p] != 0) p++;
        p++; // skip unityVersion\0
        if (p + 9 > meta.Length) return 0;
        p += 4; // m_TargetPlatform
        bool enableTypeTree = meta[p++] != 0;
        int typeCount = BitConverter.ToInt32(meta, p); p += 4;
        if (typeCount <= 0 || typeCount > 65536) return 0;

        int[] classIds = new int[typeCount];
        for (int i = 0; i < typeCount; i++)
        {
            if (p + 7 > meta.Length) return 0;
            int clsId = BitConverter.ToInt32(meta, p); p += 4;
            p++; // isStrippedType
            short scriptTypeIdx = BitConverter.ToInt16(meta, p); p += 2;
            if (clsId == 114 || scriptTypeIdx >= 0) p += 16;
            p += 16; // oldTypeHash
            if (enableTypeTree)
            {
                if (p + 8 > meta.Length) return 0;
                int numNodes = BitConverter.ToInt32(meta, p);
                int strBytes = BitConverter.ToInt32(meta, p + 4);
                p += 8 + numNodes * 32 + strBytes;
                if (p + 4 > meta.Length) return 0;
                int depCount = BitConverter.ToInt32(meta, p);
                p += 4 + depCount * 4;
            }
            classIds[i] = clsId;
        }

        if (p + 4 > meta.Length) return 0;
        int objCount = BitConverter.ToInt32(meta, p); p += 4;
        if (objCount <= 0 || objCount > 500000) return 0;

        byte[] objBuf = new byte[512];
        byte[] srcBuf = null;
        byte[] dstBuf = null;
        int converted = 0;

        for (int i = 0; i < objCount; i++)
        {
            p = (p + 3) & ~3;
            if (p + 24 > meta.Length) break;
            p += 8; // pathID
            long byteOff = BitConverter.ToInt64(meta, p); p += 8;
            uint byteSz = BitConverter.ToUInt32(meta, p); p += 4;
            int typeIdx = BitConverter.ToInt32(meta, p); p += 4;

            if ((uint)typeIdx >= (uint)typeCount) continue;
            int clsId = classIds[typeIdx];
            if (clsId != 28 && clsId != 89) continue; // Texture2D (28) and Cubemap (89)
            if (byteSz < 100 || byteSz > 4096) continue; // streamed Texture2D/Cubemap is ~224-300B

            long objFilePos = sfOffset + dataOff + byteOff;
            if (objFilePos + byteSz > sfOffset + sfSize) continue;

            if (objBuf.Length < (int)byteSz) objBuf = new byte[byteSz];
            outFs.Position = objFilePos;
            if (ReadExact(outFs, objBuf, 0, (int)byteSz) != (int)byteSz) continue;

            int q = 0;
            int nameLen = BitConverter.ToInt32(objBuf, q); q += 4;
            if (nameLen < 0 || nameLen > 512 || q + nameLen > (int)byteSz) continue;
            q = (q + nameLen + 3) & ~3;
            if (q + 8 > (int)byteSz) continue;
            q = (q + 6 + 3) & ~3; // m_ForcedFallbackFormat(4), m_DownscaleFallback(1), m_IsAlphaChannelOptional(1), align4
            if (q + 32 > (int)byteSz) continue;

            int w = BitConverter.ToInt32(objBuf, q);
            int h = BitConverter.ToInt32(objBuf, q + 4);
            uint compSz = BitConverter.ToUInt32(objBuf, q + 8);
            int fmt = BitConverter.ToInt32(objBuf, q + 16);
            int mipCnt = BitConverter.ToInt32(objBuf, q + 20);
            if (fmt != 10 && fmt != 12 && fmt != 24 && fmt != 25 && fmt != 28 && fmt != 29) continue;

            int t = q + 24;
            t = (t + 3 + 3) & ~3; // isReadable(1), isPreProcessed(1), ignoreMipmapLimit(1), align4
            if (t + 4 > (int)byteSz) continue;
            int mlen = BitConverter.ToInt32(objBuf, t); t += 4;
            if (mlen < 0 || mlen > 512) continue;
            t = (t + mlen + 3) & ~3;
            if (t + 16 > (int)byteSz) continue;
            int imgCountField = BitConverter.ToInt32(objBuf, t + 8);
            t += 4 + 4 + 4 + 4 + 24 + 4 + 4; // streamingMipmaps..colorSpace
            if (t + 4 > (int)byteSz) continue;
            int pblobLen = BitConverter.ToInt32(objBuf, t); t += 4;
            if (pblobLen < 0 || pblobLen > 512) continue;
            t = (t + pblobLen + 3) & ~3;
            if (t + 4 > (int)byteSz) continue;
            int imgLen = BitConverter.ToInt32(objBuf, t); t += 4;
            if (imgLen != 0) continue; // inline only seen as RGBA32
            t = (t + 3) & ~3;
            if (t + 16 > (int)byteSz) continue;

            int sdOff = t;
            ulong sOff = BitConverter.ToUInt64(objBuf, sdOff);
            uint sSz = BitConverter.ToUInt32(objBuf, sdOff + 8);
            int sPathLen = BitConverter.ToInt32(objBuf, sdOff + 12);
            if (sSz == 0 || sPathLen <= 0 || sdOff + 16 + sPathLen > (int)byteSz) continue;
            if ((long)sOff + sSz > origResSSize) continue;

            int faces = 1;
            if (clsId == 89)
            {
                faces = (imgCountField > 0 && imgCountField <= 6) ? imgCountField :
                        (compSz > 0 && sSz % compSz == 0 ? (int)(sSz / compSz) : 6);
                if (faces <= 0 || sSz % (uint)faces != 0) continue;
            }
            uint faceSrcLen = sSz / (uint)faces;

            uint outCap = ro3_calc_out_size(fmt, w, h, mipCnt, out _);
            if (outCap == 0) continue;

            if (srcBuf == null || srcBuf.Length < (int)faceSrcLen) srcBuf = new byte[faceSrcLen];
            if (dstBuf == null || dstBuf.Length < (int)outCap) dstBuf = new byte[outCap];

            long newResOff = origResSSize + resSAppended;
            int outUnityFmt = 0;
            int outMips = 0;
            uint totalWritten = 0;
            uint faceOutLen = 0;
            bool ok = true;

            for (int f = 0; f < faces; f++)
            {
                outFs.Position = resSBase + (long)sOff + (long)f * faceSrcLen;
                if (ReadExact(outFs, srcBuf, 0, (int)faceSrcLen) != (int)faceSrcLen) { ok = false; break; }
                int decodedLen = ro3_transcode_texture(fmt, srcBuf, faceSrcLen, w, h, mipCnt, dstBuf, outCap, out outUnityFmt, out outMips);
                if (decodedLen <= 0) { ok = false; break; }
                outFs.Position = resSBase + newResOff + totalWritten;
                outFs.Write(dstBuf, 0, decodedLen);
                faceOutLen = (uint)decodedLen;
                totalWritten += (uint)decodedLen;
            }
            if (!ok || totalWritten == 0) continue;

            resSAppended += totalWritten;

            // Patch Texture2D/Cubemap fields in-place (object size unchanged!)
            WriteU32LE(objBuf, q + 8, faceOutLen);          // m_CompleteImageSize (1 face)
            WriteI32LE(objBuf, q + 16, outUnityFmt);          // m_TextureFormat = ETC2_RGB(45) / ETC2_RGBA8(47) / RGBA32(4)
            WriteI32LE(objBuf, q + 20, outMips);              // m_MipCount
            WriteU64LE(objBuf, sdOff, (ulong)newResOff);      // m_StreamData.offset
            WriteU32LE(objBuf, sdOff + 8, totalWritten);      // m_StreamData.size (all faces)

            outFs.Position = objFilePos;
            outFs.Write(objBuf, 0, (int)byteSz);
            converted++;
            if (clsId == 89 && _transcodeLogs < 25)
            {
                _transcodeLogs++;
                string cname = Encoding.UTF8.GetString(objBuf, 4, nameLen);
                Debug.Log($"[Ro3Ios.Bundles] Transcoded Cubemap '{cname}' {w}x{h} fmt={fmt} faces={faces} -> unityFmt={outUnityFmt} mips={outMips}");
            }
        }

        return converted;
    }

    private static void WriteI32LE(byte[] b, int o, int v) => WriteU32LE(b, o, (uint)v);
    private static void WriteU32LE(byte[] b, int o, uint v)
    {
        b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24);
    }
    private static void WriteU64LE(byte[] b, int o, ulong v)
    {
        WriteU32LE(b, o, (uint)v); WriteU32LE(b, o + 4, (uint)(v >> 32));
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
