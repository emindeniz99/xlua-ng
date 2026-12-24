/* The types of a small game, registered as the C# side registers them, so that the
 * fast paths of build/xlua.c run without C#: the member lookup, the fields of packed
 * structs (xlua_struct_fields) and Unity's vector maths (xlua_struct_maths). Used by
 * Test/Fuzz/fuzz_fast.c and Test/Native/alloc_failures.c, on every runtime.
 *
 * Globals after fast_open: T.V2, T.V3, T.V4 (structs of floats; V4 is also the
 * Quaternion), T.K (one field of each kind, at odd offsets) and T.O (a C# object
 * whose base type is T.B), each {meta =, methods =, getters =,
 * setters =, class =, id =}, and X, the calls that C# makes.
 *
 * The functions in place of C# run inside xLua's trampolines and report errors as C#
 * does. An allocation in them does not fail (fast_managed): on a device that is a
 * memory error raised through managed frames, which nothing here can judge
 * (docs/research/crash-inventory.md, item 17). */
#ifndef XLUA_FAST_PATHS_H
#define XLUA_FAST_PATHS_H

#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "lua.h"
#include "lauxlib.h"
#include "lualib.h"

#if LUA_VERSION_NUM == 501
#define lua_rawlen lua_objlen
#endif

LUA_API void luaopen_xlua(lua_State *L);
LUALIB_API int luaopen_i64lib(lua_State *L);
LUA_API void *xlua_tag(void);
LUA_API void *xlua_gl(lua_State *L);
LUA_API int xlua_toself(lua_State *L, int safe, void **gl);
LUA_API int xlua_to_values(lua_State *L, int convs, void **gl, int *self, int64_t *a, int64_t *b, int64_t *c);
LUA_API void *xlua_pushstruct_checked(lua_State *L, unsigned int size, int meta_ref);
LUA_API void xlua_pushcsobj_checked(lua_State *L, int key, int meta_ref, int need_cache, int cache_ref);
LUA_API int xlua_tryget_cachedud_checked(lua_State *L, int key, int cache_ref);
LUA_API void *xlua_tostructbuffer(lua_State *L, int idx, int type_id);
LUA_API int xlua_gettypeid(lua_State *L, int idx);
LUA_API void *xlua_struct_probe(lua_State *L, unsigned int size);
LUA_API int xlua_struct_fields(lua_State *L, const char *fields);
LUA_API void xlua_struct_maths(lua_State *L, int idx, const char *list);
LUA_API void xlua_push_csharp_function(lua_State *L, lua_CFunction fn, int n);
LUALIB_API int xlua_upvalueindex(int n);
LUALIB_API int xlua_csharp_str_error(lua_State *L, const char *msg);
LUA_API int gen_obj_indexer(lua_State *L);
LUA_API int gen_obj_newindexer(lua_State *L);
LUA_API int gen_cls_indexer(lua_State *L);
LUA_API int gen_cls_newindexer(lua_State *L);
LUA_API int get_error_func_ref(lua_State *L);
LUA_API int xlua_call_values(lua_State *L, int error_func_ref, int func_ref, int convs,
                             int64_t a, int64_t b, int64_t c, int64_t *value, int *valid);
LUA_API int xlua_method_prepare(lua_State *L, int error_func_ref, int ref, int *type);
LUA_API int xlua_getref_getfield(lua_State *L, int ref, const char *key, int len, int *top);
LUA_API int xlua_getref_setfield(lua_State *L, int ref, const char *key, int len, int *top);

/* ---- the allocator ---- */

/* The allocations that fail: fast_fail_count of them, from the fast_fail_at-th
 * on (1 is the next one; 0 is none). PUC Lua collects and asks again after a
 * failure, so one failure alone makes no memory error there. */
static long fast_fail_at, fast_fail_count;
static long fast_allocs;   /* those that could have failed since fast_arm */
static int fast_managed;   /* "C#" runs */
static size_t fast_used;
static lua_Alloc fast_real; /* LuaJIT's allocator: its objects must lie below 2^47 */
static void *fast_real_ud;

