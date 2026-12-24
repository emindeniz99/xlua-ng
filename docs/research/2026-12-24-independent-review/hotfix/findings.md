# Hotfix injection and WebGL: bug hunt

Snapshot: commit 0715ec1. Host: Linux x86-64, Mono 6.8 (mcs), .NET SDK 10.0.401, Lua 5.5 legacy
`libxlua.so`, Emscripten 4.0.20 with node 22. No Unity editor, no IL2CPP, no browser.

**URGENT (a crash or a method that stops working in ordinary use):**

- **Bug 1**: a Lua patch that calls `base(self):Method()` aborts the Mono runtime (SIGABRT), or calls
  the base method of the wrong generic type, when the base class chain is generic.
- **Bug 2**: after injection, a method with a `Span<T>`-like (ref struct) parameter, a `ref` return or
  an `init` accessor throws on every call, patched or not, if its type is generic or has
  `HotfixFlag.Inline`.

All reproductions use `repro.py` in this folder (compile with the source generator, inject, run on Mono
and with `--dotnet` on .NET 10). Paths below are relative to the repository root; `docs/research/2026-12-24-independent-review` is the
folder that holds this file. Run them one at a time.

`Test/Native/hotfix_check.py --plugin <libxlua.so> --output <scratch>` passes on this host
(`HOTFIX_CHECK_PASS`, 22 s).

## Reproduced bugs, by severity

### 1. Base proxy calls the wrong generic instantiation: runtime abort or type confusion (crash)

