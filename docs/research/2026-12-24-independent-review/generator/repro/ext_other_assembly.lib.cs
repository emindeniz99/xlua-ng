// Repro: library half of ext_other_assembly.cs (run.sh compiles it first)
//
//   see ext_other_assembly.cs
//
// Observed: -
// Expected: -
using XLua;
namespace Lib { [LuaCallCSharp] public class Shared { public int X = 1; } }
