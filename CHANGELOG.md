# Changelog

Changes of xLua-NG by version, newest first. The version comes from the
`VERSION` file; `Tools/make_upm_package.py` copies this file into the UPM
package as its `CHANGELOG.md`, and a release build stops when this file has no
section for the version. Every change in behaviour against Tencent/xLua, with
the way back where there is one, is in
[MIGRATING.md](https://github.com/emindeniz99/xlua-ng/blob/main/docs/MIGRATING.md).
Upstream's own history (2.1.15 and before) is in
[Assets/XLua/CHANGELOG.txt](https://github.com/emindeniz99/xlua-ng/blob/main/Assets/XLua/CHANGELOG.txt).

Before a release, rename the section below to the released version (for
example `## 0.1.0 (2026-11-02)`) and set `VERSION` to the same version. The
section is also the text of the GitHub release. After the release, open a new
`## <next version>-dev (unreleased)` section above it
([docs/design/release.md](https://github.com/emindeniz99/xlua-ng/blob/main/docs/design/release.md)).

## 0.0.1-dev (unreleased)

xLua-NG is an independent fork of Tencent/xLua. It contains every upstream
commit up to November 2025 (59bf426), so also what upstream released as
2.1.16. It keeps the `XLua` namespace and the bridge API. This is its first
version. The API can still change, so read the changelog before each update.

### New

- **Lua 5.5.1** by default (upstream's default is 5.3.5, with 5.4.1 and LuaJIT
  as other builds). Lua 5.4.9, 5.3.6 and LuaJIT 2.1 are downloads for the
  Assets layout. 64-bit integers stay lossless on Lua 5.3 and later.
- **Bindings without a menu.** A Roslyn source generator writes them each time
  Unity compiles your scripts. Upstream's **XLua > Generate Code** is gone.
- **Configuration with attributes**, on a type or, for types you do not own,
  at assembly level: `[assembly: LuaCallCSharp(typeof(Transform))]`.
- **A UPM package** with the native plugins, the generator, the guides and two
  samples. xLua compiles into its own assemblies, so your asmdefs can use it.
- **A guide to shipping Lua as bytecode** with a build step: it loads about
  eleven times faster than source.
- **Presets.** The default keeps upstream's features; what behaves differently
  is in MIGRATING.md. The define `XLUA_PRESET_MINIMAL` leaves out parts such
  as LuaSocket, `io` and the reflection fallback, and locks down what Lua can
  reach in the bridge. The package has native libraries for it for Android and
  iOS; elsewhere the default library runs, and each `LuaEnv` takes LuaSocket,
  `io` and the like away when it starts.
- **`LuaScript` (preview)**: runs scripts you do not trust, with memory,
  instruction and time limits. They reach only the C# functions you register.
- **LuaCATS definitions** of your bound types for lua-language-server, and an
  Editor window that shows what holds Lua memory.
- **`XLUA_STRICT_ARGUMENTS`**, an optional define: a missing argument, or a wrong
  one for a number or `bool`, raises an error instead of passing 0 or `true`. The
  quick start switches it on for new projects; a project that comes from
  Tencent/xLua stays as it is.
- **Fixes** for upstream issues, listed in
  [UPSTREAM.md](https://github.com/emindeniz99/xlua-ng/blob/main/UPSTREAM.md),
  and 17 fixes from Lua's development branch that are not in Lua 5.5.1, 5.4.9
  or 5.3.6.

### Before you move from Tencent/xLua

Check these ten changes first. The full list, with the old and the new
behaviour, is in
[MIGRATING.md](https://github.com/emindeniz99/xlua-ng/blob/main/docs/MIGRATING.md).

1. **Replace every xLua native plugin.** Upstream's libraries fail the version
   check when the first `LuaEnv` starts.
2. **Lua 5.5 is not Lua 5.3.** Compile Lua bytecode again: 5.5 refuses 5.3's.
   The variable of a `for` loop is read-only now; `for i = 1, 3 do i = i + 1 end`
   does not compile. The Lua manuals list the rest under "Incompatibilities".
3. **Delete the output of Generate Code** (`Assets/XLua/Gen/*.cs` and its
   `link.xml`). It no longer compiles. Custom generator templates have no
   replacement.
4. **Convert the configuration lists.** `[LuaCallCSharp] static List<Type>` and
   the other lists bind nothing now. Run **XLua > Migrate Configuration to
   Attributes** once, then delete the lists.
5. **Add references to your asmdefs** if their scripts use xLua: `XLua` and
   `XLua.Core`. Scripts without an asmdef need nothing. Code that used xLua's
   `internal` members, or named its assembly as `Assembly-CSharp`, must change.
6. **A fraction no longer fits a C# integer.** `obj:SetLevel(2.75)` or
   `obj:SetLevel(7 / 2)` raises "number has no integer representation"; before,
   the method got a wrong number. `3.0` still works. Use `math.floor`, or `//` on
   Lua 5.3 and later (LuaJIT does not have it).
7. **Overloads: the best match wins**, not the first one. `Foo(3)` calls
   `Foo(int)`, and `Foo(6 / 2)` calls `Foo(double)`, because 6 / 2 is a float on
   Lua 5.3 and later. LuaJIT has one number type and calls `Foo(int)` for both.
   Check the overloaded methods you call with numbers.
8. **nil for a struct or an enum raises an error**, and so does a table that
   sets none of the struct's fields. A mistyped `CS.MyEnum.Name` is nil, so it
   raises too.
9. **Sign your scripts again** if you use `SignatureLoader`. Files signed with
   upstream's tools (RSA-1024, SHA-1) are refused. Make a new key with
   `KeyPairsGen`, then use `FilesSignature`.
10. **Higher minimum systems:** Android 6.0 (API 23), iOS 15.0 and macOS 12.0.

Then run **XLua > Validate Setup**. It reports leftover files, missing asmdef
references and types without bindings. In the Editor and in Development Builds
xLua also throws when a second thread uses a `LuaEnv`; such code corrupted
memory before.

### Supported versions

| | |
| --- | --- |
| Unity on macOS | 2021.3 LTS to 6000.6 |
| Unity on Windows and Linux | 2022.3 LTS to 6000.6, not tested in Unity yet (below). Unity 2021.3 there has a compiler that is too old for the source generator: the Editor binds through reflection, but an IL2CPP build with `[CSharpCallLua]` types fails |
| Players in the package | Android (arm64-v8a, armeabi-v7a, x86_64, x86), iOS (device and Simulator), macOS (Apple silicon and Intel), Windows (x64, x86, ARM64), Linux (x64), WebGL |
| Lua in the package | 5.5.1 |
| Other downloads | Plugins of Lua 5.4.9, 5.3.6 and LuaJIT, with OpenHarmony for 5.3 to 5.5. LuaJIT has no Windows plugin in this release |
| Not included | UWP and Nintendo Switch |

### Install

1. Move your own files out of `Assets/XLua`, above all the configuration lists
   (often in its `Editor` folder; step 4 above converts them). Then remove
   `Assets/XLua` and the xLua libraries in `Assets/Plugins`. Leave
   `Assets/XLua/Gen/Resources` where it is if it holds hotfix id maps, because
   the injector writes them there.
2. Download `com.xlua-ng.xlua-<version>.tgz` below. `SHA256SUMS.txt` has its
   checksum.
3. Extract it to `Packages/com.xlua-ng.xlua` of your project; Unity finds it
   there by itself, and you commit the folder with your game. In bash:

   ```sh
   mkdir -p MyGame/Packages/com.xlua-ng.xlua
   tar -xzf com.xlua-ng.xlua-<version>.tgz -C MyGame/Packages/com.xlua-ng.xlua --strip-components=1
   ```

   "Add package from tarball..." in the Package Manager works up to Unity 6.6.
   Unity 6.7 blocks it by default, because the package has no signature.
4. Hotfix needs nothing more: the package has the injector. `xlua-tools_<tag>.tgz` is for projects that use the sources in
   `Assets/`.

### Update

Close Unity, which keeps the native library open. Delete
`Packages/com.xlua-ng.xlua`, extract the new version in its place, and delete
hotfix tools of an older version in the project's `Tools/`, which win over the package's: C#, native libraries and tools belong
together, and a `LuaEnv` refuses a library whose interface is another. Compile Lua
bytecode again. What changed is in this file, newest version first.

### When something does not work

**XLua > Validate Setup** and the
[FAQ](https://github.com/emindeniz99/xlua-ng/blob/main/Assets/XLua/Doc/Faq_EN.md)
first, then an [issue](https://github.com/emindeniz99/xlua-ng/issues/new/choose).
Security problems go to a [private report](https://github.com/emindeniz99/xlua-ng/security/advisories/new),
not into an issue.

The [README](https://github.com/emindeniz99/xlua-ng#readme) has a first script,
and the [documentation](https://emindeniz99.github.io/xlua-ng/) the guides.

### Not tested yet

- **Windows and Linux in Unity.** No Unity Editor or player has loaded these
  plugins. They pass the native checks outside Unity (x64 and ARM64 on
  Windows, x64 on Linux). The Windows x86 library passed the check of its
  exports only.
- **An iPhone.** The iOS players ran in the iOS Simulator only.
- **Unity 6.7 LTS** (released on 9 December 2026) **and Unity 7.** No editor of either has run xLua. For
  Unity 7's CoreCLR editor, what plain .NET 10 can show was tested and fixed
  (code reloads, callbacks, emitted bridges).
- **Android phones with 16 KB pages.** The emulator with 16 KB pages passed,
  and so did a phone with 4 KB pages.
- **The changes of December 2026** (more than 100 commits with fixes in the
  runtime, the source generator, the native library and the Lua sources) in any
  Unity editor or player. The test suites outside Unity pass with them, also
  built and run as IL2CPP code with 2021.3, 2022.3 and 6000.0, without the
  engine, on Linux. The Unity editor
  suite last ran in October 2026, on macOS.
- **macOS on an Intel Mac**, and IL2CPP players on macOS.
- **WebGL with the source generator's bindings**, and a WebGL release build
  from the package. A Development player from the package ran in Chrome on
  Unity 6000.6.
- **`LuaScript` in the Editor and on desktop from this package.** Its default
  plugins do not contain it; the Android and iOS `core` variants do.
