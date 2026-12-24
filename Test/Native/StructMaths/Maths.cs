// xlua.c's vector maths against C#'s, with the real UnityEngine types: every operation over random numbers of all sizes and
// the extreme ones, compared bit by bit. il2cpp_linux.py --main Test/Native/StructMaths/Maths.cs (Test/README.md) runs it as
// IL2CPP code. Also: that xlua.c does take each operation, and what goes to C# instead.
using System;
using System.Runtime.InteropServices;
using UnityEngine;
using XLua;

[assembly: LuaCallCSharp(typeof(Vector2), typeof(Vector3), typeof(Vector4), typeof(Quaternion))]

[CSharpCallLua] public delegate Vector2 Give2(Vector2 a, Vector2 b, float n);
[CSharpCallLua] public delegate Vector3 Give3(Vector3 a, Vector3 b, float n);
[CSharpCallLua] public delegate Vector4 Give4(Vector4 a, Vector4 b, float n);
[CSharpCallLua] public delegate Quaternion GiveQ(Quaternion a, Quaternion b);
[CSharpCallLua] public delegate Vector3 Turn(Quaternion a, Vector3 b);
[CSharpCallLua] public delegate double Number2(Vector2 a, Vector2 b);
[CSharpCallLua] public delegate double Number3(Vector3 a, Vector3 b);
[CSharpCallLua] public delegate double Number4(Vector4 a, Vector4 b);
[CSharpCallLua] public delegate double NumberQ(Quaternion a, Quaternion b);

static class Game
{
    const int Rounds = 100000;
    static readonly float[] s_Extremes = { 0, -0.0f, 1, -1, 1e-5f, 9.999999e-6f, 1e-45f, 1e-38f, 3.4e38f, -3.4e38f, 1e19f, 2e19f, float.PositiveInfinity, float.NegativeInfinity, float.NaN, 0.999999f };
    static readonly System.Random s_Random = new System.Random(5);
    static int s_Failed;
    static LuaEnv s_Env;

    [StructLayout(LayoutKind.Explicit)] struct Bits { [FieldOffset(0)] public float F; [FieldOffset(0)] public int I; }

    static bool Same(float a, float b) { return new Bits { F = a }.I == new Bits { F = b }.I || float.IsNaN(a) && float.IsNaN(b); }

    static float Next(int round)
    {
        if (round % 4 == 0) return s_Extremes[s_Random.Next(s_Extremes.Length)];
        if (round % 4 == 1) return (float)(s_Random.NextDouble() * 2 - 1);
        if (round % 4 == 2) return (float)((s_Random.NextDouble() * 2 - 1) * 1000);
        return (float)((s_Random.NextDouble() * 2 - 1) * Math.Pow(10, s_Random.Next(-44, 39)));
    }

    // Vector4s hold every operand and result; compare gives the first float that differs, or -1.
    static void Each(string name, Func<Vector4, Vector4, float, Vector4> lua, Func<Vector4, Vector4, float, Vector4> cs)
    {
        int failed = 0;
        for (int r = 0; r < Rounds; r++)
        {
            var a = new Vector4(Next(r), Next(r), Next(r), Next(r));
            var b = r % 7 == 0 ? a : r % 7 == 1 ? new Vector4(a.x + 5e-6f, a.y - 5e-6f, a.z + 7e-6f, a.w) : new Vector4(Next(r), Next(r), Next(r), Next(r));
            float n = Next(r);
            Vector4 l = lua(a, b, n), c = cs(a, b, n);
            for (int i = 0; i < 4; i++)
            {
                if (Same(l[i], c[i])) continue;
                if (failed++ == 0) Console.WriteLine("MATHS " + name + ": float " + i + " is " + l[i].ToString("R") + " and C# says " + c[i].ToString("R") + " for " + a.x.ToString("R") + " " + a.y.ToString("R") + " " + a.z.ToString("R") + " " + a.w.ToString("R") + ", " + b.x.ToString("R") + " " + b.y.ToString("R") + " " + b.z.ToString("R") + " " + b.w.ToString("R") + ", " + n.ToString("R"));
            }
        }
        if (failed != 0) s_Failed++;
        Console.WriteLine("MATHS " + (failed == 0 ? "ok " : "FAILED ") + name);
    }

    static T Lua<T>(string code) { return ((LuaFunction)s_Env.DoString("local V2, V3, V4, Q = CS.UnityEngine.Vector2, CS.UnityEngine.Vector3, CS.UnityEngine.Vector4, CS.UnityEngine.Quaternion return function(a, b, n) return " + code + " end")[0]).Cast<T>(); }
    static Vector3 To3(Vector4 v) { return new Vector3(v.x, v.y, v.z); }
    static Vector2 To2(Vector4 v) { return new Vector2(v.x, v.y); }
    static Quaternion ToQ(Vector4 v) { return new Quaternion(v.x, v.y, v.z, v.w); }
    static Vector4 From(Vector2 v) { return new Vector4(v.x, v.y, 0, 0); }
    static Vector4 From(Vector3 v) { return new Vector4(v.x, v.y, v.z, 0); }
    static Vector4 From(Quaternion v) { return new Vector4(v.x, v.y, v.z, v.w); }
    static Vector4 From(double v) { return new Vector4((float)v, (float)v == v || double.IsNaN(v) ? 0 : 1, 0, 0); }

