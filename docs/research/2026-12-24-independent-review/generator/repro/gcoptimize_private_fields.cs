// Repro: [GCOptimize] structs lose every value that is not in a public field
//
//   XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/gcoptimize_private_fields.cs   (then gcm and refl)
//
// Observed: plain and gcm print 0, 0, 0, "1//1", 1. No diagnostic.
// Expected: 4, 4, 42, "1/9/2020", 2020, as refl prints (or XLSG010 and the boxed path).
using System; using XLua;
// [GCOptimize] structs whose state is not in public fields.
[assembly: GCOptimize(typeof(DateTime))]
[GCOptimize] public record struct Pos(float X, float Y);
[GCOptimize] public struct Auto { public float X { get; set; } public float Y { get; set; } }
[GCOptimize] public struct Half1 { public int Id; private int secret; public Half1(int id, int s) { Id = id; secret = s; } public int Secret() { return secret; } }
[GCOptimize] public struct Opt { public int Id; public int? Level; public DateTime When; }
[LuaCallCSharp] public class Use {
  public Pos MakePos() { return new Pos(1.5f, 2.5f); }  public float SumPos(Pos p) { return p.X + p.Y; }
  public Auto MakeAuto() { return new Auto { X = 1.5f, Y = 2.5f }; } public float SumAuto(Auto a) { return a.X + a.Y; }
  public Half1 MakeHalf() { return new Half1(7, 42); } public int SecretOf(Half1 h) { return h.Secret(); }
  public Opt MakeOpt() { return new Opt { Id = 1, Level = 9, When = new DateTime(2020, 1, 2) }; } public string ShowOpt(Opt o) { return o.Id + "/" + o.Level + "/" + o.When.Year; }
  public DateTime Now() { return new DateTime(2020, 1, 2); } public int YearOf(DateTime d) { return d.Year; }
}
public static class Fixture { public static void Run(LuaEnv env) {
  Host.Lua(env, "local u = CS.Use() return u:SumPos(u:MakePos()), u:SumAuto(u:MakeAuto()), u:SecretOf(u:MakeHalf()), u:ShowOpt(u:MakeOpt()), u:YearOf(u:Now())");
} }
