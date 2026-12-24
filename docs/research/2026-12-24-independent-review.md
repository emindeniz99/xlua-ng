# An independent review before 0.1.0

Date: 2026-12-24. Snapshot: commit `0715ec1` (branch `fix/runtime-leftovers`).
The review read the code without knowledge of earlier work. Nothing was
fixed here.

Host: Linux x64, Lua 5.5.1 (legacy preset), Mono 6.8 with `mcs`, .NET SDK
10.0.401, GCC, CMake, Emscripten 4.0.20 with node 22. No Unity editor, no
IL2CPP, no Windows, no macOS, no phone.

Marks: **[C]** confirmed by a program in the folder
[2026-12-24-independent-review/](2026-12-24-independent-review/) (or by a
command named in the row). **[S]** from the project's own documents, not run
again. **[U]** read in the code, not reproduced. The area files in that
folder use **[P]** (proven), **[D]** (from the documents) and **[O]**
(opinion) for the same idea.

The detail is in six files. Each bug there has its program, the expected
and the observed output, the cause and the smallest fix.

| Area | File | Programs |
|---|---|---|
| C# runtime (bridge, casters, emitted wrappers, API) | [bridge/findings.md](2026-12-24-independent-review/bridge/findings.md) | `bridge/Repro01` to `Repro09` |
| Source generator | [generator/findings.md](2026-12-24-independent-review/generator/findings.md) | `generator/repro/` with `run.sh` |
| Hotfix injection, WebGL | [hotfix/findings.md](2026-12-24-independent-review/hotfix/findings.md) | `hotfix/repro.py` and fixtures |
| Native C | [native/findings.md](2026-12-24-independent-review/native/findings.md) | `native/*.c` |
| Threads | this page, section 1 | `threads/EnvPerThread.cs` |
| Design, first hour, documents, direction | [design/findings.md](2026-12-24-independent-review/design/findings.md) | `design/probes/` |

## Summary, ranked

Crashes and silent wrong data come first. All are [C].

| # | What a user sees | Where | Smallest fix |
|---|---|---|---|
| 1 | Two threads, each with its own `LuaEnv`, crash the process (SIGSEGV) or give `attempt to index a nil value` in `SetCSTable`. Default build, no `THREAD_SAFE` | `Assets/XLua/Core/LuaDLL.cs:147` (`CoreGlobals.strBuff`, one buffer for the process) | Make the buffer `[ThreadStatic]` in every build |
| 2 | `DoString((byte[])null)` in a `try`/`catch`, about 100 times: heap corruption, then a crash | `Assets/XLua/Src/LuaEnv.cs:813-814` | Throw `ArgumentNullException` before the push |
| 3 | A Lua patch that calls `base(self):Method()` under a generic base class aborts Mono, or calls the base of the wrong generic type | `Assets/XLua/Src/Editor/Hotfix.cs:1396-1411` | Build the base call with the type arguments of the real base |
| 4 | After hotfix injection, a method with a ref struct parameter, a `ref` return or an `init` accessor throws on every call (generic type or `Inline` flag) | `Hotfix.cs:1781`, `1841`, `1873`, `1886`, `984` | Skip such methods and report them |
| 5 | `[GCOptimize]` struct with a property or private field: the value is lost between Lua and C# without an error (source generator only; reflection is right) | `General/SourceGenerator/XLua.SourceGenerator/Structs.cs:151-154`, `202-224` | Treat such structs as not packable (`Unassignable`, `:181-198`) and warn |
| 6 | A userdata kept by a Lua `__gc` handler later reads and writes another C# object | `Assets/XLua/Src/StaticLuaCallbacks.cs:201-221`, `ObjectTranslator.cs:1091` | Write -1 into the userdata in `LuaGC` |
| 7 | An exception whose `Message` throws leaves the emitted wrapper: .NET ends the process, Mono skips `pcall` and the env can never be disposed | `Assets/XLua/Src/CodeEmit.cs:1321-1334` | One helper that survives a failing `ToString()` |
| 8 | `new LuaEnv()` ends a .NET process when the only `[CSharpCallLua]` type has a function pointer | generator; see `generator/findings.md` U2 | Skip the type with a diagnostic |
| 9 | Wrong arguments pass silently: `p:Add('a', {})` returns 0, `Take(5)` gives null, `Global.Get<int>` of a string gives 0 | all binding modes; `design/findings.md` 1.3 #14-16, #27 | Check types for single-overload methods; MIGRATING row |
| 10 | `Encoding.UTF8:GetString('abc')` returns `""` on Mono: an overridden overload hides the base overloads | method tables hold only declared overloads | Add inherited overloads of the same name |
| 11 | One unsupported method stops hotfix injection for the whole assembly, and the injector exits 0 | `Hotfix.cs`; `hotfix/findings.md` 3 and 7 | Skip the method, go on, exit non-zero on failure |
| 12 | The `minimal` C# preset with the default native library runs with `io`, `package.loadlib` and sockets, and nothing says so. The UPM package ships this pair on desktop | `Tools/make_upm_package.py:89-91`, `README.md:106` | Export `xlua_build_info()`; check it in `LuaEnv` |

