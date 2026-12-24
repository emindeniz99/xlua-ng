// What a user sees when the native library and the C# defines do not match.
//
// Build (from the repository root): one XLua.Mini.dll per set of defines, one libxlua per preset:
//   python3 Tools/build_tools.py --output ../mm/legacy
//   python3 Tools/build_tools.py --output ../mm/minimal --define XLUA_PRESET_MINIMAL
//   python3 Tools/build_tools.py --output ../mm/luascript --define XLUA_LUASCRIPT
//   cmake -S build -B ../nat-legacy;                     cmake --build ../nat-legacy
//   cmake -S build -B ../nat-min  -DXLUA_PRESET=minimal; cmake --build ../nat-min
//   cmake -S build -B ../nat-core -DXLUA_PRESET=core;    cmake --build ../nat-core
//   cmake -S build -B ../nat-l54  -DLUA_VERSION=5.4.9;   cmake --build ../nat-l54
//   mcs -r:../mm/<defines>/XLua.Mini.dll -out:../mm/<defines>/Mismatch.exe <this file>
// The luascript row cannot be built this way: mcs stops at LuaScript.cs with CS1644, so the
// build_tools.py line with XLUA_LUASCRIPT above fails. Build that row with the .NET SDK as
// LuaScriptProbe.cs describes (SourceBuild.csproj.txt, this file as the program,
// -p:XLuaDefines="XLUA_LUASCRIPT%3BLUASCRIPT") and run it with dotnet.
// Run each pair in its own folder: copy one libxlua.so next to Mismatch.exe, then
//   timeout 60 mono Mismatch.exe
using System;
using XLua;

public static class Mismatch
{
    static void Case(string name, Action a)
    {
        Console.WriteLine("--- " + name);
        try { a(); }
        catch (Exception e) { Console.WriteLine(e.GetType().FullName + ": " + e.Message.Split('\n')[0]); }
    }

    public static void Main()
    {
        LuaEnv env = null;
        Case("new LuaEnv", () => env = new LuaEnv());
        if (env != null)
        {
            Case("libraries", () => env.DoString(
                "print(_VERSION, 'io', io ~= nil, 'os.execute', os and os.execute ~= nil, 'loadlib', package.loadlib ~= nil, 'debug.sethook', debug and debug.sethook ~= nil)"));
            Case("socket", () => env.DoString("print('socket', pcall(require, 'socket.core'))"));
            Case("call C#", () => env.DoString("print(CS.System.Math.Max(1, 2))"));
        }
#if LUASCRIPT
        Case("new LuaScript", () => { using (var s = new LuaScript(new LuaOptions())) { s.Load("x = 1", "t"); Console.WriteLine("LuaScript ok"); } });
#endif
    }
}
