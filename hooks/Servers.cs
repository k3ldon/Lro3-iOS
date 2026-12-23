using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using UnityEngine;

namespace Ro3Ios.Hooks
{
    [Serializable]
    public class ServerEntry
    {
        public string id;
        public string name;
        public string webBase;      // https host for /api/auth, /sdk/login, gate-key
        public int httpPort = 5380; // RO3Emu HTTP gate
        public int microGatePort = 20000;
        public int gameGatePort = 33100;
        public string version;
        public bool editable;
        public bool custom;         // user-added, stored in Documents

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(id)
                && !string.IsNullOrWhiteSpace(name)
                && !string.IsNullOrWhiteSpace(webBase)
                && IsValidPort(httpPort)
                && IsValidPort(microGatePort)
                && IsValidPort(gameGatePort);
        }

        public static bool IsValidPort(int port)
        {
            return port >= 1 && port <= 65535;
        }
    }

    [Serializable]
    public class ServerList
    {
        public List<ServerEntry> servers = new List<ServerEntry>();
    }

    public static class Servers
    {
        private const string PrefSelected = "ro3ios_selected_server";
        private const string CustomFileName = "custom-servers.json";
        private const string Lro3Id = "lro3";
        private const string DawnId = "dawnro3";
        private const string ChroniclesId = "chronicles";

        static readonly object _lock = new object();
        static List<ServerEntry> _builtin;
        static List<ServerEntry> _custom;
        static ServerEntry _selected;

        public static event Action Changed;

        public static ServerEntry Selected
        {
            get
            {
                lock (_lock)
                {
                    EnsureLoaded();
                    return _selected;
                }
            }
        }

        public static string WebBase
        {
            get
            {
                var s = Selected;
                return s != null
                    ? ServerEndpoints.ResolveWebBase(s.webBase, s.httpPort)
                    : ServerEndpoints.DefaultWebBase;
            }
        }

        public static string WebHost => ServerEndpoints.ExtractHost(WebBase);

        public static string GetWebBase() => WebBase;

        public static string[] GetServerListUrls() => new[] { ServerEndpoints.ServerListUrl(WebBase) };

        public static string GetStoreUrl() => ServerEndpoints.StoreUrl(WebBase);

        public static bool IsAllowedHttpGet(string url) => ServerEndpoints.IsAllowedHttpGet(WebBase, url);

        public static bool IsAllowedRedemptionPost(string url) => ServerEndpoints.IsAllowedRedemptionPost(WebBase, url);

        public static string[] ResolveMicroGates(string[] gateList)
        {
            var s = Selected;
            int port = s != null ? s.microGatePort : ServerEndpoints.DefaultMicroGatePort;
            return ServerEndpoints.ResolveGateEndpoints(gateList, WebHost, port, ServerEndpoints.DefaultMicroGatePort);
        }

        public static string[] ResolveGameGates(string[] gateList)
        {
            var s = Selected;
            int port = s != null ? s.gameGatePort : ServerEndpoints.DefaultGameGatePort;
            return ServerEndpoints.ResolveGateEndpoints(gateList, WebHost, port, ServerEndpoints.DefaultGameGatePort);
        }

        public static IPAddress ResolveIpAddress(string hostOrIp) => ServerEndpoints.ResolveIpAddress(hostOrIp);

        public static IList<ServerEntry> All()
        {
            lock (_lock)
            {
                EnsureLoaded();
                var merged = new List<ServerEntry>(_builtin.Count + _custom.Count);
                var overridden = new HashSet<string>(StringComparer.Ordinal);
                foreach (var b in _builtin)
                {
                    var customOverride = _custom.Find(c => c.id == b.id);
                    if (customOverride != null)
                    {
                        merged.Add(customOverride);
                        overridden.Add(customOverride.id);
                    }
                    else
                    {
                        merged.Add(b);
                    }
                }
                foreach (var c in _custom)
                {
                    if (!overridden.Contains(c.id))
                        merged.Add(c);
                }
                return merged;
            }
        }

        public static ServerEntry Find(string id)
        {
            lock (_lock)
            {
                EnsureLoaded();
                return _custom.Find(s => s.id == id) ?? _builtin.Find(s => s.id == id);
            }
        }

        public static void Select(string id)
        {
            lock (_lock)
            {
                EnsureLoaded();
                var entry = _custom.Find(s => s.id == id) ?? _builtin.Find(s => s.id == id);
                if (entry == null) return;
                _selected = entry;
                PlayerPrefs.SetString(PrefSelected, entry.id);
                PlayerPrefs.Save();
            }
            Changed?.Invoke();
        }

        public static void SelectOrAddCustom(ServerEntry entry)
        {
            if (entry == null || !entry.IsValid()) return;
            entry.custom = true;
            lock (_lock)
            {
                EnsureLoaded();
                var idx = _custom.FindIndex(s => s.id == entry.id);
                if (idx >= 0) _custom[idx] = entry;
                else _custom.Add(entry);
                SaveCustom();
                _selected = entry;
                PlayerPrefs.SetString(PrefSelected, entry.id);
                PlayerPrefs.Save();
            }
            Changed?.Invoke();
        }

        public static void UpdateEntry(ServerEntry entry)
        {
            if (entry == null || !entry.IsValid()) return;
            lock (_lock)
            {
                EnsureLoaded();
                var idx = _custom.FindIndex(s => s.id == entry.id);
                if (idx >= 0)
                {
                    _custom[idx] = entry;
                    SaveCustom();
                }
                else if (!entry.custom)
                {
                    // Builtin entries are read-only; promoted to a custom override keeps edits.
                    var copy = Copy(entry);
                    copy.custom = true;
                    copy.editable = true;
                    _custom.Add(copy);
                    SaveCustom();
                    entry = copy;
                }
                if (_selected != null && _selected.id == entry.id) _selected = entry;
            }
            Changed?.Invoke();
        }

        public static void RemoveCustom(string id)
        {
            lock (_lock)
            {
                EnsureLoaded();
                var idx = _custom.FindIndex(s => s.id == id);
                if (idx < 0) return;
                _custom.RemoveAt(idx);
                SaveCustom();
                if (_selected != null && _selected.id == id)
                {
                    _selected = _builtin.Find(b => b.id == id) ?? (_builtin.Count > 0 ? _builtin[0] : null);
                    if (_selected != null) PlayerPrefs.SetString(PrefSelected, _selected.id);
                    PlayerPrefs.Save();
                }
            }
            Changed?.Invoke();
        }

        static void EnsureLoaded()
        {
            if (_builtin != null) return;

            _builtin = LoadBuiltin();
            _custom = LoadCustom();

            string selectedId = PlayerPrefs.GetString(PrefSelected, "");
            var entry = _custom.Find(s => s.id == selectedId) ?? _builtin.Find(s => s.id == selectedId);
            if (entry == null && _builtin.Count > 0) entry = _builtin[0];
            _selected = entry;
        }

        static List<ServerEntry> LoadBuiltin()
        {
            var fallback = new List<ServerEntry>
            {
                new ServerEntry
                {
                    id = Lro3Id,
                    name = "Lro3 — Lagnarok Online",
                    webBase = "https://lagnarok.online",
                    httpPort = 5380,
                    microGatePort = 20000,
                    gameGatePort = 33100,
                    version = "official-140104",
                    editable = false,
                    custom = false
                },
                new ServerEntry
                {
                    id = DawnId,
                    name = "DawnRO3 — The New Beginning",
                    webBase = "https://dawnro3.com",
                    httpPort = 5380,
                    microGatePort = 20000,
                    gameGatePort = 33100,
                    version = "Genesis (RO3Emu)",
                    editable = true,
                    custom = false
                },
                new ServerEntry
                {
                    id = ChroniclesId,
                    name = "Chronicles RO",
                    webBase = "http://89.117.75.68",
                    httpPort = 5380,
                    microGatePort = 20000,
                    gameGatePort = 33100,
                    version = "RO3Emu",
                    editable = true,
                    custom = false
                }
            };

            var asset = Resources.Load<TextAsset>("Ro3Servers");
            if (asset == null || string.IsNullOrEmpty(asset.text)) return fallback;
            try
            {
                var list = JsonUtility.FromJson<ServerList>(asset.text);
                if (list != null && list.servers != null)
                {
                    for (int i = list.servers.Count - 1; i >= 0; i--)
                        if (list.servers[i] == null || !list.servers[i].IsValid())
                            list.servers.RemoveAt(i);
                    if (list.servers.Count > 0) return list.servers;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Ro3Ios.Servers] Ro3Servers.json invalid, using defaults: " + ex.Message);
            }
            return fallback;
        }

        static List<ServerEntry> LoadCustom()
        {
            var result = new List<ServerEntry>();
            try
            {
                string path = CustomPath();
                if (!File.Exists(path)) return result;
                var list = JsonUtility.FromJson<ServerList>(File.ReadAllText(path));
                if (list?.servers == null) return result;
                foreach (var s in list.servers)
                {
                    if (s == null || !s.IsValid()) continue;
                    s.custom = true;
                    result.Add(s);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Ro3Ios.Servers] custom-servers.json unreadable: " + ex.Message);
            }
            return result;
        }

        static void SaveCustom()
        {
            try
            {
                var list = new ServerList { servers = _custom };
                Directory.CreateDirectory(Path.GetDirectoryName(CustomPath()));
                File.WriteAllText(CustomPath(), JsonUtility.ToJson(list, true));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Ro3Ios.Servers] failed to save custom servers: " + ex.Message);
            }
        }

        static string CustomPath()
        {
            return Path.Combine(Application.persistentDataPath, CustomFileName);
        }

        internal static void ResetForTests()
        {
            lock (_lock)
            {
                _builtin = null;
                _custom = null;
                _selected = null;
            }
        }

        internal static void SetBuiltinForTests(List<ServerEntry> entries)
        {
            lock (_lock)
            {
                _builtin = entries;
                _custom = new List<ServerEntry>();
                _selected = entries != null && entries.Count > 0 ? entries[0] : null;
            }
        }

        internal static void AssignSelectedForTests(ServerEntry entry)
        {
            lock (_lock) { _selected = entry; }
        }

        internal static ServerEntry Copy(ServerEntry s)
        {
            return new ServerEntry
            {
                id = s.id,
                name = s.name,
                webBase = s.webBase,
                httpPort = s.httpPort,
                microGatePort = s.microGatePort,
                gameGatePort = s.gameGatePort,
                version = s.version,
                editable = s.editable,
                custom = s.custom
            };
        }
    }
}