Number 1 is known inside the project (`docs/research/hotfix.md:234-240`).
The user guides say the opposite by silence: `Assets/XLua/Doc/Faq_EN.md:549`
and `XLua_API_EN.md:602` describe one env per thread as the safe way.

Five things found here are already fixed on `fix/unity7-coreclr`, each with
a test: the emitted assembly that did not compile without SDK defines, the
watchdog thread that never ended, C# callbacks held by strong handles (or
not at all), `TypeLoadException` for non-public types in emitted bridges on
CoreCLR, and type lookup that found a stale assembly first. The first of
them is also why `Tools/XLua.Mini.dll` built by `mcs` failed on .NET 10.

## 1. Bugs that were reproduced

### Threads

**One `LuaEnv` per thread is not safe in the default build.** [C]
`threads/EnvPerThread.cs` starts four threads; each makes its own env and
calls a few C# methods in a loop. On Mono 6.8 and .NET 10 it fails within a
second. Every string that crosses the bridge goes through
`CoreGlobals.strBuff` (`LuaDLLBridge.cs:565`, `640`, `736-746`, `1079`;
`LuaDLL.cs:401`). The buffer is per thread only with `THREAD_SAFE` or
`HOTFIX_ENABLE`. So the same code is safe with hotfix on and unsafe with it
off. Fix: a `[ThreadStatic]` buffer always. Cost: one thread-static read per
string; measure with `Test/Native/benchmark.py`. The other choice is a check
in debug builds plus one sentence in the guides.

### C# runtime

Nine programs; see `bridge/findings.md`.

1. `DoString((byte[])null)` leaks a Lua stack slot per call; memory
   corruption after about 100. [C] (summary row 2)
2. An exception whose `Message` throws escapes the emitted wrapper. [C]
   (row 7). The same text pattern is in `MethodWarpsCache.cs`, `Utils.cs`
   and `StaticLuaCallbacks.cs`. [U] for those.
3. A userdata brought back by `__gc` points at another object. [C] (row 6)
4. Two `LuaTable.GetKeys()` enumerators advanced in turn mix their values;
   400,000 enumerators dropped half-way overflow the Lua stack.
   `LuaTable.cs:491-556` keeps the traversal on the shared stack across
   `yield`. [C]
5. An overridden overload hides the base overloads. [C] (row 10). Already an
   owner question in `2026-12-23-binding-mode-fuzz.md`; the `Encoding`
   example is new and common.
6. The documented syntax `CS.Ns.Type(Args)` for generics fails for `Tuple`,
   `Nullable`, `Action`, nested generics and names with a space.
   `LuaEnv.cs:1249-1284`, `ObjectTranslator.cs:1035-1077`,
   `Faq_EN.md:308-320`. [C]
7. .NET only: no emitted interface bridge for `IDisposable` or
   `IEnumerator<T>` (`TypeLoadException`). `CodeEmit.cs:569-570` needs
   `NewSlot`. [C]
8. A boxed struct in an `object` field is shared in reflection mode and
   copied in emitted mode. [C] Owner decision.
9. Lua to C# to Lua recursion on a 256 KB thread stack ends in SIGSEGV on
   Mono; 512 KB gives the proper Lua error. [C] Not run on .NET.

The file also lists a dozen smaller leads without their own program:
collection entries of the wrong type are dropped, `HashSet<int>` from a
table is empty, Lua can write a `const`, `Hashtable` indexing returns nil.

### Source generator

`generator/repro/run.sh <plain|gcm|refl> <langversion> <fixture.cs>` runs
each one. All [C]. Generator files are under
`General/SourceGenerator/XLua.SourceGenerator/`.

- **Wrong data or a crash:** U1 `[GCOptimize]` structs (row 5); U2 function
  pointer in a `[CSharpCallLua]` type (row 8); U3 an emitted wrapper for
  `E<T, U>(T a, U b) where T : U` gives `BadImageFormatException` (runtime,
  not the generator).
