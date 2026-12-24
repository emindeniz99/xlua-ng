// Members and types at the edge of what the source generator binds
// (source_gen_edges.py): the findings of
// docs/research/2026-12-24-independent-review.md. Compiled with C# 14 and run
// with plain and GEN_CODE_MINIMIZE wrappers, and without the generator
// (EDGES_REFLECTION).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using XLua;

[assembly: LuaCallCSharp(typeof(Lib.Shared))]
[assembly: LuaCallCSharp(typeof(ValueTuple<int, string>))]
[assembly: LuaCallCSharp(typeof(UIntPtr))]
[assembly: GCOptimize(typeof(DateTime))]
[assembly: GCOptimize(typeof(TimeSpan))]

namespace Edges
{
    // ---- [GCOptimize] structs whose value is not all in public fields ----

    [GCOptimize] public struct Auto { public int X { get; set; } }
    [GCOptimize] public record struct Pos(float X, float Y);
    [GCOptimize] public struct Half { public int Open; int secret; public Half(int a, int b) { Open = a; secret = b; } public int Sum() { return Open + secret; } }
    [GCOptimize] public struct Opt { public int Id; public int? Level; }
    [GCOptimize(OptimizeFlag.PackAsTable)] public struct Tabled { public int A; public int P { get; set; } }
    [GCOptimize] public struct Listed { [AdditionalProperties] public int X { get; set; } public int Y; }
    [GCOptimize, LuaCallCSharp] public struct Empty { }
    // As large as the property Twice, and still another value.
    [GCOptimize]
    public struct Sized
    {
        public int A;
        int hidden;
        [AdditionalProperties] public int Twice { get { return A * 2; } set { } }
        public Sized(int a, int h) { A = a; hidden = h; }
        public int Hidden() { return hidden; }
    }
    [GCOptimize]
    public struct Named3
    {
        int m_One; int _two; int three;
        [AdditionalProperties] public int One { get { return m_One; } set { m_One = value; } }
        [AdditionalProperties] public int Two { get { return _two; } set { _two = value; } }
        [AdditionalProperties] public int Three { get { return three; } set { three = value; } }
    }

    [LuaCallCSharp]
    public class Structs
    {
        public static Auto NewAuto(int x) { return new Auto { X = x }; }
        public static int ReadAuto(Auto a) { return a.X; }
        public static Pos NewPos(float x, float y) { return new Pos(x, y); }
        public static float ReadPos(Pos p) { return p.X * 10 + p.Y; }
        public static Half NewHalf() { return new Half(1, 41); }
        public static int ReadHalf(Half h) { return h.Sum(); }
        public static Opt NewOpt() { return new Opt { Id = 1, Level = 9 }; }
        public static string ReadOpt(Opt o) { return o.Id + "/" + o.Level; }
        public static Tabled NewTabled() { return new Tabled { A = 1, P = 5 }; }
        public static int ReadTabled(Tabled t) { return t.A * 10 + t.P; }
        public static Listed NewListed() { return new Listed { X = 4, Y = 2 }; }
        public static int ReadListed(Listed l) { return l.X * 10 + l.Y; }
        public static DateTime NewDate() { return new DateTime(2020, 9, 1); }
        public static int ReadDate(DateTime d) { return d.Year; }
        public static TimeSpan NewSpan() { return TimeSpan.FromSeconds(42); }
        public static double ReadSpan(TimeSpan t) { return t.TotalSeconds; }
        public static Sized NewSized() { return new Sized(1, 7); }
        public static int ReadSized(Sized s) { return s.Hidden(); }
        public static Named3 NewNamed() { return new Named3 { One = 1, Two = 2, Three = 3 }; }
        public static int ReadNamed(Named3 n) { return n.One * 100 + n.Two * 10 + n.Three; }
        public static Empty Nothing(Empty e) { return e; }
    }

    // ---- bridges ----

