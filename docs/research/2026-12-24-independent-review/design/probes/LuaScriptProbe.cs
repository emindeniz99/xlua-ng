// LuaScript first errors. LuaScript needs C# 7.2 or later, so Mono's mcs cannot compile it
// (Tools/build_tools.py --define XLUA_LUASCRIPT fails with CS1644); use the .NET SDK.
//
// Build and run (repository root, .NET SDK 10 or later: the project targets net10.0; Linux x64):
//   cmake -S build -B ../nat-ls -DXLUA_LUASCRIPT=ON && cmake --build ../nat-ls
//   Put this file and SourceBuild.csproj.txt (renamed to ls.csproj) in ../ls-net, then
//   (cd ../ls-net && dotnet build -p:XLuaDefines=XLUA_LUASCRIPT -p:XLuaRepo=<path to the repository>)
//   cp ../nat-ls/libxlua.so ../ls-net/bin/Debug/net10.0/
//   (cd ../ls-net && timeout 120 dotnet bin/Debug/net10.0/ls.dll)
// With a library built without XLUA_LUASCRIPT every case prints the NotSupportedException instead.
using System;
using XLua;
public static class P {
  static void Case(string n, Action a){ Console.WriteLine("=== "+n); try{a();}catch(Exception e){Console.WriteLine(e.GetType().FullName+": "+e.Message);} }
  public static void Main(){
    Case("README sample", () => {
        using (var lua = new LuaScript(new LuaOptions { MemoryLimit = 4 << 20, InstructionLimit = 10000000, TimeLimit = TimeSpan.FromMilliseconds(50) }))
        {
            lua.Register<long, long>("playerLevel", id => 12);
            lua.Load("function reward(id) return playerLevel(id) * 10 end", "rules");
            Console.WriteLine(lua.Call<long>("reward", 7));
        }});
    Case("syntax error", () => { using (var lua = new LuaScript(new LuaOptions())) lua.Load("x = = 1", "rules"); });
    Case("runtime error", () => { using (var lua = new LuaScript(new LuaOptions())) { lua.Load("function f() local t; return t.x end", "rules"); lua.Call<long>("f"); } });
    Case("infinite loop", () => { using (var lua = new LuaScript(new LuaOptions{ InstructionLimit = 100000 })) { lua.Load("function f() while true do end end", "rules"); lua.Call<long>("f"); } });
    Case("memory", () => { using (var lua = new LuaScript(new LuaOptions{ MemoryLimit = 1<<20 })) { lua.Load("function f() local t = {} for i=1,1e7 do t[i]=tostring(i) end return 1 end", "rules"); lua.Call<long>("f"); } });
    Case("default options: what does the script see", () => { using (var lua = new LuaScript(new LuaOptions())) { lua.Register<string, long>("say", s => { Console.WriteLine(s); return 0; }); lua.Load("say(tostring(io)..' '..tostring(os)..' '..tostring(require)..' '..tostring(load)..' '..tostring(debug)..' '..tostring(CS)..' '..tostring(string.dump))", "rules"); } });
    Case("no limits by default: loop of 3e8", () => { var sw = System.Diagnostics.Stopwatch.StartNew(); using (var lua = new LuaScript()) { lua.Load("function f() local n=0 for i=1,3e8 do n=n+1 end return n end", "rules"); Console.WriteLine(lua.Call<long>("f")+" in "+sw.ElapsedMilliseconds+" ms"); } });
    Case("missing function", () => { using (var lua = new LuaScript(new LuaOptions())) { lua.Load("x=1", "rules"); lua.Call<long>("nofunc"); } });
    Case("C# exception in registered function", () => { using (var lua = new LuaScript(new LuaOptions())) { lua.Register<long,long>("bad", i => { throw new InvalidOperationException("host bug"); }); lua.Load("function f() return bad(1) end", "rules"); lua.Call<long>("f"); } });
  }
}
