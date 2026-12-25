/*
 *Tencent is pleased to support the open source community by making xLua available.
 *Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 *Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 *http://opensource.org/licenses/MIT
 *Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

#define LUA_LIB

/* XLUA_AMALGAMATION: the Unity WebGL build compiles all sources as one translation
   unit and has no include paths, so it includes the Lua headers before this file. */
#if !defined(XLUA_AMALGAMATION)
#include "lua.h"
#include "lualib.h"
#include "lauxlib.h"
#endif

#include <limits.h>
#include <math.h>
#include <stddef.h>
#include <string.h>
#include <stdint.h>
#include "i64lib.h"

#if defined(USING_LUAJIT)
#include "lj_obj.h"
#include "lj_gc.h"
#include "lj_meta.h"
#include "lj_str.h"
#include "lj_tab.h"
/* xlua_gl reads lua_State through lj_obj.h, whose layout follows LJ_GC64. A
 * 64-bit LuaJIT is supported in GC64 mode only, the mode of every 64-bit
 * plugin (build/README.md, "LuaJIT GC64"); 32-bit targets have one mode. This
 * catches LUAJIT_DISABLE_GC64 passed to this file; CMakeLists.txt checks the
 * library itself. */
#if LJ_64 && !LJ_GC64
#error "xLua needs a 64-bit LuaJIT in GC64 mode: build LuaJIT and xlua.c without LUAJIT_DISABLE_GC64 (msvcbuild_mt.bat without nogc64)"
#endif
#elif !defined(XLUA_AMALGAMATION)
#include "lapi.h"
#include "lgc.h"
#include "lstate.h"
#include "lstring.h"
#include "ltable.h"
#endif

#include "xlua_core.h"

/*
** stdcall C function support
*/

static int tag = 0;
/* Event names for the xlua.sethook profiler. Event 4 is LUA_HOOKTAILRET in
 * Lua 5.1 and LuaJIT (which never reports it) and LUA_HOOKTAILCALL since Lua
 * 5.2: the entry of a function reached through `return f()`. Upstream named it
 * "tail return" everywhere, so perf.profiler took a tail call for a return. */
#if defined(USING_LUAJIT)
static const char *const hooknames[] = {"call", "return", "line", "count", "tail return"};
#else
static const char *const hooknames[] = {"call", "return", "line", "count", "tail call"};
#endif
static int hook_index = -1;

LUA_API void *xlua_tag(void)
{
	return &tag;
}

LUA_API int xlua_get_registry_index(void) {
	return LUA_REGISTRYINDEX;
}

LUA_API int xlua_get_lib_version(void) {
	return 119;
}

#if LUA_VERSION_NUM >= 505
/* Lua 5.5 made this a macro; managed P/Invoke still needs the symbol. */
#undef luaL_openlibs
LUA_API void luaL_openlibs(lua_State *L) {
    luaL_openselectedlibs(L, ~0, 0);
}
#endif

#if defined(_MSC_VER)
#define XLUA_NOINLINE __declspec(noinline)
#elif defined(__GNUC__)
#define XLUA_NOINLINE __attribute__((noinline))
#else
#define XLUA_NOINLINE
#endif

/* A full userdata whose metatable holds the bridge tag: a C# object or
 * struct that xLua pushed. lua_getmetatable and lua_rawget ignore
 * __metatable, so XLUA_LOCK_METATABLES does not hide the tag from it. */
static XLUA_NOINLINE int is_cs_data(lua_State *L, int idx) {
	if (LUA_TUSERDATA == lua_type(L, idx) && lua_getmetatable(L, idx)) {
		lua_pushlightuserdata(L, &tag);
		lua_rawget(L,-2);
		if (!lua_isnil (L,-1)) {
			lua_pop (L, 2);
			return 1;
		}
		lua_pop (L, 2);
	}
	return 0;
}

#if LUA_VERSION_NUM >= 502
#define userdata_size(L, idx) ((size_t)lua_rawlen(L, idx))  /* a userdata's size fits in size_t */
#else
#define userdata_size(L, idx) ((size_t)lua_objlen(L, idx))
#endif

/* Both readers take the index only from a full userdata. A light userdata
 * (a C# IntPtr, or a native pointer from a C module) holds an address, not a
 * block: reading an int there is undefined, and obj.Method(ptr), a `.` where
 * `:` was meant, used to do it. The fast reader also needs room for the int,
 * which a zero-sized userdata (LuaJIT's newproxy) does not have. A tagged
 * userdata is always one of xLua's, at least an int long. Foreign full
 * userdata still pass the fast reader; the bridge checks of debug builds
 * (XLUA_BRIDGE_CHECKS, C#) use the safe one. */
LUA_API int xlua_tocsobj_safe(lua_State *L,int index) {
	int *udata = LUA_TUSERDATA == lua_type(L, index) ? (int *)lua_touserdata(L, index) : NULL;
	if (udata != NULL) {
		if (lua_getmetatable(L,index)) {
		    lua_pushlightuserdata(L, &tag);
			lua_rawget(L,-2);
			if (!lua_isnil (L,-1)) {
				lua_pop (L, 2);
				return *udata;
			}
			lua_pop (L, 2);
		}
	}
	return -1;
}

LUA_API int xlua_tocsobj_fast (lua_State *L,int index) {
	int *udata;
#if !defined(USING_LUAJIT)
	if (index > 0) { /* an argument: every call of an instance method asks for the first */
		const TValue *value = running_value(L, index);
		if (value == NULL || !ttisfulluserdata(value) || object_of(Udata, value)->len < sizeof(int)) {
			return -1;
		}
		return *(int *)(void *)getudatamem(object_of(Udata, value));
	}
#endif
	/* lua_touserdata is NULL for anything but userdata, and the length of a
	 * light userdata is 0: two calls instead of three with lua_type. */
	udata = (int *)lua_touserdata(L, index);
	if (udata != NULL && userdata_size(L, index) >= sizeof(int))
		return *udata;
	return -1;
}

/* A float as a C# uint for xlua_touint: truncated toward zero, then wrapped
 * modulo 2^32 like an integer (-1.5 and -1 both give 4294967295). NaN and
 * values outside the 64-bit range give 0. A plain (uint32_t) cast is undefined
 * for negative and too large values, and gave 0 on ARM64 but 4294967295 on
 * x86-64 for -1.5. C# arguments and struct fields now use xlua_tointeger64,
 * which rejects a float without an integer value; xlua_touint stays for array
 * elements and for wrappers generated before that change. */
static uint32_t number_to_uint32(lua_Number n) {
	if (n >= -9223372036854775808.0 && n < 9223372036854775808.0) {
		return (uint32_t)(int64_t)n;
	}
	return 0;
}

#if LUA_VERSION_NUM == 501
#undef lua_getglobal
LUA_API int lua_getglobal (lua_State *L, const char *name) {
	lua_getfield(L, LUA_GLOBALSINDEX, name);
	return 0;
}

#undef lua_setglobal
LUA_API void lua_setglobal (lua_State *L, const char *name) {
	lua_setfield(L, LUA_GLOBALSINDEX, name);
}

LUA_API int lua_isinteger (lua_State *L, int idx) {
	(void)L;
	(void)idx;
	return 0;
}

LUA_API uint32_t xlua_objlen (lua_State *L, int idx) {
	return (uint32_t)lua_objlen (L, idx); /* the managed side reads a uint */
}

LUA_API uint32_t xlua_touint (lua_State *L, int idx) {
	return number_to_uint32(lua_tonumber(L, idx));
}

LUA_API void xlua_pushuint (lua_State *L, uint32_t n) {
	lua_pushnumber(L, n);
}
#endif

#if LUA_VERSION_NUM >= 503
/* The upvalue that holds a Lua function's environment: the one named _ENV,
 * which need not be the first. Without debug information (stripped bytecode)
 * every name reads "(no name)" ("(*no name)" in 5.3); a main chunk's only
 * upvalue is _ENV, so upvalue 1 is used then. 0 if the function has none. */
static int env_upvalue(lua_State *L, int idx) {
	const char *name;
	int i;
	for (i = 1; (name = lua_getupvalue(L, idx, i)) != NULL; i++) {
		lua_pop(L, 1);
		if (strcmp(name, "_ENV") == 0) {
			return i;
		}
		if (name[0] == '(') { /* no debug information: no name is known */
			return 1;
		}
	}
	return 0;
}

/* Lua 5.1's lua_setfenv for LuaEnv.LoadString/DoString and LuaFunction.SetEnv:
 * pops the table on top and makes it the environment of the Lua function at
 * idx; returns 1 if it did, 0 for C functions, functions that use no globals
 * and other values. A closure shares its _ENV upvalue with the chunk that
 * defined it and that chunk's other closures, so the function first gets an
 * upvalue of its own (the _ENV of a fresh empty chunk) instead of having the
 * shared one overwritten, which changed all their globals. */
#if defined(XLUA_BYTECODE_ONLY)
/* A bytecode-only build (CMake XLUA_BYTECODE_ONLY) cannot compile the empty
 * chunk. A copy of the function, dumped and loaded again, has fresh upvalues
 * as every loaded chunk has; its _ENV upvalue then serves the same purpose.
 * setfenv_copy raises only memory errors and runs protected, because C#
 * calls lua_setfenv directly. */
typedef struct setfenv_dump {
	int init;
	luaL_Buffer b;
} setfenv_dump;

/* As lstrlib.c's string.dump writer: the buffer starts in the writer, so
 * that the function stays on top for lua_dump (luaL_buffinit pushes a
 * placeholder in 5.4 and 5.5), and 5.5's final NULL block moves the result
 * to slot 1, because 5.5's lua_dump restores the stack top. A dump always
 * writes Lua's header first, so the buffer exists by then. */
static int setfenv_writer(lua_State *L, const void *p, size_t sz, void *ud) {
	setfenv_dump *d = (setfenv_dump *)ud;
	if (!d->init) {
		d->init = 1;
		luaL_buffinit(L, &d->b);
	}
#if LUA_VERSION_NUM >= 505
	if (p == NULL) {
		luaL_pushresult(&d->b);
		lua_replace(L, 1);
		return 0;
	}
#endif
	luaL_addlstring(&d->b, (const char *)p, sz);
	return 0;
}

/* function -> a copy of it, loaded from its stripped dump. */
static int setfenv_copy(lua_State *L) {
	setfenv_dump d;
	const char *s;
	size_t len;
	d.init = 0;
	lua_settop(L, 1);
	lua_pushvalue(L, 1);  /* on top for lua_dump; slot 1 receives the dump */
	/* lua_dump returns the writer's status, always 0 here; a memory error raises. */
	(void)lua_dump(L, setfenv_writer, &d, 1);
#if LUA_VERSION_NUM < 505  /* 5.5's final NULL block did this in setfenv_writer */
	luaL_pushresult(&d.b);
	lua_replace(L, 1);
#endif
	lua_settop(L, 1);
	s = lua_tolstring(L, 1, &len);
	if (luaL_loadbufferx(L, s, len, "=setfenv", "b") != LUA_OK) {
		return lua_error(L);
	}
	return 1;
}

/* lua_setfenv's second half for the function at idx, whose _ENV is upvalue
 * up (0: none), with the copy's upvalue up as the fresh one. */
static int setfenv_from_copy(lua_State *L, int idx, int up) {
	if (up != 0) {
		push_helper(L, setfenv_copy);
		lua_pushvalue(L, idx);
	}
	if (up == 0 || lua_pcall(L, 1, 1, 0) != LUA_OK) {
		lua_pop(L, up == 0 ? 1 : 2); /* the table, and the error if any */
		return 0;
	}
	lua_pushvalue(L, -2);
	lua_setupvalue(L, -2, up);
	lua_upvaluejoin(L, idx, up, -1, up);
	lua_pop(L, 2);
	return 1;
}
#endif

LUA_API int lua_setfenv(lua_State *L, int idx)
{
	int up = 0;
	idx = lua_absindex(L, idx);
	if (lua_type(L, idx) == LUA_TFUNCTION && !lua_iscfunction(L, idx)) {
		up = env_upvalue(L, idx);
	}
#if defined(XLUA_BYTECODE_ONLY)
	return setfenv_from_copy(L, idx, up);
#else
	if (up == 0 || luaL_loadbuffer(L, "", 0, "=setfenv") != LUA_OK) {
		lua_pop(L, up == 0 ? 1 : 2); /* the table, and the load error if any */
		return 0;
	}
	lua_pushvalue(L, -2);
	lua_setupvalue(L, -2, 1);
	lua_upvaluejoin(L, idx, up, -1, 1);
	lua_pop(L, 2);
	return 1;
#endif
}

LUA_API uint32_t xlua_objlen (lua_State *L, int idx) {
	return (uint32_t)luaL_len (L, idx);
}

LUA_API uint32_t xlua_touint (lua_State *L, int idx) {
	return lua_isinteger(L, idx) ? (uint32_t)lua_tointeger(L, idx) : number_to_uint32(lua_tonumber(L, idx));
}

LUA_API void xlua_pushuint (lua_State *L, uint32_t n) {
	lua_pushinteger(L, n);
}

#undef lua_insert
LUA_API void lua_insert (lua_State *L, int idx) {
    lua_rotate(L, idx, 1);
}

#undef lua_remove
LUA_API void lua_remove (lua_State *L, int idx) {
	lua_rotate(L, idx, -1);
	lua_pop(L, 1);
}

#undef lua_replace
LUA_API void lua_replace (lua_State *L, int idx) {
	lua_copy(L, -1, idx);
	lua_pop(L, 1);
}

#undef lua_pcall
/* Also the protected entry of a core state (xlua_core.h): every C# call into
 * Lua and the protected helpers below come through here. */
LUA_API int lua_pcall (lua_State *L, int nargs, int nresults, int errfunc) {
	xlua_core_entry entry;
	int status;
#if XLUA_CORE_LIMITS
	int base = lua_gettop(L) - nargs - 1;
#endif
	xlua_core_enter(L, &entry);
	status = lua_pcallk(L, nargs, nresults, errfunc, 0, NULL);
	xlua_core_leave(&entry);
#if XLUA_CORE_LIMITS
	if (status == LUA_OK && entry.xc != NULL && entry.stop != 0) {
		status = xlua_core_fail_stopped(L, entry.stop, base);  /* stopped after its last instruction */
	}
#endif
	return status;
}

#undef lua_tonumber
LUA_API lua_Number lua_tonumber (lua_State *L, int idx) {
	return lua_tonumberx(L, idx, NULL);
}

#endif

/* Since Lua 5.4, lua_newuserdata reserves one user value per userdata. xLua
 * stores none in its object handles and structs, so ask for zero slots. */
#if LUA_VERSION_NUM >= 504
#define new_userdata(L, size) lua_newuserdatauv(L, size, 0)
#else
#define new_userdata(L, size) lua_newuserdata(L, size)
#endif

/* A struct needs no finalizer. LuaJIT walks all userdata in the one step of its
 * collector that cannot be split, dead ones too: 7 to 8 ms in each cycle of a
 * game that reads many positions (docs/research/2026-12-24-frame-garbage.md).
 * The patched LuaJIT (build/LUA_PATCHES.md) keeps these out of that list. */
#if LUA_VERSION_NUM == 501
XLUA_INTERNAL void *xlua_newuserdata_plain(lua_State *L, size_t size);
#define new_struct(L, size) xlua_newuserdata_plain(L, size)
#else
#define new_struct(L, size) new_userdata(L, size)
#endif

#if LUA_VERSION_NUM < 503
#define lua_absindex(L, index) (((index) > 0 || (index) <= LUA_REGISTRYINDEX) ? (index) : lua_gettop(L) + (index) + 1)
#endif

static int c_getloaders(lua_State *L) {
	lua_getglobal(L, "package");
#if LUA_VERSION_NUM == 501
	lua_getfield(L, -1, "loaders");
#else
	lua_getfield(L, -1, "searchers");
#endif
	return 1;
}

/* package.searchers (LuaJIT: package.loaders) for LuaEnv.AddSearcher, or nil.
 * A script can set the global package to nil or another value, or give _G an
 * __index that raises; the lookup then raised with no handler (Lua's panic,
 * crash-inventory item 9) or through C# frames. It now runs under lua_pcall,
 * and any error gives nil, which C# reports as "Can not set searcher!". */
LUA_API void xlua_getloaders (lua_State *L) {
	push_helper(L, c_getloaders);
	if (lua_pcall(L, 0, 1, 0) != 0) {
		lua_pop(L, 1);
		lua_pushnil(L);
	}
}

LUA_API void xlua_rawgeti (lua_State *L, int idx, int64_t n) {
#if LUA_VERSION_NUM == 501
	lua_rawgeti(L, idx, (int)n); /* LuaJIT's lua_rawgeti takes an int; managed callers pass int indices */
#else
	lua_rawgeti(L, idx, (lua_Integer)n);
#endif
}

LUA_API void xlua_rawseti (lua_State *L, int idx, int64_t n) {
#if LUA_VERSION_NUM == 501
	lua_rawseti(L, idx, (int)n); /* LuaJIT's lua_rawseti takes an int; managed callers pass int indices */
#else
	lua_rawseti(L, idx, (lua_Integer)n);
#endif
}

LUA_API int xlua_ref_indirect(lua_State *L, int indirectRef) {
	int ret = 0;
	lua_rawgeti(L, LUA_REGISTRYINDEX, indirectRef);
	lua_pushvalue(L, -2);
	ret = luaL_ref(L, -2);
	lua_pop(L, 2);
	return ret;
}

LUA_API void xlua_getref_indirect(lua_State *L, int indirectRef, int reference) {
	lua_rawgeti(L, LUA_REGISTRYINDEX, indirectRef);
	lua_rawgeti(L, -1, reference);
	lua_remove(L, -2);
}

LUA_API int xlua_tointeger (lua_State *L, int idx) {
	return (int)lua_tointeger(L, idx);
}

LUA_API void xlua_pushinteger (lua_State *L, int n) {
	lua_pushinteger(L, n);
}

