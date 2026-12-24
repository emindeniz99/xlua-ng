// The program of beginner_errors.py: the first call into a native library that is
// missing, damaged or of another version, from LuaEnv and from LuaScript. A
// second attempt must fail the same way. Prints every exception on one line.
using System;
using XLua;

static class BeginnerErrors
{
    static void Try(string name, Action action)
    {
        try
        {
            action();
            Console.WriteLine(name + "|ok");
        }
        catch (Exception e)
        {
            Console.WriteLine(name + "|" + e.GetType().Name + "|" + (e.InnerException == null ? "none" : e.InnerException.GetType().Name)
                + "|" + e.Message.Replace("\r", "").Replace("\n", " "));
        }
    }

    static void Main()
    {
        for (int i = 0; i < 2; i++)
        {
            Try("LuaEnv", () => new LuaEnv().Dispose());
            Try("LuaEnv(LuaOptions)", () => new LuaEnv(new LuaOptions()).Dispose());
#if XLUA_LUASCRIPT
            Try("LuaScript", () => new LuaScript().Dispose());
#endif
        }
        Console.WriteLine("XLUA_BEGINNER_ERRORS_DONE");
    }
}