static void *fast_alloc(void *ud, void *ptr, size_t osize, size_t nsize) {
    size_t old = ptr != NULL ? osize : 0;
    void *block;
    (void)ud;
    if (nsize > old && fast_managed == 0) {
        fast_allocs++;
        if (fast_fail_at != 0 && fast_allocs >= fast_fail_at && fast_allocs - fast_fail_at < fast_fail_count) {
            return NULL;
        }
    }
    if (fast_real != NULL) {
        block = fast_real(fast_real_ud, ptr, osize, nsize);
    } else if (nsize == 0) {
        free(ptr);
        block = NULL;
    } else {
        /* always another block, so that a pointer into the old one is found */
        block = malloc(nsize);
        if (block != NULL && ptr != NULL) {
            memcpy(block, ptr, old < nsize ? old : nsize);
            free(ptr);
        }
    }
    if (nsize == 0 || block != NULL) {
        fast_used = fast_used - old + nsize;
    }
    return block;
}

static void fast_arm(long at, long count) {
    fast_allocs = 0;
    fast_fail_at = at;
    fast_fail_count = count;
}

static lua_State *fast_newstate(void) {
    lua_State *L;
    fast_arm(0, 0);
    fast_managed = 0;
#if LUA_VERSION_NUM == 501
    L = luaL_newstate();
    if (L != NULL) {
        fast_real = lua_getallocf(L, &fast_real_ud);
        lua_setallocf(L, fast_alloc, fast_real_ud);
        fast_used = 0;
    }
#elif LUA_VERSION_NUM >= 505
    fast_used = 0;
    L = lua_newstate(fast_alloc, NULL, 0); /* a fixed seed: reproducible */
#else
    fast_used = 0;
    L = lua_newstate(fast_alloc, NULL);
#endif
    if (L == NULL) {
        abort();
    }
    return L;
}

static void fast_close(lua_State *L) {
#if LUA_VERSION_NUM == 501
    lua_setallocf(L, fast_real, fast_real_ud); /* LuaJIT frees its allocator with the state */
    lua_close(L);
#else
    lua_close(L);
    if (fast_used != 0) {
        fprintf(stderr, "fast_paths: the closed state leaked %lu bytes\n", (unsigned long)fast_used);
        abort();
    }
#endif
}

/* ---- what C# does ---- */

enum { FAST_V2, FAST_V3, FAST_V4, FAST_K, FAST_O, FAST_B, FAST_TYPES };
static const char *const fast_names[FAST_TYPES] = {"V2", "V3", "V4", "K", "O", "B"};
static const unsigned fast_sizes[FAST_TYPES] = {8, 12, 16, 42, 0, 0};
static int fast_ids[FAST_TYPES];
static int fast_cache, fast_error_func, fast_inside;

/* The floats of a struct of the type, whichever registration of it made the struct. */
static float *fast_floats(lua_State *L, int idx, int type) {
    int id = xlua_gettypeid(L, idx);
    char *block = id > 0 ? (char *)xlua_tostructbuffer(L, idx, id) : NULL;
    unsigned len;
    if (block == NULL) {
        return NULL;
    }
    memcpy(&len, block + 4, 4);
    return len == fast_sizes[type] ? (float *)(void *)(block + 8) : NULL;
}

/* A function of the game that C# happens to call from inside its own ones. */
static void fast_call_inside(lua_State *L) {
    int managed = fast_managed;
    lua_rawgeti(L, LUA_REGISTRYINDEX, fast_inside);
    if (lua_type(L, -1) == LUA_TFUNCTION && lua_checkstack(L, 10)) {
        fast_managed = 0;
        lua_pcall(L, 0, 0, 0);
        fast_managed = managed;
        /* an error object, or nothing */
    }
    /* the caller restores the top */
}

