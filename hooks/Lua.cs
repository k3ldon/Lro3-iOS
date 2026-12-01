using System;
using System.IO;
using UnityEngine;

namespace Ro3Ios.Hooks
{
    public static class Lua
    {
        private static readonly string[] Replaced = { "Framework/Core/Lua_LazyClass" };
        private static int _loggedNames;

        public static string OverridePath(string module)
        {
            if (module == null) return null;
            var name = module.Replace('\\', '/');
            if (name.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            name = name.Replace('.', '/');
            if (_loggedNames < 40)
            {
                _loggedNames++;
                Debug.Log($"[Ro3Ios] Lua loader asks for '{module}'");
            }
            foreach (var replaced in Replaced)
                if (string.Equals(Path.GetFileName(name), Path.GetFileName(replaced), StringComparison.OrdinalIgnoreCase))
                    return Extract(Path.GetFileName(replaced) + ".lua");
            return null;
        }

        public static byte[] OverrideBytes(string module)
        {
            var path = OverridePath(module);
            return path != null ? File.ReadAllBytes(path) : null;
        }

        private static string Extract(string file)
        {
            try
            {
                var dir = Path.Combine(Application.persistentDataPath, "ro3ios-lua");
                var path = Path.Combine(dir, file);
                using (var source = typeof(Lua).Assembly.GetManifestResourceStream("Ro3Ios.Lua." + file))
                {
                    if (source == null) { Debug.LogError($"[Ro3Ios] Lua override {file} not embedded"); return null; }
                    var bytes = new MemoryStream();
                    source.CopyTo(bytes);
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(path, bytes.ToArray());
                }
                Debug.Log($"[Ro3Ios] Lua override: {file}");
                return path;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Ro3Ios] Lua override {file} failed, using the client's: {e.Message}");
                return null;
            }
        }
    }
}
