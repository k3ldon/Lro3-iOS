#include <stdint.h>
#include <stddef.h>

#define EXPORT __attribute__((visibility("default")))

// Generic dummy
EXPORT void* _ro3_stub_zero(void) { return NULL; }

// Missing sqlite3 extension stubs
EXPORT int32_t sqlite3_enable_load_extension(void* db, int32_t onoff) { (void)db; (void)onoff; return 0; }
EXPORT int32_t sqlite3_win32_set_directory(int32_t type, void* zValue) { (void)type; (void)zValue; return 0; }

// Wwise audio stubs (silent fallback on iOS until Wwise iOS SDK is bundled)
EXPORT int32_t AkSoundEngine_Init(void* settings) { (void)settings; return 1; }
EXPORT int32_t AkSoundEngine_Term(void) { return 1; }
EXPORT uint32_t AkSoundEngine_PostEvent(const char* name, uint64_t gameObj) { (void)name; (void)gameObj; return 0; }
EXPORT int32_t AkSoundEngine_RegisterGameObj(uint64_t gameObj) { (void)gameObj; return 1; }
EXPORT int32_t AkSoundEngine_UnregisterGameObj(uint64_t gameObj) { (void)gameObj; return 1; }

// Tencent / SDK stubs
EXPORT int32_t ImsdkInit(void* config) { (void)config; return 0; }
EXPORT int32_t ImsdkLogin(const char* id, const char* sig) { (void)id; (void)sig; return 0; }
EXPORT int32_t GmeInit(void* config) { (void)config; return 0; }

// AVProVideo stubs
EXPORT void* AVProVideoPlayer_Create(void) { return NULL; }
EXPORT void AVProVideoPlayer_Dispose(void* player) { (void)player; }
