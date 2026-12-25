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
- Everything else goes the way it went: a key that is not ASCII, has a NUL or has more
  than 40 characters, an `__index` or `__newindex` function, a value that is no table, a write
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

All [C]. The library grows by 5.7 KB of code, the player by 18 KB of code in a program
that uses ten forms of these calls (x64, uncompressed).

## Weighed and left out

- **A cache of keys** (the C# text to its Lua string). It could save part of the hash
  and the search, some 10 of the 32 ns for a short name by the samples [U]. It would need
  its strings kept alive and a rule for texts that change. The change without it more
  than halves the read.
- **A delegate that takes a `LuaTable`** costs 67 ns against 54 for one that takes an
  `int`. With the table in the same native call it was 60, and `f(self, dt)` went from
  58 to 52 [C]: too little for one more way to pass an argument.

## How it was checked

`check_ref_fields` in `Test/Native/native_regression.py` compares every read with the
functions that did it before: 12 tables, 29 names, 22 paths and each conversion, and
that nothing with a side effect runs. It found two faults of the first version: on Lua
5.5 `luaH_psetshortstr` puts a new key into a table without a metatable, and on Lua 5.3
the internal type of a value has a variant in it.

## Numbers as keys, setters, and structs in calls

Added the same night on batch 2026-12-25-a (8ef271f7), measured in the same way.

| Line | Before | After |
|---|---:|---:|
| C#: `list.Get<int, int>(i)`; `list.Set(i, v)` | 65, 60 | 30, 24 |
| C#: `unit.hp = i`, `unit.speed = d` of a `[CSharpCallLua]` interface | 81, 86 | 28, 35 |
| Lua: `Thing.Take(v)`, static, with a `Vector3` | 65 | 45 to 49 |
| Lua: `Thing.Dist(v, w)`, static, two of them | 113 | 83 |
| Lua: `o:Take(v)`; `o.position = v` | 111, 124 | 90 to 98, 102 to 106 |
| Lua: `x = o:Both(v)`, takes one and gives one | 202 | 172 to 176 |
| Lua: `x = o:Give()`, `x = o.position` | 145, 187 | unchanged |

All [C]. The library grows by 0.7 KB, the player of this program by 8 KB.

Where the 202 ns of `x = o:Both(v)` went:

| Step | ns |
|---|---:|
| The loop, finding the method and the object, the way into C# and back (`o:Nop()`) | about 62 |
| The struct argument: its type id through seven calls of Lua's API, its length, three floats | about 45, now 20 |
| The result: a new object of Lua, made and later collected | about 65 |
| The result's metatable and floats | about 20 |

- The type id is now read from the metatable directly. Numbers were in C# without a
  native call already.
- With a number as the key, `xlua_ref_getfield` gets no text and the number in the place
  of the length.
- Vector maths in `xlua.c` helps only where Lua itself calculates: `Vector3.Distance(v, w)`
  takes 45 ns, and the game's own method around it 83.
- **What is left of a struct result is Lua's allocation.** `v + w`, which never leaves
  C, takes 121 ns for the same reason. A trial with a simple pool for blocks of up to 128
  bytes in place of `malloc` took 20 to 30 ns off every line that makes an object:
  `v + w` 97, `o:Both(v)` 153, `o.position` 153 [C]. It was not built in. A pool keeps
  its memory, and memory limits and statistics would need rules for it. glibc's
  `malloc` was measured; Android's and Apple's were not [U].
