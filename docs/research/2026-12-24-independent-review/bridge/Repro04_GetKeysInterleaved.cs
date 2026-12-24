// Repro04: LuaTable.GetKeys() keeps its traversal on the Lua stack between MoveNext calls.
// Two traversals that are advanced in turn read each other's values.
//
// Build and run, from the repository root (mono 6.8 + mcs; $OUT is an empty directory,
// $PLUGIN a libxlua.so built for Lua 5.5 with the legacy preset, $HERE the directory of this file):
//   SRC="Assets/XLua/Src/*.cs Assets/XLua/Src/TemplateEngine/*.cs Assets/XLua/Core/*.cs"
//   mkdir -p $OUT && cp $PLUGIN $OUT/
//   mcs -target:library -unsafe -nowarn:108,649 -define:XLUA_GENERAL -out:$OUT/XLua.Mini.dll $SRC
//   mcs -define:XLUA_GENERAL -r:$OUT/XLua.Mini.dll -out:$OUT/Repro04.exe $HERE/Repro04_GetKeysInterleaved.cs
//   LD_LIBRARY_PATH=$OUT timeout 60 mono $OUT/Repro04.exe zip
// .NET 10 (CoreCLR), with the same $OUT:
//   dotnet build $HERE/dotnet/Repro.csproj -p:XLuaRepo=$PWD -p:Repro=$(realpath $HERE/Repro04_GetKeysInterleaved.cs) -o $OUT/dn
//   LD_LIBRARY_PATH=$OUT timeout 60 dotnet $OUT/dn/Repro.dll zip
//
// Argument "zip" (default): Enumerable.Zip over the keys of two tables.
//   Expected: three pairs, each a key of a with a key of b.
//   Observed: two pairs, and the second pairs two keys of b, e.g. "2 pairs: a3/b1 b2/b3"
//   (the key order changes from run to run).
// Argument "abandon": 400000 enumerators that are advanced once and never disposed.
//   Expected: no effect. Observed: LuaException "stack overflow" from MoveNext
//   (three stack slots leak per enumerator).
// Argument "lua": the enumerator is advanced from Lua, one C# call per MoveNext.
//   Expected: a1 a2 a3 in some order. Observed: NullReferenceException from the second MoveNext.
using System;
using System.Collections;
using System.Linq;
using XLua;

public static class Host
{
    public static IEnumerator KeysOf(LuaTable t) { return t.GetKeys().GetEnumerator(); }
}

public static class Repro04
{
    public static void Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0] : "zip";
        var env = new LuaEnv();
        env.DoString("a = {a1 = 1, a2 = 2, a3 = 3}  b = {b1 = 1, b2 = 2, b3 = 3}");
        var ta = env.Global.Get<LuaTable>("a");
        var tb = env.Global.Get<LuaTable>("b");
        try
        {
            if (mode == "zip")
            {
                var pairs = ta.GetKeys<string>().Zip(tb.GetKeys<string>(), (x, y) => x + "/" + y).ToArray();
                Console.WriteLine(pairs.Length + " pairs: " + string.Join(" ", pairs));
            }
            else if (mode == "abandon")
            {
                for (int i = 0; i < 400000; i++)
                {
                    var e = ta.GetKeys<string>().GetEnumerator();
                    e.MoveNext();
                }
                Console.WriteLine("no effect");
            }
            else
            {
                Console.WriteLine(env.DoString(@"
                    local e = CS.Host.KeysOf(a)
                    local out = {}
                    for i = 1, 5 do
                        if not e:MoveNext() then break end
                        out[#out + 1] = tostring(e.Current)
                    end
                    return table.concat(out, ' ')")[0]);
            }
        }
        catch (Exception e)
        {
            Console.WriteLine(e.GetType().Name + ": " + e.Message.Split('\n')[0]);
        }
    }
}
