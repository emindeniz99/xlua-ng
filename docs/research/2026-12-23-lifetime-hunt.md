# Calls at an unusual time: crashes, leaks and wrong states

Date: 2026-12-23. Base: `main` at f39e2c4. Linux x86-64, Clang 18.1.3 with
AddressSanitizer, UBSan, Lua's internal asserts and its API checks
(`XLUA_APICHECK`), Mono 6.8 and .NET 10. Lua 5.5.1, 5.4.9, 5.3.6 and LuaJIT.
Marks: [C] run and seen, [U] read in the code only.

The question was not whether an operation computes the right value, but what
happens when it runs at an odd moment: inside a `__gc`, a `__close`, a message
handler, a dying coroutine, a `ForEach`, near a limit, next to another thread,
or during `Dispose`.

## What was wrong

Fixed on this branch, worst first. Each has a test that fails without the fix,
except the delegate bridge race. [MIGRATING.md](../MIGRATING.md) has a row for
each.

| Finding [C] | Effect before | Where |
|---|---|---|
| `Dispose` in the action of `LuaTable.ForEach`, or in a loop over `LuaTable.GetKeys` | Heap use after free | every Lua |
| Tables nested deeper than about 18 for a generated `[GCOptimize]` class reader | Writes past the Lua stack: `malloc(): memory corruption` | every Lua |
| A table that contains itself, converted to a class or struct that has a field of its own type | C# stack overflow, the process ends | every Lua |
| A table with very many tables in each other, converted to such a class | the same below 100,000 levels on Mono on Linux; on .NET Framework an error under 200 levels was enough | every Lua |
| C# that fails with the 20 stack slots of a C function in use, as deep in nested tables | The error message goes past the last slot; Lua's API checks abort | every Lua |
| Endless recursion through coroutine, C# and Lua | C stack overflow, the process ends | 5.3 to 5.5 |
| Memory snapshot or leak checker in the reader of `load` | Null pointer read, the process ends | 5.3 to 5.5 |
| A `__gc` that collects while the state closes in the middle of a cycle | `Dispose` never ends | 5.3 |
| `__len` error of a table that a coroutine passes as a list | The main thread's stack is cut or grown | 5.3 to 5.5 |
| C# pushes over `MemoryLimit` outside a call | Lua's panic function; the stack is reset under C# | 5.3 to 5.5 |
| `THREAD_SAFE`: the first `InstructionLimit` or `TimeLimit` of an environment, set while another thread runs a call | Heap use after free | 5.4, 5.5 |
| `THREAD_SAFE`: two threads dispose one object, or one disposes it while another waits to call it | Two objects share one registry reference | every Lua |
| `THREAD_SAFE`: `GetHashCode` without the lock | Breaks another thread's call | every Lua |
| A limit or a hook error during the first use of a type | The type stays without members until `Dispose` | every Lua |
| A table that cannot be pushed, in `Set`, `SetMetaTable`, `SetEnv`, `DoString`, `LoadString` | Values left on the stack each time | every Lua |
| `xlua.util.hotfix_ex` when its function raises an error | The patch is off from then on | every Lua |
| Coroutine made while the profiler runs, resumed after it ended | "attempt to call a nil value" | 5.3 to 5.5 |
| `LuaTable.Get`, or the first use of a type, stopped by a limit | A plain `Exception` or a `TargetInvocationException` instead of a `LuaLimitException` | 5.4, 5.5 |
| `MoveNext` of an `xlua.util.cs_generator` after its end | An error instead of false | every Lua |
| `THREAD_SAFE`: `Dispose` while another thread's call runs | Throws instead of waiting | every Lua |
| Garbage collector frees a delegate bridge between two reads | `NullReferenceException`, 1 in 1,317,000 conversions | every Lua |

## How it was searched

