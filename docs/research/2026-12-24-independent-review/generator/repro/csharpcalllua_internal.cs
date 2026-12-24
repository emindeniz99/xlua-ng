// Repro: internal [CSharpCallLua] interface and delegate get no bridge and no diagnostic
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/csharpcalllua_internal.cs   (then gcm and refl)
//
// Observed: plain and gcm: "InvalidCastException: This type must add to CSharpCallLua: IReloadInternal" and the same for InternalDel; the public interface prints 8. No generator diagnostic. refl on .NET: TypeLoadException / MethodAccessException from CodeEmit (CoreCLR checks access; Mono does not).
// Expected: 8 for all three.
using System; using XLua;
[CSharpCallLua] internal interface IReloadInternal { int Twice(int x); }
[CSharpCallLua] internal delegate int InternalDel(int x);
[CSharpCallLua] public interface IPublic { int Twice(int x); }
public static class Fixture {
  static void T(string name, Func<string> f) { try { Console.WriteLine(name + ": " + f()); } catch (Exception e) { Console.WriteLine(name + ": EX " + e.GetType().Name + ": " + e.Message.Split((char)10)[0]); } }
  public static void Run(LuaEnv env) {
  env.DoString("tbl = { Twice = function(self, x) return x * 2 end } function twice(x) return x * 2 end");
  T("internal interface", () => "" + env.Global.Get<IReloadInternal>("tbl").Twice(4));
  T("internal delegate", () => "" + env.Global.Get<InternalDel>("twice")(4));
  T("public interface", () => "" + env.Global.Get<IPublic>("tbl").Twice(4));
} }
