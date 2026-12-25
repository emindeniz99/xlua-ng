/* Tests build/xlua_small_blocks.c (CMake XLUA_SMALL_BLOCKS), for small_blocks_check.py: compiled with it and Lua's files,
 * with malloc and mmap replaced so that each request can be refused and what is not given back is counted. */
#define _GNU_SOURCE
#include <pthread.h>
#include <stddef.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/mman.h>
#include <unistd.h>
#include "lua.h"
#include "lauxlib.h"
#include "lualib.h"

#define CHECK(ok) do { if (!(ok)) { printf("FAILED line %d: %s\n", __LINE__, #ok); exit(1); } } while (0)

static __thread long held, refuse_at; /* blocks and chunks not given back; the request that fails, and all after it */
static __thread size_t dropped;
static int refused(void) { return refuse_at > 0 && --refuse_at == 0 && (refuse_at = 1); }
static void *test_malloc(size_t n) { void *p = refused() ? NULL : malloc(n); held += p != NULL; return p; }
static void *test_calloc(size_t n, size_t m) { void *p = refused() ? NULL : calloc(n, m); held += p != NULL; return p; }
static void *test_realloc(void *old, size_t n) { void *p = refused() ? NULL : realloc(old, n); held += p != NULL && old == NULL; return p; }
static void test_free(void *p) { held -= p != NULL; free(p); }
static void *test_mmap(void *at, size_t n, int prot, int flags, int fd, off_t o) { void *p = refused() ? MAP_FAILED : mmap(at, n, prot, flags, fd, o); held += p != MAP_FAILED; return p; }
static int test_munmap(void *p, size_t n) { held--; return munmap(p, n); }
static size_t system_page = 4096;
/* As the system does: whole pages of its own, so a larger page takes the neighbours along. */
static int test_madvise(void *p, size_t n, int how) { dropped += n; return madvise(p, (n + system_page - 1) & ~(system_page - 1), how); }
static long test_sysconf(int name) { return name == _SC_PAGESIZE ? (long)system_page : sysconf(name); }
#define malloc test_malloc
#define calloc test_calloc
#define realloc test_realloc
#define free test_free
#define mmap test_mmap
#define munmap test_munmap
#define madvise test_madvise
#define sysconf test_sysconf
#include "../../build/xlua_small_blocks.c"
#undef malloc
#undef calloc
#undef realloc
#undef free

/* Lua's own, for the sanitizers only. */
static void *plain_alloc(void *ud, void *p, size_t osize, size_t nsize) {
	(void)ud;
	(void)osize;
	if (nsize == 0) {
		free(p);
		return NULL;
	}
	return realloc(p, nsize);
}

static lua_State *new_state(void) {
#if LUA_VERSION_NUM >= 505
	return xlua_small_newstate(plain_alloc, NULL, 1);
#else
	return xlua_small_newstate(plain_alloc, NULL);
#endif
}

#if !defined(PLAIN_MALLOC)

static uint32_t state = 1;
static uint32_t next(uint32_t n) { state = state * 1664525u + 1013904223u; return (state >> 8) % n; }

