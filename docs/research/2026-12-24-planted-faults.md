# Planted faults: do the tests notice when the bridge is broken?

Date: 2026-12-24. Base: `batch/2026-12-24` at 14121b4. Linux x64, Lua 5.5.1, Mono 6.8.0.105, .NET 10.0.13. The
standing controls that came out of it: [Test/Controls](../../Test/Controls/README.md).

201 faults were planted one at a time in a scratch copy, in the C glue of `build/` (not the vendored Lua) and in the C#
side. 11 did not compile. Of the 190 that ran, the fast suites noticed 125 (66%) and slower checks 17 more. The other 48
were read one by one: 27 were holes in the tests, and each now has a test that fails with the fault and passes without
it; 21 make no difference that a test could show. No bug turned up: the code was right each time, and only the test was
missing [C].

## How

- **Hand-made faults**, 76: what a programmer could plausibly do to a guard. A check that is gone, a limit that is not
  set again, a state that is not given back, a sum that overflows.
- **Mechanical faults**, 125 made by a script at random places: a comparison turned round or moved by one, `&&` for
  `||`, a statement removed, a condition negated.
- **First pass**: `native_regression.py` on a legacy library with `XLUA_LUASCRIPT=ON`, then `run_managed.py` on Mono,
  then `run_core.py --bridge` on .NET, up to the first failure. A hang or a crash counts as noticed.
- **Second pass**, for what survived: `core_smoke.c` with the core preset; the same libraries with Lua's API checks and the
  test points; LuaJIT with and without `UINT_ESPECIALLY`, 5.4.9 and 5.3.6 for `i64lib.c`; the source generator's
  three modes and `hotfix_check.py` for C#.

| File | Ran | First pass | Second pass | Holes | No difference |
|---|---:|---:|---:|---:|---:|
| `xlua_core_limits.c` | 40 | 29 | 2 | 3 | 6 |
| `xlua_core_sandbox.c` | 35 | 29 | 3 | 1 | 2 |
| `xlua_core.c` | 27 | 16 | 5 | 5 | 1 |
| `LuaScript.cs` | 21 | 13 |  | 5 | 3 |
| `xlua.c` | 17 | 17 |  |  |  |
| `ObjectTranslator.cs` | 14 | 8 | 1 | 1 | 4 |
| `ObjectCasters.cs` | 9 | 4 | 1 | 3 | 1 |
| `i64lib.c` | 8 | 1 | 4 | 3 |  |
| `LuaCall.cs` | 6 | 4 |  | 2 |  |
| `DelegateBridge.cs` | 5 | 1 | 1 | 2 | 1 |
| `LuaTableRef.cs` | 4 | 1 |  | 2 | 1 |
| `LuaWatchdog.cs` | 2 |  |  |  | 2 |
| `GenericDelegateBridge.cs` | 2 | 2 |  |  |  |
| **All** | **190** | **125** | **17** | **27** | **21** |

## The holes, worst first

| What could break unseen | Test |
|---|---|
| **Limits.** A script catches the instruction limit with `pcall` and runs on for the rest of a slice | `core_sandbox_cases.txt`, "nothing ran after the stop that pcall caught" |
| `__close` run by `coroutine.close`, or by a `coroutine.wrap` that failed, runs without a limit: an endless loop there never ends | `core_sandbox_cases.txt`, two cases "runs a __close under the limit" |
| A limit that passed while a host function ran is not looked at when the function returns | `TestRegisterLimits` |
| Setting `TimeLimit` clears `InstructionLimit`; `TimeSpan.MaxValue` overflows to a short limit; the watchdog keeps polling a script that has no time limit any more | `TestTimeLimit` |
| **Memory.** After a collection from a C# callback the allocator refuses while C# frames are on the stack, and Lua's error jumps over them | `CaseLuaOptionsOverdraft` |
| Each coroutine that calls C# leaves some of its nested C calls with the main thread, until every call fails with "C stack overflow" | `CaseLifetimeRecursionThroughCoroutines` |
| The arguments of a host function beyond the eight that its frame holds are written past the array | `TestRegisterArguments` |
| A stop between the call and its end releases handles past `results_cap`, which are the host's | `core_sandbox_edges` |
| An out of memory error of the host is reported again for later errors of the limit | `TestMemoryLimit` |
| **Hash seed.** On Lua 5.4 a state without `HashSeed` gets the seed 0, which anybody can prepare colliding keys for | `TestHashSeed` |
| **Hotfix.** A patch whose out result is missing or of another type keeps `luaEnvLock`: every other thread waits for ever | `HotfixFixture.cs`, `CheckFailedSessionsGiveTheLockBack` |
| **Overloads.** A struct ties with its interface, a table loses to `object`, a float with an integer value takes the integer type declared first | `CaseOverloadReferenceTypes`, `CaseOverloadNumbers` |
| An object of another class for a `Nullable<S>` field through `xlua.access` gives .NET's error instead of the bridge's | `CaseParityNullableStructArgs` |
| **LuaScript.** Any key equals any other of its script; an unregistered function stays in memory; `ToString` of no pair throws; -2^63 has no `AsLong`; `Register` with three arguments and a result refuses every function | `TestKeys`, `TestRegisterUnregister`, `TestTablePairs`, `TestLuaValueConversions`, `TestRegisterTypedShorthands` |
| **LuaJIT's int64.** 2^63 from `^` wraps, an unsigned value is less than itself, the push functions with checks lose the unsigned kind | `luajit_int64`, `luajit_int64_header` |

