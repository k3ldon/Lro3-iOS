# Lro3-iOS — Port Nativo de Ragnarok Online 3 para iOS (ARM64 / Metal)

🌐 **Idioma:** Español | [English](README.en.md)

Port del cliente PC de **Ragnarok Online 3 (Lagnarök 3)** a **Apple iOS / iPadOS** compilado con **Unity 2022.3.62f3 IL2CPP (ARM64)** + **Apple Metal** y empaquetado como `.ipa` instalable vía **Sideloadly / AltStore / SideStore / TrollStore**.

> **Estado actual (`v1.0.94` — 100% VFS World Shaders portados a Metal, multi-servidor universal, auto-updater incremental `official-140105`, `client_version` en `/sdk/login` y Wwise nativo):**
> - **Selector y enrutamiento multi-servidor completo** (`v1.0.89`–`v1.0.90`): lista embebida en [Ro3Servers.json](unity-template/Assets/Shell/Resources/Ro3Servers.json) con **Lro3** (`https://lagnarok.online`, por defecto), **DawnRO3** (`https://dawnro3.com`) y **Chronicles RO** (`http://89.117.75.68:5380`), más servidores personalizados (host + puertos `HTTP` / `MicroGate` / `GameGate`) guardados en `Documents/custom-servers.json` y selección persistida en `UserDefaults`/`PlayerPrefs`.
>   - **UI doble**: barra superior del launcher nativo (`main.m`) con píldora **`Cambiar ▾`** y cuenta regresiva cancelable de `4s` antes de entrar a Unity, más píldora flotante **`Servidor: … ▾`** dentro de la pantalla de Login en Unity ([ServerPickerOverlay.cs](hooks/ServerPickerOverlay.cs)) que se oculta automáticamente al avanzar del login.
>   - **Enrutamiento dinámico en runtime** (`hooks/ServerEndpoints.cs`, `hooks/Servers.cs`, `tools/IosPatch.cs`): redirige `Auth.cs` (`/api/auth/*`, `/sdk/login` enviando `client_version` desde `state.json`/servidor, `/ro3emu/gate-key.pem` con aislamiento de token por servidor), `MetaSDKUtil` (`/serverlist/v2/168/serverlist.json`), `GMTManager`, `Obf_dI`, `HappyEngineClient` (`MicroGate`), `GateConnector`/`GameClient` (`GameGate`), y resuelve hostnames DNS en `Obf_DI` y `KcpClient` (`ResolveIpAddress`). Incluye permiso ATS (`NSAllowsArbitraryLoads`) para servidores HTTP directos.
> - **Entrada al mundo y audio Wwise verificados en iPhone real**: login con **2FA (Google Authenticator)**, carga de mapa en mundo abierto (`Southern Sograt` / `10527`) con **0 stand-in materials 3D**, **0 fallbacks de shaders**, audio Wwise (`Init.bnk` + `LoadBank#1`–`#5` → `AK_Success`) y heap dentro del límite Jetsam (`~241–306 MB` Unity heap; límite `3376 MB`).
> - **100% de shaders de mundo del VFS portados a Metal (`v1.0.94` — `75+` shaders y alias)**: Batches 1–3 más los **15 shaders finales del VFS** (`Base/GpuInstancingGroundBlendGrass`, `Base/ModelCrack`, `Base/ModelLava`, `Base/ModelMapMask`, `Base/ModelParallaxStartSky`, `Base/ModelSkyboxWithFog`, `Base/ParallaxFlowMap_PM`, `Base/RedDragon`, `Base/ScalableCircleRing`, `Base/ScalableCircleTriangle`, `FancyScrollViewGallery/Voronoi`, `HappyEngine/EnvReflection/ReflectionPlane`, `Jaihk662/CL/AllInOne`, `ROMeta/3DCharacter/Fur` y `Shader Graphs/ArnoldStandardSurface`), validados automáticamente en CI con `ShaderValidatorTests.cs`.
> - **Integración BRG/Entities Graphics + SRP Batcher** (`DOTS_INSTANCING_ON`, props instanced, `UnityPerMaterial`), **pre-carga de bundles en segundo plano** (`hooks/Prefetch.cs`), deduplicación de logs (`hooks/Logs.cs`) y redirección de `ro3emu/` (`Paths.ClientHooksDataPath()` → `Documents/ro3_Data`) para caché escribible de `Ro3Emu.CustomContent`.
> - **Tests y CI**: pruebas unitarias + validación de shaders (`tools/serverlist-tests` + `ShaderValidatorTests.cs`), inclusión automática de `PrivacyInfo.xcprivacy` en `UnityFramework`, y gate `E2E iOS Simulator` sobre `iPhone` / `iOS` ([e2e-simulator.yml](.github/workflows/e2e-simulator.yml)).
> - No incluye archivos propietarios del juego en el repositorio (el paquete de datos `ro3_Data` se transfiere al dispositivo desde el cliente de PC).

