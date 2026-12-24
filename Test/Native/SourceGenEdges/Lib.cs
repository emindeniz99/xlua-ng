// A referenced assembly with its own wrappers (source_gen_edges.py).
using XLua;

namespace Lib
{
    [LuaCallCSharp]
    public class Shared
    {
        public int V = 1;
    }
}
