// A [Hotfix] type with a C# 9 `init` accessor (or a record) cannot be injected.
//
// From the repository root:
//   python3 docs/research/2026-12-24-independent-review/hotfix/repro.py --plugin <libxlua.so> --out <scratch> docs/research/2026-12-24-independent-review/hotfix/InitAccessor.cs
// Observed: the injector prints
//   Error:can not find delegate for Plain.set_Name: its HotfixBridges has no bridge with this signature; ...
// stops, leaves the WHOLE assembly uninjected (Other.Twice too) and exits with code 0.
// The fixture then prints "Other.Twice patched: False" and "no field __Hotfix0_Twice".
// Expected: `init` setters are injected like `set` ones (return type void).
//
// Variant: add `--define INLINE_MODE --dotnet`. Then injection "succeeds",
// but set_Name gets a call to DelegateBridge.InvokeSessionEndWithResult<void modreq(IsExternalInit)>,
// and the patched setter throws on Mono/.NET when it runs (see findings.md).
using System;
using XLua;

namespace System.Runtime.CompilerServices { public static class IsExternalInit { } }

#if INLINE_MODE
[Hotfix(HotfixFlag.Inline)]
#else
[Hotfix]
#endif
public class Plain
{
    public string Name { get; init; }
}

[Hotfix]
public class Other
{
    public int Twice(int a) { return a; }
}

public static class Program
{
    public static int Main()
    {
        var env = new LuaEnv();
        try
        {
            env.DoString("xlua.hotfix(CS.Other, 'Twice', function(self, a) return a * 2 end)");
            Console.WriteLine("Other.Twice patched: " + (new Other().Twice(21) == 42));
        }
        catch (Exception e) { Console.WriteLine("Other.Twice patched: False (" + e.Message.Split('\n')[0] + ")"); }
        try
        {
            var p = new Plain { Name = "x" };
            Console.WriteLine("init setter, NOT patched, called; Name=" + (p.Name ?? "null"));
        }
        catch (Exception e) { Console.WriteLine("init setter, NOT patched: " + e.GetType().Name + ": " + e.Message.Split('\n')[0]); }
        try
        {
            env.DoString("xlua.hotfix(CS.Plain, 'set_Name', function(self, v) print('lua set_Name', v) end)");
            var p = new Plain { Name = "x" };
            Console.WriteLine("init setter patched and called; Name=" + (p.Name ?? "null"));
        }
        catch (Exception e) { Console.WriteLine("init setter: " + e.GetType().Name + ": " + e.Message.Split('\n')[0]); }
        return 0;
    }
}
