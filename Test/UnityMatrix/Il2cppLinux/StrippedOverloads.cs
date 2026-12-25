using System;
using System.Collections.Generic;
using UnityEngine;
using XLua;

// The message about overloads that the linker removed, for il2cpp_linux.py --define DEVELOPMENT_BUILD
// --stripping Medium --main (below Medium the linker keeps the game's own types).
namespace Shop
{
    public class Half
    {
        [UnityEngine.Scripting.Preserve] public Half() { }
        public int Of(int a) { return a / 2; }
        [UnityEngine.Scripting.Preserve] public float Of(float a) { return a / 2; }
        public int Twice(int a) { return a * 2; }
        [UnityEngine.Scripting.Preserve] public float Twice(float a) { return a * 2; }
    }

    [ReflectionUse]
    public class Kept
    {
        public int Of(int a) { return a / 2; }
        public float Of(float a) { return a / 2; }
    }

    public class Base { [UnityEngine.Scripting.Preserve] public Base() { } [UnityEngine.Scripting.Preserve] public string Name() { return "base"; } }
    public class Hides : Base { [UnityEngine.Scripting.Preserve] public Hides() { } public new string Name() { return "hides"; } }

    public class Weapon { [UnityEngine.Scripting.Preserve] public Weapon() { } public int Hit(int a) { return a; } }
    public class Sword : Weapon { [UnityEngine.Scripting.Preserve] public Sword() { } [UnityEngine.Scripting.Preserve] public float Hit(float a) { return a / 2; } }

    public class Box<T>
    {
        [UnityEngine.Scripting.Preserve] public Box() { }
        public string Put(int a) { return "int"; }
        [UnityEngine.Scripting.Preserve] public string Put(object a) { return "object"; }
    }

    public class Made
    {
        public string With;
        public Made(int a) { With = "int"; }
        [UnityEngine.Scripting.Preserve] public Made(object a) { With = "object"; }
    }

    // Nothing is missing: a Span is not for Lua in any build, and one method has one overload.
    public class Whole
    {
        [UnityEngine.Scripting.Preserve] public Whole() { }
        [UnityEngine.Scripting.Preserve] public int Sum(int[] a) { return a.Length; }
        public int Sum(ReadOnlySpan<int> a) { return a.Length; }
        [UnityEngine.Scripting.Preserve] public int One(int a) { return a; }
        public override string ToString() { return "whole"; }
    }
}

static class Game
{
    static readonly List<string> messages = new List<string>();
    static int failures;

    // The messages of a script, "" for none; expected can end with a *.
    static void Check(LuaEnv env, string what, string script, string expected)
    {
        messages.Clear();
        string error = null;
        try { env.DoString(script); }
        catch (Exception e) { error = e.Message; }
        string got = string.Join(";", messages.ToArray());
        bool ok = error == null && (expected.EndsWith("*") ? got.StartsWith(expected.TrimEnd('*')) : got == expected);
        if (!ok) failures++;
        Console.WriteLine("XLUA_OVERLOADS {0}: {1}: {2}", ok ? "ok" : "FAIL", what, error ?? got);
    }

    class Log : ILogHandler
    {
        public ILogHandler Next;
        public void LogFormat(LogType type, UnityEngine.Object context, string format, params object[] args)
        {
            string text = string.Format(format, args);
            int at = text.IndexOf(" of its ", StringComparison.Ordinal);
            if (type == LogType.Warning && at >= 0) messages.Add(text.Substring(6, text.IndexOf(" overloads", StringComparison.Ordinal) - 6)
                + "|" + text.Substring(text.IndexOf('[')).Split(']')[0]);
            Next.LogFormat(type, context, format, args);
        }
        public void LogException(Exception exception, UnityEngine.Object context) { Next.LogException(exception, context); }
    }

    public static void Run()
    {
        Debug.unityLogger.logHandler = new Log { Next = Debug.unityLogger.logHandler };
        object[] used = { new Shop.Half(), new Shop.Kept(), new Shop.Hides(), new Shop.Box<string>(), new Shop.Made((object)1), new Shop.Whole(), new Shop.Sword() };
        using (var env = new LuaEnv())
        {
            env.Global.Set("used", used);
            env.DoString("half, kept, hides, box, made, whole, sword = used[0], used[1], used[2], used[3], used[4], used[5], used[6]");
#if XLUA_NO_STRIPPED_WARNING || !DEVELOPMENT_BUILD
            Check(env, "off", "half:Of(5) hides:Name() box:Put(1) CS.Shop.Made(1)", "");
#else
            Check(env, "a member read, not called", "local f = half.Of", "");
            Check(env, "an overload is gone", "assert(half:Of(5) == 2.5)", "Shop.Half.Of has 1 of its 2|[assembly: XLua.ReflectionUse(typeof(Shop.Half))");
            Check(env, "the same type again", "half:Of(5) half:Twice(5)", "");
            Check(env, "[ReflectionUse]", "assert(kept:Of(5) == 2)", "");
            Check(env, "the method of the base class", "assert(hides:Name() == 'base')", "Shop.Hides.Name has 0 of its 1|[assembly: XLua.ReflectionUse(typeof(Shop.Hides))");
            Check(env, "the only overload of the base class", "assert(sword:Hit(5) == 2.5)", "Shop.Weapon.Hit has 0 of its 1|[assembly: XLua.ReflectionUse(typeof(Shop.Weapon))");
            Check(env, "a generic type", "assert(box:Put(1) == 'object')", "Shop.Box<string>.Put has 1 of its 2|[assembly: XLua.ReflectionUse(typeof(Shop.Box<string>))");
            Check(env, "a constructor", "assert(CS.Shop.Made(1).With == 'object')", "Shop.Made..ctor has 1 of its 2|[assembly: XLua.ReflectionUse(typeof(Shop.Made))");
            Check(env, "nothing missing", "pcall(whole.Sum, whole, {})", "");
            Check(env, "one overload and an override", "whole:One(1) whole:ToString()", "");
            Check(env, "a type of .NET", "pcall(function() return CS.System.Convert.ToString(5) end)", "System.Convert.ToString has *");
            Check(env, "Math and Mathf", "CS.System.Math.Max(1, 2) CS.UnityEngine.Mathf.Abs(-3)", "");
#endif
        }
        if (failures > 0) throw new Exception(failures + " failed");
    }
}
