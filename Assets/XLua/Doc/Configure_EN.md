# XLua configuration

xLua's configuration is a set of attributes in the `XLua` namespace. They take two forms:

* **On a type or member**, for code you own: `[LuaCallCSharp] public class A`, `[BlackList] public void Debug()`.
* **At assembly level**, with the configured type as an argument, for any type, including engine, .NET, package and generic types you cannot annotate: `[assembly: LuaCallCSharp(typeof(GameObject))]`.

An attribute on a type and an assembly-level attribute that names the type configure the same. The xLua source generator reads both while the scripts compile and writes the bindings into the assembly that declares each attribute; see [The source generator](#the-source-generator) below. Without it, xLua reaches the configured types through reflection, in the Editor also through Reflection.Emit, and an IL2CPP player build with `CSharpCallLua` configuration fails, since such a player cannot turn Lua functions into those delegates and interfaces.

**Where xLua compiles.** xLua ships assembly definitions: `Assets/XLua/Core` compiles into `XLua.Core`, `Assets/XLua/Src` into `XLua`, and their `Editor` folders into `XLua.Core.Editor` and `XLua.Editor`. Configuration in scripts without an asmdef (Assembly-CSharp, Assembly-CSharp-Editor) sees xLua as before. Configuration in an asmdef of yours needs `XLua` and `XLua.Core` in its Assembly Definition References; **XLua > Validate Setup** reports asmdefs that lack them. **XLua > Project Layout > Use Assembly-CSharp (no asmdefs)** puts xLua back into Assembly-CSharp, as upstream xLua; see [MIGRATING.md](../../../docs/MIGRATING.md#xlua-in-its-own-assemblies-asmdefs-the-default).

**Tagging**

xLua generates code only for the types that you name with an attribute. For a C# type that Lua calls, that is `LuaCallCSharp`:

~~~csharp
[LuaCallCSharp]
public class Enemy
{

}
~~~

**Assembly-level attributes**

Sometimes we cannot directly tag a type, such as a system API, a library without source code, or an instantiated generic type. Name it in an assembly-level attribute instead, in any C# file of the assembly that should hold its bindings:

~~~csharp
[assembly: LuaCallCSharp(typeof(GameObject))]
[assembly: LuaCallCSharp(typeof(Dictionary<string, int>))]
~~~

`LuaCallCSharp`, `CSharpCallLua`, `GCOptimize`, `ReflectionUse` and `Hotfix` also take several types in one attribute, with the flags of `GCOptimize` and `Hotfix` first, for all of them:

~~~csharp
[assembly: LuaCallCSharp(typeof(GameObject), typeof(Transform), typeof(Vector3))]
[assembly: GCOptimize(OptimizeFlag.PackAsTable, typeof(Game.Pair), typeof(Game.Range))]
[assembly: Hotfix(HotfixFlag.IntKey, typeof(Game.Shop), typeof(Game.Bag))]
~~~

Both forms mean the same: one attribute with several types configures each of them as one attribute per type would. `BlackList`, `DoNotGen` and `AdditionalProperties` name members of one type, so they take one type each.

Rules for the assembly-level form:

* The bindings are generated into the assembly that declares the attribute. Put the attributes in a script of a player assembly, not under an `Editor` folder, whose assembly is not in players. Configuration for Editor-only types (`UnityEditor`) belongs in an Editor assembly.
* `[assembly: Hotfix(typeof(T), flags)]` must be in the assembly that defines `T`, where the hotfix bridges are generated; see [Hotfix_EN.md](Hotfix_EN.md#configure-types-to-patch).
* [Assets/XLua/Examples/XLuaConfig.cs](../Examples/XLuaConfig.cs) configures the examples this way.

**Configuration lists are not read**

Upstream xLua also read static fields and properties marked with a configuration attribute, such as `[LuaCallCSharp] public static List<Type> mymodule_lua_call_cs_list` or a property that computes its types with LINQ. The source generator does not read them; it reports each with info `XLSG011`, the Editor warns after each compilation, and **XLua > Validate Setup** lists them. **A project with such lists works in the Editor and fails in a player:** the Editor still reads `[CSharpCallLua]` lists and makes the delegates and interfaces itself, and a player cannot. Convert the lists once with **XLua > Migrate Configuration to Attributes** (or `XLuaGenerate --migrate` outside Unity), which evaluates them, computed lists and `Func<MemberInfo, bool>` filters included, and writes the same configuration as assembly-level attributes, one `XLuaConfig.cs` per assembly. Then delete the lists. See [Converting configuration lists](Migrating_Configuration.md).

The reflection and emitted wrappers in the Editor and outside Unity still apply `[BlackList]` lists and filters, for types without generated bindings; the source generator and the reflection wrappers in players apply only the `BlackList` attributes (on members and at assembly level).

### XLua.LuaCallCSharp

When adding this configuration for a C# type, xLua will generate the adapter code for this type (including constructing an instance for the type, and accessing its member properties & methods and static properties & methods). Otherwise, it will try to gain access using the reflection mode with lower performance. In the [minimal preset](#presets) there is no reflection mode: using a member of a type without this configuration raises an error that names the type, unless `XLUA_REFLECTION` is defined.

Adding this configuration to a static class of extension methods will also generate the adaptation code and append it to the member methods of the extended type. The source generator merges extension methods into a wrapper only within one assembly, so configure the extended type in the assembly of the extension class.

On a delegate type this configuration makes Lua call its delegates (`world.OnHurt(who, 5)`) without reflection and without garbage for the arguments: `[assembly: XLua.LuaCallCSharp(typeof(System.Action<int>))]` for a type you cannot change. It is separate from `CSharpCallLua`, which is for the other direction, a Lua function that C# calls through a delegate.

The code covers the type itself, not its base classes. A method of a base class goes through the base class's generated code if that has LuaCallCSharp too, and through reflection otherwise. A player build keeps the public members that a configured class inherits, such as `GetComponent` of a `MonoBehaviour`, so that they are there for reflection; configure `MonoBehaviour` and `Component` too if scripts call them often.

In an IL2CPP player generated code is much faster than reflection. Five kinds of call measured took five to eleven times as long through reflection: 718 against 63 ns for a method with two `int`s, 614 against 59 ns for setting an `int` property ([the measurement](https://github.com/emindeniz99/moonsharp/blob/next/src/DevTools/Research/WhichOne/README.md), Linux x64, not a phone). A development build with IL2CPP, and play mode of a project that builds with IL2CPP, log one warning for the first type that Lua uses without generated bindings. Add LuaCallCSharp to the type, or ReflectionUse if reflection is meant; the define `NOT_GEN_WARNING` names every such type.

Reflection is not only slow. In an IL2CPP player it also fails for a member that was stripped, unless the type has ReflectionUse (below).

Code stripping and LuaCallCSharp types: the generated code calls the members it binds, so il2cpp keeps them. In the legacy preset, and in the [minimal preset](#presets) with `HOTFIX_ENABLE`, the source generator also lists every LuaCallCSharp type for `link.xml` with `preserve="all"`, as upstream xLua's `link.xml` did, so members that only reflection reaches stay too: private members through `xlua.private_accessible` or `xlua.access`, and members your own C# reflects on. The minimal preset without `HOTFIX_ENABLE` keeps only what the generated code calls (and the `DoNotGen` members), since Lua cannot reach the others there; add ReflectionUse for a bound type whose other members your C# reaches by reflection. See [MIGRATING.md](../../../docs/MIGRATING.md#source-generator-preview), "Stripping (M5)".

> **A stripped member reads as nil, with no error.** In an IL2CPP player, a member of a type that Lua reaches through reflection is gone if no C# code references it and nothing preserves it: Lua then reads nil for it (a method call raises "attempt to call a nil value"; a field, property or constant just gives nil), while the Editor, which strips nothing, has it. Engine and .NET types are stripped even with Minimal stripping; `const` fields such as `System.Int64.MaxValue` are always candidates, because C# copies their value into the code that uses them. Mark every type that Lua uses without `LuaCallCSharp` with `[ReflectionUse]` (or `[assembly: ReflectionUse(typeof(T))]`), and test it in a player. See the [FAQ](Faq_EN.md#why-is-a-c-member-nil-in-an-il2cpp-player-when-the-editor-has-it).

### XLua.ReflectionUse

When adding this configuration to a C# type, the source generator lists the type for `link.xml` with `preserve="all"` in every preset (`XLua.LinkXml.g.cs`, compiled only in the Editor), and a player build passes those entries to UnityLinker, so il2cpp strips none of the type's members.

For extension methods, you must add LuaCallCSharp or ReflectionUse to make them accessible.

Give every type that Lua uses LuaCallCSharp or ReflectionUse, so that it works on all platforms.

In the [minimal preset](#presets), ReflectionUse only writes `link.xml` entries. It does not let Lua reach its type through reflection: using a member of a ReflectionUse type without LuaCallCSharp still raises `has no generated bindings`. The entries keep the type for the reflection APIs that a script calls by name, which the preset keeps: `xlua.get_generic_method` and `xlua.tofunction`, and with `HOTFIX_ENABLE` `xlua.private_accessible` and `xlua.access`. To reach types without bindings through reflection in the minimal preset, define `XLUA_REFLECTION`, which turns the reflection fallback back on for the whole project; there is no per-type switch.

### XLua.DoNotGen

This indicates that some of the functions, fields, and properties in a type do not generate code and are accessed through the reflection mode.

Name the type and the members at assembly level: `[assembly: DoNotGen(typeof(Game.Big), "RarelyUsed", "Other")]`. A name that matches no member gives warning `XLSG003`.

The differences from ReflectionUse are: 1. ReflectionUse specifies the entire type; 2. Upon the first access to a function (field, property), ReflectionUse will wrap the entire type, while DoNotGen will only wrap the function (field, property). In other words, DoNotGen is lazier.

The differences from BlackList are: 1. BlackList cannot be used when it is configured. 2. BlackList can specify an overloaded function, while DoNotGen cannot.

### XLua.CSharpCallLua

This allows you to adapt a Lua function to a C# delegate (one scenario is various callbacks at the C# side: UI events, delegate parameters, such as List&lt;T&gt;:ForEach; another scenario is to use the Get function of LuaTable to indicate that a Lua function is bound to a delegate), or to adapt a Lua table to a C# interface. The delegate or interface needs this configuration.

### XLua.GCOptimize

A C# pure value type (Note: It refers to a struct that contains only the value type, and it can nest other structs that contain only the value type) or a C# enumerated value has this configuration. xLua generates gc-optimized code for this type. The result is that the value type is passed between Lua and C# with no (C#)gc alloc generated, and that no gc is generated during array access to this type. For various GC-free scenarios, refer to the 05\_NoGc example.

For non-enum complex types with a parameterless constructor, the generator also emits conversion code from a Lua table to the type and to a one-dimensional array of that type. This will optimize the performance of this conversion, including fewer gc allocs.

In the [minimal preset](#presets) this generated conversion is the only one: a Lua table passed where C# expects a class or struct (a parameter, `LuaTable.Get<T>`, `LuaTable.Cast<T>`, a delegate's result, the elements of a list) converts only if the type has `GCOptimize`, a class with a public parameterless constructor or a struct. Otherwise the conversion raises `cannot convert a table to T: T has no generated table converter ...`. `LuaCallCSharp` does not write a table conversion. Pass a C# object instead of a table, add `GCOptimize` (`[assembly: XLua.GCOptimize(typeof(T))]` for a type you cannot change), or define `XLUA_REFLECTION`.

With the source generator, Lua reads and writes the number and `bool` fields of a `LuaCallCSharp` struct with `GCOptimize` in its own copy, without a call into C#. For properties this is so only in Unity's own types, and only for reading: a public field is the fast choice for a struct that scripts work with.

A `LuaCallCSharp` struct that could have `GCOptimize` and does not gets warning `XLSG015`: each result of the type is an object that Lua's collector finds in one step, and hundreds of them in a frame make a long one. If Lua rarely gets the struct, silence it with the line `-nowarn:XLSG015` in `Assets/csc.rsp`, or in a `csc.rsp` next to the asmdef.

xLua's own list has `Vector2`, `Vector3`, `Vector4`, `Color`, `Quaternion`, `Ray`, `Ray2D`, `Bounds`, `Rect`, `Vector2Int`, `Vector3Int` and `Color32`. A game whose scripts use another one, such as `Plane`, `Matrix4x4`, `RectInt` or `BoundsInt`, adds it with `[assembly: XLua.GCOptimize(typeof(UnityEngine.Plane))]`; each type adds about 12 to 17 KB of code to the player (x64, before compression).

xLua configures no type of Unity's physics, as a project can turn that module off. A game that casts rays wants `[assembly: XLua.GCOptimize(typeof(UnityEngine.RaycastHit))]` and the same for `LuaCallCSharp`.

### XLua.AdditionalProperties

This is GCOptimize's extended configuration. Sometimes, some structs want to make the field private and access the field through the property. In this case, you need to use this configuration (by default, GCOptimize only packetizes/depacketizes the public field).

A struct that keeps part of its value elsewhere, such as an auto-property without this configuration, a `record struct`, `DateTime`, `UnityEngine.RaycastHit` or a private field, is copied as the bytes C# keeps it in, so nothing of it is lost. That needs a struct without references: with a `string` or a class inside it is passed as a boxed object, and the generator reports warning `XLSG010` with the name of the field or property. Mark an auto-property that has a public `get` and `set` with `[AdditionalProperties]` to let a Lua table set it.

Name the type and its properties at assembly level: `[assembly: AdditionalProperties(typeof(UnityEngine.Ray), "origin", "direction")]`. xLua configures several UnityEngine value types this way in [GenAttributes.cs](../Src/GenAttributes.cs).

### XLua.BlackList

If you do not want to generate an adaption code for a member of a type, you can implement it with this configuration.

The tagging method is relatively simple, and the corresponding member can be added.

For a type you cannot tag, name the member at assembly level. A method also lists its parameter types, so that one overload can be excluded; listing none means the overload without parameters. The by-name form takes `Type.ToString()` names, for members that do not exist on every build target or in every Unity version: a name that matches nothing is only info `XLSG003` in that form.

For example, the following keeps a method of Application and one of File from Lua, and a property that only the Editor has:

~~~csharp
[assembly: BlackList(typeof(UnityEngine.Application), "Quit")]
[assembly: BlackList(typeof(System.IO.File), "Delete", typeof(string))]
// by name:
[assembly: BlackList("UnityEngine.MonoBehaviour", "runInEditMode")]
~~~

A `Func<MemberInfo, bool>` filter cannot run in the compiler. The migration tool evaluates such a filter once and writes one `BlackList` attribute per member it matches.

## The source generator

The source generator (`XLua.SourceGenerator.dll`, from [General/SourceGenerator](../../../General/SourceGenerator)) is a Roslyn analyzer that needs a compiler of version 4.3 or later: Unity 2022.3 and Unity 6 have one, and Unity 2021.3 only on macOS (2021.3.45f2 on Windows and Linux has Roslyn 3.9, logs warning CS8032 and generates nothing). Unity runs it whenever the scripts compile, so the bindings follow the configuration and the code; there is no generation step and no generated folder.

1. Install it. In the Assets layout, build it with the .NET SDK pinned in `mise.toml` and copy it next to the `XLua` asmdef:

   ```sh
   python3 Tools/build_source_generator.py --output <build folder> --install <project>/Assets/XLua/Src/Analyzers
   ```

   The `.meta` it writes gives the DLL the `RoslynAnalyzer` label, which makes Unity hand it to the compiler. A UPM package built with `python3 Tools/make_upm_package.py --source-gen <build folder>` has it in `Runtime/Analyzers`.
2. Unity runs it in every assembly that references `XLua`: Assembly-CSharp, Assembly-CSharp-Editor, and each asmdef of yours that lists `XLua` in its references. Such an asmdef also needs `XLua.Core`, or it gets error `XLSG012`, with the line to add, and no bindings. After **XLua > Project Layout > Use Assembly-CSharp (no asmdefs)** no asmdef scopes the analyzer, so Unity runs it in every assembly, and the bindings go into Assembly-CSharp, which then holds xLua.
3. Configure the types with the attributes above and let Unity compile. The compiler reports configuration problems as `XLSG` diagnostics with file and line ([all of them](../../../docs/design/source-generator.md#58-diagnostics)).

`GEN_CODE_MINIMIZE` (Player Settings > Other Settings > Scripting Define Symbols) selects minimized wrappers: each wrapped member becomes a C# method that one native trampoline calls, instead of a native callback of its own, which makes an IL2CPP player with many wrapped types smaller and each call into C# a few nanoseconds slower. Set it in the Player Settings, so that xLua and every assembly with bindings compile with it; an assembly whose define differs from xLua's gets warning `XLSG013`, and its wrappers follow xLua's mode. The minimal preset (`XLUA_PRESET_MINIMAL`) selects the same mode, unless `XLUA_NO_GCM` is defined too, which keeps the plain wrappers ([MIGRATING.md](../../../docs/MIGRATING.md#presets)).

When the generator did not run for an assembly with configuration (for example warning CS9057, a compiler older than the one it needs, or CS8032, which can also mean another load error: read the full warning), the Editor logs an error after each domain reload, [**XLua > Validate Setup**](#validate-setup) names the assembly and the likely cause, and an IL2CPP player build with `CSharpCallLua` configuration in it fails. What the generator writes, and what it leaves to reflection, is in [MIGRATING.md](../../../docs/MIGRATING.md#source-generator-preview).

Output of the removed **XLua > Generate Code** (`Assets/XLua/Gen/*.cs`: `XLuaGenAutoRegister.cs`, `DelegatesGensBridge.cs`, `WrapPusher.cs`, `PackUnpack.cs`, `EnumWrap.cs`, the `*Wrap.cs` and `*Bridge.cs` files, and its `link.xml`) no longer compiles. Delete it, but keep `Assets/XLua/Gen/Resources` if it holds hotfix id maps. **XLua > Validate Setup** reports such files. The steps for a project that used Generate Code are in [MIGRATING.md](../../../docs/MIGRATING.md#generate-code-removed).

### Editor settings

These settings are static fields or properties of a static class, marked with an attribute. Put them in an Editor script.

### CSObjectWrapEditor.GenPath

The folder of the hotfix id maps, with the type being a string: the injector writes `Resources/hotfix_id_map*.lua.txt` there (see [IntKey](Hotfix_EN.md#intkey)). By default, it is &quot;Assets/XLua/Gen/&quot;. It was also the output folder of the removed Generate Code.

### CSObjectWrapEditor.LuaCATSPath

Configures the output folder of &quot;XLua/Generate LuaCATS Definitions&quot;, with the type being a string. By default, it is &quot;LuaTypes/&quot; in the project folder, outside Assets. See [LuaCATS definitions](LuaCATS.md).

### CSObjectWrapEditor.LuaCATSFileSuffix, LuaCATSStrict, LuaCATSLuarcPath

Further LuaCATS options: the ending of the file names (a string, default &quot;.lua&quot;), strict `CS` names (a bool, default false), and the `.luarc.json` the generator writes (a string; empty turns it off). See [LuaCATS definitions](LuaCATS.md#options).

`CSObjectWrapEditor.GenCodeMenu`, which marked methods for the Generate Code menu to run, was removed with that menu; see [Custom code generation](Custom_Generate_EN.md).

## Validate Setup

**XLua > Validate Setup** looks for faults of the setup and changes nothing. Each fault is a warning in the Console with what to do; without one it says `xLua setup: no problems found.` It sees the project, not what a script does. It checks:

* **The native library**: the Editor's loads and fits the C# (if not, the configuration is not checked); a library with `xlua` in its file name is enabled for the active build target; on Android there is one for each CPU of the player (ARM64, ARMv7), aligned to 16 KB.
* **The source generator**: it is installed with its `RoslynAnalyzer` label, and every assembly with configuration has generated bindings. If one has none, the message gives the likely cause.
* **Your assembly definitions**: those under `Assets` whose scripts use xLua reference `XLua`, and `XLua.Core` too if they hold configuration.
* **Configuration lists** of Tencent's xLua: those with types that lack the attribute, those whose code throws, and entries of `[BlackList]` lists that name a type or member that does not exist. A list whose types all have the attribute too, for a package that also supports Tencent's xLua, is no fault.
* **Files of an older xLua**: output of Generate Code in the `GenPath` folder, and Lua modules that xLua once shipped in `Assets/XLua/Resources`. A copy of `xlua/util.lua.txt` in any `Resources` folder replaces the module built into xLua; the warning says whether you or xLua wrote it.
* **Lua files in a `Resources` folder** that end in `.lua`: Unity loads only `.lua.txt` and `.lua.bytes` from there.
* **Hotfix**, with `HOTFIX_ENABLE`: the injector and Mono.Cecil are there and belong to this version of xLua.
* **LuaCATS**: the [output folder](LuaCATS.md#options) can be written, the file suffix ends in `.lua`, and a `.luarc.json` of your own has the settings that the definitions need.

In a script, `CSObjectWrapEditor.SetupValidator.Validate()` returns the messages. Outside Unity, `XLuaGenerate.exe --validate` prints them and exits with 1; it does not check what only Unity knows (import settings, assembly definitions, the label, `.lua` files in `Resources`), and old modules only in folders given with `--resources-root`.

## Presets

xlua-ng's optional parts are switched with scripting defines (C#) and with
options of the native build. A preset sets many of them at once.

* **legacy** (the default) needs no setting. It behaves like upstream xLua, with
  every part included.
* **minimal** leaves out the StreamingAssets loader (one line adds the same
  lookup back: `luaenv.AddLoader(StreamingAssetsLoader.Load)`, see
  [Loading Lua sources](Lua_Loaders.md#streamingassets)), `SignatureLoader`, the
  `template` library in players, `xlua.util`, `perf.profiler` in release
  players, `xlua.load_assembly`, LuaSocket, `io`, most of `os`, `dofile` and
  C modules loaded at run time, turns on
  the [opt-in bridge hardening](Security.md#opt-in-bridge-hardening), and
  turns off the reflection fallback and the Editor's CodeEmit: Lua reaches only
  the C# types and members the source generator binds, in the Editor as in
  players, and anything else raises an error that names the type and the fix.
  The [bridge checks](Security.md#bridge-checks-in-debug-builds) run in the
  Editor and Development Builds with every preset.

**minimal is no sandbox.** Without `io` a script can still read files through
`package.path` and `require`, and `load` accepts binary chunks, which can crash
the process. Run scripts you do not trust in [`LuaScript`](LuaScript.md).

**minimal uses the minimized wrappers (GCM, `GEN_CODE_MINIMIZE`) by default:
a smaller player, each Lua-to-C# call a little slower.** Define `XLUA_NO_GCM`
next to `XLUA_PRESET_MINIMAL` to keep the plain wrappers and the rest of the
preset. Measured in October 2026 with Unity 6000.3.21f1, Android ARM64 IL2CPP release players
([descriptor-wrappers.md](../../../docs/research/descriptor-wrappers.md)):
with a game-sized configuration (264 wrapped engine types) GCM made the APK
about 628 KB smaller than the plain wrappers, and on a moto g play 2024 phone
a call costs about 19 ns more over a mix of common calls (about 4%; +10 to
+47 ns for single calls; 24 ns before 2026-10-29, when the call into C# got
10 to 14 ns faster with either kind of wrapper). Keep GCM if player size matters more than the
calls your game makes every frame; use `XLUA_NO_GCM` if a hot path calls C#
thousands of times per frame and the size is acceptable.

To use **minimal**:

1. Add `XLUA_PRESET_MINIMAL` to **Player Settings > Other Settings > Scripting
   Define Symbols** for every platform you build. Add `XLUA_UTIL` as well if
   your Lua code uses `require "xlua.util"`, and `XLUA_REFLECTION` if it uses
   C# types that have no generated bindings, or passes Lua tables where C#
   expects classes or structs without `GCOptimize` (or the project has no
   source generator).
2. Build the minimal native plugin next to the default one, for example
   `XLUA_VARIANT=minimal XLUA_PRESET=minimal build/make_android_lua55.sh` and
   `XLUA_VARIANT=minimal XLUA_PRESET=minimal build/make_ios_lua55.sh`. Copy the
   `Plugins/<platform>/xlua-variants/minimal/` folders into `Assets/Plugins`
   and run **XLua/Plugin Variants/Copy Import Settings**.
3. Check with **XLua/Plugin Variants/Show Selection**: a release build takes the
   `minimal` plugins, a Development Build the `development` ones if you built
   them.

Without step 2 the build prints a warning and ships the default plugin, which
works with the minimal C# but is larger; a `LuaEnv` then takes away what the
minimal library does not contain (`io`, LuaSocket, C modules, most of `os`,
`dofile` and `loadfile`) when it starts. What each part changes, and how to keep
one part of the preset, is in [MIGRATING.md](../../../docs/MIGRATING.md#presets);
the native options are in [build/README.md](../../../build/README.md#presets).
