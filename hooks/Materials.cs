using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace Ro3Ios.Hooks;

public static class Materials
{
    public static Func<Shader, Shader> Remap { get; set; }
    public static Action<Material> Fix { get; set; }
    public static Action<Material, string> RecordOriginal { get; set; }

    private static readonly Type Graphic = Type.GetType("UnityEngine.UI.Graphic, UnityEngine.UI");
    private static readonly PropertyInfo GraphicMaterial = Graphic?.GetProperty("material");

    public static Shader RemapShader(Shader shader)
    {
        if (shader == null) return null;
        return Remap?.Invoke(shader) ?? shader;
    }

    public static void FixLoaded(object asset)
    {
        if (Fix == null || asset == null) return;
        try
        {
            if (asset is Material material) { Fix(material); return; }
            if (asset is ScriptableObject so) { FixPipelineAsset(so); return; }
            if (asset is Array arr)
            {
                foreach (var item in arr) FixLoaded(item);
                return;
            }
            if (!(asset is GameObject prefab)) return;
            Clicks.EnableDeadClickTargets(prefab);
            FixObject(prefab);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Ro3Ios] material fix on load failed: {e.Message}");
        }
    }

    private static readonly HashSet<int> FixedPipelines = new HashSet<int>();
    private static readonly HashSet<int> DisabledFeatures = new HashSet<int>();
    private static readonly HashSet<string> KeepFeatureTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        // On mobile/iOS WS_WorldStreamProxy forces GPUDrivenTerrainBase.SelectedComputeMode = CPUInstance,
        // so TerrainBuildCS is never dispatched even though the serialized field exists on the feature.
        "GPUDrivenTerrainRenderFeature",
    };

    private static readonly HashSet<string> BrokenFeatureTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "OffScreenParticleRenderFeature",
        "NewOffScreenParticleRenderFeature",
        "RTBloomRenderFeature",
        "TAAFeature",
        "DualKawaseBlurFeature",
        "RadialBlurFeature",
        "ScreenRenderFeature",
        "OpaqueEarlyZRenderFeature",
        "MOutlineRenderFeature",
        "InsideGlowOutlineRenderFeature",
        "OutlineRenderFeature",
        "LightDepthTextureRenderFeature",
        "ReflectionRendererFeature",
        "DecalRendererFeature",
        "ScreenSpaceAmbientOcclusion",
        "HappyPostProcessFeature",
    };

    private static bool IsRendererFeature(Type t)
    {
        for (; t != null; t = t.BaseType)
        {
            if (t.FullName == "UnityEngine.Rendering.Universal.ScriptableRendererFeature" ||
                t.Name == "ScriptableRendererFeature")
                return true;
        }
        return false;
    }

    private static bool ShouldSkipFieldType(Type ft)
    {
        if (ft == null) return true;
        if (ft.IsArray || typeof(IList).IsAssignableFrom(ft)) return false;
        if (ft.IsPrimitive || ft.IsEnum || ft.IsPointer || ft.IsByRef) return true;
        if (ft == typeof(string) || ft == typeof(IntPtr) || ft == typeof(UIntPtr)) return true;
        if (typeof(Delegate).IsAssignableFrom(ft)) return true;
        if (typeof(System.Reflection.MemberInfo).IsAssignableFrom(ft)) return true;
        string full = ft.FullName ?? "";
        if (full.StartsWith("Unity.Collections.") || full.StartsWith("System.")) return true;
        if (full.Contains("ScriptableRenderPass") || full.Contains("CommandBuffer") ||
            full.Contains("RTHandle") || full.Contains("RenderTarget") ||
            full.Contains("GraphicsBuffer") || full.Contains("ComputeBuffer") ||
            full.Contains("ProfilingSampler"))
            return true;
        return false;
    }

    public static void DisableBrokenFeaturesOnPipeline(object pipelineAsset)
    {
        if (pipelineAsset == null) return;
        try
        {
            var t = pipelineAsset.GetType();
            var dataListField = t.GetField("m_RendererDataList", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (!(dataListField?.GetValue(pipelineAsset) is Array dataList)) return;
            foreach (var data in dataList)
            {
                if (data == null) continue;
                FieldInfo featField = null;
                for (var dt = data.GetType(); dt != null && featField == null; dt = dt.BaseType)
                    featField = dt.GetField("m_RendererFeatures", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (!(featField?.GetValue(data) is IList features)) continue;
                foreach (var item in features)
                {
                    if (!(item is ScriptableObject feature) || feature == null) continue;
                    string fn = feature.GetType().Name;
                    if (BrokenFeatureTypes.Contains(fn))
                        TryDisableFeature(feature, "PC-only URP feature");
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Ro3Ios] DisableBrokenFeaturesOnPipeline failed: {ex.Message}");
        }
    }

    private static void TryDisableFeature(ScriptableObject feature, string reason)
    {
        if (feature == null) return;
        if (KeepFeatureTypes.Contains(feature.GetType().Name)) return;
        if (!DisabledFeatures.Add(feature.GetInstanceID())) return;
        try
        {
            var setActive = feature.GetType().GetMethod("SetActive", BindingFlags.Instance | BindingFlags.Public);
            if (setActive != null)
            {
                setActive.Invoke(feature, new object[] { false });
                Debug.Log($"[Ro3Ios] disabled renderer feature {feature.name} ({feature.GetType().Name}): {reason}");
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Ro3Ios] SetActive(false) failed on {feature.name}: {ex.Message}");
        }
    }

    public static void FixPipelineAsset(object root)
    {
        if (root == null || Remap == null) return;
        string ns = root.GetType().Namespace ?? "";
        if (!ns.StartsWith("UnityEngine.Rendering") && !ns.StartsWith("HappyEngine")) return;
        DisableBrokenFeaturesOnPipeline(root);
        if (root is UnityEngine.Object uo && !FixedPipelines.Add(uo.GetInstanceID())) return;
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        int replaced = WalkScriptableShaders(root, visited, 0, null);
        if (replaced > 0)
            Debug.Log($"[Ro3Ios] remapped {replaced} shader refs on {root.GetType().Name}");
    }

    private static int WalkScriptableShaders(object obj, HashSet<object> visited, int depth, ScriptableObject currentFeature)
    {
        if (obj == null || depth > 5) return 0;
        var type = obj.GetType();
        if (ShouldSkipFieldType(type)) return 0;
        if (!type.IsValueType && !visited.Add(obj)) return 0;
        if (obj is ScriptableObject so && IsRendererFeature(type))
        {
            currentFeature = so;
            if (BrokenFeatureTypes.Contains(type.Name))
                TryDisableFeature(so, "PC-only URP feature");
        }

        int count = 0;
        if (obj is Array arr)
        {
            var elem = type.GetElementType();
            if (elem == typeof(Shader))
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    var s = arr.GetValue(i) as Shader;
                    var r = RemapShader(s);
                    if (r != null && r != s) { arr.SetValue(r, i); count++; s = r; }
                    if (currentFeature != null && s != null && !s.isSupported)
                        TryDisableFeature(currentFeature, "unsupported shader " + s.name);
                }
            }
            else if (!ShouldSkipFieldType(elem))
            {
                foreach (var item in arr) count += WalkScriptableShaders(item, visited, depth + 1, currentFeature);
            }
            return count;
        }

        if (obj is IList list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                if (item is Shader s)
                {
                    var r = RemapShader(s);
                    if (r != null && r != s) { list[i] = r; count++; s = r; }
                    if (currentFeature != null && s != null && !s.isSupported)
                        TryDisableFeature(currentFeature, "unsupported shader " + s.name);
                }
                else
                {
                    count += WalkScriptableShaders(item, visited, depth + 1, currentFeature);
                }
            }
            return count;
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        for (var t = type; t != null && t != typeof(ScriptableObject) && t != typeof(UnityEngine.Object) && t != typeof(object); t = t.BaseType)
        {
            foreach (var f in t.GetFields(flags))
            {
                if (f.IsInitOnly || f.IsLiteral) continue;
                var ft = f.FieldType;
                if (ft == typeof(Shader))
                {
                    var s = f.GetValue(obj) as Shader;
                    var r = RemapShader(s);
                    if (r != null && r != s) { f.SetValue(obj, r); count++; s = r; }
                    if (currentFeature != null && s != null && !s.isSupported)
                        TryDisableFeature(currentFeature, "unsupported shader " + s.name);
                }
                else if (ft == typeof(Material))
                {
                    var m = f.GetValue(obj) as Material;
                    if (m != null)
                    {
                        Fix?.Invoke(m);
                        if (currentFeature != null && m.shader != null && !m.shader.isSupported)
                            TryDisableFeature(currentFeature, "unsupported material shader " + m.shader.name);
                    }
                }
                else if (ft == typeof(ComputeShader))
                {
                    var cs = f.GetValue(obj) as ComputeShader;
                    if (currentFeature != null && cs != null)
                    {
                        bool supported = false;
                        try { supported = cs.IsSupported(0); } catch { supported = false; }
                        if (!supported)
                            TryDisableFeature(currentFeature, "unsupported compute shader " + cs.name);
                    }
                }
                else if (!ShouldSkipFieldType(ft) &&
                         (!typeof(UnityEngine.Object).IsAssignableFrom(ft) || typeof(ScriptableObject).IsAssignableFrom(ft)))
                {
                    var val = f.GetValue(obj);
                    if (val != null && !(val is UnityEngine.Object uo && uo == null))
                        count += WalkScriptableShaders(val, visited, depth + 1, currentFeature);
                }
            }
        }
        return count;
    }

    private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceEqualityComparer Instance = new ReferenceEqualityComparer();
        bool IEqualityComparer<object>.Equals(object x, object y) => ReferenceEquals(x, y);
        int IEqualityComparer<object>.GetHashCode(object obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }

    public static void FixInstance(object instance)
    {
        if (Fix == null) return;
        try
        {
            if (instance is Material material) Fix(material);
            else if (instance is GameObject go) FixObject(go);
            else if (instance is Component component && component != null) FixObject(component.gameObject);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[Ro3Ios] material fix on instantiate failed: {e.Message}");
        }
    }

    private static void FixObject(GameObject root)
    {
        if (root == null) return;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            foreach (var m in renderer.sharedMaterials) Fix(m);
        if (Graphic == null || GraphicMaterial == null) return;
        foreach (var graphic in root.GetComponentsInChildren(Graphic, true))
            Fix(GraphicMaterial.GetValue(graphic) as Material);
    }

    public static Material Create(Shader shader)
    {
        string origName = shader != null ? shader.name : null;
        var replacement = Remap?.Invoke(shader);
        var mat = new Material(replacement != null ? replacement : shader);
        if (!string.IsNullOrEmpty(origName) && replacement != null && replacement != shader)
            RecordOriginal?.Invoke(mat, origName);
        return mat;
    }

    public static Material Copy(Material source)
    {
        string origName = source != null && source.shader != null ? source.shader.name : null;
        var copy = new Material(source);
        var replacement = Remap?.Invoke(copy.shader);
        if (replacement != null)
        {
            if (!string.IsNullOrEmpty(origName) && replacement != copy.shader)
                RecordOriginal?.Invoke(copy, origName);
            copy.shader = replacement;
        }
        return copy;
    }
}
