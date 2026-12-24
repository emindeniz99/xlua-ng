using System; using XLua;
[LuaCallCSharp] public static class MainExt {
  public static int Thrice(this Lib.Shared s) { return s.X * 3; }
  public static int Get(this Lib.Shared s, int plus) { return s.X + plus; }          // overload of a member's name
  public static int SidesTwice(this Lib.IShape s) { return s.Sides * 2; }           // on an interface
  public static int Tripled(this Lib.Vec v) { return v.A * 3; }                      // on a packed struct
  public static string Describe(this object o) { return "obj:" + o.GetType().Name; } // on object
  public static T Same<T>(this T s) where T : Lib.Shared { return s; }              // generic
}
public static class Fixture { public static void Run(LuaEnv env) {
  string[] cases = {
    "return try(function() return CS.Lib.Shared():Thrice() end)",
    "return try(function() return CS.Lib.Sub():Thrice() end)",
    "return try(function() return CS.Lib.Shared():Get() end), try(function() return CS.Lib.Shared():Get(10) end)",
    "return try(function() return CS.Lib.Shared():SidesTwice() end)",
    "return try(function() return CS.Lib.Mk.V(2):Double() end), try(function() return CS.Lib.Mk.V(2):Tripled() end)",
    "return try(function() return CS.Lib.Shared():Describe() end)",
    "return try(function() return CS.Lib.Shared():Same().X end)",
  };
  foreach (var c in cases) { Host.P(c); Host.Lua(env, c); }
  // An assembly loaded after the wrapper of Lib.Shared was used.
  var plug = System.Reflection.Assembly.LoadFrom(System.IO.Path.Combine(AppContext.BaseDirectory, "late_extensions.plug.dll"));
  plug.GetType("Plug.Init").GetMethod("Touch").Invoke(null, null);
  string late = "return try(function() return CS.Lib.Shared():Late() end), try(function() return CS.Lib.Sub():Late() end), try(function() return CS.Plug.LateExt.Late(CS.Lib.Shared()) end)";
  Host.P("same env, after load: " + late); Host.Lua(env, late);
  var env2 = new LuaEnv();
  env2.DoString("function try(f, ...) local ok, e = pcall(f, ...) if ok then return e else return 'ERR: ' .. tostring(e):match('^[^\\n]*') end end");
  Host.P("new env: " + late); Host.Lua(env2, late);
  var env3 = new LuaEnv();
  env3.DoString("function try(f, ...) local ok, e = pcall(f, ...) if ok then return e else return 'ERR: ' .. tostring(e):match('^[^\\n]*') end end");
  Host.P("third env:"); Host.Lua(env3, late);
} }
