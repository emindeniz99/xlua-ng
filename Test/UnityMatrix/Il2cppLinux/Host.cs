// The program that il2cpp_linux.py runs instead of a player: no engine, so Icalls.c answers the engine
// calls that xLua and the suite make, and the log goes to the console.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;

static class Host
{
    [DllImport("xlua_host")]
    static extern void xlua_host_register(string streamingAssets, string data);

    class ConsoleLog : ILogHandler
    {
        public void LogFormat(LogType logType, UnityEngine.Object context, string format, params object[] args)
        {
            Console.WriteLine((logType == LogType.Log ? "" : logType.ToString() + ": ") + string.Format(format, args));
        }

        public void LogException(Exception exception, UnityEngine.Object context)
        {
            Console.WriteLine("Exception: " + exception);
        }
    }

    static int Main(string[] args)
    {
        xlua_host_register(args[0], args[1]);
        Debug.unityLogger.logHandler = new ConsoleLog();
        // What the engine does with [RuntimeInitializeOnLoadMethod].
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.GetName().Name != "XLua" && assembly.GetName().Name != "Assembly-CSharp") continue;
            foreach (var type in assembly.GetTypes())
                foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (method.IsDefined(typeof(RuntimeInitializeOnLoadMethodAttribute), false))
                    {
                        long start = System.Diagnostics.Stopwatch.GetTimestamp();
                        method.Invoke(null, null);
                        long ticks = System.Diagnostics.Stopwatch.GetTimestamp() - start;
                        Console.WriteLine("XLUA_HOST_INITIALIZE " + type.FullName + "." + method.Name + " "
                            + ticks * 1000000 / System.Diagnostics.Stopwatch.Frequency + " us");
                    }
        }
        try
        {
            Game.Run();
            Console.WriteLine("XLUA_HOST_DONE");
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine("XLUA_HOST_ERROR " + e);
            return 1;
        }
    }
}
