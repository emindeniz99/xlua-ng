# Managed runtime bug hunt: findings

Date: 2026-12-24. Scope: the C# runtime (`Assets/XLua/Src`, `Assets/XLua/Core`), reflection and
emitted (CodeEmit) wrappers, and the C# API. Nothing in the repository was changed.

Tested on Linux x64 with Lua 5.5 (legacy preset plugin), built with `XLUA_GENERAL`, on Mono 6.8
(mcs) and .NET 10. Each bug below was reproduced with the program named next to it. The build and
run commands are in the header comment of each program; `dotnet/Repro.csproj` is the shared
project for the .NET runs.

## URGENT

- **Bug 1** corrupts native memory and kills the process from ordinary C# use: a null `byte[]`
  given to `LuaEnv.DoString`, about 100 times, with the exception caught.
- **Bug 2** aborts a .NET process from one ordinary call (emitted wrappers) when a thrown
  exception cannot print itself.
- **Bug 3** lets an ordinary Lua script (a `__gc` handler) read and write a C# object it was
  never given. No crash, but silent wrong data.

## Bugs, ranked

| # | Severity | Title | Program |
|---|---|---|---|
| 1 | memory corruption, crash | `DoString((byte[])null)` leaks a Lua stack slot per call | `Repro01_DoStringNullChunk.cs` |
| 2 | crash (.NET), broken env (Mono) | An exception whose `Message` throws escapes the emitted wrapper | `Repro02_ExceptionToStringThrows.cs` |
| 3 | wrong object | A userdata brought back by a Lua `__gc` handler refers to another C# object | `Repro03_ResurrectedUserdata.cs` |
| 4 | wrong value, leak | Two `LuaTable.GetKeys()` traversals advanced in turn mix their values | `Repro04_GetKeysInterleaved.cs` |
| 5 | wrong value | An overridden overload hides the base overloads; `Encoding.UTF8:GetString(s)` returns `""` | `Repro05_OverrideHidesBaseOverloads.cs` |
| 6 | minor (documented feature fails) | Generic type syntax `CS.Ns.Type(Args)` fails for common cases | `Repro06_GenericTypeSyntax.cs` |
| 7 | minor, .NET only | No interface bridge for `IDisposable` and interfaces that inherit it | `Repro07_DisposableInterfaceBridge.cs` |
| 8 | minor, mode difference | A boxed struct is shared in reflection mode and copied in emitted mode | `Repro08_BoxedStructAliasing.cs` |
| 9 | crash or hang, small stacks only | Lua to C# to Lua recursion overflows a 256 KB thread stack | `Repro09_SmallThreadStack.cs` |

### 1. `DoString((byte[])null)` leaks a Lua stack slot per call

- **Severity:** memory corruption, then crash.
- **How to see it:** run `Repro01_DoStringNullChunk.cs` with argument `200`.
  - Expected: `survived 200 failed loads`, `100`, `disposed`.
  - Observed on Mono: glibc aborts (`malloc(): unaligned tcache chunk detected`,
    `corrupted double-linked list`, `corrupted size vs. prev_size`) or SIGSEGV. One run hung
    after the corruption until the timeout.
  - Observed on .NET 10: `double free or corruption (!prev)` (exit 134), or SIGSEGV (exit 139).
  - With argument `45` the program ends well. The Lua stack top grows by one per failed call.
- **Why it is realistic:** `env.DoString(ReadFileOrNull(name), name)` inside a `try`/`catch`
  that logs and goes on. Each miss costs one slot; nothing checks the stack.
- **Cause:** `Assets/XLua/Src/LuaEnv.cs:813-814`. `load_error_func` pushes the error function,
  then `chunk.Length` throws `NullReferenceException`. No code path pops the slot.
  `LoadString(byte[])` at line 767 reads `chunk.Length` before it pushes, so it does not leak
  (checked).
- **Smallest fix:** throw `ArgumentNullException` for a null chunk before the push. Safer: wrap
  the body in `try`/`finally` that restores `oldTop`.
- **Mono or .NET, THREAD_SAFE:** both runtimes, both wrapper modes. `THREAD_SAFE` does not
  matter.

