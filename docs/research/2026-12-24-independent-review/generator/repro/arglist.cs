// Repro: a method with __arglist
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain 9 docs/research/2026-12-24-independent-review/generator/repro/arglist.cs
//
// Observed: error CS7036 in W_Log_*.g.cs: no argument given for the required parameter '__arglist'.
// Expected: compiles; the method is left out with XLSG004.
using XLua;
[LuaCallCSharp] public class Log { public int Count; public void Write(string format, __arglist) { Count++; } }
public static class Fixture { public static void Run(LuaEnv env) { Host.Lua(env, "return CS.Log().Count"); } }
