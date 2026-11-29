#include <errno.h>
#include <fcntl.h>
#include <stdarg.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/mman.h>
#include <sys/stat.h>
#include <time.h>
#include <unistd.h>

#define EXPORT __attribute__((visibility("default")))

typedef struct {
    FILE* f;
    int fd;
} fsni_file;

static char g_internal[1024];
static char g_external[1024];
static __thread char t_error[256];

static void clear_error(void)
{
    t_error[0] = 0;
}

static void fail(const char* what, const char* path)
{
    snprintf(t_error, sizeof t_error, "%s %s: %s", what, path ? path : "", strerror(errno));
    fprintf(stderr, "[Ro3Ios:fsni] %s\n", t_error);
}

static void copy_root(char* dst, size_t dst_size, const char* src)
{
    snprintf(dst, dst_size, "%s", src ? src : "");
    size_t n = strlen(dst);
    if (n && dst[n - 1] != '/' && n + 1 < dst_size) {
        dst[n] = '/';
        dst[n + 1] = 0;
    }
}

static const char* resolve(const char* path, char* buf, size_t size, int for_write)
{
    if (!path || !path[0]) return "";
    if (path[0] == '/') return path;
    if (path[0] == '$' && g_external[0]) {
        snprintf(buf, size, "%s%s", g_external, path + 1);
        return buf;
    }
    if (!for_write && g_external[0]) {
        // Check Documents/ro3_Data/StreamingAssets/ fallback first on iOS
        snprintf(buf, size, "%sro3_Data/StreamingAssets/%s", g_external, path);
        if (access(buf, F_OK) == 0) return buf;
    }
    if (g_internal[0]) {
        snprintf(buf, size, "%s%s", g_internal, path);
        return buf;
    }
    return path;
}

static void ensure_parent_dirs(const char* path)
{
    char tmp[1024];
    snprintf(tmp, sizeof tmp, "%s", path);
    for (char* p = tmp + 1; *p; p++) {
        if (*p == '/') {
            *p = 0;
            mkdir(tmp, 0755);
            *p = '/';
        }
    }
}

EXPORT int32_t fsni_startup(const char* internal_root, const char* external_root)
{
    clear_error();
    copy_root(g_internal, sizeof g_internal, internal_root);
    copy_root(g_external, sizeof g_external, external_root);
    fprintf(stderr, "[Ro3Ios:fsni] startup: internal=%s external=%s\n", g_internal, g_external);
    return 0;
}

EXPORT fsni_file* fsni_open(const char* path, int32_t mode)
{
    clear_error();
    int rw = mode & 1;
    char buf[1024];
    const char* real_path = resolve(path, buf, sizeof buf, rw);
    if (!real_path || !real_path[0]) {
        errno = EINVAL;
        fail("open", path);
        return NULL;
    }

    if (rw) {
        ensure_parent_dirs(real_path);
    }

    const char* fmode = rw ? (access(real_path, F_OK) == 0 ? "r+b" : "w+b") : "rb";
    FILE* f = fopen(real_path, fmode);
    if (!f) {
        fail("open", real_path);
        return NULL;
    }

    fsni_file* handle = (fsni_file*)malloc(sizeof(fsni_file));
    if (!handle) {
        fclose(f);
        errno = ENOMEM;
        fail("open_alloc", real_path);
        return NULL;
    }
    handle->f = f;
    handle->fd = fileno(f);
    return handle;
}

EXPORT int32_t fsni_close(fsni_file* handle)
{
    clear_error();
    if (!handle) return 0;
    int res = fclose(handle->f);
    free(handle);
    return res == 0 ? 0 : -1;
}

EXPORT int32_t fsni_seek(fsni_file* handle, int32_t offset, int32_t origin)
{
    clear_error();
    if (!handle) return -1;
    int whence = origin == 0 ? SEEK_SET : (origin == 1 ? SEEK_CUR : SEEK_END);
    if (fseeko(handle->f, (off_t)offset, whence) != 0) {
        fail("seek", NULL);
        return -1;
    }
    return (int32_t)ftello(handle->f);
}

EXPORT int32_t fsni_read(fsni_file* handle, void* buffer, int32_t count)
{
    clear_error();
    if (!handle || !buffer || count < 0) return -1;
    if (count == 0) return 0;
    size_t n = fread(buffer, 1, (size_t)count, handle->f);
    if (n == 0 && ferror(handle->f)) {
        fail("read", NULL);
        return -1;
    }
    return (int32_t)n;
}