### 2. An exception whose `Message` throws escapes the emitted wrapper

- **Severity:** crash on .NET; on Mono the error skips `pcall` and the env can never be disposed.
- **How to see it:** run `Repro02_ExceptionToStringThrows.cs`.
  - Expected: `pcall returned false ...`, `disposed`.
  - Observed on .NET 10: `Unhandled exception. System.InvalidOperationException: Message getter
    failed`, SIGABRT (exit 134).
  - Observed on Mono 6.8: `escaped DoString: InvalidOperationException`, then `Dispose refused:
    a LuaEnv cannot be disposed while one of its calls runs`. Lua's `pcall` never saw the error.
  - With reflection wrappers (`FORCE_REFLECTION`) this program gives the expected output on both
    runtimes.
- **Cause:** `Assets/XLua/Src/CodeEmit.cs:1321-1334` (`emitCatchBlock`). The catch block builds
  `"c# exception:" + ex`, which calls `ex.ToString()`. When that throws, the second exception
  leaves the callback through the Lua C frames. The same pattern (`"c# exception:" + e` inside a
  catch) is in `MethodWarpsCache.cs`, `Utils.cs` and many callbacks in `StaticLuaCallbacks.cs`;
  only the emitted wrapper was reproduced.
- **Smallest fix:** build the text in one helper that catches a failure of `ToString()` and
  falls back to the type name. Call it from the emitted catch block and the hand-written ones.
- **Mono or .NET, THREAD_SAFE:** the effect differs (see above). `THREAD_SAFE` does not matter.
- **Note:** such exceptions are rare but real (a `Message` override that formats with a null
  field, a lazy resource lookup that fails).

### 3. A userdata brought back by a Lua `__gc` handler refers to another C# object

- **Severity:** wrong object: silent read and write of an unrelated C# object.
- **How to see it:** run `Repro03_ResurrectedUserdata.cs`. Plain Lua, no `debug` library.
  - Expected: `saved` stays invalid, or stays `alice`. `bob.balance` stays 5.
  - Observed (Mono and .NET, emitted and reflection wrappers):
    `saved after gc: <invalid c# object>`, then after `bob` is created
    `saved now reads: true bob 5`, `same userdata as bob? false`, `bob.balance = 999999`.
- **Cause:** `Assets/XLua/Src/StaticLuaCallbacks.cs:201-221` (`LuaGC`) calls
  `translator.collectObject` (`Assets/XLua/Src/ObjectTranslator.cs:1091`), which frees the pool
  slot. The userdata keeps the old slot number. Lua runs finalizers of objects that died in the
  same cycle in reverse order of marking for finalization, so a Lua table's `__gc` can still
  reach the userdata and store it. The next C# object pushed takes the freed slot.
- **Smallest fix:** in `LuaGC`, overwrite the index in the userdata with -1 after collecting
  it, so every later use reports an invalid object. This is one native write.
- **Mono or .NET, THREAD_SAFE:** neither matters.

### 4. Two `LuaTable.GetKeys()` traversals advanced in turn mix their values

- **Severity:** wrong value; stack leak for enumerators that are not finished.
- **How to see it:** run `Repro04_GetKeysInterleaved.cs`.
  - `zip`: expected 3 pairs of an `a` key with a `b` key. Observed `2 pairs: a3/b1 b2/b3`
    (order varies): the second pair holds two keys of `b`.
  - `abandon`: 400000 enumerators advanced once and dropped. Expected no effect. Observed
    `LuaException: stack overflow`. 100000 pass. The failure is clean (no corruption seen).
  - `lua`: the enumerator is advanced by Lua, one C# call per step. Observed a
    `NullReferenceException` from the second `MoveNext`.
- **Cause:** `Assets/XLua/Src/LuaTable.cs:491-556`. The iterator keeps the table, key and value
  on the shared Lua stack across `yield return` and addresses them with negative indexes. Any
  other stack use between two steps is read as its key.
- **Smallest fix:** keep no stack values between steps: hold the current key in a registry
  reference and push table and key again at each step. Or collect the keys first and yield from
  a list.
