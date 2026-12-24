// Repro07: on .NET (CoreCLR) an emitted interface bridge cannot be made for IDisposable
// or for an interface that inherits it (IEnumerator<T>, so also what IEnumerable<T> returns).
// The emitted class derives from LuaBase, whose Dispose() is not virtual, and defines its own
// virtual Dispose without NewSlot.
//
// Build and run, from the repository root (mono 6.8 + mcs; $OUT is an empty directory,
// $PLUGIN a libxlua.so built for Lua 5.5 with the legacy preset, $HERE the directory of this file):
//   SRC="Assets/XLua/Src/*.cs Assets/XLua/Src/TemplateEngine/*.cs Assets/XLua/Core/*.cs"
//   mkdir -p $OUT && cp $PLUGIN $OUT/
//   mcs -target:library -unsafe -nowarn:108,649 -define:XLUA_GENERAL -out:$OUT/XLua.Mini.dll $SRC
//   mcs -define:XLUA_GENERAL -r:$OUT/XLua.Mini.dll -out:$OUT/Repro07.exe $HERE/Repro07_DisposableInterfaceBridge.cs
//   LD_LIBRARY_PATH=$OUT timeout 60 mono $OUT/Repro07.exe
// .NET 10 (CoreCLR), with the same $OUT:
//   dotnet build $HERE/dotnet/Repro.csproj -p:XLuaRepo=$PWD -p:Repro=$(realpath $HERE/Repro07_DisposableInterfaceBridge.cs) -o $OUT/dn
//   LD_LIBRARY_PATH=$OUT timeout 60 dotnet $OUT/dn/Repro.dll
//
// Expected: "lua Dispose called", "sum 6".
// Observed (.NET 10): TypeLoadException "Declaration referenced in a method implementation
//   cannot be a final method. Type: 'XLuaGenInterfaceImpl...'" for both.
// Observed (Mono 6.8): as expected.
using System;
using System.Collections.Generic;
using XLua;

[assembly: CSharpCallLua(typeof(IDisposable), typeof(IEnumerator<int>))]

public static class Repro07
{
    public static void Main()
    {
        var env = new LuaEnv();
        env.DoString(@"
            d = { Dispose = function() print('lua Dispose called') end }
            local i = 0
            e = { MoveNext = function(self) i = i + 1 self.Current = i return i <= 3 end, Current = 0,
                  Dispose = function() end, Reset = function() end }");
        try
        {
            using (env.Global.Get<IDisposable>("d")) { }
        }
        catch (Exception ex) { Console.WriteLine(ex.GetType().Name + ": " + ex.Message); }
        try
        {
            int sum = 0;
            var it = env.Global.Get<IEnumerator<int>>("e");
            while (it.MoveNext()) sum += it.Current;
            Console.WriteLine("sum " + sum);
        }
        catch (Exception ex) { Console.WriteLine(ex.GetType().Name + ": " + ex.Message); }
    }
}
