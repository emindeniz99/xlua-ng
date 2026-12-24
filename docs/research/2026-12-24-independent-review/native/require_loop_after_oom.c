/*
 * A require that fails with a memory error leaves its 'loading' marker behind.
 * Every later require of that module fails with a false 'loop requiring module'.
 * Expected: the second require returns the module (answer 42).
 *
 * Build the library from the repository root (out of tree), then this file:
 *   cmake -S build -B out55 -DLUA_VERSION=5.5.1 -DXLUA_LUASCRIPT=ON -DXLUA_BUFFER=ON -DCMAKE_BUILD_TYPE=Release
 *   cmake --build out55
 *   cc docs/research/2026-12-24-independent-review/native/require_loop_after_oom.c -Lout55 -lxlua -Wl,-rpath,$PWD/out55 -o require_loop_after_oom && ./require_loop_after_oom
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
typedef struct { const char *code; int32_t code_len; const char *chunkname; int32_t chunkname_len; } xlua_core_source;
typedef int32_t (*xlua_core_resolver)(void *host, const char *name, int32_t name_len, xlua_core_source *out);
void xlua_core_set_resolver(xlua_core_resolver fn);
int xlua_core_set_require(lua_State *L, int32_t enabled);
static int32_t resolver(void *host, const char *name, int32_t n, xlua_core_source *out) {
  (void)host; (void)name; (void)n;
  out->code = "return {answer = 42}"; out->code_len = 20; return 1;
}
int main(void) {
  xlua_core_config cfg = {0}; int32_t st; cfg.sandbox = 1;
  lua_State *L = xlua_core_open(&cfg, NULL, &st);
  xlua_core_call_t c; int r; xlua_core_stats s;
  xlua_core_set_resolver(resolver);
  xlua_core_set_require(L, 1);
  r = run(L, CALL_CHUNK,
    "function try() local ok, e = pcall(require, 'mod') return ok, tostring(e) end\n"
    "function again() local ok, e = pcall(require, 'mod') return ok, type(e) == 'table' and e.answer or tostring(e) end", 0, &c);
  if (r) { printf("chunk: %s\n", c.error); return 1; }
  xlua_gc(L, 2, 0);
  xlua_core_get_stats(L, &s);
  /* room for the call itself, not for the module's environment (some KB of library copies) */
  xlua_core_set_memory_limit(L, s.memory_used + 1500);
  memset(&c, 0, sizeof c); c.kind = CALL_GLOBAL; c.name = "try"; c.name_len = 3; c.results = R; c.results_cap = 4;
  r = xlua_core_call(L, &c);
  printf("first require under the memory limit: call status %d, pcall ok %d, error '%.*s'\n", r, (int)R[0].u.i, R[1].len, R[1].u.s);
  xlua_core_set_memory_limit(L, 0);  /* plenty of memory now */
  memset(&c, 0, sizeof c); c.kind = CALL_GLOBAL; c.name = "again"; c.name_len = 5; c.results = R; c.results_cap = 4;
  r = xlua_core_call(L, &c);
  if (r) printf("second: status %d %s\n", r, c.error);
  else if (R[1].type == T_STR) printf("second require without a limit: pcall ok %d, error '%.*s'\n", (int)R[0].u.i, R[1].len, R[1].u.s);
  else printf("second require without a limit: pcall ok %d, answer %lld\n", (int)R[0].u.i, (long long)R[1].u.i);
  xlua_core_close(L);
  return 0;
}
