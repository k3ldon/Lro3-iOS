#!/usr/bin/env bash
# Builds libxlua.a (arm64 iOS static library) matching the client's xlua.dll:
# xLua + Lua 5.4.1 + lua-protobuf, lpeg, lua-rapidjson, luasocket, i64lib + lua-cmsgpack + RO3 patches.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
OUT_DIR="${1:-$SCRIPT_DIR/build/ios}"
WORK_DIR="${2:-/tmp/xlua-ios-build}"

mkdir -p "$OUT_DIR" "$WORK_DIR"

echo "== Cloning build_xlua_with_libs and lua-cmsgpack =="
if [ ! -d "$WORK_DIR/build_xlua_with_libs" ]; then
    git clone --depth 1 https://github.com/chexiongsheng/build_xlua_with_libs.git "$WORK_DIR/build_xlua_with_libs"
fi
if [ ! -d "$WORK_DIR/lua-cmsgpack" ]; then
    git clone --depth 1 https://github.com/antirez/lua-cmsgpack.git "$WORK_DIR/lua-cmsgpack"
fi

SRC="$WORK_DIR/xlua-src"
rm -rf "$SRC"
cp -R "$WORK_DIR/build_xlua_with_libs/build" "$SRC"
mkdir -p "$SRC/cmsgpack"
cp "$WORK_DIR/lua-cmsgpack/lua_cmsgpack.c" "$SRC/cmsgpack/"
cp "$SCRIPT_DIR/ro3_chunk.c" "$SRC/"
cp "$SCRIPT_DIR/ro3_stubs.c" "$SRC/"

echo "== Applying RO3 patches via Python =="
python3 - "$SRC" << 'PYEOF'
import sys, os

src = sys.argv[1]

def patch(rel_path, old, new):
    p = os.path.join(src, rel_path)
    with open(p, 'r', encoding='utf-8') as f:
        text = f.read().replace('\r\n', '\n')
    if old not in text:
        raise RuntimeError(f"Patch target not found in {rel_path}:\n{old[:120]}")
    text = text.replace(old, new, 1)
    with open(p, 'w', encoding='utf-8') as f:
        f.write(text)
    print(f"Patched {rel_path}")

# 1. lauxlib.c: ro3_decode_chunk
patch('lua-5.4.1/src/lauxlib.c',
'''LUALIB_API int luaL_loadbufferx (lua_State *L, const char *buff, size_t size,
                                 const char *name, const char *mode) {
  LoadS ls;
  ls.s = buff;
  ls.size = size;
  return lua_load(L, getS, &ls, name, mode);
}''',
'''unsigned char *ro3_decode_chunk(const char *buff, size_t size);

LUALIB_API int luaL_loadbufferx (lua_State *L, const char *buff, size_t size,
                                 const char *name, const char *mode) {
  LoadS ls;
  int status;
  /* RO3: an obfuscated client chunk is decoded into a stock 5.4 copy first */
  unsigned char *decoded = ro3_decode_chunk(buff, size);
  ls.s = decoded ? (const char *)decoded : buff;
  ls.size = size;
  status = lua_load(L, getS, &ls, name, mode);
  free(decoded);
  return status;
}''')

# 2. lua-protobuf/pb.c: Lpb_clearCache + ro3_pb_extras
pb_path = os.path.join(src, 'lua-protobuf/pb.c')
with open(pb_path, 'a', encoding='utf-8') as f:
    f.write('''
/* RO3: the client P/Invokes Lpb_clearCache(L) to drop lua-protobuf's cached type names. */
LUALIB_API void Lpb_clearCache(lua_State *L) {
    lpb_State *LS = lpb_lstate(L);
    memset(&LS->cache, 0, sizeof(LS->cache));
}
''')

