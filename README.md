# xLua-NG

<!-- badges: start (sync.mjs copies this block to the website's home page) -->
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE.TXT)
[![Lua 5.5.1 (default), 5.4, 5.3, LuaJIT](https://img.shields.io/badge/Lua-5.5.1%20%28default%29%20%7C%205.4%20%7C%205.3%20%7C%20LuaJIT-2C2D72?logo=lua)](#supported-versions-and-platforms)
[![Unity 2021.3+](https://img.shields.io/badge/Unity-2021.3%2B-222222?logo=unity)](#supported-versions-and-platforms)
[![Platforms](https://img.shields.io/badge/platforms-Android%20%7C%20iOS%20%7C%20macOS%20%7C%20Windows%20%7C%20Linux%20%7C%20WebGL%20%7C%20OpenHarmony-informational)](#supported-versions-and-platforms)
[![Status: work in progress](https://img.shields.io/badge/status-work%20in%20progress-orange)](ROADMAP.md)
[![Documentation](https://img.shields.io/badge/docs-website-blue)](https://emindeniz99.github.io/xlua-ng/)
[![native-build](https://github.com/emindeniz99/xlua-ng/actions/workflows/native-build.yml/badge.svg?branch=main)](https://github.com/emindeniz99/xlua-ng/actions/workflows/native-build.yml)
[![analysis](https://github.com/emindeniz99/xlua-ng/actions/workflows/analysis.yml/badge.svg?branch=main)](https://github.com/emindeniz99/xlua-ng/actions/workflows/analysis.yml)
[![docs](https://github.com/emindeniz99/xlua-ng/actions/workflows/docs.yml/badge.svg?branch=main)](https://github.com/emindeniz99/xlua-ng/actions/workflows/docs.yml)
<!-- badges: end -->

Lua for Unity games on Android and iOS, on desktop and in the browser, and for .NET and Mono: the real Lua in C, with calls in
both directions between Lua and C#.

xLua-NG is an independent, community-maintained fork of [Tencent/xLua](https://github.com/Tencent/xLua), with no release of
its own yet; it is not affiliated with or endorsed by Tencent. It keeps the `XLua` namespace and the bridge API.

**Start here**

- **New to xLua:** the [quick start](#quick-start) puts the package into your project, runs a script with a type of your game,
  and ends with the [build for a phone](#3-build-for-a-phone).
- **Coming from Tencent/xLua:** [what is different](#what-is-different-from-xlua) and
  [upgrading a project](docs/UPGRADING.md). 中文：[快速入门与迁移](docs/QUICKSTART_ZH.md).
- **Not sure that it is the right library?**
  [MoonSharp or xLua-NG](https://github.com/emindeniz99/moonsharp/blob/master/docs/choosing.md), an interpreter in pure C#, side
  by side with measured numbers.

> **Work in progress.** APIs, presets and native exports still change, and
> nothing is published: no release and no UPM package in a registry. The
> quick start makes a package from the repository and the libraries of the
> last CI run. What has run on which platform is in
> [the table below](#supported-versions-and-platforms), open work in
> [ROADMAP.md](ROADMAP.md).

## Quick start

From nothing to a build on a phone. Use Unity 2022.3 or later: Unity 2021.3 on Windows and Linux
[cannot run the source generator](#install-the-source-generator), and what 2021.3 builds is not ready for Android's
16 KB pages.

### 1. Put the package into your project

You need `git`, Python 3, the .NET SDK 10 and the [GitHub CLI](https://cli.github.com/) after `gh auth login`. In bash (on
Windows, Git Bash); `MyGame` is the folder of your Unity project, the one that has `Assets`:

```sh
git clone https://github.com/emindeniz99/xlua-ng
run=$(gh run list -R emindeniz99/xlua-ng -w native-build.yml -s success -L 1 --json databaseId -q '.[0].databaseId')
git -C xlua-ng checkout "$(gh run view "$run" -R emindeniz99/xlua-ng --json headSha -q .headSha)"
rm -rf xlua-libraries MyGame/Packages/com.xlua-ng.xlua
for platform in android ios macos windows linux; do
  gh run download "$run" -R emindeniz99/xlua-ng -n "xlua-lua-5.5.1-$platform" -D xlua-libraries
done
python3 xlua-ng/Tools/make_upm_package.py --output MyGame/Packages/com.xlua-ng.xlua \
    --plugins xlua-libraries --source-gen xlua-sourcegen
```

Then once, for a new project (coming from Tencent/xLua, [leave it out](#migrating-from-tencentxlua) for now):

```sh
echo "-define:XLUA_STRICT_ARGUMENTS" >> MyGame/Assets/csc.rsp
```

With it a wrong or forgotten argument is an error: `p:Hit('x')` for a C# `Hit(int damage)` raises
`bad argument #1 to 'Hit' (number expected, got string)`, where it would otherwise call `Hit(0)` without a word
([details](Assets/XLua/Doc/XLua_API_EN.md#xlua_strict_arguments)). Unity reads `Assets/csc.rsp` for the Editor and every
platform; the Player Settings would need the define once per platform. Commit the file with your game.

The first block takes the native libraries of the last green CI run and the C# of the same commit, which must match. GitHub keeps
the libraries for 90 days; "no artifact" means that they are gone, and you
[build them yourself](#build-the-native-library-yourself).

Unity finds a package in `Packages` by itself, without a line in `manifest.json`
([embedded packages](https://docs.unity3d.com/2021.3/Documentation/Manual/upm-embed.html)). Every library has a `.meta` file
with its platform and CPU, so there is nothing to set in the Inspector. Commit the folder with your game. To update, close
Unity, which keeps a loaded library open, run `git -C xlua-ng fetch` and then the lines after the first one.

**Do not install a tarball in Unity 6.7 or later:** the package has no signature, and by default Unity blocks such
tarballs ([package security settings](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-pkg-sec-settings));
6.3 to 6.6 warn.

### 2. Write a script and a type for it

`Assets/Resources/main.lua.txt`. `require 'main'` looks for this name in every `Resources` folder:

```lua
player.Gold = player.Gold + 5
print("gold: " .. player.Gold)

function bonus(level) return level * 10 end
```

`Assets/HelloLua.cs`, on any object of the scene:

```csharp
using UnityEngine;
using XLua;

[LuaCallCSharp]   // Lua uses this type: the source generator writes its bindings
public class Player
{
    public int Gold { get; set; }
}

[CSharpCallLua]   // C# calls a Lua function through this delegate
public delegate int Bonus(int level);

public class HelloLua : MonoBehaviour
{
    LuaEnv luaEnv;
    Bonus bonus;

    void Start()
    {
        luaEnv = new LuaEnv();   // one for the whole game
        luaEnv.Global.Set("player", new Player());
        luaEnv.DoString("require 'main'");

        bonus = luaEnv.Global.Get<Bonus>("bonus");
        Debug.Log("bonus: " + bonus(3));
    }

    void Update()
    {
        luaEnv.Tick();   // releases C# objects that Lua no longer uses, and the reverse
    }

    void OnDestroy()
    {
        bonus = null;   // release delegates bound to Lua before disposing
        luaEnv.Dispose();
    }
}
```

Press Play. The Console shows `LUA: gold: 5` and `bonus: 30`.

- **Types that are not yours** go into a list, in any file: `[assembly: LuaCallCSharp(typeof(GameObject), typeof(Transform))]`
  ([Configuration](Assets/XLua/Doc/Configure_EN.md)). A type without the attribute works through reflection, which is much
  slower in a player, and the player can lose members that only Lua uses.
- **Something does not work:** **XLua > Validate Setup** in Unity's menu names faults of the setup, and the
  [FAQ](Assets/XLua/Doc/Faq_EN.md#common-errors) lists the error messages with what to do.
- **"This type must add to CSharpCallLua"** in a player: the delegate or interface lacks `[CSharpCallLua]`.
- **Code in an assembly definition of its own** lists `XLua` and `XLua.Core` in its references.

Each `LuaEnv` owns a Lua state. Keep one for the game's lifetime rather than
creating one per call. A `LuaEnv` is not a sandbox: its scripts can reach C#
([Security and sandboxing](Assets/XLua/Doc/Security.md)). The
[tutorial](Assets/XLua/Doc/XLua_Tutorial_EN.md) continues from here.

### 3. Build for a phone

1. Unity Hub, Installs, your version, Add modules: Android Build Support with its SDK, NDK and OpenJDK, or iOS Build
   Support (and Xcode, on a Mac).
2. File > Build Settings (Build Profiles in Unity 6): Android or iOS, then Switch Platform.
3. Android: Project Settings > Player > Other Settings, Scripting Backend IL2CPP and Target Architectures ARM64. With
   Mono an Android app is 32-bit only. The libraries need Android 6 (API level 23) or later.
   iOS: always IL2CPP; Target minimum iOS Version 15.0 or later.
4. Turn on Development Build for the first build, and Build And Run. A development build also names the first type that
   Lua reaches without generated bindings.

On Android, `adb logcat -s Unity` shows the two lines of step 2; on iOS, the console of Xcode.

**16 KB pages.** Google Play asks for apps that run on Android devices with 16 KB memory pages. xLua's libraries are aligned
for them. Unity's own libraries are in players of 2022.3.62f3, 6000.3.21f1 and 6000.6.4f1, and are not in those of
2021.3.45f2 ([measured](Test/MobileSmoke/README.md#2026-10-29-16-kb-pages-empty-projects-against-xlua-players)).
`python3 xlua-ng/Test/MobileSmoke/check_apk_16k.py YOUR.apk` checks an APK with everything in it, other plugins too.

A test of xLua itself on your own phones is one command for each phone: [PHONE.md](Test/MobileSmoke/PHONE.md).

### Run a script you do not trust

`LuaScript` needs the scripting define `XLUA_LUASCRIPT` and a native library
built with `XLUA_LUASCRIPT=ON`, or the `core` preset for a project without the
C# bridge ([setting up](Assets/XLua/Doc/LuaScript.md#setting-up)). The
libraries of the quick start do not have it, so build the library yourself, on
Linux for example with `(cd build && XLUA_LUASCRIPT=ON ./make_linux_lua55.sh)`.
A released package will have the `core` library for Android and iOS, not for the
Editor and desktop players. WebGL has no `LuaScript` yet.

```csharp
using System;
using XLua;

public static class RewardRules
{
    public static long Reward()
    {
        using (var lua = new LuaScript(new LuaOptions
        {
            MemoryLimit = 4 << 20,                       // bytes
            InstructionLimit = 10000000,                 // VM instructions per call
            TimeLimit = TimeSpan.FromMilliseconds(50),   // wall clock per call
        }))
        {
            lua.Register<long, long>("playerLevel", id => 12);   // the only C# the script can reach
            lua.Load("function reward(id) return playerLevel(id) * 10 end", "rules");
            return lua.Call<long>("reward", 7);                // 120
        }
    }
}
```

A script that exceeds a limit throws a `LuaLimitException`; a script error
throws a `LuaException` with the Lua traceback.

## Supported versions and platforms

| | Supported | Notes |
| --- | --- | --- |
| Lua | 5.5.1 (default), 5.4.9, 5.3.6, LuaJIT 2.1 | `LuaScript` needs Lua 5.4 or 5.5, and is not on WebGL; WebGL builds Lua 5.5.1 only. [Which version to use](Assets/XLua/Doc/Faq_EN.md#which-lua-version-should-i-use) |
| Unity | 2021.3 LTS to 6000.6; the source generator on Windows and Linux from 2022.3 | On Windows and Linux, Unity 2021.3.45f2 compiles scripts with Roslyn 3.9, which cannot load the source generator; on macOS the same version has Roslyn 4.3.1, which can ([below](#install-the-source-generator)). Built and run as IL2CPP code with 2021.3, 2022.3 and 6000.0, without the engine, on Linux ([results](docs/research/2026-12-24-il2cpp-older-unity.md)). Editor tests run locally on macOS arm64; the hosted matrix (`unity-matrix.yml`) has not run yet. Unity 6.7 LTS has not been tested. Details in [Test/README.md](Test/README.md#unity-editor-tests) and [ROADMAP.md](ROADMAP.md) |
| Scripting backends | IL2CPP and Mono | Players need the source generator for `[CSharpCallLua]` delegates and interfaces; only the Editor creates them without it |
| Outside Unity | .NET and Mono applications | [General/README.md](General/README.md) |

Each platform needs a native library built from this repository
([build/README.md](build/README.md)). What has run so far:

| Platform | Native library | Run in a Unity player |
| --- | --- | --- |
| Android | armeabi-v7a, arm64-v8a, x86, x86_64; API 23 and later | IL2CPP players on an emulator (16 KB pages) and on a phone |
| iOS | arm64 device and simulator libraries; iOS 15.0 and later | IL2CPP players in the iOS Simulator; not yet on an iPhone |
| macOS | universal bundle and arm64 dylib; macOS 12.0 and later | Editor, and Mono players (arm64 and universal) |
| Windows | x64, x86, ARM64 | not yet; the x64 and ARM64 libraries pass the native checks in CI |
| Linux | x64 | not yet; the managed and native test suites run on Linux |
| WebGL | compiled by Unity from the sources, Lua 5.5.1 | a Unity 6000.6 player in headless Chrome |
| OpenHarmony | built with the OpenHarmony SDK | not yet; a static smoke test runs on x86_64 and arm64-v8a |

The UWP and Nintendo Switch build scripts come from upstream and are not
verified by this fork.

## What is different from xLua

The fork modernises what is around the bridge: current Lua versions, a source
generator instead of the code generation menu, presets that leave out what a
project does not use, a sandbox for scripts you do not trust, and regression
tests for its changes.

- **Lua 5.5.1 by default**, with Lua 5.4.9, 5.3.6 and LuaJIT 2.1 as build
  options (upstream's default is Lua 5.3.5). 64-bit integers stay lossless on Lua
  5.3 and later.
- **Source-generated bindings.** A Roslyn source generator writes the
  bindings while Unity compiles the scripts; there is no generation step and
  no generated folder. Upstream's **XLua > Generate Code** menu and its
  templates are removed. `GEN_CODE_MINIMIZE` selects the generator's smaller
  wrappers. See [Configuration](Assets/XLua/Doc/Configure_EN.md#the-source-generator).
- **Configuration with attributes**, on types or at assembly level for types
  you do not own. **XLua > Migrate Configuration to Attributes** converts
  upstream's static configuration lists once
  ([Converting configuration lists](Assets/XLua/Doc/Migrating_Configuration.md)).
- **Presets** (`legacy`, `minimal`, `core`) and a build option for every
  optional part, so a project pays in size only for what it uses
  ([below](#presets)).
- **`LuaScript` (preview)**: a separate API for scripts you do not trust, such
  as mods or downloaded rules. It has memory, instruction and time limits and
  no bridge to C#: scripts reach only the functions you register
  ([LuaScript](Assets/XLua/Doc/LuaScript.md)).
- **Assembly definitions by default**: xLua compiles into `XLua.Core` and
  `XLua`, so asmdefs of your own can use it.
  **XLua > Project Layout > Use Assembly-CSharp (no asmdefs)** goes back to
  upstream's layout.
- **A UPM package** built from the repository (preview,
  [below](#as-a-upm-package-preview)).
- **Bridge fixes and opt-in hardening.** Upstream bugs fixed in this fork are
  listed with their issues in [UPSTREAM.md](UPSTREAM.md), and every change in
  behaviour is in [MIGRATING.md](docs/MIGRATING.md). The Editor and
  Development Builds check that a userdata is one of xLua's before using it
  as a C# object ([bridge checks](Assets/XLua/Doc/Security.md#bridge-checks-in-debug-builds)),
  and scripting defines add more, such as locked metatables
  ([opt-in bridge hardening](Assets/XLua/Doc/Security.md#opt-in-bridge-hardening)).
- **Tests.** Managed bridge suites in every binding mode, native checks,
  sanitizers, fuzzing, Lua's and LuaJIT's own test suites, a Unity editor
  suite and player smoke tests ([Test/README.md](Test/README.md)).

Kept from upstream: calling C# from Lua and Lua from C# (delegates,
interfaces, `LuaTable`, `LuaFunction`), hotfix of instrumented C# methods
([Hotfix guide](Assets/XLua/Doc/Hotfix_EN.md)), passing configured structs
without allocations ([GC optimization](Assets/XLua/Doc/GC_Optimization.md)), and running
in the Editor without generated bindings through reflection and
Reflection.Emit.

## Presets

A preset is a set of C# scripting defines and native build options
([presets.md](docs/design/presets.md), sizes in
[SIZE.md](build/SIZE.md#presets)).

| Preset | Select it with | What you get |
| --- | --- | --- |
| `legacy` (default) | nothing | Upstream's feature set; what behaves differently is in [MIGRATING.md](docs/MIGRATING.md#changes-in-every-build) |
| `minimal` | the define `XLUA_PRESET_MINIMAL`; for the smaller size also a native library built with `XLUA_PRESET=minimal` (with another library xLua takes the same Lua functions away when a `LuaEnv` starts) | The bridge without rarely used parts (StreamingAssets loader, `SignatureLoader`, `template`, LuaSocket, `io`, most of `os`, C module loading) and with the bridge hardening checks on |
| `core` | the define `XLUA_CORE_ONLY` and a native library built with `XLUA_PRESET=core` | `LuaScript` only, without the C# bridge (preview) |

How to switch, and what each define changes, is in
[MIGRATING.md](docs/MIGRATING.md#presets).

## Other ways to install

### As a UPM package (preview)

The package `com.xlua-ng.xlua` (Unity 2021.3 or later) holds the C#, the
source generator, the Lua 5.5.1 native plugins of Android, iOS, macOS,
Windows and Linux, the WebGL sources, the guides, and the examples and
tutorial as samples. No version has been released yet; once one is, install
it one of these ways:

- **Tarball:** download `com.xlua-ng.xlua-<version>.tgz` from the
  [releases](https://github.com/emindeniz99/xlua-ng/releases) (check it
  against `SHA256SUMS.txt`), then in Window > Package Manager press "+",
  choose "Add package from tarball..." and pick the file. Keep the file in
  the project, for example in `Packages/`, since the manifest points at it.
  From Unity 6.7 on, extract it instead: the content of its folder `package`
  goes into `Packages/com.xlua-ng.xlua` (Unity blocks tarballs without a
  signature by default).
- **Git URL:** "+" > "Add package from git URL..." with
  `https://github.com/emindeniz99/xlua-ng.git#upm/v<version>` for one version,
  or `#upm` for the newest. The `upm` branch is created with the first
  release that publishes it ([release.md](docs/design/release.md)).
- **From source:** as in the [quick start](#1-put-the-package-into-your-project),
  or as a tarball:

  ```sh
  python3 Tools/make_upm_package.py --output ../xlua-package \
      --plugins ../xlua-build/plugin_lua55 --source-gen ../xlua-sourcegen \
      --tarball ../com.xlua-ng.xlua.tgz
  ```

  The version comes from `VERSION`.

Remove a copied `Assets/XLua` and the xLua libraries in `Assets/Plugins`
first: the package has the same assemblies and GUIDs as the Assets layout,
and two copies conflict ([MIGRATING.md](docs/MIGRATING.md#upm-package-preview)).
A released package also has the hotfix injector. In a package that you build, add it with
`python3 Tools/build_tools.py --output ../xlua-tools` (needs Mono) and `--hotfix-tools ../xlua-tools`.
The samples import into `Assets/Samples/xLua-NG/<version>/` and use uGUI.

### Build the native library yourself

The repository ships no binaries. Build the library for each target with the
scripts in `build/` (the tools are pinned in [mise.toml](mise.toml); see
[build/README.md](build/README.md) for Android, iOS, Windows, Linux and the
build options). For the Editor on a Mac:

```sh
XLUA_BUILD_ROOT=../xlua-build build/make_osx_lua55.sh           # Plugins/xlua.bundle
XLUA_BUILD_ROOT=../xlua-build build/make_osx_silicon_lua55.sh   # Plugins/arm64/libxlua.dylib
```

For the Editor on Linux (in `build/`, since this script writes to the
current directory; the parentheses keep your shell in the repository) and on Windows (with Visual Studio's C++ tools):

```sh
(cd build && ./make_linux_lua55.sh)    # build/plugin_lua55/Plugins/x86_64/libxlua.so
```

```bat
build\make_win_lua55.bat
```

In step 1 of the quick start, `--plugins` then names the `plugin_lua55` folder in place of `xlua-libraries`; it may be given
several times.

The macOS, iOS and Android scripts write `plugin_lua55/Plugins/...` under
`XLUA_BUILD_ROOT`, and without that variable into `build/`, as the Linux and
Windows scripts do. A `native-build.yml` run also uploads the libraries as
artifacts. WebGL has no prebuilt library: Unity compiles the C sources into
the player ([Unity WebGL](build/README.md#unity-webgl)).

### In Assets instead of a package

Upstream's layout, which also takes Lua 5.4, 5.3 and LuaJIT.

1. **The native libraries.** Download them as in step 1 of the [quick start](#1-put-the-package-into-your-project), up to
   the loop; for Lua 5.4.9 or 5.3.6 write that version in place of `5.5.1` in the loop. Or [build them](#build-the-native-library-yourself),
   as you must for LuaJIT.
2. **Copy** `Assets/XLua` (at least `Core` and `Src`) and `Assets/Plugins` from this repository into your project's `Assets`
   folder, then the `Plugins` folder of the libraries over `Assets/Plugins`:

   ```sh
   cp -R xlua-ng/Assets/XLua xlua-ng/Assets/Plugins <project>/Assets/
   cp -R xlua-libraries/Plugins <project>/Assets/   # or build/plugin_lua55/Plugins, if you built them
   ```
3. **[Install the source generator](#install-the-source-generator).**

The committed `.meta` files carry the plugins' import settings. Unity deletes a `.meta` whose library is missing,
so when you add a platform later, copy its `.meta` files from this repository
again, together with the library. For a WebGL player also copy `build/` next to
your `Assets` folder: `Assets/Plugins/WebGL/xlua_webgl.cpp` includes the C
sources from `../../../build/`. The [examples](docs/EXAMPLES.md) and the
[tutorial](Assets/XLua/Tutorial/) are learning material; leave them out of a
production project.

Scripts without an asmdef see xLua as before. An asmdef of yours that uses
xLua adds `XLua` and `XLua.Core` to its references; see
[MIGRATING.md](docs/MIGRATING.md#xlua-in-its-own-assemblies-asmdefs-the-default)
for the layout and the way back to Assembly-CSharp.

### Install the source generator

For the layout in `Assets`; the package has it already.

Build it with the .NET SDK pinned in [mise.toml](mise.toml) (with
[mise](https://mise.jdx.dev), `mise install dotnet`; a `dotnet` on `PATH` works
too) and install it next to the `XLua` asmdef:

```sh
python3 Tools/build_source_generator.py --output ../xlua-sourcegen \
    --install <project>/Assets/XLua/Src/Analyzers
```

Then configure the types Lua uses with attributes
([Configuration](Assets/XLua/Doc/Configure_EN.md)). Without the generator,
xLua binds every type through reflection, and a player cannot turn Lua
functions into most `[CSharpCallLua]` delegates.

**Unity 2021.3 on Windows and Linux cannot run the generator.** Its compiler
is Roslyn 3.9 and the generator needs 4.3 or later. Unity logs warning CS8032
and generates no bindings. Scripts still run in the Editor, but an IL2CPP
build with `[CSharpCallLua]` configuration fails. Use Unity 2022.3 or later on
those systems ([compiler versions](build/SOURCEGEN_SPIKE.md#notes)).

## Migrating from Tencent/xLua

[UPGRADING.md](docs/UPGRADING.md) is one page with what most projects meet, each with
its error text and the remedy. [MIGRATING.md](docs/MIGRATING.md) lists every behaviour change against
upstream and what to do once: install the source generator, convert the
configuration lists, delete the output of Generate Code, and check the asmdef
references. [UPSTREAM.md](UPSTREAM.md) tracks the upstream issues and their
status here.

Your scripts keep upstream's silent conversions: `p:Hit('x')` still passes 0. New
projects get an error there from the quick start's `XLUA_STRICT_ARGUMENTS`; [switch it on when you are
ready](docs/MIGRATING.md#switching-on-xlua_strict_arguments).

## Documentation

The guides are on the [documentation website](https://emindeniz99.github.io/xlua-ng/),
built from the Markdown in this repository ([index](docs/README.md)).

- [Tutorial](Assets/XLua/Doc/XLua_Tutorial_EN.md),
  [Configuration](Assets/XLua/Doc/Configure_EN.md),
  [API reference](Assets/XLua/Doc/XLua_API_EN.md),
  [FAQ](Assets/XLua/Doc/Faq_EN.md)
- [Loading Lua sources](Assets/XLua/Doc/Lua_Loaders.md): Resources,
  StreamingAssets, downloads, AssetBundles, Addressables
- [Shipping Lua as bytecode](Assets/XLua/Doc/Bytecode.md),
  [profiling, garbage and memory](Assets/XLua/Doc/Performance_Analysis.md),
  [completion for `CS.*` in your editor](Assets/XLua/Doc/LuaCATS.md)
- [LuaScript](Assets/XLua/Doc/LuaScript.md),
  [Security and sandboxing](Assets/XLua/Doc/Security.md),
  [Hotfix guide](Assets/XLua/Doc/Hotfix_EN.md),
  [Examples](docs/EXAMPLES.md)
- [Native builds](build/README.md), [test suites](Test/README.md),
  [CI without a release](.github/CI.md)
- Decisions in [docs/design](docs/design/), research behind them in
  [docs/research](docs/research/README.md), measurements in
  [SIZE.md](build/SIZE.md)

English is the maintained documentation language; the
[Chinese page](docs/QUICKSTART_ZH.md) is a short summary for getting started and
migrating.
[Tencent's original documentation](https://github.com/Tencent/xLua/tree/master/Assets/XLua/Doc)
and [the Chinese sources before the cleanup](https://github.com/emindeniz99/xlua-ng/tree/b14ab72dd6bd34293f50c92472e0919dd0b4d677/docs/zh-CN)
remain available for reference.

## Contributing

Read [CONTRIBUTING.md](CONTRIBUTING.md) (and [AGENTS.md](AGENTS.md) for the
design rules, commit format and test requirements). Contributions from
developers of all nationalities are welcome; English is preferred for issues
and pull requests. Report problems in the
[issue tracker](https://github.com/emindeniz99/xlua-ng/issues) with the Unity
version, Lua version, preset, platform, scripting backend and a reproducer.
For upstream community information, see [Tencent/xLua](https://github.com/Tencent/xLua);
this fork is developed independently.

## Security

Report vulnerabilities privately, as described in [SECURITY.md](SECURITY.md).

## License and attribution

xLua-NG is released under the MIT license and derives from Tencent/xLua. The
original Tencent copyright and MIT license notices are preserved in
[LICENSE.TXT](LICENSE.TXT). Embedded runtimes and native dependencies keep
their own license notices ([DEPENDENCIES.md](DEPENDENCIES.md)).

The logo used in the documentation (`Assets/XLua/Doc/logo.png` and the website)
is Tencent's original xLua artwork, kept from the upstream project.
