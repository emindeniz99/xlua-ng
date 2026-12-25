# What grows in a LuaEnv that lives for hours

Date: 2026-12-25. Tree: `main` 13e5988b and the branch `fix/dropped-objects`. Linux x64, .NET 10 and Mono 6.8, reflection and emitted wrappers unless noted.
**No phone was measured; as IL2CPP code only one frame benchmark on Linux ([below](#as-il2cpp-code)).** Marks: [C] confirmed by a run here or read in the code, [U] not confirmed.

## Answer

- **C# objects that a script makes and drops outran the collector of Lua 5.3 to 5.5.** After 2.4 million, one env held a million. Repaired in
  `build/xlua.c`: a handle now weighs 512 bytes more in the collector's pace. [C]
- **Every `xlua.tofunction(m)` and every `xlua.get_generic_method(T, "M")(U)` kept about 1 KB until the env closed.** Repaired: one wrapper per method. [C]
- **Not repaired:** delegates of new Lua functions on LuaJIT, tables that keep their peak size, an env dropped without `Dispose` (all below). [C]
- About 60 other uses are flat: structs, enums, events, casts, errors, coroutines that end, fail, are dropped or closed, modules loaded again, interfaces, and
  two envs one after the other. On 5.5.1, on LuaJIT and with `XLUA_SMALL_BLOCKS`. [C]

## Dropped objects

```lua
for i = 1, 2400000 do local x = O(i) end   -- O: any C# class; LuaEnv.Tick after every 100
```

C# objects held by the env at the end, no full collection, .NET: [C]

| | before | weight 64 | 128 | 256 |
|---|---:|---:|---:|---:|
| Lua 5.5.1 | 1,270,053 | 513,656 | 3,389 | 527 |
| Lua 5.4.9 | 1,369,370 | 1,386 | 463 | 220 |
| Lua 5.3.6 | 1,048,727 | 744,062 | 414,257 | 1,211 |
| LuaJIT 2.1 | 1,746 | - | - | - |

Before, that was 60 to 95 MB of Lua and 170 to 195 MB of C# heap, growing. A full collection freed the objects, and the tables kept 71 MB of C# heap. Why: [C]

1. The memory of an object with `__gc` goes one cycle after its finalizer ran. Lua counts it as live when it sets the pause to the next cycle
   (`setpause` in `lgc.c`), so each cycle starts later than the last one.
2. Lua 5.5 does 2,800 units of work for each 11,200 bytes it allocates, and a finalizer costs ten (`CWUFIN`): one finalizer for each new handle of 40 bytes.

The earlier [soak](2026-12-24-soak.md) did not see it: it samples after full collections, and its scripts make much other garbage.
A struct without `[GCOptimize]` is such an object too and had the same fault. With `[GCOptimize]` it has no `__gc` and is flat before and after.

### Delegates

```lua
o.cb = function() return i end   local f = o.cb   o.cb = nil
```

Such a delegate holds its Lua function until Lua's collector has let the handle go, C#'s has let the delegate go and `Tick` has released the function. With
256 it still grew: 112,281 objects after 1.8 million rounds on 5.5.1. With 512: 1,039, and with a method that returns its delegate 1,040 after 4.8 million
rounds (5.3.6: up to 5,400). That needs C# collections: here `GC.Collect(0)`, of the youngest objects only, once in 500 rounds. .NET alone collects old objects seldom, and then **the number still
climbs slowly on 5.5.1**, here after 3.6 million rounds: 1,907,079 before, 438,921 with 256, 176,002 with 512, and 840,430 on LuaJIT, whose pace is unchanged. [C]
Unity's collector looks at every object each time, so 512 should do there. [U]

**What a game does about it.** `LuaEnv.Tick` alone is not enough: it ran after every 100 rounds in all these runs, and lets go only of what C#'s collector
has found. A scene change should collect on both sides, in this order:

```csharp
luaEnv.FullGc();                    // Lua lets go of the handles
GC.Collect();                       // C# finds the delegates
GC.WaitForPendingFinalizers();
luaEnv.Tick();                      // their Lua functions are released
luaEnv.FullGc();                    // and collected
```

Once in 300,000 rounds, the most objects held at one time in 3.6 million rounds (runs differ a little): [C]

| | 5.5.1 | LuaJIT |
|---|---:|---:|
| the five lines | 107,564, level from the fifth scene on | 213,008, level from the fifth on |
| `GC.Collect()` and `Tick` only | 145,161, level from the sixth on | 260,565, level from the third on |
| nothing | 157,721 and 176,015, climbing slowly | 840,430 and 876,179, climbing |

A script avoids it by keeping the function instead of reading the delegate back.

Without the read back (`o.cb = f`) nothing grows on any version.

## What the weight costs

A script with 75 MB of live tables. A frame makes 50 C# objects (3,000 per second), calls each once, makes 21 small tables or strings and changes 300 old
ones. Generated wrappers, .NET, 100,000 frames, medians of five interleaved processes; the last two columns from one run. [C]

| | Mean, µs | Longest, ms | Lua, MB | Steps over 5 ms | Their sum, ms |
|---|---:|---:|---:|---:|---:|
| 5.5.1, before | 86 | 308 | 371 | 15 | 884 |
| 5.5.1, 256 | 90 | 154 | 156 | | |
| **5.5.1, 512** | 102 | 83 | 108 | 32 | 941 |
| 5.5.1, 1024 | 129 | 53 | 89 | | |
| 5.5.1 generational, before | 96 | 1,367 | 371 | 12 | 1,929 |
| **5.5.1 generational, 512** | 96 | 37 | 89 | 162 | 3,153 |
| 5.4.9, before | 83 | 1,005 | 351 | 14 | 1,876 |
| **5.4.9, 512** | 113 | 109 | 103 | 143 | 2,618 |
| 5.4.9 generational, before | 85 | 1,130 | 298 | 10 | 2,593 |
| **5.4.9 generational, 512** | 94 | 107 | 89 | 164 | 2,881 |

- 0 to 30 µs more per frame are 0.2% of 16.7 ms at most, but up to 36% of what this script takes. The runs of one build differ by 10 to 30%.
- The longest step is 4 to 37 times shorter. In return there are more steps of 5 to 40 ms, about one in 600 frames except for 5.5.1 as it comes, one in 3,000.
  They remain because a cycle finds all the dead objects of its time in one step.
- A script without C# objects is not touched: 637 (with 256) against 720 ns for a round of a table and a string, which is noise.
- An `XLUA_SMALL_BLOCKS` library behaves the same; the pool does not take part in the pace.

How many dead objects wait grows with the heap: about a thousand in a small script, 340,000 with 75 MB of live tables, where before there was no limit. [C]

A weight only while dead objects pile up was not built: the cost does not ask for it.

### As IL2CPP code

A similar script in a program of Unity 6000.0.85f1, Linux x64, incremental collector with 3 ms: 60,000 frames with 50 dropped C# objects each, Lua 5.5.1,
medians of five interleaved runs. "Without" is the same library with a weight of 0. [C]

| | Mean, µs | Median, µs | Longest, ms | Frames over 5 ms | Lua at its peak, MB | C# heap, MB |
|---|---:|---:|---:|---:|---:|---:|
| Without | 61.9 | 46.7 | 62.8 | 18 | 239 | 202 |
| 512 | 72.0 | 44.5 | 46.3 | 33 | 97 | 46 |

The same picture as on .NET: 10 µs more in the mean, a shorter longest frame, and less than half of the Lua memory. C#'s heap shrinks to a quarter.

## What stays

- **Tables keep the size of their peak**: Lua's registry and xLua's cache, C#'s table of objects (32 bytes and more for each place). They are reused, and freed
  with the env.
- **A `LuaEnv` that is dropped without `Dispose` keeps its whole Lua state**, 65 KB and more. `LuaEnv` has no finalizer. [C]
- **`CS.Name` that does not exist** keeps about 180 bytes of Lua for each different name; the same name again costs nothing. [C]

## Tests

`check_dropped_objects` in `Test/Native/native_regression.py`, the part `dropped` of `Test/Soak`, and `CaseMethodFunctionsAreKeptOnce`. Each failed before the change.
Not run: phones, Windows and macOS, LeakSanitizer over a long run.
