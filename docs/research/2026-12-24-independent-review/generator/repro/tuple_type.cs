// Repro: a tuple type in [assembly: LuaCallCSharp]
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain 9 docs/research/2026-12-24-independent-review/generator/repro/tuple_type.cs
//
// Observed: error CS8181 in W_System_ValueTuple_2_*.g.cs: 'new' cannot be used with tuple type.
// Expected: compiles and prints 1, a.
using XLua;
[assembly: LuaCallCSharp(typeof(System.ValueTuple<int, string>))]
public static class Fixture { public static void Run(LuaEnv env) { Host.Lua(env, "local t = CS.System.ValueTuple(CS.System.Int32, CS.System.String)(1, 'a') return t.Item1, t.Item2"); } }
