// How many operations of Unity's vectors xlua.c calculates on this phone. At its first
// use an operation is compared with C#, and C# keeps it when a bit differs: the result is
// right then, but slower. That happens when the C# code is compiled so that a multiplication
// and an addition are fused (docs/research/2026-12-24-frame-calls.md). It is no failure, so
// the line of this check names the operations that C# kept.
using UnityEngine;
using XLua;

[assembly: LuaCallCSharp(typeof(Vector2), typeof(Vector3), typeof(Vector4), typeof(Quaternion))]

public static class PhoneMaths
{
    const string Script = @"
        local U = CS.UnityEngine
        local all, native, kept = 0, 0, {}
        local function count(name, f, first, use)
            -- phone_check.py's UnityEngine does not have them all.
            if type(f) ~= 'function' or not debug.getupvalue(f, first) or not pcall(use) then return end
            local _, state = debug.getupvalue(f, first) -- the operands' metatable, or false: maths_try in xlua.c
            all = all + 1
            if type(state) == 'table' then native = native + 1 else kept[#kept + 1] = name end
        end
        for name, n in pairs { Vector2 = 2, Vector3 = 3, Vector4 = 4, Quaternion = 4 } do
            local class = U[name]
            local a, b = class(table.unpack({ 0.1, 0.2, 0.3, 0.9 }, 1, n)), class(table.unpack({ 0.4, 0.5, 0.6, 0.7 }, 1, n))
            local meta = debug.getmetatable(a)
            count(name .. ' new', debug.getmetatable(class).__call, 3, function() end)
            count(name .. ' +', meta.__add, 3, function() return a + b end)
            count(name .. ' -', meta.__sub, 3, function() return a - b end)
            count('-' .. name, meta.__unm, 3, function() return -a end)
            count(name .. ' /', meta.__div, 3, function() return a / 3 end)
            count(name .. ' ==', meta.__eq, 3, function() return a == b end)
            if name == 'Quaternion' then
                count('Quaternion * Quaternion', meta.__mul, 3, function() return a * b end)
                count('Quaternion * Vector3', meta.__mul, 5, function() return a * U.Vector3(1, 2, 3) end)
            else
                count(name .. ' * number', meta.__mul, 3, function() return a * 3 end)
                count('number * ' .. name, meta.__mul, 5, function() return 3 * a end)
            end
            local _, getters = debug.getupvalue(meta.__index, 2)
            for _, getter in ipairs { 'magnitude', 'sqrMagnitude' } do
                count(name .. '.' .. getter, getters[getter], 3, function() return a[getter] end)
            end
            for _, f in ipairs { 'Dot', 'Distance', 'Cross' } do
                local function get() return class[f] end
                local ok, method = pcall(get)
                if ok then count(name .. '.' .. f, method, 3, function() return method(a, b) end) end
            end
        end
        table.sort(kept)
        return native .. ' of ' .. all .. ' in xlua.c' .. (#kept > 0 and '; C# keeps ' .. table.concat(kept, ', ') or '')";

    public static string Run()
    {
        using (var env = new LuaEnv())
            return (string)env.DoString("table.unpack = table.unpack or unpack " + Script, "maths")[0];
    }
}
