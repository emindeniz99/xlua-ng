using System;
using XLua;
public static class Probe
{
    public static int Main(string[] args)
    {
        var env = new LuaEnv();
        string code = System.IO.File.ReadAllText(args[0]);
        try { env.DoString(code, "probe"); }
        catch (Exception e) { Console.WriteLine("EXC " + e.Message); return 1; }
        return 0;
    }
}