/* Lua 5.3's rule for a value that goes into an integer slot (luaL_checkinteger),
 * applied on every runtime: an integer, a float with an integer value in the
 * 64-bit range, or a string that converts to one of these. LuaJIT has only
 * doubles, so the same test is made on them, and an int64/uint64 userdata of
 * i64lib gives its 64 bits. Returns 1 and stores the value, or 0 for a number
 * or numeric string without an integer representation (a fraction, NaN, an
 * infinity, or outside the 64-bit range). Any other value gives 1 and 0: the
 * callers decide whether to accept it. */
static int value_to_integer(lua_State *L, int idx, int64_t *out) {
#if LUA_VERSION_NUM >= 503
	int isnum;
	lua_Integer v = lua_tointegerx(L, idx, &isnum);
	*out = isnum ? v : 0;
	return isnum || !lua_isnumber(L, idx);
#else
	lua_Number d;
	*out = 0;
	if (lua_isint64_or_uint64(L, idx)) {
		*out = lua_toint64(L, idx);
		return 1;
	}
	if (!lua_isnumber(L, idx)) {
		return 1;
	}
	d = lua_tonumber(L, idx);
	/* NaN fails the range test; the cast is defined inside the range. */
	if (!(d >= -9223372036854775808.0 && d < 9223372036854775808.0) || d != (lua_Number)(int64_t)d) {
		return 0;
	}
	*out = (int64_t)d;
	return 1;
#endif
}

/* For the C# integer casters (LuaDLL.cs xlua_checkinteger): the value at idx
 * by value_to_integer, and in *valid whether it has an integer representation.
 * The narrower C# types take the low bits of the result. */
LUA_API int64_t xlua_tointeger64(lua_State *L, int idx, int *valid) {
	int64_t v;
	*valid = value_to_integer(L, idx, &v);
	return v;
}

/* The value at idx as conv says: 1 value_to_integer's value, 2 the bits of
 * lua_tonumber's double, 4 the integer of a number, no string (an indexer's key,
 * which can be the name of a member), any other lua_toboolean. Returns 0 for a
 * value that value_to_integer refuses and, with 4, for one that is no number, else 1. */
static int read_value(lua_State *L, int idx, int conv, int64_t *value) {
	if (conv == 4) {
		if (lua_type(L, idx) != LUA_TNUMBER) {
			*value = 0;
			return 0;
		}
		conv = 1;
	}
	if (conv == 1) {
		return value_to_integer(L, idx, value);
	}
	if (conv == 2) {
		double d = (double)lua_tonumber(L, idx);
		memcpy(value, &d, sizeof d);
	} else {
		*value = lua_toboolean(L, idx);
	}
	return 1;
}

LUA_API void *xlua_gl(lua_State *L);

/* What generated C# needs first in an instance method: the pool index of
 * argument 1, as xlua_tocsobj_safe or _fast gives it, and in *gl xlua_gl, by
 * which it finds the environment, without a P/Invoke of its own. */
LUA_API int xlua_toself(lua_State *L, int safe, void **gl) {
	*gl = xlua_gl(L);
	return safe ? xlua_tocsobj_safe(L, 1) : xlua_tocsobj_fast(L, 1);
}

/* What generated C# reads at the start of a call, in one P/Invoke instead of
 * one for each value: self's pool index (bits 0 to 3 of convs: 1
 * xlua_tocsobj_fast, 2 xlua_tocsobj_safe, 0 a static function) and up to three
 * arguments after it that are numbers or booleans, with read_value's conv in 4
 * bits each, 0 after the last. *gl is xlua_gl's result. Returns read_value's
 * results, one bit each. */
LUA_API int xlua_to_values(lua_State *L, int convs, void **gl, int *self, int64_t *a, int64_t *b, int64_t *c) {
	int64_t *values[3];
	int first = 1;
	int valid = 0;
	int i, kind;
	values[0] = a;
	values[1] = b;
	values[2] = c;
	*gl = xlua_gl(L);
	*self = -1;
	*a = *b = *c = 0;
	if ((convs & 15) != 0) {
		*self = (convs & 15) == 1 ? xlua_tocsobj_fast(L, 1) : xlua_tocsobj_safe(L, 1);
		first = 2;
	}
	for (i = 0; i < 3 && (kind = (convs >> (4 * i + 4)) & 15) != 0; i++) {
		valid |= read_value(L, first + i, kind, values[i]) << i;
	}
	return valid;
}

/* For the C# overload checks of integer parameters: a number (not a string)
 * with an integer representation. */
LUA_API int xlua_isinteger_number(lua_State *L, int idx) {
	int64_t v;
	return lua_type(L, idx) == LUA_TNUMBER && value_to_integer(L, idx, &v);
}

/* For the C# overload selection (ObjectCasters.cs OverloadScore): what kind of
 * number the value at idx is, so that an integer prefers an integer overload
 * and a float a floating one. 0: not a number (strings included); 1: a float
 * without an integer representation (a fraction, NaN, an infinity, outside the
 * 64-bit range); 2 and 3: a float with an integer value (Lua 5.3+ only, such as
 * 3.0), outside or inside the int32 range; 4 and 5: an integer outside or
 * inside the int32 range. LuaJIT has only doubles: a value with an integer
 * representation counts as an integer there (4 or 5). */
LUA_API int xlua_number_kind(lua_State *L, int idx) {
	int64_t v;
	int integer;
	if (lua_type(L, idx) != LUA_TNUMBER) {
		return 0;
	}
#if LUA_VERSION_NUM >= 503
	integer = lua_isinteger(L, idx);
#else
	integer = 1;
#endif
	if (!value_to_integer(L, idx, &v)) {
		return 1;
	}
	return (integer ? 4 : 2) + (v >= INT32_MIN && v <= INT32_MAX);
}

/* Pushes the message luaL_argerror(L, arg, extramsg) raises for an argument
 * of the running C function, without raising it: the C# bridge cannot raise a
 * Lua error from C#, so it throws an exception with this text instead. A
 * function whose name Lua does not know is named '?' (luaL_argerror would
 * also search the loaded modules). */
LUA_API void xlua_pushargerror(lua_State *L, int arg, const char *extramsg) {
	lua_Debug ar;
	if (!lua_getstack(L, 0, &ar)) {
		lua_pushfstring(L, "bad argument #%d (%s)", arg, extramsg);
		return;
	}
	lua_getinfo(L, "n", &ar);
	luaL_where(L, 1);
	if (strcmp(ar.namewhat, "method") == 0) {
		arg--; /* self does not count */
		if (arg == 0) {
			lua_pushfstring(L, "calling '%s' on bad self (%s)", ar.name, extramsg);
			lua_concat(L, 2);
			return;
		}
	}
	lua_pushfstring(L, "bad argument #%d to '%s' (%s)", arg, ar.name != NULL ? ar.name : "?", extramsg);
	lua_concat(L, 2);
}

LUA_API void xlua_pushlstring (lua_State *L, const char *s, int len) {
	lua_pushlstring(L, s, len);
}

/* A protected entry of a core state (xlua_core.h): the parser runs under
 * lua_load's own protection, so a refused allocation returns LUA_ERRMEM. */
LUALIB_API int xluaL_loadbuffer (lua_State *L, const char *buff, int size,
                                const char *name) {
	xlua_core_entry entry;
	int status;
	xlua_core_enter(L, &entry);
	status = luaL_loadbuffer(L, buff, size, name);
	xlua_core_leave(&entry);
#if XLUA_CORE_LIMITS
	if (status == LUA_OK && entry.xc != NULL && entry.stop != 0) {
		/* an Interrupt or a deadline during the compile fails DoString here,
		 * instead of ending with this entry before the chunk runs */
		status = xlua_core_fail_stopped(L, entry.stop, lua_gettop(L) - 1);
	}
#endif
	return status;
}

static int c_lua_gettable(lua_State* L) {    
    lua_gettable(L, 1);    
    return 1;
}

LUA_API int xlua_pgettable(lua_State* L, int idx) {
    int top = lua_gettop(L);
    idx = lua_absindex(L, idx);
    push_helper(L, c_lua_gettable);
    lua_pushvalue(L, idx);
    lua_pushvalue(L, top);
    lua_remove(L, top);
    return lua_pcall(L, 2, 1, 0);
}

static int c_lua_gettable_bypath(lua_State* L) {
	size_t len = 0;
	const char * pos = NULL;
	const char * path = lua_tolstring(L, 2, &len);
	lua_pushvalue(L, 1);
	do {
		pos = strchr(path, '.');
		if (NULL == pos) {
			lua_pushlstring(L, path, len);
		} else {
			lua_pushlstring(L, path, pos - path);
			len = len - (pos - path + 1);
			path = pos + 1;
		}
		lua_gettable(L, -2);
		if (lua_type(L, -1) != LUA_TTABLE) {
			if (NULL != pos) { // not found in path
				lua_pushnil(L);
			}
			break;
		}
		lua_remove(L, -2);
	} while(pos);
    return 1;
}

LUA_API int xlua_pgettable_bypath(lua_State* L, int idx, const char *path) {
	idx = lua_absindex(L, idx);
	push_helper(L, c_lua_gettable_bypath);
	lua_pushvalue(L, idx);
	lua_pushstring(L, path);
	return lua_pcall(L, 2, 1, 0);
}

static int c_lua_settable(lua_State* L) {
    lua_settable(L, 1);
    return 0;
}

LUA_API int xlua_psettable(lua_State* L, int idx) {
    int top = lua_gettop(L);
    idx = lua_absindex(L, idx);
    push_helper(L, c_lua_settable);
    lua_pushvalue(L, idx);
    lua_pushvalue(L, top - 1);
    lua_pushvalue(L, top);
    lua_remove(L, top);
    lua_remove(L, top - 1);
    return lua_pcall(L, 3, 0, 0);
}

/* LuaTable.Get, ContainsKey and Set (Assets/XLua/Src/LuaTable.cs), on the
 * value of the registry reference ref. lua_gettable and lua_settable run a
 * metamethod only for a key whose raw value is nil (__index, __newindex) or
 * for a value that is not a table, and only then need lua_pcall's protection
 * (xlua_pgettable, xlua_psettable). Where the raw value is not nil, and for a
 * read from a table without a metatable, they give or change the raw value,
 * so these read and write it raw: no protected call, and one P/Invoke where
 * the bridge made four or five (docs/research/benchmark-vs-moonsharp-ng.md,
 * 2026-10-30). Anything else goes through lua_pcall as before. */

/* t[k] in place of the key on the top, as lua_gettable gives it. Returns the
 * type of the value, or -1 when lua_pcall failed, with the error object in
 * place of the key. */
static int getref_gettable(lua_State *L, int ref) {
	int status;
	lua_rawgeti(L, LUA_REGISTRYINDEX, ref);           /* k t */
	if (lua_type(L, -1) == LUA_TTABLE) {
		lua_pushvalue(L, -2);
		lua_rawget(L, -2);                            /* k t v */
		if (!lua_isnil(L, -1) || !lua_getmetatable(L, -2)) {
			lua_replace(L, -3);                       /* v t */
			lua_pop(L, 1);
			return lua_type(L, -1);
		}
		lua_pop(L, 2);                                /* k t */
	}
	push_helper(L, c_lua_gettable);
	lua_pushvalue(L, -2);
	lua_pushvalue(L, -4);                             /* k t f t k */
	status = lua_pcall(L, 2, 1, 0);                   /* k t v-or-error */
	lua_replace(L, -3);
	lua_pop(L, 1);
	return status == 0 ? lua_type(L, -1) : -1;
}

/* t[k] = v for the key and the value on the top, which it pops, as
 * lua_settable does. Returns 0, or the status of the failed lua_pcall with
 * the error object pushed in their place. */
static int getref_settable(lua_State *L, int ref) {
	lua_rawgeti(L, LUA_REGISTRYINDEX, ref);           /* k v t */
	if (lua_type(L, -1) == LUA_TTABLE) {
		lua_pushvalue(L, -3);
		lua_rawget(L, -2);                            /* k v t old */
		if (!lua_isnil(L, -1)) {
			lua_pop(L, 1);
			lua_insert(L, -3);                        /* t k v */
			lua_rawset(L, -3);
			lua_pop(L, 1);
			return 0;
		}
		lua_pop(L, 1);
	}
	push_helper(L, c_lua_settable);                   /* k v t f */
	lua_insert(L, -4);
	lua_insert(L, -3);                                /* f t k v */
	return lua_pcall(L, 3, 0, 0);
}

/* LuaTable.Get and ContainsKey: t[k] in place of the key on the top, with *top
 * the stack top below the key. Returns the value's type, or -1 with the error
 * object in place of the key. */
LUA_API int xlua_getref_get(lua_State *L, int ref, int *top) {
	*top = lua_gettop(L) - 1;
	return getref_gettable(L, ref);
}

/* xlua_getref_get for a key of len bytes at key (a C# string key, as UTF-8),
 * which it pushes; *top is the stack top before the call. */
LUA_API int xlua_getref_getfield(lua_State *L, int ref, const char *key, int len, int *top) {
	*top = lua_gettop(L);
	lua_pushlstring(L, key, (size_t)len);
	return getref_gettable(L, ref);
}

/* LuaTable.Get of a number or a boolean (LuaTable.cs ScalarRead): the read of
 * xlua_getref_get or xlua_getref_getfield, the value converted as conv says
 * and popped, so one P/Invoke does what three did (the read, the conversion
 * and lua_settop; 2026-10-31). conv: 1 value_to_integer's value with *valid
 * its result, as xlua_tointeger64 gives them; 2 lua_tonumber's double, as its
 * bits; any other value lua_toboolean (LuaTable.cs passes 3). There is no
 * type-only mode: for ContainsKey it measured slower than xlua_getref_get and
 * lua_settop, and was removed on 2026-12-18. Returns the value's type with
 * the stack at *top, or -1 with the error object on the top, as
 * xlua_getref_get. */
static int getref_value(lua_State *L, int type, int conv, int64_t *value, int *valid) {
	*value = 0;
	*valid = 1;
	if (type < 0) {
		return type;
	}
	*valid = read_value(L, -1, conv, value);
	lua_pop(L, 1);
	return type;
}

LUA_API int xlua_getref_getvalue(lua_State *L, int ref, int conv, int *top, int64_t *value, int *valid) {
	*top = lua_gettop(L) - 1;
	return getref_value(L, getref_gettable(L, ref), conv, value, valid);
}

LUA_API int xlua_getref_getfieldvalue(lua_State *L, int ref, const char *key, int len, int conv, int *top,
		int64_t *value, int *valid) {
	*top = lua_gettop(L);
	lua_pushlstring(L, key, (size_t)len);
	return getref_value(L, getref_gettable(L, ref), conv, value, valid);
}

/* LuaTable.Set: t[k] = v for the key and the value on the top, with *top the
 * stack top below them, where the stack is again after a success. Returns 0,
 * or the status of the failed lua_pcall with the error object on the top. */
LUA_API int xlua_getref_set(lua_State *L, int ref, int *top) {
	*top = lua_gettop(L) - 2;
	return getref_settable(L, ref);
}

/* xlua_getref_set for the value on the top and a key of len bytes at key (a
 * C# string key, as UTF-8); *top is the stack top below the value. */
LUA_API int xlua_getref_setfield(lua_State *L, int ref, const char *key, int len, int *top) {
	*top = lua_gettop(L) - 1;
	lua_pushlstring(L, key, (size_t)len);
	lua_insert(L, -2);                                /* k v */
	return getref_settable(L, ref);
}

/* LuaTable.Get, Set, GetInPath and SetInPath for the plain case, in the tables
 * themselves: the API takes some ten calls for a field, each with its own way to the
 * stack. The key is C#'s UTF-16 text. Not plain, and left to the functions above
 * (OTHER_WAY): a key that is not ASCII or longer than Lua's short strings, a value
 * that is no table, a field that only an __index function can give, and a write to an
 * absent field. An __index that is a table, as classes in Lua have it, is followed. */
#define OTHER_WAY (-2)
#define FIELD_KEY 40 /* LUAI_MAXSHORTLEN */

#if defined(USING_LUAJIT)
typedef GCtab field_table;
typedef GCstr field_name;
#define field_table_of(o) (tvistab(o) ? tabV(o) : NULL)
#define field_nil(o) tvisnil(o)
#define new_name lj_str_new
#else
typedef Table field_table;
typedef TString field_name;
#define field_table_of(o) (ttistable(o) ? object_of(Table, o) : NULL)
#define field_nil(o) ttisnil(o)
#define new_name luaS_newlstr
#if LUA_VERSION_NUM >= 504
#define found_type ttype
#else
#define found_type ttnov
#endif
#if LUA_VERSION_NUM >= 505
#define collection_due(L) (G(L)->GCdebt <= 0) /* as luaC_checkGC */
#else
#define collection_due(L) (G(L)->GCdebt > 0)
#endif
#endif

/* The table of a registry reference, or NULL. */
static field_table *referenced_table(lua_State *L, int ref) {
#if defined(USING_LUAJIT)
	cTValue *o = lj_tab_getint(tabV(registry(L)), ref);
	return o != NULL ? field_table_of(o) : NULL;
#else
	Table *registry = object_of(Table, &G(L)->l_registry);
#if LUA_VERSION_NUM >= 505
	TValue o;
	setnilvalue(&o);
	luaH_getint(registry, ref, &o);
	return field_table_of(&o);
#else
	const TValue *o = luaH_getint(registry, ref);
	return field_table_of(o);
#endif
#endif
}

/* The raw t[name], or t[number] when name is NULL. */
static void raw_field(field_table *t, field_name *name, int number, TValue *value) {
#if defined(USING_LUAJIT)
	cTValue *o = name != NULL ? lj_tab_getstr(t, name) : lj_tab_getint(t, number);
	if (o != NULL) {
		*value = *o;
	} else {
		setnilV(value);
	}
#elif LUA_VERSION_NUM >= 505
	if (tagisempty(name != NULL ? luaH_getshortstr(t, name, value) : luaH_getint(t, number, value))) {
		setnilvalue(value);
	}
#else
	const TValue *o = name != NULL ? luaH_getshortstr(t, name) : luaH_getint(t, number);
	value->value_ = o->value_;
	/* Lua 5.4 has a kind of nil for an absent key, which no script may see: it is not equal to nil */
	value->tt_ = ttisnil(o) ? LUA_TNIL : o->tt_;
#endif
}