---

## Arquitectura del Port

El cliente original de PC es Unity **2022.3.62f3** (Mono x64, DirectX 11, texturas DXT1/DXT5/BC7/Crunch, librerías nativas `.dll` de Windows y un VFS propio `RO3V`). Para correr nativamente en iOS ARM64 sin JIT:

### 1. Librerías Nativas Estáticas (`native/` y `unity-template/Assets/Plugins/iOS/`)
Todas las llamadas P/Invoke de Windows se reescriben hacia `"__Internal"` para enlazarse estáticamente dentro de `UnityFramework`:
- **`native/xlua/` (`libxlua.a`)**: Lua 5.4.1 + xLua + `ro3_chunk.c` (decodificador de los 13,488 chunks cifrados `LuaT` del cliente).
- **`unity-template/Assets/Plugins/iOS/fsni_darwin.c`**: Reimplementación POSIX/Darwin de `fsni` (`FileStreamNI`) para leer el VFS sin la DLL de Windows.
- **`native/tex/` (`ro3_tex.cpp` + `bcdec.h` + `crn_decomp.h` + `etcpak/`)**: Decodificador/transcodificador nativo ARM64 NEON compilado en `libPlugins.a`. Convierte texturas `DXT1`, `DXT5`, `BC7` y `Crunch` a **`ETC2_RGB` / `ETC2_RGBA8`** nativos de Apple Metal (`4x–8x` menos RAM que `RGBA32`), con fallback a `RGBA32` solo cuando el tamaño no es múltiplo de 4.
- **`unity-template/Assets/Plugins/iOS/stubs_ios.c` y `native/audio/wwise_ios_shim.c`**: Stubs nativos C para librerías de PC sin soporte en iOS (`winuiplugin`, `TXFFmpeg`, `TXSoundTouch`, símbolos Windows de `AVProVideo` cuyo reproductor iOS corre vía `VideoBridge` en `hooks/Video.cs`). **Wwise ya no es stubbeado**: desde `v1.0.83` el port enlaza las librerías estáticas oficiales de **Wwise 2024.1.6 para iOS** (misma versión/ABI que los bancos del juego) junto con `wwise_ios_shim.c` (exportaciones SWIG/Windows faltantes y helpers UTF-8).

