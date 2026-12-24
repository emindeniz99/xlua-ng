// Repro: [Hotfix] on a ref struct
//
//   COMPILE_ONLY=1 XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/hotfix_ref_struct.cs
//
// Observed: error CS9244 in XLua.HotfixBridges.g.cs: 'Cursor' may not be a ref struct ... 'BindingApi.PushStruct<T>'.
// Expected: compiles; the methods are left out with a diagnostic.
using XLua;
[Hotfix] public ref struct Cursor { public int pos; public int Next() { return pos++; } }
public static class Fixture { public static void Run(LuaEnv env) { } }
