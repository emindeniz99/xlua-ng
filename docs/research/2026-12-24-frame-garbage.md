# The garbage of a frame

Date: 2026-12-24. Tree: 093f154. A survey with prototypes ([patch](2026-12-24-frame-garbage.patch)). The three proposals are
implemented since: see [Afterwards](#afterwards-the-three-proposals). The rest of this note is the state before.

Marks: [C] confirmed by a run here or read in the code, [S] secondary, [U] an estimate or not confirmed.
Measured with [Test/FrameGarbage](../../Test/FrameGarbage/README.md), compiled by Unity 6000.0.85f1's own linker, il2cpp and libil2cpp
as a console program on Linux x64, without the engine, generated bindings, legacy preset. **No phone was measured.** Phones are slower,
so the order of the causes should carry over, the milliseconds not [U].

## Answer

- **A normally written script leaves 12.5 KB in C# and 18.6 KB in Lua in each frame.** A careful one leaves 0.07 KB and 0.12 KB. [C]
- **C#: nine tenths are two things**: `LuaFunction.Call` (5.8 KB) and names that go to C# again and again,
  as in `SetFloat("speed", v)` (5.8 KB). The library can take both away without a change of the script. [C]
- **Lua: 95% are structs**, one userdata of 52 bytes for each `Position`, sum or difference (68 on LuaJIT). [C]
- **C#'s garbage is what hurts.** A whole collection takes 17 ms with 33 MB of C# heap. Unity's incremental collector makes it 3.5 ms. [C]
- **Lua 5.5.1 needs no setting.** Its default gave a longest frame of 1.5 ms with 11 MB of scripts and data, generational 4.4 ms. [C]
  **Corrected:** that holds for a script that leaves few C# objects in Lua. Dead ones can stop it for 8 to 18 ms:
  [What Lua allocates](2026-12-24-lua-garbage.md).
- **LuaJIT stops once in each cycle for 7 to 8 ms**, because of dead structs. 14 lines in LuaJIT bring the longest frame to 2.1 ms. [C]

## Bytes in a frame

Each part alone, 12,000 frames after 600 to warm up. LuaJIT's column is from 1,200 frames; its C# bytes are the same. [C]

| Part | C#, normal | Lua 5.5.1, normal | LuaJIT, normal | C#, careful | Lua 5.5.1, careful | MoonSharp, normal |
|---|---:|---:|---:|---:|---:|---:|
| calls: 60 `update.Call(self, dt)` of a `LuaFunction` | 5,759 | 0 | 0 | 0 | 0 | 0 |
| move: read, make and write 60 structs | 0 | 6,240 | 8,160 | 0 | 0 | 11,783 |
| near: 60 distances from two positions | 0 | 9,360 | 12,240 | 0 | 0 | 21,361 |
| events: 3, and a bus in Lua with a table | 0 | 288 | 337 | 0 | 0 | 3,192 |
| text: score and clock to a label | 63 | 16 | 12 | 10 | 16 | 205 |
| coroutines, in Lua alone | 0 | 20 | 9 | 0 | 20 | 41 |
| timers | 0 | 31 | 36 | 0 | 0 | 51 |
| bullets | 0 | 83 | 85 | 0 | 0 | 212 |
| **these eight together** | **5,810** | **16,121** | **20,923** | **72** | **120** | **37,151** |
| behaviours: 60 `Action` as in `LuaBehaviour` | 0 | 0 | 0 | - | - | |
| names: 60 `CompareTag("enemy")`, 60 `SetFloat("speed", v)` | 5,782 | 0 | 0 | 0 | 0 | |
| interface: 20 tables, a struct as argument, 5 names read | 240 | 1,040 | 1,360 | 0 | 0 | |
| outs: 10 rays with a struct as `out`, 10 delegates with `ref` and `out` | 639 | 1,400 | 1,880 | 0 | 0 | |
| panel: ten times a second a new function for `"+"` and `"-"` | 107 | 11 | 15 | 0 | 0 | |
| generator: ten `util.cs_generator`, one more each second | 35 | 33 | 26 | 0 | 0 | |
| **all together** | **12,524** | **18,608** | **24,200** | **71** | **120** | |

- MoonSharp's column is copied from its note, all of it on the C# heap. **Its program was not run here**, so there is no interleaved
  comparison of times. The parts are the same; its bytes do not depend on the speed of the machine.
- A string that Lua makes a second time while the first is still there costs nothing. With the collector stopped this hides a
  little: `text` leaves somewhat more in a real game. [C]
- LuaJIT's numbers are the same with its compiler off. In loops this small the compiler removes `{}` and strings altogether, so the
  lines below are from Lua 5.5.1.

### One line at a time

Bytes, 20,000 rounds each. [C]

| Line | C# | Lua |
|---|---:|---:|
| `local p = thing.Position`, `thing.Position = Vec3(i, 2, 3)` | 0 | 52 each |
| `(thing.Position - player.Position).Length` | 0 | 156 |
| `thing.Position = { X = i, Y = 2, Z = 3 }` | 0 | 144 |
| `pos.X = i`, `thing.Position = pos`, `thing:SetPosition(x, y, z)`, `local x, y, z = thing:GetPosition()` | 0 | 0 |
| a struct without `[GCOptimize]`, such as a `RaycastHit` as `out` | 32 to 64 | 36 |
| `thing:SetFloat("speed", v)`, `label.Text = "ready"` | 48 | 0 |
| `label.Text = "Score: " .. i` | 63 | 89 |
| a table for an `int[]` | 95 | 0, and the table |
| a table for a `LuaTable`, a number for an `object` | 140, 32 | 15, 0 |
| a new function for a delegate; the same function again | 619; 0 to 8 | 119; 0 |
| a C# object that Lua does not hold yet; one that it holds | its own size; 0 | 36 to 43; 0 |
| `{}`, `{ x = i, y = 2 }`, four fields | 0 | 48, 96, 144 |
| `function() return i end`, `coroutine.create(f)`, `util.cs_generator(f)` | 0 | 80, 936, 1,224 |
| `ipairs`, `pairs`, `pcall`, `coroutine.resume` | 0 | 0 |
| C#: `f.Call(self, dt)`, `f.Call()[0]` | 96 | 0 |
| C#: a delegate, `f.Action(self, dt)`, `t.Get<float>("hp")`, `Set`, `MoveNext` of a generator | 0 | 0 |
| C#: `Global.Get<LuaFunction>`, `Global.Get<LuaTable>`; `Global.Get` of a delegate it knows | 112; 0 | 0 |
| C#: a string out of Lua: `Get<string>`, a property of an interface | 48 | 0 |

## What it costs

One whole collection, median of three processes with 15 each. The C# objects are small and in trees; the Lua is
`game.lua` of [GameStart](../../Test/GameStart/README.md), loaded 1, 20 and 50 times. [C]

| C# heap | It takes | Lua heap, 5.5.1 | It takes | the same on LuaJIT |
|---:|---:|---:|---:|---:|
| 8.6 MB | 4.5 ms | 0.7 MB | 0.5 ms | 0.7 ms |
| 33 MB | 17 ms | 10.5 MB | 6.8 ms | 10.6 ms |
| 65 MB | 34 ms | 26 MB | 21 ms | 36 ms |

10,000 frames (167 s of a game) with all parts, 20 copies of the Lua file, one core, medians of five interleaved processes, microseconds. [C]

| Script | C# heap | C# collector | Usual frame | 1 in 1,000 | Longest | C# collections |
|---|---:|---|---:|---:|---:|---:|
| normal | 33 MB | whole | 217 | 1,508 | 18,381 | 5 |
| normal | 33 MB | incremental, 3 ms | 222 | 1,505 | 3,529 | 9 |
| careful | 33 MB | whole | 38 | 86 | 524 | 0 |
| careful | 33 MB | incremental, 3 ms | 39 | 104 | 615 | 0 |

A collection of C# comes every 33 s here, sooner with a smaller heap (63 in the same time with 4 MB). The Unity engine also gives its
collector the time that a frame has left; that was not simulated.

### Lua's collector

The normal script with almost no C# heap, so that Lua's part shows. The same way. [C]

| Setting | Usual frame | 1 in 1,000 | Longest | Frames over 1 ms longer | Lua cycles | Most memory |
|---|---:|---:|---:|---:|---:|---:|
| 5.5.1, default (incremental, pause 250) | 222 | 1,288 | 1,532 | 10 | 9 | 29 MB |
| 5.5.1, `collectgarbage("generational")` | 215 | 3,370 | 4,364 | 83 | 83 | 13 MB |
| 5.5.1, `GcPause = 150` | 230 | 834 | 1,293 | 1 | 22 | 28 MB |
| 5.5.1, `StopGc()` and `GcStep(16)` in each frame | 231 | 1,105 | 1,174 | 0 | 12 | 25 MB |
| 5.5.1, `StopGc()` and steps for 0.2 ms in each frame | 449 | 1,108 | 2,842 | 4 | 464 | 11 MB |
| 5.5.1, never | 215 | 1,876 | 2,056 | 28 | 0 | 188 MB |
| LuaJIT, default (pause 200) | 245 | 7,367 | 8,328 | 18 | 17 | 24 MB |
| LuaJIT, `GcPause = 150` | 246 | 5,426 | 6,198 | 25 | 25 | 24 MB |
| LuaJIT, `StopGc()` and `GcStep(16)` in each frame | 271 | 2,640 | 3,121 | 90 | 76 | 13 MB |

- With 5.5.1 the longest single step of Lua's collector took 1.0 to 1.4 ms: the atomic step, with 10,000 dead C# objects to
  finalize in each cycle (the ray hits). Seen with a clock in `singlestep` of a scratch copy. [C]
- Generational mode saves memory, not time: each of its collections is one piece.
- LuaJIT's atomic step visits every userdata (`lj_gc_separateudata`, `build/luajit-2.1/src/lj_gc.c:142`). The parts move and near alone
  gave a longest frame of 6.0 ms; the same script with a plain table for each struct 0.4 ms. [C]
- `LuaEnv.Tick()` does not collect. It releases what C# has dropped. [C]
- **An artefact to know:** glibc merges its small freed blocks all at once. That gave 7 to 13 ms in runs on a desktop; without its fast
  bins 1.6 to 2.1 ms. With jemalloc, which older Androids use [S], the default gave 1.5 ms (LuaJIT 9.8). All tables here are without fast bins. [C]

### What to tell users

1. Lua 5.5.1: leave the collector as it is. Do not switch to generational mode for the sake of pauses. `GcPause = 150` is a small gain, if any.
2. `FullGc()` belongs in a loading screen: 0.6 to 0.8 ms for each MB on this desktop, 1.1 to 1.5 on LuaJIT.
3. Keep Unity's incremental collector on.
4. LuaJIT with many structs, as long as the third proposal is not there: `StopGc()` once and `GcStep(16)` in each frame.
   Watch the memory: with the collector stopped, a frame that leaves more than the step clears lets the heap grow. [U]
5. In the script, by what it saves: a delegate, `Action<T>` or `Func<T>` in place of `LuaFunction.Call`; numbers in place of
   names (`Animator.StringToHash`); numbers in place of structs (`GetPosition(out x, out y, out z)`, `Translate`, `DistanceTo`);
   `[GCOptimize]` for the game's own structs; one function kept for `"+"` and `"-"`; a text only when it has changed.

## The three largest causes, and a proposal for each

The patch has all three. With them the normal script leaves **770 bytes** in C# in place of 12,524; Lua's bytes stay. Whole collections of
the 33 MB heap in 10,000 frames: 5 to 0, the longest frame 20.5 to 1.7 ms. Seven interleaved processes each. [C]
**The test suites were not run on the prototypes.**

1. **`LuaFunction.Call` boxes its arguments: 5.8 KB, 46% of C#.** Each call makes an `object[]` and a box, 96 bytes.
   Proposal: generic overloads `Call<T1>` to `Call<T1, T2, T3, T4>` next to `params object[]`. C# prefers them, so a game gets them when it
   compiles again. 60 calls: 5,759 to 0 bytes, 17 to 10 us. The result stays an `object[]`.
   To watch: `Call(new string[] { ... })` spreads the strings today and must go on doing so (the patch asks for the declared type); so must
   `Call(args, returnTypes)`; code size in IL2CPP for each combination of value types, not measured. The patch has one and two arguments.
2. **The same text becomes a new C# string each time: 5.8 KB, 46%.** 48 bytes for `"speed"`.
   Proposal: 512 places for strings of up to 32 bytes in `DecodeLuaString` (`Assets/XLua/Src/LuaDLLBridge.cs:585`), found by the address of Lua's
   string and compared char by char, so an address that is used again does no harm. 120 names: 5,782 to 0 bytes, 17 to 14 us.
   To watch: it keeps up to 512 short strings alive, under 50 KB [U]; a script gets the same `string` object twice, which only code
   that locks on strings or compares references could notice; texts that differ each time pay one comparison.
3. **Structs in Lua: 17.7 of 18.6 KB of Lua.** Nothing cheap makes them smaller: 40 of the 52 bytes are Lua's and xLua's headers.
   On 5.5.1 they cost little, so there the proposal is the guide above, not code. On LuaJIT they cause the long pause.
   Proposal: put a struct, which never has a finalizer, into LuaJIT's list of ordinary objects (`lua_newuserdata_plain`, 14 lines in `lj_api.c`,
   used by `xlua_pushstruct`). Longest frame 8.6 to 2.1 ms, 1 in 1,000 7.8 to 1.6 ms, five interleaved processes each.
   To watch: one more patch of LuaJIT; it is only right for a metatable that never gets a `__gc`.

