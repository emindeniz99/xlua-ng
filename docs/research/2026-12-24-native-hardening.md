# Hardening the C fast paths

Date: 2026-12-24. Base: `batch/2026-12-25-a` at bd359ae. Linux x64, Lua 5.5.1, 5.4.9, 5.3.6 and LuaJIT, GCC 13 and
Clang 18, Mono 6.8.0.105, .NET 10. Marks: [C] confirmed by a run here, [U] by reading only.

The member lookup, the struct fields and the vector maths of `build/xlua.c` read Lua's structures and a struct's bytes
directly. A mistake there corrupts memory without an error. This is a search for such mistakes in our own library.

## Findings

| # | Finding | Needs | In Tencent's xLua | Test |
|---|---|---|---|---|
| 1 | `io.stdout + vector`, or any userdata with a finalizer next to a vector, at the first use of the operator in a state: the samples of the maths got the operand's metatable, and the next collection ran the finalizer of io's files on a sample, whose floats it took for a function pointer [C] | nothing: a mistake in a script is enough | no, new here | `native_regression.py struct_maths` |
| 2 | `coroutine.resume` of a running or dead coroutine with the memory used up: Lua made the message on the refused coroutine, the memory error jumped over the C frames of the coroutines in between, and a second one jumped into a frame that was gone [C on 5.5.1 and 5.4.9 in `LuaScript`, 5.3.6 with `resume_error_oom`] | a memory limit, or a device without memory; `LuaScript`'s sandbox does not stop it | yes [U]: stock Lua has it; there is no memory limit | `resume_error_oom`, `core_sandbox_cases.txt` |
| 3 | Another number in field 1 of a vector's metatable: the results of the maths got whatever metatable the registry has under it. With that of io's files, a vector's coordinates were the function pointer [C] | `getmetatable`, and C# that keeps the other metatable as a `LuaTable` | no, new here | `struct_maths` |
| 4 | Another number as the operation of a maths closure: `new` with 200 floats wrote past an array of 4 on the C stack [C] | `debug.setupvalue` | no, new here | `struct_maths` |
| 5 | Another value as the metatable of a maths closure's result: a number read as a table [C] | `debug.setupvalue` | no, new here | `struct_maths` |
| 6 | Another value as the member table of a struct's `__index`, whose own `__index` gives a field's descriptor: `lua_rawget` on a number [C] | `debug.setupvalue`, `debug.setmetatable` | no, new here | `struct_fields` |

The fuzzer below found 1 and 2. 3 to 6 came from reading the code and a small program for each; the fuzzer finds them too when they are
planted again. (The commit message of `e81a150` says that it found four, and that of `dba17dc` names it for 4 to 6: that is wrong.)

All are fixed. 2 is a patch of the vendored Lua ([LUA_PATCHES.md](../../build/LUA_PATCHES.md)) and broke the first
promise of [Security.md](../../Assets/XLua/Doc/Security.md) for `LuaScript`. It is not reported upstream; one web search found no report of it.

## How

- **Every allocation fails** (`Test/Native/alloc_failures.sh`): a program uses each fast path once, on types registered as
  C# registers them. For each n, the n-th allocation fails: alone (PUC Lua collects and asks again), with the next one, or with all
  after it. About 4,400 runs for each PUC Lua and 5,350 on LuaJIT. No crash, no leak, no broken stack, no wrong value [C].
- **Random programs** (`Test/Fuzz/fuzz_fast.c`): reads, writes, operators and calls with odd arguments, while member tables, metatables,
  the registry, upvalues and the heap change under them, also from inside a C# function in the middle of the samples.
  With ASan, UBSan, Lua's API checks and its internal assertions, which our bridge had not run with in CI.
- **Does it notice?** Eight faults were planted one at a time in `xlua.c`: findings 1 and 3 to 6, and three missing length or
  count checks. The fuzzer noticed each within about 20 seconds, starting from random inputs or its own corpus [C]; a reproducer of each, and one for finding 2, is in `Test/Fuzz/corpus/fast`. Before this, no fuzzer reached the struct fields
  or the maths: `fuzz_bridge.c` makes no such types.

## Clean

- The existing `sanitize.sh` on the base commit: legacy preset, all four runtimes, both generated modes [C].
- **Member lookup** while the member tables are emptied, filled past a rehash or given a metatable, and with failing allocations [C].
- **LuaJIT's list of userdata** (`lj_udata_plain`, `lj_udata_unplain`), with finalizers given to and taken from structs, on a build with
  LuaJIT's own assertions [C]; the sweep pointer cannot point past the moved object [U].
- **String cache from Lua to C#** (`shortString`) [U]: an address only picks the place, the whole text is compared, and each environment has
  its own cache.
- **Struct copies without boxing** (`StructBytes`) [U]: the length must be exactly the type's, and the block is aligned to 8 bytes.

## Known, left as it is

- LuaJIT: a closure whose upvalue could not be allocated is freed with a size 8 bytes too small (`func_newL`, upstream). Its allocator
  ignores the size; only the assertion at `lua_close` sees it [C].
- `debug.getinfo(co, "L")` allocates on the other coroutine as finding 2 did [U]. It needs the `debug` library and no memory; `LuaScript` has no `debug`.
- LuaJIT's `lua_resume` makes its message unprotected too [U]. Only C code reaches it.
- `debug.getregistry` can still break the bridge of a release player (crash-inventory.md, item 22).

## Not run

Object ids after the end of an environment, two environments and closing one during a call were not attacked anew: the managed suite
and the [lifetime hunt](2026-12-23-lifetime-hunt.md) cover them. 32-bit targets, big-endian ones, ARM64, Windows, macOS, Android, iOS,
IL2CPP and Unity were not run. Lua's `ltests.h` was not used: its allocator and assertions are what the two programs above do.
