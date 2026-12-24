/*
 *Tencent is pleased to support the open source community by making xLua available.
 *Copyright (C) 2016 THL A29 Limited, a Tencent company. All rights reserved.
 *Licensed under the MIT License (the "License"); you may not use this file except in compliance with the License. You may obtain a copy of the License at
 *http://opensource.org/licenses/MIT
 *Unless required by applicable law or agreed to in writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific language governing permissions and limitations under the License.
*/

/* The native layer that every preset builds (docs/design/core-luascript.md,
 * section 3.1). xlua.c, the C# bridge of the legacy and minimal presets, is
 * built on it. From xlua.c came the GC options, the C# function trampolines
 * with their deferred error and the error handler (push_helper is in
 * xlua_core.h). New here: states with a memory limit and a hash seed
 * (LuaOptions, milestone 2 of the design); the instruction and time limits
 * are in xlua_core_limits.c, LuaScript's sandbox in xlua_core_sandbox.c. */

#define LUA_LIB
#if defined(USING_LUAJIT) && !defined(_GNU_SOURCE)
#define _GNU_SOURCE  /* pthread_getattr_np */
#endif

/* XLUA_AMALGAMATION: the Unity WebGL build compiles all sources as one translation
   unit and has no include paths, so it includes the Lua headers before this file. */
#if !defined(XLUA_AMALGAMATION)
#include "lua.h"
#include "lualib.h"
#include "lauxlib.h"
#endif

#include <stdlib.h>
#include <string.h>
#include <time.h>

#if defined(USING_LUAJIT)
#include "lj_obj.h"
#elif !defined(XLUA_AMALGAMATION)
#include "lstate.h"
#include "ldo.h"
#include "lstring.h"
#endif

#include "xlua_core.h"

#if defined(USING_LUAJIT)  /* cstack_bottom */
#if defined(_WIN32)
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <intrin.h>
#elif defined(__linux__) || defined(__APPLE__)
#include <pthread.h>
#endif
#endif

LUA_API int xlua_core_version(void) {
	return XLUA_CORE_VERSION;
}

/* What this library was built with, as "<runtime>,<option>=<value>,...": C#
 * names it in its errors, and its minimal preset asks whether the library is a
 * minimal one (LuaEnv.RemoveUnsafeLibraries). CMakeLists.txt defines the
 * options; the WebGL plugin (xlua_webgl.cpp) compiles the legacy preset's
 * files itself. */
#if !defined(XLUA_BUILD_INFO)
#define XLUA_BUILD_INFO "preset=unknown"
#endif
#if defined(USING_LUAJIT)
#define XLUA_BUILD_RUNTIME "LuaJIT 2.1"
#else
#define XLUA_BUILD_RUNTIME LUA_RELEASE
#endif
LUA_API const char *xlua_build_info(void) {
	return XLUA_BUILD_RUNTIME "," XLUA_BUILD_INFO;
}

#if !defined(USING_LUAJIT)
/* The allocator of core states (core-luascript.md, section 3.4). Lua passes a
 * type tag, not a size, in osize when ptr is NULL. A growth over the limit is
 * refused, and Lua then runs an emergency collection and asks again; if that
 * fails too it raises "not enough memory", which pcall can catch. While C#
 * runs above the innermost protected entry (or, for LuaEnv, outside every
 * entry), a refusal would raise through managed frames, so the request is
 * granted and remembered as an overdraft instead; the C# function trampoline
 * raises the memory error once C# has returned. A shrink is passed to realloc as Lua's own allocator does
 * (luaL_newstate); a failure leaves the block and the count unchanged. */
void *xlua_core_alloc(void *ud, void *ptr, size_t osize, size_t nsize) {
	xlua_core_t *xc = (xlua_core_t *)ud;
	size_t old = ptr != NULL ? osize : 0;
	void *block;
	if (nsize == 0) {
#if XLUA_CORE_LIMITS
		/* A frame may be one the watchdog is walking (xlua_core_free_frame). */
		if (old == sizeof(CallInfo) && xc->entry_active) {
			xlua_core_free_frame(xc, ptr);
		}
		else
#endif
		{
			free(ptr);
		}
		xc->used -= old;
		return NULL;
	}
	if (nsize > old && xc->limit != 0) {
		size_t budget = xc->limit + xc->reserve;
		if (xc->used > budget || nsize - old > budget - xc->used) {
			if (xc->unprotected == 0) {
				xc->refusals++;
				return NULL;
			}
			xc->overdraft = 1;
			xc->overdrafts++;
		}
	}
	block = realloc(ptr, nsize);
	if (block == NULL) {
		xc->host_oom++;
		return NULL;
	}
	xc->used = xc->used - old + nsize;
	if (xc->used > xc->peak) {
		xc->peak = xc->used;
	}
	return block;
}

/* A limit in bytes as the allocator keeps it: 0 (or less) is unlimited. A
 * 32-bit size_t cannot hold every int64_t; there a larger limit is capped
 * where limit plus the error reserve still fits, which no allocation can
 * reach anyway. */
