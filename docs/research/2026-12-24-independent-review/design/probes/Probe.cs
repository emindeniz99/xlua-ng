// First-error probe for xlua-ng: prints the message a beginner sees for common mistakes.
//
// Build and run (from the repository root, Mono with mcs, Linux x64):
//   (cd build && ./make_linux_lua55.sh)
//   python3 Tools/build_tools.py
//   mkdir -p ../probe-out && cp Tools/XLua.Mini.dll build/plugin_lua55/Plugins/x86_64/libxlua.so ../probe-out/
//   mcs -r:Tools/XLua.Mini.dll -out:../probe-out/Probe.exe <this file>
//   (cd ../probe-out && timeout 60 mono Probe.exe)
using System;
using System.Threading;
using XLua;

namespace Game
{
    public class Player
    {
        public int Level = 1;
        public void SetLevel(int level) { Level = level; }
        public int Add(int a, int b) { return a + b; }
        public static void Boom() { throw new InvalidOperationException("boom from C#"); }
        public static string Over(int a) { return "int"; }
        public static string Over(string a) { return "string"; }
        public static void Take(Player p) { Console.WriteLine("Take " + (p == null ? "null" : "player")); }
    }
    public enum Color { Red, Green }
}

public static class Probe
{
    static LuaEnv env;

    static void Case(string name, Action a)
    {
        Console.WriteLine("=== " + name);
        try { a(); Console.WriteLine("(no exception)"); }
        catch (Exception e) { Console.WriteLine(e.GetType().FullName + ": " + e.Message); }
    }

    public static void Main()
    {
        env = new LuaEnv();
        env.AddLoader((ref string path) =>
        {
            if (path == "game.main")
            {
                path = "Assets/Lua/game/main.lua";
                return System.Text.Encoding.UTF8.GetBytes(
                    "local M = {}\nfunction M.inner(t)\n  return t.x.y\nend\nfunction M.outer()\n  return M.inner({})\nend\nreturn M\n");
            }
            return null;
        });

        Case("syntax error", () => env.DoString("local x = = 1", "mychunk"));
        Case("syntax error, default chunk name", () => env.DoString("local x = = 1"));
        Case("runtime error in a module, LuaFunction.Call", () =>
        {
            env.DoString("main = require 'game.main'");
            env.Global.GetInPath<LuaFunction>("main.outer").Call();
        });
        Case("runtime error in a module, Action delegate", () =>
        {
            env.Global.GetInPath<Action>("main.outer")();
        });
        Case("C# exception under Lua", () => env.DoString("CS.Game.Player.Boom()", "boom.lua"));
        Case("C# exception under Lua, caught by pcall", () =>
            env.DoString("local ok, e = pcall(CS.Game.Player.Boom); print('pcall:', ok, type(e), e)"));
        Case("missing static method", () => env.DoString("CS.Game.Player.NoSuch()"));
        Case("missing instance method", () => env.DoString("local p = CS.Game.Player(); p:NoSuch()"));
        Case("misspelt field write", () => env.DoString("local p = CS.Game.Player(); p.Levle = 3; print('Level is', p.Level)"));
        Case("misspelt field read", () => env.DoString("local p = CS.Game.Player(); print('Levle reads', p.Levle)"));
        Case("wrong overload / argument types", () => env.DoString("local p = CS.Game.Player(); p:Add('a', {})"));
        Case("wrong argument types, result", () => env.DoString("local p = CS.Game.Player(); print('Add(\"a\", {}) returns', p:Add('a', {}))"));
        Case("too few arguments", () => env.DoString("local p = CS.Game.Player(); print('Add() returns', p:Add())"));
        Case("no matching overload", () => env.DoString("CS.Game.Player.Over({})"));
        Case("number where an object is expected", () => env.DoString("CS.Game.Player.Take(5)"));
        Case("string where an object is expected", () => env.DoString("CS.Game.Player.Take('x')"));
        Case("dot instead of colon", () => env.DoString("local p = CS.Game.Player(); p.SetLevel(3)"));
        Case("fraction to int", () => env.DoString("local p = CS.Game.Player(); p:SetLevel(2.5)"));
        Case("CS.Some.Typo", () => env.DoString("local t = CS.Some.Typo; print('CS.Some.Typo is', t)"));
        Case("CS.Game.Playr()", () => env.DoString("local p = CS.Game.Playr()"));
        Case("CS.Game.Color.Blue (missing enum value)", () => env.DoString("print('Color.Blue is', CS.Game.Color.Blue)"));
        Case("require of a missing module", () => env.DoString("require 'no.such.module'"));
        Case("Global.Get<int> of a missing global", () => Console.WriteLine("value: " + env.Global.Get<int>("nothing")));
        Case("Global.Get<int> of a string global", () =>
        {
            env.DoString("name = 'abc'");
            Console.WriteLine("value: " + env.Global.Get<int>("name"));
        });
        Case("Global.Get<Action> of a number", () =>
        {
            env.DoString("notfunc = 5");
            Action a = env.Global.Get<Action>("notfunc");
            Console.WriteLine("delegate is " + (a == null ? "null" : "set"));
        });
        Case("use from another thread", () =>
        {
            Exception seen = null;
            var t = new Thread(() => { try { env.DoString("return 1"); } catch (Exception e) { seen = e; } });
            t.Start(); t.Join();
            if (seen != null) throw seen;
        });
        LuaTable kept = env.NewTable();
        Action alive = null;
        Case("Dispose with a live delegate", () =>
        {
            env.DoString("function tick() end");
            alive = env.Global.Get<Action>("tick");
            env.Dispose();
        });
        Case("call the delegate after a failed Dispose", () => alive());
        Case("Dispose after dropping the delegate, without GC", () => { alive = null; env.Dispose(); });
        Case("Dispose after GC", () =>
        {
            GC.Collect(); GC.WaitForPendingFinalizers();
            env.Dispose();
        });
        Case("LuaTable.Get after Dispose", () => Console.WriteLine(kept.Get<int>("a")));
        Case("DoString after Dispose", () => env.DoString("return 1"));
        Case("second Dispose", () => env.Dispose());
    }
}
