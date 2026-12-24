// WebGL: a run of Assets/Plugins/WebGL/xlua_webgl.cpp in node, to look for traps (function pointer
// signatures, longjmp, libc gaps, C stack). Nothing failed with a stack of 256 KB or more; this file is
// kept as the evidence for "Looked at and found sound" and for the one note on small stacks.
//
// From the repository root, with Emscripten 4.0.20 (the archive that .github/workflows/native-build.yml
// downloads; EM = its install/ folder, EM_CONFIG pointing at a config with a working NODE_JS):
//   $EM/emscripten/emcc -O2 -fwasm-exceptions -sSUPPORT_LONGJMP=wasm -sWASM_LEGACY_EXCEPTIONS=1 -fno-rtti \
//       -DUNITY_WEBGL=1 -Wno-nonportable-include-path -Ibuild/lua-5.5.1/src \
//       docs/research/2026-12-24-independent-review/hotfix/webgl_smoke.cpp Assets/Plugins/WebGL/xlua_webgl.cpp -o <scratch>/t.js \
//       -sALLOW_MEMORY_GROWTH=1 -sSTACK_SIZE=5MB -sMAXIMUM_MEMORY=256MB
//   node <scratch>/t.js
// Also built without the three exception flags (Emscripten's JavaScript longjmp, as older Unity versions use).
// Observed with -sSTACK_SIZE=5MB, 1MB and 256KB: every line as expected, "END" printed.
// Observed with -sSTACK_SIZE=64KB (Emscripten's default; not Unity's setting, which was not checked):
//   "C recursion gsub" ends the program with "RuntimeError: memory access out of bounds" instead of
//   the Lua error "C stack overflow": LUAI_MAXCCALLS (200) nested C calls need more than 64 KB.
#include <stdio.h>
#include <string.h>
extern "C" {
#include "lua.h"
#include "lualib.h"
#include "lauxlib.h"
}
static const char *script = R"LUA(
local function t(name, f)
  local ok, r = pcall(f)
  print(name, ok, tostring(r):sub(1, 110))
end
t('error/longjmp', function() error('x') end)
t('int64', function() return math.maxinteger // 3 * 3, string.format('%d', 1 << 62) end)
t('os.time', function() return type(os.time()) end)
t('os.clock', function() return type(os.clock()) end)
t('os.date', function() return os.date('%Y') end)
t('os.getenv', function() return os.getenv('HOME') end)
t('os.tmpname', function() return os.tmpname() end)
t('io.tmpfile', function() local f = io.tmpfile(); f:write('abc'); f:seek('set'); return f:read('a') end)
t('io.open w', function() local f = assert(io.open('/tmp/x.txt', 'w')); f:write('hi'); f:close(); return io.open('/tmp/x.txt'):read('a') end)
t('os.rename/remove', function() return os.rename('/tmp/x.txt', '/tmp/y.txt'), os.remove('/tmp/y.txt') end)
t('io.popen', function() return io.popen('ls') end)
t('os.execute', function() return os.execute end)
t('os.setlocale', function() return os.setlocale() end)
t('io.read stdin', function() return io.read('l') end)
t('lua recursion', function() local function f(n) return f(n + 1) + 1 end return f(1) end)
t('C recursion gsub', function() local function f(s) return (s:gsub('.', f)) end return f('a') end)
t('C recursion pcall', function() local function f() return pcall(f) end return f() end)
t('coroutine nest', function() local function f(n) return coroutine.wrap(function() return f(n + 1) end)() end return f(1) end)
t('parser depth', function() return load('return ' .. string.rep('(', 500) .. '1' .. string.rep(')', 500)) end)
t('sort invalid', function() local a = {} for i = 1, 1000 do a[i] = i end table.sort(a, function() return true end) return 'done' end)
t('big alloc', function() return #string.rep('x', 1 << 30) end)
t('alloc loop', function() local a = {} for i = 1, 1e7 do a[i] = {i} end return #a end)
t('after oom', function() return collectgarbage('count') > 0 end)
t('string.format', function() return string.format('%.3f %g %5.1f', 1/3, 1e100, 2.25) end)
t('strtod', function() return tonumber('0x1p4'), tonumber('1e309'), tonumber(' 12 ') end)
t('utf8', function() return utf8.char(0x4e2d, 0x10ffff):len() end)
t('string.pack', function() return #string.pack('jnT', 1, 2.0, 3), string.unpack('<i8', string.pack('<i8', -2)) end)
t('date huge', function() return os.date('%c', 1 << 40) end)
t('os.time table', function() return os.time({year=2038, month=1, day=20, hour=0}) end)
)LUA";
int main(int argc, char **argv) {
  lua_State *L = luaL_newstate();
  luaL_openlibs(L);
  if (luaL_dostring(L, script)) { printf("FAILED: %s\n", lua_tostring(L, -1)); return 1; }
  printf("END\n");
  return 0;
}
