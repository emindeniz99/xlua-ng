// What each kind of call between Lua and C# costs that a game makes in every frame, in nanoseconds and in bytes, beside
// the same work in C#. A program of its own: il2cpp_linux.py --main Test/FrameGarbage/Calls.cs --main Test/FrameGarbage/World.cs
// (README.md). The number in front is how often the eight parts of normal.lua that PhoneFrames.cs runs make the call in a frame.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using XLua;

[assembly: LuaCallCSharp(typeof(Vector3), typeof(Quaternion), typeof(List<Thing>))]

[CSharpCallLua] public delegate void CallsLoop(int n);

static class Game
{
    const string Setup = @"
        local V, Q, P, T = CS.UnityEngine.Vector3, CS.UnityEngine.Quaternion, CS.Plain, typeof(CS.Thing)
        local t, w, v, u, q, m = thing, world, V(1, 2, 3), V(4, 5, 6), Q(0, 0, 0, 1), CS.Mood.Angry
        local list = w.Things
        return function(n) for i = 1, n do ";

    // times in a frame, name, Lua, and the same in C#
    static readonly object[][] Cases =
    {
        new object[] { 0, "empty loop", "", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.Nothing(); }) },
        new object[] { 180, "p = t.Position", "local p = t.position", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V = Plain.T.position; }) },
        new object[] { 60, "t.Position = p", "t.position = v", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.T.position = Plain.V; }) },
        new object[] { 60, "Vector3(x, y, z)", "local p = V(1, 2, i)", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V = new Vector3(1, 2, i); }) },
        new object[] { 180, "v.x", "local x = v.x", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.F = Plain.V.x; }) },
        new object[] { 0, "v.x = 1", "v.x = i", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V.x = i; }) },
        new object[] { 60, "a - b", "local d = v - u", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V = Plain.V - Plain.U; }) },
        new object[] { 0, "a + b", "local d = v + u", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V = Plain.V + Plain.U; }) },
        new object[] { 0, "v * 2", "local d = v * 2", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V = Plain.V * 2; }) },
        new object[] { 0, "2 * v", "local d = 2 * v", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V = 2 * Plain.V; }) },
        new object[] { 0, "-v", "local d = -v", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V = -Plain.V; }) },
        new object[] { 0, "a == b", "local d = v == u", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.B = Plain.V == Plain.U; }) },
        new object[] { 0, "q * v", "local d = q * v", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V = Plain.Q * Plain.V; }) },
        new object[] { 60, "v.magnitude", "local d = v.magnitude", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.F = Plain.V.magnitude; }) },
        new object[] { 0, "v.normalized", "local d = v.normalized", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V = Plain.V.normalized; }) },
        new object[] { 0, "v:Set(x, y, z)", "v:Set(1, 2, 3)", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V.Set(1, 2, 3); }) },
        new object[] { 0, "Vector3.Dot(a, b)", "local d = V.Dot(v, u)", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.F = Vector3.Dot(Plain.V, Plain.U); }) },
        new object[] { 0, "Vector3.Distance(a, b)", "local d = V.Distance(v, u)", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.F = Vector3.Distance(Plain.V, Plain.U); }) },
        new object[] { 0, "Vector3.up", "local d = V.up", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.V = Vector3.up; }) },
        new object[] { 60, "world.Player (an object)", "local p = w.Player", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.O = Plain.W.Player; }) },
        new object[] { 4, "o.Amount (a number)", "local x = t.X", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.F = Plain.W.Player.X; }) },
        new object[] { 1, "o:Method(number)", "w:Pick(i)", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.W.Pick(i); }) },
        new object[] { 0, "o:CompareTag('enemy')", "t:CompareTag('enemy')", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.W.Player.CompareTag("enemy"); }) },
        new object[] { 0, "o:SetFloat('speed', x)", "t:SetFloat('speed', 1.5)", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.W.Player.SetFloat("speed", 1.5f); }) },
        new object[] { 1, "label.Text = 'a new text'", "w.Label.Text = 'Score: ' .. i", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.W.Label.Text = "Score: " + i; }) },
        new object[] { 0, "o:GetComponent(typeof(T))", "local c = w:GetComponent(T)", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.O = Plain.W.GetComponent(typeof(Thing)); }) },
        new object[] { 0, "list[i]", "local c = list[3]", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.O = Plain.W.Things[3]; }) },
        new object[] { 0, "o.Mood (an enum)", "local c = w.Mood", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.M = Plain.W.Mood; }) },
        new object[] { 0, "o.Mood == Mood.Angry", "local c = w.Mood == CS.Mood.Angry", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.B = Plain.W.Mood == Mood.Angry; }) },
        new object[] { 0, "objects a == b", "local c = t == w", (Action<int>)(n => { for (int i = 0; i < n; i++) Plain.B = Plain.O == (object)Plain.W; }) },
        new object[] { 0, "Raycast(p, d, out hit)", "local ok, hit = w:RaycastFrom(w.Player, 0, 0, 1)", (Action<int>)(n => { for (int i = 0; i < n; i++) { float d; Plain.B = Plain.W.RaycastFrom(Plain.W.Player, 0, 0, 1, out d); } }) },
    };

    public static void Run()
    {
        var env = new LuaEnv();
        for (int i = 0; i < 10; i++) Plain.W.Spawn(i);
        env.Global.Set("world", Plain.W);
        env.Global.Set("thing", Plain.T);
        double[] empty = null;
        foreach (var c in Cases)
        {
            var lua = ((LuaFunction)env.DoString(Setup + (string)c[2] + " end end", (string)c[1])[0]).Cast<CallsLoop>();
            var times = new[] { Time(n => lua(n)), Time((Action<int>)c[3]) };
            if (empty == null) empty = times;
            const int n0 = 4000;
            env.FullGc();
            env.DoString("collectgarbage('stop') bytes = collectgarbage('count')");
            GC.Collect();
            long before = GC.GetTotalMemory(false);
            lua(n0);
            double managed = (GC.GetTotalMemory(false) - before) / (double)n0;
            double native = Convert.ToDouble(env.DoString("local b = (collectgarbage('count') - bytes) * 1024 collectgarbage('restart') return b")[0]) / n0;
            Print((int)c[0], (string)c[1], times[0] - empty[0], times[1] - empty[1], managed, native);
        }
        // C# that calls Lua.
        var update = (LuaFunction)env.DoString("return function(self, dt) end")[0];
        var self = (LuaTable)env.DoString("return {}")[0];
        Print(60, "C#: f.Call(table, dt)", Time(n => { for (int i = 0; i < n; i++) update.Call(self, 0.016f); }), 0, Bytes(() => update.Call(self, 0.016f)), 0);
        var tick = update.Cast<SelfFunction>();
        Print(0, "C#: delegate(table, dt)", Time(n => { for (int i = 0; i < n; i++) tick(self, 0.016f); }), 0, Bytes(() => tick(self, 0.016f)), 0);
        var hit = ((LuaFunction)env.DoString("return function(sender, args) end")[0]).Cast<HitHandler>();
        var args = new HitArgs();
        Print(3, "C#: event(sender, args)", Time(n => { for (int i = 0; i < n; i++) hit(Plain.T, args); }), 0, Bytes(() => hit(Plain.T, args)), 0);
        tick = null; hit = null;
        Console.WriteLine("CALLS_PASS " + (env.DoString("return jit and jit.version or _VERSION")[0]));
    }

    static void Print(int times, string name, double lua, double cs, double managed, double native)
    {
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "CALLS | {0} | `{1}` | {2:F0} | {3:F1} | {4:F0} | {5:F0} | {6:F1} |",
            times, name, lua, Math.Max(0, cs), managed, native, times * lua / 1000));
    }

    static double Bytes(Action call)
    {
        call();
        GC.Collect();
        long before = GC.GetTotalMemory(false);
        for (int i = 0; i < 4000; i++) call();
        return (GC.GetTotalMemory(false) - before) / 4000.0;
    }

    // Nanoseconds of one round: the median of nine runs of about 10 ms.
    static double Time(Action<int> loop)
    {
        int n = 1000;
        double ms = Once(loop, n);
        while (ms < 3 && n < 100000000) { n *= 4; ms = Once(loop, n); }
        n = (int)Math.Min(200000000, n * 10 / Math.Max(ms, 0.001));
        return Enumerable.Range(0, 9).Select(_ => Once(loop, n) * 1e6 / n).OrderBy(x => x).ElementAt(4);
    }

    static double Once(Action<int> loop, int n)
    {
        long start = Stopwatch.GetTimestamp();
        loop(n);
        return (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
    }
}

// Statics, so that the C# compiler cannot leave the work out.
public static class Plain
{
    public static Vector3 V = new Vector3(1, 2, 3), U = new Vector3(4, 5, 6);
    public static Quaternion Q = Quaternion.identity;
    public static float F;
    public static bool B;
    public static object O;
    public static Mood M;
    public static World W = new World();
    public static Mover T = new Mover();
    [MethodImpl(MethodImplOptions.NoInlining)] public static void Nothing() { }
}

// Transform, with the real Vector3
[LuaCallCSharp]
public class Mover
{
    Vector3 m_Position;
    public Vector3 position { [MethodImpl(MethodImplOptions.NoInlining)] get { return m_Position; } [MethodImpl(MethodImplOptions.NoInlining)] set { m_Position = value; } }
    public float X { get { return m_Position.x; } }
    public bool CompareTag(string tag) { return tag.Length == 5; }
    public void SetFloat(string name, float value) { m_Position.y = value; }
}
