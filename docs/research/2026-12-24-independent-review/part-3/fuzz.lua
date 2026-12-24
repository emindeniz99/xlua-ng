-- Random use of the four indexers and the trampoline; the log must not depend on the path taken.
local seed, ops, out = ...
local unpack = table.unpack
local state = seed * 2 + 1
local function rnd(n)  -- 1..n, the same on every build
    state = (state * 1103515245 + 12345) % 2147483648
    return (state // 65536) % n + 1
end
local function pick(t) return t[rnd(#t)] end
local log, ids, nextid = {}, setmetatable({}, {__mode = "k"}), 0
local function show(v)
    local t = type(v)
    if t == "string" then return #v > 50 and ("s" .. #v .. ":" .. v:sub(1, 8)) or ("'" .. v .. "'") end
    if t == "number" then return (math.type(v) or "n") .. ":" .. string.format("%.14g", v) end
    if t == "nil" or t == "boolean" then return tostring(v) end
    -- Lua 5.3 gives the same closure again while its cached one is alive, which follows the collector
    if t == "function" then return t end
    if not ids[v] then nextid = nextid + 1 ids[v] = nextid end
    return t .. "#" .. ids[v]
end
local function note(tag, ...)
    local parts = {tag}
    for i = 1, select("#", ...) do
        local v = select(i, ...)
        parts[#parts + 1] = type(v) == "string" and v:gsub("0x%x+", "PTR"):gsub("userdata: %S+", "userdata"):sub(1, 200) or show(v)
    end
    log[#log + 1] = table.concat(parts, " ")
end
local long = ("L"):rep(41)
local names = {"a", "b", "c", "m", "g", "late", "x1", "x2", "x3", "x4", "x5", "x6", "x7", "x8", "BaseType", "name", "",
               ("k"):rep(40), long, long .. "x", ("z"):rep(300)}
local function key()
    local k = rnd(14)
    if k <= 8 then return pick(names) end
    if k == 9 then return rnd(6) end
    if k == 10 then return rnd(6) + 0.0 end
    if k == 11 then return 2.5 end
    if k == 12 then return rnd(2) == 1 end
    if k == 13 then return "n" .. rnd(40) end
    return nil
end
local depth = 0
local indexers = {}
local function value()
    local k = rnd(12)
    if k == 1 then return false end
    if k == 2 then return rnd(100) end
    if k == 3 then return "v" .. rnd(9) end
    if k == 4 then return {} end
    if k == 5 then return function(obj, v) return "plain", obj, v end end
    if k == 6 then return function(obj) error("getter fails", 0) end end
    if k == 7 then return function(obj) return coroutine.yield("yielded") end end
    if k == 8 then  -- a deep recursion: Lua moves its stack while the indexer waits
        return function(obj)
            local function deep(n) if n == 0 then return 0 end return 1 + deep(n - 1) end
            return deep(150 + rnd(3000))
        end
    end
    if k == 9 then  -- calls another indexer from inside
        return function(obj)
            depth = depth + 1
            local f = pick(indexers)
            local r
            if depth < 4 and f then r = select(2, pcall(f[1], obj, key(), 1)) end
            depth = depth - 1
            return r
        end
    end
    if k == 10 then return function(obj) collectgarbage() return "after gc" end end
    if k == 11 then return true, "second" end
    return function(...) return select("#", ...) end
end
local function members(strict)
    if rnd(8) == 1 then return nil end
    if not strict and rnd(25) == 1 then return pick({7, "text", true, mkud(4, 7)}) end
    local t = {}
    for _ = 1, rnd(12) do
        local k = key()
        if k ~= nil then t[k] = (value()) end
    end
    local m = rnd(6)
    if m == 1 then setmetatable(t, {__index = function(_, k) return k == "late" and "from __index" or nil end}) end
    if m == 2 then setmetatable(t, {__index = {late = "table __index", x1 = function() return "inherited" end}}) end
    if m == 3 then setmetatable(t, {}) end
    if m == 4 then setmetatable(t, {__index = function() error("__index fails", 0) end}) end
    return t
end
local function funcs()
    if rnd(3) == 1 then return nil end
    local k = rnd(3)
    if k == 1 then return function(obj, key) if key == "x2" then return true, "cs " .. show(key) end return false end end
    if k == 2 then return function(obj, key, v) return rnd(2) == 1, show(key) end end
    return function() error("csindexer fails", 0) end
end
local function base()
    if rnd(2) == 1 then return nil end
    local C = {}
    local B = setmetatable({}, {__index = function(t, k) if k == "BaseType" then return C end end})
    local A = {BaseType = B}
    local found = pick({A, B, C})
    local indexfuncs = rnd(4) == 1 and {} or {[found] = function(obj, key, v) return "base " .. show(key) end}
    return pick({A, B}), indexfuncs
end
local function make()
    local kind = rnd(4)
    local b, f = base()
    f = f or {}
    local fn
    if kind == 1 then fn = gen_oi(members(), members(), funcs(), b, f, rnd(2) == 1 and function(obj, i) return "array " .. show(i) end or nil)
    elseif kind == 2 then fn = gen_on(members(), funcs(), b, f, rnd(2) == 1 and function(obj, i, v) return "array set" end or nil)
    elseif kind == 3 then fn = gen_ci(members(), members(true), b, f)
    else fn = gen_cn(members(), b, f) end
    indexers[#indexers + 1] = {fn, kind}
    if #indexers > 12 then table.remove(indexers, rnd(#indexers)) end
end
local function object()
    local k = rnd(14)
    if k <= 6 then
        local ud = mkud(pick({4, 4, 4, 8, 16, 64}), rnd(50))
        if rnd(3) == 1 then debug.setmetatable(ud, {__index = pick(indexers)[1], __newindex = pick(indexers)[1]}) end
        return ud
    end
    if k == 7 then return mkud(4, -2) end   -- collected
    if k == 8 then return mkud(rnd(4) - 1, -2) end  -- too small for a pool index
    if k == 9 then return {name = "obj"} end
    if k == 10 then return rnd(9) end
    if k == 11 then return "str" end
    if k == 12 then return mkud(8, -2) end
    if k == 13 then return mkud(4, -1) end
    return nil
end
local function call(tag, f, ...)
    local n = select("#", ...)
    local how = rnd(10)
    if how <= 5 then note(tag, pcall(f, ...))
    elseif how == 6 then  -- in a coroutine, where a getter may try to yield
        local co = coroutine.create(f)
        note(tag .. " co", coroutine.resume(co, ...))
        if coroutine.status(co) == "suspended" then note(tag .. " co2", coroutine.resume(co, "resumed")) end
    elseif how == 7 then  -- with many more arguments than the function reads
        local args = {...}
        for i = n + 1, n + rnd(300) do args[i] = i end
        note(tag .. " many", pcall(f, unpack(args, 1, #args > n and #args or n)))
    elseif how == 8 then  -- under a count hook that collects and calls an indexer
        local hits = 0
        debug.sethook(function()
            hits = hits + 1
            if hits % 3 == 0 then collectgarbage("step") end
            if hits % 5 == 0 and depth < 2 then depth = depth + 1 pcall(pick(indexers)[1], object(), key(), 1) depth = depth - 1 end
        end, "crl", rnd(7))
        local r = {pcall(f, ...)}
        debug.sethook()
        note(tag .. " hook", unpack(r, 1, 4))
    elseif how == 9 then  -- as the VM calls a metamethod
        local obj, k, v = ...
        if type(obj) == "userdata" and n >= 2 then
            local old = debug.getmetatable(obj)
            debug.setmetatable(obj, {__index = f, __newindex = f})
            if n == 2 then note(tag .. " vm", pcall(function() return obj[k] end))
            else note(tag .. " vm", pcall(function() obj[k] = v return "stored" end)) end
            debug.setmetatable(obj, old)
        else note(tag, pcall(f, ...)) end
    else  -- through a C# function that calls back
        note(tag .. " cs", pcall(mkfn("call"), f, ...))
    end
end
local trampolines = {}
local function step()
    local k = rnd(40)
    if k <= 3 or #indexers < 4 then make() return end
    local entry = pick(indexers)
    local f, kind = entry[1], entry[2]
    if k <= 22 then
        local obj, name = object(), key()
        if rnd(12) == 1 then call("none", f)
        elseif rnd(12) == 1 then call("one", f, obj)
        elseif kind == 1 or kind == 3 then call("get" .. kind, f, obj, name)
        else call("set" .. kind, f, obj, name, (value())) end
    elseif k <= 26 then  -- another value in an upvalue
        -- any value where the indexer looks a name up (lua_gettable); the other upvalues are
        -- read with lua_rawget, which needs a table, so they only become nil
        local n = rnd(8)
        local v
        if n <= (kind == 1 and 2 or 1) then v = pick({members, members, members, value, function() return nil end, object})() end
        note("setupvalue", n, debug.setupvalue(f, n, v))
    elseif k <= 29 then  -- change a members table in place: new and dead keys, another metatable
        local n = rnd(2)
        local _, t = debug.getupvalue(f, n)
        if type(t) == "table" then
            for _ = 1, rnd(40) do
                local name = key()
                if name ~= nil then t[name] = rnd(3) > 1 and (value()) or nil end
            end
            if rnd(4) == 1 then setmetatable(t, rnd(2) == 1 and {__index = function(_, k) return "meta " .. show(k) end} or nil) end
        end
    elseif k == 30 then collectgarbage()
    elseif k == 31 then collectgarbage("step", rnd(50))
    elseif k <= 34 then
        local name = pick({"top", "top", "grow", "gc", "err", "call", "self", "self"})
        local ups = {}
        for i = 1, rnd(4) - 1 do ups[i] = rnd(9) end
        trampolines[#trampolines + 1] = {mkfn(name, unpack(ups)), name}
        if #trampolines > 8 then table.remove(trampolines, 1) end
    elseif #trampolines > 0 then
        local t = pick(trampolines)
        if k <= 38 then
            local args = {}
            for i = 1, rnd(5) - 1 do args[i] = pick({object, value, key})() end
            if t[2] == "call" then table.insert(args, 1, pick({f, print == nil, function(...) return ... end, function() error({}) end})) end
            call("fn " .. t[2], t[1], unpack(args, 1, #args))
        else
            local n = rnd(3)
            local v = pick({nil, false, true, 0, "text", {}, rawequal, rawlen, mkud(4, 1)})
            note("fn setupvalue", n, debug.setupvalue(t[1], n, v))
            call("fn after " .. t[2], t[1], object(), rnd(9))
        end
    end
end
for i = 1, ops do
    local ok, err = pcall(step)
    if not ok then note("STEP", tostring(err)) end
end
local file = assert(io.open(out, "w"))
file:write(table.concat(log, "\n"), "\n")
file:close()
