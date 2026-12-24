// Repro: [Hotfix] on a private nested class is an error
//
//   COMPILE_ONLY=1 XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest docs/research/2026-12-24-independent-review/generator/repro/hotfix_private_nested.cs
//
// Observed: error XLSG002: Hotfix type 'Shop.Cart' is not accessible from code generated in assembly ...; the build fails.
// Expected: a question for the owner: upstream hotfixes non-public types (HotfixFlag.IgnoreNotPublic exists to leave them out).
using XLua;
public class Shop { [Hotfix] private class Cart { public int Count() { return 1; } } }
public static class Fixture { public static void Run(LuaEnv env) { } }