static float fast_dot(const float *a, const float *b, int n) {
    float sum = a[0] * b[0];
    int i;
    for (i = 1; i < n; i++) {
        float product = a[i] * b[i];
        sum = sum + product;
    }
    return sum;
}

/* The operators of UnityEngine.Vector2 to 4 and Quaternion. Upvalue: the letter of
 * xlua_struct_maths and the size. Reads the operands before it calls Lua. */
static int fast_maths_body(lua_State *L) {
    int code = (int)lua_tointeger(L, xlua_upvalueindex(1));
    char op = (char)(code & 0xff);
    int n = code >> 8, type = n - 2, top = lua_gettop(L), i, out = n, second;
    float a[4] = {0}, b[4] = {0}, r[4] = {0}, d[4] = {0}, x;
    float *pa = fast_floats(L, 1, type), *pb = fast_floats(L, 2, type), *turned;
    float *result;
    if (op == 'c') {
        if (top != n + 1) {
            return xlua_csharp_str_error(L, "invalid arguments");
        }
        for (i = 0; i < n; i++) {
            if (lua_type(L, i + 2) != LUA_TNUMBER) {
                return xlua_csharp_str_error(L, "invalid arguments");
            }
            r[i] = (float)lua_tonumber(L, i + 2);
        }
        goto push;
    }
    turned = op == 't' ? fast_floats(L, 2, FAST_V3) : NULL;
    second = op == 'm' && pa == NULL;
    if (second) {
        pa = pb;
    }
    /* Lua gives a unary operator its operand twice, xlua.c's samples give it once. */
    if (pa == NULL || (op == 'n' ? top > 2 : top != (strchr("lq", op) != NULL ? 1 : 2))
            || (strchr("aseoixw", op) != NULL && pb == NULL)
            || (strchr("md", op) != NULL && lua_type(L, second ? 1 : 2) != LUA_TNUMBER)
            || (op == 't' && pb == NULL && turned == NULL)) {
        return xlua_csharp_str_error(L, "invalid arguments");
    }
    memcpy(a, pa, (size_t)n * 4);
    if (turned != NULL) {
        memcpy(b, turned, 12);
    } else if (pb != NULL) {
        memcpy(b, pb, (size_t)n * 4);
    }
    x = (float)lua_tonumber(L, second ? 1 : 2);
    fast_call_inside(L);
    lua_settop(L, top);
    switch (op) {
    case 'a': for (i = 0; i < n; i++) r[i] = a[i] + b[i]; break;
    case 's': for (i = 0; i < n; i++) r[i] = a[i] - b[i]; break;
    case 'm': for (i = 0; i < n; i++) r[i] = a[i] * x; break;
    case 'd': for (i = 0; i < n; i++) r[i] = a[i] / x; break;
    case 'n': for (i = 0; i < n; i++) r[i] = -a[i]; break;
    case 'o': lua_pushnumber(L, (lua_Number)fast_dot(a, b, n)); return 1;
    case 'q': lua_pushnumber(L, (lua_Number)fast_dot(a, a, n)); return 1;
    case 'l': lua_pushnumber(L, (lua_Number)(float)sqrt((double)fast_dot(a, a, n))); return 1;
    case 'w': lua_pushboolean(L, fast_dot(a, b, n) > 0.999999f); return 1;
    case 'e':
    case 'i':
        for (i = 0; i < n; i++) d[i] = a[i] - b[i];
        if (op == 'e') {
            lua_pushboolean(L, fast_dot(d, d, n) < 9.99999944E-11f);
        } else {
            lua_pushnumber(L, (lua_Number)(float)sqrt((double)fast_dot(d, d, n)));
        }
        return 1;
    case 'x': {
        float p = a[1] * b[2], q = a[2] * b[1], s = a[2] * b[0], t = a[0] * b[2], u = a[0] * b[1], v = a[1] * b[0];
        r[0] = p - q;
        r[1] = s - t;
        r[2] = u - v;
        break;
    }
    default: /* 't' */
        if (turned == NULL) {
            r[0] = a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1];
            r[1] = a[3] * b[1] + a[1] * b[3] + a[2] * b[0] - a[0] * b[2];
            r[2] = a[3] * b[2] + a[2] * b[3] + a[0] * b[1] - a[1] * b[0];
            r[3] = a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2];
        } else {
            float X = a[0] * 2.0f, Y = a[1] * 2.0f, Z = a[2] * 2.0f;
            float xx = a[0] * X, yy = a[1] * Y, zz = a[2] * Z, xy = a[0] * Y, xz = a[0] * Z, yz = a[1] * Z;
            float wx = a[3] * X, wy = a[3] * Y, wz = a[3] * Z;
            r[0] = (1.0f - (yy + zz)) * b[0] + (xy - wz) * b[1] + (xz + wy) * b[2];
            r[1] = (xy + wz) * b[0] + (1.0f - (xx + zz)) * b[1] + (yz - wx) * b[2];
            r[2] = (xz - wy) * b[0] + (yz + wx) * b[1] + (1.0f - (xx + yy)) * b[2];
            out = 3;
        }
        break;
    }
