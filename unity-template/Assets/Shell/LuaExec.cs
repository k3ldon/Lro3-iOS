using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace Ro3Ios.Shell
{
    public class LuaExec : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var go = new GameObject("Ro3LuaExec");
            DontDestroyOnLoad(go);
            go.AddComponent<LuaExec>();
        }

        private float _next;
        private bool _autorunDone;

        private void Update()
        {
            if (Time.realtimeSinceStartup < _next) return;
            _next = Time.realtimeSinceStartup + 1;
            if (!_autorunDone) Autorun();
            var file = Path.Combine(Application.persistentDataPath, "lua-exec.lua");
            if (!File.Exists(file)) return;
            string chunk;
            try
            {
                chunk = File.ReadAllText(file);
                File.Delete(file);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Ro3Ios] lua-exec: cannot read {file}: {e.Message}");
                return;
            }
            Run(chunk);
        }

        private void Autorun()
        {
            var file = Path.Combine(Application.persistentDataPath, "lua-autorun.lua");
            if (!File.Exists(file)) { _autorunDone = true; return; }
            if (Env(out _, out _) == null) return;
            var result = Run(File.ReadAllText(file), "lua-autorun");
            _autorunDone = result != "wait";
        }

        private static object Env(out MethodInfo doString, out string missing)
        {
            var manager = Type.GetType("LA_LuaManager, Assembly-CSharp");
            var instance = manager?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy)?.GetValue(null);
            var env = manager?.GetField("Obf_Dc", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(instance);
            doString = env?.GetType().GetMethod("Obf_tTA");
            missing = doString == null ? "no LuaEnv (LA_LuaManager.Obf_Dc.Obf_tTA)" : null;
            return doString == null ? null : env;
        }

        internal static string Run(string chunk, string name = "lua-exec")
        {
            try
            {
                var env = Env(out var doString, out var missing);
                if (env == null) { Debug.LogWarning($"[Ro3Ios] {name}: {missing}"); return null; }
                var results = doString.Invoke(env, new object[] { chunk, name, null }) as object[];
                var text = results == null ? "(nothing)" : string.Join(" | ", results.Select(r => r?.ToString() ?? "nil"));
                if (text != "wait") Debug.Log($"[Ro3Ios] {name}: {text}");
                return text;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Ro3Ios] {name} failed: {(e.InnerException ?? e).Message}");
                return null;
            }
        }
    }
}
