// Methods that go through the injector's generic path (HotfixFlag.Inline, any method of a generic
// type, any generic method, any method with a non-public struct in its signature) get calls to
// DelegateBridge.InParam<T> / InvokeSessionEndWithResult<T> with a T that cannot be a generic
// argument: a ref struct (Span<T> is one), a by-reference return type, or `void modreq(IsExternalInit)`
// (see InitAccessor.cs). The method then throws every time it is called, patched or not.
//
// From the repository root:
//   python3 docs/research/2026-12-24-independent-review/hotfix/repro.py --plugin <libxlua.so> --out <scratch> docs/research/2026-12-24-independent-review/hotfix/InlineUnsupportedTypes.cs --dotnet
// Observed (nothing is patched in this fixture):
//   Mono 6.8:  TakeRefStruct: BadImageFormatException: MVAR 0 cannot be expanded with type 0x11
//              RefReturn: 0   (Mono compiles it; a patched call fails with NullReferenceException)
//              GenericBox.Count: BadImageFormatException ...
//   .NET 10:   TakeRefStruct: VerificationException: Method XLua.DelegateBridge.InParam: type argument 'RS' violates the constraint of type parameter 'T'.
//              RefReturn: BadImageFormatException
//              GenericBox.Count: VerificationException ...
// Expected: 5, 0 and 5, as without injection (add --no-inject to see).
using System;
using XLua;

public ref struct RS { public int X; }

[Hotfix(HotfixFlag.Inline)]
public class InlineType
{
    int[] arr = new int[4];
    public int TakeRefStruct(RS r) { return r.X; }
    public ref int RefReturn(int i) { return ref arr[i]; }
}

// No Inline flag: a generic type always takes the same path.
[Hotfix]
public class GenericBox<T>
{
    public int Count(RS r) { return r.X; }
}

public static class Program
{
    static void T(string name, Func<object> f)
    {
        try { Console.WriteLine(name + ": " + f()); }
        catch (Exception e) { Console.WriteLine(name + ": " + e.GetType().Name + ": " + e.Message.Split('\n')[0]); }
    }
    public static int Main()
    {
        var env = new LuaEnv();
        var m = new InlineType();
        T("TakeRefStruct", () => m.TakeRefStruct(new RS { X = 5 }));
        T("RefReturn", () => m.RefReturn(1));
        T("GenericBox.Count", () => new GenericBox<int>().Count(new RS { X = 5 }));
        return 0;
    }
}
