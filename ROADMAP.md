# Roadmap

Open work for xLua-NG, roughly in priority order. Finished work is in the git
history; current dependency versions are in [DEPENDENCIES.md](DEPENDENCIES.md),
and checked upstream Tencent/xLua issues in [UPSTREAM.md](UPSTREAM.md).

## Verification that needs real hardware or licences

Each item says what is left and where the runs that passed are recorded.

- **Unity CI** (`unity-matrix.yml`): waits for the owner to add the
  `UNITY_LICENSE`, `UNITY_EMAIL` and `UNITY_PASSWORD` secrets; the commands
  are in [CI.md](.github/CI.md#manual-run-checklist). Its automatic triggers
  have been off since 2026-12-22 and stay off until the secrets exist and a
  manual run passes. None of it has run on hosted runners: the
  editor suite with the `--hotfix`, `--csharp12`, `--roslyn-sdk` and
  `--fast-enter-play-mode` variants, and `hotfix-il2cpp`, the Android IL2CPP
  hotfix player on 2021.3.45f2 and 6000.6.6f1 (owner's decision of
  2026-10-18, for [#1064](https://github.com/Tencent/xLua/issues/1064)).
- **The Unity editor suite without Generate Code** (source generator
  milestone M11): passed on 2021.3.45f2, 2022.3.62f3, 6000.0.85f1,
  6000.3.21f1 and 6000.6.6f1 in modes `sourcegen` and `reflection`, on
  6000.3 also with `--package`, `--roslyn-sdk`, `--build-target iOS`, the
  strict minimal preset and the minimal preset with `XLUA_REFLECTION`, on
  6000.6 with `--csharp12` and `--langversion latest` (2026-10-28,
  [Test/README.md](Test/README.md#after-m11-on-every-local-editor-2026-10-28)).
  After the day's merges, main at `a2f8ad12` passed again on 6000.3.21f1
  (`sourcegen`, `reflection`, strict minimal, `--hotfix`, and
  `hotfix_player.py`), 2021.3.45f2 and 6000.6.6f1 (`sourcegen`), with the
  host, container and player checks of the
  [verification round](Test/README.md#verification-round-of-2026-10-28).
  Left: `compile_time.py`; the device examples (`Test/Examples`);
  `--build-target WebGL` (no local WebGL module for 6000.3 or 6000.6); the
  Linux and Windows editors. On macOS arm64, 2021.3 and 2022.3 need Rosetta 2,
  because their Package Manager server is x86_64 only.
- **iOS on an iPhone** (development signing): waits for the hardware. The
  iOS players from the current sources ran only in the iOS 27.1 Simulator,
  from Unity 6000.3.21f1: legacy, minimal Development and release, the source
  generator and core-only
  ([Test/MobileSmoke/README.md](Test/MobileSmoke/README.md#2026-10-18-ios-players-in-the-simulator)).
  The core-only player's iOS size (device SDK, compiled unsigned) was
  measured on 2026-10-19: +242,243 bytes of `.app` zip at Minimal stripping
  and +173,513 at High ([build/SIZE.md](build/SIZE.md#the-core-only-player-on-ios)).
  Unity 2021.3's simulator players are x86_64 only and do not run on the
  arm64-only iOS 27.1 runtime. `native-build.yml` and `publish.yml` build the
  simulator libraries since 2026-10-18 (owner's decision;
  [build/README.md](build/README.md#ios-simulator)); `native-build.yml`'s
  iOS jobs built and checked them in run 39170081830 (2026-10-18, main at
  `d57eb884`), and `publish.yml` in run 51135058714 (2026-12-22).
- **An Android phone with 16 KB pages**: waits for the hardware. 16 KB pages
  ran only on the Android 16 emulator (`xlua16k`); the phone runs (moto g
  play 2024, Android 14) have 4 KB pages
  ([Test/MobileSmoke/README.md](Test/MobileSmoke/README.md#recorded-validation)).
- **Player modules that are not installed locally**: Android for
  6000.3.26f1, and WebGL for 6000.6.6f1, 2022.3.62f3 and 2021.3.45f2. The
  2026-10-18 Android and WebGL players used 6000.3.21f1 and 6000.6.4f1.
  6000.6.6f1 has had its Android module since 2026-10-31 (SDK, NDK r27c and
  OpenJDK shared with 6000.6.4f1, which has the same versions); its first
  ARM64 IL2CPP smoke APK built, not yet run on a device. Waits for the owner
  to install the modules (or for the Unity CI).
- **Source generator in players**: Android ARM64 IL2CPP players from
  6000.3.21f1 passed on the emulator (release and Development, Minimal and
  High stripping, the GCM mode, from the UPM package, and after M11), and a
  minimal Development player passed on the moto g play 2024
  ([Test/MobileSmoke/README.md](Test/MobileSmoke/README.md#recorded-validation);
  sizes in [build/SIZE.md](build/SIZE.md)). Left: players from other Unity
  versions, an iPhone (a Development player passed in the iOS Simulator),
  WebGL, and the GCM mode on iOS and WebGL (a release player with the
  generator in GCM mode, the strict minimal one below, passed on the phone
  on 2026-10-28). The strict minimal preset (no reflection fallback, the generator
  binding everything the smoke uses) passed in a release and a Development
  player on the emulator on 2026-10-28
  ([Test/MobileSmoke/README.md](Test/MobileSmoke/README.md#2026-10-28-strict-minimal-players));
  its release player passed again on the emulator and, as the first release
  player of the preset on a phone, on the moto g play 2024 in the
  verification round of the same day
  ([Test/MobileSmoke/README.md](Test/MobileSmoke/README.md#2026-10-28-the-final-verification-round));
  left for it: High stripping, iOS and WebGL.
- **UPM package** (`Tools/make_upm_package.py`, source generator M6): the
  editor suite, hotfix players, the IL2CPP smoke and a Development WebGL
  player in headless Chrome pass from it
  ([Test/README.md](Test/README.md#upm-package-layout-source-generator-m6)).
  Left: a release or source
  generator WebGL build from the package, and the Linux and Windows editors. Publishing is under "Before the first release".
- **macOS players**: ARM64 and universal Mono players pass on 2021.3 to
  6000.6 ([Test/README.md](Test/README.md#macos-plugin-import-settings-2026-10-18)),
  and the plugins target macOS 12.0 (`080eaf08`, checked by
  `check_apple_minos.py` since `31e23815`;
  [build/README.md](build/README.md#macos-and-ios-deployment-targets)).
  Left: an Intel Mac and IL2CPP macOS players.
- **Obfuscation** (source generator M8): an obfuz 4.0.0 build in Unity with
  the generated rule file (Mono, then IL2CPP with High stripping), and hotfix
  after obfuscation; the steps are in
  [source-generator.md](docs/design/source-generator.md#m8-as-implemented-2026-10-18).
  The host check passes: `obfuscation_check.py` renames the generated
  assembly with Cecil and runs it with Lua 5.5.1 and LuaJIT.
- **LuaCATS with the source generator in the editor** (M10): M10's Unity
  steps passed on 6000.6.6f1 on 2026-10-28 (`LuaTypes/` equal to
  `Test/LuaCATS/expected`, Validate Setup's label and Generate Code problems;
  [Test/README.md](Test/README.md#after-m11-on-every-local-editor-2026-10-28)),
  and M9's steps 1 and 2 on 2021.3.45f2. The comparison is a script since
  then (`Test/UnityMatrix/luacats_unity.py`) and passed on 2021.3.45f2 and
  6000.3.21f1 with `Sample.cs` without its `ref readonly` members
  (`LUACATS_NO_REF_READONLY`, `Test/LuaCATS/expected-no-ref-readonly`) and
  on 6000.6.6f1 with them
  ([Test/README.md](Test/README.md#luacats-from-the-editor-and-the-strict-minimal-player-2026-10-28)).
  Left: 2022.3 and 6000.0, the Linux and Windows editors, and adding the
  script to `unity-matrix.yml`.
- **LuaTable and struct push follow-ups on the phone**: the 2026-10-31
  follow-ups (struct arguments, `-Bsymbolic-functions`, one-call number
  reads) were measured on the `xlua16k` emulator only
  ([benchmark-vs-moonsharp-ng.md](docs/research/benchmark-vs-moonsharp-ng.md#what-is-left)),
  and the generated `BindingApi.PushStruct<T>` of 2026-12-18 (struct
  results without `GetType()`) was tested on the Linux host only: no
  timings, no IL2CPP player and no size of its per-type instantiations yet
  ([backlog.md](docs/design/backlog.md)).
- **Windows ARM64**: load `Plugins/arm64/xlua.dll` in a Unity 2023.1+ Windows
  ARM64 player (and the Windows on Arm Editor). The `windows-arm64` job of
  `build.yml` passes (run 51484642732 on `main`, 2026-12-24).
  `native-build.yml` built the Lua 5.3.6, 5.4.9,
  5.5.1 and LuaJIT plugins on `windows-11-arm` and passed the native checks on
  2026-10-17 (run 39059626940); no Unity process has loaded them yet.
- **Windows hosts** (`windows-host.yml`, since 2026-10-28): the managed suite
  on the .NET Framework and on Mono 6.12.0 for Windows, the MSVC
  `XLUA_APICHECK` builds of Lua 5.3.6, 5.4.9, 5.5.1 and LuaJIT (GC64 and
  not) and errors through C# callbacks on LuaJIT Win64 pass (run
  40645581045; [windows-host.md](docs/research/windows-host.md)). The runs
  confirmed [#1081](https://github.com/Tencent/xLua/issues/1081) on the .NET
  Framework and fixed `luaL_newmetatable`'s ANSI import and `xlua_gl` on
  LuaJIT without GC64. The owner then dropped that mode (question 2, option
  c): every 64-bit LuaJIT is GC64, `make_win64_luajit.bat` included, and
  `xlua_gl` reads `G(L)` again. Its questions 1 and 3 (the
  `[CSharpCallLua]` scan and dynamic assemblies, `NATIVE_LUA_PUSHSTRING`)
  were decided and done the same day. The workflow also runs on pushes to
  `main` and passes there (run 51513480426, 2026-12-24). Left: the source
  generator passes, .NET (Core) and the console code page of #1179 on
  Windows.

## Upcoming Unity versions

Checked 2026-10-16, 6000.0 on 2026-10-18, 6.7 LTS on 2026-12-24 (Unity's
pages only; the editor is not installed). Every local editor (2021.3,
2022.3, 6000.0, 6000.3, 6000.6) compiles scripts with `-langversion:9.0`;
2021.3 to 6000.3 ship Roslyn 4.3.1 on macOS (C# 10 at most through
`csc.rsp`), 6000.6 ships Roslyn 4.10.0 (C# 12). Unity 2021.3.45f2 for Windows
and Linux ships Roslyn 3.9.0, which cannot load the source generator (found
2026-12-23, [SOURCEGEN_SPIKE.md](build/SOURCEGEN_SPIKE.md#notes)).

- **Local and CI editors (owner's decision of 2026-10-31, Q89 option a):**
  one editor per stream, each at its stream's newest public patch, with
  nothing duplicated that the editors can share:
  - 2021.3.45f2, 2022.3.62f3 and 6000.0.85f1: already their streams' last
    free patches (6.0 LTS support ended 2026-10-16).
  - 6000.6.7f1 (Android, iOS, WebGL), installed 2026-10-31; CI moved from
    6000.6.6f1, and 6000.0.84f1 to 6000.0.85f1. 6000.6.4f1 and 6000.6.6f1
    are removed locally.
  - 6000.3.27f2 (Android, iOS), installed 2026-10-31, the day after its
    release: the owner waived the seven-day rule after reading its notes
    (27f1 plus security fixes: the Brotli decoder in IL2CPP and Mono,
    CVE-2026-111497, the Package Manager's Node.js, the eMudhra TLS
    certificates, and an IL2CPP GC write barrier). CI moved from
    6000.3.26f1 and the device scripts' default (`Test/MobileSmoke/prepare.py`,
    `Test/Examples/prepare.py` and the others) from 6000.3.21f1; both old
    6.3 editors are removed. Most size and phone measurements so far used
    6000.3.21f1, so the next measurement rebuilds its baseline too.
  - 6.7 LTS is to replace 6000.6, locally and in CI (it is both the newest
    LTS and the newest release since 2026-12-09). Not done yet.
  - The 6.x editors share one Android SDK, NDK r27c and OpenJDK 17
    (`/Volumes/T7Data/Unity/Shared/Android-6000`); 2021.3 and 2022.3 bundle
    other NDK and JDK versions.
- **Unity 6.7 LTS: xLua-NG has not been tested with it.** It was released on
  2026-12-09 as
  [6000.7.0f1](https://unity.com/releases/editor/whats-new/6000.7.0f1).
  Unity's documentation for 6000.7 says:
  - [C# 9.0](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/overview-of-dot-net-in-unity/csharp-compiler)
    is the language version. The Roslyn version is not given; the page on
    [analyzers](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/script-compilation/roslyn-analyzers/create-roslyn-analyzer)
    asks for `Microsoft.CodeAnalysis.CSharp` 4.3.
  - Mono and IL2CPP stay.
    [CoreCLR](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/scripting-backends/coreclr)
    is a third, experimental scripting back end for macOS, Windows and Linux
    players.
  - [Players](https://docs.unity.com/en-us/engine/6000.7/manual/get-started/install-and-upgrade/getting-started-installing-unity/system-requirements)
    need Android 8.0 (API 26), iOS 16 or macOS 12. xLua's plugins ask for
    API 23, iOS 15.0 and macOS 12.0, so they allow that.

  Left: install it, add it to `unity-matrix.yml` and the local editor runs,
  and note the Roslyn version it bundles. Try the experimental CoreCLR
  player, and the experimental IL2CPP iOS player on .NET 10's class library,
  with the Unity smoke test.
- Unity 7.0 (CoreCLR editor and desktop players, .NET 10, C# 14): no Unity 7
  editor has run xLua. What plain .NET 10 can show was checked on
  2026-12-24, see the next section; the rest of the list there needs an
  editor.
- Projects that raise the C# version with `csc.rsp`: the editor tests with
  `-langversion:latest` passed in 6000.6.6f1 with the source generator
  (`prepare.py --langversion latest`, 2026-10-28). Left: check C# 13/14
  member shapes (for example `params` spans and extension
  members) in the generator and LuaCATS.

## Unity 7 (CoreCLR): checked on plain .NET, 2026-12-24

Unity 7's editor and desktop players run on CoreCLR instead of Mono
([Unity's upgrade guide](https://discussions.unity.com/t/path-to-coreclr-2026-upgrade-guide/1714279)).
The points of that guide were read against the code and, where plain .NET
can show them, tested with `Test/Native/coreclr_reload.py`
([Test/README.md](Test/README.md#code-reloads-on-coreclr)) and the managed
suite on .NET 10 (`coverage_cs_dotnet.py`: 565 tests in each of reflection,
`sourcegen` and `sourcegen-minimize`, compiled as C# 14).

Checked, with what was found:

| Point of the guide | Result |
|---|---|
| Code reload unloads a collectible `AssemblyLoadContext` | Fixed: a context that had made a `LuaEnv` could never unload (a strong `GCHandle` per pushed callback), nor one that had used a `LuaScript` time limit (a watchdog thread that never ended). Now every mode of the test unloads and loads again, three rounds in one process |
| Delegates given to native code | Fixed: a Unity build kept no reference to them, which CoreCLR punishes with "A callback was made on a garbage collected delegate" and the end of the process. The runtime now keeps them wherever it is not Mono or IL2CPP. `LuaScript`'s dispatcher and resolver were already in static fields; the native side keeps their pointers across a reload, and the new code sets them again on first use |
| Static fields are not reset on play | Two runs in one context, and an env left in a static field, pass. xLua has no state that needs a reset; the fast-enter-play-mode variant of the editor suite covers the same on Mono |
| `AppDomain.DomainUnload`, `ProcessExit`, `Assembly.Location`, Mono libraries, `BinaryFormatter`, `Thread.Abort` | Not used by the runtime or the Editor code |
| Static constructors on other threads | The first use of xLua in a context on a background thread passes |
| An exception that leaves a managed callback ends the process | Of the 42 native callbacks all but `Panic` (below) catch everything and hand the error to Lua. An exception from more than 20 kinds of callback was thrown under `pcall` and without: each became a Lua error and a C# exception. C# never raises a Lua error with `longjmp` through managed frames (`csharp_function_wrap`) |
| Reflection.Emit | Works in a collectible context. Fixed: a bridge for an internal interface failed on CoreCLR (access checks that Mono does not make), and the runtime needed one of the .NET SDK's own defines to compile |
| `AppDomain.GetAssemblies` may list assemblies that are unloading | Fixed for type lookup by name: xLua's own load context goes first. The `[CSharpCallLua]` scan and the generated bindings' registration still read the whole list |
| C# 14 (spans change overload binding) | The runtime, the suite and the generated bindings compile as C# 14 and pass; no difference from C# 12 was seen |
| `IntPtr.ToInt32` throws on overflow | Three uses, each for a string length that Lua limits below 2 GB |

Only a Unity 7 editor can show:

- Which scripting defines it sets. The runtime decides "Mono or not" at run
  time (`Type.GetType("Mono.Runtime")`), not with a define, so the three
  fixes above need none; `UNITY_EDITOR` still selects Reflection.Emit.
- Whether the Unity build (without `XLUA_GENERAL`) behaves as the
  `XLUA_GENERAL` build tested here. The code paths differ in the string
  marshalling of a few imports and in `print`.
- Where Unity loads the `XLua` and `XLua.Core` assemblies when xLua is a
  package: if they stay loaded while the scripts reload, the bindings that
  the scripts registered (`BindingRegistry`, the `[CSharpCallLua]` scan's
  cache) keep the old assemblies alive and answer with the old types. A
  cleanup with Unity's `[BeforeCodeUnloading]` or `[AutoStaticsCleanup]`
  would be needed then.
- A `LuaEnv` that is still alive at a reload: its finalizer closes the Lua
  state on the finalizer thread, as today, and `LuaEnv.Dispose` in
  `OnDestroy` stays the rule.
- `Panic` (`StaticLuaCallbacks.cs`) throws from a native callback, and its
  delegate is not kept. Lua calls it only for an error outside a protected
  call, after which Lua aborts the process anyway; on Mono the exception
  used to reach C#. Not changed, because no test can reach it.
- Hotfix injection: the injector runs on Mono or .NET outside the editor
  and rewrites IL with Mono.Cecil, which does not depend on the runtime;
  that the editor's build callbacks still run it, and that CoreCLR's
  stricter IL verification accepts every injected method, needs an editor
  (the review of 2026-12-24 lists injected IL that .NET 10 rejects).
- The source generator under the editor's Roslyn version, the C# 14 member
  shapes (extension blocks, `field`, `params` spans) in generated code and
  LuaCATS, and IL2CPP players built by Unity 7.
- The experimental CoreCLR player of Unity 6.7.

## Dependencies and tooling

- OpenHarmony: load the plugin on a device or the emulator, and run
  armeabi-v7a somewhere (`Test/Native/ohos_check.sh` covers x86_64 and
  arm64-v8a with a static build).

## Upstream follow-ups

The P1 items from the [UPSTREAM.md](UPSTREAM.md) sweep are fixed. Left over:

- Lua's C API checks (`XLUA_APICHECK`) are clean on Lua 5.3.6, 5.4.9, 5.5.1
  and LuaJIT, in the legacy, minimal and core presets and with
  `XLUA_LUASCRIPT=ON`, on macOS and under ASan and UBSan on Linux
  ([apicheck-runs.md](docs/research/apicheck-runs.md)), and with MSVC on
  Windows since 2026-10-28 (`windows-host.yml`, legacy preset only).
  Decided 2026-10-18 by the owner: a second CI sanitizer job
  (`sanitizers-extra`) runs the core, minimal, `XLUA_LUASCRIPT` and
  `luajit-uint` runs, and a `webgl` job compiles the WebGL source with
  Emscripten 4.0.20 (`.github/CI.md`). Both sanitizer jobs failed in their
  first hosted run, 39170081830 (2026-10-18); the causes were fixed in
  `9c166e9d`, and every native-build run since 39176832606 (2026-10-19)
  passed them.
- [#1064](https://github.com/Tencent/xLua/issues/1064) (IL2CPP "undeclared
  label" after hotfix) is fixed and tested on Android IL2CPP with 2021.3 and
  6000.3 ([hotfix-il2cpp-labels.md](docs/research/hotfix-il2cpp-labels.md)).
  Left: `hotfix_il2cpp.py` on iOS, 2022.3, 6000.6 and a phone; the CI job is
  under "Unity CI" above.
- Bridge hardening: every item of
  [bridge-audit.md](docs/research/bridge-audit.md#summary) is done or has a
  design. The three checks follow the build type (owner, 2026-10-19) and the
  enum cache left the class tables (2026-10-18). Left is one owner decision,
  read-only class tables
  ([bridge-hardening.md](docs/design/bridge-hardening.md),
  section C). The type allowlist is not planned for now (owner,
  2026-10-18).
- The P2 rows of UPSTREAM.md that are not closed:
  [#741](https://github.com/Tencent/xLua/issues/741) (fixed, needs a WebGL
  player that runs finalizers during an allocation),
  [#1179](https://github.com/Tencent/xLua/issues/1179) (its console code page
  part; the ANSI imports are fixed and checked on the .NET Framework,
  2026-10-28). [#1149](https://github.com/Tencent/xLua/issues/1149) is
  fixed (2026-10-28, owner decision; reproduced under ASan, see
  [crash-inventory.md](docs/research/crash-inventory.md#11-the-old-walker-1149)).
  [#999](https://github.com/Tencent/xLua/issues/999) is fixed (2026-10-19).
  [#1122](https://github.com/Tencent/xLua/issues/1122) (debug symbols after
  injection, with an obfuscator) waits for the obfuscation run above.

## Editor tests and LuaCATS

- C# `in` and `ref readonly` parameters: hotfix of plain and virtual methods
  with them (every hotfix mode) and Lua callbacks with them (delegates and an
  interface, generated and emitted bridges, Mono and .NET) are tested on the
  host since 2026-10-19, and the hotfix also in Unity 6000.6.6f1
  (`hotfix_intkey.py --csharp12`;
  [Test/README.md](Test/README.md#in-and-ref-readonly-parameters-2026-10-19)).
  Injecting the virtual ones failed before
  ([MIGRATING.md](docs/MIGRATING.md#tooling)). The editor suite with
  `--csharp12` (6000.6.6f1), and with `--roslyn-sdk` on 6000.3.21f1, where
  `ref readonly` methods with `modreq` parameters go through reflection,
  passed on 2026-10-28. Left: `hotfix_intkey.py` on an editor with Roslyn
  4.3.1 (`in` only).
- Done (2026-10-19, owner decisions): emitted delegate and interface
  bridges (`CodeEmit`) lock the env under `THREAD_SAFE` or `HOTFIX_ENABLE`,
  as the generated and source-generated ones do (`CaseBridgesOnThreads`); a
  missing Lua function raises "no such function X" in every binding mode
  (`CaseInterfaceBridgeMissingFunction`); an interface with a generic method
  cannot be bridged in any mode, and the emitted bridge now says so with an
  `InvalidCastException` that names the method instead of a
  `TypeLoadException` (`CaseInterfaceBridgeGenericMethod`; the source
  generator refuses it with a reason).

## Before the first release

State of 2026-12-24, from `batch/2026-12-24-f` (d38bc5b0). Nothing is released or tagged. **What is missing is the owner's:** a
phone run and one afternoon with the [release steps](docs/design/release.md#steps-the-owner-runs). The version (`0.1.0`, a
prerelease), the package name (`com.xlua-ng.xlua`) and Unity 2021.3 are decided. Times are estimates for a person, not measured.

### Only the owner

| # | What | Time | Without it |
|---|---|---|---|
| 1 | **The phone run**, [PHONE.md](Test/MobileSmoke/PHONE.md), on a Mac with an iPhone and an Android phone. `phone.py doctor` first: it says what is missing and builds nothing. Send the result files | Half a day with installing Unity, else 1 to 2 hours | The owner's own condition for a release |
| 2 | **A new dry run** of `publish.yml` (release.md, step 1): Actions, Publish, Run workflow on `main`, inputs as they are. The last one was on 2026-12-22, and most of the native and C# code has changed since | 5 minutes, then 20 of waiting | Nobody knows that a release builds |
| 3 | **Its package in a Unity editor** (release.md, step 5), on macOS with the script and once by hand on Windows, where no Unity process has loaded the library yet | 1 to 2 hours | The first user on Windows tests it |
| 4 | **Version and texts** (release.md, step 2): we prepare the commit, the owner reads the changelog and merges | 20 minutes | |
| 5 | **The release** (steps 3 and 4): a draft, a look at it, Publish | 30 minutes, 20 of waiting | |
| 6 | **The git URL** (step 6), right after | 5 minutes, then 20 of waiting | Users of Unity 6.7 have only the extracted folder |

Can wait until after the release:

- OpenUPM: the [form](https://openupm.com/packages/add/), with `gitTagPrefix: upm/`, 15 minutes, once the tag `upm/v0.1.0` exists.
  Unity 6.7 blocks it by default like every registry but its own.
- The secrets for the Unity CI (`UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD`; the matrix skips without them) and
  `RENOVATE_TOKEN`. With them, step 3 would run by itself.

**Not needed: a signature for Unity.** From 6.7 on, Unity's default level takes only packages from Unity, the Asset Store and
the user's own organizations: a package signed by us is blocked like one without
([Unity 6000.7](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-pkg-sec-settings)). A folder in
`Packages` and a git URL are not in Unity's list of what it checks; nobody has tried either in 6.7.

### Done, with the proof

| What a user needs | Proof |
|---|---|
| A release that builds itself | `publish.yml`, dry run 51135058714 on 2026-12-22: 15 of 15 build and check jobs, checksums compared. **Out of date**, see 2 above |
| No half release | The first job stops for a `-dev` version, a missing changelog section, another branch than `main` or a tag that exists |
| The licence and the notices of others' code | `LICENSE.md` and `Third Party Notices.md` in the package (Lua, LuaSocket, lua-snapshot), `xLua-NG-LICENSE.txt` in the archives, [DEPENDENCIES.md](DEPENDENCIES.md) and an SBOM |
| One version number | `VERSION`; the package, the tag and the changelog follow it |
| Links that lead to the release | `make_upm_package.py` puts the tag into the 75 lines of the package that link to the repository; a `-dev` package keeps `main` |
| A changelog that a user can read | [CHANGELOG.md](CHANGELOG.md): what is new, ten things to check when one comes from Tencent, install, update, what is not tested |
| An install that works in Unity 6.7 | The changelog said "Add package from tarball", which 6.7 blocks. Now it is a folder in `Packages`; the commands were run with a package made here |
| An update | Old folder away, new one in. A `LuaEnv` refuses a native library whose interface is another (`xlua_get_lib_version`); meta GUIDs are kept (`check_meta.py`) |
| A place for bugs | The form in `.github/ISSUE_TEMPLATE`; Issues are on |
| A place for security problems | [SECURITY.md](SECURITY.md); private reporting is on (checked 2026-12-24) |
| Tags that nobody can move | The rulesets `main` and `release tags`, both active (checked 2026-12-24) |
| CI | Green on `main` on 2026-12-24 (run 51561624326) |

**Not proven by anybody:** an iPhone, Unity on Windows and Linux, Unity 6.7. The changelog says so under "Not tested yet".

### What we can do

| What | Size | Waits for |
|---|---|---|
| The commit of step 4: version, date and the texts listed in release.md | 30 minutes | The date |
| "Not tested yet" in the changelog, after the phone run and the Windows editor | 15 minutes | 1 and 3 |
| The 2021.3 legs of `unity-matrix.yml` that use the generator, which does not load there on Linux | 2 hours | Nothing; needed only when the Unity CI is turned on |
| The hotfix tools inside the package, so that hotfix needs no second download | 1 day | Nothing; can come after 0.1.0 |

Left out of the first package, each written up in [release.md](docs/design/release.md#not-in-the-release-and-why): UWP, the hotfix
tools (a file of their own), `LuaScript` in the Editor, Windows LuaJIT (owner, Q42), stripped macOS plugins.

## Design work

The preset design is in [docs/design/presets.md](docs/design/presets.md), and
every action item from the 2026-10-17 research is in
[docs/design/backlog.md](docs/design/backlog.md).

## Optional features, after the above is stable

- **A cache of decoded short strings**, per env: a Lua string that reaches
  C# would come back as the same C# string while the Lua string lives,
  keyed by its address and checked by content. After the 2026-10-30/31
  table and string work, the collector is about 40% of a string read on the
  emulator, and each read makes one new C# string
  ([benchmark-vs-moonsharp-ng.md](docs/research/benchmark-vs-moonsharp-ng.md#what-is-left)).
  It changes what `ReferenceEquals` says about two reads of the same Lua
  string; nothing in xLua relies on that, user code could. **Owner's
  decision of 2026-10-31 (Q87, option b): not now.** If it is built: a
  MIGRATING.md row, a measurement of the hit rate and the memory it keeps,
  and the phone numbers before and after.
- **A descriptor wrapper mode**, an opt-in size mode next to GCM: about
  445 KB less APK than GCM at game size (264 types, 4,308 Lua functions),
  at about +50 ns per call over GCM on the moto g play 2024 (+11% over the
  hot-path mix; boxed structs and class arguments get faster). **Owner's
  decision of 2026-10-29 (question 81, option b): decide after the first
  release.** The 2-day experiment on the per-call overhead before that is
  done ([descriptor-wrappers.md](docs/research/descriptor-wrappers.md#per-call-overhead-on-the-phone-2026-10-29)):
  a smaller hot path in the prototype's core took the gap for a static call
  with two integers from +48 to +35 ns (+60 to +51 ns over the mix); the
  rest is structural, so the work stopped there, as the owner asked. If the
  mode is chosen, the full version:
  1. **Per-call cost first** (about 2 days, then the gate): the second
     dispatch, the general argument loop and the buffer round trip are
     what is left. Try argument readers generated per signature shape and
     shared by the members of that shape, or stubs that read their own
     arguments; both give back part of the size (about 100 bytes of APK
     per Lua function against GCM). Measure each candidate in more than one
     build: code placement moves a call by 10 to 35 ns between builds on
     the phone.
  2. **The member kinds still missing** (the prototype leaves them out in
     every mode): `out`, `ref` and `in` parameters, `params` arrays,
     events, indexers, operators, generic and extension methods, delegate
     parameters, `byte[]`, `IntPtr`, `decimal`, `Nullable`,
     `LuaTable`/`LuaFunction` parameters and results, more than 8
     arguments and more than 10 results, and enum wrappers (GCM's for now).
     About 3 to 4 days.
  3. **The runtime core** (about 2 days): a buffer per translator with its
     references cleared after a call; the rules for nested calls,
     coroutines and an exception in the middle of a call, written down and
     tested; GCM's error texts; the struct `self` paths.
  4. **Mode selection** (about 3 days): an opt-in define or generator
     option, a per-type way back to GCM for the types a game calls every
     frame, diagnostics (an XLSG013-style mismatch check), the generator's
     cache key and manifest, MIGRATING.md, and the preset question.
  5. **Tests** (about 3 to 4 days): generator unit tests, a descriptor pass
     in `run_managed.py` (the Lua suite and the surface, bridge, hotfix and
     struct diffs), `hotfix_check.py`, the Unity editor suite, IL2CPP
     players on the emulator and the phone, and the size run again. Docs:
     about 1 day.

  Effort: about 15 working days, plus the design work of step 1 if the
  cost must come down further. Open risks: step 1 may not reach about 20
  ns per call; small gains are hard to prove when builds alone move a call
  by 10 to 35 ns; a fourth binding mode costs test and CI time in every
  suite; the shared buffer's re-entrancy (nested calls, coroutines,
  `THREAD_SAFE` envs); the prototype's pointer stores into the argument
  buffer rely on IL2CPP keeping the declared field order (Mono and CoreCLR
  may reorder a struct that holds references); the size gain is measured on
  Android with Minimal and High stripping only, not on iOS or WebGL. The
  prototype is on the branch `spike/descriptor-wrappers` (not for merging);
  the experiment's copies of its core are in `overhead-2026-10-29/` on the
  build disk, and the backlog row is in [backlog.md](docs/design/backlog.md).

- A JSON module: decided 2026-10-18 by the owner, no native module (yyjson
  would cost 38 to 104 KB, our own parser risks bugs). The FAQ recommends
  pure-Lua libraries (dkjson, lunajson) loaded as ordinary modules; kept here
  in case a native fast path is wanted later
  ([json-module.md](docs/research/json-module.md)).
- A signed, versioned script loader built on `SignatureLoader`: a narrow C#
  capability API, a script cache, rollback and error reporting, and a
  `LuaComputed<T>` with dependency invalidation. A normal `LuaEnv` is not a
  sandbox (see [Security.md](Assets/XLua/Doc/Security.md)).
- A Teal `.d.tl` generator that uses the generator's member filters directly,
  not LuaCATS output.
- APK, IPA and WebGL size measurements once player builds run in CI.
