// Tests for code the suite did not run before 2026-10-18 (Test/README.md,
// "C# coverage"). Lua cases: StreamingAssets/luaCallCsCoverage.lua.
//
// Types with [LuaCallCSharp] get generated wrappers in the generated-code
// suites and emitted ones in the reflection suite; the others use emitted
// wrappers in the reflection suite and reflection in the generated-code
// suites. The C# side of the API (LuaTable, LuaFunction, LuaEnv, ObjectPool)
// is checked by the static methods of CSharpApi, which throw on a failure.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using XLua;

// Configuration only in the assembly-level forms, with no list that says the
// same (CaseAssemblyLevelConfig): what a project has once the migration tool
// has converted its lists and they are deleted. The emitted bridges and the
// reflection wrappers read these forms too.
[assembly: CSharpCallLua(typeof(Coverage.IAssemblyConfigured))]
[assembly: LuaCallCSharp(typeof(Coverage.AssemblyConfiguredExtensions))]
[assembly: BlackList(typeof(Coverage.AssemblyConfiguredTarget), "Hidden")]
// CaseGCOptimizeReaderEverywhere: an [AdditionalProperties] property of a packable GCOptimize struct.
[assembly: AdditionalProperties(typeof(Coverage.PropertyPoint), "Y")]
[assembly: BlackList(typeof(Coverage.AttributeListed), "AssemblyHidden")]
[assembly: BlackList(typeof(Coverage.AttributeListed), "AssemblyHiddenMethod", typeof(int))]

[assembly: BlackList(typeof(Coverage.Parity), "op_Multiply", typeof(Coverage.Parity), typeof(int))]
[assembly: BlackList(typeof(Coverage.ParityReflected), "op_Multiply", typeof(Coverage.ParityReflected), typeof(int))]
[assembly: DoNotGen(typeof(Coverage.LazyListed), "Both", "Mixed", "BothField", "BothProperty", "GetterListed", "BothEvent", "BothStatic")]

namespace Coverage
{
    public class Ref
    {
        public string Name;

        public Ref(string name)
        {
            Name = name;
        }
    }

    // Types that LuaTable reads and writes in TypeOpsFollowRegistrations; no bindings.
    public class CacheProbe
    {
        public int Value;
    }

    public class CacheProbePushed
    {
        public int Value;
    }

    public struct Point
    {
        public int X;
        public int Y;

