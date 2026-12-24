// Repro: an ordinary method named op_Addition with one parameter stops the generator
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/op_named_method_crash.cs
//
// Observed: warning CS8785, IndexOutOfRangeException in Wrappers.Operator. The assembly gets no bindings at all and the build still passes (the fixture then runs through emitted wrappers).
// Expected: the method is bound as a method, or left out with XLSG004.
using XLua;
// An ordinary one-parameter method whose name is that of a binary operator method.
[LuaCallCSharp] public class Money { public int v; public int op_Addition(int a) { return v + a; } }
[LuaCallCSharp] public class Other { public int X = 1; }
public static class Fixture { public static void Run(LuaEnv env) { Host.Lua(env, "return CS.Other().X"); } }
