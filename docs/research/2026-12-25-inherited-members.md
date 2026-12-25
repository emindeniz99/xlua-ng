# What `o:Nop()` and `self.transform.position` cost

2026-12-25, `main` at 28b44d43. A call from Lua into C# that does nothing takes 62 ns, and a
component's `self.transform.position` pays for two members. Where do they go, and can a third
of it go away without a risk?

**In short.** For `self.transform.position`, yes: 587 ns can be 364, and `s.transform` alone 376 can be 163, with a change
in `xlua.c` only. More than half of `s.transform` is the way through the base classes, 80 ns
for each. For `o:Nop()`, no: 62 can be 58, or 52 with a patch of Lua that makes other lines slower.

This is a measurement. The prototypes are not in the repository.

## Method

xLua as IL2CPP code of Unity 6000.0.85f1 on Linux x64 (Xeon at 2.1 GHz), Lua 5.5.1, generated
bindings, release checks, incremental collector. `s` is a `Script : MonoBehaviour : Behaviour :
Component : UObject`, classes of the test with Unity's shape; `Component` has `transform`.

- **Instructions**: [step.py](inherited-members/step.py) steps gdb through one round of the loop.
  The numbers are exact and include the loop, about 5 Lua instructions.
- **ns**: the least of 4 runs, each the best of 25 loops of 100,000 rounds. Runs of the versions in turn.

## One `o:Nop()`: 881 instructions [C]

| Part | Instructions | |
|---|---:|---:|
| Lua finds the method: metatable, `__index`, the call of `obj_indexer`, its table | 318 | 36% |
| The object: its number, the environment, the entry in the pool | 227 | 26% |
| Lua's loop and the instructions of the line | 131 | 15% |
| Lua calls a C function, and the bridge's trampoline | 120 | 14% |
| IL2CPP enters C#: the thread check of the reverse callback | 53 | 6% |
| The generated wrapper with its `try` | 32 | 4% |

- P/Invoke hardly shows: IL2CPP calls `xlua_toself` as a C function.
- Of the 227 for the object, 60 read one number through two calls of Lua's API, and 26 are write
  barriers of the incremental collector for two `out` parameters.

## Members of a base class

| Line | Instructions | ns |
|---|---:|---:|
| `s:Nop()`, its own | 878 | 63 |
| `s:Nop1()`, one class up | 1,451 | 111 |
| `s:Nop3()`, three up | 2,588 | 220 |
| `x = s.own`, a `Transform` of its own | 1,416 | 128 |
| `x = s.transform`, the same three up | 3,135 | 376 |
| `x = tr.position` | 1,468 | 187 |
| `x = s.transform.position` | 4,000 | 587 |

`obj_indexer` looks into the tables of its own class. When the name is not there, it calls the
`obj_indexer` of the base class as a Lua function, which asks the same again: 570 instructions for
each class. Most are Lua's API (`lua_type`, `lua_insert`, `lua_call`) and not the two table reads.
Nearly every member that a script uses of a component is inherited: `transform`, `gameObject`,
`name`, `enabled`, `StartCoroutine`.

## Prototypes: ns [C]

| Line | Now | 1: walk | 1 + 2 | 1 + 2 + 3 |
|---|---:|---:|---:|---:|
| `o:Nop()` | 63 | 62 | 58 | 52 |
| `x = o.Hp` | 84 | 84 | 78 | 89 |
| `s:Nop1()` | 111 | 93 | 90 | 57 |
| `s:Nop3()` | 220 | 110 | 102 | 70 |
| `x = s.enabled`, two up | 227 | 112 | 108 | 122 |
| `x = s.transform` | 376 | 163 | 161 | 185 |
| `x = s.transform.position` | 587 | 364 | 352 | 384 |
| `s.transform.position = v` | 503 | 286 | 267 | 303 |
| `x = v.x` | 37 | 37 | 38 | 47 |

1. **Walk the classes in C.** While the base's `__index` is `obj_indexer` itself and the class has
   nothing special (no indexer, its base is known, plain tables), read its two tables in the same loop.
   Everything else goes the way it goes now. Nothing is stored, so a member that a script or a
   hotfix changes later is seen at once.
2. **Read the object's number from the userdata**, as other hot functions of `xlua.c` do, in place of
   two API calls.
3. **Lua's VM asks `obj_indexer` for a method without calling it.** A patch of `lvm.c`. It takes 6 ns off a
   method and 33 when it is inherited, but adds 9 to 36 to lines with
   properties, since it looks for a method first and then all is done again. A better patch might
   not [U].

## Advice

Do 1 and 2, and leave 3: a patch of Lua's hottest file, and scripts read properties as often as they
call methods. The same walk belongs into `obj_newindexer` (`s.enabled = true`) and `cls_indexer` (inherited
static members), which were not measured. With 1 and 2 the bridge version and C# stay as they are.

What it needs: tests with a class that has an indexer in the middle of the chain, a table with a
metatable, a base whose bindings load late, a collected object, a property that throws and a
coroutine; Lua 5.3 and 5.4; LuaJIT keeps today's way, or gets one of its own.

Not measured [U]: a phone, ARM64, Mono, Lua 5.3 and 5.4, LuaJIT, Unity's real classes, whose
getters also call the engine. The prototypes ran only these programs, no test suite.
