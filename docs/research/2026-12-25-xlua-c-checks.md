# What the C functions of the bridge check

Date: 2026-12-25. Code: `build/xlua.c` and `build/xlua_core.c` of `batch/2026-12-25-a` at e69ff73 with 73eec32. For each place that reads the bytes of a
userdata or Lua's structures directly, or gives a value a metatable: what it trusts, what it checks, and the test that shows it.
Tests are checks of `Test/Native/native_regression.py` unless another file is named. [C] a test here shows it, [U] by reading.

"Script" below means one without the `debug` library, "with `debug`" one that has it. A `LuaEnv` is no sandbox either way
([Security.md](../../Assets/XLua/Doc/Security.md)).

## Reading a userdata

| Place | Used by | Checks before it reads | Trusts | Test |
|---|---|---|---|---|
| `xlua_tocsobj_safe` | every C# object with the bridge checks on | full userdata, bridge tag in the metatable | that a tagged userdata has 4 bytes: only xLua makes such, or `debug.setmetatable` | `value_helpers`, `Test/Fuzz/fuzz_bridge.c` [C] |
| `xlua_tocsobj_fast` | the same in release players | full userdata, at least 4 bytes | the 4 bytes: a file or socket gives some number, which the object pool checks for its bounds and may name another object | `value_helpers` [C] |
| `check_collected` | the indexers | full userdata, at least 4 bytes | nothing: it only compares | `indexers` [C] |
| `xlua_tostructbuffer` | every struct argument in C#, before the pack and unpack functions | type id at `metatable[1]`, header, length of the block | that `metatable[1]` is the type: a script can write it, and C# then reads the bytes as another type that fits | `struct_bounds` [C] |
| `xlua_tostruct` | native plugins only | the same, since 73eec32 | the same | `struct_bounds` [C] |
| `xlua_pack_*`, `xlua_unpack_*` | generated code | the header and that the field fits into the length it gives | that the pointer is `xlua_tostructbuffer`'s, or NULL | `struct_offsets`, `struct_bounds`, `Test/Fuzz/fuzz_struct.c` [C] |
| accessors of `xlua.genaccessor` | scripts | length of the block, then header and field; with the bridge checks also the tag | nothing | `struct_accessors`, `checked_accessors` [C] |
| `xlua.structclone` | scripts | tag, header, length | nothing | `struct_clone`, `struct_bounds` [C] |
| `struct_field_data` (fields of packed structs) | `__index` and `__newindex` of a struct | the metatable is the very one of the type, length of the block, header, length in it | the offsets, which were compared with a probe that C# filled | `struct_fields` [C] |
| `maths_operand` (vector maths) | the operators | length of the block, the metatable of the first use, header, exact length | nothing | `struct_maths` [C] |

A table, a light userdata, a number or nil is refused by all of them.

## Reading Lua's structures

| Place | Checks | Why the pointer stays valid | Test |
|---|---|---|---|
| `push_member` (member lookup) | the name is a short string, the members are a table; else the API | nothing allocates between reading and pushing | `indexers`, [the review of it](2026-12-24-independent-review/part-3/README.md) [C] |
| `struct_field_function` | the members are a table | the descriptor is on the stack | `struct_fields` [C] |
| `trampoline_function` | upvalue 1 is a light C function | the closure runs | `csharp_functions` [C] |
| `xlua_ref_getfield`, `xlua_ref_setfield` | the reference is a table, the key is ASCII and 0 to 40 long, at most 100 `__index` tables | a path holds its table on the stack; a value goes there before the collector may run | `ref_fields`, `ref_path_weak`, `ref_absent_nil` [C] |
| the write in `xlua_ref_setfield` | the field is there and not nil | numbers and booleans only, so no barrier is needed | `ref_fields` [C] |

## Giving a metatable

| Place | Which metatable | Checks | Test |
|---|---|---|---|
| `xlua_pushcsobj`, `xlua_pushstruct`, `xlua_newstruct`, `xlua_pushcstable` | the registry's, under C#'s number | none in release players: a script with `debug.getregistry` can put a number there, which Lua reads as a table | item 22 of the [crash inventory](crash-inventory.md) |
| the same with `_checked` (`xlua_newstruct` has none) | the same | it is a table, else the value gets none | `registry_checks` [C] |
| samples of the vector maths | the operand's | the operand is a tagged struct of the right size | `struct_maths` [C] |
| results of the vector maths | the registry's, under the type's id | the registry had the operand's metatable under this id at the first use; it is a table | `struct_maths` [C] |

## Values in upvalues, with `debug.setupvalue`

| Closure | What a wrong value does | Test |
|---|---|---|
| indexers | an error, or the wrong member | `indexers`, `indexer_base_walk`, `struct_fields` [C] |
| vector maths | C# answers, or a struct without a metatable | `struct_maths` [C] |
| C# function (trampoline) | another function than a C# one runs without its protection; not supported (`XLua_API_EN.md`) | `csharp_functions` |

## What a script reaches in C#

[`attack.cs`](2026-12-25-xlua-c-checks/attack.cs), run with `run.sh` of the
[generator repros](2026-12-24-independent-review/generator/repro/run.sh) (its output limit raised, `XLUA_NO_BRIDGE_CHECKS` defined, as in a release
player): .NET 10, Lua 5.5.1, Linux x64, with generated bindings, with `GEN_CODE_MINIMIZE` and through reflection. About 7,900 calls in each of
two rounds: every value in the place of every other. No crash in any mode [C].

| Attempt | Result |
|---|---|
| a value of another type, or a struct of another length, for a struct argument, a `ref` struct, a field, an array element | an error |
| the type id in a struct's metatable changed to that of another struct, of a class, or to nonsense | an error, or the bytes read as the other type |
| `xlua.cast` to an interface that the object does not have | an error: "must be a C# object that is a IThing" |
| an array index that is negative or too large | an error from C#'s own check of the bounds, which the missing bridge checks do not touch |
| an array index beyond 32 bits: `ints[2^32]` | read and wrote element 0, as the index was cut to 32 bits: a wrong value, no memory error. Now an error that names the index and the length (`fix(runtime): refuse an index outside int`) |
| an object after its `__gc` was called by hand | an error |
| closing an environment whose Lua function C# holds as a delegate | refused, so no such delegate outlives it |
| an interface, table or function of a closed environment | `ObjectDisposedException` |
| two other threads that collect released tables while the main thread reads, writes and calls `Tick` for 4 seconds | all values right |
| `CS.System.Type`, `GetMethod(...):Invoke` | works: reflection reaches all of .NET. Nothing in a `LuaEnv` stops it except giving the script neither `CS` nor a C# object |

The same program with that repair, on .NET 10 with Lua 5.3.6 and LuaJIT 2.1, and on Mono 6.8 with Lua 5.5.1, 5.3.6 and
LuaJIT, in the same three ways to bind: 15 runs, 7,558 to 7,907 calls a round, no crash, and the same answers except where
the runtimes differ (LuaJIT gives numbers back as doubles).

## Not covered

`build/xlua_core_sandbox.c`, `xlua_core_buffer.c`, `i64lib.c` and `memory_leak_checker.c`, which have fuzzers and checks of their own
([Test/README.md](../../Test/README.md)); 32-bit targets, ARM64 and IL2CPP, where none of this was run for this page.
