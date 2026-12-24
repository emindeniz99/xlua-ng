// The README's OnDestroy pattern ("max = null; luaEnv.Dispose();") outside Unity:
// does Dispose succeed right after the delegate field is cleared, without a GC?
//
// Build and run (repository root, after Tools/build_tools.py and the Linux native build):
//   mkdir -p ../probe-out && cp Tools/XLua.Mini.dll build/plugin_lua55/Plugins/x86_64/libxlua.so ../probe-out/
//   mcs -r:Tools/XLua.Mini.dll -out:../probe-out/DisposeReadme.exe <this file>
//   (cd ../probe-out && timeout 60 mono DisposeReadme.exe)
using System;
using XLua;

// Without [CSharpCallLua] on the delegate, Start() throws
//   System.InvalidCastException: This type must add to CSharpCallLua: LuaMax

[CSharpCallLua]
public delegate double LuaMax(double a, double b);

public class Holder
{
    LuaEnv luaEnv;
    LuaMax max;
    public void Start()
    {
        luaEnv = new LuaEnv();
        max = luaEnv.Global.GetInPath<LuaMax>("math.max");
        Console.WriteLine(max(32, 12));
    }
    public void OnDestroy()
    {
        max = null;
        luaEnv.Dispose();
    }
}

public static class DisposeReadme
{
    public static void Main()
    {
        int failed = 0;
        for (int i = 0; i < 20; i++)
        {
            var h = new Holder();
            h.Start();
            try { h.OnDestroy(); }
            catch (Exception e) { failed++; if (failed == 1) Console.WriteLine(e.GetType().Name + ": " + e.Message); }
        }
        Console.WriteLine("Dispose failed in " + failed + " of 20 runs");
    }
}
