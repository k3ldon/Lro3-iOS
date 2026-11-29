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
    private const int StreamThresholdBytes = 16 * 1024 * 1024;
    private const int StreamChunkBytes = 4 * 1024 * 1024;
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
        string dir = Path.Combine(Application.temporaryCachePath, "bundle-cache-v2");
        Directory.CreateDirectory(dir);

        // Clean up legacy broken v1 cache directory once
        try
        {
            string oldDir = Path.Combine(Application.temporaryCachePath, "bundle-cache");
            if (Directory.Exists(oldDir))
            {
                Directory.Delete(oldDir, true);
                Debug.Log("[Ro3Ios.Bundles] Purged legacy bundle-cache directory");
            }
        }
        catch { }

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
                if (!RetargetBundle(path, offset, targetPath))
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

    private static bool RetargetBundle(string srcPath, ulong offset, string dstPath)
    {
        if (!File.Exists(srcPath)) return false;

        using var fs = new FileStream(srcPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        long fileLen = fs.Length;
        if (fileLen < 32) return false;

        byte[] magic = new byte[4];
        if (fs.Read(magic, 0, 4) != 4) return false;
        bool isRo3v = magic[0] == 'R' && magic[1] == 'O' && magic[2] == '3' && magic[3] == 'V';

        // Critical: ONLY skip the 24-byte RO3V header when offset == 0.
        // For VFS pack files, VFSLoader already passes the exact sub-bundle byte offset (> 0).
        long actualOffset = offset > 0 ? (long)offset : (isRo3v ? 24L : 0L);
        if (actualOffset < 0 || actualOffset + 32 > fileLen) return false;

        fs.Position = actualOffset;
        byte[] head = new byte[(int)Math.Min(256, fileLen - actualOffset)];
        int headRead = ReadExact(fs, head, 0, head.Length);
        if (headRead < 32) return false;

        string signature = ReadNullTerminatedAscii(head, 0, headRead, out int pos);
        if (signature != "UnityFS") return false;

        long ufsSize = ParseUnityFsSize(head, headRead, pos);
        if (ufsSize <= 32 || actualOffset + ufsSize > fileLen)
        {
            ufsSize = fileLen - actualOffset;
        }

        string tmpPath = $"{dstPath}.tmp.{Thread.CurrentThread.ManagedThreadId}";
        bool patched = false;

        try
        {
            fs.Position = actualOffset;
            if (ufsSize <= StreamThresholdBytes)
            {
                byte[] data = new byte[(int)ufsSize];
                int got = ReadExact(fs, data, 0, data.Length);
                if (got < 32) return false;

                patched = PatchPlatformBytes(data, 0, got);
                if (actualOffset == 0 && !patched)
                {
                    return false;
                }

                File.WriteAllBytes(tmpPath, data);
            }
            else
            {
                // Stream huge standalone bundles (like 66 MB roshaders) with 16-byte overlap to keep memory low
                const int overlap = 16;
                byte[] buf = new byte[overlap + StreamChunkBytes];
                long remaining = ufsSize;
                int carry = 0;

                using (var outFs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    while (remaining > 0)
                    {
                        int toRead = (int)Math.Min(StreamChunkBytes, remaining);
                        int got = ReadExact(fs, buf, carry, toRead);
                        if (got <= 0) break;

                        remaining -= got;
                        int valid = carry + got;

                        if (PatchPlatformBytes(buf, 0, valid))
                        {
                            patched = true;
                        }

                        if (remaining > 0 && valid > overlap)
                        {
                            int writeCount = valid - overlap;
                            outFs.Write(buf, 0, writeCount);
                            Buffer.BlockCopy(buf, writeCount, buf, 0, overlap);
                            carry = overlap;
                        }
                        else
                        {
                            outFs.Write(buf, 0, valid);
                            carry = 0;
                        }
                    }
                    if (carry > 0)
                    {
                        outFs.Write(buf, 0, carry);
                    }
                }

                if (actualOffset == 0 && !patched)
                {
                    File.Delete(tmpPath);
                    return false;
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

    private static bool PatchPlatformBytes(byte[] data, int start, int length)
    {
        bool patched = false;
        int verLen = VersionBytes.Length;
        int limit = start + length - verLen - 1;
        for (int i = start; i <= limit; i++)
        {
            if (data[i] != VersionBytes[0]) continue;
            bool match = true;
            for (int j = 1; j < verLen; j++)
            {
                if (data[i + j] != VersionBytes[j]) { match = false; break; }
            }
            if (match)
            {
                int platformOffset = i + verLen;
                if (data[platformOffset] == 19) // StandaloneWindows64
                {
                    data[platformOffset] = TargetPlatformIos; // 9 = iOS
                    patched = true;
                }
            }
        }
        return patched;
    }

    private static long ParseUnityFsSize(byte[] head, int headLen, int afterSignaturePos)
    {
        int p = afterSignaturePos + 4; // skip uint32 version
        if (p >= headLen) return -1;
        ReadNullTerminatedAscii(head, p, headLen, out p); // skip unityVersion
        if (p >= headLen) return -1;
        ReadNullTerminatedAscii(head, p, headLen, out p); // skip unityRevision
        if (p + 8 > headLen) return -1;

        long size = 0;
        for (int i = 0; i < 8; i++)
        {
            size = (size << 8) | head[p + i];
        }
        return size;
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
}
