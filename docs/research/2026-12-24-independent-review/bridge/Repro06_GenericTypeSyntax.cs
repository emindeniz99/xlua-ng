// Repro06: the documented way to close a generic type, CS.Namespace.Type(TypeArgs...)
// (Assets/XLua/Doc/Faq_EN.md, "How do I construct a closed generic type?"), does not work
// when a non-generic type of the same name exists, or for a nested generic type. The CLR-name
// form fails for a name with a space after a comma and for a generic argument that has
// two type arguments of its own.
//
// Build and run, from the repository root (mono 6.8 + mcs; $OUT is an empty directory,
// $PLUGIN a libxlua.so built for Lua 5.5 with the legacy preset, $HERE the directory of this file):
//   SRC="Assets/XLua/Src/*.cs Assets/XLua/Src/TemplateEngine/*.cs Assets/XLua/Core/*.cs"
//   mkdir -p $OUT && cp $PLUGIN $OUT/
//   mcs -target:library -unsafe -nowarn:108,649 -define:XLUA_GENERAL -out:$OUT/XLua.Mini.dll $SRC
//   mcs -define:XLUA_GENERAL -r:$OUT/XLua.Mini.dll -out:$OUT/Repro06.exe $HERE/Repro06_GenericTypeSyntax.cs
//   LD_LIBRARY_PATH=$OUT timeout 60 mono $OUT/Repro06.exe
// .NET 10 (CoreCLR), with the same $OUT:
//   dotnet build $HERE/dotnet/Repro.csproj -p:XLuaRepo=$PWD -p:Repro=$(realpath $HERE/Repro06_GenericTypeSyntax.cs) -o $OUT/dn
//   LD_LIBRARY_PATH=$OUT timeout 60 dotnet $OUT/dn/Repro.dll
//
// Expected: every line gives a type (a table) or a value.
// Observed (Mono 6.8; .NET 10 differs only in the wording of two errors):
//   Box(Int32)                  error: invalid arguments to Demo.Box constructor!
//   Action(Int32)               nil
//   Tuple(Int32, String)        error: invalid arguments to System.Tuple constructor!
//   Nullable(Int32)             error: invalid arguments to System.Nullable constructor!
//   Outer.Inner(Int32)          error: attempt to call a nil value (field 'Inner')
//   Pair`2[System.Int32, System.String]         nil    (works without the space)
//   Box`1[Demo.Pair`2[System.Int32,System.String]]   a namespace table, not the type
//   Pair(Int32, String)         a type: this one has no non-generic sibling
using System;
using XLua;

namespace Demo
{
    public class Box { }
    public class Box<T> { public T value; }
    public class Pair<A, B> { public A a; public B b; }
    public class Outer { public class Inner<T> { public T value; } }
}

public static class Repro06
{
    public static void Main()
    {
        var env = new LuaEnv();
        env.DoString(@"
            local function show(name, f)
                local ok, v = pcall(f)
                local what = not ok and ('error: ' .. tostring(v):match('^[^\n]*'))
                    or (type(v) == 'table' and (rawget(v, '.fqn') and 'a namespace table, not the type' or 'a type'))
                    or tostring(v)
                print(name, what)
            end
            local Int32, String = CS.System.Int32, CS.System.String
            show('Box(Int32)', function() return CS.Demo.Box(Int32) end)
            show('Action(Int32)', function() return CS.System.Action(Int32) end)
            show('Tuple(Int32, String)', function() return CS.System.Tuple(Int32, String) end)
            show('Nullable(Int32)', function() return CS.System.Nullable(Int32) end)
            show('Outer.Inner(Int32)', function() return CS.Demo.Outer.Inner(Int32) end)
            show('Pair`2[System.Int32, System.String]', function() return CS.Demo['Pair`2[System.Int32, System.String]'] end)
            show('Box`1[Demo.Pair`2[System.Int32,System.String]]', function() return CS.Demo['Box`1[Demo.Pair`2[System.Int32,System.String]]'] end)
            show('Pair(Int32, String)', function() return CS.Demo.Pair(Int32, String) end)
        ");
        env.Dispose();
    }
}
