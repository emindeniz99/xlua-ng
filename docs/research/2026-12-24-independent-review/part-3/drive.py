"""usage: drive.py <libxlua.so> <fuzz.lua> <seed> <ops> <out>: runs the random program on the library."""
import ctypes as C, sys
lib = C.CDLL(sys.argv[1], mode=C.RTLD_GLOBAL)
P = C.c_void_p
CF = C.CFUNCTYPE(C.c_int, P)
for n, a, r in [("luaL_newstate", [], P), ("luaL_openlibs", [P], None), ("luaL_loadfilex", [P, C.c_char_p, C.c_char_p], C.c_int),
                ("lua_pcallk", [P, C.c_int, C.c_int, C.c_int, C.c_ssize_t, P], C.c_int), ("lua_tolstring", [P, C.c_int, P], C.c_char_p),
                ("lua_gettop", [P], C.c_int), ("lua_settop", [P, C.c_int], None), ("lua_pushcclosure", [P, CF, C.c_int], None),
                ("lua_setglobal", [P, C.c_char_p], None), ("lua_tointegerx", [P, C.c_int, P], C.c_longlong),
                ("lua_pushinteger", [P, C.c_longlong], None), ("lua_pushstring", [P, C.c_char_p], P),
                ("xlua_push_csharp_function", [P, P, C.c_int], None), ("lua_checkstack", [P, C.c_int], C.c_int),
                ("lua_pushnil", [P], None), ("lua_pushvalue", [P, C.c_int], None), ("lua_gc", [P, C.c_int, C.c_int], C.c_int),
                ("xlua_csharp_str_error", [P, C.c_char_p], C.c_int), ("lua_close", [P], None),
                ("xlua_toself", [P, C.c_int, C.POINTER(P)], C.c_int), ("xlua_gl", [P], P),
                ("xlua_tocsobj_safe", [P, C.c_int], C.c_int), ("xlua_tocsobj_fast", [P, C.c_int], C.c_int)]:
    f = getattr(lib, n); f.argtypes = a; f.restype = r
for n in ["gen_obj_indexer", "gen_obj_newindexer", "gen_cls_indexer", "gen_cls_newindexer"]:
    getattr(lib, n).argtypes = [P]
if hasattr(lib, "lua_newuserdatauv"):
    lib.lua_newuserdatauv.argtypes = [P, C.c_size_t, C.c_int]; lib.lua_newuserdatauv.restype = P
    newud = lambda L, n: lib.lua_newuserdatauv(L, n, 0)
else:
    lib.lua_newuserdata.argtypes = [P, C.c_size_t]; lib.lua_newuserdata.restype = P
    newud = lambda L, n: lib.lua_newuserdata(L, n)
keep = []
def reg(L, name, fn):
    cb = CF(fn); keep.append(cb); lib.lua_pushcclosure(L, cb, 0); lib.lua_setglobal(L, name.encode())
def gen(generator, n):
    def f(L):
        lib.lua_settop(L, n); generator(L); return 1
    return f
def mkud(L):  # mkud(size, int): a full userdata of that size holding the int
    size = lib.lua_tointegerx(L, 1, None); value = lib.lua_tointegerx(L, 2, None)
    p = newud(L, size)
    if size > 0: C.memmove(p, C.byref(C.c_int(value)), min(size, 4))
    return 1
def f_grow(L):  # a C# function that makes Lua reallocate its stack, then returns its first argument
    lib.lua_checkstack(L, 60000)
    for _ in range(3000): lib.lua_pushnil(L)
    lib.lua_pushvalue(L, 1); return 1
def f_gc(L):
    lib.lua_gc(L, 2, 0); return lib.lua_gettop(L)
def f_err(L):
    return lib.xlua_csharp_str_error(L, b"recorded by C#")
def f_call(L):  # calls argument 1 with the others, protected, as C# does; records its error
    n = lib.lua_gettop(L)
    if lib.lua_pcallk(L, n - 1, -1, 0, 0, None) != 0:
        return lib.xlua_csharp_str_error(L, lib.lua_tolstring(L, -1, None) or b"?")
    return lib.lua_gettop(L)
def f_self(L):  # xlua_toself against the two calls it replaces
    gl = P(); out = []
    for safe, single in ((0, lib.xlua_tocsobj_fast), (1, lib.xlua_tocsobj_safe)):
        gl.value = None
        got = lib.xlua_toself(L, safe, C.byref(gl))
        out.append(1 if got == single(L, 1) and gl.value == lib.xlua_gl(L) else 0)
        out.append(got)
    lib.lua_pushstring(L, ("%d %d %d %d" % tuple(out)).encode()); return 1
fns = {"top": C.cast(lib.lua_gettop, P)}
for name, f in [("grow", f_grow), ("gc", f_gc), ("err", f_err), ("call", f_call), ("self", f_self)]:
    cb = CF(f); keep.append(cb); fns[name] = C.cast(cb, P)
def mkfn(L):  # mkfn(name, upvalues...): the trampoline of a C# function
    name = lib.lua_tolstring(L, 1, None).decode(); n = lib.lua_gettop(L) - 1
    lib.xlua_push_csharp_function(L, fns[name], n); return 1
L = lib.luaL_newstate(); lib.luaL_openlibs(L)
reg(L, "gen_oi", gen(lib.gen_obj_indexer, 6)); reg(L, "gen_on", gen(lib.gen_obj_newindexer, 5))
reg(L, "gen_ci", gen(lib.gen_cls_indexer, 4)); reg(L, "gen_cn", gen(lib.gen_cls_newindexer, 3))
reg(L, "mkud", mkud); reg(L, "mkfn", mkfn)
if lib.luaL_loadfilex(L, sys.argv[2].encode(), None) != 0: sys.exit(lib.lua_tolstring(L, -1, None).decode())
lib.lua_pushinteger(L, int(sys.argv[3])); lib.lua_pushinteger(L, int(sys.argv[4])); lib.lua_pushstring(L, sys.argv[5].encode())
if lib.lua_pcallk(L, 3, 0, 0, 0, None) != 0: sys.exit("FUZZ SCRIPT: " + lib.lua_tolstring(L, -1, None).decode())
lib.lua_close(L)