push:
    result = (float *)(void *)((char *)xlua_pushstruct_checked(L, (unsigned)out * 4, fast_ids[out - 2]) + 8);
    memcpy(result, r, (size_t)out * 4);
    return 1;
}

/* A member of a type: gives its arguments' count, or raises for an odd one. */
static int fast_member_body(lua_State *L) {
    void *gl;
    int self = xlua_toself(L, 1, &gl), top = lua_gettop(L);
    if (gl != xlua_gl(L)) {
        abort();
    }
    fast_call_inside(L);
    lua_settop(L, top);
    if (self == 1) {
        return xlua_csharp_str_error(L, "the member raises");
    }
    lua_pushinteger(L, top);
    return 1;
}

static int fast_maths(lua_State *L) {
    int r;
    fast_managed++;
    r = fast_maths_body(L);
    fast_managed--;
    return r;
}

static int fast_member(lua_State *L) {
    int r;
    fast_managed++;
    r = fast_member_body(L);
    fast_managed--;
    return r;
}

/* ---- the registration, as generated C# and Utils.cs do it ---- */

static const char *const fast_operators[] = {"__add a", "__sub s", "__mul m", "__div d", "__unm n", "__eq e", NULL};
static const char *const fast_getters[] = {"magnitude l", "sqrMagnitude q", NULL};
static const char *const fast_statics[] = {"Dot o", "Distance i", NULL};

/* The C# functions of a list in the table on the top, then the maths over them. */
static void fast_functions(lua_State *L, const char *const *names, int n) {
    char list[128] = "", entry[32];
    for (; *names != NULL; names++) {
        const char *space = strchr(*names, ' ');
        lua_pushlstring(L, *names, (size_t)(space - *names));
        lua_pushinteger(L, (unsigned char)space[1] | n << 8);
        xlua_push_csharp_function(L, fast_maths, 1);
        lua_rawset(L, -3);
        snprintf(entry, sizeof entry, "%s%d;", *names, n);
        strcat(list, entry);
    }
    xlua_struct_maths(L, -1, list);
}

static void fast_member_in(lua_State *L, int table, const char *name) {
    table = table > 0 ? table : lua_gettop(L) + table + 1;
    lua_pushstring(L, name);
    xlua_push_csharp_function(L, fast_member, 0);
    lua_rawset(L, table);
}

/* The fields of T.K and the list that xlua_struct_fields takes for a type. */
static const char *const fast_kinds = "i10 i1;f81 f8;u19 u1;i210 i2;u212 u2;i414 i4;u418 u4;f422 f4;b126 b1;"
#if LUA_VERSION_NUM >= 503
    "i827 i8;"
#endif
    ;

