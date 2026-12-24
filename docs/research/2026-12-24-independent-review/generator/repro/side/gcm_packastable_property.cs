// Repro: (runtime, not the generator) a property read on a PackAsTable table differs between the plain and the GEN_CODE_MINIMIZE runtime
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh gcm latest docs/research/2026-12-24-independent-review/generator/repro/side/gcm_packastable_property.cs   (then plain)
//
// Observed: gcm: "TargetException: Non-static method requires a target" for n.P. plain: 0.
// Expected: one answer in both.
using XLua;
[GCOptimize(OptimizeFlag.PackAsTable)] public struct Tab2 { public int a; public int P { get; set; } }
[GCOptimize(OptimizeFlag.PackAsTable)] public struct Tab3 { public int a; public int b; }
[LuaCallCSharp] public class Use { public Tab2 T2(Tab2 t) { return t; }  public Tab3 T3(Tab3 t) { return t; } }
public static class Fixture { public static void Run(LuaEnv env) {
  Host.Lua(env, "local n = CS.Use():T3({a=4, b=5}) return type(n), n.a, n.b");
  Host.Lua(env, "local n = CS.Use():T2({a=4, P=5}) return type(n), n.a, n.P");
} }