    [CSharpCallLua] public unsafe delegate int TakesFunctionPointer(delegate*<int, int> f);
    [CSharpCallLua] public delegate nuint TakesUIntPtr(nuint n);
    [CSharpCallLua] internal delegate int InternalDelegate(int a);
    [CSharpCallLua] internal interface IInternal { int Twice(int a); int Level { get; set; } }
    internal class Owner { [CSharpCallLua] internal delegate Half NestedDelegate(Half h); }

    // ---- members ----

    [LuaCallCSharp]
    public class Named
    {
        public int V;
        public static Named op_Addition(Named a, Named b) { return new Named { V = a.V + b.V }; }
        public int op_UnaryNegation() { return -V; }
    }

    [LuaCallCSharp] public class Target { public int V = 1; }
    [LuaCallCSharp]
    public static class TargetOperators
    {
        extension(Target)
        {
            public static Target operator +(Target a, Target b) { return new Target { V = a.V + b.V }; }
        }
    }

    [LuaCallCSharp]
    public static class SharedExtensions
    {
        public static int Thrice(this Lib.Shared s) { return s.V * 3; }
        public static int Double(this Lib.IThing t) { return t.Size * 2; }
    }

    [LuaCallCSharp]
    public class Limits
    {
        public const nuint Page = 4096;
        public nuint Field = 8;
        public nuint Property { get; set; }
        public int Other = 1;
        public nuint Size(nuint n) { return n; }
        public int Overloaded(nuint n) { return 1; }
        public int Overloaded(string s) { return 2; }
        public static int Write(string s, __arglist) { return 1; }
        public static int Traced;
        [Conditional("EDGES_NOT_DEFINED")] public static void Trace() { Traced++; }
        [Conditional("EDGES_DEFINED")] public static void Log() { Traced += 10; }
        [OverloadResolutionPriority(1)] public string Send(object o) { return "object"; }
        public string Send(string s) { return "string"; }
        [OverloadResolutionPriority(1)] public string Mixed(int i) { return "int"; }
        public string Mixed(string s) { return "string"; }
    }

    [Hotfix] public ref struct Cursor { public int At; public Cursor(int at) { At = at; } public int Next() { return At + 1; } public static int Zero() { return 0; } }
    [Hotfix] public class Writer { public static int Write(string s, __arglist) { return 1; } public int Read(nuint n) { return 1; } }

    public static class Program
    {
        static int failed, count;

        static void Check(string name, object expected, Func<object> actual)
        {
            string got;
            try { got = Convert.ToString(actual(), System.Globalization.CultureInfo.InvariantCulture); }
            catch (Exception e) { got = e.GetType().Name + ": " + e.Message.Split('\n')[0]; }
            lock (Console.Out) Compare(name, expected, got);
        }

        static void Compare(string name, object expected, string got)
        {
            string want = Convert.ToString(expected, System.Globalization.CultureInfo.InvariantCulture);
            count++;
            if (got == want) return;
            failed++;
            Console.WriteLine("FAIL " + name + ": expected <" + want + ">, got <" + got + ">");
        }

#if !EDGES_REFLECTION
        // Late.dll comes after two envs: one has used Lib.Shared, neither Lib.Thing.
        static void LateAssembly(LuaEnv used, Func<string, Func<object>> lua)
        {
#if !XLUA_PRESET_MINIMAL
            // Lua has a struct by reflection before the generated code for it comes.
            Check("a struct by reflection", "5,4,True", lua("dot = CS.Lib.Dot(); dot.X = 5; dot.Y = 2; dot.On = true; return dot:All()"));
#endif
            using (var idle = new LuaEnv())
            {
                Check("before the assembly", "nil", () => idle.DoString("local t = CS.Lib.Thing(); return tostring(t.LateNew)")[0]);
            }
            using (var env = new LuaEnv())
            {
                System.Reflection.Assembly.LoadFrom(System.IO.Path.Combine(AppContext.BaseDirectory, "Late.dll"));
                LateCalls("another env", code => () => env.DoString(code)[0]);
                Check("late: extension method of a type new to the env", 42, () => env.DoString("return CS.Lib.Thing():LateNew()")[0]);
                Check("late: extension method of the other type", 2, () => env.DoString("return CS.Lib.Shared():LateUsed()")[0]);
                var threads = new System.Threading.Thread[4];
                for (int i = 0; i < threads.Length; i++)
                {
                    threads[i] = new System.Threading.Thread(() => { using (var e = new LuaEnv()) Check("late: env of a thread", 42, () => e.DoString("return CS.Lib.Thing():LateNew()")[0]); });
                    threads[i].Start();
                }
                foreach (var t in threads) t.Join();
            }
            LateCalls("an env in use", lua);
            // A type keeps the metatable it has in an env (docs/MIGRATING.md).
#if !XLUA_PRESET_MINIMAL
            Check("late: the struct from before", "5true 6,4,True", lua("local s = dot.X .. tostring(dot.On); dot.X = 6; return s .. ' ' .. dot:All()"));
            // It is a C# object for Lua and no packed struct, which the new code expects: an error, no wrong value.
            Check("late: the struct from before as an argument", "false true", lua("local ok, m = pcall(CS.Late.Api.Read, dot); return tostring(ok) .. ' ' .. tostring(m:find('unpack fail for Lib.Dot') ~= nil)"));
#endif
            Check("late: a type the env has used", "nil", lua("return tostring(CS.Lib.Shared().LateUsed)"));
            using (var env = new LuaEnv())
            {
                LateCalls("a later env", code => () => env.DoString(code)[0]);
                Check("late: the same type in a later env", 2, () => env.DoString("return CS.Lib.Shared():LateUsed()")[0]);
            }
        }

