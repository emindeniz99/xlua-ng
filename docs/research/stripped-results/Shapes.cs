// Members that only Lua reaches, in shapes where another member can answer in the place of a stripped one
// (../2026-12-25-stripped-results.md). C# uses the other one, in Use. compare.py runs it on Mono, where nothing is
// stripped, and as IL2CPP code at three stripping levels, and prints what differs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using XLua;

namespace Shape
{
    public class Numbers { public string M(int a) { return "int"; } public string M(double a) { return "double"; } }
    public class Texts { public string M(object a) { return "object"; } public string M(string a) { return "string"; } }
    public class Whole { public int Half(int a) { return a / 2; } public float Half(float a) { return a / 2; } }
    public class Counts { public string M(int a) { return "one"; } public string M(params int[] a) { return "params"; } }
    public class Options { public string M(int a) { return "one"; } public string M(int a, int b = 7) { return "with default " + b; } }
    public class Constructed { public string How; public Constructed(int a) { How = "int"; } public Constructed(double a) { How = "double"; } }
    public class Outs { public string M(int a) { return "in"; } public string M(int a, out int b) { b = 3; return "out"; } }
    public static class Statics { public static string M(int a) { return "int"; } public static string M(long a) { return "long"; } }
    public enum Kind { A, B }
    public class Enums { public string M(Kind a) { return "enum"; } public string M(int a) { return "int"; } }

    public class Base
    {
        public string Name() { return "base"; }
        public string Prop { get { return "base"; } }
        public string Field = "base";
        public string Set { get; set; }
        public string Last;
        public static string Static() { return "base"; }
        public const string Text = "base";
        public static string StaticField = "base";
        public virtual string Virtual() { return "base"; }
        public string this[int i] { get { return "base"; } }
        public override string ToString() { return "base"; }
    }
    public class Derived : Base
    {
        public new string Name() { return "derived"; }
        public new string Prop { get { return "derived"; } }
        public new string Field = "derived";
        public new string Set { get { return base.Set; } set { base.Set = "derived " + value; } }
        public new static string Static() { return "derived"; }
        public new const string Text = "derived";
        public new static string StaticField = "derived";
        public override string Virtual() { return "derived"; }
        public new string this[int i] { get { return "derived"; } }
        public override string ToString() { return "derived"; }
    }
    public class MoreBase { public string M(double a) { return "base double"; } }
    public class MoreDerived : MoreBase { public string M(int a) { return "derived int"; } }

    public class Keys { public string this[string key] { get { return "string " + key; } } public string this[int key] { get { return "int " + key; } } }

    public class Defaults
    {
        public string Int(int a = 7) { return a.ToString(); }
        public string Decimal(decimal a = 1.5m) { return a.ToString(System.Globalization.CultureInfo.InvariantCulture); }
        public string Optional([Optional, DefaultParameterValue(9)] int a) { return a.ToString(); }
        public string Enum(Kind a = Kind.B) { return a.ToString(); }
        public string Params(string a, params int[] b) { return b == null ? "null" : b.Length.ToString(); }
    }

    public struct Money
    {
        public int Cents;
        public Money(int cents) { Cents = cents; }
        public static bool operator ==(Money a, Money b) { return a.Cents == b.Cents; }
        public static bool operator !=(Money a, Money b) { return a.Cents != b.Cents; }
        public static Money operator +(Money a, Money b) { return new Money(a.Cents + b.Cents); }
        public static Money operator +(Money a, int b) { return new Money(a.Cents + b * 100); }
        public static implicit operator Money(int whole) { return new Money(whole * 100); }
        public override bool Equals(object o) { return o is Money && (Money)o == this; }
        public override int GetHashCode() { return Cents; }
    }
    public class Id
    {
        public int N;
        public static bool operator ==(Id a, Id b) { return ReferenceEquals(a, b) || !ReferenceEquals(a, null) && !ReferenceEquals(b, null) && a.N == b.N; }
        public static bool operator !=(Id a, Id b) { return !(a == b); }
        public override bool Equals(object o) { return o as Id == this; }
        public override int GetHashCode() { return N; }
    }
    // Their Equals does not use ==.
    public struct Cell { public int X; public string Tag; public static bool operator ==(Cell a, Cell b) { return a.X == b.X; } public static bool operator !=(Cell a, Cell b) { return a.X != b.X; }
        public override bool Equals(object o) { return false; } public override int GetHashCode() { return X; } }
    public class Ref { public int X; public static bool operator ==(Ref a, Ref b) { return a.X == b.X; } public static bool operator !=(Ref a, Ref b) { return a.X != b.X; }
        public override bool Equals(object o) { return false; } public override int GetHashCode() { return X; } }
    public class OnlyInt { public string M(int a) { return "int " + a; } public string M(double a) { return "double " + a.ToString(System.Globalization.CultureInfo.InvariantCulture); } public string M(long a) { return "long " + a; } }
    public class Pay { public int Take(Money m) { return m.Cents; } }