### 2. Parches CIL con Mono.Cecil (`tools/IosPatch.cs`)
Los ensamblados parcheados viven en `unity-template/Assets/Plugins/Game/` y todos los parches están espejados en `tools/IosPatch.cs`:
- **Redirección de P/Invoke y SQLite**: DLLs de Windows → `"__Internal"`; `sqlite3` → `"__Internal"`; no-op de `SocketExt.SetKeepAlive`.
- **Integridad y Rutas iOS**: Desactiva verificaciones exclusivas de Windows (`ClientContentTrustVerifier.VerifyDetached`, `RejectReparsePoints`, `LauncherProofGuard`), redirige `Diagnostics.Dir` a `Application.persistentDataPath/ro3emu`, y redirige `Application.dataPath` dentro de `Ro3Emu.ClientHooks` hacia `Paths.ClientHooksDataPath()` (`Documents/ro3_Data`) para evitar errores de escritura en el bundle `.app` de solo lectura.
- **Bundles y VFS (`hooks/Bundles.cs`)**: Hook en `AssetBundle.LoadFromFile*` que desempaqueta contenedores `RO3V`, aplica alineación de 16 bytes en `UnityFS v7+`, cambia `m_TargetPlatform` de `19` (`StandaloneWindows64`) a `9` (`iOS`), y transcodifica las texturas `Texture2D` y `Cubemap` de `.resS` a `ETC2`/`RGBA32` en streaming dentro de `Library/Caches/bundle-cache-v7` (normalizado por ruta relativa para no duplicar caché entre reinstalaciones).
- **Audio Wwise (`Audio.Runtime.dll` + libs oficiales)**: `AD_WwiseManager.ClearWaitLoadEvents` marca `loadedInitBank = true` y ejecuta `ExecuteWaitInitCallbacks()` tras el timeout de `Init.bnk`, evitando el bloqueo del arranque. Desde `v1.0.82`–`v1.0.84` el sonido funciona: P/Invokes de `AkUnitySoundEngine` marshalleados como UTF-8 (`LPStr`), entry points SWIG desplazados de 2025.1 remapeados, y las libs estáticas oficiales de **Wwise 2024.1.6 iOS** enlazadas en `libPlugins.a`. El callback muerto `eCategory_get` de 2025.1 fue eliminado de los Hooks.
- **Autenticación + 2FA y Enrutamiento Multi-Servidor (`hooks/Auth.cs`, `Servers.cs`, `ServerEndpoints.cs`, `Happyengine.Network.dll`, `Phonest.*`)**:
  - Intercepta `HttpNetworkManager.Obf_Hcd` / `Obf_icd` para autenticar vía `POST /api/auth/login` → modal nativo de 6 dígitos (`POST /api/auth/login/2fa`) → `POST /api/auth/launchcode` → `/sdk/login` (con fallback directo a `/sdk/login` cuando un servidor no expone `/api/auth`), aislando `gate-key.pem` y tokens guardados (`ro3ios_web_server`) por servidor.
  - Parchea `Phonest.Common.Utils.GenEncryptKeyFromToken`, `MetaSDKUtil.Obf_yfA`, `GMTManager`, `Obf_dI`, `Obf_DI`, `KcpClient`, `HappyEngineClient`, `GateConnector` y `GameClient.SetCrossGateList` para aplicar `WebBase`, `httpPort`, rescate de IPs loopback detrás de proxy, overrides de `microGatePort`/`gameGatePort` y resolución DNS.
- **Terreno, Lightmaps y Colisiones (`GPUDrivenTerrain` + `WorldStream` + `TerrainColliderBake`)**:
  - `GPUDrivenTerrainSetterController.SetAtlas` usa el formato real de `atlasMipmaps[0]` en lugar de `TextureFormat.DXT5` (que abortaba `SubsceneManager` dejando la carga atascada al `95%`).
  - `TerrainLightmapVTLoader.AllocateNewTexture` y `TerrainRenderTextureUpdater.CopyPageDataToHandle` transcodifican páginas de lightmaps `DXT1/DXT5/BC7` a `ETC2_RGB`/`ETC2_RGBA8` al vuelo.
  - `ColliderBaker.SetBakeMode` / `CreateBakeStrategy` fuerzan `BakeMode.CPU` (`CPUBakeStrategy`) evitando el error `Kernel 'CSMain' not found`.
- **UI, Atlas, Video y Lua (`hooks/Textures.cs`, `hooks/Clicks.cs`, `hooks/Video.cs`, `hooks/Lua.cs`, `Ro3Emu.ClientHooks.dll`)**:
  - `MeshUITextureAtlas` (`Obf_H.Obf_tC.Obf_ahA`) cambiado a `RGBA32`; `Obf_sGA` / `Obf_PGA` enganchados a `Textures.CopyToAtlas` (GPU `Blit` → `CopyTexture`) y `Textures.ClearAtlas`.
  - `RenderHeads.Media.AVProVideo.NullMediaPlayer` conectado a `VideoBridge` (`hooks/Video.cs`) respaldado por `UnityEngine.Video.VideoPlayer` (AVFoundation H.264 + audio AAC directo).
  - `Lua_LazyClass.lua` embebido en `Ro3Ios.Hooks.dll` y enganchado en `HappyEngine.Resource.NewResourceManager.LoadLua*` para tolerar widgets de PC ausentes en móvil.
  - Desactivados `GraphicsEnhancer` PC overrides (`MaintainPipeline`, `ApplyUrpSettings`, `ApplyCameraSettings`, `ApplyPostEffects`) y desactivados `UiTweaks.HidePassword` / `LoginGmBox.Tick` para permitir login con contraseña real.

