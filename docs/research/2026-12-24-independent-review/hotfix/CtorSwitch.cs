// A constructor patch does not run when the constructor returns through a `switch` branch.
//
// From the repository root (optimized, as a release player is compiled):
//   python3 docs/research/2026-12-24-independent-review/hotfix/repro.py --plugin <libxlua.so> --out <scratch> docs/research/2026-12-24-independent-review/hotfix/CtorSwitch.cs --csc-arg=-optimize+
// Observed: k=0 1010, k=1 1011, k=2 0, k=3 1013, k=4 1014, k=5 1000
// Expected: k=2 gives 1000: the patch adds 1000 after every constructor, as for k=5.
// Roslyn's `switch` instruction jumps straight to `ret` for `case 2: break;`. The injector puts the
// hotfix call before each `ret` and redirects branches to it, but only branches whose operand is one
// instruction; the jump table of `switch` is an array and is left pointing at the old `ret`.
using System;
using XLua;

[Hotfix]
public class CtorSwitch
{
    public int V;
    public CtorSwitch(int k)
    {
        switch (k)
        {
            case 0: V = 10; break;
            case 1: V = 11; break;
            case 2: break;
            case 3: V = 13; break;
            case 4: V = 14; break;
        }
    }
}

public static class Program
{
    public static int Main()
    {
        var env = new LuaEnv();
        env.DoString("xlua.hotfix(CS.CtorSwitch, '.ctor', function(self, k) self.V = self.V + 1000 end)");
        for (int k = 0; k < 6; k++) Console.Write("k=" + k + " " + new CtorSwitch(k).V + (k < 5 ? ", " : "\n"));
        return 0;
    }
}