#define INDEX_TABLES 100 /* Lua gives up after 2000; the other way raises its error */

/* t[name] or t[number] as lua_gettable gives it: 1, or 0 when that needs an __index that is no table. */
static int plain_field(lua_State *L, field_table *t, field_name *name, int number, TValue *value) {
	int i;
	for (i = 0; i < INDEX_TABLES; i++) {
		const TValue *index;
		raw_field(t, name, number, value);
		if (!field_nil(value)) {
			return 1;
		}
#if defined(USING_LUAJIT)
		{ /* lj_meta_fast, which adds two kinds of enum: an error in some builds */
			GCtab *meta = tabref(t->metatable);
			index = meta == NULL || (meta->nomm & (1u << MM_index)) != 0 ? NULL
				: lj_meta_cache(meta, MM_index, strref(G(L)->gcroot[(int)GCROOT_MMNAME + (int)MM_index]));
		}
#else
		index = fasttm(L, t->metatable, TM_INDEX);
#endif
		if (index == NULL) {
			return 1;
		}
		t = field_table_of(index);
		if (t == NULL) {
			return 0;
		}
	}
	return 0;
}

/* Puts t into the top slot of the stack. A path needs it: making its next name can start
 * an emergency collection (an allocation that the system refused), which frees a table
 * that only a weak table on the way holds. */
static void hold_table(lua_State *L, field_table *t) {
#if defined(USING_LUAJIT)
	settabV(L, L->top - 1, t);
#else
	/* sethvalue, whose cast from Table * asks for more alignment on 32-bit ARM */
#if LUA_VERSION_NUM >= 504
	TValue *slot = s2v(running_top(L) - 1);
	slot->tt_ = ctb(LUA_VTABLE);
#else
	TValue *slot = running_top(L) - 1;
	slot->tt_ = ctb(LUA_TTABLE);
#endif
	slot->value_.gc = (GCObject *)(void *)t;
	lua_assert(ttistable(slot));
#endif
}

/* The name of the len characters at key, or NULL. It is on no stack: the caller uses it
 * before anything can collect garbage. */
static field_name *field_name_of(lua_State *L, const uint16_t *key, int len) {
	char bytes[FIELD_KEY];
	unsigned int all = 0;
	int i, nul = 0;
	if (len < 0 || len > FIELD_KEY) {
		return NULL;
	}
	for (i = 0; i < len; i++) {
		all |= key[i];
		nul |= key[i] == 0;
		bytes[i] = (char)key[i];
	}
	/* The other way refuses a path with a NUL, and C# built with NATIVE_LUA_PUSHSTRING ends a key there. */
	return all < 0x80 && !nul ? new_name(L, bytes, (size_t)len) : NULL;
}

/* Goes along the names of a path up to its last one, *key and *len. Returns 1 with the
 * table that has it, also on the top of the stack, 0 when a value on the way is no table,
 * or OTHER_WAY, both with nothing pushed. */
XLUA_NOINLINE static int walk_path(lua_State *L, field_table **t, const uint16_t **key, int *len) {
	int i = 0;
	lua_pushnil(L);
	hold_table(L, *t);
	while (i < *len) {
		TValue value;
		field_name *name;
		if ((*key)[i] != '.') {
			i++;
			continue;
		}
		name = field_name_of(L, *key, i);
		if (name == NULL || !plain_field(L, *t, name, 0, &value)) {
			lua_pop(L, 1);
			return OTHER_WAY;
		}
		*t = field_table_of(&value);
		if (*t == NULL) {
			lua_pop(L, 1);
			return 0;
		}
		hold_table(L, *t);
		*key += i + 1;
		*len -= i + 1;
		i = 0;
	}
	return 1;
}

/* Reads t[key], or with path the last name of a.b.c, for the table of the reference ref.
 * Without a key (NULL) len is the key, an integer.
 * conv: 1 to 3 as read_value, the value in *value; -1 the type only; 0 pushes the value,
 * with the stack top before it in *value. Returns the value's type, or OTHER_WAY with
 * nothing pushed. */
LUA_API int xlua_ref_getfield(lua_State *L, int ref, const uint16_t *key, int len, int path, int conv, int64_t *value, int *valid) {
	field_table *t = referenced_table(L, ref);
	TValue found;
	int type;
	*value = 0;
	*valid = 1;
	memset(&found, 0, sizeof found);
	if (t == NULL) {
		return OTHER_WAY;
	}
	if (path && (type = walk_path(L, &t, &key, &len)) <= 0) {
		if (type != 0) {
			return type;
		}
#if defined(USING_LUAJIT)
		setnilV(&found);
#else
		setnilvalue(&found);
#endif
	} else {
		field_name *name = key != NULL ? field_name_of(L, key, len) : NULL;
		const int plain = (key == NULL || name != NULL) && plain_field(L, t, name, len, &found);
		if (path) {
			lua_pop(L, 1); /* walk_path's; nothing collects before found is used or pushed */
		}
		if (!plain) {
			return OTHER_WAY;
		}
	}
	/* The new name may have been the last bit that starts a step of the collector, as in
	 * lua_pushlstring; the value is on the stack by then. */
#if defined(USING_LUAJIT)
	lua_pushnil(L);
	copyTV(L, L->top - 1, &found);
	lj_gc_check(L);
#else
	if (conv != 0 && !collection_due(L)) {
		if (conv == 1 && ttisinteger(&found)) {
			*value = (int64_t)ivalue(&found);
			return LUA_TNUMBER;
		}
		if (conv == 2 && ttisnumber(&found)) {
			double d = (double)nvalue(&found);
			memcpy(value, &d, sizeof d);
			return LUA_TNUMBER;
		}
		if (conv == 3 || conv == -1) {
			*value = !l_isfalse(&found);
			return found_type(&found);
		}
	}
	running_free(L)->value_ = found.value_;
	running_free(L)->tt_ = found.tt_;
	running_top(L)++;
	luaC_checkGC(L);
#endif
	type = lua_type(L, -1);
	if (conv == 0) {
		*value = lua_gettop(L) - 1;
		return type;
	}
	if (conv > 0) {
		*valid = read_value(L, -1, conv, value);
	}
	lua_pop(L, 1);
	return type;
}

/* Writes a number or a boolean where t[key], or the last name of a path, is not nil: 1, or
 * 0 with nothing done. conv: 1 an integer, 2 a double's bits, 3 a boolean. */
LUA_API int xlua_ref_setfield(lua_State *L, int ref, const uint16_t *key, int len, int path, int conv, int64_t value) {
	field_table *t = referenced_table(L, ref);
	field_name *name = NULL;
	double number;
	TValue v, old;
	memcpy(&number, &value, sizeof number);
	memset(&v, 0, sizeof v);
	if (t == NULL || (path && walk_path(L, &t, &key, &len) != 1)) {
		return 0;
	}
	if (key != NULL) {
		name = field_name_of(L, key, len);
	}
	if (path) {
		lua_pop(L, 1); /* walk_path's; nothing below collects */
	}
	if (key != NULL && name == NULL) {
		return 0;
	}
	raw_field(t, name, len, &old);
	if (field_nil(&old)) {
		return 0;
	}
#if defined(USING_LUAJIT)
	{
		TValue *slot = (TValue *)(uintptr_t)(name != NULL ? lj_tab_getstr(t, name) : lj_tab_getint(t, len));
		if (conv == 1) {
			setint64V(&v, value); /* a lua_Integer has 32 bits on a 32-bit LuaJIT */
		} else if (conv == 2) {
			setnumV(&v, number);
			if (tvisnan(&v)) {
				setnanV(&v);
			}
		} else {
			setboolV(&v, value != 0);
		}
		copyTV(L, slot, &v);
		return 1;
	}
#else
	if (conv == 1) {
		setivalue(&v, (lua_Integer)value);
	} else if (conv == 2) {
		setfltvalue(&v, (lua_Number)number);
#if LUA_VERSION_NUM >= 504
	} else if (value != 0) {
		setbtvalue(&v);
	} else {
		setbfvalue(&v);
	}
#else
	} else {
		setbvalue(&v, value != 0);
	}
#endif
#if LUA_VERSION_NUM >= 505
	/* HOK from both, as the key has a value: they would put a new one into a table without a metatable. */
	if (name != NULL) {
		luaH_psetshortstr(t, name, &v);
	} else {
		TValue number_key;
		setivalue(&number_key, len);
		luaH_pset(t, &number_key, &v);
	}
	return 1;
#else
	{
		TValue *slot = (TValue *)(uintptr_t)(name != NULL ? luaH_getshortstr(t, name) : luaH_getint(t, len));
		slot->value_ = v.value_;
		slot->tt_ = v.tt_;
		return 1;
	}
#endif
#endif
}

static int c_lua_settable_bypath(lua_State* L) {
    size_t len = 0;
	const char * pos = NULL;
	const char * path = lua_tolstring(L, 2, &len);
	lua_pushvalue(L, 1);
	for (;;) { /* ends at the last key or raises */
		pos = strchr(path, '.');
		if (NULL == pos) { // last
			lua_pushlstring(L, path, len);
			lua_pushvalue(L, 3);
			lua_settable(L, -3);
			lua_pop(L, 1);
			return 0;
		}
		lua_pushlstring(L, path, pos - path);
		len = len - (pos - path + 1);
		path = pos + 1;
		lua_gettable(L, -2);
		if (lua_type(L, -1) != LUA_TTABLE) {
			return luaL_error(L, "can not set value to %s", lua_tostring(L, 2));
		}
		lua_remove(L, -2);
	}
}

LUA_API int xlua_psettable_bypath(lua_State* L, int idx, const char *path) {
    int top = lua_gettop(L);
    idx = lua_absindex(L, idx);
    push_helper(L, c_lua_settable_bypath);
    lua_pushvalue(L, idx);
    lua_pushstring(L, path);
    lua_pushvalue(L, top);
    lua_remove(L, top);
    return lua_pcall(L, 3, 0, 0);
}

static int c_lua_getglobal(lua_State* L) {
	lua_getglobal(L, lua_tostring(L, 1));
	return 1;
}

LUA_API int xlua_getglobal (lua_State *L, const char *name) {
	push_helper(L, c_lua_getglobal);
	lua_pushstring(L, name);
	return lua_pcall(L, 1, 1, 0);
}

static int c_lua_setglobal(lua_State* L) {
	lua_setglobal(L, lua_tostring(L, 1));
	return 0;
}

LUA_API int xlua_setglobal (lua_State *L, const char *name) {
	int top = lua_gettop(L);
	push_helper(L, c_lua_setglobal);
	lua_pushstring(L, name);
	lua_pushvalue(L, top);
	lua_remove(L, top);
	return lua_pcall(L, 2, 0, 0);
}

/* lua_next under lua_pcall, for LuaTable.ForEach and GetKeys: C# code runs
 * between two steps and may change the table so that the key is gone, and
 * lua_next then raises "invalid key to 'next'" with no handler (Lua panics)
 * or through managed frames. Takes the key from the top. Returns 1 with the
 * key and the value pushed, 0 at the end with the key popped, or -1 with the
 * error object in place of the key. */
static int c_lua_next(lua_State *L) {
	return lua_next(L, 1) ? 2 : 0;
}

LUA_API int xlua_pnext(lua_State *L, int idx) {
	int top = lua_gettop(L);
	idx = lua_absindex(L, idx);
	push_helper(L, c_lua_next);
	lua_pushvalue(L, idx);
	lua_pushvalue(L, top);
	lua_remove(L, top);
	if (lua_pcall(L, 2, LUA_MULTRET, 0) != 0) {
		return -1;
	}
	return lua_gettop(L) == top + 1 ? 1 : 0;
}

#if LUA_VERSION_NUM >= 503
static int c_lua_len(lua_State *L) {
	lua_pushinteger(L, luaL_len(L, 1));
	return 1;
}
#endif

/* The length of the value at idx as Lua's # operator gives it, for C#: Lua
 * 5.3 and later call a __len metamethod, which can raise (an error, or a
 * result that is not an integer), so that case runs under lua_pcall; a value
 * without __len takes no call. LuaJIT reads the raw length. Returns 0 with
 * *len set, or the status with the error object pushed. xlua_objlen raised
 * from C#, with no handler or through managed frames. */
LUA_API int xlua_plen(lua_State *L, int idx, uint32_t *len) {
#if LUA_VERSION_NUM >= 503
	int status;
	if (luaL_getmetafield(L, idx, "__len") == LUA_TNIL) {
		*len = (uint32_t)lua_rawlen(L, idx);
		return 0;
	}
	lua_pop(L, 1);
	idx = lua_absindex(L, idx);
	push_helper(L, c_lua_len);
	lua_pushvalue(L, idx);
	status = lua_pcall(L, 1, 1, 0);
	if (status == 0) {
		/* a length that 32 bits cut could pass for a valid one */
		lua_Integer n = lua_tointeger(L, -1);
		*len = n < INT32_MIN || n > UINT32_MAX ? UINT32_MAX : (uint32_t)n;
		lua_pop(L, 1);
	}
	return status;
#else
	*len = (uint32_t)lua_objlen(L, idx);
	return 0;
#endif
}

/* 1 while a function runs on L (Lua code, a C# callback, coroutine.resume
 * on the way to a coroutine), 0 when no call is active. LuaEnv.Dispose
 * refuses in the first case: lua_close would free the frames and the stack
 * that the call returns to. */
LUA_API int xlua_running(lua_State *L) {
	lua_Debug ar;
#if defined(USING_LUAJIT)
	/* A __gc runs on LuaJIT's own thread, which no frame of L shows. */
	if (G(L)->hookmask & HOOK_GC) {
		return 1;
	}
#endif
	return lua_getstack(L, 0, &ar);
}

LUA_API int xlua_tryget_cachedud(lua_State *L, int key, int cache_ref) {
	lua_rawgeti(L, LUA_REGISTRYINDEX, cache_ref);
	lua_rawgeti(L, -1, key);
	if (!lua_isnil(L, -1))
	{
		lua_remove(L, -2);
		return 1;
	}
	lua_pop(L, 2);
	return 0;
}

/* The C# bridge checks (XLUA_BRIDGE_CHECKS: the Editor, Development Builds,
 * XLUA_GENERAL) call this instead of xlua_tryget_cachedud. The userdata
 * cache is a plain table in the registry,
 * so a script with debug.getregistry can store any value under an object
 * index, and every later push of that C# object then returns that value.
 * This accepts only a C# object userdata (bridge tag, at least an int of
 * payload) that holds the index it is stored under; anything else is a miss,
 * and the caller pushes a new userdata, which replaces the entry. A cache
 * that is no longer a table (debug.getregistry()[ref] = 1, which made
 * lua_rawgeti read a number as a table) is a miss too; the C# bridge then
 * pushes with xlua_pushcsobj_checked, which stores nothing there (owner
 * decision Q37, docs/research/crash-inventory.md item 22). */
LUA_API int xlua_tryget_cachedud_checked(lua_State *L, int key, int cache_ref) {
	lua_rawgeti(L, LUA_REGISTRYINDEX, cache_ref);
	if (lua_type(L, -1) != LUA_TTABLE) {
		lua_pop(L, 1);
		return 0;
	}
	lua_rawgeti(L, -1, key);
	if (is_cs_data(L, -1) && userdata_size(L, -1) >= sizeof(int) && *(int *)lua_touserdata(L, -1) == key)
	{
		lua_remove(L, -2);
		return 1;
	}
	lua_pop(L, 2);
	return 0;
}

static void cacheud(lua_State *L, int key, int cache_ref) {
	lua_rawgeti(L, LUA_REGISTRYINDEX, cache_ref);
	lua_pushvalue(L, -2);
	lua_rawseti(L, -2, key);
	lua_pop(L, 1);
}


/* What a new handle of a C# object counts for in the pace of the collector beside its own
 * 40 bytes. By bytes alone PUC Lua falls behind when handles are most of a script's garbage:
 * - The memory of an object with __gc goes one cycle after its finalizer ran. Until then Lua
 *   takes it for live, and waits the longer for the next cycle the more objects just died.
 * - Lua 5.5 does about one finalizer for each new handle, so it cannot catch up.
 * After 2.4 million dropped objects a script held a million of them, C# objects included.
 * 256 is enough for objects alone. A delegate that C# made from a new Lua function also keeps
 * that function until both collectors have run, which takes 512. A smaller weight lets dead
 * objects pile up, a larger one costs collections (docs/research/2026-12-25-dropped-objects.md).
 * The number of bytes that Lua reports stays the same. LuaJIT is unchanged. */
#define HANDLE_WEIGHT 512

static void weigh_handle(lua_State *L) {
#if defined(USING_LUAJIT)
	(void)L;
#elif LUA_VERSION_NUM >= 505
	luaE_setdebt(G(L), G(L)->GCdebt - HANDLE_WEIGHT); /* what may still be allocated */
#else
	luaE_setdebt(G(L), G(L)->GCdebt + HANDLE_WEIGHT);
#endif
}

LUA_API void xlua_pushcsobj(lua_State *L, int key, int meta_ref, int need_cache, int cache_ref) {
	int* pointer = (int*)new_userdata(L, sizeof(int));
	*pointer = key;
	weigh_handle(L);
	
	if (need_cache) cacheud(L, key, cache_ref);

    lua_rawgeti(L, LUA_REGISTRYINDEX, meta_ref);

	lua_setmetatable(L, -2);
}

/* The registry checks of debug builds (owner decision Q37, 2026-10-28;
 * docs/research/crash-inventory.md item 22). The metatable of every C#
 * object and struct, and the userdata cache, are registry references, and a
 * script with debug.getregistry can store any value there. The push
 * functions above give lua_setmetatable whatever they find, and a number or
 * a string read as a table crashed (LuaJIT, and Lua without its API checks);
 * cacheud stored into it with lua_rawseti. With the C# bridge checks
 * (XLUA_BRIDGE_CHECKS: the Editor, Development Builds, XLUA_GENERAL) the
 * bridge imports the functions below under the same names (DllImport
 * EntryPoint): a value that is not a table leaves the userdata without a
 * metatable, so a script that uses it gets a Lua error, and nothing is
 * cached. Release players keep the functions above, unchanged. */
