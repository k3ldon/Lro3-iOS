using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Ro3Ios.Shell
{
    public class HudLayout : MonoBehaviour
    {
        private const string SafeScreen = "GameMain/NodeRoot/UINode/UI_Sys_MainPanel(Clone)/Root/Group_MobileRoot_RTransform/UI_Sys_MainWidget(Clone)/Root/Group_SafeScreen/";
        private const string FunctionList = SafeScreen + "Transf_R/Transf_RTop/Anim_RTop/FunctionEntry_RTransform/UI_Sys_Main_FunctionEntryWidget(Clone)/Root/Function_ScrollRect_LoopList";
        private const string LevelLine = SafeScreen + "Transf_L/Transf_Avatar/Anim_AvatarInfo/AvatarInfo_RTransform/UI_Sys_Main_AvatarInfoWidget(Clone)/Root/AvatarModule_Btn/Transf_Info";
        private const string JobLevel = LevelLine + "/Txt_Job/JobLevel_TTxt";
        private const string StatusBar = SafeScreen + "Transf_Mid/Main_Bar_Time_RTransform/UI_Sys_Main_Bar_TimeWidget(Clone)/MainStatusBar";
        private const string BagButton = SafeScreen + "Transf_R/Transf_RTop/Anim_RTop/MainMenu_RTransform/UI_Sys_Main_MainMenuWidget(Clone)/Root/LeftGroup_RTransform/Bag_RTransform";
        private const float ButtonGap = 8f;

        private sealed class MenuButton
        {
            public string Name, Label, Icon, Lua, Then;
            public int Slot;
            public float IconScale;
        }

        private const string OpenAddAttribute = @"
for _, stack in pairs(Lua_UIManagerNewIns.m_kPanelManager.m_kUILayerStackMap) do
  for _, entry in pairs(stack) do
    if type(entry) == 'table' and entry.ui_type == 'ui_sys_rolepanel' and entry.target and entry.target.widgetList then
      for _, widget in pairs(entry.target.widgetList) do
        if widget.attrWidget then widget.attrWidget:OpenAddAttribute() return 'ok' end
      end
    end
  end
end
return 'wait'";

        private const float ThenTimeout = 5f;
        private static string _then;
        private static float _thenUntil;
        private const string AttributesTab = "UI_Sys_RoleAttrWidget(Clone)";
        private const string AddAttribute = "AddAttribute_RTransform";

        private static readonly MenuButton[] MenuButtons =
        {
            new MenuButton
            {
                Name = "Ro3Skill_RTransform", Slot = 1, Label = "Skills", Icon = "main_btn_menu_skill", IconScale = 1f,
                Lua = "require('lc_functionhelper').OpenFunctionPanel(enum_FunctionType.SkillGrowth)",
            },
            new MenuButton
            {
                Name = "Ro3Status_RTransform", Slot = 2, Label = "Atributos", Icon = "main_icon_skillpoint02", IconScale = 0.75f,
                Lua = "require('lc_functionhelper').OpenFunctionPanel(enum_FunctionType.SubPlayerAttr)",
                Then = OpenAddAttribute,
            },
        };

        private static readonly Type UiImage = Type.GetType("UnityEngine.UI.Image, UnityEngine.UI");
        private const float LabelMargin = 4f;
        private const float ItemGap = 24f;
        private const float StatusBarGap = 72f;
        private const string TeamUpNode = SafeScreen + "Transf_L/TeamUp";
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly Type TmpText = Type.GetType("TMPro.TMP_Text, Unity.TextMeshPro");
        private static readonly PropertyInfo WordWrapping = TmpText?.GetProperty("enableWordWrapping");
        private static readonly PropertyInfo TmpTextValue = TmpText?.GetProperty("text");

        private Rect _lastSafeArea = new Rect(0, 0, 0, 0);
        private RectTransform _rectTransform;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var go = new GameObject("Ro3HudLayout");
            DontDestroyOnLoad(go);
            go.AddComponent<HudLayout>();
        }

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            ApplySafeArea();
        }

        private float _next;
        private int _logged;

        private void Update()
        {
            if (_rectTransform != null && _lastSafeArea != Screen.safeArea)
                ApplySafeArea();

            RunThen();
            if (Time.realtimeSinceStartup < _next) return;
            _next = Time.realtimeSinceStartup + 2;
            try
            {
                FitFunctionLabels();
                PlaceStatusBar();
                PlaceTeamUpTasks();
                foreach (var button in MenuButtons) AddMenuButton(button);
                ShowAddAttribute();
            }
            catch (Exception e)
            {
                if (_logged++ < 3) Debug.LogWarning($"[Ro3Ios] HUD layout failed: {e.Message}");
            }
        }

        private void ApplySafeArea()
        {
            if (_rectTransform == null) return;
            Rect safeArea = Screen.safeArea;
            _lastSafeArea = safeArea;
            Vector2 anchorMin = safeArea.position;
            Vector2 anchorMax = safeArea.position + safeArea.size;
            anchorMin.x /= Screen.width;
            anchorMin.y /= Screen.height;
            anchorMax.x /= Screen.width;
            anchorMax.y /= Screen.height;
            _rectTransform.anchorMin = anchorMin;
            _rectTransform.anchorMax = anchorMax;
        }

        private static void OnMenuClick(MenuButton button)
        {
            LuaExec.Run(button.Lua, button.Name);
            _then = button.Then;
            _thenUntil = Time.realtimeSinceStartup + ThenTimeout;
        }

        private static void RunThen()
        {
            if (_then == null || Time.frameCount % 10 != 0) return;
            var result = Time.realtimeSinceStartup > _thenUntil ? null : LuaExec.Run(_then, "hud follow-up");
            if (result != "wait") _then = null;
        }

        private static void ShowAddAttribute()
        {
            var tab = GameObject.Find(AttributesTab);
            if (tab == null) return;
            foreach (var child in tab.GetComponentsInChildren<Transform>(true))
                if (child.name == AddAttribute && !child.gameObject.activeSelf) child.gameObject.SetActive(true);
        }

        private static void FitFunctionLabels()
        {
            var list = GameObject.Find(FunctionList);
            var content = list?.transform.Find("Viewport/Content");
            if (content == null) return;
            SpaceItems(list);
            foreach (Transform item in content)
            {
                var label = item.Find("Root/SelectFunction_RTransform/NameFunction_TTxt") as RectTransform;
                if (label == null) continue;
                float width = ((RectTransform)item).rect.width - LabelMargin;
                if (Mathf.Abs(label.sizeDelta.x - width) > 0.5f) label.sizeDelta = new Vector2(width, label.sizeDelta.y);
                var text = TmpText == null ? null : label.GetComponent(TmpText);
                if (text != null && WordWrapping != null && (bool)WordWrapping.GetValue(text)) WordWrapping.SetValue(text, false);
            }
        }

        private static void SpaceItems(GameObject list)
        {
            var loop = list.GetComponent("LoopList");
            if (loop == null) return;
            var type = loop.GetType();
            var space = type.GetField("contentSpace", AnyInstance);
            if (space == null || space.FieldType != typeof(Vector2)) return;
            if (((Vector2)space.GetValue(loop)).x >= ItemGap) return;
            space.SetValue(loop, new Vector2(ItemGap, 0));
            type.GetField("isLayoutDirty", AnyInstance)?.SetValue(loop, true);
        }

        private static void AddMenuButton(MenuButton button)
        {
            var bag = GameObject.Find(BagButton)?.transform as RectTransform;
            if (bag == null) return;
            if (bag.parent.Find(button.Name) is Transform existing)
            {
                SetIcon(existing.Find(IconPath), button);
                return;
            }
            var copy = (RectTransform)Instantiate(bag.gameObject, bag.parent, false).transform;
            copy.name = button.Name;
            copy.anchoredPosition = bag.anchoredPosition - new Vector2(button.Slot * (bag.rect.width + ButtonGap), 0);
            var click = copy.Find("Bag_ClickEvent");
            var clickEvent = click == null ? null : click.GetComponent("ClickEvent");
            var onClick = clickEvent?.GetType().GetField("_OnClick", AnyInstance)?.GetValue(clickEvent) as UnityEngine.Events.UnityEvent;
            if (onClick == null) { Destroy(copy.gameObject); Debug.LogWarning("[Ro3Ios] HUD: no ClickEvent._OnClick on the Bag button"); return; }
            if (click.GetComponent("InputBinder") is Component binder) Destroy(binder);
            foreach (var child in copy.GetComponentsInChildren<Transform>(true))
                if (child.name.IndexOf("RedDot", StringComparison.OrdinalIgnoreCase) >= 0) child.gameObject.SetActive(false);
            onClick.AddListener(() => OnMenuClick(button));
            SetLabel(copy.Find("Bag_ClickEvent/BagNameFunction_TTxt"), button.Label);
            SetIcon(copy.Find(IconPath), button);
            Debug.Log($"[Ro3Ios] HUD: {button.Label} button added next to the Bag");
        }

        private static void SetLabel(Transform label, string value)
        {
            if (label == null) return;
            if (label.GetComponent("LangTransUtils_TMP") is Component localizer) DestroyImmediate(localizer);
            var text = TmpText == null ? null : label.GetComponent(TmpText);
            if (text != null) TmpTextValue?.SetValue(text, value);
        }

        private const string IconPath = "Bag_ClickEvent/Root/BagIconFunction_Img";

        private static void SetIcon(Transform icon, MenuButton button)
        {
            var image = icon == null || UiImage == null ? null : icon.GetComponent(UiImage);
            if (image == null) return;
            var property = UiImage.GetProperty("sprite");
            if ((property.GetValue(image) as Sprite)?.name == button.Icon) return;
            icon.localScale = new Vector3(button.IconScale, button.IconScale, 1);
            var sprite = FindSprite(button.Icon);
            if (sprite != null) property.SetValue(image, sprite);
        }

        private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();

        private static Sprite FindSprite(string name)
        {
            if (Sprites.TryGetValue(name, out var cached) && cached != null) return cached;
            foreach (var sprite in Resources.FindObjectsOfTypeAll<Sprite>())
                if (sprite.name == name) return Sprites[name] = sprite;
            return null;
        }

        private static void PlaceStatusBar()
        {
            var bar = GameObject.Find(StatusBar)?.transform as RectTransform;
            var line = GameObject.Find(LevelLine)?.transform as RectTransform;
            if (bar == null || line == null) return;
            var corners = new Vector3[4];
            line.GetWorldCorners(corners);
            float right = corners[2].x;
            if (GameObject.Find(JobLevel)?.transform is RectTransform job)
            {
                var jobCorners = new Vector3[4];
                job.GetWorldCorners(jobCorners);
                right = Mathf.Max(right, jobCorners[2].x);
            }
            float scale = line.lossyScale.x;
            var target = new Vector3(right + StatusBarGap * scale, (corners[0].y + corners[1].y) / 2, bar.position.z);
            var size = bar.rect.size;
            var pivotOffset = new Vector3((bar.pivot.x * size.x) * bar.lossyScale.x, (bar.pivot.y - 0.5f) * size.y * bar.lossyScale.y, 0);
            var position = target + pivotOffset;
            if ((bar.position - position).sqrMagnitude > 1e-6f) bar.position = position;
        }

        private static bool _loggedTeamUp;
        private static readonly Type UiScrollRect = Type.GetType("UnityEngine.UI.ScrollRect, UnityEngine.UI");

        private static void PlaceTeamUpTasks()
        {
            var teamUp = GameObject.Find(TeamUpNode)?.transform;
            if (teamUp == null) return;
            RectTransform manual = null;
            RectTransform scroll = null;
            foreach (var rt in teamUp.GetComponentsInChildren<RectTransform>(true))
            {
                if (!rt.gameObject.activeInHierarchy) continue;
                if (manual == null && rt.name == "Manual_RTransform") manual = rt;
            }
            if (UiScrollRect != null)
            {
                foreach (var c in teamUp.GetComponentsInChildren(UiScrollRect, true))
                {
                    if (c is Component comp && comp.gameObject.activeInHierarchy && (manual == null || !comp.transform.IsChildOf(manual)))
                    {
                        scroll = comp.transform as RectTransform;
                        break;
                    }
                }
            }
            if (scroll == null)
            {
                foreach (var rt in teamUp.GetComponentsInChildren<RectTransform>(true))
                {
                    if (rt.gameObject.activeInHierarchy && rt.name == "Content_RTransform" && rt.parent is RectTransform prt)
                    {
                        scroll = prt;
                        break;
                    }
                }
            }
            if (manual == null || scroll == null) return;
            if (manual.parent == scroll || scroll.IsChildOf(manual)) return;

            var mc = new Vector3[4];
            var sc = new Vector3[4];
            manual.GetWorldCorners(mc);
            scroll.GetWorldCorners(sc);
            float manualBottom = mc[0].y;
            float scrollTop = sc[1].y;
            if (scrollTop > manualBottom - 2f * manual.lossyScale.y)
            {
                float shift = (scrollTop - manualBottom) / Mathf.Max(scroll.lossyScale.y, 0.001f) + 8f;
                scroll.offsetMax = new Vector2(scroll.offsetMax.x, scroll.offsetMax.y - shift);
                if (!_loggedTeamUp)
                {
                    _loggedTeamUp = true;
                    Debug.Log($"[Ro3Ios] HUD: shifted {scroll.name} down by {shift:0.#}px below Manual_RTransform");
                }
            }
        }
    }
}
