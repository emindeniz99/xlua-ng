using XLua;
namespace Lib {
  public interface IShape { int Sides { get; } }
  [LuaCallCSharp] public class Shared : IShape { public int X = 1; public int Get() { return X; } public int Sides { get { return 4; } } }
  [LuaCallCSharp] public class Sub : Shared { public int Own() { return 2; } }
  [GCOptimize, LuaCallCSharp] public struct Vec { public int A; public int Double() { return A * 2; } }
  [LuaCallCSharp] public static class Mk { public static Vec V(int a) { return new Vec { A = a }; } }
}
