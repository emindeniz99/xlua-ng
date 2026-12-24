// An assembly that Edges.cs loads by its file name while a LuaEnv runs, as a game
// loads a hot-update assembly (source_gen_edges.py). Only its generated bindings
// give Lua what is here: Hidden is not in the wrapper, and the extension method,
// the struct and the bridges are registered by the assembly's unit.
using XLua;

[assembly: BlackList(typeof(Late.Api), "Hidden")]
[assembly: LuaCallCSharp(typeof(Lib.Dot))]
[assembly: GCOptimize(typeof(Lib.Dot))]

namespace Late
{
    [GCOptimize, LuaCallCSharp] public struct Point { public int X; public int Y; }
    [CSharpCallLua] public delegate Point Move(Point p);
    [CSharpCallLua] public interface ILevel { int Next(int n); }

    [LuaCallCSharp]
    public class Api
    {
        public static int Hidden = 1;
        public static int Add(int a, int b) { return a + b; }
        public static Point Swap(Point p) { return new Point { X = p.Y, Y = p.X }; }
        public static int Moved(Move m) { Point p = m(new Point { X = 1, Y = 2 }); return p.X * 10 + p.Y; }
        public static Lib.Dot Dot() { return new Lib.Dot { X = 3, Y = 1.5f, On = true }; }
        public static string Read(Lib.Dot d) { return d.All(); }
        public static int NextOf(ILevel l) { return l.Next(4); }
    }

    [LuaCallCSharp]
    public static class Extensions
    {
        public static int LateNew(this Lib.Thing t) { return t.Size * 6; }
        public static int LateUsed(this Lib.Shared s) { return s.V + 1; }
    }
}
