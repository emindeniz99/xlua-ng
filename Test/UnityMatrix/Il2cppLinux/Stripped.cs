using System;
using XLua;

// What xLua itself must keep when the game is stripped at High, for il2cpp_linux.py --main --stripping High. With a library of
// Lua 5.3 or later: it asks for integers, which LuaJIT does not have.
static class Game
{
    class FromTable { public int x; }
    class FromCast { public int x; }
    class FromKey { public int x; }
    class FromPath { public int x; }

    [ReflectionUse]
    public class Reflected
    {
        public static int Sum(in int a, in int b) { return a + b; }
        public static string Kind(object value) { return value.GetType().Name; }
    }

    // No C# reads items[key].
    public class Items : System.Collections.ObjectModel.KeyedCollection<int, string>
    {
        protected override int GetKeyForItem(string item) { return item.Length; }
    }

    static int failures;

    static void Check(string what, object actual, object expected)
    {
        bool ok = Equals(actual, expected);
        if (!ok) failures++;
        Console.WriteLine("XLUA_STRIPPED {0}: {1}: {2}", ok ? "ok" : "FAIL", what, actual ?? "null");
    }

    public static void Run()
    {
        using (var env = new LuaEnv())
        {
            env.DoString("t = {x = 5}; a = {t = t}; R = CS.Game.Reflected");
            var table = env.Global.Get<FromTable>("t");
            Check("Get<class>", table == null ? (object)null : table.x, 5);
            FromKey key;
            env.Global.Get("t", out key);
            Check("Get(key, out class)", key == null ? (object)null : key.x, 5);
            var path = env.Global.GetInPath<FromPath>("a.t");
            Check("GetInPath<class>", path == null ? (object)null : path.x, 5);
            var cast = env.Global.Get<LuaTable>("t").Cast<FromCast>();
            Check("Cast<class>", cast == null ? (object)null : cast.x, 5);
            Check("results of a method with in parameters", env.DoString("return select('#', R.Sum(1, 2))")[0], 1L);
            // Overloads that no C# calls (ValueTypesXml).
            Check("Math.Max of large integers", env.DoString("return CS.System.Math.Max(9007199254740993, 1)")[0], 9007199254740993L);
            Check("Mathf.Abs of an integer", env.DoString("return math.type(CS.UnityEngine.Mathf.Abs(-3))")[0], "integer");
            Check("Mathf.Max of three", env.DoString("return CS.UnityEngine.Mathf.Max(1, 2, 3)")[0], 3L);
            Check("number * Vector3", env.DoString("return (2 * CS.UnityEngine.Vector3(1, 2, 3)).y")[0], 4.0);
            var items = new Items();
            items.Add("a"); // its key is 1, its position 0
            items.Add("four");
            env.Global.Set("items", items);
            Check("the key of a KeyedCollection", env.DoString("local ok, item = pcall(function() return items[1] end) return item")[0], "a");
            foreach (var type in "Byte SByte Int16 UInt16 Int32 UInt32 Int64 UInt64 Char Float".Split(' '))
                Check("CS.XLua.Cast." + type, env.DoString("local ok, r = pcall(function() return R.Kind(CS.XLua.Cast." + type + "(65)) end) return ok and r")[0],
                    type == "Float" ? "Single" : type);
        }
        if (failures > 0) throw new Exception(failures + " checks failed");
    }
}