patch('lua-protobuf/pb.c',
'LUALIB_API int luaopen_pb(lua_State *L) {',
'''static int Ro3pb_nil(lua_State *L) { lua_pushnil(L); return 1; }
static int Ro3pb_none(lua_State *L) { (void)L; return 0; }

static int Ro3pb_decode_unsafe(lua_State *L) {
    const char *p = lua_islightuserdata(L, 2) ? (const char *)lua_touserdata(L, 2)
                                              : (const char *)(intptr_t)luaL_checkinteger(L, 2);
    lua_Integer n = luaL_checkinteger(L, 3);
    lua_settop(L, 1);
    if (p == NULL || n <= 0) lua_pushliteral(L, "");
    else lua_pushlstring(L, p, (size_t)n);
    return Lpb_decode(L);
}

static void ro3_pb_extras(lua_State *L) {
    luaL_Reg extras[] = {
        { "encode_unsafe", Ro3pb_nil },
        { "decode_unsafe", Ro3pb_decode_unsafe },
        { "decode_raw", Lpb_decode },
        { "resetbuffer_unsafe", Ro3pb_none },
        { "resetbuffer", Ro3pb_none },
        { "clearCache", Ro3pb_none },
        { "turn", Ro3pb_none },
        { "cache", Ro3pb_none },
        { "profiler", Ro3pb_none },
        { NULL, NULL }
    };
    luaL_setfuncs(L, extras, 0);
}

LUALIB_API int luaopen_pb(lua_State *L) {''')

patch('lua-protobuf/pb.c',
'''        lua_setfield(L, -2, "__index");
    }
    luaL_newlib(L, libs);
    return 1;''',
'''        lua_setfield(L, -2, "__index");
    }
    luaL_newlib(L, libs);
    ro3_pb_extras(L);
    return 1;''')

# 3. lua_cmsgpack.c: bin 8/16/32 and ext 8/16/32
patch('cmsgpack/lua_cmsgpack.c',
'    case 0xd9:  /* raw 8 */',
'''    case 0xc4:  /* bin 8 */
        mp_cur_need(c,2);
        {
            size_t l = c->p[1];
            mp_cur_need(c,2+l);
            lua_pushlstring(L,(char*)c->p+2,l);
            mp_cur_consume(c,2+l);
        }
        break;
    case 0xc5:  /* bin 16 */
        mp_cur_need(c,3);
        {
            size_t l = (c->p[1] << 8) | c->p[2];
            mp_cur_need(c,3+l);
            lua_pushlstring(L,(char*)c->p+3,l);
            mp_cur_consume(c,3+l);
        }
        break;
    case 0xc6:  /* bin 32 */
        mp_cur_need(c,5);
        {
            size_t l = ((size_t)c->p[1] << 24) | ((size_t)c->p[2] << 16) | ((size_t)c->p[3] << 8) | (size_t)c->p[4];
            mp_cur_need(c,5+l);
            lua_pushlstring(L,(char*)c->p+5,l);
            mp_cur_consume(c,5+l);
        }
        break;
    case 0xd4: case 0xd5: case 0xd6: case 0xd7: case 0xd8:  /* fixext 1/2/4/8/16 */
        {
            size_t l = (size_t)1 << (c->p[0] - 0xd4);
            mp_cur_need(c,2+l);
            lua_pushlstring(L,(char*)c->p+2,l);
            mp_cur_consume(c,2+l);
        }
        break;
    case 0xc7:  /* ext 8 */
        mp_cur_need(c,3);
        {
            size_t l = c->p[1];
            mp_cur_need(c,3+l);
            lua_pushlstring(L,(char*)c->p+3,l);
            mp_cur_consume(c,3+l);
        }
        break;
    case 0xc8:  /* ext 16 */
        mp_cur_need(c,4);
        {
            size_t l = (c->p[1] << 8) | c->p[2];
            mp_cur_need(c,4+l);
            lua_pushlstring(L,(char*)c->p+4,l);
            mp_cur_consume(c,4+l);
        }
        break;
    case 0xc9:  /* ext 32 */
        mp_cur_need(c,6);
        {
            size_t l = ((size_t)c->p[1] << 24) | ((size_t)c->p[2] << 16) | ((size_t)c->p[3] << 8) | (size_t)c->p[4];
            mp_cur_need(c,6+l);
            lua_pushlstring(L,(char*)c->p+6,l);
            mp_cur_consume(c,6+l);
        }
        break;
    case 0xd9:  /* raw 8 */''')

