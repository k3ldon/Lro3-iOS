#:package Mono.Cecil@0.11.6
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

var managed = args[0];
var hooksPath = args[1];

var skip = new Regex(@"^(UnityEngine(\.(?!UI\.dll$).+)?|Unity\.(?!TextMeshPro\.dll$).+|mscorlib|netstandard|System(\..+)?|Microsoft\..+|Ro3Ios\.Hooks)\.dll$");
var noInit = new Regex(@"^(RecoveryLaunchGate|HL\.Windows\..+|DeNA\.Anjin\.Launcher)$");

// AkUnitySoundEngine is linked for real on iOS (official Wwise SDK static libs),
// so its P/Invokes must resolve via __Internal like the other static libs.
var iosStaticLibs = new Regex(@"^(fsni|libfsni|xlua|libxlua|sqlite3|libsqlite3|cjson|ktx|RecastDll|AkUnitySoundEngine)(\.dll|\.so)?$", RegexOptions.IgnoreCase);

var windowsDll = new Regex(@"^(kernel32|user32|imm32|winmm|advapi32|gdi32|shell32|shcore|dwmapi|ntdll|ole32|psapi|version|dbghelp|setupapi|iphlpapi|ws2_32|winhttp|wininet|crypt32|comdlg32"
    + @"|ImSDK|gmesdk|AVProVideo|AVProVideoWinRT|libvlc|CrashSight64|httpdnsplugin|NetworkDiagnosis|windowsplugin|native-lib"
    + @"|winuiplugin|TXFFmpeg|TXSoundTouch)(\.dll)?$", RegexOptions.IgnoreCase);

using var hooks = AssemblyDefinition.ReadAssembly(hooksPath);
var streamingAssets = hooks.MainModule.GetType("Ro3Ios.Hooks.Paths").Methods.Single(m => m.Name == "StreamingAssets");
var clientHooksDataPath = hooks.MainModule.GetType("Ro3Ios.Hooks.Paths").Methods.Single(m => m.Name == "ClientHooksDataPath");
var bundleHooks = hooks.MainModule.GetType("Ro3Ios.Hooks.Bundles").Methods.Where(m => m.Name.StartsWith("LoadFromFile")).ToList();
var shaderFind = hooks.MainModule.GetType("Ro3Ios.Hooks.Shaders").Methods.Single(m => m.Name == "Find");
var materialCreate = hooks.MainModule.GetType("Ro3Ios.Hooks.Materials").Methods.Single(m => m.Name == "Create");
var materialCopy = hooks.MainModule.GetType("Ro3Ios.Hooks.Materials").Methods.Single(m => m.Name == "Copy");
var remapShader = hooks.MainModule.GetType("Ro3Ios.Hooks.Materials").Methods.Single(m => m.Name == "RemapShader");
var unityPc = hooks.MainModule.GetType("Ro3Ios.Hooks.Platform").Methods.Single(m => m.Name == "UnityPc");
var luaLog = hooks.MainModule.GetType("Ro3Ios.Hooks.Platform").Methods.Single(m => m.Name == "LuaLog");
var fixLoaded = hooks.MainModule.GetType("Ro3Ios.Hooks.Materials").Methods.Single(m => m.Name == "FixLoaded");
var fixInstance = hooks.MainModule.GetType("Ro3Ios.Hooks.Materials").Methods.Single(m => m.Name == "FixInstance");
var copyToAtlas = hooks.MainModule.GetType("Ro3Ios.Hooks.Textures").Methods.Single(m => m.Name == "CopyToAtlas");
var clearAtlas = hooks.MainModule.GetType("Ro3Ios.Hooks.Textures").Methods.Single(m => m.Name == "ClearAtlas");
var getTerrainAtlasFmt = hooks.MainModule.GetType("Ro3Ios.Hooks.Textures").Methods.Single(m => m.Name == "GetTerrainAtlasFormat");
var getSafeLmFmt = hooks.MainModule.GetType("Ro3Ios.Hooks.Textures").Methods.Single(m => m.Name == "GetSafeLightmapFormat");
var tryCopyLmPage = hooks.MainModule.GetType("Ro3Ios.Hooks.Textures").Methods.Single(m => m.Name == "TryCopyLightmapPageRgba32");
var luaOverride = hooks.MainModule.GetType("Ro3Ios.Hooks.Lua").Methods.Single(m => m.Name == "OverridePath");
var logsOnce = hooks.MainModule.GetType("Ro3Ios.Hooks.Logs").Methods.Single(m => m.Name == "Once");
var luaOverrideBytes = hooks.MainModule.GetType("Ro3Ios.Hooks.Lua").Methods.Single(m => m.Name == "OverrideBytes");
var authStart2 = hooks.MainModule.GetType("Ro3Ios.Hooks.Auth").Methods.Single(m => m.Name == "StartSdkLogin" && m.Parameters[3].ParameterType.FullName.Contains("System.Action`2"));
var authStart3 = hooks.MainModule.GetType("Ro3Ios.Hooks.Auth").Methods.Single(m => m.Name == "StartSdkLogin" && m.Parameters[3].ParameterType.FullName.Contains("System.Action`3"));
var getGatePem = hooks.MainModule.GetType("Ro3Ios.Hooks.Auth").Methods.Single(m => m.Name == "GetGatePublicKeyPem");
var serversType = hooks.MainModule.GetType("Ro3Ios.Hooks.Servers");
var srvGetWebBase = serversType.Methods.Single(m => m.Name == "GetWebBase");
var srvGetServerListUrls = serversType.Methods.Single(m => m.Name == "GetServerListUrls");
var srvGetStoreUrl = serversType.Methods.Single(m => m.Name == "GetStoreUrl");
var srvIsAllowedHttpGet = serversType.Methods.Single(m => m.Name == "IsAllowedHttpGet");
var srvIsAllowedRedemptionPost = serversType.Methods.Single(m => m.Name == "IsAllowedRedemptionPost");
var srvResolveMicroGates = serversType.Methods.Single(m => m.Name == "ResolveMicroGates");
var srvResolveGameGates = serversType.Methods.Single(m => m.Name == "ResolveGameGates");
var srvResolveIpAddress = serversType.Methods.Single(m => m.Name == "ResolveIpAddress");
var videoBridgeType = hooks.MainModule.GetType("Ro3Ios.Hooks.VideoBridge");
var videoBridgeMethods = videoBridgeType.Methods.Where(m => m.IsPublic && m.IsStatic).ToDictionary(m => m.Name);
var wwiseDump = hooks.MainModule.GetType("Ro3Ios.Hooks.WwiseDiag").Methods.Single(m => m.Name == "Dump");
var wwiseBankResult = hooks.MainModule.GetType("Ro3Ios.Hooks.WwiseDiag").Methods.Single(m => m.Name == "DumpBankResult");
var wwiseEnsureMainOut = hooks.MainModule.GetType("Ro3Ios.Hooks.WwiseDiag").Methods.Single(m => m.Name == "EnsureMainOutput");
var prefetchKick = hooks.MainModule.GetType("Ro3Ios.Hooks.Prefetch").Methods.Single(m => m.Name == "Kick");

