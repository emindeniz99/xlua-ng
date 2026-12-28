# Roadmap

Open work for xLua-NG. The first release comes first, the rest is roughly in
priority order. Finished work is in the git history; current dependency
versions are in [DEPENDENCIES.md](DEPENDENCIES.md), and checked upstream
Tencent/xLua issues in [UPSTREAM.md](UPSTREAM.md).

## Paused since 2026-12-28

The owner's time goes into another project for now. Only urgent faults are
repaired here until that changes. What a comparison of that day found missing,
in the order in which it is worth doing:

1. **A run on a real iPhone** with today's code, and the Android phone again
   ([PHONE.md](Test/MobileSmoke/PHONE.md)).
2. **A sample for new scripts from a server:** the version before when a new one
   fails, a switch to turn it off, some players first, and a report of errors.
   [Lua_Loaders.md](Assets/XLua/Doc/Lua_Loaders.md#persistentdatapath-and-hot-update)
   says where the files go and leaves the rest to the game.
3. **A long script over several frames.** `LuaOptions` can stop a script, and
   nothing lets it go on in the next frame.
4. **A page in Project Settings** for the presets and defines, which people type
   by hand today.

## Before the first release

State of 2026-12-24, from `batch/2026-12-24-f` (d38bc5b0). Nothing is released or tagged. **What is missing is the owner's:** a
phone run and one afternoon with the [release steps](docs/design/release.md#steps-the-owner-runs). The version (`0.1.0`, a
prerelease), the package name (`com.xlua-ng.xlua`) and Unity 2021.3 are decided. Times are estimates for a person, not measured.

### Only the owner

| # | What | Time | Without it |
|---|---|---|---|
| 1 | **The phone run**, [PHONE.md](Test/MobileSmoke/PHONE.md), on a Mac with an iPhone and an Android phone. `phone.py doctor` first: it says what is missing and builds nothing. Send the two files that it names | Half a day with installing Unity, else 1 to 2 hours | The owner's own condition for a release |
| 2 | **A new dry run** of `publish.yml` (release.md, step 1): Actions, Publish, Run workflow on `main`, inputs as they are. The last one was on 2026-12-22, and most of the native and C# code has changed since | 5 minutes, then 20 of waiting | Nobody knows that a release builds |
| 3 | **Its package in a Unity editor** (release.md, step 5), on macOS with the script and once by hand on Windows, where no Unity process has loaded the library yet | 1 to 2 hours | The first user on Windows tests it |
| 4 | **Version and texts** (release.md, step 2): we prepare the commit, the owner reads the changelog and merges | 20 minutes | |
| 5 | **The release** (steps 3 and 4): a draft, a look at it, Publish | 30 minutes, 20 of waiting | |
| 6 | **The git URL** (step 6), right after | 5 minutes, then 20 of waiting | Users of Unity 6.7 have only the extracted folder |

Can wait until after the release:

- OpenUPM: the [form](https://openupm.com/packages/add/), with `gitTagPrefix: upm/`, 15 minutes, once the tag `upm/v0.1.0` exists.
  Unity 6.7 blocks it by default like every registry but its own.
- The secrets for the Unity CI (`UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD`; the matrix skips without them) and
  `RENOVATE_TOKEN`. The matrix runs on Linux, so step 3 stays by hand even with them.

**Not needed: a signature for Unity.** From 6.7 on, Unity's default level takes only packages from Unity, the Asset Store and
the user's own organizations: a package signed by us is blocked like one without
([Unity 6000.7](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-pkg-sec-settings)). A folder in
`Packages` and a git URL are not in Unity's list of what it checks; nobody has tried either in 6.7.

### Ready

The workflow, the package with its licences, the version number and the changelog ([release.md](docs/design/release.md)
describes them), the form for bugs, and [private reporting](SECURITY.md) of security problems. The rulesets `main` and
`release tags` are active (checked 2026-12-24).

**Not proven by anybody:** an iPhone, Unity on Windows and Linux, Unity 6.7. The changelog says so under "Not tested yet".

### What we can do

| What | Size | Waits for |
|---|---|---|
| The commit of step 4: version, date and the texts listed in release.md | 30 minutes | The date |
| "Not tested yet" in the changelog, after the phone run and the Windows editor | 15 minutes | 1 and 3 |
| The 2021.3 legs of `unity-matrix.yml` that use the generator, which does not load there on Linux | 2 hours | Nothing; needed only when the Unity CI is turned on |

Left out of the first package, each written up in [release.md](docs/design/release.md#not-in-the-release-and-why): UWP, `LuaScript` in the Editor, Windows LuaJIT (owner, Q42), stripped macOS plugins.

## Verification that needs hardware, an editor or a licence

| What | Left | What ran |
|---|---|---|
| Unity CI (`unity-matrix.yml`) | Everything: it has never run on a hosted runner. It waits for the owner's secrets `UNITY_LICENSE`, `UNITY_EMAIL` and `UNITY_PASSWORD`, then a manual run; its automatic triggers stay off until that passes | The same scripts by hand, [steps](.github/CI.md#manual-run-checklist) |
| Unity editor suite | The code of December 2026; `compile_time.py`; the device examples (`Test/Examples`); `--build-target WebGL`; the Linux and Windows editors | 2021.3 to 6000.6 on macOS, [2026-10-28](Test/README.md#after-m11-on-every-local-editor-2026-10-28) |
| iPhone | A player on a device (development signing) | [The iOS 27.1 Simulator](Test/MobileSmoke/README.md#2026-10-18-ios-players-in-the-simulator), 2026-10-18 |
| Android phone with 16 KB pages | A player on such a phone | The Android 16 emulator; [the phone runs](Test/MobileSmoke/README.md#recorded-validation) have 4 KB pages |
| Players with generated code | An iPhone, WebGL, other Unity versions than 6000.3; the minimized wrappers on iOS and WebGL; the strict minimal preset with High stripping | Android, emulator and phone: [normal and minimized](Test/MobileSmoke/README.md#recorded-validation), [strict minimal](Test/MobileSmoke/README.md#2026-10-28-strict-minimal-players) |
| UPM package | A WebGL release build, and WebGL with generated code; the Linux and Windows editors | [The editor suite, hotfix players, IL2CPP, a WebGL development build](Test/README.md#upm-package-layout-source-generator-m6) |
| macOS players | An Intel Mac; IL2CPP | [Mono, ARM64 and universal](Test/README.md#macos-plugin-import-settings-2026-10-18) |
| Windows ARM64 | A Unity player (2023.1 or later) and the Windows on Arm Editor that load `Plugins/arm64/xlua.dll` | Built and checked natively on `windows-11-arm` by `native-build.yml` |
| Windows hosts (`windows-host.yml`) | The passes with generated code, .NET (Core), and the console code page of [#1179](https://github.com/Tencent/xLua/issues/1179) | [The .NET Framework, Mono and MSVC checks](docs/research/windows-host.md) |
| Obfuscation | An obfuz 4.0.0 build in Unity with the generated rule file (Mono, then IL2CPP with High stripping), and hotfix after it: [steps](docs/design/source-generator.md#m8-as-implemented-2026-10-18) | The host check `obfuscation_check.py` |
| LuaCATS in the editor (`luacats_unity.py`) | 2022.3 and 6000.0; the Linux and Windows editors | [2021.3, 6000.3 and 6000.6](Test/README.md#luacats-from-the-editor-and-the-strict-minimal-player-2026-10-28) |
| Hotfix as IL2CPP code (`hotfix_il2cpp.py`, [#1064](https://github.com/Tencent/xLua/issues/1064)) | iOS, 2022.3, 6000.6 and a phone | [Android emulator, 2021.3 and 6000.3](docs/research/hotfix-il2cpp-labels.md) |
| Hotfix of `in` parameters | `hotfix_intkey.py` on an editor with Roslyn 4.3.1 | [6000.6 with `--csharp12`](Test/README.md#in-and-ref-readonly-parameters-2026-10-19) |
| Speed of the changes since 2026-10-31 (struct arguments, number reads, `BindingApi.PushStruct<T>`, vector maths in C) | A phone | [The emulator](docs/research/benchmark-vs-moonsharp-ng.md#what-is-left); IL2CPP on a desktop ([frame-calls.md](docs/research/2026-12-24-frame-calls.md)) |
| [#741](https://github.com/Tencent/xLua/issues/741), WebGL (fixed) | A WebGL player that runs finalizers during an allocation | |
| [#1122](https://github.com/Tencent/xLua/issues/1122), debug symbols after injection | The obfuscation run above | |
| OpenHarmony | The plugin on a device or the emulator; armeabi-v7a anywhere | x86_64 and arm64-v8a with a static build (`Test/Native/ohos_check.sh`) |

On macOS arm64, Unity 2021.3 and 2022.3 need Rosetta 2, because their Package
Manager server is x86_64 only. Unity 2021.3's simulator players are x86_64 only
too, and do not run on the arm64-only iOS 27.1 Simulator.

## Unity versions

- **One editor per stream, each at its stream's newest public patch** (owner,
  2026-10-31), locally and in CI: 2021.3.45f2, 2022.3.62f3 and 6000.0.85f1 (the
  last free patches of their streams), 6000.3.27f2 (Android, iOS) and
  6000.6.7f1 (Android, iOS, WebGL). Most sizes and phone measurements so far
  used 6000.3.21f1, which is removed, so the next measurement builds its
  baseline again too.
- **Unity 6.7 LTS** (6000.7.0f1, released 2026-12-09) **has not run xLua.** It is
  to replace 6000.6, locally and in CI. Unity's documentation says
  [C# 9.0](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/overview-of-dot-net-in-unity/csharp-compiler),
  Mono and IL2CPP as before, and
  [players](https://docs.unity.com/en-us/engine/6000.7/manual/get-started/install-and-upgrade/getting-started-installing-unity/system-requirements)
  for Android 8.0, iOS 16 and macOS 12 or later, which xLua's plugins allow.
  Left: install it, add it to `unity-matrix.yml`, note the Roslyn version it
  has, and try its experimental
  [CoreCLR player](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/scripting-backends/coreclr)
  and the experimental IL2CPP iOS player on .NET 10's class library.
- **C# 13 and 14 through `csc.rsp`:** check the new member shapes (`params`
  spans, extension members) in the source generator and LuaCATS. The editor
  tests with `-langversion:latest` passed in 6000.6 on 2026-10-28.

### Unity 7

Its editor and desktop players run on CoreCLR, with .NET 10 and C# 14. What
plain .NET can show was checked and repaired on 2026-12-24
([unity-7-coreclr.md](docs/research/2026-12-24-unity-7-coreclr.md)). Only an
editor can show:

- Which scripting defines it sets. The runtime decides "Mono or not" at run
  time (`Type.GetType("Mono.Runtime")`), not with a define, so the fixes
  of that day need none; `UNITY_EDITOR` still selects Reflection.Emit.
- Whether the Unity build (without `XLUA_GENERAL`) behaves as the
  `XLUA_GENERAL` build that was tested. The code paths differ in the string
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

## Decisions that wait

- **Read-only class tables**, the last item of the bridge audit
  ([bridge-hardening.md](docs/design/bridge-hardening.md#c-read-only-class-tables-audit-item-9-not-implemented),
  section C): waits for the owner. A type allowlist is not planned (owner,
  2026-10-18).

The open items from the 2026-10-17 research are in
[the backlog](docs/design/backlog.md), and the design of the presets in
[presets.md](docs/design/presets.md).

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