- **Mono or .NET:** the same on both. With `THREAD_SAFE` or `HOTFIX_ENABLE` both `GetKeys`
  overloads are `[Obsolete("not thread safe!", true)]`, so a program that calls them does not
  compile (read in the code, not run).

### 5. An overridden overload hides the base overloads

- **Severity:** wrong value. Known design question; the example is new.
- **How to see it:** run `Repro05_OverrideHidesBaseOverloads.cs`.
  - `Reader2` overrides only `G(byte[],int,int)`. `CS.Reader2():G('abc')` calls it with
    `(bytes, 0, 0)` instead of the base `G(byte[])`.
  - Mono 6.8, both wrapper modes: `Encoding.UTF8:GetString('abc')` returns `""`;
    `Encoding.UTF8:GetBytes('abc')` raises `invalid arguments to
    System.Text.UTF8Encoding.GetBytes!`.
  - .NET 10: those two work, but `UTF8:GetString('abcdef', 1, 3)` returns `abcdef` and
    `Encoding.ASCII:GetString('abc')` returns `""`.
- **Cause:** the method table of a class holds only the overloads the class declares, and a
  call with too few arguments fills the rest with defaults. This is item 1 of "For the owner" in
  `docs/research/2026-12-23-binding-mode-fuzz.md`. That note has no example this common, and
  Unity's Mono is the affected runtime family, so it is raised again.
- **Smallest fix:** when a class declares some overloads of a name, add the inherited overloads
  of that name to the same overload set. Apart from that, refuse a call with fewer arguments
  than any overload accepts.
- **Mono or .NET, THREAD_SAFE:** which calls fail depends on which overloads the runtime's class
  overrides. `THREAD_SAFE` does not matter.

### 6. Generic type syntax `CS.Ns.Type(Args)` fails for common cases