# 4. CMakeLists.txt: add cmsgpack, ro3_chunk, ro3_stubs; fix iOS flags
patch('CMakeLists.txt',
'''if ( IOS )
        set(CMAKE_CXX_FLAGS "${CMAKE_CXX_FLAGS} -fembed-bitcode")
        set(CMAKE_C_FLAGS "${CMAKE_C_FLAGS} -fembed-bitcode")
endif ()''',
'''if ( IOS )
        set(CMAKE_CXX_FLAGS "${CMAKE_CXX_FLAGS} -O3 -fPIC")
        set(CMAKE_C_FLAGS "${CMAKE_C_FLAGS} -O3 -fPIC")
endif ()''')

patch('CMakeLists.txt',
'set (THIRDPART_SRC ${THIRDPART_SRC} ${LPEG_SRC})',
'''set (THIRDPART_SRC ${THIRDPART_SRC} ${LPEG_SRC})
set (THIRDPART_SRC ${THIRDPART_SRC} cmsgpack/lua_cmsgpack.c ro3_chunk.c ro3_stubs.c)''')

patch('CMakeLists.txt',
'''        set(CMAKE_OSX_ARCHITECTURES "$(ARCHS_STANDARD)")
        add_library(xlua STATIC''',
'''        set(CMAKE_OSX_ARCHITECTURES "arm64")
        add_library(xlua STATIC''')

patch('CMakeLists.txt',
'set_xcode_property (xlua IPHONEOS_DEPLOYMENT_TARGET "7.0" "all")',
'# set_xcode_property omitted for Makefile build')
PYEOF

echo "== Configuring CMake for iOS ARM64 =="
ISYSROOT=$(xcrun --sdk iphoneos --show-sdk-path)
CC_PATH=$(xcrun --sdk iphoneos --find clang)
CXX_PATH=$(xcrun --sdk iphoneos --find clang++)

BUILD_DIR="$WORK_DIR/cmake-out"
rm -rf "$BUILD_DIR"

cmake -S "$SRC" -B "$BUILD_DIR" \
    -DCMAKE_SYSTEM_NAME=iOS \
    -DCMAKE_OSX_SYSROOT="$ISYSROOT" \
    -DCMAKE_OSX_ARCHITECTURES=arm64 \
    -DCMAKE_OSX_DEPLOYMENT_TARGET=14.0 \
    -DCMAKE_C_COMPILER="$CC_PATH" \
    -DCMAKE_CXX_COMPILER="$CXX_PATH" \
    -DCMAKE_C_FLAGS="-arch arm64 -isysroot $ISYSROOT -miphoneos-version-min=14.0 -O3 -fPIC -DLUA_USE_IOS" \
    -DCMAKE_CXX_FLAGS="-arch arm64 -isysroot $ISYSROOT -miphoneos-version-min=14.0 -O3 -fPIC -DLUA_USE_IOS" \
    -DIOS=ON \
    -DLUA_VERSION=5.4.1 \
    -DCMAKE_BUILD_TYPE=Release

echo "== Building libxlua.a =="
cmake --build "$BUILD_DIR" --config Release -j4

cp "$BUILD_DIR/libxlua.a" "$OUT_DIR/libxlua.a"
lipo -info "$OUT_DIR/libxlua.a"
ls -lh "$OUT_DIR/libxlua.a"
echo "== Successfully built $OUT_DIR/libxlua.a =="
