/*
 * A call that fails with a memory error while its results are converted leaves
 * the handles of the results already converted in the registry. The caller sees
 * nresults 0 and cannot release them.
 * Expected: no line of the form 'N tables are still referenced'.
 *
 * Build the library from the repository root (out of tree), then this file:
 *   cmake -S build -B out55 -DLUA_VERSION=5.5.1 -DXLUA_LUASCRIPT=ON -DXLUA_BUFFER=ON -DCMAKE_BUILD_TYPE=Release
 *   cmake --build out55
 *   cc docs/research/2026-12-24-independent-review/native/result_handle_leak.c -Lout55 -lxlua -Wl,-rpath,$PWD/out55 -o result_handle_leak && ./result_handle_leak
 * Use -DLUA_VERSION=5.4.9 for Lua 5.4. With -DXLUA_SANITIZE=address,undefined in the
 * library, add -fsanitize=address,undefined to the cc line and run with
 * ASAN_OPTIONS=detect_leaks=0.
 */
/* Mirrors of build/xlua_core.h (the exported ABI only). */
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef struct lua_State lua_State;
typedef struct { int64_t memory_limit; uint32_t seed; int32_t has_seed, libs, sandbox; } xlua_core_config;
typedef struct { int64_t memory_used, memory_peak, memory_limit, refusals, overdrafts, host_oom, instructions, stop_reason, instruction_limit, time_limit_ns; } xlua_core_stats;
typedef struct { int32_t type, len; union { int64_t i; double n; const char *s; } u; } xlua_value;
typedef struct { int64_t instructions; const char *name, *code; const xlua_value *args; xlua_value *results; const char *error, *traceback;
  int32_t kind, env, fn, name_len, code_len, nargs, results_cap, nresults, error_len, traceback_len, error_ref, mode, flags; } xlua_core_call_t;
typedef struct { lua_State *L; const xlua_value *args; xlua_value *results; const char *error;
  int32_t nargs, results_cap, nresults, status, error_len, error_arg, yieldable, id; } xlua_core_frame;
typedef void (*xlua_core_dispatch)(void *host, int32_t fn_id, xlua_core_frame *frame);
enum { T_NIL, T_BOOL, T_INT, T_NUM, T_STR, T_TABLE, T_FUNC, T_BUFFER, T_OTHER, T_THREAD };
enum { CALL_GLOBAL = 0, CALL_REF = 1, CALL_CHUNK = 2, CALL_COMPILE = 3, CALL_RESUME = 4, CALL_CLOSE = 5, CALL_START = 8 };
enum { H_GET, H_SET, H_LEN, H_NEXT, H_INEXT, H_NEWTABLE, H_NEWENV, H_REF, H_KEY, H_EQUAL, H_NEWBUFFER, H_BUFFER };
lua_State *xlua_core_open(const xlua_core_config *cfg, void *host, int32_t *status);
void xlua_core_close(lua_State *L);
int xlua_core_set_memory_limit(lua_State *L, int64_t bytes);
int xlua_core_get_stats(lua_State *L, xlua_core_stats *out);
int xlua_core_set_limits(lua_State *L, int64_t instructions, int64_t time_ns, int32_t flags);
int xlua_core_handle(lua_State *L, int32_t op, xlua_value *v);
int xlua_core_unref(lua_State *L, int32_t ref);
int xlua_core_call(lua_State *L, xlua_core_call_t *c);
void xlua_core_set_dispatcher(xlua_core_dispatch fn);
int xlua_core_register(lua_State *L, int32_t env, const char *name, int32_t name_len, int32_t fn_id, int32_t *old_id);
int xlua_core_interrupt(lua_State *L);
int64_t xlua_core_watch(lua_State *L);
int xlua_gc(lua_State *L, int what, int data);
static xlua_value R[64];
static int run(lua_State *L, int kind, const char *code, int fn, xlua_core_call_t *c) {
  memset(c, 0, sizeof *c);
  c->kind = kind; c->code = code; c->code_len = code ? (int32_t)strlen(code) : 0; c->name = "t"; c->name_len = 1;
  c->fn = fn; c->results = R; c->results_cap = 64;
  return xlua_core_call(L, c);
}
#define N 3000
static xlua_value RR[N];
static int64_t used(lua_State *L) { xlua_core_stats s; xlua_core_get_stats(L, &s); return s.memory_used; }
int main(void) {
  int64_t delta;
  for (delta = 1024; delta < 400000; delta += 1024) {
    xlua_core_config cfg = {0}; int32_t st; cfg.sandbox = 1;
    lua_State *L = xlua_core_open(&cfg, NULL, &st);
    xlua_core_call_t c; int r; long long left;
    r = run(L, CALL_CHUNK,
      "list = {} weak = setmetatable({}, {__mode = 'k'})\n"
      "for i = 1, 3000 do list[i] = {} weak[list[i]] = true end\n"
      "function f() return table.unpack(list) end\n"
      "function drop() list = nil end\n"
      "function count() local n = 0 for _ in pairs(weak) do n = n + 1 end return n end", 0, &c);
    if (r) { printf("chunk %d %s\n", r, c.error); return 1; }
    xlua_gc(L, 2, 0);
    xlua_core_set_memory_limit(L, used(L) + delta);
    memset(&c, 0, sizeof c); c.kind = CALL_GLOBAL; c.name = "f"; c.name_len = 1; c.results = RR; c.results_cap = N;
    r = xlua_core_call(L, &c);
    xlua_core_set_memory_limit(L, 0);
    if (r == 0) { printf("delta %lld: the call passed, %d results\n", (long long)delta, c.nresults); xlua_core_close(L); break; }
    memset(&c, 0, sizeof c); c.kind = CALL_GLOBAL; c.name = "drop"; c.name_len = 4; xlua_core_call(L, &c);
    xlua_gc(L, 2, 0); xlua_gc(L, 2, 0);
    memset(&c, 0, sizeof c); c.kind = CALL_GLOBAL; c.name = "count"; c.name_len = 5; c.results = R; c.results_cap = 4;
    xlua_core_call(L, &c);
    left = (long long)R[0].u.i;
    if (left != 0) printf("delta %lld: call failed with status %d (nresults %d), and %lld tables are still referenced after the script dropped them\n", (long long)delta, r, 0, left);
    xlua_core_close(L);
  }
  return 0;
}
