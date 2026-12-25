# Research notes

Background research behind xlua-ng design decisions. Each note records the
date, sources and confidence of its claims. Measurements live next to the
build docs; decisions live in [design](../design/).

| Note | Topic |
|---|---|
| [bridge-audit.md](bridge-audit.md) | Hardening review of the C#↔Lua bridge: state Lua can reach, `XLUA_LOCK_METATABLES`, proposals per preset |
| [32-bit-targets.md](32-bit-targets.md) | Which 32-bit (and Android x86) builds are still worth shipping in 2026 |
| [binding-generation.md](binding-generation.md) | Reflection vs generated wrappers (measured), source generators, ILPostProcessor, other bridges |
| [lua-memory.md](lua-memory.md) | Lua memory and leak tools for Unity bridges; plan for a C#-first diagnostics tool |
| [luau.md](luau.md) | Roblox Luau: sandbox, interrupt, CodeGen, measured size; backend verdict and ideas to copy |
| [obfuscators.md](obfuscators.md) | Unity obfuscators and protectors, where xLua breaks under renaming, support tiers |
| [platform-levels.md](platform-levels.md) | Unity's Android minimums, bionic loader features (APS2, RELR, gnu-hash), HarmonyOS, native plugin variant selection |
| [c17-setup.md](c17-setup.md) | Warnings, hardening, sanitizers and reproducibility for our three C files |
| [focus-creative-games.md](focus-creative-games.md) | zlua (Lua inside libil2cpp), ZenTS, luban, obfuz: what they do and what to copy or avoid |
| [hotfix.md](hotfix.md) | xLua hotfix vs ILRuntime, HybridCLR and InjectFix; store policy; what to improve |
| [hotfix-il2cpp-labels.md](hotfix-il2cpp-labels.md) | Tencent/xLua#1064: a constructor hotfix placed inside a finally handler; IL2CPP's undeclared labels, reproduced on 2021.3 and 6000.3, fixed |
| [puerts.md](puerts.md) | Tencent PuerTS 3.x: binding, packaging, native builds, tests; what to copy and avoid |
| [puerts-js.md](puerts-js.md) | PuerTS JS side: watchdog, debugger in dev builds only, async import, .d.ts generator, one API for several backends |
| [tdr.md](tdr.md) | Tencent TDR: what the shipped wrapper is, schema and wire format, alternatives |
| [json-module.md](json-module.md) | Optional JSON module: yyjson, lua-cjson and forks, rapidjson, simdjson, jsmn/cJSON, pure Lua and C# options; measured size, 64-bit and limits fit, ranking for the bridge presets and core |
| [apicheck-runs.md](apicheck-runs.md) | Lua's C API checks on 5.3.6, 5.4.9, 5.5.1 and LuaJIT, every preset, macOS, Linux ASan and Windows MSVC: no assertion; the LuaJIT library check |
| [windows-host.md](windows-host.md) | Windows host runs (windows-host.yml): the .NET Framework's ANSI marshalling (#1081, #1179) and a second ANSI import, LuaJIT without GC64 (dropped), errors through C# callbacks on LuaJIT Win64, MSVC API checks |
| [watchdog-lost-stop.md](watchdog-lost-stop.md) | Why the time-limit watchdog lost its stop on AArch64 (`lua_sethook` from another thread), the fix, and the frame-walk race left open |
| [crash-inventory.md](crash-inventory.md) | Every known way a script or ordinary C# use can crash LuaEnv or LuaScript, with reproductions; fixed: bridges after Dispose (#999), Dispose from a running call, table traversal and `__len` raising from C#; owner questions for the rest |
| [descriptor-wrappers.md](descriptor-wrappers.md) | Spike: descriptor ("ultra") wrappers against the source generator's GCM mode, measured in IL2CPP players (-443 to -447 KB APK at game size); generic virtual methods and auto-properties in xLua's players |
| [core-stop-latency.md](core-stop-latency.md) | Why `TimeLimit` and `Interrupt` stopped seconds late under an `InstructionLimit` (a lost `hookcount` store), the line-event fix, and `Interrupt` without limits; why stops seemed lost under load (an `Interrupt` before the call, a stop during LuaEnv's compile, LuaEnv callbacks from coroutines) |
| [binding-mode-parity.md](binding-mode-parity.md) | The four binding modes (reflection, CodeEmit, source generator plain and GCM) compared call by call: the differences found and fixed, a reflection event crash, owner questions |
| [2026-12-23-lifetime-hunt.md](2026-12-23-lifetime-hunt.md) | What goes wrong when a call comes at an unusual time (`__gc`, `__close`, dying coroutines, limits, threads, `Dispose`): 19 crashes, leaks and wrong states found with random sequences under AddressSanitizer, fixed; the fuzzers; a proposal for a huge `__len` |
| [2026-12-23-binding-mode-fuzz.md](2026-12-23-binding-mode-fuzz.md) | Random C# types, delegates and interfaces run in the four binding modes, and the generator compiled over whole class libraries: what differed, what did not compile, what stays, owner questions; the programs |
| [2026-12-24-first-phone-build.md](2026-12-24-first-phone-build.md) | From nothing to a phone build by the README: what stopped a newcomer, that Unity 6.7 blocks unsigned tarballs, and what only an editor can show |
| [2026-12-25-xlua-c-checks.md](2026-12-25-xlua-c-checks.md) | What each C function of the bridge checks before it reads a userdata or a table of Lua, or gives a metatable, with the test that shows it; what a script reaches in C# with every value in the place of every other |
| [2026-12-24-planted-faults.md](2026-12-24-planted-faults.md) | 248 faults planted in the C glue and the C# side, to see whether the tests notice: 177 noticed, 30 holes (limits, memory, hash seed, a hotfix lock, overloads) that have tests now, 30 without a difference; the standing controls in `Test/Controls` |
| [2026-12-24-independent-review.md](2026-12-24-independent-review.md) | A review before 0.1.0 by a reader new to the code: reproduced bugs in the C# runtime, the source generator, hotfix injection, the native code and threads (each with a program), suspicions kept apart, design and first-hour findings, what would embarrass the project on release day, and five ranked next steps |
| [2026-12-24-independent-review/part-2](2026-12-24-independent-review/part-2/README.md) | The review's second part: fix/source-generator (hidden struct fields, extension methods of late assemblies, the library removal of the minimal preset) and perf/call-steps, with the programs and what was clean |
| [2026-12-24-independent-review/part-3](2026-12-24-independent-review/part-3/README.md) | The review's third part: perf/call-steps at 5b3faba, the member lookups and the trampoline that read Lua's structures without the API, compared with the API path by a random program under sanitizers, and three older faults behind `debug.setupvalue`. |
| [2026-12-24-unity-7-coreclr.md](2026-12-24-unity-7-coreclr.md) | Unity 7 on CoreCLR: each point of Unity's upgrade guide against the code, tested on plain .NET 10 where that can show it; three faults found and repaired |
| [2026-12-24-il2cpp-older-unity.md](2026-12-24-il2cpp-older-unity.md) | The suite, five examples and the soak as IL2CPP code of Unity 2021.3 and 2022.3: `LuaScript` did not build with 2021.3, and the default of a Nullable enum was a random number |
| [2026-12-24-incremental-collector.md](2026-12-24-incremental-collector.md) | The suite, five examples, `LuaScript` and the soak with Unity's incremental collector on three versions, and a search of the heap for missing write barriers: none |
| [2026-12-24-soak.md](2026-12-24-soak.md) | A made-up game for 1,000,000 frames on Mono and .NET: managed, Lua and native memory are flat; why delegates that are dropped without `Dispose` keep a Lua state large |
| [2026-12-24-game-start.md](2026-12-24-game-start.md) | What a game pays when it starts, compiled by IL2CPP on Linux: about 15 ms with generated code, reflection the most expensive step; next to MoonSharp; three cheap improvements with measured gains, done since |
| [2026-12-24-frame-garbage.md](2026-12-24-frame-garbage.md) | The garbage of a frame of a small game in C# and in Lua (5.5.1, LuaJIT), as IL2CPP code on Linux: by cause and by line, what a collection takes, Lua's collector settings; three causes, their fixes and what they gained |
| [2026-12-24-upgrade-from-tencent.md](2026-12-24-upgrade-from-tencent.md) | An old project on Tencent's last version, then with only the library changed: what differs, step by step, with Lua 5.5.1 and 5.3.6; the evidence of UPGRADING.md |
| [2026-12-24-first-game.md](2026-12-24-first-game.md) | A small game written only from the guides, and 65 mistakes made in it: where a new user loses time, ranked, and what was repaired |
| [2026-12-24-frame-calls.md](2026-12-24-frame-calls.md) | The ten most expensive kinds of call between Lua and C# in a frame, as IL2CPP code on Linux, beside plain C#; what vector maths in `xlua.c` saves, why its results are equal to the last bit, and what cannot be halved |
| [2026-12-25-stripped-results.md](2026-12-25-stripped-results.md) | Where Lua gets another value, and no error, in a stripped player: overloads, `new` members, `==`, at Minimal, Medium and High; and how xLua could say so |
| [2026-12-25-inherited-members.md](2026-12-25-inherited-members.md) | What `o:Nop()` and a component's `self.transform.position` cost on IL2CPP, counted by instruction: the base classes are the largest part, and how they can go |
| [2026-12-25-dropped-objects.md](2026-12-25-dropped-objects.md) | What grows when one `LuaEnv` lives for hours: dropped C# objects outran the collector of PUC Lua, the weight that repairs it and its cost, and the wrappers of `xlua.tofunction` |
| [2026-12-25-engines-on-a-phone.md](2026-12-25-engines-on-a-phone.md) | Speed and size on a Moto G Play: the default, the minimal preset and Tencent's xLua, with both of Unity's build settings |
| [2026-12-25-small-blocks.md](2026-12-25-small-blocks.md) | Lua's small objects from glibc, Scudo (Android 11 and later) and jemalloc against a pool, alone and as IL2CPP code: time, and the memory held after a peak; the phone run that turned it on for Android |
| [2026-12-24-table-reads.md](2026-12-24-table-reads.md) | Where the 86 ns of `LuaTable.Get<int>("hp")` went, as IL2CPP code on Linux: the key, the Lua API and the generated C#; one native function that reads the table itself brings it to 32 |
| [2026-12-24-lua-garbage.md](2026-12-24-lua-garbage.md) | What Lua allocates in a frame and which of it xLua causes: structs and handles of C# objects, no closures; why dead handles stop Lua 5.5 for up to 18 ms and what `[GCOptimize]` does about it; what was tried and does not pay |
| [2026-12-24-managed-call-cost.md](2026-12-24-managed-call-cost.md) | Instructions per Lua call into C# with generated bindings (static, instance, property, struct), counted with callgrind on Mono: the three largest managed costs, and how Mono's suspend mode changes the timings |
| [2026-12-24-call-cost.md](2026-12-24-call-cost.md) | A profile of calls between C# and Lua on Mono with generated code: about 50 ns for each step between C# and native code, the byte array of a string, `LuaFunction.Call`; the steps taken out the same day, and the times before and after |
| [2026-12-23-bridge-push-guard.md](2026-12-23-bridge-push-guard.md) | What the try/catch around the argument pushes of a call from C# to Lua costs on Mono: nothing measurable in four binding modes; IL2CPP and WebGL not measured |
| [2026-12-22-nil-struct-arguments.md](2026-12-22-nil-struct-arguments.md) | nil where C# expects a struct, case by case: xlua-ng in every binding mode, upstream, MoonSharp, NLua, tolua, SLua, PuerTS; decided on 2026-10-28, and on 2026-12-22 for nil written to a struct array element |
| [codeql-extended.md](codeql-extended.md) | CodeQL `security-extended` and Trail of Bits' C/C++ queries (owner decision Q67): the pack, vendored results dropped before upload, triage of every result, the Lua 5.4 `lua_gc` argument fix |
| [benchmark-vs-puerts-zlua.md](benchmark-vs-puerts-zlua.md) | xlua-ng (plain, GCM, strict minimal) against PuerTS's Lua backend and zlua with zlua's case list, in IL2CPP players on the moto g play 2024 and the emulator: call costs by case and group, APK sizes, 16 KB alignment; and the object path (2026-10-29): where pushing and reading C# objects spent its time (IL2CPP Type-object lookups under a lock) and five changes that take 30 to 82% off those cases |
| [benchmark-vs-moonsharp-ng.md](benchmark-vs-moonsharp-ng.md) | xlua-ng (plain, GCM, strict minimal) against the owner's MoonSharp fork (C# interpreter, Lua 5.2, source-generated bindings) in IL2CPP players on the moto g play 2024 and the emulator: the fork's 18 pure Lua workloads, zlua's bridge cases, bytes allocated per call, APK sizes; and the pure Lua set on the Mac under .NET 8 and Mono. 2026-10-30: where C#'s `LuaTable` access spent its time (Type and dictionary lookups, the UTF-8 encoder, a `lua_pcall` per field) and five changes that cut a field read from 1.24 µs to 0.25 µs and strings across the bridge by 17 to 45% |
| [android-16kb-dialog.md](android-16kb-dialog.md) | Why Android 16 showed "isn't 16 KB compatible" for aligned 6000.x players (flags kept from an earlier 2021.3 install of the package), how Android decides, empty projects against xLua players per Unity version, what users must do |
| [il2cpp-package.md](il2cpp-package.md) | The UPM package under Unity's own compiler, linker and IL2CPP on Linux x64 without an editor: what each stripping level removes, and the three faults that Medium and High had |
| [il2cpp-suite.md](il2cpp-suite.md) | The 522-case suite in Android IL2CPP players (plain, GCM, strict minimal): every difference from Mono and its cause (host-only fixtures, stripping, generic methods in IL2CPP reflection wrappers, players' [BlackList] rules, the reduced debug library, IL2CPP's empty environment variables) |

Measurements:

- [SIZE.md](../../build/SIZE.md): per-component player size.
- [UNITY_SPIKE.md](../../build/UNITY_SPIKE.md): LINQ, generic sharing, source
  plugins, plugin selection.
- The "Player size" section of [build/README.md](../../build/README.md).

Design: [presets, size flags and the core preset](../design/presets.md).