static void fast_fields(lua_State *L, int type) {
    int n = (int)fast_sizes[type] / 4, i;
    char *data;
    if (type == FAST_K) {
        static const char *const names[] = {"i1", "f8", "u1", "i2", "u2", "i4", "u4", "f4", "b1", "i8"};
        int8_t v1 = 2; double v2 = 3; uint8_t v3 = 4; int16_t v4 = 5; uint16_t v5 = 6; int32_t v6 = 7;
        uint32_t v7 = 8; float v8 = 9; uint8_t v9 = 1; int64_t v10 = 11;
        for (i = 0; i < 10; i++) {
            fast_member_in(L, -2, names[i]);
            fast_member_in(L, -1, names[i]);
        }
        data = (char *)xlua_struct_probe(L, fast_sizes[type]) + 8;
#define FAST_AT(offset, v) memcpy(data + (offset), &v, sizeof v)
        FAST_AT(0, v1); FAST_AT(1, v2); FAST_AT(9, v3); FAST_AT(10, v4); FAST_AT(12, v5);
        FAST_AT(14, v6); FAST_AT(18, v7); FAST_AT(22, v8); FAST_AT(26, v9); FAST_AT(27, v10);
        if (xlua_struct_fields(L, fast_kinds) != 1) {
            abort();
        }
    } else {
        char list[64] = "", entry[16];
        for (i = 0; i < n; i++) {
            char name[2] = {"xyzw"[i], 0};
            fast_member_in(L, -2, name);
            fast_member_in(L, -1, name);
            snprintf(entry, sizeof entry, "f4%d %s;", i * 4, name);
            strcat(list, entry);
        }
        data = (char *)xlua_struct_probe(L, fast_sizes[type]) + 8;
        for (i = 0; i < n; i++) {
            float v = (float)(i + 2);
            FAST_AT(i * 4, v);
        }
        if (xlua_struct_fields(L, list) != 1) {
            abort();
        }
    }
}

/* Leaves T[name] = {meta =, methods =, getters =, setters =, class =, id =}. Stack: T, the
 * index functions of the types and their newindex functions (for the base type walk). */
