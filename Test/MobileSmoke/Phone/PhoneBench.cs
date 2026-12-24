// The calls of docs/research/2026-12-24-managed-call-cost.md, timed on the
// phone: a static method, an instance method, a property and a struct argument,
// each from Lua into C# through generated bindings. One repetition per Step, so
// that PhoneTest.cs draws between them.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using XLua;

[CSharpCallLua] public delegate void PhoneLoop(int n);

public sealed class PhoneBench : IDisposable
{
    public const int Repetitions = 7;
    const double TargetMs = 60;   // of one repetition

    static readonly string[,] Cases =
    {
        { "empty loop", "return function(n) for i = 1, n do end end" },
        { "static", "local f = CS.PhoneApi.Add return function(n) for i = 1, n do f(i, 1) end end" },
        { "instance", "local o = CS.PhoneApi() return function(n) for i = 1, n do o:Plus(1) end end" },
        { "property", "local o = CS.PhoneApi() return function(n) for i = 1, n do local x = o.Prop end end" },
        { "struct", "local f, v = CS.PhoneApi.Scale, CS.PhoneApi.Scale({x = 1, y = 2, z = 3}, 1) return function(n) for i = 1, n do f(v, 1) end end" },
    };

    readonly LuaEnv env = new LuaEnv();
    PhoneLoop[] loops = new PhoneLoop[Cases.GetLength(0)];
    readonly int[] counts = new int[Cases.GetLength(0)];
    readonly List<double>[] times = new List<double>[Cases.GetLength(0)];
    int step;

    public int Steps { get { return Cases.GetLength(0) * (Repetitions + 1); } }

    // The first round finds how many calls take TargetMs and warms up; the others
    // are timed, all cases in turn, so that a phone that slows down slows them alike.
    public bool Step()
    {
        if (step >= Steps) return false;
        int c = step % loops.Length, round = step / loops.Length;
        if (round == 0)
        {
            loops[c] = ((LuaFunction)env.DoString(Cases[c, 1])[0]).Cast<PhoneLoop>();
            times[c] = new List<double>();
            int n = 1000;
            double ms = Time(loops[c], n);
            while (ms < TargetMs / 4 && n < 100000000) { n *= 4; ms = Time(loops[c], n); }
            counts[c] = Math.Max(1000, (int)(n * TargetMs / Math.Max(ms, 0.001)));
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

    // "static 58.1 ns (57.9 to 60.2, 7 runs)", one line per case.
    public List<string> Results()
    {
        var lines = new List<string>();
        for (int c = 0; c < times.Length; c++)
        {
            if (times[c] == null || times[c].Count == 0) continue;
            var sorted = times[c].OrderBy(x => x).ToList();
            int m = sorted.Count / 2;
            double median = sorted.Count % 2 == 1 ? sorted[m] : (sorted[m - 1] + sorted[m]) / 2;
            lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1:F1} ns ({2:F1} to {3:F1}, {4} runs)", Cases[c, 0], median, sorted[0], sorted[sorted.Count - 1], sorted.Count));
        }
        return lines;
    }

    public void Dispose()
    {
        loops = null;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        env.Dispose();
    }
}