Next in size: structs without `[GCOptimize]` (640 bytes for ten rays). The generator could say at build time that a `[LuaCallCSharp]`
struct has only values and no `[GCOptimize]`. Not tried.

## Not run

A phone, ARM, Unity's engine and profiler, Mono, .NET, Lua 5.3 and 5.4, the minimal preset, High stripping, bindings by reflection,
MoonSharp's program next to this one, and the test suites on the prototypes. The game is made up: the mix of its parts decides the totals.

## Afterwards: the three proposals

Branches `perf/string-cache`, `perf/call-overloads` and `perf/luajit-structs`, each on `batch/2026-12-24-g` 3a2cc87. The numbers are
from a trial merge of the three against that base, IL2CPP code as above. [C]

| Normal script, all parts | Before | After |
|---|---:|---:|
| Garbage of a frame in C#, bytes | 12,524 | 808 |
| the same in Lua | 18,608 | 18,608 |
| Whole C# collections in 10,000 frames, 33 MB of C# objects | 5 | 0 |
| Longest frame there, Lua 5.5.1, ms | 20.0 | 2.9 (one of seven runs 27.6) |
| 1 in 1,000 frames there, LuaJIT, ms | 8.6 | 1.8 |
| Longest frame there, LuaJIT, ms | 19.7 | 2.5 |