/* Random blocks beside a list of what each must hold. */
static void random_blocks(void) {
	enum { N = 30000 };
	static struct { unsigned char *p; size_t n; unsigned char fill; } b[N];
	arena *a = (arena *)test_calloc(1, sizeof *a);
	char *anchor = (char *)small_alloc(a, NULL, 8, 1000); /* as the state itself: a large block that goes last */
	long i, rounds;
	size_t k;
	for (rounds = 0; rounds < 3000000; rounds++) {
		const uint32_t phase = (uint32_t)(rounds / 300000) & 1; /* mostly taking, then mostly giving back */
		size_t n = next(10) == 0 ? next(1000) : next(145);
		unsigned char *p;
		i = next(N);
		if (next(4) < 1 + phase * 2) n = 0;
		p = (unsigned char *)small_alloc(a, b[i].p, b[i].p != NULL ? b[i].n : next(10), n);
		CHECK((p == NULL) == (n == 0));
		if (n != 0) {
			CHECK(((uintptr_t)p & (n <= SMALL ? 15 : _Alignof(max_align_t) - 1)) == 0); /* malloc gives 8 on 32-bit ARM */
			for (k = 0; b[i].p != NULL && k < b[i].n && k < n; k++) CHECK(p[k] == b[i].fill);
			b[i].fill = (unsigned char)rounds;
			memset(p, b[i].fill, n);
		}
		b[i].p = p;
		b[i].n = n;
		if (rounds % 100000 == 0) {
			long j;
			for (j = 0; j < N; j++) for (k = 0; b[j].p != NULL && k < b[j].n; k++) CHECK(b[j].p[k] == b[j].fill);
		}
	}
	for (i = 0; i < N; i++) {
		if (b[i].p != NULL) small_alloc(a, b[i].p, b[i].n, 0);
		b[i].p = NULL;
	}
	/* Each page is in one place, but for the one that an unaligned chunk loses. */
	CHECK(a->used < CLASSES && a->waitings <= WAITING + CLASSES);
	CHECK(a->idles + a->waitings + a->used <= a->chunk_count * (CHUNK / PAGE) && a->idles + a->waitings + a->used >= a->chunk_count * (CHUNK / PAGE - 1));
	CHECK((dropped > 0) == (system_page <= PAGE));
	small_alloc(a, anchor, 1000, 0);
	CHECK(held == 0);
}

#endif

static const char program[] =
	"local keep = {} for i = 1, 3000 do keep[i % 700 + 1] = {x = i, name = 'item' .. i, f = function() return i end, list = {i, i + 1, i + 2}} end "
	"local c = coroutine.wrap(function() for i = 1, 3 do coroutine.yield(i) end end) assert(c() + c() == 3) "
	"local s = {} for i = 1, 200 do s[#s + 1] = ('x'):rep(i % 140) end assert(#table.concat(s) > 1000) "
	"for i = 1, 700 do local k = keep[i] assert(k.f() == k.x and k.list[3] == k.x + 2 and k.name == 'item' .. k.x) end collectgarbage() return #keep";

/* Every request of a state's life refused in turn: an error or no state, and nothing left behind. */
static void refusals(void) {
	long at, states = 0;
	for (at = 1; ; at += at < 400 ? 1 : 37) {
		lua_State *L;
		int status, all;
		refuse_at = at;
		L = new_state();
		if (L != NULL) {
			states++;
			status = luaL_loadstring(L, program);
			if (status == 0) status = lua_pcall(L, 0, 0, 0); /* without the libraries it ends in an error of its own */
			CHECK(status != 0);
			lua_settop(L, 0);
			lua_close(L);
		}
		all = refuse_at > 1; /* not reached */
		refuse_at = 0;
		CHECK(held == 0);
		if (all) break;
	}
	CHECK(states > 0);
}

static int open_all(lua_State *L) { luaL_openlibs(L); return 0; }

static void refusals_in_scripts(void) {
	long at;
	int passed = 0;
	for (at = 1; !passed; at += at < 300 ? 7 : 211) {
		lua_State *L = new_state();
		CHECK(L != NULL);
		refuse_at = at;
		lua_pushcfunction(L, open_all);
		if (lua_pcall(L, 0, 0, 0) == 0 && luaL_loadstring(L, program) == 0 && lua_pcall(L, 0, 1, 0) == 0) {
			CHECK(lua_tointeger(L, -1) == 700);
			passed = refuse_at > 1;
		} else {
			CHECK(lua_type(L, -1) == LUA_TSTRING && strstr(lua_tostring(L, -1), "not enough memory") != NULL);
			/* The state still works once there is memory. */
			refuse_at = 0;
			lua_settop(L, 0);
			lua_pushcfunction(L, open_all);
			CHECK(lua_pcall(L, 0, 0, 0) == 0 && luaL_loadstring(L, program) == 0 && lua_pcall(L, 0, 1, 0) == 0);
		}
		refuse_at = 0;
		lua_close(L);
		CHECK(held == 0);
	}
}

