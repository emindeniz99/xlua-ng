// The payload of Test/Native/coreclr_reload.py, loaded into a collectible
// AssemblyLoadContext by Host.cs. Each mode is one thing a CoreCLR editor or
// player does to xLua between two code reloads.
using System;
using System.Collections;
using System.Collections.Generic;
using XLua;

[CSharpCallLua]
public interface IReloadCounter
{
    int Add(int a, int b);
    int Total { get; set; }
}

[CSharpCallLua]
public delegate int ReloadAdd(int a, int b);

[CSharpCallLua]
public delegate int ReloadMap(int x);

public class ReloadThrower : IEnumerable
{
    public static int StaticField;
    public int Field;

    public ReloadThrower() { }
    public ReloadThrower(int fail) { throw new InvalidOperationException("constructor"); }

    public int Method() { throw new InvalidOperationException("method"); }
    public static int StaticMethod() { throw new InvalidOperationException("static method"); }
    public T Generic<T>(T value) { throw new InvalidOperationException("generic method"); }
    public int Property
    {
        get { throw new InvalidOperationException("getter"); }
        set { throw new InvalidOperationException("setter"); }
    }
    public int this[int index]
    {
        get { throw new InvalidOperationException("indexer get"); }
        set { throw new InvalidOperationException("indexer set"); }
    }
    public static ReloadThrower operator +(ReloadThrower a, ReloadThrower b) { throw new InvalidOperationException("operator"); }
    public event Action Event
    {
        add { throw new InvalidOperationException("event add"); }
        remove { throw new InvalidOperationException("event remove"); }
    }
    public override string ToString() { throw new InvalidOperationException("ToString"); }
    public IEnumerator GetEnumerator() { throw new InvalidOperationException("GetEnumerator"); }
    public ReloadMap Callback = x => { throw new InvalidOperationException("delegate"); };
    public int Call(ReloadMap f) { return f(1); }
}

public class ReloadBadInit
{
    static ReloadBadInit() { throw new InvalidOperationException("static constructor"); }
    public static int Value = 1;
}

public class ReloadFinalizable
{
    public static int Finalized;
    ~ReloadFinalizable() { Finalized++; }
}

public static class Payload
{
    static int runs;                 // not reset between two runs in one context
    static LuaEnv forgotten;         // an env that play mode left behind

    public static string Run(string mode, int round)
    {
        try
        {
            switch (mode)
            {
                case "idle": break;  // the harness itself: a context that ran no xLua code unloads
                case "state": using (var env = new LuaEnv()) { } break;
                case "bridge": Bridge(); break;
                case "access": using (var env = new LuaEnv()) { AccessCalls(env); GC.Collect(); GC.WaitForPendingFinalizers(); } break;
                case "throw": Throw(); break;
                case "twice": Bridge(); Bridge(); break;
                case "forgotten": Forgotten(); break;
                case "threads": Threads(); break;
#if XLUA_LUASCRIPT
                case "luascript": Script(); break;
#endif
                default: return "unknown mode";
            }
            runs++;
            return "ok";
        }
        catch (Exception e)
        {
            return "FAILED " + e;
        }
    }

    static void Check(bool condition, string what)
    {
        if (!condition) throw new Exception("check failed: " + what);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void AccessCalls(LuaEnv env)
    {
        ReloadInternal.Run(env);
    }

    // Scripts, reflection calls, Reflection.Emit bridges, delegates in both directions.
    static void Bridge()
    {
        var env = new LuaEnv();
        try
        {
            BridgeCalls(env);
        }
        finally
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            env.Dispose();
        }
    }

