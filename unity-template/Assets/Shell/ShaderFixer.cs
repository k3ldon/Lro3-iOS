using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ro3Ios.Shell
{
    public static class ShaderFixer
    {
        private static bool _installed;
        private static Shader _fallbackShader;
        private static readonly Type GraphicType = Type.GetType("UnityEngine.UI.Graphic, UnityEngine.UI");
        private static readonly System.Reflection.PropertyInfo GraphicMatProp = GraphicType?.GetProperty("material");

        public static void Install()
        {
            if (_installed) return;
            _installed = true;

            _fallbackShader = Shader.Find("Hidden/Ro3Ios/Fallback");
            if (_fallbackShader == null)
            {
                _fallbackShader = Shader.Find("UI/Default");
            }

            Ro3Ios.Hooks.Materials.Remap = RemapShader;
            Ro3Ios.Hooks.Materials.Fix = FixMaterial;
            SceneManager.sceneLoaded += OnSceneLoaded;

            Debug.Log("[Ro3Ios.ShaderFixer] Installed Metal shader fixer hook + sceneLoaded sweep");
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (RenderSettings.skybox != null && RenderSettings.skybox.shader != null &&
                (!RenderSettings.skybox.shader.isSupported || RenderSettings.skybox.shader.name == "Hidden/InternalErrorShader"))
            {
                RenderSettings.skybox = null;
                foreach (var cam in Camera.allCameras)
                {
                    if (cam != null && cam.clearFlags == CameraClearFlags.Skybox)
                    {
                        cam.clearFlags = CameraClearFlags.SolidColor;
                        cam.backgroundColor = new Color(0.04f, 0.05f, 0.08f, 1f);
                    }
                }
                Debug.Log($"[Ro3Ios.ShaderFixer] Cleared unsupported PC skybox in scene '{scene.name}'");
            }

            foreach (var root in scene.GetRootGameObjects())
            {
                if (root == null) continue;
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.sharedMaterials == null) continue;
                    foreach (var m in r.sharedMaterials) FixMaterial(m);
                }
                if (GraphicType != null && GraphicMatProp != null)
                {
                    foreach (var g in root.GetComponentsInChildren(GraphicType, true))
                    {
                        FixMaterial(GraphicMatProp.GetValue(g) as Material);
                    }
                }
            }
        }

        private static Shader RemapShader(Shader original)
        {
            if (original == null) return _fallbackShader;
            if (original.isSupported && original.name != "Hidden/InternalErrorShader") return original;
            return _fallbackShader;
        }

        private static void FixMaterial(Material mat)
        {
            if (mat == null) return;
            if (mat.shader == null || !mat.shader.isSupported || mat.shader.name == "Hidden/InternalErrorShader")
            {
                mat.shader = _fallbackShader;
            }
        }
    }
}
