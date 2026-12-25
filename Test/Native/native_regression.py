"""Regression checks for defects found by analyzing and fuzzing xLua's C code,
the C exports that no C# code calls, and the argument and error branches of
the exports the managed bridge calls (struct accessors, indexers, path access,
C# function wrappers).

Usage: python3 Test/Native/native_regression.py /absolute/path/libxlua.so [check ...]
Checks: parse, struct_offsets, struct_alignment, exported_helpers, value_helpers,
struct_accessors, struct_clone, struct_finalizer, c_function_result, struct_bounds, struct_fields, struct_maths, indexers, indexer_base_walk, path_access, protected_helpers, error_handler, weak_table_metatable, traceback_levels, shift_overflow, gc_errors, call_chain, nested_c_calls, foreign_stack, numeric_for_nan, minus_zero_constant, getlocal_overflow, close_without_metamethod, call_extraargs, vararg_overflow, type_error_name, read_closed_file, inspect_thread, weak_resize, hook_table_oom, error_message_oom, close_running_coroutine, generational_shrink, undump_string_size, hex_float_exponent, csharp_functions, setfenv, uint_conversion,
integer_conversion, argerror, native_modules, luajit_int64, luajit_int64_helpers, luajit_int64_header, luajit_upstream_fixes,
checked_accessors, checked_cache, registry_checks, core_state, core_host_oom, memory_snapshot_tables,
memory_snapshot_userdata, memory_snapshot_functions, memory_snapshot_limits,
memory_snapshot_reentrancy, memory_snapshot_out_of_memory, memory_snapshot_core_limit,
memory_snapshot_instruction_limit, uint64_table,
std_libraries, library_parts, csharp_wrapper_error, open_selected_libs, core_limits, core_stop_after_last_instruction, core_watchdog_race, core_stop_latency_env, core_sandbox, core_sandbox_abi, core_lua_api (default: all). Works with Lua
5.3, 5.4, 5.5 and LuaJIT plugins (LuaJIT also checks int64).

A core library (XLUA_PRESET=core: no luaopen_xlua) runs the core_sandbox checks
only: the rules of LuaScript's sandbox (Test/Native/core_sandbox_cases.txt, the
cases core_smoke.c runs too) and the edges of its exports; core_lua_api, which
needs the Lua C API exported (XLUA_EXPORTS=all), checks the bytecode stubs and
states without the sandbox; core_trusted_bytecode checks xlua_core_call's mode
(XLUA_EXPECT_TRUSTED_BYTECODE). A bridge library built with XLUA_LUASCRIPT=ON
runs them after the bridge checks.

A bytecode-only library (XLUA_BYTECODE_ONLY: it refuses text chunks) runs the
checks of Test/Native/bytecode_only.py only, with chunks compiled by the library
XLUA_COMPILER_LIB names. XLUA_EXPECT_BYTECODE_ONLY=ON or OFF says which build it is.

The optional parts follow the build: XLUA_EXPECT_MEMORY_SNAPSHOT, XLUA_EXPECT_UINT64,
XLUA_EXPECT_NATIVE_MODULES and XLUA_EXPECT_LIBS say what it contains; unset, the
library's exports decide. XLUA_EXPECT_OS_FULL, XLUA_EXPECT_LOADLIB and XLUA_EXPECT_DOFILE
do the same for the parts of os, package and the base library (library_parts). Without the uint64 table (XLUA_UINT64=OFF, Lua 5.3+) the
checks that only need uint64.parse to make a 64-bit value get a Lua stand-in.
"""
import ctypes as C
import math
import os
from pathlib import Path
import platform
import struct
import sys
import tempfile
import threading

lib = C.CDLL(str(Path(sys.argv[1]).resolve()))
P = C.c_void_p


def core_checks(names):
    """The core_sandbox checks of core_regression.py (next to this file)."""
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    import core_regression
    return core_regression.main(lib, names)


# A core library (XLUA_PRESET=core) has none of the bridge.
if not hasattr(lib, "luaopen_xlua"):
    sys.exit(core_checks(sys.argv[2:]))
lib.luaL_newstate.restype = P
lib.luaopen_xlua.argtypes = [P]
lib.luaopen_i64lib.argtypes = [P]
lib.luaL_loadstring.argtypes = [P, C.c_char_p]
lib.lua_pcall.argtypes = [P, C.c_int, C.c_int, C.c_int]
lib.lua_tolstring.argtypes = [P, C.c_int, P]
lib.lua_tolstring.restype = C.c_char_p
lib.lua_settop.argtypes = [P, C.c_int]
lib.lua_close.argtypes = [P]
lib.xlua_pushstruct.argtypes = [P, C.c_uint, C.c_int]
lib.xlua_pushstruct.restype = P
CSFunction = C.CFUNCTYPE(C.c_int, P)
for name, args, res in [("lua_gettop", [P], C.c_int), ("lua_pushnil", [P], None),
                        ("lua_pushboolean", [P, C.c_int], None), ("lua_pushlightuserdata", [P, P], None),
                        ("lua_pushstring", [P, C.c_char_p], P), ("lua_pushnumber", [P, C.c_double], None),
                        ("lua_createtable", [P, C.c_int, C.c_int], None), ("lua_rawset", [P, C.c_int], None),
                        ("lua_setglobal", [P, C.c_char_p], None), ("lua_touserdata", [P, C.c_int], P),
                        ("lua_type", [P, C.c_int], C.c_int), ("lua_toboolean", [P, C.c_int], C.c_int),
                        ("lua_setmetatable", [P, C.c_int], C.c_int),
                        ("luaL_ref", [P, C.c_int], C.c_int), ("xlua_tag", [], P),
                        ("xlua_get_registry_index", [], C.c_int), ("xlua_pushinteger", [P, C.c_int], None),
                        ("xlua_tointeger", [P, C.c_int], C.c_int), ("xlua_rawseti", [P, C.c_int, C.c_int64], None),
                        ("xlua_rawgeti", [P, C.c_int, C.c_int64], None)]:
    getattr(lib, name).argtypes = args
    getattr(lib, name).restype = res
REGISTRY = lib.xlua_get_registry_index()
LUA_ERRRUN = 2


def run(state, code):
    if lib.luaL_loadstring(state, code.encode()) != 0 or lib.lua_pcall(state, 0, 0, 0) != 0:
        raise AssertionError(lib.lua_tolstring(state, -1, None).decode())


def push_results(state, code, n):
    """Runs a chunk and leaves its first n results on the stack."""
    if lib.luaL_loadstring(state, code.encode()) != 0 or lib.lua_pcall(state, 0, n, 0) != 0:
        raise AssertionError(lib.lua_tolstring(state, -1, None).decode())


def is_luajit(state):
    push_results(state, "return jit ~= nil", 1)
    result = lib.lua_toboolean(state, -1)
    lib.lua_settop(state, -2)
    return result


def push_userdata(state, size, user_values=0):
    """A full userdata with no metatable; lua_newuserdata is a macro since Lua 5.4."""
    if hasattr(lib, "lua_newuserdatauv"):
        lib.lua_newuserdatauv.argtypes = [P, C.c_size_t, C.c_int]
        lib.lua_newuserdatauv.restype = P
        return lib.lua_newuserdatauv(state, size, user_values)
    lib.lua_newuserdata.argtypes = [P, C.c_size_t]
    lib.lua_newuserdata.restype = P
    return lib.lua_newuserdata(state, size)


def tagged_meta(state, type_id=None):
    """A registry reference to a metatable carrying the xlua tag, as C# objects and
    structs get; [1] holds type_id when given."""
    lib.lua_createtable(state, 0, 0)
    lib.lua_pushlightuserdata(state, lib.xlua_tag())
    lib.lua_pushboolean(state, 1)
    lib.lua_rawset(state, -3)
    if type_id is not None:
        lib.xlua_pushinteger(state, type_id)
        lib.xlua_rawseti(state, -2, 1)
    return lib.luaL_ref(state, REGISTRY)


def uint64_built():
    """Whether the library has the uint64 table (CMake XLUA_UINT64). XLUA_EXPECT_UINT64=ON
    or OFF says how it was built and fails the check otherwise."""
    built = hasattr(lib, "uint64_parse") or hasattr(lib, "luaJIT_setmode")
    expect = os.environ.get("XLUA_EXPECT_UINT64", "").upper()
    if expect in ("ON", "1", "TRUE", "YES"):
        assert built, "XLUA_EXPECT_UINT64=ON, but the library has no uint64_parse"
    elif expect in ("OFF", "0", "FALSE", "NO"):
        assert not built, "XLUA_EXPECT_UINT64=OFF, but the library has the uint64 table"
    return built


# Lua 5.3+ without the uint64 table: uint64.parse for the checks that only use it
# to make a 64-bit value; integer arithmetic wraps like strtoull.
UINT64_STAND_IN = """
uint64 = {xlua_test_stand_in = true, parse = function(s)
    local n = 0
    for d in tostring(s):gmatch("%d") do n = n * 10 + tonumber(d) end
    return n
end}
"""


def check_uint64_table(state):
    """XLUA_UINT64: luaopen_i64lib sets the global uint64 or, without it, nothing; the
    push and get functions keep all 64 bits either way."""
    built = uint64_built()
    s = fresh_state()
    try:
        push_results(s, "return type(uint64) == 'table' and type(uint64.parse) == 'function'", 1)
        assert bool(lib.lua_toboolean(s, -1)) == built, built
        lib.lua_settop(s, 0)
        for name, args, res in [("lua_pushuint64", [P, C.c_uint64], None), ("lua_touint64", [P, C.c_int], C.c_uint64),
                                ("lua_pushint64", [P, C.c_int64], None), ("lua_toint64", [P, C.c_int], C.c_int64)]:
            getattr(lib, name).argtypes = args
            getattr(lib, name).restype = res
        for value in [0, 1, 2**63 - 1, 2**63, 2**64 - 1]:
            lib.lua_pushuint64(s, value)
            assert lib.lua_touint64(s, -1) == value, value
            lib.lua_settop(s, 0)
        for value in [-2**63, -1, 2**63 - 1]:
            lib.lua_pushint64(s, value)
            assert lib.lua_toint64(s, -1) == value, value
            lib.lua_settop(s, 0)
        if not built:
            lib.luaopen_i64lib.restype = C.c_int
            assert lib.luaopen_i64lib(s) == 0 and lib.lua_gettop(s) == 0
            run(s, "assert(uint64 == nil)")
    finally:
        lib.lua_close(s)
    print("uint64 table:", "built" if built else "not built (XLUA_UINT64=OFF)")


# XLUA_LIBS: the global each standard library sets, by runtime. ffi is preloaded on LuaJIT.
STD_LIBRARIES = {
    "lua": ["package", "coroutine", "table", "io", "os", "string", "math", "utf8", "debug"],
    "luajit": ["package", "table", "io", "os", "string", "math", "debug", "bit", "jit", "ffi"],
}


def check_std_libraries(state):
    """luaL_openlibs (through luaopen_xlua) opens the base library and the libraries
    XLUA_LIBS selected, and no other. XLUA_EXPECT_LIBS ("all" or a list) says which;
    without it the library's luaopen_* exports decide, which needs XLUA_EXPORTS=all."""
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    from managed_imports import expected_libs
    runtime = "luajit" if hasattr(lib, "luaJIT_setmode") else "lua"
    names = STD_LIBRARIES[runtime]
    expected = expected_libs(runtime)
    if expected is None:
        # LuaJIT exports luaopen_ffi either way, so only XLUA_EXPECT_LIBS decides about ffi.
        names = [n for n in names if n != "ffi"]
        expected = {n for n in names if hasattr(lib, "luaopen_" + n)}
    lines = ["local expected = {"]
    for n in names:
        lines.append("  [%r] = %s," % (n, "true" if n in expected else "false"))
    lines.append("}")
    run(state, "\n".join(lines) + """
assert(type(print) == "function" and type(pairs) == "function" and _G._G == _G, "base")
for name, want in pairs(expected) do
    local have
    if name == "ffi" then
        have = package.preload.ffi ~= nil or package.loaded.ffi ~= nil
    else
        have = type(rawget(_G, name)) == "table"
    end
    assert(have == want, name .. (want and " is not open" or " is open"))
    if want and name ~= "ffi" then
        assert(package.loaded[name] == _G[name], name .. " is not in package.loaded")
    end
end
-- LuaJIT's base library opens coroutine.
if jit then assert(type(coroutine) == "table") end
""")
    print("standard libraries:", ", ".join(n for n in names if n in expected))


def check_library_parts(state):
    """The parts of os, package and the base library that CMake XLUA_OS_FULL,
    XLUA_LOADLIB and XLUA_DOFILE leave out: each is there whole or not at all.
    XLUA_EXPECT_OS_FULL, XLUA_EXPECT_LOADLIB and XLUA_EXPECT_DOFILE (ON or OFF) say
    which; unset, either is accepted."""
    parts = {}
    for option in ("OS_FULL", "LOADLIB", "DOFILE"):
        value = os.environ.get("XLUA_EXPECT_" + option, "").upper()
        parts[option] = "true" if value in ("ON", "1", "TRUE", "YES") else \
            "false" if value in ("OFF", "0", "FALSE", "NO") else "nil"
    run(state, """
local expect = {os_full = %(OS_FULL)s, loadlib = %(LOADLIB)s, dofile = %(DOFILE)s}
local function whole(what, names, tbl)
    local have = 0
    for _, n in ipairs(names) do
        if rawget(tbl, n) ~= nil then have = have + 1 end
    end
    assert(have == 0 or have == #names, what .. ": only " .. have .. " of " .. #names .. " functions")
    local on = have == #names
    if expect[what] ~= nil then
        assert(on == expect[what], what .. (on and " is there" or " is missing"))
    end
    return on
end
local got = {}
if rawget(_G, "os") then
    -- LuaJIT also has os.execute; xlua-ng's PUC Lua never had it.
    local names = {"exit", "getenv", "remove", "rename", "setlocale", "tmpname"}
    if jit then names[#names + 1] = "execute" end
    got.os_full = whole("os_full", names, os)
    for _, n in ipairs({"clock", "date", "difftime", "time"}) do
        assert(type(os[n]) == "function", "os." .. n .. " is missing")
    end
    assert(os.difftime(5, 3) == 2 and type(os.time()) == "number" and type(os.clock()) == "number")
    assert(os.date("!%%Y-%%m-%%d", 0) == "1970-01-01" and os.time({year = 2000, month = 1, day = 1, hour = 12}) > 0)
end
got.dofile = whole("dofile", {"dofile", "loadfile"}, _G)
if rawget(_G, "package") then
    got.loadlib = whole("loadlib", {"loadlib"}, package)
    -- The C searchers look for a file on package.cpath; without them the message names none.
    local cpath, path = package.cpath, package.path
    package.cpath, package.path = "./?.xlua_c", "./?.xlua_lua"
    local ok, message = pcall(require, "xlua_no_such_module")
    package.cpath, package.path = cpath, path
    assert(not ok and message:find("xlua_no_such_module.xlua_lua", 1, true), message)
    assert((message:find("xlua_no_such_module.xlua_c", 1, true) ~= nil) == got.loadlib, message)
    -- require keeps the preload searcher.
    package.preload.xlua_parts_probe = function() return 42 end
    assert(require("xlua_parts_probe") == 42)
    package.preload.xlua_parts_probe, package.loaded.xlua_parts_probe = nil, nil
end
xlua_parts_result = string.format("os %%s, loadlib %%s, dofile and loadfile %%s",
    got.os_full == nil and "absent" or (got.os_full and "whole" or "time only"),
    tostring(got.loadlib), tostring(got.dofile))
""" % parts)
    push_results(state, "return xlua_parts_result", 1)
    print("library parts:", lib.lua_tolstring(state, -1, None).decode())
    lib.lua_settop(state, -2)
    # dlopen goes with package.loadlib (the stubs of loadlib.c replace it).
    if parts["LOADLIB"] == "false":
        import subprocess
        args = ["nm", "-u", sys.argv[1]] if sys.platform == "darwin" else ["nm", "-D", "--undefined-only", sys.argv[1]]
        try:
            imports = subprocess.run(args, check=True, capture_output=True, text=True).stdout
        except (OSError, subprocess.CalledProcessError):
            imports = None
        if imports is not None and not hasattr(lib, "luaJIT_setmode"):
            assert "dlopen" not in imports, "XLUA_LOADLIB=OFF, but the library imports dlopen"


def check_parse(state):
    # uint64.parse handed lua_tostring's NULL to strtoull for non-strings.
    if not uint64_built():
        print("parse: skipped, built without the uint64 table (XLUA_UINT64=OFF)")
        return
    run(state, """
local ok, err = pcall(uint64.parse)
assert(not ok and err:find("string expected", 1, true), err)
for _, v in ipairs({{}, true, print}) do
    ok, err = pcall(uint64.parse, v)
    assert(not ok and err:find("string expected", 1, true), err)
end
assert(uint64.tostring(uint64.parse("18446744073709551615")) == "18446744073709551615")
assert(uint64.tostring(uint64.parse(42)) == "42")
""")


def check_struct_offsets(state):
    # A negative offset wrapped in size_t, passed the length check and wrote
    # into the fake_id/len header in front of the struct data.
    size = 24
    floats = [(f"float{n}", [C.c_float] * n, 4 * n) for n in range(2, 7)]
    scalars = [("int8_t", [C.c_int8], 1), ("int16_t", [C.c_int16], 2),
               ("int32_t", [C.c_int32], 4), ("int64_t", [C.c_int64], 8),
               ("float", [C.c_float], 4), ("double", [C.c_double], 8)]
    decimal_out = [C.c_uint8, C.c_uint8, C.c_int, C.c_uint64]
    cases = [(name, args, args, width) for name, args, width in scalars + floats]
    cases.append(("decimal", [C.POINTER(C.c_int)], decimal_out, 16))
    for name, in_types, out_types, width in cases:
        pack = getattr(lib, "xlua_pack_" + name)
        unpack = getattr(lib, "xlua_unpack_" + name)
        pack.argtypes = [P, C.c_int] + in_types
        unpack.argtypes = [P, C.c_int] + [C.POINTER(t) for t in out_types]
        for offset, expected in [(-width, 0), (-1, 0), (-2**31, 0), (0, 1),
                                 (size - width, 1), (size - width + 1, 0)]:
            buff = lib.xlua_pushstruct(state, size, -2)  # LUA_NOREF: no metatable
            values = [(C.c_int * 4)(1, 2, 3, 4)] if name == "decimal" else [0x41] * len(in_types)
            outs = [t() for t in out_types]
            assert pack(buff, offset, *values) == expected, (name, "pack", offset)
            assert unpack(buff, offset, *[C.byref(o) for o in outs]) == expected, (name, "unpack", offset)
            header = (C.c_int.from_address(buff).value, C.c_uint.from_address(buff + 4).value)
            assert header == (-1, size), (name, offset, header)
            lib.lua_settop(state, 0)
        # A block whose fake_id is not -1 (a C# object handle) is not a struct.
        for fake_id in [0, 7, -2]:
            buff = lib.xlua_pushstruct(state, size, -2)
            C.c_int.from_address(buff).value = fake_id
            C.memset(buff + 8, 0, size)
            values = [(C.c_int * 4)(1, 2, 3, 4)] if name == "decimal" else [0x41] * len(in_types)
            assert pack(buff, 0, *values) == 0, (name, "pack", fake_id)
            assert unpack(buff, 0, *[C.byref(t()) for t in out_types]) == 0, (name, "unpack", fake_id)
            assert all(C.c_ubyte.from_address(buff + 8 + i).value == 0 for i in range(width)), (name, fake_id)
            lib.lua_settop(state, 0)


def check_struct_alignment(state):
    # Generated Pack/UnPack code packs fields without padding, so floats and
    # decimals can sit at odd offsets; they were accessed through float * and
    # DECIMAL * (undefined behaviour, reported by UBSan in sanitize.sh).
    for offset in [1, 2, 3, 5]:
        buff = lib.xlua_pushstruct(state, 40, -2)
        for n in range(2, 7):
            pack = getattr(lib, "xlua_pack_float%d" % n)
            unpack = getattr(lib, "xlua_unpack_float%d" % n)
            pack.argtypes = [P, C.c_int] + [C.c_float] * n
            unpack.argtypes = [P, C.c_int] + [C.POINTER(C.c_float)] * n
            values = [i + 0.5 for i in range(n)]
            outs = [C.c_float() for _ in range(n)]
            assert pack(buff, offset, *values) == 1
            assert unpack(buff, offset, *[C.byref(o) for o in outs]) == 1
            assert [o.value for o in outs] == values, (n, offset)
        scale, sign, hi, lo64 = C.c_uint8(), C.c_uint8(), C.c_int(), C.c_uint64()
        lib.xlua_pack_decimal.argtypes = [P, C.c_int, C.POINTER(C.c_int)]
        lib.xlua_unpack_decimal.argtypes = [P, C.c_int] + [C.POINTER(t) for t in
                                                           (C.c_uint8, C.c_uint8, C.c_int, C.c_uint64)]
        # System.Decimal memory: flags (scale in byte 2, sign in byte 3), hi, lo, mid.
        assert lib.xlua_pack_decimal(buff, offset, (C.c_int * 4)(0x00030000 | -2**31, 7, 5, 6)) == 1
        assert lib.xlua_unpack_decimal(buff, offset, C.byref(scale), C.byref(sign), C.byref(hi), C.byref(lo64)) == 1
        assert (scale.value, sign.value, hi.value, lo64.value) == (3, 0x80, 7, 5 | 6 << 32), offset
        lib.lua_settop(state, 0)
    # C# passes the address of a field, and a struct with Pack = 1 has one anywhere.
    buff = lib.xlua_pushstruct(state, 24, -2)
    for i in range(24):
        C.c_uint8.from_address(buff + 8 + i).value = i + 1
    for name, width, n in [("int8_t", 1, 1), ("int16_t", 2, 1), ("int32_t", 4, 1), ("int64_t", 8, 1), ("float", 4, 1), ("double", 8, 1)] + \
            [("float%d" % n, 4, n) for n in range(2, 7)]:
        for shift in [1, 2, 4, 7]:
            out = C.create_string_buffer(48)
            at = (C.addressof(out) + 15) // 16 * 16 + shift
            unpack = getattr(lib, "xlua_unpack_" + name)
            unpack.argtypes = [P, C.c_int] + [P] * n
            assert unpack(buff, 0, *[at + i * width for i in range(n)]) == 1
            assert C.string_at(at, width * n) == bytes(range(1, width * n + 1)), (name, shift)
    lib.lua_settop(state, 0)


def check_global_state_key(state):
    """xlua_gl gives one value for a state and all its threads, across collections, and
    another for another state: ObjectTranslatorPool finds an env's translator by it. On
    LuaJIT it reads lua_State through lj_obj.h, so the library must have the layout xlua.c
    was compiled for: with a library built without GC64 it read the next field too and
    changed from call to call (windows-host.yml run 40642149114). 64-bit LuaJIT is now
    GC64 only; xlua.c and build/CMakeLists.txt refuse the other mode."""
    lib.xlua_gl.argtypes = [P]
    lib.xlua_gl.restype = P
    lib.lua_newthread.argtypes = [P]
    lib.lua_newthread.restype = P
    key = lib.xlua_gl(state)
    assert key, "xlua_gl returned NULL"
    thread = lib.lua_newthread(state)
    for _ in range(10):
        run(state, "local t = {} for i = 1, 2000 do t[i] = {} end collectgarbage() "
                   "local co = coroutine.create(function() coroutine.yield() end) coroutine.resume(co)")
        assert lib.xlua_gl(state) == key and lib.xlua_gl(thread) == key, \
            "xlua_gl changed: %r, thread %r, first %r" % (lib.xlua_gl(state), lib.xlua_gl(thread), key)
    lib.lua_settop(state, -2)
    other = lib.luaL_newstate()
    try:
        assert lib.xlua_gl(other) not in (None, key), "a second state got the same xlua_gl"
    finally:
        lib.lua_close(other)


def check_exported_helpers(state):
    # Exports that no C# code calls, kept for native plugins that extend xLua.
    for name, args, res in [("xlua_get_registry_index", [], C.c_int), ("lua_createtable", [P, C.c_int, C.c_int], None),
                            ("luaL_ref", [P, C.c_int], C.c_int), ("xlua_rawgeti", [P, C.c_int, C.c_int64], None),
                            ("xlua_rawseti", [P, C.c_int, C.c_int64], None), ("xlua_pushinteger", [P, C.c_int], None),
                            ("lua_pushstring", [P, C.c_char_p], P), ("lua_gettop", [P], C.c_int),
                            ("xlua_newstruct", [P, C.c_int, C.c_int], P), ("xlua_tostruct", [P, C.c_int, C.c_int], P),
                            ("xlua_ref_indirect", [P, C.c_int], C.c_int), ("xlua_getref_indirect", [P, C.c_int, C.c_int], None)]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = res
    registry = lib.xlua_get_registry_index()

    # xlua_tostruct accepts a struct only when metatable[1] is the expected reference.
    lib.lua_createtable(state, 0, 0)
    meta = lib.luaL_ref(state, registry)
    lib.xlua_rawgeti(state, registry, meta)
    lib.xlua_pushinteger(state, meta)
    lib.xlua_rawseti(state, -2, 1)
    lib.lua_settop(state, 0)
    # A negative size wrapped to a tiny allocation with a length near 2^32;
    # it now pushes nil and returns NULL. Size 0 is still a valid empty struct.
    for size in (-1, -8, -9, -2**31):
        assert lib.xlua_newstruct(state, size, meta) is None, size
        assert lib.lua_gettop(state) == 1 and lib.lua_type(state, -1) == 0, size  # LUA_TNIL
        lib.lua_settop(state, 0)
    empty = lib.xlua_newstruct(state, 0, meta)
    assert empty is not None and lib.xlua_tostruct(state, -1, meta) == empty
    assert C.c_uint.from_address(empty - 4).value == 0  # the len header
    lib.lua_settop(state, 0)
    data = lib.xlua_newstruct(state, 8, meta)
    C.c_int64.from_address(data).value = -42
    assert lib.xlua_tostruct(state, -1, meta) == data
    assert C.c_int64.from_address(lib.xlua_tostruct(state, -1, meta)).value == -42
    assert lib.xlua_tostruct(state, -1, meta + 1) is None
    lib.xlua_pushinteger(state, 1)
    assert lib.xlua_tostruct(state, -1, meta) is None
    lib.lua_settop(state, 0)
    # No metatable, or a metatable whose [1] is not a number.
    push_userdata(state, 16)
    assert lib.xlua_tostruct(state, -1, meta) is None
    lib.lua_settop(state, 0)
    lib.lua_createtable(state, 0, 0)
    lib.lua_pushstring(state, b"1")
    lib.xlua_rawseti(state, -2, 1)
    string_meta = lib.luaL_ref(state, registry)
    lib.xlua_pushstruct(state, 8, string_meta)
    assert lib.xlua_tostruct(state, -1, string_meta) is None
    lib.lua_settop(state, 0)

    # xlua_ref_indirect stores the top value in a referenced table and pops it.
    lib.lua_createtable(state, 0, 0)
    table = lib.luaL_ref(state, registry)
    lib.lua_pushstring(state, b"indirect")
    ref = lib.xlua_ref_indirect(state, table)
    assert lib.lua_gettop(state) == 0
    lib.xlua_getref_indirect(state, table, ref)
    assert lib.lua_tolstring(state, -1, None) == b"indirect"
    lib.lua_settop(state, 0)

    # Upstream's debug print helpers call the global print. They are not LUA_API
    # (build/xlua.c), so a Windows DLL does not export them.
    if sys.platform == "win32" and not hasattr(lib, "print_top"):
        return
    for name, args in [("print_top", [P]), ("print_str", [P, C.c_char_p]), ("print_value", [P, C.c_char_p, C.c_int])]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = None
    run(state, "printed = {} saved_print = print print = function(...) printed[#printed + 1] = table.concat({...}, ' ') end")
    lib.lua_pushstring(state, b"top value")
    lib.print_top(state)
    lib.print_str(state, b"a string")
    lib.print_value(state, b"label", -1)
    assert lib.lua_gettop(state) == 1
    lib.lua_settop(state, 0)
    run(state, """
print = saved_print
assert(#printed == 3, #printed)
assert(printed[1] == "top value" and printed[2] == "a string" and printed[3] == "label top value", table.concat(printed, "|"))
printed, saved_print = nil
""")


def check_value_helpers(state):
    # Type checks in the helpers the managed bridge calls for every argument.
    for name, args, res in [("xlua_gc", [P, C.c_int, C.c_int], C.c_int),
                            ("xlua_tocsobj_safe", [P, C.c_int], C.c_int), ("xlua_tocsobj_fast", [P, C.c_int], C.c_int),
                            ("xlua_gettypeid", [P, C.c_int], C.c_int),
                            ("xlua_is_eq_str", [P, C.c_int, C.c_char_p, C.c_int], C.c_int)]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = res
    # Operation numbers no runtime defines return -1 (Lua 5.4 has 10 and 11).
    for what in [-1, -100, 8, 1000]:
        assert lib.xlua_gc(state, what, 0) == -1, what
    if lua_version(state) == "Lua 5.4":
        # Lua 5.4's lua_gc is variadic: LUA_GCGEN (10) reads two ints and LUA_GCINC
        # (11) three, but xlua_gc passed data only, so the rest were whatever the
        # registers or the stack held (CodeQL cpp/unterminated-variadic-call,
        # docs/research/codeql-extended.md). They are 0 now: "leave unchanged".
        lib.xlua_gc(state, 7, 200)  # LUA_GCSETSTEPMUL
        assert lib.xlua_gc(state, 10, 0) == 11  # LUA_GCGEN returns the previous mode, LUA_GCINC
        assert lib.xlua_gc(state, 11, 0) == 10  # back to incremental, pause unchanged
        assert lib.xlua_gc(state, 7, 200) == 200, "LUA_GCINC changed the step multiplier"
    # A C# object is a userdata holding its object pool index, with a tagged metatable.
    obj_meta = tagged_meta(state)
    C.c_int.from_address(push_userdata(state, 4)).value = 12
    lib.xlua_rawgeti(state, REGISTRY, obj_meta)
    lib.lua_setmetatable(state, -2)
    # The fast reader takes an argument, a positive index, without Lua's API.
    def fast():
        value = lib.xlua_tocsobj_fast(state, lib.lua_gettop(state))
        assert value == lib.xlua_tocsobj_fast(state, -1)
        return value

    assert lib.xlua_tocsobj_fast(state, 1000) == -1  # no such argument
    C.c_int.from_address(push_userdata(state, 4, 1)).value = 14  # a user value moves the block (Lua 5.4+)
    assert fast() == 14
    lib.lua_settop(state, -2)
    assert lib.xlua_tocsobj_safe(state, -1) == 12
    assert fast() == 12
    # Without a metatable, or with one that lacks the tag, it is not a C# object.
    C.c_int.from_address(push_userdata(state, 4)).value = 13
    assert lib.xlua_tocsobj_safe(state, -1) == -1
    assert fast() == 13
    lib.lua_createtable(state, 0, 0)
    lib.lua_setmetatable(state, -2)
    assert lib.xlua_tocsobj_safe(state, -1) == -1
    lib.xlua_pushinteger(state, 12)
    assert lib.xlua_tocsobj_safe(state, -1) == -1
    assert fast() == -1
    # A light userdata is an address, not a block: obj.Method(ptr) with a C# IntPtr
    # made the fast reader read the int at ptr. Neither reader takes one, also not
    # with the bridge tag in the metatable that all light userdata share.
    index_box = C.c_int(12)
    lib.lua_pushlightuserdata(state, C.addressof(index_box))
    assert fast() == -1
    assert lib.xlua_tocsobj_safe(state, -1) == -1
    lib.xlua_rawgeti(state, REGISTRY, obj_meta)
    lib.lua_setmetatable(state, -2)
    assert lib.xlua_tocsobj_safe(state, -1) == -1
    lib.lua_pushnil(state)
    lib.lua_setmetatable(state, -2)
    # A userdata too small for the index (LuaJIT's newproxy() has 0 bytes).
    for size in (0, 3):
        push_userdata(state, size)
        assert fast() == -1, size
    lib.lua_settop(state, 0)
    # xlua_gettypeid: [1] of the metatable of a userdata, else -1.
    lib.xlua_pushstruct(state, 8, tagged_meta(state, 77))
    assert lib.xlua_gettypeid(state, -1) == 77
    lib.xlua_pushstruct(state, 8, tagged_meta(state))
    assert lib.xlua_gettypeid(state, -1) == -1
    lib.xlua_pushstruct(state, 8, -2)
    assert lib.xlua_gettypeid(state, -1) == -1
    for push in [lambda: lib.xlua_pushinteger(state, 77), lambda: lib.lua_pushstring(state, b"77"),
                 lambda: lib.lua_pushlightuserdata(state, lib.xlua_tag()), lambda: lib.lua_createtable(state, 0, 0)]:
        push()
        assert lib.xlua_gettypeid(state, -1) == -1
    lib.lua_settop(state, 0)
    # A positive index, as C# gives, has a way of its own: whatever [1] is, both say the same.
    for number, expected in [(77.0, 77), (0.0, 0), (2.0**31 - 1, 2**31 - 1), (-1.0, None), (2.0**31, None), (1e300, None), (5.5, None), (float("nan"), None),
                             (float("inf"), None), ("77", -1), (None, -1), (77, 77)]:
        lib.lua_createtable(state, 0, 0)
        if isinstance(number, float):
            lib.lua_pushnumber(state, number)
        elif isinstance(number, str):
            lib.lua_pushstring(state, number.encode())
        elif number is None:
            lib.lua_pushnil(state)
        else:
            lib.xlua_pushinteger(state, number)
        lib.xlua_rawseti(state, -2, 1)
        lib.xlua_pushstruct(state, 8, lib.luaL_ref(state, REGISTRY))
        here = lib.xlua_gettypeid(state, 1)
        assert here == lib.xlua_gettypeid(state, -1) and (expected is None or here == expected) and lib.lua_gettop(state) == 1, (number, here)
        lib.lua_settop(state, 0)
    for push in [lambda: lib.xlua_pushinteger(state, 77), lambda: lib.lua_pushlightuserdata(state, lib.xlua_tag()), lambda: lib.lua_createtable(state, 0, 0),
                 lambda: push_userdata(state, 8)]:
        push()
        assert lib.xlua_gettypeid(state, 1) == -1 and lib.xlua_gettypeid(state, 2) == -1
        lib.lua_settop(state, 0)
    # xlua_is_eq_str compares the bytes of a string only, embedded NULs included.
    push_results(state, 'return "ab\\0c", "ab", 12, "12"', 4)
    assert lib.xlua_is_eq_str(state, 1, b"ab\0c", 4) == 1
    assert lib.xlua_is_eq_str(state, 1, b"ab\0d", 4) == 0
    assert lib.xlua_is_eq_str(state, 1, b"ab", 2) == 0
    assert lib.xlua_is_eq_str(state, 2, b"ab", 2) == 1
    assert lib.xlua_is_eq_str(state, 2, b"", 0) == 0
    assert lib.xlua_is_eq_str(state, 3, b"12", 2) == 0
    assert lib.xlua_is_eq_str(state, 4, b"12", 2) == 1
    # A negative length never matches (it is not converted to a huge size_t).
    assert lib.xlua_is_eq_str(state, 2, b"ab", -1) == 0
    lib.lua_settop(state, 0)


def check_struct_accessors(state):
    # xlua.genaccessor(offset, type) returns getter, setter and a no-op; the
    # accessors reject anything but a struct big enough for the field.
    size = 16
    buff = lib.xlua_pushstruct(state, size, -2)
    lib.lua_setglobal(state, b"s")
    C.c_int.from_address(push_userdata(state, size + 8)).value = 7  # not a struct header
    lib.lua_setglobal(state, b"u")
    lib.lua_pushlightuserdata(state, buff)  # the struct's own address as light userdata
    lib.lua_setglobal(state, b"lud")
    run(state, """
local jit = jit ~= nil
local widths = {[0] = 1, 1, 2, 2, 4, 4, 8, 8, 4, 8}
local function raises(text, f, ...)
    local ok, err = pcall(f, ...)
    assert(not ok and tostring(err):find(text, 1, true), tostring(err))
end
local function roundtrip(get, set, value, expected)
    set(s, value)
    local got = get(s)
    if jit and type(got) == "userdata" then
        -- LuaJIT returns 64-bit fields as int64 userdata; UINT_ESPECIALLY adds "U".
        got = tostring(got):gsub("U$", "")
        expected = tostring(expected)
    end
    assert(got == expected, string.format("%s -> %s, expected %s", tostring(value), tostring(got), tostring(expected)))
end
-- Integer fields wrap like a C cast; floats keep float precision.
local cases = {
    [0] = {{127, 127}, {128, -128}, {-129, 127}, {-1, -1}, {-128, -128}, {127.0, 127}, {-128.0, -128}},
    {{255, 255}, {256, 0}, {-1, 255}, {0, 0}, {255.0, 255}},
    {{32767, 32767}, {32768, -32768}, {-1, -1}},
    {{65535, 65535}, {65536, 0}, {-1, 65535}},
    {{2147483647, 2147483647}, {2147483648, -2147483648}, {-1, -1}},
    {{4294967295, 4294967295}, {7, 7}, {4294967296, 0}, {-1, 4294967295}, {-2.0, 4294967294}, {1e10, 1410065408}},
    {{-5, -5}, {0, 0}},
    {{5, 5}, {0, 0}},
    {{0.5, 0.5}, {-2, -2}, {1 / 0, 1 / 0}},
    {{1 / 3, 1 / 3}, {-1e300, -1e300}},
}
if not jit then
    table.insert(cases[6], {math.mininteger, math.mininteger})
    table.insert(cases[7], {-1, -1})  -- a ulong shares the signed representation
end
for t = 0, 9 do
    local w = widths[t]
    for _, offset in ipairs({0, 1, 16 - w}) do
        local get, set, nop = xlua.genaccessor(offset, t)
        assert(select("#", nop(s)) == 0)
        for _, case in ipairs(cases[t]) do roundtrip(get, set, case[1], case[2]) end
    end
    -- One byte past the end of the struct.
    get, set = xlua.genaccessor(16 - w + 1, t)
    raises("invalid c# struct!", get, s)
    raises("invalid c# struct!", set, s, 1)
    get, set = xlua.genaccessor(0, t)
    for _, bad in ipairs({5, "x", {}, lud, u, print}) do
        raises("invalid c# struct!", get, bad)
        raises("invalid c# struct!", set, bad, 1)
    end
    raises("invalid c# struct!", get)
    -- The offset is the closures' upvalue; debug.setupvalue can make it negative.
    assert(debug.setupvalue(get, 1, -1) == "" and debug.setupvalue(set, 1, -w) == "")
    raises("invalid c# struct!", get, s)
    raises("invalid c# struct!", set, s, 1)
end
-- Setters take a number or a string Lua converts to one (lua_isnumber), and
-- on LuaJIT a 64-bit field also takes an int64/uint64 userdata. Any other
-- value raises and leaves the field unchanged; upstream stored 0.
local accepted = {
    [0] = {{"12", 12}, {" -3 ", -3}, {3.0, 3}, {"1e2", 100}},
    {{"12", 12}, {3.0, 3}},
    {{"-12", -12}, {3.0, 3}},
    {{"12", 12}, {3.0, 3}},
    {{"0x10", 16}, {"-7", -7}, {3.0, 3}},
    {{"12", 12}, {"-1", 4294967295}, {"3.0", 3}, {3.0, 3}},
    {{"-12", -12}, {3.0, 3}, {uint64.parse("5"), 5}},
    {{"12", 12}, {3.0, 3}, {uint64.parse("5"), 5}},
    {{"0.5", 0.5}, {"-2", -2}, {7, 7}},
    {{"0.25", 0.25}, {"1e300", 1e300}, {7, 7}},
}
-- The 64-bit fields take -2^63 and 2^53 as floats: both have integer values.
-- A UINT_ESPECIALLY uint64 field reads -2^63 back as the unsigned 2^63.
local distinct = jit and tostring(uint64.parse("1")) == "1U"
for _, t in ipairs({6, 7}) do
    local min = (t == 7 and distinct) and "9223372036854775808" or "-9223372036854775808"
    table.insert(accepted[t], {-2^63, jit and min or math.mininteger})
    table.insert(accepted[t], {2^53, jit and "9007199254740992" or 9007199254740992})
end
local rejected = {{nil, "nil"}, {true, "boolean"}, {false, "boolean"}, {{}, "table"},
                  {"x", "string"}, {"", "string"}, {"12abc", "string"}, {print, "function"},
                  {u}, {lud}, {coroutine.create(function() end), "thread"}}
for t = 0, 9 do
    local get, set = xlua.genaccessor(0, t)
    for _, case in ipairs(accepted[t]) do roundtrip(get, set, case[1], case[2]) end
    set(s, 9)
    local before = tostring(get(s))
    for _, case in ipairs(rejected) do
        raises("bad argument #2", set, s, case[1])
        raises("number expected, got " .. (case[2] or ""), set, s, case[1])
        assert(tostring(get(s)) == before, t)
    end
    raises("number expected, got no value", set, s)
    assert(tostring(get(s)) == before, t)
    -- A bad struct is reported before a bad value.
    raises("invalid c# struct!", set, u, nil)
end
-- An integer field takes a number by Lua 5.3's rule (luaL_checkinteger), on
-- every runtime: a fraction, NaN, an infinity or a value outside the 64-bit
-- range raises and leaves the field unchanged. Upstream stored 0 on Lua 5.3+
-- and the truncated value on LuaJIT; uint32 truncated and wrapped everywhere.
local noint = {2.75, -2.75, 0.5, -0.5, "2.75", "-0.5", 0/0, 1/0, -1/0, 2^63, -2^64, 1e300, "1e300"}
for t = 0, 7 do
    local get, set = xlua.genaccessor(0, t)
    set(s, 9)
    local before = tostring(get(s))
    for _, v in ipairs(noint) do
        raises("bad argument #2", set, s, v)
        raises("(number has no integer representation)", set, s, v)
        assert(tostring(get(s)) == before, t)
    end
end
local get64, set64 = xlua.genaccessor(0, 6)
set64(s, uint64.parse("9223372036854775808"))  -- 2^63: INT64_MIN as int64
assert(tostring(get64(s)) == "-9223372036854775808")
set64(s, get64(s))  -- what the getter returns is accepted back
assert(tostring(get64(s)) == "-9223372036854775808")
local getf, setf = xlua.genaccessor(0, 8)
setf(s, 1 / 3)
assert(getf(s) ~= 1 / 3 and math.abs(getf(s) - 1 / 3) < 1e-7)
raises("offset must larger than 0", xlua.genaccessor, -1, 4)
raises("unknow tag[10]", xlua.genaccessor, 0, 10)
raises("unknow tag[-1]", xlua.genaccessor, 0, -1)
""")
    header = (C.c_int.from_address(buff).value, C.c_uint.from_address(buff + 4).value)
    assert header == (-1, size), header
    run(state, "s, u, lud = nil, nil, nil")


def check_struct_clone(state):
    # xlua.structclone copies a tagged struct and refuses everything else.
    meta = tagged_meta(state, 5)
    buff = lib.xlua_pushstruct(state, 12, meta)
    C.memmove(buff + 8, b"0123456789ab", 12)
    lib.lua_setglobal(state, b"tagged")
    lib.xlua_pushstruct(state, 12, -2)
    lib.lua_setglobal(state, b"untagged")
    lib.lua_createtable(state, 0, 0)  # a metatable without the tag
    lib.xlua_pushstruct(state, 12, lib.luaL_ref(state, REGISTRY))
    lib.lua_setglobal(state, b"plainmeta")
    # A C# object: tagged metatable, but its first int is a pool index.
    C.c_int.from_address(push_userdata(state, 4)).value = 3
    lib.xlua_rawgeti(state, REGISTRY, meta)
    lib.lua_setmetatable(state, -2)
    lib.lua_setglobal(state, b"object")
    lib.lua_pushlightuserdata(state, buff)
    lib.lua_setglobal(state, b"lud")
    run(state, """
local copy = xlua.structclone(tagged)
assert(type(copy) == "userdata" and not rawequal(copy, tagged))
assert(rawequal(debug.getmetatable(copy), debug.getmetatable(tagged)))
local get, set = xlua.genaccessor(0, 4)
assert(get(copy) == get(tagged))
set(copy, 1)
assert(get(copy) == 1 and get(tagged) ~= 1)
local getlast = xlua.genaccessor(11, 1)
assert(getlast(copy) == string.byte("b"))
assert(not pcall(xlua.genaccessor(12, 1), copy))
for _, bad in ipairs({untagged, plainmeta, object, lud, {}, 1}) do
    local ok, err = pcall(xlua.structclone, bad)
    assert(not ok and tostring(err):find("invalid c# struct!", 1, true), tostring(err))
end
assert(not pcall(xlua.structclone))
tagged, untagged, plainmeta, object, lud = nil
""")
    lib.lua_settop(state, 0)


def check_c_function_result(state):
    """A lua_CFunction returns an int, and the ABI of x64 leaves the upper half of the result
    register undefined. LuaJIT's interpreter took all of it for the number of results and read
    far outside the stack (build/LUA_PATCHES.md). Python's ctypes leaves such a value on Windows;
    this callback returns one everywhere."""
    lib.lua_pushcclosure.argtypes = [P, P, C.c_int]
    lib.lua_pushcclosure.restype = None

    @C.CFUNCTYPE(C.c_int64, P)
    def answer(L):
        lib.lua_pushnumber(L, 42.0)
        return 0x7f5400000001
    lib.lua_pushcclosure(state, C.cast(answer, P), 0)
    lib.lua_setglobal(state, b"answer")
    run(state, """
        for i = 1, 200 do
            local x, y = answer()
            assert(x == 42 and y == nil)
            assert(select("#", answer()) == 1)
        end
    """)


def check_struct_finalizer(state):
    """LuaJIT keeps xLua's structs out of its list of userdata (build/LUA_PATCHES.md), where
    the collector looks for __gc. A metatable with __gc that a struct gets later, through
    debug.setmetatable, must put it back at any point of a collection, and nothing may be
    lost or freed twice. The rules are PUC Lua's, so every runtime runs the same checks: a
    __gc counts when it is in the metatable at that moment, not when it is added later."""
    for name, args, res in [("lua_pushcclosure", [P, P, C.c_int], None), ("luaL_openlibs", [P], None),
                            ("lua_setfield", [P, C.c_int, C.c_char_p], None), ("lua_pushvalue", [P, C.c_int], None)]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = res
    meta = tagged_meta(state, 5)

    @CSFunction
    def push(L):
        lib.xlua_pushstruct(L, 12, meta)
        return 1
    lib.lua_pushcclosure(state, C.cast(push, P), 0)
    lib.lua_setglobal(state, b"push")
    lib.xlua_rawgeti(state, REGISTRY, meta)
    lib.lua_setglobal(state, b"meta")
    run(state, """
local get, set = xlua.genaccessor(0, 4)
local function clean() collectgarbage() collectgarbage() end
clean()
local before = collectgarbage("count")
for i = 1, 100000 do push() end
clean()
assert(collectgarbage("count") < before + 100, "dead structs stay")

-- A finalizer runs once for each struct that got one, and sees the struct, at every step of the collector.
local expected, seen, wrong, kept = 0, {}, 0, {}
local finalized = {__gc = function(s)
    local id = get(s)
    if id == 0 or seen[id] then wrong = wrong + 1 end
    seen[id] = true
end}
local held = {}
for i = 1, 200 do held[i] = push() set(held[i], 0) end
for round = 1, 20 do
    for i = 1, 2000 do
        local s = i % 3 == 0 and xlua.structclone(held[i % 200 + 1]) or push()
        set(s, 0)
        if i % 7 == 0 then held[i % 200 + 1] = s end
        if i % 5 == 0 then
            local old = held[(i * 31) % 200 + 1] -- old, with a random color, and new
            for _, x in ipairs({old, s}) do
                if get(x) == 0 then
                    expected = expected + 1
                    set(x, expected)
                    debug.setmetatable(x, finalized)
                end
            end
            for k = 1, 200 do if get(held[k]) ~= 0 then held[k] = push() set(held[k], 0) end end
        end
        if i % 11 == 0 then collectgarbage("step", (i % 4)) end
    end
end
clean() clean()
local n = 0
for _ in pairs(seen) do n = n + 1 end
assert(wrong == 0, wrong .. " finalizers saw a wrong struct")
assert(n == expected and n > 1000, n .. " of " .. expected .. " finalizers ran")

-- A second metatable with __gc, a metatable without, and nil.
local count = 0
local other = {__gc = function() count = count + 1 end}
for i = 1, 10 do
    local s = push()
    debug.setmetatable(s, {__gc = function() count = count + 100 end})
    debug.setmetatable(s, other)
    local t = push()
    debug.setmetatable(t, other)
    debug.setmetatable(t, {})
    debug.setmetatable(push(), nil)
end
clean() clean()
assert(count == 10, count)

-- A __gc added to the metatable that structs already have counts for later ones.
count = 0
local early = push()
meta.__gc = other.__gc
early = nil
clean() clean()
assert(count == 0, "a __gc that came later ran")
push()
clean() clean()
assert(count == 1, count)
meta.__gc = nil

-- One that is alive when the state closes.
at_close = push()
set(at_close, 77)
debug.setmetatable(at_close, {__gc = function(s) if get(s) == 77 and closed then closed() end end})
push, meta = nil
""")
    lib.lua_settop(state, 0)

    # lua_close runs that finalizer and gives all memory back.
    closing = lib.luaL_newstate()
    lib.luaL_openlibs(closing)
    lib.luaopen_xlua(closing)
    closed = []

    @CSFunction
    def on_close(L):
        closed.append(1)
        return 0
    meta = tagged_meta(closing, 5)
    for i in range(1000):
        lib.xlua_pushstruct(closing, 12, meta)
        lib.lua_settop(closing, 0)
    lib.lua_createtable(closing, 0, 0)
    lib.lua_pushcclosure(closing, C.cast(on_close, P), 0)
    lib.lua_setfield(closing, -2, b"__gc")
    for i in range(3):
        lib.xlua_pushstruct(closing, 12, meta)
        lib.lua_pushvalue(closing, 1)
        lib.lua_setmetatable(closing, -2)
        lib.lua_setglobal(closing, b"s%d" % i)
    lib.lua_close(closing)
    assert len(closed) == 3, closed


def check_struct_bounds(state):
    """The struct helpers check the userdata's length before they trust its header
    (docs/research/crash-inventory.md, item 10; owner decision of 2026-10-28): the
    accessors of xlua.genaccessor, xlua.structclone and xlua_tostructbuffer, which
    C# reads a struct argument through before the pack and unpack helpers. A
    userdata shorter than the header (LuaJIT's newproxy() is 0 bytes) or one whose
    header claims more bytes than its block holds was read, and by the setters and
    pack helpers written, past its end. Before the fix the accessor below read and
    wrote bytes 16 to 19 of a 12-byte block and structclone copied 16 bytes out of it."""
    lib.xlua_tostructbuffer.argtypes = [P, C.c_int, C.c_int]
    lib.xlua_tostructbuffer.restype = P
    lib.xlua_unpack_int32_t.argtypes = [P, C.c_int, C.POINTER(C.c_int)]
    lib.xlua_pack_int32_t.argtypes = [P, C.c_int, C.c_int]
    meta = tagged_meta(state, 5)
    real = lib.xlua_pushstruct(state, 16, meta)
    C.memset(real + 8, 0, 16)
    assert lib.xlua_tostructbuffer(state, -1, 5) == real and lib.xlua_tostructbuffer(state, -1, 6) is None
    lib.lua_setglobal(state, b"real")
    # A 12-byte block (header and 4 bytes) whose header says 16 bytes follow.
    liar = push_userdata(state, 12)
    C.c_int.from_address(liar).value = -1
    C.c_uint.from_address(liar + 4).value = 16
    C.memset(liar + 8, 0, 4)
    lib.xlua_rawgeti(state, REGISTRY, meta)
    lib.lua_setmetatable(state, -2)
    lib.xlua_tostruct.argtypes, lib.xlua_tostruct.restype = [P, C.c_int, C.c_int], P
    assert lib.xlua_tostructbuffer(state, -1, 5) is None and lib.xlua_tostruct(state, -1, 5) is None
    lib.lua_setglobal(state, b"liar")
    # Shorter than the header: xlua_tostruct gave the address behind the block.
    push_userdata(state, 2)
    lib.xlua_rawgeti(state, REGISTRY, meta)
    lib.lua_setmetatable(state, -2)
    assert lib.xlua_tostruct(state, -1, 5) is None
    lib.lua_settop(state, 0)
    # A 24-byte block whose header says only 4 bytes follow: the header limits the fields.
    roomy = push_userdata(state, 24)
    C.memset(roomy, 0, 24)
    C.c_int.from_address(roomy).value = -1
    C.c_uint.from_address(roomy + 4).value = 4
    lib.lua_setglobal(state, b"roomy")
    # Blocks shorter than the header, every byte 0xff (fake_id -1, len 2^32 - 1).
    for size in range(8):
        tiny = push_userdata(state, size)
        if size:
            C.memset(tiny, 0xff, size)
        lib.xlua_rawgeti(state, REGISTRY, meta)
        lib.lua_setmetatable(state, -2)
        assert lib.xlua_tostructbuffer(state, -1, 5) is None, size
        lib.lua_setglobal(state, ("tiny%d" % size).encode())
    # The header fits the block exactly; the header of a C# object does not start with -1.
    exact = push_userdata(state, 8)
    C.c_int.from_address(exact).value = -1
    C.c_uint.from_address(exact + 4).value = 0
    assert lib.xlua_tostructbuffer(state, -1, -1) == exact  # no metatable: type id -1
    C.c_int.from_address(exact).value = 3
    assert lib.xlua_tostructbuffer(state, -1, -1) is None
    lib.lua_pushlightuserdata(state, real)
    assert lib.xlua_tostructbuffer(state, -1, -1) is None
    lib.lua_pushnumber(state, 1.0)
    assert lib.xlua_tostructbuffer(state, -1, -1) is None
    assert lib.lua_type(state, -1) == 3  # LuaJIT's lua_objlen would turn a number into a string
    lib.lua_settop(state, 0)
    # What C# does with a refused userdata: the helpers return false for NULL.
    field = C.c_int(7)
    assert lib.xlua_unpack_int32_t(None, 0, C.byref(field)) == 0 and field.value == 7
    assert lib.xlua_pack_int32_t(None, 0, 1) == 0
    out = (C.c_double * 6)()  # room for any helper's results
    for kind, ctype in [("int8_t", C.c_int8), ("int16_t", C.c_int16), ("int32_t", C.c_int32),
                        ("int64_t", C.c_int64), ("float", C.c_float), ("double", C.c_double)]:
        getattr(lib, "xlua_pack_" + kind).argtypes = [P, C.c_int, ctype]
        getattr(lib, "xlua_unpack_" + kind).argtypes = [P, C.c_int, P]
        assert getattr(lib, "xlua_pack_" + kind)(None, 0, ctype(1)) == 0, kind
        assert getattr(lib, "xlua_unpack_" + kind)(None, 0, C.cast(out, P)) == 0, kind
    ptrs = [C.cast(C.byref(out, 8 * i), P) for i in range(6)]
    for n in range(2, 7):
        getattr(lib, "xlua_pack_float%d" % n).argtypes = [P, C.c_int] + [C.c_float] * n
        getattr(lib, "xlua_unpack_float%d" % n).argtypes = [P, C.c_int] + [P] * n
        assert getattr(lib, "xlua_pack_float%d" % n)(None, 0, *([1.0] * n)) == 0, n
        assert getattr(lib, "xlua_unpack_float%d" % n)(None, 0, *ptrs[:n]) == 0, n
    lib.xlua_pack_decimal.argtypes = [P, C.c_int, P]
    lib.xlua_unpack_decimal.argtypes = [P, C.c_int, P, P, P, P]
    decimal = (C.c_int * 4)(1, 0, 0, 0)
    assert lib.xlua_pack_decimal(None, 0, C.cast(decimal, P)) == 0
    assert lib.xlua_unpack_decimal(None, 0, *ptrs[:4]) == 0
    run(state, """
local function refused(f, ...)
    local ok, err = pcall(f, ...)
    assert(not ok and tostring(err):find("invalid c# struct!", 1, true), tostring(err))
end
-- On LuaJIT the 64-bit fields read back as int64/uint64 userdata.
local function is(v, n) return v == n or tostring(v):match("^" .. n .. "U?$") ~= nil end
for t, w in pairs({[0] = 1, 1, 2, 2, 4, 4, 8, 8, 4, 8}) do
    local get, set = xlua.genaccessor(0, t)
    set(real, 1)
    assert(is(get(real), 1))
    for size = 0, 7 do
        refused(get, _G["tiny" .. size])
        refused(set, _G["tiny" .. size], 1)
    end
    -- In the liar's 4 bytes of data a field is read and written; past them it is refused.
    if w <= 4 then
        set(liar, 2)
        assert(is(get(liar), 2))
    else
        refused(get, liar)
        refused(set, liar, 2)
    end
    get, set = xlua.genaccessor(4, t)
    refused(get, liar)
    refused(set, liar, 2)
end
local getreal = xlua.genaccessor(12, 4)
assert(getreal(real) == 0)
refused(xlua.structclone, liar)
local get4, set4 = xlua.genaccessor(0, 4)
set4(roomy, 3)
assert(get4(roomy) == 3)
get4, set4 = xlua.genaccessor(8, 4)  -- inside the block, past the header's length
refused(get4, roomy)
refused(set4, roomy, 3)
roomy = nil
refused(xlua.structclone, tiny0)
refused(xlua.structclone, tiny7)
assert(xlua.structclone(real) ~= nil)
real, liar = nil
for size = 0, 7 do _G["tiny" .. size] = nil end
""")
    lib.lua_settop(state, 0)


def check_struct_fields(state):
    """xlua_struct_fields replaces the getters and setters of a packed struct by
    descriptors only when the probe, which C# packed, holds each field's value where
    the list says; obj_indexer then reads the block of that type and no other."""
    lib.xlua_struct_probe.argtypes = [P, C.c_uint]
    lib.xlua_struct_probe.restype = P
    lib.xlua_struct_fields.argtypes = [P, C.c_char_p]
    lib.gen_obj_indexer.argtypes = lib.gen_obj_newindexer.argtypes = [P]
    meta = tagged_meta(state, 5)

    def fields(text, floats):
        lib.xlua_rawgeti(state, REGISTRY, meta)
        push_results(state, "getters = {x = math.abs, y = math.abs} setters = {x = math.abs, y = math.abs} return {}, getters, setters", 3)
        probe = lib.xlua_struct_probe(state, 8)
        (C.c_float * 2).from_address(probe + 8)[:] = floats
        done = lib.xlua_struct_fields(state, text)
        assert lib.lua_gettop(state) == 4
        lib.lua_settop(state, 0)
        return done

    functions = "assert(type(getters.x) == 'function' and type(getters.y) == 'function' and type(setters.x) == 'function')"
    # Another order, a value or a field that is not there, and lists that are none.
    for text, floats in [(b"b10 x;", (2, 3)), (b"f49 x;", (2, 3)), (b"f46 x;", (2, 3)), (b"f40/x;", (2, 3)), (b"f40 x", (2, 3)), (b"f40x;", (2, 3)), (b"f40 x;f44 y;", (3, 2)), (b"f40 x;f44 y;", (2, 0)), (b"f40 x;f48 y;", (2, 3)), (b"i40 x;f44 y;", (2, 3)),
                         (b"f40 x;f418446744073709551612 y;", (2, 3)), (b"", (2, 3)), (b"q40 x;", (2, 3)), (b"f40 x;f44", (2, 3)), (b"f40", (2, 3))]:
        assert fields(text, floats) == 0, text
        run(state, functions)
    assert fields(b"f40 x;f44-y;", (2, 3)) == 1
    run(state, "assert(type(getters.x) == 'userdata' and type(getters.y) == 'userdata' and type(setters.x) == 'userdata' and type(setters.y) == 'function')")

    for name, generator, code, n in [(b"read", lib.gen_obj_indexer, "return {}, getters, nil, nil, {}, nil", 6),
                                     (b"write", lib.gen_obj_newindexer, "return setters, nil, nil, {}, nil", 5),
                                     (b"read_base", lib.gen_obj_indexer, "return nil, nil, nil, nil, {}, nil", 6),
                                     (b"write_base", lib.gen_obj_newindexer, "return nil, nil, nil, {}, nil", 5)]:
        push_results(state, code, n)
        generator(state)
        lib.lua_setglobal(state, name)
    real = lib.xlua_pushstruct(state, 8, meta)
    (C.c_float * 2).from_address(real + 8)[:] = (1.5, -2.5)
    lib.lua_setglobal(state, b"real")
    short = lib.xlua_pushstruct(state, 4, meta)  # as a userdata that a script gave the metatable
    C.memset(short + 8, 0, 4)
    lib.lua_setglobal(state, b"short")
    other = lib.xlua_pushstruct(state, 8, tagged_meta(state, 6))
    C.memset(other + 8, 0, 8)
    lib.lua_setglobal(state, b"other")
    C.memset(push_userdata(state, 16), 0, 16)  # nobody's: no metatable, as a library of the host may have
    lib.lua_setglobal(state, b"plain")
    run(state, """
collectgarbage() collectgarbage()
assert(read(real, "x") == 1.5 and read(real, "y") == -2.5 and read(short, "x") == 0)
write(real, "x", 4)
assert(read(real, "x") == 4 and read(real, "y") == -2.5)
-- What is not the plain case goes to the function, here math.abs, which refuses it.
for _, call in ipairs({{read, short, "y"}, {read, other, "x"}, {read, {}, "x"}, {read, 1, "x"}, {read, plain, "x"},
        {write, real, "x", "5"}, {write, real, "y", 5}, {write, other, "x", 5}, {write, real, "x"}}) do
    local ok, message = pcall(call[1], call[2], call[3], call[4])
    assert(ok == (call[2] == 1) and (ok or message:find("number expected")), message)
end
assert(read(real, "x") == 4 and read(real, "y") == -2.5)
-- The same descriptors in the base class of another indexer (upvalue 7 and 6).
debug.setupvalue(read_base, 7, read) debug.setupvalue(write_base, 6, write)
write_base(real, "x", 6)
assert(read_base(real, "x") == 6 and read_base(real, "y") == -2.5)
assert(not pcall(read_base, other, "x") and not pcall(write_base, other, "x", 5))
read_base, write_base = nil
real, short, other, plain, read, write, getters, setters = nil
""")
    lib.lua_settop(state, 0)
    check_struct_field_kinds(state)


def check_struct_field_kinds(state):
    """Every kind of field at an odd offset: the values that obj_indexer and
    obj_newindexer take themselves, and those they leave to the function."""
    luajit = is_luajit(state)
    kinds = [("i1", 1, C.c_int8), ("u1", 1, C.c_uint8), ("i2", 2, C.c_int16), ("u2", 2, C.c_uint16), ("i4", 4, C.c_int32), ("u4", 4, C.c_uint32),
             ("i8", 8, C.c_int64), ("u8", 8, C.c_uint64), ("f4", 4, C.c_float), ("f8", 8, C.c_double), ("b1", 1, C.c_uint8)]
    meta = tagged_meta(state, 7)
    size = sum(width for _, width, _ in kinds)
    lib.xlua_rawgeti(state, REGISTRY, meta)
    names = ", ".join("%s = math.abs" % name for name, _, _ in kinds)
    push_results(state, "getters = {%s} setters = {%s} return {}, getters, setters" % (names, names), 3)
    probe = lib.xlua_struct_probe(state, size)
    offset, text = 0, ""
    for i, (name, width, ctype) in enumerate(kinds):
        ctype.from_buffer((C.c_char * width).from_address(probe + 8 + offset)).value = 1 if name == "b1" else i + 2
        text += "%s%d %s;" % (name, offset, name)
        offset += width
    # A member that the type does not register has no function to stand for.
    text += "b1%d missing;" % (offset - 1)
    assert lib.xlua_struct_fields(state, text.encode()) == 1
    lib.lua_settop(state, 0)
    for name, generator, code, n in [(b"read", lib.gen_obj_indexer, "return {}, getters, nil, nil, {}, nil", 6),
                                     (b"write", lib.gen_obj_newindexer, "return setters, nil, nil, {}, nil", 5)]:
        push_results(state, code, n)
        generator(state)
        lib.lua_setglobal(state, name)
    real = lib.xlua_pushstruct(state, size, meta)
    C.memset(real + 8, 0, size)
    lib.lua_setglobal(state, b"real")
    # Userdata with the struct's metatable that do not hold what it says: a C# object
    # that reflection pushed, a header that is longer than the block, and one that is shorter.
    for name, block, fake_id, length in [(b"object", 8 + size, 3, size), (b"liar", 8, -1, size), (b"roomy", 8 + size, -1, 0)]:
        address = push_userdata(state, block)
        C.memset(address, 0, block)
        C.c_int.from_address(address).value = fake_id
        C.c_uint.from_address(address + 4).value = length
        lib.xlua_rawgeti(state, REGISTRY, meta)
        lib.lua_setmetatable(state, -2)
        lib.lua_setglobal(state, name)
    # Lua 5.4 and 5.5 put the data of a userdata with a user value elsewhere in its block.
    if hasattr(lib, "lua_newuserdatauv"):
        address = push_userdata(state, 8 + size, user_values=1)
        C.memset(address, 0, 8 + size)
        C.c_int.from_address(address).value = -1
        C.c_uint.from_address(address + 4).value = size
        lib.xlua_rawgeti(state, REGISTRY, meta)
        lib.lua_setmetatable(state, -2)
        lib.lua_setglobal(state, b"uservalue")
    # In a getter table only a descriptor is one, whatever the size of the userdata.
    for name, block in [(b"small", 4), (b"large", 64)]:
        C.memset(push_userdata(state, block), 0, block)
        lib.lua_setglobal(state, name)
    run(state, "luajit = %s" % ("true" if luajit else "false") + """
assert(getters.missing == nil and setters.missing == nil)
local function refused(...)
    local ok, message = pcall(...)
    assert(not ok and message:find("number expected"), message)
end
local good = {
    i1 = {0, 127, -128}, u1 = {0, 255}, i2 = {32767, -32768}, u2 = {0, 65535}, i4 = {2147483647, -2147483648},
    u4 = {0, 4294967295}, f4 = {0.5, -3}, f8 = {1e300, 7}, b1 = {true, false},
}
local bad = {
    i1 = {128, -129}, u1 = {-1, 256}, i2 = {32768, -32769}, u2 = {-1, 65536}, i4 = {2147483648, -2147483649},
    u4 = {-1, 4294967296}, f4 = {true}, f8 = {"1"}, b1 = {1, "true"},
}
if luajit then
    assert(type(getters.i8) == "function" and type(getters.u8) == "function" and type(setters.i8) == "function")
else
    good.i8, bad.i8 = {math.maxinteger, math.mininteger}, {1.0}
    assert(read(real, "u8") == 0)
    refused(write, real, "u8", 1) -- C# decides about the sign
end
for name, values in pairs(good) do
    for _, value in ipairs(values) do
        write(real, name, value)
        assert(read(real, name) == value, name)
    end
    local last = read(real, name)
    for _, value in ipairs(bad[name]) do
        refused(write, real, name, value)
        assert(read(real, name) == last, name)
    end
    if name:find("^[iu]") then
        refused(write, real, name, 1.5)
        refused(write, real, name, "1")
        refused(write, real, name, nil)
    end
end
if uservalue then
    write(uservalue, "i4", 5)
    assert(read(uservalue, "i4") == 5 and read(uservalue, "u4") == 0 and read(uservalue, "u2") == 0)
end
for _, wrong in ipairs({object, liar, roomy}) do
    refused(read, wrong, "i4")
    refused(write, wrong, "i4", 1)
end
-- Without arguments, which only a getter table with a metatable can answer.
local descriptor = getters.i4
debug.setmetatable(getters, {__index = function() return descriptor end})
refused(read)
debug.setmetatable(getters, nil)
-- Another value in the place of the tables, which gives a descriptor by its __index.
debug.setmetatable(0, {__index = function() return descriptor end})
for f, call in pairs({[read] = {real, "i4"}, [write] = {real, "i4", "no number"}}) do
    for i = 1, 2 do
        local name, members = debug.getupvalue(f, i)
        if members == getters or members == setters then
            debug.setupvalue(f, i, 5)
            local ok, message = pcall(f, f == read and object or real, call[2], call[3])
            assert(not ok and message:find("attempt to call a nil value"), message)
            debug.setupvalue(f, i, members)
        end
    end
end
debug.setmetatable(0, nil)
for _, other in ipairs({small, large}) do
    getters.odd = other
    local ok, message = pcall(read, real, "odd")
    assert(not ok and message:find("attempt to call a userdata value"), message)
end
real, object, liar, roomy, uservalue, small, large, read, write, getters, setters, luajit = nil
""")
    lib.lua_settop(state, 0)


def check_struct_maths(state):
    """xlua_struct_maths: an operation runs in C only after the samples gave what the
    "C#" function gives, here Python's with each step rounded to a float. Then the
    results, the values that go to the function, and functions that calculate otherwise."""
    lib.xlua_struct_maths.argtypes = [P, C.c_int, C.c_char_p]
    lib.xlua_struct_maths.restype = None
    lib.xlua_tostructbuffer.argtypes = [P, C.c_int, C.c_int]
    lib.xlua_tostructbuffer.restype = P
    lib.lua_pushcclosure.argtypes = [P, P, C.c_int]
    lib.lua_pushboolean.argtypes = [P, C.c_int]
    nan, inf = float("nan"), float("inf")

    def r(x):
        return C.c_float(x).value

    def dot(a, b):
        total = r(a[0] * b[0])
        for x, y in zip(a[1:], b[1:]):
            total = r(total + r(x * y))
        return total

    def divide(x, n):
        if n == 0:
            return nan if x == 0 or x != x else math.copysign(inf, x) * math.copysign(1, n)
        return r(x / n)

    def length(a):
        return r(math.sqrt(dot(a, a)))

    def minus(a, b):
        return [r(x - y) for x, y in zip(a, b)]

    def cross(a, b):
        return [r(r(a[1] * b[2]) - r(a[2] * b[1])), r(r(a[2] * b[0]) - r(a[0] * b[2])), r(r(a[0] * b[1]) - r(a[1] * b[0]))]

    def turn(q, v):
        if len(v) == 4:
            def row(terms):
                p = [r(q[i] * v[j]) for i, j in terms]
                return p
            out = []
            for terms in ([(3, 0), (0, 3), (1, 2), (2, 1)], [(3, 1), (1, 3), (2, 0), (0, 2)], [(3, 2), (2, 3), (0, 1), (1, 0)]):
                p = row(terms)
                out.append(r(r(r(p[0] + p[1]) + p[2]) - p[3]))
            p = row([(3, 3), (0, 0), (1, 1), (2, 2)])
            return out + [r(r(r(p[0] - p[1]) - p[2]) - p[3])]
        d = [r(x * 2) for x in q[:3]]
        def t(i, j): return r(q[i] * d[j])
        m = [[r(1 - r(t(1, 1) + t(2, 2))), r(t(0, 1) - t(3, 2)), r(t(0, 2) + t(3, 1))],
             [r(t(0, 1) + t(3, 2)), r(1 - r(t(0, 0) + t(2, 2))), r(t(1, 2) - t(3, 0))],
             [r(t(0, 2) - t(3, 1)), r(t(1, 2) + t(3, 0)), r(1 - r(t(0, 0) + t(1, 1)))]]
        return [dot(line, v) for line in m]

    # As xLua makes them: [1] is the type's id, the registry's key of the metatable. That of size 2 has a wrong one.
    metas = {2: tagged_meta(state, 99999), 3: tagged_meta(state, 13), 4: tagged_meta(state, 14)}
    for size in (3, 4):
        lib.xlua_rawgeti(state, REGISTRY, metas[size])
        lib.xlua_pushinteger.argtypes = [P, C.c_int]
        lib.xlua_pushinteger(state, metas[size])
        lib.xlua_rawseti(state, -2, 1)
        lib.lua_settop(state, 0)
    keep, calls = [], {}

    def struct(L, values):
        block = lib.xlua_pushstruct(L, 4 * len(values), metas[len(values)])
        (C.c_float * len(values)).from_address(block + 8)[:] = values

    def argument(L, i):
        for size, tag in ((2, 99999), (3, metas[3]), (4, metas[4])):
            block = lib.xlua_tostructbuffer(L, i, tag)
            if block and C.c_uint.from_address(block + 4).value == 4 * size:
                return list((C.c_float * size).from_address(block + 8))
        return lib.lua_tonumberx(L, i, None) if lib.lua_type(L, i) == 3 else None

    # A function as C# registers it: shapes are the arguments it takes, others raise.
    def function(name, compute, *shapes, skip=0):
        calls[name] = 0

        @CSFunction
        def call(L):
            calls[name] += 1
            args = [argument(L, i) for i in range(1 + skip, lib.lua_gettop(L) + 1)]
            if [len(a) if isinstance(a, list) else 0 if a is not None else -1 for a in args] not in [list(s) for s in shapes]:
                lib.lua_pushstring(L, b"invalid arguments")
                return 1
            value = compute(*args)
            if isinstance(value, bool):
                lib.lua_pushboolean(L, value)
            elif isinstance(value, list):
                struct(L, value)
            else:
                lib.lua_pushnumber(L, value)
            return 1
        keep.append(call)
        lib.lua_pushcclosure(state, C.cast(call, P), 0)
        lib.lua_setglobal(state, name.encode())

    if not hasattr(lib, "lua_tonumberx"):
        lib.lua_tonumber.argtypes = [P, C.c_int]
        lib.lua_tonumber.restype = C.c_double
        lib.lua_tonumberx = lambda L, i, _: lib.lua_tonumber(L, i)
    else:
        lib.lua_tonumberx.argtypes = [P, C.c_int, P]
        lib.lua_tonumberx.restype = C.c_double
    scaled = lambda a, b: [r(x * r(b)) for x in a] if isinstance(a, list) else [r(r(a) * x) for x in b]
    entries = []
    for n in (2, 3, 4):
        for name, letter, compute, shapes in [
                ("add", "a", lambda a, b: [r(x + y) for x, y in zip(a, b)], [(n, n)]), ("sub", "s", minus, [(n, n)]),
                ("mul", "m", scaled, [(n, 0), (0, n)]), ("div", "d", lambda a, b: [divide(x, r(b)) for x in a], [(n, 0)]),
                ("unm", "n", lambda a, b=None: [-x for x in a], [(n,), (n, n)]), ("eq", "e", lambda a, b: dot(minus(a, b), minus(a, b)) < r(9.99999944e-11), [(n, n)]),
                ("dot", "o", dot, [(n, n)]), ("length", "l", length, [(n,)]), ("square", "q", lambda a: dot(a, a), [(n,)]),
                ("distance", "i", lambda a, b: length(minus(a, b)), [(n, n)])]:
            function(name + str(n), compute, *shapes)
            entries.append("%s%d %s%d;" % (name, n, letter, n))
        function("new%d" % n, lambda *a: [r(x) for x in a], (0,) * n, skip=1)
        entries.append("new%d c%d;" % (n, n))
    function("cross3", cross, (3, 3))
    function("turn4", turn, (4, 4), (4, 3))
    function("same4", lambda a, b: dot(a, b) > r(0.999999), (4, 4))
    entries += ["cross3 x3;", "turn4 t4;", "same4 w4;"]
    # Functions that calculate something else, each in one sample or one float only.
    function("wrong_struct", lambda a, b: [r(a[0] + b[0]), r(a[1] + b[1]), a[2]], (3, 3))
    function("wrong_number", lambda a, b: dot(a, b) + 1e-12, (3, 3))
    function("wrong_boolean", lambda a, b: dot(minus(a, b), minus(a, b)) <= r(9.99999944e-11), (3, 3))
    function("wrong_type", lambda a, b: 5.0, (3, 3))
    function("wrong_kind", lambda a: a, (3,))
    function("wrong_first", lambda a, b: [a[0], r(a[1] + b[1]), r(a[2] + b[2])], (3, 3))
    function("wrong_sum", lambda a, b: dot(a, b) + 1, (3, 3))
    function("wrong_nan", lambda a, b: nan, (3, 3))
    function("wrong_answer", lambda a, b: 1.0, (3, 3))

    @CSFunction
    def bare(L):  # a struct without a metatable
        block = push_userdata(L, 20)
        C.c_int.from_address(block).value = -1
        C.c_uint.from_address(block + 4).value = 12
        (C.c_float * 3).from_address(block + 8)[:] = [lib.lua_tonumberx(L, i, None) for i in (2, 3, 4)]
        return 1
    keep.append(bare)
    lib.lua_pushcclosure(state, C.cast(bare, P), 0)
    lib.lua_setglobal(state, b"wrong_new")
    entries += ["wrong_struct a3;", "wrong_number o3;", "wrong_boolean e3;", "wrong_type s3;", "wrong_kind l3;",
                "wrong_first a3;", "wrong_sum o3;", "wrong_nan o3;", "wrong_answer e3;", "wrong_new c3;"]
    # Functions that raise for every sample, as C# does for operands of another type.
    run(state, "raises1, raises2 = math.abs, math.floor")
    entries += ["raises1 n3;", "raises2 a3;"]
    # For debug.setupvalue and for operands that are no structs.
    function("odd_new", lambda *a: [r(x) for x in a], (0,) * 3, skip=1)
    function("odd_add", lambda a, b: [r(x + y) for x, y in zip(a, b)], (3, 3))
    function("odd_unm", lambda a, b=None: [-x for x in a], (3,), (3, 3))
    function("odd_other", lambda *a: [r(x) for x in a], (0,) * 3, skip=1)
    entries += ["odd_new c3;", "odd_add a3;", "odd_unm n3;", "odd_other c3;"]
    run(state, "script = function() end")
    # Not there, no C# function, no such operation: all left as they are.
    text = "".join(entries) + "missing a3;script a3;math z3;math a0;math a5;"
    lib.lua_getglobal.argtypes = [P, C.c_char_p]
    lib.lua_getglobal(state, b"_G")
    half = len(entries) // 2
    lib.xlua_struct_maths(state, -1, "".join(entries[:half]).encode())
    lib.xlua_struct_maths(state, 1, text[len("".join(entries[:half])):].encode())
    lib.lua_settop(state, 0)
    for size in metas:
        struct(state, [1.5, -2.0, 4.0, 0.5][:size])
        lib.lua_setglobal(state, b"p%d" % size)
        struct(state, [0.1, 0.2, 0.3, 0.4][:size])
        lib.lua_setglobal(state, b"q%d" % size)
    run(state, """
read = {}
for i, name in ipairs({"x", "y", "z", "w"}) do read[name] = (xlua.genaccessor(4 * i - 4, 8)) end
function floats(v, n) local t = {} for i = 1, n do t[i] = read[("xyzw"):sub(i, i)](v) end return table.concat(t, " ") end
function native(f, i) local _, meta = debug.getupvalue(f, i) return type(meta) == "table" end
""")

    def expect(code, value):
        push_results(state, "return " + code, 1)
        if isinstance(value, list):
            got = argument(state, -1) if lib.lua_type(state, -1) == 7 else None
            if got is None:
                lib.lua_settop(state, 0)
                raise AssertionError(code + " gives no struct")
        elif isinstance(value, bool):
            got = bool(lib.lua_toboolean(state, -1))
        else:
            got = lib.lua_tonumberx(state, -1, None)
        lib.lua_settop(state, 0)
        assert got == value, (code, got, value)

    for n in (2, 3, 4):
        a, b = [1.5, -2.0, 4.0, 0.5][:n], [r(x) for x in [0.1, 0.2, 0.3, 0.4][:n]]
        for _ in range(3):
            expect("add%d(p%d, q%d)" % (n, n, n), [r(x + y) for x, y in zip(a, b)])
            expect("sub%d(p%d, q%d)" % (n, n, n), minus(a, b))
            expect("mul%d(q%d, 0.1)" % (n, n), scaled(b, 0.1))
            expect("mul%d(0.1, q%d)" % (n, n), scaled(0.1, b))
            expect("div%d(q%d, 3)" % (n, n), [r(x / 3) for x in b])
            expect("unm%d(p%d, p%d)" % (n, n, n), [-x for x in a])
            expect("eq%d(p%d, p%d)" % (n, n, n), True)
            expect("eq%d(p%d, q%d)" % (n, n, n), False)
            expect("dot%d(p%d, q%d)" % (n, n, n), dot(a, b))
            expect("length%d(q%d)" % (n, n), length(b))
            expect("square%d(q%d)" % (n, n), dot(b, b))
            expect("distance%d(p%d, q%d)" % (n, n, n), length(minus(a, b)))
            expect("new%d(_G, %s)" % (n, ", ".join(["0.1", "2", "3", "4"][:n])), [r(0.1), 2.0, 3.0, 4.0][:n])
    q, p = [r(x) for x in [0.1, 0.2, 0.3, 0.4]], [1.5, -2.0, 4.0]
    for _ in range(3):
        expect("cross3(p3, q3)", cross(p, q[:3]))
        expect("turn4(q4, p4)", turn(q, p + [0.5]))
        expect("turn4(q4, p3)", turn(q, p))
        expect("same4(q4, q4)", False)
        expect("same4(p4, p4)", True)
    samples = 14
    twice = {"mul2", "mul3", "mul4", "turn4"}
    for name, count in calls.items():
        if not name.startswith(("wrong", "odd")):
            assert count == samples * (2 if name in twice else 1), (name, count)
    # A function that differs answers every call itself.
    for name, value in [("wrong_struct", [r(1.5 + r(0.1)), r(-2 + r(0.2)), 4.0]), ("wrong_number", dot(p, q[:3]) + 1e-12), ("wrong_boolean", False), ("wrong_type", 5.0)]:
        for _ in range(2):
            before = calls[name]
            expect(name + "(p3, q3)", value)
        assert calls[name] == before + 1, name
    expect("wrong_kind(p3)", p)
    for name, value in [("wrong_first", [1.5, r(-2 + r(0.2)), r(4 + r(0.3))]), ("wrong_sum", dot(p, q[:3]) + 1), ("wrong_answer", 1.0)]:
        expect(name + "(p3, q3)", value)
        expect(name + "(p3, q3)", value)
    # An operand without a metatable, at the first use too: the function's error, and the operation stays untried.
    plain = push_userdata(state, 20)
    C.memset(plain, 0, 20)
    lib.lua_setglobal(state, b"plain")
    # A struct with a user value, whose data Lua 5.4 and 5.5 put elsewhere in the block.
    block = push_userdata(state, 20, user_values=1)
    C.c_int.from_address(block).value = -1
    C.c_uint.from_address(block + 4).value = 12
    (C.c_float * 3).from_address(block + 8)[:] = p
    lib.xlua_rawgeti(state, REGISTRY, metas[3])
    lib.lua_setmetatable(state, -2)
    lib.lua_setglobal(state, b"uservalue")
    expect("add3(uservalue, q3)", [r(x + y) for x, y in zip(p, q[:3])])
    run(state, """
assert(wrong_nan(p3, q3) ~= wrong_nan(p3, q3) and not native(wrong_nan, 3))
for _ = 1, 2 do assert(type(wrong_new(_G, 1, 2, 3)) == "userdata" and not native(wrong_new, 3)) end
for _, call in ipairs({{raises1, plain, plain}, {raises2, p3, plain}, {raises2, plain, p3}, {raises1, p3, p3}, {raises2, p3, p3}}) do
    local ok, message = pcall(call[1], call[2], call[3])
    assert(not ok and message:find("number expected"), message)
    assert(select(2, debug.getupvalue(call[1], 3)) == nil)
end
""")
    run(state, """
assert(not native(wrong_struct, 3) and not native(wrong_kind, 3) and (debug.getupvalue(script, 3)) == nil and missing == nil)
for _, f in ipairs({add3, eq3, dot3, new3, turn4, same4}) do assert(native(f, 3) and native(f, 4)) end
""")
    # Operands that are no structs, at the first use: the samples got their metatables, so the
    # finalizer of an io file or of a script's userdata ran on a sample, whose floats it took for its data.
    run(state, """
local finalized = 0
local other = {__gc = function() finalized = finalized + 1 end}
local file = io and io.stdout
local bare = xlua.structclone(p3) -- a struct by its bytes, but none of xLua's
debug.setmetatable(bare, {})
for _, make in ipairs({function() return file end, function() return bare end, function() local u = xlua.structclone(p3) debug.setmetatable(u, other) return u end}) do
    for _ = 1, 2 do
        for _, call in ipairs({function(o) return odd_add(o, p3) end, function(o) return odd_add(p3, o) end, function(o) return odd_unm(o, o) end}) do
            local operand = make()
            if operand then call(operand) end
        end
    end
end
assert(not native(odd_add, 3) and not native(odd_unm, 3))
collectgarbage() collectgarbage()
assert(finalized == 6, finalized .. " finalizers for 6 userdata")
""")
    # A script can write another number into a type's metatable: the results got the metatable
    # that the registry has there, here one with a finalizer of its own.
    run(state, """
local registry, meta = debug.getregistry(), debug.getmetatable(p3)
local id, foreign = meta[1], {__gc = function() error("the finalizer of another type") end}
registry[#registry + 1] = foreign
for _, number in ipairs({#registry, 2 ^ 30, 0, "x"}) do
    meta[1] = number
    -- C#'s function does not know these operands; the samples must not have been tried.
    odd_add(p3, p3)
    meta[1] = id
    for i = 3, 8 do debug.setupvalue(odd_add, i, nil) end
end
meta[1] = #registry
for _ = 1, 2 do
    local v = odd_other(_G, 1, 2, 3)
    assert(debug.getmetatable(v) == meta, "a result has the metatable of another type")
end
meta[1] = id
registry[#registry] = nil
assert(debug.getmetatable(odd_add(p3, p3)) == meta and native(odd_add, 4))
for i = 3, 8 do debug.setupvalue(odd_add, i, nil) end
odd_other = nil
""")
    # Any value in the upvalues: the operation's code (sizes past the arrays), the metatable and the type's id.
    run(state, """
assert(floats(odd_new(_G, 1, 2, 3), 3) == floats(new3(_G, 1, 2, 3), 3) and native(odd_new, 4))
local code, id = select(2, debug.getupvalue(odd_new, 2)), select(2, debug.getupvalue(odd_new, 7))
local many = {}
for i = 1, 200 do many[i] = i end
for _, value in ipairs({0, 1, -1, 11, 14, 15, 255, 11 + 200 * 256, 200 * 256, 2 ^ 31, 2 ^ 53, 0.5, "x", true, {}, code}) do
    debug.setupvalue(odd_new, 2, value)
    for n = 0, 200 do pcall(odd_new, _G, (table.unpack or unpack)(many, 1, n)) end
    for _, a in ipairs({p2, p3, p4, 2}) do pcall(odd_new, a, p3) pcall(odd_new, a, a) pcall(odd_new, a) end
    -- and with the samples
    for i = 3, 6 do debug.setupvalue(odd_new, i, nil) end
    for _, a in ipairs({p2, p3, p4, 2}) do pcall(odd_new, a, p3) pcall(odd_new, a, a) pcall(odd_new, a) end
    pcall(odd_new, _G, 1, 2, 3)
end
debug.setupvalue(odd_new, 2, code)
debug.setupvalue(odd_new, 3, {})
for _, value in ipairs({5, "x", true, print, p3}) do
    debug.setupvalue(odd_new, 4, value)
    debug.setupvalue(odd_new, 7, 2 ^ 30)
    local v = odd_new(_G, 1, 2, 3)
    assert(type(v) == "userdata" and debug.getmetatable(v) == nil)
end
odd_new, odd_add, odd_unm = nil
""")
    # xlua.setmetatable gives a type another metatable: before an operation's first use, after it, and
    # between two uses. Everything is compared with the function alone, as C# answers without xlua.c.
    good = [e for e in entries if e[-2] in "34" and not e.startswith(("wrong", "raises", "odd"))]
    run(state, """
names, plain, fresh = {%s}, {}, {before = {}, after = {}, between = {}}
for _, name in ipairs(names) do
    plain[name] = select(2, debug.getupvalue(_G[name], 1))
    for _, copy in pairs(fresh) do copy[name] = plain[name] end
end""" % ", ".join('"%s"' % e.split(" ")[0] for e in good))
    lib.lua_getfield.argtypes = [P, C.c_int, C.c_char_p]
    for when in ("before", "after", "between"):
        lib.lua_getglobal(state, b"fresh")
        lib.lua_getfield(state, -1, when.encode())
        lib.xlua_struct_maths(state, -1, "".join(good).encode())
        lib.lua_settop(state, 0)
    run(state, """
local registry, ids = debug.getregistry(), {[3] = %d, [4] = %d}
local originals = {[3] = registry[ids[3]], [4] = registry[ids[4]]}
local function retype(tag) for n, id in pairs(ids) do registry[id] = {id, tag = tag} end end
local function values(f, ...)
    local value = f(...)
    if type(value) ~= "userdata" then return type(value), tostring(value), nil end
    return "struct", floats(value, 3), debug.getmetatable(value)
end
local results = {dot = "number", length = "number", square = "number", distance = "number", eq = "boolean", same = "boolean"}
local compared = 0
local function compare(copy, when, name, ...)
    local kind, text, meta = values(plain[name], ...)
    local kind2, text2, meta2 = values(copy[name], ...)
    assert(kind == kind2 and text == text2 and meta == meta2, when .. " " .. name .. ": " .. text2 .. " in place of " .. text)
    -- Not two error texts ("invalid arguments") that are equal: each operation gives what it is for.
    local op = name:match("%%a+")
    assert(kind == (results[op] or "struct"), name .. " gives a " .. kind .. ": " .. text)
    assert(kind ~= "struct" or meta == registry[meta[1]], name)
    compared = compared + 1
end
local function all(copy, when)
    local new3, new4 = plain.new3, plain.new4
    -- Structs with the present metatable, and p and q with the first one, which a script may still hold.
    for _, o in ipairs({{[3] = {p3, q3}, [4] = {p4, q4}},
            {[3] = {new3(_G, 1.5, -2, 4), new3(_G, 0.1, 0.2, 0.3)}, [4] = {new4(_G, 1.5, -2, 4, 0.5), new4(_G, 0.1, 0.2, 0.3, 0.4)}}}) do
        for _ = 1, 2 do
            for _, name in ipairs(names) do
                local op, n = name:match("(%%a+)(%%d)")
                local a, b = o[tonumber(n)][1], o[tonumber(n)][2]
                if name == "new3" then compare(copy, when, name, _G, 0.1, 2, 3)
                elseif name == "new4" then compare(copy, when, name, _G, 0.1, 2, 3, 4)
                elseif op == "mul" then compare(copy, when, name, a, 0.1) compare(copy, when, name, 0.1, b)
                elseif op == "div" then compare(copy, when, name, a, 3)
                elseif op == "length" or op == "square" then compare(copy, when, name, b)
                else compare(copy, when, name, a, b) end
                if op == "unm" then compare(copy, when, name, b, b) end
                if op == "turn" then compare(copy, when, name, b, o[3][1]) end
            end
        end
    end
end
all(fresh.after, "first use") all(fresh.between, "first use")
retype("one")
all(fresh.before, "before") all(fresh.after, "after") all(fresh.between, "after")
retype("two")
all(fresh.between, "between")
for n, id in pairs(ids) do registry[id] = originals[n] end
all(fresh.between, "back")
assert(compared > 500, compared)
names, plain, fresh = nil""" % (metas[3], metas[4]))
    # Everything else goes to the function.
    before = dict(calls)
    header = push_userdata(state, 20)  # the metatable of a struct on a block that is none
    C.memset(header, 0, 20)
    lib.xlua_rawgeti(state, REGISTRY, metas[3])
    lib.lua_setmetatable(state, -2)
    lib.lua_setglobal(state, b"boxed")
    lying = push_userdata(state, 20)
    C.memset(lying, 0, 20)
    C.c_int.from_address(lying).value = -1
    C.c_uint.from_address(lying + 4).value = 8
    lib.xlua_rawgeti(state, REGISTRY, metas[3])
    lib.lua_setmetatable(state, -2)
    lib.lua_setglobal(state, b"lying")
    push_userdata(state, 4)
    lib.lua_setglobal(state, b"plain")
    run(state, """
local function refused(...) assert(select("#", ...) == 1 and (...) == "invalid arguments", tostring((...))) end
local others = {p2, p4, boxed, lying, plain, {}, "1", true}
for _, other in ipairs(others) do
    refused(add3(p3, other)) refused(add3(other, p3)) refused(turn4(q4, other == p4 and p2 or other)) refused(length3(other))
    refused(mul3(other, 2)) refused(mul3(2, other)) refused(mul3(p3, other)) refused(new3(_G, 1, 2, other)) refused(cross3(other, p3))
end
refused(add3()) refused(add3(p3)) refused(add3(p3, p3, p3)) refused(new3(_G)) refused(new3(_G, 1, 2)) refused(length3(p3, p3)) refused(turn4(q4))
assert(floats(unm3(p3), 3) == floats(unm3(p3, p3), 3)) refused(div3(2, p3)) refused(mul3(p3)) refused(mul3(3, 4)) refused(add3(p3, nil)) refused(turn4(p3, p3))
""")
    assert all(calls[name] > before[name] for name in ("add3", "mul3", "new3", "turn4", "length3"))
    run(state, """
for name in pairs(_G) do
    if name:find("^%l+[234]$") or name:find("^wrong_") or name:find("^raises") then _G[name] = nil end
end
p2, p3, p4, q2, q3, q4, boxed, lying, plain, uservalue, read, floats, native, script = nil
""")
    lib.lua_settop(state, 0)


def check_indexers(state):
    # gen_obj_indexer and friends build the __index/__newindex closures of
    # C# objects and classes from values on the stack. Lookups go: members,
    # C# indexer, array indexer, then up the BaseType chain to the first type
    # with an entry in the index function table, which is cached.
    for name in ["gen_obj_indexer", "gen_obj_newindexer", "gen_cls_indexer", "gen_cls_newindexer"]:
        getattr(lib, name).argtypes = [P]
    lib.lua_pushcclosure.argtypes = [P, P, C.c_int]

    def make(global_name, generator, code, n):
        push_results(state, code, n)
        generator(state)
        lib.lua_setglobal(state, global_name)
        assert lib.lua_gettop(state) == 0

    chain = """
calls = {}
local C = {}
local B = setmetatable({}, {__index = function(t, k) calls[#calls + 1] = k if k == "BaseType" then return C end end})
local A = {BaseType = B}
types = {A = A, B = B, C = C}
"""
    make(b"oi", lib.gen_obj_indexer, chain + """
local methods = {m = "method"}
local getters = {g = function(obj) return "getter of " .. obj.name end}
local csindexer = function(obj, key) if key == "cs" then return true, "cs value" end return false, "ignored" end
local indexfuncs = {[C] = function(obj, key) return "base " .. tostring(key) end}
local arrayindexer = function(obj, i) return i * 10 end
return methods, getters, csindexer, A, indexfuncs, arrayindexer
""", 6)
    # Members in a table with a metatable, and under keys that are no short names.
    make(b"oi_keys", lib.gen_obj_indexer, """
long = ("k"):rep(100)
local methods = {m = "method", no = false, [long] = "long name", [2.5] = "float", [true] = "boolean"}
setmetatable(methods, {__index = function(t, k) return k == "late" and "from __index" or nil end})
return methods, {g = function(obj) return "getter of " .. obj.name end}, nil, nil, {}, nil
""", 6)
    make(b"oi_empty", lib.gen_obj_indexer, chain + "return nil, nil, nil, A, {}, nil", 6)
    make(b"oi_none", lib.gen_obj_indexer, "return nil, nil, nil, nil, {}, nil", 6)
    make(b"on", lib.gen_obj_newindexer, chain + """
local setters = {s = function(obj, v) rawset(obj, "set_s", v) end}
local csnewindexer = function(obj, k, v) if k == "cs" then rawset(obj, "set_cs", v) return true end return false end
local newindexfuncs = {[C] = function(obj, k, v) rawset(obj, "base_" .. tostring(k), v) end}
local arraysetter = function(obj, i, v) rawset(obj, "array_" .. i, v) end
return setters, csnewindexer, A, newindexfuncs, arraysetter
""", 5)
    make(b"on_empty", lib.gen_obj_newindexer, chain + "return nil, nil, A, {}, nil", 5)
    make(b"on_none", lib.gen_obj_newindexer, "return nil, nil, nil, {}, nil", 5)
    make(b"ci", lib.gen_cls_indexer, chain + """
local getters = {g = function() return "static getter" end}
local fields = {f = 42, Method = "static method"}
local indexfuncs = {[C] = function(cls, k) return "class base " .. tostring(k) end}
return getters, fields, A, indexfuncs
""", 4)
    make(b"ci_empty", lib.gen_cls_indexer, chain + "return nil, nil, A, {}", 4)
    make(b"cn", lib.gen_cls_newindexer, chain + """
local setters = {s = function(v) static_s = v end}
local indexfuncs = {[C] = function(cls, k, v) rawset(cls, "class_base_" .. tostring(k), v) end}
return setters, A, indexfuncs
""", 3)
    make(b"cn_empty", lib.gen_cls_newindexer, chain + "return nil, A, {}", 3)
    # StaticLuaCallbacks.LuaGC writes -2 (XLUA_COLLECTED) over the pool index of a
    # collected object, whose slot belongs to another object from then on.
    # A user value moves the block (Lua 5.4+); a script can bring such a userdata from a library.
    for index, user_values, name in [(-2, 0, b"collected"), (-2, 1, b"collected_uv"), (7, 0, b"alive"), (7, 1, b"alive_uv")]:
        C.cast(push_userdata(state, 4, user_values), C.POINTER(C.c_int))[0] = index
        lib.lua_setglobal(state, name)
    # The error has the line of the first Lua function; called by C alone there is none.
    push_results(state, "return on_none, {}, 'nope', 1", 4)
    assert lib.lua_pcall(state, 3, 0, 0) == LUA_ERRRUN
    assert lib.lua_tolstring(state, -1, None) == b"cannot set nope, no such field"
    lib.lua_settop(state, -2)
    C.memset(push_userdata(state, 2), 0xFE, 2)  # -2, but too small for a pool index
    lib.lua_setglobal(state, b"small")
    run(state, """
local function raises(text, f, ...)
    local ok, err = pcall(f, ...)
    assert(not ok and tostring(err):find(text, 1, true), tostring(err))
end
local obj = {name = "obj"}
assert(oi(obj, "m") == "method")
assert(oi(obj, "g") == "getter of obj")
assert(oi(obj, 3) == 30)
assert(oi(obj, "cs") == "cs value")
calls = {}
assert(oi(obj, "other") == "base other")  -- A and B have no entry; C has
assert(#calls == 1 and calls[1] == "BaseType")
assert(oi(obj, "again") == "base again")  -- cached: no second walk
assert(#calls == 1)
assert(select("#", oi_empty(obj, "x")) == 0)  -- chain ends with no entry
assert(select("#", oi_empty(obj, "x")) == 0)
assert(select("#", oi_none(obj, 1)) == 0)
-- PUC Lua finds a short name in the table itself, without the API: every other key and
-- table must give what lua_gettable gives.
for key, value in pairs({m = "method", [long] = "long name", [2.5] = "float", [true] = "boolean",
                         late = "from __index", no = false, g = "getter of obj"}) do
    assert(oi_keys(obj, key) == value, key)
end
for _, key in ipairs({"absent", long .. "k", 2, false}) do
    assert(select("#", oi_keys(obj, key)) == 0)
end
assert(select("#", oi_keys(obj)) == 0 and select("#", oi_keys(obj, nil)) == 0)
debug.setupvalue(oi_keys, 1, 7)
raises("attempt to index a number value", oi_keys, obj, "m")
debug.setupvalue(oi_keys, 1, nil)
assert(select("#", oi_keys(obj, "m")) == 0 and oi_keys(obj, "g") == "getter of obj")

on(obj, "s", 1)
on(obj, "cs", 2)
on(obj, 5, 3)
on(obj, "field", 4)
assert(obj.set_s == 1 and obj.set_cs == 2 and obj.array_5 == 3 and obj.base_field == 4)
assert(obj.base_5 == nil)
raises("cannot set nope, no such field", on_empty, obj, "nope", 1)
raises("cannot set nope, no such field", on_empty, obj, "nope", 1)
raises("cannot set 7, no such field", on_none, obj, 7, 1)

local cls = {}
assert(ci(cls, "g") == "static getter")
assert(ci(cls, "f") == 42 and ci(cls, "Method") == "static method")
assert(ci(cls, "other") == "class base other")
assert(ci_empty(cls, "x") == nil and select("#", ci_empty(cls, "x")) == 1)

cn(cls, "s", 5)
assert(static_s == 5)
cn(cls, "other", 6)
assert(rawget(cls, "class_base_other") == 6)
raises("no static field nope", cn_empty, cls, "nope", 1)
raises("no static field nope", cn_empty, cls, "nope", 1)

-- debug.setupvalue can put any value where the closures expect a table. In place of the static
-- fields it was read as a table, which ended the process; the walk to the base class raises.
debug.setupvalue(ci, 2, 7)
assert(ci(cls, "g") == "static getter" and ci(cls, "f") == "class base f")
debug.setupvalue(ci_empty, 3, 7)  -- the base type
raises("attempt to index", ci_empty, cls, "x")
debug.setupvalue(ci_empty, 3, {})
debug.setupvalue(ci_empty, 4, 7)  -- the index functions
raises("attempt to index", ci_empty, cls, "x")

raises("after Lua collected it", oi, collected, "m")
raises("after Lua collected it", oi, collected_uv, "m")
raises("after Lua collected it", on, collected, "s", 1)
assert(oi(alive, "m") == "method" and oi(alive_uv, "m") == "method" and oi(small, "m") == "method")
assert(select("#", oi_none()) == 0)
collected, collected_uv, alive, alive_uv, small = nil
oi, oi_keys, long, oi_empty, oi_none, on, on_empty, on_none, ci, ci_empty, cn, cn_empty, calls, types, static_s = nil
""")


INHERITED_MEMBERS = r"""
local make, collected, trees = ...
local random, unpack = math.random, table.unpack or unpack
math.randomseed(11)
local log
local function note(...)
    local t = {...}
    for i = 1, select("#", ...) do t[i] = tostring(t[i]) end
    log[#log + 1] = table.concat(t, " ")
end

-- What the four closures of xlua.c did when each class called the indexer of its base: the
-- lookups in their order, written in Lua. Checked against a library from before 2026-12-25.
local function find(up)
    if up.base == nil then return end
    local t = up.base
    while t ~= nil do
        local f = up.funcs[t]
        if f ~= nil then up.next = f break end
        t = t.BaseType
    end
    up.base = nil
end
local function check(obj)
    if obj == collected then error("attempt to use a C# object after Lua collected it (a __gc handler kept its userdata)", 0) end
end
local function text(key) return (type(key) == "string" or type(key) == "number") and tostring(key) or "(null)" end
local old = {}
function old.index(up) return function(obj, key)
    local v
    if up.values ~= nil then v = up.values[key] end
    if v ~= nil then check(obj) return v end
    if up.getters ~= nil then v = up.getters[key] end
    if v ~= nil then check(obj) return (v(obj)) end
    check(obj)
    if up.array ~= nil and type(key) == "number" then return (up.array(obj, key)) end
    if up.cs ~= nil then
        local ok, value = up.cs(obj, key)
        if ok then return value end
    end
    find(up)
    if up.next ~= nil then return (up.next(obj, key)) end
end end
function old.newindex(up) return function(obj, key, value)
    local v
    if up.setters ~= nil then v = up.setters[key] end
    check(obj)
    if v ~= nil then v(obj, value) return end
    if up.newcs ~= nil and up.newcs(obj, key, value) then return end
    if up.newarray ~= nil and type(key) == "number" then up.newarray(obj, key, value) return end
    find(up)
    if up.next == nil then error("cannot set " .. text(key) .. ", no such field", 0) end
    up.next(obj, key, value)
end end
function old.class_index(up) return function(cls, key)
    local v
    if up.statics ~= nil then v = up.statics[key] end
    if v ~= nil then return (v()) end
    if up.fields ~= nil and key ~= nil then v = rawget(up.fields, key) end
    if v ~= nil then return v end
    find(up)
    if up.next ~= nil then return (up.next(cls, key)) end
    return nil
end end
function old.class_newindex(up) return function(cls, key, value)
    local v
    if up.setstatics ~= nil then v = up.setstatics[key] end
    if v ~= nil then v(value) return end
    find(up)
    if up.next == nil then error("no static field " .. text(key), 0) end
    up.next(cls, key, value)
end end
local kinds = {"index", "newindex", "class_index", "class_newindex"}
-- The upvalues that C# pushes for them.
local function new(kind, c, funcs, base)
    if kind == 1 then return make(0, c.values, c.getters, c.cs, base, funcs, c.array) end
    if kind == 2 then return make(1, c.setters, c.newcs, base, funcs, c.newarray, nil) end
    if kind == 3 then return make(2, c.statics, c.fields, base, funcs, nil, nil) end
    return make(3, c.setstatics, base, funcs, nil, nil, nil)
end

local long = ("name"):rep(20)
local keys = {"a", "b", "c", "d", "e", "f", "absent", long, 2, 2.5, true, 7}
local function key() return keys[random(#keys)] end
local function accessor(label)
    local r = random(30)
    if r == 1 then return "no function" end
    if r == 2 then return setmetatable({}, {__call = function(_, ...) note(label, "callable", ...) return label end}) end
    if r == 3 then return function() note(label, "raises") error("raised by " .. label) end end
    if r == 4 then return function() note(label, "raises a table") error({label}) end end
    if r == 5 then return function(...) note(label, ...) end end
    if r == 6 then return function(...) note(label, ...) collectgarbage() return {label}, 2 end end
    return function(...) note(label, ...) return label end
end
local tables = {"values", "getters", "setters", "statics", "fields", "setstatics"}
local function value(name, label)
    if name == "values" or name == "fields" then return random(8) > 1 and label or random(2) == 1 end
    return accessor(label)
end
local function members(name, label)
    local r = random(20)
    if r == 1 then return nil end
    local t = {}
    for i = 1, random(0, 3) do t[key()] = value(name, label .. i) end
    if r == 2 or name == "fields" then
        local late = value(name, label .. "meta")
        setmetatable(t, {__index = function(_, k) note(label, "__index", k) if k == "e" then return late end end})
    end
    return t
end
local function plain(message)
    message = message:gsub("^[^:]+:%d+: ", ""):gsub(" %(%l+ '.-'%)$", "")
    return (message:gsub("^(attempt to %l+) %l+ '.-' %((.*)%)$", "%1 %2"))  -- LuaJIT
end
local function same(a, b)
    if type(a) == "table" and type(b) == "table" and a ~= b then a, b = a[1], b[1] end  -- a table of its own for each
    if type(a) == "string" and type(b) == "string" then
        -- Lua names the variable in its errors, and the line where Lua code calls.
        a, b = plain(a), plain(b)
    end
    return a == b
end
local lookups, deepest = 0, 0
for tree = 1, trees do
    local depth, types, classes = random(8), {}, {}
    local funcs = {}
    for kind = 1, 4 do funcs[kind] = {now = {}, old = {}} end
    local function register(i)
        local c = classes[i]
        c.registered = true
        for kind = 1, 4 do
            local f = funcs[kind]
            if random(15) == 1 then  -- the class's function is a script's own
                local label = "own" .. i .. kinds[kind]
                f.now[types[i]] = function(...) note(label, ...) return label end
                f.old[types[i]] = f.now[types[i]]
            elseif random(15) == 1 then  -- a C function with upvalues of its own meaning, the lookup of another kind
                local label = "other" .. i
                if kind == 3 then
                    f.now[types[i]] = make(0, {a = label}, {b = function(...) note(label, ...) return label end}, nil, nil, {}, nil)
                else
                    f.now[types[i]] = make(2, {a = function(...) note(label, ...) return label end}, {b = label}, nil, {}, nil, nil)
                end
                f.old[types[i]] = f.now[types[i]]
            else
                local up = {base = types[i - 1], funcs = f.old}
                for k, v in pairs(c) do up[k] = v end
                f.now[types[i]], f.old[types[i]] = new(kind, c, f.now, types[i - 1]), old[kinds[kind]](up)
            end
        end
    end
    for i = 1, depth do
        types[i] = {BaseType = types[i - 1]}
        local c = {}
        for _, name in ipairs(tables) do c[name] = members(name, name .. i .. "_") end
        if random(12) == 1 then c.cs = function(o, k) note("cs" .. i, o, k) return k == "d" or k == 2, "cs" .. i end end
        if random(12) == 1 then c.newcs = function(o, k, v) note("newcs" .. i, o, k, v) return k == "d" or k == 2 end end
        if random(12) == 1 then c.array = function(o, k) note("array" .. i, o, k) return k * 10 end end
        if random(12) == 1 then c.newarray = function(o, k, v) note("newarray" .. i, o, k, v) end end
        classes[i] = c
        if i == depth or random(6) > 1 then register(i) end  -- the others are registered later, or never
    end
    for lookup = 1, 60 do
        local i, kind, k, v = random(depth), random(4), key(), random(100)
        if not classes[i].registered then i = depth end
        local obj = kind < 3 and random(25) == 1 and collected or "object"
        local results = {}
        for n, world in ipairs({"now", "old"}) do
            log = {}
            local f = funcs[kind][world][types[i]]
            local function call()
                if kind % 2 == 1 then return pcall(f, obj, k) end
                return pcall(f, obj, k, v)
            end
            if lookup % 7 == 0 then call = coroutine.wrap(call) end
            local r = {call()}
            r.n, r.log = #r, table.concat(log, "; ")
            results[n] = r
        end
        local a, b = results[1], results[2]
        if not (a[1] == b[1] and a.n == b.n and same(a[2], b[2]) and a.log == b.log) then
            error(("tree %d, class %d of %d, %s of %s: %s, %s (%s) in place of %s, %s (%s)"):format(tree, i, depth, kinds[kind], tostring(k),
                tostring(a[1]), tostring(a[2]), a.log, tostring(b[1]), tostring(b[2]), b.log))
        end
        lookups = lookups + 1
        -- A hotfix, a script or a type that loads late changes a class between two lookups.
        local change, c = random(12), classes[random(depth)]
        if change == 1 then
            local name = tables[random(#tables)]
            if c[name] then c[name][key()] = value(name, "new" .. lookup) end
        elseif change == 2 then
            local name = tables[random(#tables)]
            if c[name] then c[name][key()] = nil end
        elseif change == 3 then
            for j = 1, depth do if not classes[j].registered then register(j) break end end
        elseif change == 4 then
            collectgarbage(random(5) == 1 and "collect" or "step")
        end
    end
end
return lookups
"""


def check_inherited_members(state):
    """push_inherited of xlua.c: random trees of up to 8 classes, each lookup compared with what the chain
    of calls did before: the result, the error, and which functions ran in which order with what."""
    generators = [lib.gen_obj_indexer, lib.gen_obj_newindexer, lib.gen_cls_indexer, lib.gen_cls_newindexer]
    for generator in generators:
        generator.argtypes = [P]

    @C.CFUNCTYPE(C.c_int, P)
    def make(L):
        kind = int(lib.lua_tonumberx(L, 1, None)) if hasattr(lib, "lua_tonumberx") else int(lib.lua_tonumber(L, 1))
        lib.lua_settop(L, 1 + [6, 5, 4, 3][kind])
        generators[kind](L)
        return 1

    lib.lua_pushcclosure.argtypes = [P, P, C.c_int]
    if hasattr(lib, "lua_tonumberx"):
        lib.lua_tonumberx.argtypes, lib.lua_tonumberx.restype = [P, C.c_int, P], C.c_double
    else:
        lib.lua_tonumber.argtypes, lib.lua_tonumber.restype = [P, C.c_int], C.c_double
    code = INHERITED_MEMBERS.encode()
    assert lib.luaL_loadstring(state, code) == 0, lib.lua_tolstring(state, -1, None)
    lib.lua_pushcclosure(state, C.cast(make, P), 0)
    C.cast(push_userdata(state, 4), C.POINTER(C.c_int))[0] = -2  # XLUA_COLLECTED
    lib.lua_pushinteger.argtypes = [P, C.c_ssize_t]
    lib.lua_pushinteger(state, 1500)
    assert lib.lua_pcall(state, 3, 1, 0) == 0, lib.lua_tolstring(state, -1, None).decode()
    # debug.setupvalue can make the chain a cycle: an error, as before, and not a loop that no hook stops.
    names = [(b"oi", 0, 7, "'x'"), (b"on", 1, 6, "'x', 1"), (b"ci", 2, 5, "'x'"), (b"cn", 3, 4, "'x', 1")]
    lookups = lib.lua_tolstring(state, -1, None).decode()
    lib.lua_settop(state, 0)
    for name, kind, last, arguments in names:
        lib.lua_pushcclosure(state, C.cast(make, P), 0)
        lib.lua_setglobal(state, b"make")
        run(state, """
local a, b = make(%d), make(%d)
debug.setupvalue(a, %d, b) debug.setupvalue(b, %d, a)
local ok, err = pcall(a, {}, %s)
assert(not ok and tostring(err):find("overflow", 1, true), tostring(err))
make = nil
""" % (kind, kind, last, last, arguments))
    print("inherited members: %s lookups as before" % lookups)
    lib.lua_settop(state, 0)


def check_indexer_base_walk(state):
    # The BaseType walk of the four indexer closures stops with an error after
    # 1000 types (XLUA_MAX_BASE_TYPES in xlua.c). Real System.Type chains end
    # long before; a cycle, which the debug library can put into a closure
    # with debug.setupvalue, looped in C past the instruction hook
    # (bridge-audit.md, "BaseType cycle"). A finite chain of 1001 types
    # without an entry first: before the limit it ended quietly with no entry.
    for name in ["gen_obj_indexer", "gen_obj_newindexer", "gen_cls_indexer", "gen_cls_newindexer"]:
        getattr(lib, name).argtypes = [P]

    def make(global_name, generator, code, n):
        push_results(state, code, n)
        generator(state)
        lib.lua_setglobal(state, global_name)
        assert lib.lua_gettop(state) == 0

    long_chain = """
local first = {}
local t = first
for i = 2, 1001 do local nxt = {} t.BaseType = nxt t = nxt end
local last = {}
t.BaseType = last
"""
    cycle = "local first = {} first.BaseType = first\n"
    for prefix, chain in [(b"long_", long_chain), (b"cycle_", cycle)]:
        make(prefix + b"oi", lib.gen_obj_indexer, chain + "return nil, nil, nil, first, {}, nil", 6)
        make(prefix + b"on", lib.gen_obj_newindexer, chain + "return nil, nil, first, {}, nil", 5)
        make(prefix + b"ci", lib.gen_cls_indexer, chain + "return nil, nil, first, {}", 4)
        make(prefix + b"cn", lib.gen_cls_newindexer, chain + "return nil, first, {}", 3)
    # 1000 types are walked: an entry on the 1000th is found.
    make(b"deep_oi", lib.gen_obj_indexer, """
local first = {}
local t = first
for i = 2, 1000 do local nxt = {} t.BaseType = nxt t = nxt end
return nil, nil, nil, first, {[t] = function(obj, key) return "deep " .. key end}, nil
""", 6)
    run(state, """
local function raises(f, ...)
    for _ = 1, 2 do  -- the closure is left as it was: the walk fails again
        local ok, err = pcall(f, ...)
        assert(not ok and tostring(err):find("BaseType chain is longer than 1000 types", 1, true), tostring(err))
    end
end
local obj, cls = {}, {}
for _, p in ipairs({"long_", "cycle_"}) do
    raises(_G[p .. "oi"], obj, "x")
    raises(_G[p .. "on"], obj, "x", 1)
    raises(_G[p .. "ci"], cls, "x")
    raises(_G[p .. "cn"], cls, "x", 1)
    _G[p .. "oi"], _G[p .. "on"], _G[p .. "ci"], _G[p .. "cn"] = nil
end
assert(deep_oi(obj, "x") == "deep x")
assert(deep_oi(obj, "y") == "deep y")
deep_oi = nil
""")


def check_path_access(state):
    # LuaTable.GetInPath/SetInPath: dotted paths through nested tables.
    for name in ["xlua_pgettable_bypath", "xlua_psettable_bypath"]:
        getattr(lib, name).argtypes = [P, C.c_int, C.c_char_p]
        getattr(lib, name).restype = C.c_int
    for name in ["xlua_pgettable", "xlua_psettable"]:
        getattr(lib, name).argtypes = [P, C.c_int]
        getattr(lib, name).restype = C.c_int
    push_results(state, "t = {a = {b = {c = 1}, n = 5, s = 'str'}, top = 2, [''] = {[''] = 'empty'}} return t", 1)

    def get(path):
        assert lib.xlua_pgettable_bypath(state, 1, path) == 0, path
        assert lib.lua_gettop(state) == 2
        value = lib.lua_type(state, -1), lib.lua_tolstring(state, -1, None)
        lib.lua_settop(state, 1)
        return value

    def set_value(path, text):
        lib.lua_pushstring(state, text)
        status = lib.xlua_psettable_bypath(state, 1, path)
        message = lib.lua_tolstring(state, -1, None) if status else None
        assert lib.lua_gettop(state) == (2 if status else 1), path
        lib.lua_settop(state, 1)
        return status, message

    TNIL, TNUMBER, TSTRING, TTABLE = 0, 3, 4, 5
    assert get(b"a.b.c") == (TNUMBER, b"1")
    assert get(b"a.b")[0] == TTABLE
    assert get(b"top") == (TNUMBER, b"2")
    assert get(b"a.n") == (TNUMBER, b"5")
    assert get(b"missing") == (TNIL, None)
    assert get(b"a.missing") == (TNIL, None)
    assert get(b"a.missing.c") == (TNIL, None)  # a missing table midway
    assert get(b"a.n.c") == (TNIL, None)  # a number midway
    assert get(b"a.s.len") == (TNIL, None)  # a string midway: not indexed
    assert get(b"a.b.c.d") == (TNIL, None)
    assert get(b".") == (TSTRING, b"empty")
    assert set_value(b"a.b.d", b"v") == (0, None)
    assert get(b"a.b.d") == (TSTRING, b"v")
    assert set_value(b"a.b.c", b"w") == (0, None)
    assert get(b"a.b.c") == (TSTRING, b"w")
    assert set_value(b"new", b"x") == (0, None)
    assert get(b"new") == (TSTRING, b"x")
    for path in [b"a.missing.d", b"a.n.d", b"a.b.d.e", b"nothere.x"]:
        status, message = set_value(path, b"v")
        assert status == LUA_ERRRUN and b"can not set value to " + path in message, (path, status, message)
    assert get(b"a.missing") == (TNIL, None)
    lib.lua_settop(state, 0)
    # xlua_pgettable/psettable: one key, metamethods allowed to raise.
    push_results(state, "return setmetatable({}, {__index = function(t, k) error('no ' .. k) end,"
                        " __newindex = function(t, k, v) error('ro ' .. k) end})", 1)
    lib.lua_pushstring(state, b"key")
    assert lib.xlua_pgettable(state, 1) == LUA_ERRRUN
    assert b"no key" in lib.lua_tolstring(state, -1, None)
    lib.lua_settop(state, 1)
    lib.lua_pushstring(state, b"key")
    lib.lua_pushstring(state, b"value")
    assert lib.xlua_psettable(state, 1) == LUA_ERRRUN
    assert b"ro key" in lib.lua_tolstring(state, -1, None)
    lib.lua_settop(state, 0)


def check_ref_table_access(state):
    """xlua_getref_get, _getfield, _set and _setfield (LuaTable.Get, ContainsKey and Set): t[k] for the
    registry reference of t, raw where lua_gettable and lua_settable run no metamethod (a present key, a
    missing key of a table without a metatable), through lua_pcall otherwise; the same results, errors
    and stack as lua_gettable and lua_settable."""
    I = C.POINTER(C.c_int)
    lib.luaL_unref.argtypes = [P, C.c_int, C.c_int]
    for name, args in [("xlua_getref_get", [P, C.c_int, I]), ("xlua_getref_set", [P, C.c_int, I]),
                       ("xlua_getref_getfield", [P, C.c_int, C.c_char_p, C.c_int, I]),
                       ("xlua_getref_setfield", [P, C.c_int, C.c_char_p, C.c_int, I])]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = C.c_int
    TNIL, TBOOLEAN, TNUMBER, TSTRING, TFUNCTION = 0, 1, 3, 4, 6
    run(state, """
        log = {}
        plain = {a = 1, f = false, [2] = 'two', ['n\\0ul'] = 'nul key'}
        base = {b = 'from base'}
        child = setmetatable({a = 'own'}, {__index = base,
            __newindex = function(t, k, v) log[#log + 1] = tostring(k) rawset(t, k, v) end})
        nometa = setmetatable({}, {})
        bad = setmetatable({x = 'raw'}, {__index = function(t, k) error('no ' .. k) end,
            __newindex = function(t, k, v) error('ro ' .. k) end})""")
    refs = {}
    for name in ["plain", "child", "nometa", "bad"]:
        push_results(state, "return " + name, 1)
        refs[name] = lib.luaL_ref(state, REGISTRY)
    lib.lua_pushstring(state, b"text")  # not a table: a string's __index is the string library
    refs["text"] = lib.luaL_ref(state, REGISTRY)
    top = C.c_int(-1)
    lib.lua_pushboolean(state, 1)  # something below, which every call leaves alone

    def get(table, key):
        """(type, text) of t[key] for a str key (getfield) or a pushed int key (get); the stack as before."""
        if isinstance(key, bytes):
            t = lib.xlua_getref_getfield(state, refs[table], key, len(key), C.byref(top))
        else:
            lib.xlua_pushinteger(state, key)
            t = lib.xlua_getref_get(state, refs[table], C.byref(top))
        assert top.value == 1 and lib.lua_gettop(state) == 2, (table, key, top.value)
        assert t == -1 or t == lib.lua_type(state, -1), (table, key, t)
        value = t, lib.lua_tolstring(state, -1, None) if t in (-1, TNUMBER, TSTRING) else None
        lib.lua_settop(state, 1)
        return value

    def set_value(table, key, text):
        """The status of t[key] = text (nil for None); the stack as before, or with the error on the top."""
        if isinstance(key, bytes):
            lib.lua_pushstring(state, text)
            status = lib.xlua_getref_setfield(state, refs[table], key, len(key), C.byref(top))
        else:
            lib.xlua_pushinteger(state, key)
            lib.lua_pushstring(state, text)
            status = lib.xlua_getref_set(state, refs[table], C.byref(top))
        assert top.value == 1 and lib.lua_gettop(state) == (2 if status else 1), (table, key, top.value)
        message = lib.lua_tolstring(state, -1, None) if status else None
        lib.lua_settop(state, 1)
        return status, message

    assert get("plain", b"a") == (TNUMBER, b"1")  # present: raw
    assert get("plain", b"f") == (TBOOLEAN, None)  # false is present
    assert get("plain", 2) == (TSTRING, b"two")
    assert get("plain", b"n\0ul") == (TSTRING, b"nul key")  # the length, not a C string
    assert get("plain", b"missing") == (TNIL, None)  # missing, no metatable: raw
    assert get("plain", 3) == (TNIL, None)
    assert get("child", b"a") == (TSTRING, b"own")  # present with a metatable: raw
    assert get("child", b"b") == (TSTRING, b"from base")  # missing: __index
    assert get("child", b"c") == (TNIL, None)
    assert get("nometa", b"x") == (TNIL, None)  # a metatable without __index
    assert get("bad", b"x") == (TSTRING, b"raw")
    status, message = get("bad", b"y")
    assert status == -1 and b"no y" in message, message
    assert get("text", b"upper")[0] == TFUNCTION  # not a table: lua_gettable
    assert get("text", b"nothere") == (TNIL, None)

    assert set_value("child", b"a", b"changed") == (0, None)  # present: raw, no __newindex
    assert set_value("child", b"n", b"new") == (0, None)  # missing: __newindex
    assert set_value("child", 5, b"five") == (0, None)
    assert set_value("child", b"a", None) == (0, None)  # present, set to nil: raw
    assert set_value("child", b"a", b"again") == (0, None)  # missing now: __newindex
    assert get("child", b"a") == (TSTRING, b"again") and get("child", 5) == (TSTRING, b"five")
    run(state, "assert(table.concat(log, ',') == 'n,5,a', table.concat(log, ','))")
    assert set_value("plain", b"new", b"x") == (0, None)  # missing, no metatable: lua_settable
    assert set_value("plain", 2, b"deux") == (0, None)
    assert get("plain", b"new") == (TSTRING, b"x") and get("plain", 2) == (TSTRING, b"deux")
    assert set_value("bad", b"x", b"raw2") == (0, None)
    for key in [b"y", 7]:
        status, message = set_value("bad", key, b"v")
        assert status == LUA_ERRRUN and b"ro " in message, (key, status, message)
    status, message = set_value("text", b"x", b"v")
    assert status == LUA_ERRRUN and b"index" in message, message
    status, message = set_value("plain", b"\0", None)  # a missing key set to nil: lua_settable, no error
    assert status == 0, message
    lib.lua_settop(state, 0)
    for ref in refs.values():
        lib.luaL_unref(state, REGISTRY, ref)
    run(state, "log, plain, base, child, nometa, bad = nil")


def check_ref_table_values(state):
    """xlua_getref_getvalue and _getfieldvalue (LuaTable.Get of a number or a boolean; 2026-10-31):
    the read of xlua_getref_get and _getfield, the value converted as xlua_tointeger64 (conv 1),
    lua_tonumber (2) or lua_toboolean (3) convert it, and popped. Every value, key
    and path (raw, __index, a failing __index) gives what those calls give one after another, the stack
    back at its top, and an error on the top as before; 64-bit integers keep all their bits."""
    I = C.POINTER(C.c_int)
    I64 = C.POINTER(C.c_int64)
    for name, args in [("xlua_getref_get", [P, C.c_int, I]), ("xlua_getref_getfield", [P, C.c_int, C.c_char_p, C.c_int, I]),
                       ("xlua_getref_getvalue", [P, C.c_int, C.c_int, I, I64, I]),
                       ("xlua_getref_getfieldvalue", [P, C.c_int, C.c_char_p, C.c_int, C.c_int, I, I64, I])]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = C.c_int
    lib.xlua_tointeger64.argtypes = [P, C.c_int, C.POINTER(C.c_int)]
    lib.xlua_tointeger64.restype = C.c_int64
    lib.lua_tonumber.argtypes = [P, C.c_int]
    lib.lua_tonumber.restype = C.c_double
    lib.luaL_unref.argtypes = [P, C.c_int, C.c_int]
    jit = is_luajit(state)
    values = ["0", "7", "-1", "3.0", "-0.0", "2.75", "0/0", "1/0", "-1/0", "2^53", "-2^63", "2^63", "1e300",
              "'12'", "' 7 '", "'0x10'", "'2.75'", "'12abc'", "''", "true", "false", "{}", "print",
              # i64lib values: integers on Lua 5.3+, int64/uint64 userdata (their bits) on LuaJIT.
              "uint64.parse('18446744073709551615')", "uint64.parse('9223372036854775807')"]
    if not jit:
        values += ["math.maxinteger", "math.mininteger", "(1 << 53) + 1", "-(1 << 62) - 3"]
    run(state, "vals = {" + ", ".join("%s" % v for v in values) + "}\n"
               "named = {}\nfor i, v in ipairs(vals) do named['k' .. i] = v end\n"
               "for i = 1, #vals do assert(vals[i] ~= nil) end\n"
               "proxy = setmetatable({}, {__index = function(t, k) if k == 'bad' then error('no ' .. k) end"
               " return named[k] end})")
    refs = {}
    for name in ["vals", "named", "proxy"]:
        push_results(state, "return " + name, 1)
        refs[name] = lib.luaL_ref(state, REGISTRY)
    top = C.c_int(-1)
    value = C.c_int64(-1)
    valid = C.c_int(-1)
    lib.lua_pushboolean(state, 1)  # something below, which every call leaves alone

    def reference(table, key, conv):
        """(type, value, valid, error) of the read and conversion as separate calls; the stack as before."""
        if isinstance(key, bytes):
            t = lib.xlua_getref_getfield(state, refs[table], key, len(key), C.byref(top))
        else:
            lib.xlua_pushinteger(state, key)
            t = lib.xlua_getref_get(state, refs[table], C.byref(top))
        assert top.value == 1 and lib.lua_gettop(state) == 2, (table, key)
        v, ok, err = 0, 1, None
        if t < 0:
            err = lib.lua_tolstring(state, -1, None)
        elif conv == 1:
            ok_c = C.c_int(-1)
            v = lib.xlua_tointeger64(state, -1, C.byref(ok_c))
            ok = ok_c.value
        elif conv == 2:
            v = lib.lua_tonumber(state, -1)
        elif conv == 3:
            v = lib.lua_toboolean(state, -1)
        lib.lua_settop(state, 1)
        return t, v, ok, err

    def one_call(table, key, conv):
        if isinstance(key, bytes):
            t = lib.xlua_getref_getfieldvalue(state, refs[table], key, len(key), conv, C.byref(top), C.byref(value),
                                              C.byref(valid))
        else:
            lib.xlua_pushinteger(state, key)
            t = lib.xlua_getref_getvalue(state, refs[table], conv, C.byref(top), C.byref(value), C.byref(valid))
        assert top.value == 1 and lib.lua_gettop(state) == (2 if t < 0 else 1), (table, key, conv, t, lib.lua_gettop(state))
        v = value.value
        if conv == 2:
            v = struct.unpack("<d", struct.pack("<q", v))[0]
        err = lib.lua_tolstring(state, -1, None) if t < 0 else None
        lib.lua_settop(state, 1)
        return t, v, valid.value, err

    def same(a, b):
        return a == b or (isinstance(a, float) and isinstance(b, float) and math.isnan(a) and math.isnan(b))

    checked = 0
    keys = [("vals", i + 1) for i in range(len(values))] + [("named", ("k%d" % (i + 1)).encode()) for i in range(len(values))]
    keys += [("proxy", ("k%d" % (i + 1)).encode()) for i in range(len(values))]  # __index under lua_pcall
    keys += [("vals", len(values) + 1), ("named", b"missing"), ("proxy", b"missing"), ("proxy", b"bad")]
    for table, key in keys:
        for conv in range(1, 4):
            want, got = reference(table, key, conv), one_call(table, key, conv)
            assert all(same(x, y) for x, y in zip(want, got)), (table, key, conv, want, got)
            checked += 1
    # The bits of 64-bit integers and of uint64 values above 2^63, on every runtime.
    t, v, ok, _ = one_call("named", b"k%d" % (values.index("uint64.parse('18446744073709551615')") + 1), 1)
    assert (t in (3, 7), v, ok) == (True, -1, 1), (t, v, ok)
    if not jit:
        t, v, ok, _ = one_call("named", b"k%d" % (values.index("(1 << 53) + 1") + 1), 1)
        assert (v, ok) == (2**53 + 1, 1), (v, ok)
        t, v, ok, _ = one_call("named", b"k%d" % (values.index("math.mininteger") + 1), 1)
        assert (v, ok) == (-2**63, 1), (v, ok)
    t, v, ok, err = one_call("proxy", b"bad", 2)
    assert t == -1 and b"no bad" in err, (t, err)
    lib.lua_settop(state, 0)
    for ref in refs.values():
        lib.luaL_unref(state, REGISTRY, ref)
    run(state, "vals, named, proxy = nil")
    assert checked == len(keys) * 3


def check_ref_fields(state):
    """xlua_ref_getfield and xlua_ref_setfield (LuaTable.Get, Set and their paths in the plain case): what they
    give is what xlua_getref_getfield, xlua_pgettable_bypath and the setters give, and in every other case they
    say so and do nothing."""
    I, I64, U16 = C.POINTER(C.c_int), C.POINTER(C.c_int64), C.POINTER(C.c_uint16)
    for name, args, result in [
            ("xlua_ref_getfield", [P, C.c_int, U16, C.c_int, C.c_int, C.c_int, I64, I], C.c_int),
            ("xlua_ref_setfield", [P, C.c_int, U16, C.c_int, C.c_int, C.c_int, C.c_int64], C.c_int),
            ("xlua_getref_getfield", [P, C.c_int, C.c_char_p, C.c_int, I], C.c_int),
            ("xlua_pgettable_bypath", [P, C.c_int, C.c_char_p], C.c_int), ("xlua_tointeger64", [P, C.c_int, I], C.c_int64),
            ("xlua_getref_setfield", [P, C.c_int, C.c_char_p, C.c_int, I], C.c_int), ("lua_tonumber", [P, C.c_int], C.c_double),
            ("luaL_unref", [P, C.c_int, C.c_int], None), ("lua_pushvalue", [P, C.c_int], None), ("lua_topointer", [P, C.c_int], P)]:
        getattr(lib, name).argtypes, getattr(lib, name).restype = args, result
    run(state, """
calls = 0
local long = ("n"):rep(41)
plain = {hp = 5, half = 2.5, whole = 3.0, text = "12", word = "x", yes = true, no = false, [""] = 8, [("s"):rep(40)] = 9, [long] = 10,
    ["\\195\\169"] = 11, ["a.b"] = 12, ["a\\0b"] = 13, nan = 0/0, big = 2^53, f = print, a = {b = {c = 6, [""] = 7}, n = 1, s = "str"},
    [1] = 14, ["1"] = 15}
plain.a.up = plain
class = {hp = 50, kind = "orc", stats = {str = 4}}
class.__index = class
object = setmetatable({name = "grub", own = {x = 1}}, class)
middle = setmetatable({mid = 1}, {__index = object})
computed = setmetatable({hp = 1}, {__index = function(t, k) calls = calls + 1 return k == "none" and nil or k .. "!" end,
    __newindex = function(t, k, v) calls = calls + 1 rawset(t, k, v) end})
through = setmetatable({}, {__index = computed})
bare = setmetatable({hp = 2}, {__len = function() return 1 end})
cycle = {} setmetatable(cycle, {__index = cycle})
short = setmetatable({}, {__index = "text"})
holder = {class = class, object = object, computed = computed, through = through, bare = bare, middle = middle, short = short}
number, word = 5, "a string"
""")
    tables = ["plain", "class", "object", "middle", "computed", "through", "bare", "cycle", "short", "holder", "number", "word"]
    refs = {}
    for name in tables:
        push_results(state, "return " + name, 1)
        refs[name] = lib.luaL_ref(state, REGISTRY)
    names = ["hp", "half", "whole", "text", "word", "yes", "no", "", "s" * 40, "n" * 41, "\u00e9", "\u4e2d", "a.b", "a\0b", "nan", "big", "f", "a",
             "1", "kind", "stats", "name", "own", "mid", "none", "missing", "len", "rep", "\ud800"]
    paths = ["a.b.c", "a.b.", "a.n", "a.n.x", "a.s.x", "a.up.a.b.c", "missing.x", ".", "..", "class.hp", "object.kind", "object.stats.str", "middle.hp",
             "middle.stats.str", "computed.hp", "computed.other", "through.other", "bare.hp", "bare.no", "a.b.c.d", "short.len", "stats.str"]
    top, valid, value = C.c_int(-1), C.c_int(-1), C.c_int64(-1)
    lib.lua_pushboolean(state, 1)  # something below, which every call leaves alone

    def wide(text):
        units = text.encode("utf-16-le", "surrogatepass")
        return (C.c_uint16 * (len(units) // 2 + 1)).from_buffer_copy(units + b"\0\0"), len(units) // 2

    def converted(conv):
        ok = C.c_int(1)
        if conv == 1:
            return lib.xlua_tointeger64(state, -1, C.byref(ok)), ok.value
        if conv == 2:
            return struct.pack("<d", lib.lua_tonumber(state, -1)), 1
        return lib.lua_toboolean(state, -1), 1

    def push_old(table, text, path):
        """The value of the other way on the top; its type, or -1."""
        data = text.encode("utf-8", "replace")
        if not path:
            return lib.xlua_getref_getfield(state, refs[table], data, len(data), C.byref(top))
        lib.xlua_rawgeti(state, REGISTRY, refs[table])
        return -1 if lib.xlua_pgettable_bypath(state, -1, data) else lib.lua_type(state, -1)

    def calls():
        push_results(state, "return calls", 1)
        n = lib.lua_tonumber(state, -1)
        lib.lua_settop(state, 1)
        return n

    plain = other = 0
    for table in tables:
        for text, path in [(n, 0) for n in names] + [(n, 1) for n in names + paths]:
            key, length = wide(text)
            for conv in (-1, 0, 1, 2, 3):
                before = calls()
                kind = lib.xlua_ref_getfield(state, refs[table], key, length, path, conv, C.byref(value), C.byref(valid))
                here = (table, text, path, conv)
                if kind < 0:
                    assert kind == -2 and lib.lua_gettop(state) == 1, here
                    other += 1
                    continue
                plain += 1
                assert lib.lua_gettop(state) == (2 if conv == 0 else 1), here
                assert "\0" not in text, here  # C# refuses such a path, and may end such a key at the NUL
                old = push_old(table, text, path)
                assert old == kind, (here, kind, old)
                if conv == 0:
                    assert value.value == 1, here
                    lib.lua_pushvalue(state, 2)
                    push = lib.lua_gettop(state)
                    text_new, text_old = lib.lua_topointer(state, push), lib.lua_topointer(state, push - 1)
                    assert (text_new == text_old and lib.lua_tonumber(state, push) == lib.lua_tonumber(state, push - 1)) or "nan" in text, here
                elif conv > 0:
                    want, ok = converted(conv)
                    got = struct.pack("<q", value.value) if conv == 2 else value.value
                    assert (got, valid.value) == (want, ok) or text == "nan" and conv == 2, (here, got, valid.value, want, ok)
                lib.lua_settop(state, 1)
                assert calls() == before, here  # nothing with a side effect ran, in either way
    # Which cases are plain: all but the odd keys, __index functions and the values that are no tables.
    def takes(table, text, path=0):
        key, length = wide(text)
        return lib.xlua_ref_getfield(state, refs[table], key, length, path, -1, C.byref(value), C.byref(valid)) != -2
    for table, text, path in [("plain", "hp", 0), ("plain", "s" * 40, 0), ("plain", "missing", 0), ("object", "hp", 0), ("middle", "kind", 0),
                              ("object", "missing", 0), ("bare", "missing", 0), ("computed", "hp", 0), ("holder", "middle.stats.str", 1), ("plain", "a.n.x", 1)]:
        assert takes(table, text, path), (table, text)
    for table, text, path in [("plain", "n" * 41, 0), ("plain", "\u00e9", 0), ("computed", "missing", 0), ("through", "x", 0), ("cycle", "x", 0), ("short", "len", 0),
                              ("number", "x", 0), ("word", "len", 0), ("plain", "a\0b", 0), ("plain", "a\0b", 1), ("holder", "computed.other.x", 1), ("plain", "n" * 41 + ".x", 1)]:
        assert not takes(table, text, path), (table, text)
    assert plain > 2000 and other > 500, (plain, other)

    # Writes: over a number, a string or a boolean, never a new field, and as the setters write.
    def write(table, text, path, conv, bits):
        key, length = wide(text)
        done = lib.xlua_ref_setfield(state, refs[table], key, length, path, conv, bits)
        assert lib.lua_gettop(state) == 1
        return done
    bits = lambda d: struct.unpack("<q", struct.pack("<d", d))[0]
    for table, text, path, read in [("plain", "hp", 0, "plain.hp"), ("plain", "text", 0, "plain.text"), ("plain", "no", 0, "plain.no"), ("plain", "a.b.c", 1, "plain.a.b.c"),
                                    ("computed", "hp", 0, "computed.hp"), ("holder", "middle.stats.str", 1, "class.stats.str"), ("class", "kind", 0, "object.kind")]:
        for conv, raw, wanted in [(1, -7, "-7"), (1, 2**31 - 1, "2147483647"), (2, bits(2.5), "2.5"), (2, bits(3.0), "3.0"), (2, bits(-0.0), "-0.0"),
                                  (3, 1, "true"), (3, 0, "false")]:
            assert write(table, text, path, conv, raw) == 1, (table, text)
            run(state, "local v = %s assert(rawequal(v, %s) and tostring(v) == tostring(%s), tostring(v))" % (read, wanted, wanted))
        assert write(table, text, path, 2, bits(float("nan"))) == 1
        run(state, "local v = %s assert(v ~= v and type(v) == 'number')" % read)
        # Bits of a NaN that would be another type inside LuaJIT.
        assert write(table, text, path, 2, -1) == 1
        run(state, "local v = %s assert(v ~= v and type(v) == 'number')" % read)
    before = calls()
    for table, text, path in [("plain", "missing", 0), ("object", "hp", 0), ("computed", "fresh", 0), ("plain", "a.fresh", 1), ("plain", "a.n.x", 1), ("plain", "missing.x", 1),
                              ("plain", "n" * 41, 0), ("plain", "\u00e9", 0), ("number", "x", 0), ("plain", "a\0b", 1)]:
        assert write(table, text, path, 1, 1) == 0, (table, text)
    assert calls() == before
    run(state, "assert(plain.missing == nil and rawget(object, 'hp') == nil and rawget(computed, 'fresh') == nil and plain.a.fresh == nil and plain['a\\0b'] == 13)")

    # Without a key the number is the key: the array part, the hash part, __index, as xlua_getref_get reads them.
    lib.xlua_getref_get.argtypes, lib.xlua_getref_get.restype = [P, C.c_int, I], C.c_int
    run(state, """
list = {10, 20.5, "30", true, false, nil, 70, [100] = 1000, [-3] = 5, [0] = 6, [2^31 - 1] = 7, ["1"] = "text", [2.5] = 8}
sublist = setmetatable({[2] = 2}, {__index = list})
fakelist = setmetatable({}, {__index = function(t, k) calls = calls + 1 return k end})
""")
    for name in ["list", "sublist", "fakelist"]:
        push_results(state, "return " + name, 1)
        refs[name] = lib.luaL_ref(state, REGISTRY)
        lib.lua_settop(state, 1)
    for table in ["list", "sublist"]:
        for number in [1, 2, 3, 4, 5, 6, 7, 8, 100, -3, 0, 2**31 - 1, -2**31, 99]:
            for conv in (-1, 0, 1, 2, 3):
                here = (table, number, conv)
                kind = lib.xlua_ref_getfield(state, refs[table], None, number, 0, conv, C.byref(value), C.byref(valid))
                assert kind >= 0 and lib.lua_gettop(state) == (2 if conv == 0 else 1), (here, kind)
                lib.xlua_pushinteger(state, number)
                assert lib.xlua_getref_get(state, refs[table], C.byref(top)) == kind, here
                if conv == 0:
                    assert value.value == 1 and lib.lua_tonumber(state, 2) == lib.lua_tonumber(state, 3), here
                elif conv > 0:
                    want, ok = converted(conv)
                    assert ((struct.pack("<q", value.value) if conv == 2 else value.value), valid.value) == (want, ok), here
                lib.lua_settop(state, 1)
    before = calls()
    assert lib.xlua_ref_getfield(state, refs["fakelist"], None, 1, 0, 1, C.byref(value), C.byref(valid)) == -2
    for table, number, done in [("list", 1, 1), ("list", 100, 1), ("list", -3, 1), ("list", 6, 0), ("list", 8, 0), ("list", 101, 0), ("sublist", 1, 0), ("sublist", 2, 1),
                                ("fakelist", 1, 0)]:
        assert lib.xlua_ref_setfield(state, refs[table], None, number, 0, 1, 77) == done, (table, number)
    # An integer wider than 32 bits: a 32-bit LuaJIT kept its low half.
    for number in (2**40 + 1, -2**53, 2**31, 77):
        assert lib.xlua_ref_setfield(state, refs["list"], None, 100, 0, 1, number) == 1
        assert lib.xlua_ref_getfield(state, refs["list"], None, 100, 0, 1, C.byref(value), C.byref(valid)) == 3
        assert (value.value, valid.value) == (number, 1), (value.value, number)
    assert calls() == before and lib.lua_gettop(state) == 1
    run(state, """assert(list[1] == 77 and list[100] == 77 and list[-3] == 77 and list[2] == 20.5 and list["1"] == "text" and list[6] == nil and list[8] == nil
        and list[101] == nil and rawget(sublist, 1) == nil and sublist[2] == 77 and next(fakelist) == nil)
    list, sublist, fakelist = nil""")

    # Keys that Lua has not seen are garbage of these calls alone: the collector still runs.
    run(state, "collectgarbage()")
    push_results(state, "return collectgarbage('count')", 1)
    start = lib.lua_tonumber(state, -1)
    lib.lua_settop(state, 1)
    for i in range(60000):
        key, length = wide("a key made by C# %d" % i)
        lib.xlua_ref_getfield(state, refs["plain"], key, length, 0, (-1, 1, 2, 3)[i % 4], C.byref(value), C.byref(valid))  # each with a collection due, too
    push_results(state, "return collectgarbage('count')", 1)
    grown = lib.lua_tonumber(state, -1) - start
    assert grown < 1500, "%d KB of keys were not collected" % grown  # 60,000 of them are 3 to 4 MB
    lib.lua_settop(state, 0)
    for ref in refs.values():
        lib.luaL_unref(state, REGISTRY, ref)
    run(state, "plain, class, object, middle, computed, through, bare, cycle, short, holder, number, word, calls = nil")


def check_ref_absent_nil(state):
    """The nil that xlua_ref_getfield pushes for an absent field is the nil of scripts. Lua 5.4
    keeps another kind of nil for an absent key, which is not equal to it."""
    U16, value, valid = C.POINTER(C.c_uint16), C.c_int64(), C.c_int()
    lib.luaL_ref.argtypes = [P, C.c_int]
    lib.xlua_ref_getfield.argtypes = [P, C.c_int, U16, C.c_int, C.c_int, C.c_int, C.POINTER(C.c_int64), C.POINTER(C.c_int)]
    lib.lua_rawequal.argtypes = [P, C.c_int, C.c_int]
    for code in ("return {}", "return {other = 1}", "return setmetatable({}, {__index = {}})"):
        push_results(state, code, 1)
        ref = lib.luaL_ref(state, REGISTRY)
        key = (C.c_uint16 * 6)(*b"absent")
        assert lib.xlua_ref_getfield(state, ref, key, 6, 0, 0, C.byref(value), C.byref(valid)) == 0
        lib.lua_pushnil(state)
        assert lib.lua_rawequal(state, -1, -2) == 1, code
        lib.lua_settop(state, 0)


def check_dropped_objects(_):
    """Handles of C# objects that a script drops at once are finalized as fast as they are
    made, without a full collection (HANDLE_WEIGHT in xlua.c). By bytes alone PUC Lua let more
    of them pile up with every cycle: 69,000 to 141,000 of 200,000. In a state of its own, whose
    heap is small, and for both functions that push a handle."""
    for name in ["xlua_pushcsobj", "xlua_pushcsobj_checked"]:
        L = lib.luaL_newstate()
        try:
            lib.luaL_openlibs.argtypes, lib.luaL_openlibs.restype = [P], None
            lib.lua_pushcclosure.argtypes, lib.lua_pushcclosure.restype = [P, P, C.c_int], None
            push_handle = getattr(lib, name)
            push_handle.argtypes, push_handle.restype = [P, C.c_int, C.c_int, C.c_int, C.c_int], None
            lib.luaL_openlibs(L)
            meta = tagged_meta(L)
            lib.xlua_rawgeti(L, REGISTRY, meta)
            lib.lua_setglobal(L, b"meta")
            push_results(L, "return setmetatable({}, {__mode = 'v'})", 1)
            cache = lib.luaL_ref(L, REGISTRY)
            made = [0]
            run(L, "dead = 0 meta.__gc = function() dead = dead + 1 end")

            @CSFunction
            def make(l):
                made[0] += 1
                push_handle(l, made[0], meta, 1, cache)
                return 1
            lib.lua_pushcclosure(L, C.cast(make, P), 0)
            lib.lua_setglobal(L, b"make")
            run(L, """
local most = 0
for i = 1, 200000 do
    make()
    if i - dead > most then most = i - dead end
end
assert(most < 20000, most .. " of 200,000 dropped handles wait for their finalizer")""")
        finally:
            lib.lua_close(L)


def check_ref_path_weak(state):
    """A path of xlua_ref_getfield and xlua_ref_setfield through a table that only a weak table
    holds: making the next name can start an emergency collection, which freed that table
    while the path was at it. Only an allocation that the system refuses does this."""
    if is_luajit(state):
        return
    hooked = HookedState()
    with hooked as L:
        value, valid, U16 = C.c_int64(), C.c_int(), C.POINTER(C.c_uint16)
        lib.luaL_ref.argtypes = [P, C.c_int]
        lib.xlua_ref_getfield.argtypes = [P, C.c_int, U16, C.c_int, C.c_int, C.c_int, C.POINTER(C.c_int64), C.POINTER(C.c_int)]
        lib.xlua_ref_setfield.argtypes = [P, C.c_int, U16, C.c_int, C.c_int, C.c_int, C.c_int64]
        for i, conv in enumerate((1, 0, -1, None)):
            # The names are new, so that Lua allocates them; the last one is absent.
            path = "weak.new_name_%d" % i
            key = (C.c_uint16 * len(path))(*path.encode())
            push_results(L, "return setmetatable({}, {__mode = 'v'})", 1)
            ref = lib.luaL_ref(L, REGISTRY)
            run(L, "collectgarbage() collectgarbage()")
            lib.xlua_rawgeti(L, REGISTRY, ref)
            lib.lua_setglobal(L, b"holder")
            run(L, "holder.weak = {seen = 1} holder = nil")
            hooked.countdown, hooked.left, hooked.refused = 1, 1, 0
            if conv is None:
                assert lib.xlua_ref_setfield(L, ref, key, len(path), 1, 1, 7) == 0
            else:
                assert lib.xlua_ref_getfield(L, ref, key, len(path), 1, conv, C.byref(value), C.byref(valid)) == 0
                lib.lua_settop(L, lib.lua_gettop(L) - (conv == 0))
            assert hooked.refused == 1 and lib.lua_gettop(L) == 0
            # A length that no string has.
            assert lib.xlua_ref_getfield(L, ref, key, -1, 0, 1, C.byref(value), C.byref(valid)) == -2


def check_call_values(state):
    """The native calls that do the steps of a call between C# and Lua at once
    (2026-12-24): xlua_to_values (self and number or boolean arguments), xlua_method_prepare,
    xlua_pcall_value and xlua_call_values give the values, results, errors and stack of the
    single calls they stand for."""
    I = C.POINTER(C.c_int)
    I64 = C.POINTER(C.c_int64)
    for name, args in [("pcall_prepare", [P, C.c_int, C.c_int]), ("xlua_method_prepare", [P, C.c_int, C.c_int, I]),
                       ("xlua_pcall_value", [P, C.c_int, C.c_int, C.c_int, I64, I]),
                       ("xlua_call_values", [P, C.c_int, C.c_int, C.c_int, C.c_int64, C.c_int64, C.c_int64, I64, I]),
                       ("xlua_to_values", [P, C.c_int, C.POINTER(P), I, I64, I64, I64]), ("xlua_toself", [P, C.c_int, C.POINTER(P)]),
                       ("get_error_func_ref", [P]),
                       ("xlua_tocsobj_safe", [P, C.c_int]), ("xlua_tocsobj_fast", [P, C.c_int])]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = C.c_int
    lib.xlua_tointeger64.argtypes = [P, C.c_int, I]
    lib.xlua_tointeger64.restype = C.c_int64
    lib.lua_tonumber.argtypes = [P, C.c_int]
    lib.lua_tonumber.restype = C.c_double
    error_ref = lib.get_error_func_ref(state)
    value, valid, kind = C.c_int64(-7), C.c_int(-7), C.c_int(-7)
    lib.xlua_gl.argtypes = [P]
    lib.xlua_gl.restype = P
    gl = P()

    def bits(d):
        return struct.unpack("<q", struct.pack("<d", d))[0]

    def single(idx, conv):
        """The value and validity of one read by its own call."""
        ok = C.c_int(1)
        if conv == 1:
            v = lib.xlua_tointeger64(state, idx, C.byref(ok))
        else:
            v = bits(lib.lua_tonumber(state, idx)) if conv == 2 else lib.lua_toboolean(state, idx)
        return v, ok.value

    # Every value as each argument, read each way, with and without a self.
    values = ["7", "-1", "3.0", "2.75", "0/0", "2^63", "'12'", "'2.75'", "'x'", "true", "false", "nil", "{}", "print"]
    self_index, args = C.c_int(-7), [C.c_int64(-7) for _ in range(3)]
    refs = [C.byref(a) for a in args]
    for owner in ("nil", "io and io.stdout or print", "5"):
        for i, text in enumerate(values):
            picked = [text, values[(i + 3) % len(values)], values[(i + 8) % len(values)]]
            push_results(state, "return " + ", ".join([owner] + picked), 4)
            for mode in range(3):
                first = 2 if mode else 1
                for convs in [(1, 2, 3), (2, 3, 1), (3, 1, 2), (1, 1, 1), (2,), (1, 3), ()]:
                    code = mode | sum(conv << 4 * (n + 1) for n, conv in enumerate(convs))
                    gl.value = None
                    got = lib.xlua_to_values(state, code, C.byref(gl), C.byref(self_index), *refs)
                    want = [single(first + n, conv) for n, conv in enumerate(convs)]
                    assert got == sum(ok << n for n, (_, ok) in enumerate(want)), (picked, mode, convs, got)
                    assert [a.value for a in args] == [v for v, _ in want] + [0] * (3 - len(want)), (picked, mode, convs)
                    assert self_index.value == [-1, lib.xlua_tocsobj_fast(state, 1), lib.xlua_tocsobj_safe(state, 1)][mode]
                    assert lib.lua_gettop(state) == 4 and gl.value == lib.xlua_gl(state)
                if mode:
                    gl.value = None
                    assert lib.xlua_toself(state, mode - 1, C.byref(gl)) == self_index.value and gl.value == lib.xlua_gl(state)
            lib.lua_settop(state, 0)
    # A C# object as self.
    lib.lua_createtable(state, 0, 0)
    meta = lib.luaL_ref(state, REGISTRY)
    lib.lua_createtable(state, 0, 0)
    cache = lib.luaL_ref(state, REGISTRY)
    lib.xlua_pushcsobj.argtypes = [P, C.c_int, C.c_int, C.c_bool, C.c_int]
    lib.xlua_pushcsobj(state, 42, meta, True, cache)
    lib.xlua_pushinteger(state, 9)
    lib.xlua_to_values(state, 0x11, C.byref(gl), C.byref(self_index), *refs)
    assert (self_index.value, args[0].value) == (42, 9)
    assert [lib.xlua_toself(state, safe, C.byref(gl)) for safe in (0, 1)] == [
        lib.xlua_tocsobj_fast(state, 1), lib.xlua_tocsobj_safe(state, 1)]
    lib.lua_settop(state, 0)

    run(state, """seen = {}
        function record(...) seen = {n = select('#', ...), ...} return result, 'more' end
        function fail(...) seen = {n = select('#', ...)} error('no luck') end
        obj = setmetatable({plain = record, number = 5}, {__index = function(t, k)
            if k == 'bad' then error('no ' .. k) elseif k == 'inherited' then return record end end})""")
    functions = {}
    for name in ["record", "fail", "obj"]:
        push_results(state, "return " + name, 1)
        functions[name] = lib.luaL_ref(state, REGISTRY)
    lib.lua_pushboolean(state, 1)  # something below, which every call leaves alone

    def error_text(status, err_func):
        """The message of a failed call, whose stack is the error function and the error."""
        assert status == LUA_ERRRUN and lib.lua_gettop(state) == err_func + 1 == 3, (status, lib.lua_gettop(state))
        text = lib.lua_tolstring(state, -1, None)
        lib.lua_settop(state, 1)
        assert b"stack traceback" in text, text  # the error function ran
        return text

    for text in values:
        run(state, "result = " + text)
        for conv in range(4):
            if conv:
                push_results(state, "return result", 1)
                want = single(-1, conv)
                lib.lua_settop(state, 1)
            else:
                want = 0, 1
            err_func = lib.pcall_prepare(state, error_ref, functions["record"])
            lib.lua_pushboolean(state, 0)
            assert lib.xlua_pcall_value(state, 1, err_func, conv, C.byref(value), C.byref(valid)) == 0
            assert (value.value, valid.value, lib.lua_gettop(state)) == want + (1,), (text, conv)
            run(state, "assert(seen.n == 1 and seen[1] == false)")
            assert lib.xlua_call_values(state, error_ref, functions["record"], conv, 1, 2, 3, C.byref(value), C.byref(valid)) == 0
            assert (value.value, valid.value, lib.lua_gettop(state)) == want + (1,), (text, conv)
            run(state, "assert(seen.n == 0)")
    # The arguments: an int, a double, a boolean, in each place.
    for convs, args_in, expected in [((1, 2, 3), (-5, bits(0.5), 1), "-5, 0.5, true"), ((2, 3, 1), (bits(2.0), 0, 2**31 - 1), "2.0, false, 2147483647"),
                                     ((3, 1), (1, -2**31, 0), "true, -2147483648"), ((2,), (bits(1e300), 0, 0), "1e300")]:
        code = sum(conv << 4 * (n + 1) for n, conv in enumerate(convs))
        assert lib.xlua_call_values(state, error_ref, functions["record"], code, *args_in, C.byref(value), C.byref(valid)) == 0
        run(state, "local want = {n = %d, %s} assert(seen.n == want.n) for i = 1, want.n do "
                   "assert(seen[i] == want[i] and (not math.type or math.type(seen[i]) == math.type(want[i])), i) end" % (len(convs), expected))
    for conv in range(4):
        status = lib.xlua_call_values(state, error_ref, functions["fail"], 0x10 | conv, 1, 0, 0, C.byref(value), C.byref(valid))
        assert b"no luck" in error_text(status, lib.lua_gettop(state) - 1)
        err_func = lib.pcall_prepare(state, error_ref, functions["fail"])
        assert b"no luck" in error_text(lib.xlua_pcall_value(state, 0, err_func, conv, C.byref(value), C.byref(valid)), err_func)

    def prepare(name):
        lib.lua_pushstring(state, name)
        err_func = lib.xlua_method_prepare(state, error_ref, functions["obj"], C.byref(kind))
        assert err_func == 2 and lib.lua_gettop(state) == (4 if kind.value == 6 else 3), (name, err_func, lib.lua_gettop(state))
        return err_func

    for name in [b"plain", b"inherited"]:
        run(state, "result = 11")
        err_func = prepare(name)
        assert kind.value == 6, kind  # LUA_TFUNCTION
        assert lib.xlua_pcall_value(state, 1, err_func, 1, C.byref(value), C.byref(valid)) == 0
        assert (value.value, lib.lua_gettop(state)) == (11, 1)
        run(state, "assert(seen.n == 1 and seen[1] == obj)")
    for name, want in [(b"missing", 0), (b"number", 3), (b"bad", -1)]:
        prepare(name)
        assert kind.value == want, (name, kind)
        assert want != -1 or b"no bad" in lib.lua_tolstring(state, -1, None)
        lib.lua_settop(state, 1)
    lib.lua_settop(state, 0)
    lib.luaL_unref.argtypes = [P, C.c_int, C.c_int]
    for ref in list(functions.values()) + [meta, cache]:
        lib.luaL_unref(state, REGISTRY, ref)
    run(state, "seen, record, fail, obj, result = nil")


def check_protected_helpers(state):
    """xlua_pnext, xlua_plen and xlua_running (crash-inventory.md): table traversal
    and length for C#, which raised without a handler, and the running-call check
    of LuaEnv.Dispose."""
    lib.xlua_pnext.argtypes = [P, C.c_int]
    lib.xlua_pnext.restype = C.c_int
    lib.xlua_plen.argtypes = [P, C.c_int, C.POINTER(C.c_uint32)]
    lib.xlua_plen.restype = C.c_int
    lib.xlua_running.argtypes = [P]
    lib.xlua_running.restype = C.c_int
    jit = is_luajit(state)
    lib.lua_settop(state, 0)
    push_results(state, "return {a = 1, b = 2}", 1)
    lib.lua_pushnil(state)
    seen = 0
    while True:
        more = lib.xlua_pnext(state, -2)
        if more == 0:
            break
        assert more == 1 and lib.lua_gettop(state) == 3, more
        seen += 1
        lib.lua_settop(state, 2)  # keep the key
    assert seen == 2 and lib.lua_gettop(state) == 1, seen
    # A key that is not in the table: the error object replaces the key.
    lib.lua_pushstring(state, b"missing")
    assert lib.xlua_pnext(state, 1) == -1
    assert lib.lua_gettop(state) == 2 and b"invalid key to 'next'" in lib.lua_tolstring(state, -1, None)
    lib.lua_settop(state, 0)
    length = C.c_uint32()

    def plen(code):
        push_results(state, code, 1)
        length.value = 12345
        status = lib.xlua_plen(state, 1, C.byref(length))
        message = lib.lua_tolstring(state, -1, None) if status else None
        assert lib.lua_gettop(state) == (2 if status else 1), code
        lib.lua_settop(state, 0)
        return status, length.value if status == 0 else None, message

    assert plen("return {1, 2, 3}") == (0, 3, None)
    assert plen("return 'abcd'") == (0, 4, None)
    assert plen("return setmetatable({1, 2, 3}, {})") == (0, 3, None)  # a metatable without __len
    assert plen("return setmetatable({1, 2, 3}, {__len = function() return 7 end})") == (0, 3 if jit else 7, None)
    # A length that does not fit 32 bits is not cut to one that does.
    for n in ("4294967297", "-4294967295"):
        assert plen("return setmetatable({1}, {__len = function() return " + n + " end})") == (0, 1 if jit else 0xFFFFFFFF, None), n
    status, _, message = plen("return setmetatable({1}, {__len = function() error('len failed') end})")
    assert (status, message) == (0, None) if jit else (status == LUA_ERRRUN and b"len failed" in message), (status, message)
    status, _, message = plen("return setmetatable({1}, {__len = function() return 'x' end})")
    assert (status, message) == (0, None) if jit else (status == LUA_ERRRUN and b"integer" in message), (status, message)
    # Running: 0 at the top level, 1 inside a C function Lua called and inside a
    # coroutine that the main thread resumed.
    assert lib.xlua_running(state) == 0
    results = []

    @CSFunction
    def probe(L):
        results.append((lib.xlua_running(L), lib.xlua_running(state)))
        return 0

    lib.lua_pushcclosure.argtypes = [P, CSFunction, C.c_int]
    lib.lua_pushcclosure(state, probe, 0)
    lib.lua_setglobal(state, b"probe")
    run(state, "probe() coroutine.wrap(function() probe() end)()")
    assert results == [(1, 1), (1, 1)], results
    assert lib.xlua_running(state) == 0
    # Inside a __gc that a collection from C# runs: LuaJIT runs it on a thread of its
    # own, and LuaEnv.Dispose called there closed the state under it.
    run(state, """if newproxy then getmetatable(newproxy(true)).__gc = function() probe() end
        else setmetatable({}, {__gc = function() probe() end}) end""")
    lib.xlua_gc.argtypes = [P, C.c_int, C.c_int]
    lib.xlua_gc(state, 2, 0)  # LUA_GCCOLLECT
    assert results[2:] == [(1, 1)], results
    assert lib.xlua_running(state) == 0
    lib.lua_settop(state, 0)
    # xlua_getloaders (LuaEnv.AddSearcher) after a script replaced package or gave
    # _G an __index that raises: nil, where it raised with no handler (Lua's panic;
    # found by Test/Fuzz/fuzz_bridge.c).
    lib.xlua_getloaders.argtypes = [P]
    lib.xlua_getloaders(state)
    assert lib.lua_gettop(state) == 1 and lib.lua_type(state, 1) == 5  # LUA_TTABLE
    lib.lua_settop(state, 0)
    for code in ["package = nil", "package = true",
                 "setmetatable(_G, {__index = function() error('no globals') end}) package = nil"]:
        run(state, "saved_package = saved_package or package " + code)
        lib.xlua_getloaders(state)
        assert lib.lua_gettop(state) == 1 and lib.lua_type(state, 1) == 0, code  # LUA_TNIL
        lib.lua_settop(state, 0)
        run(state, "setmetatable(_G, nil) package = saved_package")
    run(state, "saved_package = nil")


def check_error_handler(state):
    """LuaEnv's message handler (errorfunc) after a script replaced debug or
    debug.traceback: the message with a traceback, where it raised ("error in error
    handling", and on LuaJIT with a hook that makes a protected call, recursion until
    the C stack overflowed; found by Test/Fuzz/fuzz_bridge.c)."""
    lib.get_error_func_ref.argtypes = [P]
    lib.pcall_prepare.argtypes = [P, C.c_int, C.c_int]
    error_ref = lib.get_error_func_ref(state)

    def call(setup, body="error('boom')"):
        lib.lua_settop(state, 0)
        run(state, "saved_debug = saved_debug or debug " + setup)
        assert lib.luaL_loadstring(state, body.encode()) == 0
        func_ref = lib.luaL_ref(state, REGISTRY)
        base = lib.pcall_prepare(state, error_ref, func_ref)
        status = lib.lua_pcall(state, 0, 0, base)
        message = lib.lua_tolstring(state, -1, None)
        lib.lua_settop(state, 0)
        run(state, "debug = saved_debug saved_debug = nil")
        return status, message

    status, message = call("")
    assert status == LUA_ERRRUN and b"boom" in message and b"stack traceback" in message, (status, message)
    for setup in ["debug = nil", "debug = 1", "debug = {traceback = 1}"]:
        status, message = call(setup)
        assert status == LUA_ERRRUN and b"boom" in message and b"stack traceback" in message, (setup, status, message)
    status, message = call("debug = {traceback = function(m) return 'mine: ' .. tostring(m) end}")
    assert status == LUA_ERRRUN and message.startswith(b"mine: "), message  # a script's own traceback is used
    status, message = call("debug = nil", "error({})")
    assert status == LUA_ERRRUN and message is None, message  # a table error stays a table
    status, message = call("debug = nil", "error()")
    assert status == LUA_ERRRUN and message.startswith(b"stack traceback"), message  # nil: the traceback alone
    if is_luajit(state):
        # The recursion: a hook that makes a protected call inside the handler.
        status, message = call("debug.sethook(function() pcall(type) end, 'c') debug = nil")
        run(state, "debug.sethook()")
        assert status == LUA_ERRRUN and b"boom" in message, (status, message)


def check_weak_table_metatable(state):
    """A new metatable for an all-weak table during a GC cycle (Lua 5.3.6: freed while
    in use, "New metatable in an all-weak table can fool the GC", lua.org/bugs.html;
    found by Test/Fuzz/fuzz_bridge.c). The use after free needs AddressSanitizer to
    be seen (sanitize.sh); the check runs on every version."""
    run(state, """
        for _, live in ipairs({0, 100, 2000}) do
            local keep = {}
            for i = 1, live do keep[i] = {i} end
            for round = 1, 400 do
                local t = setmetatable({}, {__mode = "kv"})
                collectgarbage("step", round % 37)
                setmetatable(t, {})
                collectgarbage("step", (round * 7) % 53)
                t.x = 1
                assert(getmetatable(t) ~= nil and getmetatable(t).__mode == nil)
            end
        end
        collectgarbage()
    """)


def check_traceback_levels(state):
    """debug.traceback with a level near INT_MIN or INT_MAX: 'last - level' and
    'level++' in luaL_traceback overflowed an int (undefined behaviour, which
    UBSan reports in sanitize.sh; found by Test/Fuzz/fuzz_bridge.c, item 24 of
    docs/research/crash-inventory.md). Lua 5.3.6, 5.4.9 and 5.5.1 clamp the level
    (build/LUA_PATCHES.md); a level outside the stack still shows no frame.
    LuaJIT's lj_debug_frame counted such a level past INT_MIN or INT_MAX for
    every user of a level (getinfo, getlocal, error, getfenv); it clamps too
    (owner decision Q57), and sanitize.sh checks its C files for signed overflow."""
    run(state, """
        local function deep(n, f) if n == 0 then return f() end return (deep(n - 1, f)) end
        for _, level in ipairs({-2147483648, -2147483647, -1000001, -1, 2147483647, 2147483646, 1000001}) do
            local t = debug.traceback("m", level)
            assert(t == "m\\nstack traceback:", level .. ": " .. t)
            t = deep(30, function() return debug.traceback("m", level) end)
            assert(t == "m\\nstack traceback:", level .. " (deep): " .. t)
            local co = coroutine.create(function() coroutine.yield() end)
            coroutine.resume(co)
            t = debug.traceback(co, "m", level)
            assert(t == "m\\nstack traceback:", level .. " (thread): " .. t)
            -- The other users of a level (lua_getstack, LuaJIT's lj_debug_frame).
            assert(debug.getinfo(level) == nil and deep(30, function() return debug.getinfo(level) end) == nil, level)
            assert(not pcall(debug.getlocal, level, 1), level)
            local ok, e = pcall(error, "x", level)
            assert(not ok and e == "x", level .. ": " .. tostring(e))
            if jit and getfenv then assert(not pcall(getfenv, level), level) end
        end
        -- Levels inside the stack are unchanged, the skipped middle of a deep one too.
        local t = deep(30, function() return debug.traceback("m", 1) end)
        assert(t:find("^m\\nstack traceback:\\n") and select(2, t:gsub("\\n", "")) > 10, t)
        assert(t:find("...", 1, true), t)
        t = debug.traceback("m", 0)
        assert(t:find("^m\\nstack traceback:\\n"), t)
    """)


def check_shift_overflow(state):
    """x >> math.mininteger: Lua 5.3.6 shifted right by negating the count
    (luaV_shiftl(x, -y) in OP_SHR and in luaO_arith, which folds constants), and
    negating math.mininteger is signed overflow, undefined behaviour that UBSan
    reports in sanitize.sh (found by Test/Fuzz/fuzz_bridge.c, legacy 5.3.6). The
    vendored 5.3.6 negates in unsigned arithmetic, as Lua 5.4 does
    (build/LUA_PATCHES.md); the result, 0, is the same. LuaJIT has no integer
    shift operators."""
    run(state, """
        if jit or not math.mininteger then return end
        local f = assert(load([[
            local x, min = ...
            return x >> min, -1 >> min, min >> min, x >> (min + 1), x << min,
                   1 >> -0x7fffffffffffffff - 1, x >> -63, x >> 63
        ]]))
        local r = {f(5, math.mininteger)}
        local want = {0, 0, 0, 0, 0, 0, 5 << 63, 0}
        for i = 1, #want do assert(r[i] == want[i], i .. ": " .. tostring(r[i])) end
    """)


def check_luajit_upstream_fixes(state):
    """Three LuaJIT defects that any script reached in the tree vendored before
    2026-12-23 (upstream 2a8e017e), fixed in b82d612f (build/LUA_PATCHES.md, "LuaJIT
    test suite"). A nested ternary operator had no level limit, so a long chain
    overflowed the C stack in the parser (LuaJIT#1542; 1000 levels here, which the old
    tree compiled, so that it fails this check instead of crashing). %f printed large
    numbers for values far below its precision. Once the JIT compiler gave up on a
    table.foreach loop, it broke the builtin's bytecode: "attempt to call a nil value"
    for the rest of the state (LuaJIT#1545). Also the first line of a chunk: only
    "#!" is skipped now, "# <line>" sets the line number and any other "#" is an
    error (docs/MIGRATING.md)."""
    run(state, """
        if not jit then return end
        local f, e = loadstring("return " .. ("a?"):rep(1000) .. "1" .. (":1"):rep(1000))
        assert(not f and e:find("too many syntax levels", 1, true), tostring(e))
        assert(loadstring("return true ? 1 : 2")() == 1)
        for _, x in ipairs({1e-160, 1e-200, 1e-300, 5e-324}) do
            assert(("%.10f"):format(x) == "0.0000000000", ("%.10f"):format(x))
        end
        local t = {}
        for i = 1, 20 do t["k" .. i] = i end
        for i = 1, 20000 do table.foreach(t, function() local g = function() end end) end
        local n = 0
        table.foreach(t, function(_, v) n = n + v end)
        assert(n == 210, n)
        assert(loadstring("#!/usr/bin/lua\\nreturn 1")() == 1)
        assert(not loadstring("# comment\\nreturn 1"))
        assert(loadstring("# 100\\nreturn debug.getinfo(1, 'l').currentline")() == 100)
    """)


def check_nested_c_calls(state):
    """Endless recursion through functions that C calls: replacement functions of
    string.gsub, table.sort comparators, metamethods, load's reader, coroutines. Lua 5.x
    counts nested C calls and stops at 200. LuaJIT counts nothing, and the C stack
    overflowed (SIGSEGV) in gsub and in coroutines, and on a stack of 1 MB (the main
    thread on Windows and iOS) in most of the others: cstack_check (build/xlua_core.c)
    now raises an error before that. The error also has to pass LuaEnv's message handler,
    and a recursion that ends must still work."""
    code = """
        local kinds, depth = {}, 0
        local function meta(event, f) return setmetatable({}, {[event] = f}) end
        function kinds.gsub(f) return (("x"):gsub(".", f)) end
        function kinds.gsub_index(f) return (("x"):gsub(".", meta("__index", f))) end
        function kinds.sort(f) table.sort({3, 2, 1}, function() f() return false end) end
        function kinds.sort_lt(f)
            local lt = {__lt = function() f() return false end}
            table.sort({setmetatable({}, lt), setmetatable({}, lt)})
        end
        function kinds.tostring(f) return (tostring(meta("__tostring", function() f() return "x" end))) end
        function kinds.load(f)
            local ok, message = load(function() f() end)
            if not ok then error(message, 0) end
        end
        function kinds.wrap(f) coroutine.wrap(f)() end
        function kinds.resume(f)
            local ok, message = coroutine.resume(coroutine.create(f))
            if not ok then error(message, 0) end
        end
        function kinds.wrap_gsub(f) coroutine.wrap(function() return (("x"):gsub(".", f)) end)() end
        for name, call in pairs(kinds) do
            local limit
            local function recurse()
                depth = depth + 1
                if not limit or depth < limit then call(recurse) end
            end
            limit, depth = 40, 0
            recurse()
            assert(depth >= 40, name)
            for _ = 1, 2 do
                limit, depth = nil, 0
                local handler
                local ok, message = xpcall(recurse, function(m)
                    handler = ("x"):gsub(".", function() return "called" end)
                    return m
                end)
                assert(not ok and tostring(message):find("stack overflow", 1, true), name .. ": " .. tostring(message))
                assert(depth > 40, name .. ": " .. depth)
                assert(handler == "called", name)
            end
        end
    """
    lib.get_error_func_ref.argtypes = [P]

    def check():
        reference = lib.get_error_func_ref(state)
        lib.xlua_rawgeti(state, REGISTRY, reference)
        assert lib.luaL_loadstring(state, code.encode()) == 0
        status = lib.lua_pcall(state, 0, 0, -2)
        failures.extend([lib.lua_tolstring(state, -1, None).decode()] if status else [])
        lib.lua_settop(state, 0)

    failures = []
    check()
    if is_luajit(state):
        lib.lua_settop(state, 0)
        before = threading.stack_size(1 << 20)
        thread = threading.Thread(target=check)
        thread.start()
        thread.join()
        threading.stack_size(before)
    assert not failures, failures


def check_foreign_stack(state):
    """Lua on a stack that is not the thread's own, as a host with fibers runs it.
    cstack_check (build/xlua_core.c, LuaJIT) compared the address with the bounds of the
    thread's stack only: below them, every call from C to Lua raised "C stack overflow".
    A thread runs on the middle of one mapping and switches (swapcontext) to the part
    below and the part above, first outside every Lua call, then from a C function that
    Lua called."""
    if not sys.platform.startswith("linux") or platform.libc_ver()[0] != "glibc" or struct.calcsize("P") != 8:
        print("foreign_stack: needs Linux with glibc, 64-bit")
        return
    part = 4 << 20
    libc = C.CDLL(None, use_errno=True)
    libc.mmap.restype = P
    libc.mmap.argtypes = [P, C.c_size_t, C.c_int, C.c_int, C.c_int, C.c_long]
    base = libc.mmap(None, 3 * part, 3, 0x22, -1, 0)  # PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANONYMOUS
    assert base not in (None, P(-1).value)
    contexts = C.create_string_buffer(2 * 4096 + 16)  # two ucontext_t, aligned
    here = P(C.addressof(contexts) + 15 & ~15)
    there = P(here.value + 4096)
    makecontext = libc.makecontext
    makecontext.restype = None
    entry = C.cast(lib.lua_pcall, P)
    seen, failures = [], []

    def pcall_on(stack):
        """lua_pcall(state, 0, 1, 0) on another stack; its result, or the error."""
        assert libc.getcontext(there) == 0
        # ucontext_t: flags, link, then stack_t (pointer, flags, size).
        C.cast(there, C.POINTER(C.c_void_p))[1] = here.value
        C.cast(there, C.POINTER(C.c_void_p))[2] = stack
        C.cast(there, C.POINTER(C.c_size_t))[4] = part
        makecontext(there, entry, 4, P(state), 0, 1, 0)
        assert libc.swapcontext(here, there) == 0
        result = lib.lua_tolstring(state, -1, None).decode()
        lib.lua_settop(state, -2)
        return result

    code = b"""
        local wrap = coroutine.wrap(function() return (("x"):gsub(".", function() return "fine" end)) end)
        return wrap()
    """

    @CSFunction
    def switch(_):
        for stack in (base, base + 2 * part):
            assert lib.luaL_loadstring(state, code) == 0
            seen.append(pcall_on(stack))
        return 0

    @C.CFUNCTYPE(P, P)
    def thread(_):
        try:
            switch(state)
            lib.lua_pushcclosure(state, switch, 0)
            lib.lua_setglobal(state, b"switch")
            run(state, "string.gsub('x', '.', function() switch() end)")
        except BaseException as e:
            failures.append(repr(e))
        return None

    lib.lua_pushcclosure.argtypes = [P, CSFunction, C.c_int]
    attributes, handle = C.create_string_buffer(64), C.c_ulong()
    libc.pthread_attr_setstack.argtypes = [P, P, C.c_size_t]
    libc.pthread_create.argtypes = [P, P, P, P]
    libc.pthread_join.argtypes = [C.c_ulong, P]
    assert libc.pthread_attr_init(attributes) == 0
    assert libc.pthread_attr_setstack(attributes, base + part, part) == 0
    assert libc.pthread_create(C.byref(handle), attributes, thread, None) == 0
    assert libc.pthread_join(handle, None) == 0
    run(state, "switch = nil")
    assert not failures and seen == ["fine"] * 4, (failures, seen)


def check_call_chain(state):
    """A cycle of __call metamethods (a table that is its own __call). Lua 5.4.9 moved
    the arguments up one slot per step in C, with no hook between steps, until the
    stack overflowed: minutes, which no instruction or time limit stopped (found by
    Test/Fuzz/fuzz_bridge.c, minimal 5.4.9). The vendored 5.4.9 stops chains longer
    than 2000 (build/LUA_PATCHES.md), Lua 5.5 those longer than 15; Lua 5.3 and
    LuaJIT take only a function as __call. The long chain runs first, so that an
    unpatched 5.4.9 fails the check instead of hanging in the cycle."""
    run(state, """
        local limit = ({['Lua 5.4'] = 2000, ['Lua 5.5'] = 15})[_VERSION] or 0
        if jit then limit = 0 end
        local function chain(n)
            local f = function(...) return select('#', ...) end
            for i = 1, n do f = setmetatable({}, {__call = f}) end
            return f
        end
        local function too_long(ok, err)
            assert(not ok and tostring(err):find("'__call' chain too long", 1, true), tostring(err))
        end
        if limit > 0 then
            local f = chain(limit)
            assert(f() == limit)  -- each step passes its table as an extra argument
            assert(select(2, pcall(function() return f() end)) == limit)  -- a tail call
            f = chain(limit + 1)
            too_long(pcall(f))  -- a call from C (luaD_precall)
            too_long(pcall(function() local n = f(); return n end))  -- OP_CALL
            too_long(pcall(function() return f() end))  -- OP_TAILCALL (luaD_pretailcall)
            too_long(coroutine.wrap(function() return pcall(function() return f() end) end)())
        end
        local t = setmetatable({}, {})
        getmetatable(t).__call = t
        for _, call in ipairs({t, function() return t() end, function() local r = t(1, 2); return r end}) do
            local ok, err = pcall(call)
            assert(not ok, "a cycle of __call returned")
            if limit > 0 then too_long(ok, err) end
        end
    """)


def check_gc_errors(state):
    """An error in a __gc finalizer during a collection outside a protected call:
    LuaEnv.FullGc and Dispose call lua_gc unprotected, and any allocation can run
    a step (docs/research/crash-inventory.md, item 8; owner decision of
    2026-10-28). Lua 5.3.6 raised it from the collection, which ended in the
    panic handler and abort(); xLua's 5.3.6 now writes it to stderr and keeps
    collecting, as 5.4 and 5.5 turn it into a warning (off unless a script turns
    warnings on) and LuaJIT prints it. All pending finalizers run."""
    lib.xlua_gc.argtypes = [P, C.c_int, C.c_int]
    lib.xlua_gc.restype = C.c_int
    run(state, """
        gc_errors_finalized = 0
        local function finalizable(gc)  -- LuaJIT, as Lua 5.1, finalizes userdata only
            if newproxy then
                local p = newproxy(true)
                getmetatable(p).__gc = gc
                return p
            end
            return setmetatable({}, {__gc = gc})
        end
        local function raising() gc_errors_finalized = gc_errors_finalized + 1 error("error in __gc (native_regression gc_errors)") end
        local function counting() gc_errors_finalized = gc_errors_finalized + 1 end
        for i = 1, 3 do
            finalizable(raising)
            finalizable(counting)
            finalizable(function() error({}) end)  -- an error object that is not a string
        end
    """)
    lib.xlua_gc(state, 2, 0)  # LUA_GCCOLLECT, unprotected
    lib.xlua_gc(state, 2, 0)
    run(state, """
        assert(gc_errors_finalized == 6, gc_errors_finalized)
        gc_errors_finalized = nil
        assert(collectgarbage() == 0)  -- a protected collection does not fail either
    """)


def check_numeric_for_nan(state):
    """for i = 1, 0/0, -1 ran down to math.mininteger on Lua 5.3, 5.4 and 5.5: forlimit
    took a NaN limit for one below every integer. 5.4 and 5.5 also ran a float loop
    whose limit or initial value is NaN once. Such a loop does not run (upstream
    e8533201, build/LUA_PATCHES.md). A step of NaN counts as ascending there; Lua 5.3
    keeps its own answer for it, no iteration."""
    if is_luajit(state):
        return
    run(state, """
        local nan = 0/0
        local function count(from, to, step)
            local n = 0
            for i = from, to, step do n = n + 1 if n == 10 then break end end
            return n
        end
        for _, loop in ipairs({{1, nan, 1}, {1, nan, -1}, {1.0, nan, 1}, {1.0, nan, -1}, {nan, 1, 1}, {nan, 1, -1},
                               {nan, nan, 1}, {nan, nan, -1}, {2, 1, nan}}) do
            assert(count(loop[1], loop[2], loop[3]) == 0, table.concat({loop[1], loop[2], loop[3]}, ", "))
        end
        -- Limits outside the integers still clip the loop.
        local huge = math.huge
        assert(count(1, huge, 1) == 10 and count(1, -huge, -1) == 10)
        assert(count(1, -huge, 1) == 0 and count(1, huge, -1) == 0)
        assert(count(1, 3.5, 1) == 3 and count(1.5, 3.5, 1) == 3 and count(3, 1.5, -1) == 2)
    """)


def check_minus_zero_constant(state):
    """-0.0 - 0 is -0.0, but Lua 5.4 and 5.5 compiled x - 0 with a constant 0 as x + 0,
    which is 0.0 (upstream b35736b9, build/LUA_PATCHES.md)."""
    if is_luajit(state):
        return
    run(state, """
        local mz, zero = -0.0, 0
        assert(1/mz == -math.huge)
        assert(1/(mz - zero) == -math.huge)
        assert(1/(mz - 0) == -math.huge, "x - 0 lost the sign of x = -0.0")
        assert(1/(mz + 0) == math.huge and 5 - 0 == 5 and 5.5 - 0 == 5.5 and (mz - 1) == -1)
        -- The metamethod still gets the constant.
        local t = setmetatable({}, {__sub = function(_, v) return v end})
        assert(t - 0 == 0 and t - 1 == 1 and t - -127 == -127)
    """)


def check_getlocal_overflow(state):
    """debug.getlocal(f, math.mininteger as an int): luaF_getlocalname counted the number
    down past INT_MIN, and Lua 5.3's findlocal negated it for a level: signed overflow,
    which UBSan reports in sanitize.sh (upstream 80f3ecc4, build/LUA_PATCHES.md)."""
    if is_luajit(state):
        return
    run(state, """
        local function f(a, b, ...)
            for _, n in ipairs({-2147483648, -2147483647, -100, 2147483647}) do
                assert(debug.getlocal(1, n) == nil, n)
                assert(debug.setlocal(1, n, 0) == nil, n)
            end
            return debug.getlocal(1, 1)
        end
        for _, n in ipairs({-2147483648, -2147483647, -1, 0, 3, 2147483647}) do
            assert(debug.getlocal(f, n) == nil, n)
        end
        assert(debug.getlocal(f, 1) == "a" and debug.getlocal(f, 2) == "b")
        local name, value = f(5, 6, 7)
        assert(name == "a" and value == 5)
    """)


def check_close_without_metamethod(state):
    """A to-be-closed variable whose __close is gone when it is closed: Lua 5.4.9 and
    5.5.1 pushed the table's internal "absent" nil as the function to call, a value
    that is nil but not equal to nil, and debug.getlocal in a message handler could
    fetch it (upstream 8ce98dd5, build/LUA_PATCHES.md). The error stays."""
    if is_luajit(state):
        return
    run(state, """
        if _VERSION == "Lua 5.3" then return end
        local f = assert(load([[
            local mt = {__close = 0}
            local x <close> = setmetatable({}, mt)
            setmetatable(x, {})
        ]]))
        local seen = 0
        local ok, err = xpcall(f, function(msg)
            for level = 1, 4 do
                for n = 1, 20 do
                    local ok, name, value = pcall(debug.getlocal, level, n)
                    if ok and name and type(value) == "nil" then
                        seen = seen + 1
                        assert(rawequal(value, nil), "a nil that is not equal to nil")
                    end
                end
            end
            return msg
        end)
        assert(not ok and err:find("attempt to call a nil value", 1, true), err)
        assert(seen > 0)
    """)


def check_call_extraargs(state):
    """debug.getinfo(1, "t").extraargs, the arguments __call metamethods added, was that
    of the caller after a tail call in Lua 5.5.1 (upstream edb82e92,
    build/LUA_PATCHES.md)."""
    if is_luajit(state):
        return
    run(state, """
        if _VERSION ~= "Lua 5.5" then return end
        local function f1() return debug.getinfo(1, "t").extraargs end
        local f2 = setmetatable({}, {__call = function() return f1() end})
        assert(f2() == 0, "a plain tail call kept its caller's extraargs")
        local f4 = setmetatable({}, {__call = setmetatable({}, {__call = f1})})
        local function f5() return f4() end
        assert(f5() == 2, "a tail call lost its own extraargs")
        assert(f4() == 2)
    """)


def check_vararg_overflow(state):
    """A stack overflow while a vararg function copies its fixed parameters runs the
    message handler with that function on the stack. Lua 5.4.9 and 5.5.1 had already
    set its number of varargs, so debug.getlocal and debug.setlocal reached slots
    below its frame (upstream 0accc329, build/LUA_PATCHES.md)."""
    if is_luajit(state):
        return
    run(state, """
        if _VERSION == "Lua 5.3" then return end
        local low, high = 1, 1 << 22  -- how many values the stack has room for
        while high - low > 1 do
            local mid = (low + high) // 2
            if pcall(table.unpack, {}, 1, mid) then low = mid else high = mid end
        end
        local params = ("p,"):rep(100):gsub("p", setmetatable({}, {__index = function() return "_" end}))
        local foo = assert(load("local function foo(" .. params .. " ...) end return foo"))()
        local entered = 0
        for spare = 1, 400, 3 do
            local ok, name = xpcall(function() foo(table.unpack({}, 1, low - spare)) end, function(msg)
                if debug.getinfo(2, "f").func ~= foo then return "elsewhere" end
                entered = entered + 1
                return (debug.getlocal(2, -10000)) or "none"
            end)
            assert(ok or name == "none" or name == "elsewhere" or name:find("stack overflow"), name)
        end
        assert(entered > 0, "no overflow inside foo")
    """)


class HookedState:
    """A state of its own whose allocator overwrites freed blocks with 0xDD, so that a
    use after free shows without AddressSanitizer, and can refuse allocations. In Lua,
    arm(n, count) refuses count new or growing blocks (default 1), starting with the
    n-th from now on; Lua answers a refusal with an emergency collection and asks once
    more. disarm() stops that and returns how many were refused."""

    def __enter__(self):
        Alloc = C.CFUNCTYPE(P, P, P, C.c_size_t, C.c_size_t)
        lib.lua_getallocf.argtypes = [P, C.POINTER(P)]
        lib.lua_getallocf.restype = P
        lib.lua_setallocf.argtypes = [P, P, P]
        lib.lua_setallocf.restype = None
        lib.lua_pushcclosure.argtypes = [P, P, C.c_int]
        lib.lua_pushcclosure.restype = None
        self.L = L = lib.luaL_newstate()
        assert L
        own_ud = P()
        own = Alloc(lib.lua_getallocf(L, C.byref(own_ud)))
        self.countdown, self.left, self.refused = 0, 0, 0

        def alloc(ud, ptr, osize, nsize):
            if ptr and nsize == 0:
                C.memset(ptr, 0xDD, osize)
            elif self.left and (not ptr or nsize > osize):
                self.countdown -= 1
                if self.countdown <= 0:
                    self.left -= 1
                    self.refused += 1
                    return None
            return own(own_ud, ptr, osize, nsize)

        def arm(state):
            self.countdown, self.refused = lib.xlua_tointeger(state, 1), 0
            self.left = lib.xlua_tointeger(state, 2) or 1
            return 0

        def disarm(state):
            self.left = 0
            lib.xlua_pushinteger(state, self.refused)
            return 1

        self.keep = Alloc(alloc), CSFunction(arm), CSFunction(disarm)
        lib.luaopen_xlua(L)
        for name, f in ((b"arm", self.keep[1]), (b"disarm", self.keep[2])):
            lib.lua_pushcclosure(L, C.cast(f, P), 0)
            lib.lua_setglobal(L, name)
        lib.lua_settop(L, 0)
        # collect_next(): a whole collection, finalizers included, runs at the next
        # check of the collector (luaC_checkGC); nothing on the way there may make a
        # new object. A table's first element allocates without such a check, for
        # Lua 5.3 and 5.4, which need a positive debt.
        run(L, """
            local debt = {}
            function collect_ready()
                collectgarbage() collectgarbage()
                collectgarbage("stop")
                debt = {}
                if _VERSION == "Lua 5.5" then
                    collectgarbage("incremental")
                    collectgarbage("param", "stepmul", 0)
                elseif _VERSION == "Lua 5.4" then
                    collectgarbage("incremental", 100, 100, 63)
                else
                    collectgarbage("setstepmul", 2 ^ 30 // 1 | 0)
                end
            end
            function collect_next()
                collectgarbage("restart")
                debt[1] = true
            end
        """)
        lib.lua_setallocf(L, C.cast(self.keep[0], P), None)
        return L

    def __exit__(self, *exc):
        self.left = 0
        lib.lua_close(self.L)


def check_type_error_name(state):
    """The __name of a value in an error message ("attempt to compare ..."), erased by a
    finalizer that the message's own luaC_checkGC ran and freed before it was copied:
    use after free in Lua 5.3.6, 5.4.9 and 5.5.1 (upstream 7e5df65b,
    build/LUA_PATCHES.md)."""
    if is_luajit(state):
        return
    with HookedState() as L:
        run(L, """
            collect_ready()
            local mt = {}
            local v = setmetatable({}, mt)
            local erased
            local dying = {__gc = function() mt.__name = nil erased = true arm(1) end}
            local function less(a, b) return a < b end
            for round = 1, 3 do
                mt.__name = ("a"):rep(300)
                erased = false
                setmetatable({}, dying)
                collect_next()
                local ok, msg = pcall(less, v, 0)
                collect_ready()
                assert(not ok and erased, "the finalizer did not run in the call")
                assert(msg:find(("a"):rep(300), 1, true), "the message lost the type name")
            end
        """)


def check_read_closed_file(state):
    """A finalizer that closes a file while file:read makes its result strings: the next
    part of the read used the closed FILE, a use after free in Lua 5.3.6, 5.4.9 and
    5.5.1 (upstream 564aab76, build/LUA_PATCHES.md). It raises "attempt to use a
    closed file"; so do io.read and the iterators of lines."""
    if is_luajit(state):
        return
    push_results(state, "return io ~= nil and _VERSION", 1)
    if not lib.lua_toboolean(state, -1):
        return
    lib.lua_settop(state, 0)
    with tempfile.TemporaryDirectory() as folder:
        name = Path(folder, "data.txt")
        name.write_bytes((b"1" * 1999 + b"\n") * 200)
        with HookedState() as L:
            run(L, """
                local name = %r
                local f
                local dying = {__gc = function() f:close() end}
                local reads = {
                    chars = function() return f:read(1000, 1000, 1000) end,
                    line = function() return f:read("l", "l", "l") end,
                    all = function() return f:read(10, "a") end,
                    number = function() return f:read("l", "n") end,
                    eof = function() return f:read("l", 0) end,
                    input = function() io.input(f) collect_next() return io.read("l", "l") end,
                    lines = function() local next = f:lines("l", "l") collect_next() return next() end,
                }
                for what, read in pairs(reads) do
                    collect_ready()
                    f = assert(io.open(name, "rb"))
                    setmetatable({}, dying)
                    if what ~= "input" and what ~= "lines" then collect_next() end
                    local ok, err = pcall(read)
                    assert(io.type(f) == "closed file", what .. ": the finalizer did not run in the read")
                    assert(not ok and tostring(err):find("attempt to use a closed file", 1, true), what .. ": " .. tostring(err))
                end
                collect_ready()
                collectgarbage("restart")
                f = assert(io.open(name, "rb"))
                local n = 0
                for line in f:lines() do n = n + 1 end
                assert(n == 200)
                f:close()
                -- An iterator that closed its own file keeps its message.
                local next = io.lines(name)
                while next() do end
                local ok, err = pcall(next)
                assert(not ok and err:find("file is already closed", 1, true), err)
            """ % str(name).replace("\\", "/"))


def check_inspect_thread(state):
    """A finalizer that ends another coroutine while debug.getinfo or debug.traceback
    reads it: the names and the source they still had to copy were freed (upstream
    8bbc4863, build/LUA_PATCHES.md). The collector does not run finalizers while they
    look at another coroutine, and runs again afterwards, also after an error. The
    answer is the one for the coroutine before or after the finalizer."""
    if is_luajit(state):
        return
    with HookedState() as L:
        run(L, """
            local co, ended
            local dying = {__gc = function()
                ended = true
                if coroutine.close then
                    coroutine.close(co)
                    arm(1)  -- an emergency collection frees the function
                else
                    coroutine.resume(co)
                    collectgarbage()
                end
            end}
            local function new(line)
                local source = "=" .. ("s"):rep(300) .. line
                return coroutine.create(assert(load("local function " .. ("n"):rep(200)
                    .. "() coroutine.yield() end " .. ("n"):rep(200) .. "()", source)))
            end
            local function info(what) return debug.getinfo(co, 1, what) or {} end
            local calls = {
                source = function() return info("S").source end,
                name = function() return info("n").name end,
                func = function() return type(info("f").func) end,
                activelines = function() return type(info("L").activelines) end,
                traceback = function() return (debug.traceback(co, "m")) end,
            }
            for what, call in pairs(calls) do
                co = new(1)
                assert(coroutine.resume(co))
                local want = call()
                assert(coroutine.resume(co))
                local dead = call()
                co = nil
                collect_ready()
                co = new(1)
                assert(coroutine.resume(co))
                ended = false
                setmetatable({}, dying)
                collect_next()
                local ok, got = pcall(call)
                disarm()
                assert(ok, what .. ": " .. tostring(got))
                assert(got == want or got == dead, what .. " read a coroutine that a finalizer had ended")
                assert(collectgarbage("isrunning"), what)
                collectgarbage()
                assert(ended, what)
            end
            collect_ready()
            collectgarbage("restart")
            co = new(1)
            coroutine.resume(co)
            for _, f in ipairs({
                function() return debug.getinfo(co, 1, "?") end,
                function() return debug.getinfo(co, {}) end,
                function() return debug.getlocal(co, 1000, 1) end,
                function() return debug.setlocal(co, 1000, 1, 0) end,
                function() return debug.traceback(co, "m", {}) end,
            }) do
                assert(not pcall(f))
                assert(collectgarbage("isrunning"))
            end
            -- A collector that a script stopped stays stopped.
            collectgarbage("stop")
            assert(debug.getinfo(co, 1, "S") and debug.traceback(co))
            debug.sethook(co, print, "c")
            assert(debug.gethook(co) == print and debug.gethook() == nil)
            assert(not collectgarbage("isrunning"))
            collectgarbage("restart")
            local me = coroutine.running()
            assert(debug.getinfo(me, 1, "l").currentline == debug.getinfo(1, "l").currentline)
        """)


def check_weak_resize(state):
    """An emergency collection between the two allocations of a table resize: Lua 5.5.1
    had already copied the values of the vanishing array slice to the new hash part,
    where the collection did not see them, so a weak table kept a freed value
    (upstream 65c3845d, build/LUA_PATCHES.md). Lua 5.4.9 and 5.3.6 shrink the array in
    place, which no allocator of xLua refuses."""
    if is_luajit(state):
        return
    with HookedState() as L:
        run(L, """
            collect_ready()
            for refuse = 1, 3 do
                local t = setmetatable(table.create and table.create(128) or {table.unpack({}, 1, 128)}, {__mode = "v"})
                t[1], t[2] = true, true
                t[128] = {}
                arm(refuse)
                t[129] = true  -- rehash: a smaller array part and a hash part
                disarm()
                assert(t[1] == true and t[2] == true and t[129] == true)
                local v = rawget(t, 128)
                assert(v == nil or type(v) == "table" and next(v) == nil, "a freed value in a weak table")
                v = nil
                collectgarbage()
                assert(rawget(t, 128) == nil)
                -- Refused for good: an error, and the table is unchanged.
                t = {1, 2, 3, 4, 5, 6, 7, 8}
                for i = 3, 8 do t[i] = nil end
                arm(refuse, 1000)
                local ok, err = pcall(rawset, t, "k", 1)
                if disarm() > 0 then assert(not ok and err == "not enough memory", tostring(err)) end
                assert(t[1] == 1 and t[2] == 2 and #t == 2 and (t.k == 1) == ok)
            end
        """)


def check_hook_table_oom(state):
    """Out of memory while debug.sethook makes its table of hooks: a table without its
    weak mode stayed in the registry and kept every coroutine with a hook alive (Lua
    5.3.6, 5.4.9 and 5.5.1; upstream 3fb64007, build/LUA_PATCHES.md)."""
    if is_luajit(state):
        return
    for refuse in range(1, 12):
        with HookedState() as L:
            run(L, """
                local co = coroutine.create(print)
                arm(%d, 1000)
                local ok, err = pcall(debug.sethook, co, print, "c")
                refused = disarm()
                assert(ok == (refused == 0) and (ok or err == "not enough memory"), tostring(err))
                co = coroutine.create(print)
                debug.sethook(co, print, "c")
                assert(debug.gethook(co) == print)
                local weak = setmetatable({co}, {__mode = "v"})
                co = nil
                collectgarbage() collectgarbage()
                assert(weak[1] == nil, "the hook table keeps its coroutines")
            """ % refuse)
            done = global_flag(L, "refused == 0")
        if done:
            break
    assert done and refuse > 1, refuse


def check_error_message_oom(state):
    """Out of memory while luaL_error makes its message: lua_pushvfstring of Lua 5.5.1
    pushed nothing and returned NULL, so luaL_error concatenated and raised whatever
    was below it on the stack (upstream cd5e9cb4, build/LUA_PATCHES.md)."""
    if is_luajit(state):
        return
    with HookedState() as L:
        run(L, """
            local name = ("a"):rep(300)
            for _, case in ipairs({
                {function() return collectgarbage(name) end, "invalid option '" .. name},
                {function() return require(name) end, "module '" .. name .. "' not found"},
                {function() return setmetatable({}, {__index = function(_, k) error(k) end})[name] end, name},
            }) do
                for refuse = 1, 200 do
                    arm(refuse, 2)
                    local ok, err = pcall(case[1])
                    local refused = disarm()
                    assert(not ok)
                    if refused == 0 then
                        assert(err:find(case[2], 1, true), err)
                        break
                    end
                    assert(type(err) == "string" and (err:find("not enough memory", 1, true) or err:find(case[2], 1, true)),
                           refuse .. ": " .. tostring(err))
                    assert(refuse < 200)
                end
            end
        """)


def check_close_running_coroutine(state):
    """coroutine.close on the running coroutine (Lua 5.5) from a place that must return: a
    finalizer (the collector stayed stopped), a load reader, a __close handler, or below
    a C function that called lua_pcall, as every C# to Lua call is: the close jumped over
    that function's frames. It raises where the coroutine cannot yield (upstream 4f620271
    and 15b2a781, build/LUA_PATCHES.md)."""
    if is_luajit(state) or lua_version(state) != "Lua 5.5":
        return
    run(state, """
        local refused = "cannot close self when non-yieldable"
        -- Where the coroutine can yield it still ends there.
        local closed
        local co = coroutine.create(function(fail)
            local x <close> = setmetatable({}, {__close = function() closed = true if fail then error("boom", 0) end end})
            pcall(coroutine.close)
            closed = "returned"
        end)
        assert(select("#", coroutine.resume(co)) == 1 and closed == true and coroutine.status(co) == "dead")
        co = coroutine.create(function()
            local x <close> = setmetatable({}, {__close = function() error("boom", 0) end})
            coroutine.close()
        end)
        local ok, err = coroutine.resume(co)
        assert(ok == false and err == "boom" and coroutine.status(co) == "dead")
        -- A finalizer.
        local reached, finalized
        co = coroutine.wrap(function()
            setmetatable({}, {__gc = function() ok, err = pcall(coroutine.close) end})
            collectgarbage()
            reached = true
        end)
        co()
        assert(collectgarbage("isrunning"), "a finalizer that closed its coroutine stopped the collector")
        assert(reached and not ok and err == refused, tostring(err))
        setmetatable({}, {__gc = function() finalized = true end})
        collectgarbage()
        assert(finalized)
        -- A load reader.
        reached = nil
        coroutine.wrap(function()
            local f, msg = load(function() coroutine.close() end)
            assert(f == nil and msg == refused, msg)
            reached = true
        end)()
        assert(reached)
        -- A __close handler, while the coroutine is closed and after an error in it.
        co = coroutine.create(function()
            local x <close> = setmetatable({}, {__close = function() coroutine.close() end})
            coroutine.yield()
        end)
        coroutine.resume(co)
        ok, err = coroutine.close(co)
        assert(not ok and err == refused, tostring(err))
        ok, err = pcall(coroutine.wrap(function()
            local x <close> = setmetatable({}, {__close = function() coroutine.close() end})
            error("y")
        end))
        assert(not ok and err == refused, tostring(err))
    """)
    returned = []

    @CSFunction
    def call(L):
        status = lib.lua_pcall(L, 0, 0, 0)  # as LuaFunction.Call, a delegate or DoString
        returned.append((status, lib.lua_tolstring(L, -1, None)))
        lib.lua_settop(L, 0)
        return 0

    lib.lua_pushcclosure.argtypes = [P, P, C.c_int]
    lib.lua_pushcclosure.restype = None
    lib.lua_pushcclosure(state, C.cast(call, P), 0)
    lib.lua_setglobal(state, b"csharp_call")
    run(state, "coroutine.wrap(function() csharp_call(coroutine.close) end)() csharp_call = nil")
    assert returned == [(LUA_ERRRUN, b"cannot close self when non-yieldable")], returned


def check_gc_while_closing(state):
    """A finalizer that runs a collection while lua_close runs the finalizers. Lua 5.3.6
    never returned when the state closed in the middle of a collection cycle with another
    finalizer pending (build/LUA_PATCHES.md). An alarm ends the process if it hangs."""
    import signal
    newstate = lib.luaL_newstate
    for collect in [b"collectgarbage()", b"collectgarbage('step')", b"collectgarbage('step', 100)"]:
        for steps in range(8):
            L = newstate()
            lib.luaopen_xlua(L)
            run(L, """
                closed = 0
                local big = {}
                for i = 1, 5000 do big[i] = {} end
                collectgarbage()
                local function gc() %s end
                keep = big
                for i = 1, 3 do
                    if newproxy then
                        big[i] = newproxy(true)
                        getmetatable(big[i]).__gc = gc
                    else
                        big[i] = setmetatable({}, {__gc = gc})
                    end
                end
                for i = 1, %d do collectgarbage('step') end
            """ % (collect.decode(), steps))
            if hasattr(signal, "alarm"):
                signal.alarm(60)
            lib.lua_close(L)
            if hasattr(signal, "alarm"):
                signal.alarm(0)


def check_generational_shrink(state):
    """The generational collector of Lua 5.5.1 shifted a negative byte count when the
    memory in use had fallen since the last major collection, undefined behaviour that
    UBSan reports in sanitize.sh (upstream 0b29f408, build/LUA_PATCHES.md)."""
    if is_luajit(state) or lua_version(state) != "Lua 5.5":
        return
    with HookedState() as L:
        run(L, """
            local size = 1e5
            collectgarbage("generational")
            collectgarbage("param", "stepmul", 0)
            collectgarbage("param", "majorminor", 2000)  -- large enough to be applied with a left shift
            collectgarbage() collectgarbage()
            local before = collectgarbage("count")
            local t = {}
            for i = 1, size do t[i] = true end
            for i = 1, 3 do collectgarbage("step") end  -- now a major collection
            for i = 1, size do t[i] = nil end
            t[2 * size] = true  -- shrinks the table
            assert(collectgarbage("count") < before * 5 / 4)
            for i = 1, 3 do collectgarbage("step") end
            assert(t[2 * size] == true)
        """)


def check_undump_string_size(state):
    """A binary chunk whose string size is near the maximum of size_t: Lua 5.3.6 added
    its header size to it, which wrapped, and read the rest of the chunk into a block of
    a few bytes; Lua 5.5.1 did where size_t has 32 bits (upstream 745b96db,
    build/LUA_PATCHES.md). Lua 5.4.9 refuses such a size."""
    if is_luajit(state):
        return
    run(state, """
        local text = ("x"):rep(3000)
        local chunk = string.dump(assert(load("return '" .. text .. "'")), true)
        assert(load(chunk, "ok", "b")() == text)
        local first, last = chunk:find(text, 1, true)
        local sizes = _VERSION == "Lua 5.3" and {8, 4} or {0}
        for _, width in ipairs(sizes) do
            local head, size
            if width > 0 then  -- 0xFF and a size_t (4 bytes with LUAC_COMPATIBLE_FORMAT)
                head = first - 1 - width
                size = ("\\255"):rep(width)
                if chunk:byte(head) ~= 255 then head = nil end
            else  -- 3001 as a varint of two bytes
                head = first - 3
                size = _VERSION == "Lua 5.4" and ("\\127"):rep(9) .. "\\255" or ("\\255"):rep(8) .. "\\127"
            end
            if head then
                local bad = chunk:sub(1, head) .. size .. chunk:sub(first)
                assert(load(chunk:sub(1, head) .. chunk:sub(head + 1, first - 1) .. chunk:sub(first), "same", "b"))
                local f, err = load(bad, "bad", "b")
                assert(f == nil and type(err) == "string", tostring(err))
                if _VERSION ~= "Lua 5.3" then assert(err:find("integer overflow", 1, true), err) end
            end
        end
    """)


def check_hex_float_exponent(state):
    """Hexadecimal floats with a huge exponent: Lua's own conversion, which the PUC
    versions use on Windows (LUA_USE_C89), overflowed an int, so 0x1p4294967296 was 1.0
    there (upstream 84f4a376, 750892d8 and c7a98059, build/LUA_PATCHES.md)."""
    if is_luajit(state):
        return
    run(state, """
        local huge = math.huge
        for text, want in pairs({
            ["0x1p4294967296"] = huge, ["-0x1p4294967296"] = -huge, ["0x1p-4294967296"] = 0,
            ["0x1p99999999999999999999999999999999999999"] = huge, ["0x1p-99999999999999999999999999999999999999"] = 0,
            ["0x10000000000000000000000000000000000p2147483629"] = huge, ["0x1p2147483647"] = huge,
            ["0x0.00000000000000000000000000000000001p-2147483629"] = 0, ["0x1p-2147483648"] = 0,
            ["0x1p1023"] = 2.0 ^ 1023, ["0x1p-1074"] = 2.0 ^ -1074, ["0x.8p1"] = 1.0, ["0x10p-4"] = 1.0, ["0xA.8p+1"] = 21.0,
        }) do
            assert(tonumber(text) == want, text .. ": " .. tostring(tonumber(text)))
            assert(load("return " .. text)() == want, text)
        end
        assert(tonumber("0x1p") == nil and tonumber("0x1p+") == nil)
    """)


def check_csharp_functions(state):
    # The C closures that wrap C# callbacks: a reported error is raised after
    # the callback returns, and the xlua.sethook profiler sees the return.
    for name, args, res in [("xlua_push_csharp_function", [P, P, C.c_int], None),
                            ("xlua_push_csharp_wrapper", [P, C.c_int], None),
                            ("xlua_csharp_str_error", [P, C.c_char_p], C.c_int),
                            ("xlua_csharp_error", [P], C.c_int), ("xlua_upvalueindex", [C.c_int], C.c_int),
                            ("lua_pushvalue", [P, C.c_int], None)]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = res

    def twice(L):
        lib.xlua_pushinteger(L, 2 * lib.xlua_tointeger(L, 1))
        return 1

    def fail_str(L):
        return lib.xlua_csharp_str_error(L, b"str error from C#")

    def fail(L):
        lib.lua_pushstring(L, b"error object from C#")
        return lib.xlua_csharp_error(L)

    # The same errors with the 20 slots of a C function (LUA_MINSTACK) in use, as C# leaves
    # them that fails deep in nested tables. The error had no room; Lua's API checks abort.
    def fail_str_full(L):
        for i in range(20):
            lib.xlua_pushinteger(L, i)
        return lib.xlua_csharp_str_error(L, b"str error on a full stack")

    def fail_full(L):
        for i in range(19):
            lib.xlua_pushinteger(L, i)
        lib.lua_pushstring(L, b"error object on a full stack")
        return lib.xlua_csharp_error(L)

    def upvalue(L):
        # xlua_upvalueindex(1) is the first upvalue after the C function and the error flag.
        lib.lua_pushvalue(L, lib.xlua_upvalueindex(1))
        return 1

    def none(L):
        return 0

    callbacks = [CSFunction(f) for f in (twice, fail_str, fail, upvalue, none, fail_str_full, fail_full)]
    for name, fn in zip([b"twice", b"fail_str", b"fail", None, b"none", b"fail_str_full", b"fail_full"], callbacks):
        if name is None:
            continue
        lib.xlua_push_csharp_function(state, C.cast(fn, P), 0)
        lib.lua_setglobal(state, name)
    lib.lua_pushstring(state, b"first upvalue")
    lib.xlua_push_csharp_function(state, C.cast(callbacks[3], P), 1)
    lib.lua_setglobal(state, b"upvalue")
    # GEN_CODE_MINIMIZE wrappers need the managed caller, which a plain host has not set.
    lib.xlua_push_csharp_wrapper(state, 7)
    lib.lua_setglobal(state, b"wrapper")
    run(state, """
local function raises(text, f, ...)
    local ok, err = pcall(f, ...)
    assert(not ok and tostring(err):find(text, 1, true), tostring(err))
end
assert(twice(21) == 42)
raises("str error from C#", fail_str)
raises("error object from C#", fail)
raises("str error on a full stack", fail_str_full)
raises("error object on a full stack", fail_full)
assert(twice(2) == 4)  -- the error flag was reset
assert(upvalue() == "first upvalue")
raises("g_csharp_wrapper_caller not set", wrapper)
-- debug.setupvalue can set the error flag (upvalue 2) of a function that pushed no error
-- object. Called without arguments, the trampoline ran lua_error on an empty stack: Lua's
-- API checks aborted, and without them the function itself was raised (the bridge fuzzer,
-- 2026-12-18).
assert(select("#", none()) == 0)
assert(debug.setupvalue(none, 2, true) == "")
raises("the error flag is set without an error object", none)
assert(select("#", none()) == 0)  -- the error flag was reset
-- debug.setupvalue on a C# function is not supported (XLua_API_EN.md, "Libraries"). The values
-- below do not end the process: any flag counts as lua_toboolean says, and only a C function
-- without upvalues is called. Nothing more is promised: the last one raises, which skips the
-- end of the trampoline, and in a coroutine the main thread would keep its count of C calls.
debug.setupvalue(none, 2, nil)
assert(select("#", none()) == 0)
debug.setupvalue(none, 2, 0)
raises("the error flag is set without an error object", none)
for _, value in ipairs({false, 7, "text", {}, raises, none, wrapper, string.gmatch("a", "a")}) do
    debug.setupvalue(none, 1, value)
    raises("upvalue 1 is not a C function", none)
end
debug.setupvalue(none, 1, nil)
raises("upvalue 1 is not a C function", none)
debug.setupvalue(none, 1, rawlen or rawequal)
raises("bad argument #1", none)
""")
    # The GEN_CODE_MINIMIZE dispatcher, as LuaEnv sets it: wrapper id 7 triples its argument.
    WrapperCaller = C.CFUNCTYPE(C.c_int, P, C.c_int, C.c_int)

    def dispatch(L, wrapper_id, top):
        if top == 0:
            return 0  # no arguments, no results: the error flag check below
        assert wrapper_id == 7 and top == 1, (wrapper_id, top)
        lib.xlua_pushinteger(L, 3 * lib.xlua_tointeger(L, 1))
        return 1

    caller = WrapperCaller(dispatch)
    lib.xlua_set_csharp_wrapper_caller.argtypes = [P]
    lib.xlua_set_csharp_wrapper_caller(C.cast(caller, P))
    try:
        run(state, """
assert(wrapper(5) == 15)
-- The error flag of the GEN_CODE_MINIMIZE trampoline, set the same way.
assert(debug.setupvalue(wrapper, 2, true) == "")
local ok, err = pcall(wrapper)
assert(not ok and tostring(err):find("the error flag is set without an error object", 1, true), tostring(err))
assert(select("#", wrapper()) == 0)
debug.setupvalue(wrapper, 2, nil)
assert(wrapper(5) == 15)
local events = {}
xlua.sethook(function(event, name, where) events[#events + 1] = {event, name, where} end)
local chunk = load("return 1", "=main chunk")
assert(chunk() == 1)
assert(twice(3) == 6)
assert(wrapper(2) == 6)
xlua.sethook(nil)
local main_call = false
local seen = {}  -- "event name where" -> count, for the C# functions
for _, e in ipairs(events) do
    -- A main chunk has linedefined 0.
    if e[1] == "call" and e[2] == "main chunk:0" then main_call = true end
    if e[2] == "[?twice]" or e[2] == "[?wrapper]" then
        local key = e[1] .. " " .. e[2] .. " " .. tostring(e[3])
        seen[key] = (seen[key] or 0) + 1
    end
end
assert(main_call)
-- One call and one return for each C# call, through either trampoline, on every
-- runtime. PUC Lua reported the return twice (its own return hook and the
-- trampoline's report for LuaJIT), so perf.profiler counted C# calls twice.
local lines = {}
for key, n in pairs(seen) do lines[#lines + 1] = key .. " x" .. n end
table.sort(lines)
assert(table.concat(lines, ", ") ==
    "call [?twice] nil x1, call [?wrapper] nil x1, return [?twice] [C#] x1, return [?wrapper] [C#] x1",
    table.concat(lines, ", "))
-- A hook set by debug.sethook, not xlua.sethook: the trampolines skip the profiler report.
local count = 0
debug.sethook(function() count = count + 1 end, "cr")
assert(twice(4) == 8)
debug.sethook()
assert(count > 0)
-- debug.sethook replacing the profiler's hook keeps it: a C# return neither calls the
-- profiler function nor sets the profiler's hook again (LuaJIT's report did both).
local profiled = 0
xlua.sethook(function() profiled = profiled + 1 end)
local own = function() end
debug.sethook(own, "cr")
local before = profiled
assert(twice(5) == 10 and wrapper(1) == 3)
local now = debug.gethook()
debug.sethook()
xlua.sethook(nil)
assert(now == own, tostring(now))
assert(profiled == before, profiled - before)
-- A profiler function that raises keeps the profiler, at a C# function's call and its
-- return, through either trampoline. On LuaJIT the trampolines' report turned the hook
-- off while the profiler function ran and never set it again after an error, so the
-- profiler stopped for good (until 2026-10-28).
for _, when in ipairs({"call [?twice]", "return [?twice]", "call [?wrapper]", "return [?wrapper]"}) do
    local raised, after = false, {}
    xlua.sethook(function(event, name)
        if raised then
            after[#after + 1] = event .. " " .. name
        elseif event .. " " .. name == when then
            raised = true
            error("profiler failed at " .. when)
        end
    end)
    local ok, err = pcall(function()
        local r = when:find("twice", 1, true) and twice(1) or wrapper(1)
        return r
    end)
    assert(raised and not ok and tostring(err):find("profiler failed at " .. when, 1, true), tostring(err))
    assert(twice(4) == 8 and wrapper(2) == 6)
    xlua.sethook(nil)
    local seen = {}
    for _, e in ipairs(after) do
        if e:find("[?twice]", 1, true) or e:find("[?wrapper]", 1, true) then seen[#seen + 1] = e end
    end
    seen = table.concat(seen, ", ")
    assert(seen == "call [?twice], return [?twice], call [?wrapper], return [?wrapper]", when .. ": " .. seen)
end
twice, fail_str, fail, upvalue, wrapper, none = nil
collectgarbage()
""")
    finally:
        lib.xlua_set_csharp_wrapper_caller(None)
    del callbacks, caller


def check_csharp_resumes_coroutine(state):
    if is_luajit(state) or not hasattr(lib, "lua_resume"):
        return
    # C# that runs a coroutine without naming the thread that resumes it: the coroutine
    # counts its nested C calls from zero, below the main thread, which keeps its count.
    for name, args, res in [("lua_newthread", [P], P), ("lua_xmove", [P, P, C.c_int], None),
                            ("lua_pushvalue", [P, C.c_int], None), ("lua_resume", None, C.c_int),
                            ("xlua_push_csharp_function", [P, P, C.c_int], None)]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = res
    results = [] if lua_version(state) == "Lua 5.3" else [C.byref(C.c_int())]

    def resume_alone(L):
        co = lib.lua_newthread(L)
        lib.lua_pushvalue(L, 1)
        lib.lua_xmove(L, co, 1)
        assert lib.lua_resume(P(co), None, 0, *results) == 0
        lib.lua_xmove(co, L, 1)
        return 1

    def answer(L):
        lib.xlua_pushinteger(L, 42)
        return 1

    callbacks = [CSFunction(resume_alone), CSFunction(answer)]
    for name, fn in zip([b"resume_alone", b"answer"], callbacks):
        lib.xlua_push_csharp_function(state, C.cast(fn, P), 0)
        lib.lua_setglobal(state, name)
    run(state, """
local function nest(depth) if depth == 0 then return resume_alone(answer) end return select(2, pcall(nest, depth - 1)) end
for depth = 0, 50, 10 do assert(nest(depth) == 42) end
local depth = 0
local function recurse() depth = depth + 1 return (select(2, pcall(recurse))) end
recurse()
assert(depth > 150 and depth < 250, depth)  -- the main thread's own count still ends it
resume_alone, answer = nil
collectgarbage()
""")
    del callbacks


def check_csharp_wrapper_error(state):
    # A GEN_CODE_MINIMIZE wrapper (xlua_push_csharp_wrapper) whose generated
    # code reports an error, as the generated wrappers do with
    # LuaAPI.luaL_error: the dispatcher's trampoline raises it after the
    # dispatcher returned and resets the flag. Only the source generator's GCM
    # pass of the managed suite reached this branch before (2026-10-28), and a
    # coverage run without a .NET SDK left it untaken.
    for name, args, res in [("xlua_push_csharp_wrapper", [P, C.c_int], None),
                            ("xlua_set_csharp_wrapper_caller", [P], None),
                            ("xlua_csharp_str_error", [P, C.c_char_p], C.c_int),
                            ("xlua_csharp_error", [P], C.c_int)]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = res
    WrapperCaller = C.CFUNCTYPE(C.c_int, P, C.c_int, C.c_int)

    def dispatch(L, wrapper_id, top):
        if wrapper_id == 1:
            return lib.xlua_csharp_str_error(L, b"str error from a wrapper")
        if wrapper_id == 2:
            lib.lua_pushstring(L, b"error object from a wrapper")
            return lib.xlua_csharp_error(L)
        lib.xlua_pushinteger(L, top)
        return 1

    caller = WrapperCaller(dispatch)
    lib.xlua_set_csharp_wrapper_caller(C.cast(caller, P))
    try:
        for name, wrapper_id in [(b"wfail_str", 1), (b"wfail", 2), (b"wcount", 3)]:
            lib.xlua_push_csharp_wrapper(state, wrapper_id)
            lib.lua_setglobal(state, name)
        run(state, """
local ok, err = pcall(wfail_str)
assert(not ok and err == "str error from a wrapper", tostring(err))
assert(wcount(1, 2) == 2)  -- the error flag was reset
ok, err = pcall(wfail, "x")
assert(not ok and err == "error object from a wrapper", tostring(err))
assert(wcount() == 0)
wfail_str, wfail, wcount = nil
collectgarbage()
""")
    finally:
        lib.xlua_set_csharp_wrapper_caller(None)
    del caller


def check_open_selected_libs(state):
    # Lua 5.5's luaL_openselectedlibs(L, load, preload): libraries in 'load' are
    # opened, those only in 'preload' go to package.preload, the rest are left
    # out. xlua.c opens every library through it; a reduced XLUA_LIBS build has
    # its own copy (build/xlua_libs.c), which this checks like linit.c's.
    if not hasattr(lib, "luaL_openselectedlibs"):
        print("open_selected_libs: not Lua 5.5, or the function is not exported")
        return
    lib.luaL_openselectedlibs.argtypes = [P, C.c_int, C.c_int]
    lib.luaL_openselectedlibs.restype = None
    glibk, loadlibk, strlibk, mathlibk = 1, 1 << 1, 1 << 7, 1 << 5
    L = lib.luaL_newstate()
    assert L
    try:
        lib.luaL_openselectedlibs(L, glibk | loadlibk, 0)
        lib.luaL_openselectedlibs(L, 0, strlibk)
        lib.luaL_openselectedlibs(L, mathlibk, 0)
        run(L, """
assert(string == nil and package.loaded.string == nil and type(package.preload.string) == "function")
assert(type(math) == "table" and package.preload.math == nil and table == nil)
local s = require("string")
assert(s.rep("a", 2) == "aa")
""")
    finally:
        lib.lua_close(L)


def check_hook_tail_calls(state):
    # Event 4 is LUA_HOOKTAILCALL since Lua 5.2: the entry of a function reached
    # through `return f()`. xlua.sethook named it "tail return" (Lua 5.1's
    # LUA_HOOKTAILRET), and perf.profiler counted each tail call as two calls.
    run(state, """
local events = {}
local function tail_target(n) return n + 1 end
local function caller(n) return tail_target(n) end
if jit then jit.flush() jit.off() end  -- no hooks run in compiled code
xlua.sethook(function(event, name) events[#events + 1] = event .. " " .. name end)
tail_target(1)
caller(1)
xlua.sethook(nil)
if jit then jit.on() end
local seen = {}
local target = debug.getinfo(tail_target, "S")
local where = target.short_src .. ":" .. target.linedefined
for _, e in ipairs(events) do
    if e:sub(-#where - 1) == " " .. where then seen[#seen + 1] = e:sub(1, -#where - 2) end
end
-- PUC Lua reports the tail call as such, LuaJIT as a call; one return each.
local expected = jit and "call, return, call, return" or "call, return, tail call, return"
assert(table.concat(seen, ", ") == expected, table.concat(seen, ", "))
""")


def check_hook_end_in_coroutine(state):
    # Lua 5.x copies the hook to a coroutine that is made while the profiler runs, and
    # xlua.sethook(nil) clears it on the thread that calls it only: the coroutine's next
    # call then raised "attempt to call a nil value (hook '?')".
    run(state, """
local events = 0
xlua.sethook(function() events = events + 1 end)
local co = coroutine.create(function(f) coroutine.yield(f()) return f() end)
assert(select(2, coroutine.resume(co, function() return 1 end)) == 1)
xlua.sethook(nil)
local before = events
local ok, result = coroutine.resume(co)
assert(ok and result == 1, result)
assert(events == before and debug.gethook(co) == nil)
""")


def check_setfenv(state):
    # Lua 5.3+: xlua.c's lua_setfenv (LuaEnv.LoadString/DoString with an env,
    # LuaFunction.SetEnv) pops the table and makes it the function's _ENV.
    # It used to set upvalue 1, which in a closure may be another variable,
    # and in place, which changed the globals of every function sharing that
    # _ENV (the whole chunk that defined the closure).
    if is_luajit(state):
        return  # LuaJIT has Lua 5.1's own lua_setfenv
    lib.lua_setfenv.argtypes = [P, C.c_int]
    lib.lua_setfenv.restype = C.c_int

    def setfenv(push_function, env="{y = 'env'}"):
        lib.lua_settop(state, 0)
        push_function()
        push_results(state, "return " + env, 1)
        result = lib.lua_setfenv(state, -2)
        assert lib.lua_gettop(state) == 1, lib.lua_gettop(state)  # the table is popped
        lib.lua_setglobal(state, b"f")
        return result

    run(state, "y = 'global'")
    assert setfenv(lambda: lib.luaL_loadstring(state, b"return y")) == 1
    run(state, "assert(f() == 'env')")
    # Without debug information a main chunk's only upvalue is still _ENV.
    assert setfenv(lambda: push_results(state, "return load(string.dump(load('return y'), true))", 1)) == 1
    run(state, "assert(f() == 'env')")
    # _ENV is the first upvalue, shared with a sibling closure, which keeps its globals.
    assert setfenv(lambda: push_results(state, """
local function get() return y end
sibling = function() return y end
return get""", 1)) == 1
    run(state, "assert(f() == 'env') assert(sibling() == 'global', tostring(sibling()))")
    # _ENV is the second upvalue.
    assert setfenv(lambda: push_results(state, """
local x = "up"
local function get() return x, y end
sibling = function() return y end
return get""", 1)) == 1
    run(state, """
local a, b = f()
assert(a == "up" and b == "env", tostring(a) .. " " .. tostring(b))
assert(sibling() == "global", tostring(sibling()))
assert(y == "global")
""")
    # No _ENV: nothing to set, the upvalue is unchanged.
    assert setfenv(lambda: push_results(state, "local x = 'up' return function() return x end", 1)) == 0
    run(state, "assert(f() == 'up')")
    # C functions keep their upvalues (coroutine.wrap keeps its coroutine there).
    assert setfenv(lambda: push_results(state, "return coroutine.wrap(function() coroutine.yield(1) return 2 end)", 1)) == 0
    run(state, "assert(f() == 1 and f() == 2)")
    assert setfenv(lambda: push_results(state, "return print", 1)) == 0
    for value in ["{}", "1", "'s'"]:
        assert setfenv(lambda: push_results(state, "return " + value, 1)) == 0
    run(state, "f, sibling = nil, nil")
    lib.lua_settop(state, 0)
    # Out of memory while making the function's own _ENV: nothing is set and
    # the table is still popped.
    Alloc = C.CFUNCTYPE(P, P, P, C.c_size_t, C.c_size_t)
    lib.lua_getallocf.argtypes = [P, C.POINTER(P)]
    lib.lua_getallocf.restype = P
    lib.lua_setallocf.argtypes = [P, P, P]
    lib.lua_setallocf.restype = None
    original_ud = P()
    original_ptr = lib.lua_getallocf(state, C.byref(original_ud))
    original = Alloc(original_ptr)
    failing = [False]

    def alloc(ud, ptr, osize, nsize):
        if failing[0] and nsize > 0 and (ptr is None or nsize > osize):
            return None
        return original(original_ud, ptr, osize, nsize)

    hook = Alloc(alloc)
    lib.luaL_loadstring(state, b"return y")
    push_results(state, "return {y = 'env'}", 1)
    lib.lua_setallocf(state, C.cast(hook, P), None)
    failing[0] = True
    try:
        result = lib.lua_setfenv(state, -2)
    finally:
        failing[0] = False
        lib.lua_setallocf(state, original_ptr, original_ud)
    assert result == 0 and lib.lua_gettop(state) == 1, (result, lib.lua_gettop(state))
    assert lib.lua_pcall(state, 0, 1, 0) == 0
    assert lib.lua_tolstring(state, -1, None) == b"global"
    lib.lua_settop(state, 0)


def check_uint_conversion(state):
    # xlua_touint converts a C# uint argument (and a uint32 struct field). A
    # float went through a plain (uint32_t) cast, which is undefined for
    # negative and too large values: -1.5 gave 0 on ARM64 and 4294967295 on
    # x86-64. A float now converts like the integer it truncates to.
    lib.xlua_touint.argtypes = [P, C.c_int]
    lib.xlua_touint.restype = C.c_uint32
    cases = [("0", 0), ("7", 7), ("-1", 4294967295), ("4294967296", 0), ("4294967297", 1),
             ("2.75", 2), ("-0.5", 0), ("-1.5", 4294967295), ("-2.0", 4294967294), ("4294967295.0", 4294967295),
             ("4294967296.5", 0), ("1e10", 1410065408), ("-4294967297.0", 4294967295),
             ("2^53", 0), ("-2^63", 0), ("2^63", 0), ("1e300", 0), ("-1e300", 0), ("1/0", 0), ("-1/0", 0),
             ("0/0", 0), ("'12'", 12), ("'-1'", 4294967295), ("nil", 0), ("true", 0), ("{}", 0)]
    for text, expected in cases:
        push_results(state, "return " + text, 1)
        got = lib.xlua_touint(state, -1)
        assert got == expected, (text, got, expected)
        lib.lua_settop(state, 0)


def check_integer_conversion(state):
    # xlua_tointeger64 applies Lua 5.3's rule for a value going into an
    # integer slot (luaL_checkinteger) on every runtime, LuaJIT included: an
    # integer, a float with an integer value in the 64-bit range or a numeric
    # string that converts to one. valid is 0 for a number or numeric string
    # without one; other values give 0 and stay valid (the C# casters keep
    # reading them as 0). xlua_isinteger_number is the overload check: a
    # number (not a string) with an integer value.
    lib.xlua_tointeger64.argtypes = [P, C.c_int, C.POINTER(C.c_int)]
    lib.xlua_tointeger64.restype = C.c_int64
    lib.xlua_isinteger_number.argtypes = [P, C.c_int]
    lib.xlua_isinteger_number.restype = C.c_int
    jit = is_luajit(state)
    cases = [("0", 0, 1), ("7", 7, 1), ("-1", -1, 1), ("3.0", 3, 1), ("-3.0", -3, 1), ("-0.0", 0, 1),
             ("2^53", 2**53, 1), ("-2^63", -2**63, 1), ("1e10", 10**10, 1), ("4294967296", 2**32, 1),
             ("2.75", 0, 0), ("-2.75", 0, 0), ("0.5", 0, 0), ("-0.5", 0, 0), ("2^51 + 0.5", 0, 0),
             ("0/0", 0, 0), ("1/0", 0, 0), ("-1/0", 0, 0), ("2^63", 0, 0), ("-2^64", 0, 0), ("1e300", 0, 0),
             ("'12'", 12, 1), ("' 7 '", 7, 1), ("'3.0'", 3, 1), ("'0x10'", 16, 1), ("'-12'", -12, 1),
             ("'2.75'", 0, 0), ("'1e300'", 0, 0), ("'12abc'", 0, 1), ("''", 0, 1), ("nil", 0, 1),
             ("true", 0, 1), ("{}", 0, 1), ("print", 0, 1),
             # i64lib values: integers on Lua 5.3+, int64/uint64 userdata (their bits) on LuaJIT.
             ("uint64.parse('18446744073709551615')", -1, 1), ("uint64.parse('9223372036854775807')", 2**63 - 1, 1)]
    if not jit:
        cases += [("math.maxinteger", 2**63 - 1, 1), ("math.mininteger", -2**63, 1)]
    valid = C.c_int(-1)
    for text, expected, expected_valid in cases:
        push_results(state, "return " + text, 1)
        got = lib.xlua_tointeger64(state, -1, C.byref(valid))
        assert (got, valid.value) == (expected, expected_valid), (text, got, valid.value, expected, expected_valid)
        lib.lua_settop(state, 0)
    for text, expected in [("3", 1), ("3.0", 1), ("-2^63", 1), ("2.75", 0), ("0/0", 0), ("1/0", 0), ("2^63", 0),
                           ("'12'", 0), ("nil", 0), ("{}", 0), ("uint64.parse('5')", 0 if jit else 1)]:
        push_results(state, "return " + text, 1)
        got = lib.xlua_isinteger_number(state, -1)
        assert got == expected, (text, got, expected)
        lib.lua_settop(state, 0)
    # xlua_number_kind is the overload selection's view of a number: 0 not a
    # number, 1 a float without an integer value, 2/3 a float with one
    # (Lua 5.3+) outside/inside the int32 range, 4/5 an integer outside/inside
    # it. LuaJIT numbers with an integer value are integers.
    lib.xlua_number_kind.argtypes = [P, C.c_int]
    lib.xlua_number_kind.restype = C.c_int
    float_int = (lambda inside: 5 if inside else 4) if jit else (lambda inside: 3 if inside else 2)
    kinds = [("3", 5), ("-7", 5), ("2147483647", 5), ("-2147483648", 5), ("2147483648", 4),
             ("-2147483649", 4), ("2.75", 1), ("0/0", 1), ("1/0", 1), ("2^63", 1), ("1e300", 1),
             ("3.0", float_int(True)), ("-0.0", float_int(True)), ("2^40", float_int(False)),
             ("'12'", 0), ("nil", 0), ("true", 0), ("{}", 0), ("uint64.parse('5')", 0 if jit else 5)]
    if not jit:
        kinds += [("math.maxinteger", 4), ("1 << 40", 4)]
    for text, expected in kinds:
        push_results(state, "return " + text, 1)
        got = lib.xlua_number_kind(state, -1)
        assert got == expected, (text, got, expected)
        lib.lua_settop(state, 0)


def check_argerror(state):
    # xlua_pushargerror pushes the message luaL_argerror would raise for an
    # argument of the running C function. The C# bridge cannot raise a Lua
    # error from C#, so it throws an exception with this text.
    lib.xlua_pushargerror.argtypes = [P, C.c_int, C.c_char_p]
    lib.xlua_pushargerror.restype = None
    lib.xlua_push_csharp_function.argtypes = [P, P, C.c_int]

    def argerr(L):
        # The last argument is the argument number to report.
        lib.xlua_pushargerror(L, lib.xlua_tointeger(L, lib.lua_gettop(L)), b"number has no integer representation")
        return 1

    callback = CSFunction(argerr)
    lib.xlua_push_csharp_function(state, C.cast(callback, P), 0)
    lib.lua_setglobal(state, b"argerr")
    run(state, """
local function ends(text, suffix)
    assert(text:sub(-#suffix) == suffix, text)
    return text
end
-- luaL_where(L, 1): the line of the Lua code that called the function.
local msg = ends(argerr(2), "bad argument #2 to 'argerr' (number has no integer representation)")
assert(msg:find(":%d+: bad argument") ~= nil, msg)
local t = {m = argerr}
-- A method call does not count self, as in luaL_argerror.
ends(t:m(3), "bad argument #2 to 'm' (number has no integer representation)")
ends(t:m(1), "calling 'm' on bad self (number has no integer representation)")
-- Called from C (pcall): no name is known.
local ok, text = pcall(argerr, 4)
assert(ok)
ends(text, "bad argument #4 to '?' (number has no integer representation)")
argerr = nil
""")
    # No running function at all: the message has no position and no name.
    lib.xlua_pushargerror(state, 1, b"number has no integer representation")
    msg = lib.lua_tolstring(state, -1, None)
    assert msg == b"bad argument #1 (number has no integer representation)", msg
    lib.lua_settop(state, 0)
    del callback


def check_luajit_int64(state):
    # Int64 metamethods overflowed signed arithmetic (INT64_MIN / -1 raises
    # SIGFPE on x86) and cast out-of-range doubles to integers.
    run(state, """
if not jit then return end
-- With UINT_ESPECIALLY, uint64.parse returns the unsigned kind, which prints
-- with a "U" suffix; negating it gives the signed kind with the same bits.
local distinct = tostring(uint64.parse("1")) == "1U"
local min = uint64.parse("9223372036854775808")
if distinct then min = -min end
local function s(v) return tostring(v) end
assert(s(min) == "-9223372036854775808", s(min))
assert(s(min / -1) == "-9223372036854775808")
assert(s(min % -1) == "0")
assert(s(-min) == "-9223372036854775808")
assert(s(min - 1) == "9223372036854775807")
assert(s(min * -1) == "-9223372036854775808")
assert(s(min + 1e300) == "-1")
assert(s(min + (0/0)) == "-9223372036854775808")
if distinct then
    assert(s(uint64.parse("10") ^ 100) == "18446744073709551615U")
    assert(s(uint64.parse("7") / 2) == "3U")
    assert(s(uint64.parse("2") ^ 63) == "9223372036854775808U")
    assert(not (uint64.parse("7") < uint64.parse("7")) and uint64.parse("7") < uint64.parse("8"))
    local ok, err = pcall(function() return min + uint64.parse("1") end)
    assert(not ok and err:find("type not match", 1, true), err)
else
    assert(s(uint64.parse("10") ^ 100) == "9223372036854775807")
    assert(s(uint64.parse("7") / 2) == "3")
    assert(s(uint64.parse("2") ^ 63) == "9223372036854775807")  -- 2^63 is the first double out of range
    assert(not (uint64.parse("7") < uint64.parse("7")) and uint64.parse("7") < uint64.parse("8"))
end
""")
    # A light userdata that debug.setmetatable gave the int64 metatable is no int64:
    # the checks read 16 bytes at the address it holds (found by fuzz_bridge.c).
    if not is_luajit(state):
        return
    for name in ("lua_isint64", "lua_isuint64", "lua_toint64"):
        getattr(lib, name).argtypes = [P, C.c_int]
    lib.lua_isint64.restype = lib.lua_isuint64.restype = C.c_int
    lib.lua_toint64.restype = C.c_int64
    block = (C.c_int64 * 2)(0xFFFFFFFF, 1234)  # fake_id -1, type Int, value 1234 on little-endian
    lib.lua_settop(state, 0)
    lib.lua_pushlightuserdata(state, C.addressof(block))
    lib.lua_setglobal(state, b"xlua_test_lud")
    run(state, "debug.setmetatable(xlua_test_lud, getmetatable(uint64.parse('1')))")
    push_results(state, "return xlua_test_lud", 1)
    assert lib.lua_isint64(state, 1) == 0 and lib.lua_isuint64(state, 1) == 0
    assert lib.lua_toint64(state, 1) == 0
    lib.lua_settop(state, 0)
    run(state, "local ok, e = pcall(function() return xlua_test_lud .. 'x' end) assert(not ok, e) "
               "debug.setmetatable(xlua_test_lud, nil) xlua_test_lud = nil")


def check_luajit_int64_helpers(state):
    # LuaJIT only: __concat and the uint64 bitwise, shift and floor division
    # helpers; Lua 5.3+ must not get the helpers (it has native operators).
    run(state, """
if not jit then
    -- Lua 5.3+ has native integers, bitwise operators and //.
    for _, name in ipairs({"band", "bor", "bxor", "bnot", "lshift", "rshift", "arshift", "idiv"}) do
        assert(uint64[name] == nil, name)
    end
    return
end
-- With UINT_ESPECIALLY, uint64.parse returns the unsigned kind ("1U"); unary
-- minus returns the signed kind, so -(-x) is the signed value with x's bits.
local distinct = tostring(uint64.parse("1")) == "1U"
local function I(text) return -(-uint64.parse(text)) end
local MIN, MAX, M1 = I("9223372036854775808"), I("9223372036854775807"), I("18446744073709551615")
local function eq(v, text)
    assert(type(v) == "userdata", type(v))
    assert(tostring(v) == text, tostring(v) .. " ~= " .. text)
end
local function raises(text, f, ...)
    local ok, err = pcall(f, ...)
    assert(not ok and err:find(text, 1, true), tostring(err))
end

-- __concat uses the tostring text on either side; numbers and strings as Lua does.
assert("a" .. MIN == "a-9223372036854775808")
assert(MAX .. "b" == "9223372036854775807b")
assert(1 .. MIN == "1-9223372036854775808")
assert(MIN .. 2.5 == "-92233720368547758082.5")
assert(M1 .. MAX == "-19223372036854775807")
assert("[" .. MIN .. "]" .. 3 == "[-9223372036854775808]3")
assert("x" .. uint64.parse("18446744073709551615") == (distinct and "x18446744073709551615U" or "x-1"))
for _, bad in ipairs({{}, true, print}) do
    raises("attempt to concatenate a " .. type(bad) .. " value", function() return MIN .. bad end)
    raises("attempt to concatenate a " .. type(bad) .. " value", function() return bad .. MIN end)
end
raises("attempt to concatenate a nil value", function() return MIN .. nil end)

-- Bitwise operators; two numbers give an Int64.
eq(uint64.band(MIN, M1), "-9223372036854775808")
eq(uint64.band(0xFF, 0x0F), "15")
eq(uint64.bor(MIN, 1), "-9223372036854775807")
eq(uint64.bxor(M1, MIN), "9223372036854775807")
eq(uint64.bxor(-1, 0), "-1")
eq(uint64.bnot(0), "-1")
eq(uint64.bnot(MIN), "9223372036854775807")
eq(uint64.bnot(M1), "0")

-- Shifts: negative counts shift the other way, 64 or more bits leave 0.
eq(uint64.lshift(1, 0), "1")
eq(uint64.lshift(1, 63), "-9223372036854775808")
eq(uint64.lshift(1, 64), "0")
eq(uint64.lshift(2, -1), "1")
eq(uint64.lshift(M1, -63), "1")
eq(uint64.lshift(M1, -64), "0")
eq(uint64.lshift(M1, MIN), "0")
eq(uint64.lshift(1, MAX), "0")
eq(uint64.lshift(1, 2 ^ 70), "0")
eq(uint64.lshift(3, 1.9), "6")
eq(uint64.rshift(M1, 0), "-1")
eq(uint64.rshift(M1, 63), "1")
eq(uint64.rshift(M1, 64), "0")
eq(uint64.rshift(1, -1), "2")
eq(uint64.rshift(1, -63), "-9223372036854775808")
eq(uint64.rshift(1, -64), "0")
eq(uint64.rshift(MIN, MIN), "0")
eq(uint64.arshift(MIN, 1), "-4611686018427387904")
eq(uint64.arshift(MIN, 63), "-1")
eq(uint64.arshift(MIN, 64), "-1")
eq(uint64.arshift(MIN, MAX), "-1")
eq(uint64.arshift(MAX, 62), "1")
eq(uint64.arshift(MAX, 64), "0")
eq(uint64.arshift(-8, 1), "-4")
eq(uint64.arshift(1, -63), "-9223372036854775808")
eq(uint64.arshift(M1, -64), "0")

-- idiv: floor division, n // 0 raises, INT64_MIN // -1 wraps.
eq(uint64.idiv(7, 2), "3")
eq(uint64.idiv(-7, 2), "-4")
eq(uint64.idiv(7, -2), "-4")
eq(uint64.idiv(-7, -2), "3")
eq(uint64.idiv(-8, 2), "-4")
eq(uint64.idiv(0, -5), "0")
eq(uint64.idiv(MIN, -1), "-9223372036854775808")
eq(uint64.idiv(MIN, M1), "-9223372036854775808")
eq(uint64.idiv(MIN, 1), "-9223372036854775808")
eq(uint64.idiv(MAX, -1), "-9223372036854775807")
eq(uint64.idiv(MIN, MAX), "-2")
eq(uint64.idiv(MAX, MIN), "-1")
eq(uint64.idiv(M1, MIN), "0")
for _, zero in ipairs({0, I("0"), 0.5}) do
    raises("attempt to perform 'n//0'", uint64.idiv, 1, zero)
end

-- Arguments are numbers or Int64 values.
for _, name in ipairs({"band", "bor", "bxor", "lshift", "rshift", "arshift", "idiv"}) do
    raises("Integer64 expected, got string", uint64[name], 1, "2")
    raises("Integer64 expected, got nil", uint64[name], nil, 1)
    raises("Integer64 expected, got no value", uint64[name], 1)
end
raises("Integer64 expected, got no value", uint64.bnot)

local UMAX = uint64.parse("18446744073709551615")
if distinct then
    -- The unsigned kind: results keep it, and it does not mix with Int64.
    eq(uint64.band(UMAX, 255), "255U")
    eq(uint64.bor(uint64.parse("1"), 6), "7U")
    eq(uint64.bnot(uint64.parse("0")), "18446744073709551615U")
    eq(uint64.lshift(uint64.parse("1"), 63), "9223372036854775808U")
    eq(uint64.rshift(UMAX, 60), "15U")
    eq(uint64.arshift(UMAX, 60), "18446744073709551615U")
    eq(uint64.lshift(uint64.parse("1"), UMAX), "0U")
    eq(uint64.rshift(UMAX, uint64.parse("63")), "1U")
    eq(uint64.lshift(MIN, uint64.parse("1")), "0")
    eq(uint64.idiv(UMAX, 2), "9223372036854775807U")
    eq(uint64.idiv(UMAX, -1), "1U")
    eq(uint64.idiv(uint64.parse("7"), uint64.parse("2")), "3U")
    eq(uint64.idiv(uint64.parse("9223372036854775808"), -1), "0U")
    raises("attempt to perform 'n//0'", uint64.idiv, UMAX, uint64.parse("0"))
    for _, name in ipairs({"band", "bor", "bxor", "idiv"}) do
        raises("type not match, lhs is Int64, rhs is UInt64", uint64[name], MIN, UMAX)
        raises("type not match, lhs is UInt64, rhs is Int64", uint64[name], UMAX, MIN)
    end
else
    eq(uint64.band(UMAX, 255), "255")
    eq(uint64.rshift(UMAX, 60), "15")
    eq(uint64.idiv(UMAX, 2), "-1")
end
""")


def check_native_modules(state):
    """LuaSocket and mime put their loaders into package.preload from luaopen_xlua
    when the library includes them (XLUA_LUASOCKET, XLUA_MIME), and nothing is
    registered without them. XLUA_EXPECT_NATIVE_MODULES ("socket,mime", "socket"
    or "") says what the build has; without it the exports decide, which needs an
    XLUA_EXPORTS=all library like the rest of this file."""
    import os
    expected = os.environ.get("XLUA_EXPECT_NATIVE_MODULES")
    if expected is None:
        have = {"socket": hasattr(lib, "luaopen_socket_core"), "mime": hasattr(lib, "luaopen_mime_core")}
    else:
        names = {n.strip() for n in expected.split(",") if n.strip()}
        assert names <= {"socket", "mime"}, expected
        have = {"socket": "socket" in names, "mime": "mime" in names}
    run(state, """
local have = {socket = %s, mime = %s}
-- Only package.preload may provide them: no Lua or C module files from the host.
local path, cpath = package.path, package.cpath
package.path, package.cpath = "", ""
for _, base in ipairs({"socket", "mime"}) do
    for _, name in ipairs({base .. ".core", base}) do
        if have[base] then
            assert(type(package.preload[name]) == "function", name .. " is not in package.preload")
            local module = require(name)
            assert(type(module) == "table" and type(module._VERSION) == "string", name)
        else
            assert(package.preload[name] == nil, name .. " is in package.preload")
            local ok, err = pcall(require, name)
            assert(not ok and string.find(tostring(err), "module '" .. name .. "' not found", 1, true), tostring(err))
        end
    end
end
if have.socket then
    assert(type(require("socket").tcp) == "function" and type(require("socket.core").udp) == "function")
end
if have.mime then
    assert(require("mime").b64("xlua") == "eGx1YQ==")
end
package.path, package.cpath = path, cpath
""" % ("true" if have["socket"] else "false", "true" if have["mime"] else "false"))
    print("native modules in package.preload:", ", ".join(n for n in ("socket", "mime") if have[n]) or "none")


def check_luajit_int64_header(state):
    # LuaJIT only: an Int64 userdata starts with fake_id = -1, the CSharpStruct
    # marker, and the four bytes after it (the struct length) were the type byte
    # and uninitialised padding. Struct accessors then took an int64 for a
    # struct of any length. Fill freed blocks of that size with 0xFF first, so
    # the padding is not zero by chance.
    lib.luaL_loadstring(state, b"return jit ~= nil")
    lib.lua_pcall(state, 0, 1, 0)
    lib.lua_toboolean.argtypes = [P, C.c_int]
    is_jit = lib.lua_toboolean(state, -1)
    lib.lua_settop(state, 0)
    if not is_jit:
        return
    for name, args, res in [("lua_newuserdata", [P, C.c_size_t], P), ("lua_touserdata", [P, C.c_int], P),
                            ("lua_gc", [P, C.c_int, C.c_int], C.c_int), ("lua_pushint64", [P, C.c_int64], None),
                            ("lua_pushuint64", [P, C.c_uint64], None),
                            ("lua_pushint64_checked", [P, C.c_int64], None),
                            ("lua_pushuint64_checked", [P, C.c_uint64], None)]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = res
    count = 2000
    for _ in range(count):
        C.memset(lib.lua_newuserdata(state, 16), 0xFF, 16)
        lib.lua_settop(state, 0)
    lib.xlua_gc.argtypes = [P, C.c_int, C.c_int]
    lib.xlua_gc(state, 2, 0)  # LUA_GCCOLLECT
    for i in range(count):
        push, value = (lib.lua_pushint64, -i) if i % 2 else (lib.lua_pushuint64, 2**64 - 1 - i)
        push(state, value)
        p = lib.lua_touserdata(state, -1)
        header = (C.c_int.from_address(p).value, C.c_uint.from_address(p + 4).value)
        # The length is the type byte: 0 for Int64, 1 for the UINT_ESPECIALLY UInt64.
        assert header[0] == -1 and header[1] in (0, 1), (i, header)
        lib.lua_settop(state, 0)
    # The functions with checks (C# XLUA_BRIDGE_CHECKS) push the same kinds.
    kinds = []
    for push in (lib.lua_pushint64, lib.lua_pushuint64, lib.lua_pushint64_checked, lib.lua_pushuint64_checked):
        push(state, 1)
        kinds.append(C.c_uint.from_address(lib.lua_touserdata(state, -1) + 4).value)
        lib.lua_settop(state, 0)
    assert kinds[:2] == kinds[2:], kinds


def check_checked_accessors(state):
    # The bridge checks (C# XLUA_BRIDGE_CHECKS): xlua_check_struct_accessors replaces
    # xlua.genaccessor with one whose accessors also require the bridge tag; the
    # default accessors trust any full userdata with a struct header.
    lib.xlua_check_struct_accessors.argtypes = [P]
    lib.xlua_check_struct_accessors.restype = C.c_int
    meta = tagged_meta(state, 5)
    C.memset(lib.xlua_pushstruct(state, 8, meta) + 8, 0, 8)
    lib.lua_setglobal(state, b"tagged")
    C.memset(lib.xlua_pushstruct(state, 8, -2) + 8, 0, 8)
    lib.lua_setglobal(state, b"untagged")
    lib.lua_createtable(state, 0, 0)  # a metatable without the tag
    C.memset(lib.xlua_pushstruct(state, 8, lib.luaL_ref(state, REGISTRY)) + 8, 0, 8)
    lib.lua_setglobal(state, b"plainmeta")
    run(state, """
original_genaccessor = xlua.genaccessor
old_get, old_set = xlua.genaccessor(0, 4)
old_set(untagged, 5)
assert(old_get(untagged) == 5)
""")
    assert lib.xlua_check_struct_accessors(state) == 1
    assert lib.lua_gettop(state) == 0
    run(state, """
assert(xlua.genaccessor ~= original_genaccessor)
-- On LuaJIT the 64-bit fields read back as int64/uint64 userdata.
local function is(v, n) return v == n or tostring(v):match("^" .. n .. "U?$") ~= nil end
for t = 0, 9 do
    local get, set = xlua.genaccessor(0, t)
    assert(is(get(tagged), 0))
    set(tagged, 1)
    assert(is(get(tagged), 1))
    set(tagged, 0)
    for _, bad in ipairs({untagged, plainmeta}) do
        local ok, err = pcall(get, bad)
        assert(not ok and tostring(err):find("invalid c# struct!", 1, true), tostring(err))
        ok, err = pcall(set, bad, 1)
        assert(not ok and tostring(err):find("invalid c# struct!", 1, true), tostring(err))
    end
    assert(not pcall(get, {}) and not pcall(get, 1) and not pcall(get))
end
assert(not pcall(xlua.genaccessor, -1, 4) and not pcall(xlua.genaccessor, 0, 10))
assert(select("#", xlua.genaccessor(0, 4)) == 3)
-- Accessors made before stay unchecked; the others stay as they were.
assert(old_get(untagged) == 5)
assert(not pcall(xlua.structclone, untagged))
saved_xlua = xlua
xlua = nil
""")
    # Without a global xlua table it changes nothing.
    assert lib.xlua_check_struct_accessors(state) == 0
    assert lib.lua_gettop(state) == 0
    run(state, """
xlua = saved_xlua
xlua.genaccessor = original_genaccessor
saved_xlua, original_genaccessor, old_get, old_set, tagged, untagged, plainmeta = nil
""")
    lib.lua_settop(state, 0)


def check_checked_cache(state):
    # The bridge checks (C# XLUA_BRIDGE_CHECKS): xlua_tryget_cachedud_checked takes a cache entry
    # only if it is a tagged userdata that holds the key; xlua_tryget_cachedud
    # returns whatever is stored there.
    for name in ["xlua_tryget_cachedud", "xlua_tryget_cachedud_checked"]:
        getattr(lib, name).argtypes = [P, C.c_int, C.c_int]
        getattr(lib, name).restype = C.c_int
    meta = tagged_meta(state, 9)
    lib.lua_createtable(state, 0, 0)
    cache = lib.luaL_ref(state, REGISTRY)

    def store(key, push):
        lib.xlua_rawgeti(state, REGISTRY, cache)
        push()
        lib.xlua_rawseti(state, -2, key)
        lib.lua_settop(state, 0)

    def userdata(value, size=4, tagged=True):
        def push():
            block = push_userdata(state, size)
            if size >= 4:
                C.c_int.from_address(block).value = value
            if tagged:
                lib.xlua_rawgeti(state, REGISTRY, meta)
                lib.lua_setmetatable(state, -2)
        return push

    store(7, userdata(7))
    assert lib.xlua_tryget_cachedud_checked(state, 7, cache) == 1
    assert lib.lua_gettop(state) == 1 and lib.lua_type(state, -1) == 7  # LUA_TUSERDATA
    assert C.c_int.from_address(lib.lua_touserdata(state, -1)).value == 7
    lib.lua_settop(state, 0)
    misses = [lambda: lib.lua_pushstring(state, b"planted"), lambda: lib.lua_createtable(state, 0, 0),
              userdata(8), userdata(7, tagged=False), userdata(0, size=0),
              lambda: lib.lua_pushlightuserdata(state, lib.xlua_tag())]
    for push in misses:
        store(7, push)
        assert lib.xlua_tryget_cachedud_checked(state, 7, cache) == 0
        assert lib.lua_gettop(state) == 0
        assert lib.xlua_tryget_cachedud(state, 7, cache) == 1  # upstream: any non-nil value
        lib.lua_settop(state, 0)
    assert lib.xlua_tryget_cachedud_checked(state, 12, cache) == 0  # empty slot
    assert lib.xlua_tryget_cachedud(state, 12, cache) == 0
    assert lib.lua_gettop(state) == 0

def check_registry_checks(state):
    """The registry checks of debug builds (C# XLUA_BRIDGE_CHECKS, owner decision Q37,
    docs/research/crash-inventory.md item 22): with a metatable reference, the userdata
    cache or LuaJIT's int64 metatable (registry[8]) replaced by a number, as a script can
    do through debug.getregistry, the *_checked exports push a value without a metatable
    and cache nothing, and the int64 metamethods raise a Lua error after
    xlua_check_registry_refs. The plain exports read the number as a table (a crash), so
    only the checked ones are called with it. A fresh state: the wrapped metamethods stay."""
    L = fresh_state()
    try:
        for name, args, res in [("xlua_pushcsobj_checked", [P, C.c_int, C.c_int, C.c_int, C.c_int], None),
                                ("xlua_pushstruct_checked", [P, C.c_uint, C.c_int], P),
                                ("xlua_pushcstable_checked", [P, C.c_uint, C.c_int], None),
                                ("xlua_tryget_cachedud_checked", [P, C.c_int, C.c_int], C.c_int),
                                ("lua_pushint64_checked", [P, C.c_int64], None),
                                ("lua_pushuint64_checked", [P, C.c_uint64], None),
                                ("xlua_check_registry_refs", [P], C.c_int),
                                ("lua_getmetatable", [P, C.c_int], C.c_int)]:
            getattr(lib, name).argtypes = args
            getattr(lib, name).restype = res
        meta = tagged_meta(L, 3)
        lib.lua_createtable(L, 0, 0)
        cache = lib.luaL_ref(L, REGISTRY)

        def has_meta():
            got = lib.lua_getmetatable(L, -1)
            lib.lua_settop(L, -1 - got)
            return bool(got)

        # Intact references: the same as the plain exports, which the managed suite no
        # longer calls (it runs with the bridge checks), with and without the cache.
        lib.xlua_pushcsobj.argtypes = [P, C.c_int, C.c_int, C.c_int, C.c_int]
        for push in (lib.xlua_pushcsobj, lib.xlua_pushcsobj_checked):
            push(L, 4, meta, 0, cache)
            assert lib.lua_gettop(L) == 1 and has_meta()
            lib.lua_settop(L, 0)
            assert lib.xlua_tryget_cachedud_checked(L, 4, cache) == 0 and lib.lua_gettop(L) == 0
        lib.xlua_pushcsobj_checked(L, 5, meta, 1, cache)
        assert lib.lua_gettop(L) == 1 and has_meta()
        lib.lua_settop(L, 0)
        assert lib.xlua_tryget_cachedud_checked(L, 5, cache) == 1 and lib.lua_gettop(L) == 1
        lib.lua_settop(L, 0)
        assert lib.xlua_pushstruct_checked(L, 8, meta) and has_meta()
        lib.lua_settop(L, 0)
        lib.xlua_pushcstable_checked(L, 2, meta)
        assert lib.lua_type(L, -1) == LUA_TTABLE and has_meta()
        lib.lua_settop(L, 0)
        # Replaced by a number.
        for ref in (meta, cache):
            lib.lua_pushnumber(L, 1.0)
            lib.xlua_rawseti(L, REGISTRY, ref)
        assert lib.xlua_tryget_cachedud_checked(L, 5, cache) == 0 and lib.lua_gettop(L) == 0
        lib.xlua_pushcsobj_checked(L, 6, meta, 1, cache)
        assert lib.lua_gettop(L) == 1 and lib.lua_type(L, -1) == LUA_TUSERDATA and not has_meta()
        lib.lua_settop(L, 0)
        assert lib.xlua_pushstruct_checked(L, 8, meta) and lib.lua_gettop(L) == 1 and not has_meta()
        lib.lua_settop(L, 0)
        lib.xlua_pushcstable_checked(L, 2, meta)
        assert lib.lua_gettop(L) == 1 and lib.lua_type(L, -1) == LUA_TTABLE and not has_meta()
        lib.lua_settop(L, 0)
        # A nil reference (never set) is no metatable either way.
        lib.lua_pushnil(L)
        lib.xlua_rawseti(L, REGISTRY, meta)
        lib.xlua_pushcsobj_checked(L, 7, meta, 0, cache)
        assert lib.lua_gettop(L) == 1 and not has_meta()
        lib.lua_settop(L, 0)

        assert lib.xlua_check_registry_refs(L) == 1 and lib.lua_gettop(L) == 0
        if is_luajit(L):
            run(L, """
                -- UINT_ESPECIALLY (luajit-uint) writes uint64 values with a "U".
                function is_n(v, n) return tostring(v):match("^" .. n .. "U?$") ~= nil end
                local i = uint64.parse("7")
                local mt = debug.getregistry()[8]
                assert(type(mt) == "table" and getmetatable(i) == mt)
                assert(is_n(i + 1, 8) and is_n(uint64.divide(i, 2), 3) and uint64.compare(i, 7) == 0)
                debug.getregistry()[8] = 1
                for _, f in ipairs({function() return i + 1 end, function() return -i end,
                                    function() return uint64.parse("1") end, function() return uint64.band(i, 1) end}) do
                    local ok, err = pcall(f)
                    assert(not ok and tostring(err):find("int64 metatable (registry[8]) was replaced", 1, true), tostring(err))
                end
                saved_int64_meta = mt
            """)
            lib.lua_pushint64_checked(L, -5)
            assert lib.lua_gettop(L) == 1 and lib.lua_type(L, -1) == LUA_TUSERDATA and not has_meta()
            lib.lua_settop(L, 0)
            lib.lua_pushuint64_checked(L, 5)
            assert lib.lua_gettop(L) == 1 and not has_meta()
            lib.lua_settop(L, 0)
            run(L, """
                debug.getregistry()[8] = saved_int64_meta
                local i = uint64.parse("7")
                assert(is_n(i + 1, 8) and is_n(i * i, 49))
                local ok, err = pcall(uint64.idiv, i, 0)
                assert(not ok and tostring(err):find("n//0", 1, true), tostring(err))
            """)
        else:
            lib.lua_pushint64_checked(L, -5)
            lib.lua_pushuint64_checked(L, 5)
            assert lib.lua_gettop(L) == 2 and lib.xlua_tointeger(L, 1) == -5 and lib.xlua_tointeger(L, 2) == 5
            lib.lua_settop(L, 0)
    finally:
        lib.lua_close(L)


# ---------------------------------------------------------------- memory snapshot
# build/memory_leak_checker.c, xlua_memory_snapshot: the reachability walk that
# LuaMemoryDiagnostics (Assets/XLua/Src/LuaMemorySnapshot.cs) reads.
import struct

SNAP_ROOT, SNAP_VALUE, SNAP_KEY, SNAP_METATABLE, SNAP_UPVALUE, SNAP_USERVALUE, SNAP_ENVIRONMENT, \
    SNAP_STACK, SNAP_LOCAL, SNAP_FRAME = range(1, 11)
SNAP_KEY_STRING, SNAP_KEY_INTEGER, SNAP_KEY_NUMBER, SNAP_KEY_BOOLEAN = 1, 2, 3, 4
SNAP_TRUNCATED, SNAP_GC_WAS_RUNNING = 1, 2
SNAP_WEAK_KEYS, SNAP_WEAK_VALUES, SNAP_HAS_METATABLE, SNAP_HAS_FINALIZER, SNAP_C_FUNCTION, \
    SNAP_CSHARP_OBJECT, SNAP_CSHARP_STRUCT, SNAP_CURRENT_THREAD = 1, 2, 4, 8, 16, 32, 64, 128
LUA_TTABLE, LUA_TFUNCTION, LUA_TUSERDATA, LUA_TTHREAD = 5, 6, 7, 8


class Snapshot:
    def __init__(self, data):
        (magic, version, header_bytes, node_bytes, edge_bytes, node_count, edge_count, string_bytes,
         self.flags, self.lua_version) = struct.unpack_from("=10i", data, 0)
        self.heap_bytes, self.string_total, self.string_count = struct.unpack_from("=qqi", data, 40)
        assert (magic, version, header_bytes, node_bytes, edge_bytes) == (0x534D4C58, 1, 64, 40, 32)
        assert len(data) == header_bytes + node_count * node_bytes + edge_count * edge_bytes + string_bytes
        self.nodes = [dict(zip(("address", "size", "type", "flags", "count", "csobj", "info", "parent"),
                               struct.unpack_from("=Qq6i", data, header_bytes + i * node_bytes)))
                      for i in range(node_count)]
        base = header_bytes + node_count * node_bytes
        self.edges = [dict(zip(("from", "to", "kind", "key_type", "key", "number"),
                               struct.unpack_from("=4iqd", data, base + i * edge_bytes)))
                      for i in range(edge_count)]
        self.pool = data[base + edge_count * edge_bytes:]
        self.by_address = {n["address"]: i for i, n in enumerate(self.nodes)}

    def string(self, offset):
        length = struct.unpack_from("=i", self.pool, offset)[0]
        return self.pool[offset + 4:offset + 4 + length].decode("utf-8", "replace")

    def info(self, node):
        return None if self.nodes[node]["info"] < 0 else self.string(self.nodes[node]["info"])

    def key(self, edge):
        if edge["key_type"] == SNAP_KEY_STRING:
            return self.string(edge["key"])
        if edge["key_type"] in (SNAP_KEY_INTEGER, SNAP_KEY_BOOLEAN):
            return edge["key"]
        if edge["key_type"] == SNAP_KEY_NUMBER:
            return edge["number"]
        return None

    def node(self, address):
        return self.by_address.get(address)

    def path(self, node):
        """The keys from a root down to the node, along the edges that reached each node first."""
        parts = []
        while node >= 0:
            edge = self.edges[self.nodes[node]["parent"]]
            parts.append((edge["kind"], self.key(edge)))
            node = edge["from"]
        return list(reversed(parts))

    def referrers(self, node):
        return [e for e in self.edges if e["to"] == node]


def snapshot_built():
    """Whether the library has the walk (CMake XLUA_MEMORY_SNAPSHOT). XLUA_EXPECT_MEMORY_SNAPSHOT=ON or OFF
    says how it was built and fails the check otherwise; unset, the library's exports decide."""
    built = hasattr(lib, "xlua_memory_snapshot")
    expect = os.environ.get("XLUA_EXPECT_MEMORY_SNAPSHOT", "").upper()
    if expect in ("ON", "1", "TRUE", "YES"):
        assert built, "XLUA_EXPECT_MEMORY_SNAPSHOT=ON, but the library has no xlua_memory_snapshot"
    elif expect in ("OFF", "0", "FALSE", "NO"):
        assert not built, "XLUA_EXPECT_MEMORY_SNAPSHOT=OFF, but the library has xlua_memory_snapshot"
        assert not hasattr(lib, "xlua_memory_snapshot_free")
    if not built and not getattr(snapshot_built, "noted", False):
        snapshot_built.noted = True
        print("memory_snapshot checks skipped: built without XLUA_MEMORY_SNAPSHOT")
    return built


def snapshot(state, max_objects=0):
    lib.xlua_memory_snapshot.argtypes = [P, C.c_int, C.POINTER(P), C.POINTER(C.c_int)]
    lib.xlua_memory_snapshot.restype = C.c_int
    lib.xlua_memory_snapshot_free.argtypes = [P]
    buffer, size = P(), C.c_int()
    status = lib.xlua_memory_snapshot(state, max_objects, C.byref(buffer), C.byref(size))
    if status != 0:
        assert not buffer.value and size.value == 0, (status, buffer, size)
        return status, None
    data = C.string_at(buffer, size.value)
    lib.xlua_memory_snapshot_free(buffer)
    return status, Snapshot(data)


def fresh_state():
    lib.lua_getglobal.argtypes = [P, C.c_char_p]
    s = lib.luaL_newstate()
    assert s
    lib.luaopen_xlua(s)
    lib.luaopen_i64lib(s)
    return s


def pointer_of(state, expression):
    lib.lua_topointer.argtypes = [P, C.c_int]
    lib.lua_topointer.restype = P
    push_results(state, "return " + expression, 1)
    p = lib.lua_topointer(state, -1)
    lib.lua_settop(state, -2)
    return p


def global_flag(state, expression):
    push_results(state, "return " + expression, 1)
    value = lib.lua_toboolean(state, -1)
    lib.lua_settop(state, -2)
    return value


def check_memory_snapshot_tables(state):
    if not snapshot_built():
        return
    s = fresh_state()
    try:
        # Stopped, so that the weakly held tables below are not collected before the walk.
        run(s, """
collectgarbage("stop")
root = {child = {}, [5] = {}, [1.5] = {}, [true] = {}, list = {{}, {}, {}}}
key = {}
root[key] = {}
-- A cycle: each table is reported once and both references are edges.
a, b = {}, {}
a.b, b.a, a.self = b, a, a
-- Weak values are not references; weak keys still keep their values.
weak_values = setmetatable({{}}, {__mode = "v"})
weak_keys = setmetatable({}, {__mode = "k"})
weak_keys[{}] = {}
""")
        status, snap = snapshot(s)
        assert status == 0, status
        assert not snap.flags & (SNAP_GC_WAS_RUNNING | SNAP_TRUNCATED), snap.flags
        root = snap.node(pointer_of(s, "root"))
        assert snap.nodes[root]["type"] == LUA_TTABLE and snap.nodes[root]["count"] == 6, snap.nodes[root]
        assert snap.path(root) == [(SNAP_ROOT, "_G"), (SNAP_VALUE, "root")], snap.path(root)
        for expression, last in [("root.child", "child"), ("root[5]", 5), ("root[1.5]", 1.5), ("root[true]", 1),
                                 ("root.list[3]", 3), ("root[key]", None)]:
            node = snap.node(pointer_of(s, expression))
            assert node is not None, expression
            assert snap.path(node)[-1] == (SNAP_VALUE, last), (expression, snap.path(node))
        assert snap.path(snap.node(pointer_of(s, "key")))[-1] == (SNAP_VALUE, "key")
        assert any(e["kind"] == SNAP_KEY and e["from"] == root for e in snap.referrers(snap.node(pointer_of(s, "key"))))
        # Sizes in bytes come from Lua's internals on 5.3 to 5.5; LuaJIT reports -1.
        if snap.lua_version >= 503:
            assert snap.nodes[root]["size"] > 6 * 16, snap.nodes[root]
        else:
            assert snap.nodes[root]["size"] == -1
        node_a, node_b = snap.node(pointer_of(s, "a")), snap.node(pointer_of(s, "b"))
        assert {(e["from"], snap.key(e)) for e in snap.referrers(node_a)} >= {(node_b, "a"), (node_a, "self")}
        assert len([n for n in snap.nodes if n["address"] == snap.nodes[node_a]["address"]]) == 1
        weak = snap.node(pointer_of(s, "weak_values"))
        assert snap.nodes[weak]["flags"] & SNAP_WEAK_VALUES and snap.nodes[weak]["count"] == 1
        assert snap.node(pointer_of(s, "weak_values[1]")) is None, "a weak value was reported as reachable"
        wk = snap.node(pointer_of(s, "weak_keys"))
        assert snap.nodes[wk]["flags"] & SNAP_WEAK_KEYS
        assert snap.node(pointer_of(s, "next(weak_keys)")) is None, "a weak key was reported as reachable"
        assert snap.node(pointer_of(s, "select(2, next(weak_keys))")) is not None
        # The string metatable is a root; _G is the first root.
        assert snap.path(snap.node(pointer_of(s, "getmetatable('')")))[0] == (SNAP_ROOT, "metatable(string)")
        assert snap.edges[0]["kind"] == SNAP_ROOT and snap.key(snap.edges[0]) == "_G"
        assert snap.string_count > 10 and snap.string_total > snap.string_count, (snap.string_count, snap.string_total)
        assert snap.heap_bytes > 0
        # Two snapshots of an unchanged state agree; a running collector is stopped and restarted.
        run(s, "collectgarbage('restart')")
        status, again = snapshot(s)
        assert status == 0 and len(again.nodes) == len(snap.nodes), (len(again.nodes), len(snap.nodes))
        assert again.flags & SNAP_GC_WAS_RUNNING, again.flags
        assert global_flag(s, "collectgarbage('isrunning')"), "the collector was not restarted"
    finally:
        lib.lua_close(s)


def check_memory_snapshot_userdata(state):
    # https://github.com/Tencent/xLua/issues/1020: userdata, xLua's C# object
    # references and objects with __gc (finobj on Lua 5.4 and 5.5).
    if not snapshot_built():
        return
    s = fresh_state()
    try:
        lib.xlua_pushcsobj.argtypes = [P, C.c_int, C.c_int, C.c_int, C.c_int]
        meta = tagged_meta(s)
        lib.lua_createtable(s, 0, 0)
        cache = lib.luaL_ref(s, REGISTRY)
        lib.xlua_pushcsobj(s, 42, meta, 1, cache)
        lib.lua_setglobal(s, b"csobj")
        struct_meta = tagged_meta(s, 7)
        lib.xlua_pushstruct(s, 12, struct_meta)
        lib.lua_setglobal(s, b"cstruct")
        push_userdata(s, 24)
        lib.lua_setglobal(s, b"plain")
        run(s, """
finalized = setmetatable({}, {__gc = function() end})
holder = {inner = setmetatable({}, {__gc = function() end})}
""")
        if hasattr(lib, "lua_setiuservalue"):  # Lua 5.4 and 5.5: two user values
            lib.lua_newuserdatauv.argtypes = [P, C.c_size_t, C.c_int]
            lib.lua_newuserdatauv.restype = P
            lib.lua_setiuservalue.argtypes = [P, C.c_int, C.c_int]
            lib.lua_newuserdatauv(s, 8, 2)
            for n in (1, 2):
                run(s, "uv%d = {}" % n)
                lib.lua_getglobal(s, b"uv%d" % n)
                lib.lua_setiuservalue(s, -2, n)
        elif hasattr(lib, "lua_setuservalue"):  # Lua 5.3
            lib.lua_setuservalue.argtypes = [P, C.c_int]
            push_userdata(s, 8)
            run(s, "uv1 = {}")
            lib.lua_getglobal(s, b"uv1")
            lib.lua_setuservalue(s, -2)
        else:  # LuaJIT: the environment table
            lib.lua_setfenv.argtypes = [P, C.c_int]
            push_userdata(s, 8)
            run(s, "uv1 = {}")
            lib.lua_getglobal(s, b"uv1")
            assert lib.lua_setfenv(s, -2) == 1
        lib.lua_setglobal(s, b"with_values")
        status, snap = snapshot(s)
        assert status == 0, status
        obj = snap.node(pointer_of(s, "csobj"))
        assert snap.nodes[obj]["type"] == LUA_TUSERDATA and snap.nodes[obj]["csobj"] == 42, snap.nodes[obj]
        assert snap.nodes[obj]["flags"] & SNAP_CSHARP_OBJECT and snap.nodes[obj]["size"] == 4
        assert snap.path(obj) == [(SNAP_ROOT, "_G"), (SNAP_VALUE, "csobj")], snap.path(obj)
        # The cache table is a weak-valued table in xLua; here it is strong, so it refers to it too.
        assert any(snap.key(e) == 42 for e in snap.referrers(obj)), snap.referrers(obj)
        st = snap.node(pointer_of(s, "cstruct"))
        assert snap.nodes[st]["flags"] & SNAP_CSHARP_STRUCT and snap.nodes[st]["csobj"] == -1, snap.nodes[st]
        plain = snap.node(pointer_of(s, "plain"))
        assert snap.nodes[plain]["size"] == 24 and not snap.nodes[plain]["flags"] & SNAP_HAS_METATABLE
        for name in ("finalized", "holder.inner"):
            node = snap.node(pointer_of(s, name))
            assert node is not None and snap.nodes[node]["flags"] & SNAP_HAS_FINALIZER, (name, node)
        holder = snap.node(pointer_of(s, "with_values"))
        values = [e for e in snap.edges if e["from"] == holder and e["kind"] in (SNAP_USERVALUE, SNAP_ENVIRONMENT)]
        expected = 2 if hasattr(lib, "lua_setiuservalue") else 1
        assert len(values) == expected and snap.nodes[holder]["count"] == expected, values
        assert snap.nodes[values[0]["to"]]["address"] == pointer_of(s, "uv1")
    finally:
        lib.lua_close(s)


def check_memory_snapshot_functions(state):
    # Upvalues, coroutines (stack, frames, locals) and the registry.
    if not snapshot_built():
        return
    s = fresh_state()
    try:
        run(s, """
local captured = {}
function closure() return captured end
co = coroutine.create(function(arg)
    local inner = {}
    coroutine.yield(inner)
end)
assert(coroutine.resume(co, {}))
fresh_co = coroutine.create(function() end)
""")
        lib.lua_createtable(s, 0, 0)
        ref = lib.luaL_ref(s, REGISTRY)
        status, snap = snapshot(s)
        assert status == 0, status
        fn = snap.node(pointer_of(s, "closure"))
        assert snap.nodes[fn]["type"] == LUA_TFUNCTION and snap.nodes[fn]["count"] >= 1
        assert snap.info(fn).endswith(":3"), snap.info(fn)
        up = snap.node(pointer_of(s, "select(2, debug.getupvalue(closure, 1))"))
        assert snap.path(up)[-1] == (SNAP_UPVALUE, "captured"), snap.path(up)
        co = snap.node(pointer_of(s, "co"))
        assert snap.nodes[co]["type"] == LUA_TTHREAD and snap.info(co) == "suspended", snap.info(co)
        local_edges = [e for e in snap.edges if e["from"] == co and e["kind"] == SNAP_LOCAL]
        names = {snap.key(e).split(" @ ")[0] for e in local_edges}
        assert {"arg", "inner"} <= names, names
        frames = [e for e in snap.edges if e["from"] == co and e["kind"] == SNAP_FRAME]
        assert frames, "no frame of the suspended coroutine"
        fresh = snap.node(pointer_of(s, "fresh_co"))
        # A coroutine that has not started holds its function on its stack.
        assert any(e["kind"] == SNAP_STACK for e in snap.edges if e["from"] == fresh)
        assert snap.info(fresh) == "suspended", snap.info(fresh)
        lib.xlua_rawgeti(s, REGISTRY, ref)
        lib.lua_topointer.argtypes = [P, C.c_int]
        lib.lua_topointer.restype = P
        ref_table = snap.node(lib.lua_topointer(s, -1))
        lib.lua_settop(s, 0)
        assert snap.path(ref_table) == [(SNAP_ROOT, "registry"), (SNAP_VALUE, ref)], snap.path(ref_table)
        current = [i for i, n in enumerate(snap.nodes) if n["flags"] & SNAP_CURRENT_THREAD]
        assert len(current) == 1 and snap.info(current[0]) == "running"
    finally:
        lib.lua_close(s)


def check_memory_snapshot_limits(state):
    # A chain much deeper than the C stack would allow with recursion, and max_objects.
    if not snapshot_built():
        return
    s = fresh_state()
    try:
        run(s, """
chain = {}
local t = chain
for i = 1, 200000 do t.next = {}; t = t.next end
""")
        status, snap = snapshot(s)
        assert status == 0, status
        # Breadth first: the end of the chain is the last table found, 200000 steps below _G.chain.
        last = max(i for i, n in enumerate(snap.nodes) if n["type"] == LUA_TTABLE)
        path = snap.path(last)
        assert len(path) == 200002 and path[1] == (SNAP_VALUE, "chain"), path[:3]
        status, small = snapshot(s, 100)
        assert status == 0 and len(small.nodes) == 100 and small.flags & SNAP_TRUNCATED
    finally:
        lib.lua_close(s)


def check_memory_snapshot_reentrancy(state):
    # https://github.com/Tencent/xLua/issues/1149: a snapshot taken from a C
    # function that Lua called (as a C# callback is), from a finalizer, inside a
    # coroutine and with a debug hook set, runs no hook, finalizer or collector
    # step of its own and leaves the collector and the hook as they were.
    if not snapshot_built():
        return
    s = fresh_state()
    taken = []

    def snap_callback(L):
        taken.append(snapshot(L))
        return 0

    callback = CSFunction(snap_callback)
    try:
        lib.lua_pushcclosure.argtypes = [P, P, C.c_int]
        lib.lua_pushcclosure(s, C.cast(callback, P), 0)
        lib.lua_setglobal(s, b"snap")
        run(s, """
function from_lua()
    local marker, shared = {}, {}
    shared_marker = shared
    snap()
    return marker, shared
end
from_lua()
""")
        status, snap = taken.pop()
        assert status == 0, status
        # Reached from _G and from a local: the path goes through _G, the thread is the last root.
        assert snap.path(snap.node(pointer_of(s, "shared_marker"))) == [(SNAP_ROOT, "_G"), (SNAP_VALUE, "shared_marker")]
        current = [i for i, n in enumerate(snap.nodes) if n["flags"] & SNAP_CURRENT_THREAD][0]
        names = [snap.key(e).split(" @ ")[0] for e in snap.edges if e["from"] == current and e["kind"] == SNAP_LOCAL]
        assert "marker" in names, names
        frames = [snap.key(e) for e in snap.edges if e["from"] == current and e["kind"] == SNAP_FRAME]
        assert any(f.endswith(":5") for f in frames), frames
        # Inside a finalizer, while the collector runs.
        # Lua 5.1 and LuaJIT run __gc for userdata only: newproxy makes one.
        run(s, """
finalizer_runs = 0
local function finalized(fn)
    if newproxy then
        local p = newproxy(true)
        getmetatable(p).__gc = fn
        return p
    end
    return setmetatable({payload = {}}, {__gc = fn})
end
for i = 1, 20 do
    finalized(function(o) finalizer_runs = finalizer_runs + 1; snap() end)
end
collectgarbage()
collectgarbage()
assert(finalizer_runs == 20, finalizer_runs)
assert(collectgarbage("isrunning"))
""")
        assert len(taken) == 20 and all(status == 0 for status, _ in taken), [st for st, _ in taken]
        # In the reader of load: the function that is loading has no upvalues yet.
        run(s, """
local parts, n = {"return ", "1"}, 0
local f = load(function()
    n = n + 1
    if n == 2 then snap() end
    return parts[n]
end)
assert(f() == 1)
""")
        assert taken.pop()[0] == 0
        # The object being finalized is the finalizer's argument, so the walk reaches it.
        assert all(any(e["kind"] == SNAP_LOCAL and snap.key(e).startswith("o @") for e in snap.edges)
                   for _, snap in taken)
        taken.clear()
        # Inside a coroutine: that thread is the current one, the main thread is "normal".
        run(s, """
co = coroutine.wrap(function() local in_co = {} snap() return in_co end)
co()
""")
        status, snap = taken.pop()
        assert status == 0
        current = [i for i, n in enumerate(snap.nodes) if n["flags"] & SNAP_CURRENT_THREAD]
        assert len(current) == 1 and any(e["kind"] == SNAP_ROOT and snap.key(e) == "thread"
                                         for e in snap.referrers(current[0])), snap.referrers(current[0])
        if snap.lua_version >= 502:  # Lua 5.1 and LuaJIT keep no main thread in the registry
            assert any(snap.info(i) == "normal" for i, n in enumerate(snap.nodes) if n["type"] == LUA_TTHREAD)
        # A hook stays set and is not called by the snapshot; a stopped collector stays stopped.
        run(s, """
hook_calls = 0
debug.sethook(function() hook_calls = hook_calls + 1 end, "cr")
""")
        # Each read counts its own call and return, so compare with two reads in a row.
        first = run_value(s, "hook_calls")
        baseline = run_value(s, "hook_calls") - first
        before = run_value(s, "hook_calls")
        assert snapshot(s)[0] == 0
        assert run_value(s, "hook_calls") - before == baseline, "the snapshot ran the hook"
        push_results(s, "return debug.gethook() ~= nil", 1)
        assert lib.lua_toboolean(s, -1), "the snapshot removed the hook"
        lib.lua_settop(s, 0)
        run(s, "debug.sethook(); collectgarbage('stop')")
        assert snapshot(s)[0] == 0
        assert not global_flag(s, "collectgarbage('isrunning')"), "the snapshot restarted a stopped collector"
        assert not snapshot(s)[1].flags & SNAP_GC_WAS_RUNNING
        run(s, "collectgarbage('restart')")
    finally:
        lib.lua_close(s)


def run_value(state, expression):
    push_results(state, "return " + expression, 1)
    value = lib.xlua_tointeger(state, -1)
    lib.lua_settop(state, -2)
    return value


def check_memory_snapshot_core_limit(state):
    # A core state with LuaOptions.MemoryLimit (xlua_core.c): a snapshot from a C#
    # function, where the allocator grants overdrafts, is a protected entry, so the
    # walk's allocations over the limit are refused and it returns status 3; no
    # overdraft is left for the trampoline to raise as a memory error afterwards.
    if not snapshot_built() or is_luajit(state):
        return
    lib.xlua_push_csharp_function.argtypes = [P, P, C.c_int]
    lib.xlua_core_set_memory_limit.argtypes = [P, C.c_int64]
    lib.xlua_core_set_memory_limit.restype = C.c_int
    lib.xlua_core_close.argtypes = [P]
    L, status = core_newstate()
    assert L and status == 0
    results = []

    def snap_in_csharp(state_):
        results.append(snapshot(state_)[0])
        return 0

    callback = CSFunction(snap_in_csharp)
    try:
        lib.luaopen_xlua(L)
        lib.xlua_push_csharp_function(L, C.cast(callback, P), 0)
        lib.lua_setglobal(L, b"snap_in_csharp")
        run(L, "big = {} for i = 1, 20000 do big[i] = {} end collectgarbage()")
        found, stats = core_stats(L)
        assert found == 1
        # Room for a few small allocations, not for the walk's queue of 20000 entries.
        assert lib.xlua_core_set_memory_limit(L, stats.memory_used + 4096) == 1
        run(L, "snap_in_csharp()")
        assert results == [3], results
        found, after = core_stats(L)
        assert after.overdrafts == stats.overdrafts and after.refusals > stats.refusals, (after.overdrafts, after.refusals)
        assert lib.xlua_core_set_memory_limit(L, 0) == 1
        run(L, "snap_in_csharp()")
        assert results == [3, 0], results
    finally:
        lib.xlua_core_close(L)


def check_memory_snapshot_out_of_memory(state):
    # A Lua allocation that fails during the walk is a status code, not a Lua
    # error through the caller, and leaves a usable state.
    if not snapshot_built():
        return
    # The state's own allocator, wrapped so that growths fail on demand. Until
    # 2026-10-28 the test made the state with lua_newstate and the C runtime's
    # realloc, which LuaJIT refused under sanitize.sh: the preloaded ASan
    # realloc returns addresses above 2^47, where a GC64 lua_newstate places no
    # state (checkptrGC in lj_state.c). LuaJIT's own allocator maps its memory
    # below that, and wrapping it keeps every block where the runtime wants it.
    Alloc = C.CFUNCTYPE(P, P, P, C.c_size_t, C.c_size_t)
    lib.lua_getallocf.argtypes = [P, C.POINTER(P)]
    lib.lua_getallocf.restype = P
    lib.lua_setallocf.argtypes = [P, P, P]
    s = lib.luaL_newstate()
    assert s
    own_ud = P()
    own = Alloc(lib.lua_getallocf(s, C.byref(own_ud)))
    fail = [False]

    def alloc(ud, ptr, osize, nsize):
        if fail[0] and nsize > (osize if ptr else 0):
            return None
        return own(own_ud, ptr, osize, nsize)

    allocator = Alloc(alloc)
    lib.lua_setallocf(s, C.cast(allocator, P), None)
    try:
        lib.luaopen_xlua(s)
        run(s, "big = {} for i = 1, 1000 do big[i] = {} end")
        fail[0] = True
        status, snap = snapshot(s)
        fail[0] = False
        assert status == 3 and snap is None, status
        assert global_flag(s, "collectgarbage('isrunning')")
        run(s, "big[1001] = {}")
        status, snap = snapshot(s)
        assert status == 0 and snap.node(pointer_of(s, "big[1001]")) is not None
    finally:
        lib.lua_close(s)


class CoreConfig(C.Structure):  # xlua_core_config in build/xlua_core.h
    _fields_ = [("memory_limit", C.c_int64), ("seed", C.c_uint32), ("has_seed", C.c_int32),
                ("libs", C.c_int32), ("sandbox", C.c_int32)]


class CoreStats(C.Structure):  # xlua_core_stats in build/xlua_core.h
    _fields_ = [(n, C.c_int64) for n in ("memory_used", "memory_peak", "memory_limit", "refusals", "overdrafts",
                                         "host_oom", "instructions", "stop_reason", "instruction_limit",
                                         "time_limit_ns")]


XLUA_ERRMEM, XLUA_ERRCONFIG = 4, 23


def core_newstate(limit=0, seed=None):
    """xlua_core_newstate; returns (state or None, status)."""
    lib.xlua_core_newstate.argtypes = [C.POINTER(CoreConfig), C.POINTER(C.c_int32)]
    lib.xlua_core_newstate.restype = P
    cfg = CoreConfig(limit, seed or 0, int(seed is not None), 0, 0)
    status = C.c_int32(-1)
    return lib.xlua_core_newstate(C.byref(cfg), C.byref(status)), status.value


def core_stats(L):
    lib.xlua_core_get_stats.argtypes = [P, C.POINTER(CoreStats)]
    lib.xlua_core_get_stats.restype = C.c_int
    stats = CoreStats()
    return lib.xlua_core_get_stats(L, C.byref(stats)), stats


def lua_version(state):
    push_results(state, "return _VERSION", 1)
    v = lib.lua_tolstring(state, -1, None).decode()
    lib.lua_settop(state, 0)
    return v


def check_core_state(state):
    # The core layer (build/xlua_core.c): xlua_core_newstate with the limited
    # allocator and the hash seed, the overdraft rule in the C# function
    # trampolines and the statistics. The managed side of the same rules is in
    # luaCallCsCoverage.lua (CaseLuaOptions*).
    lib.xlua_core_version.restype = C.c_int
    assert lib.xlua_core_version() == 6
    # What the library contains, which the errors of the C# side name.
    lib.xlua_build_info.restype = C.c_char_p
    info = lib.xlua_build_info().decode()
    runtime, *options = info.split(",")
    options = dict(o.split("=") for o in options)
    print("build info:", info)
    assert runtime.startswith(("Lua 5.", "LuaJIT 2.1")) and options["preset"] in ("legacy", "minimal"), info
    for name, script in [("dofile", "return dofile"), ("loadlib", "return package.loadlib"), ("os_full", "return os.getenv"),
                         ("luasocket", "return package.preload['socket.core']"), ("mime", "return package.preload['mime.core']")]:
        push_results(state, script, 1)
        assert (options[name] == "on") == (lib.lua_type(state, -1) == 6), (name, info)
        lib.lua_settop(state, 0)
    lib.xlua_core_close.argtypes = [P]
    lib.luaL_openlibs.argtypes = [P]
    # CMake XLUA_SMALL_BLOCKS: the pool's numbers in Lua (Test/Native/small_blocks_check.py tests the pool).
    lib.luaopen_xlua.argtypes = [P]
    lib.luaopen_xlua(state)
    lib.lua_settop(state, 0)
    if "small_blocks" in options and any(hasattr(lib, f) for f in ("__asan_init", "__tsan_init")):
        # With these sanitizers the option takes malloc, so that they see each block.
        push_results(state, "assert(select('#', xlua.small_blocks()) == 0) return true", 1)
    elif "small_blocks" in options:
        push_results(state, """local held, live = xlua.small_blocks() local t = {} for i = 1, 10000 do t[i] = {i, i} end
            local held2, live2 = xlua.small_blocks() assert(live > 0 and live <= held and live2 >= live + 640000 and held2 >= live2) return true""", 1)
        # A state with limits, as LuaScript's: malloc through the allocator that counts.
        limited, _ = core_newstate(limit=1 << 26)
        lib.luaL_openlibs(limited)
        lib.luaopen_xlua(limited)
        push_results(limited, "assert(select('#', xlua.small_blocks()) == 0) return true", 1)
        lib.xlua_core_close(limited)
    else:
        push_results(state, "assert(xlua.small_blocks == nil) return true", 1)
    lib.lua_settop(state, 0)
    lib.xlua_core_set_memory_limit.argtypes = [P, C.c_int64]
    lib.xlua_core_set_memory_limit.restype = C.c_int
    # A state that luaL_newstate created has no core state.
    found, stats = core_stats(state)
    assert found == 0 and stats.memory_used == 0
    assert lib.xlua_core_set_memory_limit(state, 1 << 20) == 0
    version = "LuaJIT" if is_luajit(state) else lua_version(state)
    if version == "LuaJIT":
        # LuaJIT keeps its own allocator: no limit and no seed, but a plain state.
        assert core_newstate(limit=1 << 20) == (None, XLUA_ERRCONFIG)
        assert core_newstate(seed=1) == (None, XLUA_ERRCONFIG)
        L, status = core_newstate()
        assert L and status == 0
        assert core_stats(L)[0] == 0 and lib.xlua_core_set_memory_limit(L, 1) == 0
        lib.xlua_core_close(L)
        return
    if version == "Lua 5.3":
        assert core_newstate(seed=1) == (None, XLUA_ERRCONFIG)
    # A limit below the core struct itself, then one below the first block of lua_newstate.
    assert core_newstate(limit=1) == (None, XLUA_ERRMEM)
    assert core_newstate(limit=600) == (None, XLUA_ERRMEM)

    L, status = core_newstate()
    assert L and status == 0
    try:
        lib.luaL_openlibs(L)
        found, stats = core_stats(L)
        assert found == 1 and stats.memory_limit == 0 and 0 < stats.memory_used <= stats.memory_peak
        base = stats.memory_used
        # A refused growth is Lua's memory error, which pcall catches; the state stays usable.
        assert lib.xlua_core_set_memory_limit(L, base + 256 * 1024) == 1
        run(L, """
local t = {}
local ok, err = pcall(function() for i = 1, 1e7 do t[i] = ('x'):rep(64) .. i end end)
assert(not ok and err == 'not enough memory', tostring(err))
t = nil
collectgarbage()
assert(#('y'):rep(1000) == 1000)
""")
        found, stats = core_stats(L)
        assert stats.refusals > 0 and stats.memory_peak <= base + 256 * 1024, (stats.refusals, stats.memory_peak)
        # A limit below the current use: the next growth fails, shrinking and freeing still work.
        assert lib.xlua_core_set_memory_limit(L, 1024) == 1
        assert lib.luaL_loadstring(L, b"return {1, 2, 3}") == 4  # LUA_ERRMEM from the parser
        lib.lua_settop(L, 0)
        assert lib.xlua_core_set_memory_limit(L, 0) == 1
        run(L, "collectgarbage()")

        # Overdraft: a C# function's own allocations are granted over the limit,
        # and the trampoline raises the memory error after it returns.
        for name, args, res in [("xlua_push_csharp_function", [P, P, C.c_int], None),
                                ("xlua_csharp_str_error", [P, C.c_char_p], C.c_int),
                                ("lua_getglobal", [P, C.c_char_p], C.c_int)]:
            getattr(lib, name).argtypes = args
            getattr(lib, name).restype = res
        big = b"z" * (512 * 1024)

        def push_big(state_):
            lib.lua_pushstring(state_, big)
            return 1

        def push_big_and_fail(state_):
            lib.lua_pushstring(state_, big)
            return lib.xlua_csharp_str_error(state_, b"also a C# error")

        def small(state_):
            lib.xlua_pushinteger(state_, 7)
            return 1

        def nested(state_):
            # C# calling Lua without a protected entry (lua_callk): push_big's
            # overdraft cannot raise while this frame is on the stack; it is
            # checked again when nested returns.
            lib.lua_getglobal(state_, b"call_big")
            if hasattr(lib, "lua_callk"):
                lib.lua_callk.argtypes = [P, C.c_int, C.c_int, P, P]
                lib.lua_callk(state_, 0, 0, None, None)
            lib.xlua_pushinteger(state_, 1)
            return 1

        def tiny(state_):
            lib.lua_pushstring(state_, b"a new tiny string")
            return 1

        def unlimit(state_):
            # The limit is removed while the overdraft is pending: nothing to raise.
            lib.lua_pushstring(state_, big)
            lib.xlua_core_set_memory_limit(state_, 0)
            return 1

        callbacks = [CSFunction(f) for f in (push_big, push_big_and_fail, small, nested, tiny, unlimit)]
        for name, fn in zip([b"push_big", b"push_big_and_fail", b"small", b"nested", b"tiny", b"unlimit"], callbacks):
            lib.xlua_push_csharp_function(L, C.cast(fn, P), 0)
            lib.lua_setglobal(L, name)
        run(L, "collectgarbage()")
        found, stats = core_stats(L)
        assert lib.xlua_core_set_memory_limit(L, stats.memory_used + 64 * 1024) == 1
        run(L, """
local function nomem(f)
    local ok, err = pcall(f)
    assert(not ok and err == 'not enough memory', tostring(err))
end
nomem(push_big)
-- The big string is garbage now, but the state is over the limit until a
-- collection: the next overdraft collects before it decides to raise.
assert(tiny() == 'a new tiny string')
nomem(push_big_and_fail)
assert(small() == 7)       -- no overdraft left, and the error flag was reset
-- nested: push_big's overdraft cannot raise inside it (a C# frame is still
-- on the stack); when nested returns, its string is garbage and the
-- collection brings the state back under the limit.
function call_big() local s = push_big() end
assert(nested() == 1)
assert(small() == 7)
""")
        found, stats = core_stats(L)
        assert stats.overdrafts >= 3, stats.overdrafts
        limit = stats.memory_limit
        run(L, "assert(#unlimit() == 512 * 1024)")
        found, stats = core_stats(L)
        assert stats.memory_limit == 0
        run(L, "collectgarbage()")
        assert lib.xlua_core_set_memory_limit(L, limit) == 1

        # The error handler gets a reserve above the limit for its traceback.
        lib.errorfunc.argtypes = [P]
        run(L, "collectgarbage()")
        found, stats = core_stats(L)
        assert lib.xlua_core_set_memory_limit(L, stats.memory_used + 32 * 1024) == 1
        lib.get_error_func_ref.argtypes = [P]
        handler = lib.get_error_func_ref(L)
        lib.xlua_rawgeti(L, REGISTRY, handler)
        # A linked list fills the state up to the limit in small steps and stays
        # reachable; error(msg, 0) itself allocates nothing.
        assert lib.luaL_loadstring(L, b"""
local msg, head = 'boom at the limit', nil
pcall(function() while true do head = {head} end end)
error(msg, 0)
""") == 0
        assert lib.lua_pcall(L, 0, 0, 1) == LUA_ERRRUN
        message = lib.lua_tolstring(L, -1, None).decode()
        assert "boom at the limit" in message and "stack traceback" in message, message
        lib.lua_settop(L, 0)
        assert lib.xlua_core_set_memory_limit(L, 0) == 1
        run(L, "push_big, push_big_and_fail, small, nested, call_big, tiny, unlimit = nil collectgarbage()")
        del callbacks
    finally:
        lib.xlua_core_close(L)

    # The hash seed (Lua 5.4 through the luaconf.h hook, 5.5 through lua_newstate):
    # the same seed gives the same pairs order, other seeds another one.
    if version != "Lua 5.3":
        orders = {}
        for seed in (42, 42, 43, None):
            L, status = core_newstate(seed=seed)
            assert L and status == 0
            lib.luaL_openlibs(L)
            push_results(L, """
local t = {}
for i = 1, 64 do t['key' .. i] = i end
local keys = {}
for k in pairs(t) do keys[#keys + 1] = k end
return table.concat(keys, ',')
""", 1)
            orders.setdefault(seed, []).append(lib.lua_tolstring(L, -1, None))
            lib.xlua_core_close(L)
        assert orders[42][0] == orders[42][1]
        assert orders[42][0] != orders[43][0]


def check_core_host_oom(state):
    # The C library's own failure (xlua_core_alloc counts it as host_oom):
    # Linux only, with an address-space limit; ASan reserves too much address space for that.
    if not sys.platform.startswith("linux") or "asan" in os.environ.get("LD_PRELOAD", "") or is_luajit(state):
        print("core_host_oom: skipped (needs Linux without ASan, PUC Lua)")
        return
    import resource
    L, status = core_newstate()
    assert L and status == 0
    lib.luaL_openlibs.argtypes = [P]
    lib.luaL_openlibs(L)
    soft, hard = resource.getrlimit(resource.RLIMIT_AS)
    vm = int(next(line for line in open("/proc/self/status") if line.startswith("VmSize:")).split()[1]) * 1024
    try:
        resource.setrlimit(resource.RLIMIT_AS, (vm + (256 << 20), hard))
        run(L, """
-- Lua 5.3's buffer says "not enough memory for buffer allocation".
local ok, err = pcall(string.rep, 'x', 1 << 30)
assert(not ok and tostring(err):find('not enough memory', 1, true), tostring(err))
""")
    finally:
        resource.setrlimit(resource.RLIMIT_AS, (soft, hard))
    found, stats = core_stats(L)
    assert stats.host_oom >= 1, stats.host_oom
    lib.xlua_core_close(L)


XLUA_LIMIT_INSTR, XLUA_LIMIT_TIME, XLUA_INTERRUPTED = 10, 11, 12
CLOCK_CHECK, SMALL_SLICES = 1, 2


def check_memory_snapshot_instruction_limit(state):
    # A snapshot removes the hook for its walk and installs it again, which
    # starts a full count slice (lua_sethook). The slice that was running must
    # go on where it was: a script that has a snapshot taken more often than
    # once per slice would otherwise never reach its count hook, so the
    # instruction limit (and the time limit) would not stop it.
    if not snapshot_built() or is_luajit(state):
        return
    lib.xlua_push_csharp_function.argtypes = [P, P, C.c_int]
    lib.xlua_core_set_limits.argtypes = [P, C.c_int64, C.c_int64, C.c_int32]
    lib.xlua_core_set_limits.restype = C.c_int
    lib.xlua_core_close.argtypes = [P]
    L, status = core_newstate()
    assert L and status == 0
    results = []

    def snap_in_csharp(state_):
        results.append(snapshot(state_)[0])
        return 0

    callback = CSFunction(snap_in_csharp)
    try:
        if not lib.xlua_core_set_limits(L, 100000, 0, 2):  # 2: small slices
            print("memory_snapshot_instruction_limit: no limits on this runtime")
            return
        lib.luaopen_xlua(L)
        lib.xlua_push_csharp_function(L, C.cast(callback, P), 0)
        lib.lua_setglobal(L, b"snap_in_csharp")
        assert lib.luaL_loadstring(L, b"for i = 1, 400000 do if i % 100 == 0 then snap_in_csharp() end end") == 0
        status = lib.lua_pcall(L, 0, 0, 0)
        message = (lib.lua_tolstring(L, -1, None) or b"").decode() if status != 0 else ""
        lib.lua_settop(L, 0)
        assert status != 0 and "instruction limit exceeded" in message, \
            "a loop that takes a snapshot every 100 iterations ran past its instruction limit: %r %r" % (status, message)
        assert results and set(results) == {0}, set(results)
        assert core_stats(L)[1].instructions >= 100000, core_stats(L)[1].instructions
    finally:
        lib.xlua_core_close(L)


def check_core_limits(state):
    # Instruction and time limits of core states (build/xlua_core.c,
    # core-luascript.md sections 3.5, 3.6 and 3.11): the budget hook, the stop
    # hook, the coroutine switches, Interrupt, the watchdog entry point, the C
    # budget of the string and table libraries, and the profiler on the same
    # hook. Lua 5.4 and 5.5; Lua 5.3 and LuaJIT have no limits.
    import threading
    import time
    for name, args, res in [("xlua_core_set_limits", [P, C.c_int64, C.c_int64, C.c_int32], C.c_int),
                            ("xlua_core_interrupt", [P], C.c_int), ("xlua_core_watch", [P], C.c_int64),
                            ("xlua_core_set_memory_limit", [P, C.c_int64], C.c_int),
                            ("xlua_push_csharp_function", [P, P, C.c_int], None),
                            ("lua_pushvalue", [P, C.c_int], None)]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = res
    lib.xlua_core_close.argtypes = [P]
    assert lib.xlua_core_set_limits(state, 1000, 0, 0) == 0  # no core state
    assert lib.xlua_core_interrupt(state) == 0 and lib.xlua_core_watch(state) == -1
    L, status = core_newstate()
    assert L and status == 0
    supported = lib.xlua_core_set_limits(L, 0, 0, 0)
    if not supported:
        assert lib.xlua_core_interrupt(L) == 0 and lib.xlua_core_watch(L) == -1
        lib.xlua_core_close(L)
        print("core_limits: no limits on this runtime")
        return
    # The first call of a state on a full stack and with a memory limit that refuses it.
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    import core_regression
    core_regression.check_set_limits_first_call(lib, lambda: core_newstate()[0], lib.xlua_core_close)
    lib.luaopen_xlua(L)
    lib.get_error_func_ref.argtypes = [P]
    handler = lib.get_error_func_ref(L)

    def call(code, instructions=0, time_ns=0, flags=0, msgh=False):
        """Runs code as one outermost call; returns (status, message, stats)."""
        if os.environ.get("XLUA_NR_VERBOSE"):
            print("core_limits:", code[:70].replace("\n", " "), instructions, time_ns, flags, flush=True)
        assert lib.xlua_core_set_limits(L, instructions, time_ns, flags) == 1
        base = 0
        if msgh:
            lib.xlua_rawgeti(L, REGISTRY, handler)
            base = 1
        assert lib.luaL_loadstring(L, code.encode()) == 0, lib.lua_tolstring(L, -1, None)
        status = lib.lua_pcall(L, 0, 1, base)
        message = lib.lua_tolstring(L, -1, None)
        lib.lua_settop(L, 0)
        return status, (message or b"").decode(), core_stats(L)[1]

    def stopped(code, reason, **kw):
        status, message, stats = call(code, **kw)
        text = {XLUA_LIMIT_INSTR: "instruction limit exceeded", XLUA_LIMIT_TIME: "time limit exceeded",
                XLUA_INTERRUPTED: "interrupted"}[reason]
        assert status != 0 and stats.stop_reason == reason, (code, status, message, stats.stop_reason)
        return status, message, stats

    # The budget: a plain loop, a loop that swallows the error with pcall, a
    # Lua message handler, a __close handler, and work spread over coroutines.
    status, message, stats = stopped("while true do end", XLUA_LIMIT_INSTR, instructions=100000)
    assert "instruction limit exceeded" in message and stats.instructions >= 100000, (message, stats.instructions)
    stopped("while true do pcall(function() while true do end end) end", XLUA_LIMIT_INSTR, instructions=50000)
    stopped("xpcall(function() while true do end end, function(m) while true do end end)", XLUA_LIMIT_INSTR,
            instructions=50000)
    stopped("do local x <close> = setmetatable({}, {__close = function() while true do end end})"
            " while true do end end", XLUA_LIMIT_INSTR, instructions=50000)
    stopped("for i = 1, 1e9 do coroutine.wrap(function() for j = 1, 10 do end end)() end", XLUA_LIMIT_INSTR,
            instructions=200000)
    stopped("local co = coroutine.create(function() while true do end end) coroutine.resume(co)"
            " while true do end", XLUA_LIMIT_INSTR, instructions=200000)
    # The count is exact and the same with small slices and across coroutines.
    work = ("local s = 0 for i = 1, 500 do s = s + i end"
            " local co = coroutine.wrap(function() for i = 1, 300 do coroutine.yield(i) end end)"
            " for i = 1, 300 do s = s + co() end"
            " local c2 = coroutine.create(function() coroutine.yield(1) end)"
            " coroutine.resume(c2) coroutine.close(c2) return s")
    counts = set()
    for flags in (0, 0, SMALL_SLICES):
        status, message, stats = call(work, instructions=10 ** 9, flags=flags)
        assert status == 0 and stats.stop_reason == 0, message
        counts.add(stats.instructions)
    assert len(counts) == 1 and next(iter(counts)) > 1000, counts
    # A budget larger than a slice.
    status, message, stats = call(work, instructions=(1 << 31) + 7)
    assert status == 0 and stats.instructions in counts, stats.instructions
    # coroutine.close on the running, a normal and a non-coroutine value raises as upstream.
    status, message, stats = call("local ok, e = pcall(coroutine.close, coroutine.running()) assert(not ok)"
                                  " ok = pcall(coroutine.close, 1) assert(not ok)"
                                  " local outer = coroutine.wrap(function() local inner = coroutine.running()"
                                  " coroutine.wrap(function() assert(not pcall(coroutine.close, inner)) end)() end)"
                                  " outer() local ok2 = pcall(coroutine.resume, 1) assert(not ok2)",
                                  instructions=10 ** 7)
    assert status == 0, message
    # An error inside a wrapped coroutine closes it and reaches the caller.
    status, message, stats = call("local f = coroutine.wrap(function() local x <close> = setmetatable({}, "
                                  "{__close = function() closed = true end}) error('inner') end)"
                                  " local ok, e = pcall(f) assert(not ok and closed and e:find('inner'))",
                                  instructions=10 ** 7)
    assert status == 0, message
    # A coroutine suspended with a slice of an earlier call, resumed when no limit is set.
    status, message, stats = call("stale = coroutine.create(function() while true do"
                                  " for i = 1, 2000 do end coroutine.yield() end end) coroutine.resume(stale)",
                                  instructions=10 ** 7, flags=SMALL_SLICES)
    assert status == 0, message
    status, message, stats = call("for i = 1, 5 do assert(coroutine.resume(stale)) end stale = nil")
    assert status == 0 and stats.stop_reason == 0, message
    # The message handler still builds its traceback after a stop, unless it runs Lua code itself.
    status, message, stats = stopped("while true do end", XLUA_LIMIT_INSTR, instructions=50000, msgh=True)
    assert "instruction limit exceeded" in message and "stack traceback" in message, message
    status, message, stats = stopped("debug.traceback = function() while true do end end while true do end",
                                     XLUA_LIMIT_INSTR, instructions=50000, msgh=True)
    run(L, "debug.traceback = require('debug').traceback")

    # Interrupt from a C function (as C# would), and the statistics of the running call.
    def interrupt(state_):
        assert lib.xlua_core_interrupt(state_) == 1
        assert lib.xlua_core_interrupt(state_) == 0  # already stopped
        found, stats_ = core_stats(state_)
        assert stats_.stop_reason == XLUA_INTERRUPTED
        assert lib.xlua_core_watch(state_) == -1  # stopped already
        return 0

    def watch(state_):
        left = lib.xlua_core_watch(state_)
        assert left > 0, left
        lib.xlua_pushinteger(state_, 1)
        return 1

    callbacks = [CSFunction(interrupt), CSFunction(watch)]
    for name, fn in zip([b"interrupt", b"watch"], callbacks):
        lib.xlua_push_csharp_function(L, C.cast(fn, P), 0)
        lib.lua_setglobal(L, name)
    assert lib.xlua_core_interrupt(L) == 0  # nothing runs
    stopped("interrupt() while true do end", XLUA_INTERRUPTED, instructions=10 ** 9)
    stopped("interrupt() local x = 1", XLUA_INTERRUPTED, time_ns=10 ** 10)
    status, message, stats = call("assert(watch() == 1)", time_ns=10 ** 10)
    assert status == 0, message

    # The time limit: the clock check of the hook (WebGL), with and without an
    # instruction limit, and the watchdog from another thread.
    stopped("while true do end", XLUA_LIMIT_TIME, time_ns=20 * 10 ** 6, flags=CLOCK_CHECK)
    stopped("while true do end", XLUA_LIMIT_TIME, instructions=10 ** 12, time_ns=20 * 10 ** 6, flags=CLOCK_CHECK)
    stopped("while true do end", XLUA_LIMIT_TIME, instructions=10 ** 12, time_ns=20 * 10 ** 6)
    done = threading.Event()

    def watchdog():
        # No sleep: the owner thread also meets the lock taken (LOCK_CONTENTION).
        while not done.is_set():
            lib.xlua_core_watch(L)

    thread = threading.Thread(target=watchdog)
    thread.start()
    try:
        stopped("while true do end", XLUA_LIMIT_TIME, time_ns=20 * 10 ** 6)
        stopped("coroutine.wrap(function() while true do end end)()", XLUA_LIMIT_TIME, time_ns=20 * 10 ** 6)
        stopped(core_regression.LOCK_CONTENTION.decode(), XLUA_LIMIT_TIME, time_ns=200 * 10 ** 6)
        stopped("local s = ('a'):rep(1e5) s:find('.-.-.-.-b')", XLUA_LIMIT_TIME, time_ns=50 * 10 ** 6)
        for _ in range(200):  # back-to-back short calls under a tiny limit are never hit by a stale deadline
            status, message, stats = call("return 1", time_ns=50 * 10 ** 6)
            assert status == 0, message
    finally:
        done.set()
        thread.join()

    # The C budget: patterns, plain find and table.move stop within the
    # instruction limit, and results are unchanged.
    stopped("local s = ('a'):rep(1e5) s:find('.-.-.-.-b')", XLUA_LIMIT_INSTR, instructions=10 ** 6)
    stopped("local s = ('a'):rep(1e5) for _ in s:gmatch('.-.-.-.-b') do end", XLUA_LIMIT_INSTR, instructions=10 ** 6)
    stopped("local s = ('a'):rep(1e5) s:gsub('.-.-.-.-b', '')", XLUA_LIMIT_INSTR, instructions=10 ** 6)
    stopped("local s = ('a'):rep(1e6) s:find(('a'):rep(5e5) .. 'b', 1, true)", XLUA_LIMIT_INSTR, instructions=10 ** 6)
    stopped("table.move({}, 1, 1 << 62, 2)", XLUA_LIMIT_INSTR, instructions=10 ** 6)
    stopped("table.move({}, 1, 1 << 40, 2, {})", XLUA_LIMIT_INSTR, instructions=10 ** 6)
    status, message, stats = call("local s = ('ab'):rep(5000) assert(select(2, s:gsub('a(b)', '%1')) == 5000)"
                                  " assert(s:find(('ab'):rep(4000) .. 'x', 1, true) == nil)"
                                  " local t = table.move({1, 2, 3}, 1, 3, 2) assert(t[4] == 3)"
                                  " assert(#table.move({}, 1, 10000, 1, {}) == 0)", instructions=10 ** 8)
    assert status == 0, message
    # A C budget charge that the slice covers, and the stop seen by the C budget.
    # (about 5,000 match steps: one charge of 4,096 comes out of the thread's slice)
    status, message, stats = call("local s = ('a'):rep(100) assert(s:find('.-b') == nil)", instructions=6000)
    assert status == 0, message
    stopped("interrupt() local s = ('a'):rep(1e5) s:find('.-.-.-.-b')", XLUA_INTERRUPTED, time_ns=10 ** 10)

    # The profiler shares the hook: it sees calls and C# returns, and the limit still applies.
    status, message, stats = call("""
local events = 0
xlua.sethook(function(event, name) events = events + 1 end)
local function f() return 1 end
for i = 1, 10 do f() end
assert(watch() == 1)
xlua.sethook(nil)
assert(events > 10, events)""", instructions=10 ** 7, time_ns=10 ** 10)
    assert status == 0, message
    # A profiler function that raises keeps the profiler on core's hook as well.
    status, message, stats = call("""
local armed, events = false, 0
xlua.sethook(function(event)
    if armed and event == "call" then armed = false error("profiler failed") end
    events = events + 1
end)
local function f() return 1 end
local ok, err = pcall(function() armed = true f() end)
assert(not ok and err:find("profiler failed", 1, true), tostring(err))
local before = events
for i = 1, 5 do f() end
xlua.sethook(nil)
assert(events - before >= 10, events - before)""", instructions=10 ** 7)
    assert status == 0, message
    stopped("xlua.sethook(function() end) while true do end", XLUA_LIMIT_INSTR, instructions=10 ** 5)
    run(L, "xlua.sethook(nil)")
    # A coroutine armed for the profiler during a limited call keeps call events
    # after the profiler is gone; core's hook ignores them.
    status, message, stats = call("xlua.sethook(function() end) prof_co = coroutine.wrap(function()"
                                  " while true do coroutine.yield() end end) prof_co() xlua.sethook(nil)",
                                  instructions=10 ** 7)
    assert status == 0, message
    assert call("for i = 1, 3 do prof_co() end prof_co = nil")[0] == 0

    # The edges of the switches (Lua's own coroutine code): too many arguments
    # and results, errors in wrapped coroutines (a table and a memory error),
    # closing a finished coroutine.
    status, message, stats = call("""
local t = {} for i = 1, 600000 do t[i] = i end
local co = coroutine.create(function(...) coroutine.yield() end)
assert(coroutine.resume(co, table.unpack(t)))
local ok, err = coroutine.resume(co, table.unpack(t))
assert(not ok and err == 'too many arguments to resume', err)
local w = coroutine.wrap(function(...) coroutine.yield() end)
w(table.unpack(t))
assert(not pcall(w, table.unpack(t)))
local co2 = coroutine.create(function() coroutine.yield(table.unpack(t)) end)
local function g(...) return coroutine.resume(co2) end
local ok2, err2 = g(table.unpack(t))
assert(not ok2 and err2 == 'too many results to resume', err2)
local wd = coroutine.wrap(function() end) wd() assert(not pcall(wd))  -- dead: its status stays OK
local w2 = coroutine.wrap(function() error({}) end)
local ok3, e3 = pcall(w2) assert(not ok3 and type(e3) == 'table')
local done = coroutine.create(function() end) coroutine.resume(done)
assert(coroutine.close(done))
""", instructions=10 ** 9)
    assert status == 0, message
    found, stats = core_stats(L)
    assert lib.xlua_core_set_memory_limit(L, stats.memory_used + 256 * 1024) == 1
    status, message, stats = call("local w = coroutine.wrap(function() local t = {} while true do t[#t + 1] = {} end end)"
                                  " local ok, e = pcall(w) assert(not ok and e == 'not enough memory', e)"
                                  " collectgarbage()", instructions=10 ** 9)
    assert status == 0, message
    assert lib.xlua_core_set_memory_limit(L, 0) == 1

    # The C budget outside a limited call (a plain state and no limits set),
    # with a budget beyond one slice, with a foreign hook, and seeing a stop
    # that another thread set while the pattern runs.
    run(state, "assert(('a'):rep(3000):find('.-b') == nil)")
    assert call("assert(('a'):rep(3000):find('.-b') == nil)")[0] == 0
    stopped("debug.sethook(function() end, '', 1000000000) local s = ('a'):rep(1e5) s:find('.-.-.-.-b')",
            XLUA_LIMIT_INSTR, instructions=10 ** 6)
    run(L, "debug.sethook()")
    def stop_later():
        time.sleep(0.05)
        lib.xlua_core_interrupt(L)
    thread = threading.Thread(target=stop_later)
    thread.start()
    stopped("local s = ('a'):rep(1e5) s:find('.-.-.-.-b')", XLUA_INTERRUPTED, instructions=10 ** 15)
    thread.join()
    # A coroutine resumed by C code (lua_resume, not coroutine.resume) runs
    # with the hook it inherited; core's hook disarms it.
    lib.lua_newthread.argtypes = [P]
    lib.lua_newthread.restype = P
    lib.lua_resume.argtypes = [P, P, C.c_int, C.POINTER(C.c_int)]
    lib.lua_getglobal.argtypes = [P, C.c_char_p]  # also when this check runs alone

    def c_resume(state_):
        co = lib.lua_newthread(state_)
        lib.lua_getglobal(co, b"spin")
        nres = C.c_int()
        assert lib.lua_resume(co, state_, 0, C.byref(nres)) == 0
        lib.lua_settop(state_, 0)
        lib.xlua_pushinteger(state_, 1)
        return 1

    def stats_now(state_):
        found_, stats_ = core_stats(state_)
        assert found_ == 1 and stats_.stop_reason == 0
        assert lib.xlua_core_watch(state_) == -1  # no deadline
        lib.xlua_pushinteger(state_, 1)
        return 1

    more = [CSFunction(c_resume), CSFunction(stats_now)]
    for name, fn in zip([b"c_resume", b"stats_now"], more):
        lib.xlua_push_csharp_function(L, C.cast(fn, P), 0)
        lib.lua_setglobal(L, name)
    run(L, "function spin() for i = 1, 5000 do end end")
    status, message, stats = call("assert(c_resume() == 1) assert(stats_now() == 1)", instructions=10 ** 7,
                                  flags=SMALL_SLICES)
    assert status == 0, message
    assert call("assert(stats_now() == 1)")[0] == 0
    # A time limit too large for a deadline is kept in range.
    assert call("return 1", time_ns=1 << 62)[0] == 0
    found, stats = core_stats(L)
    assert stats.time_limit_ns == (1 << 63) // 4 - 1 or stats.time_limit_ns < (1 << 62), stats.time_limit_ns
    run(L, "spin, c_resume, stats_now = nil")
    del more
    assert lib.xlua_core_set_limits(L, 0, 0, 0) == 1
    run(L, "interrupt, watch = nil collectgarbage()")
    del callbacks
    lib.xlua_core_close(L)


def check_core_stop_after_last_instruction(state):
    # A call stopped after its last Lua instruction (build/xlua.c, lua_pcall's
    # check after its body; core-luascript.md, section 8.14). The stop hook
    # raises at the next instruction, and a chunk that ends with a tail call
    # into a C function (return f()), or a C function called directly, has
    # none left: lua_pcall's body returns LUA_OK although the call was
    # stopped, and the check replaces the results with the stop's message.
    # No thread and no timing: the C function stops the call itself
    # (Interrupt, or the watchdog's poll once the deadline has passed), or a
    # pcall catches the instruction limit right before the return. Every case
    # fails with the stop as status 2, leaves exactly one value where the
    # function was (the slots below it, a message handler included, stay),
    # and the state runs the next call normally, with no hook left behind.
    for name, args, res in [("xlua_core_set_limits", [P, C.c_int64, C.c_int64, C.c_int32], C.c_int),
                            ("xlua_core_interrupt", [P], C.c_int), ("xlua_core_watch", [P], C.c_int64),
                            ("xlua_push_csharp_function", [P, P, C.c_int], None),
                            ("lua_getglobal", [P, C.c_char_p], C.c_int)]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = res
    lib.xlua_core_close.argtypes = [P]
    lib.get_error_func_ref.argtypes = [P]
    L, status = core_newstate()
    assert L and status == 0
    if not lib.xlua_core_set_limits(L, 0, 0, 0):
        lib.xlua_core_close(L)
        print("core_stop_after_last_instruction: no limits on this runtime")
        return
    lib.luaopen_xlua(L)
    handler = lib.get_error_func_ref(L)
    INTERRUPT_FLAG, MULTRET = 4, -1  # XLUA_LIMITS_INTERRUPT, LUA_MULTRET
    nested = []

    def interrupt(s):
        assert lib.xlua_core_interrupt(s) == 1  # a call runs and was not stopped yet
        lib.xlua_pushinteger(s, 7)
        lib.xlua_pushinteger(s, 8)
        return 2

    def expire(s):
        for _ in range(10 ** 7):  # a deadline 1 ns after the call began passes at once
            if lib.xlua_core_watch(s) == -1:  # it stopped the call
                break
        else:
            raise AssertionError("the deadline never passed")
        lib.xlua_pushinteger(s, 7)
        return 1

    def reenter(s):
        # A nested entry: it sees the stop but does not end the call, so it returns normally.
        top = lib.lua_gettop(s)
        assert lib.luaL_loadstring(s, b"return interrupt()") == 0
        nested.append(lib.lua_pcall(s, 0, 1, 0))
        nested.append(lib.xlua_tointeger(s, -1))
        lib.lua_settop(s, top)
        lib.xlua_pushinteger(s, 9)
        return 1

    callbacks = [CSFunction(interrupt), CSFunction(expire), CSFunction(reenter)]
    for name, fn in zip([b"interrupt", b"expire", b"reenter"], callbacks):
        lib.xlua_push_csharp_function(L, C.cast(fn, P), 0)
        lib.lua_setglobal(L, name)

    def call(code, reason, instructions=0, time_ns=0, flags=0, nresults=MULTRET, msgh=False, nargs=0):
        """Runs code (a chunk, or a global C function called directly with nargs
        arguments) above a sentinel value and checks that it fails with reason."""
        lib.lua_settop(L, 0)
        lib.lua_pushstring(L, b"sentinel")
        base = 1
        if msgh:
            lib.xlua_rawgeti(L, REGISTRY, handler)
            base = 2
        if code.startswith("@"):
            lib.lua_getglobal(L, code[1:].encode())
        else:
            assert lib.luaL_loadstring(L, code.encode()) == 0, lib.lua_tolstring(L, -1, None)
        for i in range(nargs):
            lib.xlua_pushinteger(L, i)
        assert lib.xlua_core_set_limits(L, instructions, time_ns, flags) == 1
        status = lib.lua_pcall(L, nargs, nresults, 2 if msgh else 0)
        text = {XLUA_LIMIT_INSTR: b"instruction limit exceeded", XLUA_LIMIT_TIME: b"time limit exceeded",
                XLUA_INTERRUPTED: b"interrupted"}[reason]
        found, stats = core_stats(L)
        message = lib.lua_tolstring(L, -1, None) or b""
        assert (status, lib.lua_gettop(L), message.endswith(text), stats.stop_reason) == \
            (LUA_ERRRUN, base + 1, True, reason), (code, status, lib.lua_gettop(L), message, stats.stop_reason)
        assert lib.lua_tolstring(L, 1, None) == b"sentinel"
        # The state is usable, and no stop hook is left on it (a call without
        # limits runs with no hook at all).
        lib.lua_settop(L, 0)
        assert lib.xlua_core_set_limits(L, 0, 0, 0) == 1
        push_results(L, "return 1 + 1, debug.gethook()", MULTRET)
        assert lib.lua_gettop(L) == 2 and lib.xlua_tointeger(L, 1) == 2 and lib.lua_type(L, 2) == 0, \
            (lib.lua_gettop(L), lib.lua_tolstring(L, 2, None))
        lib.lua_settop(L, 0)
        return stats

    # Interrupt from the C function the chunk returns through (LuaOptions.AllowInterrupt
    # alone, and with an instruction limit), with every kind of result count, a
    # message handler (not called: no error was raised), and arguments.
    for nresults in (MULTRET, 0, 1, 3):
        call("return interrupt()", XLUA_INTERRUPTED, flags=INTERRUPT_FLAG, nresults=nresults)
    call("return interrupt()", XLUA_INTERRUPTED, flags=INTERRUPT_FLAG, nresults=2, msgh=True)
    call("local a, b = ... return interrupt(a, b)", XLUA_INTERRUPTED, instructions=10 ** 6, nargs=2)
    # The C function called directly, without any Lua code.
    call("@interrupt", XLUA_INTERRUPTED, flags=INTERRUPT_FLAG, nargs=3)
    # From a coroutine that returns through it: the switch back carries the stop.
    call("return coroutine.wrap(function() return interrupt() end)()", XLUA_INTERRUPTED, flags=INTERRUPT_FLAG)
    # A nested entry stopped inside: it returns normally (only the outermost entry
    # ends the call), and the outermost entry fails.
    del nested[:]
    call("return reenter()", XLUA_INTERRUPTED, flags=INTERRUPT_FLAG)
    assert nested == [0, 7], nested
    # The time limit, stopped by the watchdog's entry point (as LuaWatchdog would).
    call("return expire()", XLUA_LIMIT_TIME, time_ns=1, nresults=1)
    # The instruction limit, caught by pcall right before the return, also in a coroutine.
    stats = call("return pcall(function() while true do end end)", XLUA_LIMIT_INSTR, instructions=10000)
    assert stats.instructions == 10000, stats.instructions
    # In a coroutine, pcall's continuation resumes the Lua function after the
    # error, so the RETURN after the tail call runs and the stop hook raises
    # there: an error of the coroutine, which wrap reports with its position.
    call("return coroutine.wrap(function() return pcall(function() while true do end end) end)()",
         XLUA_LIMIT_INSTR, instructions=10000, nresults=2)
    # The C budget of a pattern, caught the same way.
    call("return pcall(string.find, ('a'):rep(1e5), '.-.-b')", XLUA_LIMIT_INSTR, instructions=10000, msgh=True)
    # A call that is not stopped returns its results through the same tail call.
    push_results(L, "local co = coroutine.wrap(function() return pcall(function() return 5 end) end) return co()", 2)
    assert lib.lua_toboolean(L, 1) and lib.xlua_tointeger(L, 2) == 5
    lib.lua_settop(L, 0)
    run(L, "interrupt, expire, reenter = nil collectgarbage()")
    del callbacks
    lib.xlua_core_close(L)


def check_core_watchdog_race(state):
    # The stop that the watchdog arms from another thread reaches the running
    # thread (build/xlua_core_limits.c, arm_stop_remote; core-luascript.md 8.3).
    # A lost arming left "while true do end" running forever, on macOS arm64
    # about one call in 500 under this watchdog. Many calls under a 1 ms limit,
    # with a watchdog that sleeps between polls as LuaWatchdog.cs does; a call
    # that outlives its limit by far ends the run with a message instead of
    # hanging it.
    import threading
    import time
    for name, args, res in [("xlua_core_set_limits", [P, C.c_int64, C.c_int64, C.c_int32], C.c_int),
                            ("xlua_core_watch", [P], C.c_int64)]:
        getattr(lib, name).argtypes = args
        getattr(lib, name).restype = res
    lib.xlua_core_close.argtypes = [P]
    L, status = core_newstate()
    assert L and status == 0
    if not lib.xlua_core_set_limits(L, 0, 0, 0):
        lib.xlua_core_close(L)
        print("core_watchdog_race: no limits on this runtime")
        return
    lib.luaopen_xlua(L)
    assert lib.xlua_core_set_limits(L, 0, 10 ** 6, 0) == 1
    calls = int(os.environ.get("XLUA_NR_WATCHDOG_CALLS", "3000"))
    running = [0.0, 0]  # start of the running call (0: none) and its number
    done = threading.Event()

    def watchdog():
        while not done.is_set():
            lib.xlua_core_watch(L)
            begin = running[0]
            if begin and time.monotonic() - begin > 10:
                print("core_watchdog_race: call %d did not stop within 10 s: the stop was lost" % running[1],
                      flush=True)
                os._exit(3)
            time.sleep(0.00025)

    codes = [b"while true do end", b"coroutine.wrap(function() while true do end end)()",
             b"local function f() end while true do f() end"]
    thread = threading.Thread(target=watchdog)
    thread.start()
    try:
        for i in range(calls):
            assert lib.luaL_loadstring(L, codes[i % len(codes)]) == 0
            running[1] = i
            running[0] = time.monotonic()
            status = lib.lua_pcall(L, 0, 0, 0)
            running[0] = 0.0
            found, stats = core_stats(L)
            assert status != 0 and stats.stop_reason == XLUA_LIMIT_TIME, (i, status, stats.stop_reason)
            lib.lua_settop(L, 0)
    finally:
        done.set()
        thread.join()
    # Once the hook has fired, Interrupt and the watchdog leave the stop as it
    # is: a C message handler runs while the stopped call unwinds.
    lib.xlua_core_interrupt.argtypes = [P]
    lib.xlua_core_interrupt.restype = C.c_int
    lib.xlua_push_csharp_function.argtypes = [P, P, C.c_int]
    lib.xlua_push_csharp_function.restype = None
    seen = []

    def handler(state_):
        seen.append((lib.xlua_core_interrupt(state_), lib.xlua_core_watch(state_)))
        return 1

    fn = CSFunction(handler)
    assert lib.xlua_core_set_limits(L, 1000, 10 ** 10, 0) == 1
    lib.xlua_push_csharp_function(L, C.cast(fn, P), 0)
    assert lib.luaL_loadstring(L, b"while true do end") == 0
    assert lib.lua_pcall(L, 0, 0, 1) != 0
    found, stats = core_stats(L)
    assert stats.stop_reason == XLUA_LIMIT_INSTR and seen == [(0, -1)], (stats.stop_reason, seen)
    lib.lua_settop(L, 0)
    assert lib.xlua_core_set_limits(L, 0, 0, 0) == 1
    lib.xlua_core_close(L)
    del fn


def check_core_stop_latency_env(state):
    import stop_latency
    stop_latency.retry_once(lambda: check_core_stop_latency_env_once(state))  # a retry only with XLUA_RETRY_STOP_LATENCY


def check_core_stop_latency_env_once(state):
    # The time limit and Interrupt stop LuaEnv's entry (lua_pcall) within 100 ms,
    # also with an instruction limit (Test/Native/stop_latency.py; before the fix
    # of 2026-10-18 they waited up to 5 s for the end of a count slice). LuaEnv's
    # Interrupt needs a limit, so there is no case without one. The chunk loads
    # through xluaL_loadbuffer, LuaEnv.DoString's own entry: before the fix of section 8.14 a
    # stop during that compile was lost with it. The last code calls back into
    # Lua from a coroutine on the main thread, as LuaFunction.Call and delegates
    # do (luaEnv.L): before the fix of section 8.14 the stop and the count went to the waiting
    # coroutine, and nothing stopped that call (core-luascript.md, section 8.14).
    import stop_latency
    lib.xlua_core_close.argtypes = [P]
    lib.xlua_core_set_limits.argtypes = [P, C.c_int64, C.c_int64, C.c_int32]
    lib.xlua_core_set_limits.restype = C.c_int
    lib.xluaL_loadbuffer.argtypes = [P, C.c_char_p, C.c_int, C.c_char_p]
    lib.lua_getglobal.argtypes = [P, C.c_char_p]
    lib.lua_pushcclosure.argtypes = [P, P, C.c_int]
    L, status = core_newstate()
    assert L and status == 0
    if not lib.xlua_core_set_limits(L, 0, 0, 0):
        lib.xlua_core_close(L)
        print("core_stop_latency_env: no limits on this runtime")
        return
    lib.luaopen_xlua(L)
    lib.lua_settop(L, 0)

    @CSFunction
    def reenter(co):
        top = lib.lua_gettop(L)
        lib.lua_getglobal(L, b"inner")
        lib.lua_pcall(L, 0, 0, 0)  # a stop ends it, and the coroutine raises it again at its next instruction
        lib.lua_settop(L, top)
        return 0

    lib.lua_pushcclosure(L, C.cast(reenter, P), 0)
    lib.lua_setglobal(L, b"reenter")
    # bounded, so that a lost stop fails the check instead of hanging it
    reentry = b"inner = function() for i = 1, 3e9 do end end coroutine.wrap(function() reenter() end)()"

    def call(code):
        status = lib.xluaL_loadbuffer(L, code, len(code), b"chunk")
        if status == 0:
            status = lib.lua_pcall(L, 0, 0, 0)
        lib.lua_settop(L, 0)
        return core_stats(L)[1].stop_reason if status != 0 else 0

    try:
        n, worst, early = stop_latency.check(lib, L, call, None, extra_codes=[reentry])
    finally:
        lib.xlua_core_close(L)
    print("core_stop_latency_env: %d stops, the latest %.1f ms after its deadline (%s); %d interrupts before a call began"
          % (n, worst[3] * 1000, worst[:3], early))


state = lib.luaL_newstate()
assert state
try:
    lib.luaopen_xlua(state)
    lib.luaopen_i64lib(state)
    # A bytecode-only library (XLUA_BYTECODE_ONLY) cannot run the checks below,
    # which compile text: Test/Native/bytecode_only.py has its own.
    sys.path.insert(0, str(Path(__file__).resolve().parent))
    import bytecode_only
    text_refused = bytecode_only.is_bytecode_only(lib, state)
    expect_bytecode_only = os.environ.get("XLUA_EXPECT_BYTECODE_ONLY", "").upper()
    assert expect_bytecode_only != "ON" or text_refused, "XLUA_EXPECT_BYTECODE_ONLY=ON, but the library compiles text"
    assert expect_bytecode_only != "OFF" or not text_refused, "XLUA_EXPECT_BYTECODE_ONLY=OFF, but the library refuses text"
    if text_refused:
        sys.exit(bytecode_only.main(lib, state))
    bytecode_only.check_no_builtin_chunks(lib, state)
    # The checks tell LuaJIT from Lua 5.x by the global jit, as scripts usually do.
    assert not hasattr(lib, "luaJIT_setmode") or is_luajit(state), \
        "a LuaJIT library without the jit library (XLUA_LIBS): these checks need the global jit"
    if not uint64_built():
        run(state, UINT64_STAND_IN)
    CHECKS = ["uint64_table", "std_libraries", "library_parts", "parse", "struct_offsets", "struct_alignment", "global_state_key", "exported_helpers", "value_helpers",
                                    "struct_accessors", "struct_clone", "struct_finalizer", "c_function_result", "struct_bounds", "struct_fields", "struct_maths", "indexers", "inherited_members", "indexer_base_walk", "path_access", "ref_table_access", "ref_table_values", "ref_fields", "ref_absent_nil", "ref_path_weak", "dropped_objects", "call_values", "protected_helpers", "error_handler", "weak_table_metatable", "traceback_levels", "shift_overflow", "gc_errors", "call_chain", "numeric_for_nan", "minus_zero_constant", "getlocal_overflow", "close_without_metamethod", "call_extraargs", "vararg_overflow", "type_error_name", "read_closed_file", "inspect_thread", "weak_resize", "hook_table_oom", "error_message_oom", "close_running_coroutine", "gc_while_closing", "generational_shrink", "undump_string_size", "hex_float_exponent", "csharp_functions", "csharp_resumes_coroutine", "csharp_wrapper_error", "open_selected_libs", "hook_tail_calls", "hook_end_in_coroutine", "nested_c_calls", "foreign_stack",
                                    "setfenv", "uint_conversion", "integer_conversion", "argerror", "native_modules", "luajit_int64", "luajit_int64_helpers", "luajit_int64_header", "luajit_upstream_fixes",
                                    "checked_accessors", "checked_cache", "registry_checks", "core_state", "core_host_oom",
                                    "memory_snapshot_tables", "memory_snapshot_userdata", "memory_snapshot_functions",
                                    "memory_snapshot_limits", "memory_snapshot_reentrancy", "memory_snapshot_out_of_memory",
                                    "memory_snapshot_core_limit", "memory_snapshot_instruction_limit", "core_limits", "core_stop_after_last_instruction", "core_watchdog_race", "core_stop_latency_env"] + (["core_sandbox"] if hasattr(lib, "xlua_core_open") else [])
    # A check that is not in the list would never run. These are parts of others.
    left_out = {name[6:] for name in globals() if name.startswith("check_")} - set(CHECKS) - {"struct_field_kinds", "core_stop_latency_env_once"}
    assert not left_out, "not in the list of checks: %s" % sorted(left_out)
    for name in sys.argv[2:] or CHECKS:
        if name.startswith("core_sandbox") or name == "core_lua_api":  # XLUA_LUASCRIPT=ON on the full library
            assert core_checks([name] if name != "core_sandbox" else []) == 0
            continue
        globals()["check_" + name](state)
    print("XLUA_NATIVE_REGRESSION_PASS")
finally:
    lib.lua_close(state)