### 3. Shell y Shaders Metal (`unity-template/Assets/Shell/` y `Assets/Editor/BuildIos.cs`)
- **`BuildIos.cs`**: Configura orientación Landscape, `activeInputHandler = 2` (Legacy + InputSystem para que el `Touchscreen` llegue a `InputSystemUIInputModule`), `m_BrgStripping = 2` (Keep All), e importa en CI los shaders built-in de Unity `2022.3.62f3`, TextMeshPro `3.0.9` y `LiberationSans.ttf`.
- **`GameInit.cs`**: Inicializa `TMP_Settings`, fuente de respaldo y `UIAnimationSettings._instance` con los 9 flags de eventos/animaciones habilitados (necesario para que `UI_Sys_LoginPanel_End` transicione al selector de personaje).
- **`ShaderFixer.cs` + `hooks/Materials.cs`**: Reemplaza shaders D3D11/PC por puertos Metal en `Ro3Shaders/Game/` y alias en `ShaderAliases`. Portados desde el desensamblado DXBC del bundle `b2/b27aef35c2b67c45.bundle` (443 shaders): `Base/ModelObject(+Alpha/AlphaBlend)` (include `ModelObject.hlsl`: `_MainTex`/`_BaseMap`, `_Color`/`_BaseColor`, detail/height fog/fresnel/emissive/URP lighting), `Base/ModelObjectAlphaSkin4` + `ModelObjectSkin.hlsl` (GPUSkinning por textura de matrices), `Base/ModelGrassMesh` (instancing GPU con data texture por hoja), `ROMeta/3DCharacter/BattleBase(+AlphaBlend)` y `ShowBase`, `Base/SkyBox`, `Base/ModelCrystal*`, `Base/ROMeta_PlanarReflection`, `Base/RoThreeWater`/`RooWater`, `Base/ModelUnlit`, `Base/CloudSea`, `Base/URPTerrain`, `Base/ModelGround*`/`ModelLeaf`/`ModelTree_Grow`, `Shader Graphs/ModelShader*`/`GroundShader`/`PhysicalMaterial3DsMax*`/`Decal`/`DefaultVFXSG`, `HappyEngine/DOTSAnimation/Default`, `RO/Model/ExtraRender2DShader`, `Spine/SkeletonGraphic*` + `Spine/*`, `HappyEngine/UberFx/Indicator(+Rectangle, ParticleOpaque)`, `UI/VTDrawTexture`, `UI/InGame/SkillIndicatorSimple`, `UI/UIChickenMiniMapPoisonMask`, batch UI de `v1.0.85` (`CornerRounder`, `UIFillSoft`, `GuideMask`, `UIExt_*`, alias `GUI/Text`), más fallbacks seguros (`Hidden/Ro3Ios/Fallback`, `Fallback3D`, `Invisible`, ocultando `Spine/Special/HiddenPass` y `*/CASTER`). Los shaders de escena llevan `DOTS_INSTANCING_ON` + `UNITY_DOTS_INSTANCING` con props de material instanced y `UnityPerMaterial` completo en `Properties` (requisito BRG/Entities Graphics + SRP Batcher). Desactiva features incompatibles con Metal (manteniendo `GPUDrivenTerrainRenderFeature` activo para `CPUInstance`) y llama `Resources.UnloadUnusedAssets()` al cambiar de escena.
- **`HudLayout.cs` / `TipClose.cs` / `UiDump.cs` / `ShellProbe.cs`**: SafeArea, botones *Skills* y *Atributos* junto a la Mochila (con detección por `ScrollRect`), cierre táctil de tooltips y diagnóstico en `Documents/game_live.log`.
- **Transcodificación de Cubemaps (`v1.0.63`)**: además de `Texture2D`, `hooks/Bundles.cs` transcodifica `Cubemap` (ClassID 89) y `BC6H` (fmt 24) a ETC2 en `bundle-cache-v7`, corrigiendo los suelos/agua magenta (`PurpleNebula2048`).

