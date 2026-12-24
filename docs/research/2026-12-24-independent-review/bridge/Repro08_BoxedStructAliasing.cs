// Repro08: a struct that C# holds boxed (a field of type object, an element of object[])
// is one shared object in Lua with reflection wrappers and a private copy with emitted
// wrappers. Reflection wrappers are what an IL2CPP player uses for a type without generated
// code, emitted wrappers what the Editor uses, so the same script behaves differently.
//
// Build and run, from the repository root (mono 6.8 + mcs; $OUT is an empty directory,
// $PLUGIN a libxlua.so built for Lua 5.5 with the legacy preset, $HERE the directory of this file):
//   SRC="Assets/XLua/Src/*.cs Assets/XLua/Src/TemplateEngine/*.cs Assets/XLua/Core/*.cs"
//   mkdir -p $OUT && cp $PLUGIN $OUT/
//   mcs -target:library -unsafe -nowarn:108,649 -define:XLUA_GENERAL -out:$OUT/XLua.Mini.dll $SRC
//   mcs -define:XLUA_GENERAL -r:$OUT/XLua.Mini.dll -out:$OUT/Repro08.exe $HERE/Repro08_BoxedStructAliasing.cs
//   LD_LIBRARY_PATH=$OUT timeout 60 mono $OUT/Repro08.exe
// .NET 10 (CoreCLR), with the same $OUT:
//   dotnet build $HERE/dotnet/Repro.csproj -p:XLuaRepo=$PWD -p:Repro=$(realpath $HERE/Repro08_BoxedStructAliasing.cs) -o $OUT/dn
//   LD_LIBRARY_PATH=$OUT timeout 60 dotnet $OUT/dn/Repro.dll
// For reflection wrappers add FORCE_REFLECTION to the first -define (or -p:ExtraDefines=FORCE_REFLECTION).
//
// Expected: the same output in both modes.
// Observed, emitted wrappers:     field: b.x=7  C# sees 7     method: b.x=7  C# sees 7
// Observed, reflection wrappers:  field: b.x=100  C# sees 100   method: b.x=55  C# sees 55
using System;
using XLua;

public struct Point
{
    public int x;
    public void SetX(int v) { x = v; }
}

public class Holder
{
    public object boxed = new Point { x = 7 };
    public int Read() { return ((Point)boxed).x; }
}

public static class Repro08
{
    public static void Main()
    {
        var env = new LuaEnv();
        env.DoString(@"
            local h = CS.Holder()
            local a, b = h.boxed, h.boxed      -- two userdata for one boxed struct
            a.x = 100
            print('field:  b.x=' .. b.x, 'C# sees ' .. h:Read())
            h = CS.Holder()
            a, b = h.boxed, h.boxed
            a:SetX(55)
            print('method: b.x=' .. b.x, 'C# sees ' .. h:Read())
        ");
        env.Dispose();
    }
}
