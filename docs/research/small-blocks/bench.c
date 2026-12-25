/* Lua's allocations with malloc and with the two pools of pool.h (run.py).
 *   bench malloc|simple|arena          ns of lines that make objects, the best of 40 loops
 *   bench malloc|simple|arena FILE.lua  the same of the nine programs of Test/MobileSmoke/games.lua, in us
 *   bench malloc|simple|arena all|most what the process holds after a peak whose objects all go, or 49 of 50 */
#if defined(LIBRARY) /* the Lua of a libxlua.so and its luaL_newstate */
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#else
#include "pool.h"
#endif
#include <malloc.h>
#include <stdio.h>
#include <time.h>
#include "lua.h"
#include "lauxlib.h"
#include "lualib.h"

static double now(void) {
	struct timespec t;
	clock_gettime(CLOCK_MONOTONIC, &t);
	return (double)t.tv_sec * 1e9 + (double)t.tv_nsec;
}

/* The memory of the process in MB. */
static double resident(void) {
	long all, here = 0;
	FILE *f = fopen("/proc/self/statm", "r");
	if (f == NULL || fscanf(f, "%ld %ld", &all, &here) != 2) {
		exit(1);
	}
	fclose(f);
	return (double)here * 4.0 / 1024;
}

static int meta;

/* As xLua makes a Vector3. */
static int vec(lua_State *L) {
	float *p = (float *)lua_newuserdatauv(L, 20, 0);
	p[2] = (float)lua_tonumber(L, 1);
	lua_rawgeti(L, LUA_REGISTRYINDEX, meta);
	lua_setmetatable(L, -2);
	return 1;
}

static void run(lua_State *L, const char *code) {
	if (luaL_dostring(L, code)) {
		puts(lua_tostring(L, -1));
		exit(1);
	}
}

static const char *const rows[][2] = {
	{ "empty loop", "local x = i" },
	{ "vector userdata", "local v = vec(i)" },
	{ "{x = i, y = 2, z = 3}", "local t = {x = i, y = 2, z = 3}" },
	{ "{i, 2, 3}", "local t = {i, 2, 3}" },
	{ "{}", "local t = {}" },
	{ "closure", "local f = function() return i end" },
	{ "'item' .. i", "local s = 'item' .. i" },
	{ "tostring(i + 0.5)", "local s = tostring(i + 0.5)" },
	{ "object of a class", "local o = setmetatable({hp = i, name = 'x'}, class)" },
	{ "a list of 20", "local t = {} for k = 1, 20 do t[k] = k end" },
	{ "string.format", "local s = format('%d/%d', i, 7)" },
	{ "coroutine", "local c = wrap(nop) c()" },
	{ "mixed", "local p = vec(i) local e = {pos = p, id = i} live[i % 1000 + 1] = e local s = 'hp ' .. (i % 5000) local f = function() return e end" },
	{ "one of 100,000 replaced", "local k = random(100000) old[k] = {x = k}" },
};

/* The programs with the counts that games.lua names. */
static const struct { const char *name; int n; } programs[] = {
	{ "game_entities", 40 }, { "game_vectors", 500 }, { "game_particles", 30 }, { "game_path", 2 }, { "game_events", 300 },
	{ "game_inventory", 30 }, { "game_results", 500 }, { "game_behaviour", 200 }, { "game_parse", 100 },
};

static void time_programs(lua_State *L, const char *file) {
	int r, k;
	if (luaL_dofile(L, file)) {
		puts(lua_tostring(L, -1));
		exit(1);
	}
	for (r = 0; r < (int)(sizeof programs / sizeof *programs); r++) {
		double best = 1e18;
		for (k = 0; k < 40; k++) {
			double t = now();
			int i;
			for (i = 0; i < 10; i++) {
				lua_getfield(L, -1, programs[r].name);
				lua_pushinteger(L, programs[r].n);
				lua_call(L, 1, 0);
			}
			t = (now() - t) / 1000 / (10 * programs[r].n);
			if (t < best) best = t;
		}
		printf("%s|%.3f\n", programs[r].name, best);
	}
}

#define PEAK "peak = {} for i = 1, 400000 do peak[i] = {x = i, y = i, name = 'n' .. i} end"

int main(int argc, char **argv) {
#if defined(LIBRARY)
	lua_State *L = luaL_newstate();
#else
	static simple a_simple;
	static arena an_arena;
	const char *kind = argc > 1 ? argv[1] : "malloc";
	const int is_simple = strcmp(kind, "simple") == 0, is_arena = strcmp(kind, "arena") == 0;
	lua_State *L = lua_newstate(is_simple ? simple_alloc : is_arena ? arena_alloc : malloc_alloc,
		is_simple ? (void *)&a_simple : is_arena ? (void *)&an_arena : NULL, 1);
#endif
	int r, k;
	luaL_openlibs(L);
	lua_register(L, "vec", vec);
	lua_newtable(L);
	meta = luaL_ref(L, LUA_REGISTRYINDEX);
	run(L, "class = {} class.__index = class live = {} format, wrap, random = string.format, coroutine.wrap, math.random math.randomseed(1) function nop() end");
	if (argc > 2 && strstr(argv[2], ".lua") != NULL) {
		time_programs(L, argv[2]);
		return 0;
	}
	if (argc > 2) {
		double t;
		printf("start %.1f", resident());
		run(L, PEAK);
		printf(", peak %.1f (Lua counts %.1f)", resident(), lua_gc(L, LUA_GCCOUNT) / 1024.0);
		run(L, strcmp(argv[2], "all") == 0 ? "peak = nil collectgarbage() collectgarbage()"
			: "for i = 1, 400000 do if i % 50 ~= 0 then peak[i] = nil end end collectgarbage() collectgarbage()");
		printf(", after %.1f (Lua counts %.1f)", resident(), lua_gc(L, LUA_GCCOUNT) / 1024.0);
		t = now();
		mallopt(-101, 0); /* M_PURGE of Android's malloc */
		malloc_trim(0);
		printf(", purged %.1f in %.0f ms", resident(), (now() - t) / 1e6);
		t = now();
		run(L, PEAK);
		printf(", a second peak %.1f in %.0f ms\n", resident(), (now() - t) / 1e6);
		return 0;
	}
	run(L, "old = {} for i = 1, 100000 do old[i] = {x = i} end");
	for (r = 0; r < (int)(sizeof rows / sizeof *rows); r++) {
		char code[512];
		double best = 1e18;
		const int n = 20000;
		snprintf(code, sizeof code, "local vec, class, live, old, format, wrap, random, nop, tostring, setmetatable = vec, class, live, old, format, wrap, random, nop, tostring, setmetatable"
			" return function(n) for i = 1, n do %s end end", rows[r][1]);
		run(L, code);
		for (k = 0; k < 40; k++) {
			double t = now();
			lua_pushvalue(L, -1);
			lua_pushinteger(L, n);
			lua_call(L, 1, 0);
			t = (now() - t) / n;
			if (t < best) best = t;
		}
		printf("%s|%.1f\n", rows[r][0], best);
		lua_settop(L, 0);
	}
	return 0;
}
