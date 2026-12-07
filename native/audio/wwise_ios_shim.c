#include <stdint.h>
#include <stdlib.h>
#include <string.h>

// Gap-fill shims so the exact game AK.Wwise.Unity.API.dll (Windows SWIG build)
// links and runs against the official Wwise 2024.1.6.8842 iOS static libraries.
// Verified against the game's 1335 AkUnitySoundEngine P/Invoke entry points:
// 1321 resolve in libAkUnitySoundEngine.a; the 14 below do not, and none is
// reachable from gameplay code (checked with Mono.Cecil caller scans).

#define EXPORT __attribute__((visibility("default")))

// --- Windows-only SWIG exports (AkPlatformInitSettings fields absent on iOS,
//     Windows device enumeration; no callers outside AkUnitySoundEnginePINVOKE wrappers)
EXPORT void CSharp_AkPlatformInitSettings_bEnableAvxSupport_set(void* self, int32_t val) { (void)self; (void)val; }
EXPORT int32_t CSharp_AkPlatformInitSettings_bEnableAvxSupport_get(void* self) { (void)self; return 0; }
EXPORT void CSharp_AkPlatformInitSettings_uMaxSystemAudioObjects_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkPlatformInitSettings_uMaxSystemAudioObjects_get(void* self) { (void)self; return 0; }
EXPORT uint32_t CSharp_GetWindowsDeviceCount__SWIG_0(int32_t role) { (void)role; return 0; }
EXPORT uint32_t CSharp_GetWindowsDeviceCount__SWIG_1(void) { return 0; }
EXPORT void* CSharp_GetWindowsDeviceName__SWIG_0(int32_t index, uint32_t* outId, int32_t role) {
    (void)index; (void)role;
    if (outId) *outId = 0;
    return NULL;
}
EXPORT void* CSharp_GetWindowsDeviceName__SWIG_1(int32_t index, uint32_t* outId) {
    (void)index;
    if (outId) *outId = 0;
    return NULL;
}
EXPORT uint32_t CSharp_GetDeviceIDFromName(const char* name) { (void)name; return 0; }

// --- SWIG 4.3 strings-with-length marshaling helpers (referenced by the
//     SWIGStringWithLengthHelper class; the shipped Release .a was built
//     without them). to_c allocates [4-byte length][utf8 bytes][nul] and
//     returns a pointer to the length header.
EXPORT void* SWIG_csharp_string_to_c(int32_t size, int32_t len, const char* str) {
    (void)size;
    if (str == NULL) return NULL;
    int32_t n = len;
    if (n < 0) n = (int32_t)strlen(str);
    char* buf = (char*)malloc((size_t)n + 5);
    if (buf == NULL) return NULL;
    memcpy(buf, &n, 4);
    memcpy(buf + 4, str, (size_t)n);
    buf[4 + n] = '\0';
    return buf;
}
EXPORT int32_t SWIG_csharp_string_size(void* str) {
    if (str == NULL) return 0;
    int32_t n = 0;
    memcpy(&n, str, 4);
    return n;
}
EXPORT void* SWIG_csharp_string_str(void* str) {
    return (str == NULL) ? NULL : (char*)str + 4;
}

// --- MSVC-mangled AK::MemoryMgr stats (HappyEngine.WwisePerformance.Runtime.dll
//     P/Invokes the Windows names; iOS SDK exports only Itanium-mangled
//     variants, and no game code calls these anyway).
EXPORT void MsvcGetGlobalStatsShim(void) {}
EXPORT void MsvcGetCategoryStatsShim(void) {}