- See: `BaseProxyGeneric.cs` (two commands in its header).
  - `class Mid<T> : Base<string>`, `[Hotfix] class Leaf : Mid<int>`: the patch's `base(self):Who()`
    returns `Base<Int32>`. Expected `Base<String>`. Same on Mono and .NET 10. The proxy calls
    `Base<int>::Who` on an object that is a `Base<string>`.
  - `class Mid2<T, U> : Base<U>`, `[Hotfix] class Leaf2 : Mid2<int, string>`: Mono aborts with
    `Assertion at metadata.c:3504 ... type_argc == inst->type_argc` (SIGABRT, process gone).
    .NET 10 throws `TypeLoadException: The generic type 'Base`1' was used with the wrong number of
    generic arguments`.
  - ILVerify 9.0 on the injected file: `Leaf::<>xLuaBaseProxy_Who ... found ref 'Leaf' expected ref
    'Base`1<int32,string>'`.
- Cause: `getBaseType`, `Assets/XLua/Src/Editor/Hotfix.cs:1396-1411`. For a generic base it builds
  `Base<...>` with the type arguments of the derived reference (`genericType.GenericArguments`,
  lines 1405-1408) instead of the arguments the derived class passes to its base
  (`baseGenericType.GenericArguments`, with the derived type's parameters substituted).
- Smallest fix: take the base type's own generic arguments and replace each generic parameter of
  the derived definition by the matching argument of `typeReference`. Add both shapes to the fixture.

### 2. Generic-path injection writes generic calls with types that cannot be generic arguments (wrong IL)

- See: `InlineUnsupportedTypes.cs --dotnet`, and `InitAccessor.cs --define INLINE_MODE --dotnet`.
  Nothing is patched in the first fixture; the calls fail anyway.
  - ref struct parameter: Mono `BadImageFormatException: MVAR 0 cannot be expanded with type 0x11`;
    .NET `VerificationException: Method XLua.DelegateBridge.InParam: type argument 'RS' violates the
    constraint of type parameter 'T'`.
  - `ref` return: .NET `BadImageFormatException` on every call; Mono runs it unpatched and throws
    `NullReferenceException` once patched.
  - `init` accessor: `BadImageFormatException` on Mono and .NET, patched or not.
  - Expected: the same results as with `--no-inject`.
- Who is hit: every method of a `[Hotfix]` generic type (no flag needed: `GenericBox<T>` in the
  fixture, and `[Hotfix] class Box<T> { public T V { get; init; } }` was checked too), every generic
  method, every type with `HotfixFlag.Inline`, every method with a non-public struct in its signature.
- Cause: `injectGenericMethod` emits `InParam<T>`, `OutParam<T>` and `InvokeSessionEndWithResult<T>`
  for any type (`Hotfix.cs:1841`, `1873`, `1886`). `isVoid` compares `FullName` with `"System.Void"`
  (`Hotfix.cs:1781`), and an `init` setter returns `void modreq(IsExternalInit)`. `InjectType` skips
  only pointers (`Hotfix.cs:984`).
- Smallest fix: in `InjectType`, skip methods with a by-reference return, a ref struct
  (`IsByRefLikeAttribute`) or function pointer parameter, as the source generator does
  (`General/SourceGenerator/XLua.SourceGenerator/HotfixBridges.cs:124-125`); strip modifiers from the
  return type before the void test (`withoutModifiers`).
- Not run: IL2CPP. It converts every method, so it will probably reject these at build time.

### 3. One unsupported method stops the injection of the whole assembly, with exit code 0 (bad diagnostic, no hotfix in the build)

- See: `UnsupportedSignatureAborts.cs --define REF_RETURN` (also `REF_STRUCT_PARAM`,
  `FUNCTION_POINTER`), and `InitAccessor.cs` without a define.
  - Observed: `Error:can not find delegate for Odd.M: its HotfixBridges has no bridge with this
    signature; build the assembly again with the xLua source generator.` Exit code 0. The assembly is
    left uninjected: the unrelated `Good.Twice` cannot be patched (`no field __Hotfix0_Twice`).
  - Function pointer return: `inject Exception! System.NullReferenceException at
    XLua.Hotfix.isNoPublic`, exit code 0.
  - Expected: skip that method and inject the rest, or name the real reason and fail the build.
- Cause: the generator leaves these methods out on purpose (`HotfixBridges.cs:124-125`; `init` gets a
  `void` bridge), the injector does not skip them (`Hotfix.cs:984-996`) and compares the return type
  by full name including `modreq` (`Hotfix.cs:692`). `InjectType` returning false ends
  `HotfixInject` without writing (`Hotfix.cs:1147-1150`). `isNoPublic` dereferences `type.Resolve()`,
  which is null for a function pointer (`Hotfix.cs:832-833`).
- The advice in the message cannot work: a rebuild gives the same bridges.
- Smallest fix: the same skip list as bug 2, one place for both paths; `withoutModifiers` on the
  return type in `findHotfixDelegate`.

### 4. A constructor patch is skipped on `switch` branches that return (wrong IL)

- See: `CtorSwitch.cs --csc-arg=-optimize+`. Observed `k=2 0`; expected `k=2 1000` (as `k=5`).
  Without `-optimize+` the result is right, so the fixture of the repository (not optimized) does
  not see it. Release players are compiled optimized.
- Cause: `fixBranch` redirects branches to an old `ret` only when the operand is one `Instruction`
  (`Hotfix.cs:1287`). The operand of `switch` is `Instruction[]`.
- Smallest fix: in the same loop, also replace elements of an `Instruction[]` operand.

### 5. A `Finalize` patch replaces the finalizer and skips the base finalizers (wrong behaviour, leak)

- See: `FinalizerReplaced.cs`. Observed `patched: derived 0 base 0 lua 1`; the guide
  (`Assets/XLua/Doc/Hotfix_EN.md`, "Finalizers") says the original logic continues after the patch.
- Cause: `isFinalize = method.Name == "Finalize" && method.IsSpecialName` (`Hotfix.cs:1486`, `1693`).
  C# compilers do not mark `Finalize` as special name, so the flag is never true, the patch gets a
  `ret` (`Hotfix.cs:1647-1650`) and sits before the `try/finally` that calls `base.Finalize()`.
- Smallest fix: test `method.Name == "Finalize" && method.IsVirtual && no parameters`. Then the code at
  `Hotfix.cs:1670-1677` runs for the first time; see the first suspicion below before enabling it.
  Or change the guide to say that the patch replaces the finalizer chain. This one needs the owner.

### 6. `HOTFIX_ENABLE` does not compile in a Linux editor (build break)

- See: `linux_editor_mono_path.sh` (compiles `Hotfix.cs` against `LinuxEditorStubs.cs`; not a Unity
  editor). Observed: `Hotfix.cs(2124,55): error CS0103: The name 'mono_path' does not exist in the
  current context` with `UNITY_EDITOR_LINUX`; no error with `UNITY_EDITOR_OSX` or `UNITY_EDITOR_WIN`.
- Cause: `mono_path` is declared in `#if UNITY_EDITOR_OSX ... #elif UNITY_EDITOR_WIN ... #endif`
  (`Hotfix.cs:2025-2041`) and used at line 2124. `Test/Native/editor_compile_check.py:174-175` has no
  Linux configuration with `HOTFIX_ENABLE`.