var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(managed);
var rewritten = new List<(string File, byte[] Bytes)>();

foreach (var file in Directory.GetFiles(managed, "*.dll").OrderBy(f => f))
{
    var name = Path.GetFileName(file);
    if (skip.IsMatch(name)) continue;
    using var asm = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(file)), new ReaderParameters { AssemblyResolver = resolver });
    MethodReference? target = null;
    ModuleReference? internalMod = null;
    int redirected = 0, dead = 0, stubbed = 0, inits = 0, bundleLoads = 0, windowsCalls = 0, staticInternal = 0, shaderFinds = 0, platformChecks = 0, materials = 0, instances = 0;

    foreach (var type in asm.MainModule.GetTypes())
    {
        foreach (var method in type.Methods)
        {
            if (noInit.IsMatch(type.FullName))
            {
                int before = method.CustomAttributes.Count;
                for (int i = method.CustomAttributes.Count - 1; i >= 0; i--)
                    if (method.CustomAttributes[i].AttributeType.FullName == "UnityEngine.RuntimeInitializeOnLoadMethodAttribute")
                        method.CustomAttributes.RemoveAt(i);
                inits += before - method.CustomAttributes.Count;
            }

            if (type.FullName == "HybridCLR.RuntimeApi" && method.IsInternalCall)
            {
                StubReturningZero(method);
                stubbed++;
                continue;
            }

            if (method.HasPInvokeInfo)
            {
                string modName = method.PInvokeInfo.Module.Name;
                if (method.PInvokeInfo.EntryPoint != null && method.PInvokeInfo.EntryPoint.StartsWith("?"))
                {
                    // MSVC-mangled C++ entry points (e.g. HappyEngine.WwisePerformance.Runtime) do not exist in Clang/ARM64.
                    StubReturningDefault(method);
                    windowsCalls++;
                    continue;
                }
                if (iosStaticLibs.IsMatch(modName))
                {
                    internalMod ??= GetOrAddModuleReference(asm.MainModule, "__Internal");
                    method.PInvokeInfo.Module = internalMod;
                    staticInternal++;
                    continue;
                }
                if (windowsDll.IsMatch(modName))
                {
                    StubReturningDefault(method);
                    windowsCalls++;
                    continue;
                }
            }

            if (!method.HasBody) continue;

            if (type.FullName == "LA_Utils" && type.Properties.Any(p => p.Name == "Obf_i" && p.GetMethod == method)
                && method.Body.Instructions.Count == 2
                && method.Body.Instructions[0].OpCode == OpCodes.Ldc_I4_1)
            {
                method.Body.Instructions[0].OpCode = OpCodes.Call;
                method.Body.Instructions[0].Operand = asm.MainModule.ImportReference(unityPc);
                platformChecks++;
            }

            if (type.FullName == "HappyEngine.GS_Debug" && type.Properties.Any(p => p.Name == "ShowLog" && p.GetMethod == method)
                && method.Body.Instructions.Count == 2 && method.Body.Instructions[0].OpCode == OpCodes.Ldc_I4_1)
            {
                method.Body.Instructions[0].OpCode = OpCodes.Call;
                method.Body.Instructions[0].Operand = asm.MainModule.ImportReference(luaLog);
                platformChecks++;
            }

            if (type.FullName == "HappyEngine.Runtime.NewRuntimeSystem.RecoveryLuaRuntimeContext"
                || type.FullName == "HappyEngine.WorldStream.WorldStreamTool.TerrainLightmapInfo")
            {
            foreach (var inst in method.Body.Instructions.ToList())
            {
                if (inst.OpCode == OpCodes.Callvirt && inst.Operand is MethodReference brgMr &&
                    brgMr.DeclaringType.FullName == "UnityEngine.Rendering.BatchRendererGroup" &&
                    brgMr.Name == "RegisterMaterial")
                {
                    var il = method.Body.GetILProcessor();
                    il.InsertBefore(inst, il.Create(OpCodes.Dup));
                    il.InsertBefore(inst, il.Create(OpCodes.Call, asm.MainModule.ImportReference(fixLoaded)));
                    materials++;
                }
                else if (inst.OpCode == OpCodes.Callvirt && inst.Operand is MethodReference abMr &&
                         ((abMr.DeclaringType.FullName == "UnityEngine.AssetBundle" && abMr.Name == "LoadAllAssets") ||
                          (abMr.DeclaringType.FullName == "UnityEngine.AssetBundleRequest" && (abMr.Name == "get_asset" || abMr.Name == "get_allAssets"))))
                {
                    var next = inst.Next;
                    if (next != null && next.OpCode == OpCodes.Dup && next.Next != null && next.Next.OpCode == OpCodes.Pop)
                    {
                        next.Next.OpCode = OpCodes.Call;
                        next.Next.Operand = asm.MainModule.ImportReference(fixLoaded);
                    }
                    else
                    {
                        var il = method.Body.GetILProcessor();
                        il.InsertAfter(inst, il.Create(OpCodes.Call, asm.MainModule.ImportReference(fixLoaded)));
                        il.InsertAfter(inst, il.Create(OpCodes.Dup));
                    }
                    materials++;
                }
            }

            foreach (var inst in method.Body.Instructions)
                    if (inst.OpCode == OpCodes.Call && inst.Operand is MethodReference pr
                        && pr.DeclaringType.FullName == "UnityEngine.Application" && pr.Name == "get_platform")
                    {
                        inst.OpCode = OpCodes.Ldc_I4;
                        inst.Operand = 2;               // RuntimePlatform.WindowsPlayer
                        platformChecks++;
                    }
            }

            if (type.FullName == "Phonest.Net.SocketExt" && method.Name == "SetKeepAlive")
            {
                method.Body = new MethodBody(method);
                method.Body.GetILProcessor().Emit(OpCodes.Ret);
                platformChecks++;
            }

            if (type.FullName == "RO3.ClientSecurity.ClientContentTrustVerifier" && method.Name == "VerifyDetached")
            {
                method.Body = new MethodBody(method);
                method.Body.GetILProcessor().Emit(OpCodes.Ret);
                platformChecks++;
            }

            if (type.FullName == "RO3.ClientSecurity.ClientContentTrustVerifier" && method.Name == "RejectReparsePoints")
            {
                method.Body = new MethodBody(method);
                method.Body.GetILProcessor().Emit(OpCodes.Ret);
                platformChecks++;
            }

            if (type.FullName == "Ro3Emu.ClientHooks.Diagnostics" && method.Name == "Dir")
            {
                // <dataPath>/../ro3emu is the read-only .app parent on iOS: every PollCommandFile threw
                // IOException. Redirect to persistentDataPath/ro3emu so the command-file diagnostics work.
                // IMPORTANT: member references must be resolved from the assembly's own module (mscorlib
                // 4.0 scope); importing from the local .NET 10 corelib causes UnityLinker IL1005.
                MethodReference combine = null, createDir = null;
                foreach (var t2 in asm.MainModule.GetTypes())
                {
                    foreach (var m2 in t2.Methods)
                    {
                        if (!m2.HasBody) continue;
                        foreach (var ins2 in m2.Body.Instructions)
                        {
                            if (ins2.Operand is not MethodReference mr2) continue;
                            if (mr2.DeclaringType.FullName == "System.IO.Path" && mr2.Name == "Combine"
                                && mr2.Parameters.Count == 2
                                && mr2.Parameters.All(p => p.ParameterType.FullName == "System.String"))
                                combine ??= mr2;
                            if (mr2.DeclaringType.FullName == "System.IO.Directory" && mr2.Name == "CreateDirectory"
                                && mr2.Parameters.Count == 1 && mr2.Parameters[0].ParameterType.FullName == "System.String")
                                createDir ??= mr2;
                        }
                    }
                }
                if (combine != null && createDir != null)
                {
                    var appRef = asm.MainModule.GetTypeReferences().First(r => r.FullName == "UnityEngine.Application");
                    var getPersist = new MethodReference("get_persistentDataPath", asm.MainModule.TypeSystem.String, appRef) { HasThis = false };
                    method.Body = new MethodBody(method);
                    var il = method.Body.GetILProcessor();
                    il.Emit(OpCodes.Call, getPersist);
                    il.Emit(OpCodes.Ldstr, "ro3emu");
                    il.Emit(OpCodes.Call, combine);
                    il.Emit(OpCodes.Dup);
                    il.Emit(OpCodes.Call, createDir);
                    il.Emit(OpCodes.Pop);
                    il.Emit(OpCodes.Ret);
                    platformChecks++;
                }
            }

            if (type.FullName == "HappyEngine.Runtime.NewRuntimeSystem.NewResourceManager" && method.Name == "LoadLuaFromFile")
            {
                var readFile = type.Module.GetType("HappyEngine.Runtime.NewRuntimeSystem.LoadBytesUtils").Methods
                    .Single(m => m.Name == "LoadDataFromFilePath" && m.Parameters.Count == 2);
                var il = method.Body.GetILProcessor();
                var first = method.Body.Instructions[0];
                var original = il.Create(OpCodes.Pop);
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_1));
                il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(luaOverride)));
                il.InsertBefore(first, il.Create(OpCodes.Dup));
                il.InsertBefore(first, il.Create(OpCodes.Brfalse, original));
                il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_0));
                il.InsertBefore(first, il.Create(OpCodes.Call, readFile));
                il.InsertBefore(first, il.Create(OpCodes.Ret));
                il.InsertBefore(first, original);
                platformChecks++;
            }

            if (type.FullName == "HappyEngine.Runtime.NewRuntimeSystem.NewResourceManager" && method.Name == "LoadLuaBytesFromFile")
            {
                var il = method.Body.GetILProcessor();
                var first = method.Body.Instructions[0];
                var original = il.Create(OpCodes.Pop);
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_1));
                il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(luaOverrideBytes)));
                il.InsertBefore(first, il.Create(OpCodes.Dup));
                il.InsertBefore(first, il.Create(OpCodes.Brfalse, original));
                il.InsertBefore(first, il.Create(OpCodes.Ret));
                il.InsertBefore(first, original);
                platformChecks++;
            }

            if (type.FullName == "Script.CSharp.SDK.MetaSDKUtil" && method.Name == "Obf_BfA" && method.HasBody)
            {
                var insns = method.Body.Instructions;
                for (int i = 0; i + 2 < insns.Count; i++)
                {
                    if (insns[i].OpCode == OpCodes.Ldstr && (insns[i].Operand as string) == "[MetaSDKUtil] sdk proxy is not init" &&
                        insns[i + 2].OpCode == OpCodes.Call)
                    {
                        insns[i].OpCode = OpCodes.Nop; insns[i].Operand = null;
                        insns[i + 1].OpCode = OpCodes.Nop; insns[i + 1].Operand = null;
                        insns[i + 2].OpCode = OpCodes.Nop; insns[i + 2].Operand = null;
                        platformChecks++;
                    }
                }
            }

            if (type.FullName == "HappyEngine.TerrainColliderBake.ColliderBaker" && method.Name == "SetBakeMode" && method.HasBody)
            {
                var il = method.Body.GetILProcessor();
                var first = method.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_0));
                il.InsertBefore(first, il.Create(OpCodes.Starg_S, method.Parameters[0]));
                platformChecks++;
            }

            if (type.FullName == "HappyEngine.TerrainColliderBake.ColliderBaker" && method.Name == "CreateBakeStrategy" && method.HasBody)
            {
                var insns = method.Body.Instructions;
                for (int i = 0; i + 2 < insns.Count; i++)
                {
                    if (insns[i].OpCode == OpCodes.Ldfld && insns[i].Operand is FieldReference fr && fr.Name == "_bakeMode" &&
                        insns[i + 1].OpCode == OpCodes.Ldc_I4_1 &&
                        insns[i + 2].OpCode == OpCodes.Bne_Un_S)
                    {
                        insns[i + 1].OpCode = OpCodes.Ldc_I4_M1;
                        platformChecks++;
                        break;
                    }
                }
            }

            if (type.FullName == "HappyEngine.GPUDrivenTerrain.GPUDrivenTerrainSetterController" && method.Name == "SetAtlas" && method.HasBody)
            {
                var atlasMipmapsField = type.Fields.Single(f => f.Name == "atlasMipmaps");
                var hit = method.Body.Instructions.FirstOrDefault(ins =>
                    ins.OpCode == OpCodes.Ldc_I4_S && Convert.ToInt32(ins.Operand) == 12);
                if (hit != null)
                {
                    hit.OpCode = OpCodes.Ldarg_0;
                    hit.Operand = null;
                    var il = method.Body.GetILProcessor();
                    il.InsertAfter(hit, il.Create(OpCodes.Call, asm.MainModule.ImportReference(getTerrainAtlasFmt)));
                    il.InsertAfter(hit, il.Create(OpCodes.Ldfld, atlasMipmapsField));
                    platformChecks++;
                }
            }

            if (type.FullName == "HappyEngine.WorldStream.WorldStreamTool.TerrainLightmapVTLoader" && method.Name == "AllocateNewTexture" && method.HasBody)
            {
                var ldfldFmt = method.Body.Instructions.FirstOrDefault(ins =>
                    ins.OpCode == OpCodes.Ldfld && ins.Operand is FieldReference fr && fr.Name == "textureFormat");
                if (ldfldFmt != null)
                {
                    var il = method.Body.GetILProcessor();
                    il.InsertAfter(ldfldFmt, il.Create(OpCodes.Call, asm.MainModule.ImportReference(getSafeLmFmt)));
                    platformChecks++;
                }
            }

            if (type.FullName == "HappyEngine.WorldStream.WorldStreamTool.TerrainRenderTextureUpdater" && method.Name == "CopyPageDataToHandle" && method.HasBody)
            {
                var hdrField = type.Fields.Single(f => f.Name == "m_Header");
                var pageInfoField = type.Fields.Single(f => f.Name == "m_PageInfo");
                var hdrType = hdrField.FieldType.Resolve();
                var pageType = pageInfoField.FieldType.Resolve();
                var fTexFmt = hdrType.Fields.Single(f => f.Name == "textureFormat");
                var fBlockW = hdrType.Fields.Single(f => f.Name == "blockWidth");
                var fBlockH = hdrType.Fields.Single(f => f.Name == "blockHeight");
                var fBlockSz = hdrType.Fields.Single(f => f.Name == "blockSizeBytes");
                var fPageBlockY = pageType.Fields.Single(f => f.Name == "pageBlockCountY");
                var first = method.Body.Instructions[0];
                var il = method.Body.GetILProcessor();
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_1));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_2));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_3));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_S, method.Parameters[3]));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_S, method.Parameters[4]));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_S, method.Parameters[5]));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Ldfld, hdrField));
                il.InsertBefore(first, il.Create(OpCodes.Ldfld, fTexFmt));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Ldfld, hdrField));
                il.InsertBefore(first, il.Create(OpCodes.Ldfld, fBlockW));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Ldfld, hdrField));
                il.InsertBefore(first, il.Create(OpCodes.Ldfld, fBlockH));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Ldfld, hdrField));
                il.InsertBefore(first, il.Create(OpCodes.Ldfld, fBlockSz));
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Ldflda, pageInfoField));
                il.InsertBefore(first, il.Create(OpCodes.Ldfld, fPageBlockY));
                il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(tryCopyLmPage)));
                il.InsertBefore(first, il.Create(OpCodes.Brfalse_S, first));
                il.InsertBefore(first, il.Create(OpCodes.Ret));
                platformChecks++;
            }

            if (type.FullName == "Phonest.Common.Utils" && method.Name == "GenEncryptKeyFromToken" && method.HasBody)
            {
                foreach (var ins in method.Body.Instructions)
                {
                    if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s && s.Contains("BEGIN RSA PUBLIC KEY"))
                    {
                        ins.OpCode = OpCodes.Call;
                        ins.Operand = asm.MainModule.ImportReference(getGatePem);
                        platformChecks++;
                    }
                }
            }

            if (type.FullName == "HttpNetworkManager" && (method.Name == "Obf_Hcd" || method.Name == "Obf_icd") && method.HasBody)
            {
                var authTarget = method.Name == "Obf_Hcd" ? authStart2 : authStart3;
                method.Body.ExceptionHandlers.Clear();
                method.Body.Variables.Clear();
                method.Body.Instructions.Clear();
                var il = method.Body.GetILProcessor();
                il.Append(il.Create(OpCodes.Ldarg_0));
                il.Append(il.Create(OpCodes.Ldarg_1));
                il.Append(il.Create(OpCodes.Ldarg_2));
                il.Append(il.Create(OpCodes.Ldarg_3));
                il.Append(il.Create(OpCodes.Call, asm.MainModule.ImportReference(authTarget)));
                il.Append(il.Create(OpCodes.Ret));
                platformChecks++;
            }

            // AD_WwiseManager.ClearWaitLoadEvents no longer needs the stub patch:
            // Wwise is linked for real on iOS (official SDK static libs) and Init.bnk loads normally.

            if (type.FullName == "AkCommonUserSettings" && method.Name == "CopyTo" && method.HasBody
                && method.Parameters.Count == 1 && method.Parameters[0].ParameterType.Name == "AkInitSettings")
            {
                var il = method.Body.GetILProcessor();
                var first = method.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(wwiseEnsureMainOut)));
                platformChecks++;
            }

            if (type.FullName == "AkUnitySoundEngine" && method.Name == "StringFromIntPtrOSString" && method.HasBody)
            {
                // On iOS 2024.1.6 AkOSChar is char (UTF-8), whereas Windows AK.Wwise.Unity.API.dll
                // reads OSString as UTF-16 (StringFromIntPtrWString).
                var strAnsi = type.Methods.Single(m => m.Name == "StringFromIntPtrString");
                foreach (var ins in method.Body.Instructions)
                {
                    if (ins.OpCode == OpCodes.Call && ins.Operand is MethodReference mr && mr.Name == "StringFromIntPtrWString")
                    {
                        ins.Operand = strAnsi;
                        platformChecks++;
                    }
                }
            }

            if (type.FullName == "AD_WwiseManager" && method.HasBody)
            {
                // Audio diagnostics: dump every search path + bank file presence on device,
                // plus every bank load result. One-line inserts, original body untouched.
                if (method.Name is "SetupBankSearchPaths" or "LoadInitBank" or "CheckLoadTimeout" or "LoadWwiseBankMapping")
                {
                    var il = method.Body.GetILProcessor();
                    var first = method.Body.Instructions[0];
                    il.InsertBefore(first, il.Create(OpCodes.Ldstr, method.Name));
                    il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(wwiseDump)));
                    platformChecks++;
                }
                else if (method.Name == "<StartLoadBank>b__86_0" && method.Parameters.Count == 4
                         && method.Parameters[2].ParameterType.Name == "AKRESULT")
                {
                    var il = method.Body.GetILProcessor();
                    var first = method.Body.Instructions[0];
                    il.InsertBefore(first, il.Create(OpCodes.Ldarg_3));
                    il.InsertBefore(first, il.Create(OpCodes.Box, method.Parameters[2].ParameterType));
                    il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(wwiseBankResult)));
                    platformChecks++;
                }
            }

            if (type.FullName == "Obf_H.Obf_tC" && method.Name == "Obf_ahA" && method.HasBody)
            {
                // MeshUITextureAtlas defaults to DXT5 (12) which is unsupported on iOS Metal; use RGBA32 (4).
                foreach (var ins in method.Body.Instructions)
                {
                    if ((ins.OpCode == OpCodes.Ldc_I4_S && ins.Operand is sbyte sb && sb == 12) ||
                        (ins.OpCode == OpCodes.Ldc_I4 && ins.Operand is int iv && iv == 12))
                    {
                        ins.OpCode = OpCodes.Ldc_I4_4;
                        ins.Operand = null;
                        platformChecks++;
                    }
                }
            }

            if (type.FullName == "Obf_H.Obf_pC" && method.Name == "Obf_sGA" && method.HasBody)
            {
                // Source sprites from PC bundles are DXT5/DXT1 while atlas is RGBA32 on iOS Metal.
                // Route through Ro3Ios.Hooks.Textures.CopyToAtlas (GPU Blit -> CopyTexture fallback).
                FieldReference? dstField = null;
                foreach (var m2 in type.Methods)
                {
                    if (m2.Body == null) continue;
                    foreach (var ins in m2.Body.Instructions)
                        if (ins.Operand is FieldReference fr && fr.Name == "Obf_hbA")
                        { dstField = fr; break; }
                    if (dstField != null) break;
                }
                if (dstField != null)
                {
                    method.Body.ExceptionHandlers.Clear();
                    method.Body.Variables.Clear();
                    method.Body.Instructions.Clear();
                    var il = method.Body.GetILProcessor();
                    il.Append(il.Create(OpCodes.Ldarg_1));
                    il.Append(il.Create(OpCodes.Ldarg_2));
                    il.Append(il.Create(OpCodes.Ldarg_3));
                    il.Append(il.Create(OpCodes.Ldarg_S, method.Parameters[3]));
                    il.Append(il.Create(OpCodes.Ldarg_0));
                    il.Append(il.Create(OpCodes.Ldfld, dstField));
                    il.Append(il.Create(OpCodes.Call, asm.MainModule.ImportReference(copyToAtlas)));
                    il.Append(il.Create(OpCodes.Ret));
                    platformChecks++;
                }
            }

            if (type.FullName == "Obf_H.Obf_OC`1" && method.Name == "Obf_PGA" && method.HasBody)
            {
                int stlocIdx = -1;
                for (int i = 0; i < method.Body.Instructions.Count; i++)
                    if (method.Body.Instructions[i].OpCode == OpCodes.Stloc_0) { stlocIdx = i; break; }
                if (stlocIdx >= 0)
                {
                    while (method.Body.Instructions.Count > stlocIdx + 1)
                        method.Body.Instructions.RemoveAt(method.Body.Instructions.Count - 1);
                    method.Body.ExceptionHandlers.Clear();
                    var il = method.Body.GetILProcessor();
                    il.Append(il.Create(OpCodes.Ldarg_1));
                    il.Append(il.Create(OpCodes.Ldloc_0));
                    il.Append(il.Create(OpCodes.Call, asm.MainModule.ImportReference(clearAtlas)));
                    il.Append(il.Create(OpCodes.Ret));
                    platformChecks++;
                }
            }

            if ((type.FullName == "Ro3Emu.ClientHooks.UiTweaks" && method.Name == "HidePassword" ||
                 type.FullName == "Ro3Emu.ClientHooks.LoginGmBox" && method.Name == "Tick") && method.HasBody)
            {
                // Keep the password field visible on iOS multiplayer login and don't overwrite it with "offline+nogm".
                method.Body.ExceptionHandlers.Clear();
                method.Body.Variables.Clear();
                method.Body.Instructions.Clear();
                method.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
                platformChecks++;
            }

            if (type.FullName == "Ro3Emu.ClientHooks.GraphicsEnhancer" && method.HasBody)
            {
                if (method.Name is "MaintainPipeline" or "ApplyUrpSettings" or "ApplyCameraSettings" or "ApplyPostEffects")
                {
                    method.Body.ExceptionHandlers.Clear();
                    method.Body.Variables.Clear();
                    method.Body.Instructions.Clear();
                    method.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
                    platformChecks++;
                }
                else if (method.Name == "DetectDefaultPreset")
                {
                    method.Body.ExceptionHandlers.Clear();
                    method.Body.Variables.Clear();
                    method.Body.Instructions.Clear();
                    method.Body.Instructions.Add(Instruction.Create(OpCodes.Ldc_I4_0));
                    method.Body.Instructions.Add(Instruction.Create(OpCodes.Ret));
                    platformChecks++;
                }
            }

            if (type.FullName == "Ro3Emu.ClientHooks.GraphicsEnhancer" && method.Name == "PatchLuaQuality" && method.HasBody)
            {
                // The method re-runs every second from the Lua quality controller; the success Debug::Log is spam.
                // NOP only the ldstr/Log/nop triple; the Lua patching itself is idempotent and stays.
                var instrs = method.Body.Instructions.ToArray();
                for (int i = 0; i < instrs.Length; i++)
                {
                    if (instrs[i].OpCode == OpCodes.Ldstr && instrs[i].Operand is string s && s.Contains("Lua quality controllers patched"))
                    {
                        for (int j = i; j <= i + 2 && j < instrs.Length; j++)
                        {
                            instrs[j].OpCode = OpCodes.Nop;
                            instrs[j].Operand = null;
                        }
                        platformChecks++;
                    }
                }
            }

            if ((type.FullName == "Ro3Emu.ClientHooks.TopUpButton" || type.FullName == "Ro3Emu.ClientHooks.UrlRewrite") && method.HasBody)
            {
                foreach (var ins in method.Body.Instructions)
                {
                    if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s && s == "https://lagnarok.online/#tienda")
                    {
                        ins.OpCode = OpCodes.Call;
                        ins.Operand = asm.MainModule.ImportReference(srvGetStoreUrl);
                        platformChecks++;
                    }
                }
            }

            if (type.FullName == "Script.CSharp.SDK.MetaSDKUtil" && method.Name == "Obf_yfA" && method.HasBody)
            {
                ReplaceMethodBody(method, il =>
                {
                    il.Append(il.Create(OpCodes.Call, asm.MainModule.ImportReference(srvGetServerListUrls)));
                    il.Append(il.Create(OpCodes.Ret));
                });
                platformChecks++;
            }

            if (type.FullName == "GMT.GMTManager" && method.HasBody)
            {
                foreach (var ins in method.Body.Instructions)
                {
                    if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s && s == "https://lagnarok.online")
                    {
                        ins.OpCode = OpCodes.Call;
                        ins.Operand = asm.MainModule.ImportReference(srvGetWebBase);
                        platformChecks++;
                    }
                }
            }

            if (type.FullName == "Obf_dI" && method.HasBody)
            {
                if (method.Name == "Obf_wcd" && method.Parameters.Count == 1
                    && !method.Body.Instructions.Any(i => i.Operand is MethodReference mr && mr.Name == "IsAllowedHttpGet"))
                {
                    method.Body.SimplifyMacros();
                    var il = method.Body.GetILProcessor();
                    var first = method.Body.Instructions[0];
                    il.InsertBefore(first, il.Create(OpCodes.Ldarg, method.Parameters[0]));
                    il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(srvIsAllowedHttpGet)));
                    il.InsertBefore(first, il.Create(OpCodes.Brfalse, first));
                    il.InsertBefore(first, il.Create(OpCodes.Ldc_I4_1));
                    il.InsertBefore(first, il.Create(OpCodes.Ret));
                    method.Body.OptimizeMacros();
                    platformChecks++;
                }
                else if (method.Name == "RecoveryRedemption_IsAllowedPost" && method.Parameters.Count == 1)
                {
                    ReplaceMethodBody(method, il =>
                    {
                        il.Append(il.Create(OpCodes.Ldarg, method.Parameters[0]));
                        il.Append(il.Create(OpCodes.Call, asm.MainModule.ImportReference(srvIsAllowedRedemptionPost)));
                        il.Append(il.Create(OpCodes.Ret));
                    });
                    platformChecks++;
                }
            }

            if ((type.FullName == "Obf_DI" && method.Name == "Obf_YKD" ||
                 type.FullName.StartsWith("Phonest.Core.Platform.KcpClient/<ConnectAsync>d__", StringComparison.Ordinal) && method.Name == "MoveNext") && method.HasBody)
            {
                foreach (var ins in method.Body.Instructions)
                {
                    if ((ins.OpCode == OpCodes.Call || ins.OpCode == OpCodes.Callvirt)
                        && ins.Operand is MethodReference mr
                        && mr.DeclaringType.FullName == "System.Net.IPAddress"
                        && mr.Name == "Parse"
                        && mr.Parameters.Count == 1)
                    {
                        ins.OpCode = OpCodes.Call;
                        ins.Operand = asm.MainModule.ImportReference(srvResolveIpAddress);
                        platformChecks++;
                    }
                }
            }

            if (type.FullName == "Phonest.ClientForUnity.HappyEngineClient" && method.IsConstructor && !method.IsStatic
                && method.Parameters.Count == 1 && method.Parameters[0].ParameterType.FullName == "System.String[]"
                && method.HasBody && !method.Body.Instructions.Any(i => i.Operand is MethodReference mr && mr.Name == "ResolveMicroGates"))
            {
                method.Body.SimplifyMacros();
                var il = method.Body.GetILProcessor();
                var first = method.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg, method.Parameters[0]));
                il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(srvResolveMicroGates)));
                il.InsertBefore(first, il.Create(OpCodes.Starg, method.Parameters[0]));
                method.Body.OptimizeMacros();
                platformChecks++;
            }

            if (((type.FullName == "Phonest.Client.Internal.GateConnector" && (method.Name == "ConnectGate" || method.Name == "ConnectGateBindAvatar"))
                || (type.FullName == "Phonest.Client.GameClient" && method.Name == "SetCrossGateList"))
                && method.Parameters.Count >= 2 && method.Parameters[1].ParameterType.FullName == "System.String[]"
                && method.HasBody && !method.Body.Instructions.Any(i => i.Operand is MethodReference mr && mr.Name == "ResolveGameGates"))
            {
                method.Body.SimplifyMacros();
                var il = method.Body.GetILProcessor();
                var first = method.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg, method.Parameters[1]));
                il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(srvResolveGameGates)));
                il.InsertBefore(first, il.Create(OpCodes.Starg, method.Parameters[1]));
                method.Body.OptimizeMacros();
                platformChecks++;
            }

            if (type.FullName == "AVProVideoPlayerAdapter" && method.HasBody && method.Parameters.Count == 0)
                PatchAvProAdapter(method, ref platformChecks);

            if (type.FullName == "RenderHeads.Media.AVProVideo.Helper" && method.Name == "ConvertLongPathToShortDOS83Path" && method.HasBody)
            {
                // On iOS, GetShortPathName is stubbed to 0 and Helper prepends "\\?\" and replaces "/" with "\".
                // Return the original path unchanged so long iOS paths remain valid for VideoBridge.
                ReplaceMethodBody(method, il => { il.Append(il.Create(OpCodes.Ldarg_0)); il.Append(il.Create(OpCodes.Ret)); });
                platformChecks++;
            }

            if (type.FullName == "HappyEngine.Runtime.NewRuntimeSystem.SceneLoadManager" && method.Name == "RequestLoadScene" && method.HasBody)
            {
                // One-shot background warm-up of scene bundles, seeded when the first map load
                // is requested (AssetMetaMapper is populated by then).
                var il = method.Body.GetILProcessor();
                var first = method.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(prefetchKick)));
                Console.WriteLine($"[IosPatch] Prefetch.Kick injected into {type.FullName}.{method.Name}");
                platformChecks++;
            }

            if (type.FullName == "HappyEngine.Runtime.NewRuntimeSystem.AssetLogger" && method.Name == "ReleaseLog" && method.HasBody)
            {
                // Info-level asset logger emits ~1500 [LuaRecovery] lines per session. Silence info only;
                // ReleaseLogWarning/Error/Exception stay intact for real diagnostics.
                ReplaceMethodBody(method, il => il.Append(il.Create(OpCodes.Ret)));
                platformChecks++;
            }

            if (asm.Name.Name == "Ro3Emu.ClientHooks" && method.HasBody)
            {
                // Redirect ClientHooks logging to a dedup sink, collapsing per-second repeats
                // ([Ro3Emu.LuaPatches] NRE each tick, CustomAssets body requests, ResourceProbe, ...),
                // and point Application.dataPath lookups (ro3emu/custom-content.json, hats, palette,
                // controller.ini) to writable persistentDataPath/ro3_Data instead of read-only .app.
                foreach (var inst in method.Body.Instructions.ToList())
                {
                    if (inst.OpCode == OpCodes.Call && inst.Operand is MethodReference mr)
                    {
                        if (mr.DeclaringType.FullName == "UnityEngine.Debug"
                            && (mr.Name == "Log" || mr.Name == "LogWarning"))
                        {
                            inst.Operand = asm.MainModule.ImportReference(logsOnce);
                            platformChecks++;
                        }
                        else if (mr.DeclaringType.FullName == "UnityEngine.Application"
                            && mr.Name == "get_dataPath")
                        {
                            inst.Operand = asm.MainModule.ImportReference(clientHooksDataPath);
                            platformChecks++;
                        }
                    }
                }
            }

            if (type.FullName == "RenderHeads.Media.AVProVideo.MediaPlayer" && method.Name == "CreateMediaPlayer"
                && method.HasBody && !method.IsStatic && method.Parameters.Count == 0)
            {
                // WindowsMediaPlayer.InitialisePlatform fails its D3D11/GL graphicsDeviceType check on Metal and
                // logs two errors before falling back to NullMediaPlayer (which VideoBridge backs). Go straight
                // to NullMediaPlayer and keep the console clean.
                var createNull = type.Methods.FirstOrDefault(m => m.Name == "CreateMediaPlayerNull");
                if (createNull != null)
                {
                    ReplaceMethodBody(method, il =>
                    {
                        il.Append(il.Create(OpCodes.Call, createNull));
                        il.Append(il.Create(OpCodes.Ret));
                    });
                    platformChecks++;
                }
            }

            if (type.FullName == "RenderHeads.Media.AVProVideo.NullMediaPlayer" && method.HasBody)
                PatchNullMediaPlayer(asm.MainModule, type, method, videoBridgeMethods, ref platformChecks);

            if (type.FullName == "HappyEngine.Runtime.NewRuntimeSystem.AssetElement" && method.Name == "DoLoadCompleted")
            {
                var getAsset = type.Properties.Single(p => p.Name == "Asset").GetMethod;
                var il = method.Body.GetILProcessor();
                var first = method.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_0));
                il.InsertBefore(first, il.Create(OpCodes.Call, getAsset));
                il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(fixLoaded)));
                materials++;
            }

            if (type.Name == "AssetInfo" && method.Name == "SetAsset" && method.HasBody && method.Parameters.Count == 1)
            {
                var il = method.Body.GetILProcessor();
                var first = method.Body.Instructions[0];
                il.InsertBefore(first, il.Create(OpCodes.Ldarg_1));
                il.InsertBefore(first, il.Create(OpCodes.Call, asm.MainModule.ImportReference(fixLoaded)));
                materials++;
            }

            foreach (var inst in method.Body.Instructions)
            {
                if (inst.OpCode == OpCodes.Newobj && inst.Operand is MethodReference ctor && ctor.DeclaringType.FullName == "UnityEngine.Material"
                    && ctor.Parameters.Count == 1)
                {
                    var from = ctor.Parameters[0].ParameterType.FullName;
                    if (from != "UnityEngine.Shader" && from != "UnityEngine.Material") continue;
                    inst.OpCode = OpCodes.Call;
                    inst.Operand = asm.MainModule.ImportReference(from == "UnityEngine.Shader" ? materialCreate : materialCopy);
                    materials++;
                }

                if (inst.OpCode != OpCodes.Call || inst.Operand is not MethodReference mr) continue;

                if (mr.DeclaringType.FullName == "UnityEngine.Application" && mr.Name == "get_streamingAssetsPath")
                {
                    inst.Operand = target ??= asm.MainModule.ImportReference(streamingAssets);
                    redirected++;
                }
                else if (mr.DeclaringType.FullName == "UnityEngine.Shader" && mr.Name == "Find")
                {
                    inst.Operand = asm.MainModule.ImportReference(shaderFind);
                    shaderFinds++;
                }
                else if (mr.DeclaringType.FullName == "UnityEngine.AssetBundle" && mr.Name.StartsWith("LoadFromFile"))
                {
                    var hook = bundleHooks.FirstOrDefault(h => MatchesSignature(h, mr));
                    if (hook != null)
                    {
                        inst.Operand = asm.MainModule.ImportReference(hook);
                        bundleLoads++;
                    }
                }
            }
        }
    }

    var mem = new MemoryStream();
    asm.Write(mem);
    rewritten.Add((file, mem.ToArray()));
    Console.WriteLine($"[IosPatch] {name}: __Internal={staticInternal}, winStubs={windowsCalls}, streamingAssets={redirected}, bundles={bundleLoads}, shaders={shaderFinds}");
}

