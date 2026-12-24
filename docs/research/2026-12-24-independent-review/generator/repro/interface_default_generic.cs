// Repro: a generic interface method with a default body blocks the whole bridge
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/interface_default_generic.cs
//
// Observed: info XLSG004 "'IFoo': no bridge is generated: 'G' is a generic method", then InvalidCastException at Get<IFoo>.
// Expected: the bridge implements A and inherits G, which has a body.
using System; using XLua;
[CSharpCallLua] public interface IFoo { int A(int a); T G<T>(T a) => a; }
public static class Fixture { public static void Run(LuaEnv env) {
  env.DoString("foo = { A = function(self, a) return a + 1 end }");
  try { Console.WriteLine(env.Global.Get<IFoo>("foo").A(1)); } catch (Exception e) { Console.WriteLine("EX " + e.GetType().Name + ": " + e.Message.Split((char)10)[0]); }
} }