- **Build breaks (B1-B8):** a method named `op_Addition` crashes the
  generator (`CS8785`, `Members.cs:701`) and the assembly gets no bindings
  while the build passes; C# 14 extension operators; `typeof` of a tuple
  (`CS8181`, `Wrappers.cs:1492`, `1502`); `__arglist`; `UIntPtr`;
  `[Hotfix]` on a ref struct (`HotfixBridges.cs:124`); a field-less
  `[GCOptimize]` struct under warnings-as-errors (`Structs.cs:665`, `811`).
- **Wrong result (R1-R5):** an internal `[CSharpCallLua]` interface or
  delegate gets no bridge and no diagnostic (`Bridges.cs:124`); extension
  methods are lost when the target type is listed again in a second
  assembly (`Wrappers.cs:659`); a `[Conditional]` method silently does
  nothing; `[OverloadResolutionPriority]` picks another overload than
  reflection; `nuint` members fail.
- **Diagnostics (D1-D4):** `[Hotfix]` on a private nested class is an error
  (upstream allows it: owner question); a `BlackList` entry for a method
  needs exact parameter types and the message does not say so.

### Hotfix injection

`hotfix/repro.py` compiles, injects and runs each fixture. All [C].

1. Base proxy with the wrong generic instantiation (row 3).
2. Invalid IL for ref struct parameters, `init` accessors and `ref` returns
   (row 4).
3. One unsupported method stops the whole assembly, exit code 0 (row 11).
4. A constructor patch is skipped on `switch` branches in optimized builds
   (`Hotfix.cs:1287`).
5. A `Finalize` patch replaces the finalizer chain (`Hotfix.cs:1486`,
   `1693`). Owner decision.
6. `HOTFIX_ENABLE` does not compile in a Linux editor (`mono_path`,
   `Hotfix.cs:2124`, `2025-2041`). Shown with stubs, not with Unity.
7. The injector exits 0 on every failure.
8. A constructor patch zeroes `out`/`ref` arguments; a `this(...)` chain
   runs the patch twice; `Inline` with `params` gives null
   (`DelegateBridge.cs:241-247`).
9. Several `xlua.hotfix` calls do nothing without an error.

WebGL: the library was compiled with Emscripten and run in node. No bug
found. One suspicion about the 64 KB stack. [U]

### Native C

No crash and no memory corruption, also under ASan and UBSan with API
checks, on Lua 5.5, 5.4, 5.3 and a 32-bit build. Six smaller bugs, five of
them in the LuaScript sandbox. All [C].

1. Result handles leak when a memory error hits during result conversion
   (`build/xlua_core_sandbox.c:1221-1231`).
2. A failed coroutine closed with `XLUA_CALL_CLOSE` looks suspended
   (`:1085-1089`).
3. A `require` that fails with a memory error leaves its marker; the next
   try says "loop requiring module" (`:463-481`).
4. `xlua_core_register` tried again after a memory error never reaches
   existing environments (`:815-831`).
5. `load(math.random)` (a C function as reader) is not stopped by the
   instruction or time limit (`:175-186`).
6. `xlua_memory_snapshot` restarts the instruction-limit slice
   (`build/memory_leak_checker.c:1195-1198`, `1225`).

## 2. Suspicions (not reproduced)

All [U]. Each area file has its own list. The ones worth a test:

- The `"c# exception:" + e` pattern of bridge bug 2 in the hand-written
  catch blocks (delegate bridges, `__index`, loaders).
- `SignatureLoader`: the signature does not seem to cover the module name,
  and loaders added after it still run when it returns null.
- `GetKeys` advanced inside another Lua C frame, in a native build without
  bridge checks.
- `ObjectTranslatorPool` keeps the last translator after `Dispose`.
- In a Unity (Mono) player nothing roots a user `LuaCSFunction` given to
  `LuaTable.Set` (`LuaDLLBridge.cs`, `lua_pushstdcallcfunction`). Needs a
  Unity build. `fix/unity7-coreclr` roots them on CoreCLR only.
- WebGL: deep recursion against the 64 KB stack.

## 3. Design

Detail, with every file and line, is in `design/findings.md`. The short
form:

