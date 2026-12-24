// Every type that LuaScript converts, in both directions, for il2cpp_linux.py --define XLUA_LUASCRIPT --main.
// IL2CPP before Unity 2022.1 uses other code for this than every other runtime (Core/LuaConversions2021.cs).
using System;
using System.Text;
using XLua;

static class Game
{
    static int failures;

    static void Check(string what, object actual, object expected)
    {
        bool ok = Equals(actual, expected);
        if (!ok) failures++;
        Console.WriteLine("XLUA_LUASCRIPT_TYPE {0}: {1}: {2}", ok ? "ok" : "FAIL", what, actual ?? "null");
    }

    static string Error(Action action)
    {
        try { action(); }
        catch (Exception e) { return e.GetType().Name; }
        return "none";
    }

    static void Echo<T>(LuaScript lua, string name, string literal, Func<T, object> show)
    {
        lua.Register<T, T>("host_" + name, v => v);
        lua.Load("function same_" + name + "() return " + literal + " end function through_" + name + "() return host_" + name + "(" + literal + ") end", "types");
        object expected = show(lua.Call<T>("same_" + name));
        Check("Call<" + typeof(T).Name + ">", expected != null, true);
        Check("Register<" + typeof(T).Name + ">", show(lua.Call<T>("through_" + name)), expected);
    }

    public static void Run()
    {
        using (var lua = new LuaScript())
        {
            lua.Load("t = { x = 7 } function f(a) return a end", "types");
            Echo<long>(lua, "long", "9007199254740993", v => v == 9007199254740993 ? (object)v : null);
            Echo<int>(lua, "int", "-5", v => v == -5 ? (object)v : null);
            Echo<double>(lua, "double", "1.5", v => v == 1.5 ? (object)v : null);
            Echo<float>(lua, "float", "0.25", v => v == 0.25f ? (object)v : null);
            Echo<bool>(lua, "bool", "true", v => v ? (object)v : null);
            Echo<string>(lua, "string", "'h\\u{e9}'", v => v == "h\u00e9" ? v : null);
            Echo<byte[]>(lua, "bytes", "'a\\0b'", v => v.Length == 3 ? Encoding.ASCII.GetString(v) : null);
            Echo<LuaValue>(lua, "value", "'text'", v => v.AsString());
            Echo<LuaTableRef>(lua, "table", "t", v => { using (v) return v.Get<long>("x"); });
            Echo<LuaFunctionRef>(lua, "function", "f", v => { using (v) return v.Call<long>(3); });
            Check("a null string", lua.Call<string>("f"), null);
            Check("two results", lua.Load<long>("function two() return 1, 'b' end return 4", "types"), 4L);
            Check("a tuple", lua.Call<long, string>("two", default(ReadOnlySpan<LuaValue>)), new ValueTuple<long, string>(1, "b"));
            lua.Load("function handles() return t, 'no number' end", "types");
            Check("a tuple that fails", Error(() => lua.Call<LuaTableRef, long>("handles", default(ReadOnlySpan<LuaValue>))), "LuaTypeException");
            Check("another result type", Error(() => lua.Call<DateTime>("f")), "NotSupportedException");
            Check("another argument type", Error(() => lua.Register<DateTime>("date", d => { })), "NotSupportedException");
            Check("handles left", lua.LiveHandles, 0);
        }
        if (failures > 0) throw new Exception(failures + " checks failed");
    }
}