    // In a method of its own: no local of it keeps a bridge alive when the env is disposed.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void BridgeCalls(LuaEnv env)
    {
        {
            object[] r = env.DoString("return 1 + 1, CS.System.Math.Max(3, 4), CS.System.String.Format('{0}-{1}', 'a', 2)");
            Check(Convert.ToInt32(r[0]) == 2 && Convert.ToInt32(r[1]) == 4 && (string)r[2] == "a-2", "reflection calls");
            env.DoString(@"
                function add(a, b) return a + b end
                counter = { Total = 5, Add = function(self, a, b) self.Total = self.Total + a + b; return self.Total end }
                local t = CS.ReloadThrower()
                t.Field = 7
                CS.ReloadThrower.StaticField = t.Field + 1
                held = t
                local list = CS.System.Collections.Generic.List(CS.System.Int32)()
                list:Add(3); list:Add(4)
                sum = 0
                for _, v in pairs(list) do sum = sum + v end
                called = t:Call(function(x) return x + 41 end)
            ");
            Check(ReloadThrower.StaticField == 8, "static field write");
            // By name Lua must get this context's type, not one of older code that is still loaded.
            Check((Type)env.DoString("return typeof(CS.ReloadThrower)")[0] == typeof(ReloadThrower), "the type of another context");
            Check(env.Global.Get<int>("sum") == 7 && env.Global.Get<int>("called") == 42, "enumerator and delegate argument");
            var add = env.Global.Get<ReloadAdd>("add");
            Check(add(2, 3) == 5, "delegate bridge");
            var func = env.Global.Get<Func<object, object, object>>("add");
            Check(Convert.ToInt32(func(20, 3)) == 23, "generic delegate bridge");
            var counter = env.Global.Get<IReloadCounter>("counter");
            Check(counter.Add(1, 2) == 8 && counter.Total == 8, "interface bridge");
            counter.Total = 1;
            Check(env.Global.GetInPath<int>("counter.Total") == 1, "interface property");
            using (var table = env.NewTable())
            {
                table.Set("k", new ReloadFinalizable());
                Check(table.Get<ReloadFinalizable>("k") != null, "object round trip");
            }
            var held = env.Global.Get<ReloadThrower>("held");
            Check(held.Field == 7, "held object");
            // Callbacks must survive collections: nothing but native code holds their pointers.
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                env.Tick();
                env.DoString("local t = CS.ReloadThrower(); t.Field = 1; assert(CS.System.Math.Abs(-2) == 2); collectgarbage()");
            }
        }
    }