// Also patch CoreUtils.CreateEngineMaterial & Blitter.Initialize in Unity.RenderPipelines.Core.Runtime.dll
// so URP's FinalBlitPass & Blitter receive Metal-ported shaders BEFORE caching pass indices / LocalKeywords.
var coreRpPath = Path.Combine(managed, "Unity.RenderPipelines.Core.Runtime.dll");
if (File.Exists(coreRpPath))
{
    using var coreAsm = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(coreRpPath)), new ReaderParameters { AssemblyResolver = resolver });
    var coreMod = coreAsm.MainModule;
    var remapRef = coreMod.ImportReference(remapShader);
    var findRef = coreMod.ImportReference(shaderFind);

    var coreUtils = coreMod.GetType("UnityEngine.Rendering.CoreUtils");
    if (coreUtils != null)
    {
        var createStr = coreUtils.Methods.FirstOrDefault(m => m.Name == "CreateEngineMaterial" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "System.String");
        if (createStr != null && createStr.HasBody)
        {
            foreach (var ins in createStr.Body.Instructions)
                if (ins.OpCode == OpCodes.Call && ins.Operand is MethodReference mr && mr.DeclaringType.FullName == "UnityEngine.Shader" && mr.Name == "Find")
                    ins.Operand = findRef;
        }
        var createShd = coreUtils.Methods.FirstOrDefault(m => m.Name == "CreateEngineMaterial" && m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "UnityEngine.Shader");
        if (createShd != null && createShd.HasBody && !createShd.Body.Instructions.Any(i => i.Operand is MethodReference mr && mr.Name == "RemapShader"))
        {
            createShd.Body.SimplifyMacros();
            var il = createShd.Body.GetILProcessor();
            var first = createShd.Body.Instructions[0];
            il.InsertBefore(first, il.Create(OpCodes.Ldarg, createShd.Parameters[0]));
            il.InsertBefore(first, il.Create(OpCodes.Call, remapRef));
            il.InsertBefore(first, il.Create(OpCodes.Starg, createShd.Parameters[0]));
            createShd.Body.OptimizeMacros();
        }
    }

    var blitter = coreMod.GetType("UnityEngine.Rendering.Blitter");
    var init = blitter?.Methods.FirstOrDefault(m => m.Name == "Initialize" && m.Parameters.Count == 2);
    if (init != null && init.HasBody && !init.Body.Instructions.Any(i => i.Operand is MethodReference mr && mr.Name == "RemapShader"))
    {
        init.Body.SimplifyMacros();
        var il = init.Body.GetILProcessor();
        var first = init.Body.Instructions[0];
        il.InsertBefore(first, il.Create(OpCodes.Ldarg, init.Parameters[0]));
        il.InsertBefore(first, il.Create(OpCodes.Call, remapRef));
        il.InsertBefore(first, il.Create(OpCodes.Starg, init.Parameters[0]));
        il.InsertBefore(first, il.Create(OpCodes.Ldarg, init.Parameters[1]));
        il.InsertBefore(first, il.Create(OpCodes.Call, remapRef));
        il.InsertBefore(first, il.Create(OpCodes.Starg, init.Parameters[1]));
        init.Body.OptimizeMacros();
    }

    var coreMem = new MemoryStream();
    coreAsm.Write(coreMem);
    rewritten.Add((coreRpPath, coreMem.ToArray()));
    Console.WriteLine("[IosPatch] Unity.RenderPipelines.Core.Runtime.dll: patched CoreUtils.CreateEngineMaterial & Blitter.Initialize");
}