static void fast_register(lua_State *L, int type) {
    int base = lua_gettop(L), n = (int)fast_sizes[type] / 4;
    int T = base - 2, funcs = base - 1, newfuncs = base;
    int maths = type <= FAST_V4, id;
    luaL_checkstack(L, 30, NULL);
    lua_newtable(L); /* base + 1: the metatable */
    lua_pushvalue(L, -1);
    id = luaL_ref(L, LUA_REGISTRYINDEX);
    lua_pushinteger(L, id);
    lua_rawseti(L, -2, 1);
    lua_pushlightuserdata(L, xlua_tag());
    lua_pushinteger(L, 1);
    lua_rawset(L, -3);
    lua_newtable(L); /* base + 2: methods */
    lua_newtable(L); /* base + 3: getters */
    lua_newtable(L); /* base + 4: setters */
    fast_member_in(L, base + 2, "Method");
    fast_member_in(L, base + 3, "Property");
    fast_member_in(L, base + 4, "Property");
    if (fast_sizes[type] != 0) {
        fast_fields(L, type);
    }
    if (maths) {
        lua_pushvalue(L, base + 1);
        fast_functions(L, fast_operators, n);
        lua_pop(L, 1);
        lua_pushvalue(L, base + 3);
        fast_functions(L, fast_getters, n);
        lua_pop(L, 1);
        if (type == FAST_V4) { /* the Quaternion's product and comparison under other names */
            static const char *const more[] = {"turn t", "same w", NULL};
            lua_pushvalue(L, base + 2);
            fast_functions(L, more, n);
            lua_pop(L, 1);
        }
    }
    /* __index: methods, getters, csindexer, base, indexfuncs, arrayindexer (, baseindex) */
    lua_pushliteral(L, "__index");
    lua_pushvalue(L, base + 2);
    lua_pushvalue(L, base + 3);
    if (type == FAST_O) {
        xlua_push_csharp_function(L, fast_member, 0);
        lua_pushliteral(L, "the type O");
    } else {
        lua_pushnil(L);
        lua_pushnil(L);
    }
    lua_pushvalue(L, funcs);
    lua_pushnil(L);
    if (type == FAST_O) { /* its base type: a chain as System.Type.BaseType gives it */
        lua_createtable(L, 0, 1);
        lua_pushliteral(L, "the type B");
        lua_setfield(L, -2, "BaseType");
        lua_replace(L, -4);
        lua_pushnil(L);
        lua_replace(L, -5); /* no indexer in C# */
    }
    gen_obj_indexer(L);
    lua_rawset(L, base + 1);
    /* __newindex: setters, csnewindexer, base, newindexfuncs, arrayindexer (, basenewindex) */
    lua_pushliteral(L, "__newindex");
    lua_pushvalue(L, base + 4);
    lua_pushnil(L);
    if (type == FAST_O) {
        lua_createtable(L, 0, 1);
        lua_pushliteral(L, "the type B");
        lua_setfield(L, -2, "BaseType");
    } else {
        lua_pushnil(L);
    }
    lua_pushvalue(L, newfuncs);
    lua_pushnil(L);
    gen_obj_newindexer(L);
    lua_rawset(L, base + 1);
    if (type == FAST_B) {
        lua_getfield(L, base + 1, "__index");
        lua_setfield(L, funcs, "the type B");
        lua_getfield(L, base + 1, "__newindex");
        lua_setfield(L, newfuncs, "the type B");
    }
    /* base + 5: the class and its metatable */
    lua_newtable(L);
    lua_newtable(L);
    if (maths) {
        char list[] = "__call c0;";
        lua_pushvalue(L, base + 5);
        fast_functions(L, fast_statics, n);
        if (type == FAST_V3) {
            static const char *const cross[] = {"Cross x", NULL};
            fast_functions(L, cross, n);
        }
        lua_pop(L, 1);
        lua_pushliteral(L, "__call");
        lua_pushinteger(L, 'c' | n << 8);
        xlua_push_csharp_function(L, fast_maths, 1);
        lua_rawset(L, -3);
        list[8] = (char)('0' + n);
        xlua_struct_maths(L, -1, list);
    }
    lua_pushliteral(L, "__index");
    lua_newtable(L);
    fast_member_in(L, -1, "zero");
    lua_pushvalue(L, base + 5);
    lua_pushnil(L);
    lua_pushvalue(L, funcs);
    gen_cls_indexer(L);
    lua_rawset(L, base + 6);
    lua_pushliteral(L, "__newindex");
    lua_newtable(L);
    fast_member_in(L, -1, "zero");
    lua_pushnil(L);
    lua_pushvalue(L, newfuncs);
    gen_cls_newindexer(L);
    lua_rawset(L, base + 6);
    lua_setmetatable(L, base + 5);
    /* T[name] */
    lua_createtable(L, 0, 6);
    {
        static const char *const keys[] = {"meta", "methods", "getters", "setters", "class"};
        int i;
        for (i = 0; i < 5; i++) {
            lua_pushvalue(L, base + 1 + i);
            lua_setfield(L, -2, keys[i]);
        }
    }
    lua_pushinteger(L, id);
    lua_setfield(L, -2, "id");
    lua_setfield(L, T, fast_names[type]);
    fast_ids[type] = id; /* last: after a memory error the type is the one before */
    lua_settop(L, base);
}

/* X.struct(type, how): a new struct of the type (0 to 3). how: 0 as C# makes it; else a
 * userdata with its metatable that is none: 1 a block without room for the last field,
 * 2 a header that says less, 3 one that says more, 4 no header (a C# object), 5 a block
 * of 4 bytes, 6 no metatable, 7 with a user value where the version has them. */
