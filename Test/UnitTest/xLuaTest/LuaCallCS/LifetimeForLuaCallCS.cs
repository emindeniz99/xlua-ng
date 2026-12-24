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

namespace Coverage.LifetimeTypes
{
    // In a namespace of its own: the first use looks CS.Coverage.LifetimeTypes up,
    // which runs Lua code.
    [LuaCallCSharp]
    public class Item
    {
        public int Get()
        {
            return 7;
        }

        [LuaCallCSharp]
        public class First
        {
            public const int Value = 1;
        }

        [LuaCallCSharp]
        public class Second
        {
            public const int Value = 2;
        }
    }

    // Converted from a Lua table by reflection.
    public class Node
    {
        public int value;
        public Node next;
        public List<Node> children;
    }

    // Converted by generated code where there is any (Utils.LoadField).
    [LuaCallCSharp]
    [GCOptimize]
    public class GeneratedNode
    {
        public int value;
        public GeneratedNode next;
    }
}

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

        public static int Depth(LifetimeTypes.Node node)
        {
            int depth = 0;
            for (; node != null; node = node.next ?? (node.children == null ? null : node.children[0]))
            {
                depth++;
            }
            return depth;
        }

        public static int GeneratedDepth(LifetimeTypes.GeneratedNode node)
        {
            int depth = 0;
            for (; node != null; node = node.next)
            {
                depth++;
            }
            return depth;
        }

        public static object NewItem()
        {
            return new LifetimeTypes.Item();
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
#if !THREAD_SAFE && !HOTFIX_ENABLE
            // GetKeys gives control back in the middle of its loop, so Dispose is
            // allowed there, and the loop must not touch the closed state.
            env = new LuaEnv();
            env.DoString("t = {1, 2, 3}");
            table = env.Global.Get<LuaTable>("t");
            throws<InvalidOperationException>(() => { foreach (object key in table.GetKeys()) env.Dispose(); }, "GetKeys after Dispose");
            env = new LuaEnv();
            env.DoString("t = {1, 2, 3}");
            table = env.Global.Get<LuaTable>("t");
            throws<InvalidOperationException>(() => { foreach (int key in table.GetKeys<int>()) env.Dispose(); }, "GetKeys<int> after Dispose");
#endif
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

        // An error that stops the registration of a type (a limit, Interrupt; here a
        // hook's error, which every Lua version has) left the type without members.
        public static void InterruptedRegistration()
        {
            int failed = 0;
            for (int count = 1; ; count++)
            {
                using (var env = new LuaEnv())
                {
                    expect(count < 1000, "the script needs fewer than 1000 instructions");
                    var stopped = (bool)env.DoString(@"
                        local NewItem = CS.Coverage.Lifetime.NewItem
                        local hits = 0
                        pcall(function()
                            debug.sethook(function() debug.sethook() hits = 1 error('stopped', 0) end, '', " + count + @")
                            local value = NewItem():Get()
                            debug.sethook()
                            return value
                        end)
                        return hits > 0")[0];
                    object value = env.DoString("return CS.Coverage.Lifetime.NewItem():Get() + CS.Coverage.LifetimeTypes.Item():Get()")[0];
                    expect(Convert.ToInt32(value) == 14, "after a stop at instruction " + count);
                    // A stop after the first nested type was made: it was missing in the outer type.
                    object nested = env.DoString("local Item = CS.Coverage.LifetimeTypes.Item return Item.First.Value .. Item.Second.Value")[0];
                    expect((string)nested == "12", "nested types after a stop at instruction " + count + ": " + nested);
                    expect(Top(env) == 0, "stack " + Top(env) + " after a stop at instruction " + count);
                    if (!stopped)
                    {
                        break;
                    }
                    failed++;
                }
            }
            expect(failed > 0, "no stop");

            // C# sees the limit's own exception.
            for (long limit = 1; limit < 1000; limit++)
            {
                using (var env = new LuaEnv(new LuaOptions()))
                {
                    try
                    {
                        env.InstructionLimit = limit;
                    }
                    catch (NotSupportedException)
                    {
                        break; // Lua 5.3 and LuaJIT
                    }
                    bool stopped = false;
                    try
                    {
                        env.Global.Set("item", new LifetimeTypes.Item());
                    }
                    catch (LuaInstructionLimitException)
                    {
                        stopped = true;
                    }
                    env.InstructionLimit = 0;
                    env.Global.Set("item", new LifetimeTypes.Item());
                    expect(Convert.ToInt32(env.DoString("return item:Get()")[0]) == 7, "after limit " + limit);
                    if (!stopped)
                    {
                        break;
                    }
                }
            }
        }

        // What C# pushes outside a call may go over the memory limit: refusing it raised a Lua
        // error with no protected call around it, which reset the stack under C#.
        public static void MemoryLimitOutsideCalls()
        {
            using (var env = new LuaEnv(new LuaOptions()))
            {
                if (env.DoString("return jit")[0] != null)
                {
                    return; // no memory limit
                }
                env.DoString("t = {1, 2, 3}");
                var table = env.Global.Get<LuaTable>("t");
                int calls = 0;
                table.ForEach<int, int>((key, value) =>
                {
                    calls++;
                    env.MemoryLimit = 1;
                    for (int i = 0; i < 3; i++)
                    {
                        var e = throws<LuaException>(() => { for (int k = 0; k < 100; k++) table.Set("key" + k, new string('v', 100)); }, "Set over the limit");
                        expect(e.Message == "not enough memory", e.Message);
                    }
                    env.NewTable().Dispose();
                    throws<LuaException>(() => env.DoString("return {}"), "a call over the limit");
                    env.MemoryLimit = 0;
                });
                expect(calls == 3, calls + " calls of the action");
                expect(Top(env) == 0, "stack " + Top(env));
                expect(Convert.ToInt32(env.DoString("return #t")[0]) == 3, "the table");
            }
        }

        // LuaTable.Get and ContainsKey run __index, a call like any other: a stop
        // threw a plain Exception.
        public static void StoppedGet()
        {
            using (var env = new LuaEnv(new LuaOptions()))
            {
                env.DoString(@"t = setmetatable({}, {__index = function(t, k) if k == 'error' then error('index failed') end while true do end end})");
                var table = env.Global.Get<LuaTable>("t");
                try
                {
                    env.InstructionLimit = 10000;
                }
                catch (NotSupportedException)
                {
                    return; // Lua 5.3 and LuaJIT
                }
                throws<LuaInstructionLimitException>(() => table.Get<string, object>("x"), "Get");
                throws<LuaInstructionLimitException>(() => table.Get<string, int>("x"), "Get of a number");
                throws<LuaInstructionLimitException>(() => table.ContainsKey(1), "ContainsKey");
                env.InstructionLimit = 0;
                env.TimeLimit = TimeSpan.FromMilliseconds(20);
                throws<LuaTimeLimitException>(() => table.Get<string, object>("x"), "Get under a time limit");
                env.TimeLimit = TimeSpan.Zero;
                var e = throws<Exception>(() => table.Get<string, object>("error"), "an error of __index");
                expect(!(e is LuaException) && e.Message.Contains("get field [error] error:") && e.Message.Contains("index failed"), e.Message);
                expect(Top(env) == 0, "stack " + Top(env));
            }
        }

        // A table that contains itself, for a class whose fields lead back to the class:
        // the conversion overflowed the C# stack.
        public static void CyclicTables()
        {
            using (var env = new LuaEnv())
            {
                foreach (string build in new[] { "{value = 1, next = t}", "{value = 1, children = {t}}" })
                {
                    object[] result = env.DoString(@"
                        local function nest(depth) local t = {value = 1} for i = 2, depth do t = " + build + @" end return t end
                        local function cycle(length) local last = {value = 1} local t = last for i = 2, length do t = " + build + @" end last.next = t return t end
                        local Depth = CS.Coverage.Lifetime.Depth
                        if not pcall(Depth, {}) then return end -- no reflection
                        local ok, message = pcall(Depth, cycle(1))
                        local ok2, message2 = pcall(Depth, cycle(150))
                        return ok, message, ok2, message2, Depth(nest(200)), pcall(Depth, nest(100000))");
                    if (result != null)
                    {
                        expect(!(bool)result[0] && ((string)result[1]).Contains("the table contains itself"), "a table in itself: " + result[1]);
                        expect(!(bool)result[2] && ((string)result[3]).Contains("the table contains itself"), "a cycle of 150 tables: " + result[3]);
                        expect(Convert.ToInt32(result[4]) == 200, "200 nested tables: " + result[4]);
                        // More than the C# stack holds. The process ended here.
                        expect(!(bool)result[5] && ((string)result[6]).Contains("more than 200 tables"), "100000 nested tables: " + result[6]);
                    }
                }
                expect(Top(env) == 0, "stack " + Top(env));
            }
        }

        // Tables nested deeper than the free Lua stack slots of a C# function: generated
        // code wrote past them. In a table that contains itself, as above, it never ended.
        public static void NestedTables()
        {
            using (var env = new LuaEnv())
            {
                object depth = env.DoString(@"
                    local t = {value = 1}
                    for i = 2, 200 do t = {value = i, next = t} end
                    return CS.Coverage.Lifetime.GeneratedDepth(t)")[0];
                expect(Convert.ToInt32(depth) == 200, "200 nested tables, generated: " + depth);
                object[] deep = env.DoString(@"
                    local t = {value = 1}
                    for i = 2, 100000 do t = {value = i, next = t} end
                    return pcall(CS.Coverage.Lifetime.GeneratedDepth, t)");
                expect(!(bool)deep[0] && ((string)deep[1]).Contains("more than 200 tables"), "100000 nested tables, generated: " + deep[1]);
                // One table given many times to a call is no table that contains itself.
                object sum = env.DoString(@"
                    local t, args = {value = 1}, {}
                    for i = 1, 200 do args[i] = t end
                    return CS.Coverage.Lifetime.SumOfNodes((table.unpack or unpack)(args))")[0];
                expect(Convert.ToInt32(sum) == 200, "the same table 200 times: " + sum);
                foreach (int length in new[] { 1, 150 })
                {
                    object[] result = env.DoString(@"
                        local last = {value = 1}
                        local t = last
                        for i = 2, " + length + @" do t = {value = i, next = t} end
                        last.next = t
                        return pcall(CS.Coverage.Lifetime.GeneratedDepth, t)");
                    expect(!(bool)result[0] && ((string)result[1]).Contains("the table contains itself"), "a cycle of " + length + " tables, generated: " + result[1]);
                }
                expect(Top(env) == 0, "stack " + Top(env));
            }
        }

        public static int SumOfNodes(params LifetimeTypes.GeneratedNode[] nodes)
        {
            int sum = 0;
            foreach (var node in nodes) sum += node.value;
            return sum;
        }

        static LuaFunction recursion;

        public static void Recurse()
        {
            recursion.Call();
        }

        // C# calls Lua on the main thread, whose count of nested C calls did not include
        // those of the coroutine that called C#: the limit of 200 started again in every
        // round, and the C stack overflowed.
        public static void RecursionThroughCoroutines()
        {
            string failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using (var env = new LuaEnv())
                    {
                        if (env.DoString("return jit")[0] != null)
                        {
                            return; // LuaJIT counts only the C# functions
                        }
                        env.DoString(@"
                            levels = 0
                            function f()
                                return coroutine.wrap(function()
                                    local function nest(n)
                                        levels = levels + 1
                                        if n == 0 then return CS.Coverage.Lifetime.Recurse() end
                                        return (('x'):gsub('x', function() nest(n - 1) end))
                                    end
                                    return nest(20)
                                end)()
                            end");
                        recursion = env.Global.Get<LuaFunction>("f");
                        var e = throws<LuaException>(() => recursion.Call(), "an endless recursion");
                        expect(e.Message.Contains("C stack overflow"), e.Message);
                        int levels = env.Global.Get<int>("levels");
                        expect(levels < 250, levels + " nested C calls");
                        expect(Convert.ToInt32(env.DoString("return coroutine.wrap(function() return CS.Coverage.Lifetime.NewItem():Get() end)()")[0]) == 7, "a call after it");
                        // The main thread gets its own count back, or every such call would leave some of it behind.
                        env.DoString("for i = 1, 1000 do coroutine.wrap(function() return CS.Coverage.Lifetime.NewItem() end)() end");
                        recursion.Dispose();
                    }
                }
                catch (Exception e)
                {
                    failure = e.ToString();
                }
            }, 64 << 20);
            thread.Start();
            thread.Join();
            expect(failure == null, failure);
        }

        // THREAD_SAFE and HOTFIX_ENABLE: GetHashCode used the stack without the lock, and
        // Dispose was refused when another thread's call was running.
        public static void SharedEnv()
        {
#if THREAD_SAFE || HOTFIX_ENABLE
            var env = new LuaEnv();
            env.DoString("t = {} function f(a) return a + 1 end");
            var table = env.Global.Get<LuaTable>("t");
            var function = env.Global.Get<LuaFunction>("f");
            int hash = table.GetHashCode();
            string failure = null;
            var threads = new Thread[4];
            for (int i = 0; i < threads.Length; i++)
            {
                int id = i;
                threads[i] = new Thread(() =>
                {
                    try
                    {
                        for (int n = 0; n < 20000 && failure == null; n++)
                        {
                            if (id % 2 == 0)
                            {
                                if (table.GetHashCode() != hash) failure = "GetHashCode changed";
                            }
                            else if (function.Func<int, int>(n) != n + 1)
                            {
                                failure = "f(" + n + ")";
                            }
                        }
                    }
                    catch (Exception e)
                    {
                        failure = e.ToString();
                    }
                });
                threads[i].Start();
            }
            foreach (var thread in threads)
            {
                thread.Join();
            }
            expect(failure == null, failure);

            // Two threads that dispose one object released its reference twice, and the
            // next two objects shared it.
            for (int n = 0; n < 50; n++)
            {
                LuaTable old = env.NewTable();
                using (var both = new Barrier(2))
                {
                    var disposer = new Thread(() => { both.SignalAndWait(); old.Dispose(); });
                    disposer.Start();
                    both.SignalAndWait();
                    old.Dispose();
                    disposer.Join();
                }
                using (LuaTable first = env.NewTable(), second = env.NewTable())
                {
                    expect(!first.Equals(second), "two new tables are one after round " + n);
                }
            }

            // The first limit of an env creates its messages in Lua, which must wait for a
            // call of another thread.
            for (int n = 0; n < 100 && failure == null; n++)
            {
                using (var limited = new LuaEnv(new LuaOptions()))
                {
                    var add = limited.LoadString("local t = {} for i = 1, 20 do t[i] = {} end return ... + 1");
                    using (var both = new Barrier(2))
                    {
                        var caller2 = new Thread(() =>
                        {
                            try
                            {
                                both.SignalAndWait();
                                for (int i = 0; i < 300 && failure == null; i++)
                                {
                                    int sum = add.Func<int, int>(i);
                                    if (sum != i + 1) failure = "add(" + i + ") = " + sum;
                                }
                            }
                            catch (Exception e)
                            {
                                failure = e.ToString();
                            }
                        });
                        caller2.Start();
                        both.SignalAndWait();
                        try
                        {
                            limited.InstructionLimit = 1000000;
                        }
                        catch (NotSupportedException)
                        {
                            n = 100; // Lua 5.3 and LuaJIT
                        }
                        caller2.Join();
                    }
                }
            }
            expect(failure == null, "a limit set during a call: " + failure);

            var started = new ManualResetEvent(false);
            env.Global.Set<string, Action>("wait", () => { started.Set(); Thread.Sleep(100); });
            var caller = new Thread(() =>
            {
                try
                {
                    env.DoString("wait() f(1)");
                }
                catch (Exception e)
                {
                    failure = e.ToString();
                }
            });
            caller.Start();
            started.WaitOne();
            env.Dispose(); // waits for the call of the other thread
            caller.Join();
            expect(failure == null, failure);
#endif
        }
    }
}
