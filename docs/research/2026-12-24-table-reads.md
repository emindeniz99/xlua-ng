# What C# pays to read a field of a Lua table

2026-12-24, on batch m (2546c13e). A heads-up display reads dozens of fields in a frame,
and code that saves a game reads more. The question was where the time of
`table.Get<string, int>("hp")` goes, and what would halve it.

Marks: [C] confirmed by a run here, [S] secondary, [U] unconfirmed.

## Method

IL2CPP code of Unity 6000.0.85f1 on Linux x64 (Xeon at 2.1 GHz), Minimal stripping,
incremental collector, release checks, Lua 5.5.1. Each number is the best of 25 loops of
100,000, and the least of five processes, with the two builds run in turn. The steps
come from a timer that samples the running function. ARM64 and a phone were not
measured [U].

## Where the time went

The read was one native call already. Shares of the samples, as ns of the 86 [C]:

| Step | ns |
|---|---:|
| The key: its length and bytes in UTF-8, `lua_pushlstring`, the hash and the search in Lua's string table | about 25 |
| Ten calls of Lua's API that move values over its stack (`lua_rawgeti`, `lua_rawget`, `lua_type`, `lua_copy`, `lua_settop`, `lua_tointegerx`) and the lookup | about 30 |
| Generated C#: the generic methods shared by all reference types look up their static fields through the method's type arguments; the call itself is 3 | about 30 |

The same read with a number as the key, which has no text to convert, took 65.

## What was changed

- `xlua_ref_getfield` in `build/xlua.c` gets the C# string as it is, UTF-16. It finds the
  table of the reference and the field with Lua's own functions for tables, and gives a
  number or a boolean without touching Lua's stack.
- An `__index` that is a table is followed there. Classes in Lua work so, and such a
  read used to need a protected call.
- `GetPlain<TValue>` in `LuaTable.cs` is generic in the value's type alone, so IL2CPP
  compiles it for `int` with nothing to look up.
- Everything else goes the way it went: a key that is not ASCII or has more than 40
  characters, an `__index` or `__newindex` function, a value that is no table, a write
  of a field that is not there.

| Line | Before | After |
|---|---:|---:|
| `Get<int>("hp")` | 86 | 32 |
| `Get<string, int>("hp")` | 86 | 34 |
| the same, a name of 19 characters | 102 | 53 |
| 64 names in turn | 89 | 46 |
| a name that only the `__index` table has | 143 | 43 |
| `Get<string, double>`, `Get<string, bool>` | 88, 90 | 38, 38 |
| `Get<string, string>("name")`, a text of 3 characters | 109 | 71 |
| `ContainsKey("hp")` | 74 | 27 |
| `Set("hp", i)`; a `double` | 88, 91 | 29, 34 |
| `GetInPath<int>("stats.hp")` | 166 | 57 |
| `SetInPath("stats.hp", i)` | 163 | 54 |
| `unit.hp` of a `[CSharpCallLua]` interface | 82 | 31 |
| `unit.name`, a text | 101 | 60 |
| `Get<int, int>(1)`, `unit.hp = i`, a delegate with an `int` | 66, 80, 53 | unchanged |

All [C]. The library grows by 5.7 KB of code, the player by 18 KB of code in a program
that uses ten forms of these calls (x64, uncompressed).

## Weighed and left out

- **A cache of keys** (the C# text to its Lua string). It could save part of the hash
  and the search, some 10 of the 32 ns for a short name by the samples [U]. It would need
  its strings kept alive and a rule for texts that change. The change without it more
  than halves the read.
- **A delegate that takes a `LuaTable`** costs 72 ns against 53 for one that takes an
  `int`. Pushing the table is most of the difference; nothing to halve there.
- **A number as the key** (`Get<int, int>(1)`) still takes the old way at 66 ns.
- **The setter of an interface** still takes the old way at 80 ns: the generator pushes the
  name and the value before it calls the library.

## How it was checked

`check_ref_fields` in `Test/Native/native_regression.py` compares every read with the
functions that did it before: 12 tables, 29 names, 22 paths and each conversion, and
that nothing with a side effect runs. It found two faults of the first version: on Lua
5.5 `luaH_psetshortstr` puts a new key into a table without a metatable, and on Lua 5.3
the internal type of a value has a variant in it.
