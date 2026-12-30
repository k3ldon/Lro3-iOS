# Changelog — Lro3-iOS

Historial de hitos clave hasta el primer build jugable en el mundo (**v1.0.59**) y la cobertura completa de shaders (**v1.0.94**).

## [v1.0.94] — 2026-12-29 (100% VFS World Shaders Port a Metal)
### Añadido / Corregido
- **Portados los 15 shaders de mundo restantes del VFS a Metal (`Ro3Shaders/Game/`)**: `Base_GpuInstancingGroundBlendGrass`, `Base_ModelCrack`, `Base_ModelLava`, `Base_ModelMapMask`, `Base_ModelParallaxStartSky`, `Base_ModelSkyboxWithFog`, `Base_ParallaxFlowMap_PM`, `Base_RedDragon`, `Base_ScalableCircleRing`, `Base_ScalableCircleTriangle`, `FancyScrollViewGallery_Voronoi`, `HappyEngine_EnvReflection_ReflectionPlane`, `Jaihk662_CL_AllInOne`, `ROMeta_3DCharacter_Fur` y `ShaderGraphs_ArnoldStandardSurface`.
- **Alias de `ShaderFixer.cs` y validación CI (`ShaderValidatorTests.cs`)**: actualizados los mapeos en `ShaderFixer.cs` y agregada suite automática para validar integridad de shaders portados.

## [v1.0.93] — 2026-12-27 (Auto-Updater Incremental en iOS + `official-140105`)
### Corregido
- **Auto-updater incremental siempre activo en iOS (`GameInit.cs`, `UpdateScreen.cs`)**:
  - Eliminado el salto prematuro en `GameInit.Boot()` cuando `.ro3patch/state.json` tenía `"complete": true` y el auto-cierre prematuro en `UpdateScreen.Update()` (`if (_offlinePlayable)`), que impedían detectar y descargar parches incrementales (`official-140104 → official-140105`).
  - Ahora consulta siempre `channels/live.json?t=...` para Lro3, salta el repo de Lro3 si se seleccionó otro servidor con datos completos, y ofrece botón `"Jugar sin actualizar"` en caso de fallo sin conexión.
- **Cache-busting y versión base `official-140105` (`native/launcher/main.m`, `Ro3Servers.json`, `hooks/Servers.cs`, `Ro3Ios.Hooks.dll`)**:
  - `checkServerStatus` ahora solicita `live.json?t=<epoch>` con `NSURLRequestReloadIgnoringLocalCacheData` y se actualizó la versión por defecto de Lro3 a `official-140105`.

## [v1.0.92] — 2026-12-27 (Fix Login `client_version` / Error 426)
### Corregido
- **Envío de `client_version` en `/sdk/login` (`hooks/Auth.cs`, `hooks/ServerEndpoints.cs`, `Ro3Ios.Hooks.dll`)**:
  - Agregados `ParseClientRelease`, `ExtractStateJsonVersion`, `ReadStateJsonVersion` y `ResolveClientVersion` en `ServerEndpoints.cs` para leer la versión instalada desde `.ro3patch/state.json` o `.ro3launcher/state.json` (`Documents/` y `Documents/ro3_Data/`), con respaldo en `Servers.Selected.version` cuando incluye secuencia numérica (p. ej. `official-140104`).
  - `Auth.ExchangeLaunchCode` ahora envía `&client_version=<version>` en `POST /sdk/login` y muestra el aviso correspondiente si el servidor responde `code = 426` (cliente desactualizado).
  - Añadidas pruebas unitarias en `tools/serverlist-tests/ServerListTests.cs` (`32/32` pasadas).

