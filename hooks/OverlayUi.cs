using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ro3Ios.Hooks
{
    internal static class OverlayUi
    {
        public static GameObject CreateUiCanvas(string name, int sortingOrder, out RectTransform root)
        {
            var go = new GameObject(name);
            Object.DontDestroyOnLoad(go);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            root = go.GetComponent<RectTransform>();
            return go;
        }

        public static RectTransform MakePanel(RectTransform parent, string name, Vector2 size, Vector2 pos, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
            var img = go.AddComponent<Image>();
            img.color = color;
            return rt;
        }

        public static TMP_Text FindGameTmpFont()
        {
            return Resources.FindObjectsOfTypeAll<TMP_Text>().FirstOrDefault(t => t != null && t.font != null);
        }

        public static void ApplyTmpFont(TMP_Text target)
        {
            if (target == null || target.font != null) return;
            var sample = FindGameTmpFont();
            if (sample != null)
            {
                target.font = sample.font;
                if (sample.fontSharedMaterial != null)
                    target.fontSharedMaterial = sample.fontSharedMaterial;
            }
        }

        public static TextMeshProUGUI MakeText(
            RectTransform parent,
            string name,
            string text,
            float size,
            Color color,
            TextAlignmentOptions align,
            Vector2 box,
            Vector2 pos)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = box;
            rt.anchoredPosition = pos;
            var t = go.AddComponent<TextMeshProUGUI>();
            ApplyTmpFont(t);
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            return t;
        }

        public static TMP_InputField MakeInput(
            RectTransform parent,
            string placeholder,
            float fontSize,
            Vector2 size,
            Vector2 pos,
            TMP_InputField.ContentType contentType = TMP_InputField.ContentType.Standard,
            int characterLimit = 128,
            TextAlignmentOptions alignment = TextAlignmentOptions.Left)
        {
            var box = MakePanel(parent, "InputBox", size, pos, new Color(0.05f, 0.06f, 0.09f, 1f));

            var vpGo = new GameObject("Viewport", typeof(RectTransform));
            var vp = (RectTransform)vpGo.transform;
            vp.SetParent(box, false);
            vp.anchorMin = Vector2.zero;
            vp.anchorMax = Vector2.one;
            vp.offsetMin = new Vector2(14, 6);
            vp.offsetMax = new Vector2(-14, -6);
            vpGo.AddComponent<RectMask2D>();

            var ph = MakeText(vp, "Placeholder", placeholder, fontSize, new Color(1f, 1f, 1f, 0.35f), alignment, size, Vector2.zero);
            ph.rectTransform.anchorMin = Vector2.zero;
            ph.rectTransform.anchorMax = Vector2.one;
            ph.rectTransform.sizeDelta = Vector2.zero;

            var txt = MakeText(vp, "Text", "", fontSize, Color.white, alignment, size, Vector2.zero);
            txt.rectTransform.anchorMin = Vector2.zero;
            txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.sizeDelta = Vector2.zero;

            var input = box.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = vp;
            input.textComponent = txt;
            input.placeholder = ph;
            if (txt.font != null) input.fontAsset = txt.font;
            input.contentType = contentType;
            input.characterLimit = characterLimit;
            input.caretColor = Color.white;
            input.selectionColor = new Color(0.4f, 0.6f, 1f, 0.4f);
            return input;
        }

        public static Button MakeButton(RectTransform parent, string label, Vector2 size, Vector2 pos, Color bg, float fontSize = 24f)
        {
            var rt = MakePanel(parent, "Btn_" + label, size, pos, bg);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = rt.GetComponent<Image>();
            MakeText(rt, "Label", label, fontSize, Color.white, TextAlignmentOptions.Center, size, Vector2.zero);
            return btn;
        }
    }
}