---

## Estructura del Repositorio

```text
Lro3-iOS/
├── .github/workflows/
│   ├── build-ipa.yml                 # Pipeline CI: Tests -> GameCI (Linux) -> Xcode Archive + IPA (macos-15)
│   └── e2e-simulator.yml             # Gate E2E del launcher y selector en simulador
├── hooks/                            # Ro3Ios.Hooks.dll (Auth, Bundles, Logs, Materials, Paths, Prefetch,
│   │                                 #   ServerEndpoints, ServerPickerOverlay, Servers, Textures, Video, WwiseDiag)
│   └── Lua/Lua_LazyClass.lua         # Stand-in seguro para vistas/widgets móviles en Lua
├── native/
│   ├── audio/wwise_ios_shim.c      # Shims SWIG/MSVC de AK.Wwise.Unity.API.dll para Wwise iOS SDK
│   ├── launcher/main.m               # Launcher nativo UIKit (cuenta regresiva, selector de servidores, idiomas)
│   ├── tex/                          # ro3_tex.cpp + bcdec.h + crn_decomp.h + etcpak (BCn/Crunch -> ETC2/RGBA32)
│   └── xlua/                         # Scripts de compilación libxlua.a + ro3_chunk.c
├── shaders/builtin.txt               # Lista de shaders built-in de Unity 2022.3.62f3 incluidos en el build
├── tools/
│   ├── IosPatch.cs                   # Replicación en Mono.Cecil de todos los parches de DLLs
│   └── serverlist-tests/             # Suite xUnit (32 tests) para Ro3Servers.json, ServerEndpoints y client_version
├── PrivacyInfo.xcprivacy             # Privacy Manifest incluido y validado en CI dentro de UnityFramework
├── README.md / README.en.md          # Documentación en español e inglés
└── unity-template/
    ├── Assets/Editor/BuildIos.cs     # Shaders/fuentes, ATS HTTP, PlayerSettings y export Xcode
    ├── Assets/Plugins/Game/          # Ensamblados del juego pre-parcheados + Ro3Ios.Hooks.dll
    ├── Assets/Plugins/iOS/           # fsni_darwin.c, stubs_ios.c, libxlua.a
    ├── Assets/Shell/                 # GameInit, ShaderFixer, WorldCompat, HudLayout, Updater/, Resources/Ro3Servers.json
    └── Assets/link.xml               # Reglas de preservación para UnityLinker / IL2CPP
```

---

## Pipeline CI/CD (`.github/workflows/build-ipa.yml`)

1. **`serverlist-tests` (`ubuntu-latest`)**:
   - Ejecuta `dotnet test tools/serverlist-tests/Ro3Ios.ServerList.Tests.csproj` validando `Ro3Servers.json` y `ServerEndpoints`.
2. **`export-xcode` (`ubuntu-latest` + GameCI `unity-builder`)**:
   - Descarga los shaders built-in de Unity `2022.3.62f3` y el paquete `com.unity.textmeshpro@3.0.9`.
   - Ejecuta `Ro3Ios.Editor.BuildIos.Build` para generar el proyecto Xcode con IL2CPP ARM64 y la base de `UnityFramework`.
3. **`build-ipa` (`macos-15` / Xcode)**:
   - Compila `fsni_darwin.c`, `stubs_ios.c`, `wwise_ios_shim.c`, `ro3_tex.cpp` y `etcpak` (ARM64 `-O3`) dentro de `libPlugins.a`, enlaza `libxlua.a` y las libs oficiales de Wwise 2024.1.6.
   - Copia `PrivacyInfo.xcprivacy` (validado con `plutil -lint`), configura `UIFileSharingEnabled` + `NSAppTransportSecurity`, compila el archive de Xcode sin firma (`CODE_SIGNING_ALLOWED=NO`), valida el `.ipa` y lo sube como artefacto `Lro3-iOS-IPA`.