static int fast_x_struct(lua_State *L) {
    int type = (int)((unsigned)lua_tointeger(L, 1) % 4), how = (int)((unsigned)lua_tointeger(L, 2) % 8);
    unsigned size = fast_sizes[type], len = size, block = size + 8, i;
    int id = -1;
    char *p;
    lua_settop(L, 0);
    if (how == 0) {
        fast_managed++;
        p = (char *)xlua_pushstruct_checked(L, size, fast_ids[type]);
        fast_managed--;
    } else {
        switch (how) {
        case 1: block -= 1; break;
        case 2: len -= 1; break;
        case 3: block = 8; break;
        case 4: id = 7; break;
        case 5: block = 4; break;
        default: break;
        }
#if LUA_VERSION_NUM >= 504
        p = (char *)lua_newuserdatauv(L, block, how == 7);
#else
        p = (char *)lua_newuserdata(L, block);
#endif
        memcpy(p, &id, 4);
        if (block >= 8) {
            memcpy(p + 4, &len, 4);
        }
        if (how != 6) {
            lua_rawgeti(L, LUA_REGISTRYINDEX, fast_ids[type]);
            if (lua_istable(L, -1)) {
                lua_setmetatable(L, -2);
            } else {
                lua_pop(L, 1);
            }
        }
    }
    for (i = 8; i < block; i++) {
        p[i] = type == FAST_K ? (char)(i & 1) : 0;
    }
    if (type != FAST_K) {
        for (i = 0; 8 + i * 4 + 4 <= block; i++) {
            float v = (float)i * 0.75f - 1.0f;
            memcpy(p + 8 + i * 4, &v, 4);
        }
    }
    return 1;
}

/* X.object(key, cached): a C# object of the type O. */
static int fast_x_object(lua_State *L) {
    int key = (int)((unsigned)lua_tointeger(L, 1) % 50), cached = lua_toboolean(L, 2);
    fast_managed++;
    if (!cached || !xlua_tryget_cachedud_checked(L, key, fast_cache)) {
        xlua_pushcsobj_checked(L, key, fast_ids[FAST_O], cached, fast_cache);
    }
    fast_managed--;
    return 1;
}

/* X.collected(ud): what StaticLuaCallbacks.LuaGC writes into a C# object. */
static int fast_x_collected(lua_State *L) {
    if (lua_type(L, 1) == LUA_TUSERDATA && lua_rawlen(L, 1) == sizeof(int)) {
        *(int *)lua_touserdata(L, 1) = -2;
    }
    return 0;
}

/* X.floats(v): the bytes of a struct as text, to compare two; nil for no struct. */
static int fast_x_floats(lua_State *L) {
    char *p = (char *)lua_touserdata(L, 1);
    size_t size = p != NULL ? lua_rawlen(L, 1) : 0;
    if (size < 8) {
        return 0;
    }
    lua_pushlstring(L, p + 8, size - 8);
    return 1;
}

static int fast_x_inside(lua_State *L) {
    lua_settop(L, 1);
    lua_rawseti(L, LUA_REGISTRYINDEX, fast_inside);
    return 0;
}

static int fast_x_fail(lua_State *L) {
    long at = (long)lua_tointeger(L, 1);
    fast_arm(at, at != 0 ? (long)lua_tointeger(L, 2) : 0);
    return 0;
}

/* X.values(convs, ...): the start of a generated function, on the arguments from 2. */
static int fast_x_values(lua_State *L) {
    int convs = (int)lua_tointeger(L, 1), self, valid, top;
    int64_t a, b, c;
    void *gl;
    lua_remove(L, 1);
    luaL_checkstack(L, 10, NULL);
    top = lua_gettop(L);
    valid = xlua_to_values(L, convs, &gl, &self, &a, &b, &c);
    if (gl != xlua_gl(L) || valid < 0 || valid > 7 || lua_gettop(L) != top) {
        abort();
    }
    lua_pushnumber(L, (lua_Number)self);
    lua_pushnumber(L, (lua_Number)(a ^ b ^ c));
    return 2;
}

