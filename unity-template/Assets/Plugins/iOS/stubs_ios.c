#include <stdint.h>
#include <stddef.h>

#define EXPORT __attribute__((visibility("default")))

// Generic dummy
EXPORT void* _ro3_stub_zero(void) { return NULL; }

// Missing sqlite3 extension stubs
EXPORT int32_t sqlite3_enable_load_extension(void* db, int32_t onoff) { (void)db; (void)onoff; return 0; }
EXPORT int32_t sqlite3_win32_set_directory(int32_t type, void* zValue) { (void)type; (void)zValue; return 0; }

// Wwise: real engine now linked from official iOS static libs
// (see build-ipa.yml: libAkUnitySoundEngine.a + wwise_ios_shim.c gap-fills).

// Tencent / SDK stubs
EXPORT int32_t ImsdkInit(void* config) { (void)config; return 0; }
EXPORT int32_t ImsdkLogin(const char* id, const char* sig) { (void)id; (void)sig; return 0; }
EXPORT int32_t GmeInit(void* config) { (void)config; return 0; }

// AVProVideo stubs
EXPORT void* AVProVideoPlayer_Create(void) { return NULL; }
EXPORT void AVProVideoPlayer_Dispose(void* player) { (void)player; }