static void set_registry_metatable(lua_State *L, int meta_ref) {
	lua_rawgeti(L, LUA_REGISTRYINDEX, meta_ref);
	if (lua_type(L, -1) == LUA_TTABLE) {
		lua_setmetatable(L, -2);
	} else {
		lua_pop(L, 1);
	}
}

LUA_API void xlua_pushcsobj_checked(lua_State *L, int key, int meta_ref, int need_cache, int cache_ref) {
	int* pointer = (int*)new_userdata(L, sizeof(int));
	*pointer = key;
	weigh_handle(L);
	if (need_cache) {
		lua_rawgeti(L, LUA_REGISTRYINDEX, cache_ref);
		if (lua_type(L, -1) == LUA_TTABLE) {
			lua_pushvalue(L, -2);
			lua_rawseti(L, -2, key);
		}
		lua_pop(L, 1);
	}
	set_registry_metatable(L, meta_ref);
}

void print_top(lua_State *L) {
	lua_getglobal(L, "print");
	lua_pushvalue(L, -2);
	lua_call(L, 1, 0);
}

void print_str(lua_State *L, char *str) {
	lua_getglobal(L, "print");
	lua_pushstring(L, str);
	lua_call(L, 1, 0);
}

void print_value(lua_State *L,  char *str, int idx) {
	idx = lua_absindex(L, idx);
	lua_getglobal(L, "print");
	lua_pushstring(L, str);
	lua_pushvalue(L, idx);
	lua_call(L, 2, 0);
}

/* The BaseType walk of the indexer closures below: from the type in the
 * upvalue at base up its BaseType chain to the first type with an entry in
 * the index function table at funcs, which is stored in the upvalue at found
 * (left nil when no type has one); base is cleared, so the walk runs once
 * per closure. Real System.Type chains end after a few types, but the debug
 * library can put a table whose BaseType leads back to itself into the
 * closure (debug.setupvalue), and that walk looped here in C, where the
 * instruction count hook cannot stop it (docs/research/bridge-audit.md,
 * "BaseType cycle"). The walk now stops with an error after
 * XLUA_MAX_BASE_TYPES types and leaves the closure as it was. */
#define XLUA_MAX_BASE_TYPES 1000

static void find_base_func(lua_State *L, int base, int funcs, int found) {
	int depth = 0;
	lua_pushvalue(L, base);
	while (!lua_isnil(L, -1)) {
		if (++depth > XLUA_MAX_BASE_TYPES) {
			luaL_error(L, "the BaseType chain is longer than %d types (a cycle?)", XLUA_MAX_BASE_TYPES);
		}
		lua_pushvalue(L, -1);
		lua_gettable(L, funcs);
		if (!lua_isnil(L, -1)) {
			lua_replace(L, found);
			break;
		}
		lua_pop(L, 1);
		lua_getfield(L, -1, "BaseType");
		lua_remove(L, -2);
	}
	lua_pop(L, 1);
	lua_pushnil(L);
	lua_replace(L, base);
}

#if !defined(USING_LUAJIT)
/* Looks for a name, a short string, in a table of members, without the API, which takes
 * six calls, about 150 instructions, for it. Returns 1 with the value in the free slot
 * above the stack, 0 when it is not there or the table is nil, and -1 when only the API can
 * tell: another value, or a table with a metatable (unless raw). Lua gives a C function
 * LUA_MINSTACK free slots, so there is room for the one. */
static inline int read_member(lua_State *L, const TValue *members, const TValue *name, int raw) {
	if (!ttistable(members)) {
		return ttisnil(members) ? 0 : -1;
	}
#if LUA_VERSION_NUM >= 505
	if (!tagisempty(luaH_getshortstr(object_of(Table, members), object_of(TString, name), running_free(L)))) {
		return 1;
	}
#else
	{
		const TValue *value = luaH_getshortstr(object_of(Table, members), object_of(TString, name));
		if (!ttisnil(value)) {
			TValue *slot = running_free(L);
			slot->value_ = value->value_;
			slot->tt_ = value->tt_;
			return 1;
		}
	}
#endif
	return raw || object_of(Table, members)->metatable == NULL ? 0 : -1;
}
#endif

/* A member lookup's first question: pushes what the table in upvalue n holds for
 * the name (argument 2), as lua_gettable gives it, and returns 1; or returns 0
 * for nil, or when there is no table. */
static int push_member(lua_State *L, int n) {
#if !defined(USING_LUAJIT)
	const TValue *name = running_value(L, 2);
	if (name != NULL && ttisshrstring(name)) {
		int found = read_member(L, &running_closure(L)->upvalue[n - 1], name, 0);
		if (found >= 0) {
			running_top(L) += found;
			return found;
		}
	}
#endif
	if (lua_isnil(L, lua_upvalueindex(n))) {
		return 0;
	}
	lua_pushvalue(L, 2);
	lua_gettable(L, lua_upvalueindex(n));
	if (lua_isnil(L, -1)) {
		lua_pop(L, 1);
		return 0;
	}
	return 1;
}

/* The upvalues of an indexer closure, counted from 1: first the tables of members, one of
 * which may hold the values themselves (0: none) and the others functions; then up to
 * 'base' what makes the class special while it is not nil, a C# indexer and a base type
 * that find_base_func has yet to look up; and in 'next' the indexer of the base class. */
typedef struct {
	lua_CFunction indexer;
	int tables, values, base, next;
} indexer_layout;

/* The last question of an indexer: which base class has the member? Pushes it and returns the
 * number of its table, or pushes the indexer to call with the same arguments and returns 0.
 * Without this each class calls the indexer of its base as a Lua function, 570 instructions
 * for each, and most members that a script uses of a component are inherited
 * (docs/research/2026-12-25-inherited-members.md). It only passes classes that surely have
 * nothing for the name. Any other class gets the call, and so does the last one, whose
 * indexer knows what to do for an unknown name. Nothing is kept from one lookup to the next.
 * debug.setupvalue can make a cycle, so the walk has an end. LuaJIT always calls. */
static int push_inherited(lua_State *L, const indexer_layout *k) {
#if defined(USING_LUAJIT)
	lua_pushvalue(L, lua_upvalueindex(k->next));
	return 0;
#else
	const TValue *next = &running_closure(L)->upvalue[k->next - 1];
	const TValue *name = running_slot(L, 2);
	int depth;
	for (depth = 0; ttisshrstring(name) && depth < XLUA_MAX_BASE_TYPES; depth++) {
		const TValue *upvalue;
		int i, found = 0;
		if (!ttisCclosure(next) || object_of(CClosure, next)->f != k->indexer) {
			break;
		}
		upvalue = object_of(CClosure, next)->upvalue;
		for (i = 0; i < k->tables && found == 0; i++) {
			found = read_member(L, &upvalue[i], name, i == 1 && k->values == 2);
		}
		if (found > 0 && (i == k->values || ttisfunction(running_free(L)))) {
			running_top(L)++;
			return i;
		}
		for (; i < k->base && found == 0; i++) {
			found = !ttisnil(&upvalue[i]);
		}
		if (found != 0 || ttisnil(&upvalue[k->next - 1])) {
			break;
		}
		next = &upvalue[k->next - 1];
	}
	running_free(L)->value_ = next->value_;
	running_free(L)->tt_ = next->tt_;
	running_top(L)++;
	return 0;
#endif
}

/* A field of a packed struct ([GCOptimize]) that obj_indexer and obj_newindexer
 * read and write themselves. xlua_struct_fields puts such a descriptor into the
 * getter and setter tables of the type in place of the C# function, which stays
 * in the same table under the descriptor's address: it does everything that is not
 * the plain case, so values and errors are those of C#. */
#define STRUCT_FIELD_TAG 0x584c5346
enum { FIELD_I1, FIELD_U1, FIELD_I2, FIELD_U2, FIELD_I4, FIELD_U4, FIELD_I8, FIELD_U8, FIELD_F4, FIELD_F8, FIELD_B1, FIELD_KINDS };
static const char *const field_kinds = "i1u1i2u2i4u4i8u8f4f8b1";
static const unsigned char field_widths[FIELD_KINDS] = { 1, 1, 2, 2, 4, 4, 8, 8, 4, 8, 1 };

typedef struct {
	int tag;
	int kind;
	int readonly; /* a property: C# sets it */
	size_t offset;
	const void *meta; /* the metatable of the type, which the registry keeps */
} struct_field;

/* The descriptor on top of the stack, or NULL for a function. */
static struct_field *top_struct_field(lua_State *L) {
	struct_field *field = (struct_field *)lua_touserdata(L, -1);
	return field != NULL && userdata_size(L, -1) >= sizeof(struct_field) && field->tag == STRUCT_FIELD_TAG ? field : NULL;
}

/* Pushes the C# function that the descriptor stands for, or nil, which the caller
 * then fails to call: debug.setupvalue can put any value in the place of the members,
 * and one with an __index can give a descriptor without being a table. */
static void struct_field_function(lua_State *L, struct_field *field, int members) {
	if (!lua_istable(L, members)) {
		lua_pushnil(L);
		return;
	}
	lua_pushlightuserdata(L, field);
	lua_rawget(L, members);
}

/* Where argument 1 keeps the field, or NULL when it is no struct of the type. */
static char *struct_field_data(lua_State *L, const struct_field *field) {
	const size_t header = sizeof(int) + sizeof(unsigned int); /* CSharpStruct */
	char *block;
	size_t size;
#if defined(USING_LUAJIT)
	block = (char *)lua_touserdata(L, 1);
	if (block == NULL || !lua_getmetatable(L, 1) || lua_topointer(L, -1) != field->meta) {
		return NULL;
	}
	size = userdata_size(L, 1); /* 0 for a light userdata */
#else
	const TValue *obj = running_slot(L, 1); /* at least the descriptor */
	if (!ttisfulluserdata(obj) || (const void *)object_of(Udata, obj)->metatable != field->meta) {
		return NULL;
	}
	block = (char *)getudatamem(object_of(Udata, obj));
	size = object_of(Udata, obj)->len;
#endif
	if (size < header + field->offset + field_widths[field->kind] || *(int *)(void *)block != -1
			|| ((unsigned int *)(void *)block)[1] < field->offset + field_widths[field->kind]) {
		return NULL;
	}
	return block + header + field->offset;
}

/* Pushes the field as the C# getter does (Wrappers.cs FixPush). */
static void push_struct_field(lua_State *L, int kind, const char *data) {
#define FIELD_VALUE(type, push, to) { type v; memcpy(&v, data, sizeof(v)); push(L, (to)v); return; }
	switch (kind) {
		case FIELD_F4: FIELD_VALUE(float, lua_pushnumber, lua_Number)
		case FIELD_F8: FIELD_VALUE(double, lua_pushnumber, lua_Number)
		case FIELD_I4: FIELD_VALUE(int32_t, lua_pushinteger, lua_Integer)
		case FIELD_I1: FIELD_VALUE(int8_t, lua_pushinteger, lua_Integer)
		case FIELD_U1: FIELD_VALUE(uint8_t, lua_pushinteger, lua_Integer)
		case FIELD_I2: FIELD_VALUE(int16_t, lua_pushinteger, lua_Integer)
		case FIELD_U2: FIELD_VALUE(uint16_t, lua_pushinteger, lua_Integer)
		case FIELD_U4: FIELD_VALUE(uint32_t, xlua_pushuint, uint32_t)
		case FIELD_B1: lua_pushboolean(L, *data != 0); return;
#if LUA_VERSION_NUM >= 503
		default: FIELD_VALUE(int64_t, lua_pushinteger, lua_Integer) /* FIELD_I8, FIELD_U8 */
#else
		default: { int64_t v; memcpy(&v, data, sizeof(v)); lua_pushnumber(L, (lua_Number)v); } /* the probe's only */
#endif
	}
#undef FIELD_VALUE
}

/* Writes argument 3 when it is a value that the field holds without a
 * conversion, else returns 0: C# converts it or raises. */
static int set_struct_field(lua_State *L, int kind, char *data) {
	if (kind == FIELD_B1) {
		if (lua_type(L, 3) != LUA_TBOOLEAN) {
			return 0;
		}
		*data = (char)lua_toboolean(L, 3);
		return 1;
	}
	if (lua_type(L, 3) != LUA_TNUMBER) {
		return 0;
	}
	if (kind == FIELD_F4) {
		float v = (float)lua_tonumber(L, 3);
		memcpy(data, &v, sizeof(v));
		return 1;
	}
	if (kind == FIELD_F8) {
		double v = lua_tonumber(L, 3);
		memcpy(data, &v, sizeof(v));
		return 1;
	}
	{
		int64_t v;
#if LUA_VERSION_NUM >= 503
		if (!lua_isinteger(L, 3)) {
			return 0;
		}
		v = lua_tointeger(L, 3);
#else
		lua_Number d = lua_tonumber(L, 3);
		if (!(d >= -2147483648.0 && d <= 4294967295.0) || d != (lua_Number)(int64_t)d) {
			return 0;
		}
		v = (int64_t)d;
#endif
#define FIELD_STORE(type, low, high) { type t = (type)v; if (v < (low) || v > (high)) return 0; memcpy(data, &t, sizeof(t)); return 1; }
		switch (kind) {
			case FIELD_I4: FIELD_STORE(int32_t, INT32_MIN, INT32_MAX)
			case FIELD_I1: FIELD_STORE(int8_t, INT8_MIN, INT8_MAX)
			case FIELD_U1: FIELD_STORE(uint8_t, 0, UINT8_MAX)
			case FIELD_I2: FIELD_STORE(int16_t, INT16_MIN, INT16_MAX)
			case FIELD_U2: FIELD_STORE(uint16_t, 0, UINT16_MAX)
			case FIELD_U4: FIELD_STORE(uint32_t, 0, (int64_t)UINT32_MAX)
#if LUA_VERSION_NUM >= 503
			case FIELD_I8: memcpy(data, &v, sizeof(v)); return 1;
#endif
			default: return 0;
		}
#undef FIELD_STORE
	}
}

/* The struct C# fills with one value for each field, to see where it packs them. */
LUA_API void *xlua_struct_probe(lua_State *L, unsigned int size) {
	unsigned int *block = (unsigned int *)lua_newuserdata(L, size + sizeof(int) + sizeof(unsigned int));
	memset(block, 0, size + sizeof(int) + sizeof(unsigned int));
	*(int *)(void *)block = -1;
	block[1] = size;
	return block;
}

static int next_struct_field(const char **at, struct_field *field, const char **name, size_t *length) {
	const char *s = *at, *end;
	const char *kind;
	size_t offset = 0;
	if (*s == '\0') {
		return 0;
	}
	for (kind = field_kinds; kind[0] != s[0] || kind[1] != s[1]; kind += 2) {
		if (kind[2] == '\0') {
			return 0;
		}
	}
	for (s += 2; *s >= '0' && *s <= '9'; s++) {
		offset = offset * 10 + (size_t)(*s - '0');
	}
	end = strchr(s, ';');
	if ((*s != ' ' && *s != '-') || end == NULL) {
		return 0;
	}
	field->readonly = *s == '-';
	field->kind = (int)(kind - field_kinds) / 2;
	field->offset = offset;
	*name = s + 1;
	*length = (size_t)(end - s - 1);
	*at = end + 1;
	return 1;
}

/* fields is "f40 X;f44-Y;": kind, offset, '-' for one that is only read here,
 * and name. The stack holds what BeginObjectRegister pushed (metatable, methods,
 * getters, setters) and the probe, which is popped; C# has set the first field to
 * 2, the second to 3 and so on, a bool to true. Returns 1 when each value is
 * where fields says. Otherwise nothing changes and it returns 0: the type keeps
 * its C# functions. */
LUA_API int xlua_struct_fields(lua_State *L, const char *fields) {
	const int setters = lua_gettop(L) - 1, getters = setters - 1, meta = setters - 3;
	const size_t header = sizeof(int) + sizeof(unsigned int);
	const char *block = (const char *)lua_touserdata(L, -1);
	const char *at = fields, *name;
	size_t length, size = userdata_size(L, -1) - header;
	struct_field field;
	int expected = 1;
	while (next_struct_field(&at, &field, &name, &length)) {
		lua_Number value;
		expected++;
		if (field.offset > size || field_widths[field.kind] > size - field.offset) {
			break;
		}
		push_struct_field(L, field.kind, block + header + field.offset);
		value = field.kind == FIELD_B1 ? (lua_Number)(block[header + field.offset] == 1 ? expected : 0) : lua_tonumber(L, -1);
		lua_pop(L, 1);
		if (value != (lua_Number)expected) {
			break;
		}
		if (*at == '\0') {
			expected = -1; /* all of them */
			break;
		}
	}
	lua_pop(L, 1);
	if (expected != -1) {
		return 0;
	}
	field.tag = STRUCT_FIELD_TAG;
	field.meta = lua_topointer(L, meta);
	for (at = fields; next_struct_field(&at, &field, &name, &length);) {
		int tables[2], i;
		struct_field *kept;
#if LUA_VERSION_NUM < 503
		if (field.kind == FIELD_I8 || field.kind == FIELD_U8) {
			continue; /* userdata in Lua, which C# makes */
		}
#endif
		kept = (struct_field *)lua_newuserdata(L, sizeof(struct_field));
		*kept = field;
		tables[0] = getters;
		tables[1] = setters;
		for (i = 0; i < (field.readonly ? 1 : 2); i++) {
			lua_pushlstring(L, name, length);
			lua_rawget(L, tables[i]);
			if (lua_iscfunction(L, -1)) {
				lua_pushlightuserdata(L, kept);
				lua_insert(L, -2);
				lua_rawset(L, tables[i]);
				lua_pushlstring(L, name, length);
				lua_pushvalue(L, -2);
				lua_rawset(L, tables[i]);
			} else {
				lua_pop(L, 1);
			}
		}
		lua_pop(L, 1);
	}
	return 1;
}