- **Severity:** minor (a documented feature fails; no wrong data).
- **How to see it:** run `Repro06_GenericTypeSyntax.cs`. Same result on Mono and .NET.
  - `CS.Demo.Box(Int32)`, `CS.System.Tuple(Int32, String)`, `CS.System.Nullable(Int32)`:
    `invalid arguments to ... constructor!`. A non-generic type of the same name exists, so the
    call goes to its constructor.
  - `CS.System.Action(Int32)`: returns nil with no error.
  - `CS.Demo.Outer.Inner(Int32)` (nested generic): `attempt to call a nil value`.
  - `CS.Demo['Pair`2[System.Int32, System.String]']` (space after the comma): nil.
  - `CS.Demo['Box`1[Demo.Pair`2[System.Int32,System.String]]']`: a namespace table, not the type.
  - `CS.Demo.Pair(Int32, String)` works: no non-generic `Pair` exists.
- **Cause:** `Assets/XLua/Src/LuaEnv.cs:1249-1284`: the `CS` metatable tries the generic import
  only when the name is not itself a type. `Assets/XLua/Src/ObjectTranslator.cs:1035-1077`
  (`FindType`) splits generic arguments at every comma. The syntax is documented in
  `Assets/XLua/Doc/Faq_EN.md:308-320`.
- **Smallest fix:** when the call's arguments are all types and a generic definition with that
  arity exists, close it before trying the constructor. Split arguments with bracket depth.
  Look for nested generic definitions too. For the space after the comma, `FindType` already
  trims each argument (`ObjectTranslator.cs`, `generic_params[i].Trim()`) and finds the type;
  the `CS` metatable then reads the result back under the key as written, while the type was
  registered under the name from `Type.ToString()`. Read it back by the resolved type's name.
- **Mono or .NET, THREAD_SAFE:** neither matters.

### 7. No interface bridge for `IDisposable` on .NET

- **Severity:** minor, .NET (CoreCLR) only.
- **How to see it:** run `Repro07_DisposableInterfaceBridge.cs` on .NET 10.
  - Expected: `lua Dispose called`, `sum 6`.
  - Observed: `TypeLoadException: Declaration referenced in a method implementation cannot be a
    final method. Type: 'XLuaGenInterfaceImpl1'` for `IDisposable` and for `IEnumerator<int>`.
  - Mono 6.8 gives the expected output.
- **Cause:** `Assets/XLua/Src/CodeEmit.cs:569-570` defines each interface method as
  `Public | Final | Virtual` without `NewSlot`, on a class that derives from `LuaBase`. `LuaBase`
  has a non-virtual `Dispose()`, so the emitted `Dispose` is taken as an override of it.
- **Smallest fix:** add `MethodAttributes.NewSlot` (and `HideBySig`) there.
- **Mono or .NET, THREAD_SAFE:** .NET only. Unity players use generated code, not this path, so
  this affects Editor-like hosts on CoreCLR. `THREAD_SAFE` does not matter.

### 8. A boxed struct is shared in reflection mode and copied in emitted mode

- **Severity:** minor; the same script gives different results in the two wrapper modes.
- **How to see it:** run `Repro08_BoxedStructAliasing.cs` in both modes.
  - Emitted: `field: b.x=7 C# sees 7`, `method: b.x=7 C# sees 7`.
  - Reflection: `field: b.x=100 C# sees 100`, `method: b.x=55 C# sees 55`.
  - Same on Mono and .NET.
- **Cause:** a struct read from an `object` field is pushed as the same boxed object each time.
  Reflection setters and method calls work on that box in place. Emitted wrappers unbox to a
  local, change the copy, and write it back only to the userdata they were called on. Not found
  in `docs/research/binding-mode-parity.md`.
- **Smallest fix:** decide which is right (a copy per read is the documented value-type rule)
  and make the reflection path copy the box when it pushes it. This is a compatibility question
  for the owner.
- **Mono or .NET, THREAD_SAFE:** neither matters.

### 9. Lua to C# to Lua recursion overflows a 256 KB thread stack

- **Severity:** crash or hang, only on threads with a small stack.
- **How to see it:** run `Repro09_SmallThreadStack.cs` with `256` on Mono.
  - Expected: `pcall gave False` (Lua's "C stack overflow" error), `done`.
  - Observed: `Stack overflow in unmanaged`, a stack trace, SIGSEGV (exit 139). An earlier run
    of the same recursion hung until the timeout. One hang was seen; it was not retried in a
    loop.
  - With `512` the result is as expected.
- **Cause:** each level of `LuaFunction.Call` inside a C# method inside a Lua call uses more C
  stack than Lua's limit of 200 nested C calls allows for on a 256 KB stack. Nothing in the
  bridge checks the remaining stack.
- **Smallest fix:** document a minimum thread stack (512 KB passed here), or build with a lower
  `LUAI_MAXCCALLS`, or call `RuntimeHelpers.EnsureSufficientExecutionStack()` in the entry
  paths so the overflow becomes a C# exception.
- **Mono or .NET, THREAD_SAFE:** run on Mono only. Not run on .NET. Secondary threads on macOS
  and iOS default to 512 KB, so the margin there is thin.

## Smaller observations (reproduced in probe runs, no separate program)

These came from wider probe programs, not from a dedicated repro file. Treat them as leads.

- An exception message with a NUL character is cut at the NUL in the Lua error.
- A method that returns `UIntPtr` raises `No support type System.UIntPtr`.
- A boxed `IntPtr` goes to Lua as light userdata; passed back to an `object` parameter it
  arrives as null.
- A Lua number for an `IntPtr` parameter gives `IntPtr.Zero` without an error.
- `params int[]` accepts `(1, "x")`; the string becomes 0.
- `List<int>` from `{1, "x", 3}` has 2 elements; `Dictionary<string,int>` from
  `{a=1, [1]=2, b="x"}` has 1. Entries of the wrong type are dropped silently.
- `HashSet<int>` from `{1, 2, 2}` is empty.
- A callable table assigned to a delegate field stores null without an error.
- Lua can write a C# `const` or `static readonly` field (`CS.T.C = 9` succeeds).
- `o.chars[0] = "z"` stores `'\0'`; `o.strs[0] = {}` stores null; no error for either.
- `Hashtable` indexed from Lua (`ht["k"]`, `ht[1]`) returns nil; `ht:get_Item(1)` is nil because
  the Lua integer arrives as `Int64`, not `Int32`.
- An array with a non-zero lower bound cannot be indexed (`index out of range` for a valid
  index).
- LuaScript `ToDictionary` merges the keys `1` and `'1'` silently.

## Suspicions (not reproduced)

- `Assets/XLua/Src/LuaDLLBridge.cs:150-157`: `lua_pushstdcallcfunction` keeps the delegate alive
  with `GCHandle.Alloc` only under `XLUA_GENERAL` or WSA. In a Unity build nothing roots a user
  `LuaCSFunction` given to `LuaTable.Set`, so the native thunk may dangle after a GC. In
  `XLUA_GENERAL` every push leaks one handle instead. Needs a Unity build to test.
- `Assets/XLua/Src/SignatureLoader.cs`: the signature does not seem to cover the module name, so
  a signed file could be served under another name. Loaders added after it still run when it
  returns null. Read only.
- `Assets/XLua/Core/LuaWatchdog.cs:108-133`: the watchdog thread wakes every 1 to 20 ms while
  any state with a time limit is registered, also when idle. Battery cost on mobile. Read only.
- `GetKeys` (bug 4) advanced inside another Lua C frame could do worse than the error seen, in a
  native build without bridge checks.
- `ObjectTranslatorPool` keeps a strong reference to the last translator after its env is
  disposed. Read only.
- The catch blocks named in bug 2 outside the emitted wrapper (delegate bridges, `__index`
  callbacks, loaders) likely fail the same way. The reflection method path did not.

## Looked at and found sound

- Number conversions both ways (all integer widths, `float`, `double`, `decimal`, `char`, NaN,
  -0, enums of odd underlying types, nullable) on Mono and .NET.
- Strings with NUL, invalid UTF-8, lone surrogates, 5 MB strings; `byte[]` against string.
- Object identity cache with `Equals`/`GetHashCode` overrides and a changing hash; collect then
  push again.
- Delegates: one function as two delegate types, `+=`/`-=`, multicast, `ref`/`out`, struct
  arguments, errors with nil or table values, yield inside a delegate, 2000 delegates with GC.
- Interface bridges: inheritance, generics, events, `ref`/`out`, properties, overloads.
- Two `LuaEnv`s: a `LuaTable` or `LuaFunction` of one env is refused by the other in every API
  tried; disposed tables are refused; C# objects are shared correctly.
- Stack balance: about 45 API calls with disposed, foreign or wrong-typed arguments, three times
  each. Only `DoString((byte[])null)` left the stack changed.
- Exceptions inside coroutines, `xpcall` handlers, `__gc`, `__close`, `__index`, `__tostring`,
  `table.sort`, `string.gsub`; null message; 200 KB message.
- `Dispose` inside a call, a delegate or `__gc` is refused cleanly.
- Custom loaders: null, empty, throwing, syntax error, recursion, `DoString` inside a loader.
- `xlua.access`, `private_accessible`, `get_generic_method`, `cast`; `xlua.util`; the profiler.
- Arrays from Lua: jagged, `object[]`, `string[]`, `bool[]`, numeric arrays with wrap-around,
  `decimal[]`, enum arrays, nullable arrays. Multi-dimensional arrays report a clear error.
- LuaScript: about 150 cases of conversions, handles, generations, `Register`, limits, dispose.
- `THREAD_SAFE` build: four threads for 8 seconds over delegates, an interface bridge, events,
  `NewTable`, `DoString`, `Tick` and `GC.Collect`. 718387 calls, no error, all counters exact.
  Mono only.

## Not run

- Unity, IL2CPP, Windows, macOS, mobile. Lua 5.3, 5.4 and LuaJIT. ASan and UBSan builds.
- `THREAD_SAFE` beyond the one smoke test above; none of the repro programs in that build.
- Bug 9 on .NET. Bugs 4 (`abandon`, `lua`) and 9 only on Mono.
- LuaScript coroutine drivers (`Run`, `RunAsync`, cancellation), `LuaBufferRef`,
  `LuaMemorySnapshot` (the module is not in this plugin build). Read only.
- Finalizer-thread races, hotfix, source generator, generated wrappers, native C (other parts of this
  review).
