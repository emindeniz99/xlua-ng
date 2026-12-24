/* libFuzzer target: random programs over the fast paths of build/xlua.c that read
 * Lua's structures and a struct's bytes without the Lua API or without C#: the member
 * lookup of the four indexers, the fields of packed structs (xlua_struct_fields), and
 * Unity's vector maths (xlua_struct_maths), on the types of fast_paths.h.
 *
 * The input is a stream of operations. Between reads, writes, operators and calls of
 * the closures with odd arguments, the program changes what the fast paths rely on:
 * member tables (new keys, a rehash, another metatable), metatables, the registry's
 * metatable of a type, the closures' upvalues, a type registered again; it collects,
 * lets allocations fail, runs in coroutines, and does all of this also from inside a
 * C# function, in the middle of the samples.
 *
 * Oracles: the sanitizers, Lua's API checks and internal assertions, the bytes that
 * the closed state gives back, and, while the program has changed nothing yet, that an
 * operation gives what its C# function gives.
 *
 * Left out: another function in upvalue 1 of a C# function's trampoline, which
 * XLua_API_EN.md does not support, and on LuaJIT a memory error, after which its own
 * accounting assertion fails (a closure whose upvalue it could not allocate). */
#include "fast_paths.h"

static const char DRIVER[] =
    "local input = ...\n"
    "local T, X, debug, coroutine, collectgarbage = T, X, debug, coroutine, collectgarbage\n"
    "local pcall, select, type, rawset, rawget, pairs, tostring = pcall, select, type, rawset, rawget, pairs, tostring\n"
    "local setmetatable, unpack, byte, abs = setmetatable, table.unpack or unpack, string.byte, math.abs\n"
    "local registry, luajit = debug.getregistry(), jit ~= nil\n"
    "local pos, len, steps, clean, depth = 1, #input, 0, true, 0\n"
    "local function u8() local b = byte(input, pos); pos = pos + 1; return b or 0 end\n"
    "local names = {'V2', 'V3', 'V4', 'K', 'O', 'B'}\n"
    "local members = {'x', 'y', 'z', 'w', 'i1', 'u1', 'i2', 'u2', 'i4', 'u4', 'i8', 'f4', 'f8', 'b1', 'Method', 'Property',\n"
    "  'magnitude', 'sqrMagnitude', 'turn', 'same', 'zero', 'Dot', 'Cross', 'absent', ('long'):rep(20), 1, 2.5, false, true}\n"
    "local numbers = {0, 1, -1, 0.5, 1e300, -1e-40, 1/0, 0/0, 127, 128, 255, 256, 65536, 2147483648, 4294967295, -2147483649}\n"
    "local P, n, many = {}, 48, {}\n"
    "for i = 1, 256 do many[i] = i / 2 end\n"
    "local function put(v) P[u8() % n + 1] = v end\n"
    "local function get() return P[u8() % n + 1] end\n"
    "local OPS, IX, TAB, META\n" /* the maths closures, the indexers, the member tables, the metatables */
    "local function plain(f) return (select(2, debug.getupvalue(f, 1))) end\n"
    "local function gather()\n"
    "  OPS, IX, TAB, META = {}, {}, {}, {}\n"
    "  for _, name in ipairs(names) do\n"
    "    local t = T[name]\n"
    "    local cm = debug.getmetatable(t.class)\n"
    "    for _, m in ipairs({t.meta, t.getters, t.methods, t.class, cm}) do\n"
    "      for _, key in ipairs({'__add', '__sub', '__mul', '__div', '__unm', '__eq', '__call', 'magnitude', 'sqrMagnitude', 'Dot',\n"
    "          'Distance', 'Cross', 'turn', 'same'}) do\n"
    "        local f = rawget(m, key)\n"
    /* a maths closure has eight upvalues */
    "        if type(f) == 'function' and debug.getupvalue(f, 8) then OPS[#OPS + 1] = f end\n"
    "      end\n"
    "    end\n"
    "    for _, m in ipairs({t.meta, cm}) do\n"
    "      IX[#IX + 1] = rawget(m, '__index'); IX[#IX + 1] = rawget(m, '__newindex')\n"
    "    end\n"
    "    for _, m in ipairs({t.methods, t.getters, t.setters, t.class}) do TAB[#TAB + 1] = m end\n"
    "    META[#META + 1] = t.meta; META[#META + 1] = cm\n"
    "  end\n"
    "end\n"
    "gather()\n"
    /* for a userdata of another size than any struct of the vector maths */
    "registry[200] = {__gc = function(u) if X.floats(u) and #X.floats(u) ~= 42 then X.differ('a foreign metatable', 'none') end end}\n"
    "local function value()\n"
    "  local k = u8() % 16\n"
    "  if k < 6 then return X.struct(u8(), 0)\n"
    "  elseif k < 8 then return X.struct(u8(), u8())\n"
    "  elseif k == 8 then return X.object(u8(), u8() % 2 == 0)\n"
    "  elseif k < 11 then return numbers[u8() % #numbers + 1]\n"
    "  elseif k == 11 then return tostring(numbers[u8() % #numbers + 1])\n"
    "  elseif k == 12 then return ({nil, true, false, {}, rawget, io and io.stdout, coroutine.create(rawget), 'x'})[u8() % 8 + 1]\n"
    "  elseif k == 13 then return META[u8() % #META + 1]\n"
    /* a descriptor of a field, or a member's function */
    "  elseif k == 14 then return rawget(TAB[u8() % #TAB + 1], members[u8() % #members + 1])\n"
    "  else return OPS[u8() % #OPS + 1] end\n"
    "end\n"
    "for i = 1, 12 do P[i] = X.struct((i - 1) % 4, 0) end\n"
    "for i = 13, 16 do P[i] = X.object(i, true) end\n"
    "for i = 17, 24 do P[i] = numbers[i - 16] end\n"
    "local function text(ok, v)\n"
    "  if not ok then return 'error' end\n"
    "  if type(v) == 'userdata' then return X.floats(v) end\n"
    "  return tostring(v)\n"
    "end\n"
    "local step\n"
    "local function some() for _ = 1, u8() % 4 + 1 do step() end end\n"
    "local function anyindex(v) return function(t, k) if u8() % 8 == 0 then some() end return v end end\n"
    "local arities = {[0] = 2, 2, 2, 2, 1, 3, 4, 5, 0}\n"
    "local binary = {function(a, b) return a + b end, function(a, b) return a - b end, function(a, b) return a * b end,\n"
    "  function(a, b) return a / b end, function(a) return -a end, function(a, b) return a == b end}\n"
    "function step()\n"
    "  steps = steps + 1\n"
    "  if pos > len or steps > 600 or depth > 12 then return end\n"
    "  depth = depth + 1\n"
    "  local op = u8() % 24\n"
    "  if op <= 2 then put(value())\n"
    "  elseif op <= 6 then\n" /* an operation by its closure */
    "    local f, count = OPS[u8() % #OPS + 1], arities[u8() % 9]\n"
    "    local a, b, c, d, e = get(), get(), get(), get(), get()\n"
    "    local ok, v = pcall(f, unpack({a, b, c, d, e}, 1, count))\n"
    "    if clean then\n"
    "      local ok2, v2 = pcall(plain(f), unpack({a, b, c, d, e}, 1, count))\n"
    "      if text(ok, v) ~= text(ok2, v2) and not (v ~= v and v2 ~= v2) then X.differ(tostring(v), tostring(v2)) end\n"
    "    end\n"
    "    if ok then put(v) end\n"
    "  elseif op <= 8 then local ok, v = pcall(binary[u8() % 6 + 1], get(), get()) if ok then put(v) end\n"
    "  elseif op <= 10 then\n"
    "    local ok, v = pcall(function(t, k) return t[k] end, get(), members[u8() % #members + 1])\n"
    "    if ok then put(v) end\n"
    "  elseif op <= 12 then pcall(function(t, k, v) t[k] = v end, get(), members[u8() % #members + 1], get())\n"
    "  elseif op == 13 then\n" /* an indexer by itself, with any number of arguments */
    "    pcall(IX[u8() % #IX + 1], unpack({get(), members[u8() % #members + 1], get(), get()}, 1, u8() % 5))\n"
    "  elseif op == 14 then\n" /* a member table */
    "    clean = false\n"
    "    local t, k = TAB[u8() % #TAB + 1], u8() % 6\n"
    "    if k == 0 then for i = 1, u8() % 40 do rawset(t, 'k' .. i, i) end\n"
    "    elseif k == 1 then for key in pairs(t) do t[key] = nil end\n"
    "    elseif k == 2 then rawset(t, members[u8() % #members + 1], value())\n"
    "    elseif k == 3 then debug.setmetatable(t, {__index = anyindex(value())})\n"
    "    elseif k == 4 then debug.setmetatable(t, {__index = TAB[u8() % #TAB + 1]})\n"
    "    else debug.setmetatable(t, nil) end\n"
    "  elseif op == 15 then\n" /* a metatable */
    "    clean = false\n"
    "    local v, k = get(), u8() % 5\n"
    "    if type(v) ~= 'userdata' or v == (io and io.stdout) then v = X.struct(u8(), 0); put(v) end\n"
    "    if k == 0 then debug.setmetatable(v, nil)\n"
    "    elseif k == 1 then debug.setmetatable(v, META[u8() % #META + 1])\n"
    "    elseif k == 2 then debug.setmetatable(v, {__index = IX[u8() % #IX + 1], __newindex = IX[u8() % #IX + 1], __gc = function() end})\n"
    /* a number as a table of members, half the time one that gives a field's descriptor */
    "    elseif k == 3 then\n"
    "      local d = rawget(TAB[u8() % #TAB + 1], members[u8() % 14 + 1])\n"
    "      debug.setmetatable(0, {__index = anyindex(u8() % 2 == 0 and d or value())})\n"
    /* a type's id, which a script can write too; 200 is a metatable that only its own type may have */
    "    else META[u8() % #META + 1][1] = ({200, 0, 'x', u8()})[u8() % 4 + 1] end\n"
    "  elseif op == 16 then\n" /* upvalues of a closure, which then runs */
    "    clean = false\n"
    "    local maths, count = u8() % 2 == 0, 3\n"
    "    local f = maths and OPS[u8() % #OPS + 1] or IX[u8() % #IX + 1]\n"
    "    for _ = 1, u8() % 3 + 1 do\n"
    "      local i, v = u8() % 9, value()\n"
    "      if u8() % 2 == 0 then v = u8() * 256 + u8() end\n"
    /* an operation's code: `new` of up to 256 floats, and as many numbers for it below */
    "      if maths and i == 2 and u8() % 2 == 0 then count = u8() + 1; v = 11 + 16 * (count - 1) end\n"
    "      if i > 0 then debug.setupvalue(f, i, v) end\n"
    "    end\n"
    "    if maths then\n"
    "      pcall(f, T.V3.class, unpack(many, 1, count)) pcall(f, T.V3.class, unpack(many, 1, 3))\n"
    "      pcall(f, get(), get()) pcall(f, get(), get())\n"
    "    else pcall(f, get(), members[u8() % #members + 1]) pcall(f, get(), members[u8() % #members + 1], get()) end\n"
    /* the registry's metatable of a type; never nil, a free place that luaL_ref gives away */
    "  elseif op == 17 then\n"
    "    clean = false\n"
    "    local t, k = T[names[u8() % 6 + 1]], u8() % 4\n"
    "    if k == 0 then registry[t.id] = {t.id} elseif k == 1 then registry[t.id] = value() or false\n"
    "    elseif k == 2 then registry[t.id] = false else registry[t.id] = t.meta end\n"
    "  elseif op == 18 then\n"
    "    local k = u8() % 4\n"
    "    if k == 0 then collectgarbage() elseif k == 1 then collectgarbage('step', u8())\n"
    "    elseif k == 2 and not luajit then pcall(collectgarbage, 'generational')\n"
    "    elseif k == 3 and not luajit then pcall(collectgarbage, 'incremental') end\n"
    "  elseif op == 19 then\n"
    "    local co = coroutine.wrap(function() some() coroutine.yield() some() end)\n"
    "    pcall(co) if u8() % 2 == 0 then pcall(co) end\n"
    "  elseif op == 20 then\n" /* inside a C# function */
    "    if u8() % 4 == 0 then X.inside(false) else X.inside(function() some() end) end\n"
    "  elseif op == 21 then\n"
    "    if not luajit then clean = false; X.fail(u8() % 32, u8() % 8 + 1) end\n"
    "  elseif op == 22 then\n"
    "    local k = u8() % 6\n"
    "    if k == 0 then clean = false; X.register(u8()); if u8() % 2 == 0 then gather() end\n"
    "    elseif k == 1 then clean = false; X.maths(TAB[u8() % #TAB + 1], u8())\n"
    "    elseif k == 2 then clean = false; X.collected(get())\n"
    "    elseif k == 3 then pcall(X.call, value(), get(), get(), get())\n"
    "    elseif k == 4 then pcall(X.values, u8() * 256 + u8(), get(), get(), get(), get())\n"
    "    else local ok, v = pcall(xlua.structclone, get()) if ok then put(v) end end\n"
    "  else put(nil) end\n"
    "  depth = depth - 1\n"
    "end\n"
    "while pos <= len and steps <= 600 do depth = 0; pcall(step) end\n";