//upvalue --- [1]: methods, [2]:getters, [3]:csindexer, [4]:base, [5]:indexfuncs, [6]:arrayindexer, [7]:baseindex
//param   --- [1]: obj, [2]: key
/* StaticLuaCallbacks.LuaGC writes XLUA_COLLECTED over the pool index of an
 * object's userdata when Lua collects it. Only a __gc handler of a script,
 * run later in the same cycle, can still reach and keep such a userdata. Its
 * slot belongs to another object by then, so every member access is an error
 * instead of a read or write of that other object. */
#define XLUA_COLLECTED (-2)

static void check_collected(lua_State *L) {
#if defined(USING_LUAJIT)
	int *udata = (int *)lua_touserdata(L, 1);
	if (udata != NULL && userdata_size(L, 1) >= sizeof(int) && *udata == XLUA_COLLECTED) {
#else
	const TValue *obj = running_value(L, 1);
	if (obj != NULL && ttisfulluserdata(obj) && object_of(Udata, obj)->len >= sizeof(int)
			&& *(int *)(void *)getudatamem(object_of(Udata, obj)) == XLUA_COLLECTED) {
#endif
		luaL_error(L, "attempt to use a C# object after Lua collected it (a __gc handler kept its userdata)");
	}
}

LUA_API int obj_indexer(lua_State *L) {	
	if (push_member(L, 1)) {//has method
		check_collected(L);
		return 1;
	}
	
	if (push_member(L, 2)) {//has getter
		struct_field *field = top_struct_field(L);
		if (field != NULL) {
			const char *data = struct_field_data(L, field);
			if (data != NULL) {
				push_struct_field(L, field->kind, data);
				return 1;
			}
			struct_field_function(L, field, lua_upvalueindex(2));
		}
		check_collected(L);
		lua_pushvalue(L, 1);
		lua_call(L, 1, 1);
		return 1;
	}
	check_collected(L);
	
	if (!lua_isnil(L, lua_upvalueindex(6)) && lua_type(L, 2) == LUA_TNUMBER) {
		lua_pushvalue(L, lua_upvalueindex(6));
		lua_pushvalue(L, 1);
		lua_pushvalue(L, 2);
		lua_call(L, 2, 1);
		return 1;
	}
	
	if (!lua_isnil(L, lua_upvalueindex(3))) {
		lua_pushvalue(L, lua_upvalueindex(3));
		lua_pushvalue(L, 1);
		lua_pushvalue(L, 2);
		lua_call(L, 2, 2);
		if (lua_toboolean(L, -2)) {
			return 1;
		}
		lua_pop(L, 2);
	}
	
	if (!lua_isnil(L, lua_upvalueindex(4))) {
		find_base_func(L, lua_upvalueindex(4), lua_upvalueindex(5), lua_upvalueindex(7));
	}
	
	if (!lua_isnil(L, lua_upvalueindex(7))) {
		static const indexer_layout layout = { obj_indexer, 2, 1, 4, 7 };
		int table;
		lua_settop(L, 2);
		table = push_inherited(L, &layout);
		if (table == 1) {//a method
			return 1;
		}
		lua_pushvalue(L, 1);
		if (table == 0) {
			lua_pushvalue(L, 2);
		}
		lua_call(L, table == 0 ? 2 : 1, 1);
		return 1;
	} else {
		return 0;
	}
}

LUA_API int gen_obj_indexer(lua_State *L) {
	lua_pushnil(L);
	lua_pushcclosure(L, obj_indexer, 7);
	return 0;
}

// The error of obj_newindexer. The one that raises is that of the last base type,
// called from C, so luaL_error would find no line: take that of the first Lua function.
static int no_such_field(lua_State *L) {
	const char *type = NULL;
	lua_Debug ar;
	int level;
	lua_pushliteral(L, "");
	for (level = 1; *lua_tostring(L, -1) == '\0' && lua_getstack(L, level, &ar); level++) {
		lua_pop(L, 1);
		luaL_where(L, level);
	}
	if (luaL_getmetafield(L, 1, "__name")) type = lua_tostring(L, -1); // the class; LuaJIT has none
	if (type != NULL) {
		lua_pushfstring(L, "%scannot set %s, no such field: %s has no public field or settable property of this name (upper and lower case count)",
			lua_tostring(L, -2), lua_tostring(L, 2), type);
	} else {
		lua_pushfstring(L, "%scannot set %s, no such field", lua_tostring(L, -1), lua_tostring(L, 2));
	}
	return lua_error(L);
}

//upvalue --- [1]:setters, [2]:csnewindexer, [3]:base, [4]:newindexfuncs, [5]:arrayindexer, [6]:basenewindex
//param   --- [1]: obj, [2]: key, [3]: value
LUA_API int obj_newindexer(lua_State *L) {
	if (push_member(L, 1)) {//has setter
		struct_field *field = top_struct_field(L);
		if (field != NULL) {
			char *data = struct_field_data(L, field);
			if (data != NULL && set_struct_field(L, field->kind, data)) {
				return 0;
			}
			struct_field_function(L, field, lua_upvalueindex(1));
		}
		check_collected(L);
		lua_pushvalue(L, 1);
		lua_pushvalue(L, 3);
		lua_call(L, 2, 0);
		return 0;
	}
	check_collected(L);
	if (!lua_isnil(L, lua_upvalueindex(2))) {
		lua_pushvalue(L, lua_upvalueindex(2));
		lua_pushvalue(L, 1);
		lua_pushvalue(L, 2);
		lua_pushvalue(L, 3);
		lua_call(L, 3, 1);
		if (lua_toboolean(L, -1)) {
			return 0;
		}
	}
	
	if (!lua_isnil(L, lua_upvalueindex(5)) && lua_type(L, 2) == LUA_TNUMBER) {
		lua_pushvalue(L, lua_upvalueindex(5));
		lua_pushvalue(L, 1);
		lua_pushvalue(L, 2);
		lua_pushvalue(L, 3);
		lua_call(L, 3, 0);
		return 0;
	}
	
	if (!lua_isnil(L, lua_upvalueindex(3))) {
		find_base_func(L, lua_upvalueindex(3), lua_upvalueindex(4), lua_upvalueindex(6));
	}
	
	if (!lua_isnil(L, lua_upvalueindex(6))) {
		static const indexer_layout layout = { obj_newindexer, 1, 0, 3, 6 };
		int table;
		lua_settop(L, 3);
		table = push_inherited(L, &layout);
		lua_pushvalue(L, 1);
		if (table == 0) {
			lua_pushvalue(L, 2);
		}
		lua_pushvalue(L, 3);
		lua_call(L, table == 0 ? 3 : 2, 0);
		return 0;
	} else {
		return no_such_field(L);
	}
}

LUA_API int gen_obj_newindexer(lua_State *L) {
	lua_pushnil(L);
	lua_pushcclosure(L, obj_newindexer, 6);
	return 0;
}

//upvalue --- [1]:getters, [2]:feilds, [3]:base, [4]:indexfuncs, [5]:baseindex
//param   --- [1]: obj, [2]: key
LUA_API int cls_indexer(lua_State *L) {	
	if (push_member(L, 1)) {//has getter
		lua_call(L, 0, 1);
		return 1;
	}
	
	if (lua_istable(L, lua_upvalueindex(2))) {  /* debug.setupvalue can put any value there */
		lua_pushvalue(L, 2);
		lua_rawget(L, lua_upvalueindex(2));
		if (!lua_isnil(L, -1)) {//has feild
			return 1;
		}
		lua_pop(L, 1);
	}
	
	if (!lua_isnil(L, lua_upvalueindex(3))) {
		find_base_func(L, lua_upvalueindex(3), lua_upvalueindex(4), lua_upvalueindex(5));
	}
	
	if (!lua_isnil(L, lua_upvalueindex(5))) {
		static const indexer_layout layout = { cls_indexer, 2, 2, 3, 5 };
		int table;
		lua_settop(L, 2);
		table = push_inherited(L, &layout);
		if (table == 2) {//a field or a method
			return 1;
		}
		if (table == 0) {
			lua_pushvalue(L, 1);
			lua_pushvalue(L, 2);
		}
		lua_call(L, table == 0 ? 2 : 0, 1);
		return 1;
	} else {
		lua_pushnil(L);
		return 1;
	}
}

LUA_API int gen_cls_indexer(lua_State *L) {
	lua_pushnil(L);
	lua_pushcclosure(L, cls_indexer, 5);
	return 0;
}

//upvalue --- [1]:setters, [2]:base, [3]:indexfuncs, [4]:baseindex
//param   --- [1]: obj, [2]: key, [3]: value
LUA_API int cls_newindexer(lua_State *L) {	
	if (push_member(L, 1)) {//has setter
		lua_pushvalue(L, 3);
		lua_call(L, 1, 0);
		return 0;
	}
	
	if (!lua_isnil(L, lua_upvalueindex(2))) {
		find_base_func(L, lua_upvalueindex(2), lua_upvalueindex(3), lua_upvalueindex(4));
	}
	
	if (!lua_isnil(L, lua_upvalueindex(4))) {
		static const indexer_layout layout = { cls_newindexer, 1, 0, 2, 4 };
		int table;
		lua_settop(L, 3);
		table = push_inherited(L, &layout);
		if (table == 0) {
			lua_pushvalue(L, 1);
			lua_pushvalue(L, 2);
		}
		lua_pushvalue(L, 3);
		lua_call(L, table == 0 ? 3 : 1, 0);
		return 0;
	} else {
		return luaL_error(L, "no static field %s", lua_tostring(L, 2));
	}
}

LUA_API int gen_cls_newindexer(lua_State *L) {
	lua_pushnil(L);
	lua_pushcclosure(L, cls_newindexer, 4);
	return 0;
}

LUA_API int load_error_func(lua_State *L, int ref) {
	lua_rawgeti(L, LUA_REGISTRYINDEX, ref);
	return lua_gettop(L);
}

LUA_API int pcall_prepare(lua_State *L, int error_func_ref, int func_ref) {
	lua_rawgeti(L, LUA_REGISTRYINDEX, error_func_ref);
	lua_rawgeti(L, LUA_REGISTRYINDEX, func_ref);
	return lua_gettop(L) - 1;
}

/* pcall_prepare for a method of an interface bridge, in one P/Invoke instead of
 * seven: in place of the method's name on the top it pushes the error function,
 * the field of that name of the table ref, as lua_gettable gives it, and the
 * table as self. *type is the field's type, or -1 with the error object in place
 * of the field; without a function there is no self. Returns the error function's
 * index. */
LUA_API int xlua_method_prepare(lua_State *L, int error_func_ref, int ref, int *type) {
	lua_rawgeti(L, LUA_REGISTRYINDEX, error_func_ref);
	lua_insert(L, -2);
	*type = getref_gettable(L, ref);
	if (*type == LUA_TFUNCTION) {
		lua_rawgeti(L, LUA_REGISTRYINDEX, ref);
		return lua_gettop(L) - 2;
	}
	return lua_gettop(L) - 1;
}

/* Ends a call from C# that pcall_prepare began, in one P/Invoke instead of
 * three: lua_pcall, the result read as conv says (read_value, or 0 for no
 * result), and the stack as it was before pcall_prepare. Returns 0, or
 * lua_pcall's status with the error object above the error function. */
LUA_API int xlua_pcall_value(lua_State *L, int nargs, int err_func, int conv, int64_t *value, int *valid) {
	int status = lua_pcall(L, nargs, conv != 0, err_func);
	*value = 0;
	*valid = 1;
	if (status == 0) {
		if (conv != 0) {
			*valid = read_value(L, -1, conv, value);
		}
		lua_settop(L, err_func - 1);
	}
	return status;
}

/* The whole call for a function whose arguments (three at most) and result are
 * numbers or booleans. convs holds 4 bits for the result, as conv above, then 4
 * for each argument, 0 after the last: 1 an integer of at most 32 bits, 2 the
 * bits of a double, 3 a boolean. Returns as xlua_pcall_value does. */
LUA_API int xlua_call_values(lua_State *L, int error_func_ref, int func_ref, int convs,
		int64_t a, int64_t b, int64_t c, int64_t *value, int *valid) {
	int64_t args[3];
	int err_func = pcall_prepare(L, error_func_ref, func_ref);
	int n, kind;
	args[0] = a;
	args[1] = b;
	args[2] = c;
	for (n = 0; n < 3 && (kind = (convs >> (4 * n + 4)) & 15) != 0; n++) {
		if (kind == 1) {
			lua_pushinteger(L, (lua_Integer)args[n]);
		} else if (kind == 2) {
			double d;
			memcpy(&d, &args[n], sizeof d);
			lua_pushnumber(L, d);
		} else {
			lua_pushboolean(L, args[n] != 0);
		}
	}
	return xlua_pcall_value(L, n, err_func, convs & 15, value, valid);
}

/* The xlua.sethook profiler's hook: calls the profiler function with the
 * event and the function, and for the return of a C# function also "[C#]".
 * PUC Lua reports the return of the C# function trampolines (xlua_core.c)
 * here, as of any C function; LuaJIT reports no return of a C function, so
 * there the trampolines report it through xlua_profiler_return. Each C# call
 * so gives one call and one return event on every runtime; PUC Lua used to
 * get both returns, and perf.profiler counted every C# call twice. */
static void hook(lua_State *L, lua_Debug *ar)
{
	int event;
	int nargs = 2;

	lua_pushlightuserdata(L, &hook_index);
	lua_rawget(L, LUA_REGISTRYINDEX);
	if (lua_type(L, -1) != LUA_TFUNCTION) {
		/* xlua.sethook() ended the profiler on its own thread only: a coroutine
		 * made while it ran still has the hook, and calling nil here failed it. */
		lua_pop(L, 1);
		lua_sethook(L, NULL, 0, 0);
		return;
	}

	event = ar->event;
	lua_pushstring(L, hooknames[event]);

	lua_getinfo(L, "nS", ar);
	if (*(ar->what) == 'C') {
		lua_pushfstring(L, "[?%s]", ar->name);
#if !defined(USING_LUAJIT)
		if (event == LUA_HOOKRET) {
			int csharp;
			lua_getinfo(L, "f", ar);
			csharp = xlua_is_csharp_trampoline(lua_tocfunction(L, -1));
			lua_pop(L, 1);
			if (csharp) {
				lua_pushliteral(L, "[C#]");
				nargs = 3;
			}
		}
#endif
	} else {
		lua_pushfstring(L, "%s:%d", ar->short_src, ar->linedefined > 0 ? ar->linedefined : 0);
	}

	lua_call(L, nargs, 0);
}

#if defined(USING_LUAJIT)
/* Reports a C# function's return to the xlua.sethook profiler (LuaJIT only,
 * see hook). The trampolines in xlua_core.c check lua_gethook first. A hook
 * set by debug.sethook, also one that replaced the profiler's, is left alone. */
void xlua_profiler_return(lua_State *L) {
	lua_Debug ar;
	int status;

	if (lua_gethook(L) != hook) {
		return;
	}
	lua_getstack(L, 0, &ar);
	lua_getinfo(L, "n", &ar);

	lua_pushlightuserdata(L, &hook_index);
	lua_rawget(L, LUA_REGISTRYINDEX);

	if (lua_type(L, -1) != LUA_TFUNCTION){
		lua_pop(L, 1);
		return;
	}

	lua_pushliteral(L, "return");
	lua_pushfstring(L, "[?%s]", ar.name);
	lua_pushliteral(L, "[C#]");

	/* LuaJIT has no core limits (XLUA_CORE_LIMITS), so the profiler owns the
	 * hook. It is off while the profiler function runs and set again before
	 * an error of that function goes on: a lua_call left it off, and the
	 * profiler stopped for good after one error. */
	lua_sethook(L, 0, 0, 0);
	status = lua_pcall(L, 3, 0, 0);
	lua_sethook(L, hook, LUA_MASKCALL | LUA_MASKRET, 0);
	if (status != 0) {
		lua_error(L);
	}
}
#endif

/* In a core state the profiler goes through core's hook (xlua_core.c), which
 * also runs the instruction and time limits; otherwise it owns the hook. */
static void set_profiler_hook(lua_State *L, lua_Hook fn) {
#if XLUA_CORE_LIMITS
	if (xlua_core_of(L) != NULL) {
		xlua_core_set_profiler(L, xlua_core_of(L), fn);
		return;
	}
#endif
	lua_sethook(L, fn, fn != NULL ? LUA_MASKCALL | LUA_MASKRET : 0, 0);
}

static int profiler_set_hook(lua_State *L) {
	if (lua_isnoneornil(L, 1)) {
		lua_pushlightuserdata(L, &hook_index);
		lua_pushnil(L);
		lua_rawset(L, LUA_REGISTRYINDEX);
			
		set_profiler_hook(L, NULL);
	} else {
		luaL_checktype(L, 1, LUA_TFUNCTION);
		lua_pushlightuserdata(L, &hook_index);
		lua_pushvalue(L, 1);
		lua_rawset(L, LUA_REGISTRYINDEX);
		set_profiler_hook(L, hook);
	}
	return 0;
}

typedef struct {
	int fake_id;
    unsigned int len;
	char data[1];
} CSharpStruct;

/* C# passes the data size as a uint (LuaDLLBridge.cs, xlua_pushstruct) and
 * then packs that many bytes from offset 0 of data (ObjectTranslator.cs,
 * PushDecimal: 16 bytes). The push functions allocate the size plus
 * sizeof(int) + sizeof(unsigned int), so data must start right after the two
 * header fields. */
_Static_assert(sizeof(unsigned int) == 4, "CSharpStruct.len holds the 32-bit uint size C# passes to xlua_pushstruct");
/* C# reads and writes floats through this layout too (LuaDLLBridge.cs structFloats). */
_Static_assert(offsetof(CSharpStruct, data) == sizeof(int) + sizeof(unsigned int),
               "CSharpStruct.data must follow the header, or the allocation misses the bytes C# packs");

LUA_API void *xlua_pushstruct(lua_State *L, unsigned int size, int meta_ref) {
	CSharpStruct *css = (CSharpStruct *)new_struct(L, size + sizeof(int) + sizeof(unsigned int));
	css->fake_id = -1;
	css->len = size;
    lua_rawgeti(L, LUA_REGISTRYINDEX, meta_ref);
	lua_setmetatable(L, -2);
	return css;
}

LUA_API void xlua_pushcstable(lua_State *L, unsigned int size, int meta_ref) {
	lua_createtable(L, 0, size); // NOLINT(bugprone-narrowing-conversions): size is only a preallocation hint; Lua ignores non-positive hints
    lua_rawgeti(L, LUA_REGISTRYINDEX, meta_ref);
	lua_setmetatable(L, -2);
}

/* xlua_pushstruct and xlua_pushcstable for the bridge checks: see
 * set_registry_metatable. */
LUA_API void *xlua_pushstruct_checked(lua_State *L, unsigned int size, int meta_ref) {
	CSharpStruct *css = (CSharpStruct *)new_struct(L, size + sizeof(int) + sizeof(unsigned int));
	css->fake_id = -1;
	css->len = size;
	set_registry_metatable(L, meta_ref);
	return css;
}

LUA_API void xlua_pushcstable_checked(lua_State *L, unsigned int size, int meta_ref) {
	lua_createtable(L, 0, size); // NOLINT(bugprone-narrowing-conversions): as in xlua_pushcstable
	set_registry_metatable(L, meta_ref);
}

/* The maths of UnityEngine.Vector2, Vector3, Vector4 and Quaternion without a
 * call into C#: xlua_struct_maths puts struct_maths in the place of the C#
 * functions for their operators, for `new`, and for a few functions. Unity's
 * formulas, one float operation at a time in Unity's order, so the results are the
 * same to the last bit. That is not taken for granted: at the first use of each
 * operation in a state, C# and this file calculate the same samples, and an
 * operation that differs in one of them stays with C#. (Another version of Unity, a
 * compiler that fuses a multiplication with an addition, a runtime that calculates
 * in double.) CMakeLists.txt turns the fusing off for this file; il2cpp's C# is not
 * fused on Android, as each multiplication is in a function of its own
 * (docs/research/2026-12-24-frame-calls.md). What is not the plain case goes to C#
 * as well. */
#if defined(__clang__)
#pragma STDC FP_CONTRACT OFF
#elif defined(_MSC_VER)
#pragma fp_contract(off)
#endif

enum { MATHS_ADD, MATHS_SUB, MATHS_MUL, MATHS_DIV, MATHS_UNM, MATHS_EQ, MATHS_DOT, MATHS_LENGTH, MATHS_SQUARE, MATHS_DISTANCE, MATHS_CROSS,
	MATHS_NEW, MATHS_TURN /* Quaternion * Quaternion or Vector3 */, MATHS_SAME /* Quaternion == */, MATHS_OPS };
static const char maths_letters[] = "asmdneolqixctw";

/* What an operation takes and gives. */
typedef struct {
	int op;
	int size;     /* the floats of the struct */
	int second;   /* 1: number * struct, Quaternion * Vector3; its own samples */
	int structs;  /* the struct operands */
	int size_b;   /* the floats of the second one */
	int numbers;  /* the number operands */
	int result;   /* the floats of the struct it gives, 0: a number, -1: a boolean */
} maths_shape;

static maths_shape shape_of(int op, int size, int second) {
	maths_shape s;
	s.op = op;
	s.size = size;
	s.second = second;
	s.structs = op == MATHS_NEW ? 0 : op == MATHS_MUL || op == MATHS_DIV || op == MATHS_UNM || op == MATHS_LENGTH || op == MATHS_SQUARE ? 1 : 2;
	s.size_b = op == MATHS_TURN && second ? 3 : size;
	s.numbers = op == MATHS_NEW ? size : op == MATHS_MUL || op == MATHS_DIV ? 1 : 0;
	s.result = op == MATHS_EQ || op == MATHS_SAME ? -1
		: op == MATHS_DOT || op == MATHS_LENGTH || op == MATHS_SQUARE || op == MATHS_DISTANCE ? 0 : s.size_b;
	return s;
}

static float maths_dot(const float *a, const float *b, int size) {
	float sum = a[0] * b[0];
	int i;
	for (i = 1; i < size; i++) {
		float product = a[i] * b[i];
		sum = sum + product;
	}
	return sum;
}

/* a and b are the structs, or a the numbers of `new`, and n the number. */
static void maths_calculate(const maths_shape *s, const float *a, const float *b, float n, float *out) {
	const int size = s->size;
	float d[4] = { 0.0f, 0.0f, 0.0f, 0.0f };
	int i;
	switch (s->op) {
		case MATHS_ADD: for (i = 0; i < size; i++) out[i] = a[i] + b[i]; break;
		case MATHS_SUB: for (i = 0; i < size; i++) out[i] = a[i] - b[i]; break;
		case MATHS_MUL: for (i = 0; i < size; i++) out[i] = a[i] * n; break;
		case MATHS_DIV: for (i = 0; i < size; i++) out[i] = a[i] / n; break;
		case MATHS_UNM: for (i = 0; i < size; i++) out[i] = -a[i]; break;
		case MATHS_NEW: for (i = 0; i < size; i++) out[i] = a[i]; break;
		case MATHS_DOT: out[0] = maths_dot(a, b, size); break;
		case MATHS_SQUARE: out[0] = maths_dot(a, a, size); break;
		case MATHS_LENGTH: out[0] = (float)sqrt((double)maths_dot(a, a, size)); break;
		case MATHS_SAME: out[0] = maths_dot(a, b, size) > 0.999999f ? 1.0f : 0.0f; break;
		case MATHS_CROSS: {
			float p = a[1] * b[2], q = a[2] * b[1], r = a[2] * b[0], t = a[0] * b[2], u = a[0] * b[1], v = a[1] * b[0];
			out[0] = p - q;
			out[1] = r - t;
			out[2] = u - v;
			break;
		}
		case MATHS_TURN: {
			if (!s->second) {
				static const unsigned char left[4][4] = { { 3, 0, 1, 2 }, { 3, 1, 2, 0 }, { 3, 2, 0, 1 }, { 3, 0, 1, 2 } };
				static const unsigned char right[4][4] = { { 0, 3, 2, 1 }, { 1, 3, 0, 2 }, { 2, 3, 1, 0 }, { 3, 0, 1, 2 } };
				for (i = 0; i < 4; i++) {
					float p = a[left[i][0]] * b[right[i][0]], q = a[left[i][1]] * b[right[i][1]];
					float r = a[left[i][2]] * b[right[i][2]], t = a[left[i][3]] * b[right[i][3]];
					float sum = i < 3 ? p + q : p - q;
					sum = i < 3 ? sum + r : sum - r;
					out[i] = sum - t;
				}
			} else {
				float x = a[0] * 2.0f, y = a[1] * 2.0f, z = a[2] * 2.0f;
				float xx = a[0] * x, yy = a[1] * y, zz = a[2] * z, xy = a[0] * y, xz = a[0] * z, yz = a[1] * z;
				float wx = a[3] * x, wy = a[3] * y, wz = a[3] * z;
				float m[3][3];
				float t = yy + zz;
				m[0][0] = 1.0f - t;
				m[0][1] = xy - wz;
				m[0][2] = xz + wy;
				m[1][0] = xy + wz;
				t = xx + zz;
				m[1][1] = 1.0f - t;
				m[1][2] = yz - wx;
				m[2][0] = xz - wy;
				m[2][1] = yz + wx;
				t = xx + yy;
				m[2][2] = 1.0f - t;
				for (i = 0; i < 3; i++) out[i] = maths_dot(m[i], b, 3);
			}
			break;
		}
		default: /* MATHS_EQ, MATHS_DISTANCE */
			for (i = 0; i < size; i++) d[i] = a[i] - b[i];
			out[0] = maths_dot(d, d, size);
			out[0] = s->op == MATHS_EQ ? (out[0] < 9.99999944E-11f ? 1.0f : 0.0f) : (float)sqrt((double)out[0]);
			break;
	}
}

/* Ordinary numbers that round, both sides of the two epsilons, the extremes, and the
 * numbers for a compiler that fuses a multiplication with an addition: each operation
 * has a sample that differs for each product it can fuse, and for each set of them.
 * They were searched for (Test/Native/struct_maths_samples.py checks them), since most
 * fused products round to the same float: change none without that check. */
static const float maths_samples[][9] = {
	{ 0.1f, 0.2f, 0.3f, 0.4f, 1.7f, -2.3f, 3.9f, 0.6f, 1.1f },
	{ 1234.567f, -0.0012345f, 98765.43f, 3.3333333f, -7.7777f, 33333.33f, 0.70710677f, 2.7182817f, -0.3f },
	{ 0.18257418f, 0.36514837f, 0.5477226f, 0.73029673f, 12.34f, -56.78f, 90.12f, -3.456f, 0.016666668f },
	{ 9.999999e-6f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f, 0.0f, 0.999999f, 7.0f },
	{ 1.0e-5f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f, 0.0f, 0.99999905f, 1.0e-20f },
	{ 5.0e-6f, 5.0e-6f, 7.0e-6f, 1.0f, 0.0f, 0.0f, 0.0f, 1.0f, 1.0e20f },
	{ 8.0e-6f, 8.0e-6f, 1.0e-6f, -0.0f, 0.0f, -0.0f, 0.0f, 0.0f, 0.0f },
	{ 3.0e38f, -3.0e38f, 1.0e-42f, 2.0e19f, 3.0e38f, 3.0e38f, 1.0e-3f, -2.0e19f, 1.0e-3f },
	/* fused */
	{ 3.30429111e-06f, -2.25816825e-06f, -2.97893394e-06f, 3.30961029e-06f, -3.34806714e-06f, 2.01528769e-06f, 3.14345857e-06f, 3.3081144e-06f, 3.0f },
	{ -0.456113607f, -0.523827434f, 0.512031376f, 0.303001195f, -0.556647778f, -0.468941629f, 0.70862174f, 0.454200447f, -0.7f },
	{ 7.7931245e-06f, -8.85311783e-06f, -5.55067072e-06f, -4.06521121e-06f, 5.09844426e-07f, -2.00083218e-06f, -2.63145284e-06f, 5.83155679e-06f, 1.9f },
	{ 1.41020075e-06f, -1.57060424e-06f, 4.33440573e-06f, 4.19395656e-06f, 5.37688948e-06f, -4.43978115e-06f, -1.58821649e-06f, -2.20570996e-06f, 0.3f },
	{ 1.50989151f, 1.35707462f, 1.67571771f, 1.68461192f, -0.924313724f, -1.12386703f, -1.12413621f, -0.840218127f, -5.1f },
	{ 0.355345488f, -1.92608976f, 1.52718544f, -1.09124529f, 1.34593832f, -0.62740916f, -1.52778375f, -0.0561127588f, 0.011f },
};

static int same_float(float a, float b) {
	return memcmp(&a, &b, sizeof(a)) == 0 || (a != a && b != b);
}

/* The floats of the struct at idx when it is one of size floats, else NULL.
 * upvalue: the upvalue with the metatable it must have, or 0 for any. */
static const char *maths_operand(lua_State *L, int idx, int size, int upvalue) {
	const CSharpStruct *css;
#if defined(USING_LUAJIT)
	css = (const CSharpStruct *)lua_touserdata(L, idx);
	if (css == NULL || !lua_getmetatable(L, idx)) {
		return NULL;
	}
	if (upvalue != 0 && lua_topointer(L, -1) != lua_topointer(L, lua_upvalueindex(upvalue))) {
		lua_pop(L, 1);
		return NULL;
	}
	lua_pop(L, 1);
	if (userdata_size(L, idx) < offsetof(CSharpStruct, data) + (size_t)size * sizeof(float)) {
		return NULL;
	}
#else
	const TValue *value = running_slot(L, idx);
	Udata *udata;
	if (!ttisfulluserdata(value)) {
		return NULL;
	}
	udata = object_of(Udata, value);
	if (udata->len < offsetof(CSharpStruct, data) + (size_t)size * sizeof(float)
			/* an address only: debug.setupvalue can put any value there */
			|| (upvalue != 0 && (const void *)udata->metatable != (const void *)running_closure(L)->upvalue[upvalue - 1].value_.gc)) {
		return NULL;
	}
	css = (const CSharpStruct *)(const void *)getudatamem(udata);
#endif
	return css->fake_id == -1 && css->len == (size_t)size * sizeof(float) ? css->data : NULL;
}

/* Pushes a struct with the metatable at idx, a table or nil. */
static void push_floats(lua_State *L, const float *values, int size, int idx) {
	const unsigned int length = (unsigned int)size * (unsigned int)sizeof(float);
	CSharpStruct *css = (CSharpStruct *)new_struct(L, length + sizeof(int) + sizeof(unsigned int));
	css->fake_id = -1;
	css->len = length;
	memcpy(css->data, values, length);
	lua_pushvalue(L, idx);
	lua_setmetatable(L, -2);
}

/* The same for the result of an operation. xlua.setmetatable may have given the type
 * another metatable since the operation's first use, whose one is at idx: the registry
 * has the present one under the type's id, at idx_id. Leaves it below the struct.
 * debug.setupvalue can put any value at both: lua_setmetatable would take it for a
 * table, so the struct then has none. */
static void push_result(lua_State *L, const float *values, int size, int idx, int idx_id) {
	lua_rawgeti(L, LUA_REGISTRYINDEX, (int)lua_tointeger(L, idx_id));
	if (!lua_istable(L, -1)) {
		lua_pop(L, 1);
		if (lua_istable(L, idx)) {
			lua_pushvalue(L, idx);
		} else {
			lua_pushnil(L);
		}
	}
	push_floats(L, values, size, lua_gettop(L));
}

/* Upvalue 1 is the C# function, 2 the operation: MATHS_CODE, whose parts cannot be
 * larger than what the arrays here hold, whatever debug.setupvalue puts there. 3 and 4 belong to the first form
 * of the operation, 5 and 6 to the second: the metatables of the two operands
 * (without operands, the one of the result), nil before the samples were tried, or
 * false when C# calculates otherwise. 7 and 8 are the ids of the types of 4 and 6. */
#define MATHS_UPVALUES 8
#define MATHS_CODE(op, size) ((op) | ((size) - 1) << 4)
#define maths_code_op(code) ((code) & 15)
#define maths_code_size(code) ((((code) >> 4) & 3) + 1) /* 1 to 4 */
_Static_assert(MATHS_OPS <= 16, "an operation has four bits in MATHS_CODE");

/* The id of the type whose metatable is at idx, when the registry has this metatable
 * under it; 0, where it never has a table, when it has none there; -1 when it has
 * another table: xlua.setmetatable replaced the metatable of the type, or a script wrote
 * another number into the metatable, and results would get that table as theirs. */
static int maths_type_id(lua_State *L, int idx) {
	int id = 0;
	if (lua_istable(L, idx)) {
		lua_rawgeti(L, idx, 1); /* a float from C# */
		id = (int)lua_tointeger(L, -1);
		lua_rawgeti(L, LUA_REGISTRYINDEX, id);
		if (!lua_rawequal(L, -1, idx)) {
			id = lua_istable(L, -1) ? -1 : 0;
		}
		lua_pop(L, 2);
	}
	return id;
}

/* Tries the samples with the metatables of the operands at a and b. */
XLUA_NOINLINE static void maths_try(lua_State *L, const maths_shape *s, int a, int b) {
	const int state = 3 + 2 * s->second, base = lua_gettop(L);
	size_t k;
	int i, id;
	luaL_checkstack(L, 12, NULL);
	/* base + 1 and base + 2: the metatables */
	if (s->structs == 0) {
		lua_pushnil(L);
	} else {
		lua_getmetatable(L, a); /* maths_structs saw that they have one */
	}
	if (s->structs < 2) {
		lua_pushvalue(L, base + 1);
	} else {
		lua_getmetatable(L, b);
	}
	id = maths_type_id(L, base + 2);
	if (id < 0) {
		lua_settop(L, base); /* C# knows the present metatable; tried again with a new struct */
		return;
	}
	for (k = 0; k < sizeof(maths_samples) / sizeof(maths_samples[0]); k++) {
		const float *sample = maths_samples[k];
		const double number = (double)sample[8] * 1.00000001; /* no float: C# rounds it */
		float numbers[4], expected[4] = { 0.0f }, given[4];
		const char *data;
		int same;
		lua_pushvalue(L, lua_upvalueindex(1));
		if (s->structs == 0) {
			lua_pushvalue(L, 1); /* the class */
			for (i = 0; i < s->numbers; i++) {
				const double value = (double)sample[i] * 1.00000001;
				numbers[i] = (float)value;
				lua_pushnumber(L, value);
			}
			maths_calculate(s, numbers, NULL, 0.0f, expected);
		} else {
			if (s->numbers != 0 && s->second) {
				lua_pushnumber(L, number);
			}
			push_floats(L, sample, s->size, base + 1);
			if (s->structs == 2) {
				push_floats(L, sample + 4, s->size_b, base + 2);
			} else if (s->numbers != 0 && !s->second) {
				lua_pushnumber(L, number);
			}
			maths_calculate(s, sample, sample + 4, (float)number, expected);
		}
		if (lua_pcall(L, lua_gettop(L) - base - 3, 1, 0) != 0) {
			lua_settop(L, base); /* not these operands, or no memory: C# says so again */
			return;
		}
		if (s->result < 0) {
			same = lua_type(L, -1) == LUA_TBOOLEAN && lua_toboolean(L, -1) == (expected[0] != 0.0f);
		} else if (s->result == 0) {
			const double value = lua_tonumber(L, -1);
			same = lua_type(L, -1) == LUA_TNUMBER && same_float((float)value, expected[0]) && ((double)(float)value == value || value != value);
		} else {
			data = maths_operand(L, lua_gettop(L), s->result, 0);
			same = data != NULL;
			if (same) {
				memcpy(given, data, (size_t)s->result * sizeof(float));
				for (i = 0; i < s->result; i++) {
					same = same && same_float(given[i], expected[i]);
				}
				if (s->structs == 0 && k == 0 && lua_getmetatable(L, -1)) {
					lua_replace(L, base + 1);
					lua_pushvalue(L, base + 1);
					lua_replace(L, base + 2);
					id = maths_type_id(L, base + 2);
					if (id < 0) {
						lua_settop(L, base);
						return;
					}
				}
			}
		}
		if (!same) {
			lua_settop(L, base);
			lua_pushboolean(L, 0);
			lua_replace(L, lua_upvalueindex(state));
			return;
		}
		lua_pop(L, 1);
	}
	lua_pushinteger(L, id);
	lua_replace(L, lua_upvalueindex(7 + s->second));
	lua_replace(L, lua_upvalueindex(state + 1));
	lua_replace(L, lua_upvalueindex(state));
}

/* Whether the operands are structs that xLua pushed. The samples get their metatables, so
 * an operand of another kind must not reach maths_try: `file + vector` gave the samples
 * the metatable of io's files, and its __gc took their floats for a function to call. */
static int maths_structs(lua_State *L, const maths_shape *s, int first) {
	return (s->structs < 1 || (maths_operand(L, first, s->size, 0) != NULL && is_cs_data(L, first)))
		&& (s->structs < 2 || (maths_operand(L, 2, s->size_b, 0) != NULL && is_cs_data(L, 2)));
}

static int maths_in_csharp(lua_State *L) {
	lua_pushvalue(L, lua_upvalueindex(1));
	lua_insert(L, 1);
	lua_call(L, lua_gettop(L) - 1, 1);
	return 1;
}

static int struct_maths(lua_State *L) {
	const int code = (int)lua_tointeger(L, lua_upvalueindex(2));
	const int top = lua_gettop(L);
	maths_shape s = shape_of(maths_code_op(code), maths_code_size(code), 0);
	float a[4] = { 0.0f }, b[4] = { 0.0f }, out[4] = { 0.0f }, number = 0.0f;
	const char *data;
	int first = 1, state, i;
	if (s.op == MATHS_MUL && lua_type(L, 1) == LUA_TNUMBER) {
		s.second = 1;
		first = 2;
	} else if (s.op == MATHS_TURN && top == 2 && maths_operand(L, 2, 3, 0) != NULL) {
		s = shape_of(s.op, s.size, 1);
	}
	state = 3 + 2 * s.second;
	/* Lua gives a unary operator its operand twice. */
	if (top != (s.op == MATHS_UNM ? 2 : s.op == MATHS_NEW ? 1 + s.numbers : s.structs + s.numbers)) {
		return maths_in_csharp(L);
	}
	if (lua_isnil(L, lua_upvalueindex(state)) && maths_structs(L, &s, first)) {
		maths_try(L, &s, first, 2);
	}
	if (!lua_istable(L, lua_upvalueindex(state))) {
		return maths_in_csharp(L);
	}
	if (s.op == MATHS_NEW) {
		for (i = 0; i < s.size; i++) {
			if (lua_type(L, i + 2) != LUA_TNUMBER) {
				return maths_in_csharp(L);
			}
			a[i] = (float)lua_tonumber(L, i + 2);
		}
	} else {
		data = maths_operand(L, first, s.size, state);
		if (data == NULL) {
			return maths_in_csharp(L);
		}
		memcpy(a, data, (size_t)s.size * sizeof(float));
		if (s.structs == 2) {
			data = maths_operand(L, 2, s.size_b, state + 1);
			if (data == NULL) {
				return maths_in_csharp(L);
			}
			memcpy(b, data, (size_t)s.size_b * sizeof(float));
		} else if (s.numbers != 0) {
			if (lua_type(L, 3 - first) != LUA_TNUMBER) {
				return maths_in_csharp(L);
			}
			number = (float)lua_tonumber(L, 3 - first);
		}
	}
	maths_calculate(&s, a, b, number, out);
	if (s.result > 0) {
		push_result(L, out, s.result, lua_upvalueindex(state + 1), lua_upvalueindex(7 + s.second));
	} else if (s.result == 0) {
		lua_pushnumber(L, (lua_Number)out[0]);
	} else {
		lua_pushboolean(L, out[0] != 0.0f);
	}
	return 1;
}

/* Puts struct_maths in the place of C# functions in the table at idx. list is
 * "__add a3;Dot o3;": the name, a letter of maths_letters and the number of
 * floats. A name that the table does not have, or that is no C# function, is left. */
LUA_API void xlua_struct_maths(lua_State *L, int idx, const char *list) {
	const int table = idx > 0 ? idx : lua_gettop(L) + idx + 1;
	const char *space;
	for (; (space = strchr(list, ' ')) != NULL; list = space + 4) {
		const char *letter = strchr(maths_letters, space[1]);
		int i;
		lua_pushlstring(L, list, (size_t)(space - list));
		lua_pushvalue(L, -1);
		lua_rawget(L, table);
		if (letter == NULL || space[2] < '1' || space[2] > '4' || !lua_iscfunction(L, -1)) {
			lua_pop(L, 2);
			continue;
		}
		lua_pushinteger(L, (lua_Integer)MATHS_CODE(letter - maths_letters, space[2] - '0'));
		for (i = 2; i < MATHS_UPVALUES; i++) {
			lua_pushnil(L);
		}
		lua_pushcclosure(L, struct_maths, MATHS_UPVALUES);
		lua_rawset(L, table);
	}
}

/* A negative size used to wrap around in size_t: -8 to -1 allocated less than
 * the 8 header bytes written below and set a length near 2^32, so the struct
 * accessors could also write far past the userdata; smaller values raised a
 * memory error. It now pushes nil and returns NULL (the stack still grows by
 * one), like xlua_tostruct's failure result. No Lua error is raised, because a
 * C# caller cannot catch one. */
LUA_API void *xlua_newstruct(lua_State *L, int size, int meta_ref) {
	CSharpStruct *css;
	if (size < 0) {
		lua_pushnil(L);
		return NULL;
	}
	css = (CSharpStruct *)new_struct(L, (size_t)size + sizeof(int) + sizeof(unsigned int));
	css->fake_id = -1;
	css->len = size;
    lua_rawgeti(L, LUA_REGISTRYINDEX, meta_ref);
	lua_setmetatable(L, -2);
	return css->data;
}

LUA_API int xlua_gettypeid(lua_State *L, int idx) {
	int type_id = -1;
#if !defined(USING_LUAJIT)
	/* An argument, as C# asks for it: without seven calls of the API. The others go below. */
	const TValue *value = idx > 0 ? running_value(L, idx) : NULL;
	if (value != NULL && ttisfulluserdata(value) && object_of(Udata, value)->metatable != NULL) {
		TValue id;
		raw_field(object_of(Udata, value)->metatable, NULL, 1, &id);
		if (ttisfloat(&id) && fltvalue(&id) >= 0 && fltvalue(&id) <= INT_MAX) { /* as C# stores it */
			const int found = (int)fltvalue(&id);
			if ((lua_Number)found == fltvalue(&id)) {
				return found;
			}
		}
	}
#endif
	if (lua_type(L, idx) == LUA_TUSERDATA) {
		if (lua_getmetatable (L, idx)) {
			lua_rawgeti(L, -1, 1);
			if (lua_type(L, -1) == LUA_TNUMBER) {
				type_id = (int)lua_tointeger(L, -1);
			}
			lua_pop(L, 2);
		}
	}
	return type_id;
}

/* The struct at idx, or NULL unless it is a full userdata whose block holds
 * the 8-byte header, a header (fake_id -1), and the len bytes the header
 * announces. A light userdata has length 0. */
static CSharpStruct *struct_block(lua_State *L, int idx) {
	CSharpStruct *css = (CSharpStruct *)lua_touserdata(L, idx);
	size_t size = css == NULL ? 0 : userdata_size(L, idx);
	if (size < offsetof(CSharpStruct, data) || css->fake_id != -1 || css->len > size - offsetof(CSharpStruct, data)) {
		return NULL;
	}
	return css;
}

/* The data of the struct at idx whose metatable has meta_ref at [1], for native plugins;
 * NULL for any other value, also for a userdata with that metatable that is no struct. */
LUA_API void *xlua_tostruct(lua_State *L, int idx, int meta_ref) {
	CSharpStruct *css = xlua_gettypeid(L, idx) == meta_ref ? struct_block(L, idx) : NULL;
	return css != NULL ? css->data : NULL;
}

/* The struct userdata at idx for the pack and unpack helpers below, or NULL
 * unless it is a full userdata whose metatable has type_id at [1] (as
 * xlua_gettypeid reads it) and whose block holds the 8-byte header and the
 * len bytes the header announces. C# reads and updates a struct argument
 * through this. It used to call xlua_gettypeid and then lua_touserdata, which
 * trusted the header of any userdata: one given a struct's metatable with
 * debug.setmetatable (LuaJIT's 0-byte newproxy(), a small userdata of a C
 * module) was read and written past its block. The helpers take no lua_State,
 * so the length is checked here, once per struct, and one call replaces the
 * two (docs/research/crash-inventory.md, item 10). */
LUA_API void *xlua_tostructbuffer(lua_State *L, int idx, int type_id) {
	/* xlua_gettypeid also refuses what is not a full userdata */
	return xlua_gettypeid(L, idx) == type_id ? struct_block(L, idx) : NULL;
}

/* Every struct access rejects offset < 0 first: offset + sizeof(x) is computed
 * as size_t, so offsets from -sizeof(x) to -1 used to wrap to a small value,
 * pass the length check and overwrite the fake_id/len header. They take NULL
 * (xlua_tostructbuffer's refusal) and return 0 for it. */
#define PACK_UNPACK_OF(type) \
LUALIB_API int xlua_pack_##type(void *p, int offset, type field) {\
	CSharpStruct *css = (CSharpStruct *)p;\
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(field)) {\
		return 0;\
	} else {\
		memcpy((&(css->data[0]) + offset), &field, sizeof(field));\
		return 1;\
	}\
}\
\
LUALIB_API int xlua_unpack_##type(void *p, int offset, void *field) {\
	CSharpStruct *css = (CSharpStruct *)p;\
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(type)) {\
		return 0;\
	} else {\
		memcpy(field, (&(css->data[0]) + offset), sizeof(type));\
		return 1;\
	}\
}\

