// Repro: a [GCOptimize] struct without public fields gives CS0219 in generated code
//
//   COMPILE_ONLY=1 XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/gcoptimize_fieldless_warnaserror.cs -warnaserror
//
// Observed: error CS0219 in XLua.PackUnpack.g.cs: The variable '__xlua_set' is assigned but its value is never used. Without -warnaserror it is a warning in generated code.
// Expected: generated code compiles without warnings.
using XLua;
[GCOptimize] public struct Marker { }
[LuaCallCSharp] public class Use { public Marker M(Marker m) { return m; } }
public static class Fixture { public static void Run(LuaEnv env) { } }
