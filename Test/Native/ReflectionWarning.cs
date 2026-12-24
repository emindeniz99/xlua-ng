// The program of reflection_warning.py: which types without generated bindings get the line about reflection.
using System;
using XLua;

[assembly: ReflectionUse(typeof(MeantByAssembly))]

public class MeantByAssembly { public static int One = 1; }
[ReflectionUse] public class Meant { public static int One = 1; }
[ReflectionUse] public class Outer { public class Inner { public static int One = 1; } }
public enum Kind { One = 1 }
public class Plain { public static int One = 1; }
public class Second { public static int One = 1; }
[LuaCallCSharp] public class Marked { public static int One = 1; }

static class ReflectionWarning
{
    static void Main(string[] names)
    {
        using (var env = new LuaEnv())
        {
            foreach (string name in names)
            {
                Console.WriteLine("USE " + name);
                env.DoString("assert(CS." + name + ".One)");
            }
        }
        Console.WriteLine("DONE");
    }
}
