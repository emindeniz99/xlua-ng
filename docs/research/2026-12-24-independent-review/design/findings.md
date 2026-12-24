# xlua-ng: design and first-hour review

Date: 2026-12-24. Snapshot: commit `0715ec1` (branch `fix/runtime-leftovers`). The reviewer had not seen the code before.

Machine: Linux x64, Mono 6.8 with `mcs`, .NET SDK 10.0.401, CMake, GCC. No Unity
editor. All paths are relative to the repository root. Probe programs are in
`probes/` next to this file; each has its build and run commands in a header
comment.

Marks: **[P]** proven here (I ran it or grepped it). **[O]** opinion or
judgement. **[D]** taken from the project's own documents, not re-run.

---

## 0. Top findings in one screen

1. [P] The documented .NET route does not work on modern .NET. `Tools/XLua.Mini.dll`
   (built by `mcs`) crashes in `new LuaEnv()` on .NET 10. Built from source it
   runs, but the README's own hello world then fails with "No such type".
2. [P] The `minimal` preset is not checked against the native library. Minimal C#
   with the default library runs without a warning, with `io`, `package.loadlib`
   and LuaSocket all present. The UPM package ships exactly this pair on desktop.
3. [P] Wrong arguments still pass silently. `p:Add('a', {})` returns 0, `p:Add()`
   returns 0, `Take(5)` passes null. Same in reflection and in generated code.
4. [P] First-error messages for the native library are raw: `DllNotFoundException`,
   `EntryPointNotFoundException`, "wrong lib version expect:113 but got:N". None
   says what to do, and the FAQ has no entry for them.
5. [P] A newcomer needs CMake, a C compiler, Python, the .NET SDK and (outside
   Unity) Mono before the first "hello". No binaries exist yet.
6. [P] `LuaScript` is the best part: safe defaults, typed exceptions, clear
   messages. But `Tools/build_tools.py --define XLUA_LUASCRIPT` cannot compile it.
7. [P] Documents have drifted: AGENTS.md says the repository is private and CI is
   manual; CI.md and ROADMAP.md say public since 2026-10-19 with automatic triggers.
8. [P] The public surface is far wider than the user API: 81 public types in the
   bridge assembly, including 133 raw P/Invokes and `ObjectTranslator`.
9. [P] The docs are too long to read: 4 documents over 4,000 lines, 25,000 lines
   of design and research notes, a 2,040-line migration guide.
10. [O] The logo is Tencent's artwork while the README says "not affiliated with
    or endorsed by Tencent". Replace it before a public release.

---

## 1. The first hour

### 1.1 What I did, in order

| Step | Source of the instruction | Result |
|---|---|---|
| Build the Linux library: `(cd build && ./make_linux_lua55.sh)` | README.md:126-131 | [P] Works, 10 s. Output `build/plugin_lua55/Plugins/x86_64/libxlua.so`, 538 KB |
| Build `XLua.Mini.dll`: `python3 Tools/build_tools.py` | General/README.md:25-26 | [P] Works, 2 s, 8 compiler warnings (CS0108 "hides inherited member") |
| Compile and run the Quick start with `mcs` + `mono` | General/README.md:79-93 | [P] Works: prints `hello world` |
| The same on .NET 10, referencing `Tools/XLua.Mini.dll` | General/README.md:10 ("Reference `XLua.Mini.dll`"), README.md:79 (".NET and Mono applications") | [P] **Fails** at `new LuaEnv()` (below) |
| The same on .NET 10, compiling the sources | General/README.md:56-58 ("can also compile the xLua sources") | [P] Builds; the Quick start then **fails** with "No such type" (below) |
| Build the source generator | README.md:161-167 | [P] Works once a `dotnet` is found; 4 s |
| Compile with the generator as analyzer (`csc.dll` command) | General/README.md:37-45 | [P] Works as written |
| Build the UPM package from source | README.md:197-204 | [P] Works; prints a stray `fatal: not a git repository` when the tree is not a git clone |
| `LuaScript` sample | README.md:263-283 | [P] Works on .NET with a library built with `XLUA_LUASCRIPT=ON`; cannot be compiled with Mono's `mcs` |

### 1.2 Where the instructions are wrong, incomplete or out of order

Ranked by how many newcomers they stop.

1. **[P] ".NET applications" does not work as documented.**
   - `Tools/build_tools.py` needs Mono's `mcs` (Tools/build_tools.py:5). The DLL it
     makes targets .NET Framework. On .NET 10:
     ```
     System.MissingMethodException: Method not found: 'System.Reflection.Emit.AssemblyBuilder
       System.AppDomain.DefineDynamicAssembly(System.Reflection.AssemblyName, System.Reflection.Emit.AssemblyBuilderAccess)'.
        at XLua.CodeEmit.get_CodeEmitModule()
        ...
        at XLua.LuaEnv..ctor()
     ```
   - There is no SDK-style project and no NuGet package. `General/vs2013/*.csproj`
     are Visual Studio 2013 projects for .NET Framework 3.5 and 4.0
     (General/vs2013/XLua.Mini.csproj:2,12). A .NET developer must write a project
     file by hand (`probes/SourceBuild.csproj.txt` is the one I wrote).
   - Built from source on .NET 10, the Quick start of General/README.md:79-93 prints:
     ```
     XLua.LuaException: [string "chunk"]:1: No such type: System.Console.WriteLine
     ```
     `CS.` only finds types in assemblies that are already loaded
     (Assets/XLua/Src/ObjectTranslator.cs:276-279). On .NET, `System.Console` is its
     own assembly and is not loaded until C# uses it. Adding one
     `Console.WriteLine` in C# before `DoString` makes the sample work. The same
     trap will hit any type in an assembly not yet touched.
   - The project does run its suite on .NET (`Test/Native/coverage_cs_dotnet.py`),
     so the runtime is fine. Only the user path is missing.

2. **[P] General/README.md is out of order.** "Installation" (line 8) says to
   reference `XLua.Mini.dll`. How to build that file comes 15 lines later, inside
   "Optional code generation" (line 25). The Quick start is the last section
   (line 79) and has no compile or run command. Mono and `mcs` are not named as
   requirements anywhere in that file.

3. **[P] `LuaScript` outside Unity cannot be built with the documented tool.**
   `python3 Tools/build_tools.py --define XLUA_LUASCRIPT` fails with nine errors
   such as `LuaScript.cs(682,18): error CS1644: Feature 'ref structs' cannot be
   used because it is not part of the C# 7.0 language specification`.
   LuaScript.md:19-44 ("Setting up") speaks only of Unity Player Settings.

4. **[P] The toolchain list is never stated in one place.** To reach "hello" in a
   Unity project from this repository a user needs: CMake, a C toolchain (Xcode,
   Visual Studio C++ tools, GCC or the NDK), Python 3, and the .NET SDK for the
   generator (README.md:116-167). `mise` is mentioned only as "the tools are pinned
   in mise.toml". Without `mise` and without `dotnet` on PATH the generator build
   says `no dotnet: run 'mise install dotnet'` (Tools/build_source_generator.py:104),
   which assumes the user knows what mise is.