        static void LateCalls(string where, Func<string, Func<object>> lua)
        {
            where = "late, " + where + ": ";
            Check(where + "generated wrapper", "nil5", lua("return tostring(CS.Late.Api.Hidden) .. CS.Late.Api.Add(2, 3)"));
            Check(where + "struct", 21, lua("local p = CS.Late.Api.Swap({X = 1, Y = 2}); return p.X * 10 + p.Y"));
            Check(where + "fields of a struct", "3true 8 8,5,False 8,5,False", lua("local d = CS.Late.Api.Dot(); local s = d.X .. tostring(d.On); d.X = 8; d.Y = 2.5; d.On = false; return s .. ' ' .. d.X .. ' ' .. d:All() .. ' ' .. CS.Late.Api.Read(d)"));
            Check(where + "delegate", 12, lua("return CS.Late.Api.Moved(function(p) return p end)"));
            Check(where + "interface", 8, lua("return CS.Late.Api.NextOf({Next = function(self, n) return n * 2 end})"));
        }
#endif

        static int Main(string[] args)
        {
#if !EDGES_REFLECTION
            // As in a player: this assembly registers at start, and the game loads
            // the hot-update assembly before its first LuaEnv.
            if (args.Length > 0)
            {
                foreach (var a in typeof(Program).Assembly.GetCustomAttributes(typeof(XLua.Binding.GeneratedBindingsAttribute), false))
                    ((XLua.Binding.GeneratedBindingsAttribute)a).Bindings.GetMethod("Register", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, null);
                System.Reflection.Assembly.LoadFrom(System.IO.Path.Combine(AppContext.BaseDirectory, "Late.dll"));
                using (var env = new LuaEnv()) LateCalls("before the first env", code => () => env.DoString(code)[0]);
                Console.WriteLine(failed == 0 ? "EDGES_PASS " + count : "EDGES_FAIL");
                return failed == 0 ? 0 : 1;
            }
#endif
#if EDGES_REFLECTION
            const bool generated = false;
#else
            const bool generated = true;
#endif
            using (var env = new LuaEnv())
            {
                Func<string, Func<object>> lua = code => () => { var r = env.DoString(code); return r == null || r.Length == 0 || r[0] == null ? "nil" : r[0]; };
                GC.KeepAlive(new Lib.Shared());   // loads its assembly
                env.DoString("S = CS.Edges.Structs; function fails(f, ...) return not pcall(f, ...) end");

                Check("auto-property", 42, lua("return S.ReadAuto(S.NewAuto(42))"));
                Check("record struct", 34, lua("return S.ReadPos(S.NewPos(3, 4))"));
                Check("private field", 42, lua("return S.ReadHalf(S.NewHalf())"));
                Check("nullable field", "1/9", lua("return S.ReadOpt(S.NewOpt())"));
                Check("PackAsTable property", 15, lua("return S.ReadTabled(S.NewTabled())"));
                Check("DateTime", 2020, lua("return S.ReadDate(S.NewDate())"));
                Check("TimeSpan", 42, lua("return S.ReadSpan(S.NewSpan())"));
                Check("[AdditionalProperties]", 42, lua("return S.ReadListed(S.NewListed())"));
                Check("[AdditionalProperties] table", generated ? 42 : 2, lua("return S.ReadListed({X = 4, Y = 2})"));
                Check("private field next to a property of its size", 7, lua("return S.ReadSized(S.NewSized())"));
                Check("private fields of properties", 123, lua("return S.ReadNamed(S.NewNamed())"));
                Check("table to a boxed struct", 7, lua("return S.ReadHalf({Open = 7})"));
                Check("struct without fields", "userdata", lua("return type(S.Nothing(CS.Edges.Empty()))"));

                env.DoString("function twice(a) return a * 2 end; function same(x) return x end; obj = {Level = 3, Twice = function(self, a) return a * 2 end}");
                Check("internal delegate", 8, () => env.Global.Get<InternalDelegate>("twice")(4));
                Check("internal interface", 8, () => env.Global.Get<IInternal>("obj").Twice(4));
                Check("internal interface property", 5, () => { var o = env.Global.Get<IInternal>("obj"); o.Level = 5; return env.Global.Get<IInternal>("obj").Level; });
                Check("delegate nested in an internal class", 42, () => env.Global.Get<Owner.NestedDelegate>("same")(new Half(1, 41)).Sum());
                Check("function pointer delegate is refused", true, () => { try { env.Global.Get<TakesFunctionPointer>("same"); return false; } catch (InvalidCastException) { return true; } });

                Check("method named op_Addition", 5, lua("local N = CS.Edges.Named; local a, b = N(), N(); a.V = 2; b.V = 3; return N.op_Addition(a, b).V"));
                Check("it is no operator", true, lua("local N = CS.Edges.Named; return fails(function() return N() + N() end)"));
                Check("instance method named op_UnaryNegation", -2, lua("local a = CS.Edges.Named(); a.V = 2; return a:op_UnaryNegation()"));
                Check("extension operator by name", 2, lua("local T = CS.Edges.Target; return CS.Edges.TargetOperators.op_Addition(T(), T()).V"));
                Check("tuple constructor", "1a", lua("local v = rawget(CS, xlua.import_generic_type('System.ValueTuple', CS.System.Int32, CS.System.String))(1, 'a'); return v.Item1 .. v.Item2"));
                Check("extension method on a type wrapped elsewhere", 3, lua("return CS.Lib.Shared():Thrice()"));

                Check("extension method of an interface is a static method only", "nil14",
                    lua("local t = CS.Lib.Thing(); return tostring(t.Double) .. CS.Edges.SharedExtensions.Double(t)"));

                Check("a class with nuint members loads", "1", lua("return CS.Edges.Limits().Other"));
                Check("overload next to a nuint one", 2, lua("return CS.Edges.Limits():Overloaded('a')"));
                Check("[Conditional], symbol not defined", generated ? 0 : 1, lua("local L = CS.Edges.Limits; L.Traced = 0; L.Trace(); return L.Traced"));
                Check("[Conditional], symbol defined", 10, lua("local L = CS.Edges.Limits; L.Traced = 0; L.Log(); return L.Traced"));
                Check("[OverloadResolutionPriority] as C# calls it", generated ? "object" : "string", lua("return CS.Edges.Limits():Send('x')"));
                Check("[OverloadResolutionPriority], other arguments", "string", lua("return CS.Edges.Limits():Mixed('x')"));
#if !EDGES_REFLECTION
                LateAssembly(env, lua);
#endif
            }
            Console.WriteLine(failed == 0 ? "EDGES_PASS " + count : "EDGES_FAIL " + failed + " of " + count);
            return failed == 0 ? 0 : 1;
        }
    }
}
