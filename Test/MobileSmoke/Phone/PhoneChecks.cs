// The checks of the phone test (Test/MobileSmoke/PHONE.md): what can differ on a
// phone, where IL2CPP compiles C# ahead of time, Unity strips unused code, and
// stacks and memory are small. Each check is independent and throws when it
// fails. PhoneTest.cs runs one per frame; Test/Native/phone_check.py runs all of
// them on .NET and Mono.
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using XLua;

public sealed class PhoneCheck
{
    public readonly string Name;
    public readonly Func<string> Run;   // returns a detail for the report, or null
    public PhoneCheck(string name, Func<string> run) { Name = name; Run = run; }
}

// Thrown by a check that this build cannot run, with the reason.
public sealed class PhoneNotRun : Exception
{
    public PhoneNotRun(string why) : base(why) { }
}

public static class PhoneChecks
{
    public static List<PhoneCheck> All()
    {
        return new List<PhoneCheck>
        {
            new PhoneCheck("Lua starts", Start),
            new PhoneCheck("Generated bindings", Generated),
            new PhoneCheck("Reflection bindings", Reflected),
            new PhoneCheck("Overloads and out values", Overloads),
            new PhoneCheck("Numbers, enums, 64 bits", Numbers),
            new PhoneCheck("Structs", Structs),
            new PhoneCheck("Lua functions as delegates", Delegates),
            new PhoneCheck("Events and interfaces", EventsAndInterfaces),
            new PhoneCheck("Strings with zeros, UTF-8", Strings),
            new PhoneCheck("C# errors in Lua", CSharpErrors),
            new PhoneCheck("Lua errors in C#", LuaErrors),
            new PhoneCheck("Errors through both sides", NestedErrors),
            new PhoneCheck("Deep recursion", DeepRecursion),
            new PhoneCheck("Coroutines", Coroutines),
            new PhoneCheck("Two LuaEnv", TwoEnvs),
            new PhoneCheck("Garbage collection", Garbage),
            new PhoneCheck("LuaEnv memory limit", EnvMemoryLimit),
            new PhoneCheck("LuaEnv instruction, time limit", EnvLimits),
            new PhoneCheck("LuaScript", Script),
            new PhoneCheck("LuaScript sandbox", ScriptSandbox),
            new PhoneCheck("LuaScript limits", ScriptLimits),
            new PhoneCheck("LuaScript interrupt", ScriptInterrupt),
        };
    }

    static void Is(object expected, object actual, string what)
    {
        string e = Convert.ToString(expected, System.Globalization.CultureInfo.InvariantCulture);
        string a = Convert.ToString(actual, System.Globalization.CultureInfo.InvariantCulture);
        if (e != a) throw new Exception(what + ": expected <" + e + ">, got <" + a + ">");
    }

    static void True(bool ok, string what)
    {
        if (!ok) throw new Exception(what);
    }

    static T Throws<T>(Action action, string what) where T : Exception
    {
        try { action(); }
        catch (T e) { return e; }
        catch (Exception e) { throw new Exception(what + ": expected " + typeof(T).Name + ", got " + e.GetType().Name + ": " + e.Message); }
        throw new Exception(what + ": expected " + typeof(T).Name + ", got no error");
    }

    // The first result of a chunk, as text; tostring in Lua, so that 1 and 1.0 differ.
    static string Lua(LuaEnv env, string expression)
    {
        return (string)env.DoString("return tostring(" + expression + ")", "phone")[0];
    }

    static void Env(Action<LuaEnv> body, LuaOptions options = null)
    {
        LuaEnv env;
        // LuaJIT has no limits.
        try { env = new LuaEnv(options); }
        catch (NotSupportedException e) { throw new PhoneNotRun(e.Message); }
        using (env) body(env);
    }

    // LuaJIT has one kind of number, 5.4 and 5.5 write 2.0 for a float.
    static string Whole(string text) { return text.Replace(".0", ""); }

    static string Start()
    {
        string version = null;
        Env(env =>
        {
            version = Lua(env, "_VERSION");
            Is("42", Lua(env, "6 * 7"), "6 * 7");
        });
        return version;
    }

