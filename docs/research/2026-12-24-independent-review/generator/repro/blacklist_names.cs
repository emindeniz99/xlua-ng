// Repro: BlackList by name of an operator or a method with parameters
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/blacklist_names.cs
//
// Observed: warning XLSG003 "BlackList names 'op_Addition', which matches no member of 'V'" (the same for 'Pick'); both members stay bound: prints 2 and 1.
// Expected: a message that says a method entry needs its parameter types.
using XLua;
[assembly: BlackList(typeof(V), "op_Addition")]
[assembly: BlackList(typeof(V), "Pick")]
[LuaCallCSharp] public class V { public int n = 1;
  public static V operator +(V a, V b) { return new V { n = a.n + b.n }; }
  public T Pick<T>(T a) where T : V { return a; } }
public static class Fixture { public static void Run(LuaEnv env) { Host.Lua(env, "local v = CS.V() return try(function() return (v + v).n end), try(function() return v:Pick(v).n end)"); } }
