/* What Lua holds after a peak with Android's allocator and with the pool: ../2026-12-25-small-blocks.md, "On Android".
 *
 *   S=build/lua-5.5.1/src
 *   $NDK/toolchains/llvm/prebuilt/linux-x86_64/bin/i686-linux-android26-clang -static -O2 -std=gnu17 -DLUA_USE_POSIX [-DPOOL] \
 *     -I$S docs/research/small-blocks/android_peak.c $(find $S -name 'l*.c' ! -name lua.c ! -name luac.c ! -name ltests.c) -o peak -lm && ./peak
 */
#define _GNU_SOURCE
#ifdef POOL
#include "../../../build/xlua_small_blocks.c"
#endif
#include "lua.h"
#include "lauxlib.h"
#include "lualib.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>
#include <malloc.h>
#include <time.h>
static void *plain(void *u, void *p, size_t o, size_t n) { (void)u; (void)o; if (!n) { free(p); return NULL; } return realloc(p, n); }
static double vm, rs; static void look(const char *what) { char b[200]; long v, r; FILE *f = fopen("/proc/self/statm", "r"); fgets(b, 200, f); fclose(f); sscanf(b, "%ld %ld", &v, &r); v *= 4; r *= 4; if (!vm) { vm = v; rs = r; } printf("%s: address space +%.1f MB, held +%.1f MB; ", what, (v - vm) / 1024, (r - rs) / 1024); }
static void run(lua_State *L, const char *c) { if (luaL_dostring(L, c)) { printf("ERROR %s\n", lua_tostring(L, -1)); exit(1); } }
int main(int c, char **v) { lua_State *L; struct timespec t0, t1; int n = c > 1 ? atoi(v[1]) : 200000; char code[300];
#ifdef POOL
#define NEW xlua_small_newstate
#else
#define NEW lua_newstate
#endif
	mallopt(M_DECAY_TIME, 1); look("start");
#if LUA_VERSION_NUM >= 505
	L = NEW(plain, NULL, 1);
#else
	L = NEW(plain, NULL);
#endif
	luaL_openlibs(L); look("open"); snprintf(code, 300, "t = {} for i = 1, %d do t[i] = {x = i, name = 'n' .. i} end", n); run(L, code); look("peak"); run(L, "t = nil collectgarbage() collectgarbage()"); look("dropped"); usleep(1500000); run(L, "for i = 1, 1000 do local x = {i} end collectgarbage()"); look("1.5 s later");
	run(L, code); run(L, "for i = 1, #t do if i % 50 ~= 0 then t[i] = false end end collectgarbage() collectgarbage()"); usleep(1200000); run(L, "for i = 1, 1000 do local x = {i} end collectgarbage()"); look("49 of 50 dropped"); run(L, "t = nil collectgarbage()");
	clock_gettime(CLOCK_MONOTONIC, &t0); run(L, "local s = 0 for i = 1, 3000000 do local v = {x = i, y = 2} s = s + v.x end"); clock_gettime(CLOCK_MONOTONIC, &t1); printf("table %.0f ns; ", ((t1.tv_sec - t0.tv_sec) * 1e9 + (t1.tv_nsec - t0.tv_nsec)) / 3e6);
	lua_close(L); look("closed"); puts(""); return 0; }
