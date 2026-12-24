// Types that the samples in the guides name but do not define (Test/Native/doc_samples.py).
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using XLua;

namespace Game
{
    [Hotfix] public class Shop { }
    [Hotfix] public class Bag { }
    public struct Pair { public int a, b; }
    public struct Range { public int min, max; }
    public class Settings { }
    public class Big { public int RarelyUsed; }

    [LuaCallCSharp]
    public static class Player
    {
        public static long Id { get { return 0x1234567890AB; } }
    }
}

// The tutorial, "A struct from a property is a copy": what each read of the property gave.
[LuaCallCSharp]
public class CopiedPosition
{
    UnityEngine.Vector3 position;
    public string Reads = "";
    public UnityEngine.Vector3 Position { get { Reads += position.x + " "; return position; } set { position = value; } }
}

namespace MyGame
{
    [LuaCallCSharp]
    public static class ModApi
    {
        public static int Score() { return 42; }
    }
}

// Lua_Loaders.md, "StreamingAssets" and the tutorial's conversion between tables and structs.
[LuaCallCSharp]
public class TableTarget
{
    public double Sum;
    public void Foo(B b) { Sum = b.b.a + b.c; }
}

[LuaCallCSharp]
public class DelegateHolder
{
    public TestDelegate field;
}

// What a sample's surrounding code would have. The statement samples run in classes derived from this one.
public abstract class SampleContext : UnityEngine.MonoBehaviour
{
    protected static string LoadModText(string name) { return "return '" + name + "'"; }
    protected static Task<double> LoadRewardAsync(CancellationToken ct) { return Task.FromResult(100.0); }
    protected static void OpenAndCloseTheShop() { }
}
