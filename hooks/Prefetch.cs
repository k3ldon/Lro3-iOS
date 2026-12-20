using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using UnityEngine;

namespace Ro3Ios.Hooks;

// Background warm-up of scene (LoadType.Unity) bundles through the same
// BC->ETC2/RGBA32 retarget cache used at load time, so first visits of maps
// don't pay the transcode on the main thread.
// Triggered from SceneLoadManager.RequestLoadScene via IosPatch; enumeration
// of metas runs on the calling (main) thread to stay race-free with the game,
// while the worker only does file IO + transcode.
public static class Prefetch
{
    private const int LoadTypeUnity = 1;
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static int _started;
    private static readonly Queue<(string Path, ulong NameHash, bool Combine)> Queue = new();
    private static readonly Dictionary<string, Dictionary<ulong, ulong>> VfsIndexes = new();

    public static void Kick()
    {
        if (Interlocked.Exchange(ref _started, 1) == 1) return;
        try
        {
            if (File.Exists(Path.Combine(Application.persistentDataPath, "prefetch-off")))
            {
                Debug.Log("[Ro3Ios.Prefetch] Disabled by prefetch-off flag");
                return;
            }
            int queued = CollectSceneBundles();
            if (queued == 0)
            {
                _started = 0;
                return;
            }
            Debug.Log($"[Ro3Ios.Prefetch] Queued {queued} scene bundles for background warm-up");
            var t = new Thread(Run) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal };
            t.Start();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Ro3Ios.Prefetch] Kick failed: {e.Message}");
            _started = 0;
        }
    }

    private static int CollectSceneBundles()
    {
        Assembly res = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (a.GetName().Name == "HappyEngine.Resource") { res = a; break; }
        }
        if (res == null) return 0;

        var mapperType = res.GetType("HappyEngine.Runtime.NewRuntimeSystem.AssetMetaMapper");
        if (mapperType == null) return 0;

        var instanceProp = mapperType.BaseType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
        var mapper = instanceProp?.GetValue(null);
        if (mapper == null) return 0;

        var b2aField = mapperType.GetField("_bundle2Assets", Flags);
        var allMetasField = mapperType.GetField("_allBundleMetas", Flags);
        var singleField = mapperType.GetField("_bundleMetaIndexSingle", Flags);
        var multiField = mapperType.GetField("_bundleMetaIndexMulti", Flags);
        var readMeta = mapperType.GetMethod("ReadBundleMetaFromMMap", Flags);
        if (b2aField == null || allMetasField == null || readMeta == null) return 0;

        var b2a = (IDictionary)b2aField.GetValue(mapper);
        var allMetas = allMetasField.GetValue(mapper);
        var tryGet = allMetas.GetType().GetMethod("TryGetValues", Flags);
        var single = (IDictionary)singleField?.GetValue(mapper);
        var multi = (IDictionary)multiField?.GetValue(mapper);

        var seen = new HashSet<ulong>();
        int queued = 0;
        lock (Queue)
        {
            foreach (object bh in b2a.Values)
            {
                ulong hash = Convert.ToUInt64(bh);
                if (!seen.Add(hash)) continue;
                object meta = ResolveBundleMeta(mapper, hash, allMetas, tryGet, single, multi, readMeta);
                if (meta == null) continue;
                var metaType = meta.GetType();
                if (metaType.Name != "BundleFileMeta") continue;
                if (Convert.ToInt32(metaType.GetField("LoadType").GetValue(meta)) != LoadTypeUnity) continue;

                string path = (string)metaType.GetProperty("VFSFullPath").GetValue(meta);
                bool combine = (bool)metaType.GetProperty("CombineVfs").GetValue(meta);
                ulong nameHash = Convert.ToUInt64(metaType.GetField("FileNameHash").GetValue(meta));
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                Queue.Enqueue((path, nameHash, combine));
                queued++;
            }
        }
        return queued;
    }

    private static object ResolveBundleMeta(
        object mapper, ulong hash, object allMetas, MethodInfo tryGet,
        IDictionary single, IDictionary multi, MethodInfo readMeta)
    {
        var args = new object[] { hash, null };
        if (tryGet != null && (bool)tryGet.Invoke(allMetas, args)) return args[1];
        if (single != null && single.Contains(hash))
        {
            readMeta.Invoke(mapper, new object[] { Convert.ToInt32(single[hash]) });
            single.Remove(hash);
            args = new object[] { hash, null };
            if ((bool)tryGet.Invoke(allMetas, args)) return args[1];
        }
        else if (multi != null && multi.Contains(hash))
        {
            foreach (int off in (IEnumerable)multi[hash])
                readMeta.Invoke(mapper, new object[] { off });
            multi.Remove(hash);
            args = new object[] { hash, null };
            if ((bool)tryGet.Invoke(allMetas, args)) return args[1];
        }
        return null;
    }

    private static void Run()
    {
        int warmed = 0, skipped = 0, total;
        lock (Queue) total = Queue.Count;
        while (true)
        {
            (string Path, ulong NameHash, bool Combine) item;
            lock (Queue)
            {
                if (Queue.Count == 0) break;
                item = Queue.Dequeue();
            }
            try
            {
                ulong offset = 0;
                if (item.Combine)
                {
                    var idx = GetVfsIndex(item.Path);
                    if (idx == null || !idx.TryGetValue(item.NameHash, out offset))
                    {
                        skipped++;
                        continue;
                    }
                }
                if (Bundles.Warm(item.Path, offset)) warmed++;
                else skipped++;
            }
            catch
            {
                skipped++;
            }
            Thread.Sleep(100);
        }
        Debug.Log($"[Ro3Ios.Prefetch] Done: warmed {warmed}/{total}, skipped {skipped}");
    }

    private static Dictionary<ulong, ulong> GetVfsIndex(string path)
    {
        lock (VfsIndexes)
        {
            if (VfsIndexes.TryGetValue(path, out var cached)) return cached;
        }
        var idx = new Dictionary<ulong, ulong>();
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (fs.Length >= 24)
            {
                var hdr = new byte[24];
                if (ReadExact(fs, hdr, 0, 24) == 24
                    && hdr[0] == 'R' && hdr[1] == 'O' && hdr[2] == '3' && hdr[3] == 'V')
                {
                    long metaOff = (long)BitConverter.ToUInt64(hdr, 8);
                    long metaLen = (long)BitConverter.ToUInt64(hdr, 16);
                    if (metaOff >= 0 && metaLen > 12 && metaOff + metaLen <= fs.Length)
                    {
                        fs.Position = metaOff;
                        var meta = new byte[metaLen];
                        if (ReadExact(fs, meta, 0, (int)metaLen) == (int)metaLen)
                        {
                            uint count = BitConverter.ToUInt32(meta, 0);
                            if (count <= (metaLen - 12) / 16)
                            {
                                for (uint i = 0; i < count; i++)
                                {
                                    int p = 4 + (int)i * 16;
                                    idx[BitConverter.ToUInt64(meta, p)] = BitConverter.ToUInt64(meta, p + 8);
                                }
                            }
                        }
                    }
                }
            }
        }
        catch
        {
        }
        lock (VfsIndexes) VfsIndexes[path] = idx;
        return idx;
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
}