static size_t to_limit(int64_t bytes) {
#if SIZE_MAX < INT64_MAX
	if (bytes > (int64_t)(SIZE_MAX - XLUA_CORE_ERROR_RESERVE)) {
		return SIZE_MAX - XLUA_CORE_ERROR_RESERVE;
	}
#endif
	return bytes > 0 ? (size_t)bytes : 0;
}

/* After an overdraft, once no managed frame is left above the innermost
 * protected entry (unprotected is back to 0): like Lua's own retry after a
 * refusal, a full collection first, then Lua's memory error if the state is
 * still over the limit. Without the collection, garbage left over the limit
 * by one C# call (a large result a script dropped) would fail every later C#
 * call that allocates, until the GC happened to run. lua_gc does nothing
 * when the collector is already running (a C# finalizer). */
static XLUA_NOINLINE void raise_overdraft(lua_State *L, xlua_core_t *xc) {
	xc->overdraft = 0;
	lua_gc(L, LUA_GCCOLLECT, 0);
	if (xc->limit != 0 && xc->used > xc->limit + xc->reserve) {
		luaD_throw(L, LUA_ERRMEM);
	}
}

#if !defined(XLUA_CORE_ONLY)  /* the C# function trampolines' check */
static void check_overdraft(lua_State *L, xlua_core_t *xc) {
	if (xc->overdraft && xc->unprotected == 0) {
		raise_overdraft(L, xc);  /* rare: out of line, so the trampolines stay small */
	}
}
#endif

#if defined(XLUA_SANDBOX)
/* The sandbox calls it after its resolver returned, always with 'unprotected'
 * back to 0: the resolver runs inside an entry. */
void xlua_core_check_overdraft(lua_State *L, xlua_core_t *xc) {
	if (xc->overdraft) {
		raise_overdraft(L, xc);
	}
}

/* ------------------------------------------------------------------------
 * LuaScript's host functions (LuaScript.Register; core-luascript.md,
 * sections 2.8 and 3.7, milestone 7). Every registered function is a closure
 * of xlua_core_trampoline with its id as upvalue 1. The trampoline copies the
 * arguments into xlua_value records without raising, calls the process-wide
 * C# dispatcher, and only after C# has returned raises a stop, an overdraft,
 * the error C# reported, or pushes the results: no Lua error ever crosses a
 * managed frame. Here and not in xlua_core_sandbox.c because it runs on every
 * call from Lua to C#: xlua_core.c is in XLUA_HOT_FILES (-O3).
 * ------------------------------------------------------------------------ */

static xlua_core_dispatch g_dispatch = NULL;

char xlua_core_hosterr_key = 0;

/* The C# dispatcher of every state's host functions. Set once, before the
 * first host function runs. */
LUA_API void xlua_core_set_dispatcher(xlua_core_dispatch fn) {
	g_dispatch = fn;
}

/* Argument idx as an xlua_value: no allocation, no error. Strings are LUA_TSTRING
 * values only (numbers are not converted); a buffer (milestone 10) is its bytes
 * and length, borrowed like a string: unlike in xlua_core_call, u.s points at
 * the data instead of carrying a handle. Tables, functions and other values
 * carry their stack index, which LuaCall.GetTable, GetFunction and GetCoroutine turn into
 * handles (XLUA_HANDLE_REF). */
static void read_arg(lua_State *L, int idx, xlua_value *v) {
	size_t len;
#if defined(XLUA_BUFFER)
	void *data;
#endif
	v->len = 0;
	v->u.i = 0;
	switch (lua_type(L, idx)) {
	case LUA_TNIL:
		v->type = XLUA_T_NIL;
		break;
	case LUA_TBOOLEAN:
		v->type = XLUA_T_BOOL;
		v->u.i = lua_toboolean(L, idx);
		break;
	case LUA_TNUMBER:
		if (lua_isinteger(L, idx)) {
			v->type = XLUA_T_INT;
			v->u.i = (int64_t)lua_tointeger(L, idx);
		}
		else {
			v->type = XLUA_T_NUM;
			v->u.n = (double)lua_tonumber(L, idx);
		}
		break;
	case LUA_TSTRING:
		v->type = XLUA_T_STR;
		v->u.s = lua_tolstring(L, idx, &len);
		/* a string of 2 GB or more: its first 2 GB, which no memory limit lets a script make anyway */
		v->len = len > (size_t)INT32_MAX ? INT32_MAX : (int32_t)len;
		break;
	case LUA_TTABLE:
		v->type = XLUA_T_TABLE;
		v->u.i = idx;
		break;
	case LUA_TFUNCTION:
		v->type = XLUA_T_FUNC;
		v->u.i = idx;
		break;
	case LUA_TTHREAD:  /* LuaCall.GetCoroutine (milestone 9) */
		v->type = XLUA_T_THREAD;
		v->u.i = idx;
		break;
	default:
#if defined(XLUA_BUFFER)
		data = xlua_core_buffer_at(L, idx, &len);  /* two stack slots: the trampoline has LUA_MINSTACK */
		if (data != NULL) {
			v->type = XLUA_T_BUFFER;
			v->u.s = (const char *)data;
			v->len = (int32_t)len;  /* at most XLUA_BUFFER_MAX */
			break;
		}
#endif
		v->type = XLUA_T_OTHER;
		v->u.i = idx;
		break;
	}
}

