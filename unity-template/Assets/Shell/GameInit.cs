using System;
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

            ShaderFixer.Install();

            var eventSystem = Type.GetType("UnityEngine.EventSystems.EventSystem, UnityEngine.UI");
            var inputModule = Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem")
                ?? Type.GetType("UnityEngine.EventSystems.StandaloneInputModule, UnityEngine.UI");

            if (eventSystem != null && UnityEngine.Object.FindObjectOfType(eventSystem) == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent(eventSystem);
                if (inputModule != null) es.AddComponent(inputModule);
                UnityEngine.Object.DontDestroyOnLoad(es);
            }

            Debug.Log("[Ro3Ios] Starting game: creating Startup GameObject with Ro3Startup component");
            new GameObject("Startup").AddComponent<Ro3Startup>();
        }
    }
}