static int hook_calls;

/* Ends an endless loop, such as an __index that is its own table's. */
static void limit(lua_State *L, lua_Debug *ar) {
    (void)ar;
    if (++hook_calls > 300) {
        lua_sethook(L, limit, LUA_MASKCOUNT, 1);
        luaL_error(L, "the end");
    }
}

static int differ(lua_State *L) {
    fprintf(stderr, "fuzz_fast: xlua.c gives %s, C# gives %s\n", lua_tostring(L, 1), lua_tostring(L, 2));
    abort();
}

static int open_all(lua_State *L) {
    luaopen_xlua(L);
    luaopen_i64lib(L);
    fast_open(L);
    lua_getglobal(L, "X");
    lua_pushcfunction(L, differ);
    lua_setfield(L, -2, "differ");
#if LUA_VERSION_NUM == 501
    if (luaL_dostring(L, "require('jit.opt').start('hotloop=3', 'hotexit=2')") != 0) {
        abort();
    }
#endif
    return 0;
}

int LLVMFuzzerTestOneInput(const uint8_t *data, size_t size) {
    lua_State *L;
    int status;
    if (size == 0 || size > 4096) {
        return -1;
    }
    L = fast_newstate();
    lua_pushcfunction(L, open_all);
    if (lua_pcall(L, 0, 0, 0) != 0 || luaL_loadbuffer(L, DRIVER, sizeof(DRIVER) - 1, "=driver") != 0) {
        fprintf(stderr, "fuzz_fast: %s\n", lua_tostring(L, -1));
        abort();
    }
    hook_calls = 0;
    lua_sethook(L, limit, LUA_MASKCOUNT, 1000);
    lua_pushlstring(L, (const char *)data, size);
    status = lua_pcall(L, 1, 0, 0);
    if (status == LUA_ERRRUN && hook_calls == 0 && lua_type(L, -1) == LUA_TSTRING
            && strstr(lua_tostring(L, -1), "driver:") != NULL && getenv("FUZZ_FAST_TRACE") != NULL) {
        fprintf(stderr, "fuzz_fast: %s\n", lua_tostring(L, -1));
    }
    fast_arm(0, 0);
    fast_managed = 0;
    lua_sethook(L, NULL, 0, 0);
    lua_settop(L, 0);
    lua_gc(L, LUA_GCCOLLECT, 0);
    fast_close(L);
    return 0;
}