/* X.call(f, a, b, c): a C# delegate and an interface's method. They run outside every call. */
static int fast_x_call(lua_State *L) {
    int64_t value;
    int valid, type, top, ref, status;
    lua_settop(L, 4);
    lua_pushvalue(L, 1);
    ref = luaL_ref(L, LUA_REGISTRYINDEX);
    status = xlua_call_values(L, fast_error_func, ref, 0x3121, 5, 0, 1, &value, &valid);
    if (status != 0) {
        lua_pop(L, 2);
    }
    if (lua_gettop(L) != 4) {
        abort();
    }
    if (lua_istable(L, 1)) {
        fast_managed++; /* C# has no protected call around these */
        lua_pushliteral(L, "Method");
        if (xlua_method_prepare(L, fast_error_func, ref, &type) != 5) {
            abort();
        }
        lua_settop(L, 4);
        type = xlua_getref_getfield(L, ref, "key", 3, &top);
        lua_settop(L, 4);
        lua_pushvalue(L, 2);
        status = xlua_getref_setfield(L, ref, "key", 3, &top);
        if (top != 4) {
            abort();
        }
        lua_settop(L, 4);
        fast_managed--;
    }
    luaL_unref(L, LUA_REGISTRYINDEX, ref);
    return 0;
}

/* X.maths(t, list), X.fields(name): C# registers a type again. */
static int fast_x_maths(lua_State *L) {
    static const char *const lists[] = {"__add a3;__mul m3;", "magnitude l2;Dot o4;", "turn t4;same w4;", "__call c2;"};
    if (lua_istable(L, 1)) {
        xlua_struct_maths(L, 1, lists[(unsigned)lua_tointeger(L, 2) % 4]);
    }
    return 0;
}

static int fast_x_register(lua_State *L) {
    int type = (int)((unsigned)lua_tointeger(L, 1) % FAST_TYPES);
    lua_settop(L, 0);
    lua_getglobal(L, "T");
    if (!lua_istable(L, 1)) {
        return 0;
    }
    lua_getfield(L, LUA_REGISTRYINDEX, "fast_funcs");
    lua_getfield(L, LUA_REGISTRYINDEX, "fast_newfuncs");
    fast_register(L, type);
    return 0;
}

/* Run under lua_pcall: everything above. The libraries are open. */
static int fast_open(lua_State *L) {
    static const luaL_Reg functions[] = {
        {"struct", fast_x_struct}, {"object", fast_x_object}, {"collected", fast_x_collected}, {"floats", fast_x_floats},
        {"inside", fast_x_inside}, {"fail", fast_x_fail}, {"values", fast_x_values}, {"call", fast_x_call},
        {"maths", fast_x_maths}, {"register", fast_x_register}, {NULL, NULL}};
    const luaL_Reg *f;
    int type;
    lua_settop(L, 0);
    lua_newtable(L);
    lua_pushvalue(L, -1);
    lua_setglobal(L, "T");
    lua_newtable(L);
    lua_pushvalue(L, -1);
    lua_setfield(L, LUA_REGISTRYINDEX, "fast_funcs");
    lua_newtable(L);
    lua_pushvalue(L, -1);
    lua_setfield(L, LUA_REGISTRYINDEX, "fast_newfuncs");
    lua_newtable(L); /* the cache of userdata, with weak values */
    lua_createtable(L, 0, 1);
    lua_pushliteral(L, "v");
    lua_setfield(L, -2, "__mode");
    lua_setmetatable(L, -2);
    fast_cache = luaL_ref(L, LUA_REGISTRYINDEX);
    fast_error_func = get_error_func_ref(L);
    lua_pushboolean(L, 0);
    fast_inside = luaL_ref(L, LUA_REGISTRYINDEX);
    for (type = FAST_TYPES - 1; type >= 0; type--) {
        fast_register(L, type);
    }
    lua_newtable(L);
    for (f = functions; f->name != NULL; f++) {
        lua_pushcfunction(L, f->func);
        lua_setfield(L, -2, f->name);
    }
    lua_setglobal(L, "X");
    return 0;
}

#endif