The tools are in
[lifetime-hunt](https://github.com/emindeniz99/xlua-ng/tree/main/docs/research/lifetime-hunt).
`run.sh` builds and runs them.

- **`Life.cs` and `life.lua`** pick random operations of `LuaEnv`, `LuaTable`,
  `LuaFunction`, delegates, interfaces, events, loaders, limits, the memory
  snapshot, the profiler and `xlua.util`, and nest them up to 14 deep through
  about 70 Lua contexts. After each operation the Lua stack of every
  environment must have its old size.
- **`LuaScriptLife.cs`** does the same for `LuaScript`, its handles, host
  functions, coroutines and buffers.
- Smaller programs, not kept: a stop at every single instruction and every
  allocation size of one scenario; finalizer order; threads on one or several
  environments; every bridge entry with a wrong `self` and wrong arguments.

The last runs, under AddressSanitizer and Lua's checks [C]: no crash, no
leaked stack slot and no failed check. The exceptions were read too, and those
of the `LuaEnv` runs with `Interrupt` showed the `TargetInvocationException`
above; 20 of its seeds ran again after that fix. The seeds from 70000 and the
thread runs used the final code, the others an earlier state of the branch. One
`LuaEnv` seed is 60 rounds of up to 40 nested operations.

| Run | Seeds per runtime | Runtimes |
|---|---|---|
| `LuaEnv`, limits, snapshot, profiler, `xlua.util` | 2,300 (30000 to 30799, 62000 to 62999, 70000 to 70499) | 5.5.1, 5.4.9, 5.3.6, LuaJIT |
| `LuaEnv` with `THREAD_SAFE`, limits | 400 (61000 to 61399) | the same four |
| `LuaEnv` with `XLUA_NO_BRIDGE_CHECKS` (release players), limits | 400 (60000 to 60399) | the same four |
| `LuaEnv`, the call comes with 0 to 40 frames of Lua stack left | 100 (40000 to 40099) | the same four |
| `LuaEnv`, another thread calls `Interrupt` all the time | 600 (50000 to 50599) | 5.5.1, 5.4.9 |
| `LuaScript`, limits | 4,300 and 3,000 (1000 to 5299) | 5.5.1 and 5.4.9 |
| `LuaScript`, limits, another thread calls `Interrupt` all the time | 600 (8000 to 8599) | 5.5.1, 5.4.9 |

Four threads with `THREAD_SAFE` or `HOTFIX_ENABLE` on the four runtimes, on one
shared environment, on environments of their own that they make and dispose, or
on both: 60 runs of 15 to 20 seconds, 38 million operations, no error and no
wrong value [C]. Before the lock for the limits two such runs died, one with a
heap use after free and one in an assertion.

Seeds that found something, in the harness as it was then: 1, 37, 209, 377,
427, 552 and 623 (`Dispose` in `ForEach`), 573 (the 5.3 hang), 77 (a type
without members), 10000 (the snapshot in `load`). The operations changed since,
so the same numbers give other sequences now; the unit tests keep the cases.

## What was judged and left

- **LuaJIT: C stack overflow in pure Lua recursion through `string.gsub`** [C].
  LuaJIT counts only C# functions, and `gsub` takes 8 KB of C stack for each
  level. Plain LuaJIT crashes the same way without xLua. Fixed on 2026-12-24,
  with the same crash in nested coroutines and, on a stack of 1 MB, in
  `table.sort`, `load`, `tostring` and `string.format`
  ([LUA_PATCHES.md](../../build/LUA_PATCHES.md)). A stack that is not the
  thread's own still has no check, except a Windows fiber's.
- **LuaJIT: an error in a coroutine that runs inside a debug hook** [C] breaks an
  assumption of LuaJIT itself (assert in `lj_dispatch.c`, "active hook flag
  removed"). The fuzzer leaves hooks out on LuaJIT.
- **C# code that a conversion runs** [U], such as a constructor, a property
  setter or a registered cast function, can still call `Dispose` in the middle
  of `LuaTable.Get`. Refusing it needs a counter around every conversion.
- **A memory snapshot whose object description calls a `ToString` that disposes
  the environment** [C] ends in a `NullReferenceException`. Nothing is read
  from the closed state.
- **IntKey hotfix without generated `HotfixBridges`** [U]: the injected code asks
  for the flag and then reads the bridge. Another thread that removes the patch
  in between gives a `NullReferenceException`. The other modes read once. Fixed
  on 2026-12-24: the injected code checks the bridge it has read. The injector
  skips an assembly it has already injected, so start from newly built ones.
- **`THREAD_SAFE`: `Dispose` of one environment from two threads** [U]: the
  second waits and then throws `ObjectDisposedException`. `MemoryUsed`,
  `MemoryPeak` and the getters of the limits take no lock, so that a thread can
  watch a running call; reading them while another thread disposes the
  environment can read freed memory. Fixed on 2026-12-24: the statistics take
  the lock of `Interrupt`, which no running call holds, and `Dispose` turns
  other threads away before it closes the state.

## A huge `__len`

A table whose `__len` returned a number just below 2^31 was accepted, and the
conversion to `List<T>` read that many elements: 2^26 took 23 seconds. For an
array it first allocated that many elements. No Lua limit stops it, because C#
runs. `#` alone can do the same without `__len`: for a table with `t[1]`,
`t[2]`, `t[4]` and so on up to `t[2^30]`, Lua 5.3, 5.4 and LuaJIT give 2^30.

Since 2026-12-24 a length over 65,536 needs entries: at least half of what is
beyond 65,536, else the conversion raises `InvalidCastException`, "the length
of the table, N, is far larger than the number of its entries". Counting them
costs a pass over the table, so 32 random places are read first, and only a
table with a hole at one of them is counted. A list without holes pays for the
32 reads.