    public interface INamed { string Name(); }
    public class Explicit : INamed { public string Name() { return "public"; } string INamed.Name() { return "interface"; } }

    [Flags] public enum Marks { A = 1, B = 2 }

    public class Told { public string Say() { return "own"; } }
    [LuaCallCSharp] public static class ToldExtensions { public static string Say(this Told t) { return "extension"; } }

    public class ConfiguredBase { public string M(int a) { return "int"; } public string M(double a) { return "double"; } }
    [LuaCallCSharp] public class Configured : ConfiguredBase { public string N(int a) { return "int"; } public string N(double a) { return "double"; } }
    [ReflectionUse] public class Kept { public string M(int a) { return "int"; } public string M(double a) { return "double"; } }

    public class Nothing { public string Alone() { return "there"; } public string Used() { return "used"; } }
}

static class Game
{
    static object sink;

    // What the C# of a game calls: never the member that Lua asks for.
    static void Use(Shape.Base b, Shape.INamed named)
    {
        var o = new List<object>
        {
            new Shape.Numbers().M(1.5), new Shape.Texts().M(new object()), new Shape.Whole().Half(3f), new Shape.Counts().M(1, 2), new Shape.Options().M(1, 2),
            new Shape.Constructed(1.5).How, new Shape.Outs().M(1), Shape.Statics.M(1L), new Shape.Enums().M(1),
            b.Name(), b.Prop, b.Field, b.Set, Shape.Base.Static(), Shape.Base.StaticField, b.Virtual(), b[1], new Shape.MoreBase().M(1.5), new Shape.Keys()["a"],
            new Shape.Defaults().Int(1), new Shape.Defaults().Decimal(1), new Shape.Defaults().Optional(1), new Shape.Defaults().Enum(Shape.Kind.A), new Shape.Defaults().Params("", 1),
            new Shape.Money(5) + new Shape.Money(6), new Shape.Pay().Take(new Shape.Money(1)), named.Name(),
            Shape.ToldExtensions.Say(null), new Shape.Configured().M(1.5), new Shape.Kept().M(1.5), new Shape.Nothing().Used(), new Shape.OnlyInt().M(1),
            Mathf.Max(1.5f, b.GetHashCode()), Mathf.Min(1.5f, 2f), Mathf.Abs(-1.5f), Mathf.Clamp(1.5f, 0, 1), Math.Max(1.5, 2), Math.Abs(-1.5), Math.Round(1.5), Math.Min(1.5, 2),
            new StringBuilder().Append("x").Append('c').ToString(), Vector3.one, new Vector2(1, 2),
        };
        b.Set = "c#";
        sink = o;
    }

