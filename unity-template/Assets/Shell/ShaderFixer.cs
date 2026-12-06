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
        internal static readonly Dictionary<int, string> OriginalShader = new Dictionary<int, string>();
        internal static readonly Dictionary<string, string> OriginalShaderByName = new Dictionary<string, string>();
        private readonly Dictionary<string, Shader> _ours = new Dictionary<string, Shader>();
        private readonly HashSet<string> _pcOnly = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _reported = new HashSet<string>();
        private readonly HashSet<string> _errorMaterials = new HashSet<string>();
        private readonly HashSet<string> _lateReported = new HashSet<string>();
        private readonly Dictionary<int, Shader> _fine = new Dictionary<int, Shader>();
        private int _scans;
        private Shader _fallback, _fallback3D, _invisible;
        private float _next;

        private static readonly Type CameraData = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
        private static readonly PropertyInfo RenderPost = CameraData?.GetProperty("renderPostProcessing");
        private static readonly PropertyInfo Antialiasing = CameraData?.GetProperty("antialiasing");
        private static readonly PropertyInfo Dithering = CameraData?.GetProperty("dithering");
        private static readonly Type UrpAssetType = Type.GetType("UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset, Unity.RenderPipelines.Universal.Runtime");
        private static readonly PropertyInfo UrpSupportsHdr = UrpAssetType?.GetProperty("supportsHDR");
        private static readonly PropertyInfo UrpRenderScale = UrpAssetType?.GetProperty("renderScale");
        private static readonly PropertyInfo UrpUpscaling = UrpAssetType?.GetProperty("upscalingFilter");
        private static readonly PropertyInfo UrpMsaa = UrpAssetType?.GetProperty("msaaSampleCount");
        private static int _lastSanitizedUrpId;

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
            if (_ours.TryGetValue("Base/ModelObjectAlphaSkin4", out var skin4))
            {
                foreach (var alias in new[]
                {
                    "Base/ModelObjectAlphaSkin", "Base/ModelObjectAlphaSkin2",
                    "GPUSkinning/GPUSkinning_Specular_Skin2", "GPUSkinning/GPUSkinning_Specular_Skin4",
                    "GPUSkinning/GPUSkinning_Unlit_Skin2", "GPUSkinning/GPUSkinning_Unlit_Skin4",
                })
                {
                    if (!_ours.ContainsKey(alias)) _ours[alias] = skin4;
                }
            }
            if (_ours.TryGetValue("ROMeta/3DCharacter/BattleBase", out var battleBase))
            {
                foreach (var alias in new[]
                {
                    "ROMeta/3DCharacter/BattleBaseSkin", "ROMeta/3DCharacter/BattleBaseSkin2", "ROMeta/3DCharacter/BattleBaseSkin4",
                })
                {
                    if (!_ours.ContainsKey(alias)) _ours[alias] = battleBase;
                }
            }
            if (_ours.TryGetValue("Spine/Blend Modes/Skeleton PMA Additive", out var spineAdd))
            {
                foreach (var alias in new[] { "Spine/SkeletonGraphic Additive", "Spine/SkeletonGraphic Screen" })
                    if (!_ours.ContainsKey(alias)) _ours[alias] = spineAdd;
            }
            if (_ours.TryGetValue("Spine/SkeletonGraphic", out var spineUi))
            {
                if (!_ours.ContainsKey("Spine/Skeleton")) _ours["Spine/Skeleton"] = spineUi;
            }
            if (_ours.TryGetValue("HappyEngine/UberFx/Indicator", out var indicator))
            {
                if (!_ours.ContainsKey("HappyEngine/UberFx/IndicatorAdditive")) _ours["HappyEngine/UberFx/IndicatorAdditive"] = indicator;
            }
            if (_ours.TryGetValue("Base/ModelObject", out var modelObject))
            {
                foreach (var alias in new[]
                {
                    "Base/ModelObjectSimple", "Base/ModelObjectNoFog", "Base/ModelObjectDissolve", "Base/ModelObjectEmission",
                })
                {
                    if (!_ours.ContainsKey(alias)) _ours[alias] = modelObject;
                }
            }
            if (_ours.TryGetValue("Base/ModelObjectAlpha", out var modelObjectAlpha))
            {
                foreach (var alias in new[]
                {
                    "Base/ModelObjectAlphaBlend", "Base/ModelObjectAlphaEmission", "Base/ModelObjectAlphaDissolve",
                })
                {
                    if (!_ours.ContainsKey(alias)) _ours[alias] = modelObjectAlpha;
                }
            }
            if (_ours.TryGetValue("UI/InGame/SkillIndicatorSimple", out var skillIndicator))
            {
                if (!_ours.ContainsKey("UI/InGame/SkillIndicatorCircle")) _ours["UI/InGame/SkillIndicatorCircle"] = skillIndicator;
            }
            if (_ours.TryGetValue("HappyEngine/UberFx/ParticleOpaque", out var particleOpaque))
            {
                if (!_ours.ContainsKey("HappyEngine/UberFx/ParticleTransparent")) _ours["HappyEngine/UberFx/ParticleTransparent"] = particleOpaque;
            }
            if (_ours.TryGetValue("Unlit/Texture", out var unlitTex))
            {
                foreach (var alias in new[]
                {
                    "AVProVideo/Unlit/Opaque (texture+color+fog+stereo support)",
                    "AVProVideo/Unlit/Transparent (texture+color+fog+stereo+alpha)",
                    "AVProVideo/Lit/Diffuse (texture+color+fog+stereo support)",
                })
                {
                    if (!_ours.ContainsKey(alias)) _ours[alias] = unlitTex;
                }
            }
            if (_ours.TryGetValue("Base/ModelUnlit", out var modelUnlit))
            {
                foreach (var alias in new[] { "Base/ModelUnlitCutoff", "Base/ModelUnlitLine" })
                    if (!_ours.ContainsKey(alias)) _ours[alias] = modelUnlit;
            }
            if (_ours.TryGetValue("Base/ModelObject", out modelObject))
            {
                if (!_ours.ContainsKey("Universal Render Pipeline/Autodesk Interactive/AutodeskInteractive"))
                    _ours["Universal Render Pipeline/Autodesk Interactive/AutodeskInteractive"] = modelObject;
            }
            if (_ours.TryGetValue("Base/ModelObjectAlpha", out modelObjectAlpha))
            {
                if (!_ours.ContainsKey("Universal Render Pipeline/Autodesk Interactive/AutodeskInteractiveMasked"))
                    _ours["Universal Render Pipeline/Autodesk Interactive/AutodeskInteractiveMasked"] = modelObjectAlpha;
            }
            if (_ours.TryGetValue("Base/ModelObjectAlphaBlend", out var modelObjectAlphaBlend))
            {
                if (!_ours.ContainsKey("Universal Render Pipeline/Autodesk Interactive/AutodeskInteractiveTransparent"))
                    _ours["Universal Render Pipeline/Autodesk Interactive/AutodeskInteractiveTransparent"] = modelObjectAlphaBlend;
            }
            var d3dList = Resources.Load<TextAsset>("Ro3D3DShaders");
            if (d3dList != null)
            {
                foreach (var line in d3dList.text.Split('\n'))
                {
                    var s = line.Trim();
                    if (s.Length > 0 && !s.StartsWith("#")) _pcOnly.Add(s);
                }
            }

            _fallback = Shader.Find("Hidden/Ro3Ios/Fallback") ?? Shader.Find("UI/Default");
            _fallback3D = Shader.Find("Hidden/Ro3Ios/Fallback3D") ?? _fallback;
            _invisible = Shader.Find("Hidden/Ro3Ios/Invisible") ?? _fallback;

            Ro3Ios.Hooks.Materials.Remap = Replacement;
            Ro3Ios.Hooks.Materials.Fix = Fix;
            Ro3Ios.Hooks.Materials.RecordOriginal = (m, orig) =>
            {
                if (m == null || string.IsNullOrEmpty(orig)) return;
                int id = m.GetInstanceID();
                if (!OriginalShader.ContainsKey(id)) OriginalShader[id] = orig;
            };
            Ro3Ios.Hooks.Materials.FixPipelineAsset(GraphicsSettings.renderPipelineAsset);
            SceneManager.sceneLoaded += OnSceneLoaded;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;

            Debug.Log($"[Ro3Ios.ShaderFixer] {_ours.Count} replacement shaders + {_pcOnly.Count} PC-only shader names loaded; Metal hooks installed");
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            SanitizePipelineAsset();
            SanitizeCamera(cam);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Ro3Ios.Hooks.Materials.FixPipelineAsset(GraphicsSettings.renderPipelineAsset);
            DisablePostProcessing();
            if (Time.frameCount > 300)
                Resources.UnloadUnusedAssets();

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

        private static void SanitizePipelineAsset()
        {
            var asset = GraphicsSettings.renderPipelineAsset;
            if (asset == null) return;
            if (UrpAssetType == null || !UrpAssetType.IsInstanceOfType(asset)) return;
            int id = asset.GetInstanceID();
            if (_lastSanitizedUrpId != id)
            {
                _lastSanitizedUrpId = id;
                Ro3Ios.Hooks.Materials.FixPipelineAsset(asset);
                Debug.Log("[Ro3Ios.ShaderFixer] Enforcing Metal-safe URP settings (HDR off, renderScale=1, no FSR/MSAA)");
            }
            if (UrpSupportsHdr != null && (bool)UrpSupportsHdr.GetValue(asset)) UrpSupportsHdr.SetValue(asset, false);
            if (UrpRenderScale != null && Math.Abs((float)UrpRenderScale.GetValue(asset) - 1f) > 0.01f) UrpRenderScale.SetValue(asset, 1f);
            if (UrpUpscaling != null && Convert.ToInt32(UrpUpscaling.GetValue(asset)) != 0) UrpUpscaling.SetValue(asset, Enum.ToObject(UrpUpscaling.PropertyType, 0));
            if (UrpMsaa != null && (int)UrpMsaa.GetValue(asset) != 1) UrpMsaa.SetValue(asset, 1);
        }

        private static void SanitizeCamera(Camera cam)
        {
            if (cam == null || CameraData == null) return;
            var data = cam.GetComponent(CameraData);
            if (data == null) return;
            if (RenderPost != null && (bool)RenderPost.GetValue(data)) RenderPost.SetValue(data, false);
            if (Antialiasing != null && Convert.ToInt32(Antialiasing.GetValue(data)) != 0) Antialiasing.SetValue(data, Enum.ToObject(Antialiasing.PropertyType, 0));
            if (Dithering != null && (bool)Dithering.GetValue(data)) Dithering.SetValue(data, false);
        }

        private static void DisablePostProcessing()
        {
            SanitizePipelineAsset();
            if (CameraData == null) return;
            foreach (var cam in Camera.allCameras)
                SanitizeCamera(cam);
        }

        private void LateUpdate()
        {
            DisablePostProcessing();
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup < _next) return;
            _next = Time.realtimeSinceStartup + 1f;
            DisablePostProcessing();
            Ro3Ios.Hooks.Materials.DisableBrokenFeaturesOnPipeline(GraphicsSettings.renderPipelineAsset);
            _scans++;
            var materials = Resources.FindObjectsOfTypeAll<Material>();
            foreach (var material in materials) Fix(material, late: true);
        }

        private bool IsPcOnly(string name)
        {
            if (_pcOnly.Contains(name)) return true;
            return name.StartsWith("Base/") || name.StartsWith("RO/") || name.StartsWith("ROMeta/") || name.StartsWith("RoMeta/")
                || name.StartsWith("Shader Graphs/") || name.StartsWith("GPUDrivenTerrain/") || name.StartsWith("GPUSkinning/")
                || name.StartsWith("HappyEngine/") || name.StartsWith("Happyengine/") || name.StartsWith("Custom/")
                || name.StartsWith("Spine/") || name.StartsWith("Soft Mask/") || name.StartsWith("TextMeshPro/")
                || name.StartsWith("Universal Render Pipeline/Lit") || name.StartsWith("Universal Render Pipeline/Terrain/")
                || name.StartsWith("Universal Render Pipeline/Nature/") || name.StartsWith("Universal Render Pipeline/2D/")
                || name.StartsWith("Universal Render Pipeline/Autodesk Interactive/")
                || name.StartsWith("Hidden/UI Default") || name.StartsWith("Hidden/TextCore/");
        }

        private Shader Replacement(Shader shader)
        {
            if (shader == null) return null;
            var name = shader.name;
            if (_ours.TryGetValue(name, out var own)) return own;
            if (name.StartsWith("Soft Mask/") && _ours.TryGetValue(name.Substring("Soft Mask/".Length), out own)) return own;
            if (shader.isSupported && name != "Hidden/InternalErrorShader" && !IsPcOnly(name)) return null;
            if (IsFullScreen(name)) return null;
            var kind = Classify(name);
            return kind == Kind.Invisible ? _invisible : kind == Kind.Opaque ? _fallback3D : _fallback;
        }

        internal static bool IsFullScreen(string name) =>
            name != "Hidden/InternalErrorShader"
            && !name.StartsWith("Hidden/VideoDecode")
            && ((name.StartsWith("Hidden/") && !name.Contains("UI")) || name.StartsWith("PostFX/")
                || (name.StartsWith("Universal Render Pipeline/") && !name.Contains("/Particles/") && !name.Contains("/Autodesk Interactive/"))
                || name.StartsWith("Jaihk662/OSP/") || name.StartsWith("ROMeta/URP/"));

        private enum Kind { Invisible, Opaque, Ui }

        private static Kind Classify(string name)
        {
            if (name.StartsWith("AVProVideo/") || name.StartsWith("Hidden/VideoDecode")) return Kind.Invisible;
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

            if ((own && shader == replacement) || (!own && shader.isSupported && name != "Hidden/InternalErrorShader" && !IsPcOnly(name)))
            {
                _fine[id] = shader;
                return;
            }

            if (!OriginalShader.ContainsKey(id)) OriginalShader[id] = name;
            OriginalShaderByName[material.name.Replace(" (Instance)", "")] = name;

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
