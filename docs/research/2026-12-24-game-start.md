# What a phone pays when a game starts

Date: 2026-12-24. Tree: `batch/2026-12-24-e` c1ab8a31, Lua 5.5.1. A survey; improvements 2 and 3 were tried in a prototype
([patch](2026-12-24-game-start.patch)). Since then all three are done: [last section](#afterwards-the-three-improvements).

**How it was measured [C]:** [Test/GameStart](../../Test/GameStart/README.md), compiled by Unity 6000.0.85f1's own linker, il2cpp
and libil2cpp as a console program on Linux x64, without the engine. Every step runs in a process of its own. **No phone, no ARM
and no Unity player was measured**: how much slower a phone is, is unknown [U]; the order of the steps and the memory should
carry over [U].

## The answer

- A game with generated code and Lua source pays about **15 ms**: 7.7 ms for xLua itself before any game code, 1.6 ms for 50
  types, 5.2 ms to compile 204 KB of Lua, 0.8 ms to run it.
- **The most expensive single step is reflection**: 50 types without `[LuaCallCSharp]` cost 13.5 ms and 1.7 MB of managed memory
  that stays, against 1.6 ms and 20 KB with generated code. Where everything is generated, it is compiling the Lua source
  (5.2 ms), about the same as `new LuaEnv` (5.0 ms).
- First calls are not a problem: under 10 us once a delegate is there, 0.08 to 0.15 ms to get one.

## The steps

Median of three sessions with 18 processes each (9 of the base, 9 of its copy). Lua KB is part of native KB.

| Step, first time in the process | Time, ms | Allocated, KB | Kept, KB | Native, KB | Lua, KB |
|---|---:|---:|---:|---:|---:|
| bindings register themselves (xLua's own and the game's) | 2.7 | - | - | - | - |
| `new LuaEnv` | 5.0 | 172 | 152 | 1,312 | 52 |
| a second `LuaEnv` in the same process | 0.7 | 48 | 28 | 64 | - |
| 50 types reached, generated code | 1.35 | 168 | 12 | 193 | 157 |
| 50 types reached, reflection | 13.0 | 3,440 | 1,756 | 845 | 177 |
| first use of the 50 types, generated code | 0.24 | 12 | 8 | 4 | 2 |
| first use of the 50 types, reflection | 0.42 | 8 | 4 | 3 | 2 |
| 204 KB of source loaded | 5.2 | 0 | 0 | 670 | 538 |
| the same from bytecode | 0.46 | 0 | 0 | 491 | 457 |
| the same from stripped bytecode | 0.37 | 0 | 0 | 408 | 388 |
| the chunk run (it makes classes and tables), after source | 0.80 | 0 | 0 | 260 | 230 |
| the same, after bytecode | 0.93 | 0 | 0 | 209 | 172 |
| `Global.Get` of a first delegate, of a second type | 0.15, 0.08 | 0 | 0 | 64, 0 | 0 |
| first call of each | 0.005, 0.008 | 0 | 0 | 0 | 0 |
| second `DoString` (the first defined the functions above), first `print` | 0.025, 0.064 | 0, 4 | 0, 4 | 0, 2 | 0, 1 |

"Allocated" and "kept" are the managed heap (`GC.GetTotalMemory`, in steps of 4 KB; allocated with the collector off). "Native" is
what `malloc` holds more afterwards (`mallinfo2`): Lua's heap and IL2CPP's own tables. The registration runs before the
program and was only timed.

**Noise [C].** The machine is shared and its speed changed by up to 1.3 times between sessions, so compare numbers only within
one table. The medians of base and copy over the three sessions differ by up to
7% for steps above 2 ms and 13% below; in the slowest session once by 39% (types by reflection). Memory repeats, native to a few KB.

### Next to MoonSharp

MoonSharp's survey (`docs/research/2026-12-24-game-start.md` in the fork emindeniz99/moonsharp) has the same Lua
text and the same 50 types. Both programs were run in turn in the same three sessions; medians in ms. MoonSharp was at 737cf37,
which has the improvements of its survey.

| Step | xLua-NG | MoonSharp |
|---|---:|---:|
| bindings registered and `new LuaEnv`; `new Script`, default | 7.7 | 5.2 |
| 50 types, generated: reached or registered, and first use | 1.6 | 3.7 |
| 50 types, reflection: the same | 13.5 | 11.7 |
| 204 KB of source | 5.2 | 32.6 |
| bytecode | 0.46 | 12.8 |
| the chunk run, after source | 0.80 | 1.6 |
| **a start with generated code and source** | **15.3** | **43.3** |
| **a start with generated code and bytecode** | **10.7** | **22.8** |
| memory kept by the loaded source | 0.67 MB native | 12.3 MB managed |

xLua-NG's cost is mostly its own start, which does not grow with the game; MoonSharp's grows with the Lua. The step names are
not equal in detail: xLua makes a type's tables when a script first names it, MoonSharp when C# registers it.

## Where the time goes

Instruction counts from callgrind, inclusive **[C]**; they repeat, times do not.

- **`new LuaEnv`, 23.5 million.** 86% of the first one's time is gone in a second one, so it is IL2CPP setting up classes, generic
  methods and metadata on first touch, not Lua: Lua's own heap is 52 KB of the 1,312 KB. Two parts are xLua's own choice:
  - 4.4 million (19%) for 18 calls of `FullName.StartsWith(name)` in `ObjectTranslator.addAssemblieByName`
    (`Assets/XLua/Src/ObjectTranslator.cs:297`). Without a `StringComparison` this compares by culture, and the first such call
    builds the runtime's collation tables.
  - 5.1 million (22%) in `CreateArrayMetatable`, nearly all for the metatable of `System.Reflection.TypeInfo`, made by reflection
    because a `Type` object is pushed as the array's base. Making it later saves nothing for a real game: the first type that a
    script reaches pushes a `Type` too.
- **The bindings' registration, 2.7 ms before the first scene.** Also metadata on first touch, for the generic
  delegates of xLua's own bindings. It is paid in a game that never makes a `LuaEnv`.
- **50 types by reflection, 102 million.** `ReflectionMembers.make` (`Assets/XLua/Src/Utils.cs:873`) is 82 of them:
  24 million to analyse the parameters of all 600 methods (`OverloadSignature.Prepare`), called or not; 11 million to look for
  overloads in base classes; 8 million for `[BlackList]`; 7 million for 3,350 more `StartsWith` by culture.
- **Loading source, 251 million: all of it is Lua's compiler.** 36% is the lexer, 10% growing arrays; Lua's collector is 2%, so
  stopping it while loading would gain nothing worth having.

## The three cheapest improvements

| | Improvement | Gain measured | Cost |
|---|---|---|---|
| 1 | **Ship bytecode, and say how** | 204 KB: 5.2 to 0.46 ms, 81 KB less Lua memory; stripped 150 KB less, but errors lose their line numbers | No runtime change. A guide page, perhaps an importer option that calls `string.dump` in the build |
| 2 | **Compare names by ordinal, not by culture** | `new LuaEnv` 4.74 to 4.15 ms (-12%), 44 KB managed and 142 KB native less; ordinal is also what is meant | 11 calls get `StringComparison.Ordinal`. 576 of 576 tests pass without generated code; the generator modes were not run |
| 3 | **Analyse a method's parameters when it is first called**, for types by reflection | 50 types reached 12.4 to 8.8 ms, first use 0.40 to 1.16 ms: 2.8 ms and 0.6 MB managed less | About 35 lines in `Utils.cs` and `MethodWarpsCache.cs`; see below |

Measured in one session of 25 rounds, where base and its copy differ by 0.1% for `new LuaEnv` and 0.7% for the 50 types.
2 and 3 together: 4.74 to 4.16 ms, and 12.8 to 9.3 ms for the types with their first use.

**About 1.** The FAQ has two sentences on bytecode and points to a page for Lua 5.3
([compatible_bytecode.md](../../Assets/XLua/Doc/compatible_bytecode.md)); no page shows how to make it for the default Lua 5.5.1.
The header check of 5.5.1 compares the sizes of `int`, `Instruction`, `lua_Integer` and `lua_Number`, not of `size_t` or
pointers (`build/lua-5.5.1/src/lundump.c:380-391`) **[C]**, so one file should serve 64-bit and 32-bit phones; run since then, below. The bytecode must come from the same Lua version, and only from the game itself: Lua does not verify it
([Security](../../Assets/XLua/Doc/Security.md)).

**About 2.** If the game compares strings by culture anyway, the tables are built then, and the time only moves **[U]**. The
calls in `ReflectionMembers.make` are 7% of the instructions of a reflected type.

**About 3.** With the prototype 575 of 576 tests pass without generated code; the generator modes were not run. `CasePrivateOverloadsListedOnce` fails: it reads the private list of
overloads in the wrapper, which is not filled before a call. It would need to call first, and must still find a doubled
overload. What a game would notice: the first call of each reflected method is slower (4 us each here:
0.76 ms for four methods and properties of 50 types), and an error in a default value would come at that call instead of when the type is reached. Games
with generated code gain nothing. Generated code saves four times as much, and
the Editor and Development builds now name the types that have none; so **1 and 2 first**.

**Tried and dropped:** keeping each base class's method list for the process saves 3% of the instructions and nothing that can be
measured in time.

## Not measured

A phone, ARM, 32-bit, a real player and what the engine has already touched when a game starts, stripping above Minimal, Lua
5.3, 5.4 and LuaJIT, hotfix, reading the scripts from storage, many small files in place of one. Before the first registration
the test program looks through all types for `[RuntimeInitializeOnLoadMethod]`, which warms some metadata; the registration may
cost more in a player.

## Afterwards: the three improvements

Branch `perf/game-start`, the same day, from 18559a05. 25 rounds in one session, on the same kind of machine, faster than above:

| Step | Base | Copy of the base | Branch |
|---|---:|---:|---:|
| `new LuaEnv`, ms | 4.30 | 4.18 | 3.72 |
| the same, KB kept, KB native | 152, 1,312 | 152, 1,312 | 108, 1,171 |
| 50 types reached by reflection, ms | 11.49 | 11.53 | 7.79 |
| their first use, ms | 0.34 | 0.34 | 1.00 |
| their later uses, us | 171 | 171 | 174 |
| both, KB kept | 1,760 | 1,760 | 1,260 |
| 50 types with generated code, reached, ms | 1.07 | 1.08 | 1.03 |

`XLua.dll` in the player grows by 512 bytes.

1. **Bytecode:** [Shipping Lua as bytecode](../../Assets/XLua/Doc/Bytecode.md), with a build step. Lua 5.5.1 built with 32 and with 64
   bits makes the same bytes and runs the other's **[C]** (`Test/Native/bytecode_sizes.py`, x86; no ARM phone).
2. **Names by ordinal:** done in the runtime, not in the Editor tools. A type with a method called `U+0640` + `op_...` could not be
   used at all before **[C]**. Turkish changes nothing here: the prefixes are compared with their case. On the way: a type
   with an ordinary method called `op_...` could not be used by reflection either; fixed too.
3. **Late analysis:** done in `MethodWrap` itself. `CasePrivateOverloadsListedOnce` now calls the methods from Lua before it
   counts the overloads. The planted fault `Test/Controls/faults/private-overloads.patch` shows that it still notices a doubled
   overload, and so does `CasePrivateSingleOverloadUnchecked`, which only calls methods.