    static readonly string[,] Rows =
    {
        // the shapes
        { "overload int, double", "S.Numbers():M(5)" }, { "overload string, object", "S.Texts():M('a')" }, { "overload int, float: 5 / 2", "S.Whole():Half(5)" },
        { "overload one, params", "S.Counts():M(5)" }, { "overload one, with a default", "S.Options():M(5)" }, { "overload with out", "S.Outs():M(5)" },
        { "constructor int, double", "S.Constructed(5).How" }, { "static overload int, long", "S.Statics.M(5)" }, { "overload enum, int", "S.Enums():M(S.Kind.B)" },
        { "overload in base and derived", "more:M(5)" }, { "only int is left: 2.5", "S.OnlyInt():M(2.5)" }, { "only int is left: 2^32 + 5", "S.OnlyInt():M(4294967301)" },
        { "new method", "d:Name()" }, { "new property", "d.Prop" }, { "new field", "d.Field" }, { "new property, written", "(function() local x = S.Derived() x.Set = 'lua' return x.Set end)()" },
        { "new static method", "S.Derived.Static()" }, { "new const", "S.Derived.Text" }, { "new static field", "S.Derived.StaticField" }, { "new indexer", "d[1]" },
        { "override", "d:Virtual()" }, { "override of ToString", "tostring(d):match('%a+')" },
        { "indexer string, int", "S.Keys()[5]" },
        { "default int", "S.Defaults():Int()" }, { "default decimal", "S.Defaults():Decimal()" }, { "default by attribute", "S.Defaults():Optional()" }, { "default enum", "S.Defaults():Enum()" },
        { "params, none given", "S.Defaults():Params('a')" }, { "params, two given", "S.Defaults():Params('a', 1, 2)" },
        { "struct ==", "S.Money(5) == S.Money(5)" }, { "class ==, used by Equals", "ids[0] == ids[1]" }, { "struct ==, not used by Equals", "cells[0] == cells[1]" }, { "class ==, not used by Equals", "refs[0] == refs[1]" }, { "operator + of two", "(S.Money(5) + 1).Cents" }, { "implicit conversion of an argument", "S.Pay():Take(5)" },
        { "interface member beside a public one", "named:Name()" }, { "flags as text", "tostring(marks):match('^[^:]+')" }, { "extension beside a method", "told:Say()" },
        { "[LuaCallCSharp], own overload", "S.Configured():N(5)" }, { "[LuaCallCSharp], overload of its base", "S.Configured():M(5)" }, { "[ReflectionUse] overload", "S.Kept():M(5)" },
        { "a member alone", "type(S.Nothing().Alone)" },
        // .NET
        { "Math.Abs(-5)", "CS.System.Math.Abs(-5)" }, { "Math.Max(3, 2)", "CS.System.Math.Max(3, 2)" }, { "Math.Min(3, 2)", "CS.System.Math.Min(3, 2)" }, { "Math.Sign(-3)", "CS.System.Math.Sign(-3)" },
        { "Math.Clamp(5, 1, 3)", "CS.System.Math.Clamp(5, 1, 3)" }, { "Math.Round(2.345, 2)", "CS.System.Math.Round(2.345, 2)" }, { "Math.Max(2^53 + 1, 1)", "CS.System.Math.Max(9007199254740993, 1)" },
        { "Convert.ToString(5)", "CS.System.Convert.ToString(5)" }, { "Convert.ToString(true)", "CS.System.Convert.ToString(true)" }, { "Convert.ToInt32('7')", "CS.System.Convert.ToInt32('7')" },
        { "Convert.ToInt32(2.5)", "CS.System.Convert.ToInt32(2.5)" }, { "Convert.ToBoolean(0)", "CS.System.Convert.ToBoolean(0)" },
        { "BitConverter.GetBytes(1)", "#CS.System.BitConverter.GetBytes(1)" }, { "BitConverter.GetBytes(true)", "#CS.System.BitConverter.GetBytes(true)" },
        { "StringBuilder.Append(65)", "CS.System.Text.StringBuilder():Append(65):ToString()" }, { "StringBuilder.Append(true)", "CS.System.Text.StringBuilder():Append(true):ToString()" },
        { "StringBuilder.Append(2.5)", "CS.System.Text.StringBuilder():Append(2.5):ToString()" }, { "String.Concat(1, 2)", "CS.System.String.Concat(1, 2)" }, { "String.Format", "CS.System.String.Format('{0}', 5)" },
        { "TimeSpan ==", "CS.System.TimeSpan(5) == CS.System.TimeSpan(5)" }, { "TimeSpan <", "CS.System.TimeSpan(5) < CS.System.TimeSpan(6)" }, { "TimeSpan +", "tostring(CS.System.TimeSpan(5) + CS.System.TimeSpan(5)):match('^[^:]*:[^:]*:[%d.]+')" },
        { "DateTime ==", "CS.System.DateTime(2026, 1, 2) == CS.System.DateTime(2026, 1, 2)" }, { "DateTime -", "(CS.System.DateTime(2026, 1, 3) - CS.System.DateTime(2026, 1, 2)).TotalDays" },
        { "Version ==", "CS.System.Version(1, 2) == CS.System.Version(1, 2)" }, { "Guid ==", "CS.System.Guid.Empty == CS.System.Guid.Empty" },
        { "List.Contains", "numbers:Contains(5)" }, { "List.IndexOf", "numbers:IndexOf(6)" }, { "Dictionary[5]", "names[5]" }, { "Dictionary, missing key", "names:ContainsKey(9)" },
        // the engine
        { "Mathf.Max(3, 2)", "U.Mathf.Max(3, 2)" }, { "Mathf.Max(1, 2, 3)", "U.Mathf.Max(1, 2, 3)" }, { "Mathf.Min(3, 2)", "U.Mathf.Min(3, 2)" }, { "Mathf.Abs(-3)", "U.Mathf.Abs(-3)" }, { "Mathf.Clamp(5, 1, 3)", "U.Mathf.Clamp(5, 1, 3)" },
        { "Mathf.Max(2^24 + 1, 1)", "U.Mathf.Max(16777217, 1)" }, { "Random.Range, overloads", "ranges" },
        { "Vector3 ==", "U.Vector3(1, 2, 3) == U.Vector3(1, 2, 3)" }, { "Vector3(1, 2).z", "U.Vector3(1, 2).z" }, { "Vector3 * 2", "(U.Vector3(1, 2, 3) * 2).x" }, { "2 * Vector3", "(2 * U.Vector3(1, 2, 3)).x" },
        { "Vector2 ==", "U.Vector2(1, 2) == U.Vector2(1, 2)" }, { "Vector2 * Vector2", "(U.Vector2(1, 2) * U.Vector2(3, 4)).y" }, { "Color ==", "U.Color(1, 0, 0) == U.Color(1, 0, 0)" }, { "Color(1, 0, 0).a", "U.Color(1, 0, 0).a" },
        { "Color * 0.5", "(U.Color(1, 0, 0) * 0.5).r" }, { "Color as text", "tostring(U.Color(1, 0, 0)):match('^[^:]*')" }, { "Vector3Int ==", "U.Vector3Int(1, 2, 3) == U.Vector3Int(1, 2, 3)" },
        { "Rect.Contains(Vector2)", "U.Rect(0, 0, 2, 2):Contains(U.Vector2(1, 1))" },
    };