#if !defined(PLAIN_MALLOC)
/* The numbers of xlua.small_blocks(). */
static void usage(lua_State *L, double *held_bytes, double *live) {
	CHECK(xlua_small_blocks_usage(L) == 2);
	*held_bytes = lua_tonumber(L, -2);
	*live = lua_tonumber(L, -1);
	lua_pop(L, 2);
	CHECK(*live > 0 && *live <= *held_bytes);
}

static void numbers(void) {
	double held0, live0, held1, live1, held2, live2; /* at the start, with 20,000 tables, without them */
	lua_State *L = new_state(), *other = luaL_newstate();
	CHECK(L != NULL && other != NULL && xlua_small_blocks_usage(other) == 0);
	lua_close(other);
	luaL_openlibs(L);
	lua_gc(L, LUA_GCCOLLECT);
	usage(L, &held0, &live0);
	CHECK(luaL_loadstring(L, "t = {} for i = 1, 20000 do t[i] = {i, i} end") == 0 && lua_pcall(L, 0, 0, 0) == 0);
	usage(L, &held1, &live1);
	CHECK(live1 - live0 > 20000 * 64 && held1 < live1 * 1.2);
	CHECK(luaL_loadstring(L, "t = nil collectgarbage() collectgarbage()") == 0 && lua_pcall(L, 0, 0, 0) == 0);
	usage(L, &held2, &live2);
	/* A page or two of each class are in use, as many wait, and WAITING more. */
	CHECK(live2 < live0 + 4096 && held2 <= (WAITING + 2 * (CLASSES + 2)) * (double)PAGE);
	lua_close(L);
	CHECK(held == 0);
}
#endif

/* 1,000 states at once, closed in another order, and 1,000 one after the other. */
static void many_states(void) {
	enum { N = 1000 };
	static lua_State *states[N];
	int i;
	for (i = 0; i < 2 * N; i++) {
		lua_State *L = new_state();
		CHECK(L != NULL);
		luaL_openlibs(L);
		CHECK(luaL_loadstring(L, "local t = {} for i = 1, 100 do t[i] = {name = 'n' .. i} end return #t") == 0 && lua_pcall(L, 0, 1, 0) == 0
			&& lua_tointeger(L, -1) == 100);
		if (i < N) {
			states[i] = L;
			continue;
		}
		lua_close(L);
		lua_close(states[(i * 7) % N]);
	}
	CHECK(held == 0);
}

static void *thread(void *unused) {
	int i;
	for (i = 0; i < 30; i++) {
		lua_State *L = new_state();
		CHECK(L != NULL);
		luaL_openlibs(L);
		CHECK(luaL_loadstring(L, program) == 0 && lua_pcall(L, 0, 1, 0) == 0 && lua_tointeger(L, -1) == 700);
		lua_close(L);
		CHECK(held == 0);
	}
	return unused;
}

int main(void) {
	pthread_t threads[4];
	int i;
#if defined(PLAIN_MALLOC)
	puts("plain malloc: a sanitizer is on");
#else
	random_blocks();
	system_page = 65536; /* Linux on ARM64 can have such pages */
	dropped = 0;
	random_blocks();
	system_page = 4096;
	refusals();
	refusals_in_scripts();
	numbers();
#endif
	many_states();
	thread(NULL);
	for (i = 0; i < 4; i++) CHECK(pthread_create(&threads[i], NULL, thread, NULL) == 0);
	for (i = 0; i < 4; i++) pthread_join(threads[i], NULL);
	puts("ok");
	return 0;
}