    static string Generated()
    {
        Env(env =>
        {
            Is("nil", Lua(env, "CS.PhoneApi.Hidden"), "a [BlackList] member, which only a generated wrapper leaves out");
            Is("5", Lua(env, "CS.PhoneApi.Add(2, 3)"), "static method");
            Is("8", Lua(env, "CS.PhoneApi():Plus(7)"), "instance method");
            Is("ann", Lua(env, "CS.PhoneApi('ann').Name"), "constructor and property");
            env.DoString("local o = CS.PhoneApi() o.Prop = 9 o.Field = 4 assert(o.Prop + o.Field == 13) CS.PhoneApi.Counter = 3");
            Is(3, PhoneApi.Counter, "static field");
            Is("phone:HI", Lua(env, "CS.PhoneApi():Shout('hi')"), "extension method");
            Is("reflected:x", Lua(env, "CS.PhoneApi.OnlyByReflection('x')"), "[DoNotGen] method");
        });
        return null;
    }

    static string Reflected()
    {
        Env(env =>
        {
            Is("12", Lua(env, "CS.PhoneReflected(5):Plus(7)"), "constructor and method");
            Is("t", Lua(env, "(function() local r = CS.PhoneReflected() r.Text = 't' r.Value = 2 return r.Text end)()"), "property and field");
            Is("int string", Lua(env, "CS.PhoneReflected.Kind(1) .. ' ' .. CS.PhoneReflected.Kind('a')"), "overloads");
            Is("String", Lua(env, "xlua.get_generic_method(CS.PhoneReflected, 'NameOf')(CS.System.String)()"), "generic method");
            Is("3 2", Lua(env, "(function() local l = CS.PhoneReflected():Numbers() return l.Count .. ' ' .. l[1] end)()"), "List<int>");
        });
        return null;
    }

    static string Overloads()
    {
        Env(env =>
        {
            Is("int double string PhoneApi", Lua(env, "(function() local W = CS.PhoneApi.Which return W(1) .. ' ' .. W(1.5) .. ' ' .. W('a') .. ' ' .. W(CS.PhoneApi()) end)()"), "overloads");
            Is("10", Lua(env, "CS.PhoneApi.Sum(1, 2, 3, 4)"), "params");
            Is("true 4 6", Lua(env, "(function() local ok, q, n = CS.PhoneApi.Divide(12, 3, 5) return tostring(ok) .. ' ' .. q .. ' ' .. n end)()"), "out and ref");
        });
        return null;
    }

    static string Numbers()
    {
        Env(env =>
        {
            Is(long.MaxValue, Lua(env, "CS.PhoneApi.Big(CS.PhoneApi.Largest())"), "long");
            True((bool)env.DoString("return CS.PhoneApi.IsLargest(CS.PhoneApi.BigUnsigned(CS.PhoneApi.LargestUnsigned()))")[0], "ulong");
            Is(1.6m, env.DoString("return CS.PhoneApi.Money(CS.PhoneApi.Money(1.4))")[0], "decimal");
            Is("On", Lua(env, "CS.PhoneApi.Next(CS.PhoneMode.Off)").Split(':')[0], "enum");
            Is("On", Lua(env, "CS.PhoneMode.__CastFrom('On')").Split(':')[0], "enum from a name");
            True(!(bool)env.DoString("return (pcall(CS.PhoneApi.Add, 1.5, 2))")[0], "1.5 is no int argument");
        });
        return null;
    }

    static string Structs()
    {
        Env(env =>
        {
            Is("2 4 6", Whole(Lua(env, "(function() local v = CS.PhoneApi.Scale({x = 1, y = 2, z = 3}, 2) return v.x .. ' ' .. v.y .. ' ' .. v.z end)()")), "struct from a table and back");
            Is("5", Whole(Lua(env, "(function() local v = CS.PhoneVec() v.y = 5 return CS.PhoneApi.Scale(v, 1).y end)()")), "struct field");
            Is("42", Lua(env, "CS.PhoneApi.ReadHidden(CS.PhoneApi.NewHidden(42))"), "a struct whose value is in a property");
            Is("nil 6", Lua(env, "tostring(CS.PhoneApi.Maybe(nil)) .. ' ' .. tostring(CS.PhoneApi.Maybe(5))"), "int?");
            Is("2 7", Whole(Lua(env, "(function() local a = CS.PhoneApi.Two() local x = a[1].x a[0] = {x = 7} return x .. ' ' .. a[0].x end)()")), "array of structs");
        });
        return null;
    }

    static string Delegates()
    {
        Env(env =>
        {
            DelegateCalls(env);
            env.FullGc();
        });
        return null;
    }