## The code that came after

The same day, on `batch/2026-12-24-c` at 4271c7c0: 47 hand-made faults in what was new since the survey, mostly the
native calls that take or give several values at once and the bindings of assemblies that load late. The judges were
`core_smoke`, `native_regression.py` on both libraries, `run_managed.py` with the source generator and its fallback,
`run_core.py --bridge` and `bridge_regression.py`; they noticed 33. AddressSanitizer notices one more, a read past a
short userdata, and `source_gen_edges.py` one, late assemblies that nobody looks at. 3 were holes, with tests now:

| What could break unseen | Test |
|---|---|
| C# copies the floats of a struct without a native call: past the end of a smaller struct, or into a userdata that is none | `CaseCheckStructAccessorsForeign` |
| With the bridge checks on, a method that takes a number accepts a forged userdata as self | `CaseCheckObjectsForeignSelf` |

The other 9 make no difference here: a registration that runs twice, an odd offset on a CPU that allows it. Two of them
are races that no test makes: an assembly that loads while the assemblies are looked at, and a thread at the address of
an environment that is just closing.

## Survivors that are no holes

- **Same result by construction** [C]: the budget and the deadline off by one in a comparison (one instruction or one
  nanosecond), a count of 0 that no caller arms, the deadline that every call sets again, indices left on a stack that
  the return throws away, a type field that C does not read, by-ref types that every caller has unwrapped, borrowed
  handles released at the end of a nested call instead of the outermost one.
- **A tolerance**: `LuaWatchdog` wakes at least every 20 ms, so a wrong entry in its table of limits delays a stop by
  that much at most. The tests allow 250 ms.
- **Restored elsewhere** [C]: the error reserve that `errorfunc` leaves on is taken back by the protected entry around it.
- **Not reached**: more than 134 million values in one call; a memory limit that is enough for the libraries but not for
  the two stop messages (a test tried every limit in steps of 64 bytes and found none).
- **Dead code** [C]: nothing calls `ObjectTranslator.hasMethod` (`Assets/XLua/Src/ObjectTranslator.cs:1121`).
- **Not compiled here**: the UWP branch of the delegate creator, the `NOT_GEN_WARNING` message.
- One more delegate object: the second delegate type of a function is made twice, then kept.

## One observation

Lua 5.5 takes its seed from `luaL_makeseed`, which mixes the time in seconds with two addresses. States that one process
makes in the same second at the same stack depth therefore share a seed [C]: eight of eight did. The addresses differ
from process to process, so a script or a file from outside cannot know it. `LuaOptions.HashSeed` takes a random number
where that is not enough.

## What the tests do not reach

- Unity, IL2CPP, WebGL, Windows and macOS were not run. The clock check that WebGL uses ran through
  `LuaWatchdog.ForceClockCheck`.
- 201 faults are a sample: about one for 76 lines of the files under test [U]. The mechanical ones chose their places at
  random, so the share of holes among them says more about the whole than the hand-made ones, which went where it hurts.
