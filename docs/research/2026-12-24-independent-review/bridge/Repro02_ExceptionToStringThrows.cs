// Repro02: a C# exception whose Message (or ToString) throws is not turned into a Lua error.
// The wrapper's catch block builds "c# exception:" + e, that throws again, and the second
// exception leaves the callback through the Lua C frames. pcall does not see it.
//
// Build and run, from the repository root (mono 6.8 + mcs; $OUT is an empty directory,
// $PLUGIN a libxlua.so built for Lua 5.5 with the legacy preset, $HERE the directory of this file):
//   SRC="Assets/XLua/Src/*.cs Assets/XLua/Src/TemplateEngine/*.cs Assets/XLua/Core/*.cs"
//   mkdir -p $OUT && cp $PLUGIN $OUT/
//   mcs -target:library -unsafe -nowarn:108,649 -define:XLUA_GENERAL -out:$OUT/XLua.Mini.dll $SRC
//   mcs -define:XLUA_GENERAL -r:$OUT/XLua.Mini.dll -out:$OUT/Repro02.exe $HERE/Repro02_ExceptionToStringThrows.cs
//   LD_LIBRARY_PATH=$OUT timeout 60 mono $OUT/Repro02.exe
// .NET 10 (CoreCLR), with the same $OUT:
//   dotnet build $HERE/dotnet/Repro.csproj -p:XLuaRepo=$PWD -p:Repro=$(realpath $HERE/Repro02_ExceptionToStringThrows.cs) -o $OUT/dn
//   LD_LIBRARY_PATH=$OUT timeout 60 dotnet $OUT/dn/Repro.dll
// For reflection wrappers add FORCE_REFLECTION to the first -define (or -p:ExtraDefines=FORCE_REFLECTION).
//
// Expected: "pcall returned false ...", then "disposed".
// Observed (Mono 6.8, emitted wrappers, the default): "escaped DoString: InvalidOperationException",
//   then "Dispose refused: a LuaEnv cannot be disposed while one of its calls runs". The state
//   still counts a running call, so the env can never be disposed.
// Observed (.NET 10): "Unhandled exception. System.InvalidOperationException: Message getter failed",
//   the process aborts (SIGABRT, exit 134).
// With reflection wrappers this program gives the expected output on both runtimes.
using System;
using XLua;

public class BadMessageException : Exception
{
    public override string Message { get { throw new InvalidOperationException("Message getter failed"); } }
}

public static class Api
{
    public static void Fail() { throw new BadMessageException(); }
}

public static class Repro02
{
    public static void Main()
    {
        var env = new LuaEnv();
        try
        {
            env.DoString("local ok, err = pcall(CS.Api.Fail) print('pcall returned', ok, (tostring(err):match('^[^\\n]*')))");
        }
        catch (Exception e)
        {
            Console.WriteLine("escaped DoString: " + e.GetType().Name);
        }
        try { env.Dispose(); Console.WriteLine("disposed"); }
        catch (Exception e) { Console.WriteLine("Dispose refused: " + e.Message); }
    }
}
