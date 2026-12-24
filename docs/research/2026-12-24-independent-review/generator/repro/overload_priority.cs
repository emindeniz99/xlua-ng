// Repro: [OverloadResolutionPriority] (C# 13) sends the wrapper to another overload
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/overload_priority.cs   (then refl)
//
// Observed: plain and gcm print "object": the wrapper matched Send(string) and its call compiles to Send(object). refl prints "string".
// Expected: the overload the wrapper matched.
using XLua; using System.Runtime.CompilerServices;
[LuaCallCSharp] public class Api {
  [OverloadResolutionPriority(1)] public string Send(object o) { return "object"; }
  public string Send(string s) { return "string"; }
}
public static class Fixture { public static void Run(LuaEnv env) { Host.Lua(env, "return CS.Api():Send('x')"); } }