/* Raises the error C# reported (f->status), with no managed frame left. The
 * arguments are the only values on the stack, so that luaL_typeerror sees
 * "no value" for an argument the call did not pass. An error of
 * XLUA_FRAME_ERROR or _ERROR_WHERE is kept in the registry, so that
 * xlua_core_call can tell C# the error is the host function's
 * (XLUA_CALLF_HOST_ERROR). */
static XLUA_NOINLINE int raise_frame_error(lua_State *L, const xlua_core_frame *f) {
	lua_settop(L, f->nargs);
	switch (f->status) {
	case XLUA_FRAME_ARGERROR:
		return luaL_argerror(L, f->error_arg, f->error != NULL ? f->error : "?");
	case XLUA_FRAME_TYPEERROR:
		if (f->error_arg < 1 || f->error_arg > f->nargs) {
			/* An argument the call did not pass (LuaCall.GetLong(30) on a call
			 * with two): luaL_typeerror would read it, and past the frame's
			 * LUA_MINSTACK slots that index is outside the stack (Lua's API
			 * check "unacceptable index"; 0 and below are no argument). The
			 * message is the same. */
			return luaL_argerror(L, f->error_arg,
			                     lua_pushfstring(L, "%s expected, got no value", f->error != NULL ? f->error : "?"));
		}
		return luaL_typeerror(L, f->error_arg, f->error != NULL ? f->error : "?");
	case XLUA_FRAME_MEMERR:
		luaD_throw(L, LUA_ERRMEM);  /* as Lua raises it: no message handler */
		return 0;
	case XLUA_FRAME_ERROR_WHERE:
		luaL_where(L, 1);
		lua_pushlstring(L, f->error, f->error != NULL && f->error_len > 0 ? (size_t)f->error_len : 0);
		lua_concat(L, 2);
		break;
	case XLUA_FRAME_ERROR:
		lua_pushlstring(L, f->error, f->error != NULL && f->error_len > 0 ? (size_t)f->error_len : 0);
		break;
	default:
		return luaL_error(L, "host function: invalid frame status %d", (int)f->status);
	}
	lua_pushvalue(L, -1);
	lua_rawsetp(L, LUA_REGISTRYINDEX, &xlua_core_hosterr_key);  /* an existing key: no allocation */
	return lua_error(L);
}

int xlua_core_trampoline(lua_State *L) {
	xlua_core_t *xc = xlua_core_of(L);
	xlua_value inline_args[XLUA_FRAME_INLINE], results[XLUA_FRAME_INLINE];
	xlua_value *args = inline_args;
	xlua_core_frame f;
	lua_State *outer;
	int32_t id = (int32_t)lua_tointeger(L, lua_upvalueindex(1));
	int n = lua_gettop(L), i;
	if (id <= 0 || g_dispatch == NULL) {
		return luaL_error(L, "attempt to call a host function that was unregistered");
	}
	if (n > XLUA_FRAME_INLINE) {  /* before C# runs, a memory error may still be raised */
		args = (xlua_value *)lua_newuserdatauv(L, (size_t)n * sizeof(xlua_value), 0);
	}
	for (i = 0; i < n; i++) {
		read_arg(L, i + 1, &args[i]);
	}
	f.args = args;
	f.L = L;
	f.results = results;
	f.error = NULL;
	f.nargs = n;
	f.results_cap = XLUA_FRAME_INLINE;
	f.nresults = 0;
	f.status = XLUA_FRAME_RETURN;
	f.error_len = 0;
	f.error_arg = 0;
	f.yieldable = lua_isyieldable(L);
	f.id = (int32_t)(++xc->frames & 0x7fffffffu);
	outer = xc->callback_L;
	xc->callback_L = L;
	xc->unprotected++;  /* C# runs: no refusal now (xlua_core_alloc) */
	g_dispatch(xc->host, id, &f);
	xc->unprotected--;
	xc->callback_L = outer;
	/* No managed frame is left: raising is safe from here on. */
#if XLUA_CORE_LIMITS
	if (xc->entry_active) {
		xlua_core_check_stop(L, xc);
	}
#endif
	if (xc->overdraft) {
		raise_overdraft(L, xc);
	}
	if (f.status > XLUA_FRAME_YIELD) {
		return raise_frame_error(L, &f);
	}
	if (f.nresults < 0 || f.nresults > f.results_cap) {
		return luaL_error(L, "host function: invalid result count %d", (int)f.nresults);
	}
	luaL_checkstack(L, f.nresults + 3, "too many results");  /* + 3 for xlua_core_push_value */
	for (i = 0; i < f.nresults; i++) {
		/* A table, function or buffer is a handle the host keeps: the value itself is returned. */
		int pushed = xlua_core_push_value(L, &f.results[i]);
		if (pushed <= 0) {
			return luaL_error(L, pushed == 0 ? "host function: result %d is not a valid handle (type %d)"
			                                 : "host function: result %d cannot be returned (type %d)", i + 1, (int)f.results[i].type);
		}
	}
	if (f.status == XLUA_FRAME_YIELD) {
		return lua_yield(L, f.nresults);
	}
	return f.nresults;
}
#endif
#endif

