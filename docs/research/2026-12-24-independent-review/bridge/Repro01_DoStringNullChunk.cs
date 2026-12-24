// Repro01: LuaEnv.DoString((byte[])null) leaves one value on the Lua stack each time.
// About 100 failed calls later the stack is full and the next push writes past it.
//
// Build and run, from the repository root (mono 6.8 + mcs; $OUT is an empty directory,
// $PLUGIN a libxlua.so built for Lua 5.5 with the legacy preset, $HERE the directory of this file):
//   SRC="Assets/XLua/Src/*.cs Assets/XLua/Src/TemplateEngine/*.cs Assets/XLua/Core/*.cs"
//   mkdir -p $OUT && cp $PLUGIN $OUT/
//   mcs -target:library -unsafe -nowarn:108,649 -define:XLUA_GENERAL -out:$OUT/XLua.Mini.dll $SRC
//   mcs -define:XLUA_GENERAL -r:$OUT/XLua.Mini.dll -out:$OUT/Repro01.exe $HERE/Repro01_DoStringNullChunk.cs
//   LD_LIBRARY_PATH=$OUT timeout 60 mono $OUT/Repro01.exe 200
// .NET 10 (CoreCLR), with the same $OUT:
//   dotnet build $HERE/dotnet/Repro.csproj -p:XLuaRepo=$PWD -p:Repro=$(realpath $HERE/Repro01_DoStringNullChunk.cs) -o $OUT/dn
//   LD_LIBRARY_PATH=$OUT timeout 60 dotnet $OUT/dn/Repro.dll 200
//
// Argument: the number of failed calls (default 200). With 45 the program still ends well.
// Expected: "survived", "100", "disposed".
// Observed (Mono 6.8, four runs): glibc aborts with "malloc(): unaligned tcache chunk detected"
//   or "corrupted double-linked list" or "corrupted size vs. prev_size", or SIGSEGV; one run
//   hung after the corruption until the timeout. Nothing is printed.
// Observed (.NET 10): "survived 200 failed loads", then "double free or corruption (!prev)"
//   (SIGABRT, exit 134); another run ended with SIGSEGV (exit 139).
using System;
using XLua;

public static class Repro01
{
    public static void Main(string[] args)
    {
        int n = args.Length > 0 ? int.Parse(args[0]) : 200;
        var env = new LuaEnv();
        for (int i = 0; i < n; i++)
        {
            // A loader that found no file returns null; the caller logs it and goes on.
            try { env.DoString((byte[])null, "missing.lua"); }
            catch (NullReferenceException) { }
        }
        Console.WriteLine("survived " + n + " failed loads");
        Console.Out.Flush();
        Console.WriteLine(env.DoString("local t = {} for i = 1, 100 do t[i] = tostring(i) end return #t")[0]);
        env.Dispose();
        Console.WriteLine("disposed");
    }
}
