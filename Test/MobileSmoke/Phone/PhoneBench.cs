// The time of one call between Lua and C# on the phone, in both directions, and
// of the nine programs of Test/MobileSmoke/games.lua. The first lines are the calls of
// docs/research/2026-12-24-managed-call-cost.md. One repetition per Step, so
// that PhoneTest.cs draws between them.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using XLua;

[CSharpCallLua] public delegate void PhoneLoop(int n);
[CSharpCallLua] public delegate double PhoneNumbers(double a, double b);

public sealed class PhoneBench : IDisposable
{
    public const int Repetitions = 5;
    const double TargetMs = 40;   // of one repetition

    // Lua that calls C#. "instance through reflection" is a type without generated bindings.
    static readonly string[,] Calls =
    {
        { "empty loop", "return function(n) for i = 1, n do end end" },
        { "static", "local f = CS.PhoneApi.Add return function(n) for i = 1, n do f(i, 1) end end" },
        { "instance", "local o = CS.PhoneApi() return function(n) for i = 1, n do o:Plus(1) end end" },
        { "property", "local o = CS.PhoneApi() return function(n) for i = 1, n do local x = o.Prop end end" },
        { "inherited method", "local o = CS.PhoneScript() return function(n) for i = 1, n do o:Plus(1) end end" },
        { "inherited property", "local o = CS.PhoneScript() return function(n) for i = 1, n do local x = o.Prop end end" },
        { "struct", "local f, v = CS.PhoneApi.Scale, CS.PhoneApi.Scale({x = 1, y = 2, z = 3}, 1) return function(n) for i = 1, n do f(v, 1) end end" },
        { "instance through reflection", "local o = CS.PhoneReflected() return function(n) for i = 1, n do o:Plus(1) end end" },
    };

    // The programs of games.lua, with the n and the result of its header.
    static readonly string[,] Games =
    {
        { "game_entities", "40", "79" }, { "game_vectors", "500", "3.52" }, { "game_particles", "30", "80" },
        { "game_path", "2", "nil" }, { "game_events", "300", "1170" }, { "game_inventory", "30", "8430" },
        { "game_results", "500", "7516.7142857143" }, { "game_behaviour", "200", "132" }, { "game_parse", "100", "300" },
    };

    readonly LuaEnv env = new LuaEnv();
    readonly List<string> names = new List<string>();
    readonly List<Func<PhoneLoop>> makers = new List<Func<PhoneLoop>>();
    readonly PhoneLoop[] loops;
    readonly int[] counts;
    readonly List<double>[] times;
    int step;

    public PhoneBench(string games)
    {
        for (int i = 0; i < Calls.GetLength(0); i++) Lua(Calls[i, 0], Calls[i, 1]);
        // C# that calls Lua: LuaFunction.Call, which takes and gives anything, and a delegate.
        Add("C# calls Lua", () =>
        {
            var f = (LuaFunction)env.DoString("return function() end")[0];
            return n => { for (int i = 0; i < n; i++) f.Call(); };
        });
        Add("C# calls Lua with 2 numbers", () =>
        {
            var f = (LuaFunction)env.DoString("return function(a, b) return a + b end")[0];
            return n => { for (int i = 0; i < n; i++) f.Call(1.5, 2.5); };
        });
        Add("C# calls Lua as Func", () =>
        {
            var f = ((LuaFunction)env.DoString("return function(a, b) return a + b end")[0]).Cast<PhoneNumbers>();
            return n => { for (int i = 0; i < n; i++) f(1.5, 2.5); };
        });
        env.DoString("local games = (function() " + games + "\nend)() function game(name, n, expected)"
            + " local f = games[name] local r = f(n) if type(r) == 'number' then r = string.format('%.14g', r) end"
            + " assert(tostring(r) == expected, name .. ' gives ' .. tostring(r) .. ' in place of ' .. expected) return f end", "games");
        for (int i = 0; i < Games.GetLength(0); i++) Lua(Games[i, 0], "return game('" + Games[i, 0] + "', " + Games[i, 1] + ", '" + Games[i, 2] + "')");
        loops = new PhoneLoop[names.Count];
        counts = new int[names.Count];
        times = new List<double>[names.Count];
    }

    void Add(string name, Func<PhoneLoop> make)
    {
        names.Add(name);
        makers.Add(make);
    }

    void Lua(string name, string code)
    {
        Add(name, () => ((LuaFunction)env.DoString(code, name)[0]).Cast<PhoneLoop>());
    }

    public int Steps { get { return names.Count * (Repetitions + 1); } }

    // The first round finds how many calls take TargetMs and warms up; the others
    // are timed, all cases in turn, so that a phone that slows down slows them alike.
    public bool Step()
    {
        if (step >= Steps) return false;
        int c = step % loops.Length, round = step / loops.Length;
        if (round == 0)
        {
            loops[c] = makers[c]();
            times[c] = new List<double>();
            int n = 8;
            double ms = Time(loops[c], n);
            while (ms < TargetMs / 4 && n < 100000000) { n *= 4; ms = Time(loops[c], n); }
            counts[c] = Math.Max(1, (int)(n * TargetMs / Math.Max(ms, 0.001)));
        }
        else
        {
            GC.Collect();
            env.FullGc();
            times[c].Add(Time(loops[c], counts[c]) * 1e6 / counts[c]);
        }
        step++;
        return step < Steps;
    }

    static double Time(PhoneLoop loop, int n)
    {
        long start = Stopwatch.GetTimestamp();
        loop(n);
        return (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
    }

    // "static 58.1 ns (57.9 to 60.2)", one line per case: the median, the lowest and the highest.
    public List<string> Results()
    {
        var lines = new List<string>();
        for (int c = 0; c < times.Length; c++)
        {
            if (times[c] == null || times[c].Count == 0) continue;
            var sorted = times[c].OrderBy(x => x).ToList();
            int m = sorted.Count / 2;
            double median = sorted.Count % 2 == 1 ? sorted[m] : (sorted[m - 1] + sorted[m]) / 2;
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1:F1} ns ({2:F1} to {3:F1})", names[c], median, sorted[0], sorted[sorted.Count - 1]));
        }
        return lines;
    }

    // A peak of 100,000 small tables and what stays after it, by Lua's count and, in an app
    // with the pool (xlua.small_blocks, CMake XLUA_SMALL_BLOCKS; Android's default), what the pool holds.
    public string Memory()
    {
        return (string)env.DoString(@"
            local function now()
                local text = string.format('%.1f MB', collectgarbage('count') / 1024)
                local held, live
                if xlua.small_blocks then held, live = xlua.small_blocks() end
                return held and string.format('%s, the pool holds %.1f MB for %.1f', text, held / 1048576, live / 1048576) or text
            end
            collectgarbage() collectgarbage()
            local before, t = now(), {}
            for i = 1, 100000 do t[i] = {x = i, name = 'n' .. i} end
            local peak = now()
            t = nil
            collectgarbage() collectgarbage()
            return 'at the start ' .. before .. '; at the peak ' .. peak .. '; after it ' .. now()", "memory")[0];
    }

    public void Dispose()
    {
        Array.Clear(loops, 0, loops.Length);
        makers.Clear();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        env.Dispose();
    }
}
