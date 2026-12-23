// What LuaEnv, LuaTable and LuaFunction do when a call fails or comes at an
// unusual time: inside an action of ForEach, in a coroutine, under a limit, on
// several threads. Random sequences of calls found each case
// (docs/research/2026-12-23-lifetime-hunt.md). Lua cases:
// StreamingAssets/luaCallCsCoverage.lua (CaseLifetime*). Each method makes its
// own environments and throws on a failure.
using System;
using System.Collections.Generic;
using System.Threading;
using XLua;

namespace Coverage
{
    [LuaCallCSharp]
    public static class Lifetime
    {
        static void expect(bool ok, string what)
        {
            if (!ok)
            {
                throw new Exception("check failed: " + what);
            }
        }

        static T throws<T>(Action action, string what) where T : Exception
        {
            try
            {
                action();
            }
            catch (T e)
            {
                return e;
            }
            throw new Exception("expected " + typeof(T).Name + ": " + what);
        }

        static int Top(LuaEnv env)
        {
            var property = typeof(LuaEnv).GetProperty("L", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            return XLua.LuaDLL.Bridge.lua_gettop((IntPtr)property.GetValue(env, null));
        }

        public static int Count(List<int> list)
        {
            return list.Count;
        }

        // A value or an environment table that cannot be pushed left the values
        // pushed before it on the Lua stack.
        public static void FailedPushes()
        {
            using (var other = new LuaEnv())
            using (var env = new LuaEnv())
            {
                LuaTable foreign = other.NewTable(), disposed = env.NewTable(), table = env.NewTable();
                disposed.Dispose();
                LuaFunction function = env.LoadString("return x");
                int top = Top(env);
                foreach (LuaTable bad in new[] { foreign, disposed })
                {
                    LuaTable value = bad;
                    throws<InvalidOperationException>(() => table.Set(1, value), "Set with a number key");
                    throws<InvalidOperationException>(() => table.Set<object, object>("key", value), "Set with an object key");
                    throws<InvalidOperationException>(() => table.SetMetaTable(value), "SetMetaTable");
                    throws<InvalidOperationException>(() => function.SetEnv(value), "SetEnv");
                    throws<InvalidOperationException>(() => env.DoString("x = 1", "chunk", value), "DoString");
                    throws<InvalidOperationException>(() => env.LoadString("x = 1", "chunk", value), "LoadString");
                    expect(Top(env) == top, "stack " + Top(env) + ", expected " + top);
                }
                expect(!table.ContainsKey(1) && !table.ContainsKey("key"), "nothing was set");
                table.Set("x", 3);
                function.SetEnv(table);
                expect(Convert.ToInt32(function.Call()[0]) == 3, "the function still works");
            }
        }

        // Dispose in the action of ForEach closed the state that ForEach went on with.
        public static void DisposeInForEach()
        {
            var env = new LuaEnv();
            env.DoString("t = {1, 2, 3}");
            var table = env.Global.Get<LuaTable>("t");
            int calls = 0;
            table.ForEach<int, int>((key, value) =>
            {
                calls++;
                throws<InvalidOperationException>(() => env.Dispose(), "Dispose in ForEach");
                table.ForEach<int, int>((k, v) => { });
            });
            expect(calls == 3, calls + " calls of the action");
            throws<ArgumentException>(() => table.ForEach<int, int>((key, value) => { throw new ArgumentException(); }), "the action's exception");
            env.Dispose();
        }

        // An error of __len, for a table that a coroutine passes as a list, was read
        // from the stack of the main thread, which then got the coroutine's size.
        public static void LengthErrorInCoroutine()
        {
            using (var env = new LuaEnv())
            {
                object[] result = env.DoString(@"
                    local bad = setmetatable({1}, {__len = function() error('len failed') end})
                    local resume = coroutine.wrap(function(...)
                        local a, b, c, d, e, f, g, h, i, j = 1, 2, 3, 4, 5, 6, 7, 8, 9, 10
                        local ok, message = pcall(CS.Coverage.Lifetime.Count, bad)
                        coroutine.yield(ok, tostring(message), ...)
                    end)
                    return resume('first', 'second')");
                if (env.DoString("return jit")[0] == null) // LuaJIT ignores __len of a table
                {
                    expect(!(bool)result[0] && ((string)result[1]).Contains("len failed"), "the error: " + result[1]);
                }
                expect((string)result[2] == "first" && (string)result[3] == "second", "the coroutine's arguments");
                expect(Top(env) == 0, "stack " + Top(env));
            }
        }
    }
}