- Smallest fix: an `#else` branch for Linux (`Data/MonoBleedingEdge/bin/mono` next to the editor
  executable) and an `editor-linux-hotfix` configuration in the check.

### 7. The injector exits with code 0 on every failure (bad diagnostic)

- See: `injector_exit_code.sh`. A missing input file, `Error:can not find delegate` and
  `inject Exception!` all end with exit code 0.
- Cause: `General/Src/XLuaHotfixInject.cs:92-95` and `Hotfix.cs:1165-1168` catch everything and print.
- Shown by reading only: the Editor does not look at the exit code and logs the tool's output with
  `Debug.Log`; only lines starting with `Warning:` are raised (`Hotfix.cs:2136-2143`). So a failed
  injection is an info line in the console and the player is built without hotfix support.
- Smallest fix: `Environment.ExitCode = 1` on those paths; in the Editor, `LogError` for `Error:` and
  `Exception in hotfix inject` lines and for a non-zero exit code.

### 8. Patched constructors and `params` (wrong value)

- See: `CtorAndParams.cs`.
  1. A constructor patch that returns nothing overwrites the constructor's `out`/`ref` arguments:
     observed 0, the constructor had set 7. The guide says the patch does not replace the constructor's
     logic. Cause: the bridge call at each `ret` copies the Lua results into by-reference arguments
     (`Hotfix.cs:1855-1877` for the generic path; the generated bridges do the same).
     Smallest fix: for constructors, write a by-reference argument back only when Lua returned a
     value for it; or document it.
  2. `Chain() : this(1)`: one `new Chain()` runs the `.ctor` patch twice. `xlua.hotfix(cls, '.ctor')`
     patches every overload and each one calls it at its `ret`. Upstream behaviour; document it, or
     ask the owner.
  3. `HotfixFlag.Inline` and `params`: a call with a null array throws `NullReferenceException` once
     patched (default mode passes zero arguments). Cause: `InParams` reads `ps.Length`
     (`Assets/XLua/Src/DelegateBridge.cs:241-247`). Smallest fix: treat null as empty.

### 9. `xlua.hotfix` calls that silently do nothing (bad diagnostic, minor)

- See: `SilentPatchCalls.cs`.
  1. After `util.auto_id_map()`, a wrong method name for an IntKey type is ignored
     (`Assets/XLua/Src/EmbeddedModules.cs:235-237`, `ipairs(map_info_of_methods or {})`). Field mode
     raises `no field __Hotfix0_<name>`. Fix: raise when the name is not in the map.
  2. A patch value that is not a function (a string, a table) removes the current patch without an
     error (`Assets/XLua/Src/LuaEnv.cs:1345`, `EmbeddedModules.cs:236`). Fix: accept only a function,
     nil or false.
  3. Explicit implementations of generic interfaces (`IGen<int>.G`) are never injected, because
     every method with `<` in its name is skipped (`Hotfix.cs:988`); the guide does not say so. Fix:
     skip compiler-generated names only (`<Name>b__0`, `<Clone>$`), or document it.

## Suspicions (not reproduced)

- Fixing bug 5 by making `isFinalize` true enables `ExceptionHandlers[0].TryStart = Instructions[0]`
  (`Hotfix.cs:1676`, `1915`). Handlers are stored innermost first, so for a finalizer with its own
  `try/catch` the inner region would be stretched to the method start and overlap the outer
  `try/finally`. It should pick the handler whose handler block calls `base.Finalize`.
- IL2CPP with bugs 1 and 2: the injected IL is invalid, so the IL2CPP build may fail for the whole
  player even when no patch is ever applied. Not run.
- Strong-named assemblies: `writeAssembly` passes no key (`Hotfix.cs:1098-1102`), so the injected
  file keeps its public key with a stale signature. Harmless in Unity; a .NET Framework host would
  refuse it. Not run (the fixture needs a signed xLua too).
- `DelegateBridge.Invoke` releases `luaEnvLock` before `ThrowExceptionFromError` reads and pops the
  error from the Lua stack (`DelegateBridge.cs:194-197`). Another thread can use the state in between.
  Inline mode only; a race, not reproduced.
- `XLuaHotfixInject` loads the target with `Assembly.Load` and reads static `[Hotfix]` list fields
  (`XLuaHotfixInject.cs:71-73`, `Hotfix.cs:94-105`). That runs static constructors of the game
  assembly inside the tool, and a type that does not load makes `GetTypes()` throw: nothing is
  injected, exit code 0 (bug 7).
