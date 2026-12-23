using System;
using System.Reflection;
using UnityEngine;

namespace Ro3Ios.Shell
{
    public class GameInit : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            RemoteLogger.Init();
            Ro3Startup.ConfigureEnginePaths();

            // Direct game launch: if local game files are already present and verified in Documents,
            // start the game immediately without showing the updater screen or waiting for buttons.
            try
            {
                string statePath = System.IO.Path.Combine(Application.persistentDataPath, ".ro3patch", "state.json");
                if (System.IO.File.Exists(statePath))
                {
                    string json = System.IO.File.ReadAllText(statePath);
                    if (json.Contains("\"complete\": true") || json.Contains("\"complete\":true"))
                    {
                        Debug.Log("[Ro3Ios.GameInit] Local game files are 100% complete and verified. Launching game directly into server!");
                        StartGame();
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Ro3Ios.GameInit] State check: " + ex.Message);
            }

            var updater = Type.GetType("Ro3Ios.Updater.UpdateScreen, Ro3Ios.Shell")
                       ?? Type.GetType("Ro3Ios.Updater.UpdateScreen");
            if (updater != null)
            {
                var screen = new GameObject("Updater").AddComponent(updater);
                updater.GetField("OnReady")?.SetValue(screen, (Action)StartGame);
            }
            else
            {
                StartGame();
            }
        }

        public static void StartGame()
        {
            Debug.Log("[Ro3Ios.GameInit] Initializing iOS subsystems...");

            PlayerPrefs.SetInt("Ro3Emu.GraphicsPreset", 0);
            InitTextMeshPro();
            InitUIAnimationSettings();
            ShaderFixer.Install();
            Ro3Ios.Hooks.ServerPickerOverlay.Install();

            var eventSystem = Type.GetType("UnityEngine.EventSystems.EventSystem, UnityEngine.UI");
            var inputModule = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem")
                ?? Type.GetType("UnityEngine.EventSystems.StandaloneInputModule, UnityEngine.UI");

            if (eventSystem != null && UnityEngine.Object.FindObjectOfType(eventSystem) == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent(eventSystem);
                if (inputModule != null) es.AddComponent(inputModule);
                UnityEngine.Object.DontDestroyOnLoad(es);
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, __) =>
                {
                    if (es == null) return;
                    var all = UnityEngine.Object.FindObjectsOfType(eventSystem);
                    if (all != null && all.Length > 1)
                    {
                        UnityEngine.Object.Destroy(es);
                        Debug.Log("[Ro3Ios.GameInit] Removed bootstrap EventSystem in favor of scene EventSystem");
                    }
                };
            }