5. **[P] The Linux build script must run from `build/`.** README.md:126-130 warns
   about it, which is honest, but the script has no shebang and no `set -e`
   (build/make_linux_lua55.sh, 6 lines): a failed `cmake` goes on to `cp`.
   The macOS scripts take `XLUA_BUILD_ROOT`; the Linux and Windows ones do not
   (README.md:137-139). Two conventions for one job.

6. **[P] The README never mentions `Tick()`.** The API reference says it "needs to
   be called periodically, for example in the Update of MonoBehaviour"
   (Assets/XLua/Doc/XLua_API_EN.md:78-84,113). The README sample (README.md:218-246)
   and the Tutorial (0 hits for "Tick") do not call it. A game that follows the
   README releases no Lua references of dropped `LuaTable`, `LuaFunction` and
   delegate objects until `Dispose`.

7. **[P] The Tutorial is upstream's text with old wording.** Examples:
   "Can IIPS IFS be loaded?" (XLua_Tutorial_EN.md:45, a Tencent-internal product),
   "a template Get method" (line 56), "If no code is generated, the
   InvalidCastException error will be reported" (lines 81, 97; in the Editor xLua
   emits the bridge, so this is no longer true there), Windows path separators
   (`XLua\Tutorial\LoadLuaScript\ByString`, line 13). The first code line has no
   semicolon (line 10). It never says how to open the tutorial scenes when xLua
   is installed as a package (they are samples then).

8. **[P] FAQ entry 1 is stale**: "Extract the distribution zip into your Unity
   project directory" (Faq_EN.md:3-5). The release is a UPM tarball.

9. **[O] The README is 345 lines before a user sees code** (the first C# is at
   line 218). Presets, platform tables and migration notes come first. A
   newcomer wants: install, ten lines of code, where to go next.

### 1.3 First errors: what the user sees

All [P]. Output of `probes/Probe.cs` is in `probes/Probe.output.txt`; the
library mismatches come from `probes/Mismatch.cs`.

| # | Mistake | What the user sees | Verdict |
|---|---|---|---|
| 1 | Native library missing | `System.DllNotFoundException: xlua assembly:<unknown assembly> type:<unknown type> member:(null)` from `XLua.LuaDLL.Bridge.xlua_get_lib_version()` | **Embarrassing.** The most common first error. No hint about where the library goes or how to build it |
| 2 | Wrong architecture or a damaged file | The same `DllNotFoundException` | **Embarrassing.** Cannot be told apart from #1 |
| 3 | Old or foreign library (version differs) | `InvalidProgramException: wrong lib version expect:113 but got:N` (Assets/XLua/Src/LuaEnv.cs:218-222) | Poor. Wrong exception type, broken English, no action. CHANGELOG.md:52 promises this check to every migrating user |
| 4 | `core` library with the bridge C# | `System.EntryPointNotFoundException: xlua_get_lib_version` | **Embarrassing.** A preset mix-up shown as a linker error |
| 5 | Bridge library without LuaScript, `new LuaScript()` | `NotSupportedException: this xlua native library has no LuaScript sandbox: build it with XLUA_PRESET=core, or with XLUA_LUASCRIPT=ON for the legacy and minimal presets` | Good. This is the standard the others should meet |
| 6 | Minimal C#, legacy library | **Nothing.** Runs. `io`, `package.loadlib` and `socket.core` are all there | **Dangerous.** See 2.2 |
| 7 | Legacy C#, minimal library | Nothing until a script uses `io` or `socket` | Acceptable, but silent |
| 8 | Lua 5.4 library with default C# | Nothing; `_VERSION` is "Lua 5.4" | Fine |
| 9 | Lua syntax error | `XLua.LuaException: [string "mychunk"]:1: unexpected symbol near '='` | Good. With no chunk name it says `[string "chunk"]`, which names nothing |
| 10 | Runtime error in a module, called from C# | `LuaException: Assets/Lua/game/main.lua:3: attempt to index a nil value (field 'x')` + `stack traceback:` with file and line | Good. File and line appear when the loader sets `filepath` |
| 11 | C# exception under Lua | `LuaException: c# exception:System.InvalidOperationException: boom from C#` + C# frame + Lua traceback | Good content. Style: "c# exception:" with no space. The original exception is flattened into a string, so `InnerException` is lost |
| 12 | Fraction to an `int` | `LuaException: c# exception:XLua.LuaException: [string "chunk"]:1: bad argument #1 to 'SetLevel' (number has no integer representation)` + a C# stack of bridge internals | Poor. Double wrapping; the useful part is in the middle |
| 13 | `p.SetLevel(3)` (dot, not colon) | `c# exception:System.NullReferenceException: Object reference not set to an instance of an object at ..._m_SetLevel` | **Embarrassing.** The classic Lua beginner mistake gets an NRE from generated code. Same in reflection mode |
| 14 | `p:Add('a', {})` (wrong types, one overload) | **No error. Returns 0** | **Embarrassing**, and against AGENTS.md "silent wrong values" |
| 15 | `p:Add()` (missing arguments) | **No error. Returns 0** | Same |
| 16 | `Player.Take(5)` or `Take('x')` (object expected) | **No error. C# receives null** | Same |
| 17 | No matching overload (two overloads) | `LuaException: invalid arguments to Game.Player.Over!` | Fair. Does not list the overloads or the argument types it got |
| 18 | Missing method | `attempt to call a nil value (method 'NoSuch')` | Lua's normal message. Fine |
| 19 | Misspelt field, write | `LuaException: cannot set Levle, no such field` | Good |
| 20 | Misspelt field, read | nil, no error | Lua's normal behaviour; a debug-build warning would help |
| 21 | `CS.Some.Typo` | **A table, not nil and not an error** | Trap. A typo in a namespace surfaces later, somewhere else |
| 22 | `CS.Game.Playr()` | `No such type: Game.Playr` + traceback through `[string "Init"]:51` | Good |
| 23 | `CS.Game.Color.Blue` (no such enum value) | nil | Trap; CHANGELOG.md:74-76 notes it only raises later when passed to C# |
| 24 | `[CSharpCallLua]` missing on a delegate | `InvalidCastException: This type must add to CSharpCallLua: LuaMax` (Assets/XLua/Src/ObjectTranslator.cs:740) | Poor English, no hint. The FAQ heading quotes a different text, "This delegate/interface must add to CSharpCallLua: XXX" (Faq_EN.md:100), so a search for the real message misses it |
| 25 | `require` of a missing module | 20 lines: every searcher, including `/usr/local/share/lua/5.5/...` and `./no/such/module.so` | Noisy. Blank lines between xLua's own searchers. In a game the file-system lines are noise, and they show that a default `LuaEnv` looks for Lua files in the working directory |
| 26 | `Global.Get<int>("missing")` | `InvalidCastException: can not assign nil to int` | Fair |
| 27 | `Global.Get<int>("name")` where name is a string | **Returns 0, no error** | Silent wrong value |
| 28 | `Global.Get<Action>("x")` where x is a number | null, no error | Leads to an NRE later |
| 29 | `Dispose` with a live delegate | `InvalidOperationException: try to dispose a LuaEnv with C# callback!` | Poor. Does not say which delegate or what to do. The FAQ has a good answer (Faq_EN.md:339-359); the message should point to `xlua.util.print_func_ref_by_csharp()` |
| 30 | Use from another thread | A five-sentence `InvalidOperationException` naming both threads, `SetOwnerThread()`, `THREAD_SAFE` and the finalizer trap (Assets/XLua/Src/LuaEnv.cs:171-175) | Very good. Too long for a log line, but it answers every question |
| 31 | Use after `Dispose` | `ObjectDisposedException: this lua env had disposed!` | Clear enough; grammar |