resolver.Dispose();

foreach (var (path, bytes) in rewritten)
{
    File.WriteAllBytes(path, bytes);
}

Console.WriteLine($"[IosPatch] Complete: {rewritten.Count} assemblies processed for iOS.");

static IEnumerable<TypeDefinition> FlattenTypes(TypeDefinition td)
{
    yield return td;
    foreach (var n in td.NestedTypes)
        foreach (var x in FlattenTypes(n)) yield return x;
}

static ModuleReference GetOrAddModuleReference(ModuleDefinition module, string name)
{
    foreach (var mod in module.ModuleReferences)
        if (mod.Name == name) return mod;
    var newMod = new ModuleReference(name);
    module.ModuleReferences.Add(newMod);
    return newMod;
}

static void StubReturningDefault(MethodDefinition method)
{
    method.PInvokeInfo = null;
    method.IsPInvokeImpl = false;
    method.ImplAttributes = MethodImplAttributes.IL | MethodImplAttributes.Managed;
    method.Body = new MethodBody(method);
    var il = method.Body.GetILProcessor();
    var ret = method.ReturnType;
    if (ret.FullName == "System.Void") il.Emit(OpCodes.Ret);
    else if (ret.FullName == "System.Boolean" || ret.FullName == "System.Int32" || ret.FullName == "System.UInt32" || ret.FullName == "System.Int16" || ret.FullName == "System.UInt16" || ret.FullName == "System.Byte")
    {
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Ret);
    }
    else if (ret.FullName == "System.Int64" || ret.FullName == "System.UInt64")
    {
        il.Emit(OpCodes.Ldc_I8, 0L);
        il.Emit(OpCodes.Ret);
    }
    else if (ret.FullName == "System.IntPtr")
    {
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Conv_I);
        il.Emit(OpCodes.Ret);
    }
    else
    {
        il.Emit(OpCodes.Ldnull);
        il.Emit(OpCodes.Ret);
    }
}

