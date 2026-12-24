// Three smaller surprises of patched constructors and `params` methods.
//
// From the repository root:
//   python3 docs/research/2026-12-24-independent-review/hotfix/repro.py --plugin <libxlua.so> --out <scratch> docs/research/2026-12-24-independent-review/hotfix/CtorAndParams.cs
// Observed:
//   1. out argument of a patched constructor: 0      (expected 7: the patch "runs after the original
//      constructor logic; it does not replace that logic", but its missing results overwrite `out`/`ref`)
//   2. constructor patch calls for new Chain(): 2    (expected 1: Chain() : this(1) runs the patch in both)
//   3. Inline Sum(null): NullReferenceException      (expected 500 as in the default mode, or -1 as unpatched)
//      default mode Sum(null): 500
using System;
using XLua;

[Hotfix]
public class WithOut
{
    public WithOut(out int o) { o = 7; }
}

[Hotfix]
public class Chain
{
    public static int Calls;
    public Chain() : this(1) { }
    public Chain(int v) { }
}

[Hotfix(HotfixFlag.Inline)]
public class InlineParams
{
    public int Sum(params int[] a) { return a == null ? -1 : a.Length; }
}

[Hotfix]
public class PlainParams
{
    public int Sum(params int[] a) { return a == null ? -1 : a.Length; }
}

public static class Program
{
    static void T(string name, Func<object> f)
    {
        try { Console.WriteLine(name + ": " + f()); }
        catch (Exception e) { Console.WriteLine(name + ": " + e.GetType().Name); }
    }
    public static int Main()
    {
        var env = new LuaEnv();
        env.DoString(@"
            xlua.hotfix(CS.WithOut, '.ctor', function(self) end)
            xlua.hotfix(CS.Chain, '.ctor', function(self) CS.Chain.Calls = CS.Chain.Calls + 1 end)
            xlua.hotfix(CS.InlineParams, 'Sum', function(self, ...) return select('#', ...) + 500 end)
            xlua.hotfix(CS.PlainParams, 'Sum', function(self, ...) return select('#', ...) + 500 end)");
        T("1. out argument of a patched constructor", () => { int o; new WithOut(out o); return o; });
        T("2. constructor patch calls for new Chain()", () => { new Chain(); return Chain.Calls; });
        T("3. Inline Sum(null)", () => new InlineParams().Sum(null));
        T("   default mode Sum(null)", () => new PlainParams().Sum(null));
        return 0;
    }
}