#if LUA_VERSION_NUM == 504 && !defined(USING_LUAJIT)
/* luai_makeseed for Lua 5.4 (build/xlua_luahooks.h, through the luaconf.h.in
 * hook): the configured seed of a core state, otherwise upstream's mix of the
 * time and a few addresses (lstate.c:58-80 in 5.4.9, copied with its
 * comments' intent). lua_newstate sets the allocator before it asks for the
 * seed (lstate.c:383-388), so the core state is known here. */
unsigned int xlua_core_makeseed(lua_State *L) {
	xlua_core_t *xc = xlua_core_of(L);
	char buff[3 * sizeof(size_t)];
	unsigned int h;
	size_t t;
	if (xc != NULL && xc->has_seed) {
		return xc->seed;
	}
	h = (unsigned int)time(NULL);
	t = (size_t)L;  /* heap variable */
	memcpy(buff, &t, sizeof(t));
	t = (size_t)&h;  /* local variable */
	memcpy(buff + sizeof(t), &t, sizeof(t));
	t = (size_t)&lua_newstate;  /* public function */
	memcpy(buff + 2 * sizeof(t), &t, sizeof(t));
	return luaS_hash(buff, sizeof(buff), h);
}
#endif

/* A new state with the core allocator and, where the Lua version allows,
 * the configured hash seed: Lua 5.5 takes it in lua_newstate, Lua 5.4 gets it
 * through luai_makeseed. Nothing is opened; the caller opens the libraries
 * (LuaEnv does what it does for luaL_newstate). The core struct itself is
 * allocated first, through the same allocator and limit, so a limit too
 * small for a state fails cleanly. Returns NULL and sets *status to
 * XLUA_ERRMEM, or to XLUA_ERRCONFIG when this build cannot honour an option:
 * LuaJIT has no core allocator, and Lua 5.3 (or a 5.4 build without the
 * luaconf.h hook) cannot take a seed. */
LUA_API lua_State *xlua_core_newstate(const xlua_core_config *cfg, int32_t *status) {
#if defined(USING_LUAJIT)
	lua_State *L;
	if (cfg->memory_limit != 0 || cfg->has_seed) {
		*status = XLUA_ERRCONFIG;
		return NULL;
	}
	L = luaL_newstate();
	*status = L != NULL ? XLUA_OK : XLUA_ERRMEM;
	return L;
#else
	xlua_core_t boot, *xc;
	lua_State *L;
#if LUA_VERSION_NUM < 504 || (LUA_VERSION_NUM == 504 && !defined(XLUA_LUA_HOOKS))
	if (cfg->has_seed) {
		*status = XLUA_ERRCONFIG;
		return NULL;
	}
#endif
	memset(&boot, 0, sizeof(boot));
	boot.limit = to_limit(cfg->memory_limit);
	boot.seed = cfg->seed;
	boot.has_seed = cfg->has_seed != 0;
	xc = (xlua_core_t *)xlua_core_alloc(&boot, NULL, 0, sizeof(xlua_core_t));
	if (xc == NULL) {
		*status = XLUA_ERRMEM;
		return NULL;
	}
	*xc = boot;
#if LUA_VERSION_NUM >= 505
	L = lua_newstate(xlua_core_alloc, xc, xc->has_seed ? xc->seed : luaL_makeseed(NULL));
#else
	L = lua_newstate(xlua_core_alloc, xc);
#endif
	if (L == NULL) {
		free(xc);
		*status = XLUA_ERRMEM;
		return NULL;
	}
	*status = XLUA_OK;
	return L;
#endif
}

/* Closes any state; for a core state also frees the core struct, after
 * lua_close has returned every block through the allocator. */
LUA_API void xlua_core_close(lua_State *L) {
	xlua_core_t *xc = xlua_core_of(L);
	lua_close(L);
	free(xc);
}

/* Returns 0 for a state without the core allocator. A limit below the
 * current use makes the next growth fail. */
LUA_API int xlua_core_set_memory_limit(lua_State *L, int64_t bytes) {
	xlua_core_t *xc = xlua_core_of(L);
	if (xc == NULL) {
		return 0;
	}
#if !defined(USING_LUAJIT)
	xc->limit = to_limit(bytes);
#else
	(void)bytes;
#endif
	return 1;
}

/* Fills *out and returns 1 for a core state; returns 0 and zeroes *out for
 * any other state. */