## [v1.0.91] — 2026-12-27 (Shaders URP/ShaderGraph + Gate E2E iOS + Cleanup)
### Corregido / Mejorado
- **Shaders `Base/ModelObject` + `ShaderAliases` (`Base_ModelObject.shader`, `Base_ModelObjectAlpha.shader`, `ModelObject.hlsl`, `ShaderFixer.cs`)**:
  - Añadido soporte para `_BaseMap` y `_BaseColor` (con `UnityPerMaterial` y `UNITY_DOTS_INSTANCING`) en `Base/ModelObject` y `Base/ModelObjectAlpha`.
  - Expandido `ShaderAliases` para mapear `Shader Graphs/ModelShader*`, `GroundShader`, `PhysicalMaterial3DsMax*`, `Decal`, `DefaultVFXSG`, `Base/ModelGround*`, `Base/ModelLeaf`, `Base/ModelTree_Grow`, `Base/ModelCrystal*`, `Base/RooWater`, `Custom/WaterShader`, `HappyEngine/DOTSAnimation/Default`, `ROMeta/3DCharacter/ShowBaseTransparent`, `Spine/*`, `Unlit/*` y ocultar `Spine/Special/HiddenPass` y `*/CASTER`.
- **Gate E2E Simulator en verde (`e2e-simulator.yml`, `native/launcher/main.m`)**:
  - Filtrado explícito de simulador `iOS` + `iPhone` (evitando seleccionar `xrOS` en `macos-latest`) y cierre limpio de alertas E2E vía `dismissViewControllerAnimated:NO completion:` (eliminando `_fireDelayedAction:`).
- **Limpieza y documentación**:
  - Eliminado el shim obsoleto `native/audio/wwise_win_shim.c` (reemplazado por `native/audio/wwise_ios_shim.c`).
  - Actualizado `README.md` y añadido `README.en.md` en español/inglés.

## [v1.0.90] — 2026-12-23 (Enrutamiento Universal Multi-Servidor + Caché `ro3emu` escribible)
### Corregido / Mejorado
- **Enrutamiento completo multi-servidor (`hooks/ServerEndpoints.cs`, `hooks/Servers.cs`, `tools/IosPatch.cs`)**:
  - Precedencia corregida para que overrides guardados en `Documents/custom-servers.json` tengan prioridad sobre entradas embebidas con el mismo `id` (`dawnro3`), tanto en el launcher (`native/launcher/main.m`) como en Unity (`hooks/Servers.cs`).
  - `MetaSDKUtil.Obf_yfA`, `GMTManager` y `Obf_dI` (`serverlist.json`, `notice-list`, `notice-detail`, `/gift-card/use/v2`) ahora siguen dinámicamente a `Servers.WebBase` (y `httpPort`).
  - `HappyEngineClient`, `GateConnector` y `GameClient.SetCrossGateList` aplican resolución de hosts loopback detrás de proxy y overrides de `microGatePort` / `gameGatePort`; `Obf_DI.Obf_YKD` y `KcpClient.ConnectAsync` resuelven nombres de dominio vía DNS (`Servers.ResolveIpAddress`) además de IPv4 literal.
  - `hooks/Auth.cs` aísla `_gateKeyServerBase` y tokens guardados (`ro3ios_web_server`) por servidor; el launcher (`checkServerStatus`) consulta estado en vivo para cualquier servidor compatible.
- **Chronicles RO integrado + soporte HTTP (`Ro3Servers.json`, `BuildIos.cs`, `build-ipa.yml`)**:
  - Añadido **Chronicles RO** (`http://89.117.75.68:5380`, puertos editables `20000`/`33100`) a la lista embebida y pruebas unitarias.
  - Habilitado `NSAppTransportSecurity` (`NSAllowsArbitraryLoads = true`) para servidores custom/HTTP directos como Chronicles o instancias LAN.
- **Selector de servidores visible en launcher y Login de Unity (`native/launcher/main.m`, `hooks/ServerPickerOverlay.cs`)**:
  - El launcher ahora muestra un chip **`Cambiar ▾`** visible arriba y reemplaza el salto inmediato de `0.3s` por una cuenta regresiva cancelable de `4s` (cualquier toque en servidor/idioma/avisos detiene el arranque automático).
  - Nueva píldora flotante **`Servidor: … ▾`** en la pantalla de Login dentro de Unity (`UI_Sys_LoginPanel`) para elegir, editar puertos o añadir servidores personalizados sin salir de la app; se oculta automáticamente al avanzar del login.
