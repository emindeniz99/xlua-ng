// The examples of the package that need no engine object, for il2cpp_linux.py --main Il2cppLinux/Examples.cs with the
// examples' files and their XLuaConfig.cs as more --main and --keep-game, as the scenes of a game keep the methods that the engine calls. The engine would create the components; here Start and Update are called.
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;

static class Game
{
    class Counter : ILogHandler
    {
        public ILogHandler next;
        public int errors, lines;

        public void LogFormat(LogType logType, UnityEngine.Object context, string format, params object[] args)
        {
            lines++;
            if (logType == LogType.Error || logType == LogType.Exception || logType == LogType.Assert) errors++;
            next.LogFormat(logType, context, format, args);
        }

        public void LogException(Exception exception, UnityEngine.Object context)
        {
            errors++;
            next.LogException(exception, context);
        }
    }

    public static void Run()
    {
        var log = new Counter { next = Debug.unityLogger.logHandler };
        Debug.unityLogger.logHandler = log;
        int failed = 0;
        Type[] examples =
        {
            typeof(XLuaTest.Helloworld), typeof(XLuaTest.InvokeLua), typeof(XLuaTest.NoGc), typeof(XLuaTest.RawObjectTest),
            typeof(XLuaTest.ReImplementInLua),
        };
        foreach (Type example in examples)
        {
            log.errors = log.lines = 0;
            string error = null;
            try
            {
                object component = Activator.CreateInstance(example);
                // A component without a native object is a destroyed one, which is null for Lua.
                typeof(UnityEngine.Object).GetField("m_CachedPtr", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(component, Marshal.AllocHGlobal(64));
                Call(component, "Start");
                for (int i = 0; i < 100; i++) Call(component, "Update");
            }
            catch (Exception e)
            {
                error = (e.InnerException ?? e).ToString();
            }
            bool ok = error == null && log.errors == 0;
            if (!ok) failed++;
            Console.WriteLine("XLUA_EXAMPLE {0}: {1}, {2} log lines{3}", ok ? "ok" : "FAIL", example.Name, log.lines, error == null ? "" : ": " + error);
        }
        if (failed > 0) throw new Exception(failed + " examples failed");
    }

    static void Call(object component, string name)
    {
        component.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Invoke(component, null);
    }
}
