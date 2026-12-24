// Repro: (runtime, not the generator) the emitted wrapper of a generic method with a `T : U` constraint ends the process
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh refl latest docs/research/2026-12-24-independent-review/generator/repro/side/emit_generic_constraint_crash.cs
//
// Observed: "Unhandled exception. System.BadImageFormatException ... at GMWrap1.E2(IntPtr L)", exit 134. The same with the generator attached, since GM has no [LuaCallCSharp].
// Expected: a Lua error, or the method left out.
using XLua;
// No generated bindings (compile without the analyzer): the emitted wrapper is used.
public class Base { }
public class Leaf : Base { }
public class GM { public string E<T, U>(T a, U b) where T : U where U : Base { return typeof(T).Name + typeof(U).Name; } }
public static class Fixture { public static void Run(LuaEnv env) { Host.Lua(env, "return try(function() return CS.GM():E(CS.Leaf(), CS.Base()) end)"); } }