    // In its own frame, so that no delegate is alive when the LuaEnv is disposed.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void DelegateCalls(LuaEnv env)
    {
        env.DoString("function twice(x) return x * 2 end function same(v) return v end"
            + " function outs(a, c) return a > 0, a + 1, c .. '!' end");
        Is(42, env.Global.Get<PhoneFunc>("twice")(21), "delegate");
        Is(3, env.Global.Get<PhoneVecFunc>("same")(new PhoneVec { x = 1, y = 2, z = 3 }).z, "delegate with a struct");
        int b;
        string c = "c";
        True(env.Global.Get<PhoneOutFunc>("outs")(1, out b, ref c), "delegate result next to out and ref");
        Is("2 c!", b + " " + c, "out and ref of a delegate");
        Is("11", Lua(env, "CS.PhoneApi.Apply(function(x) return x + 1 end, 10)"), "Lua function as an argument");
        Is("a!", env.Global.Get<Func<string, string>>("tostring")("a!"), "Func<string, string>, which nothing configures");
    }

    static string EventsAndInterfaces()
    {
        Env(env =>
        {
            Is("7", Lua(env, "(function() local got = 0 local o = CS.PhoneApi() local function h(x) got = got + x end"
                + " o:Changed('+', h) o:Raise(7) o:Changed('-', h) o:Raise(100) return got end)()"), "event");
            InterfaceCalls(env);
            env.FullGc();
        });
        return null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void InterfaceCalls(LuaEnv env)
    {
        env.DoString("script = {Level = 3, Twice = function(self, x) return x * self.Level end}");
        var script = env.Global.Get<IPhoneScript>("script");
        script.Level = 5;
        Is(20, script.Twice(4), "a Lua table as an interface");
    }

    static string Strings()
    {
        Env(env =>
        {
            Is(3, Lua(env, "CS.PhoneApi.Length('a\\0b')"), "a zero inside a string for C#");
            env.Global.Set("s", "x\0y");
            Is("3 0", Lua(env, "#s .. ' ' .. s:byte(2)"), "a zero inside a string for Lua");
            const string text = "Gr\u00fc\u00dfe \u4e16\u754c \ud83d\ude00";
            env.Global.Set("u", text);
            Is(text, Lua(env, "u"), "UTF-8 both ways");
            Is(Encoding.UTF8.GetByteCount(text), Lua(env, "#u"), "UTF-8 bytes in Lua");
            Is("3 255 0 1", Lua(env, "(function() local b = CS.PhoneApi.Bytes('\\1\\0\\255') return #b .. ' ' .. b:byte(1) .. ' ' .. b:byte(2) .. ' ' .. b:byte(3) end)()"), "byte[]");
            Is(1 << 20, Lua(env, "CS.PhoneApi.Length(('x'):rep(1 << 20))"), "one megabyte");
        });
        return null;
    }

    static string CSharpErrors()
    {
        Env(env =>
        {
            string e = Lua(env, "select(2, pcall(CS.PhoneApi.Fail, 5))");
            True(e.Contains("c# exception") && e.Contains("phone-fail-5"), "a C# exception as a Lua error: " + e);
            e = Lua(env, "select(2, pcall(CS.PhoneApi.FailWithoutText))");
            True(e.Contains("PhoneBadException"), "an exception whose text throws: " + e);
            e = Lua(env, "select(2, pcall(function() return CS.PhoneReflected.Kind({}) end))");
            True(e.Contains("invalid arguments"), "wrong arguments: " + e);
            // The jump over the C# frames must leave a usable state, many times.
            Is("1000", Lua(env, "(function() local n = 0 for i = 1, 1000 do if not pcall(CS.PhoneApi.Fail, i) then n = n + 1 end end return n end)()"), "1000 exceptions");
        });
        return null;
    }

    static string LuaErrors()
    {
        Env(env =>
        {
            var e = Throws<LuaException>(() => env.DoString("local t = nil; return t.x", "where"), "an error in Lua");
            True(e.Message.Contains("where") && e.Message.Contains("attempt to index"), "its message: " + e.Message);
            Throws<LuaException>(() => env.DoString("return +"), "a syntax error");
            Is("2", Lua(env, "1 + 1"), "the LuaEnv after the errors");
        });
        return null;
    }

    static string NestedErrors()
    {
        Env(env =>
        {
            // Lua, C#, Lua, C#, exception.
            string e = Lua(env, "select(2, pcall(CS.PhoneApi.Call, function(x) return CS.PhoneApi.Fail(x) end, 9))");
            True(e.Contains("phone-fail-9"), "through Lua, C#, Lua and C#: " + e);
            Is("caught", Lua(env, "CS.PhoneApi.Call(function(x) return pcall(CS.PhoneApi.Fail, x) or 'caught' end, 1)"), "caught in the middle");
            if (Lua(env, "_VERSION") != "Lua 5.1" && Lua(env, "_VERSION") != "Lua 5.3") Is("closed", Lua(env, "(function() local s = 'open' pcall(function() local c <close> = setmetatable({}, {__close = function() s = 'closed' end}) CS.PhoneApi.Fail(1) end) return s end)()"), "<close> runs");
        });
        return null;
    }

    static string DeepRecursion()
    {
        string depth = null;
        Env(env =>
        {
            string e = Lua(env, "select(2, pcall(function() local function f() return 1 + f() end return f() end))");
            True(e.Contains("stack overflow"), "endless recursion in Lua: " + e);
            // Lua to C# to Lua again uses the thread's own stack, which is small on phones.
            depth = Lua(env, "(function() local n = 0 local function f(x) n = n + 1 return CS.PhoneApi.Call(f, x) end pcall(f, 1) return n end)()");
            True(int.Parse(depth) > 20, "calls through both sides before the limit: " + depth);
            Is("2", Lua(env, "1 + 1"), "the LuaEnv after the recursion");
        });
        return "Lua to C# to Lua " + depth + " deep";
    }

    static string Coroutines()
    {
        Env(env =>
        {
            Is("1 2 3 dead", Lua(env, "(function() local co = coroutine.create(function() for i = 1, 3 do coroutine.yield(CS.PhoneApi.Add(i, 0)) end end) local t = {}"
                + " while true do local ok, v = coroutine.resume(co) if not v then break end t[#t + 1] = v end return table.concat(t, ' ') .. ' ' .. coroutine.status(co) end)()"), "yield between C# calls");
            Is("false", Lua(env, "(coroutine.resume(coroutine.create(function() CS.PhoneApi.Fail(1) end)))"), "a C# exception in a coroutine");
            Is("2000", Lua(env, "(function() local n = 0 for i = 1, 2000 do coroutine.wrap(function() coroutine.yield() n = n + 1 end)() end"
                + " local c = {} for i = 1, 2000 do c[i] = coroutine.wrap(function() coroutine.yield() n = n + 1 end) c[i]() end for i = 1, 2000 do c[i]() end return n end)()"), "2000 coroutines");
        });
        return null;
    }

    static string TwoEnvs()
    {
        using (var a = new LuaEnv())
        {
            using (var b = new LuaEnv())
            {
                a.DoString("x = 1");
                b.DoString("x = 2 o = CS.PhoneApi('b')");
                Is("1 2", Lua(a, "x") + " " + Lua(b, "x"), "globals");
                Is("b", Lua(b, "o.Name"), "an object of the second LuaEnv");
            }
            Is("1 5", Lua(a, "x") + " " + Lua(a, "CS.PhoneApi.Add(2, 3)"), "the first after the second is gone");
        }
        for (int i = 0; i < 20; i++) Env(env => Is("3", Lua(env, "CS.PhoneApi.Add(1, 2)"), "LuaEnv number " + i));
        return null;
    }

    static string Garbage()
    {
        Env(env =>
        {
            env.DoString("for i = 1, 20000 do local o = CS.PhoneApi() o.Prop = i end collectgarbage()");
            env.Tick();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            env.Tick();
            env.DoString("kept = {} for i = 1, 1000 do kept[i] = CS.PhoneApi('o' .. i) end collectgarbage()");
            Is("o1 o1000", Lua(env, "kept[1].Name .. ' ' .. kept[1000].Name"), "kept objects");
            env.DoString("kept = nil collectgarbage() collectgarbage()");
            double kb = env.Memroy;
            True(kb < 20000, "Lua memory after collection: " + kb + " KB");
        });
        return null;
    }

    static string EnvMemoryLimit()
    {
        Env(env =>
        {
            var e = Throws<LuaException>(() => env.DoString("local t = {} for i = 1, 1e7 do t[i] = ('x'):rep(64) .. i end"), "a memory limit");
            True(e.Message.Contains("not enough memory"), "its message: " + e.Message);
            env.DoString("collectgarbage()");
            Is("2", Lua(env, "1 + 1"), "the LuaEnv after the limit");
        }, new LuaOptions { MemoryLimit = 8 << 20 });
        return null;
    }

    static string EnvLimits()
    {
        Env(env =>
        {
            Throws<LuaInstructionLimitException>(() => env.DoString("while true do end"), "an instruction limit");
            Is("2", Lua(env, "1 + 1"), "the LuaEnv after the limit");
        }, new LuaOptions { InstructionLimit = 5000000 });
        long ms = 0;
        Env(env =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Throws<LuaTimeLimitException>(() => env.DoString("while true do end"), "a time limit");
            ms = watch.ElapsedMilliseconds;
            True(ms < 2000, "a 100 ms limit took " + ms + " ms");
        }, new LuaOptions { TimeLimit = TimeSpan.FromMilliseconds(100) });
        return "100 ms limit stopped after " + ms + " ms";
    }

#if XLUA_LUASCRIPT
    static string Script()
    {
        using (var lua = NewScript(new LuaOptions()))
        {
            lua.Load("function add3(a, b, c) return a + b + c end function greet(s) return 'hello ' .. s end", "phone");
            Is(42, lua.Call<long>("add3", 1, 2, 39), "Call<long>");
            Is("hello phone", lua.Call<string>("greet", "phone"), "Call<string>");
            lua.Register<long, long, long>("mul", (a, b) => a * b);
            lua.Register("shout", (ref LuaCall call) => call.Return(call.GetString(0).ToUpperInvariant() + "!"));
            lua.Register("fail", () => { throw new InvalidOperationException("from C#"); });
            Is("42OK!", lua.Load<string>("return mul(7, 6) .. shout('ok')", "host"), "Register");
            Is("false", lua.Load<string>("return tostring((pcall(fail)))", "fail"), "a C# exception in a host function");
            Throws<LuaSyntaxException>(() => lua.Load("return +", "bad"), "a syntax error");
        }
        return null;
    }