PACK_UNPACK_OF(int8_t)
PACK_UNPACK_OF(int16_t)
PACK_UNPACK_OF(int32_t)
PACK_UNPACK_OF(int64_t)
PACK_UNPACK_OF(float)
PACK_UNPACK_OF(double)

/* The float and decimal helpers copy with memcpy: PackUnpack.tpl.txt lays
 * fields out by cumulative size without padding, so a float or decimal often
 * sits at an unaligned offset (for example after a byte field). Accessing it
 * through float * or DECIMAL * was undefined behaviour and can fault on
 * 32-bit ARM.
 *
 * The same goes for where a value is written: C# passes the address of a field
 * (out val.B), which a struct with Pack = 1 can have anywhere. The unpack
 * helpers take void *, because even memcpy through a double * lets the
 * compiler expect a multiple of 8. */
#define UNPACK_FLOAT(field, i) memcpy(field, &pos[i], sizeof(float))
LUALIB_API int xlua_pack_float2(void *p, int offset, float f1, float f2) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(float) * 2) {
		return 0;
	} else {
		float pos[2];
		pos[0] = f1;
		pos[1] = f2;
		memcpy(&(css->data[0]) + offset, pos, sizeof(pos));
		return 1;
	}
}

LUALIB_API int xlua_unpack_float2(void *p, int offset, void *f1, void *f2) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(float) * 2) {
		return 0;
	} else {
		float pos[2];
		memcpy(pos, &(css->data[0]) + offset, sizeof(pos));
		UNPACK_FLOAT(f1, 0);
		UNPACK_FLOAT(f2, 1);
		return 1;
	}
}

