// A referenced assembly with its own wrappers (source_gen_edges.py).
using XLua;

namespace Lib
{
    [LuaCallCSharp]
    public class Shared
    {
        public int V = 1;
    }

    // Late.dll configures it: until then Lua reaches it by reflection.
    public struct Dot { public int X; public float Y; public bool On; public string All() { return X + "," + (int)(Y * 2) + "," + On; } }

    public interface IThing { int Size { get; } }
    [LuaCallCSharp] public class Thing : IThing { public int Size { get { return 7; } } }
}
