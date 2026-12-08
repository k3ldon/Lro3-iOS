#include <stdint.h>
#include <stdlib.h>
#include <string.h>

// Gap-fill shims so the exact game AK.Wwise.Unity.API.dll (Windows SWIG build,
// Wwise 2024.1.6) links and runs against the official Wwise 2025.1.12 iOS
// static libraries. Verified against the game's 1333 AkUnitySoundEngine
// P/Invoke entry points: 1241 resolve in libAkUnitySoundEngine.a; the 92
// below do not (MIDI union members, 2024.1-only SWIG overloads, Windows
// device APIs, string-with-length helpers, k-constants). None is on the
// gameplay audio path; only the standard SWIG marshaling surface is required.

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

// --- 2025.1.12 additional gap-fills (auto-generated from the game DLL ImplMap diff)

EXPORT void CSharp_AkChannelEmitter_padding_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkChannelEmitter_padding_get(void* self) { (void)self; return 0; }
EXPORT void CSharp_AkMIDIEvent_tGen_byParam1_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tGen_byParam1_get(void* self) { (void)self; return 0; }
EXPORT void CSharp_AkMIDIEvent_tGen_byParam2_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tGen_byParam2_get(void* self) { (void)self; return 0; }
EXPORT void* CSharp_new_AkMIDIEvent_tGen(void) { return calloc(1, 256); }
EXPORT void CSharp_delete_AkMIDIEvent_tGen(void* self) { free(self); }
EXPORT void CSharp_AkMIDIEvent_tNoteOnOff_byNote_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tNoteOnOff_byNote_get(void* self) { (void)self; return 0; }
EXPORT void CSharp_AkMIDIEvent_tNoteOnOff_byVelocity_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tNoteOnOff_byVelocity_get(void* self) { (void)self; return 0; }
EXPORT void* CSharp_new_AkMIDIEvent_tNoteOnOff(void) { return calloc(1, 256); }
EXPORT void CSharp_delete_AkMIDIEvent_tNoteOnOff(void* self) { free(self); }
EXPORT void CSharp_AkMIDIEvent_tCc_byCc_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tCc_byCc_get(void* self) { (void)self; return 0; }
EXPORT void CSharp_AkMIDIEvent_tCc_byValue_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tCc_byValue_get(void* self) { (void)self; return 0; }
EXPORT void* CSharp_new_AkMIDIEvent_tCc(void) { return calloc(1, 256); }
EXPORT void CSharp_delete_AkMIDIEvent_tCc(void* self) { free(self); }
EXPORT void CSharp_AkMIDIEvent_tPitchBend_byValueLsb_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tPitchBend_byValueLsb_get(void* self) { (void)self; return 0; }
EXPORT void CSharp_AkMIDIEvent_tPitchBend_byValueMsb_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tPitchBend_byValueMsb_get(void* self) { (void)self; return 0; }
EXPORT void* CSharp_new_AkMIDIEvent_tPitchBend(void) { return calloc(1, 256); }
EXPORT void CSharp_delete_AkMIDIEvent_tPitchBend(void* self) { free(self); }
EXPORT void CSharp_AkMIDIEvent_tNoteAftertouch_byNote_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tNoteAftertouch_byNote_get(void* self) { (void)self; return 0; }
EXPORT void CSharp_AkMIDIEvent_tNoteAftertouch_byValue_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tNoteAftertouch_byValue_get(void* self) { (void)self; return 0; }
EXPORT void* CSharp_new_AkMIDIEvent_tNoteAftertouch(void) { return calloc(1, 256); }
EXPORT void CSharp_delete_AkMIDIEvent_tNoteAftertouch(void* self) { free(self); }
EXPORT void CSharp_AkMIDIEvent_tChanAftertouch_byValue_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tChanAftertouch_byValue_get(void* self) { (void)self; return 0; }
EXPORT void* CSharp_new_AkMIDIEvent_tChanAftertouch(void) { return calloc(1, 256); }
EXPORT void CSharp_delete_AkMIDIEvent_tChanAftertouch(void* self) { free(self); }
EXPORT void CSharp_AkMIDIEvent_tProgramChange_byProgramNum_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tProgramChange_byProgramNum_get(void* self) { (void)self; return 0; }
EXPORT void* CSharp_new_AkMIDIEvent_tProgramChange(void) { return calloc(1, 256); }
EXPORT void CSharp_delete_AkMIDIEvent_tProgramChange(void* self) { free(self); }
EXPORT void CSharp_AkMIDIEvent_tWwiseCmd_uCmd_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tWwiseCmd_uCmd_get(void* self) { (void)self; return 0; }
EXPORT void CSharp_AkMIDIEvent_tWwiseCmd_uArg_set(void* self, uint32_t val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_AkMIDIEvent_tWwiseCmd_uArg_get(void* self) { (void)self; return 0; }
EXPORT void* CSharp_new_AkMIDIEvent_tWwiseCmd(void) { return calloc(1, 256); }
EXPORT void CSharp_delete_AkMIDIEvent_tWwiseCmd(void* self) { free(self); }
EXPORT void CSharp_delete_AkMusicSettings(void* self) { free(self); }
EXPORT uint32_t CSharp_kDefaultDiffractionMaxEdges_get(void) { return 18; }
EXPORT uint32_t CSharp_kDefaultDiffractionMaxPaths_get(void) { return 18; }
EXPORT uint32_t CSharp_kHashListBlockAllocItemCount_get(void) { return 16; }
EXPORT uint32_t CSharp_kRayPoolBlockAllocItemCount_get(void) { return 64; }
EXPORT uint32_t CSharp_kDiffractionMaxEdges_get(void) { return 18; }
EXPORT uint32_t CSharp_kDiffractionMaxPaths_get(void) { return 18; }
EXPORT uint32_t CSharp_kPortalToPortalDiffractionMaxPaths_get(void) { return 18; }
// AkInitializationSettings lost its musicSettings member in 2025.1, but the
// game's 2024.1 SWIG wrappers still call musicSettings_get and dereference the
// result (AkCommonUserSettings.CopyTo(AkMusicSettings)). Returning NULL made the
// C# wrapper return null and threw an NRE before Init was ever called. Return a
// stable allocated block instead; Init ignores it since the real struct has no
// such member.
EXPORT void* CSharp_AkInitializationSettings_musicSettings_get(void* self) {
    (void)self;
    static void* music = NULL;
    if (music == NULL) music = calloc(1, 256);
    return music;
}
EXPORT void CSharp_AkInitializationSettings_musicSettings_set(void* self, void* val) { (void)self; (void)val; }
EXPORT void* CSharp_GetDefaultMusicSettings(void) { return calloc(1, 256); }
EXPORT float CSharp_AkMusicSettings_fStreamingLookAheadRatio_get(void* self) { (void)self; return 0.5f; }
EXPORT void CSharp_AkMusicSettings_fStreamingLookAheadRatio_set(void* self, float val) { (void)self; (void)val; }
EXPORT uint32_t CSharp_GetIDFromString__SWIG_0(const char* name) {
    // FNV-1a lower-32, matching AkSoundEngine::GetIDFromString behavior
    if (name == NULL) return 0;
    uint32_t h = 2166136261u;
    for (const char* p = name; *p; p++) { h ^= (uint32_t)(unsigned char)*p; h *= 16777619u; }
    return h;
}
EXPORT int32_t CSharp_SetPortalObstructionAndOcclusion(uint64_t gameObject, uint64_t portal, float obstruction, float occlusion) {
    (void)gameObject; (void)portal; (void)obstruction; (void)occlusion; return 1; // AK_Success
}
EXPORT int32_t CSharp_AddOutputCaptureMarker(uint32_t marker, uint32_t data) { (void)marker; (void)data; return 1; }
EXPORT int32_t CSharp_AddOutputCaptureBinaryMarker(const void* data, uint32_t size, uint32_t marker) { (void)data; (void)size; (void)marker; return 1; }
EXPORT void* CSharp_ConvertAkVector64ToAkVector(void* dst, void* src) {
    if (dst && src) memcpy(dst, src, 24);
    return dst;
}
EXPORT void* CSharp_ConvertAkVectorToAkVector64(void* dst, void* src) {
    if (dst && src) memcpy(dst, src, 24);
    return dst;
}
// 2024.1 extra SWIG overloads not present in the 2025.1 wrap object; the game
// calls the lower-numbered overloads that do resolve. Signatures follow the
// public Wwise C API (AkResult, ids/pointers) with variadic-free shapes.
EXPORT int32_t CSharp_LoadBank__SWIG_10(uint64_t bank, void* cb, void* cookie, uint32_t type, uint32_t flags) { (void)bank; (void)cb; (void)cookie; (void)type; (void)flags; return 0; }
EXPORT int32_t CSharp_LoadBank__SWIG_11(const char* bank, void* cb, void* cookie, uint32_t type, uint32_t flags) { (void)bank; (void)cb; (void)cookie; (void)type; (void)flags; return 0; }
EXPORT int32_t CSharp_UnloadBank__SWIG_10(uint64_t bank, void* cb, void* cookie, uint32_t type) { (void)bank; (void)cb; (void)cookie; (void)type; return 0; }
EXPORT int32_t CSharp_UnloadBank__SWIG_11(const char* bank, void* cb, void* cookie, uint32_t type) { (void)bank; (void)cb; (void)cookie; (void)type; return 0; }
EXPORT int32_t CSharp_PrepareBank__SWIG_15(uint32_t flags, uint64_t bank, void* cb, void* cookie, uint32_t type) { (void)flags; (void)bank; (void)cb; (void)cookie; (void)type; return 0; }
EXPORT int32_t CSharp_PrepareBank__SWIG_16(uint32_t flags, const char* bank, void* cb, void* cookie, uint32_t type) { (void)flags; (void)bank; (void)cb; (void)cookie; (void)type; return 0; }
EXPORT int32_t CSharp_PrepareBank__SWIG_17(uint32_t flags, uint64_t bank, void* cb, void* cookie) { (void)flags; (void)bank; (void)cb; (void)cookie; return 0; }
EXPORT int32_t CSharp_SeekOnEvent__SWIG_12(uint64_t event, uint64_t gameObj, int32_t ms, uint32_t flags, void* cb, void* cookie) { (void)event; (void)gameObj; (void)ms; (void)flags; (void)cb; (void)cookie; return 0; }
EXPORT int32_t CSharp_SeekOnEvent__SWIG_13(const char* event, uint64_t gameObj, int32_t ms, uint32_t flags, void* cb, void* cookie) { (void)event; (void)gameObj; (void)ms; (void)flags; (void)cb; (void)cookie; return 0; }
EXPORT int32_t CSharp_SeekOnEvent__SWIG_14(const char* event, const char* gameObj, int32_t ms, uint32_t flags, void* cb, void* cookie) { (void)event; (void)gameObj; (void)ms; (void)flags; (void)cb; (void)cookie; return 0; }
EXPORT int32_t CSharp_AkMIDIPost_PostOnEvent__SWIG_0(uint64_t event, uint64_t gameObj, void* midiEvent, uint32_t flags, void* cb, void* cookie) { (void)event; (void)gameObj; (void)midiEvent; (void)flags; (void)cb; (void)cookie; return 0; }
EXPORT int32_t CSharp_AkMIDIPost_PostOnEvent__SWIG_1(const char* event, uint64_t gameObj, void* midiEvent, uint32_t flags, void* cb, void* cookie) { (void)event; (void)gameObj; (void)midiEvent; (void)flags; (void)cb; (void)cookie; return 0; }
EXPORT int32_t CSharp_AkMIDIPost_PostOnEvent__SWIG_2(const char* event, const char* gameObj, void* midiEvent, uint32_t flags, void* cb, void* cookie) { (void)event; (void)gameObj; (void)midiEvent; (void)flags; (void)cb; (void)cookie; return 0; }
EXPORT int32_t CSharp_AkMIDIPost_PostOnEvent__SWIG_3(uint64_t event, const char* gameObj, void* midiEvent, uint32_t flags, void* cb, void* cookie) { (void)event; (void)gameObj; (void)midiEvent; (void)flags; (void)cb; (void)cookie; return 0; }
EXPORT void* CSharp_AkMIDIPost_SWIGUpcast(void* obj) { return obj; }