        public Point(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    // Not in CSharpCallLua, and no generated or emitted bridge has their
    // signature: xLua builds them from DelegateBridge's generic Action and
    // Func methods (GenericDelegateBridge.cs), which is what IL2CPP builds do
    // for a delegate that was left out of CSharpCallLua.
    public delegate Ref NoBridgeFunc0();
    public delegate Ref NoBridgeFunc1(Ref a);
    public delegate Ref NoBridgeFunc2(Ref a, Ref b);
    public delegate Ref NoBridgeFunc3(Ref a, Ref b, Ref c);
    public delegate Ref NoBridgeFunc4(Ref a, Ref b, Ref c, Ref d);
    public delegate void NoBridgeAction1(Ref a);
    public delegate void NoBridgeAction2(Ref a, Ref b);
    public delegate void NoBridgeAction3(Ref a, Ref b, Ref c);
    public delegate void NoBridgeAction4(Ref a, Ref b, Ref c, Ref d);
    // A value-type result: the generic methods take it outside Unity only
    // (ObjectTranslator.getCreatorUsingGeneric, !XLUA_GENERAL).
    public delegate int NoBridgeValueResult(Ref a);
    // Neither has a generic method: a value-type parameter, five parameters.
    public delegate Ref NoBridgeValueParam(int a);
    public delegate Ref NoBridgeFive(Ref a, Ref b, Ref c, Ref d, Ref e);

    [LuaCallCSharp]
    public static class NoBridge
    {
        static Ref r(string name)
        {
            return new Ref(name);
        }

        static string name(Ref x)
        {
            return x == null ? "nil" : x.Name;
        }

        public static string Funcs(NoBridgeFunc0 f0, NoBridgeFunc1 f1, NoBridgeFunc2 f2, NoBridgeFunc3 f3, NoBridgeFunc4 f4)
        {
            return name(f0()) + "," + name(f1(r("a"))) + "," + name(f2(r("a"), r("b"))) + ","
                + name(f3(r("a"), r("b"), r("c"))) + "," + name(f4(r("a"), r("b"), r("c"), r("d")));
        }

        public static string Actions(NoBridgeAction1 a1, NoBridgeAction2 a2, NoBridgeAction3 a3, NoBridgeAction4 a4)
        {
            a1(r("a"));
            a2(r("a"), r("b"));
            a3(r("a"), r("b"), r("c"));
            a4(r("a"), r("b"), r("c"), r("d"));
            return "done";
        }

        public static int ValueResult(NoBridgeValueResult f)
        {
            return f(r("abc"));
        }

        public static string ValueParam(NoBridgeValueParam f)
        {
            return name(f(1));
        }

        public static string Five(NoBridgeFive f)
        {
            return name(f(r("a"), r("b"), r("c"), r("d"), r("e")));
        }

        // A Lua error inside the generic bridge reaches C# as a LuaException.
        public static string Throws(NoBridgeFunc1 f, NoBridgeAction1 a)
        {
            string result = "";
            try
            {
                f(r("x"));
            }
            catch (LuaException e)
            {
                result += e.Message.Contains("func failed") ? "func;" : e.Message;
            }
            try
            {
                a(r("x"));
            }
            catch (LuaException e)
            {
                result += e.Message.Contains("action failed") ? "action" : e.Message;
            }
            return result;
        }
    }

    // In the generated-code suites, the members listed in LazyConfig are
    // registered as lazy members (Utils.RegisterLazyFunc) and wrapped by
    // reflection on first use (Utils.LazyReflectionCall).
    [LuaCallCSharp]
    public class Lazy
    {
        public int Field = 1;
        public static int StaticField = 2;
        int prop = 3;
        static int staticProp = 4;
        public int Property { get { return prop; } set { prop = value; } }
        public static int StaticProperty { get { return staticProp; } set { staticProp = value; } }
        public int Method(int x) { return x + Field; }
        public static int StaticMethod(int x) { return x * 2; }
        public event Action Changed;
        public static event Action StaticChanged;
        public int Generated() { return 42; }

        public int Fire()
        {
            int n = 0;
            if (Changed != null) { Changed(); n++; }
            if (StaticChanged != null) { StaticChanged(); n++; }
            return n;
        }
    }

    public static class LazyConfig
    {
        [DoNotGen]
        public static Dictionary<Type, List<string>> DoNotGen = new Dictionary<Type, List<string>>()
        {
            { typeof(Lazy), new List<string>() { "Field", "StaticField", "Property", "StaticProperty",
                "Method", "StaticMethod", "Changed", "StaticChanged" } },
        };
    }

    // An array type in a [LuaCallCSharp] list. Generate Code wrote a wrapper
    // for it that did not compile ("new int[](_)" in __CreateInstance); it
    // now leaves array types out with a warning, as the source generator does
    // (XLSG004). Lua reaches every array through the common array metatable,
    // so nothing changes at run time (CaseListedArrayType).
    public static class ArrayTypeConfig
    {
        [LuaCallCSharp]
        public static List<Type> LuaCallCSharp = new List<Type>()
        {
            typeof(int[]),
        };
    }

    [LuaCallCSharp]
    public static class ListedArrays
    {
        public static int[] Make(int n)
        {
            return new int[n];
        }

        public static int Sum(int[] values)
        {
            int sum = 0;
            for (int i = 0; i < values.Length; i++) sum += values[i];
            return sum;
        }
    }

    // Members left out by a [BlackList] list: the generator and the emitted
    // wrappers must agree.
    [LuaCallCSharp]
    public class BlackListed
    {
        public int Visible = 1;
        public int Hidden = 2;
        public int HiddenMethod() { return 3; }
        public string Overload(int x) { return "int"; }
        public string Overload(string x) { return "string"; }
    }

    public static class BlackListConfig
    {
        [BlackList]
        public static List<List<string>> BlackList = new List<List<string>>()
        {
            new List<string>() { "Coverage.BlackListed", "Hidden" },
            new List<string>() { "Coverage.BlackListed", "HiddenMethod" },
            new List<string>() { "Coverage.BlackListed", "Overload", "System.String" },
        };

        // Members of Filtered and FilteredReflected hidden by a filter: the
        // generator, the emitted wrappers and the reflection wrappers must
        // all leave them out.
        [BlackList]
        public static Func<MemberInfo, bool> Filter = member =>
        {
            if (member.DeclaringType != typeof(Filtered) && member.DeclaringType != typeof(FilteredReflected)
                && member.DeclaringType != typeof(MemberExtensions))
            {
                return false;
            }
            if (member.Name.StartsWith("Hidden")) return true;
            var method = member as MethodBase;
            if (method == null || method.GetParameters().Length != 1) return false;
            var parameter = method.GetParameters()[0].ParameterType;
            return (method.Name == "Pick" && parameter == typeof(string))
                || (method.IsConstructor && parameter == typeof(int));
        };
    }

    // [BlackList] in the attribute forms only, on a type without configuration
    // (emitted or reflection wrappers): what players read (CaseBlackListAttributes,
    // also with XLUA_TEST_PLAYER_BLACKLIST, the players' rules in BlackListRules).
    public class AttributeListed
    {
        public int Visible = 1;
        [BlackList] public int AttributeHidden = 2;
        [BlackList] public int AttributeHiddenProperty { get { return 3; } }
        [BlackList] public int AttributeHiddenMethod() { return 4; }
        public int AssemblyHidden = 5;
        public string AssemblyHiddenMethod(int x) { return "int"; }
        public string AssemblyHiddenMethod(string s) { return "string"; }
        public string Made = "default";
        [BlackList] public AttributeListed(int x) { Made = "int"; }
        public AttributeListed() { }
    }

    // The same members twice: Filtered gets generated wrappers in the
    // generated-code suites, FilteredReflected (no [LuaCallCSharp]) uses
    // reflection there; both use emitted wrappers in the reflection suite.
    [LuaCallCSharp]
    public class Filtered
    {
        public string Made = "default";
        public Filtered() { }
        public Filtered(string s) { Made = "string"; }
        public Filtered(int x) { Made = "int"; }
        public int Visible = 1;
        public int HiddenField = 2;
        public int HiddenProperty { get { return 3; } set { } }
        public int HiddenMethod() { return 4; }
        public static int HiddenStatic() { return 5; }
        public static int HiddenStaticField = 6;
        public event Action HiddenEvent { add { } remove { } }
        public string Pick(int x) { return "int"; }
        public string Pick(string s) { return "string"; }
    }

    public class FilteredReflected
    {
        public string Made = "default";
        public FilteredReflected() { }
        public FilteredReflected(string s) { Made = "string"; }
        public FilteredReflected(int x) { Made = "int"; }
        public int Visible = 1;
        public int HiddenField = 2;
        public int HiddenProperty { get { return 3; } set { } }
        public int HiddenMethod() { return 4; }
        public static int HiddenStatic() { return 5; }
        public static int HiddenStaticField = 6;
        public event Action HiddenEvent { add { } remove { } }
        public string Pick(int x) { return "int"; }
        public string Pick(string s) { return "string"; }
    }

    // [DoNotGen] methods that share a name with an extension method: the
    // lazy member of generated code must also see the extension method, as
    // the emitted and reflection wrappers do.
    [LuaCallCSharp]
    public class LazyExtended
    {
        public string Method(int x) { return "own:" + x; }
        public static string StaticName(int x) { return "static:" + x; }
        public string Generated(int x) { return "own:" + x; }
    }

    public static class LazyExtendedConfig
    {
        [DoNotGen]
        public static Dictionary<Type, List<string>> DoNotGen = new Dictionary<Type, List<string>>()
        {
            { typeof(LazyExtended), new List<string>() { "Method", "StaticName", "ExtensionOnly" } },
        };
    }

    // A public method and an extension method of the same name, on a type
    // that xlua.private_accessible opens up.
    public class PrivateExtended
    {
        int secret = 7;
        public string Method(int x) { return "own:" + x; }
        int Secret() { return secret; }
    }

    [LuaCallCSharp]
    public static class MemberExtensions
    {
        public static string Method(this LazyExtended o, string s) { return "ext:" + s; }
        public static string StaticName(this LazyExtended o, string s) { return "ext:" + s; }
        public static string Generated(this LazyExtended o, string s) { return "ext:" + s; }
        public static string ExtensionOnly(this LazyExtended o) { return "ext"; }
        public static int HiddenExtension(this Filtered o) { return 7; }
        public static int HiddenExtension(this FilteredReflected o) { return 7; }
        public static string Method(this PrivateExtended o, string s) { return "ext:" + s; }
        public static string Describe(this ParityKind k) { return "kind " + k; }
        public static string Describe(this ParityKind k, int n) { return "kind " + k + n; }
    }

    // The functions that xlua.tofunction and xlua.get_generic_method made.
    public class MethodFunctions
    {
        public static int Twice(int n) { return 2 * n; }

        // How many C# functions the env that runs the Lua tests keeps for them and for a few others.
        public static int Kept()
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            object translator = typeof(LuaEnv).GetField("translator", hidden).GetValue(LuaEnvSingleton.Instance);
            return ((System.Collections.ICollection)typeof(ObjectTranslator).GetField("fix_cs_functions", hidden).GetValue(translator)).Count;
        }

        public static string Same(string s) { return s; }

        // A function asked for again uses a caster that was registered in between.
        public static string AfterACaster()
        {
            using (var env = new LuaEnv())
            {
                var translator = (ObjectTranslator)typeof(LuaEnv).GetField("translator", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(env);
                env.Global.Set("m", typeof(MethodFunctions).GetMethod("Same"));
                object before = env.DoString("return xlua.tofunction(m)('s')")[0];
                translator.RegisterCaster<string>((IntPtr L, int idx, out string v) => v = "replaced");
                return before + " " + env.DoString("return xlua.tofunction(m)('s')")[0];
            }
        }
    }

    // xlua.get_generic_method, and generic methods whose type parameters
    // are all constrained (Utils.MakeGenericMethodWithConstraints).
    public class Generics
    {
        public string Tag = "g";

        public static string Echo<T>(T x)
        {
            return typeof(T).Name + ":" + x;
        }

        public string Wrap<T>(T x)
        {
            return Tag + "<" + typeof(T).Name + ">" + x;
        }

        // Two generic methods with one name, for the index of xlua.get_generic_method.
        public static string Twin<T>(T x)
        {
            return "one";
        }

        public static string Twin<T>(T x, T y)
        {
            return "two";
        }

        public static string Pair<T1, T2>(T1 a, T2 b)
        {
            return typeof(T1).Name + "," + typeof(T2).Name;
        }

        public static string Constrained<T>(T x) where T : Ref
        {
            return typeof(T).Name + ":" + x.Name;
        }

        public static int NotGeneric()
        {
            return 0;
        }
    }

    [LuaCallCSharp]
    public class GenGenerics
    {
        public static string Constrained<T>(T x) where T : Ref
        {
            return typeof(T).Name + ":" + x.Name;
        }
    }

    [Flags]
    public enum Flags
    {
        None = 0,
        A = 1,
        B = 2,
        C = 4,
    }

    public enum Other
    {
        X = 1,
    }

    [Flags]
    public enum BigFlags : ulong
    {
        Low = 1,
        High = 0x8000000000000000,
    }

    public enum Signed : long
    {
        Minus = -2,
        One = 1,
    }

    [LuaCallCSharp]
    public static class Probe
    {
        public static int Twice(int x)
        {
            return x * 2;
        }

        // The type of what Lua passed, after XLua.Cast.* unwrapping.
        public static string TypeName(object o)
        {
            return o == null ? "null" : o.GetType().Name + ":" + o;
        }

        public static string EnumValue(object o)
        {
            return o.GetType().Name + ":" + Convert.ToString(o);
        }

        public static IntPtr Pointer(int value)
        {
            return new IntPtr(value);
        }

        // An int: a long result is an int64 userdata on LuaJIT.
        public static int PointerValue(IntPtr p)
        {
            return p.ToInt32();
        }

        public static string AssemblyName()
        {
            return typeof(Probe).Assembly.FullName;
        }

        public static object ReleaseTarget()
        {
            return new Ref("released");
        }

        public static float[] Floats() { return new float[] { 1.5f, 2.5f }; }
        public static double[] Doubles() { return new double[] { 0.25, 0.5 }; }
        public static bool[] Bools() { return new bool[] { true, false }; }
        public static long[] Longs() { return new long[] { long.MaxValue, -1 }; }
        public static ulong[] ULongs() { return new ulong[] { 1, ulong.MaxValue }; }
        public static sbyte[] SBytes() { return new sbyte[] { -128, 127 }; }
        public static short[] Shorts() { return new short[] { -32768, 32767 }; }
        public static ushort[] UShorts() { return new ushort[] { 0, 65535 }; }
        public static char[] Chars() { return new char[] { 'a', 'z' }; }
        public static uint[] UInts() { return new uint[] { 0, uint.MaxValue }; }
        public static IntPtr[] Pointers() { return new IntPtr[] { new IntPtr(1), new IntPtr(2) }; }
        public static decimal[] Decimals() { return new decimal[] { 1.25m, 2.5m }; }
        public static string[] Strings() { return new string[] { "x", "y" }; }
        public static PackedPoint[] PackedPoints() { return new PackedPoint[] { new PackedPoint(1, 2), new PackedPoint(3, 4) }; }

        // A parameter of type DelegateBridge takes the bridge of a Lua function itself.
        public static bool IsBridge(DelegateBridge bridge)
        {
            return bridge != null;
        }

        // Tables passed for array parameters (ObjectCasters' array caster).
        public static string Join(float[] f, double[] d, bool[] b, long[] l, ulong[] u, sbyte[] sb, short[] s,
            ushort[] us, char[] c, uint[] ui, string[] str)
        {
            return f[0] + "|" + d[0] + "|" + b[0] + "|" + l[0] + "|" + u[0] + "|" + sb[0] + "|" + s[0] + "|"
                + us[0] + "|" + c[0] + "|" + ui[0] + "|" + str[0];
        }

        public static string Pick(IIndexed x)
        {
            x[2] = 20;
            int sum = x.Sum(1, 2, 3);
            int calls = 0;
            Action handler = () => calls++;
            x.Changed += handler;
            x.Changed -= handler;
            return x[2] + "," + x.Count + "," + sum;
        }

        public static string Narrow(NarrowResult f, ByteResult b, CharResult c, SByteResult sb, UShortResult us)
        {
            decimal d = 1.5m;
            string s = "in";
            Point p = new Point(1, 2);
            short r = f(ref d, ref s, ref p);
            return r + "|" + d + "|" + s + "|" + p.X + "," + p.Y + "|" + b() + "|" + c() + "|" + sb() + "|" + us();
        }

        public static int Variadic(ParamsCallback f)
        {
            return f("head", 1, 2, 3);
        }
    }

    // Arrays of a GCOptimize struct go through the generated array helpers
    // (InternalGlobals.genTryArrayGetPtr) in the generated-code suites.
    [GCOptimize]
    [LuaCallCSharp]
    public struct PackedPoint
    {
        public int X;
        public int Y;

        public PackedPoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    // A packable GCOptimize struct with an [AdditionalProperties] property
    // (assembly attribute above, CaseGCOptimizeReaderEverywhere): with generated
    // bindings, a Lua table converts to it through the generated reader on every
    // path, which sets Y too (owner decision 2026-10-28); reflection fills public
    // fields only, so without generated bindings Y stays 0.
    [GCOptimize]
    [LuaCallCSharp]
    public struct PropertyPoint
    {
        public int X;
        int y;

        public int Y
        {
            get { return y; }
            set { y = value; }
        }
    }

    [LuaCallCSharp]
    public static class PropertyPointApi
    {
        // Whether generated bindings are registered (the source generator's passes).
        public static bool Generated()
        {
            return DelegateBridge.Gen_Flag;
        }

        static int code(PropertyPoint p)
        {
            return p.X * 10 + p.Y;
        }

        public static int Param(PropertyPoint p)
        {
            return code(p);
        }

        public static int Cast(LuaTable t)
        {
            return code(t.Cast<PropertyPoint>());
        }

        public static int Get(LuaTable t)
        {
            return code(t.Get<PropertyPoint>("v"));
        }

        public static int ListElement(List<PropertyPoint> list)
        {
            return code(list[0]);
        }

        public static int DictionaryValue(Dictionary<string, PropertyPoint> d)
        {
            return code(d["k"]);
        }
    }

    // Private members for xlua.access.
    public class Access
    {
        private int secret = 1;
        private static string staticSecret = "s";
        private int Prop { get; set; }
        private static int StaticProp { get; set; }
    }

    // A Lua table as a C# interface with an indexer, an event and a params method.
    [CSharpCallLua]
    public interface IIndexed
    {
        int this[int i] { get; set; }
        event Action Changed;
        int Count { get; }
        int Sum(params int[] values);
    }

    // Calls whose arguments and results are numbers and booleans, which cross
    // to native code together (CaseScalarCalls), and their neighbours with
    // another type or one argument more, which do not.
    [CSharpCallLua]
    public delegate double ScalarMix(float a, bool b, short c);
    [CSharpCallLua]
    public delegate bool ScalarBool(double a);
    [CSharpCallLua]
    public delegate float ScalarFour(int a, uint b, short c, char d);
    [CSharpCallLua]
    public delegate int ScalarText(string a, int b);
    [CSharpCallLua]
    public delegate void ScalarNothing();
    [CSharpCallLua]
    public delegate void ScalarParams(int a, params bool[] rest);

    [CSharpCallLua]
    public interface IScalars
    {
        float Rate { get; set; }
        bool On { get; set; }
        string Label { get; set; }
        int[] List { get; set; }
        int Plain();
        float Mul(float a, bool b);
        string Join(string a, int b);
        void Act(int a);
    }

    [LuaCallCSharp]
    public class ScalarTarget
    {
        public float Rate { get; set; }
        public ulong Big;
        public bool On;
        public sbyte Tiny { get; set; }
        public string Mix(int a, double b, bool c) { return a + "|" + b.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + c; }
        public string One(byte a) { return a.ToString(); }
        public string Four(int a, int b, int c, int d) { return a + "|" + b + "|" + c + "|" + d; }
        public static string Sum(long a, float b, char c) { return a + "|" + b.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)c; }
        public static float Larger(float a, float b) { return a > b ? a : b; }
        public static string Glue(string a, string b, string c) { return a + b + c; }
    }

    // Lua results converted to the narrow integer types, and ref parameters
    // of types other than the primitive ones.
    [CSharpCallLua]
    public delegate short NarrowResult(ref decimal d, ref string s, ref Point p);
    [CSharpCallLua]
    public delegate byte ByteResult();
    [CSharpCallLua]
    public delegate char CharResult();
    [CSharpCallLua]
    public delegate sbyte SByteResult();
    [CSharpCallLua]
    public delegate ushort UShortResult();
    [CSharpCallLua]
    public delegate int IntFunc(int x);
    [CSharpCallLua]
    public delegate int ParamsCallback(string head, params object[] rest);

    // Overloads that tell the checkers apart (ObjectCheckers): each method
    // has a string overload, so a wrong check picks the other one.
    public static class Checks
    {
        public static string Table(LuaTable t) { return "table"; }
        public static string Table(string s) { return "string"; }
        public static string Function(LuaFunction f) { return "function"; }
        public static string Function(string s) { return "string"; }
        public static string Decimal(decimal d) { return "decimal:" + d; }
        public static string Decimal(string s) { return "string"; }
        public static string Pointer(IntPtr p) { return "pointer:" + p.ToInt64(); }
        public static string Pointer(string s) { return "string"; }
        public static string ULong(ulong u) { return "ulong:" + u; }
        public static string ULong(string s) { return "string"; }
    }

    // Default parameter values that the emitted wrappers load as literals.
    public static class Defaults
    {
        public static string All(int first, uint a = 7, float b = 1.5f, decimal c = 2.5m, Point p = default(Point),
            string s = null, char ch = 'x', ulong u = 9, double d = 0.25, Flags f = Flags.B)
        {
            return first + "|" + a + "|" + b + "|" + c + "|" + p.X + "|" + (s == null ? "null" : s) + "|" + ch
                + "|" + u + "|" + d + "|" + f;
        }
    }

    // An instance event of a struct (CaseStructEvent): EventStruct has no
    // configuration (emitted wrappers, or reflection with GEN_CODE_MINIMIZE),
    // GenEventStruct has [LuaCallCSharp] (generated wrappers in the generated-code
    // suites). s:Changed('+', f) must store the struct with the handler back into
    // the Lua value; the emitted and generated wrappers added it to a copy.
    public struct EventStruct
    {
        public int Value;
        public event Action Changed;

        public int Fire()
        {
            if (Changed != null)
            {
                Changed();
                return 1;
            }
            return 0;
        }
    }

    [LuaCallCSharp]
    public struct GenEventStruct
    {
        public int Value;
        public event Action Changed;

        public int Fire()
        {
            if (Changed != null)
            {
                Changed();
                return 1;
            }
            return 0;
        }
    }

    // A struct held by a class: holder.Inner returns a copy, as in C#.
    public class EventStructHolder
    {
        public EventStruct Inner;

        public int FireInner()
        {
            return Inner.Fire();
        }
    }

    public class AliasBase
    {
        public int Base = 1;

        public static AliasBase MakeDerived()
        {
            return new AliasDerived();
        }
    }

    public class AliasDerived : AliasBase
    {
        public int Extra = 2;
    }

    // Bound, so that the cases run without reflection too (XLUA_NO_REFLECTION, the minimal preset).
    [LuaCallCSharp]
    public static class CSharpApi
    {
        // Runs check with a new LuaEnv and disposes it, as Upstream.StackRoom.Fresh does.
        static void fresh(Action<LuaEnv> check)
        {
            var env = new LuaEnv();
            try
            {
                check(env);
            }
            finally
            {
                env.FullGc();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                env.Tick();
                env.Dispose();
            }
        }

        static void expect(bool ok, string what)
        {
            if (!ok)
            {
                throw new Exception("check failed: " + what);
            }
        }

        static void expectEqual(object expected, object actual, string what)
        {
            if (!object.Equals(expected, actual))
            {
                throw new Exception(what + ": expected " + expected + " (" + (expected == null ? "null" : expected.GetType().Name)
                    + "), got " + actual + " (" + (actual == null ? "null" : actual.GetType().Name) + ")");
            }
        }

        // The Lua stack top of the env's main thread.
        static int top(LuaEnv env)
        {
            var property = typeof(LuaEnv).GetProperty("L", BindingFlags.Instance | BindingFlags.NonPublic);
            return XLua.LuaDLL.Bridge.lua_gettop((IntPtr)property.GetValue(env, null));
        }

        static string throws(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                return e.GetType().Name + ": " + e.Message;
            }
            throw new Exception("expected an exception");
        }

        public static void LuaTableApi()
        {
            fresh(env =>
            {
                env.DoString("t = { 10, 20, 30, a = 'x', b = 'y', [true] = 1 }");
                LuaTable t = env.Global.Get<LuaTable>("t");
                expectEqual(3, t.Length, "Length");
                expect(t.ContainsKey("a"), "ContainsKey a");
                expect(t.ContainsKey(2), "ContainsKey 2");
                expect(!t.ContainsKey("missing"), "ContainsKey missing");
                expectEqual("x", t.Get<string, string>("a"), "Get<TKey, TValue>");
                expectEqual("y", t.Get<string>("b"), "Get<TValue>(string)");
                expectEqual(20, t.Get<int, int>(2), "Get by int key");
#pragma warning disable 618
                expectEqual("x", t.Get<string>((object)"a"), "obsolete Get<T>(object)");
                expectEqual("x", t["a"], "obsolete this[string]");
                t["c"] = "z";
                expectEqual("z", t.Get<string, string>("c"), "obsolete this[string] setter");
                t[(object)4] = 40L;
                expectEqual(40L, Convert.ToInt64(t[(object)4]), "obsolete this[object]");
#pragma warning restore 618

                var strings = new List<string>();
                t.ForEach<string, string>((k, v) => strings.Add(k + "=" + v));
                strings.Sort(StringComparer.Ordinal);
                expectEqual("a=x,b=y,c=z", string.Join(",", strings.ToArray()), "ForEach<string, string>");
                long sum = 0;
                t.ForEach<long, long>((k, v) => sum += k * v);
                expectEqual(1 * 10 + 2 * 20 + 3 * 30 + 4 * 40L, sum, "ForEach<long, long>");

#if !THREAD_SAFE && !HOTFIX_ENABLE
                int keys = 0;
                foreach (var key in t.GetKeys())
                {
                    keys++;
                }
                expectEqual(8, keys, "GetKeys");
                var numbers = new List<long>();
                foreach (var key in t.GetKeys<long>())
                {
                    numbers.Add(key);
                }
                numbers.Sort();
                expectEqual("1,2,3,4", string.Join(",", numbers.ConvertAll(n => n.ToString()).ToArray()), "GetKeys<long>");
                // Leaving the loop early restores the stack.
                int before = top(env);
                foreach (var key in t.GetKeys())
                {
                    break;
                }
                expectEqual(before, top(env), "GetKeys break");
#endif

                expect(t.ToString().StartsWith("table :"), "ToString");
                env.DoString("meta = { __index = function(_, k) return 'meta:' .. k end }");
                t.SetMetaTable(env.Global.Get<LuaTable>("meta"));
                expectEqual("meta:q", t.Get<string, string>("q"), "SetMetaTable");
                expect(t.ContainsKey("q"), "ContainsKey goes through __index");

                env.DoString("point = { X = 3, Y = 4 } list = { 5, 6 } dict = { k = 7 }");
                Point p = env.Global.Get<LuaTable>("point").Cast<Point>();
                expectEqual(7, p.X + p.Y, "Cast<Point>");
                List<int> list = env.Global.Get<LuaTable>("list").Cast<List<int>>();
                expectEqual(11, list[0] + list[1], "Cast<List<int>>");
                Dictionary<string, int> dict = env.Global.Get<LuaTable>("dict").Cast<Dictionary<string, int>>();
                expectEqual(7, dict["k"], "Cast<Dictionary>");
                expectEqual(0, top(env), "stack after LuaTable calls");

                // Errors raised by metamethods reach C# as exceptions and leave the stack as it was.
                env.DoString("bad = setmetatable({}, { __index = function() error('no read') end, __newindex = function() error('no write') end })");
                LuaTable bad = env.Global.Get<LuaTable>("bad");
                expect(throws(() => bad.Get<string, int>("x")).Contains("no read"), "Get with a failing __index");
                expect(throws(() => bad.ContainsKey("x")).Contains("no read"), "ContainsKey with a failing __index");
                expect(throws(() => bad.Set("x", 1)).Contains("no write"), "Set with a failing __newindex");
                expect(throws(() => bad.GetInPath<int>("x")).Contains("no read"), "GetInPath with a failing __index");
                expect(throws(() => bad.SetInPath("x", 1)).Contains("no write"), "SetInPath with a failing __newindex");
                expectEqual(0, top(env), "stack after the metamethod errors");
            });
        }

        // A nil read into a value type throws InvalidCastException and must
        // leave the Lua stack as it was.
        public static string NilToValueTypeKeepsStack()
        {
            string messages = "";
            fresh(env =>
            {
                env.DoString("t = { inner = {} }");
                LuaTable t = env.Global.Get<LuaTable>("t");
                int before = top(env);
                for (int i = 0; i < 3; i++)
                {
                    try
                    {
                        t.Get<string, int>("missing");
                        throw new Exception("Get<string, int> of nil must throw");
                    }
                    catch (InvalidCastException e)
                    {
                        if (i == 0) messages += e.Message + ";";
                    }
                    try
                    {
                        t.GetInPath<double>("inner.missing");
                        throw new Exception("GetInPath<double> of nil must throw");
                    }
                    catch (InvalidCastException e)
                    {
                        if (i == 0) messages += e.Message;
                    }
                }
                expectEqual(before, top(env), "Lua stack top after the exceptions");
            });
            return messages;
        }

        // A Cast that throws must leave the Lua stack as it was.
        public static void FailedCastKeepsStack()
        {
            fresh(env =>
            {
                env.DoString("t = {} function f() end");
                LuaTable t = env.Global.Get<LuaTable>("t");
                LuaFunction f = env.Global.Get<LuaFunction>("f");
                int before = top(env);
                for (int i = 0; i < 3; i++)
                {
                    expect(throws(() => f.Cast<NoBridgeValueParam>()).StartsWith("InvalidCastException"), "LuaFunction.Cast to a delegate without a bridge");
                    expect(throws(() => t.Cast<IDisposable>()).StartsWith("InvalidCastException"), "LuaTable.Cast to an interface not in CSharpCallLua");
                }
                expectEqual(before, top(env), "Lua stack top after the exceptions");
            });
        }

        // The errors of typical beginner mistakes in C# say what is wrong and what to do.
        public static void BeginnerErrors()
        {
            Action<string, Action> says = (text, action) =>
            {
                string error = throws(action);
                expect(error.Contains(text), "expected '" + text + "' in: " + error);
            };

            fresh(env =>
            {
                const string nullCode = "ArgumentNullException: the Lua code is null: the file or asset it comes from was not found or not loaded";
                says(nullCode, () => env.DoString((string)null));
                says(nullCode, () => env.DoString((byte[])null));
                says(nullCode, () => env.LoadString((string)null));
                says(nullCode, () => env.LoadString<LuaFunction>((byte[])null));
                says("ArgumentNullException", () => env.AddLoader(null));
                expectEqual(false, env.Global.ContainsKey("missing"), "ContainsKey");
                expectEqual(null, env.Global.Get<object>("missing"), "nil read as object");
                says("LuaException: the Lua error is a table (table :", () => env.DoString("error({code = 1})"));
                says("raise a string, error('...'), or catch the table in Lua with pcall", () => env.DoString("error({code = 1})"));
                // A string error keeps the chunk, the line and the traceback.
                says("LuaException: game/main.lua:2: boom", () => env.DoString("\nerror('boom')", "@game/main.lua"));
                says("stack traceback:", () => env.DoString("\nerror('boom')", "@game/main.lua"));
            });

            var disposed = new LuaEnv();
            LuaTable table = disposed.NewTable();
            disposed.Dispose();
            foreach (var use in new Action[] { () => disposed.DoString("x = 1"), () => disposed.Tick(), () => table.Set("x", 1) })
            {
                says("ObjectDisposedException: this lua env had disposed! The LuaEnv, or a LuaTable, LuaFunction, delegate or interface"
                    + " that came from it, was used after LuaEnv.Dispose()", use);
            }

            // Dispose closes the env and warns: once, with the types of a function's delegates, and at most five functions.
            Func<Func<LuaEnv, object>, string> warns = hold =>
            {
                var closed = new LuaEnv();
                object held = hold(closed);
                string text = Upstream.DisposedEnvBridges.Warnings(closed.Dispose);
                GC.KeepAlive(held);
                expectEqual(text == "" ? 0 : 1, text.Trim().Split('\n').Length - (text == "" ? 1 : 0), "warnings");
                return text;
            };
            Action<string, string> contains = (part, text) => expect(text.Contains(part), "expected '" + part + "' in: " + text);
            const string start = "xLua: this LuaEnv was closed while C# still held ";
            const string end = ". A later call of one of them throws ObjectDisposedException. To let go of them before Dispose, set the fields that hold them to null";
            contains(start + "1 Lua function(s) as delegates: System.Action (game/held.lua)" + end, warns(env => env.LoadString<Action>("x = 1", "@game/held.lua")));
            string two = warns(env =>
            {
                env.DoString("function twice() end", "@game/two.lua");
                return new object[] { env.Global.Get<Action>("twice"), env.Global.Get<ParamsBytes>("twice") };
            });
            contains("1 Lua function(s) as delegates: System.Action and ", two);
            contains(" (game/two.lua:1)" + end, two);
            Func<LuaEnv, object> seven = env =>
            {
                env.DoString("for i = 1, 7 do _G['f' .. i] = load('\\n\\nreturn function() end', '@game/f' .. i .. '.lua')() end");
                var many = new List<Action>();
                for (int i = 1; i <= 7; i++) many.Add(env.Global.Get<Action>("f" + i));
                return many;
            };
            string named = warns(seven);
            contains("7 Lua function(s) as delegates: System.Action (game/f", named);
            contains(".lua:3) and 2 more" + end, named);
            // Without debug.getinfo, or when it fails, it still says the types.
            foreach (string getinfo in new[] { "nil", "error" })
            {
                contains("delegates: System.Action, System.Action, System.Action, System.Action, System.Action and 2 more" + end,
                    warns(env => { object many = seven(env); env.DoString("debug.getinfo = " + getinfo); return many; }));
            }
            // Nothing is held, or only what never counted.
            expectEqual("", warns(env => null), "a warning without a delegate");
            expectEqual("", warns(env => env.NewTable()), "a warning for a table");
        }

        // The messages name the type with TypeExtensions.GetFriendlyName.
        public static string FriendlyNames()
        {
            var names = new List<string>();
            fresh(env =>
            {
                LuaTable t = env.NewTable();
                Action<Action> add = a =>
                {
                    try
                    {
                        a();
                    }
                    catch (InvalidCastException e)
                    {
                        // "can not assign nil to T: the table has no value for 'x'. ..."
                        expect(e.Message.Contains(": the table has no value for 'x'. "), "the message names the key: " + e.Message);
                        names.Add(e.Message.Substring(0, e.Message.IndexOf(": the table")).Replace("can not assign nil to ", ""));
                    }
                };
                add(() => t.GetInPath<int>("x"));
                add(() => t.GetInPath<short>("x"));
                add(() => t.GetInPath<byte>("x"));
                add(() => t.GetInPath<bool>("x"));
                add(() => t.GetInPath<long>("x"));
                add(() => t.GetInPath<float>("x"));
                add(() => t.GetInPath<double>("x"));
                add(() => t.GetInPath<decimal>("x"));
                add(() => t.GetInPath<KeyValuePair<int, string>>("x"));
                add(() => t.GetInPath<Point>("x"));
            });
            return string.Join(";", names.ToArray());
        }

        // LuaTable.Get, ContainsKey and Set read and write raw where
        // lua_gettable and lua_settable run no metamethod (a present key, a
        // missing key of a table without a metatable) and through lua_pcall
        // otherwise (build/xlua.c, xlua_getref_get): string keys and other
        // keys, a missing key with __index and __newindex, a metatable without
        // them, a value that is not a table, and the errors. The results are
        // lua_gettable's and lua_settable's, and the stack stays as it was.
        public static void LuaTableRawPaths()
        {
            fresh(env =>
            {
                env.DoString(@"
                    log = {}
                    plain = { a = 1, f = false, [2] = 'two', ['n\0ul'] = 'nul key', ['\195\169'] = 'accent' }
                    base = { b = 'from base' }
                    child = setmetatable({ a = 'own' }, { __index = base,
                        __newindex = function(t, k, v) log[#log + 1] = tostring(k) rawset(t, k, v) end })
                    nometa = setmetatable({}, {})
                    bad = setmetatable({ x = 'raw' }, { __index = function(t, k) error('no ' .. k) end,
                        __newindex = function(t, k, v) error('ro ' .. k) end })");
                LuaTable plain = env.Global.Get<LuaTable>("plain"), child = env.Global.Get<LuaTable>("child");
                LuaTable nometa = env.Global.Get<LuaTable>("nometa"), bad = env.Global.Get<LuaTable>("bad");
                int before = top(env);

                expectEqual(1, plain.Get<string, int>("a"), "a present string key");
                expectEqual(false, plain.Get<string, bool>("f"), "false");
                expect(plain.ContainsKey("f"), "false is a value");
                expectEqual("two", plain.Get<int, string>(2), "a present int key");
                // NATIVE_LUA_PUSHSTRING pushes the key with lua_pushstring, which
                // ends it at the first NUL (CaseUtf8EmbeddedNul): the key that
                // reaches Lua is "n", which the table does not have.
                expectEqual(BridgeHardening.Defines.NativeLuaPushString() ? null : "nul key",
                    plain.Get<string, string>("n\0ul"), "a key with a NUL");
                expectEqual("accent", plain.Get<string, string>("\u00e9"), "a key that is not ASCII");
                expectEqual(null, plain.Get<string, string>("missing"), "a missing key, no metatable");
                expect(!plain.ContainsKey("missing") && !plain.ContainsKey(3), "ContainsKey of missing keys");
                expectEqual("own", child.Get<string, string>("a"), "a present key with __index");
                expectEqual("from base", child.Get<string, string>("b"), "a missing key: __index");
                expect(child.ContainsKey("b") && !child.ContainsKey("c"), "ContainsKey through __index");
                expectEqual(null, nometa.Get<string, string>("x"), "a metatable without __index");
                expectEqual("raw", bad.Get<string, string>("x"), "a present key: no __index");
                expect(throws(() => bad.Get<string, int>("y")).Contains("no y"), "a failing __index, string key");
                expect(throws(() => bad.Get<int, int>(1)).Contains("no 1"), "a failing __index, int key");
                expect(throws(() => bad.ContainsKey("z")).Contains("no z"), "ContainsKey with a failing __index");

                child.Set("a", "changed");  // present: no __newindex
                child.Set("n", "new");      // missing: __newindex
                child.Set(5, "five");
                child.Set<string, string>("a", null);  // present: set to nil without __newindex
                child.Set("a", "again");    // missing again: __newindex
                expectEqual("again", child.Get<string, string>("a"), "Set through __newindex");
                expectEqual("five", child.Get<int, string>(5), "Set of an int key through __newindex");
                expectEqual("n,5,a", env.DoString("return table.concat(log, ',')")[0], "__newindex calls");
                plain.Set("new", 7);        // missing, no metatable
                plain.Set(2, "deux");       // present int key
                expectEqual(7, plain.Get<string, int>("new"), "Set of a new key");
                expectEqual("deux", plain.Get<int, string>(2), "Set of a present int key");
                bad.Set("x", "raw2");       // present: no __newindex
                expectEqual("raw2", bad.Get<string, string>("x"), "Set of a present key with __newindex");
                expect(throws(() => bad.Set("y", 1)).Contains("ro y"), "a failing __newindex, string key");
                expect(throws(() => bad.Set(2, 1)).Contains("ro 2"), "a failing __newindex, int key");
                expectEqual(before, top(env), "stack after the reads and writes");

                // A LuaTable whose value is not a table: lua_gettable and lua_settable as before.
                var L = (IntPtr)typeof(LuaEnv).GetProperty("L", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(env, null);
                XLua.LuaDLL.Bridge.lua_pushstring(L, "text");
                using (var text = new LuaTable(XLua.LuaDLL.Lua.luaL_ref(L), env))
                {
                    expect(text.Get<string, LuaFunction>("upper") != null, "a string's __index");
                    expect(!text.ContainsKey("nothere"), "ContainsKey on a string");
                    expect(throws(() => text.Set("x", 1)).Contains("index"), "Set on a string");
                    expect(throws(() => text.Set(1, 1)).Contains("index"), "Set of an int key on a string");
                }
                expectEqual(before, top(env), "stack after the string");

                // GetInPath and SetInPath: an ASCII path as a C string from the shared buffer, any other through
                // the string marshaler as before.
                env.DoString("paths = { a = { b = 'ab' }, [string.char(195, 169)] = { x = 'accent' } }");
                LuaTable paths = env.Global.Get<LuaTable>("paths");
                expectEqual("ab", paths.GetInPath<string>("a.b"), "an ASCII path");
                expectEqual("accent", paths.GetInPath<string>("\u00e9.x"), "a path that is not ASCII");
                expectEqual(null, paths.GetInPath<string>(new string('z', 300)), "a path longer than the buffer");
                paths.SetInPath("a.c", "ac");
                paths.SetInPath("\u00e9.y", "accent y");
                expectEqual("ac", paths.GetInPath<string>("a.c"), "SetInPath of an ASCII path");
                expectEqual("accent y", paths.GetInPath<string>("\u00e9.y"), "SetInPath of a path that is not ASCII");
                expectEqual(before, top(env), "stack after the paths");
            });
        }

        // LuaTable.Get of a number or a boolean converts and pops the value in
        // its native call (xlua_getref_getvalue, 2026-10-31). For every such
        // type and value, Get gives the value or
        // the exception that GetInPath gives, which still reads through
        // ObjectTranslator.Get<T>: raw, through __index, by string and by
        // integer key. 64-bit integers keep all their bits, and the stack
        // stays as it was.
        public static void LuaTableNumberReads()
        {
            fresh(env =>
            {
                env.DoString(@"
                    vals = { i = 7, neg = -1, big = 2^53, frac = 2.75, nan = 0/0, inf = 1/0, huge = 1e300, two63 = 2^63,
                        s = '12', hex = '0x10', sfrac = '2.75', word = 'abc', yes = true, no = false, tab = {}, fn = print }
                    proxy = setmetatable({}, { __index = vals })");
                LuaTable vals = env.Global.Get<LuaTable>("vals"), proxy = env.Global.Get<LuaTable>("proxy");
                vals.Set("max", long.MaxValue);
                vals.Set("min", long.MinValue);
                vals.Set("umax", ulong.MaxValue);
                vals.Set("big1", (1L << 53) + 1);
                vals.Set("f", 0.1f);
                int before = top(env);
                string[] keys = { "i", "neg", "big", "frac", "nan", "inf", "huge", "two63", "s", "hex", "sfrac", "word",
                    "yes", "no", "tab", "fn", "max", "min", "umax", "big1", "f", "missing" };
                int compared = 0;
                Action<string, Func<object>, Func<object>> same = (what, get, reference) =>
                {
                    string got, want;
                    try { got = "value " + Convert.ToString(get(), System.Globalization.CultureInfo.InvariantCulture); }
                    catch (Exception e) { got = e.GetType().Name + ": " + e.Message; }
                    try { want = "value " + Convert.ToString(reference(), System.Globalization.CultureInfo.InvariantCulture); }
                    catch (Exception e) { want = e.GetType().Name + ": " + e.Message; }
                    expectEqual(want, got, what);
                    compared++;
                };
                foreach (LuaTable t in new[] { vals, proxy })
                {
                    foreach (string k in keys)
                    {
                        LuaTable tb = t;
                        string key = k;
                        same("int " + key, () => tb.Get<string, int>(key), () => tb.GetInPath<int>(key));
                        same("long " + key, () => tb.Get<string, long>(key), () => tb.GetInPath<long>(key));
                        same("uint " + key, () => tb.Get<string, uint>(key), () => tb.GetInPath<uint>(key));
                        same("ulong " + key, () => tb.Get<string, ulong>(key), () => tb.GetInPath<ulong>(key));
                        same("double " + key, () => tb.Get<string, double>(key), () => tb.GetInPath<double>(key));
                        same("float " + key, () => tb.Get<string, float>(key), () => tb.GetInPath<float>(key));
                        same("bool " + key, () => tb.Get<string, bool>(key), () => tb.GetInPath<bool>(key));
                        same("ContainsKey " + key, () => tb.ContainsKey(key), () => tb.GetInPath<object>(key) != null);
                    }
                }
                expectEqual(2 * keys.Length * 8, compared, "comparisons");
                expectEqual(long.MaxValue, vals.Get<string, long>("max"), "long.MaxValue");
                expectEqual(long.MinValue, vals.Get<string, long>("min"), "long.MinValue");
                expectEqual(ulong.MaxValue, vals.Get<string, ulong>("umax"), "ulong.MaxValue");
                expectEqual((1L << 53) + 1, proxy.Get<string, long>("big1"), "2^53 + 1 through __index");
                expectEqual(0.1f, vals.Get<string, float>("f"), "a float");
                expectEqual(true, double.IsNaN(vals.Get<string, double>("nan")), "NaN");
                expectEqual("InvalidCastException: number has no integer representation",
                    throws(() => vals.Get<string, int>("frac")), "a fraction for an int");
                expectEqual("InvalidCastException: can not assign nil to int: the table has no value for 'missing'. Check the name and that"
                    + " the Lua code that sets it has run; if it may be missing, use ContainsKey first or read it as object",
                    throws(() => vals.Get<string, int>("missing")), "nil for an int");

                // Integer keys: the same values in a sequence, against their string-keyed copies.
                env.DoString(@"
                    arr = { 7, 2.75, '12', 'abc', true, false, {}, 2^53, -1 }
                    named = {}
                    for i = 1, #arr do named[tostring(i)] = arr[i] end");
                LuaTable arr = env.Global.Get<LuaTable>("arr"), named = env.Global.Get<LuaTable>("named");
                arr.Set(10, long.MinValue);
                named.Set("10", long.MinValue);
                for (int i = 1; i <= 11; i++)
                {
                    int n = i;
                    string key = i.ToString();
                    same("int [" + n + "]", () => arr.Get<int, int>(n), () => named.GetInPath<int>(key));
                    same("long [" + n + "]", () => arr.Get<int, long>(n), () => named.GetInPath<long>(key));
                    same("ulong [" + n + "]", () => arr.Get<int, ulong>(n), () => named.GetInPath<ulong>(key));
                    same("double [" + n + "]", () => arr.Get<int, double>(n), () => named.GetInPath<double>(key));
                    same("bool [" + n + "]", () => arr.Get<int, bool>(n), () => named.GetInPath<bool>(key));
                    same("ContainsKey [" + n + "]", () => arr.ContainsKey(n), () => named.GetInPath<object>(key) != null);
                }
                expectEqual(long.MinValue, arr.Get<int, long>(10), "long.MinValue by an int key");
                expectEqual(before, top(env), "stack after the reads");
            });
        }

        // Delegates of Lua functions that Dispose releases before their env goes,
        // which must not wait for the garbage collector to find them unreachable.
        sealed class Delegates : IDisposable
        {
            readonly LuaEnv env;
            readonly List<IDisposable> bridges = new List<IDisposable>();

            public Delegates(LuaEnv env) { this.env = env; }

            public T Get<T>(string name) where T : class
            {
                var d = env.Global.Get<T>(name);
                bridges.Add((IDisposable)((Delegate)(object)d).Target);
                return d;
            }

            public void Dispose()
            {
                foreach (var b in bridges) b.Dispose();
            }
        }

        // One LuaEnv per thread and nothing shared: names, strings of both
        // languages, short, not ASCII and long, delegates and Dispose. Until
        // 2026-12-24 the strings of all threads went through one buffer.
        public static string EnvPerThread(int threads, int envs, int calls)
        {
            var errors = new List<string>();
            var workers = new System.Threading.Thread[threads];
            for (int t = 0; t < threads; t++)
            {
                int id = t;
                workers[t] = new System.Threading.Thread(() =>
                {
                    try
                    {
                        for (int e = 0; e < envs; e++) useEnv(id, e, calls);
                    }
                    catch (Exception e)
                    {
                        lock (errors) errors.Add("thread " + id + ": " + e.Message);
                    }
                }, 4 * 1024 * 1024);
            }
            foreach (var w in workers) w.Start();
            foreach (var w in workers) w.Join();
            return string.Join("; ", errors.ToArray());
        }

        static void useEnv(int thread, int round, int calls)
        {
            // Not fresh(), whose own GC.WaitForPendingFinalizers on several threads can hang (DisposeOnTwoThreads).
            using (var env = new LuaEnv())
            using (var delegates = new Delegates(env)) useEnv(env, delegates.Get<Func<string, string>>, thread, round, calls);
        }

        static void useEnv(LuaEnv env, Func<string, Func<string, string>> get, int thread, int round, int calls)
        {
            string own = "t" + thread + "r" + round;
            string[] texts = { own, own + " \u00e7\u011f\u4e16\u754c", new string((char)('a' + thread), 300) + own };
            env.DoString("t = { inner = {} } function echo(s) return s .. '!' end");
            var echo = get("echo");
            var inner = env.Global.Get<LuaTable>("t");
            for (int i = 0; i < calls; i++)
            {
                string text = texts[i % texts.Length], key = own + "k" + i % 50;
                inner.Set(key, text);
                expectEqual(text, inner.Get<string, string>(key), "a table value");
                inner.SetInPath("inner." + key, i);
                expectEqual(i, inner.GetInPath<int>("inner." + key), "a value by path");
                expectEqual(text + "!", echo(text), "a delegate");
                object[] r = env.DoString("local o = CS.Coverage.ScalarTarget() o.Rate = " + i + " return '" + text + "' .. o:One(" + i % 256
                    + "), CS.Coverage.ScalarTarget.Larger(o.Rate, 1), CS.Coverage.ScalarTarget.Glue('" + own + "', '-', '" + text + "'), t." + key);
                expectEqual(text + i % 256, r[0], "a chunk's string");
                expectEqual((double)Math.Max(i, 1), Convert.ToDouble(r[1]), "a static method's number");
                expectEqual(own + "-" + text, r[2], "a static method's string");
                expectEqual(text, r[3], "a field");
            }
        }

        sealed class SlowToFinalize
        {
            ~SlowToFinalize() { System.Threading.Thread.Sleep(1); }
        }

        // Two envs disposed at the same time. Mono and IL2CPP wake one of the
        // threads that wait for the finalizers: until 2026-12-24 the other one
        // stayed in Dispose.
        public static string DisposeOnTwoThreads()
        {
            for (int round = 0; round < 10; round++)
            {
                var both = new System.Threading.Barrier(2);
                var disposed = new System.Threading.CountdownEvent(2);
                var leave = new System.Threading.ManualResetEvent(false);
                System.Threading.ThreadStart use = () =>
                {
                    var env = new LuaEnv();
                    // Finalizers still run when both threads wait for them.
                    for (int i = 0; i < 10; i++) new SlowToFinalize();
                    both.SignalAndWait();
                    env.Dispose();
                    disposed.Signal();
                    // A thread that ends wakes the finalizer thread, which lets the other one go.
                    leave.WaitOne();
                };
                for (int i = 0; i < 2; i++) new System.Threading.Thread(use) { IsBackground = true }.Start();
                bool done = disposed.Wait(30000);
                leave.Set();
                if (!done) return "round " + round + ": a thread is still in Dispose after 30 s";
            }
            return "";
        }

        // Strings pushed while a __gc, which pushes and reads strings of its own, may run.
        public static string StringsAndFinalizers()
        {
            string wrong = "";
            fresh(env =>
            {
                env.DoString(@"
                    local Target = CS.Coverage.ScalarTarget
                    runs = 0
                    local function gc() runs = runs + 1 Target.Glue('finalizer', 'zzzzzzzzzzzzzzzzzzzz', '!') end
                    function garbage()
                        for i = 1, 20 do
                            if newproxy then getmetatable(newproxy(true)).__gc = gc else setmetatable({}, {__gc = gc}) end
                        end
                    end
                    function same(s) return s end");
                using (var delegates = new Delegates(env))
                {
                    var garbage = delegates.Get<Action>("garbage");
                    var same = delegates.Get<Func<string, string>>("same");
                    for (int i = 0; i < 3000 && wrong == ""; i++)
                    {
                        garbage();
                        string text = "a text of its own " + i;
                        string got = same(text);
                        if (got != text) wrong = "'" + text + "' came back as '" + got + "'";
                    }
                }
                expect(env.Global.Get<int>("runs") > 0, "finalizers ran");
            });
            return wrong;
        }

        // Bridges whose arguments and results are numbers and booleans, and
        // their neighbours: the values, the errors and the stack after both.
        public static void ScalarCalls()
        {
            fresh(env =>
            {
                using (var delegates = new Delegates(env)) scalarCalls(env, delegates);
            });
        }

        static void scalarCalls(LuaEnv env, Delegates delegates)
        {
            env.DoString(@"
                seen = ''
                function mix(a, b, c) seen = tostring(a) .. ' ' .. tostring(b) .. ' ' .. tostring(c) return result end
                function four(a, b, c, d) return a + b + c + d end
                function text(a, b) return #a + b end
                function count(...) seen = select('#', ...) end
                function fail() error('no luck') end
                t = { Rate = 0.5, On = true, Label = 'x', List = {1, 2} }
                function t:Plain() return self == t and 1 or 0 end
                function t:Mul(a, b) return b and a * 2 or a end
                function t:Join(a, b) return a .. b end
                function t:Act(a) self.Rate = a end
                bad = setmetatable({ Plain = 5, Mul = fail, Join = fail }, {
                    __index = function(_, k) if k ~= 'Act' then error('no ' .. k) end end,
                    __newindex = function(_, k) error('fixed ' .. k) end })
                inherited = setmetatable({}, {__index = t})");
            var g = env.Global;
            int before = top(env);
            Action<string, string, Action> raises = (what, expected, action) =>
            {
                string got = throws(action);
                expect(got.Contains(expected), what + ": " + got);
                expectEqual(before, top(env), what + ": the stack");
            };

            var mix = delegates.Get<ScalarMix>("mix");
            before = top(env);
            foreach (var c in new[] { new[] { "2.5", "2.5" }, new[] { "3", "3" }, new[] { "'12'", "12" }, new[] { "nil", "0" }, new[] { "{}", "0" } })
            {
                env.DoString("result = " + c[0]);
                expectEqual(double.Parse(c[1], System.Globalization.CultureInfo.InvariantCulture), mix(0.25f, true, -3), "a double result of " + c[0]);
            }
            expectEqual("0.25 true -3", g.Get<string>("seen"), "a float, a bool and a short");
            var truth = delegates.Get<ScalarBool>("mix");
            foreach (var c in new[] { new[] { "false", "False" }, new[] { "nil", "False" }, new[] { "0", "True" } })
            {
                env.DoString("result = " + c[0]);
                expectEqual(c[1], truth(double.MaxValue).ToString(), "a bool result of " + c[0]);
            }
            expectEqual("nil nil", g.Get<string>("seen").Substring(g.Get<string>("seen").IndexOf(' ') + 1), "one argument");
            expectEqual(4294967300f, delegates.Get<ScalarFour>("four")(-1, uint.MaxValue, 5, (char)1), "four arguments");
            expectEqual(7, delegates.Get<ScalarText>("text")("abc", 4), "a string and an int");
            delegates.Get<ScalarNothing>("count")();
            expectEqual(0, g.Get<int>("seen"), "no argument");
            delegates.Get<ScalarParams>("count")(1, true, false);
            expectEqual(3, g.Get<int>("seen"), "params");
            delegates.Get<Action>("count")();
            expectEqual(0, g.Get<int>("seen"), "Action");
            raises("a scalar delegate", "no luck", () => delegates.Get<ScalarMix>("fail")(1, true, 1));
            raises("a delegate with a string", "no luck", () => delegates.Get<ScalarText>("fail")("a", 1));
            raises("a delegate without a result", "no luck", () => delegates.Get<ScalarNothing>("fail")());
            raises("Action", "no luck", () => delegates.Get<Action>("fail")());

            using (var f = g.Get<LuaFunction>("text"))
            using (var fail = g.Get<LuaFunction>("fail"))
            {
                before = top(env);
                expectEqual(7.5f, f.Func<string, double, float>("abc", 4.5), "LuaFunction.Func, a number");
                expectEqual("7", f.Func<string, int, string>("abc", 4), "LuaFunction.Func, another type");
                f.Action("abc", 4);
                raises("LuaFunction.Func, a number", "no luck", () => fail.Func<int, int>(1));
                raises("LuaFunction.Func, another type", "no luck", () => fail.Func<int, string>(1));
                raises("LuaFunction.Action", "no luck", () => fail.Action(1));
            }

            foreach (string name in new[] { "t", "inherited" })
            {
                var o = g.Get<IScalars>(name);
                before = top(env);
                o.Rate = 1.5f;
                o.On = name == "inherited";
                o.Label = name;
                expectEqual(1.5f, o.Rate, name + ".Rate");
                expectEqual(name == "inherited", o.On, name + ".On");
                expectEqual(name, o.Label, name + ".Label");
                expectEqual(name == "t" ? 2 : 3, o.List.Length, name + ".List"); // inherited gets what t was set to
                o.List = new int[3];
                expectEqual(3, o.List.Length, name + ".List, set");
                o.Act(4);
                expectEqual(4f, o.Rate, name + ".Act");
                expectEqual(name == "t" ? 1 : 0, o.Plain(), name + ".Plain, the table is self");
                expectEqual(3f, o.Mul(1.5f, true), name + ".Mul");
                expectEqual("a1", o.Join("a", 1), name + ".Join");
                expectEqual(before, top(env), name + ": the stack");
            }
            var bad = g.Get<IScalars>("bad");
            before = top(env);
            raises("a failing number property", "no Rate", () => bad.Rate.ToString());
            raises("a failing string property", "no Label", () => bad.Label.ToString());
            raises("a failing setter", "fixed Rate", () => bad.Rate = 1);
            raises("a failing string setter", "fixed Label", () => bad.Label = "a");
            raises("a method that is a number", "no such function Plain", () => bad.Plain());
            raises("a method that is missing", "no such function Act", () => bad.Act(1));
            raises("a failing method with a number", "no luck", () => bad.Mul(1, true));
            raises("a failing method with a string", "no luck", () => bad.Join("a", 1));
            env.DoString("getmetatable(bad).__index = function(_, k) error('no ' .. k) end");
            raises("a method whose lookup fails", "no Act", () => bad.Act(1));
        }

        // Get<T>, PushByType<T> and Assignable<T> keep what they found for a
        // type per translator (ObjectTranslator.TypeOps); a caster, checker
        // or get and push function registered later replaces it.
        public static void TypeOpsFollowRegistrations()
        {
            fresh(env =>
            {
                var translator = (ObjectTranslator)typeof(LuaEnv).GetField("translator", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(env);
                env.DoString("t = { n = 42, k = 1 }");
                LuaTable t = env.Global.Get<LuaTable>("t");

                CacheProbe probe = t.Get<string, CacheProbe>("n");
                expect(probe == null, "no caster for a number yet");
                int keys = 0;
                t.ForEach<CacheProbe, int>((k, v) => keys++);
                expectEqual(0, keys, "no checker takes the keys yet");
                translator.RegisterCaster<CacheProbe>((IntPtr L, int idx, out CacheProbe v) => v = new CacheProbe { Value = XLua.LuaDLL.Bridge.xlua_tointeger(L, idx) });
                expectEqual(42, t.Get<string, CacheProbe>("n").Value, "the caster registered after a read");
                translator.RegisterChecker<CacheProbe>((L, idx) => true);
                t.ForEach<CacheProbe, int>((k, v) => keys++);
                expectEqual(2, keys, "the checker registered after a walk");

                t.Set("p", new CacheProbePushed { Value = 7 });
                expect(t.Get<string, CacheProbePushed>("p").Value == 7, "a C# object");
                translator.RegisterPushAndGetAndUpdate<CacheProbePushed>(
                    (L, v) => XLua.LuaDLL.Bridge.xlua_pushinteger(L, v.Value * 2),
                    (IntPtr L, int idx, out CacheProbePushed v) => v = new CacheProbePushed { Value = XLua.LuaDLL.Bridge.xlua_tointeger(L, idx) + 1 },
                    (L, idx, v) => { });
                t.Set("p", new CacheProbePushed { Value = 7 });
                expectEqual(14, t.Get<string, int>("p"), "the push function registered after a write");
                expectEqual(15, t.Get<string, CacheProbePushed>("p").Value, "the get function registered after a read");

                expectEqual(42, Convert.ToInt32(env.DoString("return t.n")[0]), "a result of DoString"); // LuaJIT gives a double
                translator.RegisterCaster<object>((IntPtr L, int idx, out object v) => v = "any");
                expectEqual("any", env.DoString("return t.n")[0], "the caster of object registered after a call");
            });
        }

        // The lenient casters and the checkers of the less common types,
        // through LuaTable reads (ObjectCasters, ObjectCheckers).
        public static void NarrowValues()
        {
            fresh(env =>
            {
                env.DoString("t = { c = 65, sb = -5, s = -300, us = 65000, ui = 4000000000, ul = 7, d = 1.5, big = 2^53, f = function() end }");
                LuaTable t = env.Global.Get<LuaTable>("t");
                expectEqual('A', t.Get<string, char>("c"), "char");
                expectEqual((sbyte)-5, t.Get<string, sbyte>("sb"), "sbyte");
                expectEqual((short)-300, t.Get<string, short>("s"), "short");
                expectEqual((ushort)65000, t.Get<string, ushort>("us"), "ushort");
                expectEqual(4000000000u, t.Get<string, uint>("ui"), "uint");
                expectEqual(7ul, t.Get<string, ulong>("ul"), "ulong");
                expectEqual(1.5m, t.Get<string, decimal>("d"), "decimal");
                t.Set("p", new IntPtr(1234));
                expectEqual(new IntPtr(1234), t.Get<string, IntPtr>("p"), "IntPtr");
                expect(t.Get<string, LuaFunction>("f") != null, "LuaFunction");
                expect(t.Get<string, LuaFunction>("c") == null, "LuaFunction of a number");

                env.DoString("keys = { [1] = 'a', [2] = 'b', x = 'c' }");
                LuaTable keys = env.Global.Get<LuaTable>("keys");
                int n = 0;
                keys.ForEach<ulong, string>((k, v) => n++);
                expectEqual(2, n, "ForEach<ulong, string>");
                n = 0;
                keys.ForEach<decimal, string>((k, v) => n++);
                expectEqual(2, n, "ForEach<decimal, string>");
                n = 0;
                keys.ForEach<IntPtr, string>((k, v) => n++);
                expectEqual(0, n, "ForEach<IntPtr, string>");
                n = 0;
                keys.ForEach<LuaTable, string>((k, v) => n++);
                expectEqual(0, n, "ForEach<LuaTable, string>");
                n = 0;
                keys.ForEach<LuaFunction, string>((k, v) => n++);
                expectEqual(0, n, "ForEach<LuaFunction, string>");
            });
        }

        public static void LuaFunctionApi()
        {
            fresh(env =>
            {
                env.DoString(@"
                    last = nil
                    function one(a) last = a end
                    function two(a, b) last = a .. b end
                    function inc(a) return a + 1 end
                    function add(a, b) return a + b end
                    function fail() error('boom') end");
                LuaTable g = env.Global;
                g.Get<LuaFunction>("one").Action("x");
                expectEqual("x", g.Get<string>("last"), "Action<T>");
                g.Get<LuaFunction>("two").Action("x", "y");
                expectEqual("xy", g.Get<string>("last"), "Action<T1, T2>");
                expectEqual(2, g.Get<LuaFunction>("inc").Func<int, int>(1), "Func<T, TResult>");
                expectEqual(5L, g.Get<LuaFunction>("add").Func<long, long, long>(2, 3), "Func<T1, T2, TResult>");
                LuaFunction fail = g.Get<LuaFunction>("fail");
                expect(throws(() => fail.Action(1)).Contains("boom"), "Action<T> error");
                expect(throws(() => fail.Action(1, 2)).Contains("boom"), "Action<T1, T2> error");
                expect(throws(() => fail.Func<int, int>(1)).Contains("boom"), "Func<T, TResult> error");
                expect(throws(() => fail.Func<int, int, int>(1, 2)).Contains("boom"), "Func<T1, T2, TResult> error");
                IntFunc cast = g.Get<LuaFunction>("inc").Cast<IntFunc>();
                expectEqual(8, cast(7), "Cast<IntFunc>");
                expect(throws(() => g.Get<LuaFunction>("inc").Cast<string>()).StartsWith("InvalidOperationException"), "Cast<not a delegate>");
                expect(fail.ToString().StartsWith("function :"), "ToString");
                cast = null;
                expectEqual(0, top(env), "stack after LuaFunction calls");
            });
        }

        public static void LuaBaseEquality()
        {
            fresh(env =>
            {
                env.DoString("t = {} u = {} function f() end");
                LuaTable t1 = env.Global.Get<LuaTable>("t");
                LuaTable t2 = env.Global.Get<LuaTable>("t");
                LuaTable u = env.Global.Get<LuaTable>("u");
                LuaFunction f = env.Global.Get<LuaFunction>("f");
                expect(t1.Equals(t2), "same table");
                expect(!t1.Equals(u), "other table");
                expect(!t1.Equals(f), "table and function");
                expect(!t1.Equals(null), "null");
                expect(t1.Equals(t1), "itself");
                expectEqual(t1.GetHashCode(), t2.GetHashCode(), "GetHashCode");
                expect(f.Equals(env.Global.Get<LuaFunction>("f")), "same function");
                var other = new LuaEnv();
                try
                {
                    other.DoString("t = {}");
                    expect(!t1.Equals(other.Global.Get<LuaTable>("t")), "table of another env");
                }
                finally
                {
                    other.Dispose();
                }
            });
        }

        public static void LuaEnvGcApi()
        {
            fresh(env =>
            {
                env.StopGc();
                object running = env.DoString("local ok, r = pcall(collectgarbage, 'isrunning') return ok and r")[0];
                expect(running == null || running.Equals(false), "StopGc stops the collector");
                int before = env.Memroy;
                env.DoString("garbage = {} for i = 1, 2000 do garbage[i] = { i } end garbage = nil");
                expect(env.Memroy > before, "Memroy grows with the collector stopped");
                env.RestartGc();
                running = env.DoString("local ok, r = pcall(collectgarbage, 'isrunning') return ok and r")[0];
                expect(running == null || running.Equals(true), "RestartGc restarts it");
                bool finished = false;
                for (int i = 0; i < 10000 && !finished; i++)
                {
                    finished = env.GcStep(100);
                }
                expect(finished, "GcStep finishes a cycle");
                env.DoString("function f() end");
                LuaFunction f = env.Global.Get<LuaFunction>("f");
                f.Dispose();
                // GC releases what Dispose queued; the env stays usable.
                env.GC();
                expectEqual(3L, Convert.ToInt64(env.DoString("return 1 + 2")[0]), "after GC");
            });
        }

        // LuaEnv.Alias: objects of AliasDerived use the metatable of AliasBase.
        public static void Alias()
        {
            fresh(env =>
            {
                env.Alias(typeof(AliasBase), "Coverage.AliasDerived");
                object[] r = env.DoString("local d = CS.Coverage.AliasBase.MakeDerived() return d.Base, d.Extra");
                expectEqual(1L, Convert.ToInt64(r[0]), "base member");
                expectEqual(null, r[1], "derived member hidden");
                expect(throws(() => env.Alias(typeof(AliasBase), "Coverage.NoSuchType")).StartsWith("ArgumentException"), "unknown alias");
            });
            fresh(env =>
            {
                object[] r = env.DoString("local d = CS.Coverage.AliasBase.MakeDerived() return d.Base, d.Extra");
                expectEqual(2L, Convert.ToInt64(r[1]), "without an alias");
            });
        }

        // LuaFunction.Call with result types, and Lua tables read as
        // collections of the narrow types (the lenient casters).
        public static void NarrowConversions()
        {
            fresh(env =>
            {
                env.DoString("function many() return 65, -5, -300, 65000, 4000000000, 7 end function none() end");
                LuaFunction many = env.Global.Get<LuaFunction>("many");
                object[] r = many.Call(null, new Type[] { typeof(char), typeof(sbyte), typeof(short), typeof(ushort), typeof(uint), typeof(ulong) });
                expectEqual('A', r[0], "char result");
                expectEqual((sbyte)-5, r[1], "sbyte result");
                expectEqual((short)-300, r[2], "short result");
                expectEqual((ushort)65000, r[3], "ushort result");
                expectEqual(4000000000u, r[4], "uint result");
                expectEqual(7ul, r[5], "ulong result");
                // typeof(void) first: the types of the results start at the second entry.
                r = many.Call(new object[0], new Type[] { typeof(void), typeof(char), typeof(sbyte), typeof(short), typeof(ushort), typeof(uint), typeof(ulong) });
                expectEqual('A', r[0], "char result after void");
                expectEqual(null, env.Global.Get<LuaFunction>("none").Call(null, new Type[] { typeof(int) }), "no results");

                env.DoString("list = { 65, 66 } dict = { a = -5, b = 7 }");
                LuaTable list = env.Global.Get<LuaTable>("list");
                LuaTable dict = env.Global.Get<LuaTable>("dict");
                expectEqual("AB", new string(list.Cast<List<char>>().ToArray()), "List<char>");
                expectEqual((ushort)66, list.Cast<List<ushort>>()[1], "List<ushort>");
                expectEqual(65u, list.Cast<List<uint>>()[0], "List<uint>");
                expectEqual(66ul, list.Cast<List<ulong>>()[1], "List<ulong>");
                expectEqual((sbyte)-5, dict.Cast<Dictionary<string, sbyte>>()["a"], "Dictionary<string, sbyte>");
                expectEqual((short)7, dict.Cast<Dictionary<string, short>>()["b"], "Dictionary<string, short>");
                expectEqual(0, top(env), "stack after the conversions");
            });
        }

        public static void ObjectPoolApi()
        {
            var pool = new ObjectPool();
            expectEqual(0, pool.Check(0, 10, x => true, new Dictionary<object, int>()), "Check of an empty pool");
            var objects = new List<object>();
            for (int i = 0; i < 600; i++)
            {
                objects.Add(new object());
                expectEqual(i, pool.Add(objects[i]), "Add past the first 512 slots");
            }
            expect(ReferenceEquals(objects[599], pool[599]), "indexer");
            expectEqual(null, pool[600], "indexer past the end");
            expectEqual(null, pool[-1], "indexer below 0");
            expectEqual(null, pool.Get(1000), "Get past the end");
            object slot;
            expect(!pool.TryGetValue(-1, out slot), "TryGetValue below 0");
            expect(ReferenceEquals(objects[3], pool.Remove(3)), "Remove");
            expectEqual(null, pool.Remove(3), "Remove a free slot");
            expectEqual(null, pool.Remove(700), "Remove past the end");
            expect(!pool.TryGetValue(3, out slot), "TryGetValue of a free slot");
            expectEqual(3, pool.Add("reused"), "Add reuses a free slot");
            expectEqual(null, pool.Replace(-1, "x"), "Replace below 0");
            expect(ReferenceEquals(objects[4], pool.Replace(4, "four")), "Replace");

            // Check drops the objects the checker rejects, and their reverse map entries.
            var reverse = new Dictionary<object, int>();
            reverse[objects[5]] = 5;
            reverse[objects[6]] = 99;
            int next = pool.Check(5, 3, x => x != objects[5] && x != objects[6], reverse);
            expectEqual(8, next, "Check returns the next position");
            expectEqual(null, pool[5], "Check cleared a rejected object");
            expect(!reverse.ContainsKey(objects[5]), "Check removed its reverse entry");
            expect(reverse.ContainsKey(objects[6]), "Check keeps an entry for another index");
            expectEqual(null, pool[6], "Check cleared the second rejected object");
            expectEqual(2, pool.Check(599, 3, x => true, reverse), "Check wraps around");

            pool.Clear();
            expectEqual(null, pool[0], "Clear");
            expectEqual(0, pool.Add("first"), "Add after Clear");
        }
    }

    public enum Allocation
    {
        None = 0,
        Temp = 2,
        Persistent = 4,
    }

    // Unity 6000.6 added PhysicsScene2D.GetRayIntersection(Ray, float,
    // int = -5, Allocator = ...) next to (Ray, float, int = -5). A wrapper
    // call that leaves the optional parameter out was ambiguous (CS0121) and
    // the generated code did not compile; the generators now write the
    // defaults out for such calls. Which of two such overloads a Lua call
    // with fewer arguments reaches depends on the overload order, so the
    // results show the defaults each overload received.
    [LuaCallCSharp]
    public class AmbiguousDefaults
    {
        public string Kind;

        public AmbiguousDefaults(string name, int size = 1)
        {
            Kind = "ctor:" + name + ":" + size;
        }

        public AmbiguousDefaults(string name, int size = 1, Allocation allocator = Allocation.Temp)
        {
            Kind = "ctor:" + name + ":" + size + ":" + allocator;
        }

        public string Ray(Point origin, float distance, int layerMask = -5)
        {
            return "hit:" + layerMask;
        }

        public string Ray(Point origin, float distance, int layerMask = -5, Allocation allocator = Allocation.Temp)
        {
            return "hit:" + layerMask + ":" + allocator;
        }

        // Every kind of constant the generators write out.
        public static string Mixed(int a, byte b = 3, sbyte sb = -2, short s = -300, ushort us = 65000, uint u = 4000000000,
            long l = long.MinValue, ulong ul = ulong.MaxValue, float f = 1.5f, double d = double.PositiveInfinity,
            decimal m = 2.5m, char c = 'x', bool flag = true, string text = "q\"\\\né", string none = null,
            Ref r = null, Point pt = default(Point), int? n = 7, Allocation e = Allocation.Persistent,
            Signed sg = Signed.Minus)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return string.Join("|", new string[] {
                a.ToString(inv), b.ToString(inv), sb.ToString(inv), s.ToString(inv), us.ToString(inv), u.ToString(inv),
                l.ToString(inv), ul.ToString(inv), f.ToString("R", inv), double.IsPositiveInfinity(d) ? "inf" : d.ToString("R", inv), m.ToString(inv),
                ((int)c).ToString(inv), flag ? "true" : "false", text, none ?? "null", r == null ? "null" : r.Name,
                pt.X + "," + pt.Y, n.HasValue ? n.Value.ToString(inv) : "null", e.ToString(), sg.ToString() });
        }

        public static string Mixed(int a, byte b = 3, sbyte sb = -2, short s = -300, ushort us = 65000, uint u = 4000000000,
            long l = long.MinValue, ulong ul = ulong.MaxValue, float f = 1.5f, double d = double.PositiveInfinity,
            decimal m = 2.5m, char c = 'x', bool flag = true, string text = "q\"\\\né", string none = null,
            Ref r = null, Point pt = default(Point), int? n = 7, Allocation e = Allocation.Persistent,
            Signed sg = Signed.Minus, bool extra = false)
        {
            return Mixed(a, b, sb, s, us, u, l, ul, f, d, m, c, flag, text, none, r, pt, n, e, sg) + "|extra=" + (extra ? "true" : "false");
        }
    }

    // Interface bridges: a Lua table used as a C# interface. The reflection
    // suite emits the bridge (CodeEmit.EmitInterfaceImpl), the generated-code
    // suites generate it (LuaInterfaceBridge.tpl.txt), the source generator
    // suite has its own. Only IBridgeShape is in CSharpCallLua; the members
    // of the interfaces it inherits are part of its bridge.
    public delegate void BridgeNotify(string what, int value);

    public interface IBridgeBase
    {
        int Id { get; }
        string Describe(string prefix);
    }

    public interface IBridgeMiddle : IBridgeBase
    {
        long Scale(long x);
    }

    [CSharpCallLua]
    public interface IBridgeShape : IBridgeMiddle
    {
        int Area();
        void Reset();
        string Join(string separator, params string[] parts);
        Ref Wrap(Ref r);
        Point Move(Point p, int dx);
        void Fail();

        string Name { get; set; }
        int ReadOnly { get; }
        int WriteOnly { set; }
        IBridgeShape Next { get; }

        int this[int i] { get; set; }
        string this[string key] { get; }

        event BridgeNotify Changed;
        event Action Ticked;

        void Split(int v, out int half, ref int acc);
        bool TryGet(string key, out string value);
        int Swap(ref string a, ref string b);
        void Fill(out Point p);
    }

    // Member names the emitted bridge got wrong before 2026-10-18: ordinary
    // methods named like accessors were left unimplemented and an indexer
    // renamed with [IndexerName] was taken for a property (the type failed
    // to load), and a property called Item was taken for an indexer. The
    // legacy generator left out methods called add_X or remove_X and failed
    // on both properties.
    [CSharpCallLua]
    public interface IBridgeNames
    {
        int get_Raw();
        void set_Raw(int v);
        int add_One(int v);
        int remove_One(int v);
        [System.Runtime.CompilerServices.IndexerName("At")]
        string this[int i] { get; }
        int Item { get; set; }
    }

    // An interface with a generic method has no bridge in any mode: Lua has
    // no type arguments to call it with. The source generator refuses it
    // ("'Echo' is a generic method"); the emitted bridge failed to load with a
    // TypeLoadException before 2026-10-19 and now names the method.
    [CSharpCallLua]
    public interface IBridgeGeneric
    {
        int Plain();
        T Echo<T>(T value);
    }

    // Bound, so that the cases run without reflection too (XLUA_NO_REFLECTION, the minimal preset).
    [LuaCallCSharp]
    public static class Bridges
    {
        public static string Names(IBridgeNames s)
        {
            s.set_Raw(4);
            s.Item = 6;
            return s.get_Raw() + "," + s.add_One(1) + "," + s.remove_One(1) + "," + s[3] + "," + s.Item;
        }

        static int top(IBridgeShape s)
        {
            var env = (LuaEnv)typeof(LuaBase).GetField("luaEnv", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(s);
            var property = typeof(LuaEnv).GetProperty("L", BindingFlags.Instance | BindingFlags.NonPublic);
            return XLua.LuaDLL.Lua.lua_gettop((IntPtr)property.GetValue(env, null));
        }

        // Methods, properties and indexers, from this interface and the ones
        // it inherits; also through a base interface reference.
        public static string Members(IBridgeShape s)
        {
            int before = top(s);
            IBridgeBase b = s;
            IBridgeMiddle m = s;
            var parts = new List<string>();
            parts.Add(s.Area().ToString());
            parts.Add(b.Describe("d:"));
            parts.Add(s.Describe("s:"));
            parts.Add(b.Id.ToString());
            parts.Add(m.Scale(1L << 40 | 3).ToString());
            parts.Add(s.Join("-", "a", "b", "c"));
            parts.Add(s.Join("-"));
            parts.Add(s.Wrap(new Ref("r")).Name);
            Point p = s.Move(new Point { X = 1, Y = 2 }, 3);
            parts.Add(p.X + ":" + p.Y);
            s.Name = "renamed";
            parts.Add(s.Name);
            parts.Add(s.ReadOnly.ToString());
            s.WriteOnly = 7;
            parts.Add(s.Next.Name + ":" + s.Next.Area());
            s[1] = 10;
            s[2] = 20;
            parts.Add((s[1] + s[2] + s[3]).ToString());
            parts.Add(s["k"]);
            try
            {
                s.Fail();
                parts.Add("no error");
            }
            catch (LuaException e)
            {
                parts.Add(e.Message.Contains("shape failed") ? "error" : "wrong error: " + e.Message);
            }
            if (top(s) != before) parts.Add("stack " + before + " -> " + top(s));
            return string.Join(",", parts.ToArray());
        }

        // out and ref parameters: Lua returns the result first, then each
        // out and ref value in order.
        public static string OutRef(IBridgeShape s)
        {
            int before = top(s);
            var parts = new List<string>();
            int half;
            int acc = 5;
            s.Split(9, out half, ref acc);
            parts.Add(half + ":" + acc);
            string value;
            parts.Add(s.TryGet("a", out value) + ":" + value);
            parts.Add(s.TryGet("zz", out value) + ":" + (value ?? "null"));
            string x = "x", y = "y";
            int n = s.Swap(ref x, ref y);
            parts.Add(n + ":" + x + y);
            Point p;
            s.Fill(out p);
            parts.Add(p.X + ":" + p.Y);
            if (top(s) != before) parts.Add("stack " + before + " -> " + top(s));
            return string.Join(",", parts.ToArray());
        }

        // Events: add_<name> and remove_<name> in Lua get the C# handler;
        // Reset in Lua raises them.
        public static string Events(IBridgeShape s)
        {
            var log = new List<string>();
            BridgeNotify changed = (what, value) => log.Add(what + "=" + value);
            Action ticked = () => log.Add("tick");
            s.Changed += changed;
            s.Ticked += ticked;
            s.Reset();
            s.Changed -= changed;
            s.Reset();
            s.Ticked -= ticked;
            s.Reset();
            return string.Join(",", log.ToArray());
        }

        // A Lua table without the function an interface member calls: every
        // bridge raises "no such function <name>" (the emitted ones raised
        // "attempt to call a nil value" before 2026-10-19) and leaves the Lua
        // stack as it was.
        public static string Missing(IBridgeShape s)
        {
            int before = top(s);
            var parts = new List<string>();
            Func<Action, string> error = call =>
            {
                try
                {
                    call();
                    return "no error";
                }
                catch (LuaException e)
                {
                    return e.Message;
                }
            };
            parts.Add(error(() => s.Area()));
            parts.Add(error(() => s.Reset()));
            parts.Add(error(() => { int v = s[1]; }));
            parts.Add(error(() => s.Ticked += () => { }));
            if (top(s) != before) parts.Add("stack " + before + " -> " + top(s));
            return string.Join(",", parts.ToArray());
        }

        // Converting a Lua table to IBridgeGeneric: the exception, or "" when
        // this build has no emitted bridges (no CodeEmit compiled in).
        public static string Generic(LuaTable t)
        {
            if (typeof(ObjectTranslator).GetField("ce", BindingFlags.Instance | BindingFlags.NonPublic) == null) return "";
            try
            {
                t.Cast<IBridgeGeneric>();
                return "no error";
            }
            catch (Exception e)
            {
                return e.GetType().Name + ": " + e.Message;
            }
        }

        // Several threads call Lua through one env's delegate bridge (IntFunc)
        // and interface bridge (IBridgeShape: a method, property and indexer
        // accessors, event add and remove) at the same time. The bridges lock
        // the env under THREAD_SAFE or HOTFIX_ENABLE; the emitted ones
        // (CodeEmit, the reflection suite) took no lock before 2026-10-19, and
        // the threads then shared one Lua stack: wrong results, Lua errors or
        // a crash. Without the defines the threads run one after another. The
        // env is a new one: the suite's env is locked by the Lua call that
        // runs this. Returns "<delegate kind>,<interface kind>;" (emitted or
        // generated) and the errors.
        const string ThreadsChunk = @"
            function bridge_threads_twice(x) return x * 2 end
            bridge_threads_shape = { Id = 0, Name = 'n', ReadOnly = 7, total = 0, store = {}, handlers = 0 }
            local shape = bridge_threads_shape
            function shape:Scale(x)
                local t = self.total
                self.total = t + x
                return x + 1
            end
            function shape:get_Item(k) return self.store[k] or 0 end
            function shape:set_Item(k, v) self.store[k] = v end
            function shape:add_Ticked(d) self.handlers = self.handlers + 1 end
            function shape:remove_Ticked(d) self.handlers = self.handlers - 1 end
        ";

        public static string Threads(int threads, int calls)
        {
            var env = new LuaEnv();
            try
            {
                env.DoString(ThreadsChunk);
                string r = threadsUse(env, threads, calls);
                if (r.Contains("did not finish"))
                {
                    // A thread still holds the env (a deadlock): Dispose would wait too.
                    env = null;
                    return r;
                }
                long want = 0;
                for (long v = 0; v < (long)threads * calls; v++) want += v;
                object[] after = env.DoString("return bridge_threads_shape.total, bridge_threads_shape.handlers");
                r += EnvCheck("Scale total", Convert.ToInt64(after[0]), want)
                    + EnvCheck("event handlers left", Convert.ToInt64(after[1]), 0);
                var property = typeof(LuaEnv).GetProperty("L", BindingFlags.Instance | BindingFlags.NonPublic);
                r += EnvCheck("stack after the threads", XLua.LuaDLL.Lua.lua_gettop((IntPtr)property.GetValue(env, null)), 0);
                return r;
            }
            finally
            {
                if (env != null) env.Dispose();
            }
        }

        static string EnvCheck(string what, long got, long want)
        {
            return got == want ? "" : what + ": " + got + " != " + want + "; ";
        }

        static string kind(object bridge)
        {
            return bridge.GetType().Assembly.IsDynamic ? "emitted" : "generated";
        }

        // The bridges live only in this frame and in shared, which is cleared
        // before it returns, so that LuaEnv.Dispose finds no C# callback left.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static string threadsUse(LuaEnv env, int threads, int calls)
        {
            var shared = new object[] { env.Global.Get<IntFunc>("bridge_threads_twice"), env.Global.Get<IBridgeShape>("bridge_threads_shape") };
            string head = kind(((Delegate)shared[0]).Target) + "," + kind(shared[1]) + ";";
            var results = new string[threads];
            var workers = new System.Threading.Thread[threads];
            var go = new System.Threading.ManualResetEvent(false);
            for (int i = 0; i < threads; i++)
            {
                int k = i;
                workers[i] = new System.Threading.Thread(() =>
                {
                    var errors = new System.Text.StringBuilder();
                    try
                    {
                        // Without THREAD_SAFE the threads take turns, and each takes the
                        // env over first (the owner-thread check of the bridge checks).
                        env.SetOwnerThread();
                        var f = (IntFunc)shared[0];
                        var s = (IBridgeShape)shared[1];
                        Action handler = () => { };
                        go.WaitOne();
                        for (int j = 0; j < calls && errors.Length < 400; j++)
                        {
                            int v = k * calls + j;
                            int twice = f(v);
                            if (twice != 2 * v) errors.Append("f(" + v + ") = " + twice + "; ");
                            long scaled = s.Scale(v);
                            if (scaled != v + 1) errors.Append("Scale(" + v + ") = " + scaled + "; ");
                            s[k] = j;
                            int back = s[k];
                            if (back != j) errors.Append("s[" + k + "] = " + back + " != " + j + "; ");
                            int ro = s.ReadOnly;
                            if (ro != 7) errors.Append("ReadOnly = " + ro + "; ");
                            s.WriteOnly = v;
                            s.Ticked += handler;
                            s.Ticked -= handler;
                        }
                    }
                    catch (Exception e)
                    {
                        errors.Append(e.GetType().Name + ": " + e.Message + "; ");
                    }
                    results[k] = errors.Length == 0 ? "" : "thread " + k + ": " + errors;
                });
                workers[i].IsBackground = true;
            }
            string hung = "";
#if THREAD_SAFE || HOTFIX_ENABLE
            for (int i = 0; i < threads; i++) workers[i].Start();
            go.Set();
            for (int i = 0; i < threads; i++)
            {
                if (!workers[i].Join(60000)) hung += "thread " + i + " did not finish in 60 s; ";
            }
#else
            go.Set();
            for (int i = 0; i < threads; i++)
            {
                workers[i].Start();
                if (!workers[i].Join(60000)) hung += "thread " + i + " did not finish in 60 s; ";
            }
#endif
            env.SetOwnerThread();
            if (hung == "") ((IDisposable)shared[1]).Dispose();
            shared[0] = shared[1] = null;
            return head + string.Join("", results) + hung;
        }

        // Lua -> C# calls in several envs at once, an env per thread, while
        // another thread creates and disposes envs. A call with an object
        // argument looks up its env's translator (ObjectTranslatorPool.Find),
        // which reads without a lock since 2026-10-28: env creation and
        // Dispose publish new tables instead of changing them. Each call must
        // get its own env's object back. Under THREAD_SAFE or HOTFIX_ENABLE the
        // threads run at the same time, otherwise one after another (as
        // Upstream.EmitCache.Threads). Returns the errors.
        static Ref[] poolTokens;

        public static bool PoolEcho(Ref token, int k)
        {
            return ReferenceEquals(token, poolTokens[k]);
        }

        public static string PoolThreads(int threads, int calls)
        {
            poolTokens = new Ref[threads];
            for (int i = 0; i < threads; i++) poolTokens[i] = new Ref("token " + i);
            var results = new string[threads];
            var workers = new System.Threading.Thread[threads];
            int running = threads;
            for (int i = 0; i < threads; i++)
            {
                int k = i;
                workers[i] = new System.Threading.Thread(() =>
                {
                    try
                    {
                        var env = new LuaEnv();
                        try
                        {
                            env.Global.Set("pool_token", poolTokens[k]);
                            object bad = env.DoString(@"
                                local echo, token, k = CS.Coverage.Bridges.PoolEcho, pool_token, " + k + @"
                                local bad = 0
                                for i = 1, " + calls + @" do
                                    if not echo(token, k) then bad = bad + 1 end
                                end
                                return bad")[0];
                            results[k] = Convert.ToInt32(bad) == 0 ? "" : "thread " + k + ": " + bad + " calls got another env's object; ";
                            env.Global.Set("pool_token", (object)null);
                        }
                        finally
                        {
                            env.Dispose();
                        }
                    }
                    catch (Exception e)
                    {
                        results[k] = "thread " + k + ": " + e.GetType().Name + ": " + e.Message + "; ";
                    }
                    finally
                    {
                        System.Threading.Interlocked.Decrement(ref running);
                    }
                });
                workers[i].IsBackground = true;
            }
            string churn = "";
            var churner = new System.Threading.Thread(() =>
            {
                try
                {
                    while (System.Threading.Volatile.Read(ref running) > 0) new LuaEnv().Dispose();
                }
                catch (Exception e)
                {
                    churn = "churn: " + e.GetType().Name + ": " + e.Message + "; ";
                }
            });
            churner.IsBackground = true;
            string hung = "";
#if THREAD_SAFE || HOTFIX_ENABLE
            churner.Start();
            for (int i = 0; i < threads; i++) workers[i].Start();
            for (int i = 0; i < threads; i++)
            {
                if (!workers[i].Join(60000)) hung += "thread " + i + " did not finish in 60 s; ";
            }
#else
            for (int i = 0; i < threads; i++)
            {
                workers[i].Start();
                if (!workers[i].Join(60000)) hung += "thread " + i + " did not finish in 60 s; ";
            }
            churner.Start();
#endif
            if (!churner.Join(60000)) hung += "the churn thread did not finish in 60 s; ";
            poolTokens = null;
            return string.Join("", results) + churn + hung;
        }
    }

    // Types configured only by lists of several types. run_managed.py
    // --source-gen converts the lists with XLuaGenerate --migrate --group, so
    // the source generator build reads them as [assembly: X(typeof(A),
    // typeof(B))] (Test/Native/XLuaUnitTest.XLuaConfig.cs), and the binding
    // surfaces must still equal Generate Code's (CaseMultiTypeLists).
    public static class MultiTypeConfig
    {
        [LuaCallCSharp]
        public static List<Type> LuaCallCSharp = new List<Type>() { typeof(MultiListedA), typeof(MultiListedB) };

        [CSharpCallLua]
        public static List<Type> CSharpCallLua = new List<Type>() { typeof(MultiListedCallback), typeof(IMultiListed) };

        [GCOptimize]
        public static List<Type> GCOptimize = new List<Type>() { typeof(MultiListedVec), typeof(MultiListedPair) };

        [ReflectionUse]
        public static List<Type> ReflectionUse = new List<Type>() { typeof(MultiReflected), typeof(MultiReflectedToo) };
    }

    public class MultiListedA
    {
        public int Value;

        public MultiListedA(int value)
        {
            Value = value;
        }

        public int Twice()
        {
            return Value * 2;
        }
    }

    public delegate int MultiListedCallback(int n);

    public interface IMultiListed
    {
        int Answer(int n);
    }

    public struct MultiListedVec
    {
        public float x;
        public float y;
    }

    public struct MultiListedPair
    {
        public int a;
        public int b;
    }

    public static class MultiListedB
    {
        public static string Join(string s, int n)
        {
            return s + n;
        }

        public static int Call(MultiListedCallback f, int n)
        {
            return f(n);
        }

        public static int Ask(IMultiListed o, int n)
        {
            return o.Answer(n);
        }

        public static MultiListedVec MakeVec(float x, float y)
        {
            return new MultiListedVec { x = x, y = y };
        }

        public static float SumVec(MultiListedVec v)
        {
            return v.x + v.y;
        }

        public static MultiListedPair Swap(MultiListedPair p)
        {
            return new MultiListedPair { a = p.b, b = p.a };
        }

        // Nullable<S> parameters of GCOptimize structs (CaseParityNullableStructArgs).
        public static string NulVec(MultiListedVec? v)
        {
            return v.HasValue ? (v.Value.x + v.Value.y).ToString() : "null";
        }

        public static string NulPair(MultiListedPair? p)
        {
            return p.HasValue ? (p.Value.a * 10 + p.Value.b).ToString() : "null";
        }

        // params arrays of GCOptimize structs (CaseParityStructParams).
        public static float SumVecs(params MultiListedVec[] v)
        {
            float sum = 0;
            foreach (var e in v) sum += e.x + e.y;
            return sum;
        }

        public static int SumPairs(params MultiListedPair[] p)
        {
            int sum = 0;
            foreach (var e in p) sum += e.a * 10 + e.b;
            return sum;
        }

        // Arrays of GCOptimize structs (CaseParityStructArrays).
        public static MultiListedVec[] Vecs()
        {
            return new MultiListedVec[] { MakeVec(1, 2), MakeVec(3, 4) };
        }

        public static MultiListedPair[] Pairs()
        {
            return new MultiListedPair[] { new MultiListedPair { a = 1, b = 2 }, new MultiListedPair { a = 3, b = 4 } };
        }

        public static string VecsText(MultiListedVec[] v)
        {
            return string.Join(",", Array.ConvertAll(v, e => (e.x * 10 + e.y).ToString()));
        }

        public static string PairsText(MultiListedPair[] p)
        {
            return string.Join(",", Array.ConvertAll(p, e => (e.a * 10 + e.b).ToString()));
        }
    }

    public class MultiReflected
    {
        public static string Name()
        {
            return "reflected";
        }
    }

    public class MultiReflectedToo
    {
        public int Field = 3;
    }

    // Configured only by the [assembly: ...] attributes at the top of this file.
    public interface IAssemblyConfigured
    {
        int Answer(int n);
    }

    public class AssemblyConfiguredTarget
    {
        public int Value = 1;

        public string Hidden()
        {
            return "hidden";
        }
    }

    public static class AssemblyConfiguredExtensions
    {
        public static int Plus(this AssemblyConfiguredTarget target, int n)
        {
            return target.Value + n;
        }

        public static int Ask(IAssemblyConfigured answer, int n)
        {
            return answer.Answer(n);
        }
    }

    [LuaCallCSharp]
    public class Parity
    {
        public int Value;
        public Parity() { }
        public Parity(int v) { Value = v; }
        public readonly int ReadOnlyField = 7;
        public static readonly int StaticReadOnly = 8;
        public const int Const = 9;
        public static int StaticField = 10;
        int privateSet = 11;
        public int PrivateSetProp { get { return privateSet; } private set { privateSet = value; } }
        public int PrivateGetProp { private get { return 12; } set { Value = value; } }
        public int WriteOnlyProp { set { Value = value; } }
        public int ReadOnlyProp { get { return 13; } }
        public int Add(int a, int b) { return a + b; }
        public static int StaticAdd(int a, int b) { return a + b; }
        public string Name(string s) { return "name:" + s; }
        public static Parity operator +(Parity a, Parity b) { return new Parity(a.Value + b.Value); }
        // Left out by [BlackList] on the operator.
        [BlackList] public static Parity operator -(Parity a, Parity b) { return new Parity(a.Value - b.Value); }
        public static Parity operator -(Parity a) { return new Parity(-a.Value); }
        public static Parity operator *(Parity a, Parity b) { return new Parity(a.Value * b.Value); }
        // Left out by the [assembly: BlackList] entry with its parameter types.
        public static Parity operator *(Parity a, int b) { return new Parity(a.Value * b * 1000); }
        public static bool operator <(Parity a, Parity b) { return a.Value < b.Value; }
        public static bool operator >(Parity a, Parity b) { return a.Value > b.Value; }
        public int Sum(params int[] values) { int s = 0; foreach (var v in values) s += v; return s; }
        public int Def(int a, int b = 5) { return a * 10 + b; }
        public int OutRef(int a, out int b, ref int c) { b = a + 1; c = c * 2; return a; }
        public string Over(int x) { return "int"; }
        public string Over(string x) { return "string"; }
        public string Over(double x) { return "double"; }
        public string Over(object x) { return "object"; }
        public string Nul(int? x) { return x.HasValue ? "has " + x.Value : "null"; }
        public System.DayOfWeek Day(System.DayOfWeek d) { return d; }
        public int[] Arr() { return new int[] { 1, 2, 3 }; }
        public Parity Self() { return this; }
        public Parity Nothing() { return null; }
        public Action Callback;
        public Func<int, int> Transform { get; set; }
        public int RunTransform(int x) { return Transform(x); }
        public event Action Changed;
        public static event Action StaticChanged;
        public int Fire() { int n = 0; if (Changed != null) { Changed(); n++; } if (StaticChanged != null) { StaticChanged(); n++; } return n; }
        public int this[int a, int b] { get { return a * b; } }
        public int this[double k] { get { throw new InvalidOperationException("boom " + k); } }
        public static int StaticPrivateSet { get; private set; }
        public object Any;
        public string Describe(object o) { return o == null ? "null" : o.GetType().ToString(); }
        public static decimal Money = 1.5m;
        public const long BigConst = 9007199254740993;
        public int Overload2(int a) { return 1; }
        public int Overload2(int a, int b) { return 2; }
        public static int StaticOverload(int a) { return 1; }
        public static int StaticOverload(string a) { return 2; }
        public override string ToString() { return "Parity(" + Value + ")"; }
        // [Obsolete] members: left out in every mode (CaseParityObsolete).
        [Obsolete("use Add")] public int OldAdd(int a, int b) { return a + b; }
        [Obsolete("gone", true)] public static int OldStatic() { return 1; }
        [Obsolete] public string Over(bool x) { return "bool"; }
        [Obsolete] public int OldField = 1;
        [Obsolete] public static int OldStaticField = 2;
        [Obsolete] public const int OldConst = 3;
        [Obsolete] public int OldProp { get { return 4; } set { Value = value; } }
        [Obsolete] public event Action OldEvent { add { } remove { } }
        [Obsolete] public Parity(string s) { Value = -1; }
        [Obsolete] public static Parity operator /(Parity a, Parity b) { return new Parity(a.Value / b.Value); }
        // Struct parameters (CaseParityStructArgs).
        public string Pick(ParityStruct s) { return "struct"; }
        public string Pick(Parity p) { return "class"; }
        public string Opt(int a, ParityStruct s = default(ParityStruct)) { return a + ":" + s.X; }
        public string NulStruct(ParityStruct? s) { return s.HasValue ? "has " + s.Value.X : "null"; }
        // A Nullable<S> field (CaseParityNullableStructArgs, owner decision Q62).
        public ParityStruct? NulInner;
        public string NulInnerText() { return NulInner.HasValue ? "has " + NulInner.Value.X : "null"; }
        public ParityStruct Inner;
        // Enum parameters (CaseParityEnumArgs).
        public string Kind(ParityKind k) { return k.ToString(); }
        public string OptKind(int a, ParityKind k = ParityKind.B) { return a + ":" + k; }
        public string NulKind(ParityKind? k) { return k.HasValue ? "has " + k.Value : "null"; }
        public ParityKind KindField = ParityKind.A;
        // params arrays of structs and enums (CaseParityStructParams).
        public string ParamsStructs(params ParityStruct[] s) { return s.Length + ":" + string.Join(",", Array.ConvertAll(s, v => v.X.ToString())); }
        public string ParamsNulStructs(params ParityStruct?[] s) { return s.Length + ":" + string.Join(",", Array.ConvertAll(s, v => v.HasValue ? v.Value.X.ToString() : "null")); }
        public string ParamsKinds(params ParityKind[] k) { return k.Length + ":" + string.Join(",", Array.ConvertAll(k, v => v.ToString())); }
        // Arrays of structs (CaseParityStructArrays).
        public static ParityStruct[] Structs() { return new ParityStruct[] { new ParityStruct(1), new ParityStruct(2) }; }
        public static ParityStruct?[] NulStructs() { return new ParityStruct?[] { new ParityStruct(1), null }; }
        public static string StructsText(ParityStruct[] s) { return string.Join(",", Array.ConvertAll(s, v => v.X.ToString())); }
        public static string NulStructsText(ParityStruct?[] s) { return string.Join(",", Array.ConvertAll(s, v => v.HasValue ? v.Value.X.ToString() : "null")); }
    }

    // [BlackList] on an indexer: left out in every mode.
    [LuaCallCSharp]
    public class ParityListedIndexer
    {
        public int Last;
        [BlackList] public int this[int i] { get { return i * 2; } set { Last = value; } }
    }

    // [BlackList] on the get accessor of an indexer: only reading is left out.
    [LuaCallCSharp]
    public class ParityListedGetter
    {
        public int Last;
        public int this[int i] { [BlackList] get { return i * 2; } set { Last = value; } }
    }

    // An indexer whose setter is private: Lua can read it, not write it.
    [LuaCallCSharp]
    public class ParityPrivateSetIndexer
    {
        public int Last;
        public int this[int i] { get { return i * 2; } private set { Last = value; } }
    }

    // An indexer with a string key is reached as get_Item and set_Item; [BlackList] on it hides both.
    [LuaCallCSharp]
    public class ParityListedStringIndexer
    {
        public string Last;
        [BlackList] public string this[string k] { get { return "item:" + k; } set { Last = value; } }
        public int Other = 1;
    }

    public class ParityReflected
    {
        public int Value;
        public ParityReflected() { }
        public ParityReflected(int v) { Value = v; }
        public readonly int ReadOnlyField = 7;
        public static readonly int StaticReadOnly = 8;
        public const int Const = 9;
        public static int StaticField = 10;
        int privateSet = 11;
        public int PrivateSetProp { get { return privateSet; } private set { privateSet = value; } }
        public int PrivateGetProp { private get { return 12; } set { Value = value; } }
        public int WriteOnlyProp { set { Value = value; } }
        public int ReadOnlyProp { get { return 13; } }
        public int Add(int a, int b) { return a + b; }
        public static int StaticAdd(int a, int b) { return a + b; }
        public string Name(string s) { return "name:" + s; }
        public static ParityReflected operator +(ParityReflected a, ParityReflected b) { return new ParityReflected(a.Value + b.Value); }
        // Left out by [BlackList] on the operator.
        [BlackList] public static ParityReflected operator -(ParityReflected a, ParityReflected b) { return new ParityReflected(a.Value - b.Value); }
        public static ParityReflected operator -(ParityReflected a) { return new ParityReflected(-a.Value); }
        public static ParityReflected operator *(ParityReflected a, ParityReflected b) { return new ParityReflected(a.Value * b.Value); }
        // Left out by the [assembly: BlackList] entry with its parameter types.
        public static ParityReflected operator *(ParityReflected a, int b) { return new ParityReflected(a.Value * b * 1000); }
        public static bool operator <(ParityReflected a, ParityReflected b) { return a.Value < b.Value; }
        public static bool operator >(ParityReflected a, ParityReflected b) { return a.Value > b.Value; }
        public int Sum(params int[] values) { int s = 0; foreach (var v in values) s += v; return s; }
        public int Def(int a, int b = 5) { return a * 10 + b; }
        public int OutRef(int a, out int b, ref int c) { b = a + 1; c = c * 2; return a; }
        public string Over(int x) { return "int"; }
        public string Over(string x) { return "string"; }
        public string Over(double x) { return "double"; }
        public string Over(object x) { return "object"; }
        public string Nul(int? x) { return x.HasValue ? "has " + x.Value : "null"; }
        public System.DayOfWeek Day(System.DayOfWeek d) { return d; }
        public int[] Arr() { return new int[] { 1, 2, 3 }; }
        public ParityReflected Self() { return this; }
        public ParityReflected Nothing() { return null; }
        public Action Callback;
        public Func<int, int> Transform { get; set; }
        public int RunTransform(int x) { return Transform(x); }
        public event Action Changed;
        public static event Action StaticChanged;
        public int Fire() { int n = 0; if (Changed != null) { Changed(); n++; } if (StaticChanged != null) { StaticChanged(); n++; } return n; }
        public int this[int a, int b] { get { return a * b; } }
        public int this[double k] { get { throw new InvalidOperationException("boom " + k); } }
        public static int StaticPrivateSet { get; private set; }
        public object Any;
        public string Describe(object o) { return o == null ? "null" : o.GetType().ToString(); }
        public static decimal Money = 1.5m;
        public const long BigConst = 9007199254740993;
        public int Overload2(int a) { return 1; }
        public int Overload2(int a, int b) { return 2; }
        public static int StaticOverload(int a) { return 1; }
        public static int StaticOverload(string a) { return 2; }
        public override string ToString() { return "ParityReflected(" + Value + ")"; }
        // [Obsolete] members: left out in every mode (CaseParityObsolete).
        [Obsolete("use Add")] public int OldAdd(int a, int b) { return a + b; }
        [Obsolete("gone", true)] public static int OldStatic() { return 1; }
        [Obsolete] public string Over(bool x) { return "bool"; }
        [Obsolete] public int OldField = 1;
        [Obsolete] public static int OldStaticField = 2;
        [Obsolete] public const int OldConst = 3;
        [Obsolete] public int OldProp { get { return 4; } set { Value = value; } }
        [Obsolete] public event Action OldEvent { add { } remove { } }
        [Obsolete] public ParityReflected(string s) { Value = -1; }
        [Obsolete] public static ParityReflected operator /(ParityReflected a, ParityReflected b) { return new ParityReflected(a.Value / b.Value); }
        // Struct parameters (CaseParityStructArgs).
        public string Pick(ParityReflectedStruct s) { return "struct"; }
        public string Pick(ParityReflected p) { return "class"; }
        public string Opt(int a, ParityReflectedStruct s = default(ParityReflectedStruct)) { return a + ":" + s.X; }
        public string NulStruct(ParityReflectedStruct? s) { return s.HasValue ? "has " + s.Value.X : "null"; }
        // A Nullable<S> field (CaseParityNullableStructArgs, owner decision Q62).
        public ParityReflectedStruct? NulInner;
        public string NulInnerText() { return NulInner.HasValue ? "has " + NulInner.Value.X : "null"; }
        public ParityReflectedStruct Inner;
        // Enum parameters (CaseParityEnumArgs).
        public string Kind(ParityReflectedKind k) { return k.ToString(); }
        public string OptKind(int a, ParityReflectedKind k = ParityReflectedKind.B) { return a + ":" + k; }
        public string NulKind(ParityReflectedKind? k) { return k.HasValue ? "has " + k.Value : "null"; }
        public ParityReflectedKind KindField = ParityReflectedKind.A;
        // params arrays of structs and enums (CaseParityStructParams).
        public string ParamsStructs(params ParityReflectedStruct[] s) { return s.Length + ":" + string.Join(",", Array.ConvertAll(s, v => v.X.ToString())); }
        public string ParamsNulStructs(params ParityReflectedStruct?[] s) { return s.Length + ":" + string.Join(",", Array.ConvertAll(s, v => v.HasValue ? v.Value.X.ToString() : "null")); }
        public string ParamsKinds(params ParityReflectedKind[] k) { return k.Length + ":" + string.Join(",", Array.ConvertAll(k, v => v.ToString())); }
        // Arrays of structs (CaseParityStructArrays).
        public static ParityReflectedStruct[] Structs() { return new ParityReflectedStruct[] { new ParityReflectedStruct(1), new ParityReflectedStruct(2) }; }
        public static ParityReflectedStruct?[] NulStructs() { return new ParityReflectedStruct?[] { new ParityReflectedStruct(1), null }; }
        public static string StructsText(ParityReflectedStruct[] s) { return string.Join(",", Array.ConvertAll(s, v => v.X.ToString())); }
        public static string NulStructsText(ParityReflectedStruct?[] s) { return string.Join(",", Array.ConvertAll(s, v => v.HasValue ? v.Value.X.ToString() : "null")); }
    }

    // ObsoleteOperator without configuration: reflection wrappers in the source
    // generator's passes.
    public class ObsoleteOperatorReflected
    {
        public int Value;
        public ObsoleteOperatorReflected(int v) { Value = v; }
        [Obsolete("use Divide")] public static ObsoleteOperatorReflected operator /(ObsoleteOperatorReflected a, ObsoleteOperatorReflected b) { return new ObsoleteOperatorReflected(a.Value / b.Value); }
        public static ObsoleteOperatorReflected operator +(ObsoleteOperatorReflected a, ObsoleteOperatorReflected b) { return new ObsoleteOperatorReflected(a.Value + b.Value); }
        [Obsolete("gone")] public int this[int i] { get { return i; } }
    }

    // [BlackList] on an indexer: left out in every mode.
    public class ParityReflectedListedIndexer
    {
        public int Last;
        [BlackList] public int this[int i] { get { return i * 2; } set { Last = value; } }
    }

    // [BlackList] on the get accessor of an indexer: only reading is left out.
    public class ParityReflectedListedGetter
    {
        public int Last;
        public int this[int i] { [BlackList] get { return i * 2; } set { Last = value; } }
    }

    // An indexer whose setter is private: Lua can read it, not write it.
    public class ParityReflectedPrivateSetIndexer
    {
        public int Last;
        public int this[int i] { get { return i * 2; } private set { Last = value; } }
    }

    // An indexer with a string key is reached as get_Item and set_Item; [BlackList] on it hides both.
    public class ParityReflectedListedStringIndexer
    {
        public string Last;
        [BlackList] public string this[string k] { get { return "item:" + k; } set { Last = value; } }
        public int Other = 1;
    }

    // Members that are both in [DoNotGen] and [BlackList] (the [assembly: DoNotGen]
    // at the top of this file): left out as in the emitted wrappers, not lazy.
    [LuaCallCSharp]
    public class LazyListed
    {
        [BlackList] public int Both() { return 1; }
        public string Mixed(int x) { return "int"; }
        [BlackList] public string Mixed(string s) { return "string"; }
        [BlackList] public int BothField = 2;
        [BlackList] public int BothProperty { get { return 3; } set { } }
        public int GetterListed { [BlackList] get { return 4; } set { last = value; } }
        int last;
        public int Last() { return last; }
        [BlackList] public event Action BothEvent { add { } remove { } }
        [BlackList] public static int BothStatic() { return 5; }
        public int Kept() { return 6; }
    }

    // An [Obsolete] operator of a configured type: the generator leaves it out,
    // as the emitted wrappers do (and as it does for other obsolete members).
    [LuaCallCSharp]
    public class ObsoleteOperator
    {
        public int Value;
        public ObsoleteOperator(int v) { Value = v; }
        [Obsolete("use Divide")] public static ObsoleteOperator operator /(ObsoleteOperator a, ObsoleteOperator b) { return new ObsoleteOperator(a.Value / b.Value); }
        public static ObsoleteOperator operator +(ObsoleteOperator a, ObsoleteOperator b) { return new ObsoleteOperator(a.Value + b.Value); }
        [Obsolete("gone")] public int this[int i] { get { return i; } }
    }

    [LuaCallCSharp]
    public enum ParityKind
    {
        A = 1,
        B = 2,
    }

    public enum ParityReflectedKind
    {
        A = 1,
        B = 2,
    }

    // Values that C# reads back from Lua (CaseParityStructResults): a struct, an
    // enum or a GCOptimize struct where Lua has no value gives default(T) in
    // every binding mode (owner decision Q35 of 2026-10-28); a struct argument
    // still raises (Q22).
    [CSharpCallLua]
    public delegate ParityStruct ParityStructResult();
    [CSharpCallLua]
    public delegate ParityReflectedStruct ParityReflectedStructResult();
    [CSharpCallLua]
    public delegate MultiListedVec ParityVecResult();
    [CSharpCallLua]
    public delegate MultiListedPair ParityPairResult();
    [CSharpCallLua]
    public delegate ParityKind ParityKindResult();
    // Nullable<S> results (CaseParityStructResultKinds, owner decision Q59).
    [CSharpCallLua]
    public delegate ParityStruct? ParityNulStructResult();
    [CSharpCallLua]
    public delegate ParityReflectedStruct? ParityNulReflectedStructResult();
    [CSharpCallLua]
    public delegate MultiListedVec? ParityNulVecResult();
    [CSharpCallLua]
    public delegate MultiListedPair? ParityNulPairResult();

    [LuaCallCSharp]
    public static class ParityResults
    {
        static string Try(Func<string> f)
        {
            try
            {
                return f();
            }
            catch (Exception e)
            {
                return e.GetType().Name;
            }
        }

        // LuaTable.Get<T> of key for each kind of type, joined with ",". A nil
        // value raises "can not assign nil to T" for every value type, int
        // included, before any conversion (upstream, the same in every mode;
        // kept by owner decision Q55 of 2026-10-28). The last two are the
        // alternatives the API guide names: ContainsKey, and Get<object>, which
        // gives null for nil.
        public static string Get(LuaTable t, string key)
        {
            return string.Join(",", new string[]
            {
                Try(() => t.Get<int>(key).ToString()),
                Try(() => t.Get<ParityStruct>(key).X.ToString()),
                Try(() => t.Get<ParityReflectedStruct>(key).X.ToString()),
                Try(() => t.Get<MultiListedVec>(key).x.ToString()),
                Try(() => t.Get<MultiListedPair>(key).a.ToString()),
                Try(() => ((int)t.Get<ParityKind>(key)).ToString()),
                Try(() => ((int)t.Get<ParityReflectedKind>(key)).ToString()),
                Try(() => t.Get<ParityStruct?>(key).HasValue ? "has" : "null"),
                Try(() => t.ContainsKey(key) ? "contains" : "missing"),
                Try(() => t.Get<object>(key) == null ? "null" : "value"),
            });
        }

        // LuaFunction.Func<int, T>(0) for each kind of type, joined with ",".
        public static string Func(LuaFunction f)
        {
            return string.Join(",", new string[]
            {
                Try(() => f.Func<int, ParityStruct>(0).X.ToString()),
                Try(() => f.Func<int, ParityReflectedStruct>(0).X.ToString()),
                Try(() => f.Func<int, MultiListedVec>(0).x.ToString()),
                Try(() => f.Func<int, MultiListedPair>(0).a.ToString()),
                Try(() => ((int)f.Func<int, ParityKind>(0)).ToString()),
                Try(() => f.Func<int, int>(0).ToString()),
            });
        }

        // An unconfigured struct, made where no reflection is needed.
        public static ParityReflectedStruct Reflected(int x)
        {
            return new ParityReflectedStruct(x);
        }

        // The result of each delegate, joined with ",".
        public static string Call(ParityStructResult a, ParityReflectedStructResult b, ParityVecResult c, ParityPairResult d, ParityKindResult e)
        {
            return string.Join(",", new string[]
            {
                Try(() => a().X.ToString()),
                Try(() => b().X.ToString()),
                Try(() => c().x.ToString()),
                Try(() => d().a.ToString()),
                Try(() => ((int)e()).ToString()),
            });
        }

        // The value, or the exception's class and message (CaseParityStructResultKinds).
        static string Text(Func<string> f)
        {
            try
            {
                return f();
            }
            catch (Exception e)
            {
                return e.GetType().Name + ": " + e.Message;
            }
        }

        // Owner decision Q56 of 2026-10-28: a struct C# reads back from Lua
        // given a value of another kind (a number, a string, a boolean, a
        // function, a C# object of another class) raises "S expected, got
        // <kind>" in every binding mode; nil and nothing still give default(S)
        // (Q35). Each joins the results for ParityStruct, ParityReflectedStruct,
        // the packed MultiListedVec and the table-read MultiListedPair with " | ".
        public static string FuncKinds(LuaFunction f)
        {
            return string.Join(" | ", new string[]
            {
                Text(() => f.Func<int, ParityStruct>(0).X.ToString()),
                Text(() => f.Func<int, ParityReflectedStruct>(0).X.ToString()),
                Text(() => f.Func<int, MultiListedVec>(0).x.ToString()),
                Text(() => f.Func<int, MultiListedPair>(0).a.ToString()),
            });
        }

        public static string CallKinds(ParityStructResult a, ParityReflectedStructResult b, ParityVecResult c, ParityPairResult d)
        {
            return string.Join(" | ", new string[]
            {
                Text(() => a().X.ToString()),
                Text(() => b().X.ToString()),
                Text(() => c().x.ToString()),
                Text(() => d().a.ToString()),
            });
        }

        // The four methods, then the property, of an interface bridge.
        public static string InterfaceKinds(IParityResults i)
        {
            return string.Join(" | ", new string[]
            {
                Text(() => i.S().X.ToString()),
                Text(() => i.R().X.ToString()),
                Text(() => i.V().x.ToString()),
                Text(() => i.P().a.ToString()),
                Text(() => i.Prop.X.ToString()),
            });
        }

        // LuaTable.Get<S> of a key that holds a value (a missing key raises
        // "can not assign nil to S" before any conversion, Q55).
        public static string GetKinds(LuaTable t, string key)
        {
            return string.Join(" | ", new string[]
            {
                Text(() => t.Get<ParityStruct>(key).X.ToString()),
                Text(() => t.Get<ParityReflectedStruct>(key).X.ToString()),
                Text(() => t.Get<MultiListedVec>(key).x.ToString()),
                Text(() => t.Get<MultiListedPair>(key).a.ToString()),
            });
        }

        // Owner decision Q59 of 2026-10-28: a Nullable<S> C# reads back from
        // Lua given a value of another kind raises "S expected, got <kind>" in
        // every binding mode, as S does (Q56); nil and nothing give null. Before,
        // these paths gave null. Each joins the results for ParityStruct?,
        // ParityReflectedStruct?, MultiListedVec? and MultiListedPair? with " | ".
        static string Nul<S>(Func<S?> f, Func<S, string> show) where S : struct
        {
            return Text(() =>
            {
                S? v = f();
                return v.HasValue ? show(v.Value) : "null";
            });
        }

        public static string NulFuncKinds(LuaFunction f)
        {
            return string.Join(" | ", new string[]
            {
                Nul(() => f.Func<int, ParityStruct?>(0), v => v.X.ToString()),
                Nul(() => f.Func<int, ParityReflectedStruct?>(0), v => v.X.ToString()),
                Nul(() => f.Func<int, MultiListedVec?>(0), v => v.x.ToString()),
                Nul(() => f.Func<int, MultiListedPair?>(0), v => v.a.ToString()),
            });
        }

        public static string NulCallKinds(ParityNulStructResult a, ParityNulReflectedStructResult b, ParityNulVecResult c, ParityNulPairResult d)
        {
            return string.Join(" | ", new string[]
            {
                Nul(() => a(), v => v.X.ToString()),
                Nul(() => b(), v => v.X.ToString()),
                Nul(() => c(), v => v.x.ToString()),
                Nul(() => d(), v => v.a.ToString()),
            });
        }

        // The four Nullable methods, then the Nullable property, of an interface bridge.
        public static string NulInterfaceKinds(IParityResults i)
        {
            return string.Join(" | ", new string[]
            {
                Nul(() => i.NS(), v => v.X.ToString()),
                Nul(() => i.NR(), v => v.X.ToString()),
                Nul(() => i.NV(), v => v.x.ToString()),
                Nul(() => i.NP(), v => v.a.ToString()),
                Nul(() => i.NProp, v => v.X.ToString()),
            });
        }

        public static string NulGetKinds(LuaTable t, string key)
        {
            return string.Join(" | ", new string[]
            {
                Nul(() => t.Get<ParityStruct?>(key), v => v.X.ToString()),
                Nul(() => t.Get<ParityReflectedStruct?>(key), v => v.X.ToString()),
                Nul(() => t.Get<MultiListedVec?>(key), v => v.x.ToString()),
                Nul(() => t.Get<MultiListedPair?>(key), v => v.a.ToString()),
            });
        }

        // LuaTable.Get of key as an array of each struct, and as a List, joined
        // with " | " (CaseParityStructArrays).
        public static string GetArrays(LuaTable t, string key)
        {
            return string.Join(" | ", new string[]
            {
                Text(() => Parity.StructsText(t.Get<ParityStruct[]>(key))),
                Text(() => ParityReflected.StructsText(t.Get<ParityReflectedStruct[]>(key))),
                Text(() => MultiListedB.VecsText(t.Get<MultiListedVec[]>(key))),
                Text(() => MultiListedB.PairsText(t.Get<MultiListedPair[]>(key))),
                Text(() => Parity.StructsText(t.Get<List<ParityStruct>>(key).ToArray())),
            });
        }
    }

    // Struct results of an interface bridge (CaseParityStructResultKinds, Q56).
    [CSharpCallLua]
    public interface IParityResults
    {
        ParityStruct S();
        ParityReflectedStruct R();
        MultiListedVec V();
        MultiListedPair P();
        ParityStruct Prop { get; }
        // Nullable<S> results (owner decision Q59).
        ParityStruct? NS();
        ParityReflectedStruct? NR();
        MultiListedVec? NV();
        MultiListedPair? NP();
        ParityStruct? NProp { get; }
    }

    [LuaCallCSharp]
    public struct ParityStruct
    {
        public int X;
        public readonly int R;
        public ParityStruct(int x) { X = x; R = x * 2; }
        public int Prop { get { return X; } set { X = value; } }
        public void Bump() { X++; }
        public int Get() { return X; }
        public static ParityStruct Make(int x) { return new ParityStruct(x); }
        public static int Read(ParityStruct s) { return s.X; }
        public override string ToString() { return "S" + X; }
    }

    public class ParityBaseOf
    {
        public virtual string Virt() { return "base"; }
        public string Hidden() { return "base"; }
        public int BaseField = 1;
        public string BaseOnly() { return "baseonly"; }
    }

    [LuaCallCSharp]
    public class ParityDerived : ParityBaseOf
    {
        public override string Virt() { return "derived"; }
        public new string Hidden() { return "derived"; }
        public int DerivedField = 2;
    }

    public struct ParityReflectedStruct
    {
        public int X;
        public readonly int R;
        public ParityReflectedStruct(int x) { X = x; R = x * 2; }
        public int Prop { get { return X; } set { X = value; } }
        public void Bump() { X++; }
        public int Get() { return X; }
        public static ParityReflectedStruct Make(int x) { return new ParityReflectedStruct(x); }
        public static int Read(ParityReflectedStruct s) { return s.X; }
        public override string ToString() { return "S" + X; }
    }

    public class ParityReflectedBaseOf
    {
        public virtual string Virt() { return "base"; }
        public string Hidden() { return "base"; }
        public int BaseField = 1;
        public string BaseOnly() { return "baseonly"; }
    }

    public class ParityReflectedDerived : ParityReflectedBaseOf
    {
        public override string Virt() { return "derived"; }
        public new string Hidden() { return "derived"; }
        public int DerivedField = 2;
    }

    // The object path (docs/research/benchmark-vs-puerts-zlua.md, "Object path on
    // the phone (2026-10-29)"): pushing C# objects, enums and boxed values, and
    // reading class and object arguments, in generated code and reflection alike
    // (CaseObjectPath*). ObjectPathItem and ObjectPathKind have no bindings, so
    // their objects reach ObjectTranslator.Push and PushAny's general branches.
    public class ObjectPathItem
    {
        public string Name;
        public ObjectPathItem(string name) { Name = name; }
    }

    public enum ObjectPathKind { None = 0, One = 1 }

    [LuaCallCSharp]
    public static class ObjectPath
    {
        static readonly ObjectPathItem kept = new ObjectPathItem("kept");
        public static ObjectPathItem Get() { return kept; }
        public static object GetAsObject() { return kept; }
        public static ObjectPathItem Make(string name) { return new ObjectPathItem(name); }
        public static ObjectPathItem Same(ObjectPathItem item) { return item; }
        public static string NameOf(ObjectPathItem item) { return item == null ? "null" : item.Name; }
        public static object Echo(object o) { return o; }
        public static string KindOf(object o) { return o == null ? "null" : o.GetType().FullName; }
        public static bool IsOne(object o) { return o is ObjectPathKind && (ObjectPathKind)o == ObjectPathKind.One; }
        public static object BoxedInt() { return 7; }
        public static object BoxedLong() { return 1L << 40; }
        public static object BoxedDouble() { return 0.5; }
        public static object BoxedFloat() { return 1.5f; }
        public static object BoxedBool() { return true; }
        public static object BoxedByte() { return (byte)200; }
        public static object BoxedChar() { return 'A'; }
        public static object BoxedString() { return "s"; }
        public static object BoxedEnum() { return ObjectPathKind.One; }
        public static object BoxedPoint() { return new Point(1, 2); }
    }

    public enum ReflectedCallKind { None = 0, One = 1, Two = 2 }

    // Calls that only the reflection wrappers got wrong (CaseReflected*): no
    // configuration, so the source generator's passes use them.
    public class ReflectedCalls
    {
        // Calls back before it reads its ref and out parameters again.
        public int Nested(string name, ref string inout, out string result, Action callback)
        {
            result = name;
            inout = name + inout;
            if (callback != null) callback();
            result += "-after";
            return name.Length;
        }

        public static string NullableInts(params int?[] v) { return string.Join(",", Array.ConvertAll(v, x => x.HasValue ? x.Value.ToString() : "null")); }
        public static List<string> Strings() { return new List<string> { "a", "b" }; }
        public static List<int> Ints() { return new List<int> { 1, 2 }; }
        public static List<LuaTable> Tables() { return new List<LuaTable> { null }; }
        public static bool IsNull(List<string> l, int i) { return l[i] == null; }
        public static object GetNullPath(LuaTable t) { return t.GetInPath<object>(null); }
        public static void SetNullPath(LuaTable t) { t.SetInPath(null, 1); }
    }

    public class ReflectedNullableEnumDefault
    {
        public static string Kind(ReflectedCallKind? kind = ReflectedCallKind.Two) { return kind.HasValue ? kind.Value.ToString() : "null"; }
    }

    // Arguments of the wrong kind that reflection wrappers took silently
    // (CaseWrongObject*, CaseOtherEnv, CaseRefNullable, CaseRelease*): no
    // configuration, so the source generator's passes use reflection.
    public class WrongArguments
    {
        public interface IShape { }
        public class Player : IShape { public string Name = "p"; }
        public class Enemy { }
        public Player Friend { get; set; }
        public static string OfClass(Player p) { return p == null ? "null" : p.Name; }
        public static string OfInterface(IShape s) { return s == null ? "null" : "shape"; }
        public static string OfArray(Player[] a) { return a == null ? "null" : a.Length.ToString(); }
        public static string OfList(List<int> l) { return l == null ? "null" : l.Count.ToString(); }
        public static string OfAction(Action a) { return a == null ? "null" : "action"; }
        public static string OfTable(LuaTable t) { return t == null ? "null" : "table"; }
        public static string OfInt(int? i) { return i == null ? "null" : i.ToString(); }
        public static string OfBool(bool? b) { return b == null ? "null" : b.ToString(); }

        // ref T? (CaseRefNullable): each swaps null and a value.
        public static bool SwapInt(ref int? v) { bool had = v.HasValue; v = had ? (int?)null : 1; return had; }
        public static bool SwapKind(ref ReflectedCallKind? v) { bool had = v.HasValue; v = had ? (ReflectedCallKind?)null : ReflectedCallKind.Two; return had; }
        public static bool SwapPoint(ref Point? v) { bool had = v.HasValue; v = had ? (Point?)null : new Point(3, 4); return had; }
        public static bool SwapPacked(ref PackedPoint? v) { bool had = v.HasValue; v = had ? (PackedPoint?)null : new PackedPoint(3, 4); return had; }
        public static void MovePoint(ref Point? v) { v = new Point(5, 6); }
        public static void NextKind(ref ReflectedCallKind? v) { v = ReflectedCallKind.Two; }

        // Optional parameters that declare no default value (CaseOptionalWithoutDefault).
        public static string Optionals(string name, [Optional] int i, [Optional] bool b, [Optional] Point p, [Optional] ReflectedCallKind k,
            [Optional] int? n, [Optional] decimal d, [Optional] object o)
        {
            return name + ":" + i + "," + b + "," + p.X + "," + k + "," + (n == null ? "null" : n.ToString()) + "," + d + ","
                + (o == null ? "null" : o == Missing.Value ? "missing" : o.ToString());
        }
        public static string OptionalObjects([Optional] string s, [Optional] Player p)
        {
            return (s ?? "null") + "," + (p == null ? "null" : p.Name);
        }

        // Each use of a table and a function of this env in another one (CaseOtherEnv).
        public static string OtherEnv(LuaTable t, LuaFunction f)
        {
            var results = new List<string>();
            var other = new LuaEnv();
            try
            {
                foreach (var use in new Action[]
                {
                    () => other.Global.Set("t", t),
                    () => other.Global.Set("f", f),
                    () => other.Global.SetInPath("t", t),
                    () => other.Global.Set("o", (object)t),
                    () => other.DoString("return 1", "chunk", t),
                    () => other.LoadString("return 1", "chunk", t),
                    () => other.Global.SetMetaTable(t),
                    () => ((LuaFunction)other.DoString("return function(x) return x end")[0]).Call(t),
                    () => other.Global.Set("own", other.NewTable()),
                })
                {
                    try { use(); results.Add("ok"); }
                    catch (InvalidOperationException e) { results.Add(e.Message); }
                }
            }
            finally
            {
                other.Dispose();
            }
            return string.Join(";", results.ToArray());
        }
    }

    // An argument that cannot be pushed raises before Lua is called. The values
    // already on the Lua stack stayed there, and the stack of a game that catches
    // the exception filled until the process crashed (CaseFailedPushLeavesStack).
    public static class FailedPush
    {
        // The names of the calls that did not raise ObjectDisposedException or
        // left values on the stack.
        public static string Check(LuaTable t, LuaTable dead, LuaFunction f)
        {
            var wrong = new List<string>();
            dead.Dispose();
            Action<string, Action> check = (name, call) =>
            {
                IntPtr L = XLua.Binding.BindingApi.State(t);
                int top = XLua.LuaDLL.Bridge.lua_gettop(L);
                bool raised = false;
                try { call(); }
                catch (ObjectDisposedException) { raised = true; }
                int left = XLua.LuaDLL.Bridge.lua_gettop(L) - top;
                if (!raised || left != 0) wrong.Add(name + (raised ? " " + left : " no error"));
                XLua.LuaDLL.Bridge.lua_settop(L, top);
            };
            check("Action1", () => f.Action(dead));
            check("Action2", () => f.Action(1, dead));
            check("Func1", () => f.Func<LuaTable, int>(dead));
            check("Func2", () => f.Func<int, LuaTable, int>(1, dead));
            check("Call", () => f.Call(1, dead));
            check("SetInPath", () => t.SetInPath("a", dead));

            // The bridges of delegates: made for the type, or generic.
            var rest = f.Cast<ParamsCallback>();
            check("params", () => rest("a", 1, dead));
            var a1 = f.Cast<Action<LuaTable>>();
            check("Action<T>", () => a1(dead));
            var a2 = f.Cast<Action<LuaTable, LuaTable>>();
            check("Action<T1, T2>", () => a2(null, dead));
            var f1 = f.Cast<Func<LuaTable, LuaTable>>();
            check("Func<T, R>", () => f1(dead));
            return string.Join("; ", wrong.ToArray());
        }
    }

    // LuaFunction.Call with types for fewer or more results than the function
    // returns (CaseCallReturnTypes).
    public static class CallReturnTypes
    {
        public static string Check(LuaFunction f)
        {
            return Text(f, typeof(int)) + ";" + Text(f, typeof(int), typeof(string)) + ";" + Text(f, typeof(int), typeof(string), typeof(int), typeof(int))
                + ";" + Text(f) + ";" + Text(f, typeof(void)) + ";" + Text(f, typeof(void), typeof(int));
        }

        static string Text(LuaFunction f, params Type[] types)
        {
            object[] results = f.Call(new object[0], types);
            return string.Join(",", Array.ConvertAll(results, r => r.GetType().Name + " " + r));
        }
    }

    // A custom loader that adds another one while it runs, as a loader that
    // mounts a package does (CaseLoaderAddsLoader).
    public static class LoaderAddsLoader
    {
        public static string Run()
        {
            using (var env = new LuaEnv())
            {
                bool added = false;
                env.AddLoader((ref string path) =>
                {
                    if (!added)
                    {
                        added = true;
                        env.AddLoader((ref string p) => p == "added_module" ? System.Text.Encoding.UTF8.GetBytes("return 'found'") : null);
                    }
                    return null;
                });
                return (string)env.DoString("return require 'added_module'")[0];
            }
        }
    }

    // A table whose # is not its number of elements (CaseTableLengths).
    public static class TableLengths
    {
        public static string OfList(List<int> l) { return string.Join(",", l.ConvertAll(i => i.ToString()).ToArray()); }
        public static string OfArray(string[] a) { return string.Join(",", Array.ConvertAll(a, s => s ?? "null")); }
    }

    // A __gc that runs when LuaEnv.Dispose closes the state and calls C#
    // (CaseGcAtDisposeCallsCSharp).
    public static class GcAtDispose
    {
        public class Handle
        {
            public string Name;
            public void Close() { log.Add("close " + Name); }
        }

        static List<string> log;
        static LuaEnv current;

        public static Handle Open(string name) { return new Handle { Name = name }; }
        public static void Log(string s) { log.Add(s); }
        public static int Read(string name) { return current.Global.Get<int>(name); }

        public static string Check()
        {
            log = new List<string>();
            // The states are often made at the address of the one before.
            for (int i = 0; i < 3; i++)
            {
                current = new LuaEnv();
                // LuaJIT, as Lua 5.1, runs __gc for userdata only (newproxy).
                // b is made after the finalizer: Lua finalizes it first.
                current.DoString(@"
                    local G = CS.Coverage.GcAtDispose
                    answer = 42
                    local a, b = G.Open('a')
                    local function gc()
                        a:Close()
                        b:Close()
                        G.Open('c'):Close()
                        b:Close()
                        G.Log('answer ' .. G.Read('answer'))
                    end
                    if newproxy then
                        keep = newproxy(true)
                        getmetatable(keep).__gc = gc
                    else
                        keep = setmetatable({}, {__gc = gc})
                    end
                    b = G.Open('b')");
                current.Dispose();
            }
            current = null;
            return string.Join(";", log.ToArray());
        }
    }

    // Threads that read a statistic or call Interrupt while Dispose closes the
    // state (CaseStatisticsWhileDisposing), each started by a __gc that waits for
    // it. They find the LuaEnv disposed: they read memory that Dispose was
    // freeing, and with a lock around the close the __gc waited forever.
    public static class StatisticsWhileDisposing
    {
        static List<string> results;
        static LuaEnv env;

        static string Try(Func<object> use)
        {
            try { return use().ToString(); }
            catch (ObjectDisposedException) { return "disposed"; }
        }

        // Runs in a __gc, so inside Dispose.
        public static void Read()
        {
            var uses = new Dictionary<string, Func<object>>
            {
                {"MemoryUsed", () => env.MemoryUsed > 0},
                {"MemoryPeak", () => env.MemoryPeak > 0},
                {"MemoryLimit", () => env.MemoryLimit},
                {"InstructionLimit", () => env.InstructionLimit},
                {"TimeLimit", () => env.TimeLimit.Ticks},
                {"LastInstructionCount", () => env.LastInstructionCount},
                {"Interrupt", () => { env.Interrupt(); return "returned"; }},
            };
            foreach (var use in uses)
            {
                string there = null;
                var reader = new System.Threading.Thread(() => there = Try(use.Value));
                reader.Start();
                if (!reader.Join(10000)) there = "waits for Dispose";
                results.Add(use.Key + " " + there + ", here " + Try(use.Value));
            }
        }

        public static string Check()
        {
            results = new List<string>();
            env = new LuaEnv(new LuaOptions());
            env.DoString(@"
                local function gc() CS.Coverage.StatisticsWhileDisposing.Read() end
                if newproxy then
                    keep = newproxy(true)
                    getmetatable(keep).__gc = gc
                else
                    keep = setmetatable({}, {__gc = gc})
                end");
            env.Dispose();
            return string.Join(";", results.ToArray());
        }
    }

    // A path with a NUL character (CaseNulInPath): the message of each call's
    // exception, and what is left on the Lua stack.
    public static class NulInPath
    {
        public static string Check(LuaTable t)
        {
            var results = new List<string>();
            IntPtr L = XLua.Binding.BindingApi.State(t);
            foreach (var use in new Action[]
            {
                () => t.GetInPath<int>("a\0b"),
                () => t.GetInPath<int>("\u0131\0b"),
                () => t.SetInPath("a\0b", 2),
                () => t.SetInPath("\u0131\0b", 2),
            })
            {
                int top = XLua.LuaDLL.Bridge.lua_gettop(L);
                try { use(); results.Add("no error"); }
                catch (LuaException e) { results.Add(e.Message); }
                int left = XLua.LuaDLL.Bridge.lua_gettop(L) - top;
                if (left != 0) results.Add("left " + left);
            }
            return string.Join(";", results.ToArray());
        }
    }

    [LuaCallCSharp]
    public class ShapesBase
    {
        public virtual string V(int a) { return "base " + a; }
        public string Hidden(string a) { return "hidden " + a; }
    }

    [LuaCallCSharp]
    public enum LongKind : long { One = 1, Big = 4294967297, Negative = -4294967295 }

    // Parameter and member shapes that must behave the same in generated,
    // emitted and reflection wrappers (CaseShapes, CaseShapesReflected).
    [LuaCallCSharp]
    public class Shapes : ShapesBase
    {
        public string Made = "";

        public Shapes() { }
        public Shapes(out int made, int a, int b) { made = 10 * a + b; Made = a + "," + b; }

        // C# itself calls V(long) for V(1): it does not see an override next to
        // a new overload. Lua gets the best match.
        public override string V(int a) { return "int " + a; }
        public string V(long a) { return "long " + a; }

        // [Out] on a parameter that is not `out` is for native calls only.
        public string Marked([Out] int[] a, int b) { return (a == null ? "null" : a.Length.ToString()) + "," + b; }
        public string Bytes(params byte[] b) { return b == null ? "null" : string.Join(",", Array.ConvertAll(b, v => v.ToString())); }
        public LongKind Kind(LongKind k) { return k; }
        public LongKind KindField;
        public ValueType Boxed() { return 5; }
        public Enum BoxedKind() { return ParityKind.B; }
        public ParityKind Same(ParityKind k) { return k; }

        // Lua cannot call it, so it does not hide ShapesBase.Hidden(string).
        public string Hidden<T>(T a) { return "generic"; }

        // A property with the name of the compiler's indexer.
        public int Item { get; set; }
    }

    public class ShapesReflected : ShapesBase
    {
        public string Made = "";

        public ShapesReflected() { }
        public ShapesReflected(out int made, int a, int b) { made = 10 * a + b; Made = a + "," + b; }

        // C# itself calls V(long) for V(1): it does not see an override next to
        // a new overload. Lua gets the best match.
        public override string V(int a) { return "int " + a; }
        public string V(long a) { return "long " + a; }

        // [Out] on a parameter that is not `out` is for native calls only.
        public string Marked([Out] int[] a, int b) { return (a == null ? "null" : a.Length.ToString()) + "," + b; }
        public string Bytes(params byte[] b) { return b == null ? "null" : string.Join(",", Array.ConvertAll(b, v => v.ToString())); }
        public LongKind Kind(LongKind k) { return k; }
        public LongKind KindField;
        public ValueType Boxed() { return 5; }
        public Enum BoxedKind() { return ParityKind.B; }
        public ParityKind Same(ParityKind k) { return k; }

        // Lua cannot call it, so it does not hide ShapesBase.Hidden(string).
        public string Hidden<T>(T a) { return "generic"; }

        // A property with the name of the compiler's indexer.
        public int Item { get; set; }
    }

    [LuaCallCSharp]
    public class ShapesIndexer
    {
        readonly Dictionary<int, int> values = new Dictionary<int, int>();
        public int this[int key] { get { return values[key]; } set { values[key] = value; } }
        public int Count { get { return values.Count; } }
    }

    public class ShapesIndexerReflected
    {
        readonly Dictionary<int, int> values = new Dictionary<int, int>();
        public int this[int key] { get { return values[key]; } set { values[key] = value; } }
        public int Count { get { return values.Count; } }
    }

    [LuaCallCSharp]
    public struct ShapesStruct
    {
        public int N;
        public ShapesStruct(int n = 5) { N = n; }
        public int Get() { return N; }
    }

    public struct ShapesStructReflected
    {
        public int N;
        public ShapesStructReflected(int n = 5) { N = n; }
        public int Get() { return N; }
    }

    [LuaCallCSharp]
    public struct ShapesPlain
    {
        public int N;
    }

    public struct ShapesPlainReflected
    {
        public int N;
    }

    [CSharpCallLua]
    public delegate int ParamsBytes(params byte[] b);

    public class TableFieldsBase
    {
        public int Inherited;
        public int Hidden;
        public int Twice;
        public static int Shared = 1;
    }

    // Read from a Lua table by generated code, and by reflection.
    [GCOptimize]
    public class TableFields : TableFieldsBase
    {
        public int Own;
        public new int Hidden { get; set; }
        public new int Twice;
    }

    public class TableFieldsReflected : TableFieldsBase
    {
        public int Own;
        public new int Hidden { get; set; }
        public new int Twice;
        public static int OwnShared = 1;
    }

    [LuaCallCSharp]
    public static class ShapesCalls
    {
        public static string Bytes(ParamsBytes f) { return f() + "," + f(1, 200) + "," + f(new byte[] { 7 }); }
        public static string Fill(TableFields t) { return t.Own + "," + t.Twice + "," + t.Hidden + Inherited(t); }
        public static string FillReflected(TableFieldsReflected t) { return t.Own + "," + t.Twice + "," + t.Hidden + Inherited(t) + "," + TableFieldsReflected.OwnShared; }
        static string Inherited(TableFieldsBase t) { return " " + t.Inherited + "," + t.Twice + "," + t.Hidden; }
    }

    // Short strings that C# reads from Lua again (LuaDLL.Bridge.shortString).
    [LuaCallCSharp]
    public static class ShortStrings
    {
        public static bool Same(string a, string b) { return ReferenceEquals(a, b); }
        public static string Codes(string s)
        {
            var codes = new List<string>();
            foreach (char c in s) codes.Add(((int)c).ToString());
            return string.Join(",", codes.ToArray());
        }
        public static bool Is(string s, int n, string end) { return s == n + end; }
        // Environments made and closed one after the other, whose strings have the addresses of the ones before.
        public static string OtherEnvs()
        {
            string wrong = "";
            for (int i = 0; i < 5; i++)
                using (var env = new LuaEnv())
                {
                    object[] o = env.DoString("local t = {} for i = 1, 600 do t[i] = 'e" + i + "_' .. i end return (table.unpack or unpack)(t, 1, 100)");
                    for (int k = 0; k < o.Length; k++)
                        if ((string)o[k] != "e" + i + "_" + (k + 1)) wrong += o[k] + " ";
                }
            return wrong;
        }
    }

    // LuaFunction.Call with typed arguments against params object[].
    [LuaCallCSharp]
    public static class CallOverloads
    {
        static string wrong;

        static string Text(object[] r)
        {
            if (r == null) return "none";
            var parts = new List<string>();
            foreach (object o in r) parts.Add(o == null ? "nil" : o.GetType().Name + ":" + Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture));
            return string.Join(";", parts.ToArray());
        }

        static void Same(string name, object[] typed, object[] boxed)
        {
            if (Text(typed) != Text(boxed)) wrong += name + ": " + Text(typed) + " / " + Text(boxed) + "\n";
        }

        // T is a parameter of this method, so C# never takes an array for the argument list.
        static void One<T>(LuaFunction f, T v) { Same(typeof(T).Name, f.Call(v), f.Call(new object[] { v })); }

        // f returns a description of its arguments.
        public static string Kinds(LuaFunction f, LuaTable table)
        {
            wrong = "";
            One(f, true); One(f, (sbyte)-5); One(f, (byte)200); One(f, (short)-300); One(f, (ushort)60000); One(f, 7); One(f, 4000000000u);
            One(f, long.MinValue); One(f, ulong.MaxValue); One(f, 1.5f); One(f, 0.1); One(f, double.NaN); One(f, 'x'); One(f, 12.34m);
            One(f, new IntPtr(4660)); One(f, LongKind.Big); One(f, ParityKind.B); One(f, new ShapesPlain { N = 5 }); One(f, new ShapesPlainReflected { N = 6 });
            One(f, (int?)3); One(f, (int?)null); One(f, (LongKind?)LongKind.One); One(f, (ShapesPlain?)null); One(f, (ShapesPlain?)new ShapesPlain { N = 8 });
            One(f, "text"); One(f, (string)null); One(f, (object)null); One(f, (object)5); One(f, (object)"boxed"); One(f, (IComparable)6);
            One(f, new byte[] { 65, 0, 66 }); One(f, new int[] { 1, 2 }); One(f, new string[] { "a", "b" }); One(f, (Array)new string[] { "a" }); One(f, new int[2, 2]);
            One(f, table); One(f, f); One(f, (LuaBase)table); One(f, new ShapesCallsArgument()); One(f, (Type)typeof(int)); One(f, (Func<int, int>)Twice);
            One(f, new DateTime(2026, 12, 24)); One(f, new KeyValuePair<int, string>(1, "a"));
            return wrong;
        }

        static int Twice(int n) { return n * 2; }

        // Which arguments each way to write the call has.
        public static string Lists(LuaFunction f)
        {
            string[] strings = { "a", "b" };
            object[] objects = { 1, "b", null };
            int[][] jagged = { new int[] { 1 }, new int[] { 2, 3 } };
            Type[] two = { typeof(string), typeof(string) };
            var r = new List<string>();
            r.Add(Text(f.Call()));
            r.Add(Text(f.Call(null)));
            r.Add(Text(f.Call((string)null)));
            r.Add(Text(f.Call((string[])null)));
            r.Add(Text(f.Call(strings)));
            r.Add(Text(f.Call(objects)));
            r.Add(Text(f.Call(jagged)));
            r.Add(Text(f.Call((object)strings)));
            r.Add(Text(f.Call(new int[] { 1, 2 })));
            r.Add(Text(f.Call((int[])null)));
            r.Add(Text(f.Call(strings, two)));
            r.Add(Text(f.Call(objects, two)));
            r.Add(Text(f.Call(null, two)));
            r.Add(Text(f.Call(strings, null)));
            r.Add(Text(f.Call(new int[] { 1 }, two)));
            r.Add(Text(f.Call(strings, 1)));
            r.Add(Text(f.Call(1, 2.5, "c")));
            r.Add(Text(f.Call(1, (string)null, true, 4f)));
            r.Add(Text(f.Call(1, 2, 3, 4, 5)));
            return string.Join("|", r.ToArray());
        }

        // A C# object that is no argument for Lua: the stack stays as it was.
        public static string Raises(LuaFunction f, LuaTable disposed)
        {
            disposed.Dispose();
            int n = 0;
            for (int i = 0; i < 300; i++)
            {
                try { f.Call(i, "s", disposed, 1.5); } catch (ObjectDisposedException) { n++; }
                try { f.Call(disposed); } catch (ObjectDisposedException) { n++; }
            }
            return n + " " + Text(f.Call(1, 2));
        }

        // f calls Nested again, so a call runs inside the call.
        public static string Nested(LuaFunction f, int depth)
        {
            object[] r = f.Call(depth, "in " + depth, depth + 0.5);
            return r.Length + ":" + r[0] + "," + r[1] + "," + Convert.ToString(r[2], System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    public class ShapesCallsArgument { public override string ToString() { return "argument"; } }

    // Delegates that Lua calls: those with [LuaCallCSharp] through generated
    // code, the others by reflection. Both give Lua the same.
    [LuaCallCSharp] public delegate double BoundMix(int a, string b, PackedPoint at, ref float f, out PackedPoint moved, params int[] rest);
    [LuaCallCSharp] public delegate string BoundDefault(int a, int b = 5, string c = "c");
    [LuaCallCSharp] public delegate void BoundNumber(int n);
    [LuaCallCSharp] public delegate object BoundObject(object o, BoxedPoint p, DayOfWeek day, long? maybe);
    public delegate double PlainMix(int a, string b, PackedPoint at, ref float f, out PackedPoint moved, params int[] rest);
    public delegate string PlainDefault(int a, int b = 5, string c = "c");
    public delegate void PlainNumber(int n);
    public delegate object PlainObject(object o, BoxedPoint p, DayOfWeek day, long? maybe);

    [LuaCallCSharp] public struct BoxedPoint { public int X, Y; }

    [LuaCallCSharp]
    public static class DelegateCalls
    {
        public static int Sum;

        public static object Make(string name)
        {
            switch (name)
            {
                case "BoundMix": return new BoundMix(Mix);
                case "PlainMix": return new PlainMix(Mix);
                case "BoundDefault": return new BoundDefault(Default);
                case "PlainDefault": return new PlainDefault(Default);
                case "BoundNumber": return new BoundNumber(Number);
                case "PlainNumber": return new PlainNumber(Number);
                case "BoundTwice": return new BoundNumber(Number) + Number;
                case "PlainTwice": return new PlainNumber(Number) + Number;
                case "BoundObject": return new BoundObject(Object);
                case "PlainObject": return new PlainObject(Object);
                case "BoundThrows": return new BoundNumber(new Disposable().Use);
                case "PlainThrows": return new PlainNumber(new Disposable().Use);
                default: throw new ArgumentException(name);
            }
        }

        // A target that is gone. The method of a destroyed Unity object runs, too,
        // until it touches the engine, which throws MissingReferenceException.
        sealed class Disposable
        {
            public void Use(int n) { throw new ObjectDisposedException("the target " + n); }
        }

        static double Mix(int a, string b, PackedPoint at, ref float f, out PackedPoint moved, params int[] rest)
        {
            moved = new PackedPoint(at.X + a, at.Y + rest.Length);
            f *= 2;
            foreach (int r in rest) a += r;
            return a + (b == null ? 0 : b.Length) + f;
        }

        static string Default(int a, int b, string c) { return a + "," + b + "," + c; }

        static void Number(int n) { Sum += n; }

        static object Object(object o, BoxedPoint p, DayOfWeek day, long? maybe)
        {
            return o == null ? (object)p : o + "," + p.X + "," + day + "," + (maybe.HasValue ? maybe.Value.ToString() : "none");
        }
    }

    // One indexer by an integer, whose generated code reads the object and the key at once.
    [LuaCallCSharp]
    public class ByInt
    {
        public string Name = "member";
        public string this[int i] { get { if (i == 13) throw new ArgumentException("no 13"); return "at " + i; } set { Name = i + value; } }
    }

    [LuaCallCSharp]
    public class ByIntChild : ByInt { public int Own = 1; }

    // Lists, whose int is a position: generated, emitted and, as it is internal, reflected.
    [LuaCallCSharp]
    public class ListGenerated : List<int> { public ListGenerated() { Add(4); } public new int this[int i] { get { return base[i]; } set { base[i] = value; } } }
    public class ListEmitted : List<int> { public new int this[int i] { get { return base[i]; } set { base[i] = value; } } }
    internal class ListReflected : List<int> { public new int this[int i] { get { return base[i]; } set { base[i] = value; } } }

    // A list too, but its int is a key.
    public class Keyed : System.Collections.ObjectModel.KeyedCollection<int, string>
    {
        protected override int GetKeyForItem(string item) { return int.Parse(item); }
        public static object Reflected() { return new ListReflected(); }
        public static Dictionary<int, string> Dictionary() { return new Dictionary<int, string>(); }
    }

    [LuaCallCSharp]
    public class ByByte
    {
        public int this[byte i] { get { return i; } }
    }

    // Every kind of field that xlua.c reads and writes in a packed struct
    // (BindingApi.StructFields), and two that it leaves to C#.
    [GCOptimize]
    [LuaCallCSharp]
    public struct FieldKinds
    {
        public sbyte I1; public byte U1; public short I2; public ushort U2; public char Ch; public PackedPoint At;
        public int I4; public uint U4; public long I8; public ulong U8; public float F4; public double F8; public bool B1;
        public decimal Dec;
        public double Sum { get { return I4 + F4; } }
    }

    // The same fields, which only C# reads and writes.
    [LuaCallCSharp]
    public class FieldKindsClass
    {
        public sbyte I1; public byte U1; public short I2; public ushort U2; public char Ch; public PackedPoint At;
        public int I4; public uint U4; public long I8; public ulong U8; public float F4; public double F8; public bool B1;
        public decimal Dec;
    }

    // C# sets a public field over another: a write in Lua's copy changes both.
    [GCOptimize]
    [LuaCallCSharp]
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
    public struct SharedFields
    {
        [System.Runtime.InteropServices.FieldOffset(0)] public int Whole;
        [System.Runtime.InteropServices.FieldOffset(0)] public byte Low;
    }

    // A property of the game computes: C# always reads and sets it.
    [GCOptimize]
    [LuaCallCSharp]
    public struct WithProperty
    {
        int level;
        public int Plain;
        [AdditionalProperties] public int Level { get { return level; } set { level = Math.Min(value, 10); } }
    }

    // The layout of C# is not the one that Lua sees: C# packs the fields by name.
    [GCOptimize]
    [LuaCallCSharp]
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct TightLayout { public byte A; public double B; public short C; public int D; public PackedPoint At; public bool E; }

    [GCOptimize]
    [LuaCallCSharp]
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    public struct SpreadLayout
    {
        [FieldOffset(48)] public byte A;
        [FieldOffset(16)] public double B;
        [FieldOffset(40)] public short C;
        [FieldOffset(8)] public int D;
        [FieldOffset(56)] public PackedPoint At;
        [FieldOffset(0)] public bool E;
    }

    [GCOptimize]
    [LuaCallCSharp]
    [StructLayout(LayoutKind.Auto)]
    public struct AutoLayout { public byte A; public double B; public short C; public int D; public PackedPoint At; public bool E; }

    // Fields that C# does not all pack: Lua has the struct's bytes, and C# reads them.
    [GCOptimize]
    [LuaCallCSharp]
    public struct HeldFields
    {
        public int Count;
        public Flags Flag;
        public readonly int Fixed;
        int hidden;
        public HeldFields(int n) { Count = n; Flag = Flags.None; Fixed = n + 1; hidden = n + 2; }
        public int Hidden { get { return hidden; } }
        public string FlagName { get { return Flag.ToString(); } }
    }

    // Names that differ only in case, and a private field under the public ones.
    [GCOptimize]
    [LuaCallCSharp]
    [StructLayout(LayoutKind.Explicit)]
    public struct SameNames
    {
        [FieldOffset(0)] int all;
        [FieldOffset(0)] public short X;
        [FieldOffset(2)] public short Y;
        public int x { get { return X * 2; } set { X = (short)(value / 2); } }
        public int All { get { return all; } }
    }

    // A property that cannot be read for every value: only the game's own calls may.
    [GCOptimize]
    [LuaCallCSharp]
    public struct PickyProperty
    {
        public int X;
        [AdditionalProperties] public int Share { get { return 100 / (X - 2); } set { } }
    }

    [GCOptimize]
    [LuaCallCSharp]
    public struct HoldsPicky { public int X; public PickyProperty Inside; }

    [LuaCallCSharp]
    public static class FieldCalls
    {
        static string all(byte a, double b, short c, int d, PackedPoint at, bool e) { return a + "," + (int)(b * 2) + "," + c + "," + d + "," + at.X + "," + at.Y + "," + e; }
        public static string ReadTight(TightLayout s) { return all(s.A, s.B, s.C, s.D, s.At, s.E); }
        public static string ReadSpread(SpreadLayout s) { return all(s.A, s.B, s.C, s.D, s.At, s.E); }
        public static string ReadAuto(AutoLayout s) { return all(s.A, s.B, s.C, s.D, s.At, s.E); }
        public static int ReadNames(SameNames s) { return s.All; }
        public static FieldKinds Kinds;
        public static string Read(FieldKinds k) { Kinds = k; return k.I4 + "," + k.U8 + "," + k.F4.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," + k.B1; }
        // Whether the source generator's code is there and used (--source-gen-fallback leaves it out).
        public static bool SourceGenerated()
        {
#if XLUA_SG_SKIP_REGISTER
            return false;
#else
            return Array.Exists(typeof(FieldCalls).Assembly.GetTypes(), t => t.Namespace != null && t.Namespace.StartsWith("XLua.Generated."));
#endif
        }
        public static int ReadLevel(WithProperty p) { return p.Level * 100 + p.Plain; }
    }

    // Like UnityEngine.RaycastHit: no public field, and properties without a
    // setter. With [GCOptimize] it goes to Lua as bytes (BindingApi.StructBytes).
    [GCOptimize]
    [LuaCallCSharp]
    public struct RayHit
    {
        PackedPoint point;
        float distance;
        bool front;
        int collider;
        long id;
        double weight;

        public RayHit(int n)
        {
            point = new PackedPoint(n, -n);
            distance = n + 0.5f;
            front = n % 2 == 0;
            collider = n * 10;
            id = long.MaxValue - n;
            weight = n / 4.0;
        }

        public PackedPoint Point { get { return point; } set { point = value; } }
        public float Distance { get { return distance; } set { distance = value; } }
        public bool Front { get { return front; } }
        public string Collider { get { return "collider " + collider; } }
        public double Weight { get { return weight; } }
        public void Move(int by) { point = new PackedPoint(point.X + by, point.Y + by); }
        public string All() { return point.X + "," + point.Y + "," + (int)(distance * 2) + "," + front + "," + collider + "," + id + "," + (int)(weight * 4); }
    }

    // The same bytes, but another type.
    [GCOptimize]
    [LuaCallCSharp]
    public struct OtherHit
    {
        RayHit hit;
        public int Dummy { get { return 1; } }
    }

    [LuaCallCSharp]
    public static class RayHits
    {
        public static RayHit[] Hits = { new RayHit(1), new RayHit(2), new RayHit(3) };
        public static List<RayHit> List { get { return new List<RayHit>(Hits); } }
        public static RayHit? Nearest;
        public static bool Raycast(int n, out RayHit hit) { hit = new RayHit(n); return n > 0; }
        public static string Read(RayHit hit) { return hit.All(); }
        public static string ReadObject(object hit) { return ((RayHit)hit).All(); }
        public static void Closer(ref RayHit hit) { hit.Distance -= 1; }
        public static DateTime Day(int day) { return new DateTime(2026, 12, day); }
        public static int DayOf(DateTime d) { return d.Day; }
        public static OtherHit Other() { return new OtherHit(); }
    }
}