    // An exception in every kind of C# callback must become a Lua error.
    static void Throw()
    {
        var env = new LuaEnv();
        try
        {
            ThrowCalls(env);
        }
        finally
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            env.Dispose();
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void ThrowCalls(LuaEnv env)
    {
        {
            env.AddLoader((ref string path) => { if (path == "reload_bad_module") throw new InvalidOperationException("loader"); return null; });
            string[] cases =
            {
                "method|local t = CS.ReloadThrower(); t:Method()",
                "static method|CS.ReloadThrower.StaticMethod()",
                "constructor|CS.ReloadThrower(1)",
                "getter|local t = CS.ReloadThrower(); return t.Property",
                "setter|local t = CS.ReloadThrower(); t.Property = 1",
                "indexer get|local t = CS.ReloadThrower(); return t[1]",
                "indexer set|local t = CS.ReloadThrower(); t[1] = 2",
                "operator|local t = CS.ReloadThrower(); return t + t",
                "event add|local t = CS.ReloadThrower(); t:Event('+', function() end)",
                "event remove|local t = CS.ReloadThrower(); t:Event('-', function() end)",
                "ToString|local t = CS.ReloadThrower(); return tostring(t)",
                "GetEnumerator|local t = CS.ReloadThrower(); for k, v in pairs(t) do end",
                "delegate|local t = CS.ReloadThrower(); return t.Callback(1)",
                "generic method|local t = CS.ReloadThrower(); local g = xlua.get_generic_method(CS.ReloadThrower, 'Generic'); return g(CS.System.Int32)(t, 1)",
                "static constructor|return CS.ReloadBadInit.Value",
                "loader|require 'reload_bad_module'",
                "lua error in a C# delegate call|local t = CS.ReloadThrower(); return t:Call(function(x) error('from lua') end)",
                "bad argument|CS.System.Math.Max({}, {})",
                "template.compile|template.compile(nil)",
                "template.compile of a table|template.compile({})",
                "template.execute|template.execute(1)",
                "xlua.load_assembly|xlua.load_assembly('No.Such.Assembly')",
                "xlua.cast|xlua.cast(CS.ReloadThrower(), typeof(CS.System.String)):Trim()",
            };
            foreach (string c in cases)
            {
                int bar = c.IndexOf('|');
                string name = c.Substring(0, bar), code = c.Substring(bar + 1);
                // Through pcall, so that the error crosses the native frames as a Lua error.
                object[] r = env.DoString("local ok, err = pcall(function() " + code + " end) return ok, tostring(err)", name);
                Check(!(bool)r[0], name + " did not fail");
                // And unprotected: DoString must throw, and the env must go on working.
                bool thrown = false;
                try { env.DoString(code, name); }
                catch (Exception) { thrown = true; }
                Check(thrown, name + " did not throw from DoString");
                Check(Convert.ToInt32(env.DoString("return 40 + 2")[0]) == 42, name + " left the env broken");
            }
            // An exception thrown by C# under a Lua function that C# called through a delegate.
            env.DoString("function relay() CS.ReloadThrower.StaticMethod() end");
            var relay = env.Global.Get<Action>("relay");
            bool relayed = false;
            try { relay(); }
            catch (Exception) { relayed = true; }
            Check(relayed, "delegate bridge did not rethrow");
        }
    }

    // Leaving play mode without Dispose: the statics keep the env, and the next
    // run in the same context makes another one.
    static void Forgotten()
    {
        if (forgotten != null)
        {
            Check(Convert.ToInt32(forgotten.DoString("return n")[0]) == runs, "the forgotten env lost its state");
        }
        var env = new LuaEnv();
        env.DoString("n = " + (runs + 1) + "; held = CS.ReloadThrower()");
        forgotten = env;
        Bridge();
    }

    // An env on each of four threads: at the same time with THREAD_SAFE, else one after another.
    static void Threads()
    {
        var threads = new System.Threading.Thread[4];
        var errors = new List<Exception>();
        for (int i = 0; i < threads.Length; i++)
        {
            threads[i] = new System.Threading.Thread(() =>
            {
                try { Bridge(); }
                catch (Exception e) { lock (errors) errors.Add(e); }
            });
            threads[i].Start();
#if !THREAD_SAFE && !HOTFIX_ENABLE
            // Without the defines only one thread may be in xLua at a time: here the
            // first use of xLua in this context is on a background thread (its static
            // constructors run there), and each later env has a thread of its own.
            threads[i].Join();
#endif
        }
        foreach (var t in threads) t.Join();
        if (errors.Count > 0) throw errors[0];
    }

#if XLUA_LUASCRIPT
    // LuaScript: the process-wide dispatcher and resolver, and the watchdog thread.
    static void Script()
    {
        using (var lua = new LuaScript(new LuaOptions { MemoryLimit = 4 << 20, InstructionLimit = 100000000, TimeLimit = TimeSpan.FromMilliseconds(50) }))
        {
            lua.Register<long, long>("level", id => id + 5);
            lua.Register<long, long>("fail", id => { throw new InvalidOperationException("host function"); });
            lua.ModuleResolver = (string name, out string code, out string chunk) =>
            {
                chunk = name;
                if (name == "bad") throw new InvalidOperationException("resolver");
                code = "return { value = 9 }";
                return name == "good";
            };
            lua.Load("function reward(id) return level(id) * 10 + require('good').value end\n" +
                     "function broken(id) return fail(id) end\n" +
                     "function unresolved() return require('bad') end\n" +
                     "function spin() while true do end end", "rules");
            Check(lua.Call<long>("reward", 7) == 129, "LuaScript call");
            bool thrown = false;
            try { lua.Call<long>("broken", 1); } catch (LuaException) { thrown = true; }
            Check(thrown, "host function exception");
            thrown = false;
            try { lua.Call("unresolved"); } catch (LuaException) { thrown = true; }
            Check(thrown, "resolver exception");
            thrown = false;
            try { lua.Call("spin"); } catch (LuaLimitException) { thrown = true; }
            Check(thrown, "time limit");
            Check(lua.Call<long>("reward", 1) == 69, "LuaScript after the limit");
        }
    }
#endif
}

// Types that are not public: Mono lets emitted code use them, CoreCLR checks access.
[CSharpCallLua]
internal interface IReloadInternal
{
    int Twice(int x);
}

[CSharpCallLua]
internal delegate int ReloadInternalMap(int x);

internal class ReloadInternal
{
    // The source generator refuses a private type (XLSG002): only an emitted bridge can serve it.
#if !XLUA_RELOAD_SOURCE_GEN
    [CSharpCallLua]
#endif
    private delegate string PrivateJoin(string a, string b);

    int secret = 5;
    int Secret(int x) { return x + secret; }
    internal static int Shared(int x) { return x * 3; }

    public static void Run(LuaEnv env)
    {
        env.DoString(@"
            internal_impl = { Twice = function(self, x) return x * 2 end }
            function internal_map(x) return x + 100 end
            function private_join(a, b) return a .. b end
            local o = CS.ReloadInternal()
            xlua.private_accessible(CS.ReloadInternal)
            internal_sum = o:Secret(1) + CS.ReloadInternal.Shared(2) + o.secret
        ");
        if (env.Global.Get<int>("internal_sum") != 17) throw new Exception("check failed: private members");
        if (env.Global.Get<IReloadInternal>("internal_impl").Twice(21) != 42) throw new Exception("check failed: internal interface bridge");
        if (env.Global.Get<ReloadInternalMap>("internal_map")(1) != 101) throw new Exception("check failed: internal delegate bridge");
#if !XLUA_RELOAD_SOURCE_GEN
        if (env.Global.Get<PrivateJoin>("private_join")("a", "b") != "ab") throw new Exception("check failed: private delegate bridge");
#endif
    }
}