static void StubReturningZero(MethodDefinition method)
{
    method.IsInternalCall = false;
    method.Body = new MethodBody(method);
    var il = method.Body.GetILProcessor();
    il.Emit(OpCodes.Ldc_I4_0);
    il.Emit(OpCodes.Ret);
}

static bool MatchesSignature(MethodReference a, MethodReference b)
{
    if (a.Name != b.Name || a.Parameters.Count != b.Parameters.Count) return false;
    for (int i = 0; i < a.Parameters.Count; i++)
        if (a.Parameters[i].ParameterType.FullName != b.Parameters[i].ParameterType.FullName) return false;
    return true;
}

static void ReplaceMethodBody(MethodDefinition method, Action<ILProcessor> emit)
{
    method.Body.ExceptionHandlers.Clear();
    method.Body.Variables.Clear();
    method.Body.Instructions.Clear();
    emit(method.Body.GetILProcessor());
}

static void PatchAvProAdapter(MethodDefinition method, ref int platformChecks)
{
    if (method.Name == "Obf_k")
    {
        // Bypass Windows COM MMDeviceEnumerator WASAPI audio probe on iOS.
        ReplaceMethodBody(method, il => { il.Append(il.Create(OpCodes.Ldc_I4_1)); il.Append(il.Create(OpCodes.Ret)); });
        platformChecks++;
    }
    else if (method.Name == "Obf_I")
    {
        // Keep bypassing AVProWwiseBridge audio routing; VideoBridge plays AAC audio directly via AVFoundation.
        ReplaceMethodBody(method, il => il.Append(il.Create(OpCodes.Ret)));
        platformChecks++;
    }
}

