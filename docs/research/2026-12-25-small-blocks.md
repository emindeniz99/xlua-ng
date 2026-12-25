# Lua's small blocks: the system's malloc against a pool

2026-12-25, on perf/struct-calls (333230df). Lua asks the system for each table, closure,
string and vector. A trial on 2026-12-24 took 20 to 30 ns off every new vector with
glibc ([table reads](2026-12-24-table-reads.md)). Android does not have glibc: version 11
and later use Scudo on most phones, older ones jemalloc [S].

The pool is `build/xlua_small_blocks.c`, behind CMake's `XLUA_SMALL_BLOCKS`: on by default for
Android with Lua 5.4 and 5.5 since [a phone has measured it](#on-android), off elsewhere. The design is on one page:
[design/small-blocks.md](../design/small-blocks.md).

Marks: [C] confirmed by a run here, [S] secondary, [U] unconfirmed.

## Method

Linux x64 (Xeon at 2.1 GHz), Lua 5.5.1 at `-O3`. Scudo is the one of LLVM 20 and jemalloc
is 5.3.0, each loaded in the place of glibc 2.39's malloc.
[small-blocks/run.py](small-blocks/run.py) repeats it. Lua ran alone, with 100,000 live
tables, so that blocks die among living ones. Each number is the best of 40 loops of
20,000 and the least of five processes.

- **malloc**: as Lua does now.
- **simple**: a list of free blocks for each size up to 128 bytes. It keeps all memory.
- **arena**: pages of 16 KB, each for one size. An empty page serves any size, and when
  more are empty than in use, the rest goes back to the system.

## Time

ns of a line: malloc, simple, arena [C]

| Line | glibc | Scudo | jemalloc |
|---|---|---|---|
| vector userdata | 41, 34, 34 | 80, 33, 33 | 42, 33, 34 |
| `{x = i, y = 2, z = 3}` | 70, 51, 53 | 138, 52, 53 | 72, 51, 53 |
| `{i, 2, 3}` | 50, 30, 31 | 96, 31, 31 | 46, 31, 32 |
| `{}` | 17, 10, 11 | 50, 10, 11 | 17, 10, 11 |
| closure | 38, 26, 28 | 97, 27, 28 | 43, 26, 28 |
| `'item' .. i` | 163, 128, 113 | 146, 130, 115 | 116, 131, 112 |
| `tostring(i + 0.5)` | 362, 342, 340 | 348, 343, 339 | 347, 343, 340 |
| object of a class | 87, 64, 66 | 122, 67, 66 | 82, 66, 65 |
| a list of 20 | 568, 534, 528 | 808, 651, 640 | 561, 532, 528 |
| string.format | 186, 181, 181 | 189, 181, 185 | 185, 184, 185 |
| coroutine | 291, 253, 243 | 718, 414, 395 | 293, 279, 267 |
| mixed | 348, 258, 245 | 577, 256, 244 | 284, 254, 244 |
| one of 100,000 replaced | 98, 73, 70 | 134, 73, 69 | 84, 73, 68 |

With Scudo a small object costs two to four times as much as from the arena, and the mixed
line, which a game's frame resembles most, 577 against 244 ns.

The same in a game's code: xLua as IL2CPP code of Unity 6000.0.85f1, incremental
collector, malloc and arena [C]:

| Line in Lua | glibc | Scudo | jemalloc |
|---|---|---|---|
| `x = o.position` | 188, 155 | 245, 155 | 169, 155 |
| `x = o:Both(v)`, takes and gives a `Vector3` | 178, 148 | 214, 146 | 169, 145 |
| `x = v + w` | 116, 84 | 145, 87 | 104, 85 |
| `x = V(1, 2, 3)` | 132, 103 | 162, 105 | 122, 106 |
| `o.position = o.position + v * 0.1` | 568, 487 | 695, 486 | 525, 487 |
| C# calls a function that gives a `Vector3` | 166, 133 | 195, 130 | 153, 133 |

Lines without a new object are within a few ns of each other in both directions.

### Whole programs

The nine programs of `Test/MobileSmoke/games.lua`, the arena against malloc. The first
three columns compare one program that has both allocators; the last one, two builds of the
library, with glibc, Scudo and jemalloc [C]:

| Program | glibc | Scudo | jemalloc | Two libraries |
|---|---:|---:|---:|---:|
| entities | -2% | -3% | -2% | -4%, -4%, -6% |
| vectors | -14% | -37% | -12% | -13%, -36%, -12% |
| particles | -1% | +0% | +0% | -12%, -12%, -13% |
| path | -12% | -16% | -5% | -11%, -15%, -6% |
| events | +0% | +0% | +0% | -4%, -4%, -2% |
| inventory | -5% | -25% | -5% | -5%, -23%, -8% |
| results | +0% | +0% | +0% | -3%, -1%, -2% |
| behaviour | +0% | -4% | +0% | -4%, -2%, -2% |
| parse | -2% | -19% | -3% | +1%, -14%, +1% |

- vectors, path and inventory make objects all the time: 5 to 14% faster, with Scudo 16 to
  37%. parse gains 19% with Scudo.
- The others change little inside one program. The 12% of particles between two libraries
  are therefore not the pool's; the likely reason is where the linker puts Lua's loop [U].
  Do not count them, nor the 2 to 4% of the others.

## Memory

MB that the process holds: 400,000 tables with a text each, 84.5 MB by Lua's count, then
all of them dropped, or 49 of 50, and collected [C].

| | Peak | After, all dropped | After, 49 of 50 dropped |
|---|---:|---:|---:|
| glibc, malloc | 107 | 98 | 101 |
| Scudo, malloc | 125 | 124, or 17 after `mallopt(M_PURGE)` | 129, or 88 |
| jemalloc without decay, malloc | 90 | 8 | 84 |
| simple, with glibc | 86 | 77 | 80 |
| arena, with glibc; Scudo; jemalloc | 87; 88; 90 | 5; 7; 8 | 81; 82; 84 |

- At the start, with Lua's libraries open, the process holds the same within 0.1 MB.
- The library grows by 32 bytes on 5.5.1 and 8 KB on 5.4.9 (stripped, x64): the code is
  2.4 KB, and the file grows in pages.
- The arena holds less at the peak than glibc and Scudo: no header for each block.
- If a few objects survive on every page, no page gets empty, with any allocator.
- Android's own settings give free memory back after a while. This Scudo has Linux's, so
  only the numbers after `M_PURGE` tell what it could give back [U].

## On Android

**A phone** [C]: Moto G Play, Android 14, Lua 5.5.1, IL2CPP, High stripping, the app with the pool against
the one without (`Test/MobileSmoke/phone.py`). All 24 checks passed. The nine game programs take 0.846 of the
time (geometric mean), calls into C# about the same. After a peak of 15.0 MB, for which the pool held 13.2 MB
for 13.1 of blocks, it held 0.6 MB for 0.1. One phone.

**Android's own allocator on x64** [C]. The NDK (r30) links bionic with its Scudo into static programs, which
run on Linux. [small-blocks/android_peak.c](small-blocks/android_peak.c): Lua 5.5.1 alone, 200,000 tables with a
text each, `M_DECAY_TIME` 1 as Android sets it for apps [S]. MB more than at the start, "A" address space, "H" held;
three runs within 0.3 MB, the time of a table with two fields from the same runs:

| | 32 bits, Scudo | 32 bits, pool | 64 bits, Scudo | 64 bits, pool |
|---|---:|---:|---:|---:|
| Peak | A 46, H 40.0 | A 43, H 30.0 | H 48.1 | H 37.5 |
| All dropped | A 46, H 40.8 | A 40, H 5.5 | H 10.7 | H 5.3 |
| 1.5 s later | A 46, H 4.2 | A 40, H 1.7 | H 8.5 | H 3.0 |
| 49 of 50 dropped | A 49, H 32.7 | A 43, H 26.4 | H 38.0 | H 31.7 |
| State closed | A 47, H 29.9 | A 17, H 1.3 | H 36.5 | H 2.6 |
| New table, ns | 260 to 371 | 98 to 176 | 169 to 216 | 83 to 94 |

- So the pool never held more than Scudo here. "State closed" is measured at once, without waiting for Scudo's decay.
- On 32 bits Scudo keeps the address space of a peak, even after the state is closed. The pool keeps it while the state is open.
- A 32-bit process limited to 300 MB, filled until Lua had no memory left: with the pool Lua raised its error, the next
  scripts ran and the state closed, but tables of 50,000 still failed, since the pool kept its addresses. With Scudo the
  process ended ("Scudo ERROR: out of memory") at the first such peak.

**Many environments** [C], glibc, x64: 1,000 open states hold 33 KB each with the pool and 24 without, and 387 against
454 KB after a peak of 2,000 tables each. After closing all of them 12 MB stay, against 443. Each state takes 1 MB of
address space, on 32 bits 256 KB.

## Found on the way

The first arena let only eight empty pages wait. With 100,000 live tables each collection
emptied more, gave them back and faulted them in again: a vector took 48 ns, more than with
glibc. As many now wait as are in use.

## How it was checked

- `Test/Native/small_blocks_check.py`: random blocks beside a list of what each holds, every
  request for memory refused in turn, nothing left after `lua_close`, 1,000 states open at
  once, four threads. It covers every line and branch of the pool. It
  passes on 5.5.1 and 5.4.9 with the undefined-behaviour sanitizer, and 5.5.1 as ARM64 code
  under QEMU. Four planted faults (a byte not copied, a chunk kept, a second free, no page
  given back) each fail it [C].
- With the address and thread sanitizers the state uses malloc [C].
- **Soak** [C]: `small_blocks_check.py --soak 10` ran the nine programs and a peak of 20,000
  tables for 10 minutes in one state that stayed and in 22,371 that were opened and closed.
  The process held 17.7 MB after the first and 19.7 MB at the end; from the sixth minute on
  it was between 19.4 and 19.8. The pool of the state that stayed held 0.59 MB all the
  time. The library without the pool started at 24.3 MB and held 29.6 after 1,000 states.
  [Test/Soak](../../Test/Soak/README.md) with the pool ends with `SOAK_FLAT` on Mono and .NET.
- Libraries with the option pass `native_regression.py`, `check_exports.py` and the managed
  suite (586 tests in both modes) on 5.5.1 and 5.4.9, and on 5.5.1 with the source
  generator [C].

That test found that **Lua 5.3 cannot have the pool**. A block that shrinks to 128 bytes moves
into the pool, so shrinking can fail. Lua 5.3 relies on it never failing
(`lmem.c:88`): `luaH_resize` has changed the table's size by then (`ltable.c:364`), and the
block would later go back to the wrong place. Lua 5.4 allows the failure (its
`doc/readme.html`, changes since 5.3) [C]. CMake refuses the option on 5.3.

- **For the default on Android** [C]: `small_blocks.c` as Android programs for all four ABIs
  (ARM ones under QEMU) with 5.5.1 and 5.4.9; every binding mode of the managed suite with the pool under UBSan and the
  C API checks; `sanitize.sh` with the option on; the suite with `THREAD_SAFE`, and four threads that call into 100
  environments while they are disposed; a second soak of 10 minutes with 28,225 states (17.6 MB at the start, 19.4 at the
  end) and 300,000 frames of [Test/Soak](../../Test/Soak/README.md) on Mono and .NET, flat.
- An environment with `LuaOptions`, so also one with a `MemoryLimit`, and `LuaScript` have no pool. Nothing changes for them.

Not measured [U]: a second phone, Android below 14 (jemalloc on 8 to 10), a 32-bit phone, Lua 5.4 on a phone, Apple's and
Windows' malloc, Android's Scudo with memory tagging. The Windows code compiles with MinGW and has not run;
Apple's has not been compiled. LuaJIT brings an allocator of its own, and nothing changes
for it.
