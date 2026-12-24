# What Lua allocates in a frame, and what of it is xLua's

Date: 2026-12-24. Tree: `batch/2026-12-24-g` 691ff35. Follows [the garbage of a frame](2026-12-24-frame-garbage.md): the same game, the same
IL2CPP program on Linux x64 without the engine, glibc without fast bins. **No phone was measured. No library code is changed.**

Marks: [C] confirmed by a run here or read in the code, [U] an estimate or not confirmed.

## Answer

- **95% of the 18.6 KB are structs**, one userdata for each value that C# gives or `Vec3(...)` makes. The rest is the script's own tables,
  functions and texts. [C]
- **xLua allocates two things in Lua: a struct and a handle for a C# object that Lua does not hold.** No closure, no table for a struct, nothing for
  a colon call, a property, an event, an enum, `CS.Type.Method(...)` or `==`. [C]
- **Making the structs cheaper does not pay on Lua 5.5.1.** All of Lua's collections cost about 17 of 141 microseconds in the two parts that make most
  of them. Reading positions as numbers saves more than 100, because it saves calls. [C]
- **What hurts are dead handles, not bytes.** Lua 5.5.1 stopped for 18 ms when only ray hits without `[GCOptimize]` died. With the attribute 0.5 ms. [C]

## Which lines

Bytes in Lua for one round, 5.5.1 and LuaJIT without its compiler. [C]

| Line | 5.5.1 | LuaJIT | Whose |
|---|---:|---:|---|
| `thing.Position`, `Vec3(x, y, z)`, `a - b`, `world.Points[3]` | 52 | 68 | xLua: the struct |
| a struct without `[GCOptimize]`, a new C# object | 36 to 43 | 52 to 59 | xLua: a handle |
| `world.Ticks`, a `long` beyond 32 bits | 0 | 64 | xLua, for LuaJIT |
| `pairs(array)`; `pairs(list)`, `pairs(dictionary)` of C# | 64; 124, 196 | - | xLua: the iterator |
| `util.bind(f, x)`, `util.cs_generator(f)` | 128, 1,224 | 152, 848 | xLua's Lua |
| `{ who = a, amount = b }`, `function() end`, `"Score: " .. i` | 96, 80, 79 | 112, 96, 45 | the script |
| `obj:Method(i)`, `obj.Method(obj, i)`, `obj.Prop`, enums, `CS.T.F(i)`, overloads, `typeof(T)`, `obj == other`, strings of C#, events | 0 | 0 | |

Of the 52 bytes of a struct 12 are the numbers, 8 are xLua's header and 32 Lua's. Without xLua's header it would be 44, which takes the
same 64 bytes of `malloc` as glibc counts them, so nothing is gained.

## What it costs

10,000 frames, medians of five interleaved processes, microseconds; the parts move and near alone. "Numbers" is the same script with
`local x, y, z = thing:GetPosition()` and `thing:SetPosition(x, y, z)`. [C]

| | Mean frame, 5.5.1 | Longest | Mean frame, LuaJIT | Longest |
|---|---:|---:|---:|---:|
| structs | 141 | 825 | 160 | 730 |
| structs, collector off | 124 | 627 | 144 | 681 |
| numbers | 34 | 212 | 42 | 192 |

So a struct costs by the calls around it: `thing.Position` 152 ns, then each `p.X` 102 ns. C# gets the whole struct for one field.
Lua can read the field itself: a function of `xlua.genaccessor` takes 20 ns (23 on LuaJIT, where `p.X` takes 144).

Since bridge version 116 `p.X` itself does so (`xlua_struct_fields` in `build/xlua.c`). IL2CPP on Linux x64, High stripping, strict
arguments, `v` a `Vector3`, medians of three or four runs in ns, the loop included (5; LuaJIT 1): [C]

| | Lua 5.5.1, before | after | LuaJIT, before | after |
|---|---:|---:|---:|---:|
| read `v.x` | 120 | 44 | 190 | 104 |
| write `v.y` | 203 | 37 | 256 | 71 |
| `v.x, v.y, v.z = v.y, v.z, v.x` | 925 | 236 | 1,417 | 572 |
| `v:Set(1, 2, 3)`, not changed | 225 | 220 | 277 | 271 |

The player's code grew by 2.4 KB. LuaJIT's API shows no values directly, so the lookup takes more calls there.
C# packs one struct with a known value in each field when the type is registered; a type whose values are not at the offsets
that the generator wrote down keeps its C# functions. So do fields that are structs, `decimal`, two or more `bool`s, a game's properties, and
64-bit integers on LuaJIT.

