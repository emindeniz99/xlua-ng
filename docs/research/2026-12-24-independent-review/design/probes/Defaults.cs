// What a default (legacy preset) LuaEnv lets a script reach, and what creating one costs.
//
// Build and run (repository root, after Tools/build_tools.py and the Linux native build):
//   mkdir -p ../probe-out && cp Tools/XLua.Mini.dll build/plugin_lua55/Plugins/x86_64/libxlua.so ../probe-out/
//   mcs -r:Tools/XLua.Mini.dll -out:../probe-out/Defaults.exe <this file>
//   (cd ../probe-out && timeout 60 mono Defaults.exe)
using System; using XLua;
public static class Defaults { public static void Main(){
 var sw=System.Diagnostics.Stopwatch.StartNew(); var env=new LuaEnv(); Console.WriteLine("first LuaEnv ms: "+sw.ElapsedMilliseconds);
 sw.Restart(); var e2=new LuaEnv(); Console.WriteLine("second LuaEnv ms: "+sw.ElapsedMilliseconds);
 env.DoString("for _,n in ipairs{'io.popen','io.open','os.remove','os.exit','os.getenv','os.execute','package.loadlib','debug.setupvalue','load','dofile','string.dump'} do local v=_G for p in n:gmatch('[^.]+') do v=v and v[p] end print(n, v~=nil) end");
 env.DoString("local f=CS.System.IO.File; print('CS.System.IO.File.Exists(/etc/passwd)', f.Exists('/etc/passwd'))");
 env.DoString("local s=require('socket.core'); print('socket.core tcp', s.tcp~=nil)");
 env.DoString("print('xlua.private_accessible', xlua.private_accessible~=nil, 'xlua.load_assembly', xlua.load_assembly~=nil)");
}}
