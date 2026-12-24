// Repro: extension methods are lost when their target type is listed again in an assembly that references its wrapper (XLSG008)
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/ext_other_assembly.cs
//
// Observed: plain and gcm: info XLSG008 only, then "attempt to call a nil value (method 'Thrice')". Delete the [assembly: LuaCallCSharp(typeof(Lib.Shared))] line below and it prints 3.
// Expected: 3, or a warning that names the lost methods.
using XLua;
[assembly: LuaCallCSharp(typeof(Lib.Shared))]
[LuaCallCSharp] public static class SharedExt { public static int Thrice(this Lib.Shared s) { return s.X * 3; } }
public static class Fixture { public static void Run(LuaEnv env) { Host.Lua(env, "return try(function() return CS.Lib.Shared():Thrice() end)"); } }
