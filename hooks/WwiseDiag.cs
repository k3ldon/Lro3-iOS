using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace Ro3Ios.Hooks;

// One-shot Wwise audio diagnostics. The game's own [AD_WwiseManager] logs go through
// GS_Debug.ShowLog which is gated behind the lua-debug marker file, so bank-load
// failures are invisible on device. Debug.Log is redacted (<private>) in the USB
// syslog, so results are ALSO appended to persistentDataPath/wwise-diag.txt, which
// can be pulled off the device.
public static class WwiseDiag
{
    private static readonly System.Collections.Generic.HashSet<string> Dumped = new();

    private static void Write(string text)
    {
        Debug.Log(text);
        try
        {
            var path = Path.Combine(Application.persistentDataPath, "wwise-diag.txt");
            File.AppendAllText(path, text + "\n");
        }
        catch { }
    }

    public static void Dump(string tag)
    {
        try
        {
            if (!Dumped.Add(tag)) return;
            var sb = new StringBuilder($"[Ro3Ios.Wwise] {tag}:\n");

            string persist = Application.persistentDataPath;
            string saHooked = Paths.StreamingAssets();
            string saReal = Application.streamingAssetsPath;
            sb.Append($"  persistentDataPath={persist}\n");
            sb.Append($"  streamingAssets(hooked)={saHooked}\n");
            sb.Append($"  streamingAssets(real)={saReal}\n");

            string patchPath = TryStaticProp("HappyEngine.Runtime.NewRuntimeSystem.RuntimeConst", "PatchPath");
            string vfsPath = TryStaticProp("HappyEngine.Runtime.NewRuntimeSystem.RuntimeConst", "VFSPath");
            sb.Append($"  RuntimeConst.PatchPath={patchPath ?? "<null>"}\n");
            sb.Append($"  RuntimeConst.VFSPath={vfsPath ?? "<null>"}\n");

            foreach (var (label, root) in new[]
                     {
                         ("vfs", vfsPath), ("patch", patchPath), ("persist", persist),
                         ("saHooked", saHooked), ("saReal", saReal)
                     })
            {
                if (string.IsNullOrEmpty(root)) continue;
                foreach (var sub in new[] { "Audio/GeneratedSoundBanks/Windows", "GeneratedSoundBanks/Windows" })
                {
                    string dir = Path.Combine(root, sub);
                    string init = Path.Combine(dir, "Init.bnk");
                    if (File.Exists(init))
                    {
                        int bnks = 0;
                        try { bnks = Directory.GetFiles(dir, "*.bnk", SearchOption.TopDirectoryOnly).Length; }
                        catch { }
                        sb.Append($"  FOUND [{label}] {dir} Init.bnk={new FileInfo(init).Length}B bnks={bnks}\n");
                    }
                }
            }

            // language mapping files that gate bank downloads
            foreach (var (label, root) in new[] { ("vfs", vfsPath), ("saHooked", saHooked), ("saReal", saReal) })
            {
                if (string.IsNullOrEmpty(root)) continue;
                foreach (var f in new[] { "Audio/WwiseBankMapping.json", "WwiseBankMapping.json", "Audio/WwiseFirstPackFiles.json" })
                {
                    string p = Path.Combine(root, f);
                    if (File.Exists(p)) sb.Append($"  FOUND [{label}] {p} {new FileInfo(p).Length}B\n");
                }
            }

            Write(sb.ToString());
        }
        catch (Exception e)
        {
            Write($"[Ro3Ios.Wwise] {tag} diag failed: {e.Message}");
        }
    }

    private static int _bankLogCount;

    public static void DumpBankResult(object result)
    {
        try
        {
            string s = result?.ToString() ?? "<null>";
            bool isOk = s == "AK_Success" || s == "AK_BankAlreadyLoaded";
            if (isOk && _bankLogCount >= 5) return;
            if (_bankLogCount >= 20) return;
            _bankLogCount++;
            Write($"[Ro3Ios.Wwise] LoadBank#{_bankLogCount} result: {s} (AK_Success=1)");
        }
        catch { }
    }

    // Wwise 2025.1 split AkSerializedCallbackHeader into (eCategory @ 0x10, eType @ 0x14),
    // where Bank/Monitoring/AudioInterruption/AudioSourceChange set eCategory = 2/3/4/5
    // and eType = 0. The game's 2024.1 AkCallbackManager.PostCallbacks expects the
    // legacy combined AkCallbackType values from eType_get.
    [DllImport("__Internal")]
    private static extern uint CSharp_AkSerializedCallbackHeader_eCategory_get(IntPtr header);

    [DllImport("__Internal")]
    private static extern uint CSharp_AkSerializedCallbackHeader_eType_get(IntPtr header);

    public static uint MapCallbackType(IntPtr header)
    {
        if (header == IntPtr.Zero) return 0u;
        return CSharp_AkSerializedCallbackHeader_eCategory_get(header) switch
        {
            2 => 536870912u,  // AkCallbackType.AK_Monitoring
            3 => 1073741824u, // AkCallbackType.AK_Bank
            4 => 570425344u,  // AkCallbackType.AK_AudioInterruption
            5 => 587202560u,  // AkCallbackType.AK_AudioSourceChange
            _ => CSharp_AkSerializedCallbackHeader_eType_get(header),
        };
    }

    // Called (woven) at the top of AkCommonUserSettings.CopyTo(AkInitSettings):
    // the game's settings asset has no iOS entry, so the fallback instance has
    // m_MainOutputSettings == null and the original CopyTo NREs before Init runs.
    public static void EnsureMainOutput(object userSettings)
    {
        try
        {
            if (userSettings == null) return;
            var f = userSettings.GetType().GetField("m_MainOutputSettings",
                BindingFlags.Public | BindingFlags.Instance);
            if (f != null && f.GetValue(userSettings) == null)
            {
                var outType = f.FieldType;
                f.SetValue(userSettings, Activator.CreateInstance(outType));
                // ChannelConfig nested field is also an uninitialized class instance
                var cc = outType.GetField("m_ChannelConfig",
                    BindingFlags.Public | BindingFlags.Instance);
                if (cc != null)
                {
                    var inst = f.GetValue(userSettings);
                    var ccVal = cc.GetValue(inst);
                    if (ccVal == null) cc.SetValue(inst, Activator.CreateInstance(cc.FieldType));
                }
                Write("[Ro3Ios.Wwise] m_MainOutputSettings was null: initialized defaults");
            }
        }
        catch (Exception e)
        {
            Write($"[Ro3Ios.Wwise] EnsureMainOutput failed: {e.Message}");
        }
    }

    private static string TryStaticProp(string typeName, string prop)
    {
        try
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(typeName);
                if (t == null) continue;
                return t.GetProperty(prop, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string;
            }
        }
        catch { }
        return null;
    }
}
