// What the phone test (Test/MobileSmoke/PHONE.md) shows to Lua: types with
// generated bindings, types that Lua reaches only through reflection, structs,
// delegates and an interface. No UnityEngine here, so that
// Test/Native/phone_check.py also runs the checks on .NET and Mono.
using System;
using System.Collections.Generic;
using XLua;

[assembly: DoNotGen(typeof(PhoneApi), "OnlyByReflection")]
[assembly: BlackList(typeof(PhoneApi), "Hidden")]

// Its members come from a generated wrapper: Lua does not see Hidden.
[LuaCallCSharp]
public class PhoneApi
{
    public static int Hidden = 7;
    public static int Counter;
    public int Field = 1;
    public int Prop { get; set; }
    public string Name { get; private set; }
    public event Action<int> Changed;

    public PhoneApi() : this("phone") { }
    public PhoneApi(string name) { Name = name; }

    public static int Add(int a, int b) { return a + b; }
    public int Plus(int a) { return Field + a; }
    public static string Which(int a) { return "int"; }
    public static string Which(double a) { return "double"; }
    public static string Which(string a) { return "string"; }
    public static string Which(PhoneApi a) { return "PhoneApi"; }
    public static int Sum(params int[] values) { int s = 0; foreach (var v in values) s += v; return s; }
    public static bool Divide(int a, int b, out int quotient, ref int calls) { quotient = a / b; calls++; return a % b == 0; }
    public static string OnlyByReflection(string s) { return "reflected:" + s; }
    public static long Largest() { return long.MaxValue; }
    public static ulong LargestUnsigned() { return ulong.MaxValue; }
    public static bool IsLargest(ulong v) { return v == ulong.MaxValue; }
    public static long Big(long v) { return v; }
    public static ulong BigUnsigned(ulong v) { return v; }
    public static decimal Money(decimal v) { return v + 0.1m; }
    public static PhoneMode Next(PhoneMode m) { return m == PhoneMode.Off ? PhoneMode.On : PhoneMode.Off; }
    public static int Apply(PhoneFunc f, int x) { return f(x); }
    public static byte[] Bytes(byte[] b) { Array.Reverse(b); return b; }
    public static int Length(string s) { return s == null ? -1 : s.Length; }
    public void Raise(int x) { if (Changed != null) Changed(x); }

    public static PhoneVec Scale(PhoneVec v, float s) { return new PhoneVec { x = v.x * s, y = v.y * s, z = v.z * s }; }
    public static PhoneHidden NewHidden(int v) { return new PhoneHidden { Value = v }; }
    public static int ReadHidden(PhoneHidden v) { return v.Value; }
    public static int? Maybe(int? v) { return v == null ? (int?)null : v + 1; }
    public static PhoneVec[] Two() { return new[] { new PhoneVec { x = 1 }, new PhoneVec { x = 2 } }; }

    public static int Fail(int x) { throw new InvalidOperationException("phone-fail-" + x); }
    public static int FailWithoutText() { throw new PhoneBadException(); }
    public static object Call(LuaFunction f, object arg) { var r = f.Call(arg); return r == null || r.Length == 0 ? null : r[0]; }
}

// The members of PhoneApi three classes up, as transform is for a MonoBehaviour's script.
[LuaCallCSharp] public class PhoneBehaviour : PhoneApi { }
[LuaCallCSharp] public class PhoneMono : PhoneBehaviour { }
[LuaCallCSharp] public class PhoneScript : PhoneMono { }

[LuaCallCSharp]
public static class PhoneExtensions
{
    public static string Shout(this PhoneApi o, string s) { return o.Name + ":" + s.ToUpperInvariant(); }
}

// An exception whose text throws: it ended the process on .NET before 2026-12-24.
public class PhoneBadException : Exception
{
    public override string Message { get { throw new InvalidOperationException("no text"); } }
}

[LuaCallCSharp]
public enum PhoneMode { Off, On }

[GCOptimize, LuaCallCSharp]
public struct PhoneVec { public float x, y, z; }

// Its value is in a field that is not public: it must not be lost on the way through Lua.
[GCOptimize]
public struct PhoneHidden { public int Value { get; set; } }

[CSharpCallLua] public delegate int PhoneFunc(int x);
[CSharpCallLua] public delegate PhoneVec PhoneVecFunc(PhoneVec v);
[CSharpCallLua] public delegate bool PhoneOutFunc(int a, out int b, ref string c);
[CSharpCallLua] public interface IPhoneScript { int Level { get; set; } int Twice(int x); }

// No generated bindings: only [ReflectionUse] keeps its members when Unity strips the code.
[ReflectionUse]
public class PhoneReflected
{
    public int Value = 5;
    public string Text { get; set; }
    public PhoneReflected() { }
    public PhoneReflected(int v) { Value = v; }
    public int Plus(int x) { return Value + x; }
    public static string Kind(int x) { return "int"; }
    public static string Kind(string x) { return "string"; }
    public static string NameOf<T>() { return typeof(T).Name; }
    public List<int> Numbers() { return new List<int> { 1, 2, 3 }; }
}
