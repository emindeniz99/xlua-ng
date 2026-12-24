// Repro: (runtime, not the generator) a class with a function pointer field cannot be loaded without generated bindings
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh refl latest docs/research/2026-12-24-independent-review/generator/repro/side/reflection_function_pointer_member.cs
//
// Observed: "c# exception in xlua.import_type: System.ArgumentNullException". With [LuaCallCSharp] on the class the generated wrapper works.
// Expected: 1.
using XLua;
// No generated bindings (compile without the analyzer).
public unsafe class Exo { public int X = 1; public delegate*<int, int> Fp; }
public static class Fixture { public static void Run(LuaEnv env) { Host.Lua(env, "return CS.Exo().X"); } }