    static string ScriptSandbox()
    {
        using (var lua = NewScript(new LuaOptions()))
        {
            Is("nil nil nil nil nil nil", lua.Load<string>("return type(io) .. ' ' .. type(os) .. ' ' .. type(debug) .. ' ' .. type(package) .. ' ' .. type(dofile) .. ' ' .. type(CS)", "libs"), "what a script must not reach");
            Throws<LuaSyntaxException>(() => lua.Load("\x1bLua", "bytecode"), "bytecode");
            True(lua.Load<bool>("return load('\\27Lua', 'b', 'b') == nil", "loadb"), "bytecode through load");
            True(lua.Load<bool>("return not pcall(function() string.len = nil end) or ('a'):len() == 1", "strings"), "the string library stays usable");
        }
        return null;
    }

    static string ScriptLimits()
    {
        using (var lua = NewScript(new LuaOptions { MemoryLimit = 1 << 20 }))
        {
            var e = Throws<LuaMemoryLimitException>(() => lua.Load("local t = {} for i = 1, 1e7 do t[i] = ('x'):rep(64) .. i end", "memory"), "a memory limit");
            True(e.MemoryUsed <= (1 << 20) + 16384, "memory used " + e.MemoryUsed);
            True(lua.Load<bool>("return not pcall(function() return ('x'):rep(1 << 24) end)", "pcall"), "pcall catches a memory error");
        }
        using (var lua = NewScript(new LuaOptions { InstructionLimit = 1000000 }))
            Throws<LuaInstructionLimitException>(() => lua.Load("while true do pcall(function() while true do end end) end", "spin"), "an instruction limit through pcall");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        using (var lua = NewScript(new LuaOptions { TimeLimit = TimeSpan.FromMilliseconds(100) }))
            Throws<LuaTimeLimitException>(() => lua.Load("while true do end", "time"), "a time limit");
        True(watch.ElapsedMilliseconds < 2000, "a 100 ms limit took " + watch.ElapsedMilliseconds + " ms");
        return "100 ms limit stopped after " + watch.ElapsedMilliseconds + " ms";
    }

