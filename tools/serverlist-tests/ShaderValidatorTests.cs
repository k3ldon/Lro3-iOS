using System.Text.RegularExpressions;

namespace Ro3Ios.ServerList.Tests;

public sealed class ShaderValidatorTests
{
    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "unity-template", "Assets", "Shell", "ShaderFixer.cs")))
            dir = Path.GetDirectoryName(dir);
        return dir ?? throw new InvalidOperationException("repo root not found");
    }

    private static Dictionary<string, string> LoadAllRo3Shaders()
    {
        var root = Path.Combine(RepoRoot(), "unity-template", "Assets", "Shell", "Resources", "Ro3Shaders");
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(root, "*.shader", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            var m = Regex.Match(text, @"^\s*Shader\s+""([^""]+)""", RegexOptions.Multiline);
            Assert.True(m.Success, $"Missing Shader declaration in {file}");
            var name = m.Groups[1].Value;
            Assert.False(map.ContainsKey(name), $"Duplicate shader name '{name}' in {file}");
            map[name] = file;
        }
        return map;
    }

    [Fact]
    public void AllWorldShadersPresentInRo3Shaders()
    {
        var shaders = LoadAllRo3Shaders();
        string[] requiredWorldShaders =
        {
            "Base/ModelMapMask",
            "Base/ModelCrack",
            "Shader Graphs/ArnoldStandardSurface",
            "Base/Gpu Instancing Ground Blend Grass",
            "Base/ScalableCircleRing",
            "ROMeta/3DCharacter/Fur",
            "Base/ScalableCircleTriangle",
            "Base/ModelSkyboxWithFog",
            "Base/ModelLava",
            "Base/RedDragon",
            "Base/ParallaxFlowMap_PM",
            "HappyEngine/EnvReflection/ReflectionPlane",
            "Jaihk662/CL/AllInOne",
            "Base/ModelParallaxStartSky",
            "FancyScrollViewGallery/Voronoi",
        };

        foreach (var s in requiredWorldShaders)
            Assert.True(shaders.ContainsKey(s), $"Missing required world shader '{s}' in Ro3Shaders");
    }

    [Fact]
    public void ShaderFixerAliasTargetsExist()
    {
        var shaders = LoadAllRo3Shaders();
        var fixerPath = Path.Combine(RepoRoot(), "unity-template", "Assets", "Shell", "ShaderFixer.cs");
        var text = File.ReadAllText(fixerPath);

        // Built-in / Unity package shaders resolved via Shader.Find(target)
        var packageShaders = new HashSet<string>(StringComparer.Ordinal)
        {
            "TextMeshPro/Distance Field",
        };

        var blockMatch = Regex.Match(text, @"ShaderAliases\s*=\s*\{(.*?)\r?\n\s*\};", RegexOptions.Singleline);
        Assert.True(blockMatch.Success, "Could not locate ShaderAliases in ShaderFixer.cs");

        foreach (Match m in Regex.Matches(blockMatch.Groups[1].Value, @"\(\s*""([^""]+)""\s*,\s*new\[\]"))
        {
            var target = m.Groups[1].Value;
            Assert.True(
                shaders.ContainsKey(target) || packageShaders.Contains(target),
                $"ShaderAliases target '{target}' not found in Ro3Shaders or packageShaders"
            );
        }
    }

    [Fact]
    public void UnityPerMaterialVarsDeclaredInProperties()
    {
        var shaders = LoadAllRo3Shaders();
        var missing = new List<string>();

        foreach (var (name, file) in shaders)
        {
            var text = File.ReadAllText(file);
            var propsMatch = Regex.Match(text, @"Properties\s*\{(.*?)\n\s*\}", RegexOptions.Singleline);
            if (!propsMatch.Success) continue;

            var declaredProps = new HashSet<string>(StringComparer.Ordinal);
            foreach (Match pm in Regex.Matches(propsMatch.Groups[1].Value, @"(?:^|\n)\s*(?:\[[^\]]*\]\s*)*([A-Za-z_][A-Za-z0-9_]*)\s*\("))
                declaredProps.Add(pm.Groups[1].Value);

            foreach (Match cb in Regex.Matches(text, @"CBUFFER_START\s*\(\s*UnityPerMaterial\s*\)(.*?)CBUFFER_END", RegexOptions.Singleline))
            {
                foreach (Match vm in Regex.Matches(cb.Groups[1].Value, @"(?:float|half|fixed|int|uint)[1-4x]*\s+([A-Za-z_][A-Za-z0-9_]*)\s*;"))
                {
                    var varName = vm.Groups[1].Value;
                    if (varName.EndsWith("_ST", StringComparison.Ordinal) || varName.EndsWith("_TexelSize", StringComparison.Ordinal))
                        continue;
                    if (!declaredProps.Contains(varName))
                        missing.Add($"{name} ({Path.GetFileName(file)}): {varName}");
                }
            }
        }

        Assert.True(missing.Count == 0, "UnityPerMaterial vars missing from Properties:\n" + string.Join("\n", missing));
    }
}
