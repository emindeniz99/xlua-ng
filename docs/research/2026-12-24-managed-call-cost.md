# Where a Lua call into C# spends its instructions (generated bindings)

Date: 2026-12-24. Measurement only; no code was changed.
What changed afterwards, with the same counts repeated, is in
[2026-12-24-call-cost.md](2026-12-24-call-cost.md).

Marks: [C] confirmed by a run here, [S] secondary, [U] unconfirmed.

## Method

- `Test/Native/benchmark.py --modes sourcegen --filter lua_cs`: the
  benchmark program with source-generated wrappers, Lua 5.5.1 (legacy
  preset with LuaScript and buffers), Linux x64.
- Run on Mono 6.8 with the assembly compiled ahead of time
  (`mono --aot=write-symbols`), so every managed method has a symbol,
  under `valgrind --tool=callgrind`.
- Each case ran at 100 000 and 200 000 iterations; the difference divided
  by 100 000 gives instructions per iteration without startup.
- Counts are x86-64 instructions (callgrind `Ir`), not time. Mono's
  wrappers stand in for IL2CPP's; see "Limits".
- `MONO_THREADS_SUSPEND=preemptive`, see the last section.

## Per call [C]

Instructions per iteration, release checks (`XLUA_NO_BRIDGE_CHECKS`):

| Case | Total | Native library | Generated wrapper, inclusive | P/Invokes |
|---|---|---|---|---|
| `static_call` `StaticAdd(i, 1)` | 919 | 436 | 508 | 3 |
| `instance_call` `o:Add(i)` | 1692 | 943 | 773 | 4 |
| `property_get` `o.Prop` | 1775 | 1168 | 583 | 3 |
| `struct_gcopt_pass` `ScaleVec(v, 1)` | 2649 | 1203 | 2190 | 7 |

"Native library" is exclusive time in `libxlua` (the Lua VM,
`obj_indexer`, `csharp_function_wrap` and the functions the wrapper
calls). The wrapper column includes the native functions it calls.

With the default checks (Editor and Development builds) `instance_call`
is 1919 and `property_get` 1979: `ObjectTranslator.FastGetCSObj` grows
from 289 to 513.

## The three largest managed costs

1. **Crossings between managed and native code** [C]. A P/Invoke from the
   wrapper costs about 105 instructions on top of the native function it
   reaches (`xlua_checkint32`: 185 in all, 58 of them native;
   `xlua_pushinteger`: 110, 10 native). The call from Lua into the
   wrapper costs about 95 more. `static_call` pays 3 x 105 + 95, which is
   45% of its 919; `instance_call` 4 x 105 + 95 (30%);
   `struct_gcopt_pass` 7 x 105 + 95 (31%). The wrapper's own code is
   small (about 30 instructions for `StaticAdd`).
   Smallest change: fewer crossings per call, for example one native
   function that reads all primitive arguments, and one that checks and
   unpacks a struct (`StructBuffer` and `UnPack` are two crossings today,
   `Push` is `xlua_pushstruct` and `Pack`).

2. **`ObjectTranslatorPool.Find`** [C]: 138 instructions in every wrapper
   that needs the translator (instance, property, struct; not a static
   method of primitives). 105 of them are the P/Invoke `xlua_gl`, made
   only to confirm that the cached translator belongs to this state.
   `SINGLE_ENV` removes it. Smallest change: compare the cached entry
   with `L` first and call `xlua_gl` only when `L` differs (another
   coroutine or environment).

3. **Resolving the C# object of a userdata** [C]:
   `BindingApi.FastGetCSObj` is 289 instructions with release checks, 513
   with the default ones. Inside: the P/Invoke `xlua_tocsobj_fast` 163,
   `ObjectPool.TryGetValue` 42, and three nested managed calls
   (`BindingApi` to `ObjectTranslator.FastGetCSObj` to `toCSObjectIndex`
   and `getCsObj`). Together with `Find` it is 427 of the 773 in the
   instance wrapper.
   Smallest change: one native call that returns both the global state
   and the object index would serve points 2 and 3 with one crossing.

For structs the same three explain most of the wrapper: reading the
argument is 675 (`StructBuffer` 543, `UnPack` 192) and pushing the result
allocates a userdata (`malloc` and `free` each call, 358 instructions in
libc, 52 bytes of Lua garbage per call).

## For the native side [C]

- `property_get`: `obj_indexer` is 1628 inclusive, and the getter runs
  through `lua_callk` (1135) rather than being called directly.
- `csharp_function_wrap` adds `lua_tocfunction` (29) and `lua_toboolean`
  (28) to each call.

## Mono's suspend mode changes the timings [C]

Mono 6.8 on Linux defaults to hybrid suspend. There each crossing costs
several times more: `static_call` is 2651 instructions and 204 ns,
against 920 and 58 ns with `MONO_THREADS_SUSPEND=preemptive`
(`instance_call` 277 ns against 119 ns). Numbers from `benchmark.py` on a
desktop Mono therefore overstate crossings. Which mode Unity's Mono uses
was not checked [U].

## Limits

- Not measured: IL2CPP, CoreCLR, Unity's Mono, LuaJIT, Lua 5.3 and 5.4,
  arm64, the emitted (CodeEmit) and reflection wrappers.
- IL2CPP generates its own P/Invoke and reverse wrappers; the cost of a
  crossing there is expected to be lower [U], so the shares above are an
  upper bound and the ranking should be repeated on a device before code
  is changed for it. The number of crossings per call is the same on
  every runtime.
- callgrind counts instructions and ignores cache and branch effects.