    static void All2(string code, Func<Vector2, Vector2, float, Vector2> cs) { var f = Lua<Give2>(code); Each("Vector2 " + code, (a, b, n) => From(f(To2(a), To2(b), n)), (a, b, n) => From(cs(To2(a), To2(b), n))); }
    static void All3(string code, Func<Vector3, Vector3, float, Vector3> cs) { var f = Lua<Give3>(code); Each("Vector3 " + code, (a, b, n) => From(f(To3(a), To3(b), n)), (a, b, n) => From(cs(To3(a), To3(b), n))); }
    static void All4(string code, Func<Vector4, Vector4, float, Vector4> cs) { var f = Lua<Give4>(code); Each("Vector4 " + code, (a, b, n) => f(a, b, n), cs); }
    static void Num2(string code, Func<Vector2, Vector2, float> cs) { var f = Lua<Number2>(code); Each("Vector2 " + code, (a, b, n) => From(f(To2(a), To2(b))), (a, b, n) => From((double)cs(To2(a), To2(b)))); }
    static void Num3(string code, Func<Vector3, Vector3, float> cs) { var f = Lua<Number3>(code); Each("Vector3 " + code, (a, b, n) => From(f(To3(a), To3(b))), (a, b, n) => From((double)cs(To3(a), To3(b)))); }
    static void Num4(string code, Func<Vector4, Vector4, float> cs) { var f = Lua<Number4>(code); Each("Vector4 " + code, (a, b, n) => From(f(a, b)), (a, b, n) => From((double)cs(a, b))); }

    public static void Run()
    {
        using (s_Env = new LuaEnv())
        {
            Compare();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Fallbacks();
        }
        Console.WriteLine(s_Failed == 0 ? "MATHS_PASS" : "MATHS_FAIL " + s_Failed);
    }

    static void Compare()
    {
        All2("a + b", (a, b, n) => a + b); All3("a + b", (a, b, n) => a + b); All4("a + b", (a, b, n) => a + b);
        All2("a - b", (a, b, n) => a - b); All3("a - b", (a, b, n) => a - b); All4("a - b", (a, b, n) => a - b);
        All2("a * n", (a, b, n) => a * n); All3("a * n", (a, b, n) => a * n); All4("a * n", (a, b, n) => a * n);
        All2("n * a", (a, b, n) => n * a); All3("n * a", (a, b, n) => n * a); All4("n * a", (a, b, n) => n * a);
        All2("a / n", (a, b, n) => a / n); All3("a / n", (a, b, n) => a / n); All4("a / n", (a, b, n) => a / n);
        All2("-a", (a, b, n) => -a); All3("-a", (a, b, n) => -a); All4("-a", (a, b, n) => -a);
        All2("a * b", (a, b, n) => a * b);
        All2("V2(n, 0.1)", (a, b, n) => new Vector2(n, 0.1f)); All3("V3(n, 0.1, 1e300)", (a, b, n) => new Vector3(n, 0.1f, (float)1e300)); All4("V4(n, 0.1, 2, 3)", (a, b, n) => new Vector4(n, 0.1f, 2, 3));
        All3("V3(n, 2)", (a, b, n) => new Vector3(n, 2)); All3("V3()", (a, b, n) => new Vector3());
        All3("V3.Cross(a, b)", (a, b, n) => Vector3.Cross(a, b));
        Num2("a == b and 1 or 0", (a, b) => a == b ? 1 : 0); Num3("a == b and 1 or 0", (a, b) => a == b ? 1 : 0); Num4("a == b and 1 or 0", (a, b) => a == b ? 1 : 0);
        Num2("V2.Dot(a, b)", (a, b) => Vector2.Dot(a, b)); Num3("V3.Dot(a, b)", (a, b) => Vector3.Dot(a, b)); Num4("V4.Dot(a, b)", (a, b) => Vector4.Dot(a, b));
        Num2("V2.Distance(a, b)", (a, b) => Vector2.Distance(a, b)); Num3("V3.Distance(a, b)", (a, b) => Vector3.Distance(a, b)); Num4("V4.Distance(a, b)", (a, b) => Vector4.Distance(a, b));
        Num2("a.magnitude", (a, b) => a.magnitude); Num3("a.magnitude", (a, b) => a.magnitude); Num4("a.magnitude", (a, b) => a.magnitude);
        Num2("a.sqrMagnitude", (a, b) => a.sqrMagnitude); Num3("a.sqrMagnitude", (a, b) => a.sqrMagnitude); Num4("a.sqrMagnitude", (a, b) => a.sqrMagnitude);
        var qq = Lua<GiveQ>("a * b"); Each("Quaternion a * b", (a, b, n) => From(qq(ToQ(a), ToQ(b))), (a, b, n) => From(ToQ(a) * ToQ(b)));
        var qv = Lua<Turn>("a * b"); Each("Quaternion a * Vector3", (a, b, n) => From(qv(ToQ(a), To3(b))), (a, b, n) => From(ToQ(a) * To3(b)));
        var qe = Lua<NumberQ>("a == b and 1 or 0"); Each("Quaternion a == b", (a, b, n) => From(qe(ToQ(a), ToQ(b))), (a, b, n) => From(ToQ(a) == ToQ(b) ? 1.0 : 0.0));
        var qd = Lua<NumberQ>("Q.Dot(a, b)"); Each("Quaternion Q.Dot(a, b)", (a, b, n) => From(qd(ToQ(a), ToQ(b))), (a, b, n) => From((double)Quaternion.Dot(ToQ(a), ToQ(b))));
        s_Env.DoString(@"local q = CS.UnityEngine.Quaternion(0, 0, 0, 1) assert(q.w == 1)");
    }

