# The package under Unity's compiler, linker and IL2CPP

Date: 2026-12-24. Question: what goes wrong in a player when the UPM package
is compiled, stripped and converted by Unity's own tools? The Android suite
([il2cpp-suite.md](il2cpp-suite.md)) runs at Minimal stripping only.

Marks: [C] confirmed here by a run, [U] unconfirmed.

## How

The compiler, UnityLinker, il2cpp, libil2cpp, the class libraries and the
engine assemblies come from the public Linux editor images of 2021.3.45f2 and
6000.0.85f1 (`unityci/editor`, `linux-il2cpp`). No editor ran and no licence
was used. `Test/UnityMatrix/il2cpp_linux.py` builds the package with
`Tools/make_upm_package.py`, compiles its assemblies with the defines of a
Linux IL2CPP player, strips them with the link.xml that the source generator
wrote, and builds a program without the engine for Linux x64
([Test/README.md](../../Test/README.md#the-general-suite-as-il2cpp-code-without-an-editor)).

## Compiling

`Test/Native/editor_compile_check.py` with the two images: every configuration
that both compilers can build has no error. The Linux compiler of 2021.3 is
Roslyn 3.9, which cannot load the source generator, so those configurations
fail there, as [release.md](../design/release.md) says. The .NET Framework
profile was not finished. [C]

## What stripping removed

A game that calls `Get<T>`, `GetInPath<T>` and `Cast<T>` with four classes
that it never creates, has one method with two `in` parameters on a
`[ReflectionUse]` class, and uses `CS.XLua.Cast` from Lua. The same on both
versions; Low was tried on 6000.0 only. [C]

| | Minimal, Low | Medium | High |
|---|---|---|---|
| Constructors of the four classes left | 4 | 0, now 4 | 0, now 4 |
| `in` marks left on the two parameters | 2 | 2 | 0, now 2 |
| Constructors of `XLua.Cast` types left | 10 | 0, now 10 | 0, now 10 |

- **`LuaTable.Get<T>` and its relatives returned null** for such a class, and
  the script or the game went on with it.
- **`CS.XLua.Cast.Int32(1)`** raised `No such type`.
- **An `in` parameter came back as an extra result** through a reflection
  wrapper: the attribute on it is all that tells it from `ref`.

The fixes use what the linker reads by name: an attribute called
`PreserveAttribute`, .NET's `DynamicallyAccessedMembersAttribute` on the type
parameter, and a `Type.GetType` with a constant. None needs the source
generator or a link.xml. `CaseStrippedPlayersKeepWhatLuaReaches` checks the
marks in every managed run.

**Still removed**, because the linker cannot see it: classes that a table
reaches another way (the type of a field, the elements of a list, a delegate's
result), and the game's own types that only Lua names. The guides tell users
to mark them ([FAQ](../../Assets/XLua/Doc/Faq_EN.md)).

## Running at High

With 6000.0.85f1, Lua 5.5.1, Linux x64, `batch/2026-12-24-b` at `44661ad`. [C]

- `Il2cppLinux/Stripped.cs`, a game that marks nothing: all 15 checks pass. On
  `b8d1fe8`, before the fix, all 15 fail. The method with two `in` parameters
  gave 3 results instead of 1.
- The general suite, its own types kept: 572 of 572 in both luaunit modes. It
  has the `in` parameters in generated and in reflection wrappers, and the new
  paths for strings, structs and results of `perf/call-steps`.
- `batch/2026-12-24-d` at `25c750a`: 576 of 576 in both modes, also with
  `XLUA_PRESET_MINIMAL` and a minimal plugin, Lua 5.4.9. The first run with
  the minimal preset, at `1144c4e`, had 3 failures of 572. Two cases needed reflection. The third
  asked for `debug.sethook`, which a minimal player does not have; that case
  tests nothing there now.

## Not checked

The engine, players, the editor's own steps, phones, Windows, macOS, WebGL,
hotfix, Unity 7. [U] 2021.3 and 2022.3 ran later:
[2026-12-24-il2cpp-older-unity.md](2026-12-24-il2cpp-older-unity.md).
