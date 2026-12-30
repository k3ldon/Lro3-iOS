# Lro3-iOS — Native Ragnarok Online 3 Port for iOS (ARM64 / Metal)

🌐 **Language:** [Español](README.md) | English

Native iOS / iPadOS port of the **Ragnarok Online 3 (Lagnarök 3)** PC client, built with **Unity 2022.3.62f3 IL2CPP (ARM64)** + **Apple Metal** and packaged as an `.ipa` installable via **Sideloadly / AltStore / SideStore / TrollStore**.

> **Current Status (`v1.0.94` — 100% VFS World Shaders ported to Metal, universal multi-server support, incremental `official-140105` auto-updater, `/sdk/login` `client_version`, and native Wwise):**
> - **Complete multi-server selector & routing** (`v1.0.89`–`v1.0.90`): embedded list in [Ro3Servers.json](unity-template/Assets/Shell/Resources/Ro3Servers.json) with **Lro3** (`https://lagnarok.online`, default), **DawnRO3** (`https://dawnro3.com`), and **Chronicles RO** (`http://89.117.75.68:5380`), plus custom servers (host + `HTTP` / `MicroGate` / `GameGate` ports) saved in `Documents/custom-servers.json` and selection persisted in `UserDefaults`/`PlayerPrefs`.
>   - **Dual UI**: native launcher top bar (`main.m`) with a **`Cambiar ▾`** pill and cancelable `4s` countdown before entering Unity, plus a floating **`Servidor: … ▾`** pill inside Unity's Login screen ([ServerPickerOverlay.cs](hooks/ServerPickerOverlay.cs)) that hides automatically once past login.
>   - **Dynamic runtime routing** (`hooks/ServerEndpoints.cs`, `hooks/Servers.cs`, `tools/IosPatch.cs`): redirects `Auth.cs` (`/api/auth/*`, `/sdk/login` sending `client_version` from `state.json`/server config, `/ro3emu/gate-key.pem` with per-server token isolation), `MetaSDKUtil` (`/serverlist/v2/168/serverlist.json`), `GMTManager`, `Obf_dI`, `HappyEngineClient` (`MicroGate`), `GateConnector`/`GameClient` (`GameGate`), and resolves DNS hostnames in `Obf_DI` and `KcpClient` (`ResolveIpAddress`). Includes ATS allowance (`NSAllowsArbitraryLoads`) for direct HTTP servers.
> - **World entry and Wwise audio verified on real iPhone**: login with **2FA (Google Authenticator)**, open-world map loading (`Southern Sograt` / `10527`) with **0 3D stand-in materials**, **0 shader fallbacks**, Wwise audio (`Init.bnk` + `LoadBank#1`–`#5` → `AK_Success`), and heap within the Jetsam limit (`~241–306 MB` Unity heap; `3376 MB` limit).
> - **100% of VFS world shaders ported to Metal (`v1.0.94` — `75+` shaders & aliases)**: Batches 1–3 plus the **final 15 VFS world shaders** (`Base/GpuInstancingGroundBlendGrass`, `Base/ModelCrack`, `Base/ModelLava`, `Base/ModelMapMask`, `Base/ModelParallaxStartSky`, `Base/ModelSkyboxWithFog`, `Base/ParallaxFlowMap_PM`, `Base/RedDragon`, `Base/ScalableCircleRing`, `Base/ScalableCircleTriangle`, `FancyScrollViewGallery/Voronoi`, `HappyEngine/EnvReflection/ReflectionPlane`, `Jaihk662/CL/AllInOne`, `ROMeta/3DCharacter/Fur`, and `Shader Graphs/ArnoldStandardSurface`), validated automatically in CI by `ShaderValidatorTests.cs`.
> - **BRG/Entities Graphics + SRP Batcher integration** (`DOTS_INSTANCING_ON`, instanced props, `UnityPerMaterial`), **background bundle preloading** (`hooks/Prefetch.cs`), log deduplication (`hooks/Logs.cs`), and `ro3emu/` redirection (`Paths.ClientHooksDataPath()` → `Documents/ro3_Data`) for writable `Ro3Emu.CustomContent` cache.
> - **Tests & CI**: unit tests + shader validation (`tools/serverlist-tests` + `ShaderValidatorTests.cs`), automatic inclusion of `PrivacyInfo.xcprivacy` in `UnityFramework`, and `E2E iOS Simulator` gate targeting `iPhone` / `iOS` ([e2e-simulator.yml](.github/workflows/e2e-simulator.yml)).
> - Does not include proprietary game files in the repository (the `ro3_Data` data package is transferred to the device from the PC client).