    // What is used above is calculated in xlua.c (the metatables of the operands are its upvalues), and the rest still works.
    static void Fallbacks()
    {
        foreach (System.Object line in s_Env.DoString(@"
            local U = CS.UnityEngine
            local lines, V, V2, Q = {}, U.Vector3, U.Vector2, U.Quaternion
            local function native(name, f, forms)
                for i = 3, 1 + 2 * forms, 2 do
                    local _, meta = debug.getupvalue(f, i)
                    lines[#lines + 1] = (type(meta) == 'table' and 'ok ' or 'FAILED ') .. name .. ' in xlua.c: ' .. tostring(meta)
                end
            end
            for _, t in ipairs { 'Vector2', 'Vector3', 'Vector4' } do
                local class = U[t]
                local meta, index = debug.getmetatable(class()), nil
                for _, m in ipairs { '__add', '__sub', '__unm', '__div', '__eq' } do native(t .. ' ' .. m, meta[m], 1) end
                native(t .. ' __mul', meta.__mul, 2)
                local _, getters = debug.getupvalue(meta.__index, 2)
                native(t .. ' magnitude', getters.magnitude, 1)
                native(t .. ' sqrMagnitude', getters.sqrMagnitude, 1)
                native(t .. ' Dot', class.Dot, 1)
                native(t .. ' Distance', class.Distance, 1)
                native(t .. ' new', debug.getmetatable(class).__call, 1)
            end
            native('Cross', V.Cross, 1)
            local meta = debug.getmetatable(Q(0, 0, 0, 1))
            native('Quaternion __mul', meta.__mul, 2) native('Quaternion __eq', meta.__eq, 1) native('Quaternion Dot', Q.Dot, 1) native('Quaternion new', debug.getmetatable(Q).__call, 1)

            local function check(name, ok, text) lines[#lines + 1] = (ok and 'ok ' or 'FAILED ') .. name .. (ok and '' or ': ' .. tostring(text)) end
            local v = V(1, 2, 3)
            local w = v + { x = 1, y = 1, z = 1 }
            check('a table as an operand', w.x == 2 and w.z == 4, w)
            check('a string for new', not pcall(V, 'a', 2, 3))
            for name, f in pairs {
                ['a number added'] = function() return v + 1 end, ['a Vector2 subtracted'] = function() return v - V2(1, 2) end,
                ['nil'] = function() return v * nil end, ['two vectors'] = function() return v * v end, ['Dot of one'] = function() return V.Dot(v) end,
                ['Dot of nothing'] = function() return V.Dot() end, ['Cross with a number'] = function() return V.Cross(v, 1) end,
            } do
                local ok, text = pcall(f)
                check(name .. ' raises', not ok and (tostring(text):find('invalid arguments') or tostring(text):find('Vector3 expected, got')) ~= nil, text)
            end
            local ok, same = pcall(function() return v == V2(1, 2) end) -- Lua 5.1 does not call __eq for operands with two of them
            check('compared with a Vector2', ok == (jit ~= nil) and (not ok or same == false), same)
            check('a copy', (function() local a = v + V(0, 0, 0) a.x = 9 return v.x == 1 and a.x == 9 end)())
            return table.concat(lines, '\n')")[0].ToString().Split('\n'))
        {
            string text = (string)line;
            if (text.StartsWith("FAILED")) s_Failed++;
            if (text.StartsWith("FAILED") || !text.Contains(" in xlua.c")) Console.WriteLine("MATHS " + text);
        }
    }
}