LUALIB_API int xlua_pack_float3(void *p, int offset, float f1, float f2, float f3) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(float) * 3) {
		return 0;
	} else {
		float pos[3];
		pos[0] = f1;
		pos[1] = f2;
		pos[2] = f3;
		memcpy(&(css->data[0]) + offset, pos, sizeof(pos));
		return 1;
	}
}

LUALIB_API int xlua_unpack_float3(void *p, int offset, void *f1, void *f2, void *f3) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(float) * 3) {
		return 0;
	} else {
		float pos[3];
		memcpy(pos, &(css->data[0]) + offset, sizeof(pos));
		UNPACK_FLOAT(f1, 0);
		UNPACK_FLOAT(f2, 1);
		UNPACK_FLOAT(f3, 2);
		return 1;
	}
}

LUALIB_API int xlua_pack_float4(void *p, int offset, float f1, float f2, float f3, float f4) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(float) * 4) {
		return 0;
	} else {
		float pos[4];
		pos[0] = f1;
		pos[1] = f2;
		pos[2] = f3;
		pos[3] = f4;
		memcpy(&(css->data[0]) + offset, pos, sizeof(pos));
		return 1;
	}
}

LUALIB_API int xlua_unpack_float4(void *p, int offset, void *f1, void *f2, void *f3, void *f4) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(float) * 4) {
		return 0;
	} else {
		float pos[4];
		memcpy(pos, &(css->data[0]) + offset, sizeof(pos));
		UNPACK_FLOAT(f1, 0);
		UNPACK_FLOAT(f2, 1);
		UNPACK_FLOAT(f3, 2);
		UNPACK_FLOAT(f4, 3);
		return 1;
	}
}

LUALIB_API int xlua_pack_float5(void *p, int offset, float f1, float f2, float f3, float f4, float f5) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(float) * 5) {
		return 0;
	} else {
		float pos[5];
		pos[0] = f1;
		pos[1] = f2;
		pos[2] = f3;
		pos[3] = f4;
		pos[4] = f5;
		memcpy(&(css->data[0]) + offset, pos, sizeof(pos));
		return 1;
	}
}

LUALIB_API int xlua_unpack_float5(void *p, int offset, void *f1, void *f2, void *f3, void *f4, void *f5) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(float) * 5) {
		return 0;
	} else {
		float pos[5];
		memcpy(pos, &(css->data[0]) + offset, sizeof(pos));
		UNPACK_FLOAT(f1, 0);
		UNPACK_FLOAT(f2, 1);
		UNPACK_FLOAT(f3, 2);
		UNPACK_FLOAT(f4, 3);
		UNPACK_FLOAT(f5, 4);
		return 1;
	}
}

LUALIB_API int xlua_pack_float6(void *p, int offset, float f1, float f2, float f3, float f4, float f5, float f6) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(float) * 6) {
		return 0;
	} else {
		float pos[6];
		pos[0] = f1;
		pos[1] = f2;
		pos[2] = f3;
		pos[3] = f4;
		pos[4] = f5;
		pos[5] = f6;
		memcpy(&(css->data[0]) + offset, pos, sizeof(pos));
		return 1;
	}
}

LUALIB_API int xlua_unpack_float6(void *p, int offset, void *f1, void *f2, void *f3, void *f4, void *f5, void *f6) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(float) * 6) {
		return 0;
	} else {
		float pos[6];
		memcpy(pos, &(css->data[0]) + offset, sizeof(pos));
		UNPACK_FLOAT(f1, 0);
		UNPACK_FLOAT(f2, 1);
		UNPACK_FLOAT(f3, 2);
		UNPACK_FLOAT(f4, 3);
		UNPACK_FLOAT(f5, 4);
		UNPACK_FLOAT(f6, 5);
		return 1;
	}
}

LUALIB_API int xlua_pack_decimal(void *p, int offset, const int * decimal) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(int) * 4) {
		return 0;
	} else {
		memcpy(&(css->data[0]) + offset, decimal, sizeof(int) * 4);
		return 1;
	}
}

typedef struct tagDEC {
    uint16_t    wReserved;
    uint8_t     scale;
    uint8_t     sign;
    int         Hi32;
    uint64_t    Lo64;
} DECIMAL;

/* xlua_pack_decimal copies the 16 bytes of a C# decimal (LuaDLLBridge.cs,
 * ref decimal) into the 16-byte block PushDecimal asks for, and
 * CopyByValue.UnPack rebuilds the decimal from the scale, sign, Hi32 and Lo64
 * read through this struct. */
_Static_assert(sizeof(DECIMAL) == 16, "DECIMAL must be the 16 bytes of a C# decimal");
_Static_assert(offsetof(DECIMAL, scale) == 2 && offsetof(DECIMAL, sign) == 3
               && offsetof(DECIMAL, Hi32) == 4 && offsetof(DECIMAL, Lo64) == 8,
               "DECIMAL fields must sit where a C# decimal keeps them");

LUALIB_API int xlua_unpack_decimal(void *p, int offset, uint8_t *scale, uint8_t *sign, int *hi32, uint64_t *lo64) {
	CSharpStruct *css = (CSharpStruct *)p;
	if (css == NULL || offset < 0 || css->fake_id != -1 || css->len < offset + sizeof(int) * 4) {
		return 0;
	} else {
		DECIMAL dec;
		memcpy(&dec, &(css->data[0]) + offset, sizeof(dec));
		*scale = dec.scale;
		*sign = dec.sign;
		*hi32 = dec.Hi32;
		*lo64 = dec.Lo64;
		return 1;
	}
}

LUA_API int xlua_is_eq_str(lua_State *L, int idx, const char* str, int str_len) {
	size_t lmsg;
    const char *msg;
	if (lua_type(L, idx) == LUA_TSTRING) {
        msg = lua_tolstring(L, idx, &lmsg);
		return str_len >= 0 && lmsg == (size_t)str_len && memcmp(msg, str, lmsg) == 0;
	} else {
		return 0;
	}
}

#define T_INT8   0
#define T_UINT8  1
#define T_INT16  2
#define T_UINT16 3
#define T_INT32  4
#define T_UINT32 5
#define T_INT64  6
#define T_UINT64 7
#define T_FLOAT  8
#define T_DOUBLE 9