---

## Port Architecture

The original PC client is Unity **2022.3.62f3** (Mono x64, DirectX 11, DXT1/DXT5/BC7/Crunch textures, Windows `.dll` native libraries, and a custom `RO3V` VFS). To run natively on iOS ARM64 without JIT:

### 1. Static Native Libraries (`native/` and `unity-template/Assets/Plugins/iOS/`)
All Windows P/Invoke calls are rewritten to `"__Internal"` to link statically inside `UnityFramework`:
- **`native/xlua/` (`libxlua.a`)**: Lua 5.4.1 + xLua + `ro3_chunk.c` (decoder for the client's 13,488 encrypted `LuaT` chunks).
- **`unity-template/Assets/Plugins/iOS/fsni_darwin.c`**: POSIX/Darwin reimplementation of `fsni` (`FileStreamNI`) to read the VFS without the Windows DLL.
- **`native/tex/` (`ro3_tex.cpp` + `bcdec.h` + `crn_decomp.h` + `etcpak/`)**: Native ARM64 NEON decoder/transcoder compiled into `libPlugins.a`. Converts `DXT1`, `DXT5`, `BC7`, and `Crunch` textures to Apple Metal-native **`ETC2_RGB` / `ETC2_RGBA8`** (`4x–8x` less RAM than `RGBA32`), falling back to `RGBA32` only when dimensions are not multiples of 4.
- **`unity-template/Assets/Plugins/iOS/stubs_ios.c` & `native/audio/wwise_ios_shim.c`**: Native C stubs for PC libraries without iOS support (`winuiplugin`, `TXFFmpeg`, `TXSoundTouch`, Windows symbols of `AVProVideo` whose iOS playback runs via `VideoBridge` in `hooks/Video.cs`). **Wwise is no longer stubbed**: since `v1.0.83` the port links the official **Wwise 2024.1.6 iOS** static libraries (matching the version/ABI of the game soundbanks) alongside `wwise_ios_shim.c` (missing SWIG/Windows exports and UTF-8 helpers).

### 2. CIL Patches with Mono.Cecil (`tools/IosPatch.cs`)
Patched assemblies live in `unity-template/Assets/Plugins/Game/` and all patches are mirrored in `tools/IosPatch.cs`:
- **P/Invoke & SQLite Redirection**: Windows DLLs → `"__Internal"`; `sqlite3` → `"__Internal"`; no-op for `SocketExt.SetKeepAlive`.
- **Integrity & iOS Paths**: Disables Windows-only checks (`ClientContentTrustVerifier.VerifyDetached`, `RejectReparsePoints`, `LauncherProofGuard`), redirects `Diagnostics.Dir` to `Application.persistentDataPath/ro3emu`, and redirects `Application.dataPath` inside `Ro3Emu.ClientHooks` to `Paths.ClientHooksDataPath()` (`Documents/ro3_Data`) to avoid write errors in the read-only `.app` bundle.
- **Bundles & VFS (`hooks/Bundles.cs`)**: Hooks `AssetBundle.LoadFromFile*` to unpack `RO3V` containers, applies 16-byte alignment for `UnityFS v7+`, switches `m_TargetPlatform` from `19` (`StandaloneWindows64`) to `9` (`iOS`), and streams/transcodes `Texture2D` and `Cubemap` textures from `.resS` to `ETC2`/`RGBA32` inside `Library/Caches/bundle-cache-v7` (normalized by relative path to avoid cache duplication across reinstalls).
- **Wwise Audio (`Audio.Runtime.dll` + official libs)**: `AD_WwiseManager.ClearWaitLoadEvents` sets `loadedInitBank = true` and runs `ExecuteWaitInitCallbacks()` after the `Init.bnk` timeout, preventing startup deadlock. Since `v1.0.82`–`v1.0.84` audio works: `AkUnitySoundEngine` P/Invokes marshalled as UTF-8 (`LPStr`), shifted 2025.1 SWIG entry points remapped, and official **Wwise 2024.1.6 iOS** static libs linked into `libPlugins.a`. The dead 2025.1 callback `eCategory_get` was removed from Hooks.
- **Authentication + 2FA & Multi-Server Routing (`hooks/Auth.cs`, `Servers.cs`, `ServerEndpoints.cs`, `Happyengine.Network.dll`, `Phonest.*`)**:
  - Intercepts `HttpNetworkManager.Obf_Hcd` / `Obf_icd` to authenticate via `POST /api/auth/login` → native 6-digit modal (`POST /api/auth/login/2fa`) → `POST /api/auth/launchcode` → `/sdk/login` (with direct fallback to `/sdk/login` when a server does not expose `/api/auth`), isolating `gate-key.pem` and saved tokens (`ro3ios_web_server`) per server.
  - Patches `Phonest.Common.Utils.GenEncryptKeyFromToken`, `MetaSDKUtil.Obf_yfA`, `GMTManager`, `Obf_dI`, `Obf_DI`, `KcpClient`, `HappyEngineClient`, `GateConnector`, and `GameClient.SetCrossGateList` to apply `WebBase`, `httpPort`, loopback IP rescue behind proxies, `microGatePort`/`gameGatePort` overrides, and DNS resolution.
- **Terrain, Lightmaps & Collisions (`GPUDrivenTerrain` + `WorldStream` + `TerrainColliderBake`)**:
  - `GPUDrivenTerrainSetterController.SetAtlas` uses the actual format of `atlasMipmaps[0]` instead of `TextureFormat.DXT5` (which aborted `SubsceneManager` and left loading stuck at `95%`).
  - `TerrainLightmapVTLoader.AllocateNewTexture` and `TerrainRenderTextureUpdater.CopyPageDataToHandle` transcode `DXT1/DXT5/BC7` lightmap pages to `ETC2_RGB`/`ETC2_RGBA8` on the fly.
  - `ColliderBaker.SetBakeMode` / `CreateBakeStrategy` force `BakeMode.CPU` (`CPUBakeStrategy`), avoiding the `Kernel 'CSMain' not found` error.
- **UI, Atlas, Video & Lua (`hooks/Textures.cs`, `hooks/Clicks.cs`, `hooks/Video.cs`, `hooks/Lua.cs`, `Ro3Emu.ClientHooks.dll`)**:
  - `MeshUITextureAtlas` (`Obf_H.Obf_tC.Obf_ahA`) switched to `RGBA32`; `Obf_sGA` / `Obf_PGA` hooked to `Textures.CopyToAtlas` (GPU `Blit` → `CopyTexture`) and `Textures.ClearAtlas`.
  - `RenderHeads.Media.AVProVideo.NullMediaPlayer` wired to `VideoBridge` (`hooks/Video.cs`) backed by `UnityEngine.Video.VideoPlayer` (AVFoundation hardware H.264 + direct AAC audio).
  - `Lua_LazyClass.lua` embedded in `Ro3Ios.Hooks.dll` and hooked into `HappyEngine.Resource.NewResourceManager.LoadLua*` to tolerate PC widgets absent on mobile.
  - Disabled `GraphicsEnhancer` PC overrides (`MaintainPipeline`, `ApplyUrpSettings`, `ApplyCameraSettings`, `ApplyPostEffects`) and disabled `UiTweaks.HidePassword` / `LoginGmBox.Tick` to allow real-password login.

### 3. Shell & Metal Shaders (`unity-template/Assets/Shell/` and `Assets/Editor/BuildIos.cs`)
- **`BuildIos.cs`**: Configures Landscape orientation, `activeInputHandler = 2` (Legacy + InputSystem so `Touchscreen` reaches `InputSystemUIInputModule`), `m_BrgStripping = 2` (Keep All), and imports Unity `2022.3.62f3` built-in shaders, TextMeshPro `3.0.9`, and `LiberationSans.ttf` in CI.
- **`GameInit.cs`**: Initializes `TMP_Settings`, fallback font, and `UIAnimationSettings._instance` with all 9 event/animation flags enabled (required for `UI_Sys_LoginPanel_End` to transition to character selection).
- **`ShaderFixer.cs` + `hooks/Materials.cs`**: Replaces D3D11/PC shaders with Metal ports in `Ro3Shaders/Game/` and aliases in `ShaderAliases`. Ported from DXBC disassembly of bundle `b2/b27aef35c2b67c45.bundle` (443 shaders): `Base/ModelObject(+Alpha/AlphaBlend)` (includes `ModelObject.hlsl`: `_MainTex`/`_BaseMap`, `_Color`/`_BaseColor`, detail/height fog/fresnel/emissive/URP lighting), `Base/ModelObjectAlphaSkin4` + `ModelObjectSkin.hlsl` (texture-based matrix GPU skinning), `Base/ModelGrassMesh` (GPU instancing with per-blade data texture), `ROMeta/3DCharacter/BattleBase(+AlphaBlend)` and `ShowBase`, `Base/SkyBox`, `Base/ModelCrystal*`, `Base/ROMeta_PlanarReflection`, `Base/RoThreeWater`/`RooWater`, `Base/ModelUnlit`, `Base/CloudSea`, `Base/URPTerrain`, `Base/ModelGround*`/`ModelLeaf`/`ModelTree_Grow`, `Shader Graphs/ModelShader*`/`GroundShader`/`PhysicalMaterial3DsMax*`/`Decal`/`DefaultVFXSG`, `HappyEngine/DOTSAnimation/Default`, `RO/Model/ExtraRender2DShader`, `Spine/SkeletonGraphic*` + `Spine/*`, `HappyEngine/UberFx/Indicator(+Rectangle, ParticleOpaque)`, `UI/VTDrawTexture`, `UI/InGame/SkillIndicatorSimple`, `UI/UIChickenMiniMapPoisonMask`, `v1.0.85` UI batch (`CornerRounder`, `UIFillSoft`, `GuideMask`, `UIExt_*`, `GUI/Text` alias), plus safe fallbacks (`Hidden/Ro3Ios/Fallback`, `Fallback3D`, `Invisible`, hiding `Spine/Special/HiddenPass` and `*/CASTER`). Scene shaders include `DOTS_INSTANCING_ON` + `UNITY_DOTS_INSTANCING` with instanced material props and full `UnityPerMaterial` in `Properties` (required by BRG/Entities Graphics + SRP Batcher). Disables Metal-incompatible features (keeping `GPUDrivenTerrainRenderFeature` active for `CPUInstance`) and calls `Resources.UnloadUnusedAssets()` on scene changes.
- **`HudLayout.cs` / `TipClose.cs` / `UiDump.cs` / `ShellProbe.cs`**: SafeArea, *Skills* and *Attributes* buttons next to Bag (detected via `ScrollRect`), touch-to-close tooltips, and diagnostics in `Documents/game_live.log`.
- **Cubemap Transcoding (`v1.0.63`)**: alongside `Texture2D`, `hooks/Bundles.cs` transcodes `Cubemap` (ClassID 89) and `BC6H` (fmt 24) to ETC2 in `bundle-cache-v7`, fixing magenta ground/water (`PurpleNebula2048`).

---

## Repository Structure

```text
Lro3-iOS/
├── .github/workflows/
│   ├── build-ipa.yml                 # CI pipeline: Tests -> GameCI (Linux) -> Xcode Archive + IPA (macos-15)
│   └── e2e-simulator.yml             # Simulator E2E gate for launcher and server picker
├── hooks/                            # Ro3Ios.Hooks.dll (Auth, Bundles, Logs, Materials, Paths, Prefetch,
│   │                                 #   ServerEndpoints, ServerPickerOverlay, Servers, Textures, Video, WwiseDiag)
│   └── Lua/Lua_LazyClass.lua         # Safe Lua stand-in for mobile views/widgets
├── native/
│   ├── audio/wwise_ios_shim.c      # SWIG/MSVC shims for AK.Wwise.Unity.API.dll on Wwise iOS SDK
│   ├── launcher/main.m               # UIKit native launcher (countdown, server picker, languages)
│   ├── tex/                          # ro3_tex.cpp + bcdec.h + crn_decomp.h + etcpak (BCn/Crunch -> ETC2/RGBA32)
│   └── xlua/                         # libxlua.a build scripts + ro3_chunk.c
├── shaders/builtin.txt               # List of Unity 2022.3.62f3 built-in shaders included in the build
├── tools/
│   ├── IosPatch.cs                   # Mono.Cecil replication of all DLL patches
│   └── serverlist-tests/             # xUnit suite (32 tests) for Ro3Servers.json, ServerEndpoints, and client_version
├── PrivacyInfo.xcprivacy             # Privacy Manifest bundled and validated in CI inside UnityFramework
├── README.md / README.en.md          # Documentation in Spanish and English
└── unity-template/
    ├── Assets/Editor/BuildIos.cs     # Shaders/fonts, HTTP ATS, PlayerSettings, and Xcode export
    ├── Assets/Plugins/Game/          # Pre-patched game assemblies + Ro3Ios.Hooks.dll
    ├── Assets/Plugins/iOS/           # fsni_darwin.c, stubs_ios.c, libxlua.a
    ├── Assets/Shell/                 # GameInit, ShaderFixer, WorldCompat, HudLayout, Updater/, Resources/Ro3Servers.json
    └── Assets/link.xml               # Preservation rules for UnityLinker / IL2CPP
```

---

## CI/CD Pipeline (`.github/workflows/build-ipa.yml`)

1. **`serverlist-tests` (`ubuntu-latest`)**:
   - Runs `dotnet test tools/serverlist-tests/Ro3Ios.ServerList.Tests.csproj` validating `Ro3Servers.json` and `ServerEndpoints`.
2. **`export-xcode` (`ubuntu-latest` + GameCI `unity-builder`)**:
   - Downloads Unity `2022.3.62f3` built-in shaders and the `com.unity.textmeshpro@3.0.9` package.
   - Executes `Ro3Ios.Editor.BuildIos.Build` to generate the Xcode project with IL2CPP ARM64 and the `UnityFramework` base.
3. **`build-ipa` (`macos-15` / Xcode)**:
   - Compiles `fsni_darwin.c`, `stubs_ios.c`, `wwise_ios_shim.c`, `ro3_tex.cpp`, and `etcpak` (ARM64 `-O3`) into `libPlugins.a`, linking `libxlua.a` and the official Wwise 2024.1.6 libs.
   - Copies `PrivacyInfo.xcprivacy` (validated with `plutil -lint`), configures `UIFileSharingEnabled` + `NSAppTransportSecurity`, builds an unsigned Xcode archive (`CODE_SIGNING_ALLOWED=NO`), validates the `.ipa`, and uploads it as the `Lro3-iOS-IPA` artifact.
4. **`trigger-e2e` (`ubuntu-latest` → `e2e-simulator.yml`)**:
   - Triggers the `E2E iOS Simulator` workflow to verify UI labels, server status, and the server picker (`server-picker-verified`).

---

## iPhone Installation (Sideloading)

1. Download `Lro3-iOS.ipa` from [Releases](https://github.com/k3ldon/Lro3-iOS/releases).
2. Install it on your iPhone/iPad using **Sideloadly** (or **AltStore / SideStore / TrollStore**).
3. Copy the `ro3_Data` folder from the PC client into the app's `Documents` folder (`LagnarokRO3`) via Finder / Apple Devices / iTunes (`UIFileSharingEnabled = true`) or via AFC/USB.
4. Open the app, sign in with your account, and enter your **2FA** code if enabled.

---

## Known Limitations (`v1.0.94`)

- **Pending physical-device validation (`v1.0.94`)**: the base flow on **Lro3** (`v1.0.89`) is verified on a physical iPhone entering the world with Wwise audio and zero shader fallbacks; the 15 final world shaders (`v1.0.94`), incremental `140104 → 140105` patching via `UpdateScreen`, login with `client_version=official-140105`, live server-picker switching, and world entry against **Chronicles RO** still need physical-device validation.
- **Specialized shaders**: all VFS world shaders are ported/aliased through `v1.0.94` (`75+` shaders & aliases checked by `ShaderValidatorTests.cs`); only custom `PostFX` variants remain disabled (`Materials.BrokenFeatureTypes`), and character outlines/shadows (`UV2Outline`, `ModelShadowShader`, `OutlineShader`, `Spine/Special/HiddenPass`) are intentionally hidden.
- **`Base/ModelGrassMesh`**: PC VS bit packing was approximated (halfs via `f16tof32`, linear texel indexing) — GPU grass positions/scale may differ slightly from the PC client.
- **Audio & Video**: **Working Wwise audio** verified on iPhone since `v1.0.83`/`v1.0.89` (official 2024.1.6 libs linked); `AVProVideo` is wired to `VideoBridge` ([hooks/Video.cs](hooks/Video.cs)) backed by `UnityEngine.Video.VideoPlayer` (AVFoundation hardware H.264 + direct AAC audio; porting EN/ES `.srt` subtitles from `Lro3` and cutscene device validation pending).
- **Memory limit with free certificate**: Without the `increased-memory-limit` entitlement (Sideloadly with a free Apple ID), iOS enforces a ~3.3 GB Jetsam cap; ETC2 transcoding keeps current Unity usage around ~241–306 MB.
- **Distribution**: Not suitable for the public App Store (Guidelines 5.2/2.5.2); Ad-Hoc/SideStore only.

---

## Lro3 Ecosystem

- 📦 **Authoritative Server**: [k3ldon/Lro3](https://github.com/k3ldon/Lro3) (`official-140105`)
- 💻 **PC Client & Launcher**: [k3ldon/Lro3-Cliente](https://github.com/k3ldon/Lro3-Cliente) (`RO3Launcher.exe` v1.2.30)
- 🤖 **Android Client (ARM64 IL2CPP)**: [k3ldon/Lro3-Android](https://github.com/k3ldon/Lro3-Android) (`v1.0.92`)
- 📊 **Web Control Panel**: [cp.lagnarok.online](https://cp.lagnarok.online)
