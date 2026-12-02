using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace Ro3Ios.Shell
{
    public class UiDump : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var go = new GameObject("Ro3UiDump");
            DontDestroyOnLoad(go);
            go.AddComponent<UiDump>();
        }

        private static readonly float[] Times = { 12, 25, 60, 120 };
        private float _start;
        private int _done;
        private bool _firstGraphicsDumped;
        private float _nextTrigger;
        private float _sceneDumpAt = -1f;
        private string _lastScene = "";

        private void Start()
        {
            _start = Time.realtimeSinceStartup;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            _lastScene = scene.name;
            _sceneDumpAt = Time.realtimeSinceStartup + 5f;
        }

        private void Update()
        {
            float t = Time.realtimeSinceStartup - _start;
            if (_done < Times.Length && t > Times[_done])
            {
                _done++;
                Dump();
                if (!_firstGraphicsDumped)
                {
                    _firstGraphicsDumped = true;
                    DumpGraphics();
                }
            }
            if (_sceneDumpAt > 0 && Time.realtimeSinceStartup >= _sceneDumpAt)
            {
                _sceneDumpAt = -1f;
                Debug.Log($"[Ro3Ios] post-sceneLoaded UiDump ({_lastScene}):");
                Dump();
                DumpMainHudRects();
            }
            if (Time.realtimeSinceStartup < _nextTrigger) return;
            _nextTrigger = Time.realtimeSinceStartup + 2;
            var trigger = System.IO.Path.Combine(Application.persistentDataPath, "ui-dump");
            if (!System.IO.File.Exists(trigger)) return;
            try { System.IO.File.Delete(trigger); } catch (Exception) { }
            DumpGraphics();
        }

        private static void DumpGraphics()
        {
            var graphic = Type.GetType("UnityEngine.UI.Graphic, UnityEngine.UI");
            if (graphic == null) return;
            var forRendering = graphic.GetProperty("materialForRendering");
            var mainTexture = graphic.GetProperty("mainTexture");
            var raycast = graphic.GetProperty("raycastTarget");
            var color = graphic.GetProperty("color");
            var all = FindObjectsOfType(graphic).Cast<Component>().ToArray();
            Debug.Log($"[Ro3Ios] ui graphics: {all.Length} active, screen {Screen.width}x{Screen.height}");
            foreach (var g in all.Take(60))
            {
                var m = forRendering.GetValue(g) as Material;
                var tex = mainTexture.GetValue(g) as Texture;
                var cr = g.GetComponent<CanvasRenderer>();
                var rect = ((RectTransform)g.transform).rect;
                var game = !m ? "-"
                    : ShaderFixer.OriginalShader.TryGetValue(m.GetInstanceID(), out var original) ? original
                    : ShaderFixer.OriginalShaderByName.TryGetValue(m.name.Replace(" (Instance)", ""), out original) ? original + " (by name)" : "-";
                string F(string p) => m && m.HasProperty(p) ? m.GetFloat(p).ToString("0") : "-";
                Debug.Log($"[Ro3Ios] ui graphic {g.GetType().Name} '{FullPath(g.transform)}' size={rect.width:0}x{rect.height:0} "
                    + $"color={color.GetValue(g)} alpha={(cr ? cr.GetInheritedAlpha() : -1):0.##} culled={(cr && cr.cull)} ray={raycast.GetValue(g)} "
                    + $"rectClip={(cr && cr.hasRectClipping)} stencil={F("_Stencil")}/{F("_StencilComp")}/{F("_StencilOp")}/{F("_ColorMask")} masks=[{Masks(g.transform)}] "
                    + $"shader={(m && m.shader ? m.shader.name : "none")} game={game} queue={(m ? m.renderQueue : 0)} mat='{(m ? m.name : "none")}' "
                    + $"tex={(tex ? $"{tex.name} {tex.width}x{tex.height}{(tex is RenderTexture rt ? " " + rt.graphicsFormat : "")}" : "none")}");
            }
            DumpCameras();
        }

        private static readonly Type CameraData = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");

        private static void DumpCameras()
        {
            foreach (var cam in Resources.FindObjectsOfTypeAll<Camera>())
            {
                if (!cam.gameObject.scene.IsValid()) continue;
                var data = CameraData != null ? cam.GetComponent(CameraData) : null;
                string P(string n) => data != null ? CameraData.GetProperty(n)?.GetValue(data)?.ToString() ?? "-" : "-";
                var rt = cam.targetTexture;
                Debug.Log($"[Ro3Ios] ui camera '{FullPath(cam.transform)}' enabled={cam.enabled} active={cam.gameObject.activeInHierarchy} "
                    + $"rt={(rt ? $"{rt.name} {rt.graphicsFormat}" : "screen")} clear={cam.clearFlags} bg={cam.backgroundColor} mask=0x{cam.cullingMask:X} "
                    + $"hdr={cam.allowHDR} type={P("renderType")} post={P("renderPostProcessing")} depthTex={P("requiresDepthTexture")} colorTex={P("requiresColorTexture")}");
                if (cam.enabled && cam.gameObject.activeInHierarchy) LogRendererFeatures(cam);
            }
            DumpInput();
        }

        private static void DumpInput()
        {
            var esType = Type.GetType("UnityEngine.EventSystems.EventSystem, UnityEngine.UI");
            if (esType != null)
            {
                var allEs = Resources.FindObjectsOfTypeAll(esType);
                var cur = esType.GetProperty("current")?.GetValue(null) as UnityEngine.Object;
                var mod = cur != null ? esType.GetProperty("currentInputModule")?.GetValue(cur) as UnityEngine.Object : null;
                Debug.Log($"[Ro3Ios] input EventSystem: current='{(cur ? cur.name : "null")}' module='{(mod ? mod.GetType().Name : "null")}' totalInMem={(allEs != null ? allEs.Length : 0)}");
            }
            var isType = Type.GetType("UnityEngine.InputSystem.InputSystem, Unity.InputSystem");
            if (isType != null)
            {
                var devs = isType.GetProperty("devices")?.GetValue(null) as System.Collections.IEnumerable;
                var list = new System.Collections.Generic.List<string>();
                if (devs != null)
                    foreach (var d in devs)
                    {
                        var name = d.GetType().GetProperty("name")?.GetValue(d);
                        var enabled = d.GetType().GetProperty("enabled")?.GetValue(d);
                        list.Add($"{name}(enabled={enabled})");
                    }
                Debug.Log($"[Ro3Ios] input InputSystem.devices=[{string.Join(", ", list)}] touchSupported={Input.touchSupported}");
            }
            long allocMb = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
            long resMb = UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / (1024 * 1024);
            Debug.Log($"[Ro3Ios] memory: unityAlloc={allocMb} MB unityReserved={resMb} MB");
        }

        private static void LogRendererFeatures(Camera cam)
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var data = CameraData != null ? cam.GetComponent(CameraData) : null;
            var renderer = data != null ? CameraData.GetProperty("scriptableRenderer", any)?.GetValue(data) : null;
            if (renderer == null) { Debug.Log("[Ro3Ios] ui camera-features: no renderer"); return; }
            var list = renderer.GetType().GetProperty("rendererFeatures", any)?.GetValue(renderer) as System.Collections.IList;
            var sb = new StringBuilder($"[Ro3Ios] ui camera-features {renderer.GetType().Name}:");
            if (list != null)
                foreach (var f in list)
                    if (f is ScriptableObject so) sb.Append($" {so.GetType().Name}('{so.name}' active={f.GetType().GetProperty("isActive")?.GetValue(f)})");
            Debug.Log(sb.ToString());
        }

        private static string Masks(Transform t)
        {
            var found = new System.Collections.Generic.List<string>();
            for (var p = t; p != null; p = p.parent)
                foreach (var c in p.GetComponents<Component>())
                    if (c != null && c.GetType().Name.Contains("Mask")) found.Add($"{c.GetType().Name}@{p.name}{(c is Behaviour b && !b.enabled ? "(off)" : "")}");
            return string.Join(",", found);
        }

        private static string FullPath(Transform t)
        {
            var path = t.name;
            for (var p = t.parent; p != null && path.Length < 300; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        private static void Dump()
        {
            var stand = Resources.FindObjectsOfTypeAll<Material>().Where(m => m && m.shader && m.shader.name == "Hidden/Ro3Ios/Fallback3D").ToArray();
            Debug.Log($"[Ro3Ios] 3D dump: {stand.Length} stand-in materials");
            var byOrig = stand
                .GroupBy(m => ShaderFixer.OriginalShader.TryGetValue(m.GetInstanceID(), out var os) ? os : ShaderFixer.OriginalShaderByName.TryGetValue(m.name.Replace(" (Instance)", ""), out os) ? os : "?")
                .OrderByDescending(g => g.Count())
                .Take(25)
                .Select(g => $"  {g.Count(),4} x {g.Key} (e.g. {g.First().name})");
            if (stand.Length > 0)
                Debug.Log("[Ro3Ios] 3D stand-in original shaders:\n" + string.Join("\n", byOrig));
            foreach (var m in stand.Where(m => !m.name.StartsWith("Model_")).GroupBy(m => m.name).Select(g => g.First()).Take(20))
            {
                string Tex(string n)
                {
                    var t = m.GetTexture(n);
                    return t ? $"{n}={t.name} {(t is Texture2D t2 ? t2.format.ToString() : t.GetType().Name)} {t.width}x{t.height}" : null;
                }
                var texs = m.GetTexturePropertyNames().Select(Tex).Where(s => s != null).Take(5);
                Debug.Log($"[Ro3Ios] 3D mat {m.name} queue={m.renderQueue} tex=[{string.Join("; ", texs)}]");
            }

            DumpCharactersAndBrg();

            var tmp = Type.GetType("TMPro.TMP_Text, Unity.TextMeshPro");
            var graphic = Type.GetType("UnityEngine.UI.Graphic, UnityEngine.UI");
            if (tmp != null)
            {
                var texts = FindObjectsOfType(tmp);
                var sb = new StringBuilder($"[Ro3Ios] UI dump: {texts.Length} active TMP texts\n");
                foreach (var o in texts.Take(30))
                {
                    var text = tmp.GetProperty("text")?.GetValue(o) as string;
                    var font = tmp.GetProperty("font")?.GetValue(o) as UnityEngine.Object;
                    var mat = tmp.GetProperty("fontSharedMaterial")?.GetValue(o) as Material;
                    var shader = mat != null ? mat.shader : null;
                    sb.AppendLine($"  '{Trim(text)}' font={(font ? font.name : "null")} shader={(shader ? shader.name : "null")} supported={(shader ? shader.isSupported : false)} path={Path(((Component)o).transform)}");
                }
                Debug.Log(sb.ToString());
            }
            var renderers = FindObjectsOfType<Renderer>();
            var byShader = renderers.GroupBy(r => r.sharedMaterial && r.sharedMaterial.shader ? r.sharedMaterial.shader.name : "no material")
                .OrderByDescending(g => g.Count()).Take(25)
                .Select(g => $"  {g.Count(),4} ({g.Count(r => r.enabled && r.gameObject.activeInHierarchy)} on) x {g.Key}");
            Debug.Log($"[Ro3Ios] scene dump: {renderers.Length} renderers\n" + string.Join("\n", byShader));
            if (graphic != null)
            {
                var groups = FindObjectsOfType(graphic).Cast<Component>()
                    .GroupBy(g => { var m = graphic.GetProperty("materialForRendering")?.GetValue(g) as Material; return m && m.shader ? $"{m.shader.name} supported={m.shader.isSupported}" : "no material"; })
                    .Select(g => $"  {g.Count(),4} x {g.Key} ({g.First().GetType().Name})");
                Debug.Log("[Ro3Ios] UI dump: graphics by shader\n" + string.Join("\n", groups));
            }
        }

        private static void DumpCharactersAndBrg()
        {
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            try
            {
                var smrs = FindObjectsOfType<SkinnedMeshRenderer>();
                Debug.Log($"[Ro3Ios] SkinnedMeshRenderers: {smrs.Length}");
                foreach (var smr in smrs.Take(25))
                {
                    var m = smr.sharedMaterial;
                    string orig = m && ShaderFixer.OriginalShader.TryGetValue(m.GetInstanceID(), out var o) ? o : "-";
                    string sh = m && m.shader ? m.shader.name : "none";
                    string kw = m ? string.Join(",", m.shaderKeywords) : "";
                    Debug.Log($"[Ro3Ios] SMR '{FullPath(smr.transform)}' on={smr.enabled && smr.gameObject.activeInHierarchy} mat='{(m ? m.name : "none")}' sh={sh} orig={orig} kw=[{kw}]");
                }

                // Inspect local player / dots character renderers via DOTSAnimationManager.Instance.proxyInfos
                var dotsMgrType = Type.GetType("HappyEngine.DOTSAnimation.DOTSAnimationManager, Happyengine.DOTSAnimation.Runtime");
                var dotsMgr = dotsMgrType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                var proxyDict = dotsMgr != null ? dotsMgrType.GetField("proxyInfos", any)?.GetValue(dotsMgr) as System.Collections.IDictionary : null;
                if (proxyDict != null)
                {
                    int printed = 0;
                    var summary = new System.Collections.Generic.Dictionary<string, int>();
                    foreach (var pInfo in proxyDict.Values)
                    {
                        var proxy = pInfo.GetType().GetProperty("Proxy", any)?.GetValue(pInfo) ?? pInfo.GetType().GetField("Proxy", any)?.GetValue(pInfo);
                        if (proxy == null) continue;
                        var pRend = proxy.GetType().GetProperty("Renderer", any)?.GetValue(proxy);
                        var mr = pRend?.GetType().GetProperty("MeshRenderer", any)?.GetValue(pRend) as MeshRenderer;
                        if (mr == null) continue;
                        var m = mr.sharedMaterial;
                        string sh = m && m.shader ? m.shader.name : "none";
                        string orig = m && ShaderFixer.OriginalShader.TryGetValue(m.GetInstanceID(), out var o) ? o : "-";
                        string k = $"{sh} <- {orig} (on={mr.enabled && mr.gameObject.activeInHierarchy})";
                        summary[k] = (summary.TryGetValue(k, out var c) ? c : 0) + 1;
                        if (printed < 12)
                        {
                            printed++;
                            string kw = m ? string.Join(",", m.shaderKeywords) : "";
                            var t0 = m && m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : (m && m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null);
                            Debug.Log($"[Ro3Ios] DOTS '{FullPath(mr.transform)}' on={mr.enabled && mr.gameObject.activeInHierarchy} mat='{(m ? m.name : "none")}' sh={sh} orig={orig} tex={(t0 ? t0.name : "none")} kw=[{kw}]");
                        }
                    }
                    Debug.Log($"[Ro3Ios] DOTS proxy summary ({((ICollection)proxyDict).Count} proxies):\n" +
                              string.Join("\n", summary.Select(kv => $"  {kv.Value,4} x {kv.Key}")));
                }

                // Inspect BatchRendererGroup / Subscene MaterialManager & GrassRenderer via WorldStreamFacade.Instance.World.SubsceneManager
                var wsType = Type.GetType("HappyEngine.WorldStream.WorldStreamTool.WorldStreamFacade, Happyengine.WorldStream.Runtime");
                var ws = wsType?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                var world = ws != null ? wsType.GetProperty("World", any)?.GetValue(ws) : null;
                var sm = world != null ? world.GetType().GetProperty("SubsceneManager", any)?.GetValue(world) : null;
                if (sm != null)
                {
                    var sr = sm.GetType().GetProperty("Renderer", any)?.GetValue(sm);
                    var mm = sr?.GetType().GetProperty("MaterialManager", any)?.GetValue(sr);
                    var dict = mm?.GetType().GetField("_materialDict", any)?.GetValue(mm) as System.Collections.IDictionary;
                    if (dict != null)
                    {
                        var groups = dict.Values.Cast<Material>().Where(m => m != null)
                            .GroupBy(m => $"{(m.shader ? m.shader.name : "null")} <- {(ShaderFixer.OriginalShader.TryGetValue(m.GetInstanceID(), out var o) ? o : "-")}")
                            .OrderByDescending(g => g.Count()).Take(30)
                            .Select(g => $"  {g.Count(),4} x {g.Key} (ex: {g.First().name})");
                        Debug.Log($"[Ro3Ios] BRG MaterialManager ({dict.Count} mats):\n" + string.Join("\n", groups));
                    }

                    var gr = sm.GetType().GetProperty("GrassRenderer", any)?.GetValue(sm);
                    if (gr?.GetType().GetField("_materials", any)?.GetValue(gr) is Material[] mats)
                    {
                        var summary = mats.Where(m => m != null).Select(m => $"{m.name}:{(m.shader ? m.shader.name : "null")}<-{(ShaderFixer.OriginalShader.TryGetValue(m.GetInstanceID(), out var o) ? o : "-")}");
                        Debug.Log($"[Ro3Ios] GrassRenderer mats ({mats.Length}): {string.Join(", ", summary.Take(15))}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Ro3Ios] DumpCharactersAndBrg err: " + ex.Message);
            }
        }

        private static void DumpMainHudRects()
        {
            var safe = GameObject.Find("GameMain/NodeRoot/UINode/UI_Sys_MainPanel(Clone)/Root/Group_MobileRoot_RTransform/UI_Sys_MainWidget(Clone)/Root/Group_SafeScreen");
            if (safe == null) return;
            var tl = safe.transform.Find("Transf_L");
            if (tl == null) return;
            var sb = new StringBuilder("[Ro3Ios] MainHUD Transf_L children:\n");
            foreach (Transform c in tl)
            {
                var rt = c as RectTransform;
                var corners = new Vector3[4];
                rt?.GetWorldCorners(corners);
                sb.AppendLine($"  {c.name} active={c.gameObject.activeInHierarchy} pos={rt?.anchoredPosition} size={rt?.rect.size} y=({corners[0].y:0.#}..{corners[1].y:0.#}) x=({corners[0].x:0.#}..{corners[2].x:0.#})");
            }
            Debug.Log(sb.ToString());
        }

        private static string Trim(string s) => s == null ? "null" : s.Length > 40 ? s.Substring(0, 40) + "..." : s.Replace("\n", " ");

        private static string Path(Transform t)
        {
            var p = t.name;
            for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }
    }
}