The README's `OnDestroy` pattern (`max = null; luaEnv.Dispose();`) worked 20 times
out of 20 on Mono (`probes/DisposeReadme.cs`). [D] It fails on WebGL in the same
frame (Faq_EN.md:345).

The ones that would embarrass the project, in order: #14-16 (silent wrong
values), #1/#2/#4 (raw loader exceptions), #6 (preset not enforced), #13 (NRE for
dot-versus-colon), #24 (message and FAQ disagree), #3.

`LuaScript` errors (`probes/LuaScriptProbe.cs`) are all good: `LuaSyntaxException:
rules:1: unexpected symbol near '='`, `LuaRuntimeException: rules:1: attempt to
index a nil value (local 't')`, `LuaInstructionLimitException: instruction limit
exceeded`, `LuaMemoryLimitException: not enough memory`,
`LuaRuntimeException: rules:1: InvalidOperationException: host bug`. A script
with no limits set was still stopped by a default time limit. A fresh
`LuaScript` shows the script no `io`, `os`, `require`, `debug`, `CS` or
`string.dump`.

---

## 2. Public API and defaults

### 2.1 Defaults that are unsafe or surprising

1. **[P] A default `LuaEnv` gives scripts the whole machine.** Measured with
   `probes/Defaults.cs` on the default build: `io.popen`, `io.open`, `os.remove`,
   `os.exit`, `os.getenv`, `package.loadlib`, `dofile`, `string.dump`,
   `debug.setupvalue`, `socket.core`, `xlua.private_accessible`,
   `xlua.load_assembly` and `CS.System.IO.File` are all present. Only
   `os.execute` is gone. Security.md:1-33 says this plainly, which is good. The
   README says it in one sentence after the sample (README.md:248-250).
   [O] For a library whose users download hotfix scripts, the safe set should be
   the default and the full set the opt-in. Today it is the other way round, and
   the name `legacy` hides that it is also "least safe".

2. **[P] The `minimal` preset is two switches that nothing ties together.** A C#
   define and a native build option (README.md:106, MIGRATING.md:211-262). I ran
   minimal C# on the default library: no error, no warning, and `io ~= nil`,
   `package.loadlib ~= nil`, `require 'socket.core'` succeeds. The native library
   exports no way to ask what it contains except `xlua_get_lib_version` and
   `xlua_core_version` (build/xlua_exports.txt:84,89). The package builder states
   the consequence: "Only Android and iOS have variant builds ...; on the other
   platforms a minimal project takes the default plugin, which runs the minimal
   C# too" (Tools/make_upm_package.py:89-91). So a Windows, macOS or Linux player
   of a project that chose `minimal` from the package has `io`, `loadlib` and
   LuaSocket. README.md:106 tells the user they are left out.

3. **[P] `LuaLibs.Default` means two things.** For `LuaEnv` it opens every
   library; for `LuaScript` it is `LuaLibs.Safe` (Assets/XLua/Core/LuaOptions.cs:157-173,190).
   One enum value, opposite safety.

4. **[P] `Tick()` is required and nothing reminds the user** (see 1.2 item 6).
   `GC()` is a second name for `Tick()` (Assets/XLua/Src/LuaEnv.cs:1019-1022);
   `FullGc()` is Lua's collector. Three names, two meanings.

5. **[P] The thread check exists only in the Editor, Development builds and
   `XLUA_GENERAL`** (Assets/XLua/Src/LuaEnv.cs:76-82). A release player still
   corrupts memory silently. `HOTFIX_ENABLE` quietly turns on full locking
   (LuaEnv.cs:66-67), so the same code behaves differently with and without
   hotfix.