EXPORT int32_t fsni_write(fsni_file* handle, const void* buffer, int32_t count)
{
    clear_error();
    if (!handle || !buffer || count < 0) return -1;
    if (count == 0) return 0;
    size_t n = fwrite(buffer, 1, (size_t)count, handle->f);
    if (n < (size_t)count) {
        fail("write", NULL);
        return -1;
    }
    return (int32_t)n;
}

EXPORT int32_t fsni_getsize(fsni_file* handle)
{
    clear_error();
    if (!handle || handle->fd < 0) {
        errno = EBADF;
        fail("getsize", NULL);
        return -1;
    }
    struct stat st;
    if (fstat(handle->fd, &st) != 0) {
        fail("getsize", NULL);
        return -1;
    }
    return (int32_t)st.st_size;
}

EXPORT void* fsni_mmap(fsni_file* handle, int64_t offset, int32_t size, int32_t prot, int32_t flags)
{
    clear_error();
    if (!handle || size <= 0) return NULL;
    int mprot = PROT_READ;
    if (prot & 2) mprot |= PROT_WRITE;
    int mflags = (flags & 1) ? MAP_SHARED : MAP_PRIVATE;

    void* ptr = mmap(NULL, (size_t)size, mprot, mflags, handle->fd, (off_t)offset);
    if (ptr == MAP_FAILED) {
        fail("mmap", NULL);
        return NULL;
    }
    return ptr;
}

EXPORT int32_t fsni_munmap(void* ptr, int32_t size)
{
    clear_error();
    if (!ptr) return 0;
    return munmap(ptr, (size_t)size);
}

EXPORT int32_t fsni_remove(const char* path)
{
    clear_error();
    char buf[1024];
    const char* real_path = resolve(path, buf, sizeof buf, 1);
    if (!real_path || !real_path[0]) return -1;
    if (unlink(real_path) != 0) {
        fail("remove", real_path);
        return -1;
    }
    return 0;
}

EXPORT int32_t fsni_rename(const char* old_path, const char* new_path)
{
    clear_error();
    char buf1[1024], buf2[1024];
    const char* p1 = resolve(old_path, buf1, sizeof buf1, 1);
    const char* p2 = resolve(new_path, buf2, sizeof buf2, 1);
    if (!p1[0] || !p2[0]) return -1;
    ensure_parent_dirs(p2);
    if (rename(p1, p2) != 0) {
        fail("rename", p1);
        return -1;
    }
    return 0;
}

EXPORT int32_t fsni_exists(const char* path, int32_t flags)
{
    (void)flags;
    char buf[1024];
    const char* real_path = resolve(path, buf, sizeof buf, 0);
    if (!real_path || !real_path[0]) return 0;
    return access(real_path, F_OK) == 0 ? 1 : 0;
}

EXPORT void* fsni_alloc(int32_t size)
{
    if (size <= 0) return NULL;
    return malloc((size_t)size);
}

EXPORT void fsni_free(void* ptr)
{
    if (ptr) free(ptr);
}

EXPORT void fsni_cleanup(void)
{
}

EXPORT void* fsni_memdup(const void* src, int32_t len)
{
    if (!src || len <= 0) return NULL;
    void* dst = malloc((size_t)len);
    if (dst) memcpy(dst, src, (size_t)len);
    return dst;
}

EXPORT char* fsni_strdup(const char* s, int32_t* out_len)
{
    if (!s) {
        if (out_len) *out_len = 0;
        return NULL;
    }
    size_t len = strlen(s);
    if (out_len) *out_len = (int32_t)len;
    char* dst = (char*)malloc(len + 1);
    if (dst) memcpy(dst, s, len + 1);
    return dst;
}

EXPORT char* fsni_strndup(const char* s, int32_t len)
{
    if (!s || len < 0) return NULL;
    char* dst = (char*)malloc((size_t)len + 1);
    if (dst) {
        memcpy(dst, s, (size_t)len);
        dst[len] = 0;
    }
    return dst;
}

EXPORT int32_t fsni_strlen(const char* s)
{
    return s ? (int32_t)strlen(s) : 0;
}

EXPORT int32_t fsni_get_last_error(char* buffer, int32_t max_len)
{
    if (!buffer || max_len <= 0) return -1;
    strncpy(buffer, t_error, (size_t)max_len - 1);
    buffer[max_len - 1] = 0;
    return 0;
}
