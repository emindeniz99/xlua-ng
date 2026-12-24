// One method the source generator writes no bridge for stops the injection of the whole assembly,
// and the injector still exits with code 0.
//
// From the repository root (pick one case; without --define the fixture injects and passes):
//   python3 docs/research/2026-12-24-independent-review/hotfix/repro.py --plugin <libxlua.so> --out <scratch> docs/research/2026-12-24-independent-review/hotfix/UnsupportedSignatureAborts.cs --define REF_RETURN
//   ... --define REF_STRUCT_PARAM
//   ... --define FUNCTION_POINTER
// (InitAccessor.cs is a fourth case: an `init` accessor.)
// Observed, REF_RETURN and REF_STRUCT_PARAM:
//   Error:can not find delegate for Odd.M: its HotfixBridges has no bridge with this signature; build the assembly again with the xLua source generator.
//   exit code: 0
// Observed, FUNCTION_POINTER:
//   Error:... inject Exception! System.NullReferenceException ... at XLua.Hotfix.isNoPublic
//   exit code: 0
// and then, in every case: "Good.Twice patched: False (xlua.access, no field __Hotfix0_Twice)".
// Rebuilding does not help: the generator skips these methods on purpose
// (General/SourceGenerator/XLua.SourceGenerator/HotfixBridges.cs:124-125), the injector does not.
// Expected: the method is skipped (as pointer parameters are), the rest is injected; or a message
// that names the reason, and a non-zero exit code.
using System;
using XLua;

public ref struct RS { public int X; }

[Hotfix]
public unsafe class Odd
{
    int[] arr = new int[4];
#if REF_RETURN
    public ref int M(int i) { return ref arr[i]; }
#elif REF_STRUCT_PARAM
    public int M(RS r) { return r.X; }
#elif FUNCTION_POINTER
    public delegate*<int, int> M() { return null; }
#endif
}

[Hotfix]
public class Good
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
            env.DoString("xlua.hotfix(CS.Good, 'Twice', function(self, a) return a * 2 end)");
            Console.WriteLine("Good.Twice patched: " + (new Good().Twice(21) == 42));
        }
        catch (Exception e) { Console.WriteLine("Good.Twice patched: False (" + e.Message.Split('\n')[0] + ")"); }
        return 0;
    }
}