- `HotfixFlag.IgnoreCompilerGenerated`: the generator skips implicitly declared members
  (`HotfixBridges.cs:144-158`), the injector skips members with `[CompilerGenerated]`
  (`Hotfix.cs:980`). A compiler that does not put the attribute on record members would give bug 3.
  Roslyn of .NET SDK 10 does put it there (a record injected and ran).
- No base proxy is made when the base method differs in spelling: a generic base method `F(T)`
  overridden as `F(int)`, or a covariant return (`findOverride`, `Hotfix.cs:1317-1337`, compares full
  names). `base(self):F()` then fails in Lua. Read only.
- `File.Copy(idMapFilePath, idMapFilePath + "." + timestamp)` (`Hotfix.cs:1160`) leaves one more
  file next to the id map at every injection; in Unity that folder is `Resources`. Seen in the
  scratch folders; whether Unity packs these files into the player was not checked.
- WebGL: with a 64 KB stack (Emscripten's default) 200 nested C calls overflow the stack before
  `LUAI_MAXCCALLS` stops them (`webgl_smoke.cpp`: `RuntimeError: memory access out of bounds`).
  256 KB and more are fine in pure Lua. Unity's stack size and the larger frames of IL2CPP code
  between Lua calls (Lua calls C# calls Lua ...) were not measured.

## Looked at and found sound

- Hotfix, ran (Mono and .NET 10 unless noted): try/catch/finally and early returns in constructors
  with `out` parameters; iterators and async methods (the outer method is patched); generic methods
  with `struct` and `class` constraints, a generic virtual with `ref T`; 16 parameters with `ref`,
  `out` and `params`; operators, indexers, event accessors; struct methods and constructors, a
  generic struct, `ValueTypeBoxing`; a static method of a generic type; records without `init`;
  non-generic explicit interface implementations; IntKey with overloads; recursion through a patch;
  errors raised by the Lua function in both modes (the lock is released: another thread patches and
  calls afterwards); un-hotfix with nil; a second `LuaEnv`; `LuaEnv.Dispose` with patches installed
  (throws "try to dispose a LuaEnv with C# callback!", patches keep working).
- ILVerify 9.0 on the injected fixtures: besides bug 1 only "initlocals must be set" for methods
  that had no locals before. Harmless: the added local is always written before it is read.
- The repository's own checks: debug symbols (pdb, mdb, none, unreadable), second injection,
  short branches, the id maps, the iOS flag race under ThreadSanitizer (`hotfix_check.py` passes).
- WebGL, compiled and run in node (`webgl_smoke.cpp`), with wasm exceptions (Unity 6000.6's flags)
  and with Emscripten's JavaScript longjmp: errors through `longjmp`, 64-bit integers, `os.*` and
  `io.*` (`io.popen` says "not supported", `os.execute` is absent), `strtod`, `string.pack`, out of
  memory (a Lua error, the state works afterwards), deep recursion in Lua, in C and in coroutines.
  `Test/Native/webgl_compile_check.py` and `check_pinvoke_abi.py` pass (147 imports defined, 155
  signatures match).
- WebGL, read: every native-to-managed callback type matches its C typedef (`lua_CSFunction`,
  `CSharpWrapperCaller`, `xlua_core_dispatch`, `xlua_core_resolver`); xLua's C files contain no cast
  between function pointer types of different signatures; no thread is started on WebGL
  (`LuaWatchdog.Available` is false there and `LuaEnv` asks for the clock check instead); the
  spin lock and the fence compile to nothing without pthreads; the guides say what WebGL cannot do
  (no synchronous StreamingAssets, Lua 5.5.1 only, no LuaSocket).

## Not run

- Unity: no editor, no IL2CPP, no player on any platform, no browser. The Editor part of
  `Hotfix.cs` (`HotfixInject(string)`, the build callback) was read, and compiled only against
  stand-ins for bug 6.
- Lua 5.3, 5.4 and LuaJIT; Windows and macOS; the iOS native flags outside the repository's test.
- Hotfix a method while it runs and patching from several threads: only what the repository's
  shared-list fixture does. No stress run of my own.
- Strong names, varargs (`__arglist`), `tail.` calls, default interface methods (interfaces are
  skipped by the injector), C# 13 `allows ref struct`, methods with more than 255 parameters.
- `--cecil-dir` (Unity's Cecil 0.11.5): all runs used the NuGet Cecil 0.11.6.