- **Caché de `Ro3Emu.CustomContent` y datos `ro3emu/` escribibles en iOS**:
  - Redirigidas las lecturas de `Application.dataPath` dentro de `Ro3Emu.ClientHooks` hacia `Paths.ClientHooksDataPath()` (`Documents/ro3_Data`) para evitar el error `Access to path '.../LagnarokRO3.app/ro3emu' is denied` al guardar `custom-content.json`.

## [v1.0.89] — 2026-12-20 (Selector de Servidores)
### Añadido
- **Selector de servidores en el launcher** (`native/launcher/main.m`): la barra superior de servidor abre una hoja con la lista embebida (**Lro3** — `lagnarok.online` por defecto, **DawnRO3** — `dawnro3.com` con puertos editables) y la opción de añadir servidores personalizados (host + puertos HTTP/MicroGate/GameGate) guardados en `Documents/custom-servers.json`. Selección persistida en `UserDefaults` (`ro3ios_selected_server`).
- **`hooks/Servers.cs` + `Ro3Servers.json`** (Unity `Resources`): modelo `ServerEntry`/`Servers` con lista bundle + custom, selección vía `PlayerPrefs`; `hooks/Auth.cs` ahora apunta todo el flujo de login/2FA/launchcode/gate-key a `Servers.WebBase` en lugar de `https://lagnarok.online` fijo.
- **Unit tests** (`tools/serverlist-tests`): validan el JSON embebido (campos, puertos, hosts), la forma esperada por `JsonUtility` y el round-trip de custom servers. Integrados en CI (`build-ipa.yml`, job `serverlist-tests`).
- **E2E del simulador**: nuevo paso `server-picker-verified` que abre el selector, verifica las entradas embebidas y re-selecciona Lro3.

## [v1.0.59] — 2026-12-02 (Primer Release Jugable en Prontera)
### Corregido
- **Jetsam OOM al 95% en Prontera (`3376 MB`)**: Integrado **etcpak** (ARM64 NEON) junto a `bcdec` y `crn_decomp` en `native/tex/ro3_tex.cpp` para transcodificar `DXT1/DXT5/BC7/Crunch` de bundles y lightmaps de terreno hacia **`ETC2_RGB` / `ETC2_RGBA8`** nativos de Metal (`4x–8x` menos memoria que `RGBA32`), bajando el heap de Unity a `~241–306 MB` y ejecutando `Resources.UnloadUnusedAssets()` al cambiar de escena (`bundle-cache-v6`).

## [v1.0.58] — 2026-12-02
### Corregido
- **Bloqueo en `StreamingWorld.LateUpdate()`**: Parcheado `ColliderBaker.SetBakeMode` / `CreateBakeStrategy` (`HappyEngine.TerrainColliderBake.dll`) para forzar `BakeMode.CPU` (`CPUBakeStrategy`), resolviendo `ArgumentException: Kernel 'CSMain' not found`.
- **Caché duplicado en reinstalaciones**: Normalizadas las rutas del caché (`NormalizeCachePath` desde `/Documents/`) eliminando `9.5 GB` duplicados por cambio de UUID del contenedor en Sideloadly.

## [v1.0.57] — 2026-12-02
### Corregido
- **Bloqueo al 95% cargando mapa**: `GPUDrivenTerrainSetterController.SetAtlas` dejaba hardcodeado `TextureFormat.DXT5` (`12`), lanzando `NullReferenceException` que impedía completar `SubsceneManager` y mantenía `StreamingWorld` en `Initializing`. Cambiado a `Textures.GetTerrainAtlasFormat(atlasMipmaps)`.
- **Terreno activo en CPU**: Añadido `GPUDrivenTerrainRenderFeature` a `KeepFeatureTypes` en `hooks/Materials.cs` para no desactivarlo por `TerrainBuildCS` cuando corre en `CPUInstance`.
- **Lightmaps de terreno**: Añadido soporte en `TerrainLightmapVTLoader` y `TerrainRenderTextureUpdater` para transcodificar lightmaps BCn al vuelo.

## [v1.0.56] — 2026-12-02
### Corregido
- **Transición de Login a Selección de Personaje**: Habilitados los 9 flags de `UIAnimationSettings` en `GameInit.cs` (incluido `isEventContain`), permitiendo disparar `UI_Sys_LoginPanel_End` / `LoginLoadingFxEnd` al pulsar **Jugar**.

