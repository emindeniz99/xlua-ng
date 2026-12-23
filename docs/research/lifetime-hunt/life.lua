local op = CS.Life.Op
local Obj = CS.Obj
local has_close = coroutine.close ~= nil
unpack = unpack or table.unpack
local function gc_obj(f)
    if newproxy then local p = newproxy(true) getmetatable(p).__gc = f return p end
    return setmetatable({}, {__gc = f})
end
gmt = {__index = _G}
mt = setmetatable({}, {
    __index = function(t, k) return op() end,
    __newindex = function(t, k, v) op() rawset(t, k, v) end,
    __len = function() op() return 2 end,
    __call = function(self, a) return op() end,
    __eq = function() op() return true end,
    __lt = function() op() return true end,
    __le = function() op() return true end,
    __concat = function() op() return 'c' end,
    __tostring = function() op() return 'mt' end,
    __unm = function() return op() end,
    __pairs = function(t) op() return next, {1, 2}, nil end,
    __close = function() op() end,
})
thing = {name = 'n', Add = function(self, a) op() return a end}
suspended = {}
handlers = {}
cso = Obj()
local c = {}
local function def(f) c[#c + 1] = f end
def(function(...) return op() end)                                                   -- 1
def(function(...) local ok, e = pcall(op) return ok, e end)                         -- 2
def(function(...) gc_obj(function() op() end) collectgarbage() return 1 end)        -- 3
def(function(...) gc_obj(function() op() end) for i = 1, 300 do local t = {i, tostring(i)} end end)
def(function(...) gc_obj(function() op() error('in gc') end) collectgarbage() return 1 end)
def(function(...) return #mt, mt.x end)                                              -- 6
def(function(...) mt.a = nil mt.a = op() return mt == setmetatable({}, getmetatable(mt)), mt < mt end)
def(function(...) return mt .. 'x', tostring(mt), mt(1) end)                         -- 8
def(function(...) return xpcall(op, function(m) op() return m end) end)              -- 9
def(function(...) return xpcall(function() error({}) end, function(m) op() error('again') end) end)
def(function(...)                                                                    -- 11
    if not debug or not debug.sethook or jit then return end
    debug.sethook(function() debug.sethook() op() end, '', 5)
    for i = 1, 20 do local x = i * 2 end
    debug.sethook()
end)
def(function(...) if not debug or not debug.sethook or jit then return end debug.sethook(function() op() end, 'l') local a = 1
    local b = 2 debug.sethook() return a + b end)
def(function(...) return coroutine.wrap(function(...) return op() end)(...) end)     -- 13
def(function(...) local co = coroutine.create(function() op() coroutine.yield(op()) op() end) coroutine.resume(co)
    suspended[#suspended + 1] = co return co end)                                    -- 14
def(function(...) local co = table.remove(suspended) if co then return coroutine.resume(co) end end)
def(function(...) local co = table.remove(suspended) if co and has_close then return coroutine.close(co) end end)
def(function(...) local co = coroutine.create(function() error('dead') end) coroutine.resume(co) if has_close then coroutine.close(co) end return pcall(coroutine.resume, co) end)
if has_close then
    assert(load([[local op, def, mt = ...
    def(function(...) local a <close> = mt op() return 1 end)
    def(function(...) local a <close> = mt error('x') end)
    def(function(...) return pcall(function() local a <close> = mt local b <close> = setmetatable({}, {__close = function() op() error('c') end}) error('y') end) end)
    def(function(...) local co = coroutine.create(function() local a <close> = mt coroutine.yield() end) coroutine.resume(co) return coroutine.close(co) end)
    def(function(...) return coroutine.wrap(function() local a <close> = mt op() coroutine.yield() end)() end)
    def(function(...) for k, v in (function() op() return nil end), nil, nil, mt do end end)
    def(function(...) return coroutine.wrap(function() local a <close> = mt return pcall(coroutine.close, coroutine.running()) end)() end)
    ]]))(op, def, mt)
end
def(function(...) local t = {3, 1, 2} table.sort(t, function(a, b) op() return a < b end) return t end)
def(function(...) return (string.gsub('abc', '.', function(ch) op() return ch end)) end)
def(function(...) local n = 0 return load(function() n = n + 1 op() if n == 1 then return 'return 1' end end) end)
def(function(...) cso:Ev('+', function() op() end) cso:Fire() end)
def(function(...) local h h = function() op() cso:Ev('-', h) end cso:Ev('+', h) handlers[#handlers + 1] = h cso:Fire() end)
def(function(...) Obj.SEv('+', function() op() end) end)
def(function(...) local h = function() op() end Obj.SEv('+', h) Obj.SFire() Obj.SEv('-', h) end)
def(function(...) return cso.Prop, cso[1] end)
def(function(...) cso.Prop = 3 cso[1] = 4 end)
def(function(...) return Obj.Sum(mt), Obj.Count(mt) end)
def(function(...) return pcall(Obj.Count, setmetatable({1}, {__len = function() error('len') end})) end)
def(function(...) return Obj.Dict({a = 1, b = op() and 1 or 2}) end)
def(function(...) return Obj.Echo(...) end)
def(function(...) return Obj.Run(function() op() end) end)
def(function(...) return pcall(Obj.Run, function() op() error('from delegate') end) end)
def(function(...) return Obj.RunInt(function(x) op() return x end) end)
def(function(...) return Obj.RunRef(function(x) op() return 1, 2, 'z' end) end)
def(function(...) return Obj.Thing(thing) end)
def(function(...) return Obj.Thing(setmetatable({}, {__index = function(t, k) op() return thing[k] end})) end)
def(function(...) Obj.Params('a', 1, mt, nil, op(), {}) end)
def(function(...) return tostring(cso), cso + cso end)
def(function(...) for i, v in pairs(cso.list) do op() end end)
def(function(...) for k, v in pairs(mt) do op() end end)
def(function(...) package.loaded.m1 = nil return require('m1') end)
def(function(...) return pcall(require, 'nope') end)
def(function(...) local ok = pcall(CS.System.Action, function() op() end) end)
def(function(...) local a = CS.System.Action(function() op() end) + CS.System.Action(function() op() end) a() end)
def(function(...) local d = Obj.Echo(...) if type(d) == 'userdata' then pcall(function() d() end) end end)
def(function(...) return pcall(string.rep, 'x', -1), select('#', ...) end)
def(function(...) xlua.release(cso) cso = Obj() end)
def(function(...) local o = Obj() o.next = Obj() o.next.next = o return o end)
def(function(...) return pcall(function(...) return ctx[math.random(1, nctx)](...) end, ...) end)
def(function(...) local r = {} for i = 1, 60 do r[i] = i end return unpack(r) end)
def(function(...) return coroutine.wrap(function(...) return coroutine.wrap(function(...) return ctx[math.random(1, nctx)](...) end)(...) end)(...) end)
def(function(...) gc_obj(function() ctx[math.random(1, nctx)]() end) collectgarbage() end)
def(function(...) return debug and debug.traceback and debug.traceback(coroutine.create(op)), getmetatable('') end)
def(function(...) local s = {} for i = 1, 50 do s[i] = ('x'):rep(100) .. i end return table.concat(s) end)
local profs = 0
function prof(k) if jit then return end
    if k == 0 then xlua.sethook(function(ev, f, cs) profs = profs + 1 if profs % 50 == 0 then op() end end)
    elseif k == 1 then xlua.sethook(function() error('prof') end)
    else xlua.sethook() end
end
if not jit then def(function(...) prof(0) local r = op() prof(2) return r end) end
if not jit then def(function(...) prof(0) local co = coroutine.create(function() op() coroutine.yield() op() end) coroutine.resume(co) prof(2) return coroutine.resume(co) end) end
def(function(...) package.loaded.n1 = nil return pcall(require, 'n1') end)
local util = require 'xlua.util'
def(function(...) local g = util.cs_generator(function() op() coroutine.yield(1) op() end) while g:MoveNext() do end end)
def(function(...) util.coroutine_call(function() op() local r = util.async_to_sync(function(cb) op() cb(1) end)() op() end)() end)
def(function(...) util.coroutine_call(function() local cbf local r = util.async_to_sync(function(cb) handlers[#handlers + 1] = function() cb(op()) end end)() op() end)() end)
def(function(...) local h = table.remove(handlers) if h then h() end end)
if deepstack then
    -- op with less than `left` small frames of Lua stack left
    local function big(n, f, ...) if n == 0 then return f() end return (big(n - 1, f, ...)) end
    local function small(n, f) if n == 0 then return f() end local r = small(n - 1, f) return r end
    local function deepest(rec, limit, ...)
        local lo, hi = 0, limit
        while lo < hi do local m = math.floor((lo + hi + 1) / 2) if pcall(rec, m, function() end, ...) then lo = m else hi = m - 1 end end
        return lo
    end
    local pad = {} for i = 1, 200 do pad[i] = i end
    local function atlimit(f)
        local n = deepest(big, 6000, unpack(pad))
        return big(n, function() local m = deepest(small, 3000) return small(math.max(0, m - math.random(0, 40)), f) end, unpack(pad))
    end
    def(function() return atlimit(op) end)
    def(function() return pcall(atlimit, op) end)
    def(function() return atlimit(function() return pcall(op) end) end)
    def(function() return atlimit(function() return ctx[math.random(1, nctx)]() end) end)
    def(function() return coroutine.wrap(function() return atlimit(op) end)() end)
    def(function() return xpcall(atlimit, function(m) op() return m end, op) end)
end
ctx = c
nctx = #c
-- finalizers that run while the state closes
keep = {gc_obj(function() op() end), gc_obj(function() ctx[math.random(1, nctx)]() end), gc_obj(function() error('at close') end)}
