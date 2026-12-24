// Repro05: a class that overrides one overload of a method hides the base class's other
// overloads from Lua, and the call that Lua makes goes to the override with missing
// arguments as 0 (or fails). Recorded as an owner question in
// docs/research/2026-12-23-binding-mode-fuzz.md ("For the owner", item 1); this shows what it
// does to System.Text.Encoding, which most xLua scripts use.
//
// Build and run, from the repository root (mono 6.8 + mcs; $OUT is an empty directory,
// $PLUGIN a libxlua.so built for Lua 5.5 with the legacy preset, $HERE the directory of this file):
//   SRC="Assets/XLua/Src/*.cs Assets/XLua/Src/TemplateEngine/*.cs Assets/XLua/Core/*.cs"
//   mkdir -p $OUT && cp $PLUGIN $OUT/
//   mcs -target:library -unsafe -nowarn:108,649 -define:XLUA_GENERAL -out:$OUT/XLua.Mini.dll $SRC
//   mcs -define:XLUA_GENERAL -r:$OUT/XLua.Mini.dll -out:$OUT/Repro05.exe $HERE/Repro05_OverrideHidesBaseOverloads.cs
//   LD_LIBRARY_PATH=$OUT timeout 60 mono $OUT/Repro05.exe
// .NET 10 (CoreCLR), with the same $OUT:
//   dotnet build $HERE/dotnet/Repro.csproj -p:XLuaRepo=$PWD -p:Repro=$(realpath $HERE/Repro05_OverrideHidesBaseOverloads.cs) -o $OUT/dn
//   LD_LIBRARY_PATH=$OUT timeout 60 dotnet $OUT/dn/Repro.dll
//
// Expected: G(byte[]):3 | abc | 3 | bcd
// Observed (Mono 6.8, emitted and reflection wrappers):
//   Reader2:G('abc')            Reader2.G(byte[],int,int):3,0,0
//   UTF8:GetString('abc')       ''   (length 0)
//   UTF8:GetBytes('abc')        error: invalid arguments to System.Text.UTF8Encoding.GetBytes!
//   UTF8:GetString('abcdef',1,3)  bcd
// Observed (.NET 10): UTF8:GetString('abc') is 'abc' and GetBytes works, but
//   UTF8:GetString('abcdef',1,3) is 'abcdef' and ASCII:GetString('abc') is ''.
using System;
using XLua;

public class Reader
{
    public virtual string G(byte[] b) { return "G(byte[]):" + b.Length; }
    public virtual string G(byte[] b, int index, int count) { return "G(byte[],int,int):" + b.Length + "," + index + "," + count; }
}

public class Reader2 : Reader
{
    public override string G(byte[] b, int index, int count) { return "Reader2.G(byte[],int,int):" + b.Length + "," + index + "," + count; }
}

public static class Repro05
{
    public static void Main()
    {
        var env = new LuaEnv();
        env.DoString(@"
            local function show(name, f)
                local ok, v = pcall(f)
                print(name, ok and ('[' .. tostring(v) .. ']') or ('error: ' .. tostring(v):match('^[^\n]*')))
            end
            local E = CS.System.Text.Encoding
            show('Reader2:G(\'abc\')', function() return CS.Reader2():G('abc') end)
            show('UTF8:GetString(\'abc\')', function() return E.UTF8:GetString('abc') end)
            show('UTF8:GetBytes(\'abc\')', function() return #E.UTF8:GetBytes('abc') end)
            show('UTF8:GetString(\'abcdef\',1,3)', function() return E.UTF8:GetString('abcdef', 1, 3) end)
            show('ASCII:GetString(\'abc\')', function() return E.ASCII:GetString('abc') end)
        ");
        env.Dispose();
    }
}
