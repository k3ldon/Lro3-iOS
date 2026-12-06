#include <stdint.h>
#include <stddef.h>

// Windows-only SWIG P/Invoke shims for AK.Wwise.Unity.API.dll on iOS.
// When the Wwise 2024.1.6.8842 iOS static libraries (libAkSoundEngine.a, etc.)
// are linked into UnityFramework, AK.Wwise.Unity.API.dll (from the PC client)
// still contains 6 SWIG exports referencing Windows-specific platform fields
// and device enumeration. Providing these no-op shims lets the exact game
// AK.Wwise.Unity.API.dll link cleanly against the official Wwise iOS SDK.

#define EXPORT __attribute__((visibility("default")))

EXPORT void CSharp_AkPlatformInitSettings_bEnableAvxSupport_set(void* self, int32_t val) {
    (void)self; (void)val;
}

EXPORT int32_t CSharp_AkPlatformInitSettings_bEnableAvxSupport_get(void* self) {
    (void)self;
    return 0;
}

EXPORT void CSharp_AkPlatformInitSettings_uMaxSystemAudioObjects_set(void* self, uint32_t val) {
    (void)self; (void)val;
}

EXPORT uint32_t CSharp_AkPlatformInitSettings_uMaxSystemAudioObjects_get(void* self) {
    (void)self;
    return 0;
}

EXPORT uint32_t CSharp_GetWindowsDeviceCount__SWIG_0(int32_t role) {
    (void)role;
    return 0;
}

EXPORT uint32_t CSharp_GetWindowsDeviceCount__SWIG_1(void) {
    return 0;
}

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
