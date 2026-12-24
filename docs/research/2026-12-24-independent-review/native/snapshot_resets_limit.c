/*
 * xlua_memory_snapshot restarts the instruction-limit slice of the running
 * thread. A host function that takes a snapshot more often than once per slice
 * keeps a script under its instruction limit for ever, and the instruction
 * count in the statistics loses the instructions of each cut slice.
 * Expected: the loop without snapshots and the loop with snapshots are both
 * stopped ("instruction limit exceeded").
 *
 * Build the library from the repository root (out of tree), then this file:
 *   cmake -S build -B out55 -DLUA_VERSION=5.5.1 -DCMAKE_BUILD_TYPE=Release
 *   cmake --build out55
 *   cc docs/research/2026-12-24-independent-review/native/snapshot_resets_limit.c -Lout55 -lxlua -Wl,-rpath,$PWD/out55 -o snapshot_resets_limit && ./snapshot_resets_limit
 * Use -DLUA_VERSION=5.4.9 for Lua 5.4. With -DXLUA_SANITIZE=address,undefined in the
 * library, add -fsanitize=address,undefined to the cc line and run with
 * ASAN_OPTIONS=detect_leaks=0.
 */
#include <stdint.h>
#include <stdio.h>
#include <string.h>
typedef struct lua_State lua_State;
typedef int (*lua_CFunction)(lua_State *);
typedef struct { int64_t memory_limit; uint32_t seed; int32_t has_seed, libs, sandbox; } xlua_core_config;
typedef struct { int64_t memory_used, memory_peak, memory_limit, refusals, overdrafts, host_oom, instructions, stop_reason, instruction_limit, time_limit_ns; } xlua_core_stats;
lua_State *xlua_core_newstate(const xlua_core_config *cfg, int32_t *status);
void xlua_core_close(lua_State *L);
int xlua_core_set_limits(lua_State *L, int64_t instructions, int64_t time_ns, int32_t flags);
int xlua_core_get_stats(lua_State *L, xlua_core_stats *out);
void luaopen_xlua(lua_State *L);
int xluaL_loadbuffer(lua_State *L, const char *buff, int size, const char *name);
int lua_pcall(lua_State *L, int nargs, int nresults, int errfunc);
void xlua_push_csharp_function(lua_State *L, lua_CFunction fn, int n);
int xlua_setglobal(lua_State *L, const char *name);
const char *lua_tolstring(lua_State *L, int idx, size_t *len);
void lua_settop(lua_State *L, int idx);
int xlua_memory_snapshot(lua_State *L, int max_objects, void **out, int *out_size);
void xlua_memory_snapshot_free(void *buffer);

/* What a C# function called from Lua does when it takes a memory snapshot. */
static int cs_snapshot(lua_State *L) {
  void *out; int n;
  if (xlua_memory_snapshot(L, 0, &out, &n) == 0) xlua_memory_snapshot_free(out);
  return 0;
}

static void run(const char *title, const char *code) {
  xlua_core_config cfg = {0}; int32_t st; xlua_core_stats s; int r;
  lua_State *L = xlua_core_newstate(&cfg, &st);
  luaopen_xlua(L);
  xlua_push_csharp_function(L, cs_snapshot, 0); xlua_setglobal(L, "cs_snapshot");
  xlua_core_set_limits(L, 100000, 0, 2);  /* 100000 instructions; flag 2 as in the other limit checks of this hunt */
  r = xluaL_loadbuffer(L, code, (int)strlen(code), "chunk");
  if (r == 0) r = lua_pcall(L, 0, 0, 0);
  xlua_core_get_stats(L, &s);
  printf("%s: status %d (%s), instructions counted %lld, stop reason %lld\n", title, r,
         r ? lua_tolstring(L, -1, NULL) : "the loop of 2,000,000 iterations finished",
         (long long)s.instructions, (long long)s.stop_reason);
  lua_settop(L, 0);
  xlua_core_close(L);
}

int main(void) {
  run("no snapshot", "for i = 1, 2000000 do end");
  run("snapshot every 100 iterations", "for i = 1, 2000000 do if i % 100 == 0 then cs_snapshot() end end");
  return 0;
}