static void PatchNullMediaPlayer(ModuleDefinition mod, TypeDefinition type, MethodDefinition method, Dictionary<string, MethodDefinition> bridge, ref int platformChecks)
{
    if (VideoPatchDispatch.NullMediaPlayerMap.TryGetValue(method.Name, out var entry))
    {
        var br = mod.ImportReference(bridge[entry.Target]);
        ReplaceMethodBody(method, il =>
        {
            if (entry.Mode <= 1) il.Append(il.Create(OpCodes.Ldarg_0));
            if (entry.Mode == 1) il.Append(il.Create(OpCodes.Ldarg_1));
            il.Append(il.Create(OpCodes.Call, br));
            il.Append(il.Create(OpCodes.Ret));
        });
        platformChecks++;
        return;
    }

    if (method.Name == "InternalGetTextureStereoPacking")
    {
        ReplaceMethodBody(method, il => { il.Append(il.Create(OpCodes.Ldc_I4_0)); il.Append(il.Create(OpCodes.Ret)); });
        platformChecks++;
        return;
    }

    var baseType = type.BaseType.Resolve();
    if (method.Name == "CloseMedia")
    {
        var br = mod.ImportReference(bridge["Close"]);
        var bc = mod.ImportReference(baseType.Methods.Single(m => m.Name == "CloseMedia"));
        ReplaceMethodBody(method, il =>
        {
            il.Append(il.Create(OpCodes.Ldarg_0));
            il.Append(il.Create(OpCodes.Call, br));
            il.Append(il.Create(OpCodes.Ldarg_0));
            il.Append(il.Create(OpCodes.Call, bc));
            il.Append(il.Create(OpCodes.Ret));
        });
        platformChecks++;
    }
    else if (method.Name == "Update")
    {
        var bu = mod.ImportReference(baseType.Methods.Single(m => m.Name == "UpdateSubtitles"));
        var brUpd = mod.ImportReference(bridge["Update"]);
        var brErr = mod.ImportReference(bridge["PollLastError"]);
        var fldErr = mod.ImportReference(baseType.Fields.Single(f => f.Name == "_lastError"));
        ReplaceMethodBody(method, il =>
        {
            method.Body.InitLocals = true;
            var errLoc = new VariableDefinition(mod.TypeSystem.Int32);
            method.Body.Variables.Add(errLoc);
            var done = il.Create(OpCodes.Ret);
            il.Append(il.Create(OpCodes.Ldarg_0));
            il.Append(il.Create(OpCodes.Call, bu));
            il.Append(il.Create(OpCodes.Ldarg_0));
            il.Append(il.Create(OpCodes.Call, brUpd));
            il.Append(il.Create(OpCodes.Ldarg_0));
            il.Append(il.Create(OpCodes.Call, brErr));
            il.Append(il.Create(OpCodes.Stloc, errLoc));
            il.Append(il.Create(OpCodes.Ldloc, errLoc));
            il.Append(il.Create(OpCodes.Brfalse, done));
            il.Append(il.Create(OpCodes.Ldarg_0));
            il.Append(il.Create(OpCodes.Ldloc, errLoc));
            il.Append(il.Create(OpCodes.Stfld, fldErr));
            il.Append(done);
        });
        platformChecks++;
    }
}