The 808 bytes are the ten ray hits without `[GCOptimize]` (639), the delegates of `panel` (110) and texts. The careful script stays at 71.

Time of one line, ns, the best of 40 loops, medians of nine interleaved processes. [C]

| Line | Before | After |
|---|---:|---:|
| `thing:SetFloat("speed", i)` | 136 | 112 |
| the same on LuaJIT; in a coroutine | 179; 137 | 158; 117 |
| `label.Text = "Score: " .. i`, a new text each time | 224 | 237 |
| the same on LuaJIT | 190 | 200 |
| `label.Text = names[i]`, 4,000 names in turn | 119 | 140 (119 to 162) |
| a text of 40 bytes, which the cache does not take | 156 | 140 |
| `update.Call(self)`, `(self, dt)`, `(self, dt, i, i)` | 201, 319, 431 | 148, 154, 181 |

**The string cache differs from the prototype.** It belongs to each `LuaEnv`. The first form compared the whole text at once and cost 25 to 47 ns
for a text that changes each time, because it read the old string, whose memory is cold. Now each place has a key of the length and the last
three bytes, and a text is kept only when it comes a second time. What is left of the cost for new texts, 9 to 13 ns, is less than
the 16 ns by which the 40-byte line moved between the two builds without being touched. Memory: 512 places of 16 bytes, 8 KB for each
environment, and at most 512 strings of up to 32 characters, about 50 KB when all are full. Names in turn that share a place gain nothing.

