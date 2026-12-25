# Migrating from Tencent/xLua

Behaviour that differs from upstream [Tencent/xLua](https://github.com/Tencent/xLua),
for projects moving to xlua-ng. Start with [UPGRADING.md](UPGRADING.md), one page
with what most projects meet. Fixes of upstream bugs, with issue links,
are listed in [UPSTREAM.md](../UPSTREAM.md); this page covers what can change
how existing code behaves. Every behaviour change is added here when it lands.

This page is a reference: look up what you met, do not read it through. Where an
entry says "Regenerate code", there is nothing to do any more: the source generator
writes its code whenever Unity compiles.

| You look for | Section |
|---|---|
| A call that gives another result or error than before | [Changes in every build](#changes-in-every-build) |
| A define that switches something on or off | [Opt-in defines](#opt-in-defines-no-change-unless-defined), [Presets](#presets) |
| Libraries, build scripts, Lua modules in C | [Native plugins](#native-plugins) |
| What came in place of **Generate Code**, and how to move | [Generate Code removed](#generate-code-removed), [Converting configuration lists](#converting-configuration-lists) |
| Attributes, and what the source generator writes | [Configuration attributes](#configuration-attributes), [Source generator](#source-generator-preview) |
| Asmdefs and the package | [xLua in its own assemblies](#xlua-in-its-own-assemblies-asmdefs-the-default), [UPM package](#upm-package-preview) |
| Hotfix, the memory tools and the other tools | [Tooling](#tooling) |
| The sandbox for scripts you do not trust | [XLua.Core and LuaScript](#xluacore-and-luascript) |

## Runtime defaults

- **Lua version:** the default is Lua 5.5.1. Upstream's
  default is Lua 5.3.5; it also builds 5.4.1 and LuaJIT.
  Lua 5.4.9, 5.3.6 and LuaJIT 2.1 remain available; see
  [build/README.md](../build/README.md). Lua 5.4 and 5.5 change some
  language rules compared with 5.3, so read the Lua manuals' "Incompatibilities
  with the previous version" sections.
- **Native build:** Release by default when the CMake generator is
  single-config.

## Changes in every build

| Area | Upstream | xlua-ng | Commit |
|---|---|---|---|
| `xlua.cast(obj, type)` | Accepted any value and attached the type's metatable, which gave a broken object for tables, numbers or unrelated types | Accepts only a C# object that is an instance of the type (its own type, a base class or an implemented interface); anything else raises a Lua error | `fix(runtime): accept xlua.cast only for C# objects of the target type` |
| `xlua.setmetatable` / `metatable_operation` set | The new metatable lost xLua's tag and `__gc`, so the object stopped being recognised and its C# side was never released | The tag and `__gc` are copied into the new metatable | `fix(runtime): keep the bridge tag and __gc in xlua.setmetatable` |
| `LuaFunction.SetEnv`, `DoString`/`LoadString` with an env (Lua 5.3+) | Replaced upvalue 1, which in a closure can be a captured local. A closure's env change also changed the globals of the whole chunk that defined it | Sets the function's own `_ENV`; other closures of the chunk keep theirs. C functions and functions without `_ENV` are left unchanged | `fix(native): set a function's _ENV, not upvalue 1, in lua_setfenv` |
| Lua number to C# `uint` (arguments, `uint32` struct fields) | Undefined float cast; results differed by CPU (e.g. -1.5 gave 0 on arm64) | A float is truncated and wraps modulo 2^32, like the integer it truncates to; NaN and values outside the 64-bit range give 0. Every `uint` slot now follows the integer rule in the next rows; this rule remains only for wrappers generated before it | `fix(native): convert floats to uint32 without undefined casts` |
| Lua number to a C# integer parameter, field, property or indexer (`sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`, `char`) and to an integer struct field from `xlua.genaccessor` | A float with a fraction was cast without a check: `Foo(2.75)` passed 0 on Lua 5.3+ (2 for `uint`) and 2 on LuaJIT; NaN and infinities gave 0 or a CPU-dependent value; on LuaJIT a numeric string gave 0 for `long` and `ulong`. Overload checks accepted any number, so `Foo(int)` declared before `Foo(double)` took 2.75 | Lua 5.3's rule on every runtime, LuaJIT included, and in reflection, emitted and generated wrappers: an integer, a float with an integer value (`3.0`) or a numeric string that converts to one (`"12"`) is accepted; a fraction, NaN, an infinity or a value outside the 64-bit range raises `bad argument #n to 'Foo' (number has no integer representation)` (from C# wrappers inside a `c# exception:` error). Integral values outside the C# type's range still wrap (`Byte(300)` is 44, `UInt(-1)` is 4294967295). An integer overload now matches only a number with an integer value, so `Foo(2.75)` picks `Foo(double)`; which overload wins when several match changed later (overload selection row below). The other integer slots got the same rule later (next row). Native bridge version 107: rebuild the plugins and regenerate code | `fix(native): convert Lua numbers to integers by Lua 5.3's rule`, `fix(runtime): apply Lua's integer rule to C# integer parameters and fields` |
| Lua number to the other C# integer slots: array elements and indices (`arr[i] = v`, `arr[i]`), Lua tables converted to arrays, `List<T>`, `Dictionary<K, V>` values and struct fields (reflection and `[GCOptimize]`), `params` arrays, nullable integers, enums and `Enum.__CastFrom`, and values C# reads from Lua: delegate and interface results and out values, `LuaFunction.Func`/`Call` results, `LuaTable.Get`, `GetInPath`, `ForEach` and `Cast` | As in the row above before its change: a float with a fraction became 0 (Lua 5.3+) or the truncated value (LuaJIT), NaN and infinities 0 or a CPU-dependent value. A 64-bit enum got only the low 32 bits of a number. A `List<int>` or `Dictionary<_, int>` value with a fraction was left out silently (since the row above), and a delegate result that failed to convert could leave its results on the Lua stack | The same rule on every runtime and binding path (reflection, emitted, generated, `GEN_CODE_MINIMIZE`, source generator). A `params` element names its argument (`bad argument #2 to 'Foo' (number has no integer representation)`); the other slots throw `InvalidCastException: number has no integer representation`, which Lua sees inside the wrapper's `c# exception:` error and C# callers (delegates, `LuaTable`, `LuaFunction`) receive as is. Values of other types are still left out of a `List` or `Dictionary`, and `Dictionary` keys and `LuaTable.ForEach`/`GetKeys` keys still only select entries (`[1.5]` is not an `int` key). An enum takes all 64 bits of its underlying type. The delegate and interface bridges read their results inside `try`/`finally`, so a failed conversion restores the Lua stack. Integral values outside the type's range still wrap unless `XLUA_STRICT_INT_RANGE` is defined (opt-in defines below); an array index and the position in a list raise since the change listed further down. Regenerate code | `fix(runtime): apply Lua's integer rule to the other integer slots`, `fix(generator): read integer results by the integer rule inside try/finally` |
| Overload selection: a method, constructor, indexer or operator with several overloads that match the arguments, on every binding path (reflection, CodeEmit, source generator, `GEN_CODE_MINIMIZE`) | The first matching overload in the wrapper's order won: declaration order through reflection and CodeEmit, the generators' order (primitive parameters first) in generated code. `Foo(3)` called `Foo(double)` when it was declared before `Foo(int)`, `Foo(object)` declared first took every value, `Foo(Base)` declared first took a `Derived`, and the reflection and generated paths could call different overloads for the same arguments | The best match wins, as C# overload resolution would choose for the Lua value's natural type, in every preset. A Lua integer prefers `int`, then `long`, then the other integer types, then `double`, `float` and `decimal`; an integer outside the `int` range prefers `long`. A float prefers `double`, then `float`, then `decimal`; a float with an integer value (`3.0`, `6 / 2`) is a float on Lua 5.3+ and prefers `double` over `int`, while LuaJIT, which has no integer subtype, treats it as the integer 3. A string prefers `string` over `byte[]`; a C# object its own class over a base class (the nearer one first), an interface and `object`; `object` is the last choice for any value, and `T` comes before `T?`. A `params` array or a default value is used only when no overload matches as well. nil, tables and functions still go to the first matching overload. With several arguments the costs add up, so where C# reports an ambiguity (`Foo(int, object)` and `Foo(double, string)` for `(1, "x")`) the cheaper total wins and equal totals keep the old order. Examples: `Mathf.Max(3, 5)` now calls `Max(int, int)` and returns an integer; `Foo(2^40)` with `Foo(int)` and `Foo(long)` calls `Foo(long)` instead of wrapping. To keep a specific overload, call it through a wrapper with its own name or `xlua.tofunction` (FAQ). Native bridge version 110 (`xlua_number_kind`): rebuild the plugins and regenerate code | `feat(native): add xlua_number_kind for overload selection`, `fix(runtime): call the overload that fits the arguments best`, `fix(generator): choose overloads by the best fit in generated wrappers` |
| Struct field setters from `xlua.genaccessor` | Converted any value, so `nil`, a boolean, a table, a function or a non-numeric string stored 0. On LuaJIT a numeric string stored 0 in a 64-bit field | Accept a number or a string Lua converts to a number, and on LuaJIT an int64/uint64 for a 64-bit field. Anything else raises `bad argument #2 (number expected, got <type>)` and leaves the field unchanged. Numbers convert as before; integer fields then got the integer rule in the row above | `fix(native): reject non-numeric values in struct field setters` |
| Private overloads through `xlua.private_accessible` | Each overload could be listed several times; a single private overload lost its direct call and rejected arguments that a public method accepts | Each method is listed once and behaves like a public one | `fix(xlua-ng): list each method once in private_accessible wrappers` |
| A type wrapped by reflection, with a method whose name starts with a letter that comparisons by culture skip (`U+0640`) and goes on like an operator (`op_`) | Names were compared by the rules of the device's language: the type could not be used at all (`KeyNotFoundException`) | Names are compared by their characters, on every device alike. The first `LuaEnv` is also about 12% faster in an IL2CPP player, unless the game loads the language tables itself | `fix(runtime): compare member names by their characters` |
| A type wrapped by reflection, with an ordinary method whose name starts with `op_` | The type could not be used at all (`KeyNotFoundException`) | The method is a method like any other | `fix(runtime): take only operators for operators` |
| First call of a method of a type wrapped by reflection | The parameters of all methods were analysed when a script first reached the type | Each method's are analysed at its first call, so reaching the type is faster and that call slower (IL2CPP on a PC: 50 types 11.5 to 7.8 ms, about 3 us more per method called). An error in the analysis, such as a default value that cannot be converted, comes at the call and no longer when the type is reached | `perf(runtime): analyse a reflected method when it is called` |
| Lua strings to C# | `PtrToStringAnsi`; invalid UTF-8 could throw ([#1203](https://github.com/Tencent/xLua/issues/1203)) | Decoded as UTF-8 with replacement characters on every build | `fix(xlua-ng): decode Lua strings as UTF-8 with replacement characters on every build` |
| C# `in` and `ref readonly` parameters | Treated like `ref` | Passed as inputs. Members the editor's Roslyn cannot call are skipped. Indexers with such a key also work through reflection (IL2CPP players or `FORCE_REFLECTION` without a generated wrapper), where `x[k] = v` failed with "no such field" | the `in`/`ref readonly` commits in the history, `fix(runtime): index by an in key through reflection` |
| Members with `ref struct` or pointer types | Could break emitted or reflection wrappers | Skipped | `fix(xlua-ng): skip ref struct and pointer members in emitted and reflection wrappers` |
| Calling a C# function whose wrapper was tampered with through `debug.setupvalue` | Upvalue 1 replaced: crashed (a NULL call, or a C closure called with the upvalues of the wrapper, the C# function itself without end). The error flag (upvalue 2) set on a function that left nothing on the stack: raised the function itself as the error object on Lua 5.x; on LuaJIT raised a meaningless number or crashed | Raises a Lua error, for the error flag "invalid c# function: the error flag is set without an error object". Only a C function without upvalues is still called. `debug.setupvalue` on a C# function stays unsupported | `fix(native): raise instead of calling NULL in csharp_function_wrap`, `fix(native): raise a message when a C# error flag has no error object`, `fix(native): call no closure in place of a C# function` |
| Reading a static member of a class after `debug.setupvalue` put another value than a table into the class's `__index` closure, where its static fields were | Crashed: the value was read as a table | The class then has no static fields; the lookup goes on to the base class | `fix(native): read a class's static fields only from a table` |
| `LuaEnv` construction | The first internal `DoString` ran with a nil error handler | The error handler exists before any Lua code runs | `fix(runtime): create the Lua error handler before the first DoString` |
| `tdr` module (`Resources/tdr/tdr.lua.txt`) | A wrapper around Tencent's `libtdrlua`, a native module that was never published, so `require 'tdr'` always failed | Removed. For binary messages use `string.pack`/`string.unpack` (example in [ECOSYSTEM.md](ECOSYSTEM.md#stringpack-and-stringunpack)) or [lua-protobuf](https://github.com/starwing/lua-protobuf); see [research/tdr.md](research/tdr.md). **XLua/Validate Setup** lists a `Resources/tdr/tdr.lua.txt` left by an in-place upgrade | `feat(runtime): remove the tdr and perf.memory modules` |
| `perf.memory` module (`Resources/perf/memory.lua.txt`) | `snapshot()` and `total()` only raised "use memory leak checker instead!" | Removed; `require 'perf.memory'` fails with "module not found". `collectgarbage('count')` gives the Lua heap size. **XLua/Validate Setup** lists a `Resources/perf/memory.lua.txt` left by an in-place upgrade | `feat(runtime): remove the tdr and perf.memory modules` |
| `xlua.util` and `perf.profiler` | Lua files in `Assets/XLua/Resources`, found by the Resources searcher | Embedded in the xLua assembly (`EmbeddedModules.cs`) and found by a searcher placed right after the Resources searcher, so `require` works with custom loaders only, without the StreamingAssets searcher and outside Unity. `Assets/XLua/Resources` is gone; a project that edited those files keeps its copy in any `Resources` folder, which still takes precedence, as does a custom loader. An upgrade that copies the new xLua over the old one leaves `Resources/xlua/util.lua.txt` and `Resources/perf/profiler.lua.txt` behind, and they then replace the embedded modules: run **XLua/Validate Setup**, which lists them, and delete them unless you edited them on purpose. Chunk names stay `@xlua/util.lua` and `@perf/profiler.lua` | `feat(runtime): embed xlua.util and perf.profiler in C#` |
| `xlua_newstruct` with a negative size (native C export; no C# code calls it) | Sizes -8 to -1 allocated fewer bytes than the struct header and set a length near 2^32, so the struct accessors could write past the userdata; smaller sizes raised a memory error | Pushes `nil` and returns `NULL`; the stack still grows by one. Sizes of 0 and above are unchanged | `fix(native): reject a negative size in xlua_newstruct` |
| A Lua function passed as a delegate type with more than four parameters that is not in `CSharpCallLua` and has no bridge with its signature, outside Unity (`XLUA_GENERAL`) | `IndexOutOfRangeException` from the generic delegate fallback | `InvalidCastException: This type must add to CSharpCallLua: <type>`, as in Unity builds | `fix(runtime): reject delegates with five or more parameters in the generic fallback` |
| `\|` and `&` on enums whose underlying type is `ulong` (Lua 5.3+) | A value above `long.MaxValue` (the top bit set) raised `c# exception in Enum BitwiseOr: System.OverflowException` | The bits are combined as `ulong`, so `Flags.Low \| Flags.High` works for every value. Other underlying types are unchanged | `fix(runtime): combine ulong enum values without overflow in bitwise operators` |
| `[BlackList]` `List<List<string>>` entries in emitted wrappers (types without generated code on Mono, e.g. in the Editor before **Generate Code**) | An entry applied only to types in xLua's own assembly or mscorlib (`Type.GetType` without an assembly name). Entries for types in another assembly (an assembly definition, a DLL, or outside Unity) were ignored, so those members stayed callable from Lua while generated code left them out | The type is looked up in every loaded assembly, so the emitted wrappers leave out the same members as generated code. An entry whose type is not found is still ignored | `fix(runtime): apply BlackList entries to types in other assemblies in emitted wrappers` |
| `[BlackList]` in emitted and reflection wrappers, in the Editor and outside Unity (`XLUA_GENERAL`): types without generated code, including types without `[LuaCallCSharp]` in a project with generated code, non-public types, the .NET Standard 2.0 Editor profile, `FORCE_REFLECTION` and the members `xlua.private_accessible` adds | Emitted wrappers ignored `Func<MemberInfo, bool>` filters and matched entries with their own rules: parameter types by `FullName` (so an entry with a generic parameter type such as ``System.Collections.Generic.List`1[System.Int32]`` did not match), constructor entries with parameter types never. Reflection wrappers applied no `[BlackList]` at all, neither the attribute nor entries nor filters. Members that generated code leaves out stayed callable from Lua, for example `Dictionary<,>.TryAdd` with `ExampleConfig`'s `MethodFilter` | Both apply the attribute, the entries and the filters with the generator's rules (`BlackListRules`: type and parameter type names as `Type.ToString()` gives them; an entry or filter that matches a property accessor `get_X`/`set_X` hides that direction only), so they leave out the same members as generated code. An entry with an assembly-qualified parameter type now matches nowhere; write it as **XLua/Validate Setup** expects. A filter that throws is logged once per filter and the member stays. Players read no configuration then (since 2026-10-19 they read the attribute forms; see below) | `fix(runtime): apply [BlackList] filters in emitted and reflection wrappers` |
| A `[DoNotGen]` method with an extension method of the same name, in generated code | The lazy member wrapped only the type's own methods: `o:Method("x")` called `Method(int)` with a converted argument instead of `Method(this T, string)`. If the own method was static, or the name was only an extension method's, the extension method was not callable at all. Emitted and reflection wrappers had both | The generator registers a lazy instance member for such a name and lists its extension methods in `XLuaGenAutoRegister`; the lazy member takes the static methods for the class and the instance and extension methods for objects, like the other wrappers. Regenerate code | `fix(generator): keep extension methods of [DoNotGen] methods callable` |
| `xlua.private_accessible(T)` on a type with an extension method that shares its name with a public method | The extension method replaced the public overloads: `o:Method(1)` called `Method(this T, string)` with `"1"` | The public overloads stay | `fix(runtime): keep extension overloads after xlua.private_accessible` |
| `[GCOptimize]` structs with a non-public instance field: a property, a `record struct`, `DateTime`, `int?` (also as a field of another struct) | The public fields and `[AdditionalProperties]` were copied, the rest was lost without a word: `new Point { X = 42 }` with `public int X { get; set; }` came back from Lua with `X == 0` | Pushed boxed, so the value is whole, with warning `XLSG010`, which names the field or property. The struct is packed as before when an `[AdditionalProperties]` property has the name and type of each hidden field (`origin` for `m_Origin`, `_origin` or `origin`; `Ray`, `Bounds`) or public fields overlap it (`Color32`). A `PackAsTable` struct with such a field is an object for Lua, no table | `fix(generator): box GCOptimize structs with hidden state` |
| `[GCOptimize]` structs that cannot be packed field by field and have no reference inside: `RaycastHit`, `DateTime`, `int?` in a field, a `record struct` of numbers, a private or readonly field | Boxed, with warning `XLSG010` (the row above) | Copied as bytes: no garbage in C#, and no object that Lua's collector has to find. No warning. Values and errors are the same | `perf(generator): copy structs without references as bytes` |
| An assembly with generated bindings that is loaded while the game runs, such as a hot-update assembly | Its bindings were registered only if nothing else had registered any before the first `LuaEnv`. Otherwise its wrappers were ignored without a word: calls went through reflection, `CS.` did not find its types in an env made before, extension methods were nil, and its delegates and interfaces raised `InvalidCastException` | Registered at the next `LuaEnv`, or when an env first uses a type, delegate or interface that is new to it. On a runtime that does not raise `AppDomain.AssemblyLoad`, call `LuaEnv.RegisterAssembly(assembly)` after loading it. What an env has already looked up stays: a struct that Lua holds from before cannot be passed to the new code (`unpack fail`), a type it has used does not get extension methods from the new assembly, and a `CS.` path that was not found stays a namespace. A new `LuaEnv` has both | `fix(runtime): register assemblies loaded after the first LuaEnv` |
| `pairs` over a C# collection (Lua 5.3 to 5.5) | Ran in Lua and reached the enumerator by reflection: about 2,700 bytes of C# garbage for a `List` of ten numbers | Runs in C# through `IEnumerable`: no garbage for each number, one box for each element of another value type. The keys and values are the same; in an `ArrayList` or a `List<object>`, each element that is a `KeyValuePair` gives its key and value, the others their index and themselves. A pair whose key is null no longer ends the loop: it comes whole, with its index as the key. An exception inside the loop now starts with `c# exception in pairs:`, and the second value that `pairs` returns is xLua's own object, not the enumerator | `perf(runtime): walk collections without reflection` |
| A public member that a `[LuaCallCSharp]` class inherits from a class without configuration, such as `GetComponent` of a `MonoBehaviour`, in a player | Stripped when no C# calls it: `attempt to call a nil value`, although it works in the Editor | Kept: the source generator lists these members for `link.xml`, except generic methods. About 42 KB of code and 15 KB of metadata for the base classes of a `MonoBehaviour`, once (x64, before compression). Not in the minimal preset without `XLUA_REFLECTION`, where an unconfigured class raises an error | `fix(generator): keep the members that a configured class inherits` |
| `Rect`, `Vector2Int`, `Vector3Int` and `Color32`, with generated code | A boxed C# object in Lua: garbage in C#, and work for Lua's collector | On xLua's own `[GCOptimize]` list, as `Vector3`: Lua holds a copy. A script reads and sets it as before, and a table such as `{x = 1, y = 2}` now makes one. Another Unity struct joins with `[GCOptimize]` in your own list, for 12 to 17 KB of code each | `feat(runtime): copy more of Unity's value types` |
| `xlua.hotfix` on an accessor of a property with `[AdditionalProperties]`, in a struct with `[GCOptimize]` | The patch was called again to pass the struct to the patch, without end: the game crashed | Works. With `HOTFIX_ENABLE` such a struct of the game goes to Lua as bytes, which calls no accessor. Values are the same. Not for `PackAsTable` | `fix(generator): pass a struct to a patch of its own property` |
| A `[GCOptimize]` struct with `Pack = 1`, 2 or 4 or an explicit layout, on ARMv7 (32-bit Android) | Reading it from Lua wrote a `double` or `long` field through an address that is not aligned: a bus error | Works. x64 and ARM64 allowed it | `fix(generator): read fields that are not aligned into locals` |
| A delegate type with `[LuaCallCSharp]` | The configuration did nothing for a delegate; Lua called it by reflection, which boxes the arguments | Lua calls it through generated code. The results and errors are the same, except that a wrong argument for a delegate with default values names `D.Invoke` | `perf(generator): call delegates without reflection` |
| `pairs` over a C# array (Lua 5.3 to 5.5) | `bad argument #1 to 'for iterator' (table expected, got userdata)`, while `pairs` over a `List` worked | Gives the index, from 0, and the element, as for a `List`, without garbage of its own. LuaJIT's `pairs` takes tables only: use `arr.Length` | `feat(runtime): iterate C# arrays with pairs` |
| Error texts: setting a member that the class does not have, `typeof(nil)`, and `require` with a `.lua` extension | `cannot set hp, no such field` without a line; an error inside xLua's own code (`[string "Init"]:60: attempt to index a nil value (local 't')`); a list of places without a reason | The first names the script line and the class after the old text; `typeof` says what it needs, at the line that called it; the list says to leave out the extension | `fix(runtime): say more in three beginner errors` |
| Internal `[CSharpCallLua]` delegates and interfaces, with generated code | No bridge and no diagnostic: `InvalidCastException` on first use | Bridged, by internal classes of the same assembly | `fix(generator): bridge internal CSharpCallLua types` |
| `new LuaEnv()` without generated bridges when a `[CSharpCallLua]` delegate has a function pointer parameter (`delegate*<...>`, .NET 8 and later) | `ArgumentNullException` in `CodeEmit`, which ended the process | The delegate gets no bridge; converting a function to it raises `InvalidCastException`. Delegates with pointer or ref struct parameters are left out in the same way | `fix(runtime): leave function pointers out of the emitted bridges` |
| `nuint` (`UIntPtr`) members of a bound class, on every binding path | A constant made the whole class unusable (`No support type System.UIntPtr`), a parameter raised `NullReferenceException` in a generated wrapper, a field or result raised at its first use | Left out, as pointers are; the generator reports each one (info `XLSG004`). `nint` works. `[GCOptimize]` structs keep their `UIntPtr` fields when they pass through Lua | `fix(generator): leave out members that C# or xLua cannot call` |
| Extension methods for a type whose wrapper is in another assembly | Not found: `attempt to call a nil value (method 'X')` | Found, unless the wrapper has a member of that name | `fix(runtime): find extension methods of types wrapped elsewhere` |
| Methods with `[OverloadResolutionPriority]` (C# 13), with generated code | The wrapper chose an overload by its arguments, and its call was compiled to the overload with the higher priority | An overload that C# never calls because of a priority is left out (info `XLSG004`); reflection still calls it | `fix(generator): leave out members that C# or xLua cannot call` |
| Interface bridges (a Lua table as a `[CSharpCallLua]` interface) with an ordinary method called `get_X`, `set_X`, `add_X` or `remove_X`, an indexer renamed with `[IndexerName]`, or a property called `Item` without parameters | The emitted bridge (types without generated code on Mono) failed to load with `TypeLoadException` for the first two, and for the property called `Item` called the Lua function `get_Item`/`set_Item` instead of reading and writing the table's field `Item`. **Generate Code** left out methods called `add_X` and `remove_X` (the bridge did not compile) and stopped with "index out of range" on the other two | The emitted and generated bridges implement them as the source generator does: such methods call the Lua function of that name, an indexer calls its accessors' names (`get_At` for `[IndexerName("At")]`), and a property called `Item` is a field. Regenerate code | `fix(runtime): bridge interface members by kind, not by name` |
| Emitted delegate and interface bridges (types without generated code, in the Editor and outside Unity) with `THREAD_SAFE` or `HOTFIX_ENABLE` | Took no lock, unlike the generated bridges and `DelegateBridge`'s own methods, so threads that called Lua through them at the same time shared the env's Lua stack: wrong results, Lua errors or a crash | Every emitted bridge call (delegates, interface methods, properties, indexers, event `add`/`remove`) runs in `lock` on the env, as generated and source-generated bridges do. Owner decision of 2026-10-19. Cost with the defines: 12 to 15 ns per call on Mono 6.14 (M2 Pro), 6 to 16% of a bridge call; without them the emitted code is unchanged | `fix(runtime): lock the env in emitted delegate and interface bridges` |
| An emitted interface bridge whose Lua table has no function for the member (a method, an indexer accessor such as `get_Item`, an event `add_X`/`remove_X`) | `lua_pcall` raised "attempt to call a nil value" with a Lua traceback, while generated bridges raised "no such function X"; a callable table or userdata in the field was called | `no such function <name>` (a `LuaException`), as the generated and source-generated bridges; a field that is not a function is refused, callable tables included. Owner decision of 2026-10-19 | `fix(runtime): raise "no such function X" from emitted interface bridges` |
| A Lua table converted to a `[CSharpCallLua]` interface that has a generic method (its own or an inherited interface's), in the Editor or outside Unity (`XLUA_GENERAL`) | `TypeLoadException: VTable setup of type XLuaGenInterfaceImpl<n> failed` without generated code; with source-generated bindings, which give such an interface no bridge, `InvalidCastException: This type must add to CSharpCallLua` | `InvalidCastException: <interface> cannot be bridged to Lua: '<method>' is a generic method, which an interface bridge cannot implement`. Lua has no type arguments to call such a method with; the source generator already gives the interface no bridge (`'<method>' is a generic method`). Owner decision of 2026-10-19 | `fix(runtime): name the generic method when an interface cannot be bridged` |
| `xlua.get_generic_method(type, name, index)` | The index was read only when `lua_isinteger` was true: never on LuaJIT, and not for a float such as `1.0` on Lua 5.3+, so the first generic method of that name was used | Any number with an integer value selects the method, on every runtime | `fix(runtime): honour the method index of xlua.get_generic_method on LuaJIT` |
| LuaSocket (`socket`, `socket.core`) and `mime` | `LuaEnv` registered `socket` and `socket.core` as C# built-in libraries (`AddBuildin`) that called the `luaopen_socket_core` import, except in Switch and WebGL players. `mime.c` was compiled (and exported on Android and desktop) but `require "mime"` failed | `luaopen_xlua` puts `socket.core`, `socket`, `mime.core` and `mime` into `package.preload` when the native library contains them (CMake `XLUA_LUASOCKET` and `XLUA_MIME`, both on by default; see Native plugins below). C# imports nothing for them, so a library built without LuaSocket links on iOS with the same C#. `require "socket"` returns the same core module as before; `require "mime"` now works. `package.preload` lists the four names, and since the preload searcher runs before the built-in one, `AddBuildin` with one of those names no longer takes effect (upstream's `AddBuildin("socket", ...)` threw for the duplicate name); set `package.preload[name] = nil` first or build without the module. `LuaDLL.Lua.luaopen_socket_core` stays, as a C# method that runs the preload entry and pushes the module; without LuaSocket it raises `LuaSocket is not compiled into the xlua native library`. Which platforms have LuaSocket now depends only on the native build: the WebGL source build and the Switch build do not compile it, the Editor's library does | `feat(native): register LuaSocket and mime in package.preload`, `refactor(runtime): drop the C# LuaSocket registration and import` |
| An error inside an `xlua.util.cs_generator` coroutine | `coroutine.wrap` passed on the message only (with `util.lua`'s position in front on Lua 5.3+); the coroutine's frames were lost ([#1082](https://github.com/Tencent/xLua/pull/1082)) | A string error ends with the coroutine's traceback (`debug.traceback(co)`) and has no `util.lua` position in front; an error value of another type is raised unchanged, as before | `fix(runtime): keep the coroutine traceback in cs_generator errors` |
| String parameters of the native bridge imports outside Unity (`XLUA_GENERAL`): chunk names, global names, `LuaTable.GetInPath`/`SetInPath` paths, C# error messages | Marshalled by the runtime: UTF-8 on Mono and on .NET outside Windows, the ANSI code page on .NET Framework and .NET on Windows, where non-ASCII names and messages reached Lua garbled ([#1081](https://github.com/Tencent/xLua/issues/1081)) | Passed as UTF-8 bytes on every runtime, as Unity's Mono and IL2CPP already do. Unity builds are unchanged | `fix(runtime): pass UTF-8 strings to the native imports outside Unity` |
| The metatable of a C# type whose name is not ASCII (`luaL_newmetatable`), outside Unity (`XLUA_GENERAL`) on the .NET Framework and .NET on Windows | The import marshalled the type's name in the ANSI code page, while `luaL_getmetatable` looks it up as UTF-8, so the bridge did not find the metatable it had made and used `nil` as a table: undefined behaviour in the native library, an abort with `XLUA_APICHECK` ("table expected"); two types whose names differ only outside the code page could share one metatable ([#1081](https://github.com/Tencent/xLua/issues/1081)) | The name is passed as UTF-8 bytes, as the other imports are since the row above. Unity builds and ASCII names are unchanged | `fix(runtime): pass metatable names to luaL_newmetatable as UTF-8 outside Unity` |
| C# strings pushed to Lua with `NATIVE_LUA_PUSHSTRING` outside Unity (`XLUA_GENERAL`) on the .NET Framework and .NET on Windows | The `lua_pushstring` import marshalled every C# string (values, member and metatable names) in the ANSI code page, so characters outside it reached Lua as `?` ([#1081](https://github.com/Tencent/xLua/issues/1081), [#1179](https://github.com/Tencent/xLua/issues/1179)) | Passed as UTF-8 bytes, as the other imports are since the rows above. Unity builds and builds without the define are unchanged. As before, `lua_pushstring` ends a string at its first NUL. Owner decision of 2026-10-28 | `fix(runtime): pass NATIVE_LUA_PUSHSTRING strings as UTF-8 outside Unity` |
| `[CSharpCallLua]` types in dynamic assemblies (`AssemblyBuilder`), without generated code on the .NET Framework (`XLUA_GENERAL` tools, .NET Framework hosts) | Found by the type scan, which then was not kept: once the program had made any dynamic assembly, every later `LuaEnv` scanned all loaded types again. Mono and Unity already left dynamic assemblies out | Not found on the .NET Framework either: the `[CSharpCallLua]` scan and the other attribute scans (blacklists, extension methods, `[GeneratedBindings]`) skip `Assembly.IsDynamic` on every runtime, and the scan stays cached. Owner decision of 2026-10-28 | `fix(runtime): leave dynamic assemblies out of the attribute scans on every runtime` |
| A Lua table where a `UnityEngine.Object` type is expected (`GameObject`, `Component`, `Transform`, `MonoBehaviour`, `ScriptableObject`...): parameters, `ref` arguments, fields, properties, fields of a table converted to a class, `params` elements, delegate and interface results, `LuaTable.Get` and `Cast` | A class with a default constructor was made from the table field by field, so `SetPosition({}, 0, 0, 0)` added a new, empty GameObject to the scene, and a `MonoBehaviour` or `ScriptableObject` came out unusable (Unity warns); a type without a public constructor, such as `Transform`, got `null`. The overload check accepted the table, so it could pick the `UnityEngine.Object` overload over the intended one ([#918](https://github.com/Tencent/xLua/issues/918)) | A table raises, in every preset and on every binding path (reflection, emitted, generated, `GEN_CODE_MINIMIZE`, source generator): `bad argument #1 to 'SetPosition' (UnityEngine.GameObject expected, got table)` for a parameter, field or property that Lua sets (inside the wrapper's `c# exception:` error), `InvalidCastException: UnityEngine.GameObject expected, got table` for a value C# reads from Lua and for a `params` element of a generated or emitted wrapper (reflection wrappers name the argument). The overload check no longer takes a table for such a parameter, so `Pick({})` with `Pick(GameObject)` and `Pick(LuaTable)` calls the second. `nil` and C# objects pass as before, other classes still convert from tables, and a `List<GameObject>` leaves a table element out, as it does other values of the wrong type. The base class is found by its name, `UnityEngine.Object`. Generated code reads such parameters with the new `ObjectTranslator.GetUnityObjectArg`: regenerate code | `fix(runtime): refuse Lua tables for UnityEngine.Object types`, `fix(generator): read UnityEngine.Object arguments with GetUnityObjectArg` |
| `require` through xLua's searchers: custom loaders (`LuaEnv.AddLoader`, `SignatureLoader`), `Resources`, StreamingAssets, the embedded `xlua.util`, `perf.profiler` and `xlua.memory`, `AddBuildin` libraries | The searchers returned only the loader, so on Lua 5.4 and 5.5 `require` returned `nil` as its second value, and on Lua 5.3 and later the module's `...` was `(name, nil)` ([#1182](https://github.com/Tencent/xLua/pull/1182)) | The searchers return loader data, as Lua's own searchers do: the path a custom loader set through its `ref` argument (the chunk name without `@`), the `Resources` or StreamingAssets path (`a/b.lua`), the embedded module's file name (`xlua/util.lua`), and `":preload:"` for an `AddBuildin` library, as Lua 5.4 gives for `package.preload`. On Lua 5.4 and 5.5 `require` returns it as its second value and passes it to the module as its second argument; Lua 5.3's `require` passes it but returns only the module; LuaJIT's `require` passes only the name, so nothing changes there. Code that counts `select('#', ...)` in a module, or collects `require`'s results in a table constructor (`{require 'm'}`) or an argument list (`f(require 'm')`), sees the extra value | `fix(runtime): return the loader data from xLua's require searchers` |
| `perf.profiler` and `xlua.sethook` | On Lua 5.3, 5.4 and 5.5 every C# function's return reached the hook twice: from Lua's own return hook (with no third argument) and from the bridge's own report for LuaJIT (with `"[C#]"`). perf.profiler's report showed each C# function with twice its real CALLED count and half its real AVERAGE(MS). On every runtime, a C# return after `debug.sethook` had replaced the hook of `xlua.sethook` still called the `xlua.sethook` function and put its hook back | One call and one return event per C# call, the return with `"[C#]"` as the third argument, on every runtime; perf.profiler's counts and averages for C# functions are the real ones, and the source column still says `[C#]`. LuaJIT's events are unchanged. A hook set by `debug.sethook` stays in place. Code that halved the counts of C# functions to make up for the old output, or that counted returns without a third argument, must stop doing so | `fix(native): report each C# return once to the xlua.sethook profiler` |
| A userdata that is not one of xLua's where the bridge expects a C# object or struct, in the Editor, in Development Builds and outside Unity (`XLUA_GENERAL`): a foreign userdata as `self` (`obj.Method(file)` where `obj:Method()` was meant) or as an object argument, a userdata that only looks like a struct in the `xlua.genaccessor` accessors, a value a script stored in the userdata cache through `debug.getregistry` | The bridge read the first int of the userdata as an object handle, so it could reach another C# object; the accessors read and wrote any block with a struct header; the stored value was returned for that object | The bridge checks (`XLUA_BRIDGE_CHECKS`) refuse them: a method or field raises its usual `c# exception` error, `__tostring` gives `<invalid c# object>`, an accessor raises `invalid c# struct!`, and the cache entry is ignored. Correct scripts behave the same; where the checks run, an instance call, field or property access costs about 10 to 13 ns more. Release players leave the checks out and behave as upstream unless they define `XLUA_BRIDGE_CHECKS`; `XLUA_NO_BRIDGE_CHECKS` leaves them out everywhere (below). Until 2026-10-19 they were the opt-in defines `XLUA_CHECK_OBJECTS`, `XLUA_CHECK_STRUCT_ACCESSORS` and `XLUA_CHECK_OBJECT_CACHE`, which no longer exist | `feat(runtime): run the bridge checks in debug builds only` |
| A light userdata (a C# `IntPtr`, a native module's pointer) or a userdata smaller than an int where the bridge expects a C# object, for example `obj.Method(ptr)` where `obj:Method(ptr)` was meant | The bridge read an int at the address the light userdata holds, or past the end of the block: undefined behaviour that could name another C# object or crash | No object, in every build: the call raises its usual error and `__tostring` gives `<invalid c# object>` | `fix(native): read C# object handles only from full userdata` |
| `xlua.sethook` and `perf.profiler`: a function reached through a tail call (`return f()`) on Lua 5.3, 5.4 and 5.5 | `xlua.sethook` named the hook's event 4 `"tail return"`, its Lua 5.1 name; since Lua 5.2 that event is a tail call, the entry of the function `return f()` calls. perf.profiler took it for a return and counted the function once more for each tail call: 5 direct and 2 tail calls of one function reported CALLED 9 on PUC Lua and 7 on LuaJIT | The event is named `"tail call"` on PUC Lua, and perf.profiler counts it as a call that the function's `"return"` ends, so both runtimes report 7. LuaJIT reports a tail call as `"call"` and is unchanged. An `xlua.sethook` function that tested for `"tail return"` must test for `"tail call"` and take it as an entry; the function that made the tail call still gets no return event (its frame is reused), as before. On PUC Lua a C# function in a tail call is reported as `"call"`, as before; on LuaJIT perf.profiler does not count a C# function in a tail call, as before | `fix(native): name the tail call event of xlua.sethook "tail call"` |
| Adding or removing a handler of a struct's instance event from Lua (`s:Changed('+', f)`, `s:Changed('-', f)`) | The emitted wrappers (types without generated code on Mono: the Editor and `XLUA_GENERAL`) and the generated and source-generated wrappers added the handler to a copy of the struct and never stored it back, so the struct in Lua never raised it. The reflection wrappers (IL2CPP players without generated code, `GEN_CODE_MINIMIZE`) kept it | Every binding path stores the struct back into the Lua value after `'+'` and `'-'`, as struct field and property setters and method calls already did, so `s:Fire()` runs the handler. As in C#, a struct read from a field or property is a copy: `holder.Inner:Changed('+', f)` changes only Lua's copy, and the handler reaches `holder` after `holder.Inner = inner` | `fix(runtime): store a struct back after an event handler is added from Lua`, `fix(generator): store a struct back after an event handler is added from Lua` |
| `[BlackList]` in players' reflection wrappers: types without generated code (every type of an IL2CPP build without the source generator, types without `[LuaCallCSharp]`), `[ReflectionUse]` types and the members `xlua.private_accessible` adds | Ignored, so a member that generated code and the Editor leave out stayed callable from Lua in players | Players apply the attribute forms with the generator's rules: `[BlackList]` on the member and `[assembly: BlackList(...)]` (by type or by name) in any loaded assembly, read once per process at the first reflection wrapper (`GetCustomAttributes` on each assembly, no type scan). The `List<List<string>>` lists and `Func<MemberInfo, bool>` filters of static classes are still read only in the Editor and outside Unity: finding them takes a scan of every loaded type, and they usually live in an Editor folder. **XLua > Migrate Configuration to Attributes** turns them into assembly-level attributes in a player assembly, filters evaluated | `fix(runtime): apply [BlackList] attributes in player reflection wrappers` |
| A Lua table converted to a struct that sets none of its fields: `{}`, or a table whose keys are all misspelt (`Vector3.one - {X = 1}`) | Gave the struct's zero value ([#751](https://github.com/Tencent/xLua/issues/751)). From 2026-10-18 xlua-ng raised only with the opt-in define `XLUA_STRICT_STRUCT_TABLES` (in the minimal preset) | Raises in every preset (owner, 2026-10-19): `InvalidCastException: table sets none of the fields of UnityEngine.Vector3 (x, y, z)`. A partial table (`{x = 1}`) still converts, keys that are not fields are still ignored, classes are not checked, and the overload check still accepts any table for a struct parameter. Reflection, emitted and source-generated conversions. `XLUA_STRICT_STRUCT_TABLES` is gone and defining it does nothing. Where `{}` meant zero, pass the zero value (`CS.UnityEngine.Vector3.zero`, or `CS.UnityEngine.Vector3()` for any struct) or a table that sets the fields (`{x = 0, y = 0, z = 0}`) | `fix(runtime): raise for a struct table that sets none of its fields in every preset` |
| A delegate, hotfix or interface bridge, `LuaTable` or `LuaFunction` used after `LuaEnv.Dispose`, and `LuaEnv` members after it ([#999](https://github.com/Tencent/xLua/issues/999)) | Generated delegate and hotfix bridges passed a NULL state to `pcall_prepare` and the process crashed; the others threw `InvalidOperationException("this lua env had disposed!")`, `LuaEnv.Alias` a `NullReferenceException` | Every one throws `ObjectDisposedException` with the same message. It derives from `InvalidOperationException`, so existing `catch` blocks still match. A bridge reaches a disposed env when its holder released it (`Delegate.Target`) or a finalizer kept the delegate | `fix(runtime): throw ObjectDisposedException from bridges of a disposed LuaEnv` |
| A second `LuaEnv.Dispose()` | Threw `InvalidOperationException` from its first step (`FullGc`) | Does nothing, as `Dispose(bool)` already did | same commit |
| `LuaEnv.Dispose` from a C# function that Lua called, also from a coroutine or a `__gc` handler | Closed the state under the running call; the process crashed when the call returned | Throws `InvalidOperationException("a LuaEnv cannot be disposed while one of its calls runs")`, which reaches Lua as an error; dispose after the call has returned | `fix(native): protect table traversal, length and Dispose from raising through C#` |
| `LuaTable.ForEach`, `GetKeys` and `GetKeys<T>` when the action changed the table so that the current key is gone | Lua raised "invalid key to 'next'" with no handler: a `LuaException("unprotected error in call to Lua API (...)")` thrown through native frames, a crash where the runtime does not unwind them (IL2CPP) | A `LuaException` with Lua's message; the traversal stops | same commit |
| Lua 5.3: a new metatable for a table whose `__mode` is `"kv"`, during a garbage collection cycle | The collector could free the new metatable while the table still used it (heap use after free; a script reaches it with `setmetatable` and `collectgarbage` alone). Upstream bug "New metatable in an all-weak table can fool the GC", which Lua 5.4 fixed and 5.3.6, the last 5.3 release, keeps | Lua 5.4's fix is applied to the vendored Lua 5.3.6 (`build/LUA_PATCHES.md`) | `fix(lua): keep the new metatable of an all-weak table alive on Lua 5.3` |
| LuaJIT: a light userdata that `debug.setmetatable` gave the int64 metatable, read as a C# `long` or `ulong` or concatenated | The int64 checks read 16 bytes at the address the light userdata holds | Not an int64: it converts like any other light userdata, and `..` raises "attempt to concatenate" | `fix(native): accept only full userdata as LuaJIT int64 values` |
| An error in Lua code that C# called (`DoString`, `LuaFunction.Call`, delegates) after a script set the global `debug` or `debug.traceback` to something that is not a table or function | LuaEnv's message handler raised while it looked up `debug.traceback`, so C# got "error in error handling" instead of the error. On LuaJIT, with a hook that makes a protected call (`debug.sethook(function() pcall(f) end, 'c')`), the handler re-entered itself until the C stack overflowed | The handler builds the traceback itself (`luaL_traceback`, the same text as `debug.traceback`) when `debug.traceback` is not a function; a script's own `debug.traceback` is still called | `fix(native): keep the error message when a script replaced debug.traceback` |
| Lua 5.4: calling a value through a chain of `__call` metamethods (a table whose `__call` is a table with its own `__call`), also a cycle such as a table that is its own `__call` | Any chain length was followed. A cycle ran in C, with no hook between steps and the stack growing by one slot per step, for minutes until "stack overflow"; the instruction and time limits and `Interrupt` could not stop it | A chain longer than 2000 raises "'__call' chain too long", as `__index` chains longer than 2000 raise "'__index' chain too long; possible loop". Lua 5.5 has the same error for chains longer than 15; Lua 5.3 and LuaJIT accept only a function as `__call` | `fix(lua): limit chains of __call metamethods on Lua 5.4` |
| `LuaEnv.AddLoader` (`AddSearcher`) after a script set the global `package` to nil or another value, or gave `_G` an `__index` that raises | Looking up `package.searchers` raised with no handler: Lua's panic, a `LuaException` thrown through native frames (a crash where the runtime does not unwind them, IL2CPP) | The lookup runs under a protected call; `AddLoader` throws `Exception("Can not set searcher!")`, as it did for a `package.searchers` that is not a table | `fix(native): look up package.searchers under a protected call` |
| A `__len` metamethod that raises or returns a non-integer, for `LuaTable.Length`, `LuaEnv.AddSearcher` and a table passed for a C# array or `List<T>` (Lua 5.3 and later) | `Length` failed as above; a conversion raised across the converter's managed frames | `Length` throws a `LuaException` with the error; a conversion inside a call from Lua raises a Lua error with the C# exception's text. Lengths without an error are unchanged; LuaJIT keeps reading the raw length | same commit |
| Operators and indexers of `[LuaCallCSharp]` types in generated code (the source generator, plain and `GEN_CODE_MINIMIZE`) | `[BlackList]` (on the member, or an entry with the operator's parameter types) and `[Obsolete]` did not leave them out, while the emitted and reflection wrappers did | Left out in every binding mode. An entry `{type, "Item"}` names an indexer and `{type, "get_Item"}` its get accessor, also of a string-keyed indexer (its `get_Item` and `set_Item` methods), which a `[BlackList]` indexer now takes along in emitted wrappers too | `fix(generator): leave out blacklisted and obsolete operators, indexers and lazy members` |
| A member in both `[DoNotGen]` and `[BlackList]` (or `[Obsolete]`), in generated code | Registered as a lazy member, so Lua could call it; a lazy method also took the overloads `[BlackList]` names | Left out, as in the emitted wrappers; a lazy method takes only the overloads the other wrappers take | same commit |
| A public readonly field (`readonly`, not `static readonly` or `const`) in emitted and reflection wrappers: types without generated code | `o.F = v` wrote the field; generated code raised "cannot set F, no such field" | Raises as generated code does. `xlua.private_accessible` still writes non-public readonly fields | `fix(runtime): bind emitted and reflection wrappers as generated code` |
| Indexers in reflection wrappers: a private setter, `[BlackList]` on one accessor, two or more keys | A private setter was called, so `o[k] = v` wrote; a blacklisted accessor stayed; an indexer with two keys got one and threw `TargetParameterCountException`. Emitted wrappers also bound two-key indexers | As generated code: public accessors that `[BlackList]` leaves in, indexers with one key only | same commit |
| A binary operator with one overload in emitted and reflection wrappers, given an operand of another type (`a + 1` where only `T + T` exists) | The operand reached the operator as null (a `NullReferenceException` inside it, or a wrong result) | Raises "invalid arguments to right hand of + operator, need T!" (or "left hand"), as generated code does | same commit |
| An instance method called with something other than an object of its class as `self` (`o.Method({}, 1)` where `o:Method(1)` was meant) | Emitted wrappers made a new object from the Lua table and called the method on it; reflection wrappers raised `TargetException` | `NullReferenceException` for no object and `InvalidCastException` for an object of another class, as generated code raises | same commit |
| An event in reflection wrappers given a handler that is neither a function nor a delegate (`o:Changed("+")`, `o:Changed("+", 5)`) | nil raised "table index is nil" from inside C#, a Lua error through the managed frames after which Mono could crash on a later exception; a number could name the bridge of another Lua function or threw `KeyNotFoundException` | "#3 need System.Action!" as in generated code; an operator other than `+` or `-` raises "invalid arguments to T.Changed!". Emitted wrappers' "#3, need System.Action" reads the same now | same commit |
| Error texts of the reflection wrappers (IL2CPP players without generated code, types without `[LuaCallCSharp]`) | "invalid arguments to Method", "invalid arguments to .ctor", "c# exception:" with the message and ",stack:" and the trace, "try to get T.Item throw a exception:" for indexers, "c# exception in FixCSFunction:" for fields | The texts of generated code: "invalid arguments to T.Method!", "invalid arguments to T constructor!", "c# exception:" followed by the exception (its type, message and trace) | same commit |
| A missing argument for a `Nullable<T>` parameter (`o:F()` for `F(int? x)`) in generated and emitted wrappers | Read as 0 (`has 0`), while nil gave null | null, as nil gives and as in reflection wrappers | same commit |
| `XLUA_JUST_EXCLUDE_ERROR` in emitted wrappers and lazy members | Ignored: emitted wrappers left out every `[Obsolete]` member | Only `[Obsolete(..., true)]` members are left out, as in generated code | same commit |
| `[Obsolete]` members in reflection wrappers (IL2CPP players without generated code, types without `[LuaCallCSharp]`, the minimal preset with `XLUA_REFLECTION`) | Bound: Lua could call obsolete methods, constructors, operators, indexers, fields, properties and events that generated code and the Editor's emitted wrappers leave out | Left out as generated code decides (owner decision of 2026-10-28): every `[Obsolete]` member, `[Obsolete("...", false)]` included, or with `XLUA_JUST_EXCLUDE_ERROR` only `[Obsolete(..., true)]` ones. An obsolete overload drops out of its method's overloads, so a call it matched goes to another overload or raises "invalid arguments". The non-public members that `xlua.private_accessible` adds are unchanged | `fix(runtime): leave obsolete members out of reflection wrappers` |
| A parameter, field or property of a struct type (not a primitive, enum, `decimal` or `Nullable<T>`) given nil, a number, a string, a boolean or nothing, where no overload check rejects it (a method with one overload, a field) | Generated code threw `NullReferenceException`; emitted and reflection wrappers passed the struct's zero value | Raises `c# exception:System.InvalidCastException: T expected, got nil` (or `number`, `string`, `boolean`, `no value`) in every binding mode (owner decision of 2026-10-28). `Nullable<T>` parameters still take nil, an omitted optional parameter still gets its default, and overload selection is unchanged: nil never matched a struct overload. The same applies to `xlua.access(obj, "field", nil)` for a struct field. Where C# reads a value from Lua through the generated reader of a `[GCOptimize]` struct (a `LuaTable.Get<T>`, a delegate's result), nil now throws this `InvalidCastException` instead of `NullReferenceException`, and a struct read field by field throws it instead of `Exception("can not cast ...")` | `fix(runtime): raise for a struct parameter given nil or a number` |
| A parameter, field or property of an enum type (not `Nullable<E>`) given nil (a mistyped `CS.E.Name` is nil), nothing, a boolean, a table or a C# object of another class, where no overload check rejects it | Generated code threw `NullReferenceException` or `InvalidCastException: invalid value for enum E`; emitted and reflection wrappers threw the latter; the generated reader of a `[LuaCallCSharp]` enum gave "invalid userdata for E" for another type's userdata | Raises `c# exception:System.InvalidCastException: E expected, got nil` (or `no value`, `boolean`, `table`, the other object's class) in every binding mode (owner decision Q34 of 2026-10-28), as for structs. A number and a value name still convert, `Nullable<E>` still takes nil, an omitted optional enum parameter still gets its default. An enum that C# reads back from Lua where Lua has no value still raises `invalid value for enum E`, as it did in every mode | `fix(runtime): raise the same error for an enum argument given nil in every mode` |
| A struct that C# reads back from Lua where Lua has no value: a delegate or interface result, `LuaFunction.Func<T, S>`, an `out` value | Emitted bridges gave `default(S)`; generated code threw `NullReferenceException`, or `InvalidCastException: S expected, got nil` for a `[GCOptimize]` struct (since 2026-10-28); `LuaFunction.Func` threw `NullReferenceException` in every mode | `default(S)` in every binding mode (owner decision Q35 of 2026-10-28), as an `int` result gives 0. Arguments to C# methods still raise. `LuaTable.Get<S>` and `GetInPath<S>` of a missing key are unchanged: they raise `can not assign nil to S` for every value type, `int` and `Nullable<T>` included, before any conversion, in every mode (kept by owner decision Q55 of 2026-10-28; use `ContainsKey` or `Get<object>` where a key may be missing) | `fix(runtime): give default(S) for a struct result Lua does not return` |
| A value of another kind that C# reads back from Lua as a struct `S`: a number, string, boolean, function or C# object of another class returned for a delegate or interface result or `out` value, `LuaFunction.Func<T, S>`, or found by `LuaTable.Get<S>`, `GetInPath<S>` or `ForEach` | Generated readers of `[GCOptimize]` structs raised `InvalidCastException: S expected, got number`; every other path (emitted bridges, generated bridges of other structs, `LuaFunction.Func`, `LuaTable.Get`) gave `default(S)`, and for a C# object of another class threw "Specified cast is not valid." from the unboxing | Raises `InvalidCastException: S expected, got number` (or `string`, `boolean`, `function`, the object's class) in every binding mode (owner decision Q56 of 2026-10-28), the text of struct arguments. Nil or no value still gives `default(S)` (Q35), a table still converts, and enums and `Nullable<S>` are unchanged. A `params` array of a struct type in generated and emitted wrappers raises the same for a number element, as reflection wrappers did | `fix(runtime): raise for a struct result of the wrong kind in every mode` |
| A value of another kind that C# reads back from Lua as a `Nullable<S>` of a struct `S` (not a primitive, enum or `decimal`): a number, string, boolean, function or C# object of another class returned for a delegate or interface result typed `S?`, `LuaFunction.Func<T, S?>`, or found by `LuaTable.Get<S?>` or `GetInPath<S?>` | null (emitted bridges, generated bridges, `LuaFunction.Func`, `LuaTable.Get`); in generated code a `[GCOptimize]` struct's reader may have raised already | Raises `InvalidCastException: S expected, got number` (or `string`, `boolean`, `function`, the object's class) in every binding mode, as for `S` (owner decision Q59 of 2026-10-28). Nil or no value still gives null, and a table still converts. `Nullable<S>` parameters are covered by the next row (Q62). `Nullable<E>` and `Nullable<int>` are unchanged | `fix(runtime): raise for Nullable struct results and params elements of the wrong kind` |
| A nil element in a `params` array of a struct type (`params Vector3[]`), in generated (also `GEN_CODE_MINIMIZE`) and emitted wrappers; a nil, boolean, table or C# object of another class in a `params` array of an enum type | Generated and emitted wrappers read the elements as values C# reads back: a nil struct element gave `default(S)`, and an enum element raised `InvalidCastException: invalid value for enum E`. Reflection wrappers raised the argument errors below | Raises `c# exception:System.InvalidCastException: S expected, got nil` in every binding mode, as a struct argument given nil does (owner decision Q60 of 2026-10-28, Q22), and `E expected, got nil` (or `boolean`, `table`, the object's class) for an enum element, as an enum argument does (Q34). `Nullable<S>` elements still take nil, and an empty `params` list is still an empty array | same commit |
| A parameter, field, property or `params` element of a `Nullable<S>` type of a struct `S` (not a primitive, enum or `decimal`) given a value that is no `S`: a number, string, boolean, function or C# object of another class, where no overload check rejects it (a method with one overload, a field) | Passed null in every binding mode | Raises `c# exception:System.InvalidCastException: S expected, got number` (or `string`, `boolean`, `function`, the object's class) in every binding mode, as an `S` parameter does (owner decision Q62 of 2026-10-28, the argument side of Q59). Nil or nothing still passes null, and an `S` or a table still converts. Overload selection is unchanged: such a value never matched a `Nullable<S>` overload. `Nullable<E>` and `Nullable<int>` are unchanged | `fix(runtime): raise for a Nullable struct argument of the wrong kind` |
| nil written to an element of an array of a struct `S` (`boxes[0] = nil`; `S` is not a primitive, enum, `decimal` or `Nullable<T>`), or a nil within the length `#t` of a Lua table that converts to `S[]`, for a parameter, a field or `LuaTable.Get<S[]>` (Lua may give a table with a hole a shorter length; then the array ends there, without an error) | Stored `default(S)` without an error. Only the generated code of a `[GCOptimize]` struct raised, so the same line passed in the Editor and failed in a player | Raises `InvalidCastException: S expected, got nil` in every binding mode and preset, and leaves the element as it was (owner decision of 2026-12-22). A number, string, boolean or function raises the same with its kind; it stored `default(S)` too. To store the empty struct, write it: `boxes[0] = CS.Box()`. Unchanged: `Nullable<T>[]` takes nil as null, `int[]`, `bool[]` and `IntPtr[]` take it as 0, false and zero, an enum array raises, `List<T>` leaves out a table element that does not convert, and `arr:SetValue(nil, i)`, whose parameter is an `object`, stores `default(S)` | `fix(runtime): raise for nil in an element of a struct array` |
| A C# object of another class written to an element of an array of any `Nullable<T>` (`int?[]`, `bool?[]`, `S?[]`, `E?[]`): `arr[0] = other` | Ended the whole process on Mono 6.8 (an assertion in `Array.SetValueImpl`), which `pcall` cannot catch | Raises `InvalidCastException: T expected, got C` (the object's class) and leaves the element as it was. For an array of a struct `S` the error has this text too; it had .NET's | `fix(runtime): raise for a wrong value in an element of a Nullable array` |
| A number, string, boolean or function written to an element of a `Nullable<S>[]` of a struct `S` (not a primitive, enum or `decimal`); one of these, or a C# object of another class, in a Lua table that converts to `S?[]` | Stored null without an error | Raises `InvalidCastException: S expected, got number` (or `string`, `boolean`, `function`, the object's class) in every binding mode, as a `Nullable<S>` argument, field, `params` element and result do (owner decision of 2026-12-23, which extends Q59 and Q62 to array elements). nil still stores null, and an `S` or a table still converts. `int?[]`, `bool?[]` and other `Nullable<T>[]` convert these values as before | same commit |
| A C# object of another class passed for a struct parameter, field or property | Generated and emitted code threw the runtime's `InvalidCastException` ("Specified cast is not valid." on Mono), reflection `ArgumentException` from `MethodBase.Invoke` or the struct error with "got userdata", the generated readers of `[GCOptimize]` structs `Exception("invalid userdata for S")` | Raises `c# exception:System.InvalidCastException: S expected, got C` (the object's class) in every binding mode (owner decision Q36 of 2026-10-28); the struct error names the class of any C# object it is given. The generated `[GCOptimize]` code also raises it where it updated a struct userdata of another type ("invalid userdata for S" before) | `fix(runtime): raise the same error for a struct argument of another class` |
| A registry entry of xLua replaced by a script through `debug.getregistry` (the metatable of a C# type, by reference or by name, the userdata cache, a generated enum cache, LuaJIT's int64 metatable `registry[8]`) with a number, a string or another value that is not a table | The next push of a value of that kind gave `lua_setmetatable` or `lua_rawgeti` the value as a table: a crash on LuaJIT and on Lua without its API checks (docs/research/crash-inventory.md, item 22) | In debug builds (the bridge checks, `XLUA_BRIDGE_CHECKS`: the Editor, Development Builds, `XLUA_GENERAL`; owner decision Q37 of 2026-10-28) the entry is used only if it is a table: the object, struct or int64 is pushed without a metatable, so using it raises a Lua error; a replaced cache is not used and a name entry is dropped; int64 arithmetic and the `uint64` functions on LuaJIT raise "the int64 metatable (registry[8]) was replaced". Release players are unchanged, at no cost: they import the same native functions as before. Native bridge version 112 | `fix(runtime): check xLua's registry entries in debug builds` |
| A `BaseType` chain that does not end, in the closures of a C# object's or class's `__index` and `__newindex` (only with the `debug` library: `debug.setupvalue` puts a table whose `BaseType` leads back to itself into the closure) | The walk looped in C, where the instruction hook (`LuaOptions.InstructionLimit`, `TimeLimit`) cannot stop it | Stops after 1000 types with "the BaseType chain is longer than 1000 types (a cycle?)"; real type chains are far shorter | `fix(native): bound the BaseType walk of the indexer closures` |
| A type that Lua uses without generated bindings, in a development build with IL2CPP and in play mode of a project that builds with IL2CPP | Silent, unless `NOT_GEN_WARNING` was defined | One warning in the Console, for the first such type, with what to add: generated bindings are much faster in an IL2CPP player (five to eleven times in five kinds of call). `[ReflectionUse]` on a type means that reflection is meant, and gives no line. Release builds and projects that build with Mono say nothing | `feat(runtime): say once that a type goes through reflection` |
| A `LuaEnv` used from a thread other than its owner, in the Editor, in Development Builds and outside Unity (`XLUA_GENERAL`), without `THREAD_SAFE` or `HOTFIX_ENABLE`: a second thread, or a C# finalizer that calls Lua | No check: two threads in one env corrupted the Lua heap, and the process aborted or got odd errors | Throws `InvalidOperationException` that names both thread IDs and the fixes. The owner is the first thread that uses the env after its constructor returns, not the thread that created it (owner decision of 2026-10-28), so an env made in a field initializer or static constructor that Unity runs on a loading thread works on the main thread unchanged; `LuaScript` follows the same rule. The new `LuaEnv.SetOwnerThread()` (and `LuaScript.SetOwnerThread()`) hands it to the calling thread, and `LuaOptions.CheckThread = false` turns the check off for one env. `Interrupt()` and the statistics (`MemoryUsed`, `MemoryPeak`, the limits' getters) work from any thread; the finalizers of `LuaTable`, `LuaFunction` and the bridges only queue a release, as before. One of the [bridge checks](#opt-in-defines-no-change-unless-defined): release players leave it out unless they define `XLUA_BRIDGE_CHECKS`, and `XLUA_NO_BRIDGE_CHECKS` removes it. Where it runs it costs about 1 to 2 ns per call into Lua (one more thread-static read; CodeEmit bridges read it several times per call, about 4 to 8 ns). An env that one thread has used and another takes over, such as one a loader thread ran scripts in, needs `SetOwnerThread()` on the new thread | `feat(runtime): check the owner thread of a LuaEnv in debug builds` |
| Nested calls between Lua and C# on LuaJIT (a Lua function calls C#, which calls Lua, which calls C# ...) | No limit: the C stack overflowed at about 10,240 levels and the process crashed (SIGSEGV). PUC Lua raised `C stack overflow` | LuaJIT raises the same `C stack overflow` Lua error at the same depth as Lua 5.3 to 5.5: when a 200th C# function would start while 199 run on the thread (the count is per thread, so C# functions of other `LuaEnv`s running on it count too). Every build, no define; about 2.5 ns per call from Lua into C# on LuaJIT, a thread-local counter in the trampoline (macOS arm64; below the noise of the bridge benchmarks) | `fix(native): stop deep C# and Lua recursion on LuaJIT as PUC Lua does` |
| The struct helpers given a userdata whose block is shorter than its struct header says: the `xlua.genaccessor` accessors and `xlua.structclone` with any such userdata, and a C# parameter of a `[GCOptimize]` struct or of `decimal` given a userdata that `debug.setmetatable` gave the struct's metatable (LuaJIT's 0-byte `newproxy()`, a small userdata of a C module) | The header was read past the end of the block, and then the fields there were read or written: a heap overflow, a crash or silent corruption, in every build (the bridge checks test the metatable, not the size) | Refused in every build (owner decision of 2026-10-28): the accessors and `structclone` raise `invalid c# struct!`, the C# parameter raises `unpack fail for T` (`unpack decimal fail!`), and writing it back `pack fail for T`. xLua's own structs behave as before. An accessor call costs about 0.5 ns more; a C# struct argument is checked in one native call (`xlua_tostructbuffer`) instead of two. Native bridge version 111 (below) | `fix(native): check the length of a struct userdata before its header` |
| Lua 5.3: an error raised in a `__gc` finalizer | Raised again from the collection that ran the finalizer: `LuaEnv.FullGc`, `LuaEnv.Dispose` and C# calls that allocate (pushing a string or a table) ended in the panic handler (`LuaException: unprotected error in call to Lua API (error in __gc metamethod ...)`, a crash where the runtime does not unwind native frames); inside a protected call it became the error of an unrelated call, and `pcall(collectgarbage)` failed | Written to stderr as `Lua warning: error in __gc (...)` and dropped, as Lua 5.5 does under xLua (5.4 drops it silently while warnings are off; LuaJIT prints `ERROR in finalizer: ...`); the collection goes on and runs the other finalizers (owner decision of 2026-10-28, [build/LUA_PATCHES.md](../build/LUA_PATCHES.md)). Code that relied on `collectgarbage()` failing must check what its finalizers did instead | `fix(lua): report errors in __gc as warnings on Lua 5.3` |
| The old leak checker, `xlua_report_object_relationship` and `xlua_report_table_size` (`General/LuaMemoryLeakChecker`, CMake `XLUA_LEAK_CHECKER`, Lua 5.3 to 5.5), during a collection cycle or from a C function whose stack is full ([#1149](https://github.com/Tencent/xLua/issues/1149)) | The walks reported dead objects that the collector had not swept yet and read what they point to after it was freed (an intermittent crash), a callback that allocates could step the collector during the walk, and each closure was pushed without checking the stack | Dead objects are left out, the collector is stopped during a walk and its state restored afterwards, and closures are pushed after `lua_checkstack` (without room the walk reports tables only). A callback must not run a full collection itself (owner decision of 2026-10-28). `LuaEnv.TakeMemorySnapshot` is unchanged | `fix(native): skip dead objects in the old leak checker walks` |
| A `LuaFunction`, `LuaTable`, delegate or interface bridge used after its own `Dispose()` while its `LuaEnv` lives | The released registry reference went to the next object that took one: a call ran another Lua function or failed with "attempt to call a table value", and `Get`, `Set` and the others read or changed another table | Every use throws `ObjectDisposedException` (an `InvalidOperationException`): calls (`Call`, `Func`, `Action`, the delegate or interface itself), `Get`, `Set`, `ContainsKey`, `GetInPath`, `SetInPath`, `Length`, `ForEach`, `GetKeys`, `Cast`, `SetEnv`, `SetMetaTable`, passing it to Lua (as an argument, a table value or `DoString`'s env), `Equals` and `GetHashCode`. `ToString` and a second `Dispose` still work. One comparison per call (owner decision of 2026-10-28) | `fix(runtime): throw ObjectDisposedException from a disposed LuaBase` |
| A Lua table converted to a packable `[GCOptimize]` struct through `LuaTable.Cast<T>`, `LuaFunction.Cast<T>`, `ObjectTranslator.GetObject`, or as an element of an array, `List<T>` or `Dictionary<K, V>` or a field of a class filled from a table, with generated bindings | Filled the struct's public fields by reflection, so its `[AdditionalProperties]` properties stayed at their defaults, while a parameter of a generated wrapper and `LuaTable.Get<T>` used the generated reader and set them | Every path uses the generated reader, in every preset (owner decision of 2026-10-28), so the properties are set everywhere, as for a parameter. Without generated bindings (no source generator, or before it ran) the fields are still filled by reflection | `fix(runtime): read packable GCOptimize structs through the generated reader everywhere` |
| LuaJIT: an `xlua.sethook` profiler function (`perf.profiler` included) that raises an error at the return of a C# function | The profiler's hook was turned off while the function ran and not set again after its error, so the profiler saw no further event until `xlua.sethook` was called again | The hook is set again before the error goes on, so the profiler keeps working, as on Lua 5.3 to 5.5, where it always did. The error reaches the caller with the same value; a message handler (`xpcall`, LuaEnv's traceback) now runs where the error goes on, at the C# function's return, so the traceback no longer shows the profiler function's own frames | `fix(native): keep the LuaJIT profiler hook after the profiler function raises` |
| LuaJIT: a chunk that has a `#` at the start of a line (since 2026-12-23, LuaJIT b82d612f) | The first line was skipped when it started with `#`, whatever followed; a `#` that started a later line was a syntax error or the length operator | The first line is skipped only when it starts with `#!`. `# <line>` and `# <line> "<name>"` at the start of any line set the line number and the chunk name that errors, tracebacks and `debug.getinfo` report, so a script can name another file there. Any other `#` on the first line is a syntax error: write such a comment with `--`. Lua 5.3 to 5.5 never skipped the first line of a chunk that xLua loads | `chore(lua): update LuaJIT to v2.1 b82d612f` |
| The first `new LuaEnv()` on CoreCLR in a Unity build (no `XLUA_GENERAL`; since 2026-12-24) | Throws `ArgumentException: Can not find System.MonoType`, a class that CoreCLR does not have | Works. Tested on .NET 10 with stubs of UnityEngine, not in a Unity player | `fix(runtime): start a LuaEnv on CoreCLR in Unity builds` |
| Overloads of a `System.Type` object in Lua (since 2026-12-24) | Mono 6 (Unity 2021.3 and later) makes Type objects of the class `System.RuntimeType`, whose overrides hid the other overloads of `System.Type`: `typeof(CS.X):GetField("F")` raised `BindingFlags expected, got no value` | Lua sees a Type object as `System.Reflection.TypeInfo`, the public class between the two, with all overloads and members of both | `fix(runtime): give Lua every overload of a Type object` |
| Lua 5.4: `LuaDLL.Lua.lua_gc` with operation 10 (`LUA_GCGEN`) or 11 (`LUA_GCINC`), values that `LuaGCOptions` does not name | Lua 5.4's `lua_gc` reads two or three parameters for these operations and got one; the others were whatever the registers or stack held, so the generational major multiplier or the incremental step multiplier and step size were set to undefined values | The parameters C# cannot pass are 0, which Lua 5.4 reads as "leave unchanged"; the mode switch and the first parameter work as before. Found by CodeQL (`cpp/unterminated-variadic-call`, docs/research/codeql-extended.md). Lua 5.3, 5.5 and LuaJIT are unchanged | `fix(native): pass zeros for the lua_gc parameters C# cannot give on Lua 5.4` |
| A generic method whose type parameters all have a class constraint, called through a reflection wrapper in an IL2CPP player: a type without generated code, a `[ReflectionUse]` type, the members `xlua.private_accessible` adds | Left out of the wrapper (upstream: "il2cpp does not support reflective calls of generic methods"), so the call raised `invalid arguments to T.M` in players while it worked in the Editor and on Mono; an overload set that has such a method could pick another overload in players | Closed over its constraints, as in the Editor and on Mono, in every IL2CPP player. The type arguments are classes, which run on IL2CPP's shared code for reference types; Unity 2021.3.45f2, 2022.3.62f3, 6000.3.21f1 and 6000.6.4f1 kept that code also for a method no C# code calls (Android ARM64 release players). Where a player has no code for an instance, the call raises a catchable `ExecutionEngineException` ("no ahead of time (AOT) code"), as `xlua.get_generic_method` with a value type does in 2021.3 | `fix(runtime): close constrained generic methods in IL2CPP reflection wrappers` |
| IntKey hotfix ids of the process-wide list (`HotfixDelegateBridge.Set`; xLua's own assembly without generated `HotfixBridges`, `Inline` types) set from several threads, and on iOS read while a patch is installed (`Assets/Plugins/iOS/HotfixFlags.cpp`) | `Set` grew the list without a lock: two threads could each publish a copy without the other's id, or store past the end of a list another thread had just replaced (`IndexOutOfRangeException`). The iOS flags grew with `realloc` while other threads read them, so an injected method could read freed memory, and two writers could corrupt the heap | `Set` takes a lock and sets the iOS flag inside it; the iOS flags are written under a lock and published with release and acquire ordering, and an array is never freed while a reader may hold it (`hotfix_check.py` steps 7 and 8, `Test/Native/hotfix_flags_race.py` under ThreadSanitizer) | `fix(hotfix): make the process-wide IntKey list and the iOS flags thread-safe` |
| A hotfix patch that calls `base(self):Method()` in a class whose base class chain is generic and passes other type arguments on than it takes (`class Mid<T> : Base<string>`, `class Mid2<T, U> : Base<U>`) | The injected base proxy called the base method of a wrong type: `Base<int>.Method` on an object that is a `Base<string>`, or `Base<int, string>.Method`, which does not exist (Mono aborts with an assertion in `metadata.c`, CoreCLR throws `TypeLoadException`) | The proxy calls the base as the class chain closes it. Inject the assemblies again to get it (`hotfix_check.py` step 6, `GenLeaf*`) | `fix(hotfix): call the real generic base from a base proxy` |
| Hotfix injection of a `[Hotfix]` type with a method that no bridge can carry: a ref struct (`Span<T>`) or function pointer in the signature, a `ref` return; and with an `init` accessor | In a plain type the first such method stopped the injection of the whole assembly ("can not find delegate", the advice to rebuild could not help), and `XLuaHotfixInject` still exited with 0, so the player was built without hotfix support. In a generic type, a generic method or an `Inline` type the injector wrote calls no runtime accepts, and the method threw `BadImageFormatException` or `VerificationException` on every call, patched or not | Such methods are left as written and each is named in the log (`hotfix skips ...`); the rest of the assembly is injected. An `init` accessor is injected and can be patched as `set_Name`. `XLuaHotfixInject` exits with 1 when it reports an error or an exception, and the Editor logs those lines and a non-zero exit code as errors. A build script that ignored a failed injection now stops | `fix(hotfix): skip what no bridge can carry, and fail loudly` |
| tvOS players (`UNITY_TVOS`; xlua-ng ships no tvOS `libxlua.a`, so the project builds one, e.g. with `build/cmake/ios.toolchain.cmake` and `PLATFORM=TVOS`) | `HotfixDelegateBridge` imports `xlua_get_hotfix_flag` and `xlua_set_hotfix_flag` from `__Internal` on iOS and tvOS, but `Plugins/iOS/HotfixFlags.cpp`, which defines them, was compiled for iOS only. Every tvOS IL2CPP player failed to link ("Undefined symbols for architecture arm64: _xlua_get_hotfix_flag, _xlua_set_hotfix_flag"), with or without `HOTFIX_ENABLE` | `HotfixFlags.cpp` is compiled for tvOS as well; `Tools/check_meta.py` fails when the file's platforms differ from the platforms that import its functions. A project with its own copy of `HotfixFlags.cpp.meta` enables tvOS there | `fix(hotfix): compile HotfixFlags.cpp for tvOS players` |
| `HOTFIX_ENABLE` in a Linux editor | `Hotfix.cs` did not compile (`The name 'mono_path' does not exist in the current context`): the path of the editor's Mono was declared for macOS and Windows only | It compiles, and the injector runs with `Data/MonoBleedingEdge/bin/mono` next to the editor's executable. Compiled against stubs only; not run in a Linux editor | `fix(hotfix): find the editor's Mono on Linux` |
| `xlua.hotfix` with a patch that is no function (`xlua.hotfix(T, 'F', 'oops')`, a table as the value), and, for an IntKey type after `util.auto_id_map()`, with a method name the type has no hotfix for | No error. The wrong value removed the patch that was set; the wrong name did nothing (a type in field mode already raised `xlua.access, no field __Hotfix0_<name>`) | An error that names the method: `xlua.hotfix: the patch of F must be a function, or nil or false to remove it, got a string`, and `xlua.hotfix: T has no hotfix for a method named F (hotfix_id_map)`. `nil` and `false` remove a patch as before. A project that looks the ids up itself (the `minimal` preset without `xlua.util`) is not changed (`hotfix_check.py`) | `fix(hotfix): refuse xlua.hotfix calls that did nothing` |
| A patched `params` method of a `HotfixFlag.Inline` type (or a patched generic method) called with a null array, `Sum(null)` | `NullReferenceException` in the caller once the method is patched; the unpatched method and the default mode accept the call | The Lua function gets no arguments for the array, as in the default mode (`hotfix_check.py`: `RemoteParamsInline`) | `fix(hotfix): accept a null params array in Inline mode` |
| A constructor patch (`xlua.hotfix(T, '.ctor', f)`) on a constructor with a `switch`, in an optimized build | The patch did not run for the cases that have an empty body and for a missing `default`: the compiler sends them straight to the constructor's `ret`, and the injector redirected ordinary branches to the hotfix but not the targets of a `switch` | The patch runs before every return. Inject again to get it (`hotfix_check.py`: `RemoteCtorSwitch`, compiled with `-optimize+`) | `fix(hotfix): run a constructor patch after a switch` |
| A method name that a class declares and its base class overloads: an override of one overload (`Encoding.UTF8:GetString(bytes)`, where `UTF8Encoding` overrides other `GetString` overloads), or a new overload next to inherited ones | Lua saw only the overloads the class itself declares. The call ran one of those with missing arguments as defaults, without an error (`GetString(bytes)` returned `""` on Mono: the three-argument override with index 0 and count 0), or failed with `invalid arguments` | The inherited public overloads are bound too, after the declared ones, unless the class redeclares the same parameters (`override` or `new`). In every binding mode. A name with one declared overload that now has several is checked against its arguments like every overloaded method (`bridge_regression.py`, `OverrideKeepsBaseOverloads`). The LuaCATS definitions list them too | `fix(runtime): bind inherited overloads of a declared name` |
| `LuaTable.GetKeys()` and `GetKeys<T>()` with anything else between two steps: two traversals advanced in turn (`Zip`), an enumerator advanced from Lua, one that is not run to its end and not disposed | The traversal kept table, key and value on the LuaEnv's Lua stack across each step. Two traversals read each other's values (keys of the wrong table, missing keys); an unfinished enumerator left three stack slots for good (after some 300000 of them `stack overflow`); advanced from Lua it gave `nil` keys | Nothing stays on the stack between two steps: the position is a Lua table of the traversal's own, collected like any `LuaTable`. A step costs about twice as much (0.34 to 0.66 microseconds per key on Mono, x64); `ForEach` and `Get` are unchanged (`bridge_regression.py`, `TableKeysEnumerators`) | `fix(runtime): keep GetKeys off the stack between steps` |
| A C# exception whose `Message`, `StackTrace` or `ToString()` throws, raised in a member that Lua called | The callback built its Lua error from the exception's text inside its catch block, and the second exception left the callback through Lua's C frames: on .NET the process ended; on Mono `pcall` never returned an error, C# got the second exception from `DoString`, and the LuaEnv could not be disposed any more ("cannot be disposed while one of its calls runs") | A Lua error as for any exception, with the text `<type>: (its message is not available: reading it threw)`. Every wrapper and built-in callback uses `BindingApi.ExceptionText` (`bridge_regression.py`, `ExceptionTextThrows`) | `fix(runtime): survive an exception whose text throws` |
| A Lua `__gc` handler that keeps a C# object's userdata after Lua collected it (for example a wrapper table's finalizer that stores `self.obj` in a global) | The userdata kept the number of its slot in the object pool, which was free again: the next C# object pushed took it, and the script read, wrote and called that unrelated object through the old userdata, without an error | The userdata is marked as collected. A member read, write or call on it raises `attempt to use a C# object after Lua collected it (a __gc handler kept its userdata)`; as an argument it is `null`, and `tostring` gives `<invalid c# object>`. Needs the native library of this version (`bridge_regression.py`, `ResurrectedUserdata`) | `fix(runtime): mark a collected object's userdata` |
| A Lua table as `IDisposable` or as an interface that inherits it (`IEnumerator<T>`), through an emitted interface bridge (Editor, `XLUA_GENERAL`) | On CoreCLR `TypeLoadException` ("Declaration referenced in a method implementation cannot be a final method"): the emitted `Dispose` was taken for an override of `LuaBase.Dispose()`. On Mono it worked | The bridge loads on both runtimes, and `Dispose()` through the interface calls the table's `Dispose` function, as the source generator's bridge does (`bridge_regression.py`, `DisposableInterfaceBridge`) | `fix(runtime): emit interface methods in slots of their own` |
| `LuaScript` (the native sandbox) after "not enough memory", and two stops a script could avoid | (1) A call whose results are tables or functions and that ran out of memory while they became handles kept the handles made so far: the objects were never collected. (2) A failed coroutine closed by the host looked suspended to the host and to `coroutine.status`, and a resume then called its error value as a function. (3) A `require` that ran out of memory left the module marked as loading: every later `require` of it failed with "loop requiring module". (4) A `Register("lib.name", ...)` that ran out of memory and was tried again reported success, but scripts in existing environments did not see the library. (5) `load` with a C function as reader (`load(math.random)`) was not stopped by the instruction limit, the time limit or `Interrupt`; it ran until the memory limit refused its buffer | (1) The handles are released when the call fails. (2) The coroutine is dead after the close; a resume fails. (3) The next `require` loads the module. (4) The retry adds the library to every environment. (5) Each piece the reader returns is charged to the instruction budget, which also checks the time limit and `Interrupt` (`Test/Native/core_smoke.c`, `check_memory_errors`). `load` in a `LuaEnv` with limits is unchanged | `fix(native): leave the sandbox usable after a memory error` |
| `xlua_memory_snapshot` (`XLUA_MEMORY_DIAGNOSTICS`) taken from a C# function while a script runs under an instruction or time limit (Lua 5.3 and later) | The snapshot installed the count hook again with a full slice. A script that had a snapshot taken more often than once per slice never reached the hook: neither limit stopped it, and the instruction count lost every cut slice | The running slice goes on where it was (`native_regression.py`, `memory_snapshot_instruction_limit`) | `fix(native): keep the count slice across a memory snapshot` |
| The StreamingAssets searcher (`require` of a module that is only in `Application.streamingAssetsPath`; the legacy preset) | Logged the warning `load lua file from StreamingAssets is obsolete, filename: ...` for every file it loaded, on every platform. On Android it read with `UnityEngine.WWW`, spinning until the request finished and then sleeping 50 ms per file on the calling thread, and `WWW` kept Unity's UnityWebRequest and TLS engine modules in every Android player (573,164 bytes of APK in a project that does not use `UnityWebRequest` itself). It also needed the Unity Web Request WWW built-in package to compile for Android. On WebGL it looked for the file with `File.Exists` and silently found nothing | Same files, same lookup (`a.b` is `StreamingAssets/a/b.lua`), the same "no such file 'a/b.lua' in streamingAssetsPath!" when missing, and no log message. Android reads through Android's `AssetManager` over `AndroidJNI`, synchronously, with no sleep and on any thread: APKs, AABs and install-time asset packs. An APK built with "Split Application Binary" has its StreamingAssets in the OBB, which the `AssetManager` does not see; there the searcher still reads with `WWW` (found by reflection), and the build keeps `WWW` through a generated link.xml (`StreamingAssetsObbLinkXml`). On WebGL `require`'s message says that StreamingAssets cannot be read synchronously there. Android builds need the AndroidJNI built-in package (`com.unity.modules.androidjni`, in the Hub templates; the UPM package depends on it) instead of Unity Web Request WWW. The reader is public as `StreamingAssetsLoader` (`luaenv.AddLoader(StreamingAssetsLoader.Load)`), for projects without the searcher (owner decision Q83 of 2026-10-29; [Lua_Loaders.md](../Assets/XLua/Doc/Lua_Loaders.md#streamingassets), [presets.md](design/presets.md#the-streamingassets-searcher-owner-decision-q83-2026-10-29)) | `perf(runtime): read Android StreamingAssets through the AssetManager` |
| A call hook (`debug.sethook` with `"c"`, `xlua.sethook`, `perf.profiler`) while C# calls `LuaTable.Get`, `ContainsKey` or `Set` | Every access ran a C helper under `lua_pcall`, which the hook saw as the call and return of an unnamed C function | Where no metamethod can run (a present key, or a read from a table without a metatable) the access is raw and runs nothing, so the hook sees nothing; with `__index` or `__newindex` it sees the helper as before. Values, errors and metamethods are unchanged | `perf(native): read and write a referenced table raw when no metamethod runs` |
| A C# exception while `LuaTable.Get`, `ContainsKey` or `Set` pushes the key or the value (for example a registered push function that throws) | Left the table, and for `Set` the key, on the env's Lua stack | Leaves the stack as it was | `perf(runtime): LuaTable.Get, ContainsKey and Set in one native call` |
| A method called through a reflection wrapper that calls Lua back, which calls the same method again before the first call returns | Both calls shared one argument array: the outer call returned `nil` or the default value for its `ref` and `out` results | Each call keeps its own | `fix(runtime): keep a reflection call's arguments apart from a nested call's` |
| A C# object of another class passed to a `params T?[]` parameter (`params int?[]`, `params E?[]`) of a type without generated code | Mono ended the process in `Array.SetValue` | Raises `InvalidCastException`, as generated and emitted code do | `fix(runtime): raise for a wrong value in a params T?[] argument` |
| A type without generated code that has an optional parameter of a `Nullable` enum with a value (`E? e = E.A`) | Using the type raised `Invalid cast from 'System.Int32' to 'E'` | The type works, and the parameter has its default | `fix(runtime): read the default of a Nullable enum parameter` |
| `list[i] = nil` or `dict[k] = nil` through a reflection wrapper, where the element type is a class or `T?` | Raised `Expected type ...` | Writes null, as emitted and generated code do. An element of another value type still raises, except `bool`, where nil is `false` as before | `fix(runtime): write null through an indexer in reflection` |
| `p[i] = v` on a struct with an indexer, through a generated wrapper, or a reflection wrapper of a `[GCOptimize]` struct | Set a copy: `p` kept its old value | Changes `p`, as `p.field = v` does | `fix(runtime): write a struct back after its indexer is set` |
| A position outside the range of `int`: `arr[i]` and `arr[i] = v`, and the `int` of an indexer of a type that implements `IList` or `IList<T>` (`List<T>`) | Cut to 32 bits, so `arr[2^32]` read and wrote element 0 | Raises `index out of range! i =4294967296, array.Length=3` for an array, `index 4294967296 is outside the range of int` for a list, on every binding path. An `int` that is a key still wraps, so a colour or a hash above 2^31 - 1 works as before: `Dictionary<int, V>`, `KeyedCollection<int, T>` and a `this[int]` of a type that is no list. So do `int` arguments of methods (`list:Insert(i, v)`). With `XLUA_STRICT_INT_RANGE` those raise too. A fraction is as before: `arr[1.5]` raises, `list[1.5]` is `nil` because no indexer takes it, and `list[1.5] = v` raises. Regenerate code | `fix(runtime): refuse an index outside int`, `fix(runtime): let an int key wrap again` |
| `LuaTable.GetInPath` and `SetInPath` with a null path | The process ended (SIGSEGV) | Throw `ArgumentNullException` | `fix(runtime): throw for a null path in GetInPath and SetInPath` |
| A numeric `for` loop whose start or limit is NaN (Lua 5.3 to 5.5) | `for i = 1, 0/0, -1` counted down from 1 to `math.mininteger`, and some float loops with NaN ran once | The body does not run, as on LuaJIT. Fix from Lua's development branch, in no release yet (`build/LUA_PATCHES.md`) | `fix(lua): do not run a numeric for loop with NaN` |
| `x - 0` with the integer constant 0 when `x` is `-0.0` (Lua 5.4, 5.5) | `0.0`, while `x - y` with `y = 0` gave `-0.0` | `-0.0` in both. A chunk compiled before the fix keeps the old result until it is compiled again. Fix from Lua's development branch | `fix(lua): keep the sign of -0.0 in x - 0` |
| `file:read`, `io.read` or `io.lines` when a finalizer closes the file during the read (Lua 5.3 to 5.5) | Read from a freed `FILE`: a crash or garbage | Raises "attempt to use a closed file". Fix from Lua's development branch | `fix(lua): stop a read from a file that a finalizer closed` |
| Lua 5.5: `coroutine.close()` of the running coroutine from a place where it cannot yield: a finalizer, a callback of `string.gsub` or `table.sort`, a function that C# calls, a `__close` handler that runs because the coroutine is being closed | Ended the coroutine and skipped the callers' cleanup; from a finalizer the garbage collector stayed off for the rest of the state | Raises "cannot close self when non-yieldable"; where the coroutine can yield, it works as before. Fix from Lua's development branch | `fix(lua): refuse to close a coroutine that cannot yield` |
| Hexadecimal floats with a huge exponent on Windows (Lua 5.3 to 5.5) | The exponent overflowed: `0x1p4294967296` could be `1.0` | `math.huge` or `0.0`, as on the other platforms. Fix from Lua's development branch | `fix(lua): stop overflows in the exponent of hexadecimal floats` |
| `f(int a = 4, params T[] rest)` and constructors like it (a default value before a `params` array), called through a generated wrapper (also `GEN_CODE_MINIMIZE`) with arguments that match no form of it, such as `f("x")` or `f(nil, 2)` | Ran `f` with its default values and dropped the arguments | Raises `invalid arguments to T.f!`, as emitted and reflection wrappers do | `fix(generator): refuse arguments a left-out params array dropped` |
| A C# object of another class for a parameter or property typed as a class, interface, array, delegate, `LuaTable`, `LuaFunction` or `T?` of a primitive (an `Enemy` for `f(Player p)`), through a reflection wrapper of a method with one overload; and a struct that Lua holds unboxed (`[GCOptimize]` with generated code) for such a type, also where C# reads a value back from Lua, on every binding path | The method got null (`0` or `true` for a `T?`) | Raises `InvalidCastException: Player expected, got Enemy`. Emitted and generated wrappers raised already for an object, not for the unboxed struct. nil still passes null | `fix(runtime): raise for an object of another class in reflection` |
| A `LuaTable`, `LuaFunction` or interface bridge of one `LuaEnv` given to another: as an argument, a result or a table value, as the `env` of `DoString`, `LoadString` or `SetEnv`, or to `SetMetaTable` | Its registry reference was read in the other env, where it meant nil or any other object | Throws `InvalidOperationException("this LuaTable belongs to another LuaEnv")`. One reference comparison per push. Delegates still work across envs | `fix(runtime): refuse a LuaTable or LuaFunction of another LuaEnv` |
| A `ref T?` parameter, on every binding path | nil, or a number for `int?`, raised `can not update [1]` or `NullReferenceException` after the method had run. A struct argument whose `ref` result was null became an invalid object, and an enum argument changed that enum value for the whole env | The method's value is returned like any `ref` result. A struct argument is changed in place unless the result is null; an enum value is never changed | `fix(runtime): return the value of a ref T? parameter` |
| `xlua.release` of an enum value | The value was unusable in the whole env from then on (`E expected, got userdata`) | Does nothing: every use of an enum value shares one object | `fix(runtime): keep an enum value usable after xlua.release` |
| A public method with an `[Optional]` parameter that declares no default value | An emitted wrapper raised `Specified cast is not valid` for every use of its class. A reflection wrapper could not leave out a class parameter such as `[Optional] string` | The class works; the parameter gets `default(T)`, or `Missing.Value` for `object`, as from a C# call | `fix(runtime): bind [Optional] parameters without a default value` |
| A call from C# to Lua (a delegate or interface bridge, `LuaFunction.Call`, `Action` or `Func`, `LuaTable.SetInPath`) whose argument cannot be pushed, such as a disposed `LuaTable` | The exception left the values already pushed on the Lua stack; a game that caught it about 50 times crashed | The same exception, and the Lua stack is restored | `fix(runtime): restore the Lua stack when an argument cannot be pushed` |
| `LuaFunction.Call(args, returnTypes)` when the function returns more values than `returnTypes` has entries | Threw `IndexOutOfRangeException`, also for an empty array | The results after the last type are left out, as a delegate leaves them out. `Call(args)` still returns every result, fewer results still give a shorter array, and no result still gives `null` | `fix(runtime): drop the results LuaFunction.Call has no type for` |
| A custom loader that calls `LuaEnv.AddLoader` while it runs and does not find the module itself | `require` failed with "Collection was modified" | The search goes on, and the new loader is asked too | `fix(runtime): let a custom loader add another loader` |
| A Lua table whose `__len` returns a negative number or 2^31 and more, given for a `List<T>` or an array (Lua 5.3 to 5.5; LuaJIT ignores `__len` of a table) | A list conversion never ended. An array conversion raised `ArgumentOutOfRangeException` | Raises `InvalidCastException`: "the length of the table is negative or too large for a list or an array". Other lengths from `__len` work as before | `fix(runtime): refuse a table length no list or array can have` |
| A `__gc` metamethod that calls C# when `LuaEnv.Dispose` closes the state | The call failed with `NullReferenceException`, which Lua reported as a warning or dropped, so the cleanup did not happen | The call works, also on C# objects that Lua finalized earlier in the same `Dispose` and for calls back into the env. It cannot change `InstructionLimit` or `TimeLimit` (`InvalidOperationException`). `ObjectTranslatorPool.Remove(L)`, which only `Dispose` called, is no longer public | `fix(runtime): let a __gc call C# while LuaEnv.Dispose runs` |
| `LuaEnv.Dispose` called in a `__gc` that `LuaEnv.FullGc` runs, on LuaJIT | Closed the state under the running `__gc`, and the process crashed | `InvalidOperationException`, as on the other Lua versions | `fix(runtime): refuse Dispose and new limits inside a __gc` |
| An extension method of a `[LuaCallCSharp]` enum, with generated code (also `GEN_CODE_MINIMIZE`) | Missing: `Color.Red:Name()` raised an error, while it worked without generated code | Bound, as for a class or struct | `fix(generator): bind the extension methods of an enum` |
| `LuaTable.GetInPath` and `SetInPath` with a NUL character in the path | The path ended at the NUL: `"a\0b"` read and wrote `a` | Throw `LuaException`. `Get` and `Set` take such a key | `fix(runtime): throw for a NUL in the path of GetInPath and SetInPath` |
| A `LuaTable` that cannot be pushed (disposed, or of another env) given to `LuaTable.Set` with a key that is not a string, to `SetMetaTable`, `LuaFunction.SetEnv`, or as the `env` of `DoString` and `LoadString`; and `LoadString<T>` for a delegate type without a bridge | The exception left one to three values on the Lua stack; a game that caught it many times crashed | The same exception, and the Lua stack is restored | `fix(runtime): restore the Lua stack when a table cannot be pushed` |
| `LuaEnv.Dispose` in the action of `LuaTable.ForEach` | Closed the state under the traversal, which went on with freed memory: a crash | Throws `InvalidOperationException("a LuaEnv cannot be disposed while one of its calls runs")`, as in a function that Lua calls | `fix(runtime): refuse Dispose in an action of LuaTable.ForEach` |
| `LuaEnv.Dispose` in a `foreach` over `LuaTable.GetKeys` | The loop went on in the closed state: a crash | `Dispose` works, and the loop throws `ObjectDisposedException` at its next step; leaving the loop is safe | `fix(runtime): end GetKeys safely after Dispose` |
| An error in the `__len` of a table that a coroutine passes to C# as a `List<T>` or an array (Lua 5.3 to 5.5) | C# read the error from the main thread's stack and set that stack to the coroutine's size: a wrong error message, lost values or a crash | The coroutine gets the error of `__len` | `fix(runtime): read a __len error from the coroutine that has it` |
| The first use of a C# type when an error stops it: `InstructionLimit`, `TimeLimit`, `Interrupt`, `MemoryLimit`, or an error in a debug hook (making the type's metatable looks its namespace up in `CS`, which runs Lua code) | The type stayed without some or all of its members until the env was disposed. With emitted code C# got a `TargetInvocationException` | The next use makes the metatable again. C# gets the limit's own exception | `fix(runtime): finish a type that an error stopped`, `fix(runtime): do not wrap an error of a type's first use` |
| `LuaTable.Get` and `ContainsKey` when a limit or `Interrupt` stops the `__index` function they run | A plain `Exception` ("get field [x] error:...") | `LuaInstructionLimitException`, `LuaTimeLimitException` or `LuaInterruptedException`, as from every other call. An error of `__index` itself still gives the plain `Exception` | `fix(runtime): throw the limit's exception from LuaTable.Get` |
| `THREAD_SAFE` or `HOTFIX_ENABLE`: `LuaEnv.Dispose` while another thread's call runs in the env, and `GetHashCode` of a `LuaTable` or `LuaFunction` | `Dispose` threw `InvalidOperationException`. `GetHashCode` used the Lua stack without the lock, so it could corrupt a call of another thread | `Dispose` waits until the other thread's call has ended; a call of the disposing thread itself still makes it throw. `GetHashCode` takes the lock | `fix(runtime): take the env's lock in GetHashCode and Dispose` |
| `THREAD_SAFE` or `HOTFIX_ENABLE`: a `LuaTable`, `LuaFunction` or bridge that two threads dispose at once, or that one thread disposes while another waits to call it | Its registry reference was released twice, so the next two objects shared one reference, or the waiting call used a reference that was already released ("attempt to call a number value") | It is released once, and the waiting call throws `ObjectDisposedException` | `fix(runtime): dispose a Lua object once when threads race` |
| `THREAD_SAFE` or `HOTFIX_ENABLE`: `LuaEnv.InstructionLimit` or `TimeLimit` set while another thread runs a call in the env | The first limit of an env creates its messages in Lua without the lock: memory corruption | Waits until the other thread's call has ended | `fix(runtime): set limits under the env's lock` |
| A Lua table that contains itself (`t.next = t`, or children with a `parent` field), converted to a class or struct whose fields lead back to its own type, by reflection or by generated code | The conversion never ended: a C# stack overflow, which ends the process | Raises `InvalidCastException`: "the table contains itself" | `fix(runtime): refuse a table that contains itself`, `fix(runtime): refuse a table in itself in generated code too` |
| A Lua table with more than 200 tables in each other, such as a long linked list, converted to a class that has a field of its own type | It worked until the C# stack was full, which ends the process: below 100,000 levels on Mono on Linux. On .NET Framework an error under 200 levels was enough | Raises `InvalidCastException`: "more than 200 tables in each other". 200 is also Lua's limit for nested C calls. Pass a long list as an array | `fix(runtime): limit tables in tables to 200 levels` |
| Tables nested deeper than about 18, given for a `[GCOptimize]` class with generated code that has a field of its own type | The generated reader wrote past the free slots of the Lua stack: memory corruption | The Lua stack grows with the depth | `fix(runtime): grow the Lua stack for nested tables in generated code` |
| Lua 5.3: a `__gc` that runs `collectgarbage()` or `LuaEnv.FullGc` while `LuaEnv.Dispose` closes the state during a collection cycle | `Dispose` never ended | `Dispose` ends | `fix(lua): stop an endless collection while Lua 5.3 closes a state` |
| `LuaOptions.MemoryLimit` and what C# stores in Lua outside a call (`LuaTable.Set`, `NewTable`, the action of `ForEach`, Lua 5.3 to 5.5) | A refused allocation reached Lua's panic function: `LuaException: unprotected error in call to Lua API (not enough memory)`, and the state's stack was reset, which could break the C# code that was using it. On Lua 5.4 and 5.5 the main thread stayed marked as failed | C#'s own pushes may pass the limit, as they may in a function that Lua calls. The next call into Lua that allocates collects first and then fails with "not enough memory" if the env is still over the limit | `fix(native): let C# push over the memory limit outside a call` |
| `xlua.util.hotfix_ex` when its Lua function raises an error | The patch stayed off, so C# ran the original method from then on. Results after a nil could be lost | The patch is on again, and the error goes on with its traceback. Every result is returned | `fix(runtime): keep the patch of hotfix_ex after an error` |
| `MoveNext` of an `xlua.util.cs_generator` after its end or after an error | Raised "cannot resume dead coroutine" | Returns false, as a C# enumerator does | `fix(runtime): return false after the end of a cs_generator` |
| A coroutine made while `xlua.sethook` (`perf.profiler`) was on, resumed after `xlua.sethook()` turned it off (Lua 5.3 to 5.5) | Failed with "attempt to call a nil value" | Goes on; its hook is removed | `fix(native): end the profiler's hook in coroutines` |
| Endless recursion that goes from a coroutine to C# and from there to Lua (Lua 5.3 to 5.5) | Lua's count of nested C calls (200) started again in each round, because C# calls Lua on the main thread: a C stack overflow, which ends the process | Raises "C stack overflow" at 200 nested C calls, whatever threads they run on. LuaJIT counts only the C# functions, as before | `fix(native): count nested C calls across coroutines and C#` |
| Endless recursion through functions that LuaJIT calls from C: a replacement function of `string.gsub` that calls `gsub`, a `table.sort` comparator that sorts, a `__tostring`, the reader of `load`, coroutines that start coroutines | A C stack overflow, which ends the process: on a stack of 8 MB for `gsub` and coroutines, on 1 MB for the others too | Raises "C stack overflow" when less than 128 KB of the thread's stack is left, or when nested coroutines take 1 MB of it (at least as deep as the 200 levels of Lua 5.3 to 5.5). Windows, macOS, iOS, Android and Linux with glibc; elsewhere, and on a stack that is not the thread's own (a Windows fiber excepted), as before. A `libluajit.a` of your own needs the patch in [LUA_PATCHES.md](../build/LUA_PATCHES.md) | `fix(native): stop deep recursion through C functions on LuaJIT` |
| A Lua table converted to a `List<T>` or an array, whose length is over 65,536 and far beyond its entries: a `__len` that returns 2 billion, or `#` of a table with only `t[1]`, `t[2]`, `t[4]` and so on | C# allocated and read as many elements as the length says, until the process ran out of memory | Raises `InvalidCastException` when the length is more than 65,536 plus twice the number of entries, and one of 32 random places in it is empty. The entries are only counted then, so a table that is mostly full can pass. Shorter lengths, and longer ones that are at least half full, convert as before | `fix(runtime): refuse a table length far beyond its entries` |
| Several threads with a `LuaEnv` each, without `THREAD_SAFE` or `HOTFIX_ENABLE` | All strings between C# and Lua went through one buffer: one environment got names and texts of another, or the process crashed. The first environments of several threads could also start before the generated code was registered | Works. No define is needed for one `LuaEnv` per thread | `fix(runtime): share no string buffer between threads` |
| Two threads that dispose a `LuaEnv` each at the same time, on Mono (Unity's too, except on Windows) and IL2CPP | One of them could stay in `Dispose` for good, or until a later garbage collection: these runtimes wake only one of the threads that wait in `GC.WaitForPendingFinalizers` | The environments wait one after the other. A call of `GC.WaitForPendingFinalizers` in your own code on another thread at that moment can still be the one that is woken | `fix(runtime): let one LuaEnv at a time wait for finalizers` |
| LuaJIT: a `__gc` function that passes strings to C# or gets them, run by the garbage collector while C# passes a string to Lua | The string could arrive as the one that the `__gc` function used | Arrives as it was | `fix(runtime): share no string buffer between threads` |
| `MemoryUsed`, `MemoryPeak` and the getters of the limits, read while another thread disposes the environment | Read freed memory | Throw `ObjectDisposedException` as soon as `Dispose` starts to close the state. They still do not wait for a running call. A `__gc` that `Dispose` runs still reads them, on its own thread | `fix(runtime): lock the statistics against Dispose` |
| A method with an IntKey patch in the process-wide list (xLua in the injected assembly, without `HotfixBridges`), called while another thread removes the patch | `NullReferenceException` | Runs the original method. To get it, build the assemblies again and inject those: the injector skips an assembly it has already injected | `fix(editor): check the IntKey bridge the injected code reads` |
| A Lua function given to C# as a delegate again at the moment the garbage collector frees its earlier delegate on another thread | `NullReferenceException`, once in about a million conversions in a test that collected all the time | Makes a new delegate | `fix(runtime): read a delegate bridge's weak reference once` |
| A memory snapshot (`XLUA_MEMORY_DIAGNOSTICS`) or the old leak checker, run while `load` calls its reader function (Lua 5.3 to 5.5) | Read the upvalues of the function that is still loading through a null pointer: a crash | The unfinished function is reported without upvalues | `fix(native): skip a function that is still loading in a snapshot` |
| A constructor with an `out` parameter before another parameter, in generated code (also `GEN_CODE_MINIMIZE`) | The arguments after the `out` parameter were read one place too far: `C(out int a, int b)` called with 5 got `b` = 0 | Read in order, as for methods and as without generated code | `fix(generator): read constructor arguments after an out parameter` |
| A `[LuaCallCSharp]` enum of type `long` or `ulong`, in generated code (also `GEN_CODE_MINIMIZE`) | Values were cut to 32 bits, and two values with the same low bits became the same object | The whole value | `fix(generator): keep all 64 bits of a long enum` |
| A method whose overload C# chooses otherwise than Lua's best match, in generated code (also `GEN_CODE_MINIMIZE`): an override next to a new overload (`override F(int)` and `F(long)`), `F(in int)` next to `F(int)`, `F(int)` next to `F(int, int = 5)`, a generic next to a plain overload | The arguments were matched with one overload and the call went to another: `F(1)` called `F(long)`. With different results the code did not compile | The matched overload is called, as without generated code | `fix(generator): call the overload the arguments were matched with` |
| A property named `Item` in a class without an indexer, in generated code (also `GEN_CODE_MINIMIZE`) | Missing: reading gave nil and setting raised an error | Bound, as without generated code | `fix(generator): bind a property named Item` |
| A Lua table converted to a `[GCOptimize]` class with a base class, in generated code | The public fields of the base class were ignored | Set, as for a class without `[GCOptimize]`; also a field that the class hides with a member of the same name | `fix(generator): set inherited fields of a class from a table` |
| A value of type `System.ValueType` or `System.Enum` that generated code passes to Lua (results, `out` values, arguments of delegates) | A number or `bool` came to Lua as a C# object. A `[LuaCallCSharp]` enum or `[GCOptimize]` struct could not go back to C#: "unpack fail for Color" | Comes as a result of type `object` does | `fix(generator): push ValueType and Enum values by their type` |
| `[Out]` or `[In, Out]` on a parameter that is not `out` (`int Read([Out] byte[] buffer, int count)`), in emitted wrappers and bridges, and `[Out]` alone in reflection wrappers | Taken for an `out` parameter: Lua did not pass it, the method got null, the next arguments moved up, and the array was an extra result | An ordinary parameter, as in generated code. Drop workarounds that leave the argument out | `fix(runtime): take [Out] for out only on by-ref parameters` |
| Setting an indexer through a reflection wrapper with a value that does not fit (`obj[1] = "x"` for `int this[int]`) | Stored 0 or null | Raises an error, as in generated and emitted wrappers | `fix(runtime): check the value a reflected indexer sets` |
| A class whose overloads of a name Lua cannot call (a generic method without a class constraint), through a reflection wrapper, with a method of that name in a base class | Every call raised `invalid arguments` | The base class's method is called, as in generated and emitted wrappers. Without one the name is nil | `fix(runtime): do not hide a base method behind uncallable ones` |
| A Lua table converted to a class or struct through reflection, with a key that names a public static field | The static field was set, for the whole program; a `const` raised an error | Only instance fields are set, as in generated code | `fix(runtime): do not set static fields from a table` |
| `params byte[]` in emitted wrappers and bridges | The method got null for `F(1, 2)` and the bytes of the text for `F("abc")`; a Lua function called through a `params byte[]` delegate got one string | One Lua value per element, as in generated code and reflection. To pass a whole string, declare `byte[]` without `params` | `fix(runtime): pass a params byte[] by element in emitted code` |
| `S(...)` through a reflection wrapper for a struct | `S()` gave the zero struct although a constructor had only optional, `params` or `out` parameters; a struct without constructors took any arguments and ignored them | `S()` calls that constructor, as in generated and emitted wrappers (C#'s own `new S()` still gives the zero struct). Arguments that fit no constructor raise `invalid arguments` | `fix(runtime): construct a reflected struct as generated code does` |
| A struct method, property or indexer called without the struct (`s.Move(nil, 1)`), in generated code, for a struct without `[GCOptimize]` | Ran on a zero struct | Raises `S expected, got nil`, as for `[GCOptimize]` structs and without generated code | `fix(generator): refuse nil for the self of a struct` |
| A delegate that xLua pushes as a Lua function (every C# callback of the bridge), outside Unity (`XLUA_GENERAL`) and on UWP | A strong `GCHandle` per push that was never freed: every pushed closure, with its translator and its `LuaEnv`, stayed in memory for the life of the process, and a collectible `AssemblyLoadContext` that held xLua could not unload. A Unity build kept nothing, which Mono and IL2CPP allow and CoreCLR does not: there a collected delegate ends the process on the next call from Lua | No handle. A closure is kept by its env until the env is collected, a static method's delegate once per method. Whether C# keeps them is decided when the runtime starts: no on Mono and IL2CPP (as before), yes elsewhere, so also in the CoreCLR editor and players of Unity 7 | `fix(runtime): keep Lua's C# callbacks alive on CoreCLR, without handles` |
| `LuaScript` with a `TimeLimit`: the watchdog thread | Started with the first such script and never ended | Ends one second after the last script with a time limit is disposed, and starts again with the next one. A thread that never ends keeps its code loaded, so a CoreCLR code reload could not unload it | `fix(runtime): end the idle watchdog thread of LuaScript` |
| A `[CSharpCallLua]` interface or delegate type that is not public, bridged by Reflection.Emit (Editor and outside Unity, no generated code), on .NET and CoreCLR | `TypeLoadException`: "is attempting to implement an inaccessible interface". Mono does not check and made the bridge | The bridge is made, as on Mono | `fix(runtime): let emitted bridges use non-public types on CoreCLR` |
| `CS.Namespace.Type` on .NET and CoreCLR while two versions of an assembly are loaded (a code reload whose old `AssemblyLoadContext` is not collected yet) | The first type with the name in the order of `AppDomain.GetAssemblies`, which could be the old code's | The type of the load context xLua itself is in, if it has one with the name | `fix(runtime): find a type by name in xLua's own load context first` |
| `XLua.Mini.dll` built by Mono's `mcs` and run on .NET 5 or later, and the runtime compiled for .NET without the SDK's own defines | `MissingMethodException` for `AppDomain.DefineDynamicAssembly` in the first `LuaEnv`, or CS1061 | Works: the emit assembly is made with `AssemblyBuilder.DefineDynamicAssembly` on every runtime | `fix(runtime): define the emit assembly without a framework define` |
| `new LuaEnv()` and `new LuaScript()` when the native library is missing, cannot be loaded, lacks a function or has another version | The runtime's own message (Mono: `xlua assembly:<unknown assembly> type:<unknown type> member:(null)`), or `wrong lib version expect:N but got:M` | The same exception types (`DllNotFoundException`, `EntryPointNotFoundException`, `BadImageFormatException`, `InvalidProgramException`) with a message that says what is wrong and what to do; the runtime's exception is the `InnerException` | `fix(runtime): say what to do when the native library does not load` |
| `LuaEnv.DoString` and `LoadString` with null code, `LuaEnv.AddLoader(null)` | `NullReferenceException` for a null `byte[]`; `ArgumentNullException` of the text encoder for a null string; a null loader made every later `require` fail with a `NullReferenceException` | `ArgumentNullException` for `chunk` ("the Lua code is null: ...") or `loader`, at the call | `fix(runtime): explain the errors of LuaEnv's life cycle and nil values` |
| The texts of these errors: any use after `Dispose`, `LuaTable.Get` and `GetInPath` of a missing value as a value type, a Lua error whose value is a table | `this lua env had disposed!`, `can not assign nil to int`, `table :11` | The same exception types. The first two messages start with the old text and go on with the key and what to do. An error table gives `the Lua error is a table (table :11), ...`. Code that compares a whole message must compare its start | same commit |
| The texts of these errors: `This type must add to CSharpCallLua: T`, `No such type: T`, `param need a type`, `xlua.access, no field __Hotfix0_M` | Only that text | The same types and the same start, then the likely causes and the fix. The change of `No such type` is in a built-in Lua chunk: rebuild a bytecode-only native library (`XLUA_BYTECODE_ONLY`) from the same sources | `fix(runtime): say how to fix a missing bridge, type or injection` |
| A C# method called with `.` instead of `:` (or a static one with `:`), arguments that no overload takes, an event called without `'+'` or `'-'` | `c# exception:System.NullReferenceException: ...`, `invalid arguments to T.M!`, `#3 need System.Action!` | The same start, then a hint to use `:` or `.`, the types of the arguments Lua passed (`invalid arguments to T.M! got (string, number)`) or the event's syntax, in every binding mode. In `GEN_CODE_MINIMIZE` builds the hint on `NullReferenceException` needs the wrapper's name in the stack trace | `fix(runtime): say what Lua passed when a C# call is refused` |
| `LuaTable.Get<T>`, `GetInPath<T>`, `Cast<T>` and the result of `LuaFunction.Func`, with a class `T` that no C# code creates, in a player stripped at Medium or High | null, without an error: the linker had removed the constructor | A new `T` with the table's values. The linker still cannot see classes that a table reaches another way: the type of a field, the elements of a list, a delegate's result. Create one in C#, or use `[Preserve]` or `[ReflectionUse]` | `fix(runtime): keep what only Lua reaches in stripped players` |
| `CS.XLua.Cast.Int32(1)` and the other `XLua.Cast` types, in a player stripped at Medium or High | `No such type: XLua.Cast.Int32` | Work as in the Editor | `fix(runtime): keep what only Lua reaches in stripped players` |
| A method without generated bindings that has a Nullable enum parameter with a default (`Kind(Color? c = Color.Red)`), called from Lua without that argument, in an IL2CPP player of Unity 2021.3 or 2022.3 | C# got a random number: libil2cpp boxes memory that it did not write | "invalid arguments": the value cannot be read there, so Lua passes the argument, or the type gets generated bindings. Unity 6 and other runtimes pass the default | `fix(runtime): refuse a default that IL2CPP cannot tell` |
| A method with an `in` parameter through a reflection wrapper, in a player stripped at High | The argument came back as one more result, as for `ref`: the linker had removed the attribute that tells `in` from `ref` | No extra result, as in the Editor | `fix(runtime): keep what only Lua reaches in stripped players` |
| A short text that C# reads from Lua again: `SetFloat("speed", v)`, `LuaTable.Get<string>` | A new `string` object for each read | The same object from the third read on, for ASCII texts of up to 32 bytes, so nothing is allocated. Only code that compares string references or locks on such a string can see it. Each `LuaEnv` keeps up to 512 of them: 8 KB for their places, and up to about 50 KB of strings | `perf(runtime): make no new string for a name that C# has read before` |
| `LuaFunction.Call` with one to four arguments | `params object[]`: an array and a box for each number | The generic overloads `Call<T1>` to `Call<T1, T2, T3, T4>`, which C# prefers when the code is compiled again. Lua gets the same values, and the results are the same `object[]`. An array of references (`string[]`, `object[]`) is still the list of the arguments, and an `int[]` still one argument. Different in two rare cases: generic code of your own that passes a `T[]` without `where T : class` now passes an array of references as the list; a type with an implicit conversion to `object[]` is now one argument. A project that added a `Call` with the same type parameters to the partial class `LuaFunction` removes its own | `perf(runtime): pass arguments of LuaFunction.Call without boxes` |
| LuaJIT: `__gc` for a C# struct in Lua (`Vector3`) | The collector looked at every userdata, so a `__gc` that a script added to the metatable of a struct type ran for the structs that were there already | As on Lua 5.x: a `__gc` counts for a struct when it is in the metatable at the time the struct gets it, when C# pushes the struct or through `debug.setmetatable`. In return the collector no longer stops for each struct that has died: the longest frame of a game with many positions went from 9 to 2 ms | `perf(lua): keep structs out of LuaJIT's list of userdata` |
| `LuaEnv.Dispose` when C# no longer holds a Lua function as a delegate | Could still throw `try to dispose a LuaEnv with C# callback!`: IL2CPP's collector takes old values on the stack for references, and a call that had returned left the delegate there | That part of the stack is overwritten before the collection, so such a delegate is rarely in the warning of the next row | `fix(runtime): do not let old stack values stop LuaEnv.Dispose` |
| `LuaEnv.Dispose` while C# still holds Lua functions as delegates, or a hotfix is installed | Threw `InvalidOperationException` ("try to dispose a LuaEnv with C# callback!") and left the env open | Closes the env and logs one warning that names up to five of them: the delegate type and where the function is defined. A later call of such a delegate, or of a method with such a hotfix, throws `ObjectDisposedException`, on every thread. Code that caught the old exception to try again later does not need that any more; code that used it to find leaks finds the same names in the warning. `Dispose` still throws "a LuaEnv cannot be disposed while one of its calls runs", now also in C# code that runs while the result of a delegate is read. There is no define for the old behaviour | `feat(runtime): close a LuaEnv also while C# holds its functions` |
| The scripting define `SINGLE_ENV` | One `LuaEnv` at a time, without a look at which one a call belongs to; a second one ended in `NullReferenceException`s. In no guide | Removed: it has no effect, and several environments always work. It saved 0 to 5% of a call from Lua, a few nanoseconds, since xLua-NG remembers the last environment | `refactor(runtime): remove the define SINGLE_ENV` |
| The traceback of an error in a getter, a setter or a property that a base class declares, on Lua 5.3 to 5.5 | One line `[C]: in ?` for each class between, above `[C]: in metamethod 'index'` | Without these lines: xLua now looks through the base classes in one call, and `self.transform` takes less than half the time. The message, the other lines and which member is found stay as they were. `debug.traceback` and a `call` hook see fewer C functions. LuaJIT is unchanged | `perf(native): find inherited members in one call` |
| `list[5]` in Lua for a `KeyedCollection<int, T>` without generated bindings, in an IL2CPP player whose C# never uses this indexer | The element at position 5, or an error for its absence: Unity's linker had removed the indexer by key and left that of the base class | The element with the key 5, as in the Editor: xLua's `link.xml` keeps the indexer in games that have such a type | `fix(editor): keep the key indexer of KeyedCollection in players` |
| `Math`, `Mathf`, `Vector2`, `Vector3`, `Vector4`, `Vector2Int` and `Vector3Int` without generated bindings, in an IL2CPP player | Unity's linker removed the overloads that no C# calls, at every stripping level, and Lua got another one or an error: `Mathf.Abs(-3)` gave 3.0, `Math.Max(9007199254740993, 1)` gave 1, and `2 * v` could raise | As in the Editor: xLua's `link.xml` keeps these types whole. A player grows by about 100 KB, 31 KB when compressed. The define `XLUA_NO_KEPT_VALUE_TYPES` turns it off; the minimal preset does without, unless `XLUA_REFLECTION` is defined too | `fix(editor): keep Math, Mathf and the vectors whole in players` |
| A call by reflection of a method of which the linker removed an overload, in a development player | Silent: Lua got another overload or an error | One warning for each type, with the `[ReflectionUse]` line that keeps it. It needs the source generator, which writes how many overloads there were: a project without it gets no warning. The call itself is unchanged. The define `XLUA_NO_STRIPPED_WARNING` turns it off; release players have no such code | `feat(runtime): say when an overload is missing in a development player` |
| C# objects that a script makes and drops, on Lua 5.3 to 5.5 (`local x = Enemy(i)` in a loop, a struct without `[GCOptimize]`, a delegate that C# returns) | When they were most of a script's garbage, Lua collected them slower than the script made them: after 2.4 million, one env held a million C# objects | Each counts for 512 bytes more in the pace of Lua's collector (`HANDLE_WEIGHT` in `build/xlua.c`), so about a thousand wait in a small script, more with a large heap. `collectgarbage("count")` and `MemoryLimit` still count the real bytes. A script that makes thousands of C# objects per second collects more often: up to 30 µs per frame with 75 MB of Lua, and in generational mode more steps of 5 to 40 ms in place of a few of a second ([measured](research/2026-12-25-dropped-objects.md)). LuaJIT is unchanged | `fix(native): collect dropped C# objects as fast as they are made` |
| `xlua.tofunction` and the function that `xlua.get_generic_method` returns, called again for the same method | Each call kept about 1 KB of C# memory until the env closed | The env keeps one C# wrapper per method. The Lua function is still a new one each time | `fix(runtime): keep one wrapper for each method of xlua.tofunction` |

## Opt-in defines (no change unless defined)

| Define | Effect | Docs |
|---|---|---|
| `XLUA_NO_STREAMING_ASSETS_LOADER` | Removes the StreamingAssets `require` searcher (the minimal preset defines it; `luaenv.AddLoader(StreamingAssetsLoader.Load)` adds the same lookup back). Until 2026-10-29 it also saved 570 KB of an Android APK that does not otherwise use UnityWebRequest; the searcher no longer uses `WWW` there | [Lua_Loaders.md](../Assets/XLua/Doc/Lua_Loaders.md) |
| `XLUA_LOCK_METATABLES` | `getmetatable` on bridge objects returns `"locked"` and `setmetatable` fails | [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md), [Security.md](../Assets/XLua/Doc/Security.md) |
| `XLUA_BRIDGE_CHECKS` | Keeps the bridge checks (see [Changes in every build](#changes-in-every-build)) in release players, which otherwise leave them out. The Editor, Development Builds and `XLUA_GENERAL` builds have them without the define | [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md#xlua_bridge_checks), [Security.md](../Assets/XLua/Doc/Security.md#bridge-checks-in-debug-builds) |
| `XLUA_NO_BRIDGE_CHECKS` | Leaves the bridge checks out of the Editor, Development Builds and `XLUA_GENERAL` builds too, as in release players: for profiling the call costs of a Development player, and for programs that ship on `XLUA_GENERAL`. `XLUA_BRIDGE_CHECKS` wins when both are defined | [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md#xlua_no_bridge_checks) |
| `XLUA_RESTRICT_GETMETATABLE` | `xlua.getmetatable` returns a copy without `__gc` and the tag; editing it changes the type only after `xlua.setmetatable` | [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md#xlua_restrict_getmetatable) |
| `XLUA_LOCK_XLUA_TABLE` | `xlua` is a read-only proxy (`xlua.f = v` raises; code that adds functions must use `rawset`), `pairs(xlua)` lists nothing on LuaJIT, and xLua's helpers keep the functions they started with | [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md#xlua_lock_xlua_table) |
| `XLUA_RESTRICT_PRIVATE_ACCESS` | Without `HOTFIX_ENABLE`: no `xlua.access`, `xlua.private_accessible` or `xlua.hotfix`. With it: `xlua.access` reaches only `__Hotfix` fields. Always: `xlua.tofunction` and `xlua.get_generic_method` take public methods only. Since 2026-10-29 `xlua.get_generic_method` raises `xlua.get_generic_method: T has no public generic method 'M'.` when the type has none of that name, instead of returning `nil` for a later "attempt to call a nil value"; in an IL2CPP player the error adds that stripping may have removed it and how to keep it (`[ReflectionUse]` or a link.xml). Code that tested the result for `nil` must use `pcall`. Legacy without the define still returns `nil` | [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md#xlua_restrict_private_access) |
| `XLUA_NO_LOAD_ASSEMBLY` | No `xlua.load_assembly` | [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md#xlua_no_load_assembly) |
| `XLUA_STRICT_INT_RANGE` | An integral Lua number outside the range of an `sbyte`, `byte`, `short`, `ushort`, `char`, `int` or `uint` slot raises `value out of range` (`bad argument #1 to 'Foo' (value out of range)` for an argument) instead of wrapping: `Byte(300)`, `UInt(-1)`. `long` and `ulong` keep their bit patterns. Not part of any preset yet | [bridge-audit.md](research/bridge-audit.md#c4-part-2-the-other-integer-slots-changed) |
| `XLUA_STRICT_ARGUMENTS` | A missing argument without a default value, and a value of another type for a number or `bool` parameter, field or property, raise `bad argument #1 to 'Hit' (number expected, got no value)`. Without the define a method with one overload reads them as 0, `false`, `true` or null, as upstream does. Numeric strings, `nil` for a `bool`, a reference type or `Nullable<T>`, and extra arguments stay allowed. Not part of any preset. The quick start switches it on for new projects; yours does not get it, see [below](#switching-on-xlua_strict_arguments) | [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md#xlua_strict_arguments) |
| `XLUA_NO_SIGNATURE_LOADER` | `SignatureLoader` is not compiled, and with it the RSA/SHA-256 code it pulls in (−239 KB on an Android APK at Minimal stripping; nothing at Medium, which already strips it) | [signature.md](../Assets/XLua/Doc/signature.md) |
| `XLUA_NO_TEMPLATE` | Players do not open the `template` Lua library and do not compile `XLua.TemplateEngine`. The Editor (`UNITY_EDITOR`) and the command-line tools keep both, for code generation and custom templates | [Custom_Generate_EN.md](../Assets/XLua/Doc/Custom_Generate_EN.md) |
| `XLUA_NO_UTIL` | Leaves out the embedded `xlua.util`; `require 'xlua.util'` then fails unless a loader or `Resources` provides it | [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md#xlua_no_util) |
| `XLUA_NO_PROFILER` | Leaves out the embedded `perf.profiler`, except in the Editor and in Development Builds (`UNITY_EDITOR`, `DEVELOPMENT_BUILD`) | [Performance_Analysis.md](../Assets/XLua/Doc/Performance_Analysis.md) |
| `XLUA_ANDROID_SOURCE_PLUGIN` | Android imports the bridge from `__Internal` for a source-plugin build | [build/UNITY_SPIKE.md](../build/UNITY_SPIKE.md) |
| `XLUA_REDUCED_DEBUG` | In release players (not the Editor, Development Builds or the `XLUA_GENERAL` tools), a `LuaEnv` created without `LuaOptions.Libraries` gets a `debug` table with only `traceback` and `getinfo`. `xlua.util`'s `state` and `print_func_ref_by_csharp` then fail (they need `debug.getmetatable`, `setmetatable` and `getregistry`), and on LuaJIT `util.createdelegate` as well; debuggers and `debug.sethook` are gone. A `LuaEnv` that needs the whole library passes `Libraries = LuaLibs.All` | [presets.md](design/presets.md#the-minimal-column-as-implemented), [bridge-hardening.md](design/bridge-hardening.md#b-reduced-debug-library-audit-item-7-done-2026-10-18-with-option-1) |
| `XLUA_REDUCED_LIBS` | Each `LuaEnv` takes away what a library built with `XLUA_PRESET=minimal` does not contain, unless its native library is one: `io`, `dofile`, `loadfile`, `os` except `time`, `clock`, `date` and `difftime`, `package.loadlib` and the C searchers, and LuaSocket and `mime` in `package.preload`. `LuaOptions.Libraries` cannot bring them back. The library's size does not change | [Presets](#presets) below |
| `XLUA_PRESET_MINIMAL` | The minimal preset: every define of its column at once, see [Presets](#presets) below | [presets.md](design/presets.md#implemented-legacy-and-minimal) |
| `XLUA_UTIL` | With `XLUA_PRESET_MINIMAL`: keeps the embedded `xlua.util`, which the preset leaves out. No effect without the preset | [presets.md](design/presets.md#the-minimal-column-as-implemented) |
| `XLUA_NO_REFLECTION` | No reflection fallback and no CodeEmit: a C# type without generated bindings keeps its class table, `typeof` and its objects, but Lua using a member it declares raises `cannot use T.m: T has no generated bindings ...` with the fix, and the Editor emits no delegate or interface bridges, as players. The reflection wrapper code is not compiled unless `xlua.private_accessible` exists. Part of the minimal preset, see [Reflection off in the minimal preset](#reflection-off-in-the-minimal-preset) | [presets.md](design/presets.md#reflection-fallback-and-codeemit-as-implemented) |
| `XLUA_REFLECTION` | With `XLUA_PRESET_MINIMAL`: keeps the reflection fallback and CodeEmit, which the preset turns off (`XLUA_NO_REFLECTION`). No effect without the preset | [presets.md](design/presets.md#reflection-fallback-and-codeemit-as-implemented) |
| `XLUA_NO_GCM` | With `XLUA_PRESET_MINIMAL`: keeps the plain wrappers (a native callback per wrapped member) instead of the `GEN_CODE_MINIMIZE` wrappers the preset selects since 2026-10-19. No effect without the preset, and none when `GEN_CODE_MINIMIZE` is defined too | [presets.md](design/presets.md#the-minimal-column-as-implemented) |
| `XLUA_MEMORY_DIAGNOSTICS` | Compiles the Lua memory diagnostics (`LuaEnv.TakeMemorySnapshot()`, `LuaMemoryDiagnostics.Diff()`, the `xlua.memory` module) into a release player. The Editor and Development Builds (`UNITY_EDITOR`, `DEVELOPMENT_BUILD`) always have them; other release players carry none of their code | [Performance_Analysis.md](../Assets/XLua/Doc/Performance_Analysis.md#memory-snapshots) |

### Switching on XLUA_STRICT_ARGUMENTS

A project that comes from Tencent/xLua does not get this define: scripts that ran for years can rely on a missing argument
being 0. xLua-NG's quick start switches it on for new projects (owner decision of 2026-12-24). When you are ready:

1. Work on a branch. Add `-define:XLUA_STRICT_ARGUMENTS` as a line of its own to `Assets/csc.rsp`; make the file if there is
   none. It then holds for the Editor and every platform. If you replaced xLua's plugins and C#, nothing else is needed: the
   source generator follows xLua.
2. Play through the game in the Editor. Each mistake raises `bad argument #1 to 'Hit' (number expected, got no value)` with the
   script and line, when that line runs and not before. So search the scripts too for calls that leave out the last arguments.
3. Write what C# got until now: `p:Hit(0)` for `p:Hit()`, `obj:Find(name, nil)` for `obj:Find(name)`, `x ~= nil` for
   an object passed as a `bool`. A `nil` for a `bool` and a numeric string need no change.
4. Release with it when the errors have stopped. To go back, delete the line: no script needs the define, so all your
   corrections stay right without it.

## Presets

A preset is a set of the opt-in defines above and of native build options
([presets.md](design/presets.md)). `legacy` and `minimal` are described here; the
third, `core` (`XLUA_CORE_ONLY`), has only `LuaScript`, without the bridge
([XLua.Core and LuaScript](#xluacore-and-luascript)):

- **`legacy`** is the default and needs nothing. It behaves as described on this
  page without any opt-in define.
- **`minimal`** leaves out what most projects do not use and turns on the bridge
  hardening. Select it in two places:
  1. **C#:** add the scripting define `XLUA_PRESET_MINIMAL` in Player Settings
     (Other Settings, Scripting Define Symbols) for each platform. It implies
     `XLUA_NO_STREAMING_ASSETS_LOADER`, `XLUA_NO_SIGNATURE_LOADER`,
     `XLUA_NO_TEMPLATE`, `XLUA_NO_UTIL` (unless `XLUA_UTIL` is also defined),
     `XLUA_NO_PROFILER`, `XLUA_NO_LOAD_ASSEMBLY`, `XLUA_LOCK_METATABLES`,
     `XLUA_RESTRICT_GETMETATABLE`, `XLUA_LOCK_XLUA_TABLE`,
     `XLUA_RESTRICT_PRIVATE_ACCESS`, `XLUA_REDUCED_DEBUG`, `XLUA_REDUCED_LIBS`, `XLUA_NO_REFLECTION`
     (unless `XLUA_REFLECTION` is also defined) and, since 2026-10-19,
     `GEN_CODE_MINIMIZE` (unless `XLUA_NO_GCM` is also defined; below); each
     one's behaviour change is in the table above. The bridge checks follow
     the build type in every preset, minimal included (until 2026-10-19 the
     minimal preset kept them in release players). A `csc.rsp` entry also works for the
     C#, but the native plugin selector reads only Player Settings. Code of your
     own that tests one of those defines must also test `XLUA_PRESET_MINIMAL`.

     **The minimized wrappers (since 2026-10-19):** the preset selects the
     source generator's `GEN_CODE_MINIMIZE` mode ([below](#source-generator-preview)):
     every wrapped member is a C# method that xLua's one native trampoline
     calls, instead of a native callback of its own. That makes an Android
     player smaller and each call into C# a little slower
     ([the numbers](../Assets/XLua/Doc/Configure_EN.md#presets)). The source generator reads the same
     rule from each assembly's defines, so `XLUA_PRESET_MINIMAL` must be defined
     for every assembly with bindings, as Player Settings do; an assembly whose
     mode differs from xLua's gets warning `XLSG013`. In the Editor and other
     Mono builds, a type without generated bindings now gets reflection
     wrappers instead of CodeEmit's emitted ones, as `GEN_CODE_MINIMIZE` always
     did (CodeEmit's delegate bridges stay). Projects that prefer the faster
     calls define `XLUA_NO_GCM` next to the preset: the rest of the preset
     stays, the wrappers are the plain ones, and xLua and the generator both
     follow it. `GEN_CODE_MINIMIZE` defined explicitly wins over `XLUA_NO_GCM`.
     Before, a minimal project used the plain wrappers unless it defined
     `GEN_CODE_MINIMIZE` itself.
  2. **Native:** build the `minimal` plugin variant next to the default plugin,
     `XLUA_VARIANT=minimal XLUA_PRESET=minimal build/make_android_lua55.sh` and
     `build/make_ios_lua55.sh` likewise, and copy `Plugins/<platform>/xlua-variants/minimal/`
     into `Assets/Plugins` (run **XLua/Plugin Variants/Copy Import Settings**
     once). The selector then ships it in release builds; a Development Build
     ships the `development` variant where one exists. The minimal library has
     no LuaSocket (`require "socket"` and `require "mime"` fail with "module not
     found"), no `io` library (`io` is `nil`); `os` has only `time`, `clock`,
     `date` and `difftime` (no `getenv`, `exit`, `remove`, `rename`,
     `setlocale` or `tmpname`); there is no `package.loadlib` and no C
     searchers, so `require` does not look on `package.cpath` and C modules
     cannot be loaded at run time (the library does not link `libdl`;
     `require` with `package.preload`, `package.path`, custom loaders and xLua's
     other searchers works); `dofile` and `loadfile` are `nil`; no leak checker
     (`General/LuaMemoryLeakChecker`) and no memory snapshot walk (except the
     iOS, tvOS and visionOS static libraries, since 2026-10-18: without it an
     iOS Development player did not link; release players leave it out), and on
     Android it exports only the functions the C# imports, so native Lua modules
     loaded at run time cannot link against the Lua API
     ([build/README.md](../build/README.md#presets)). Without the variant the
     build warns and uses the default plugin; the minimal C# works on it.
     Since 2026-12-24 scripts see the same there: `XLUA_REDUCED_LIBS` takes
     the functions above away when a `LuaEnv` starts. Before, `io`,
     `package.loadlib` and LuaSocket stayed on every platform without a minimal
     library, such as the Editor and desktop players with the UPM package. A
     library built with `XLUA_PRESET=minimal` is left as it was built, so
     `XLUA_PRESET=minimal XLUA_LUASOCKET=ON` still gives LuaSocket, for
     example for a debugger. The native library says what it contains
     (`xlua_build_info()`, new), and the errors for a wrong library name it.
  3. **iOS Simulator:** a build with Player Settings > Target SDK = Simulator
     SDK needs simulator libraries: `XLUA_IOS_SDK=simulator` with the iOS
     scripts builds them as the variants `simulator` and `minimal_simulator`
     (`Plugins/iOS/xlua-variants/<name>/`), which the selector takes for
     simulator builds only ([build/README.md](../build/README.md#ios-simulator)).

Apart from `xlua.util` (`XLUA_UTIL`), the reflection fallback
(`XLUA_REFLECTION`) and the plain wrappers (`XLUA_NO_GCM`), a C# part of the
preset cannot be turned back on while the preset define is set; every native option set in the environment or with
`-D` wins over the preset (`XLUA_PRESET=minimal XLUA_LUASOCKET=ON ...`). The
owner decided the values that were provisional on 2026-10-18, as they were
([presets.md](design/presets.md#owner-decisions-2026-10-18)).

### Reflection off in the minimal preset

Since 2026-10-19 the minimal preset turns off the reflection fallback and
CodeEmit (`XLUA_NO_REFLECTION`). Lua reaches the members of a C# type only
through the bindings the source generator writes, in players and in the Editor
alike:

- **A type without bindings** keeps `CS.T`, `typeof(CS.T)` and its nested
  types, and its objects still pass through Lua and back to C#. Using a member
  the type declares raises, for example:

  ```text
  cannot use Game.Inventory.Count: Game.Inventory has no generated bindings, and this build
  does not reach C# through reflection (XLUA_NO_REFLECTION, part of XLUA_PRESET_MINIMAL).
  Mark it [LuaCallCSharp], or add [assembly: XLua.LuaCallCSharp(typeof(Game.Inventory))] for a
  type you cannot change (XLua > Migrate Configuration to Attributes converts configuration
  lists), or define XLUA_REFLECTION
  ```

  `cannot set T.m` and `cannot construct T` follow the same pattern. Members of
  a base class that has bindings still work through the type
  (`myScript.gameObject` on a `MonoBehaviour` subclass without bindings), and a
  name no type declares is `nil`, as before.
- **Enums without bindings:** values pass and numbers convert, but `CS.E.Name`
  and `CS.E.__CastFrom` raise; mark the enum `[LuaCallCSharp]`.
- **`[GCOptimize]` structs without bindings:** `[GCOptimize]` gives a struct
  its pusher and reader, not a wrapper, so Lua gets the values but `v.x`
  raises `has no generated bindings`. Since 2026-10-28 the source generator
  says so at compile time: warning XLSG014 names each struct that an assembly
  configures with `[GCOptimize]` and that neither it nor a referenced assembly
  binds. Mark the struct `[LuaCallCSharp]` too (or
  `[assembly: XLua.LuaCallCSharp(typeof(T))]`). A packable
  `OptimizeFlag.PackAsTable` struct is a Lua table and needs nothing. xLua's
  own UnityEngine defaults (`Vector3` and the others) and the structs of
  other referenced assemblies are reported (since owner decision Q41 of
  2026-10-28) only where a member your assembly binds passes one, such as a
  bound method that returns a `Vector3`, or (since owner decision Q58 of
  2026-10-28) a `[CSharpCallLua]` delegate or interface of your assembly
  takes or returns one; the warning names that member, delegate or interface
  member, and for your own structs the first such delegate or interface. Bind
  the ones your Lua code reads fields of.
- **`obj:ToString()`, `obj:GetType()`, `obj:Equals()`** come from
  `System.Object`, and `t.Name` from `System.Type`, which the preset does not
  bind for you (owner decision, 2026-10-28): bind them
  (`[assembly: XLua.LuaCallCSharp(typeof(object), typeof(System.Type),
  typeof(System.Reflection.MemberInfo))]`, the last for `Name`; the
  examples bind `object`) if your Lua code uses them. Without bindings their
  error ends with a hint: `tostring(obj)` and `tostring(typeof(CS.T))` work
  without bindings and give `ToString()` followed by `: ` and the hash code.
  `xlua.util` helpers that use C# types, such as `util.createdelegate`, need
  those types bound too.
- **Delegates and interfaces:** the Editor no longer emits bridges for
  `[CSharpCallLua]` types without generated ones, so a missing bridge fails in
  the Editor as it does on the device: `This type must add to CSharpCallLua: T.
  Mark it [CSharpCallLua] ...`. Delegates that Lua calls and `CS.D(f)` work as
  before.
- **Lua tables converted to classes or structs** (since 2026-10-28, owner
  decision): a table where C# expects a class or struct converts only through
  the converter the source generator writes for a `[GCOptimize]` type (a
  struct, or a class with a public parameterless constructor). Before, the
  preset still filled the object's public fields from the table through
  reflection. This covers parameters, fields and properties Lua sets,
  `LuaTable.Get<T>` and `Cast<T>`, `LuaFunction.Func` and `Cast<T>`, delegate
  and interface results, and the elements of arrays, lists and dictionaries.
  Otherwise it raises, for example:

  ```text
  cannot convert a table to Game.SpawnInfo: Game.SpawnInfo has no generated table converter,
  and this build does not fill C# objects from tables through reflection (XLUA_NO_REFLECTION,
  part of XLUA_PRESET_MINIMAL). Mark it [GCOptimize], or add
  [assembly: XLua.GCOptimize(typeof(Game.SpawnInfo))] for a type you cannot change, so that the
  source generator writes one; or pass a Game.SpawnInfo object instead of a table, or define
  XLUA_REFLECTION
  ```

  `[LuaCallCSharp]` writes no table converter. A C# object of the type still
  passes, and a table still converts to an array, a `List<T>` or a
  `Dictionary<K, V>`, whose elements follow the same rule. A packable
  `[GCOptimize]` struct that a table converts to through `Cast<T>` or as a
  list element now uses its generated reader, which reads the fields the
  same way and also the `[AdditionalProperties]` properties. Legacy, and the
  preset with `XLUA_REFLECTION`, are unchanged.
- **Still through reflection:** the members the source generator leaves to
  reflection on a bound type (`[DoNotGen]`, info XLSG004), which it names at
  compile time and preserves for the linker; `xlua.private_accessible` (with
  `HOTFIX_ENABLE`), which on a type without bindings now also makes its public
  members and constructors reachable; `xlua.get_generic_method`,
  `xlua.tofunction`, `xlua.access`. These are explicit: a script names them,
  and the preset keeps them (owner decision, 2026-10-28).
- **`pairs`** over a C# collection works without bindings for the collection
  or its enumerator.
- **`[ReflectionUse]`** keeps only its meaning for the linker (link.xml); it
  does not make its type reachable without bindings (owner decision,
  2026-10-28). `XLUA_REFLECTION` is the opt-in, for the whole project.
- **link.xml keeps only what the bindings call** of a `[LuaCallCSharp]` type
  (and its `DoNotGen` and fallback members), unless `HOTFIX_ENABLE` is defined;
  legacy, and minimal with `HOTFIX_ENABLE`, keep every such type whole, as
  upstream did (owner decision Q75 of 2026-10-29; "Stripping (M5)" under
  [Source generator](#source-generator-preview)). Members your own C#
  reaches by reflection on a bound type need `[ReflectionUse]` for it.
- **To keep reflection**, define `XLUA_REFLECTION` next to
  `XLUA_PRESET_MINIMAL`. A project without the source generator needs it, since
  nothing is bound there. **XLua > Validate Setup** warns when the preset is on
  without it and an assembly has configuration but no generated bindings.

### `LuaOptions.Libraries`

- **New option, no change by default:** `new LuaEnv(new LuaOptions { Libraries
  = LuaLibs.Safe | LuaLibs.Package })` opens only the selected standard
  libraries; `LuaLibs.Default` (0, also what `new LuaEnv()` uses) keeps every
  library the native library contains, except under `XLUA_REDUCED_DEBUG` (above).
  The base library is always open, and a library the native build does not
  contain (CMake `XLUA_LIBS`) stays absent even when asked for. The bridge keeps
  what it needs: without `LuaLibs.Debug`, `debug` has `traceback` and `getinfo`
  (the error handler calls `debug.traceback`); without `LuaLibs.Package`, scripts
  have no `package` table but `require` and the loaders keep working. Without
  `LuaLibs.String`, strings have no metatable (`("x"):upper()` fails, and so
  does Lua 5.4's string-to-number coercion in arithmetic). A removed library is
  also removed from `package.loaded`. The bits are those of LuaScript's
  `LuaLibs` ([core-luascript.md](design/core-luascript.md), section 2.14) plus
  `Bit`, `Jit` and `Ffi` for LuaJIT. See
  [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md#luaenv-luaenvluaoptions-options).
- **`setfenv` and `getfenv` on Lua 5.2 and later** (`LuaEnv`'s emulation) now
  use the `debug.getinfo`, `debug.getupvalue` and `debug.upvaluejoin` that
  exist when the environment starts, so a script that later replaces those
  fields no longer changes them; they keep working with a reduced `debug`.
- **`xlua.util`** takes the enum `|` helper from Lua 5.3's operator when
  `debug.getmetatable` is missing; with the whole `debug` library nothing
  changes.

## Native plugins

- **A pool for Lua's small blocks on Android (2026-12-25):** with Lua 5.4 and 5.5 a `LuaEnv` takes blocks of up to
  128 bytes from pages of its own in place of Android's allocator. Results and `collectgarbage("count")` stay the same;
  small game programs took 0.846 of the time on a Moto G Play, and less memory stays after a peak. The library grows by
  3 KB. Scudo, memory tagging and heap profilers no longer see these blocks one by one: `XLUA_SMALL_BLOCKS=OFF` for
  `build/make_android_*.sh` builds the library as before. `LuaEnv` with `LuaOptions`, `LuaScript`, Lua 5.3, LuaJIT and the
  other platforms are unchanged. See [build/README.md](../build/README.md#small-blocks).
- **Stripped Android libraries (2026-10-18):** `build/make_android_*.sh` copy
  `libxlua.so` into `Plugins/Android/.../libs/<abi>/` stripped with the NDK's
  `llvm-strip --strip-unneeded` (Lua 5.5.1 arm64-v8a: 384,040 bytes instead of
  2,066,128). Every export stays, and both files keep the same GNU build ID.
  The linked library with its symbols goes to `plugin_<runtime>/symbols/Android/`
  with the same layout, for `ndk-stack -sym` and the Play Console's native
  debug symbols; `native-build.yml` uploads it as the
  `xlua-lua-<version>-android-symbols` artifact and `publish.yml` as the
  release asset `android-symbols_<tag>.tgz`. Unity 2021.3 packs Android plugins
  as they are, so its APKs shrink (about 640 KB to 160 KB compressed); Unity
  6000.x stripped them already. `XLUA_ANDROID_STRIP=OFF` copies the linked
  library as before. See [build/README.md](../build/README.md#stripped-libraries-and-symbols).
- **iOS Simulator plugins from CI (2026-10-18):** `native-build.yml` and
  `publish.yml` build the arm64 simulator library of Lua 5.3, 5.4 and 5.5 next
  to the device library, as the plugin variant
  `Plugins/iOS/xlua-variants/simulator/libxlua.a`, so the release archives
  carry it. The plugin selector takes it only for a Target SDK = Simulator SDK
  build; device players are unchanged. LuaJIT has no simulator build.
- **Windows x64 LuaJIT is GC64 (2026-10-28):** `build/make_win64_luajit.bat`
  built LuaJIT without GC64 (`msvcbuild_mt.bat nogc64`, upstream xLua's
  Windows x64 mode) and now builds it in GC64 mode, like every other 64-bit
  LuaJIT plugin; `make_win64_luajit_gc64.bat`, which did that already, is
  gone. A 64-bit LuaJIT without GC64 is no longer supported: `xlua.c` stops
  with an `#error` when compiled with `LUAJIT_DISABLE_GC64`, and CMake's
  configure refuses a `lua51.lib` or `libluajit.a` built without GC64. Since
  the LuaJIT upgrade such a library had failed the first `LuaEnv`
  (`NullReferenceException` in `ImportType`), because `xlua_gl` read
  `lua_State` in the other layout. **Recompile LuaJIT bytecode** made for the
  old Windows x64 plugin: a GC64 runtime rejects non-GC64 bytecode (the
  `BCDUMP_F_FR2` flag, `lj_bcread.c:403`), so `require` or `DoString` of such
  a chunk fails. Use a GC64 `luajit -b`, or `luajit -b -X` from any LuaJIT.
  The Lua heap on Windows x64 is no longer limited to the low 2 GB. 32-bit
  LuaJIT (x86, armv7) has only the non-GC64 mode and is unchanged. `xlua_gl`
  returns LuaJIT's `global_State` pointer again, as upstream did; on `main`
  between the Windows host change and this one (both 2026-10-28) it returned
  the registry's address, which cost about 1.5 ns per C# call from Lua. See [build/README.md](../build/README.md#luajit-gc64) and
  [windows-host.md](research/windows-host.md#luajit-without-gc64).
- **Parts of `os`, `package` and the base library as options:** the CMake
  options `XLUA_OS_FULL`, `XLUA_LOADLIB` and `XLUA_DOFILE` (on by default, off
  in the minimal preset, also read from the environment) build `os` with only
  `time`, `clock`, `date` and `difftime`; no `package.loadlib`, C searchers or
  `dlopen`; and no `dofile` or `loadfile`. The default library is unchanged.
  On PUC Lua the vendored `loslib.c`, `loadlib.c` and `lbaselib.c` leave the
  code out (guards recorded in [build/LUA_PATCHES.md](../build/LUA_PATCHES.md));
  on LuaJIT the fields are removed when the libraries are opened and the code
  stays. See [build/README.md](../build/README.md#parts-of-os-package-and-the-base-library).
- **Native bridge version 108:** the plugin adds `xlua_tryget_cachedud_checked`
  and `xlua_check_struct_accessors` for the bridge checks
  (`XLUA_BRIDGE_CHECKS`). The C# side checks the version, so rebuild the
  plugins together with the C# update. A release player without the checks
  does not call them.
- **Native bridge version 109:** the plugin adds `xlua_pnext`, `xlua_plen`
  and `xlua_running` for the crash fixes of 2026-10-19 (see the table above).
  The C# side no longer imports `xlua_objlen`. Rebuild the plugins with the
  C# update.
- **Native bridge version 111:** the plugin adds `xlua_tostructbuffer`, which
  C# and source-generated code call for a struct argument instead of
  `xlua_gettypeid` and `lua_touserdata` (the struct bounds row of the table
  above). Rebuild the plugins with the C# update and build again, so that the
  source generator's code calls it.
- **Native bridge version 112 (2026-10-28):** the plugin adds
  `xlua_pushcsobj_checked`, `xlua_pushstruct_checked`,
  `xlua_pushcstable_checked`, `lua_pushint64_checked`,
  `lua_pushuint64_checked` and `xlua_check_registry_refs` for the registry
  checks of debug builds (owner decision Q37; "Changes in every build").
  Rebuild the plugins with the C# update; a release player without the bridge
  checks does not call them.
- **Native bridge version 113 (2026-10-31):** the plugin adds
  `xlua_getref_getvalue` and `xlua_getref_getfieldvalue`, which read a
  `LuaTable` value as a number or a boolean and pop it in the same call
  (`LuaTable.Get` of `int`, `long`, `uint`, `ulong`, `double`, `float` and
  `bool`), and counts the `xlua_getref_get`,
  `_getfield`, `_set` and `_setfield` of 2026-10-30, which came without a new
  version. Values, exceptions and the stack are as before. Rebuild the
  plugins with the C# update: an older plugin now fails the version check
  when the first `LuaEnv` starts, instead of failing at the first
  `LuaTable` access.
- **Native bridge version 115 (2026-12-24):** the plugin adds `xlua_toself`,
  `xlua_to_values`, `xlua_method_prepare`, `xlua_pcall_value` and
  `xlua_call_values`, which do several steps of a call between C# and Lua in
  one native call
  ([research/2026-12-24-call-cost.md](research/2026-12-24-call-cost.md)).
  Version 114 was in no release: its `xlua_to_values` had other parameters.
  Values, exceptions and the stack are as before. Rebuild the plugins with the
  C# update, and build again, so that the source generator's code uses them.
- **Native bridge version 116 (2026-12-24):** the plugin adds
  `xlua_struct_probe` and `xlua_struct_fields`. With them the number and `bool`
  fields of a `[GCOptimize]` struct with source-generated code, such as `v.x`
  of a `Vector3`, are read and written in Lua's copy without a call into C#.
  Values, conversions and errors are as before: a value that needs a conversion
  still goes through C#. A script that reads the getter tables of a type with the
  `debug` library finds a userdata there in place of a function. Rebuild the
  plugins with the C# update.
- **Native bridge version 119 (2026-12-25):** `xlua_ref_getfield` and
  `xlua_ref_setfield` of version 118 also take a number in place of the text. A plugin
  of version 118 would crash there, so rebuild the plugins with the C# update.
- **Native bridge version 118 (2026-12-24):** the plugin adds `xlua_ref_getfield` and
  `xlua_ref_setfield`. `LuaTable.Get`, `Set`, `ContainsKey`, `GetInPath` and
  `SetInPath` with a text key, since version 119 `Get` and `Set` with an `int` key, and the properties of
  `[CSharpCallLua]` interfaces,
  read and write the table itself when no Lua function has to run, in half the time or
  less ([research/2026-12-24-table-reads.md](research/2026-12-24-table-reads.md)).
  Values, errors, `__index` and `__newindex` are as before. A `debug.sethook` hook with
  "c" no longer sees the helper of a protected call where an `__index` table gives the
  value. Rebuild the plugins with the C# update.
- **Native bridge version 117 (2026-12-24):** the plugin adds
  `xlua_struct_maths`. With source-generated code, the operators of
  `UnityEngine.Vector2`, `Vector3`, `Vector4` and `Quaternion`, their
  constructors with all numbers, `Dot`, `Cross`, `Distance`, `magnitude` and
  `sqrMagnitude` are calculated in the plugin instead of in C#
  ([research/2026-12-24-frame-calls.md](research/2026-12-24-frame-calls.md)).
  What a script can notice:
  - Results are the same to the last bit, also with infinities, and a result that
    is NaN in C# is NaN here. At the first use of each operation in a `LuaEnv`, C#
    calculates a few samples as well; if one differs, the operation stays in C#.
  - An operand of another type (a table, a number, another vector, `nil`) goes to
    C#, with the conversions and errors as before.
  - Only Unity's own four types are meant. A struct of the game with operators of
    its own always runs them.
  - A project that injects hotfix code into Unity's own assembly: a patch of, say,
    `op_Subtraction` is not called for a plain `a - b` in Lua once `xlua.c` has
    taken the operation over. xLua's injector does not touch that assembly.

  If you build `xlua.c` with a build system of your own, pass `-ffp-contract=off`
  for it. Rebuild the plugins with the C# update.
- **Windows ARM64:** `build/make_win_arm64_*.bat` build `Plugins/arm64/xlua.dll`
  for Unity 2023.1+ Windows ARM64 players; upstream has no Windows ARM64
  plugin. See [build/README.md](../build/README.md#windows-libraries).
- **`Plugins/x86_64/xlua.dll` import settings:** Standalone Win64 now has CPU
  `x86_64` instead of `AnyCPU`, so a Windows ARM64 player takes only
  `arm64/xlua.dll`. A project that keeps upstream's `.meta` and adds the ARM64
  DLL gets both in an ARM64 player.
- **`Plugins/arm64/libxlua.dylib` import settings (macOS):** the macOS
  standalone CPU is now `AnyCPU` instead of `ARM64`. With `ARM64`, Unity
  2021.3 copies the plugin to `Contents/PlugIns/ARM64` of the player, where
  its Mono player does not look: an ARM64 player with only this plugin failed
  with `DllNotFoundException` (Unity 6000.3 loads it from there). The dylib
  is arm64 only (`make_osx_silicon_*.sh`); the universal `Plugins/xlua.bundle`
  (`make_osx_*.sh`, x86_64 and arm64) is unchanged and still serves Intel and
  universal players. Take the new `.meta` together with the plugin.
- **Compiler warnings and new CMake options:** xLua's own C files compile
  with a warning set (`-Wall -Wextra -Wpedantic` and more; `/W4` on MSVC),
  and the vendored Lua and LuaJIT include directories are `SYSTEM`
  directories. A missing return value, an implicit function declaration and
  integer/pointer mismatches are always errors. New options, all off by
  default: `XLUA_WERROR` (warnings become errors; CI uses it), `XLUA_HARDEN`
  (stack protector, PAC/BTI on arm64, zeroed locals,
  `-fno-delete-null-pointer-checks`, `_FORTIFY_SOURCE=2`, `/guard:cf`) and
  `XLUA_APICHECK` (Lua's C API checks, for test builds). `XLUA_WERROR` and
  `XLUA_HARDEN` also read an environment variable of the same name. See
  [build/README.md](../build/README.md#warnings-hardening-and-test-options).
- **The cheap hardening set is on by default** (2026-10-18, every preset):
  CMake `XLUA_CHEAP_HARDEN` compiles every C file of the library with
  `-fno-delete-null-pointer-checks` and xLua's own files with
  `-ftrivial-auto-var-init=zero` (GCC and Clang; MSVC gets nothing). A null
  check after a dereference is no longer optimised away, and uninitialised
  locals in xLua's files read as zero. Lua's behaviour does not change; the
  Android libraries grow by 0.3 to 0.5 KB stripped (0.1 to 0.5 KB of APK) at
  no measured speed cost ([SIZE.md](../build/SIZE.md#cheap-hardening)).
  `-DXLUA_CHEAP_HARDEN=OFF` or `XLUA_CHEAP_HARDEN=OFF` in the environment
  builds the library of before. LuaJIT's `libluajit.a` and the WebGL and
  Android source plugins are not affected.
- **macOS 12.0 and iOS 15.0 minimum.** The macOS plugins (the universal
  `xlua.bundle` and `Plugins/arm64/libxlua.dylib`, Lua 5.x and LuaJIT) are
  built for macOS 12.0 (Monterey) and later; before 2026-10-18 the Lua 5.x
  ones needed the macOS of the machine that built them (macOS 27 for a build
  on macOS 27). The iOS libraries
  were already built for iOS 15.0. These are the lowest targets Xcode 27
  builds. Unity 2021.3 to 6000.2 players also run on older systems (macOS
  10.13 to 11, iOS 12 or 13); for those, build the plugin with an older
  Xcode and `MACOSX_DEPLOYMENT_TARGET` or `IOS_DEPLOYMENT_TARGET`. See
  [build/README.md](../build/README.md#macos-and-ios-deployment-targets).
- **Android: minimum API 23 and size flags.** The Android scripts and CI now
  build for API 23 instead of 21 (`ANDROID_API_LEVEL` still overrides it;
  CMake warns below 23). The libraries do not load on Android 5.x (API 21
  and 22): they have only a GNU hash table and packed relocations. A Unity 2021.3 or 2022.3 project whose
  minimum API level is 22 must raise it to 23 (Unity 6 already requires 23
  or more). Android and OpenHarmony builds also turn on `XLUA_SIZE_FLAGS`:
  `-O3` for the interpreter's hot files and `xlua.c`, `-Oz` for the rest,
  identical code folding and packed relocations. The Lua 5.5.1 library is
  48 KB (arm64-v8a) and 25 KB (armeabi-v7a) smaller stripped and 11 KB and
  10 KB smaller in the APK, at the same speed. Two trivial C functions that
  Lua can see, `xlua.genaccessor`'s third result and LuaSocket's internal
  `do_nothing`, now share an address and compare equal; `-DXLUA_ICF=OFF`
  keeps them apart. `-DXLUA_SIZE_FLAGS=OFF` restores the previous `-O3`
  build. Exports are unchanged: `-DXLUA_EXPORTS=managed` (off by default)
  exports only the functions the C# imports, which saves another 6 to 7 KB
  of APK but breaks native plugins that call other Lua or xLua functions.
  See [build/README.md](../build/README.md#android-size-flags).
- **LuaSocket and mime options:** `-DXLUA_LUASOCKET=OFF` builds the library
  without LuaSocket and `mime.c`, `-DXLUA_MIME=OFF` without `mime.c` only;
  both default to on, and both also read an environment variable of the same
  name (`XLUA_LUASOCKET=OFF build/make_android_lua55.sh`). Without LuaSocket,
  `require "socket"` fails with "module 'socket' not found", and the Lua 5.5.1
  library is 44 KB (arm64-v8a) and 30 KB (armeabi-v7a) smaller stripped, 18 KB
  and 15 KB in the APK, and 28 KB of code on iOS. Registering `mime` adds the
  6 KB of `mime.c` back where the linker used to drop it: on iOS and with
  `-DXLUA_EXPORTS=managed`; `-DXLUA_MIME=OFF` gives the previous size there.
  See [build/README.md](../build/README.md#luasocket-and-mime) and
  [build/SIZE.md](../build/SIZE.md#without-luasocket-or-mime).
- **Leak checker, uint64 table and standard library options:** three new
  CMake options, each also read from an environment variable of the same
  name and each defaulting to today's library. `-DXLUA_LEAK_CHECKER=OFF`
  leaves out `xlua_report_table_size`, `xlua_report_object_relationship`,
  `xlua_registry_pointer` and `xlua_global_pointer`, which only
  `General/LuaMemoryLeakChecker` imports (Lua 5.3 to 5.5). `-DXLUA_UINT64=OFF`
  (Lua 5.3 to 5.5; refused for LuaJIT) leaves the global `uint64` table and the
  export `uint64_parse` out; C# `long` and `ulong` values still keep all 64
  bits, but a `ulong` of 2^63 or more reads as a negative integer in Lua, as it
  already did with the table. `-DXLUA_LIBS=<list>` builds and opens only the
  listed standard libraries (`package` and `debug` are required by `LuaEnv`);
  the others are `nil` globals and their `luaopen_*` exports are gone, and
  `build/xlua_libs.c` replaces Lua's `linit.c` in such a build. A build that
  compiles the sources without CMake is unchanged; it can define
  `XLUA_NO_LEAK_CHECKER` and `XLUA_NO_UINT64`. On Android arm64-v8a the first
  two save 1.4 KB stripped each, a library without `io`, `os` and `utf8` 17.6 KB.
  See [build/README.md](../build/README.md#leak-checker-uint64-table-and-standard-libraries).
- **The `XLUA_EXPORTS=managed` list follows the options:** `build/xlua_exports.txt`
  has a second column naming the CMake option a function needs, and CMake
  leaves those functions out when the option is off (it did so for the memory
  snapshot by a fixed rule before). A tool that reads the file must take the
  first word of each line. `check_exports.py` and `check_android_elf.py`
  accept a library without an optional part and check what the
  `XLUA_EXPECT_*` variables say.
- **Plugin variants:** `Assets/XLua/Core/Editor/PluginVariants.cs` (in
  `Assets/XLua/Src/Editor` before 2026-10-18) registers a
  `PluginImporter.SetIncludeInBuildDelegate` on xlua native plugins that have
  variants (the default plugin's path with `xlua-variants/<name>/` inserted)
  and picks one per platform and CPU: the variant a scripting define
  `XLUA_PLUGIN_<NAME>` names, `core` with `XLUA_CORE_ONLY`, `development` in a
  Development Build, else the default plugin. A project without
  `xlua-variants` folders is not affected; a project with two `XLUA_PLUGIN_`
  defines fails to build. `XLUA_VARIANT=<name>` makes the Android scripts and
  the Lua 5.x iOS scripts (`make_ios_lua5*.sh`) build into that layout. See
  [build/README.md](../build/README.md#plugin-variants).
- **`XLUA_HARDEN` reaches LuaJIT:** with `XLUA_HARDEN=ON` in the
  environment, the LuaJIT build scripts pass the hardening flags to
  LuaJIT's own Makefile, which turns off the stack protector and
  `_FORTIFY_SOURCE` by itself. An arm64 LuaJIT library is then marked for
  BTI. Before, `libluajit.a` stayed unhardened.
- **Instruction and time limits (`LuaOptions.InstructionLimit`, `TimeLimit`):**
  new in `LuaEnv(LuaOptions)` on Lua 5.4 and 5.5, with
  `LuaEnv.InstructionLimit`, `TimeLimit`, `LastInstructionCount`,
  `Interrupt()` and the exceptions `LuaLimitException`,
  `LuaInstructionLimitException`, `LuaTimeLimitException` and
  `LuaInterruptedException` (all `LuaException`s). New exports:
  `xlua_core_set_limits`, `xlua_core_interrupt`, `xlua_core_watch`; the core
  ABI version is 2 (`xlua_core_stats` has three more fields). Visible
  changes for such environments, also without a limit set:
  `coroutine.resume`, `coroutine.wrap` and `coroutine.close` are xlua-ng's
  versions (the same behaviour, plus the budget moving between threads),
  and `xlua.sethook` (the profiler) shares the hook with the limits; while a
  limited call runs, it also sees the coroutines the call resumes.
  `Interrupt()` stops only a call with a limit, unless the environment was
  created with `LuaOptions.AllowInterrupt = true` (2026-10-18), which costs
  about 6 ns per call from C#.
  `new LuaEnv()` is unchanged. A source plugin or
  other build that compiles the C sources itself must add
  `build/xlua_core_limits.c`. See
  [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md#luaenv-luaenvluaoptions-options).
- **C budget patch in the vendored Lua 5.4.9 and 5.5.1:** `lstrlib.c` and
  `ltablib.c` charge long pattern matches, plain finds, `table.move` and
  (since a second pass on 2026-10-18) `table.insert`, `table.remove`,
  `table.concat` and `table.sort` to the instruction and time limits through
  `luai_budget`, which does nothing outside libxlua; Lua 5.5's `luaconf.h`
  gets the same hook include as 5.4's `luaconf.h.in`. Results are unchanged
  (Lua's own test suites pass). On Lua 5.4.9, `string.rep` of an empty
  string with an empty separator returns `""` at once, as on Lua 5.5, in
  every build; it used to make n - 1 empty copies in C. See
  [build/LUA_PATCHES.md](../build/LUA_PATCHES.md).
- **Memory snapshot export:** the plugin exports `xlua_memory_snapshot` and
  `xlua_memory_snapshot_free` (`build/memory_leak_checker.c`), the native
  walk behind `LuaEnv.TakeMemorySnapshot()`. CMake now compiles
  `memory_leak_checker.c` for LuaJIT too; the internal-header leak checker
  in it (`xlua_report_table_size`, `xlua_report_object_relationship`) is
  still Lua 5.3 to 5.5 only. The new CMake option `XLUA_MEMORY_SNAPSHOT`
  (also read from the environment) builds the walk: on by default for
  macOS, Windows, Linux and iOS, off for Android, OpenHarmony, UWP and
  Switch, where it would add about 7.5 KB to every release library. The
  default Android library is the same size as before. For snapshots in a
  development Android build use `XLUA_MEMORY_SNAPSHOT=ON
  build/make_android_lua55.sh`; with a library built without it,
  `TakeMemorySnapshot` throws `NotSupportedException`. See
  [build/README.md](../build/README.md#memory-snapshot).
- **The core preset's native library (`XLUA_PRESET=core`):** it now
  configures instead of stopping with "not implemented yet", and builds
  LuaScript's native sandbox without the C# bridge (Lua 5.4 and 5.5; see
  [build/README.md](../build/README.md#presets)). The C# `LuaScript` that uses
  it came with milestone 6 ([XLua.Core and LuaScript](#xluacore-and-luascript));
  nothing changes for `LuaEnv`. The sandbox's exports
  (`xlua_core_open`, `xlua_core_newenv`, `xlua_core_unref`, `xlua_core_call`
  (`xlua_core_run` before milestone 6), `xlua_core_set_resolver`,
  `xlua_core_set_require`) are in a bridge library
  only with the new CMake option `XLUA_LUASCRIPT=ON` (off by default, so the
  legacy and minimal libraries are unchanged). A source plugin or other build
  that wants them compiles `build/xlua_core_sandbox.c` with `XLUA_SANDBOX` and
  `XLUA_LIB_<NAME>` for each library, and `xlua_core.c` and (since 2026-10-28)
  `xlua_core_limits.c` with `XLUA_SANDBOX`.
- **Bytecode options (opt-in):** two new CMake options, off by default and
  also read from the environment, so the default libraries are unchanged.
  `-DXLUA_BYTECODE_ONLY=ON` (Lua 5.3 to 5.5 with the bridge; refused on LuaJIT)
  leaves Lua's compiler out: every text chunk then fails with "text chunks are
  not supported in this build (bytecode only)". `LuaEnv` runs on such a
  library: its own Lua source (`init_xlua`, the library removal, the `pairs`
  helper, `xlua.util`, `perf.profiler`, `xlua.memory`) is compiled at build time
  from the C# strings between `<xlua-chunk>` markers and carried by the library
  (new options `XLUA_BYTECODE_UTIL`, `XLUA_BYTECODE_PROFILER`,
  `XLUA_BYTECODE_MEMORY` for the modules); C# loads that copy instead of the
  text. Lua 5.3 for a 32-bit target built on a 64-bit host needs
  `LUAC_COMPATIBLE_FORMAT=ON` with it. `template.compile` and
  `LuaTemplate.Compile` make Lua text at run time and fail there. A build
  without CMake compiles `build/xlua_noparser.c` instead of `lparser.c`,
  `lcode.c` and `llex.c`, and `xlua.c` with `XLUA_BYTECODE_ONLY` and the
  `xlua_builtin_chunks.h` that `build/xlua_chunkc.c` writes
  (`xlua_chunkc -D XLUA_BYTECODE_UTIL ... -o xlua_builtin_chunks.h Assets/XLua/Src/*.cs`).
  A change to one of those C# strings needs a new bytecode-only library; an old
  one reports that it was built from other C# sources.
  `-DXLUA_TRUSTED_BYTECODE=ON` (with LuaScript's sandbox) lets the new export
  `xlua_core_run_mode` load the host's precompiled chunks; the core library then
  contains Lua's bytecode loader. Since milestone 6 the load mode is the `mode`
  field of `xlua_core_call`, which replaced `xlua_core_run` and
  `xlua_core_run_mode` ([XLua.Core and LuaScript](#xluacore-and-luascript)). See [build/README.md](../build/README.md#bytecode-options).
- **`LUA_COMPAT_APIINTCASTS` no longer defined for LuaSocket:** nothing used
  its macros (`lua_pushunsigned`, `luaL_checkint` ...), and the libraries are
  byte for byte the same. A build that compiles LuaSocket itself can drop the
  definition too.
- **`LuaEnv(LuaOptions)` and new core exports:** `new LuaEnv(new LuaOptions
  { MemoryLimit = ..., HashSeed = ... })` creates the state with
  `xlua_core_newstate` (a counting allocator) instead of `luaL_newstate`; it
  is closed with `xlua_core_close`. New exports: `xlua_core_version`,
  `xlua_core_newstate`, `xlua_core_close`, `xlua_core_set_memory_limit` and
  `xlua_core_get_stats` (`build/xlua_exports.txt`). `new LuaEnv()` is
  unchanged. The exported `lua_pcall` (Lua 5.3 and later) and
  `xluaL_loadbuffer` now also mark a protected entry for such states; for a
  `new LuaEnv()` state they only add a check of the allocator. See
  [XLua_API_EN.md](../Assets/XLua/Doc/XLua_API_EN.md#luaenv-luaenvluaoptions-options).
- **Lua 5.4 `luaconf.h.in`:** three lines include `build/xlua_luahooks.h`
  when `XLUA_LUA_HOOKS` is defined (CMake does for libxlua), which routes
  Lua 5.4's seed through `xlua_core.c`. A 5.4 build without that define keeps
  upstream's seed and rejects `HashSeed`. See
  [build/LUA_PATCHES.md](../build/LUA_PATCHES.md).
- **New source file `build/xlua_core.c`:** the GC option wrapper
  (`xlua_gc`), the C# function trampolines (`xlua_push_csharp_function`,
  `xlua_push_csharp_wrapper` and their error helpers) and the error handler
  (`errorfunc`, `get_error_func_ref`) moved from `xlua.c` into it, with the
  internal header `xlua_core.h`. The exports and their behaviour are
  unchanged. A build that compiles the C sources without
  `build/CMakeLists.txt`, such as a source plugin or another build system,
  must add `xlua_core.c`; `Assets/Plugins/WebGL/xlua_webgl.cpp` already
  includes it. In CMake, the list `XLUA_CORE` (the bridge files) is now
  `XLUA_BRIDGE_SOURCES`, the new `XLUA_SOURCES` holds every xLua file of the
  build, and the new cache option `XLUA_PRESET` accepts only `legacy` (the
  default) so far. See
  [build/README.md](../build/README.md#native-layers-and-presets).
- **CMake `GC64` option removed:** it defined `LUAJIT_ENABLE_GC64`, which
  LuaJIT 2.1 ignores, so it never changed a build. The LuaJIT GC mode comes
  from how LuaJIT itself is built, and every 64-bit build must be GC64 (the
  Windows x64 entry above); passing `-DGC64=ON` now only gives CMake's
  unused-variable warning.
- **Desktop plugin import settings (2026-10-28):** upstream's `.meta` files
  enabled `Plugins/x86_64/libxlua.so` for Windows x64 players,
  `Plugins/x86/libxlua.so` for Windows x86 players, `Plugins/x86_64/xlua.dll`
  for Linux x64 (and 64-bit Intel macOS) players and `Plugins/x86/xlua.dll`
  for 32-bit Linux and macOS players, so those players carried a second
  library they cannot load. Each plugin is now enabled only for its own OS;
  the Editor loads `libxlua.so` on Linux only (was any OS) and
  `arm64/libxlua.dylib` on macOS only (was any OS). Players and editors on
  the plugin's own OS are unchanged. `Assets/Plugins/arm64.meta` is new.
  `Tools/check_meta.py` checks these settings (Test/README.md, "Unity .meta
  files"). Not checked in a Unity editor or player yet.
- **32-bit desktop plugins no longer load in the Editor (2026-10-28, owner
  decision Q40):** `Plugins/x86/xlua.dll` and `Plugins/x86/libxlua.so` were
  enabled for the Editor with CPU `x86`, which Unity's Editor CPU enum does
  not have: the Unity Editor is 64-bit only, so the setting could never
  apply. Their `.meta` files now have the Editor off; they stay enabled for
  32-bit Windows and Linux players. The Editor keeps loading the `x86_64`
  and `arm64` plugins, so nothing changes in a 64-bit Editor; a project that
  copied these `.meta` files into a fork for a 32-bit editor build has no
  such editor to run them in. `Tools/check_meta.py` fails for an enabled
  Editor with a CPU outside its enum. Not checked in a Unity editor.
- **Plugin `.meta` files on PluginImporter version 2 (2026-10-29):** 13 of
  the 18 plugin `.meta` files under `Assets/Plugins` (and in the UPM
  package) were on `serializedVersion: 1`. Unity 6000.6 warned at import
  that this is "below the supported minimum (2)". They are now on version 2,
  as Unity 2021.3 writes it, with the same GUIDs and the same import
  settings. Unity 2021.3.45f2 and 6000.6.4f1 read the same settings from both
  versions, and neither warns about version 2. A project that edited these
  `.meta` files keeps its settings when it takes the new ones only if it
  makes the same edits again. Do not commit the version 3 that Unity 6000.6
  writes when it re-saves a plugin `.meta`: Unity 2021.3 reads it without a
  warning but with the wrong settings (the Editor off for the macOS
  library). `Tools/check_meta.py` requires version 2 (Test/README.md, "Unity
  .meta files").
- **Calls inside `libxlua.so` bound at link time (2026-10-31):** the
  Android and Linux libraries link with `-Wl,-Bsymbolic-functions`, so the
  library's calls to its own exported functions (`xlua.c` to `lua_*`, the
  auxiliary library to the core API) go straight to its own code instead of
  through the PLT. The exported functions, their names and versions are
  unchanged, and native plugins and C modules that call them link as before.
  What changes is interposition: a library loaded before `libxlua.so` (a
  preloaded library, or one loaded with `RTLD_GLOBAL`) that defines functions
  of the same names, such as another Lua runtime in the same process, no
  longer replaces them for the calls `libxlua.so` makes; before, those calls
  went to the other library's functions with `libxlua.so`'s `lua_State`. A
  tool that hooks `lua_*` functions by interposition sees only the calls from
  outside the library (C#'s P/Invokes are resolved inside the library and were
  never interposed). Faster `LuaTable` reads and calls into Lua, and a smaller
  library (Lua 5.5.1 arm64-v8a: 7,504 bytes stripped). macOS, Windows, iOS
  and WebGL are unchanged; OpenHarmony was not tested and keeps the PLT. See
  [build/README.md](../build/README.md#calls-to-the-librarys-own-exports).
- **Reproducible native builds (2026-10-28):** `build/CMakeLists.txt` maps
  the checkout's `build/` folder to `build` and the build directory to `.`
  in debug information and `__FILE__` (`-ffile-prefix-map`; MSVC `/pathmap`
  and `/Brepro`), so two checkouts give the same bytes. The Android
  libraries and their `symbols/` files change once: the DWARF names
  `build/lua-5.5.1/src/lvm.c` instead of the absolute path of the machine
  that built it, so a debugger that shows source lines needs a source map to
  the checkout (LLDB: `settings set target.source-map build
  /path/to/xlua-ng/build`). Symbol names and line numbers are unchanged, and
  the Linux and Apple release libraries keep their bytes. `__DATE__`,
  `__TIME__` and `__TIMESTAMP__` are now errors in every C file of the
  library. See [build/README.md](../build/README.md#reproducible-builds).

## Tooling

- **Hotfix:**
  - The injector checks its tool DLLs against a manifest written by
    `Tools/build_tools.py`.
  - `Mono.Cecil.Rocks.dll` is required.
  - The Unity 6.3 build step compiles again.
  - `Tools/build_tools.py --cecil-dir` can take Mono.Cecil from Unity's
    `com.unity.nuget.mono-cecil` 1.11.5/1.11.6 package instead of nuget.org.
    The default is unchanged. The manifest now also records which Cecil the
    tools were built with (`cecil=`).
  - **Several hotfix assemblies:** the Editor still writes
    `hotfix_id_map_<assembly>.lua.txt` for each one, and now also
    `hotfix_id_map.lua.txt`, the union of those maps. Upstream wrote no
    `hotfix_id_map` then, so `xlua.util.auto_id_map()` failed with "module
    'hotfix_id_map' not found", or used a stale map from an earlier
    single-assembly build, which gave wrong ids. A project that ships the
    per-assembly maps under their own names keeps working; it can ship
    `hotfix_id_map.lua.txt` alone instead. `XLuaHotfixInject --merge-id-maps`
    does the same merge outside Unity.
  - **IntKey outside the xLua assembly:** such types silently got field mode
    (a static field per method, no ids). The injector now logs a warning
    that names them, and the Editor shows it as a warning. With the source
    generator's hotfix bridges in the assembly (source generator below) IntKey
    works there, with ids of its own, and there is no warning. From
    2026-10-18 until Generate Code was removed (M11), the assembly that held
    its bridges (Assembly-CSharp when xLua is in its own assemblies) also kept
    IntKey, with the process-wide ids that only xLua's assembly had.
  - **Outside the xLua assembly, the injector now also** injects `Inline` types
    and generic methods (it skipped them without a word), honours `[Hotfix]`
    on the types of that assembly (it compared the attribute with xLua's own
    attribute type by reference, so such types were not injected unless a
    configuration list named them), reads
    `[assembly: Hotfix(typeof(T), flags)]`, and calls bridges that are in the
    injected assembly directly instead of through a delegate type it creates.
  - **`XLuaHotfixInject` outside Unity** also resolves references to `.exe`
    assemblies in its search paths, so an assembly that references the
    program holding xLua can be injected. An id map path without a
    directory part (`hotfix_id_map.lua`) is written to the working
    directory; upstream threw `ArgumentException` and injected nothing.
  - **Virtual methods with `in` or `ref readonly` parameters** (Roslyn marks
    such a parameter of a virtual or override method with
    `modreq(InAttribute)`): injection stopped with "can not find delegate"
    for them, because the injector did not see the parameter as by
    reference. They are now injected like other `in` parameters, in every
    hotfix mode: a patch's extra Lua results are never written back into
    them. Since 2026-10-19 (`fix(hotfix): inject methods whose in parameters
    carry modreq`).

  See [Hotfix_EN.md](../Assets/XLua/Doc/Hotfix_EN.md).
- **XLua/Validate Setup** checks the installation. Since 2026-10-18 it also
  lists asmdefs under `Assets` whose scripts use xLua without referencing
  `XLua` (and, with the source generator, `XLua.Core`), with the fix. It also lists the Lua
  files that earlier versions shipped in `Assets/XLua/Resources`
  (`xlua/util`, `perf/profiler`, `perf/memory`, `tdr/tdr`) when an in-place
  upgrade left them in any `Resources` folder, and says whether each one is
  unchanged from a shipped version; see
  [Configure_EN.md](../Assets/XLua/Doc/Configure_EN.md#validate-setup).
  Since 2026-12-24 it leaves a list alone whose types all have the attribute
  too, names `.lua` files in Resources folders (Unity loads only `.lua.txt`
  or `.lua.bytes` from there), says what is wrong with a missing or wrong
  native library in the words of `new LuaEnv()`, and reports a list whose code
  throws where it used to stop with that exception.
  It also warns when the active build target has no xlua library, and on
  Android when one lacks a CPU of the player or the 16 KB alignment.
- **LuaCATS** definitions are generated for LuaLS; see
  [LuaCATS.md](../Assets/XLua/Doc/LuaCATS.md).
- **XLua/Project Layout** is new: Use Assembly-CSharp (no asmdefs) and Use
  asmdefs move xLua's four asmdefs out of the way and back; see
  [the way back](#the-way-back-everything-in-assembly-csharp).
- **XLua/Lua Memory** is a new Editor window: it takes memory snapshots of
  the running LuaEnv in Play Mode and shows one snapshot or the difference
  between two, with the Lua paths that hold tables and C# objects. Upstream
  had only `General/LuaMemoryLeakChecker` outside Unity and the
  `perf.memory` stub; see
  [Performance_Analysis.md](../Assets/XLua/Doc/Performance_Analysis.md#the-lua-memory-window).

## Generate Code removed

Since 2026-10-18 (source generator milestone M11) xLua has one code generator,
the source generator, which runs while Unity compiles the scripts. The legacy
one is gone: the **XLua > Generate Code** and **XLua > Clear Generated Code**
menus, the Lua templates (`Assets/XLua/Src/Editor/Template`, also the
`GEN_CODE_MINIMIZE` ones), custom generators (`Generator.CustomGen`,
`[GenCodeMenu]`, [Custom_Generate_EN.md](../Assets/XLua/Doc/Custom_Generate_EN.md)),
`LinkXmlGen`, the `Gen/` output, and `XLuaGenerate`'s wrapper mode. This was
decided on 2026-10-17 for the first public release
([presets.md](design/presets.md#legacy-code-generation-goes-before-the-first-public-release)).
Entries elsewhere on this page that mention Generate Code describe the changes
as they were made.

What to do once, in a project that used Generate Code:

1. **Install the source generator** next to the XLua asmdef:
   `python3 Tools/build_source_generator.py --output <build folder> --install Assets/XLua/Src/Analyzers`
   (the UPM package brings it in `Runtime/Analyzers` when it is built with
   `make_upm_package.py --source-gen`). Asmdefs of yours that use xLua need
   `"XLua"` and `"XLua.Core"` in their references (`XLSG012` otherwise). On
   Windows and Linux it needs Unity 2022.3 or later
   ([README](../README.md#install-the-source-generator)). Without
   the generator every type is bound through reflection, and in IL2CPP players
   Lua functions cannot become `[CSharpCallLua]` delegates.
2. **Convert the configuration lists** (`[LuaCallCSharp] static List<Type>
   ...` and the other list forms): **XLua > Migrate Configuration to
   Attributes** (or **(Grouped)**, or `XLuaGenerate --migrate [--group]`
   outside Unity) writes them as `[assembly: ...]` attributes into one
   `XLuaConfig.cs` per assembly; see [Converting configuration
   lists](#converting-configuration-lists). The source generator reads only the
   attribute forms. The Editor still reads `[CSharpCallLua]` lists, lists of
   extension classes, and `[BlackList]` lists and filters for types without
   generated bindings, so a list that you forgot works in the Editor and fails
   in a player. Then **delete the lists**; the menu no
   longer rewrites a converted file whose lists are gone or that names no list.
   Until then the Editor warns after each domain reload and names the lists, and an
   IL2CPP build fails if a `[CSharpCallLua]` list has a type without an attribute.
   A list whose types all have the attribute as well, for a package that also
   supports Tencent's xLua, is left alone.
3. **Delete Generate Code's output:** the C# files in `Assets/XLua/Gen`
   (`XLuaGenAutoRegister.cs`, `DelegatesGensBridge.cs`, `WrapPusher.cs`,
   `PackUnpack.cs`, `EnumWrap.cs`, the `*Wrap.cs` and `*Bridge.cs` files) and
   its `link.xml`. Left there, it does not compile:
   `AssemblyBindings.DelegateBridges`, which it calls, is an error-level
   `[Obsolete]` member that says so. Keep `Assets/XLua/Gen/Resources` if it
   holds hotfix id maps. **XLua > Validate Setup** reports leftover output.
4. **`GEN_CODE_MINIMIZE`** keeps working: with the define in the Player
   Settings the source generator writes its minimized wrappers (every wrapped
   member an `ObjectTranslator` method called through one native trampoline),
   225 to 248 KB smaller than legacy GCM's on Android with 264 wrapped types
   ([source-generator.md](design/source-generator.md#gcm-mode-as-implemented-2026-10-18)).
5. **Hotfix:** see the hotfix item below.
6. **Custom templates** have no replacement (owner decision); code that called
   `Generator.CustomGen` or used `[GenCodeMenu]` no longer compiles. The
   generator's manifest (`XLua.Manifest.g.cs`, Editor builds) lists what it
   binds, for tools that need it.

Behaviour that changes with it:

- **Binding differences between the two generators** that projects can notice,
  all documented when they were found: the order of overloads of equal cost of
  .NET types in Unity and of a method with an `[Out]` parameter that is not
  `out` ([Converting configuration lists](#converting-configuration-lists)),
  members the compiler cannot call that now fall back to reflection instead of
  being dropped, and the other items under [Source generator](#source-generator-preview).
  The overload-order differences are accepted (owner answer, 2026-10-18);
  since the best match wins (overload selection, under
  [Changes in every build](#changes-in-every-build)) they decide only
  between overloads of equal cost.
  `U Convert<T, U>(T)`-style generic methods, which Generate Code output did
  not compile with, are left out by the source generator (`XLSG004`).
- **The assembly-level forms count without the generator too.** Types without
  generated bindings (no generator, or a type it does not bind) go through
  xLua's emitted wrappers and bridges in the Editor and through reflection, which
  read only the lists and the attributes on types until now. They now also read
  `[assembly: CSharpCallLua(...)]` (emitted delegate and interface bridges in the
  Editor), `[assembly: ReflectionUse(...)]` and, in the Editor,
  `[assembly: LuaCallCSharp(...)]` on extension classes (their extension methods
  on reflection wrappers, in players too), and `[assembly: BlackList(...)]`
  (members left out of emitted and reflection wrappers in the Editor). Before,
  deleting the converted lists made a project without the generator fail in the
  Editor with "This type must add to CSharpCallLua" for types such as
  `IEnumerator` that only an assembly attribute named.
- **XLuaGenerate** has the modes `--migrate`, `--luacats` and `--validate`;
  without one it prints its usage and exits with 2. `--hotfix-assemblies` and
  the wrapper output path are gone.
- **LuaCATS** (`XLua > Generate LuaCATS Definitions`, `XLuaGenerate --luacats`)
  declares what the generator's manifests bind; an assembly without generated
  bindings declares nothing, and configuration lists are not read.
- **Validate Setup** no longer asks for a `Gen` folder. It reports assemblies
  with xLua configuration but no generated bindings (and says when the
  generator is not installed), Generate Code output left in the `GenPath`
  folder, and each configuration list as not read by the generator.
  `[BlackList]` list entries are still checked by name; the name checks of
  `DoNotGen` and `AdditionalProperties` lists went with them.
- **Player builds:** an IL2CPP build of a project whose assemblies have
  `[CSharpCallLua]` configuration but no generated bindings now fails even when
  the generator is not installed (before, only with it; Generate Code's
  post-build check threw after every player build without its output). Other
  unbound configuration gives a warning.
- **`[GenPath]`** only sets the folder of the hotfix id maps
  (`Resources/hotfix_id_map*.lua.txt`), `Assets/XLua/Gen/` by default as before.
- **Hotfix:** the injector takes hotfix bridges only from the generator's
  `HotfixBridges` class in the injected assembly, which the generator writes for
  `[Hotfix]` on a type or `[assembly: Hotfix(typeof(T), flags)]` in the type's
  own assembly. IntKey uses that assembly's own ids in every layout
  (`HotfixDelegateBridge.SetSlot(assembly, id, f)`, which
  `xlua.util.auto_id_map()` calls); the process-wide list
  (`HotfixDelegateBridge.Set`) is left to xLua's own assembly when it has no
  `HotfixBridges`. `[Hotfix]` lists, also in Editor folders, still choose what is
  injected, but get no bridges: a type only a list names stops injection with
  "can not find delegate ...: the type is configured only by a [Hotfix]
  configuration list", unless another bridge of its assembly fits it or it is
  `HotfixFlag.Inline`. The migration tool converts those lists too. Projects that
  used Generate Code's bridges for an assembly the generator does not compile
  (a precompiled DLL) can hotfix it only with `HotfixFlag.Inline`.
- **XLua > Project Layout > Use Assembly-CSharp** no longer refuses while the
  generator is installed under `Assets/XLua`. Without the asmdefs Unity runs
  the generator in every assembly, Assembly-CSharp among them, where xLua then
  compiles, so the way back keeps its generated bindings.
- **Removed with it:** `XLua.SysGenConfig` (xLua's GCOptimize defaults, stated
  as `[assembly: GCOptimize]` in `GenAttributes.cs` since milestone M4),
  `ObjectTranslator.GetByType` (`GENERIC_SHARING`, which only generated code
  called), the examples' configuration lists (`Assets/XLua/Examples/ExampleGenConfig.cs`,
  `CoroutineConfig`, `MessageBoxConfig`, `08_Hotfix/Editor/HotfixTestCfg.cs`;
  the examples are configured by `Assets/XLua/Examples/XLuaConfig.cs` and the
  attributes on their types), and `Assets/XLua/Editor` (`ExampleConfig.cs` with
  its `BlackList` entries for members Generate Code could not call on some
  platforms, and `XLuaUnityDefaultConfig.cs` with its `Span` filter, both for
  Generate Code; the source generator compiles per platform and leaves `ref
  struct` members out). An in-place upgrade that copies the new `Assets/XLua`
  over the old one leaves those files behind: delete them.
- **General (non-Unity) applications** get generated bindings by compiling with
  the .NET SDK's csc (Roslyn 4.3.1 or later) and
  `-analyzer:XLua.SourceGenerator.dll` against `XLua.Mini.dll`; see
  [General/README.md](../General/README.md).

## Generated code (XLua/Generate Code)

Generate Code was removed in source generator milestone M11 ([above](#generate-code-removed)). The binding
API below is what the source generator's output calls; the notes on Generate Code's output are history.

Generated code no longer extends xLua's own classes as `partial` classes. It
calls a public binding API, `XLua.Binding` (hidden from IDE completion,
version `BindingApi.Version` = 2), so it compiles in an assembly other than
xLua's, as it must now that xLua has its own asmdefs. The wrappers, bridges and the
members Lua sees are the same as before. See
[source-generator.md](design/source-generator.md), section 3 and milestone M0.
Version 2 (2026-10-28) registers GCOptimize structs and enums without
generic methods, which made IL2CPP players larger
([source-generator.md](design/source-generator.md#xluadlls-own-bindings-2026-10-28)).
The source generator writes its code again whenever Unity compiles, so only a
DLL compiled outside the project with version 1 bindings is affected: its
registration stops with "generated bindings ... were made for binding API
version 1"; compile it again.

- **Delete Generate Code's output** after updating. It declares partial classes
  that no longer exist and does not compile. The source generator writes its code
  while Unity compiles.
- **No partial classes:** `ObjectTranslator`, `InternalGlobals`,
  `StaticLuaCallbacks` and `CopyByValue` are no longer `partial`.
  `DelegateBridge` stays `partial` only to share its class with
  `GenericDelegateBridge.cs`; nothing generated is added to it. Project code
  or custom templates (`Generator.CustomGen`) that added members to one of
  these classes through `partial` no longer compile; move those members to a
  static class of your own, as extension methods where they need the
  instance.
- **Registration:** each generated unit (`XLuaGenAutoRegister.cs`,
  `DelegatesGensBridge.cs`, `WrapPusher.cs`) registers itself with
  `XLua.Binding.BindingApi.Register` from
  `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` and, in the Editor,
  `[InitializeOnLoadMethod]`. Outside Unity (`XLUA_GENERAL`) the first `LuaEnv`
  finds them through `[assembly: XLua.Binding.GeneratedBindings]`. This
  replaces the static constructors reached through
  `ObjectTranslator.s_gen_reg_dumb_obj` and `LuaEnv.AddIniter`, which user code
  can still call.
- **Process-wide registry:** generated class wrappers, delegate and interface
  bridges and extension method lists are kept once per process instead of per
  `LuaEnv`. `ObjectTranslator.DelayWrapLoader` and `AddInterfaceBridgeCreator`
  still take precedence for one `LuaEnv`. The translator's private `delayWrap`
  table no longer holds the generated loaders.
- **Generated shapes:**
  - GCOptimize push, get and update are extension methods of
    `ObjectTranslator` in `XLua.CSObjectWrap.WrapPusher`: `translator.PushT`,
    `translator.UpdateT` and, new, `translator.GetT(L, index, out value)`. The
    non-generic `translator.Get(L, index, out T)` overloads are gone; such a
    call now binds to the generic `Get<T>`, which reaches the same code through
    the registered getter. Code outside `XLua.CSObjectWrap` needs
    `using XLua.CSObjectWrap;` for the extension methods. The per-`LuaEnv` type
    ids that were `<T>_TypeID` and `<T>_EnumRef` fields of `ObjectTranslator`
    are slots (`BindingApi.AllocateSlot`, `TypeId`, `EnumCacheRef`).
  - Struct pack and unpack are in `XLua.CSObjectWrap.PackUnpack`;
    `CopyByValue` keeps only the primitive and `decimal` overloads.
  - Delegate and hotfix bridges are static methods
    `__Gen_Delegate_Imp<n>(this DelegateBridge, ...)` in
    `XLua.CSObjectWrap.DelegatesGensBridge`, bound as delegates closed over the
    bridge, so `Delegate.Target` is still the `DelegateBridge`. Generated code
    no longer overrides `DelegateBridgeBase.GetDelegateByType` (CodeEmit still
    does). A delegate type that is not configured still gets a bridge with a
    matching signature. Since source generator milestone M3 the registry is
    asked first, by delegate type and then by the signature of the
    registered delegate types (the bridge method is taken from a delegate the
    registered creator makes, not by name), before `GetDelegateByType` and the
    scan of `DelegatesGensBridge` by method name, which stays for hotfix
    bridges.
  - `GEN_CODE_MINIMIZE` wrappers are one static class per type,
    `XLua.CSObjectWrap.<Type>Wrap`, as in the default mode; their functions are
    private `ObjectTranslator` extension methods.
  - `DelegateBridge.Gen_Flag` is set by `BindingApi.Register` when the
    registered unit bridges calls into Lua (`Delegate`, `DelegateBridges` or
    `InterfaceBridge` entries; the generated `DelegatesGensBridge.cs` always
    has them). A unit that binds
    other code (wrappers, structs, extension methods) replaces the reflection
    scan for extension methods but leaves `Gen_Flag`, and with it CodeEmit,
    alone; a unit with only name table entries changes neither.
  - The cache of pushed enum values (`[LuaCallCSharp]` and `[GCOptimize]`
    enums, `BindingApi.EnumCacheRef`) is a registry table of its own instead
    of the enum's class table `CS.E`. A script could replace a cached value
    with `rawset(CS.E, 1, x)`, or `CS.E[1] = x` once the value had been
    pushed, and C# then pushed `x` for that enum value. `rawget(CS.E, 1)` no
    longer returns the cached userdata of value 1; `CS.E.Name` and
    `CS.E.__CastFrom` are unchanged.
- **Overloads with ambiguous defaults:** a wrapper calls an overload with its
  trailing optional parameters left out. When another method or constructor
  of that name takes the same leading parameter types and fills the rest
  with defaults too, that call was ambiguous (CS0121) and the generated code
  did not compile, as for Unity 6000.6's `PhysicsScene2D.GetRayIntersection`
  next to its new `Allocator` overload. Both generators now write the
  defaults out as typed constants in such calls, so the call reaches the
  overload it was generated for. Other calls are unchanged.
- **Array types in `LuaCallCSharp`** (such as `typeof(int[])`) get no
  wrapper. Generate Code wrote one whose constructor did not compile
  (`new int[]` with an argument list); it now leaves them out with the warning "xLua does not generate a
  wrapper for the array type ...", as the source generator does (XLSG004).
  Nothing changes in Lua: every array goes through the common array
  metatable, with `Length`, the indexer and `System.Array`'s members, in
  every binding mode. Remove such entries to silence the warning. The
  configuration migration tool leaves them out as well, with "an array type"
  in its report.
- **Types that generated code cannot name** in the configuration lists,
  which computed lists such as ExampleConfig's `AllDelegate` pick up: a
  delegate or class over an anonymous type or a closure class
  (`Func<..., <>f__AnonymousType1<...>>` from a LINQ query) or over a
  private or protected nested type. Generate Code wrote bridges and wrappers
  for them that did not compile
  ([#731](https://github.com/Tencent/xLua/issues/731)); it now leaves them
  out of `LuaCallCSharp`, `CSharpCallLua` and `GCOptimize`, and the
  configuration migration tool lists them as left out. Lua reaches them as
  before through emitted code and reflection where those exist.
- **Hotfix lists with a nested type of an `[Obsolete]` class**: Generate
  Code made no bridges for such a type although the injector injects it, so
  injection stopped with "can not find delegate for Outer/Nested..ctor"
  ([#799](https://github.com/Tencent/xLua/issues/799)). Only the type's own
  `[Obsolete]` now leaves it out, as in the injector, so the nested type gets
  its bridges and is injected. Regenerate code.
- **Generic extension methods with a parameter of a generic type over their
  type parameter**, such as `ApplySelfTo<T>(this T self, Action<T> f)`:
  Generate Code stopped with "TemplateCommon: attempt to index a nil value
  (field 'FullName')" ([#924](https://github.com/Tencent/xLua/issues/924),
  #1140). Generated code (both generators) now leaves such a method out, as
  it already did for other generic methods with such parameters; reflection
  and emitted wrappers still call it with the constraint as `T`.
- **`[GCOptimize]` structs with `bool`, `char`, `IntPtr` or `UIntPtr`
  fields** were boxed: the size table had no entry for them, so the struct
  fell back to an ordinary C# object in Lua
  ([#1186](https://github.com/Tencent/xLua/pull/1186),
  [#1141](https://github.com/Tencent/xLua/issues/1141)). Both generators now
  copy them by value like the other `[GCOptimize]` structs (a `bool` takes
  one byte, a `char` two, `IntPtr` and `UIntPtr` eight on every platform).
  Lua reads and writes the same fields, and a struct passed to C# arrives
  as a copy, as before. Regenerate code.
- **Operator errors in generated wrappers** always said "invalid arguments
  to right hand of - operator, need T!", also when the left operand was
  wrong ([#1187](https://github.com/Tencent/xLua/issues/1187)). They now say
  "left hand" when the left operand is not of the wrapped type and "right
  hand" otherwise. Regenerate code. In every binding mode the message ends
  in what the operand was, such as "need UnityEngine.Vector3! got nil".
- **Hotfix:** the injector takes the bridges from
  `XLua.CSObjectWrap.DelegatesGensBridge` and calls them as static methods.
  The fields it adds still hold a `DelegateBridge`. IntKey and direct bridge
  calls need the generated code and the hotfixed types in one assembly (since
  2026-10-18 not necessarily xLua's; see
  [xLua in its own assemblies](#xlua-in-its-own-assemblies-asmdefs-the-default)).

## xLua in its own assemblies (asmdefs, the default)

Since 2026-10-18 the Assets folder ships four assembly definitions, so a
project that copies `Assets/XLua` compiles xLua into assemblies of its own
(owner decision of 2026-10-18, [source-generator.md](design/source-generator.md#the-asmdef-layout-becomes-the-default-2026-10-18)):

| Folder | asmdef | Assembly | Platforms |
|---|---|---|---|
| `Assets/XLua/Core` | `XLua.Core.asmdef` | `XLua.Core` | all |
| `Assets/XLua/Core/Editor` | `XLua.Core.Editor.asmdef` | `XLua.Core.Editor` | Editor |
| `Assets/XLua/Src` | `XLua.asmdef` | `XLua` (references `XLua.Core`) | all |
| `Assets/XLua/Src/Editor` | `XLua.Editor.asmdef` | `XLua.Editor` (references both) | Editor |

Upstream xLua, and xlua-ng before, compiled everything into Assembly-CSharp
and Assembly-CSharp-Editor; the four files were opt-in copies in
`Assets/XLua/Asmdef~`. They keep their GUIDs, so a project that had copied
them into place gets the same files. All four are auto-referenced, and
`XLua.Core` and `XLua` allow unsafe code. To keep upstream's layout, see
"The way back" below.

- **Nothing changes for scripts without an asmdef** (Assembly-CSharp,
  Assembly-CSharp-Editor and the firstpass assemblies): they reference every
  auto-referenced asmdef. That covers the examples and the tutorial (and,
  until milestone M11 removed them, `Assets/XLua/Editor` and Generate Code
  output in `Assets/XLua/Gen`, which used only xLua's public API), so xLua
  needs no `InternalsVisibleTo` for them.
  `XLua.Core` grants only `XLua` its internals.
- **Your asmdefs that use xLua** add `"XLua"` to their references (in the
  Inspector: Assembly Definition References), and with the source generator
  `"XLua.Core"` as well (error `XLSG012` otherwise; see
  [XLua.Core and LuaScript](#xluacore-and-luascript)). Before, an asmdef could
  not use xLua at all, because no asmdef can reference Assembly-CSharp.
  **XLua > Validate Setup** lists asmdefs under `Assets` whose scripts use
  xLua without these references, with the fix.
- **Projects that added an asmdef for xLua themselves** (any name, often at
  `Assets/XLua`): delete it and point the asmdefs that referenced it at
  `XLua` (and `XLua.Core`). Kept, it would take what xLua's four asmdefs do
  not (the examples), and the source generator would run in it, not in the
  assemblies whose types it should bind.
- **No longer compiles:**
  - code that uses xLua's `internal` members, or that adds members to xLua's
    classes with `partial` declarations: those need the same assembly. Move
    such members to a class of your own (extension methods where they need
    the instance), or use the way back;
  - code that names xLua's assembly as `Assembly-CSharp`, such as
    `Type.GetType("XLua.LuaEnv, Assembly-CSharp")`: use `XLua` (or `XLua.Core`
    for `XLua.LuaDLL`), or `typeof(XLua.LuaEnv).Assembly`.
    `Assembly.Load("Assembly-CSharp")` in a configuration list still finds
    the project's own types, as `ExampleConfig.cs` shows.
- **link.xml** entries that keep xLua's types under
  `<assembly fullname="Assembly-CSharp">` must name `XLua` or `XLua.Core`.
  The link.xml that xLua writes (the source generator's fragments, and before
  M11 `LinkXmlGen`) names each type's own assembly.
- **Hotfix:** the injector injects every assembly that has hotfix types,
  Assembly-CSharp included, with `XLua.dll` as xLua's assembly. Each one calls
  the hotfix bridges the source generator wrote into it and numbers its IntKey
  ids in its own slots; until Generate Code was removed (M11), Assembly-CSharp
  could also call Generate Code's bridges in `Assets/XLua/Gen` and keep the
  process-wide ids. `Inline` types and generic methods are injected in every
  assembly since milestone M7. See
  [Hotfix_EN.md](../Assets/XLua/Doc/Hotfix_EN.md#several-hotfix-assemblies).
- **The source generator** goes into `Assets/XLua/Src/Analyzers`
  (`python3 Tools/build_source_generator.py --output <build folder> --install Assets/XLua/Src/Analyzers`);
  there is nothing else to copy. The `XLua` asmdef limits it to the
  assemblies that reference xLua.
- **`XLUA_CORE_ONLY`** now works in the Assets folder too: `XLua` and
  `XLua.Editor` have the define constraint `!XLUA_CORE_ONLY`, so a project
  that defines it compiles only `XLua.Core` and `XLua.Core.Editor`. Without
  asmdefs, delete `Assets/XLua/Src` instead, as before.
- **Obfuscators** that work per assembly can leave out `XLua.dll` and
  `XLua.Core.dll` instead of excluding the `XLua` namespaces inside
  Assembly-CSharp.
- **The hotfix Editor code no longer assumes Assembly-CSharp** in either
  layout: it finds the project folder and the player's script folder through
  xLua's own assembly (there may be no Assembly-CSharp at all), passes the
  player build of xLua's assembly to the injector, and reads `[Hotfix]` lists
  in editor code from every project assembly instead of only the one that
  holds xLua's editor code.
- **xLua cannot see project types at compile time** (an asmdef cannot
  reference Assembly-CSharp); it finds them at run time, by reflection and
  through the binding registry, so nothing in xLua needs that.

### The way back: everything in Assembly-CSharp

**XLua > Project Layout > Use Assembly-CSharp (no asmdefs)** moves the four
`.asmdef` files, each with its `.meta`, to `Assets/XLua/Asmdef~/` (the same
subfolders: `Asmdef~/Core/XLua.Core.asmdef`, `Asmdef~/Core/Editor/...`,
`Asmdef~/Src/XLua.asmdef`, `Asmdef~/Src/Editor/...`) and refreshes the asset
database. Unity does not import folders whose name ends in `~`, so xLua
compiles into Assembly-CSharp and Assembly-CSharp-Editor again, as upstream.
**XLua > Project Layout > Use asmdefs** moves them back. The `.meta` files
travel with them, so the GUIDs, and asmdef references by GUID, stay. Generated
code, configuration and hotfix setup need no change in either direction;
run Hotfix Inject as usual.

- In batch mode: `-executeMethod XLua.ProjectLayout.UseAssemblyCSharp` or
  `XLua.ProjectLayout.UseAsmdefs` (the launch fails when the move cannot be
  done); `XLua.ProjectLayout.Report` logs the current layout.
- The menu refuses, and changes nothing, when xLua is a UPM package (always
  its own assemblies), when a file exists in both places, and when a `.meta`
  is missing. The source generator can stay installed under `Assets/XLua`:
  without the `XLua` asmdef Unity runs it in every assembly, and the bindings
  go into Assembly-CSharp ([Generate Code removed](#generate-code-removed)).
- Switch on **Allow 'unsafe' Code** in the Player Settings: xLua's runtime
  has unsafe code, which its asmdefs allow for themselves.
- By hand: move (or delete) `Assets/XLua/Core/XLua.Core.asmdef`,
  `Assets/XLua/Core/Editor/XLua.Core.Editor.asmdef`,
  `Assets/XLua/Src/XLua.asmdef` and `Assets/XLua/Src/Editor/XLua.Editor.asmdef`,
  each with its `.meta` file, while Unity is closed or followed by
  Assets > Refresh. Copying a newer `Assets/XLua` over the project brings them
  back; switch again after each update.
- With the asmdefs moved away, asmdefs of yours cannot use xLua, and the
  costs above disappear: internals and `partial` classes work as upstream.
- **Why not a define constraint:** an asmdef whose `defineConstraints` do not
  hold leaves its scripts out of every assembly; they do not fall back into
  Assembly-CSharp. A define that switched the asmdefs off would therefore
  remove xLua instead of moving it, which is exactly how `XLUA_CORE_ONLY`
  leaves out `XLua` (`Test/UnityMatrix/core_only_check.py`). Moving the
  files is the only switch.

## UPM package (preview)

Since 2026-10-18 `Tools/make_upm_package.py` builds xLua as a UPM package
(installation: [README](../README.md#as-a-upm-package-preview)). It is the
asmdef layout above in a package, with the same four asmdefs, and has no way
back to Assembly-CSharp. Compared with copying `Assets` into a project:

- `Assets/XLua/Src` is `Runtime`, `Assets/XLua/Src/Editor` is `Editor` and
  `Assets/XLua/Core` is `Core`.
- Files keep their GUIDs. Folders shared with other plugins, such as
  `Plugins/Android`, do not take the GUIDs of `Assets/Plugins`.
- `xlua_webgl.cpp` includes the C sources from the package's `build~`
  folder instead of the `build` folder next to `Assets`.
- Plugin variants (`<path>/xlua-variants/<name>/<file>`, such as the iOS
  Simulator library) are part of the package since 2026-10-18. Each gets the
  `.meta` of its default plugin with the Editor turned off and a GUID derived
  from its package path, which is what **XLua/Plugin Variants/Copy Import
  Settings** writes in the Assets layout; a read-only package cannot run that
  menu. Variants of the macOS bundle are left out.
- LuaCATS writes into `LuaTypes` next to `Assets` and the hotfix injector its
  id maps into `Assets/XLua/Gen/Resources` (`[GenPath]`); both work with a
  read-only package. (Generate Code, which wrote into `Assets/XLua/Gen` too,
  was removed in M11.)
- The samples import into `Assets/Samples/xLua-NG/<version>/Examples` and
  `.../Tutorial`. `SignatureLoaderTest.cs` finds its signed Lua files next to
  its own script since 2026-10-19 (it read them from `Assets/XLua/Examples`
  before; imported, the example fell through to the Resources loader, which
  returned the signed bytes unchecked: "signatured1.lua:1: syntax error near
  '}'"). The samples need uGUI (`com.unity.ugui`) and the built-in modules
  of a new project.

Installing and using the package:

- **`Packages/manifest.json`:** a tarball install is
  `"com.xlua-ng.xlua": "file:../com.xlua-ng.xlua-<version>.tgz"` (relative to
  `Packages`). A tarball install is read-only, like a registry install.
  Unity 6.7 blocks a tarball without a signature by default; the package
  folder as `Packages/com.xlua-ng.xlua` needs no entry and no signature
  ([README](../README.md#1-put-the-package-into-your-project)).
- **Plugins:** the release package (`publish.yml`, since 2026-10-19) has
  the Lua 5.5.1 plugins of Android, iOS, macOS, Windows and Linux, with the
  `minimal` and `core` variants for Android and iOS and the iOS Simulator
  builds ([release.md](design/release.md)); not UWP, OpenHarmony, or Lua
  5.4, 5.3 and LuaJIT. For another runtime, copy the package into
  `Packages/` and replace its plugins. To build a package yourself,
  `make_upm_package.py --plugins` takes the output of the `build/make_*.sh`
  scripts (a folder with `Plugins/` inside); `--plugin
  arm64/libxlua.dylib=PATH` adds a single file. Without `--source-gen
  BUILD_DIR`, which builds the source generator into `Runtime/Analyzers`,
  the package has no generated bindings
  ([Source generator](#source-generator-preview)); `--release` refuses such
  a package, and one that lacks a platform.
- **Version and changelog:** the version is the repository's `VERSION`
  file; the package's `CHANGELOG.md` is the repository's, and
  `Third Party Notices.md` holds the licences of Lua, LuaSocket and
  lua-snapshot, which the plugins contain.
- **The package layout:** `Core` compiles into the `XLua.Core` assembly,
  `Runtime` into `XLua` and `Editor` into `XLua.Editor` (the asmdefs of the
  [Assets folder](#xlua-in-its-own-assemblies-asmdefs-the-default)); the
  native plugins are in `Plugins`, the guides in `Documentation~`, and the
  examples and tutorial are samples you import from the Package Manager
  window.
- **Moving from the Assets layout:** delete `Assets/XLua` (keep
  `Assets/XLua/Gen/Resources` if it holds hotfix id maps, which the injector
  still writes there) and the xLua libraries in `Assets/Plugins` before
  adding the package. The package's files have the same GUIDs, so scenes and
  assets keep their references, but two copies of a file conflict. Scripts
  must not depend on xLua being in Assembly-CSharp; code in an asmdef needs a
  reference to `XLua`, and to `XLua.Core` as well when the source generator
  writes bindings into it: `"references": ["XLua", "XLua.Core"]` (error
  `XLSG012`, which names the asmdef, otherwise).
- **Defines** such as `HOTFIX_ENABLE` and `GEN_CODE_MINIMIZE` go into Player
  Settings or `Assets/csc.rsp`, as before; Unity applies both to the
  package's assemblies.
- **Hotfix:** a released package has the injector and Mono.Cecil in its
  `Tools~` folder, which Unity does not import, so Cecil does not meet
  another copy in the project. An `XLuaHotfixInject.exe` in your project's
  `Tools/` folder wins; delete an old one, or keep it for a build of your
  own. The Console and **XLua > Validate Setup** say when it was built from
  another `Hotfix.cs`.
- **`XLUA_CORE_ONLY`** leaves out `XLua` and `XLua.Editor`; `XLua.Core`
  ([LuaScript](../Assets/XLua/Doc/LuaScript.md)) still compiles. The release
  package's default plugins are built without `XLUA_LUASCRIPT`, so
  `LuaScript` runs in Android and iOS players (the `core` variant) but not
  in the Editor or in desktop players from it.

## Configuration attributes

- **`AttributeUsage`:** `LuaCallCSharp`, `CSharpCallLua`, `GCOptimize`,
  `ReflectionUse`, `BlackList`, `DoNotGen`, `AdditionalProperties` and
  `Hotfix` now declare `[AttributeUsage(AttributeTargets.All, AllowMultiple
  = true)]`. The targets are the ones they allowed without it; repeating one
  on the same target is now allowed.
- **Assembly-level forms**, with the configured type as the first argument,
  also for types the project does not own:

  ```csharp
  [assembly: LuaCallCSharp(typeof(UnityEngine.Transform))]
  [assembly: CSharpCallLua(typeof(System.Action<float>))]
  [assembly: GCOptimize(typeof(Game.Pair), OptimizeFlag.PackAsTable)]
  [assembly: ReflectionUse(typeof(Game.Settings))]
  [assembly: BlackList(typeof(UnityEngine.Application), "Quit")]
  [assembly: BlackList(typeof(System.IO.File), "Open", typeof(string), typeof(System.IO.FileMode))]
  [assembly: BlackList("UnityEngine.MonoBehaviour", "runInEditMode")]  // by name
  [assembly: DoNotGen(typeof(Game.Big), "RarelyUsed")]
  [assembly: AdditionalProperties(typeof(UnityEngine.Ray), "origin", "direction")]
  [assembly: Hotfix(typeof(Game.Shop), HotfixFlag.IntKey)]  // in the assembly that defines Game.Shop
  ```

  The source generator reads these forms and, for `Hotfix`, the hotfix
  injector. Where a type has no generated code, xLua itself reads
  `CSharpCallLua`, `ReflectionUse`, `BlackList` and, for extension classes,
  `LuaCallCSharp` ([Generate Code removed](#generate-code-removed), "The
  assembly-level forms count without the generator too").
- **Several types in one attribute** (2026-10-18): `LuaCallCSharp`,
  `CSharpCallLua`, `GCOptimize`, `ReflectionUse` and `Hotfix` also take a list
  of types; `GCOptimize` and `Hotfix` then take their flags first, for every
  type of the list. The one-type form stays:

  ```csharp
  [assembly: LuaCallCSharp(typeof(UnityEngine.Transform), typeof(UnityEngine.GameObject))]
  [assembly: CSharpCallLua(typeof(System.Action), typeof(System.Action<float>))]
  [assembly: GCOptimize(OptimizeFlag.PackAsTable, typeof(Game.Pair), typeof(Game.Range))]
  [assembly: Hotfix(HotfixFlag.IntKey, typeof(Game.Shop), typeof(Game.Bag))]
  ```

  Each type of the list is configured as with its own one-type attribute;
  the source generator binds the same surface and the hotfix injector patches
  the same types. These are new `params Type[]` constructors (and
  `(flags, params Type[])` for `GCOptimize` and `Hotfix`); C# still picks the
  existing constructors for `[X]`, `[X(flags)]`, `[X(typeof(T))]` and
  `[X(typeof(T), flags)]`, so compiled assemblies and their attributes stay
  as they were. The one exception is a `null` literal, `[LuaCallCSharp(null)]`
  (which on a type meant `[LuaCallCSharp]`, and which upstream xLua never
  accepted): it now fits both constructors and is error CS0121; write
  `[LuaCallCSharp]`. `BlackList`, `DoNotGen` and
  `AdditionalProperties` name members of one type and have no list form. An assembly compiled with the
  list form needs an xLua with these constructors, and its `[Hotfix]` list
  needs this hotfix injector: an older one reads only the first argument and
  skips such an attribute.
- **xLua's own GCOptimize defaults** (`UnityEngine.Vector2`, `Vector3`,
  `Vector4`, `Color`, `Quaternion`, `Ray`, `Bounds`, `Ray2D`, since 2026-12-24 `Rect`, `Vector2Int`, `Vector3Int` and `Color32`, and the
  properties of `Ray`, `Ray2D` and `Bounds` that `SysGenConfig` lists) are also
  stated as `[assembly: GCOptimize]` and `[assembly: AdditionalProperties]` in
  xLua's assembly, outside `XLUA_GENERAL`, so that the source generator finds
  them. `SysGenConfig`'s lists, which the legacy generator read, went with it
  in M11.
- Each attribute has a read-only `Type` property (null in the old forms and
  in the list form); `LuaCallCSharp`, `CSharpCallLua`, `GCOptimize`,
  `ReflectionUse` and `Hotfix` also have `Types`, the configured types of the
  one-type and the list form (null in the forms without a type).
  `BlackList` also has `TypeName`, `Member`, `ParameterTypes` and
  `ParameterTypeNames`, `DoNotGen` and `AdditionalProperties` have `Members`.

## Source generator (preview)

`General/SourceGenerator` holds the Roslyn source generator that took the place
of "Generate Code" (`Tools/build_source_generator.py` builds it, and
`Tools/make_upm_package.py --source-gen` puts it into the UPM package's
`Runtime/Analyzers`). It reads the configuration attributes,
reports diagnostics `XLSG001` to `XLSG016` with file and line, registers
each assembly with `XLua.Binding` and its name table, and writes class and
enum wrappers for the `[LuaCallCSharp]` types (milestone M2), delegate and
interface bridges for the `[CSharpCallLua]` types (M3), and the GCOptimize
pushers (M4):

- **The same members as the legacy generator:** constructors, methods with the
  same overload order, fields, properties, indexers, operators, events,
  extension methods of `[LuaCallCSharp]` classes, `DoNotGen` members as lazy
  reflection members, `BlackList` entries (attribute forms only). For the test
  suite's configuration the two binding surfaces are equal
  (`Test/Native/surface_diff.py`).
- **The same bridges as the legacy generator:** delegate types whose
  signatures are equal under the legacy rule share one bridge method (for the
  test suite, 32 delegate types on 26 bridges), so `Delegate.Target` is the
  `DelegateBridge` as before, and a delegate type without configuration but
  with a matching signature still works. Interface bridges implement the same
  members. `surface_diff.py` compares both bridge sets with the legacy
  generator's. A unit with bridges sets `DelegateBridge.Gen_Flag`, so CodeEmit
  no longer scans the loaded types when a `LuaEnv` starts.
- **Delegates and interfaces that cannot be bridged** (pointer or ref struct
  parameters, ref returns, generic or static abstract interface members,
  indexers with more than one key, `ref readonly` parameters with Roslyn
  before 4.10) get info `XLSG004` and no bridge, and convert as an
  unconfigured type does. The legacy generator wrote bridges for most of them
  that did not compile, or left a generic interface method unimplemented.
- **`[Experimental]` members (C# 12)** are bound. A generated file that names one
  turns off its diagnostic id with a `#pragma`; no other file does. Your own code
  that uses the member still gets the error.
- **GCOptimize as with the legacy generator:** packable `[GCOptimize]` structs
  and `[LuaCallCSharp]` enums are pushed, read and updated without boxing,
  `PackAsTable` structs as tables, unpackable ones and classes read from Lua
  tables field by field, with the same float grouping and
  `[AdditionalProperties]`; arrays of them get the element accessors.
  `surface_diff.py` compares the selection with the legacy generator's. A
  struct configured in a referenced assembly (its `[GCOptimize]` types and
  `[assembly: GCOptimize]`, such as xLua's UnityEngine defaults) is pushed
  without boxing in the assemblies that use it too, through their own copy of
  the helpers. A `[GCOptimize]` struct that cannot be packed field by field and has
  no reference inside is copied as bytes (since 2026-12-24, [the table above](#changes-in-every-build)).
  One with a reference inside gets warning `XLSG010`. So does
  a type that generated C# cannot fill: one with a readonly field or a fixed
  buffer, an `[AdditionalProperties]` property without a public get and set
  accessor, or a class without a public constructor that takes no arguments.
  It is pushed boxed and a Lua table converts to it through reflection; the
  generated code did not compile before.
- **New warning `XLSG015` (since 2026-12-24):** a `[LuaCallCSharp]` struct
  that could have `[GCOptimize]` and does not. Each result of such a type is
  an object for both collectors. Add `[GCOptimize]`, or `-nowarn:XLSG015` to
  `csc.rsp`. The bindings are the same as before.
- **Members left out because C# cannot call them** (the generated code did not
  compile, or the generator stopped with `CS8785` and bound nothing): operators
  that both operand types declare, overrides of a member marked
  `[Obsolete("...", true)]` (Lua still sees them without generated code), arrays and generic types of pointers, `static
  virtual` interface members, generic methods where no class fits a type
  parameter (`new()` with an abstract class, a parameter without a class
  constraint in an array or `out` parameter). A `ref struct` in `LuaCallCSharp`
  gets info `XLSG004` and no wrapper, and so does an interface in
  `CSharpCallLua` with a non-public abstract member. A C# 13 `params List<T>`
  parameter is one argument, not the rest of them. A method with
  `params ReadOnlySpan<T>` stays left out, as every one with a span.
  Also methods and constructors with `__arglist` (info `XLSG004`) and hotfix
  bridges for the instance methods of a `ref struct`. A method that only has the name
  of an operator (`op_Addition`) is bound as the method it is, and so is the
  method behind a C# 14 extension operator: call it by name. A tuple type in
  `LuaCallCSharp`, and an assembly whose delegate and hotfix bridges had the
  same signature under the same number (`CS0121`), now compile.
- **`[Conditional("X")]` methods** do nothing for Lua where `X` is not
  defined, because the compiler leaves out the call in the wrapper as in any
  other C# code (without generated code, reflection runs the method). The
  generator now says so (info `XLSG004`).
- **Hotfix bridges per assembly (M7):** an assembly with `[Hotfix]` types (on
  the type or `[assembly: Hotfix(typeof(T), flags)]` in that assembly) gets an
  internal `HotfixBridges` class with the bridges of its injectable methods,
  selected as the legacy generator does and keyed by the same signatures, and
  its IntKey slots. The injector calls them directly, IntKey works in that
  assembly with ids numbered from 0 there, and its `hotfix_id_map` entries
  name the assembly (`["<assembly>"] = "Game"`), which
  `xlua.util.auto_id_map()` passes to the new
  `HotfixDelegateBridge.SetSlot(assembly, id, f)`. Code that calls
  `HotfixDelegateBridge.Set(id, f)` with ids from such a map must call
  `SetSlot` with the assembly instead; `Set` keeps working for the ids of
  xLua's own assembly without `HotfixBridges` (and did for "Generate Code"
  output until M11).
- **Obsolete members** are left out, as the legacy generator does;
  `XLUA_JUST_EXCLUDE_ERROR` keeps those not marked as errors.
- **A `Func<MemberInfo, bool>` `[BlackList]` filter is not applied** (it cannot
  run in the compiler); list the members it matches as
  `[assembly: BlackList(typeof(T), "member", ...)]`. The migration tool writes
  them ([Converting configuration lists](#converting-configuration-lists)).
- **Members the compiler cannot call fall back to reflection** (M5) instead
  of being dropped: init-only setters (`init`; the legacy generator wrote code
  that did not compile for them) and, with the Roslyn of Unity 2021.3 to
  6000.3, methods with `ref readonly` parameters (CS0570; the legacy generator
  drops them). Each gets info `XLSG004`, and its first use logs
  "xLua: T.m is reached through reflection: ..." once in the Editor and in
  development builds. A method falls back only when none of its overloads can
  be wrapped.
- **Array types** in `LuaCallCSharp` (`typeof(int[])`) get no wrapper yet
  (info `XLSG004`) and go through reflection; the legacy generator wraps them.
- **Types a referenced assembly already wraps** are not wrapped again (info
  `XLSG008`): `[assembly: XLua.Binding.GeneratedBindings]` now also lists the
  wrapped types (a new three-argument constructor; the two-argument one
  stays).
- **The manifest** lists the members of a closed generic type as wrapped
  (``List`1[System.Int32]::Add(System.Int32)``), as the legacy surface dump
  does; before M9 it listed those of the definition (``List`1[T]::Add(T)``).
- **Output:** one `internal static class W_<name>_<hash>` per type and one
  `internal sealed class B_<name>_<hash>` per interface bridge in
  `XLua.Generated.<assembly>_<hash>`, `XLua.Bindings.g.cs`, `XLua.Bridges.g.cs`
  with the delegate bridges, `XLua.Structs.g.cs` and `XLua.PackUnpack.g.cs` with
  the GCOptimize helpers and, in the Editor and outside Unity,
  `XLua.Manifest.g.cs` with the binding surface and the bridges as JSON.

- **Stripping (M5):** each assembly's `XLua.LinkXml.g.cs` (Editor builds only)
  lists what Lua reaches by reflection: `[ReflectionUse]` types with
  `preserve="all"`, as the legacy `LinkXmlGen`, and the `DoNotGen` and fallback
  members of wrapped types. A player build passes them to UnityLinker as one
  file (`Temp/XLuaSourceGen/link.xml`). What it keeps of a `[LuaCallCSharp]`
  type depends on the preset (owner decision Q75 of 2026-10-29):

  | Build | `[LuaCallCSharp]` types in link.xml |
  |---|---|
  | `legacy` (the default), with or without `HOTFIX_ENABLE` | `preserve="all"` for every type, as upstream's `link.xml` (since 2026-10-29) |
  | `minimal` with `HOTFIX_ENABLE` | `preserve="all"` for every type (since 2026-10-29) |
  | `minimal` without `HOTFIX_ENABLE` (strict, and with `XLUA_REFLECTION`) | Only the `DoNotGen` and fallback members; wrapped members are kept by the code that calls them |

  From M5 (2026-10-18) to 2026-10-29 every preset kept only the wrapped
  members, so in a legacy IL2CPP release player a member that only
  reflection reaches could be stripped and read as `nil`: non-public members
  used through `xlua.private_accessible`, `xlua.access` or
  `xlua.get_generic_method`, and members your own C# reflects on. Engine types
  lose them with Minimal stripping, your own types with Medium or High.
  Legacy keeps them again, at a cost of 264 KB of APK with Minimal
  stripping for the 264 wrapped engine types of the game-sized configuration
  in `build/SIZE.md`
  ([SIZE.md](../build/SIZE.md#legacy-keeps-luacallcsharp-types-whole-2026-10-29)).
  The minimal preset without `HOTFIX_ENABLE` has no `xlua.private_accessible`
  or `xlua.access`, and its reflection APIs take public methods only, so Lua
  reaches no member of a bound type that the bindings leave out; it keeps the
  narrow entries. `XLUA_REFLECTION` does not change that: its fallback wraps
  only types without generated bindings. If your own C# reflects on members
  of a bound type there, add `[ReflectionUse]` for it too
  (`[assembly: ReflectionUse(typeof(T))]`), which writes `preserve="all"` for
  that type in every preset.
  The narrow entries keep no public generic method that only
  `xlua.get_generic_method` reaches (one whose type parameters no parameter
  uses, which no wrapper calls), so IL2CPP strips it unless your C# calls
  it: engine types with Minimal stripping, your own with Medium or High.
  Add `[ReflectionUse]` for the type, or keep the method in your own
  link.xml. Keeping such methods in the generated link.xml cost 87,816 bytes
  of APK at game size, so it stays narrow (owner decision of 2026-10-29).
  Since then `xlua.get_generic_method` raises
  `xlua.get_generic_method: T has no public generic method 'M'.` with that
  advice in an IL2CPP player, instead of returning `nil`.
- **When the generator did not run** (for example warning CS9057, a compiler
  older than it needs): after each domain reload the Editor logs an error for
  every assembly with xLua configuration and no generated bindings, an IL2CPP
  build of such an assembly with `[CSharpCallLua]` types fails, other builds
  warn, and a development player without any registration warns once. The check
  after a domain reload needs `XLua.SourceGenerator.dll` with its `RoslynAnalyzer`
  label in the project; the build check runs without it too.
- **LuaCATS definitions from the manifest (M10):** **XLua > Generate LuaCATS
  Definitions** and `XLuaGenerate.exe --luacats` read an assembly that the
  generator compiled from its `XLua.Manifest.g.cs`, so a project on the
  source generator gets definitions without Generate Code, and they declare
  exactly the members the wrappers bind. The manifest now also lists the
  `[ReflectionUse]` types (`reflectionUse`) and the `BlackList` entries by
  type (`blackList`). An assembly without a manifest declares nothing. See
  [LuaCATS.md](../Assets/XLua/Doc/LuaCATS.md#with-the-source-generator).
- **Validate Setup** checks the source generator's setup instead of the `Gen`
  folder. What it reports is in
  [Validate Setup](../Assets/XLua/Doc/Configure_EN.md#validate-setup).
- **A generic method whose type parameter only the return type uses** (`U
  Convert<T, U>(T x) where T : Base where U : Base`) is left out with info
  `XLSG004`: the wrapper calls it without type arguments, which does not
  compile (CS0411). The legacy generator writes the same call, so a
  configured type with such a method breaks Generate Code output. Lua could not call it
  through reflection either, and the LuaCATS definitions never declared it.
- **`GEN_CODE_MINIMIZE` (minimized wrappers):** a project that defines
  `GEN_CODE_MINIMIZE` (Player Settings scripting defines) now gets the
  minimized wrappers from the source generator too, as Generate Code writes
  them with the define: every wrapped member is a private `ObjectTranslator`
  extension method `int f(ObjectTranslator translator, IntPtr L, int
  gen_param_count)`, registered as a `CSharpWrapper` delegate and called
  through xLua's one native trampoline, instead of a
  `[MonoPInvokeCallback]` method of its own. Lua sees the same members, the
  same overload order and the same error messages (`c# exception:...` comes
  from the trampoline's C# entry). Delegate, interface and hotfix bridges,
  GCOptimize code, the manifest and the LuaCATS definitions do not change.
  What it saves and costs is in [Presets](../Assets/XLua/Doc/Configure_EN.md#presets); it is
  225 to 250 KB smaller than Generate Code's GCM (`build/SIZE.md`, October 2026). Before, the generator ignored
  the define and the migration tool listed it as not converted; it now lists
  it under "check by hand". New warning `XLSG013`: the define of an assembly
  differs from the one xLua was compiled with (a define set for one assembly
  only, or a precompiled xLua); the wrappers then follow xLua's mode, the
  only one that compiles. Since 2026-10-19 the minimal preset selects the mode
  too: `XLUA_PRESET_MINIMAL` counts as `GEN_CODE_MINIMIZE` for xLua and for the
  generator unless `XLUA_NO_GCM` is defined ([Presets](#presets)), and
  `XLSG013` follows the same rule.

In Unity it needs the
asmdef layout above (the default): next to `XLua.asmdef` it runs only in the
assemblies that reference xLua. Configuration lists
(`[LuaCallCSharp] static List<Type> ...`) are not read by it (info
`XLSG011`); the migration tool converts them (next section).

## Converting configuration lists

**XLua > Migrate Configuration to Attributes** (and `XLuaGenerate --migrate`
outside Unity) is new: it evaluates the configuration lists as "Generate Code"
does, computed lists and `Func<MemberInfo, bool>` filters included, and writes
the same configuration as `[assembly: ...]` attributes, which the source
generator reads, one `XLuaConfig.cs` per assembly, plus a report of what was
converted, what has no attribute form and what to check. It changes nothing
else. Since Generate Code was removed (M11) the lists bind nothing: delete them
after the conversion ([Generate Code removed](#generate-code-removed)).
See [Converting configuration lists](../Assets/XLua/Doc/Migrating_Configuration.md).

- **Where:** a project's own types in the assembly that defines them; engine,
  .NET and package types in an `XLuaBindings` asmdef that the tool creates
  (or in Assembly-CSharp when xLua compiles into it, after XLua > Project
  Layout > Use Assembly-CSharp); hotfix types in their own assembly.
- **Not converted:** `[GenCodeMenu]` custom generators and their templates
  (removed in M11), `GENERIC_SHARING`, and types without a `typeof` spelling;
  the report lists them. `[GenPath]` is listed under "check by hand": since M11
  it only places the hotfix id maps. `GEN_CODE_MINIMIZE` is listed under "check by hand": the
  source generator follows the define.
- **Snapshots:** computed lists and filters are written as they evaluated when
  the tool ran, with the Editor's defines; run the tool again after changing
  them, adding assemblies or upgrading Unity.
- **One type per attribute** by default, so that a diff shows one line per
  configured type. **XLua > Migrate Configuration to Attributes (Grouped)**
  (`ConfigMigrationMenu.MigrateGrouped`) and `XLuaGenerate --migrate --group`
  instead write the types of a list that share an attribute, flags and
  namespace into one attribute, one `typeof` per line (2026-10-18).
- **Without asmdefs** (xLua in Assembly-CSharp), the menu took
  Assembly-CSharp for xLua's own assembly until 2026-10-28: it copied the
  `[LuaCallCSharp]`, `[CSharpCallLua]` and `[GCOptimize]` attributes on the
  project's types into `Assets/XLuaConfig/XLuaConfig.cs`, where the source
  generator already reads them, and reported the types of `[Hotfix]` lists as
  "not one the tool writes into". It now writes the lists of Assembly-CSharp's
  types there and leaves attributes on types alone, as in the asmdef layout.
  Running the menu a second time also no longer stops with "was not rewritten
  because it was converted from [...] on the types of ..., which no longer
  exists" for a file converted from the attributes of a precompiled DLL. A
  file the old menu wrote is kept as it is (it names lists that are gone);
  delete it and run the menu again to drop the copied attributes.
- **xLua's examples** carry their converted configuration in
  `Assets/XLua/Examples/XLuaConfig.cs`; their lists are gone (M11). The tool leaves
  lists that such a file already converts out of its own output.
- **`XLuaGenerate`** (all modes) now answers `Assembly.Load` of an assembly
  given on its command line with the loaded one, instead of a second copy from
  the search paths, and loads what the given assemblies reference before it
  reads the configuration, as the Editor has every assembly loaded. A list that
  loads `Assembly-CSharp` by name, as `ExampleConfig.cs` shows, therefore gets
  the same types Generate Code reads, and lists computed from
  `AppDomain.CurrentDomain.GetAssemblies()` see the same assemblies each time.
  New `XLuaGenerate --hotfix-assemblies <assemblies...>` (Generate Code's
  mode) counts the `[Hotfix]` lists of the given assemblies, as the Editor
  does with `HOTFIX_ENABLE`, so their signatures get hotfix bridges; without
  it XLuaGenerate ignores `[Hotfix]` lists, as before. (Both went with the
  wrapper mode in M11.)

## Obfuscation (name table and obfuz)

Generated bindings, from "Generate Code" and from the source generator,
record each configured type's original name next to `typeof`. Since source
generator milestone M8 the runtime looks types up through that table, so a
type an obfuscator renamed after compilation keeps working from Lua under its
original name. See [source-generator.md](design/source-generator.md#m8-as-implemented-2026-10-18)
and [obfuscators.md](research/obfuscators.md).

- **Type lookups:** `CS.A.B`, `xlua.import_type`, `xlua.import_generic_type`
  (also for the generic definition of a configured closed type), the type's
  place under `CS` and the registry key of its object metatable use the name
  table entry, then the current name as before for types without one.
  Without generated bindings nothing changes. With them:
  - a bound type is found without searching every assembly. When two
    assemblies define a type of the same full name and one of them is bound,
    `CS.A.B` gives the bound one (before: the first assembly in load order);
  - the metatable key of a bound generic type is `Type.ToString()`
    (``System.Collections.Generic.List`1[System.Int32]``) instead of the
    assembly-qualified `Type.FullName`. Other types keep `FullName`, which is
    the same string. Only code that indexes `debug.getregistry()` by such a
    key sees the difference.
- **New `xlua.typename(t)`:** the name Lua knows a type by (a class table, a
  `System.Type` or a type name): the original name from the table, or
  `Type.ToString()`. `xlua.util`'s `auto_id_map` uses it to find a type in
  the IntKey `hotfix_id_map`, which the injector writes with original names.
- **`[Obfuscation(Exclude = true)]`** (`System.Reflection.ObfuscationAttribute`)
  is now on the injected `__Hotfix` fields and the `__XLUA_GEN.__XLUA_GEN_FLAG`
  type (hotfix), and on the source generator's `Bindings.Register`, for
  obfuscators that read it and run after the injector (Obfuscar, ConfuserEx,
  GuardingPear, Beebyte). Its default `StripAfterObfuscation` lets them remove
  it.
- **obfuz** (4.0.0) does not read that attribute; it reads rule files. With
  the source generator, each assembly carries an obfuz rule fragment
  (`XLua.ObfuzRules.g.cs`, Editor builds only). **XLua > Obfuscation > Write
  obfuz Rule File** writes `Assets/Obfuz/xlua-ng-rules.xml` for the
  assemblies obfuz obfuscates; add that file once to obfuz's settings
  (Symbol Obfuscation > Rule Files). While obfuz lists it, xLua rewrites it
  before each build; while obfuz is enabled and does not list it, builds log
  a warning. It keeps the names of `[ReflectionUse]` types and their members,
  `[DoNotGen]` and fallback members with their types, the value names of
  `[LuaCallCSharp]` enums with more than 20 values, everything in the `XLua`
  namespaces when xLua's code is in an obfuscated assembly and, with
  `HOTFIX_ENABLE`, the `__Hotfix` fields. With `HOTFIX_ENABLE` a build also
  warns when obfuz runs before the injector (keep obfuz's default order,
  10000).
- **Defines changed in the build launch fail the build (2026-10-29):** a
  player build whose scripting defines differ from the ones the Editor's
  scripts were compiled with, in `XLUA_PRESET_MINIMAL`, `HOTFIX_ENABLE`,
  `XLUA_REFLECTION`, `XLUA_NO_REFLECTION`, `GEN_CODE_MINIMIZE` or
  `XLUA_NO_GCM`, fails with `xLua: this player build's scripting defines
  differ from the ones the Editor's scripts were compiled with: ...`. This
  happens when a build script calls `PlayerSettings.SetScriptingDefineSymbols`
  and `BuildPipeline.BuildPlayer` in the same launch, builds for a target
  whose Player Settings differ from the active target's, or passes one of
  these defines in `BuildPlayerOptions.extraScriptingDefines`. Before, such a
  build took link.xml, the obfuz rules, the bindings check and the hotfix
  injection from the Editor's scripts, compiled for the old defines: a
  legacy player built right after switching from minimal lost the private
  members Lua reaches, which then read as `nil` on the device. Set the
  defines in one Editor launch and build in the next (with `-buildTarget`
  for another platform), or in the Editor build after the recompilation.
  Put these defines in the Player Settings, not in `extraScriptingDefines`.
  Other defines, `csc.rsp` and asmdef version defines are not compared
  (`BuildDefinesCheck.cs`; docs/design/source-generator.md, "Defines set in
  the build launch").
- **obfuz and the types link.xml keeps whole (2026-10-29):** the rule file
  also keeps the names of the `[LuaCallCSharp]` types that the generated
  link.xml keeps whole (legacy, and minimal with `HOTFIX_ENABLE`), but not
  their members' names. Before, obfuz renamed those types. The generated
  link.xml reaches UnityLinker after obfuz ran and names types by their
  original names, so its `preserve="all"` entries named types that no
  longer existed, and the members that only reflection reaches were
  stripped anyway. With obfuz, a legacy project now renames none of its
  `[LuaCallCSharp]` types; their members are still renamed.
- **Still reached by the current name** (keep these names, with the
  obfuscator's own exclusions, or configure the type):
  - types without any configuration attribute: add `[ReflectionUse]` (or
    another configuration attribute) to put them into the table;
  - members Lua reaches through reflection: members of unconfigured or
    `[ReflectionUse]` types, `[DoNotGen]` and fallback members, enum value
    names of enums with more than 20 values, generic methods that
    `xlua.get_generic_method` names, and everything that
    `xlua.private_accessible` or a hotfix patch accesses by name. With a tool
    that reads `[Obfuscation]`, mark them yourself; the generator cannot add
    attributes to members you declare;
  - the names `tostring` shows, such as an enum value's `ToString()`;
  - with "Generate Code", xLua's generated classes (`XLua.CSObjectWrap`):
    exclude the `XLua` namespaces, as the obfuz rule file does.

## XLua.Core and LuaScript

Since 2026-10-18 (milestone 6 of [core-luascript.md](design/core-luascript.md#85-milestone-6-as-implemented-2026-10-18)),
part of the runtime is a second folder, `Assets/XLua/Core`, the `XLua.Core`
assembly of the asmdef layout (the default since 2026-10-18) and the package.
Without the asmdefs it compiles into Assembly-CSharp with the rest.

- **Copy `Assets/XLua/Core` too.** It holds `LuaDLL.cs`, `LuaOptions.cs`,
  `LuaException.cs` and `LuaWatchdog.cs` (moved from `Assets/XLua/Src`, same
  GUIDs), `Editor/PluginVariants.cs` (moved from `Src/Editor`), and new
  files. When updating a project, delete the old copies in
  `Assets/XLua/Src`, or the types are defined twice. `LuaTypes`,
  `LuaGCOptions`, `LuaThreadStatus` and `MonoPInvokeCallbackAttribute` moved
  from `ObjectTranslator.cs` to `Core/LuaTypes.cs`, with the same names.
- **`XLua.LuaDLL.Lua` holds only the Lua C API and the core layer** (owner
  decision 1): the functions every native library defines, such as
  `lua_gettop`, `lua_pushnumber`, `luaL_ref`, `lua_tostring`, and the
  `xlua_core_*` functions. The imports of the bridge (`xlua.c` and
  `i64lib.c`: `xlua_pushinteger`, `lua_pushstring`, `xlua_getglobal`,
  `lua_pcall`, `lua_insert`, `lua_tonumber`, `luaL_error`, `lua_pushint64`,
  `xlua_pushcsobj`, the struct packers, `StackToString` ...) moved to the new
  class `XLua.LuaDLL.Bridge`, which derives from `Lua`, so `Bridge` reaches
  both. **Code that calls bridge functions through `XLua.LuaDLL.Lua`
  (usually `using LuaAPI = XLua.LuaDLL.Lua;`) no longer compiles: change
  the alias to `XLua.LuaDLL.Bridge`.** Reflection that looks a bridge method up on
  `typeof(LuaDLL.Lua)` must use `Bridge`, and lookups on `Bridge` of the C
  API need `BindingFlags.FlattenHierarchy`.
- **The asmdef layout** (above) has two more asmdefs:
  `Assets/XLua/Core/XLua.Core.asmdef` and
  `Assets/XLua/Core/Editor/XLua.Core.Editor.asmdef`. `XLua.asmdef`
  references `XLua.Core`, and `XLua.Editor.asmdef` references both. `XLua.Core` grants `XLua` its
  internal members (`InternalsVisibleTo`). The UPM package has them in its
  `Core` folder.
- **Your asmdefs that use the source generator reference `XLua.Core` too**
  (asmdef and package layouts): `"references": ["XLua", "XLua.Core"]`. The
  generated wrappers name `XLua.LuaDLL.Bridge` (whose base class `Lua` is in
  `XLua.Core`), `lua_CSFunction`, `MonoPInvokeCallbackAttribute` and
  `LuaTypes`, and Unity does not pass `XLua`'s references on to an asmdef
  that references it. An asmdef with `"references": ["XLua"]` only gets
  error `XLSG012`, which names the asmdef and the line to add, and no
  bindings (before 2026-10-18 it got a CS0234 for every wrapper method).
  XLua > Migrate Configuration to Attributes adds `XLua.Core` to the
  `XLuaBindings.asmdef` it writes. Assemblies without an asmdef
  (Assembly-CSharp and the firstpass assemblies) reference every
  auto-referenced asmdef already. The reference stays mandatory (owner,
  2026-10-18): generated code that compiles against `XLua` alone was built
  and measured (+6.8 KB APK, +17.7 KB `libil2cpp.so` at Minimal stripping)
  and not taken
  ([source-generator.md](design/source-generator.md#generated-code-without-xluacore-measured-not-taken)).
- **`LuaScript`** (sandboxed Lua 5.4 and 5.5 without the C# bridge:
  `Load`, `Call`, limits, `require` through `ModuleResolver`, since
  milestone 7 `Register` of C# functions, since milestone 8 table and
  function handles, and since milestone 9 coroutines driven from C#) compiles only with the scripting
  define `XLUA_LUASCRIPT` (next to the bridge) or `XLUA_CORE_ONLY` (core
  only). It needs a native library with the sandbox: the `core` preset's
  (`XLUA_PRESET=core XLUA_VARIANT=core build/make_android_lua55.sh`, the core
  plugin variant), or a legacy or minimal library built with
  `XLUA_LUASCRIPT=ON`. On another library its constructor throws
  `NotSupportedException` (on iOS and WebGL the player does not link). The
  WebGL plugin source has no sandbox yet.
- **The `buffer` library** (milestone 10, 2026-10-18): `LuaLibs.Buffer`
  opens it for a `LuaScript` (it is not in `LuaLibs.Safe` or the default), and
  `LuaBufferRef` (`LuaScript.NewBuffer`, buffer results and arguments) reads
  and writes its bytes from C#. Before, `LuaLibs.Buffer` threw
  `NotSupportedException`; it still does on a native library built without
  CMake `XLUA_BUFFER` (on in the core preset, off in legacy and minimal). The
  functions have Luau's names, with Lua's integer rule: a fraction is refused
  where Luau truncates. A `LuaEnv` still ignores the bit. Since 2026-10-18
  the table also has `isbuffer(v)` and the 64-bit `readi64`/`writei64`,
  which Luau does not have; `pairs(buffer)` lists 27 functions.
- **`LuaOptions.AllowInterrupt`** (2026-10-18): null by default, which keeps
  each API's behaviour (`LuaScript.Interrupt()` stops a call also without
  limits; `LuaEnv.Interrupt()` only with one). `false` makes a `LuaScript`
  call without limits skip the entry protocol (about 6 ns per call and 1 ns
  per C# function called from Lua) and `Interrupt()` then reaches only calls
  with a limit; `true` lets `LuaEnv.Interrupt()` stop calls without limits
  (`NotSupportedException` on Lua 5.3 and LuaJIT).
- **`XLUA_CORE_ONLY`** leaves out `XLua` and `XLua.Editor` in the asmdef
  layout and the package (their define constraints); without the asmdefs
  (Use Assembly-CSharp), delete `Assets/XLua/Src` for a core-only project.
- **New API, no change for existing code:** `LuaException.LuaStackTrace`
  (null for `LuaEnv`'s errors, which keep the traceback in the message, and
  added to `ToString` when set); `LuaLimit.Memory`, added after the existing
  values; `LuaOptions.CheckThread` and `LuaOptions.ScriptDefaults` for
  LuaScript, which also reads `LuaOptions.Libraries` ([above](#luaoptionslibraries);
  for a LuaScript `Default` is `LuaLibs.Safe`, and io, os, debug, package,
  bit, jit and ffi are refused).
- **Native:** `xlua_core_run` is replaced by `xlua_core_call` (typed
  arguments and results, one call per load or function call), and the core
  ABI version is 3: a `LuaEnv(LuaOptions)` or `LuaScript` on a library from
  before throws `InvalidProgramException` ("wrong core version"). The core
  preset's managed export list (`build/xlua_core_exports.txt`) has 19
  functions; the Lua C API functions that only the bridge imports are not
  exported from a core library.
- **Core ABI version 4** (milestone 7, `LuaScript.Register`): the new
  exports `xlua_core_set_dispatcher` and `xlua_core_register` (23 in the core
  list with milestone 10's buffer exports), the host function frame
  `xlua_core_frame`, and an out field `flags` at the end of
  `xlua_core_call_t`. A `LuaEnv(LuaOptions)` or `LuaScript` on a
  library built before throws `InvalidProgramException` ("wrong core
  version"): rebuild the native library with the C# sources. Native code
  that fills `xlua_core_call_t` itself must add the field.
- **Handles, core ABI version 5** (milestone 8, 2026-10-18): `LuaTableRef`,
  `LuaFunctionRef`, `LuaKey`, `Pairs`/`IPairs`, `Globals`, `NewEnvironment`,
  `NewTable`, `Compile`, the environment overloads of `Load` and `Register`,
  `LuaCall.GetTable`/`GetFunction`/`GetBuffer` and
  `LuaRuntimeException.ErrorValue`. What changes for code written against
  milestones 6 and 7:
  - a table or function result of `Call<LuaValue>` or `Load<LuaValue>`, or in a
    results span, is now an owning handle: dispose it (`LuaValue.Dispose`, new) or it lives
    until the script is disposed (`LuaScript.LiveHandles` counts it); before, it
    carried only its type;
  - `LuaCall.Get(i)` of a table, function or buffer argument is a borrowed
    handle, valid until the host function returns;
  - a `LuaValue` of a table or function can be passed back as an argument or
    returned from a host function; one without a handle still cannot;
  - `LuaBufferRef` equality compares the buffers in native code (the same
    result as before);
  - **native:** `xlua_core_handle` (one export for every handle operation)
    replaces `xlua_core_newenv`, `xlua_core_newbuffer` and `xlua_core_tobuffer`
    (21 core exports); `xlua_core_unref` releases any table, function or
    userdata reference, and an environment handle is any table handle, so a
    registry reference to a table is no longer refused as an environment;
    `XLUA_CALL_REF` and `XLUA_CALL_COMPILE` work; table and function results
    of `xlua_core_call` carry owning handles in `u.i`, and a table or function
    error value one in `error_ref` (`XLUA_CALLF_ERROR_TABLE`, `_FUNC`). The
    version check of `LuaEnv(LuaOptions)` and `LuaScript` throws
    `InvalidProgramException` for a library built before.
- **Stops on time, and `Interrupt()` without limits** (2026-10-18): with an
  `InstructionLimit` set, `TimeLimit` and `Interrupt()` could stop a call up
  to about five seconds late; they now stop it within a few milliseconds, in
  `LuaScript` and in `LuaEnv(LuaOptions)`. `LuaScript.Interrupt()` now stops
  a running call also when the script has no instruction or time limit
  (before, it did nothing); `LuaEnv.Interrupt()` still needs a limit, as
  documented. **Native:** the `xlua_core_set_limits` flag
  `XLUA_LIMITS_INTERRUPT` (4), which `LuaScript` sets on every state, makes
  every outermost call interruptible (about 6 ns per `xlua_core_call` on a
  macOS arm64 host); the instruction budget is handed to threads in slices
  of 2^20 instead of 2^30 instructions (the count is unchanged), and a stop
  armed from another thread also uses Lua's line hook. See
  [core-stop-latency.md](research/core-stop-latency.md).
- **A stopped call never returns normally; LuaEnv's callbacks from
  coroutines are limited** (2026-10-18, a second change):
  - A call whose limit tripped, or which an `Interrupt()` reached, now
    fails also when its body had already finished. Before, it could return
    normally: `return pcall(f)` where `f` hit the instruction limit, a stop
    set after the call's last instruction, an `Interrupt()` while `LuaScript`
    compiled a chunk without running it.
  - `LuaEnv(LuaOptions)`: `DoString` and `LoadString` throw
    `LuaInterruptedException` or `LuaTimeLimitException` when `Interrupt()`
    or the time limit comes while they compile. Before, the stop was dropped
    and the chunk ran without it.
  - `LuaEnv(LuaOptions)`: a `LuaFunction` or delegate called from a C#
    function while a Lua coroutine runs is now under the environment's
    limits and `Interrupt()`. Before, nothing stopped it and its
    instructions were not counted.

  `Interrupt()` before a call begins still does nothing. See
  [core-stop-latency.md](research/core-stop-latency.md#missed-stops-under-load-2026-10-18-second-investigation).
- **Coroutines, core ABI version 6** (milestone 9, 2026-10-18):
  `LuaScript.Start`, `LuaCoroutine` (`Resume`, `Status`, `co[i]`, `Close`,
  `Retain`), the drivers `Run` (IEnumerator), `RunAsync` (Task) and, on Unity
  2023.1 and later, `RunAwaitable`, with `LuaReply`; the scripting define
  `XLUA_NO_COROUTINE_DRIVERS` leaves the drivers out. What changes for code
  written against milestone 8:
  - a coroutine (`coroutine.create`, `coroutine.running()`) that reaches C#
    is a handle: `LuaType.Coroutine` (new, 9; before such a value was
    `LuaType.Other`) with `LuaValue.AsCoroutine()`. As a result of
    `Call<LuaValue>` or in a results span it is owning: dispose it, or it
    counts in `LiveHandles` until the script is disposed. It can be passed
    back to Lua, which threw `ArgumentException` before;
  - `LuaCall.ArgType(i)` of a coroutine argument is `Coroutine` (was
    `Other`), and `LuaCall.Get(i)` gives a borrowed handle;
  - **native:** `XLUA_T_THREAD` (9) values carry an owning handle in `u.i`
    and the coroutine's status (`XLUA_CO_*`) in `len`, where they were
    `XLUA_T_OTHER` without a handle; `xlua_core_call` takes the kinds
    `XLUA_CALL_RESUME`, `XLUA_CALL_CLOSE` and the flag `XLUA_CALL_START`
    (with `XLUA_CALL_GLOBAL` or `_REF`; the new coroutine's handle comes back
    in `fn`), returns `XLUA_YIELD` for a step that yielded, and sets
    `XLUA_CALLF_DEAD`; `xlua_core_unref` releases coroutine handles. No
    export was added. The version check of `LuaEnv(LuaOptions)` and
    `LuaScript` throws `InvalidProgramException` for a library built before.
- **Table loops under the C budget, and handle errors under `xpcall`**
  (security fixes, 2026-10-18;
  [core-luascript.md](design/core-luascript.md), section 8.12):
  - with an instruction limit, `table.insert`, `table.remove`,
    `table.concat` and `table.sort` now count one instruction per element
    step towards `InstructionLimit`, as `table.move` and patterns already
    did, so a script that sorts large tables under a tight limit may stop
    earlier. Without a limit nothing changes. This applies to
    `LuaEnv(LuaOptions)` with a limit as well;
  - a table operation from C# that fails inside a host function (a nil or
    NaN key) no longer runs the message handler of a `xpcall` in the
    script: the C# exception is all that happens, as for any other caller.
- **A host function's type error for an argument the call did not pass**
  (fix, 2026-10-28): `LuaCall.GetLong(30)` and the other getters on a call
  with fewer arguments failed Lua's API check ("unacceptable index") in a
  library built with `XLUA_APICHECK` once the argument number passed the
  frame's 20 spare slots; the error is raised without reading the
  argument. The message stays "bad argument #31 to 'f' (number expected,
  got no value)". A frame with a type error for argument 0 or below, which
  `LuaCall` does not produce, gets the same message instead of reading an
  invalid stack index.
- **A coroutine error whose `__tostring` raises, and the exports on a full
  stack** (fixes, 2026-10-28):
  - `LuaScript.Start` and `LuaCoroutine.Resume` for a coroutine that fails
    with an error object whose `__tostring` raises threw
    `LuaRuntimeException` with "unknown error (status 2)", no
    `LuaStackTrace` and no `ErrorValue`. They now throw it with "(error
    object is a table value)", the text a call gives for an error object
    without a usable `__tostring`, with the coroutine's traceback and the
    error object as `ErrorValue`. A memory error or a stop inside that
    `__tostring` throws as it does in a call. Calls (`Load`, `Call`) do the
    same since the next entry.
  - A call (`Load`, `Call`, `LuaFunctionRef.Call`) that fails with an error
    object whose `__tostring` raises (owner decision Q54, 2026-10-28) threw
    `LuaRuntimeException` for what `__tostring` raised instead: for a table,
    "(error object is a table value)" with that table as `ErrorValue`; for a
    string, that message ("chunk:1: again"), also as `ErrorValue`, with the
    traceback of `__tostring`. It now keeps the error object itself as `ErrorValue`, with
    "(error object is a table value)" and the traceback of where it was
    raised, as a coroutine does. A memory error or a stop inside that
    `__tostring` throws as before. **native:** `xlua_core_call` gives the
    same through `error`, `traceback` and `error_ref`.
  - **native:** `xlua_core_call`, `xlua_core_handle`, `xlua_core_register`,
    `xlua_core_set_require` and `xlua_core_unref` pushed a value before they
    checked the stack, so a C host whose stack was exactly full failed Lua's
    API check (an abort in an `XLUA_APICHECK` build). They now check first:
    `xlua_core_call` returns `XLUA_ERRSTACK` with "stack overflow", the next
    three `XLUA_ERRMEM`, and `xlua_core_unref` returns 0 and keeps the
    handle. `LuaScript` never fills the stack; no ABI change.
- **The first instruction or time limit of a state that is out of memory**
  (fix, 2026-10-28): the first `xlua_core_set_limits` of a state creates
  the stop messages ("instruction limit exceeded" and the others). It
  allocated them outside a protected call and with no stack check, so when
  the memory limit refused the allocation (a `MemoryLimit` already used up,
  also before any call) Lua panicked and the process aborted, and a C host
  whose stack was exactly full failed Lua's API check. What can be seen:
  - `LuaScript`'s `InstructionLimit` and `TimeLimit` setters and its
    constructor (with limits, or with `AllowInterrupt`) throw
    `LuaMemoryLimitException` there, and `LuaEnv`'s setters and constructor
    with `LuaOptions` throw `OutOfMemoryException`; the limits stay as they
    were, and a later call with room succeeds;
  - **native:** `xlua_core_set_limits` returns `XLUA_ERRMEM` (4) then,
    besides 1 and 0, and pushes nothing. Later calls create nothing, so
    they never fail. No ABI change.
- **Smaller core-only players** (2026-10-18,
  [core-luascript.md](design/core-luascript.md) section 8.15): the same
  `LuaScript` API in less IL2CPP code. What can be seen:
  - with `XLUA_CORE_ONLY`, `XLua.LuaDLL.Lua` in `XLua.Core` has only the
    imports `LuaScript` uses (`xlua_core_*` and `lua_gc`); the Lua C API
    functions that only the bridge calls (`lua_pushnumber`, `luaL_ref`,
    `lua_tostring` ...) and `xlua_core_newstate` are left out. A core
    library does not export them, so a call threw `EntryPointNotFoundException`
    before. In the Assets layout a project with `XLUA_CORE_ONLY` that still
    has `Assets/XLua/Src` no longer compiles: delete `Src`, as above;
  - the new scripting define `XLUA_NO_LUASCRIPT_EXTRAS` leaves out
    `LuaTableRef.ToDictionary`, `LuaTableRef.IPairs`, the tuple calls
    `Call<T1, T2>` and `Call<T1, T2, T3>` of `LuaScript` and `LuaFunctionRef`,
    and the `Register` shorthands with three and four arguments. Without it
    nothing changes;
  - `LuaCoroutine.RunAsync` and `RunAwaitable` are no longer `async`
    methods; the task or `Awaitable` completes as before (cancelled for an
    `OperationCanceledException`, faulted for other errors). Their state is a
    little larger: `Start` and `Dispose` of a coroutine allocate 256 to 280
    bytes (were 184 to 192), a run of ten yields with `Run` 280 to 304 (168
    to 176) and with `RunAsync` and handlers that finish at once 392 to 436
    (104 to 138). Calls, resumes and table access still allocate nothing.

## Planned changes

What is decided and not done yet is in [the backlog](design/backlog.md) and in the
[roadmap](../ROADMAP.md).
