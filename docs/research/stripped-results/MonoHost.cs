// Runs Game.Run of an Assembly-CSharp.dll that il2cpp_linux.py compiled, on Mono: the same assemblies, not stripped.
using System;
using System.Linq;
using System.Reflection;

static class MonoHost
{
    static void Main()
    {
        foreach (var name in new[] { "XLua", "Assembly-CSharp" })
            foreach (var method in Assembly.Load(name).GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)))
                if (method.GetCustomAttributes(false).Any(a => a.GetType().Name == "RuntimeInitializeOnLoadMethodAttribute")) method.Invoke(null, null);
        Assembly.Load("Assembly-CSharp").GetType("Game").GetMethod("Run").Invoke(null, null);
    }
}
