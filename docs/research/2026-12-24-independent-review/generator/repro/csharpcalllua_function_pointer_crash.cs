// Repro: the only [CSharpCallLua] type takes a function pointer: new LuaEnv() ends the process
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/csharpcalllua_function_pointer_crash.cs
//
// Observed: info XLSG004 (no bridge), then "Unhandled exception. System.ArgumentNullException" under XLua.CodeEmit.defineImplementMethod from the LuaEnv constructor, exit 134.
// Expected: "LuaEnv created".
using XLua;
[CSharpCallLua] public unsafe delegate void TakesFp(delegate*<int, int> f);
public static class Fixture { public static void Run(LuaEnv env) { System.Console.WriteLine("LuaEnv created"); } }
