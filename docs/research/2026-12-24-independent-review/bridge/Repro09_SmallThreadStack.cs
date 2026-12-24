// Repro09: recursion Lua -> C# -> Lua on a thread with a 256 KB stack overflows the C stack
// before Lua's limit of nested C calls stops it. With 512 KB the same script ends in a Lua
// error ("C stack overflow"), as it should.
//
// Build and run, from the repository root (mono 6.8 + mcs; $OUT is an empty directory,
// $PLUGIN a libxlua.so built for Lua 5.5 with the legacy preset, $HERE the directory of this file):
//   SRC="Assets/XLua/Src/*.cs Assets/XLua/Src/TemplateEngine/*.cs Assets/XLua/Core/*.cs"
//   mkdir -p $OUT && cp $PLUGIN $OUT/
//   mcs -target:library -unsafe -nowarn:108,649 -define:XLUA_GENERAL -out:$OUT/XLua.Mini.dll $SRC
//   mcs -define:XLUA_GENERAL -r:$OUT/XLua.Mini.dll -out:$OUT/Repro09.exe $HERE/Repro09_SmallThreadStack.cs
//   LD_LIBRARY_PATH=$OUT timeout 60 mono $OUT/Repro09.exe 256
// .NET 10 (CoreCLR), with the same $OUT:
//   dotnet build $HERE/dotnet/Repro.csproj -p:XLuaRepo=$PWD -p:Repro=$(realpath $HERE/Repro09_SmallThreadStack.cs) -o $OUT/dn
//   LD_LIBRARY_PATH=$OUT timeout 60 dotnet $OUT/dn/Repro.dll 256
//
// Argument: the thread's stack size in KB (default 256).
// Expected: "pcall gave False", "done".
// Observed (Mono 6.8, 256): "Stack overflow in unmanaged: IP: ..., fault addr: ...", then
//   "Stack overflow: IP: ...", a stack trace, and the process dies with SIGSEGV (exit 139). An earlier
//   run of the same recursion hung instead, until the timeout killed it.
// Observed (Mono 6.8, 512): as expected.
// Not run on .NET.
using System;
using System.Threading;
using XLua;

public class Walker
{
    public int Step(LuaFunction f, int n)
    {
        return n <= 0 ? 0 : 1 + Convert.ToInt32(f.Call(this, n - 1)[0]);
    }
}

public static class Repro09
{
    public static void Main(string[] args)
    {
        int kb = args.Length > 0 ? int.Parse(args[0]) : 256;
        var thread = new Thread(() =>
        {
            var env = new LuaEnv();
            var r = env.DoString("local function f(o, n) return o:Step(f, n) end return pcall(f, CS.Walker(), 100000)");
            Console.WriteLine("pcall gave " + r[0]);
        }, kb * 1024);
        thread.Start();
        thread.Join();
        Console.WriteLine("done");
    }
}