4. **`trigger-e2e` (`ubuntu-latest` → `e2e-simulator.yml`)**:
   - Dispara el flujo `E2E iOS Simulator` para verificar etiquetas UI, estado del servidor y selector de servidores (`server-picker-verified`).

---

## Instalación en iPhone (Sideloading)

1. Descarga `Lro3-iOS.ipa` desde la sección [Releases](https://github.com/k3ldon/Lro3-iOS/releases).
2. Instálalo en tu iPhone/iPad usando **Sideloadly** (o **AltStore / SideStore / TrollStore**).
3. Copia la carpeta `ro3_Data` del cliente de PC dentro de `Documentos` de la app (`LagnarokRO3`) usando Finder / Apple Devices / iTunes (`UIFileSharingEnabled = true`) o vía AFC/USB.
4. Abre la app, inicia sesión con tu cuenta e ingresa el código **2FA** si lo tienes activo.

---

## Limitaciones Conocidas (`v1.0.94`)

- **Validación pendiente en dispositivo físico (`v1.0.94`)**: el flujo base en **Lro3** (`v1.0.89`) está validado en iPhone físico entrando al mundo con audio Wwise y 0 fallbacks de shaders; falta validar en dispositivo físico los 15 shaders nuevos de mundo (`v1.0.94`), la actualización incremental `140104 → 140105` vía `UpdateScreen`, el login con `client_version=official-140105`, la UI de cambio en caliente y la entrada al mundo contra **Chronicles RO**.
- **Shaders especializados**: todos los shaders de mundo del VFS están portados/aliados hasta `v1.0.94` (`75+` shaders y alias verificados por `ShaderValidatorTests.cs`); solo variantes internas de `PostFX` quedan desactivadas (`Materials.BrokenFeatureTypes`) y los outlines/sombras de personajes (`UV2Outline`, `ModelShadowShader`, `OutlineShader`, `Spine/Special/HiddenPass`) se ocultan intencionadamente.
- **`Base/ModelGrassMesh`**: el packing de bits del VS del PC se replicó de forma aproximada (halfs vía `f16tof32`, indexación lineal de texels) — la hierba GPU puede tener posiciones/escala ligeramente distintas al cliente PC.
- **Audio y Video**: **Wwise con sonido funcional** verificado en iPhone desde `v1.0.83`/`v1.0.89` (libs oficiales 2024.1.6 enlazadas); `AVProVideo` está conectado a `VideoBridge` ([hooks/Video.cs](hooks/Video.cs)) respaldado por `UnityEngine.Video.VideoPlayer` (AVFoundation H.264 + audio AAC directo, pendiente portar subtítulos `.srt` EN/ES desde `Lro3` y validar cinemáticas en dispositivo físico).
- **Límite de memoria con certificado gratuito**: Sin el entitlement `increased-memory-limit` (Sideloadly con Apple ID gratuito), iOS impone un tope Jetsam de ~3.3 GB; la transcodificación a ETC2 mantiene el uso actual alrededor de ~241–306 MB en Unity.
- **Distribución**: no apto para App Store pública (Guidelines 5.2/2.5.2); vía Ad-Hoc/SideStore únicamente.

---

## Ecosistema Lro3

- 📦 **Servidor Autoritativo**: [k3ldon/Lro3](https://github.com/k3ldon/Lro3) (`official-140105`)
- 💻 **Cliente PC y Launcher**: [k3ldon/Lro3-Cliente](https://github.com/k3ldon/Lro3-Cliente) (`RO3Launcher.exe` v1.2.30)
- 🤖 **Cliente Android (ARM64 IL2CPP)**: [k3ldon/Lro3-Android](https://github.com/k3ldon/Lro3-Android) (`v1.0.92`)
- 📊 **Panel de Control**: [cp.lagnarok.online](https://cp.lagnarok.online)