**`LuaFunction.Call` decides by the declared type** which array is the list of the arguments, through a second overload `Call<T>(T[])`. No slot is
shared between calls: the arguments go to Lua's stack and the results into a new array, and calls inside calls are tested. IL2CPP code:
0.3 to 0.5 KB for a new combination of value types, about 2 KB for the first use of a value type (ten combinations added 30 KB of
unstripped code in all; x64).

**LuaJIT's structs** go back to the userdata list when `debug.setmetatable` gives them a `__gc`, at any point of a collection. A random program ran
twelve seeds on LuaJIT with its assertions, the system's `malloc` and AddressSanitizer: each finalizer ran once, and `lua_close` left nothing.

**Tests.** The general suite passed on Mono 6.8 (not the pinned 6.14.1) with Lua 5.5.1, 5.4.9, 5.3.6 and LuaJIT, the minimal preset, `THREAD_SAFE`,
`HOTFIX_ENABLE` and release checks; and the trial merge passed 579 of 579 as IL2CPP code with 5.5.1. `sanitize.sh` ran for LuaJIT, and LuaJIT's own
test suite in three modes. Planted faults in the comparison of strings and in the three places of the LuaJIT patch were noticed.

**Found on the way, not from these changes:** the suite as IL2CPP code with LuaJIT fails four cases (`CaseEmitCacheEnvsOnThreads`,
`CaseEmitCacheSequentialEnvs`, `CaseEmitCacheTwoEnvsAlive`, `CaseStackRoomDelegate`: "try to dispose a LuaEnv with C# callback"), and with `SINGLE_ENV`
on Mono most cases fail, because the suite makes several environments. The base does the same in both. Not looked into.

Not run: a phone, ARM, Unity's engine, .NET, `sanitize.sh` for the versions of Lua that did not change, High stripping.
