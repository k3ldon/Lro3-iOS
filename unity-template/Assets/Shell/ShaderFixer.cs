using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Ro3Ios.Shell
{
    public class ShaderFixer : MonoBehaviour
    {
        private static bool _installed;
        private readonly Dictionary<string, Shader> _ours = new Dictionary<string, Shader>();
        private readonly HashSet<string> _reported = new HashSet<string>();
        private readonly HashSet<string> _errorMaterials = new HashSet<string>();
        private readonly HashSet<string> _lateReported = new HashSet<string>();
        private readonly Dictionary<int, Shader> _fine = new Dictionary<int, Shader>();
        private int _scans;
        private Shader _fallback, _fallback3D, _invisible;
        private float _next;

        private static readonly Type CameraData = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
        private static readonly PropertyInfo RenderPost = CameraData?.GetProperty("renderPostProcessing");

        public static void Install()
        {
            if (_installed) return;
            _installed = true;

            var go = new GameObject("Ro3ShaderFixer");
            DontDestroyOnLoad(go);
            go.AddComponent<ShaderFixer>();
        }

        private void Awake()
        {
            foreach (var s in Resources.LoadAll<Shader>("Ro3Shaders"))
            {
                if (s != null && !_ours.ContainsKey(s.name))
                    _ours[s.name] = s;
            }

            _fallback = Shader.Find("Hidden/Ro3Ios/Fallback") ?? Shader.Find("UI/Default");
            _fallback3D = Shader.Find("Hidden/Ro3Ios/Fallback3D") ?? _fallback;
            _invisible = Shader.Find("Hidden/Ro3Ios/Invisible") ?? _fallback;

            Ro3Ios.Hooks.Materials.Remap = Replacement;
            Ro3Ios.Hooks.Materials.Fix = Fix;
            Ro3Ios.Hooks.Materials.FixPipelineAsset(GraphicsSettings.renderPipelineAsset);
            SceneManager.sceneLoaded += OnSceneLoaded;

            Debug.Log($"[Ro3Ios.ShaderFixer] {_ours.Count} replacement shaders loaded; Metal material hooks + post-processing guard installed");
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Ro3Ios.Hooks.Materials.FixPipelineAsset(GraphicsSettings.renderPipelineAsset);
            DisablePostProcessing();

            if (RenderSettings.skybox != null && RenderSettings.skybox.shader != null &&
                (!RenderSettings.skybox.shader.isSupported || RenderSettings.skybox.shader.name == "Hidden/InternalErrorShader"))
            {
                RenderSettings.skybox = null;
            }

            foreach (var cam in Camera.allCameras)
            {
                if (cam != null && cam.clearFlags == CameraClearFlags.Skybox)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = new Color(0.08f, 0.14f, 0.24f, 1f);
                }
            }

            foreach (var mat in Resources.FindObjectsOfTypeAll<Material>())
            {
                Fix(mat, late: false);
            }
        }

        private static void DisablePostProcessing()
        {
            if (RenderPost == null) return;
            foreach (var cam in Camera.allCameras)
            {
                if (cam == null) continue;
                var data = cam.GetComponent(CameraData);
                if (data != null && (bool)RenderPost.GetValue(data))
                {
                    RenderPost.SetValue(data, false);
                }
            }
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup < _next) return;
            _next = Time.realtimeSinceStartup + 1f;
            DisablePostProcessing();
            _scans++;
            var materials = Resources.FindObjectsOfTypeAll<Material>();
            foreach (var material in materials) Fix(material, late: true);
        }

        private Shader Replacement(Shader shader)
        {
            if (shader == null) return null;
            var name = shader.name;
            if (_ours.TryGetValue(name, out var own)) return own;
            if (name.StartsWith("Soft Mask/") && _ours.TryGetValue(name.Substring("Soft Mask/".Length), out own)) return own;
            if (shader.isSupported && name != "Hidden/InternalErrorShader") return null;
            if (IsFullScreen(name)) return null;
            var kind = Classify(name);
            return kind == Kind.Invisible ? _invisible : kind == Kind.Opaque ? _fallback3D : _fallback;
        }

        internal static bool IsFullScreen(string name) =>
            name != "Hidden/InternalErrorShader"
            && ((name.StartsWith("Hidden/") && !name.Contains("UI")) || name.StartsWith("PostFX/")
                || (name.StartsWith("Universal Render Pipeline/") && !name.Contains("/Particles/") && !name.Contains("/Autodesk Interactive/"))
                || name.StartsWith("Jaihk662/OSP/") || name.StartsWith("ROMeta/URP/"));

        private enum Kind { Invisible, Opaque, Ui }

        private static Kind Classify(string name)
        {
            if (name.Contains("Outline") || name.Contains("Shadow") || name.Contains("LightDepth") || name.Contains("/HUD/")) return Kind.Invisible;
            if (name.StartsWith("Base/") || name.StartsWith("RO/Model") || name.StartsWith("ROMeta/3DCharacter") || name.StartsWith("RoMeta/Scene")
                || name.StartsWith("Shader Graphs/") || name.StartsWith("GPUDrivenTerrain") || name.StartsWith("GPUSkinning")
                || name.StartsWith("HappyEngine/DOTSAnimation") || name.StartsWith("Custom/Water") || name.Contains("/Autodesk Interactive/"))
                return Kind.Opaque;
            return Kind.Ui;
        }

        private void Fix(Material material) => Fix(material, late: false);

        private void Fix(Material material, bool late)
        {
            if (material == null) return;
            var shader = material.shader;
            if (shader == null || shader == _fallback || shader == _fallback3D || shader == _invisible) return;

            int id = material.GetInstanceID();
            if (!late && _fine.TryGetValue(id, out var fineShader) && fineShader == shader) return;

            var name = shader.name;
            bool own = _ours.TryGetValue(name, out var replacement)
                || (name.StartsWith("Soft Mask/") && _ours.TryGetValue(name.Substring("Soft Mask/".Length), out replacement));

            if ((own && shader == replacement) || (!own && shader.isSupported && name != "Hidden/InternalErrorShader"))
            {
                _fine[id] = shader;
                return;
            }

            bool fallbackOk = !own && !IsFullScreen(name);
            var kind = Classify(name);
            if (own)
            {
                material.shader = replacement;
            }
            else if (fallbackOk)
            {
                int queue = material.renderQueue;
                material.shader = kind == Kind.Invisible ? _invisible : kind == Kind.Opaque ? _fallback3D : _fallback;
                if (kind == Kind.Ui && queue < 2450) queue = 3000;
                material.renderQueue = queue;
            }

            if (name == "Hidden/InternalErrorShader" && _errorMaterials.Add(id.ToString()) && _errorMaterials.Count <= 20)
            {
                Debug.Log($"[Ro3Ios.ShaderFixer] error-shader material '{material.name}' -> {(kind)} stand-in");
            }
            if (_reported.Add(name))
            {
                Debug.Log($"[Ro3Ios.ShaderFixer] shader {name} -> {(own ? "port build" : fallbackOk ? kind + " stand-in" : "left unsupported (full-screen)")}");
            }
        }
    }
}
