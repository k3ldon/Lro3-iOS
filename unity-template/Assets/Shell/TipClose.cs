using System;
using UnityEngine;

namespace Ro3Ios.Shell
{
    public class TipClose : MonoBehaviour
    {
        private const string UiNode = "GameMain/NodeRoot/UINode";
        private const float Interval = 0.2f;

        private static readonly Type UiImage = Type.GetType("UnityEngine.UI.Image, UnityEngine.UI");
        private static readonly Type Graphic = Type.GetType("UnityEngine.UI.Graphic, UnityEngine.UI");
        private static readonly System.Reflection.PropertyInfo ImageColor = UiImage?.GetProperty("color");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var go = new GameObject("Ro3TipClose");
            DontDestroyOnLoad(go);
            go.AddComponent<TipClose>();
        }

        private float _next;
        private int _logged;

        private void Update()
        {
            if (Time.realtimeSinceStartup < _next) return;
            _next = Time.realtimeSinceStartup + Interval;
            try
            {
                var node = GameObject.Find(UiNode);
                if (node == null) return;
                foreach (Transform panel in node.transform)
                    if (panel.gameObject.activeInHierarchy && IsTipPanel(panel.name)) FixCloseButtons(panel);
            }
            catch (Exception e)
            {
                if (_logged++ < 3) Debug.LogWarning($"[Ro3Ios] tip close failed: {e.Message}");
            }
        }

        private static bool IsTipPanel(string name) =>
            name.IndexOf("Tip", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Popup", StringComparison.OrdinalIgnoreCase) >= 0;

        private static void FixCloseButtons(Transform panel)
        {
            foreach (var child in panel.GetComponentsInChildren<RectTransform>(true))
            {
                if (child.name.IndexOf("Close", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (child.rect.width > 1 || child.rect.height > 1 || child.GetComponent("ExtendButton") == null) continue;
                if (child.GetComponent(Graphic) != null) continue;
                Stretch(child);
                Debug.Log($"[Ro3Ios] tip close: {panel.name}/{child.name} stretched over the panel");
            }
        }

        private static void Stretch(RectTransform button)
        {
            button.anchorMin = Vector2.zero;
            button.anchorMax = Vector2.one;
            button.sizeDelta = Vector2.zero;
            button.anchoredPosition = Vector2.zero;
            if (UiImage == null) return;
            var image = button.GetComponent(UiImage) ?? button.gameObject.AddComponent(UiImage);
            ImageColor?.SetValue(image, new Color(0, 0, 0, 0));
        }
    }
}