    static string ScriptInterrupt()
    {
        // The other limits end the call when Interrupt does not work.
        using (var lua = NewScript(new LuaOptions { TimeLimit = TimeSpan.FromSeconds(10) }))
        using (var started = new System.Threading.ManualResetEvent(false))
        {
            lua.Register("started", (ref LuaCall call) => { started.Set(); });
            var thread = new System.Threading.Thread(() =>
            {
                if (!started.WaitOne(10000)) return;
                System.Threading.Thread.Sleep(20);
                lua.Interrupt();
            });
            thread.Start();
            try { Throws<LuaInterruptedException>(() => lua.Load("started() while true do end", "interrupt"), "Interrupt from another thread"); }
            finally { started.Set(); thread.Join(); }
        }
        return null;
    }

    static LuaScript NewScript(LuaOptions options)
    {
        try { return new LuaScript(options); }
        catch (NotSupportedException e) { throw new PhoneNotRun(e.Message); }
    }
#else
    const string NoScript = "the native library was built without LuaScript (XLUA_LUASCRIPT=ON)";
    static string Script() { throw new PhoneNotRun(NoScript); }
    static string ScriptSandbox() { throw new PhoneNotRun(NoScript); }
    static string ScriptLimits() { throw new PhoneNotRun(NoScript); }
    static string ScriptInterrupt() { throw new PhoneNotRun(NoScript); }
#endif
}
