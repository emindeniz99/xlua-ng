using System; using System.IO; using System.Collections.Generic; using XLua;
namespace R {
    public class Base {
        public string M(int a) { return "Base.int"; }
        public string M(string s) { return "Base.string"; }
        public static string M(bool b) { return "Base.static.bool"; }
        protected string M(double d, double e) { return "Base.protected"; }
        [BlackList] public string M(int a, int b, int c) { return "Base.blacklisted"; }
        [Obsolete("old")] public string M(char a, char b, char c, char d) { return "Base.obsolete"; }
        [Obsolete("gone", true)] public string M(char a, char b, char c, char d, char e) { return "Base.obsolete-error"; }
        public string M<T>(List<T> l) { return "Base.generic"; }
        public string M(ref int a, int b) { a = 5; return "Base.ref"; }
        public string M(Span<int> s) { return "Base.span"; }
        public virtual string V(int a) { return "Base.V.int"; }
        public virtual string V(string a) { return "Base.V.string"; }
        public string D(int a, int b = 2) { return "Base.D.default"; }
        public string P(params int[] a) { return "Base.P.params"; }
    }
    public class Mid : Base { public new string M(string s) { return "Mid.string"; } public string M(long a, long b) { return "Mid.long2"; } }
    [LuaCallCSharp] public class Derived : Mid {
        public string M(object o) { return "Derived.object"; }
        public override string V(int a) { return "Derived.V.int"; }
        public string D(int a) { return "Derived.D"; }
        public string P(int a) { return "Derived.P"; }
    }
    public class Leaf : Derived { public override string V(string a) { return "Leaf.V.string"; } }
    [LuaCallCSharp] public class MyStream : MemoryStream { public override int Read(byte[] b, int o, int c) { return 7; } public override void Write(byte[] b, int o, int c) { } }
    [LuaCallCSharp] public class MyWriter : StringWriter { public override void Write(char c) { base.Write('!'); } }
    [LuaCallCSharp] public class MyList : List<int> { public new void Add(int x) { base.Add(x * 2); } public int IndexOf(string s) { return -5; } }
    [LuaCallCSharp] public class MyEx : Exception { public override string ToString() { return "myex"; } public bool Equals(MyEx o) { return true; } }
    [LuaCallCSharp] public static class Make { public static Derived Leaf() { return new Leaf(); } }
}
public static class Fixture { public static void Run(LuaEnv env) {
  string[] cases = {
    "local d = CS.R.Derived() return d:M(5)",
    "local d = CS.R.Derived() return d:M('s')",
    "local d = CS.R.Derived() return d:M(true)",
    "return try(function() return CS.R.Derived.M(true) end)",
    "local d = CS.R.Derived() return d:M({})",
    "local d = CS.R.Derived() return try(function() return d:M(1.5, 2.5) end)",
    "local d = CS.R.Derived() return try(function() return d:M(1, 2, 3) end)",
    "local d = CS.R.Derived() return try(function() return d:M(1, 2) end)",
    "local d = CS.R.Derived() return try(function() return d:M(65, 66, 67, 68) end)",
    "local d = CS.R.Derived() return try(function() return d:M(65, 66, 67, 68, 69) end)",
    "local d = CS.R.Derived() return d:V(1), d:V('x')",
    "local d = CS.R.Make.Leaf() return d:V(1), d:V('x')",
    "local d = CS.R.Derived() return d:D(1), try(function() return d:D(1, 2) end)",
    "local d = CS.R.Derived() return d:P(1), try(function() return d:P(1, 2, 3) end), try(function() return d:P() end)",
    "local s = CS.R.MyStream() return try(function() return s:Read(CS.System.Array.CreateInstance(typeof(CS.System.Byte), 4), 0, 4) end), try(function() s:WriteByte(1) return s.Length end)",
    "local w = CS.R.MyWriter() w:Write('abc') w:Write(12) w:Write(true) return w:ToString()",
    "local l = CS.R.MyList() l:Add(3) return l[0], l:IndexOf(6), l:IndexOf('x'), l.Count",
    "local e = CS.R.MyEx() return e:ToString(), e:Equals(e), e:Equals(1)",
  };
  foreach (var c in cases) { Host.P(c.Substring(c.IndexOf("return"))); Host.Lua(env, c); }
} }
