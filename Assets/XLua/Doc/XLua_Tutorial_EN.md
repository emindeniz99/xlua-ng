# xLua tutorial

The [quick start](../../../README.md#quick-start) installs xLua and runs a first script. This page goes through the rest, topic by topic.

The scripts of this page are in `Assets/XLua/Tutorial`, each with a scene. With the package, import the sample "Tutorial" in the Package Manager; it lands in `Assets/Samples/xLua-NG`.

### Load Lua files

1. **A string.** `LuaEnv.DoString` runs Lua code:

   ```csharp
   luaenv.DoString("print('hello world')");
   ```

   See `LoadLuaScript/ByString`. For more than a line, use files.

2. **A file.** Lua's `require` loads it:

   ```csharp
   luaenv.DoString("require 'byfile'");
   ```

   See `LoadLuaScript/ByFile`. `require` asks one searcher after the other until one has the file; if none has it, the error lists where they looked. xLua adds a searcher for `Resources`, where a Lua file must end in `.lua.txt`.

   Best run one line from C#, `DoString("require 'main'")`, and load the other scripts from `main.lua`.

3. **From anywhere else**: downloaded, encrypted or in a format of your own. Write a loader, which is this delegate (`LuaEnv.CustomLoader`), and pass it to `LuaEnv.AddLoader`:

   ```csharp
   public delegate byte[] CustomLoader(ref string filepath);
   ```

   `filepath` arrives as the name that `require` got. Return the content of the file, or null if you do not have it. Set `filepath` to the real path, so that error messages and debuggers name the file. See `LoadLuaScript/Loader`.

   [Loading Lua sources](Lua_Loaders.md) has ready loaders for StreamingAssets, downloaded files, AssetBundles and Addressables, and the order in which `require` asks. `require` is synchronous, so what can only be read asynchronously has to be read before.

### C# accesses Lua

The code of this chapter is in `CSharpCallLua`.

1. **A number, a string or a bool.** `LuaEnv.Global` is the table of Lua's global variables, and `Get` names the type that you want:

   ```csharp
   int a = luaenv.Global.Get<int>("a");
   string b = luaenv.Global.Get<string>("b");
   bool c = luaenv.Global.Get<bool>("c");
   ```

2. **A table.** The type that you ask for decides what you get:

   - **A class or struct of yours**: a copy. xLua makes a new object and sets its public fields from the table; for `{f1 = 100, f2 = 100}` a class with `public int f1; public int f2;`. The class needs a constructor without parameters. The table may have more fields or fewer, and a field may be such a class itself. A change of the copy does not reach the table, nor the other way round. `[GCOptimize]` on the type makes it faster; in the minimal preset the type needs it ([GCOptimize](Configure_EN.md#xluagcoptimize)).
   - **An interface** with `[CSharpCallLua]`: the table itself. A property reads or writes the field of the table, and a method calls the Lua function in it. This is the best way for a table that C# uses often.
   - **`Dictionary<TKey, TValue>` or `List<T>`**: a copy without a type of your own. The dictionary gets the pairs whose key and value fit `TKey` and `TValue`, the list the array part.
   - **`LuaTable`**: the table itself, without a type of your own and so without checks by the compiler. Each access names its field: `table.Get<int>("f1")`.

3. **A function.**

   - **A delegate** with `[CSharpCallLua]` is the best way: fast, and checked by the compiler. Declare a parameter for each argument. Several results of the Lua function go, from left to right, to the return value, then to the `out` and `ref` parameters. All types work, also other delegates.
   - **`LuaFunction`** needs no type: `Call` takes any arguments and returns an array of `object`. It is slower and makes garbage.

   The source generator writes the code for these delegates and interfaces. Without it the Editor makes them while the game runs, but a player cannot: there `Get` throws `This type must add to CSharpCallLua`.

4. **Two habits.**

   - Take a function or table once, at the start, and keep the delegate or interface. Do not look it up in each frame.
   - If the rest of the game sees only delegates and interfaces, it does not need to know xLua: one class starts Lua and hands them out.

### Lua calls C#

The code of this chapter is in `LuaCallCSharp`.

#### Create a new C# object

You can create a new C# object this way:

```csharp
var newGameObj = new UnityEngine.GameObject();
```

Make it correspond to Lua this way:

```lua
local newGameObj = CS.UnityEngine.GameObject()
```

These are basically the same, except in the following ways:

1. No `new` keyword is provided in Lua.
2. All C# related content is placed in the `CS`, including constructors, static member properties, and methods.

How do I deal with multiple constructors? No problem, xLua supports overloads. For example, if you want to call the constructor for GameObject with a string parameter, you can write it this way:

```lua
local newGameObj2 = CS.UnityEngine.GameObject('helloworld')
```

#### Access C# static properties and methods.

##### Read static properties

```lua
print(CS.UnityEngine.Time.deltaTime)
```

##### Write static properties

```lua
CS.UnityEngine.Time.timeScale = 0.5
```

##### Call static methods

```lua
CS.UnityEngine.GameObject.Find('helloworld')
```

Tip: For the types you need to frequently access, you can reference them with local variables before calling them. This can reduce programing time and improve performance.

```lua
local GameObject = CS.UnityEngine.GameObject
GameObject.Find('helloworld')
```

#### Access C# member properties, methods

##### Read member properties

```lua
print(testobj.DMF)
```

##### Write member properties

```lua
testobj.DMF = 1024
```

##### Call member methods

Note: When calling the member method, the first parameter needs to transfer this object. We recommended using the colon syntactic sugar as shown below:

```lua
testobj:DMFunc()
```

##### Parent properties and methods

XLua supports (via derived types) access to static properties and static methods of a base type, (via derived type instances) access to member properties, and member methods of base type.

##### Parameter input and output properties (out and ref)

Processing rules for parameters called by Lua: The ordinary parameter of C# is an input formal parameter. Ref modified is an input formal parameter, but out is not. The rest correspond from left to right to the actual parameter list called by Lua.

The processing rule for returned values called by Lua: The returned value of a C# function (if any) is a returned value, out is a returned value, and ref is a returned value. The rest correspond to multiple returned values of Lua from left to right.

##### Overload method:

This method allows you to access overloaded functions directly through different parameter types, for example:

```lua
testobj:TestFunc(100)
testobj:TestFunc('hello')
```

The integer parameter TestFunc and the string parameter TestFunc will be accessed separately.

Note: Lua has fewer types than C#: C#'s int, float and double all correspond to Lua's number type. When several overloads accept the arguments, xLua calls the best match: an integer such as `100` prefers `int`, a float such as `1.5` prefers `double`. Some overloads, such as `short` next to `int`, still cannot be selected by the argument alone; the [FAQ](Faq_EN.md#can-lua-call-overloaded-c-methods) has the rules and how to call a specific overload.

##### Operators

These operators are supported: `+`, `-`, `*`, `/`, `%`, `==`, `<`, `<=`, unary `-` and `[]` (indexing), and with Lua 5.3 and later `&`, `|`, `~` (C#'s `^` and `~`), `<<` and `>>`.

##### Methods whose parameters have default values:

This is the same as when C# calls a function with a default value. If the given actual parameters are less than the formal parameters, the default values will be added.

##### Variable parameter methods

For the following C# parameter:

```csharp
public void VariableParamsFunc(int a, params string[] strs) { }
```

You can call it in Lua this way:

```lua
testobj:VariableParamsFunc(5, 'hello', 'john')
```

##### Use extension methods

Lua can use extension methods after their declaring type is configured with LuaCallCSharp or ReflectionUse. See [configuration](Configure_EN.md).

##### Generic (template) methods

The simplest way is a C# method of your own that is not generic and calls the generic one, for example an extension method. `xlua.get_generic_method` picks a generic method and its type arguments from Lua; see [the API reference](XLua_API_EN.md#xluaget_generic_method), and [the FAQ](Faq_EN.md#can-i-call-generic-methods) for what a phone can run.

##### The Enumerated Type

Enumerated values are just like static properties of the enumerated type.

```lua
testobj:EnumTestFunc(CS.Tutorial.TestEnum.E1)
```

The EnumTestFunc function parameter shown above is the Tutorial.TestEnum type.

Enum has a __CastFrom method. This implements conversion from an integer or string to an enumerated value. For example:

```lua
CS.Tutorial.TestEnum.__CastFrom(1)
CS.Tutorial.TestEnum.__CastFrom('E1')
```

##### Delegate use (call, +, -)

Call C# delegate: This is the same as calling the ordinary Lua function.

+ operator: This corresponds to the C# + operator. It combines two calls into a call chain, and the right operand can be of the same type as the C# delegate or Lua function.

- operator: In contrast to +, this removes a delegate from the call chain.

> PS: The delegate property can be set with a Lua function.

##### Events:

For example, testobj has the following event definition: public event Action TestEvent;

Add event callbacks

```lua
testobj:TestEvent('+', lua_event_callback)
```

Remove event callbacks

```lua
testobj:TestEvent('-', lua_event_callback)
```

On a struct, the handler is stored in the struct that the Lua value holds. A struct read from a field or property is a copy, as in C#: `holder.Inner:TestEvent('+', f)` changes only Lua's copy, so assign it back (`local inner = holder.Inner; inner:TestEvent('+', f); holder.Inner = inner`).

##### Wait in a script: coroutines

`util.cs_generator` turns a Lua function into an `IEnumerator`, which Unity runs like a coroutine of C#. `coroutine.yield` in it is C#'s `yield return`:

```lua
local util = require 'xlua.util'

behaviour:StartCoroutine(util.cs_generator(function()   -- behaviour: any MonoBehaviour of the scene
    for wave = 1, 3 do
        print("wave " .. wave)
        coroutine.yield(CS.UnityEngine.WaitForSeconds(2))
    end
    coroutine.yield(nil)                                -- one frame
    print("no more waves")
end))
```

It needs this configuration. C# calls the Lua function through `IEnumerator`, and `StartCoroutine` belongs to `MonoBehaviour`: `[LuaCallCSharp]` on your own class does not cover its base class, which Lua then reaches through reflection, much slower in a player:

```csharp
[assembly: CSharpCallLua(typeof(System.Collections.IEnumerator))]
[assembly: LuaCallCSharp(typeof(MonoBehaviour), typeof(WaitForSeconds))]
```

- `coroutine.yield(2)` waits one frame, not two seconds: Unity takes a number for "the next frame".
- `StartCoroutine(function() ... end)` without `cs_generator` passes null, and Unity throws a `NullReferenceException`.
- `attempt to yield from outside a coroutine`: the function runs in a call from C#, such as `Update`, and cannot wait there.
- An error in the function ends the coroutine and is logged by Unity, with the line in Lua.

##### Support for 64-bit integers

In Lua 5.3 and later builds, C# long and ulong use native 64-bit Lua integers. In LuaJIT builds, xLua supplies a 64-bit integer extension and maps both types to userdata.

The userdata holds a signed int64: a ulong reaches Lua with the same bits as a long, so `UInt64.MaxValue` prints `-1`. For unsigned operations and comparisons, use the uint64 API described in [the API reference](XLua_API_EN.md). A LuaJIT plugin built with `-DUINT_ESPECIALLY=ON` keeps ulong as a separate unsigned kind instead; it prints with a `U` suffix (`18446744073709551615U`), and mixing it with a signed value in one operation raises "type not match".

###### What works on LuaJIT

- `+`, `-`, `*`, `/`, `%`, `^` and unary `-`, with an int64 or a Lua number on either side. A number is truncated to an integer first. `+`, `-` and `*` wrap on overflow; `/` and `%` truncate toward zero, like C#.
- `==`, `<`, `<=`, `>` and `>=` between two int64 values.
- `tostring(x)`, and `..` with a string or a number on either side: `"id " .. x` and `x .. "!"` give the `tostring` text.
- Passing an int64 or a number to a C# `long` or `ulong` parameter, field or property.
- The `uint64` helpers that LuaJIT builds add for the operators Lua 5.3 has: `uint64.band`, `bor`, `bxor`, `bnot`, `lshift`, `rshift`, `arshift` and `idiv` (floor division, `//`). See [the API reference](XLua_API_EN.md#unsigned-64-bit-is-supported) for their exact rules. Lua 5.3 and later builds do not have them; use the operators there.

###### What does not work, and what to use instead

Lua 5.1, the language LuaJIT implements, calls `__eq` and `__lt` only when both operands are userdata (or both tables). An int64 compared with a plain number never reaches xLua's code:

| Code | Result on LuaJIT | Use instead |
|-|-|-|
| `x == 1` | always `false`, no error | `uint64.compare(x, 1) == 0`, or `x == 0 * x + 1` |
| `x < 1`, `x >= 0` | error: attempt to compare userdata with number | `x < 0 * x + 1` (signed order), or `uint64.compare(x, 1) < 0` (unsigned order) |
| `t[x]` with an int64 key | every int64 is a distinct key, even when two are equal | `t[tostring(x)]` |
| `string.format("%d", x)` | error: number expected, got userdata | `string.format("%s", tostring(x))` |
| `x + 2^63` | a number of 2^63 or more saturates to 2^63 - 1 before use | `uint64.parse("9223372036854775808")` for the constant (the unsigned kind with `UINT_ESPECIALLY`) |

`0 * x + 1` turns the number into an int64 of the same kind as `x` (signed, or unsigned with `UINT_ESPECIALLY`), so the comparison runs xLua's metamethod. `uint64.compare` orders values as unsigned, so a negative long compares greater than every non-negative one; use it for ulong values and for equality. A number above 2^53 has already lost precision before xLua sees it, so build large constants with `uint64.parse` rather than a number literal.

##### Automatic conversion between C# complex types and tables

For a C# complex type with a parameterless constructor, a table can be used directly as a substitute on Lua. The table corresponds to a public field of a complex type. It supports function parameter transfer, property assignment, etc. For example:
The definition of B structure (type also supported) on C# is as follows:

```csharp
public struct A
{
    public int a;
}

public struct B
{
    public A b;
    public double c;
}
```

A type has this member function:

```csharp
public void Foo(B b) { }
```

Lua can call it in this way:

```lua
obj:Foo({b = {a = 100}, c = 200})
```

##### A struct from a property is a copy

`enemy.Position` gives Lua a copy of the `Vector3`, as in C#. A change to the copy does not reach the enemy, and there is no error (C# refuses to compile the same line). Change the copy and assign it back, or assign a new one:

```lua
enemy.Position.x = 1            -- changes a copy that nobody keeps

local position = enemy.Position
position.x = 1
enemy.Position = position
```

##### Get type (equivalent to C#'s typeof)

For example, you can get the type information of the UnityEngine.ParticleSystem type this way:

```lua
print(typeof(CS.UnityEngine.ParticleSystem))
```

##### "Strong" conversion

Lua is dynamically typed, so it does not use C#-style static casts. However, there's something similar: tell xLua to call an object with the specified generated code. Under what circumstances will it be used? The answer is that, sometimes third-party libraries expose an interface or an abstract type. The implementation type is hidden, so we cannot generate code for the implementation type. This implementation type will be identified by xLua as the ungenerated code and accessed via reflection. Frequently calling it will affect performance significantly. We can add this interface or abstract type to the generated code, and then specify using the generated code to access objects:

```lua
cast(calc, typeof(CS.Tutorial.ICalc))
```

The above example specifies using the generated code of CS.Tutorial.ICalc to access the calc object.