LUA_API int xlua_core_get_stats(lua_State *L, xlua_core_stats *out) {
	xlua_core_t *xc = xlua_core_of(L);
	memset(out, 0, sizeof(*out));
	if (xc == NULL) {
		return 0;
	}
	out->memory_used = (int64_t)xc->used;
	out->memory_peak = (int64_t)xc->peak;
	out->memory_limit = (int64_t)xc->limit;
	out->refusals = xc->refusals;
	out->overdrafts = xc->overdrafts;
	out->host_oom = xc->host_oom;
	out->instructions = xc->last_instructions;
#if XLUA_CORE_LIMITS
	out->stop_reason = xc->depth > 0 && xc->entry_active ? xc->stop : xc->last_stop;
#else
	out->stop_reason = 0;
#endif
	out->instruction_limit = xc->instruction_limit;
	out->time_limit_ns = xc->time_limit_ns;
	return 1;
}

static int managed_gc(lua_State *L, int what, int data) {
#if LUA_VERSION_NUM >= 505
    switch (what) {
        case 5: /* managed LUA_GCSTEP: Lua 5.5 takes size_t bytes */
            return lua_gc(L, LUA_GCSTEP, (size_t)data * 1024u);
        case 6: /* managed LUA_GCSETPAUSE */
            return lua_gc(L, LUA_GCPARAM, LUA_GCPPAUSE, data);
        case 7: /* managed LUA_GCSETSTEPMUL */
            return lua_gc(L, LUA_GCPARAM, LUA_GCPSTEPMUL, data);
        case 9: /* Lua 5.3/5.4 LUA_GCISRUNNING */
            return lua_gc(L, LUA_GCISRUNNING);
        default:
            return (what >= 0 && what <= 4) ? lua_gc(L, what) : -1;
    }
#elif LUA_VERSION_NUM == 504
    /* Lua 5.4's lua_gc is variadic: LUA_GCGEN (10) reads two ints and
     * LUA_GCINC (11) three. The ones C# cannot pass are 0, "leave unchanged";
     * other operations ignore the extra arguments. */
    return lua_gc(L, what, data, 0, 0);
#else
    return lua_gc(L, what, data);
#endif
}

/* Keep the managed GC operation numbers and KB step units across runtimes. The
 * finalizers that a collection from C# runs keep the memory limit: Lua calls
 * each in a protected call of its own, where a refusal can raise. */
LUA_API int xlua_gc(lua_State *L, int what, int data) {
	xlua_core_t *xc = xlua_core_of(L);
	int unprotected, overdraft, ret;
	if (xc == NULL) {
		return managed_gc(L, what, data);
	}
	unprotected = xc->unprotected;
	overdraft = xc->overdraft;
	xc->unprotected = 0;
	xc->overdraft = 0;
	ret = managed_gc(L, what, data);
	xc->unprotected = unprotected;
	xc->overdraft = overdraft;
	return ret;
}

/* The rest is for the C# bridge (xlua.c), which the core preset does not
 * build: LuaScript has its own message handler and, from milestone 7, its
 * own trampoline (xlua_core_sandbox.c). */
#if !defined(XLUA_CORE_ONLY)

/* The error handler of the C# side's protected calls (LuaEnv.DoString,
 * LuaFunction.Call): the message with the global debug.traceback. In a core
 * state the limit is raised by XLUA_CORE_ERROR_RESERVE meanwhile, so an error
 * near the limit still gets its traceback; if the traceback itself fails, the
 * protected entry restores the reserve. */
LUA_API int errorfunc(lua_State *L) {
	xlua_core_t *xc = xlua_core_of(L);
	size_t reserve = 0;
	if (xc != NULL) {
		reserve = xc->reserve;
		xc->reserve = XLUA_CORE_ERROR_RESERVE;
	}
	lua_getglobal(L, "debug");
	if (lua_istable(L, -1)) {
		lua_getfield(L, -1, "traceback");
	}
	else {
		lua_pushnil(L);
	}
	lua_remove(L, -2);
	if (lua_isfunction(L, -1)) {
		lua_pushvalue(L, 1);
		lua_pushnumber(L, 2);
		lua_call(L, 2, 1);
	}
	else {
		/* A script replaced debug or debug.traceback. Indexing it raised in
		 * the handler: every error became "error in error handling", and on
		 * LuaJIT, where a protected call inside the handler (a hook) resets
		 * that state, the handler re-entered itself until the C stack
		 * overflowed (found by Test/Fuzz/fuzz_bridge.c). debug.traceback's
		 * own result instead: the message with the traceback, a value that is
		 * not a string unchanged. */
		const char *msg = lua_tostring(L, 1);
		lua_pop(L, 1);
		if (msg == NULL && !lua_isnoneornil(L, 1)) {
			lua_pushvalue(L, 1);
		}
		else {
			luaL_traceback(L, L, msg, 1);
		}
	}
	if (xc != NULL) {
		xc->reserve = reserve;
	}
    return 1;
}

LUA_API int get_error_func_ref(lua_State *L) {
	lua_pushcclosure(L, errorfunc, 0);
	return luaL_ref(L, LUA_REGISTRYINDEX);
}

