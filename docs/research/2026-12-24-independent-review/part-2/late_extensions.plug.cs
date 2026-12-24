using XLua;
namespace Plug {
  [LuaCallCSharp] public static class LateExt { public static int Late(this Lib.Shared s) { return s.X + 100; } }
  public static class Init { public static void Touch() { } }
}
