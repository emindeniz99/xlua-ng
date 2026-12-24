// xlua.hotfix calls that do nothing and report nothing.
//
// From the repository root:
//   python3 docs/research/2026-12-24-independent-review/hotfix/repro.py --plugin <libxlua.so> --out <scratch> docs/research/2026-12-24-independent-review/hotfix/SilentPatchCalls.cs
// Observed:
//   1. IntKey type, unknown method name: no error      (a field-mode type says "xlua.access, no field __Hotfix0_NoSuchMethod")
//   2. patch with a string instead of a function: no error, F(1) = 1   (the earlier patch, which returned 7, is removed)
//   3. explicit implementation of a generic interface: xlua.access, no field __Hotfix0_IGen<System.Int32>.G
//      (the injector skips every method whose name has a '<', so it cannot be patched; the non-generic
//      explicit implementation 'IPlain.P' can)
using System;
using XLua;

[Hotfix(HotfixFlag.IntKey)]
public class Keyed { public int F(int x) { return x; } }

[Hotfix]
public class Plain { public int F(int x) { return x; } }

public interface IPlain { int P(int x); }
public interface IGen<T> { T G(T x); }
[Hotfix]
public class Impl : IPlain, IGen<int>
{
    int IPlain.P(int x) { return x; }
    int IGen<int>.G(int x) { return x; }
}

public static class Program
{
    static string Lua(LuaEnv env, string s)
    {
        try { env.DoString(s); return "no error"; } catch (Exception e) { return e.Message.Split('\n')[0]; }
    }
    public static int Main()
    {
        var env = new LuaEnv();
        env.AddLoader((ref string p) => p == "hotfix_id_map" ? System.IO.File.ReadAllBytes("hotfix_id_map.lua") : null);
        env.DoString("require('xlua.util').auto_id_map()");
        Console.WriteLine("1. IntKey type, unknown method name: " + Lua(env, "xlua.hotfix(CS.Keyed, 'NoSuchMethod', function() end)"));
        Console.WriteLine("   field-mode type, unknown method name: " + Lua(env, "xlua.hotfix(CS.Plain, 'NoSuchMethod', function() end)"));
        env.DoString("xlua.hotfix(CS.Plain, 'F', function(self, x) return 7 end)");
        Console.WriteLine("2. patch with a string instead of a function: " + Lua(env, "xlua.hotfix(CS.Plain, 'F', 'oops')") + ", F(1) = " + new Plain().F(1));
        Console.WriteLine("3. explicit implementation of a generic interface: " + Lua(env, "xlua.hotfix(CS.Impl, 'IGen<System.Int32>.G', function(self, x) return 0 end)"));
        Console.WriteLine("   explicit implementation of a plain interface: " + Lua(env, "xlua.hotfix(CS.Impl, 'IPlain.P', function(self, x) return 0 end)"));
        return 0;
    }
}
