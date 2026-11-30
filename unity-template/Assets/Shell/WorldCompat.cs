using System;
using System.Reflection;
using UnityEngine;

namespace Ro3Ios.Shell
{
    /// <summary>
    /// Switches the game's world renderer to CPU/mobile compatible paths on Apple Metal:
    /// disables D3D11 compute RawBufferUploader, enables WorldStreamFacade.CompatibleMode,
    /// fixes RoleShadowManager missing main camera, disables broken skybox, enforces 60 FPS
    /// and native full iPhone resolution, and enables depth/color textures for water shaders.
    /// </summary>
    public class WorldCompat : MonoBehaviour
    {
        private static readonly Color Sky = new Color(0.36f, 0.5f, 0.27f);
        private static readonly Color MenuSky = new Color(0.12f, 0.20f, 0.34f);
        private PropertyInfo _world;
        private static readonly Type CameraData = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
        private static readonly PropertyInfo RequiresDepth = CameraData?.GetProperty("requiresDepthTexture");
        private static readonly PropertyInfo RequiresColor = CameraData?.GetProperty("requiresColorTexture");
        private PropertyInfo _compatible;
        private object _facade;
        private float _next;

        private static readonly Type RoleShadows = Type.GetType("RoleShadowManager, Render");
        private static readonly FieldInfo RoleShadowCamera = RoleShadows?.GetField("m_kMainCamera", BindingFlags.NonPublic | BindingFlags.Instance);
        private float _nextRoleShadowCheck, _roleShadowFastUntil;
        private int _lastMainCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var go = new GameObject("Ro3WorldCompat");
            DontDestroyOnLoad(go);
            go.AddComponent<WorldCompat>();
        }

        private void Awake()
        {
            var uploader = Type.GetType("HappyEngine.CustomScene.Runtime.Rendering.RawBufferUploader, HappyEngine.CustomScene");
            var allow = uploader?.GetField("AllowRawBufferUploader", BindingFlags.Public | BindingFlags.Static);
            allow?.SetValue(null, false);

            var facade = Type.GetType("HappyEngine.WorldStream.WorldStreamTool.WorldStreamFacade, Happyengine.WorldStream.Runtime");
            _facade = facade?.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            _compatible = facade?.GetProperty("CompatibleMode");
            _world = facade?.GetProperty("World");

            Debug.Log($"[Ro3Ios.WorldCompat] raw uploader off={allow != null}, terrain CPU mode={_facade != null && _compatible != null}");

            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            Application.SetStackTraceLogType(LogType.Warning, StackTraceLogType.None);
            Application.SetStackTraceLogType(LogType.Error, StackTraceLogType.None);
        }

        private void ForceFullResolution()
        {
            int width = Display.main.systemWidth, height = Display.main.systemHeight;
            if (width > 0 && height > 0 && (Screen.width != width || Screen.height != height))
            {
                Screen.SetResolution(width, height, Screen.fullScreenMode);
            }
            var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var scale = pipeline?.GetType().GetProperty("renderScale");
            if (scale != null && scale.CanWrite && (float)scale.GetValue(pipeline) < 1f)
            {
                scale.SetValue(pipeline, 1f);
            }
        }

        private void FixRoleShadowCamera()
        {
            var main = Camera.main;
            if (RoleShadowCamera == null || main == null) return;
            float now = Time.realtimeSinceStartup;
            if (main.GetInstanceID() != _lastMainCamera)
            {
                _lastMainCamera = main.GetInstanceID();
                _roleShadowFastUntil = now + 10;
                _nextRoleShadowCheck = now;
            }
            if (now < _nextRoleShadowCheck) return;
            _nextRoleShadowCheck = now + (now < _roleShadowFastUntil ? 1 : 15);
            foreach (var manager in FindObjectsOfType(RoleShadows))
            {
                if ((RoleShadowCamera.GetValue(manager) as Camera) == null)
                {
                    RoleShadowCamera.SetValue(manager, main);
                }
            }
        }

        private void ForceTopQuality()
        {
            if (_facade == null) return;
            var type = _facade.GetType();
            int count = (int)(type.GetProperty("NumQualities")?.GetValue(_facade) ?? 0);
            int quality = (int)(type.GetProperty("Quality")?.GetValue(_facade) ?? 0);
            if (count <= 0 || quality >= count - 1) return;
            type.GetMethod("ChangeQuality")?.Invoke(_facade, new object[] { count - 1 });
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup < _next) return;
            _next = Time.realtimeSinceStartup + 1f;
            Periodic();
        }

        private void Periodic()
        {
            if (_facade != null && _compatible != null && !(bool)_compatible.GetValue(_facade))
                _compatible.SetValue(_facade, true);

            ForceTopQuality();
            FixRoleShadowCamera();
            ForceFullResolution();

            if (Application.targetFrameRate < 60)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = 60;
            }

            foreach (var cam in Camera.allCameras)
            {
                if (cam == null) continue;
                bool inWorld = _facade != null && _world?.GetValue(_facade) != null;
                if (cam.clearFlags == CameraClearFlags.Skybox || (cam.clearFlags == CameraClearFlags.SolidColor && cam.backgroundColor == (inWorld ? MenuSky : Sky)))
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = inWorld ? Sky : MenuSky;
                }

                if (CameraData == null || cam.cullingMask == 1 << 5 || cam.targetTexture != null) continue;
                var data = cam.GetComponent(CameraData);
                if (data == null) continue;
                if (!(bool)RequiresDepth.GetValue(data)) RequiresDepth.SetValue(data, true);
                if (!(bool)RequiresColor.GetValue(data)) RequiresColor.SetValue(data, true);
            }
        }
    }
}
