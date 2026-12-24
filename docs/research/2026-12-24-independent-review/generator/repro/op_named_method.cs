// Repro: an ordinary static method named op_Addition is written as the + operator
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/op_named_method.cs
//
// Observed: error CS0019 in W_Vec_*.g.cs: Operator '+' cannot be applied to operands of type 'Vec' and 'Vec'.
// Expected: compiles; CS.Vec.op_Addition is a static method.
using XLua;
// An ordinary method whose name is that of an operator method.
[LuaCallCSharp] public class Vec { public int v; public static Vec op_Addition(Vec a, Vec b) { return a; } }
public static class Fixture { public static void Run(LuaEnv env) { Host.Lua(env, "return CS.Vec.op_Addition(CS.Vec(), CS.Vec()) ~= nil"); } }