**The first hour.** A newcomer needs CMake, a C compiler, Python and an SDK
before the first "hello". There are no binaries. On .NET the README's own
sample then fails with `No such type: System.Console.WriteLine`, because
`CS.` names are searched only in loaded assemblies. [C]
`Tools/build_tools.py --define XLUA_LUASCRIPT` cannot compile (`mcs` stops
at C# 7). [C] The README never mentions `Tick()`. [C]

**First errors.** 31 common mistakes were tried (`design/probes/Probe.cs`).
The best messages are very good (the thread-owner text, `LuaEnv.cs:171-175`;
every `LuaScript` exception). The worst are raw: `DllNotFoundException`,
`EntryPointNotFoundException` for a preset mix-up, and
`wrong lib version expect:113 but got:N` (`LuaEnv.cs:218-222`). A dot for a
colon gives `NullReferenceException` from generated code. The FAQ quotes a
`CSharpCallLua` message the code does not produce (`Faq_EN.md:100`,
`ObjectTranslator.cs:740`). [C]

**Defaults.** A default `LuaEnv` gives scripts `io.popen`, `os.remove`,
`package.loadlib`, sockets and `CS.System.IO.File`. `Security.md` says so;
the name `legacy` does not. `LuaLibs.Default` means "everything" for
`LuaEnv` and "safe" for `LuaScript` (`Assets/XLua/Core/LuaOptions.cs:157-173`,
`190`). The thread check exists only in the Editor and Development builds
(`LuaEnv.cs:76-82`). [C]

**Public surface.** The bridge assembly has 81 public types; the user API is
about 15. `LuaDLL.Bridge` (133 raw P/Invokes), `ObjectTranslator`,
`StaticLuaCallbacks`, `Utils`, `CopyByValue` and `TemplateEngine` are all
public. Misspelt names stay: `LuaEnv.Memroy` (`LuaEnv.cs:1546`),
`MAIN_SHREAD` (`:54`), `AddBuildin` (`:1424`). `LuaScript` is "preview" in
the README but no attribute says so in code. [C]

**Options.** At least 30 documented C# defines and 26 CMake options
(`docs/MIGRATING.md:181-204`). Eight more defines are in the code and in no
guide (`USE_UNI_LUA` in 17 files with no UniLua in the tree, `SINGLE_ENV`,
`XLUA_ALL_OBSOLETE`, and others). Four pairs undo each other. [C]

**Complexity that does not pay.** 40 `make_*` scripts, several for
platforms nobody can verify (UWP, Switch, 32-bit Linux). `General/vs2013`.
Four Lua versions at equal weight. Documents: four over 4,000 lines; run
logs inside user-facing pages (`Test/README.md`, `docs/MIGRATING.md`).

**Documents that mislead.** [C] unless marked.

- `AGENTS.md:110-111` says the repository is private and CI is manual.
  `ROADMAP.md:255` says it has been public, with CI triggers, since
  2026-10-19.
- `README.md:79` lists .NET as supported; the written steps fail.
- `README.md:106` says `minimal` leaves out `io`, LuaSocket and C module
  loading; on desktop from the package it does not.
- `docs/MIGRATING.md:207` says two presets exist; there are three.
- `Assets/XLua/Doc/Faq_EN.md:3-5` speaks of a "distribution zip".
- The tutorial still names "IIPS IFS".
- `docs/README.md:53-66` reads as a task brief, not as user text.
- `package.json` says Unity 2021.3; the generator cannot run there on
  Windows and Linux (`README.md:174-178`).

**Licence and looks.** `LICENSE.TXT:19-21` has `?` where bullets were lost,
and no line for the fork. The logo is Tencent's artwork
(`README.md:344-345`) next to "not affiliated" (`README.md:17`).
`Assets/XLua/Src/LuaEnv.cs:1018` is not valid UTF-8. Half the runtime files
use CRLF and half LF; there is no `.gitattributes`.

**Test gaps.** No Unity run on Windows or Linux [S]
(`CHANGELOG.md:116-119`). No test asserts the text of a first-error
message. `LuaEnv.AddIniter` and `ThrowExceptionFromError` are public and
untested. Nothing runs two envs on two threads in the default build.
Nothing runs the hotfix injector over unusual C# (generic bases, ref
structs, `init`). The reload test for CoreCLR is new on
`fix/unity7-coreclr` and is in no workflow.

### What would embarrass the project on release day

1. Windows has never run in Unity. [S]
2. Silent wrong values on the first typo (summary row 9). [C]
3. `minimal` on desktop still has `io`, `loadlib` and sockets (row 12). [C]
4. A background thread with its own `LuaEnv` crashes the game (row 1). [C]
5. The .NET console path fails. [C] Half fixed on `fix/unity7-coreclr`.
6. Raw loader exceptions for the most likely install mistake. [C]
7. Hotfix, the feature most upstream users come for, breaks on generic
   base classes and on `Span<T>` parameters (rows 3, 4). [C]
8. The logo and `LICENSE.TXT`. [C]
9. Stale "nothing is published" text, edited by hand in five files
   (`docs/design/release.md:91-106`); `Faq_EN.md:5` is not on that list. [C]