#if defined(USING_LUAJIT)
/* LuaJIT has no limit on nested C calls: a recursion Lua -> C# -> lua_pcall
 * -> Lua -> C# ... ran until the C stack overflowed (SIGSEGV at about 10,240
 * levels on an 8 MB stack, docs/research/crash-inventory.md item 7). PUC Lua
 * stops it at LUAI_MAXCCALLS (200) nested C calls with "C stack overflow":
 * with the outermost call from C#, the 199th C# function's call into Lua
 * fails. The trampolines count the C# functions running on this thread and
 * raise the same error when a 200th would start, so a script gets the error
 * at the same depth on every Lua version. Per thread, as the C stack is;
 * LuaJIT runs coroutines on the caller's C stack. A Lua error that crossed a
 * trampoline without returning through it would leave the count high, but
 * that is undefined behaviour already (a raising API call inside C#, such as
 * a failed allocation: crash-inventory.md item 17). */
#define XLUA_CSHARP_MAX_DEPTH 199
#if defined(__cplusplus)
#define XLUA_THREAD_LOCAL thread_local
#elif defined(_MSC_VER)
#define XLUA_THREAD_LOCAL __declspec(thread)
#else
#define XLUA_THREAD_LOCAL _Thread_local
#endif
static XLUA_THREAD_LOCAL int csharp_depth;

/* LuaJIT does not count its own nested C calls either: a function that
 * string.gsub, table.sort or a metamethod calls, or that runs in a coroutine,
 * and that does the same again, ran until the C stack overflowed. Lua's own
 * stack limit came first only for functions with a small C frame, and only on
 * a stack of 8 MB. LuaJIT calls cstack_check through a pointer
 * (LUA_PATCHES.md) where C calls Lua and where a coroutine is created. It
 * raises the error of PUC Lua when less than XLUA_CSTACK_MARGIN of the
 * thread's stack is left: a limit on the count, as PUC Lua's, would stop
 * recursions that work. Half of the margin is for the message handler. A target
 * without a way to ask for the stack's bounds has no check, nor has a stack
 * that is not the thread's own, except a fiber's on Windows.
 *
 * Coroutines in each other take only 81 bytes per level, and each level of the
 * error adds its position to the message: 100,000 levels filled 5.8 GB. They
 * stop at XLUA_COROUTINE_CSTACK since the main thread resumed the first. */
#define XLUA_CSTACK_MARGIN (128 * 1024)
#define XLUA_COROUTINE_CSTACK (1024 * 1024)
#if defined(_MSC_VER)
#define cstack_here() ((char *)_AddressOfReturnAddress())
#else
#define cstack_here() ((char *)__builtin_frame_address(0))
#endif

/* The lowest address of this thread's stack, and the size of the stack. Windows
 * gives them for the fiber that runs, and only there a size of 0 can mean a stack
 * the host switched to without telling Windows. */
static char *cstack_bottom(size_t *size) {
	char *bottom = NULL;
	*size = 0;
#if defined(_WIN32)
	NT_TIB *tib = (NT_TIB *)NtCurrentTeb();
	char *here = cstack_here();
	MEMORY_BASIC_INFORMATION info;
	if ((char *)tib->StackLimit <= here && here < (char *)tib->StackBase && VirtualQuery(here, &info, sizeof(info)) != 0) {
		bottom = (char *)info.AllocationBase;
		*size = (size_t)((char *)tib->StackBase - bottom);
	}
#elif defined(__APPLE__)
	*size = pthread_get_stacksize_np(pthread_self());
	bottom = (char *)pthread_get_stackaddr_np(pthread_self()) - *size;
#elif defined(__GLIBC__) || defined(__ANDROID__)
	pthread_attr_t attr;
	void *address = NULL;
	if (pthread_getattr_np(pthread_self(), &attr) == 0) {
		if (pthread_attr_getstack(&attr, &address, size) == 0) {
			bottom = (char *)address;
		}
		pthread_attr_destroy(&attr);
	}
#endif
	return bottom;
}

/* Defined in LuaJIT's lj_api.c. resumed is the C frame in which the main thread
 * runs or resumed a coroutine, where a coroutine is created, else NULL. */
XLUA_INTERNAL void (*xlua_cstack_check)(lua_State *L, void *resumed);

/* Whether to ask for the bounds again on another stack: elsewhere they are always
 * the thread's own, and asking is slow on Linux. */
#if defined(_WIN32)
#define CSTACK_FOLLOWS 1
#else
#define CSTACK_FOLLOWS 0
#endif

/* This thread's stack: its lowest address, its size and the part of it to keep. A
 * margin of 0 means not known yet: cstack_check then always calls cstack_low. */
static XLUA_THREAD_LOCAL struct {
	uintptr_t bottom;
	size_t size, margin;
} cstack;

static XLUA_NOINLINE void cstack_low(lua_State *L, size_t left) {
	if (cstack.margin == 0 || (CSTACK_FOLLOWS && left >= cstack.size)) {
		cstack.bottom = (uintptr_t)cstack_bottom(&cstack.size);
		cstack.margin = cstack.size / 4 < XLUA_CSTACK_MARGIN ? cstack.size / 4 + !CSTACK_FOLLOWS : XLUA_CSTACK_MARGIN;
		return;  /* the next call checks */
	}
	/* Else not on the thread's own stack: the host runs Lua on one it switched to,
	 * such as a fiber's outside Windows, whose bounds nobody gives. */
	if (left < cstack.size && (lua_status(L) != LUA_ERRERR || left < cstack.margin / 2)) {
		luaL_error(L, "C stack overflow");
	}
}

