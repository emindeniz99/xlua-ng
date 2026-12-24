// The base proxy (<>xLuaBaseProxy_*) of an override whose base class chain is generic calls the
// wrong instantiation of the base method.
//
// From the repository root:
//   python3 docs/research/2026-12-24-independent-review/hotfix/repro.py --plugin <libxlua.so> --out <scratch> docs/research/2026-12-24-independent-review/hotfix/BaseProxyGeneric.cs --dotnet
//   python3 docs/research/2026-12-24-independent-review/hotfix/repro.py --plugin <libxlua.so> --out <scratch> docs/research/2026-12-24-independent-review/hotfix/BaseProxyGeneric.cs --dotnet --args crash
//
// Case 1 (no argument): class Mid<T> : Base<string>; class Leaf : Mid<int>.
//   Expected "lua+Base<String>". Observed "lua+Base<Int32>" on Mono 6.8 and on .NET 10: the proxy calls
//   Base<int>::Who on an object that is a Base<string> (type confusion; a method that reads a field of
//   type X would read it as the wrong type).
// Case 2 (--args crash): class Mid2<T, U> : Base<U>; class Leaf2 : Mid2<int, string>.
//   The proxy calls Base<int, string>::Who, a type with two arguments for one parameter.
//   Observed on Mono 6.8: the runtime aborts (SIGABRT):
//     * Assertion at metadata.c:3504, condition `mono_class_get_generic_container (container_class)->type_argc == inst->type_argc' not met
//   Observed on .NET 10: an exception from the base call instead of "lua+Base<String>".
using System;
using XLua;

public class Base<X> { public virtual string Who() { return "Base<" + typeof(X).Name + ">"; } }
public class Mid<T> : Base<string> { }
public class Mid2<T, U> : Base<U> { }

[Hotfix]
public class Leaf : Mid<int> { public override string Who() { return "Leaf"; } }
[Hotfix]
public class Leaf2 : Mid2<int, string> { public override string Who() { return "Leaf2"; } }

public static class Program
{
    public static int Main(string[] args)
    {
        var env = new LuaEnv();
        string type = args.Length > 0 ? "Leaf2" : "Leaf";
        env.DoString("xlua.hotfix(CS." + type + ", 'Who', function(self) return 'lua+' .. base(self):Who() end)");
        try
        {
            Console.WriteLine(type + ".Who() = " + (args.Length > 0 ? new Leaf2().Who() : new Leaf().Who()) + "   (expected lua+Base<String>)");
        }
        catch (Exception e) { Console.WriteLine(type + ".Who() threw " + e.GetType().Name + ": " + e.Message.Split('\n')[0]); }
        return 0;
    }
}
