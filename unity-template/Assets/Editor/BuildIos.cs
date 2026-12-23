#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ro3Ios.Editor
{
    public static class BuildIos
    {
        public static void Build()
        {
            Debug.Log("[Ro3Ios.Build] Starting iOS project build...");

            PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS, new[] { GraphicsDeviceType.Metal });
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetArchitecture(BuildTargetGroup.iOS, 1);
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.iOS, ManagedStrippingLevel.Minimal);

            int preloadedCount = 0;
            foreach (var importer in PluginImporter.GetAllImporters())
            {
                if (importer.assetPath.StartsWith("Assets/Plugins/Game/"))
                {
                    importer.SetCompatibleWithPlatform(BuildTarget.iOS, true);
                    importer.isPreloaded = true;
                    preloadedCount++;
                }
            }
            Debug.Log($"[Ro3Ios.Build] Configured {preloadedCount} game plugins with isPreloaded=true for iOS AOT inclusion");

            string sdkMode = GetArg("-ro3Sdk", "Device");
            PlayerSettings.iOS.sdkVersion = sdkMode.Equals("Simulator", StringComparison.OrdinalIgnoreCase)
                ? iOSSdkVersion.SimulatorSDK
                : iOSSdkVersion.DeviceSDK;
            Debug.Log($"[Ro3Ios.Build] Building for iOS SDK: {PlayerSettings.iOS.sdkVersion}");
            PlayerSettings.iOS.targetOSVersionString = "14.0";
            PlayerSettings.iOS.allowHTTPDownload = true;
            PlayerSettings.iOS.locationUsageDescription = "Location required for game regional servers";
            PlayerSettings.iOS.cameraUsageDescription = "Camera used for profile photos";
            PlayerSettings.iOS.microphoneUsageDescription = "Microphone used for voice chat";
            PlayerSettings.bundleVersion = GetArg("-ro3Version", "1.0.0");
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, "com.ro3emu.client");
            PlayerSettings.productName = "Lagnarok RO3";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            // Keep all BatchRendererGroup / DOTS-instancing shader variants (Fallback3D scenery).
            var graphics = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (graphics != null && graphics.Length > 0)
            {
                var gso = new SerializedObject(graphics[0]);
                var brg = gso.FindProperty("m_BrgStripping");
                if (brg != null)
                {
                    brg.intValue = 2; // Keep All
                    gso.ApplyModifiedProperties();
                    Debug.Log("[Ro3Ios.Build] Set GraphicsSettings.m_BrgStripping = 2 (Keep All)");
                }
            }

            // The game ships UnityEngine.InputSystem (InputSystemUIInputModule on GameMain):
            // enable Both old Input Manager and new Input System so iOS Touchscreen events reach UI.
            var projSettings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (projSettings != null && projSettings.Length > 0)
            {
                var pso = new SerializedObject(projSettings[0]);
                var activeInput = pso.FindProperty("activeInputHandler");
                if (activeInput != null)
                {
                    int prev = activeInput.intValue;
                    activeInput.intValue = 2; // Both
                    pso.ApplyModifiedProperties();
                    AssetDatabase.SaveAssets();
                    Debug.Log($"[Ro3Ios.Build] Set ProjectSettings.activeInputHandler = 2 (was {prev})");
                }
            }

            string[] scenes = { "Assets/Shell/Startup.unity" };
            if (!File.Exists(scenes[0]))
            {
                var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                    UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                    UnityEditor.SceneManagement.NewSceneMode.Single);
                var go = new GameObject("Ro3Startup");
                go.AddComponent<Ro3Ios.Shell.GameInit>();
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, scenes[0]);
            }

            PrepareUrpShaderLibs();
            ValidatePortedShadersSrpBatcher();

            string outDir = GetArg("-ro3Out", "ios/out/xcode");
            Directory.CreateDirectory(outDir);

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outDir,
                target = BuildTarget.iOS,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError($"[Ro3Ios.Build] Build failed: {report.summary.result} ({report.summary.totalErrors} errors)");
                EditorApplication.Exit(1);
            }

            Debug.Log($"[Ro3Ios.Build] Xcode project generated at {outDir}");

            // Copy native iOS C/C++ plugins into generated Xcode project
            string pluginsSrc = "Assets/Plugins/iOS";
            string pluginsDst = Path.Combine(outDir, "Libraries/Plugins/iOS");
            if (Directory.Exists(pluginsSrc))
            {
                Directory.CreateDirectory(pluginsDst);
                foreach (var f in Directory.GetFiles(pluginsSrc))
                {
                    if (f.EndsWith(".c") || f.EndsWith(".cpp") || f.EndsWith(".m") || f.EndsWith(".mm") || f.EndsWith(".h"))
                    {
                        string dstFile = Path.Combine(pluginsDst, Path.GetFileName(f));
                        File.Copy(f, dstFile, true);
                        Debug.Log($"[Ro3Ios.Build] Injected native plugin: {Path.GetFileName(f)} -> {dstFile}");
                    }
                }
            }
        }

        private static void PrepareUrpShaderLibs()
        {
            string packagesRoot = Path.Combine(EditorApplication.applicationContentsPath, "Resources", "PackageManager", "BuiltInPackages");
            if (!Directory.Exists(packagesRoot))
            {
                Debug.LogWarning("[Ro3Ios.Build] BuiltInPackages not found at: " + packagesRoot);
                return;
            }

            string libRoot = "Assets/Ro3Shaders/Lib";
            var includeRe = new Regex(@"Packages/com\.unity\.render-pipelines\.(universal-config|universal|core)/");
            int libCount = 0;

            foreach (string pkg in new[] { "core", "universal", "universal-config" })
            {
                string srcDir = Path.Combine(packagesRoot, $"com.unity.render-pipelines.{pkg}");
                if (!Directory.Exists(srcDir)) continue;

                foreach (string f in Directory.GetFiles(srcDir, "*.*", SearchOption.AllDirectories))
                {
                    if (!f.EndsWith(".hlsl", StringComparison.OrdinalIgnoreCase) &&
                        !f.EndsWith(".cginc", StringComparison.OrdinalIgnoreCase)) continue;

                    string rel = f.Substring(srcDir.Length + 1);
                    string dst = Path.Combine(libRoot, pkg, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    string text = File.ReadAllText(f);
                    text = includeRe.Replace(text, "Assets/Ro3Shaders/Lib/$1/");
                    File.WriteAllText(dst, text);
                    libCount++;
                }
            }

            // Copy URP Utils shaders + renamed PostProcessing aliases
            var aliases = new Dictionary<string, string>
            {
                ["Hidden/Universal Render Pipeline/FinalPost"] = "Universal Render Pipeline/FinalPost",
                ["Hidden/Universal Render Pipeline/Scaling Setup"] = "Universal Render Pipeline/Scaling Setup",
                ["Hidden/Universal Render Pipeline/Edge Adaptive Spatial Upsampling"] = "Universal Render Pipeline/Edge Adaptive Spatial Upsampling",
                ["Hidden/Universal Render Pipeline/SubpixelMorphologicalAntialiasing"] = "PostFX/Universal Render Pipeline/SubpixelMorphologicalAntialiasing",
                ["Hidden/Universal Render Pipeline/CameraMotionBlur"] = "PostFX/Universal Render Pipeline/CameraMotionBlur",
                ["Hidden/Universal Render Pipeline/GaussianDepthOfField"] = "PostFX/Universal Render Pipeline/GaussianDepthOfField",
                ["Hidden/Universal Render Pipeline/BokehDepthOfField"] = "PostFX/Universal Render Pipeline/BokehDepthOfField",
                ["Hidden/Universal Render Pipeline/Stop NaN"] = "PostFX/Universal Render Pipeline/Stop NaN",
                ["Hidden/Universal Render Pipeline/PaniniProjection"] = "PostFX/Universal Render Pipeline/PaniniProjection",
            };

            string urpSrc = Path.Combine(packagesRoot, "com.unity.render-pipelines.universal", "Shaders");
            string urpDst = "Assets/Shell/Resources/Ro3Shaders/URP";
            var shaderNameRe = new Regex(@"^\s*Shader\s+""([^""]+)""", RegexOptions.Multiline);
            int urpCount = 0;

            foreach (string sub in new[] { "Utils", "PostProcessing", "Particles", "" })
            {
                string subSrc = string.IsNullOrEmpty(sub) ? urpSrc : Path.Combine(urpSrc, sub);
                if (!Directory.Exists(subSrc)) continue;

                foreach (string h in Directory.GetFiles(subSrc, "*.hlsl"))
                {
                    string name = Path.GetFileName(h);
                    string text = includeRe.Replace(File.ReadAllText(h), "Assets/Ro3Shaders/Lib/$1/");
                    string d1 = Path.Combine(urpDst, sub, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(d1));
                    File.WriteAllText(d1, text);
                    if (sub == "Utils" || sub == "PostProcessing")
                    {
                        string d2 = Path.Combine(urpDst, "Aliases", name);
                        Directory.CreateDirectory(Path.GetDirectoryName(d2));
                        File.WriteAllText(d2, text);
                    }
                }

                foreach (string s in Directory.GetFiles(subSrc, "*.shader"))
                {
                    string fname = Path.GetFileName(s);
                    if (fname == "StencilDeferred.shader") continue;
                    if (sub == "Particles" && fname != "ParticlesUnlit.shader") continue;
                    if (string.IsNullOrEmpty(sub) && fname != "Unlit.shader") continue;
                    string rawText = File.ReadAllText(s);
                    var m = shaderNameRe.Match(rawText);
                    if (!m.Success) continue;
                    string pkgName = m.Groups[1].Value;
                    if (sub == "PostProcessing" && !aliases.ContainsKey(pkgName)) continue;

                    string rewritten = includeRe.Replace(rawText, "Assets/Ro3Shaders/Lib/$1/");
                    if (sub != "PostProcessing")
                    {
                        string dst = Path.Combine(urpDst, sub, fname);
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        File.WriteAllText(dst, rewritten);
                        urpCount++;
                    }
                    if (aliases.TryGetValue(pkgName, out string gameName))
                    {
                        string aliasPath = Path.Combine(urpDst, "Aliases", fname);
                        Directory.CreateDirectory(Path.GetDirectoryName(aliasPath));
                        File.WriteAllText(aliasPath, rewritten.Replace($"Shader \"{pkgName}\"", $"Shader \"{gameName}\""));
                        urpCount++;
                    }
                }
            }

            Debug.Log($"[Ro3Ios.Build] Prepared {libCount} URP shader include files and {urpCount} URP/alias shaders for Metal");

            // Built-in Unity 2022.3.62f3 shaders (UI/Default, Particles/Standard Unlit, Skybox/*, Sprites/Default, ...)
            // + TextMeshPro 3.0.9 shaders & LiberationSans.ttf (downloaded into ThirdParty~ during CI).
            string third = Path.GetFullPath("ThirdParty~");
            string builtinSrc = Path.Combine(third, "builtin_shaders", "src");
            string builtinList = Path.GetFullPath(Path.Combine("..", "shaders", "builtin.txt"));
            int builtinCount = 0;
            if (Directory.Exists(builtinSrc) && File.Exists(builtinList))
            {
                var wanted = new HashSet<string>(StringComparer.Ordinal);
                foreach (var line in File.ReadAllLines(builtinList))
                {
                    var s = line.Trim();
                    if (s.Length > 0 && !s.StartsWith("#")) wanted.Add(s);
                }
                string builtinDst = "Assets/Shell/Resources/Ro3Shaders/Builtin";
                Directory.CreateDirectory(builtinDst);
                foreach (var f in Directory.GetFiles(builtinSrc, "*.shader", SearchOption.AllDirectories))
                {
                    var m = shaderNameRe.Match(File.ReadAllText(f));
                    if (m.Success && wanted.Contains(m.Groups[1].Value))
                    {
                        File.Copy(f, Path.Combine(builtinDst, Path.GetFileName(f)), true);
                        builtinCount++;
                    }
                }
            }

            string tmpSrc = Path.Combine(third, "tmpess-out", "Assets", "TextMesh Pro", "Shaders");
            int tmpCount = 0;
            if (Directory.Exists(tmpSrc))
            {
                string tmpDst = "Assets/Shell/Resources/Ro3Shaders/TMP";
                Directory.CreateDirectory(tmpDst);
                foreach (var f in Directory.GetFiles(tmpSrc))
                {
                    if (f.EndsWith(".shader") || f.EndsWith(".cginc"))
                    {
                        File.Copy(f, Path.Combine(tmpDst, Path.GetFileName(f)), true);
                        if (f.EndsWith(".shader")) tmpCount++;
                    }
                }
            }

            string tmpRoot = Path.Combine(third, "tmpess-out");
            var ttfHits = Directory.Exists(tmpRoot)
                ? Directory.GetFiles(tmpRoot, "LiberationSans.ttf", SearchOption.AllDirectories)
                : Array.Empty<string>();
            if (ttfHits.Length > 0)
            {
                string fontDst = "Assets/Shell/Resources/Fonts & Materials/LiberationSans.ttf";
                Directory.CreateDirectory(Path.GetDirectoryName(fontDst));
                File.Copy(ttfHits[0], fontDst, true);
                Debug.Log($"[Ro3Ios.Build] Installed LiberationSans.ttf from {ttfHits[0]}");
            }
            Debug.Log($"[Ro3Ios.Build] Prepared {builtinCount} built-in shaders and {tmpCount} TMP shaders");

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset("Assets/Shell/Resources", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceSynchronousImport);
        }

        private static void ValidatePortedShadersSrpBatcher()
        {
            string gameDir = "Assets/Shell/Resources/Ro3Shaders/Game";
            if (!Directory.Exists(gameDir)) return;

            var hlslMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(gameDir, "*.hlsl"))
                hlslMap[Path.GetFileName(f)] = File.ReadAllText(f);

            var propBlockRe = new Regex(@"Properties\s*\{(.*?)\n\s*\}", RegexOptions.Singleline);
            var propRe = new Regex(@"(_[A-Za-z0-9_]+)\s*\(");
            var includeRe = new Regex(@"#include\s+""([^""]+)""");
            var defineRe = new Regex(@"^\s*#define\s+([A-Za-z0-9_]+)\b", RegexOptions.Multiline);
            var cbufRe = new Regex(@"CBUFFER_START\s*\(\s*UnityPerMaterial\s*\)(.*?)CBUFFER_END", RegexOptions.Singleline);
            var varRe = new Regex(@"^(?:float|half|fixed|int|uint)[0-9x]*\s+(_[A-Za-z0-9_]+)\s*;");

            int checkedCount = 0;
            int errorCount = 0;

            foreach (var shaderPath in Directory.GetFiles(gameDir, "*.shader"))
            {
                string src = File.ReadAllText(shaderPath);
                var pm = propBlockRe.Match(src);
                var props = new HashSet<string>(StringComparer.Ordinal);
                if (pm.Success)
                {
                    foreach (Match m in propRe.Matches(pm.Groups[1].Value))
                        props.Add(m.Groups[1].Value);
                }

                var defines = new HashSet<string>(StringComparer.Ordinal);
                foreach (Match m in defineRe.Matches(src))
                    defines.Add(m.Groups[1].Value);

                var sources = new List<string> { src };
                foreach (Match inc in includeRe.Matches(src))
                {
                    string bn = Path.GetFileName(inc.Groups[1].Value);
                    if (hlslMap.TryGetValue(bn, out var hSrc))
                        sources.Add(hSrc);
                }

                foreach (var unit in sources)
                {
                    foreach (Match cb in cbufRe.Matches(unit))
                    {
                        var stack = new Stack<bool>();
                        foreach (var rawLine in cb.Groups[1].Value.Split('\n'))
                        {
                            string line = Regex.Replace(rawLine, @"//.*", "").Trim();
                            if (line.Length == 0) continue;

                            if (line.StartsWith("#ifdef "))
                            {
                                string sym = line.Substring(7).Trim();
                                bool parent = stack.Count == 0 || stack.Peek();
                                stack.Push(parent && defines.Contains(sym));
                                continue;
                            }
                            if (line.StartsWith("#ifndef "))
                            {
                                string sym = line.Substring(8).Trim();
                                bool parent = stack.Count == 0 || stack.Peek();
                                stack.Push(parent && !defines.Contains(sym));
                                continue;
                            }
                            if (line.StartsWith("#else"))
                            {
                                if (stack.Count > 0)
                                {
                                    bool cur = stack.Pop();
                                    bool parent = stack.Count == 0 || stack.Peek();
                                    stack.Push(parent && !cur);
                                }
                                continue;
                            }
                            if (line.StartsWith("#endif"))
                            {
                                if (stack.Count > 0) stack.Pop();
                                continue;
                            }
                            if (line.StartsWith("#") || (stack.Count > 0 && !stack.Peek()))
                                continue;

                            var vm = varRe.Match(line);
                            if (!vm.Success) continue;
                            string varName = vm.Groups[1].Value;
                            bool ok = props.Contains(varName);
                            if (!ok && (varName.EndsWith("_ST") || varName.EndsWith("_TexelSize") || varName.EndsWith("_HDR")))
                            {
                                int idx = varName.LastIndexOf('_');
                                string baseProp = varName.Substring(0, idx);
                                ok = props.Contains(baseProp);
                            }
                            if (!ok)
                            {
                                Debug.LogError($"[Ro3Ios.Build] SRP Batcher mismatch in {Path.GetFileName(shaderPath)}: UnityPerMaterial var '{varName}' is not declared in Properties");
                                errorCount++;
                            }
                        }
                    }
                }
                checkedCount++;
            }

            Debug.Log($"[Ro3Ios.Build] SRP Batcher property check: {checkedCount} ported shaders checked, {errorCount} mismatch(es)");
            if (errorCount > 0)
                EditorApplication.Exit(1);
        }

        static string GetArg(string name, string defaultValue)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == name) return args[i + 1];
            }
            return defaultValue;
        }
    }
}
#endif