## [v1.0.55] — 2026-12-02
### Corregido
- **Handshake RSA con `ms_gate` (`OnMicroServiceDisconnected`)**: Parcheado `Phonest.Common.Utils.GenEncryptKeyFromToken` para usar `/ro3emu/gate-key.pem` de `lagnarok.online` en lugar de la clave original de JoyMaker, y preservados `Phonest.*`, `BouncyCastle.Crypto`, `MessagePack` y `Google.Protobuf` en `link.xml`.

## [v1.0.54] — 2026-12-02
### Añadido
- **Login completo con 2FA (`hooks/Auth.cs`)**: Flujo `/api/auth/login` → modal táctil nativo de 6 dígitos (`/api/auth/login/2fa`) → `/api/auth/launchcode` → `/sdk/login`, persistencia de token en `PlayerPrefs` y banner para errores `503` de mantenimiento.

## [v1.0.53] — 2026-12-02
### Corregido
- **Login multijugador con contraseña**: Desactivados `UiTweaks.HidePassword` y `LoginGmBox.Tick` (`offline+nogm`) en `Ro3Emu.ClientHooks.dll`.

## [v1.0.52] — 2026-12-01
### Corregido
- **Toques táctiles en UI (`InputSystemUIInputModule`)**: Establecido `ProjectSettings.activeInputHandler = 2` (`Both`) en `BuildIos.cs`, corregida la búsqueda de `LiberationSans.ttf` y limpiado el `EventSystem` bootstrap al cargar `GameMain`.

## [v1.0.51] — 2026-12-01
### Corregido
- **Corrupción VRAM y cuadros magenta en Login**: Añadido `native/tex/ro3_tex.cpp` (`bcdec` + `crunch`) para decodificar texturas `DXT1/DXT5/BC7/Crunch` de bundles de PC en `Bundles.cs`.

## [v1.0.50] — 2026-12-01
### Añadido / Corregido
- Portados desde `Lro3-Android`: `hooks/Clicks.cs` (`*_ClickEvent`), `hooks/Lua.cs` + `Lua_LazyClass.lua`, `TipClose.cs`, `HudLayout.cs`, `ShellProbe.cs`, `UiDump.cs`, `Ro3D3DShaders.txt`, `m_BrgStripping = 2`, y descarga en CI de los shaders built-in `2022.3.62f3` + `TMP 3.0.9`.
- Corregido el salto de `List<ScriptableRendererFeature>` en `hooks/Materials.cs` para desactivar features incompatibles con Metal, y preservado `requiresDepthTexture`/`requiresColorTexture` para el agua (`WorldCompat`).

## [v1.0.48 – v1.0.49] — 2026-12-01
### Corregido
- Detenidos los overrides de PC de `GraphicsEnhancer`, inicializado `UIAnimationSettings` y `Textures.CopyToAtlas`/`ClearAtlas` (`DXT5 -> RGBA32`), y corregido el crash IL2CPP de `WalkScriptableShaders` cacheando `FixedPipelines` y omitiendo campos de runtime/punteros.

## [v1.0.46 – v1.0.47] — 2026-12-01
### Corregido
- **Bloqueo de arranque por Wwise**: `AD_WwiseManager.ClearWaitLoadEvents` ahora marca `loadedInitBank = true` y libera `ExecuteWaitInitCallbacks()` tras el timeout de `Init.bnk` (corrigiendo el `ldarg.0`/`stfld` de instancia para IL2CPP y eliminando el fallback silencioso en CI).

## [v1.0.35 – v1.0.45] — 2026-11-26 / 2026-12-01
- Base del port iOS ARM64: `fsni_darwin.c`, `libxlua.a` + `ro3_chunk.c`, `UnityFS` platform retargeting (`19 -> 9`) y alineación 16B `v7+`, fix de `CoreBlit`/`FinalBlit` en Metal, bypass de integridad Windows (`VerifyDetached`, `RejectReparsePoints`), orientación Landscape y correcciones de `UnityLinker` (`IL1005` / `mscorlib`).
