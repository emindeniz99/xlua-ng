// Repro: a C# 14 extension operator in a [LuaCallCSharp] static class
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/extension_operator.cs
//
// Observed: error CS0019 (Operator '+' cannot be applied to 'Target' and 'Target') and CS0718 (static type as type argument) in W_Game_TargetOps_*.g.cs.
// Expected: compiles; the operator is left out with a diagnostic, or bound on Target.
using XLua;
// C# 14 extension operator in a [LuaCallCSharp] static class.
[LuaCallCSharp] public class Target { public int V = 1; }
namespace Game {
  [LuaCallCSharp] public static class TargetOps {
    extension(Target) { public static Target operator +(Target a, Target b) { return new Target { V = a.V + b.V }; } }
  }
}
public static class Fixture { public static void Run(LuaEnv env) { Host.Lua(env, "return (CS.Target() + CS.Target()).V"); } }