6. **[P] `Dispose` throws when a delegate is alive** and leaves the env usable.
   Reasonable, but the delegate still works after the failed `Dispose` and the
   message names nothing (1.3 #29).

7. **[P] The first `LuaEnv` costs about 90 ms on this machine, the second 7 ms**
   (`probes/Defaults.cs`, Mono, reflection mode). README.md:248 says to keep one;
   it does not say why.

### 2.2 Things that are public and should not be

[P] The bridge assembly built by `Tools/build_tools.py` exports **81 public
types**. The user API is about 15 of them. The rest:

| Public today | Members | Why it is a problem |
|---|---|---|
| `XLua.LuaDLL.Bridge` | 133 | Raw P/Invokes. Every native export is public API forever |
| `XLua.LuaDLL.Lua` | 56 | Same; `Bridge` hides 6 of its members (CS0108 warnings in the build) |
| `XLua.LuaDLL.xlua_core_call`, `xlua_core_config`, `xlua_core_stats`, `xlua_value` | | Native struct layouts as public types (Assets/XLua/Core/LuaDLL.cs:34-116) |
| `XLua.ObjectTranslator` | 50 | The whole marshalling engine; `LuaEnv.AddIniter(Action<LuaEnv, ObjectTranslator>)` exposes it (Assets/XLua/Src/LuaEnv.cs:733). No test uses `AddIniter` |
| `XLua.StaticLuaCallbacks` (26), `XLua.Utils` (39), `XLua.CopyByValue` (31), `XLua.ObjectCasters`, `ObjectCheckers`, `ObjectPool`, `ObjectTranslatorPool`, `CodeEmit`, `MethodWrap`, `OverloadMethodWrap`, `MethodWrapsCache`, `DelegateBridge`, `DelegateBridgeBase` | | Internals. Generated code mostly goes through `XLua.Binding.BindingApi` already (62 uses in the generator against 8 of `Utils` and 1 each of the others) |
| `XLua.TemplateEngine.*` (4 types) | | Left from the removed generator |
| `XLua.MonoPInvokeCallbackAttribute` | | A copy of a runtime attribute in the public `XLua` namespace (Assets/XLua/Core/LuaTypes.cs:18) |
| `LuaEnv.ThrowExceptionFromError(int)` | | Takes a Lua stack index; no test calls it |
| `LuaEnv.CSHARP_NAMESPACE`, `LuaEnv.MAIN_SHREAD` | | Registry key names as public constants |

[O] Once 0.1.0 is out, each of these is a compatibility promise. Generated code
lives in the user's assembly, so some surface must be public, but it can be one
facade (`BindingApi`) marked `[EditorBrowsable(Never)]`, with the rest internal
plus `InternalsVisibleTo` for tests.

### 2.3 Names

[P] Misspelt or odd public names inherited from upstream:

- `LuaEnv.Memroy` (Assets/XLua/Src/LuaEnv.cs:1546), `LuaEnv.MAIN_SHREAD` (:54),
  `LuaEnv.AddBuildin` (:1424), `LuaEnv.AddIniter` (:733), `GcStepmul`.
- File `MethodWarpsCache.cs` holds class `MethodWrapsCache`.
- `XLua.RawObject` is an interface without the `I` prefix.
- `XLua.LuaTypes` (upstream enum) next to `XLua.LuaType` (new enum,
  Assets/XLua/Core/LuaValue.cs:19).
- `LuaTable`/`LuaFunction` (bridge) next to `LuaTableRef`/`LuaFunctionRef`
  (LuaScript). Same concept, two families.
- `KeyPairsGen` writes `key_ras` and `key_ras.pub` (General/Src/KeyPairsGen.cs).
- Attributes named for the removed generator: `DoNotGenAttribute`, `GenFlag`,
  `ReflectionUseAttribute`, `AdditionalPropertiesAttribute`
  (Assets/XLua/Src/GenAttributes.cs:500-558).

[O] "Breaking changes are allowed" (AGENTS.md) and the project already breaks
upstream in dozens of places. Add correctly spelt names now and mark the old
ones `[Obsolete]`; after 0.1.0 it costs more.

### 2.4 Preview APIs are not marked in code

[P] `LuaScript` is "preview" in README.md:50 and LuaScript.md:10, but no type in
`Assets/XLua/Core` carries `[Obsolete]`, `[Experimental]` or a doc comment that
says so (0 hits for "preview" or "experimental"). A user who finds it through
IntelliSense cannot know.

### 2.5 Scripting defines

[P] A user can set at least **30 documented C# defines**: `XLUA_PRESET_MINIMAL`,
`XLUA_CORE_ONLY`, `XLUA_LUASCRIPT`, `XLUA_NO_LUASCRIPT_EXTRAS`,
`XLUA_NO_COROUTINE_DRIVERS`, `HOTFIX_ENABLE`, `HOTFIX_SYMBOLS_DISABLE`,
`THREAD_SAFE`, `GEN_CODE_MINIMIZE`, `XLUA_NO_GCM`, `XLUA_REFLECTION`,
`XLUA_NO_REFLECTION`, `XLUA_UTIL`, `XLUA_NO_UTIL`, `XLUA_NO_PROFILER`,
`XLUA_NO_TEMPLATE`, `XLUA_NO_SIGNATURE_LOADER`, `XLUA_NO_STREAMING_ASSETS_LOADER`,
`XLUA_NO_LOAD_ASSEMBLY`, `XLUA_LOCK_METATABLES`, `XLUA_RESTRICT_GETMETATABLE`,
`XLUA_LOCK_XLUA_TABLE`, `XLUA_RESTRICT_PRIVATE_ACCESS`, `XLUA_REDUCED_DEBUG`,
`XLUA_STRICT_INT_RANGE`, `XLUA_BRIDGE_CHECKS`, `XLUA_NO_BRIDGE_CHECKS`,
`XLUA_MEMORY_DIAGNOSTICS`, `XLUA_ANDROID_SOURCE_PLUGIN`, `XLUA_GENERAL`
(table at MIGRATING.md:181-204). The native side adds **26 CMake options**
(`build/CMakeLists.txt`, `build/xlua_presets.cmake`).

[P] Eight more are tested in the code and not in the guides or not at all:
`USE_UNI_LUA` (in 17 files; there is no UniLua source in the tree), `SINGLE_ENV`,
`XLUA_ALL_OBSOLETE`, `DISABLE_OBSOLETE_WARNING` (0 guide hits each),
`NATIVE_LUA_PUSHSTRING`, `FORCE_REFLECTION`, `NOT_GEN_WARNING`,
`XLUA_JUST_EXCLUDE_ERROR`.

[P] Pairs that undo each other: `XLUA_NO_UTIL`/`XLUA_UTIL`,
`XLUA_NO_REFLECTION`/`XLUA_REFLECTION`, `GEN_CODE_MINIMIZE`/`XLUA_NO_GCM`,
`XLUA_BRIDGE_CHECKS`/`XLUA_NO_BRIDGE_CHECKS` ("`XLUA_BRIDGE_CHECKS` wins when
both are defined", MIGRATING.md:186). AGENTS.md asks for "no flag without a
reason for both sides"; the inventory has outgrown that rule.

[O] Can a newcomer choose? No. The honest advice today is "set nothing, or set
`XLUA_PRESET_MINIMAL`". The README does say that. The trouble starts on the
second day, when the preset needs `XLUA_UTIL` or `XLUA_REFLECTION` to keep the
project running and the user lands in a 24-row table.

[P] One good guard exists: `BuildDefinesCheck` fails a player build whose defines
differ from the Editor's (Assets/XLua/Src/Editor/BuildDefinesCheck.cs:9-27).
There is no matching guard between the defines and the native library (2.1
item 2).

### 2.6 Assemblies and namespaces

[P] Two assemblies, `XLua.Core` and `XLua`, one namespace `XLua`. `LuaException`,
`LuaOptions` and the P/Invoke class `XLua.LuaDLL.Lua` live in Core and are shared
by `LuaEnv` and `LuaScript`. `LuaScript` exists only with `XLUA_LUASCRIPT` or
`XLUA_CORE_ONLY`. [O] Sound split. The cost is that an asmdef user must
reference both (README.md:154-157) and that `LuaScript` vanishes from
IntelliSense without a define, with no hint why.

---

## 3. Complexity that does not pay for itself

Counts are [P]. "Should go" is [O].

### 3.1 Build scripts

- 40 `build/make_*` scripts, 1,056 lines. Most differ from a sibling in a version
  number only: `diff make_linux_lua54.sh make_linux_lua55.sh` shows 5 changed
  tokens, `make_osx_lua54.sh` against `make_osx_lua55.sh` likewise.
- Naming is not regular: `make_linux64_lua53.sh` but `make_linux_lua54.sh`;
  `make_win64_lua53.bat` and `make_win32_lua53.bat` but `make_win_lua54.bat`
  (which builds both); `make_uwp.bat` (5.3) but `make_uwp_lua54.bat`.
- Two output conventions (`XLUA_BUILD_ROOT` on macOS, iOS, Android; the current
  directory on Linux and Windows; README.md:137-139).
- Candidate: one `build/make.py --platform P --lua V --preset S --output DIR`
  that the CI workflows also call. Depends on it: `.github/workflows/*.yml`,
  README.md, build/README.md, Faq_EN.md:74, MIGRATING.md, Test/README.md.

### 3.2 The matrix

Four Lua versions x three presets x 26 native options x about 30 C# defines x
three binding modes (reflection, generated, generated-minimized) x two layouts
(asmdef, Assembly-CSharp) x two install forms (Assets, UPM). Nobody can test
that, and Test/README.md:3-5 says so. [O] For 0.1.0, name one supported
configuration per platform (Lua 5.5.1, source generator, asmdefs, UPM) and call
everything else "builds, best effort".

### 3.3 Candidates for deletion

| Candidate | Size | What depends on it | Note |
|---|---|---|---|
| `build/make_uwp*.bat` (3), `build/make_nx64_*.bat` (2), `Assets/Plugins/WSA/` (4 `.meta` folders), `UNITY_WSA` branches (34 `#if`), `UNITY_SWITCH` | 5 scripts, 32 KB of metas | README.md:94-95 calls them "not verified by this fork"; CHANGELOG.md:96 "Not included". [D] source-generator.md:4411 already records "UWP ... Dropped" | Shipping unverified scripts invites bug reports nobody can answer |
| `build/make_linux32_*.sh` (2), `make_win32_lua53.bat`, 32-bit Linux | 3 scripts | Not in the README platform table (Linux: x64 only) | |
| `General/vs2013/` (7 `.csproj`, 1 `.sln`, .NET 3.5/4.0, VS 2013) | 40 KB | `Tools/build_tools.py` and `coverage_cs_dotnet.py` read the file lists from them; General/README.md:60-62 already apologises for the name | Replace with one SDK-style project; that also fixes 1.2 item 1 |
| `Test/PrefTest/` | 64 KB | Upstream's perf scene with its own misspelt names (`PeformentTestConfig.cs`); the project has `Test/Native/benchmark.py` | |
| `build/plugin_lua53/`, `build/plugin_luajit/` | one `Info.plist` each | The macOS bundle scripts | Generate the plist in the script |
| `build/luac/` (`make_win32.bat`, `make_win64.bat`, `make_unix.sh`) | 16 KB | compatible_bytecode.md; Lua 5.3 only | The feature (`LUAC_COMPATIBLE_FORMAT`) is 5.3-only and 5.3 is EOL (DEPENDENCIES.md) |
| `Assets/XLua/Src/TemplateEngine/` + the `template` Lua library opened in every Editor `LuaEnv` | 303 lines, 4 public types | `LuaEnv.cs:284-286`; Custom_Generate_EN.md:14. The generator that used it is removed | Keep only if a user asks |
| `Assets/XLua/Src/Editor/Generator.cs` remnants | 732 lines | `ConfigMigration.cs`, `LuaCATSGenerator.cs` use its filters. It still creates a `LuaEnv` in a static initializer (line 140) | Rename and move what is used; the file name promises a generator that is gone |
| `build/memory_leak_checker.c` (leak-checker half) + `General/LuaMemoryLeakChecker/` | 1,274 + 382 lines | SIZE.md:81 "`Assets/XLua/Src` never" calls it; it reads Lua's internal headers; ECOSYSTEM.md:399 says it has gaps. The snapshot half is used by `LuaMemorySnapshot.cs` | Split the file; drop the old checker or make it default OFF |
| `USE_UNI_LUA` (17 files), `SINGLE_ENV`, `UNITY_5`, `UNITY_2017`, `UNITY_2018`, `UNITY_5_6_OR_NEWER`, `UNITY_2017_1_OR_NEWER`, `UNITY_2019_1_OR_NEWER`, `NET_STANDARD_2_0` branches | | Minimum Unity is 2021.3; no UniLua in the tree | Dead `#if` branches |
| `Tools/SourceGenSpike/` | 108 KB | SOURCEGEN_SPIKE.md | A finished experiment kept in `Tools/` |
| `XLuaGenerate.exe` | 245 lines | `--migrate` and `--luacats` only | Rename: it no longer generates |
| LuaSocket in the default library | 268 KB of source, compiled in by default (Security.md:25-29) | `XLUA_LUASOCKET` | [O] Default OFF. Few games need raw sockets from Lua; every game pays the size and the attack surface |
| FAQ entries about Unity 2018, VS 2017 UWP, Unity 5.5 (Faq_EN.md:61-68, 92-94, 122-126) | | | History, not answers |

### 3.4 Signature tools

[P] `SignatureLoader` verifies RSA PKCS#1 v1.5 with SHA-256; `KeyPairsGen` makes
a 3072-bit key; upstream's RSA-1024/SHA-1 files are refused
(Assets/XLua/Src/SignatureLoader.cs:39-42,84, General/Src/KeyPairsGen.cs,
signature.md "Signature format"). That is sound for 2026.

Limits, all stated in signature.md and all still true:
- The signature does not cover the module name: a signed file can be served
  under another name.
- No version or expiry, so an old signed script can be replayed.
- The loader accepts whatever key size the public key has; it sets no minimum.
- It uses `RSACryptoServiceProvider` and CSP blobs (SignatureLoader.cs:59-61),
  a Windows-era API; the private key is written as XML next to the tool.

[O] Either finish it (bind the name, add a version) or mark it "upstream
compatibility, not a security feature". A half-secure feature in a package that
advertises a sandbox is a liability. `XLUA_NO_SIGNATURE_LOADER` should be the
default.

### 3.5 Documents nobody will read

[P] Lines: `docs/design/core-luascript.md` 4,543; `docs/design/source-generator.md`
4,421; `Test/README.md` 4,361; `docs/MIGRATING.md` 2,040; `build/README.md` 1,515;
`docs/design/presets.md` 1,254. `docs/research` has 48 files and 14,260 lines;
`docs/design` 11,108 lines. The runtime C# is 28,209 lines: there is more prose
about decisions than code.

[P] These are logs, not guides. Test/README.md mixes "how to run" with dated run
records ("Verification round of 2026-10-28", run numbers, commit hashes).
MIGRATING.md's main table has rows about races that occur "once in about a
million conversions" (MIGRATING.md:163) next to rows every user must act on.
CHANGELOG.md does carry a ten-item short list, which is the right idea.

[O] Split each: a short page for users (what to run, what to change) and an
append-only log (`docs/log/`) for the record. Keep the record; stop linking it
as documentation.

### 3.6 The same fact in several places, and where it drifted

All [P].

| Fact | Says one thing | Says another |
|---|---|---|
| Is the repository private, is CI manual? | AGENTS.md:110-111 "workflows are manual (`workflow_dispatch`) while the repository is private" | .github/CI.md "Since the repository went public (2026-10-19), `build.yml` runs on pushes ..."; ROADMAP.md:255 "The repository is public since 2026-10-19: the CI triggers are back". The workflow files have `push` and `pull_request` triggers (`build.yml`, `codeql.yml`, `docs.yml`, `meta.yml`, `native-build.yml`, `analysis.yml`) |
| How many presets | README.md:103-107: three (`legacy`, `minimal`, `core`) | MIGRATING.md:207-208: "Two exist" |
| Are the design docs implemented | AGENTS.md:16 and docs/README.md:39: "Plans, not implemented yet" for `presets.md` | presets.md:3-6: "`legacy` and `minimal` are implemented (2026-10-18)" |
| What the package holds for `LuaScript` | README.md:257-259: "only the `core` library, for Android and iOS" | release.md:19: Android and iOS get "`minimal` and `core` variants" (not a contradiction on `core`, but the README hides that `minimal` variants exist) |
| The CSharpCallLua message | Faq_EN.md:100: "This delegate/interface must add to CSharpCallLua: XXX" | Code: "This type must add to CSharpCallLua: " (ObjectTranslator.cs:737-740, 887-889; CodeEmit.cs:536) |
| Unity patch versions tested | ROADMAP.md:24-25: local runs on 6000.3.21f1 and 6000.6.6f1 | `.github/workflows/unity-matrix.yml:137,144`: 6000.3.27f2 and 6000.6.7f1, which have never run |
| Version | `VERSION`: `0.0.1-dev`; CHANGELOG.md:18: `0.0.1-dev (unreleased)` | ROADMAP.md:260 and release.md:233: the release is `0.1.0`. Consistent as a plan; release.md:91-106 lists five files to edit by hand at release time |

---

## 4. Documents that mislead or are stale

### 4.1 Checked and found correct

- [P] Every relative link and anchor in the 82 tracked Markdown files I checked
  (all except the vendored Lua trees) resolves, apart from two duplicate-heading
  anchors (`docs/design/backlog.md` to `../research/c17-setup.md#hardening-1`,
  `docs/research/descriptor-wrappers.md` to `#recommendation-1`) that depend on
  the renderer's numbering.
- [P] Every menu name in the guides exists as a `MenuItem` in the code (13 items).
- [P] `python3 Tools/dependencies.py --check` reports "dependency inventory is up
  to date".
- [P] The README Linux build command, the generator build command, the `csc`
  command of General/README.md:37-45 and the package build command run as
  written.
- [P] Minimum OS versions agree between README/CHANGELOG and the scripts
  (iOS 15.0 `make_ios_lua55.sh:39`, macOS 12.0 `make_osx_lua55.sh:13`,
  Android API 23 `CMakeLists.txt:966`).
- [P] `VERSION`, the CHANGELOG heading and the built `package.json`
  (`"version": "0.0.1-dev"`) agree.

### 4.2 Wrong or misleading

1. [P] README.md:79 "Outside Unity: .NET and Mono applications". True for Mono.
   For .NET it needs steps that are not written and the sample fails (1.2 item 1).
2. [P] README.md:106 says the `minimal` preset is "without ... LuaSocket, `io`,
   most of `os`, C module loading". On desktop players from the package it is
   with all of them (2.1 item 2).
3. [P] AGENTS.md:110-111 and AGENTS.md:16 are stale (3.6).
4. [P] MIGRATING.md:207 "Two exist" (3.6).
5. [P] Faq_EN.md:3-5 "Extract the distribution zip" (1.2 item 8).
6. [P] Faq_EN.md:100 quotes a message the code does not produce (3.6).
7. [P] XLua_Tutorial_EN.md:81,97 "If no code is generated, the
   InvalidCastException error will be reported": not in the Editor
   (Faq_EN.md:104 says the Editor emits the bridges).
8. [P] CHANGELOG.md is written as if 0.1.0 were out ("Download
   `com.xlua-ng.xlua-<version>.tgz` below", line 105) while README.md:23-25 says
   nothing is published. Correct for a prepared release, but five files must be
   edited by hand on the day (release.md:91-106) and nothing checks that they
   were. The README badge "status: work in progress" (README.md:8) and the banner
   are among them.
9. [P] README.md:13 shows a `native-build` status badge. If that workflow has not
   run on `main` lately the badge shows "no status".
10. [P] docs/README.md:53-66 "Documentation language policy" is a list of
    instructions to contributors ("Translate Chinese code comments into clear,
    technically accurate English"). It reads as a task brief pasted into the
    user documentation index.
11. [P] `Tools/make_upm_package.py` prints `fatal: not a git repository` when run
    from a source archive, then succeeds. Looks like a failure.
12. [P] The package's `changelogUrl` is `.../xlua-ng/changes/` on the docs site.
    I could not check that the page exists (no network use in this review).

### 4.3 Licence and attribution

1. [P] `LICENSE.TXT` lines 19-21 begin with `?` where a bullet character was
   lost (`?Redistributions of source code must retain ...`). It is the file that
   goes into every release archive (release.md:26-30).
2. [P] `LICENSE.TXT` has no copyright line for the fork's own contributors. It
   opens with "Tencent is pleased to support the open source community by making
   xLua available" and "If you have downloaded a copy of the xLua binary from
   Tencent" (lines 1-4). `package.json` names "xLua-NG contributors" as author.
   [O] Keep Tencent's notice unchanged, and add the fork's own line above it, so
   that readers do not take the fork's binaries for Tencent's.
3. [P] The notices for Lua, LuaJIT, LuaSocket, Mono.Cecil, lua-snapshot, luaunit
   and ios-cmake are present (LICENSE.TXT:8-54). `build/luajit-2.1/COPYRIGHT` and
   `build/luasocket/LICENSE` are kept.
4. [P] The logo. README.md:344-345: "The logo ... is Tencent's original xLua
   artwork". docs/source/README.md:108-112: it came from a site theme marked
   "Copyright 2017 Tencent All Rights Reserved". README.md:17: "not affiliated
   with or endorsed by Tencent". [O] The MIT licence of the code does not clearly
   cover a logo from a theme with an all-rights-reserved notice, and using
   another company's mark while disclaiming affiliation is the kind of thing that
   gets a takedown request. Make a new mark before the release.
5. [P] The package name is `com.xlua-ng.xlua`. UPM names read as reversed
   domains. [O] If nobody on the project controls `xlua-ng.com`, note that the
   name is permanent once published (source-generator.md:2071 says so too).
6. [P] `Assets/XLua/Src/LuaEnv.cs` is not valid UTF-8: line 1018 holds a GBK
   comment that shows as `//����API`. 26 of the 53 runtime files use CRLF and 27
   use LF; there is no `.gitattributes` or `.editorconfig`. Cosmetic, but it is
   the first file a curious user opens.

---

## 5. Test gaps

### 5.1 What runs automatically

[P] From `.github/workflows/*.yml` and .github/CI.md:

| Workflow | Trigger | Covers |
|---|---|---|
| `build.yml` | push touching `build/` | Native builds |
| `native-build.yml` | pull requests | Native builds and the managed suite on Linux |
| `windows-host.yml` | pull requests and pushes that touch its inputs | Windows host checks |
| `codeql.yml` | push to `main`, pull requests, weekly | Static analysis |
| `analysis.yml` | `coverage` job on push and pull requests; the rest manual | Coverage; sanitizers and fuzzing are manual |
| `docs.yml`, `meta.yml` | push | Site, `.meta` files |
| `unity-matrix.yml` | **manual**, and has **never run** on hosted runners (README.md:76, ROADMAP.md:9-18) | Everything that needs Unity |
| `publish.yml` | manual | Release; one dry run passed on 2026-12-22 (release.md:3-4) |

The brief I was given said "all workflows are manual". That matches AGENTS.md
and is no longer true.

### 5.2 Never run automatically

- [D] Any Unity editor or player. The editor suite last ran in October 2026, by
  hand, on macOS arm64 (CHANGELOG.md:123-127).
- [D] "More than 40 fixes in the runtime, the source generator and the Lua
  sources" made in December 2026 have not run in any Unity version
  (CHANGELOG.md:123-127).
- [D] The exact Unity versions pinned in the matrix (3.6 above).

### 5.3 Platforms in the README table that never ran a real player

[D] From README.md:84-92 and CHANGELOG.md:114-131:

| Platform | State |
|---|---|
| Windows (x64, x86, ARM64) | No Unity Editor and no player has ever loaded the DLL. x86 passed an export check only |
| Linux x64 | No Unity Editor or player |
| OpenHarmony | A static smoke test; no player |
| iOS | Simulator only; never an iPhone |
| macOS | Mono players; no IL2CPP player; no Intel Mac |
| WebGL | One Development player on one Unity version; no release build from the package; not with generated bindings |
| Android | Emulator and one phone. The only platform with a real device |

[O] Windows is where most Unity developers work. Releasing a package whose
Windows DLL has never been loaded by Unity is the largest single risk of 0.1.0.

### 5.4 Public API without tests

[P] I grepped `Test/` and `General/Src` for each public method of `LuaEnv`,
`LuaTable`, `LuaFunction` and `LuaOptions`. Coverage is broad: `DoString`,
`LoadString`, `AddLoader`, `Alias`, `Tick`, `GC`, `FullGc`, `GcStep`, limits,
`Interrupt`, `SetOwnerThread`, `NewTable`, `GetInPath`, `SetInPath`, `ForEach`,
`GetKeys`, `SetMetaTable`, `SetEnv`, `Cast` all have several files. Not found:

- `LuaEnv.AddIniter`: 0 test files.
- `LuaEnv.ThrowExceptionFromError(int)`: 0 test files.
- `LuaFunction.Action<T>` / `Action<T1,T2>`: 2 files; `LuaEnv.Memroy`: 3;
  `LuaOptions.ScriptDefaults`: 3; `StopGc`: 5; `RestartGc`: 6.

What is not tested is not the API but the **paths around it**:

- [P] The user path on .NET (1.2 item 1). The suite runs on .NET through its own
  generated project, so the failure of the documented path was not seen.
- [P] Defines against native library (2.1 item 2). `presets_check.py` checks each
  side against the preset table, not one side against the other at run time.
- [P] The first-error messages of 1.3. A message is user interface; none of the
  raw ones is asserted anywhere I could find.
- [P] The README samples. Nothing compiles the code blocks of README.md or the
  guides.

### 5.5 A minimal release gate

[O] Before any tag:

1. On Windows, macOS and Linux, with the oldest and newest supported Unity:
   install the release tarball into an empty project, run the README sample, run
   the editor suite, build and start one IL2CPP player. Windows must be on the
   list.
2. The managed suite in the three binding modes on the release commit
   (`Test/Native/run_managed.py`, with and without `--source-gen` and
   `--source-gen-minimize`), and the native checks.
3. One Android IL2CPP player on a device and one iOS player in the Simulator,
   from the tarball.
4. A "docs compile" check: the code blocks of README.md, General/README.md and
   LuaScript.md build and run.
5. A check that the five hand-edited release files (release.md:91-106) no longer
   say "nothing is published".
6. A list of what was not run, in the release notes. CHANGELOG.md already has
   that section ("Not tested yet"); keep it honest.

---

## 6. Release-day embarrassment list

Ranked by likelihood times damage. Each was verified as marked.

1. **[D, by the project's own record] Windows was never run in Unity.** The first
   Windows user is the first test (CHANGELOG.md:116-119, release.md "No Unity
   process has loaded the Windows or Linux plugin yet").
2. **[P] Silent wrong values on the first typo.** `p:Add('a', {})` returns 0;
   `Global.Get<int>` of a string returns 0; a number passed for an object becomes
   null (1.3 #14-16, #27). A project that advertises "fixes for upstream bugs"
   and "hardening" will be judged on this within the hour.
3. **[P] `minimal` on desktop still has `io`, `loadlib` and sockets** (2.1 item
   2). A security-minded user who checks will lose trust in the other claims.
4. **[P] The .NET console path fails twice** (1.2 item 1), though the README
   lists .NET as supported.
5. **[P] Raw `DllNotFoundException` / `EntryPointNotFoundException` / "wrong lib
   version expect:113 but got:"** for the most likely install mistakes, with no
   FAQ entry (0 hits for `DllNotFound` in `Assets/XLua/Doc`; one passing mention at MIGRATING.md:500).
6. **[P] Unity 2021.3 on Windows and Linux cannot run the generator**, yet
   `package.json` says `"unity": "2021.3"` and the badge says "Unity 2021.3+".
   The README explains it (README.md:174-178) but the Package Manager will not.
   An IL2CPP build there fails. [O] Say "2022.3+" and list 2021.3 on macOS as a
   footnote.
7. **[P] "The December changes have not run in any Unity version"**
   (CHANGELOG.md:123-127). Honest, and it will be quoted.
8. **[P] The logo is Tencent's** (4.3 item 4), and `LICENSE.TXT` has `?` for
   bullets and no line for the fork (4.3 items 1-2).
9. **[P] Stale release-day text**: "Work in progress ... nothing is published"
   (README.md:23), the orange status badge (README.md:8), SECURITY.md:3 "has no
   release yet", Faq_EN.md:5 "ships no prebuilt native plugins", LuaScript.md:17
   "can still change before the first release". All edited by hand
   (release.md:91-106), one of them (Faq_EN.md:5) is not on that list.
10. **[P] Upstream leftovers a visitor meets in minutes**: `LuaEnv.Memroy`,
    `MAIN_SHREAD`, `AddBuildin`; "This type must add to CSharpCallLua"; "this lua
    env had disposed!"; the tutorial's "IIPS IFS"; a mojibake comment in
    `LuaEnv.cs`; `General/vs2013`.

Also likely, lower rank: `LuaScript` in the Editor does not work from the
package (CHANGELOG.md:130-131), so the README's sandbox sample fails for every
desktop user with a `NotSupportedException`; the hotfix tools are a separate
download (README.md:213-215); LuaJIT has no Windows build in the release
(CHANGELOG.md:95); the security contact is a GitHub form only (SECURITY.md:7-9),
which is acceptable.

---

## 7. What is good

1. **[P] `LuaScript`.** Safe by default (no `io`, `os`, `require`, `debug`, `CS`;
   a time limit even when none is set), typed exceptions per limit, messages that
   name the fix, an API (`Register<T, TResult>`, `Call<T>`, `using`) that reads
   like modern C#. It worked the first time on .NET 10 once built.
2. **[P] Honesty.** The README, CHANGELOG and ROADMAP say what has not been
   tested, what is preview and what a `LuaEnv` exposes (Security.md:1-33). That is
   rare, and it made this review possible.
3. **[P] The source generator.** It built in seconds, ran as documented with
   plain `csc`, and behaved the same as reflection in every probe. Removing the
   "Generate Code" menu removes upstream's most common source of support
   questions.
4. **[P] Supply chain and build hygiene.** Pinned tools, SHA-512 on every
   download, a generated dependency inventory and SBOM that check clean,
   reproducible tarballs, native builds in 10 seconds, no dead links in 82
   documents.
5. **[P] Some messages are excellent** and show the house style to copy: the
   thread-owner error (LuaEnv.cs:171-175), "has no generated bindings ... Mark it
   [LuaCallCSharp], or add [assembly: XLua.LuaCallCSharp(typeof(...))]", the
   LuaScript library check. Lua errors carry file, line and traceback.

---

## 8. Direction

### 8.1 What would help users most, ranked

1. **Binaries and a five-minute start.** *Why:* today the first hour is spent
   installing CMake, a compiler, Python and an SDK; most visitors will leave.
   *Size:* days, since `publish.yml` already builds everything. *First step:*
   run the package on Windows in Unity by hand (release.md step 5), fix what
   breaks, then publish the draft. Rewrite the README top to: install the
   tarball, paste ten lines, press Play.

2. **Error messages for the first ten mistakes.** *Why:* 1.3 shows the gap
   between the best and the worst messages in one code base. *Size:* about a
   week. *First step:* wrap the first P/Invoke in `LuaEnv` and `LuaScript` in a
   `try` that turns `DllNotFoundException` and `EntryPointNotFoundException`
   into one exception saying which file was expected where, for which platform,
   and the FAQ link. Then: argument type errors for single-overload methods
   (fix 1.3 #14-16, with a MIGRATING row), dot-versus-colon, and the Dispose
   message. Add a test that asserts each text.

3. **Make the library say what it is, and check it.** *Why:* presets are a
   promise only if a mismatch fails loudly. *Size:* days. *First step:* export
   one function, for example `xlua_build_info()`, returning a bit mask (preset,
   LuaSocket, `io`, `loadlib`, LuaScript, Lua version). `LuaEnv` compares it
   with the C# defines and throws on a mismatch that weakens what the user
   asked for. Then either ship `minimal` variants for desktop or change
   README.md:106 to say where the preset is native and where it is C# only.

4. **A real .NET package.** *Why:* the README claims .NET; LuaScript is useful
   to server and tool developers who will never open Unity. *Size:* one to two
   weeks. *First step:* one SDK-style `XLua.csproj` (netstandard2.1) replacing
   `General/vs2013`, used by `build_tools.py` and the tests; resolve `CS.` type
   names against referenced assemblies, not only loaded ones; then a NuGet
   package with `runtimes/<rid>/native` libraries.

5. **Cut the public surface and the option count before 0.1.0.** *Why:* every
   public type and every define becomes a promise on release day. *Size:* one
   to two weeks. *First step:* make `LuaDLL.*`, `ObjectTranslator`,
   `StaticLuaCallbacks`, `Utils`, `CopyByValue`, `ObjectCasters`, `ObjectPool`
   and `TemplateEngine` internal behind `BindingApi`; add correctly spelt names
   and `[Obsolete]` the old ones; delete the eight undocumented defines; mark
   `LuaScript` with an analyzer-visible "preview" attribute.

Next in line: a user-facing docs pass (one page each for install, first script,
loading files, calling C#, hotfix, sandbox; the logs moved out of sight), and
running `unity-matrix.yml` once so that the claim "tests" in README.md:61-63
holds for Unity too.

### 8.2 What to stop doing

- Stop adding defines. Each new one multiplies a matrix that is already
  untestable. Checks follow the build type; behaviour fixes need no opt-out
  (AGENTS.md already says this).
- Stop writing run logs into user-facing documents. Test/README.md and
  MIGRATING.md are unreadable because they are also diaries.
- Stop fixing one-in-a-million races before the first user has run the package
  on Windows. The December list (40 fixes, none run in Unity) shows the order
  of work has drifted from what users will hit.
- Stop carrying platforms nobody can verify (UWP, Switch, 32-bit Linux). Delete
  the scripts; bring them back when someone with the hardware asks.
- Stop keeping four Lua versions at equal weight. Ship 5.5; keep LuaJIT and 5.4
  as "builds, community-tested"; retire 5.3 (EOL since 2020) with a date.
- Stop treating the `legacy` preset as the default forever. Set a version at
  which the safe set becomes the default and `legacy` the opt-in.
- Stop keeping upstream's misspellings for compatibility while breaking
  upstream in the changelog's ten other ways.
- Stop hand-editing five files on release day. Derive the "nothing is
  published" texts from `VERSION`, or check them in `publish.yml`.

---

## Appendix: probe programs

| File | Shows |
|---|---|
| `probes/Probe.cs`, `probes/Probe.output.txt` | The first-error table of 1.3 (Mono, reflection mode; the generated mode gave the same lines apart from C# frame names) |
| `probes/Mismatch.cs` | Library against defines: the rows 3 to 8 of 1.3 |
| `probes/Defaults.cs` | What a default `LuaEnv` exposes; cost of the first `LuaEnv` |
| `probes/DisposeReadme.cs` | The README `OnDestroy` pattern; the missing `[CSharpCallLua]` message |
| `probes/LuaScriptProbe.cs` | `LuaScript` errors and defaults |
| `probes/SourceBuild.csproj.txt` | The project file a .NET user has to write today; reproduces "No such type: System.Console.WriteLine" with the Quick start |

Not tested in this review: anything in Unity, any platform other than Linux
x64, LuaJIT, Lua 5.3, hotfix injection, the release workflow, and whether the
URLs in `package.json` and the README resolve.
