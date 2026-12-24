# Unity examples

The upstream examples demonstrate different parts of the bridge. They are
configured with attributes on their types and in
[Assets/XLua/Examples/XLuaConfig.cs](../Assets/XLua/Examples/XLuaConfig.cs);
install the xLua source generator ([Configuration](../Assets/XLua/Doc/Configure_EN.md#the-source-generator))
before building an IL2CPP player, so that their bindings are generated. They
run with `XLUA_STRICT_ARGUMENTS`, as the quick start sets it. Hotfix
examples additionally require instrumentation; follow the
[hotfix guide](../Assets/XLua/Doc/Hotfix_EN.md).

| Example | Demonstrates |
| --- | --- |
| [Hello world](../Assets/XLua/Examples/01_Helloworld/) | Running Lua from C# |
| [Unity scripting](../Assets/XLua/Examples/02_U3DScripting/) | Lua implementations of Unity lifecycle callbacks |
| [UI events](../Assets/XLua/Examples/03_UIEvent/) | Lua callbacks for Unity UI buttons |
| [Lua objects](../Assets/XLua/Examples/04_LuaObjectOrented/) | Lua objects accessed through C# interfaces |
| [No GC](../Assets/XLua/Examples/05_NoGc/) | Generated conversions for value types |
| [Coroutines](../Assets/XLua/Examples/06_Coroutine/) | Lua and Unity coroutine integration |
| [Async calls](../Assets/XLua/Examples/07_AsyncTest/) | Sequential Lua logic over asynchronous callbacks |
| [Hotfixing](../Assets/XLua/Examples/08_Hotfix/) | Replacing instrumented C# behavior with Lua |
| [Generic methods](../Assets/XLua/Examples/09_GenericMethod/) | Supported generic method signatures |
| [Signature loader](../Assets/XLua/Examples/10_SignatureLoader/) | Loading signed Lua scripts |
| [Raw objects](../Assets/XLua/Examples/11_RawObject/) | Choosing boxed C# types for object parameters |
| [Lua implementations](../Assets/XLua/Examples/12_ReImplementInLua/) | Replacing struct operations and mappings in Lua |
| [CLI build](../Assets/XLua/Examples/13_BuildFromCLI/) | Invoking Unity builds from the command line |
| [Async hotfixing](../Assets/XLua/Examples/14_HotfixAsyncAwait/) | Hotfixing async/task behavior |
| [Lua loaders](../Assets/XLua/Examples/15_LuaLoaders/) | Custom loaders for each place Lua sources can live |

The [tutorial source](../Assets/XLua/Tutorial/) also includes C#-to-Lua and
Lua-to-C# call examples. See [test coverage](../Test/README.md) for what has been
verified on devices; an example's presence is not proof of every platform/runtime
combination. These are development examples, not a list of commercial adopters.

## A game script and its C# side

One Lua file and the C# that runs it. MoonSharp's page [MoonSharp or
xLua-NG](https://github.com/emindeniz99/moonsharp/blob/master/docs/choosing.md)
shows the same Lua file with MoonSharp's C#; keep the two copies equal.

```lua
local wave, coins = {}, 0

function start(count)
    for i = 1, count do wave[i] = { hp = 10 * i } end
end

function shoot(tower)                 -- the game calls this for every shot
    local target = wave[1]
    target.hp = target.hp - tower:Fire()
    if target.hp <= 0 then
        table.remove(wave, 1)
        coins = coins + 5
    end
    if #wave == 0 then print(tower.Shots .. " shots, " .. coins .. " coins") end
    return #wave > 0
end
```

```csharp
using XLua;

[LuaCallCSharp]                                            // bindings, written when the project compiles
public class Tower
{
    public int Shots { get; private set; }
    public int Fire() { Shots++; return 7; }
}

[CSharpCallLua] public delegate void StartWave(int count);
[CSharpCallLua] public delegate bool Shoot(Tower tower);   // players need a marked type for each Lua function

public static class Level
{
    static readonly LuaEnv env = new LuaEnv();             // one for the whole game

    public static void Play(string lua)
    {
        env.DoString(lua);                                 // LuaException for an error in the script
        env.Global.Get<StartWave>("start")(3);
        var shoot = env.Global.Get<Shoot>("shoot");
        var tower = new Tower();
        while (shoot(tower)) { }                           // prints "10 shots, 15 coins"
    }
}
```