10. Upstream leftovers a visitor meets in minutes: `Memroy`, "this lua env
    had disposed!", the mojibake comment. [C]

### What is good

- `LuaScript`: safe by default, typed exceptions, messages that name the
  fix, a time limit even when none was set. It worked the first time.
- Honesty. The README, CHANGELOG and ROADMAP say what was not tested.
- The source generator: builds in seconds, matches reflection in every
  ordinary probe, and removes upstream's "Generate Code" step.
- The native code: no crash under sanitizers in three Lua versions, and
  errors cross from C# to Lua without `longjmp` over managed frames.
- Supply chain: pinned tools, hashes, an SBOM that checks clean, no dead
  links.
- Two envs never mix their tables or functions; `Dispose` inside a call is
  refused cleanly; the `THREAD_SAFE` build held under four threads.

## 4. Direction

### The five things that would help users most

| # | What | Why | Size | First step |
|---|---|---|---|---|
| 1 | Binaries and a five-minute start | The first hour now goes to tool installs; most visitors leave | Days (`publish.yml` builds everything) | Run the package once in Unity on Windows by hand, fix what breaks, publish the draft |
| 2 | Fix the crashes and silent wrong data of the summary (rows 1-8) | Each is ordinary use, and each fix is small | One to two weeks | Rows 1, 2 and 6: three one-line fixes with their programs as tests |
| 3 | Error messages for the first ten mistakes | The gap between the best and worst message is wide | About a week | Catch `DllNotFoundException` and `EntryPointNotFoundException` at the first P/Invoke and say which file was expected where; add a test per text |
| 4 | Make the library say what it is, and check it | A preset is a promise only if a mismatch fails loudly | Days | Export `xlua_build_info()` (preset, `io`, `loadlib`, LuaSocket, LuaScript, Lua version); compare in `LuaEnv` |
| 5 | Cut the public surface and the option count before 0.1.0 | Every public type and define becomes a promise on release day | One to two weeks | Make `LuaDLL.*`, `ObjectTranslator` and the helper classes internal behind `BindingApi`; add correctly spelt names and mark the old ones `[Obsolete]` |

Next in line: a real .NET package (one SDK-style project, `CS.` names
resolved against referenced assemblies, NuGet with native libraries), and
hotfix injection that skips what it cannot patch and says so.

### What to stop

- Adding defines. Checks follow the build type; fixes need no opt-out.
- Writing run logs into user-facing documents.
- Fixing rare races before a first user has run the package on Windows.
- Carrying platforms nobody can verify (UWP, Switch, 32-bit Linux).
- Keeping four Lua versions at equal weight. Ship 5.5; name the others
  "builds, tested less".
- Treating `legacy` as the default forever. Name the version at which the
  safe set becomes the default.
- Keeping upstream's misspellings while breaking upstream elsewhere.
- Editing five files by hand on release day.

## 5. Decisions for the owner

1. Threads: a `[ThreadStatic]` buffer always, or a debug check plus a
   sentence in the guides.
2. Wrong arguments: raise an error for single-overload methods, legacy
   included? It is a silent wrong value, so the design rules say yes.
3. Inherited overloads: add them to the overload set (bridge bug 5).
4. Boxed structs: copy or share (bridge bug 8).
5. `Finalize` patches: keep the base finalizers (hotfix bug 5).
6. `[Hotfix]` on private nested classes: allowed as upstream, or an error
   as now (generator D1).
7. Internal `[CSharpCallLua]` types: generate bridges for them, or report
   them (generator R1).
8. `minimal` on desktop: ship variant libraries, or change `README.md:106`.
9. The logo, and a copyright line for the fork in `LICENSE.TXT`.
10. Public names: rename now with `[Obsolete]` aliases, or keep.
11. Lua 5.3 and the unverified platforms: keep or retire.

## 6. Not run

- Any Unity editor or player, IL2CPP, Windows, macOS, iOS, Android, a
  browser. Mono 6.14.1 (the pinned version); Mono 6.8 was used.
- LuaJIT in every area. Lua 5.4 and 5.3 outside the native review.
- The `THREAD_SAFE` build, beyond one four-thread smoke test on Mono.
- The repro programs of the C# runtime in a `THREAD_SAFE` build; bridge
  bug 9 on .NET.
- LuaScript coroutine drivers, `LuaBufferRef` and `LuaMemorySnapshot` from
  C# (read only).
- The Linux editor break of `HOTFIX_ENABLE` was shown with stub classes,
  not with Unity.
- The project's own CI workflows. No workflow was started.
- Network checks (that URLs in `package.json` exist).
