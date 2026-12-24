// Repro: a [Conditional] method does nothing when Lua calls it
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/conditional_method.cs   (then refl)
//
// Observed: plain and gcm print 0: the compiler removes the call from the wrapper. refl prints 1.
// Expected: one answer in every mode, and a diagnostic if the call is dropped.
using XLua;
[LuaCallCSharp] public class Tracer {
  public int Calls;
  [System.Diagnostics.Conditional("TRACE_ON")] public void Trace(string s) { Calls++; }
}
public static class Fixture { public static void Run(LuaEnv env) { Host.Lua(env, "local t = CS.Tracer() t:Trace('x') return t.Calls"); } }