static void cstack_check(lua_State *L, void *resumed) {
	uintptr_t here = (uintptr_t)cstack_here();
	size_t left = (size_t)(here - cstack.bottom);  /* huge below the stack */
	if (left - cstack.margin >= cstack.size - cstack.margin) {
		cstack_low(L, left);
	}
	else if ((uintptr_t)resumed > here + XLUA_COROUTINE_CSTACK && (uintptr_t)resumed - cstack.bottom < cstack.size) {
		luaL_error(L, "C stack overflow");
	}
}

void xlua_set_cstack_check(void) {
	if (xlua_cstack_check == NULL) {  /* another thread may read it */
		xlua_cstack_check = cstack_check;
	}
}
#endif

#if !defined(USING_LUAJIT)
#if LUA_VERSION_NUM < 504
#define mainthread(g) ((g)->mainthread)
#define getCcalls(L) ((L)->nCcalls)
#define with_ccalls(L, n) (n)
typedef unsigned short c_calls;
#else
#if LUA_VERSION_NUM == 504
#define mainthread(g) ((g)->mainthread)
#endif
#define with_ccalls(L, n) (((L)->nCcalls & 0xffff0000u) | (n))  /* the upper half counts non-yieldable calls */
typedef l_uint32 c_calls;
#endif

/* C# calls Lua on the main thread, also from a C# function that a coroutine
 * called. Lua counts nested C calls per thread, and the main thread's count
 * stands where the coroutine was resumed: each round of coroutine, C# and
 * main thread started again there, and LUAI_MAXCCALLS did not end the
 * recursion before the C stack overflowed. While the C# function runs, the
 * main thread takes over the coroutine's count. Returns the main thread's own
 * for managed_leave. */
static c_calls carry_c_calls(lua_State *L) {
	lua_State *main = mainthread(G(L));
	c_calls own = main->nCcalls;
	if (L != main && getCcalls(L) > getCcalls(main)) {
		main->nCcalls = (c_calls)with_ccalls(main, getCcalls(L));
	}
	return own;
}
#else
typedef int c_calls;
#endif

/* Around the call of a C# function: in a core state, a managed frame is now
 * on the C stack, so the allocator must not refuse (see xlua_core_alloc). On
 * LuaJIT, counts the nesting instead and refuses a call too deep. */
static xlua_core_t *managed_enter(lua_State *L, c_calls *outer) {
	xlua_core_t *xc = xlua_core_of(L);
#if !defined(USING_LUAJIT)
	*outer = carry_c_calls(L);
	if (xc != NULL) {
		xc->unprotected++;
	}
#else
	*outer = 0;
	if (csharp_depth >= XLUA_CSHARP_MAX_DEPTH) {
		luaL_error(L, "C stack overflow");
	}
	csharp_depth++;
#endif
	return xc;
}

/* After the C# function has returned: raises the memory error of an
 * overdraft, unless more managed frames are still on the stack. */
static void managed_leave(lua_State *L, xlua_core_t *xc, c_calls outer) {
#if !defined(USING_LUAJIT)
	mainthread(G(L))->nCcalls = outer;
	if (xc != NULL) {
		xc->unprotected--;
		check_overdraft(L, xc);
	}
#else
	(void)L;
	(void)xc;
	(void)outer;
	csharp_depth--;
#endif
}

/* Raises the error a C# function recorded. debug.setupvalue can set the flag
 * (upvalue 2) of a function that pushed no error object: with an empty stack
 * lua_error has no value to raise, which Lua's API checks abort on. */
static int raise_recorded_error(lua_State *L) {
	if (lua_gettop(L) == 0) {
		return luaL_error(L, "invalid c# function: the error flag is set without an error object");
	}
	return lua_error(L);
}

/* The first two upvalues of the running trampoline: the C# function, NULL when
 * debug.setupvalue put another value there, and whether C# recorded an error.
 * Every call of a C# function reads them. PUC Lua reads its closure, which the
 * API would look up for each (about 60 instructions of 900 to 1,700); the
 * closure stays while its function runs. The C# function has no upvalues.
 * lua_tocfunction also answers for a C closure, which would run with the
 * trampoline's upvalues, and the trampoline itself until the C stack ends. */
#if defined(USING_LUAJIT)
static lua_CFunction trampoline_function(lua_State *L) {
	cTValue *fn = &curr_func(L)->c.upvalue[0];
	return tvisfunc(fn) && funcV(fn)->c.nupvalues == 0 ? lua_tocfunction(L, lua_upvalueindex(1)) : NULL;
}

#define trampoline_error(L) lua_toboolean(L, lua_upvalueindex(2))
#else
static lua_CFunction trampoline_function(lua_State *L) {
	const TValue *fn = &running_closure(L)->upvalue[0];
	return ttislcf(fn) ? fvalue(fn) : NULL;
}

#define trampoline_error(L) (!l_isfalse(&running_closure(L)->upvalue[1]))
#endif