            Debug.Log("[Ro3Ios] Starting game: creating Startup GameObject with Ro3Startup component");
            new GameObject("Startup").AddComponent<Ro3Startup>();
        }

        private static void InitTextMeshPro()
        {
            try
            {
                var settingsType = Type.GetType("TMPro.TMP_Settings, Unity.TextMeshPro");
                var styleSheetType = Type.GetType("TMPro.TMP_StyleSheet, Unity.TextMeshPro");
                if (settingsType == null) return;

                var instField = settingsType.GetField("s_Instance", BindingFlags.NonPublic | BindingFlags.Static);
                if (instField?.GetValue(null) != null) return;

                var loaded = Resources.Load("TMP Settings");
                if (loaded != null)
                {
                    instField?.SetValue(null, loaded);
                    return;
                }

                var settings = ScriptableObject.CreateInstance(settingsType);
                UnityEngine.Object.DontDestroyOnLoad(settings);

                void SetField(string name, object val) =>
                    settingsType.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(settings, val);

                SetField("m_enableWordWrapping", true);
                SetField("m_enableKerning", true);
                SetField("m_enableParseEscapeCharacters", true);
                SetField("m_EnableRaycastTarget", true);
                SetField("m_GetFontFeaturesAtRuntime", true);
                SetField("m_warningsDisabled", true);
                SetField("m_defaultFontSize", 36f);
                SetField("m_defaultAutoSizeMinRatio", 0.5f);
                SetField("m_defaultAutoSizeMaxRatio", 1.5f);
                SetField("m_defaultTextMeshProTextContainerSize", new Vector2(20f, 5f));
                SetField("m_defaultTextMeshProUITextContainerSize", new Vector2(200f, 50f));
                SetField("m_defaultFontAssetPath", "Fonts & Materials/");
                SetField("m_defaultSpriteAssetPath", "Sprite Assets/");
                SetField("m_StyleSheetsResourcePath", "Style Sheets/");
                SetField("m_defaultColorGradientPresetsPath", "Color Gradient Presets/");

                var lead = Resources.Load<TextAsset>("LineBreaking Leading Characters");
                var follow = Resources.Load<TextAsset>("LineBreaking Following Characters");
                if (lead != null) SetField("m_leadingCharacters", lead);
                if (follow != null) SetField("m_followingCharacters", follow);

                if (styleSheetType != null)
                {
                    var sheet = ScriptableObject.CreateInstance(styleSheetType);
                    UnityEngine.Object.DontDestroyOnLoad(sheet);
                    styleSheetType.GetMethod("RefreshStyles", BindingFlags.Public | BindingFlags.Instance)?.Invoke(sheet, null);
                    SetField("m_defaultStyleSheet", sheet);
                }

                var fontType = Type.GetType("TMPro.TMP_FontAsset, Unity.TextMeshPro");
                var createFont = fontType?.GetMethod("CreateFontAsset", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Font) }, null);
                var osFont = Resources.Load<Font>("Fonts & Materials/LiberationSans")
                             ?? Font.CreateDynamicFontFromOSFont(new[] { "HelveticaNeue", "Helvetica", "Arial", "PingFangSC-Regular" }, 32)
                             ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf")
                             ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
                if (createFont != null && osFont != null)
                {
                    var tmpFont = createFont.Invoke(null, new object[] { osFont }) as UnityEngine.Object;
                    if (tmpFont != null)
                    {
                        tmpFont.name = "LiberationSans SDF";
                        UnityEngine.Object.DontDestroyOnLoad(tmpFont);
                        SetField("m_defaultFontAsset", tmpFont);
                    }
                }

                instField?.SetValue(null, settings);
                Debug.Log("[Ro3Ios.GameInit] Initialized TMP_Settings + TMP_StyleSheet + fallback TMP_FontAsset");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Ro3Ios.GameInit] InitTextMeshPro: " + ex.Message);
            }
        }

        private static void InitUIAnimationSettings()
        {
            try
            {
                var settingsType = Type.GetType("UIAnimationSettings, UIAnimation.Runtime");
                if (settingsType == null) return;

                var instField = settingsType.GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static);
                if (instField?.GetValue(null) != null) return;

                var loaded = Resources.Load("UIAnimationSettings");
                if (loaded != null)
                {
                    instField?.SetValue(null, loaded);
                    return;
                }

                var settings = ScriptableObject.CreateInstance(settingsType);
                UnityEngine.Object.DontDestroyOnLoad(settings);
                foreach (var fname in new[]
                {
                    "isOpenHierarchyDraw", "isEventContain", "isUIAnimContain", "isFxObjectContain",
                    "isAudioContain", "isUnityAnimContain", "isSpineContain", "isWwiseContain", "isIUIAnimContain"
                })
                {
                    settingsType.GetField(fname, BindingFlags.Public | BindingFlags.Instance)?.SetValue(settings, true);
                }
                instField?.SetValue(null, settings);
                Debug.Log("[Ro3Ios.GameInit] Initialized fallback UIAnimationSettings (all animation & event flags enabled)");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Ro3Ios.GameInit] InitUIAnimationSettings: " + ex.Message);
            }
        }
    }
}
