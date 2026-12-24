# Independent review, part 2: three branches of 2026-12-24

Date: 2026-12-24. A review of code other sessions wrote that day, with the
programs that show each finding. Nothing was fixed here. Linux x64, Lua 5.5.1
(legacy preset unless said), .NET 10 for the generator runs, Mono 6.8 for the
`LuaEnv` probes.

Marks: [C] confirmed by a run here, [U] not confirmed.

## How to run

The generator fixtures (`*.cs` with a `Fixture` class) run with
[`../generator/repro/run.sh`](../generator/repro/run.sh):

    XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> \
      docs/research/2026-12-24-independent-review/generator/repro/run.sh plain latest \
      docs/research/2026-12-24-independent-review/part-2/struct_hidden_fields.cs

`plain` attaches the generator, `gcm` adds `GEN_CODE_MINIMIZE`, `refl` leaves
the generator out. `run.sh` prints 60 lines; run the built program in
`<scratch>/plain` for the rest.

`RunLua.cs` is a host for the two Lua files: compile it with the sources of
`General/vs2013/XLua.Mini.csproj` and `-define:XLUA_GENERAL;XLUA_PRESET_MINIMAL`
(mcs or csc), and run it with a Lua file as its argument. `EnvReuse.cs` is
compiled the same way without the preset.

`late_extensions.cs` needs a third assembly: compile
`late_extensions.plug.cs` with the generator against `XLua.Mini.dll` and
`late_extensions.lib.dll` into `<scratch>/plain/late_extensions.plug.dll`
after `run.sh` has built the other two (`COMPILE_ONLY=1`), then run the
program.

## fix/source-generator at 27815bd

| # | Finding | Program | Status |
|---|---|---|---|
| 1 | `HiddenState` (Structs.cs, `if (need <= have) return null;`) takes a field that is not public as carried when the `[AdditionalProperties]` are at least as large. Two properties over one field hide a second field: Lua gets 0, reflection 7, no XLSG010. A struct with such a struct as a public field loses it too. Smallest fix: match by name, box otherwise. | `struct_hidden_fields.cs` (S1, S8) | [C] |
| 2 | Extension methods of an assembly loaded after the first `LuaEnv` are never visible, in that environment or in a later one: `BindingRegistry.EnsureRegistered` scans once, and `Utils.registerExtensionMethods` runs only when a type's wrapper is registered. The rule is older than the branch. Smallest fix: register an assembly's units when it loads. | `late_extensions*.cs` | [C] |
| 3 | An extension method on an interface, declared in another assembly than the wrapper of the implementing class, is nil on the object (the map is read by exact type). Not compared with the legacy generator. | `late_extensions.cs` (`SidesTwice`) | [C] |
| 4 | Extension methods of another assembly are called through reflection (`Utils.LazyReflectionCall`), also under `XLUA_NO_REFLECTION`. Correct, but the slow path. | read | [C] |
| 5 | `LuaEnv.RemoveUnsafeLibraries` leaves the `FILE*` metatable and the stdin and stdout handles in the registry: `debug.getregistry()._IO_output:write('x')` writes. Only where `debug.getregistry` exists (Editor, Development builds, `XLUA_GENERAL`); nothing there opens a file. | `reduced_libs_attempts.lua` | [C] |

Clean [C]:

- `RemoveUnsafeLibraries` otherwise: `reachable.lua` lists every value a script
  reaches (globals, `package.loaded`, metatables, upvalues, registry). With
  the minimal C# preset the list on a legacy library equals the list on a
  library built with `XLUA_PRESET=minimal`, but for row 5. The attempts of
  `reduced_libs_attempts.lua` give the same on both, and on Lua 5.3 and 5.4
  libraries.
- True for both libraries, so a property of the preset: the Lua searcher
  reads any file (`package.path = '/etc/passwd'; require 'x'` shows part of
  the first line in its error), `package.searchpath` tells whether a file
  exists, and `load` takes binary chunks. The minimal preset is no sandbox.
- Inherited overloads (`inherited_overloads.cs`): the generator, its
  minimized mode and the reflection wrappers print the same 48 lines.
- Structs: explicit layouts with partial overlap, a hidden field behind a
  public one, a private setter, readonly fields, enum, bool and char fields
  give the right value or XLSG010 (`struct_hidden_fields.cs`).

## perf/call-steps as merged at b8d1fe8

| # | Finding | Program | Status |
|---|---|---|---|
| 1 | `build/xlua_exports.txt` listed `xlua_pushbuffer`, which nothing defines: `Test/Native/check_exports.py` failed, and a linker that refuses an undefined export would stop. Fixed on the batch by c509f28 and df010cc before this note. | `check_exports.py` | [C] |

Clean [C], with `call_steps.cs` (generator and reflection wrappers, .NET 10 and
Mono, also `THREAD_SAFE`; the output equals that of aadb5ba with its own
library) and `EnvReuse.cs` (Mono and .NET 10):

- strings into and out of Lua: empty, null, embedded zeros, 255 to 257 and
  5000 bytes, two-byte characters on both sides of the 256 byte stack buffer,
  surrogate pairs and lone surrogates, invalid and truncated UTF-8;
- numbers and booleans read in one native call, with missing, extra and
  wrong arguments and the limits of each integer type;
- delegate and interface bridges with every kind of result, an error, a
  disposed table as argument, a missing method and a raising `__index`: the
  stack is back at its start each time;
- a `__gc` function that calls C# during other calls, and calls from
  coroutines;
- the cached environment entry: environments disposed and created in turns
  with coroutines, an environment that closes with `__gc` functions while
  another was used last, six threads with environments of their own, and
  [`../threads/EnvPerThread.cs`](../threads/EnvPerThread.cs).

## Not run

LuaJIT, IL2CPP, Unity, Windows, macOS, sanitizers. Lua 5.3 and 5.4 only for
the library removal. The linker behaviour of row 1 above [U].
