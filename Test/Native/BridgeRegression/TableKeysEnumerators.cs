// LuaTable.GetKeys() kept its traversal (table, key, value) on the LuaEnv's
// one Lua stack between two steps and read it back with fixed offsets. Two
// enumerators advanced in turn read each other's values, an enumerator that
// was not run to its end left its three slots on the stack for good (400000
// of them: "stack overflow"), and one advanced from Lua, a C# call per step,
// found its slots gone. Now nothing stays on the stack between two steps.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using XLua;

namespace BridgeRegression
{
    // A traversal that Lua advances: one C# call per step. (The compiler's own
    // enumerator class is private and implements IEnumerator explicitly, so
    // Lua cannot call it directly.)
    public class KeyWalker
    {
        readonly IEnumerator keys;
        public KeyWalker(LuaTable t) { keys = t.GetKeys().GetEnumerator(); }
        public bool Next() { return keys.MoveNext(); }
        public object Current { get { return keys.Current; } }
    }

    public static class TableKeysEnumerators
    {
        public static void Run()
        {
            var env = new LuaEnv();
            env.DoString("a = {a1 = 1, a2 = 2, a3 = 3}  b = {b1 = 1, b2 = 2, b3 = 3}  mixed = {10, 20, x = 1, [1.5] = 2}");
            var ta = env.Global.Get<LuaTable>("a");
            var tb = env.Global.Get<LuaTable>("b");
            int top = XLua.LuaDLL.Lua.lua_gettop(env.L);

            var pairs = ta.GetKeys<string>().Zip(tb.GetKeys<string>(), (x, y) => x + "/" + y).ToArray();
            Expect.Equal("two traversals advanced in turn: pairs", pairs.Length, 3);
            Expect.True("each pair is a key of a with a key of b", pairs.All(p => p[0] == 'a' && p.Split('/')[1][0] == 'b'),
                string.Join(" ", pairs));
            Expect.Equal("the keys of a, each once", string.Join(",", pairs.Select(p => p.Split('/')[0]).OrderBy(s => s).ToArray()), "a1,a2,a3");
            Expect.Equal("the keys of b, each once", string.Join(",", pairs.Select(p => p.Split('/')[1]).OrderBy(s => s).ToArray()), "b1,b2,b3");

            // Other use of the LuaEnv between two steps.
            var seen = new List<string>();
            foreach (var k in ta.GetKeys<string>())
            {
                env.DoString("local t = {} for i = 1, 10 do t[i] = i end");
                seen.Add(k + "=" + ta.Get<string, int>(k));
            }
            seen.Sort();
            Expect.Equal("the LuaEnv used between two steps", string.Join(",", seen.ToArray()), "a1=1,a2=2,a3=3");

            var all = new List<string>();
            foreach (var k in env.Global.Get<LuaTable>("mixed").GetKeys()) all.Add(Convert.ToString(k, System.Globalization.CultureInfo.InvariantCulture));
            all.Sort(StringComparer.Ordinal);
            Expect.Equal("keys of every type", string.Join(",", all.ToArray()), "1,1.5,2,x");
            Expect.Equal("GetKeys<string> skips the other keys", env.Global.Get<LuaTable>("mixed").GetKeys<string>().Count(), 1);

            for (int i = 0; i < 400000; i++)
            {
                var e = ta.GetKeys<string>().GetEnumerator();
                e.MoveNext();
            }
            Expect.Equal("400000 enumerators that were not finished leave the stack as it was", XLua.LuaDLL.Lua.lua_gettop(env.L), top);

            var fromLua = (string)env.DoString(@"
                local e = CS.BridgeRegression.KeyWalker(a)
                local out = {}
                for i = 1, 5 do
                    if not e:Next() then break end
                    out[#out + 1] = tostring(e.Current)
                end
                table.sort(out)
                return table.concat(out, ' ')")[0];
            Expect.Equal("an enumerator advanced from Lua", fromLua, "a1 a2 a3");
            Expect.Equal("the stack after all of it", XLua.LuaDLL.Lua.lua_gettop(env.L), top);
            ta.Dispose();
            tb.Dispose();
            env.Dispose();
        }
    }
}
