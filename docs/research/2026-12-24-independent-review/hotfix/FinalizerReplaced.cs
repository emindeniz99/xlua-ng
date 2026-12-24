// A Finalize patch replaces the finalizer and the base class finalizers, although the guide says
// "The Lua patch runs before the original finalizer logic, which then continues"
// (Assets/XLua/Doc/Hotfix_EN.md, "Finalizers").
//
// From the repository root:
//   python3 docs/research/2026-12-24-independent-review/hotfix/repro.py --plugin <libxlua.so> --out <scratch> docs/research/2026-12-24-independent-review/hotfix/FinalizerReplaced.cs
// Observed:  not patched: derived 1 base 1
//            patched:     derived 0 base 0 lua 1
// Expected:  patched:     derived 1 base 1 lua 1
// The base finalizer is where a native handle is usually released, so a Finalize patch leaks it.
using System;
using XLua;

public class FinBase { public static int Ran; ~FinBase() { Ran++; } }

[Hotfix]
public class FinDerived : FinBase { public static int Ran2, Lua; ~FinDerived() { Ran2++; } }

public static class Program
{
    static void Make() { new FinDerived(); }
    static string Run()
    {
        FinBase.Ran = FinDerived.Ran2 = FinDerived.Lua = 0;
        Make();
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        return "derived " + FinDerived.Ran2 + " base " + FinBase.Ran + " lua " + FinDerived.Lua;
    }
    public static int Main()
    {
        var env = new LuaEnv();
        Console.WriteLine("not patched: " + Run());
        env.DoString("xlua.hotfix(CS.FinDerived, 'Finalize', function(self) CS.FinDerived.Lua = CS.FinDerived.Lua + 1 end)");
        Console.WriteLine("patched:     " + Run());
        return 0;
    }
}
