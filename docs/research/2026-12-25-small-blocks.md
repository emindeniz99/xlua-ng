# Lua's small blocks: the system's malloc against a pool

2026-12-25, on perf/struct-calls (333230df). Lua asks the system for each table, closure,
string and vector. A trial on 2026-12-24 took 20 to 30 ns off every new vector with
glibc ([table reads](2026-12-24-table-reads.md)). Android does not have glibc: version 11
and later use Scudo on most phones, older ones jemalloc [S].

This is a trial. The library is unchanged. What it would take is on one page:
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

- The arena holds less at the peak than glibc and Scudo: no header for each block.
- If a few objects survive on every page, no page gets empty, with any allocator.
- Android's own settings give free memory back after a while. This Scudo has Linux's, so
  only the numbers after `M_PURGE` tell what it could give back [U].

## Found on the way

The first arena let only eight empty pages wait. With 100,000 live tables each collection
emptied more, gave them back and faulted them in again: a vector took 48 ns, more than with
glibc. As many now wait as are in use.

## How it was checked

A library whose states each have an arena passed `native_regression.py` and the managed
suite (585 tests, by reflection and generated) on 5.5.1 [C].

Not measured [U]: a phone, ARM64, Apple's and Windows' malloc, Android's own build of Scudo
with memory tagging, Lua 5.3 and 5.4. LuaJIT brings an allocator of its own, and nothing
changes for it.
