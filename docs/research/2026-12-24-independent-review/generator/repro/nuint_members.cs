// Repro: nuint (System.UIntPtr) members
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/nuint_members.cs
//
// Observed: CS.Sizes cannot be loaded at all ("No support type System.UIntPtr" in xlua.import_type) because of one const; Mem:Size(16) raises NullReferenceException in the wrapper; Mem.Cap and the delegate raise "No support type System.UIntPtr". No compile-time diagnostic. refl is the same except for the NullReferenceException.
// Expected: nuint works as nint does, or the members are left out with XLSG004 so the rest of the class loads.
using System; using XLua;
[LuaCallCSharp] public class Sizes { public const nuint Page = 4096; public int Other = 1; }
[LuaCallCSharp] public class Mem { public nuint Size(nuint n) { return n; } public nuint Cap = 8; public int Other = 1; }
[CSharpCallLua] public delegate nuint Grow(nuint n);
public static class Fixture { public static void Run(LuaEnv env) {
  Host.Lua(env, "return CS.Sizes().Other");
  Host.Lua(env, "return CS.Mem().Other");
  Host.Lua(env, "return CS.Mem():Size(16)");
  Host.Lua(env, "return CS.Mem().Cap");
  env.DoString("function grow(n) return n end");
  try { Console.WriteLine(env.Global.Get<Grow>("grow")(4)); } catch (Exception e) { Console.WriteLine("EX " + e.Message.Split('\n')[0]); }
} }