/* C# functions (lua_CSFunction) are called through a trampoline closure. C#
 * cannot raise a Lua error: a longjmp through managed frames is undefined
 * behaviour. It records the error instead (xlua_csharp_str_error,
 * xlua_csharp_error set upvalue 2 to true and push the message) and returns;
 * the trampoline raises the error once the managed frames are gone. A memory
 * error from an overdraft (xlua_core_alloc) wins over the recorded error;
 * the flag is reset first either way. */
static int csharp_function_wrap(lua_State *L) {
	lua_CFunction fn = trampoline_function(L);
	xlua_core_t *xc;
	c_calls outer;
	int ret;
	/* debug.setupvalue can replace the C function with any value. */
	if (fn == NULL) {
		return luaL_error(L, "invalid c# function: upvalue 1 is not a C function");
	}
	xc = managed_enter(L, &outer);
    ret = fn(L);

    if (trampoline_error(L))
    {
        lua_pushboolean(L, 0);
        lua_replace(L, lua_upvalueindex(2));
        managed_leave(L, xc, outer);
        return raise_recorded_error(L);
    }
    managed_leave(L, xc, outer);

#if defined(USING_LUAJIT)
	if (lua_gethook(L)) {
		xlua_profiler_return(L);  /* LuaJIT reports no return of a C function */
	}
#endif

    return ret;
}

LUA_API void xlua_push_csharp_function(lua_State* L, lua_CFunction fn, int n)
{
    lua_pushcfunction(L, fn);
	if (n > 0) {
		lua_insert(L, -1 - n);
	}
	lua_pushboolean(L, 0);
	if (n > 0) {
		lua_insert(L, -1 - n);
	}
    lua_pushcclosure(L, csharp_function_wrap, 2 + (n > 0 ? n : 0));
}

/* GEN_CODE_MINIMIZE: one process-wide C# dispatcher for every generated
 * wrapper, called with the wrapper id kept in upvalue 1. */
typedef int (*lua_CSWrapperCaller) (lua_State *L, int wrapperid, int top);

static lua_CSWrapperCaller g_csharp_wrapper_caller = NULL;

LUA_API void xlua_set_csharp_wrapper_caller(lua_CSWrapperCaller wrapper_caller)
{
	g_csharp_wrapper_caller = wrapper_caller;
}

static int csharp_function_wrapper_wrapper(lua_State *L) {
    int ret = 0;
	xlua_core_t *xc;
	c_calls outer;

	if (g_csharp_wrapper_caller == NULL) {
		return luaL_error(L, "g_csharp_wrapper_caller not set");
	}

	xc = managed_enter(L, &outer);
	ret = g_csharp_wrapper_caller(L, (int)lua_tointeger(L, lua_upvalueindex(1)), lua_gettop(L));

    if (trampoline_error(L))
    {
        lua_pushboolean(L, 0);
        lua_replace(L, lua_upvalueindex(2));
        managed_leave(L, xc, outer);
        return raise_recorded_error(L);
    }
    managed_leave(L, xc, outer);

#if defined(USING_LUAJIT)
	if (lua_gethook(L)) {
		xlua_profiler_return(L);  /* LuaJIT reports no return of a C function */
	}
#endif

    return ret;
}

LUA_API void xlua_push_csharp_wrapper(lua_State* L, int wrapperid)
{
	lua_pushinteger(L, wrapperid);
	lua_pushboolean(L, 0);
    lua_pushcclosure(L, csharp_function_wrapper_wrapper, 2);
}

#if !defined(USING_LUAJIT)
/* For the xlua.sethook profiler (xlua.c): PUC Lua reports the trampolines'
 * returns, and the profiler marks them as those of C# functions. */
int xlua_is_csharp_trampoline(lua_CFunction fn) {
	return fn == csharp_function_wrap || fn == csharp_function_wrapper_wrapper;
}
#endif

/* The C# function's own upvalues start after the trampoline's two. */
LUALIB_API int xlua_upvalueindex(int n) {
	return lua_upvalueindex(2 + n);
}

/* A C function has room for LUA_MINSTACK values besides its arguments. C# that
 * fails in the middle of a conversion leaves its values on the stack, one or more
 * for each nested table, up to the last slot. The call is over, so they go; the
 * error object on the top stays when there is one. */
static void make_room_for_error(lua_State *L, int has_error) {
	if (lua_gettop(L) > LUA_MINSTACK - 2) {
		if (has_error) {
			lua_replace(L, LUA_MINSTACK - 2);
		}
		lua_settop(L, LUA_MINSTACK - 2);
	}
}

LUALIB_API int xlua_csharp_str_error(lua_State* L, const char* msg)
{
    make_room_for_error(L, 0);
    lua_pushboolean(L, 1);
    lua_replace(L, lua_upvalueindex(2));
    lua_pushstring(L, msg);
    return 1;
}

LUALIB_API int xlua_csharp_error(lua_State* L)
{
    make_room_for_error(L, 1);
    lua_pushboolean(L, 1);
    lua_replace(L, lua_upvalueindex(2));
    return 1;
}

#endif /* !XLUA_CORE_ONLY */