## Dead handles

A C# object in Lua is a userdata with a finalizer. Lua looks for dead ones in the atomic step, which cannot be split, about 0.1 us for each. Lua
starts a cycle by bytes, and a handle counts 36. So the fewer other garbage a script makes, the more handles come together. [C]

40,000 frames, longest frame in ms, and the C# memory that the dead handles held:

| Script | 5.5.1 | LuaJIT | C# heap |
|---|---:|---:|---:|
| only ten ray hits in a frame, `Hit` without `[GCOptimize]` | 19.9 | 12.0 | 23 MB |
| the same with `[GCOptimize]` | 0.5 | 0.6 | 1.7 MB |
| the game with numbers for structs, without | 18.5 | 8.6 | 12 MB |
| the same with `[GCOptimize]` | 1.9 | 3.2 | 3 MB |

In the normal script, whose structs start a cycle every 1,000 frames, the difference is small: 2.5 against 1.4 ms. This corrects the
earlier note, which said that Lua 5.5.1 is always short.

## Tried, and does not pay

**Handles that drive the collector.** From 4,096 live handles on, or twice what the last cycle left, each 32nd new one ran a small step. The longest frame
went from 19.3 to 14.6 ms only. A cycle over 11 MB takes about a thousand such steps, so 30,000 handles and more come together before it ends; to end it
within 10,000, each new handle would have to pay about 2.7 us, ten times what it costs [U]. 100,000 objects that stay took 79 instead of 53 ms. Dropped.

## Found on the way: C# garbage of types without generated code

| Line | Without `[LuaCallCSharp]` | With it |
|---|---|---|
| `list[3]` of a `List` | 110 bytes, 1.10 us | 0, 0.45 us |
| `dictionary:TryGetValue("a")` | 127 bytes, 1.48 us | 0, 0.26 us |
| a C# delegate called from Lua, `world.OnNumber(i)` | 80 bytes, 1.26 us | 78 bytes, 1.27 us |
| `pairs` over a `List` of ten | 2,838 bytes, 23 us | 2,739 bytes, 23 us |

The last two always go through reflection. That is xLua's, and generated code could avoid it.

## Done since, on the same day

Measured as above, before and after, on the same machine. [C]

| Change | Before | After |
|---|---|---|
| `pairs` over a `List` of ten, without reflection | 2,838 bytes, 24.9 us | 96 bytes, 1.7 us |
| `pairs` over a `Dictionary` of two | 1,776 bytes, 19.0 us | 223 bytes, 1.6 us |
| a delegate with `[LuaCallCSharp]`, called from Lua | 78 bytes, 1.33 us | 0, 0.39 us |
| a struct like `RaycastHit`, copied as bytes: the call that gives it | 64 bytes, 284 ns | 0, 268 ns (84 bytes in Lua in place of 36) |
| reading its distance; its point | 121; 203 ns | 105; 197 ns |
| ten such hits in each of 40,000 frames, longest frame | 20.6 ms, LuaJIT 17.8 ms | 1.6 ms, LuaJIT 1.8 ms |
| their C# heap at its largest | 58.6 MB | 44.3 MB (32 MB is the ballast) |

The longest frames are the means of two runs, which differ by up to 3.5 ms: 0.2 to 3.5 ms after the change, 17.6 to 21.5 ms before.

## Proposals, by what they save

1. **Tell the author of a struct.** The source generator sees a `[LuaCallCSharp]` struct that qualifies for `[GCOptimize]` and does not have it, and can say so
   when the project compiles. Up to 18 ms in the longest frame, for one word in the game. A warning, because Unity does not show less [U]. Making it
   the default instead would change what Lua holds, a copy in place of a box, so that is a question for the owner.
2. **Fields of `[GCOptimize]` structs read by native code**, without C#: `p.X` from 102 to about 30 ns [U], no change for scripts. About 15 us of a frame
   here [U]. No bytes.
3. **A call of a C# delegate from Lua, and `pairs` over a `List`, without reflection.** 80 and 2,700 bytes of C# garbage to 0 [U].

Not proposed: a pool of structs (nobody knows when a script lets go of one), and structs as tables (`PackAsTable`), which take 144 bytes.

## Not run

A phone, ARM, Unity's engine, Lua 5.3 and 5.4, the minimal preset.
