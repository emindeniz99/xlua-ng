/* A program that uses each fast path of build/xlua.c once, run again and again: the
 * n-th allocation fails, for each n until none is left. After each run the stack must
 * be as before, the only error a memory error, the same state must run the program
 * without failures, and the closed state must have given back every byte. Built and
 * run by Test/Native/alloc_failures.sh on each runtime, with AddressSanitizer. */
#include "../Fuzz/fast_paths.h"

static const char PROGRAM[] =
    "local T, X = T, X\n"
    "local function same(a, b) if a ~= b then error('expected ' .. tostring(b) .. ', got ' .. tostring(a), 2) end end\n"
    "local V2, V3, V4 = T.V2.class, T.V3.class, T.V4.class\n"
    "for i = 1, 2 do\n" /* the samples, then the fast path */
    "  local a, b = V3(1, 2, 3), V3(4, 5, 6)\n"
    "  same((a + b).x, 5) same((b - a).y, 3) same((a * 2).z, 6) same((2 * a).z, 6) same((b / 2).x, 2) same((-a).x, -1)\n"
    "  same(a == b, false) same(a == V3(1, 2, 3), true)\n"
    "  same(V3.Dot(a, b), 32) same(V3.Cross(a, b).x, -3) same(V3.Distance(a, a), 0)\n"
    "  same(V3(3, 4, 0).magnitude, 5) same(a.sqrMagnitude, 14)\n"
    "  local p, q = V2(1, 2), V4(0, 0, 0, 1)\n"
    "  same((p + p).y, 4) same((q * 2).w, 2)\n"
    "  same(q:turn(a).z, 3) same(q:turn(q).w, 1) same(q:same(q), true)\n"
    /* the fields, both ways and by C# */
    "  a.x = 7.5 same(a.x, 7.5) same(a.Property, 1) a.Property = 2 same(a:Method(1), 2)\n"
    "  same(a.nothing_of_this_name, nil)\n"
    "  local ok, message = pcall(function() a.nothing = 1 end)\n"
    "  if not ok and not tostring(message):find('cannot set nothing') then error(message, 0) end\n"
    "  same(ok, false)\n"
    "  local k = X.struct(3, 0)\n"
    "  for _, name in ipairs({'i1', 'u1', 'i2', 'u2', 'i4', 'u4', 'f4', 'f8'}) do k[name] = 5 same(k[name], 5) end\n"
    "  k.b1 = true same(k.b1, true)\n"
    "  same(xlua.structclone(k).i4, 5)\n"
    /* objects, a base type's member and a class's */
    "  local o = X.object(5, true)\n"
    "  same(rawequal(o, X.object(5, true)), true) same(o:Method(), 1) o.Property = 1 same(o.absent, nil)\n"
    "  same(V3.zero, 0) V3.zero = 1 same(V3.Absent, nil)\n"
    "  X.call(function(x, y, z) return x end) X.call({Method = print})\n"
    "  X.values(0x1211, o, 1, 2, 3)\n"
    /* a registration, and one over it with a program inside C# */
    "  X.register(i)\n"
    "  local n = 0\n"
    "  X.inside(function() n = n + 1; if n == 3 then X.register(0) end end)\n"
    "  same((T.V2.class(1, 2) + T.V2.class(3, 4)).x, 4)\n"
    "  X.inside(false)\n"
    "  same(coroutine.wrap(function(v) return (v + v).z end)(T.V3.class(1, 2, 3)), 6)\n"
    "end\n";

static int run_program(lua_State *L) {
    if (luaL_loadbuffer(L, PROGRAM, sizeof(PROGRAM) - 1, "=program") != 0) {
        return lua_error(L);
    }
    lua_call(L, 0, 0);
    return 0;
}

static int open_all(lua_State *L) {
    luaopen_xlua(L);
    luaopen_i64lib(L);
    lua_settop(L, 0);
    return fast_open(L);
}

/* fn under lua_pcall; dies unless it worked or, with failures, ran out of memory. */
static int protected_run(lua_State *L, lua_CFunction fn, const char *what, long at, long count) {
    int top = lua_gettop(L), status;
    fast_managed = 0;
    lua_pushcfunction(L, fn);
    fast_arm(at, count);
    status = lua_pcall(L, 0, 0, 0);
    fast_fail_at = 0;
    if (status != 0) {
        const char *message = lua_tostring(L, -1);
        /* luaL_checkstack says "stack overflow" when the stack cannot grow */
        if (at == 0 || message == NULL || (strstr(message, "not enough memory") == NULL && strstr(message, "stack overflow") == NULL)) {
            fprintf(stderr, "alloc_failures: %s, allocation %ld (%ld fail): status %d, %s\n", what, at, count, status,
                    message != NULL ? message : luaL_typename(L, -1));
            abort();
        }
        lua_pop(L, 1);
    }
    if (lua_gettop(L) != top || fast_managed != 0) {
        fprintf(stderr, "alloc_failures: %s, allocation %ld: %d values on the stack, not %d\n", what, at, lua_gettop(L), top);
        abort();
    }
    return status;
}

static lua_State *opened(void) {
    lua_State *L = fast_newstate();
#if LUA_VERSION_NUM == 501
    lua_gc(L, LUA_GCSTOP, 0); /* luaL_newstate's objects are not counted */
    lua_gc(L, LUA_GCRESTART, 0);
#endif
    return L;
}

int main(int argc, char **argv) {
    /* One failure: PUC Lua collects, asks again and goes on. Two: a memory error, then
     * memory again. All: a memory error that stays until the program is left. */
    static const long counts[] = {1, 2, 1L << 40};
    long stride = argc > 1 ? atol(argv[1]) : 1, runs = 0, errors = 0;
    size_t c;
    if (stride < 1) {
        return 2;
    }
    for (c = 0; c < sizeof(counts) / sizeof(counts[0]); c++) {
        long n;
        /* the registration */
        for (n = 1; ; n += stride) {
            lua_State *L = opened();
            int status = protected_run(L, open_all, "registration", n, counts[c]);
            int reached = fast_allocs >= n;
            errors += status != 0;
            runs++;
            if (status == 0) {
                protected_run(L, run_program, "the program after the registration", 0, 0);
            }
            fast_close(L);
            if (!reached) {
                break;
            }
        }
        /* the program */
        for (n = 1; ; n += stride) {
            lua_State *L = opened();
            int reached;
            protected_run(L, open_all, "registration", 0, 0);
            errors += protected_run(L, run_program, "the program", n, counts[c]) != 0;
            reached = fast_allocs >= n;
            runs++;
            fast_managed = 0;
            lua_rawgeti(L, LUA_REGISTRYINDEX, fast_inside);
            lua_pop(L, 1);
            lua_pushboolean(L, 0);
            lua_rawseti(L, LUA_REGISTRYINDEX, fast_inside);
            protected_run(L, open_all, "a second registration", 0, 0);
            protected_run(L, run_program, "the program once more", 0, 0);
            lua_gc(L, LUA_GCCOLLECT, 0);
            fast_close(L);
            if (!reached) {
                break;
            }
        }
    }
    printf("XLUA_ALLOC_FAILURES_PASS: %ld runs, %ld memory errors\n", runs, errors);
    return errors > 0 ? 0 : 1;
}
