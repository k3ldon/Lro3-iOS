using System;
using System.Reflection;
using UnityEngine;

namespace Ro3Ios.Hooks
{
    public static class Clicks
    {
        private static readonly Type Graphic = Type.GetType("UnityEngine.UI.Graphic, UnityEngine.UI");
        private static readonly PropertyInfo RaycastTarget = Graphic?.GetProperty("raycastTarget");
        private static int _fixed;

        public static void EnableDeadClickTargets(GameObject prefab)
        {
            if (Graphic == null || RaycastTarget == null || prefab == null) return;
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.EndsWith("_ClickEvent", StringComparison.Ordinal)) continue;
                var own = t.GetComponent(Graphic);
                if (own == null || (bool)RaycastTarget.GetValue(own)) continue;
                bool anyTarget = false;
                foreach (var g in t.GetComponentsInChildren(Graphic, true))
                    if ((bool)RaycastTarget.GetValue(g)) { anyTarget = true; break; }
                if (anyTarget) continue;
                RaycastTarget.SetValue(own, true);
                if (_fixed++ < 30) Debug.Log($"[Ro3Ios] click target on: {prefab.name}/{t.name}");
            }
        }
    }
}