static class VideoPatchDispatch
{
    public static readonly Dictionary<string, (string Target, int Mode)> NullMediaPlayerMap = new(StringComparer.Ordinal)
    {
        // Mode 0: instance(this) -> VideoBridge.Target(this)
        ["Play"] = ("Play", 0), ["Pause"] = ("Pause", 0), ["Stop"] = ("Stop", 0), ["Dispose"] = ("Dispose", 0),
        ["IsLooping"] = ("IsLooping", 0), ["HasMetaData"] = ("HasMetaData", 0), ["CanPlay"] = ("CanPlay", 0),
        ["HasAudio"] = ("HasAudio", 0), ["HasVideo"] = ("HasVideo", 0), ["IsSeeking"] = ("IsSeeking", 0),
        ["IsPlaying"] = ("IsPlaying", 0), ["IsPaused"] = ("IsPaused", 0), ["IsFinished"] = ("IsFinished", 0),
        ["IsBuffering"] = ("IsBuffering", 0), ["GetDuration"] = ("GetDuration", 0), ["GetVideoWidth"] = ("GetVideoWidth", 0),
        ["GetVideoHeight"] = ("GetVideoHeight", 0), ["GetVideoFrameRate"] = ("GetVideoFrameRate", 0),
        ["GetVideoDisplayRate"] = ("GetVideoFrameRate", 0), ["GetTextureFrameCount"] = ("GetTextureFrameCount", 0),
        ["GetCurrentTime"] = ("GetCurrentTime", 0), ["GetPlaybackRate"] = ("GetPlaybackRate", 0),
        ["IsMuted"] = ("IsMuted", 0), ["GetVolume"] = ("GetVolume", 0), ["GetTexture"] = ("GetTexture", 0),
        // Mode 1: instance(this, arg1) -> VideoBridge.Target(this, arg1)
        ["SetLooping"] = ("SetLooping", 1), ["Seek"] = ("Seek", 1), ["SeekFast"] = ("Seek", 1),
        ["SetPlaybackRate"] = ("SetPlaybackRate", 1), ["MuteAudio"] = ("MuteAudio", 1), ["SetVolume"] = ("SetVolume", 1),
        ["OpenMedia"] = ("Open", 1),
        // Mode 2: static() -> VideoBridge.Target()
        ["GetVersion"] = ("GetVersion", 2), ["GetExpectedVersion"] = ("GetVersion", 2), ["RequiresVerticalFlip"] = ("RequiresVerticalFlip", 2),
    };
}
