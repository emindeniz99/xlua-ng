// The calls that run.py profiles: C# from Lua and Lua from C#, each in a loop of
// its own, with the time of the empty loop taken off. TIMES_ONLY leaves the
// profiler (sampler.c) out, for the times alone or for another platform.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using XLua;

[GCOptimize, LuaCallCSharp]
public struct Vec { public float x, y, z; public Vec(float x, float y, float z) { this.x = x; this.y = y; this.z = z; } }

[CSharpCallLua] public interface IPlain { int Hp { get; } int Plain(); }
[CSharpCallLua] public delegate int IntFunc(int a);
[CSharpCallLua] public delegate void StringFunc(string s);

[LuaCallCSharp]
public class Target
{
    int hp;
    Vec at;
    public int Hp { get { return hp; } set { hp = value; } }
    public int Add(int a) { return a + 1; }
    public void Move(Vec v) { at = v; }
    public Vec Where() { return at; }
    public void Say(string s) { hp += s.Length; }
    public string Name() { return "a name of 20 letters"; }
}

public static class Calls
{
#if TIMES_ONLY
    static void sampler_start() { }
    static void sampler_stop(string label) { }
#else
    [DllImport("sampler")] static extern void sampler_start();
    [DllImport("sampler")] static extern void sampler_stop(string label);
#endif

    static void Run(string label, int n, int per, Action<int> loop)
    {
        loop(n / 10);
        GC.Collect();
        sampler_start();
        var watch = Stopwatch.StartNew();
        loop(n);
        watch.Stop();
        sampler_stop(label);
        Console.WriteLine("T\t" + label + "\t" + watch.Elapsed.TotalMilliseconds * 1e6 / n / per);
    }

    public static void Main(string[] args)
    {
        int n = int.Parse(args[0]);
        var env = new LuaEnv();
        env.Global.Set("o", new Target());
        env.DoString(@"
            local o, v = o, CS.Vec(1, 2, 3)
            loops = {
                ['Lua: empty loop'] = function(n) for i = 1, n do end end,
                ['Lua: o:Add(1)'] = function(n) for i = 1, n do o:Add(1) end end,
                ['Lua: x = o.Hp'] = function(n) for i = 1, n do local x = o.Hp end end,
                ['Lua: o.Hp = 1'] = function(n) for i = 1, n do o.Hp = 1 end end,
                ['Lua: o:Move(v)'] = function(n) for i = 1, n do o:Move(v) end end,
                ['Lua: v = o:Where()'] = function(n) for i = 1, n do local x = o:Where() end end,
                ['Lua: o:Say(text)'] = function(n) for i = 1, n do o:Say('a name of 20 letters') end end,
                ['Lua: o:Add(1), coroutine'] = function(n) coroutine.wrap(function() for i = 1, n do o:Add(1) end end)() end,
                ['Lua: text = o:Name()'] = function(n) for i = 1, n do local x = o:Name() end end,
            }
            function f(a) return a end
            function g(s) end
            function nothing() end
            t = {Hp = 5}
            function t:Plain() return 1 end");
        var loops = env.Global.Get<LuaTable>("loops");
        foreach (var name in new[] { "Lua: empty loop", "Lua: o:Add(1)", "Lua: x = o.Hp", "Lua: o.Hp = 1", "Lua: o:Move(v)", "Lua: v = o:Where()", "Lua: o:Say(text)", "Lua: text = o:Name()", "Lua: o:Add(1), coroutine" })
        {
            var loop = loops.Get<LuaFunction>(name);
            Run(name, n, 1, k => loop.Call(k));
        }
        var f = env.Global.Get<IntFunc>("f");
        var g = env.Global.Get<StringFunc>("g");
        var call = env.Global.Get<LuaFunction>("f");
        var act = env.Global.Get<Action>("nothing");
        var plain = env.Global.Get<IPlain>("t");
        Run("C#: Action", n, 1, k => { for (int i = 0; i < k; i++) act(); });
        Run("C#: interface method", n, 1, k => { for (int i = 0; i < k; i++) plain.Plain(); });
        Run("C#: interface property", n, 1, k => { for (int i = 0; i < k; i++) { int x = plain.Hp; } });
        Run("C#: f(1), delegate", n, 1, k => { for (int i = 0; i < k; i++) f(1); });
        Run("C#: g(text), delegate", n, 1, k => { for (int i = 0; i < k; i++) g("a name of 20 letters"); });
        Run("C#: f.Call(1)", n, 1, k => { for (int i = 0; i < k; i++) call.Call(1); });
        Run("C#: f.Func<int, int>(1)", n, 1, k => { for (int i = 0; i < k; i++) call.Func<int, int>(1); });
    }
}
