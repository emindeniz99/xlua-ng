// Host of the generator repro fixtures: creates a LuaEnv and calls Fixture.Run. See run.sh.
using System; using XLua;
public static class Host {
  public static System.Text.StringBuilder Log = new System.Text.StringBuilder();
  public static void P(string s) { Console.WriteLine(s); }
  public static void Lua(LuaEnv env, string code) {
    try { var r = env.DoString(code); if (r != null) foreach (var x in r) Console.WriteLine("  -> " + (x == null ? "nil" : x + " (" + x.GetType().Name + ")")); }
    catch (Exception e) { Console.WriteLine("  EX " + e.GetType().Name + ": " + (Environment.GetEnvironmentVariable("FULL") != null ? e.Message : e.Message.Split((char)10)[0])); }
  }
  static int Main(string[] a) {
    var env = new LuaEnv();
    env.DoString("function try(f, ...) local ok, e = pcall(f, ...) if ok then return e else return 'ERR: ' .. tostring(e):match('^[^\\n]*') end end");
    Fixture.Run(env);
    return 0;
  }
}