/* A struct field setter takes a number or a string Lua converts to one
 * (lua_isnumber); anything else raises "number expected, got <type>". Upstream
 * converted any value, so nil, a boolean, a table or a non-numeric string
 * stored 0. Numbers keep their conversion rules (see the setters below). */
static void check_field_number(lua_State *L) {
	if (!lua_isnumber(L, 2)) {
		luaL_checknumber(L, 2); /* raises */
	}
}

#if LUA_VERSION_NUM == 501
/* LuaJIT: a 64-bit field also takes the int64/uint64 userdata of i64lib. */
static void check_field_int64(lua_State *L) {
	if (!lua_isint64_or_uint64(L, 2)) {
		check_field_number(L);
	}
}
#else
#define check_field_int64 check_field_number
#endif

/* The field an accessor reads or writes: the data of the struct userdata at
 * argument 1 at the offset in upvalue 1, or NULL when argument 1 is not a
 * struct (header fake_id -1), the offset is negative, the field does not
 * fit in len or in the userdata's block, or, for the checked accessors (the
 * C# bridge checks), the metatable lacks the bridge tag. The block check comes
 * before the header is read: any full userdata reaches an accessor, and one
 * shorter than the header and field (LuaJIT's 0-byte newproxy()) used to be
 * read past its end, and written when the bytes there looked like a header
 * (docs/research/crash-inventory.md, item 10). It also refuses a light
 * userdata, whose length is 0. One function for all accessors: the checks
 * inlined into each cost about 2.8 KB of code. */
static char *accessor_field(lua_State *L, size_t width, int checked) {
	CSharpStruct *css = (CSharpStruct *)lua_touserdata(L, 1);
	int offset = xlua_tointeger(L, lua_upvalueindex(1));
	if (css == NULL || offset < 0
			|| userdata_size(L, 1) < offsetof(CSharpStruct, data) + (size_t)offset + width
			|| css->fake_id != -1 || css->len < offset + width
			|| (checked && !is_cs_data(L, 1))) {
		return NULL;
	}
	return &(css->data[0]) + offset;
}

/* Each field type gets a default and a checked getter and setter, thin
 * wrappers around one body, so the default accessors read no flag. */
#define DIRECT_ACCESS(type, push_func, to_func, check_func) \
static XLUA_NOINLINE int struct_get_##type(lua_State *L, int checked) {\
	char *field = accessor_field(L, sizeof(type), checked);\
	type val;\
	if (field == NULL) {\
		return luaL_error(L, "invalid c# struct!");\
	}\
	memcpy(&val, field, sizeof(type));\
	push_func(L, val);\
	return 1;\
}\
\
static XLUA_NOINLINE int struct_set_##type(lua_State *L, int checked) {\
	char *field = accessor_field(L, sizeof(type), checked);\
	type val;\
	if (field == NULL) {\
		return luaL_error(L, "invalid c# struct!");\
	}\
	check_func(L);\
	val = (type)to_func(L, 2);\
	memcpy(field, &val, sizeof(type));\
	return 0;\
}\
\
int xlua_struct_get_##type(lua_State *L) { return struct_get_##type(L, 0); }\
int xlua_struct_set_##type(lua_State *L) { return struct_set_##type(L, 0); }\
static int struct_get_checked_##type(lua_State *L) { return struct_get_##type(L, 1); }\
static int struct_set_checked_##type(lua_State *L) { return struct_set_##type(L, 1); }\

/* An integer field's value by Lua 5.3's rule (value_to_integer) on every
 * runtime: a number or numeric string without an integer representation
 * raises luaL_checkinteger's "number has no integer representation". Upstream
 * stored 0 for it on Lua 5.3+ and the truncated value on LuaJIT, and uint32
 * truncated and wrapped everywhere. check_field_number has already rejected
 * other values. */
static int64_t field_integer(lua_State *L, int idx) {
	int64_t v;
	if (!value_to_integer(L, idx, &v)) {
		luaL_argerror(L, idx, "number has no integer representation");
	}
	return v;
}

/* A float field widens to lua_Number explicitly (-Wdouble-promotion). */
static void push_float(lua_State *L, float v) {
	lua_pushnumber(L, (lua_Number)v);
}

/* Integer fields wrap an integral value to their width like a C cast (uint32:
 * modulo 2^32; a uint64 keeps the 64 bits). */
DIRECT_ACCESS(int8_t, xlua_pushinteger, field_integer, check_field_number)
DIRECT_ACCESS(uint8_t, xlua_pushinteger, field_integer, check_field_number)
DIRECT_ACCESS(int16_t, xlua_pushinteger, field_integer, check_field_number)
DIRECT_ACCESS(uint16_t, xlua_pushinteger, field_integer, check_field_number)
DIRECT_ACCESS(int32_t, xlua_pushinteger, field_integer, check_field_number)
DIRECT_ACCESS(uint32_t, xlua_pushuint, field_integer, check_field_number)
DIRECT_ACCESS(int64_t, lua_pushint64, field_integer, check_field_int64)
DIRECT_ACCESS(uint64_t, lua_pushuint64, field_integer, check_field_int64)
DIRECT_ACCESS(float, push_float, lua_tonumber, check_field_number)
DIRECT_ACCESS(double, lua_pushnumber, lua_tonumber, check_field_number)

static const lua_CFunction direct_getters[10] = {
	xlua_struct_get_int8_t,
	xlua_struct_get_uint8_t,
	xlua_struct_get_int16_t,
	xlua_struct_get_uint16_t,
	xlua_struct_get_int32_t,
	xlua_struct_get_uint32_t,
	xlua_struct_get_int64_t,
	xlua_struct_get_uint64_t,
	xlua_struct_get_float,
	xlua_struct_get_double
};

static const lua_CFunction direct_setters[10] = {
	xlua_struct_set_int8_t,
	xlua_struct_set_uint8_t,
	xlua_struct_set_int16_t,
	xlua_struct_set_uint16_t,
	xlua_struct_set_int32_t,
	xlua_struct_set_uint32_t,
	xlua_struct_set_int64_t,
	xlua_struct_set_uint64_t,
	xlua_struct_set_float,
	xlua_struct_set_double
};

static const lua_CFunction checked_getters[10] = {
	struct_get_checked_int8_t,
	struct_get_checked_uint8_t,
	struct_get_checked_int16_t,
	struct_get_checked_uint16_t,
	struct_get_checked_int32_t,
	struct_get_checked_uint32_t,
	struct_get_checked_int64_t,
	struct_get_checked_uint64_t,
	struct_get_checked_float,
	struct_get_checked_double
};

static const lua_CFunction checked_setters[10] = {
	struct_set_checked_int8_t,
	struct_set_checked_uint8_t,
	struct_set_checked_int16_t,
	struct_set_checked_uint16_t,
	struct_set_checked_int32_t,
	struct_set_checked_uint32_t,
	struct_set_checked_int64_t,
	struct_set_checked_uint64_t,
	struct_set_checked_float,
	struct_set_checked_double
};

int nop(lua_State *L) {
	(void)L;
	return 0;
}

/* Upvalue 1 of the accessors is the offset. The checked accessors also
 * require the bridge tag (is_cs_data), as css_clone does; the default ones
 * trust the struct header, which any full userdata can carry. gen_css_access
 * hands out the checked ones when its own upvalue 1 is true: none (false) for
 * the xlua.genaccessor that luaopen_xlua registers, true after
 * xlua_check_struct_accessors. */
LUA_API int gen_css_access(lua_State *L) {
	int offset = xlua_tointeger(L, 1);
	int type = xlua_tointeger(L, 2);
	int checked = lua_toboolean(L, lua_upvalueindex(1));
	if (offset < 0) {
		return luaL_error(L, "offset must larger than 0");
	}
	if (type < T_INT8 || type > T_DOUBLE) {
		return luaL_error(L, "unknow tag[%d]", type);
	}
	lua_pushvalue(L, 1);
	lua_pushcclosure(L, (checked ? checked_getters : direct_getters)[type], 1);
	lua_pushvalue(L, 1);
	lua_pushcclosure(L, (checked ? checked_setters : direct_setters)[type], 1);
	lua_pushcclosure(L, nop, 0);
	return 3;
}

/* The C# bridge checks (XLUA_BRIDGE_CHECKS) call this right after
 * luaopen_xlua: it replaces xlua.genaccessor with one whose accessors require
 * the bridge tag. Returns 0, and changes nothing, if the global xlua is not a
 * table. */
LUA_API int xlua_check_struct_accessors(lua_State *L) {
	lua_getglobal(L, "xlua");
	if (lua_type(L, -1) != LUA_TTABLE) {
		lua_pop(L, 1);
		return 0;
	}
	lua_pushboolean(L, 1);
	lua_pushcclosure(L, gen_css_access, 1);
	lua_setfield(L, -2, "genaccessor");
	lua_pop(L, 1);
	return 1;
}

LUA_API int css_clone(lua_State *L) {
	/* A tagged userdata need not be a struct: a C# object's is 4 bytes, and
	 * debug.setmetatable gives a struct's metatable to any userdata. */
	CSharpStruct *from = is_cs_data(L, 1) ? struct_block(L, 1) : NULL;
	CSharpStruct *to = NULL;
	if (from == NULL) {
		return luaL_error(L, "invalid c# struct!");
	}
	
	to = (CSharpStruct *)new_struct(L, from->len + sizeof(int) + sizeof(unsigned int));
	to->fake_id = -1;
	to->len = from->len;
	memcpy(&(to->data[0]), &(from->data[0]), from->len);
    lua_getmetatable(L, 1);
	lua_setmetatable(L, -2);
	return 1;
}

/* An identifier of L's global state, the same for all its threads; the C#
 * side finds an env's translator by it (ObjectTranslatorPool). */
LUA_API void* xlua_gl(lua_State *L) {
	/* One load. On LuaJIT this needs the library in the mode lj_obj.h was
	 * compiled for: the #error above and CMake's library check keep both GC64. */
	return G(L); // NOLINT(bugprone-casting-through-void,performance-no-int-to-ptr): LuaJIT's G() decodes its own pointer encoding
}

#if defined(XLUA_SMALL_BLOCKS)
int xlua_small_blocks_usage(lua_State *L); /* xlua_small_blocks.c */
#endif

static const luaL_Reg xlualib[] = {
	{"sethook", profiler_set_hook},
	{"genaccessor", gen_css_access},
	{"structclone", css_clone},
#if defined(XLUA_SMALL_BLOCKS)
	{"small_blocks", xlua_small_blocks_usage},
#endif
	{NULL, NULL}
};

/*
 * C modules compiled into this library put their loaders into package.preload
 * here, so the managed code imports nothing for them and is the same whether a
 * module is built or not. CMake defines XLUA_LUASOCKET and XLUA_MIME for the
 * sources it compiles (options of the same name); without them, as in the WebGL
 * build, nothing is registered. luaopen_xlua calls this, so a static library
 * (iOS) needs no constructor and the linker pulls the module in through this
 * reference. Same loader under both names, as upstream's C# registration had.
 */
#if defined(XLUA_LUASOCKET) || defined(XLUA_MIME)
/* LUASOCKET_API from build/luasocket/luasocket.h, so the declarations match the definitions. */
#ifdef _WIN32
#define XLUA_MODULE_API __declspec(dllexport)
#else
#define XLUA_MODULE_API __attribute__ ((visibility ("default")))
#endif
#ifdef XLUA_LUASOCKET
XLUA_MODULE_API int luaopen_socket_core(lua_State *L);
#endif
#ifdef XLUA_MIME
XLUA_MODULE_API int luaopen_mime_core(lua_State *L);
#endif

static const luaL_Reg xlua_preloaded_modules[] = {
#ifdef XLUA_LUASOCKET
	{"socket.core", luaopen_socket_core},
	{"socket", luaopen_socket_core},
#endif
#ifdef XLUA_MIME
	{"mime.core", luaopen_mime_core},
	{"mime", luaopen_mime_core},
#endif
	{NULL, NULL}
};

static void preload_native_modules(lua_State *L) {
	const luaL_Reg *module;
	/* registry._PRELOAD is package.preload on every supported runtime. */
#if LUA_VERSION_NUM >= 503
	luaL_getsubtable(L, LUA_REGISTRYINDEX, LUA_PRELOAD_TABLE);
#else
	luaL_findtable(L, LUA_REGISTRYINDEX, "_PRELOAD", 4);
#endif
	for (module = xlua_preloaded_modules; module->name != NULL; module++) {
		lua_pushcfunction(L, module->func);
		lua_setfield(L, -2, module->name);
	}
	lua_pop(L, 1);
}
#endif

/*
 * The built-in chunks of a bytecode-only build (CMake XLUA_BYTECODE_ONLY,
 * build/README.md, "Bytecode-only builds"). LuaEnv runs Lua source of its own
 * (init_xlua, xlua.util ...), which this library cannot compile. The build
 * compiles those C# strings with build/xlua_chunkc.c into
 * xlua_builtin_chunks.h, and luaopen_xlua puts a loader for them into the
 * registry, where LuaEnv.LoadBuiltinChunk looks for it. Without the option
 * nothing is registered and C# loads the text, so the export list is the same
 * in every build.
 */
#if defined(XLUA_BYTECODE_ONLY)
typedef struct xlua_builtin_chunk {
	const char *name;       /* LuaEnv's name for it */
	const char *chunkname;  /* the chunk name C# loads the text with */
	uint32_t hash;          /* LuaEnv.BuiltinChunkHash of the text */
	const unsigned char *data;
	size_t size;
} xlua_builtin_chunk;

#include "xlua_builtin_chunks.h"

/* The bytecode loads only in a library whose format matches the one
 * xlua_chunkc wrote (lundump.c's checkHeader); a host compiler of another
 * format fails here rather than at run time. Lua 5.3's format also has
 * sizeof(size_t), unless LUAC_COMPATIBLE_FORMAT leaves it out. */
#if XLUA_BUILTIN_CHUNKS_VERSION_NUM != LUA_VERSION_NUM
#error "xlua_builtin_chunks.h was compiled for another Lua version"
#endif
_Static_assert(sizeof(int) == XLUA_BUILTIN_CHUNKS_SIZEOF_INT, "xlua_builtin_chunks.h: another sizeof(int)");
_Static_assert(sizeof(lua_Integer) == XLUA_BUILTIN_CHUNKS_SIZEOF_INTEGER, "xlua_builtin_chunks.h: another sizeof(lua_Integer)");
_Static_assert(sizeof(lua_Number) == XLUA_BUILTIN_CHUNKS_SIZEOF_NUMBER, "xlua_builtin_chunks.h: another sizeof(lua_Number)");
#if LUA_VERSION_NUM == 503
#if defined(LUAC_COMPATIBLE_FORMAT) && LUAC_COMPATIBLE_FORMAT
#if !XLUA_BUILTIN_CHUNKS_COMPATIBLE_FORMAT
#error "xlua_builtin_chunks.h was compiled without LUAC_COMPATIBLE_FORMAT"
#endif
#else
#if XLUA_BUILTIN_CHUNKS_COMPATIBLE_FORMAT
#error "xlua_builtin_chunks.h was compiled with LUAC_COMPATIBLE_FORMAT"
#endif
_Static_assert(sizeof(size_t) == XLUA_BUILTIN_CHUNKS_SIZEOF_SIZE_T,
               "xlua_builtin_chunks.h: another sizeof(size_t); Lua 5.3 bytecode for a 32-bit target needs LUAC_COMPATIBLE_FORMAT");
#endif
#endif

#define XLUA_BUILTIN_CHUNK_LOADER "xlua.builtin_chunk"

/* registry["xlua.builtin_chunk"](name, hash) -> the loaded chunk, or nil and
 * a message: for a chunk this library does not have, or one compiled from
 * other C# text than the caller's (another hash). */
static int builtin_chunk(lua_State *L) {
	const char *name = luaL_checkstring(L, 1);
	uint32_t hash = (uint32_t)luaL_checkinteger(L, 2);
	const xlua_builtin_chunk *c;
	for (c = xlua_builtin_chunks; c->name != NULL; c++) {
		if (strcmp(c->name, name) != 0) {
			continue;
		}
		if (c->hash != hash) {
			lua_pushnil(L);
			lua_pushfstring(L, "the precompiled chunk '%s' of this bytecode-only library was built from other C# sources "
			                   "than the ones running; build the native library again from the same checkout", name);
			return 2;
		}
		if (luaL_loadbufferx(L, (const char *)c->data, c->size, c->chunkname, "b") != LUA_OK) {
			lua_pushnil(L);
			lua_insert(L, -2);
			return 2;
		}
		return 1;
	}
	lua_pushnil(L);
	lua_pushfstring(L, "this bytecode-only library has no precompiled chunk '%s' (build/README.md, \"Bytecode-only builds\": "
	                   "XLUA_BYTECODE_UTIL, XLUA_BYTECODE_PROFILER, XLUA_BYTECODE_MEMORY)", name);
	return 2;
}
#endif

LUA_API void luaopen_xlua(lua_State *L) {
	luaL_openlibs(L);
#if defined(USING_LUAJIT)
	xlua_set_cstack_check();
#endif
	if (xlua_core_of(L) != NULL) {
		xlua_core_open_coroutines(L);  /* core states: the budget follows coroutine switches */
		/* C# also pushes and allocates outside every call, where a refused allocation
		 * has no protected call to raise in: it reached Lua's panic function, which
		 * reset the stack under C# that was using it (a ForEach action, a nested
		 * push). The allocator grants these too (xlua_core_alloc). */
		xlua_core_of(L)->unprotected = 1;
	}
#if defined(XLUA_LUASOCKET) || defined(XLUA_MIME)
	preload_native_modules(L);
#endif
#if defined(XLUA_BYTECODE_ONLY)
	lua_pushcfunction(L, builtin_chunk);
	lua_setfield(L, LUA_REGISTRYINDEX, XLUA_BUILTIN_CHUNK_LOADER);
#endif

#if LUA_VERSION_NUM >= 503
	luaL_newlib(L, xlualib);
	lua_setglobal(L, "xlua");
#else
	luaL_register(L, "xlua", xlualib);
    lua_pop(L, 1);
#endif
}