    public static void Run()
    {
        using (var env = new LuaEnv())
        {
            Use(new Shape.Derived(), new Shape.Explicit());
            env.Global.Set("d", new Shape.Derived());
            env.Global.Set("named", new Shape.Explicit());
            env.Global.Set("more", new Shape.MoreDerived());
            env.Global.Set("ids", new[] { new Shape.Id { N = 3 }, new Shape.Id { N = 3 } });
            env.Global.Set("cells", new[] { new Shape.Cell { X = 3 }, new Shape.Cell { X = 3 } });
            env.Global.Set("refs", new[] { new Shape.Ref { X = 3 }, new Shape.Ref { X = 3 } });
            env.Global.Set("marks", Shape.Marks.A | Shape.Marks.B);
            env.Global.Set("told", new Shape.Told());
            env.Global.Set("numbers", new List<int> { 5, 6 });
            env.Global.Set("names", new Dictionary<int, string> { { 5, "five" } });
            env.Global.Set("ranges", typeof(UnityEngine.Random).GetMethods().Count(m => m.Name == "Range"));
            env.DoString("S, U = CS.Shape, CS.UnityEngine");
            // What C# itself gives cannot be asked here: it would keep the member.
            for (int i = 0; i < Rows.GetLength(0); i++)
            {
                object[] r = env.DoString("local ok, v = pcall(function() return " + Rows[i, 1] + @" end)
                    if ok then return (math.type(v) or type(v)) .. ' ' .. tostring(v) end
                    return 'ERROR ' .. tostring(v):gsub('\n.*', ''):sub(1, 150)", "row");
                Console.WriteLine("ROW " + Rows[i, 0] + "|" + r[0]);
            }
        }
    }
}
