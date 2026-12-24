// Repro: typeof(System.UIntPtr) in [assembly: LuaCallCSharp] (class library with numeric IntPtr, .NET 7 and later)
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain 9 docs/research/2026-12-24-independent-review/generator/repro/uintptr_type.cs
//
// Observed: error CS0034 in W_System_UIntPtr_*.g.cs: Operator '+' (and '-') is ambiguous on operands of type 'nuint' and 'int'.
// Expected: compiles.
using XLua;
[assembly: LuaCallCSharp(typeof(System.UIntPtr))]
public static class Fixture { public static void Run(LuaEnv env) { } }
