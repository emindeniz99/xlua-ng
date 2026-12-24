# Source generator bug hunt

Date: 2026-12-24. Snapshot: `0715ec1`. Host: Linux x64, .NET SDK 10.0.401
(Roslyn of that SDK), runtime net10.0, Lua 5.5 release plugin.

How it ran: the runtime (`General/vs2013/XLua.Mini.csproj` source list,
`XLUA_GENERAL`) compiled with `csc` for net10.0, once plain and once with
`GEN_CODE_MINIMIZE`. Each fixture compiled with the generator as analyzer and
run against `libxlua.so`. "refl" means the same fixture without the generator
(emitted or reflection wrappers). `repro/run.sh` does all of it; each fixture
has its command, the observed and the expected result in its header.

    XLUA_REPO=. XLUA_PLUGIN=<libxlua.so> XLUA_WORK=<scratch> \
      docs/research/2026-12-24-independent-review/generator/repro/run.sh <plain|gcm|refl> <langversion> <fixture.cs>

Every bug below was reproduced with that script. GCM mode and LangVersion
(9, 12, latest) give the same result unless a row says otherwise.

## URGENT: process crash or silent wrong data at run time

### U1. `[GCOptimize]` structs lose every value that is not in a public field

- Repro: `repro/gcoptimize_private_fields.cs`.
- Severity: wrong value at run time, silent. No diagnostic.
- Observed: a `[GCOptimize] record struct Pos(float X, float Y)`, a struct
  with auto-properties, a struct with one private field, a struct with an
  `int?` or `DateTime` field, and `[assembly: GCOptimize(typeof(DateTime))]`
  all come back from C# as zero: `0, 0, 0, "1//1", 1`. Without the generator:
  `4, 4, 42, "1/9/2020", 2020`.
- Cause: `General/SourceGenerator/XLua.SourceGenerator/Structs.cs:151-154`
  (`PublicFields`) and `:202-224` (`SizeOf`) count public fields only. A type
  whose state is private has size 0 and is "packable". The generated `Pack`
  is `return true;` and `UnPack` is `field = default(T)`. `Unassignable`
  (`:181-198`) does not look at non-public fields. `Nullable<T>`, `DateTime`,
  `Guid`, `TimeSpan` as field types take the same path.
- Note: `Assets/XLua/Doc/Configure_EN.md:103` says GCOptimize packs public
  fields only, so part of this is upstream behaviour. It is still silent data
  loss, and record structs make it easy to hit.
- Smallest fix: in `Unassignable`, return a reason when the struct (or a
  struct field type) has a non-public instance field that no
  `[AdditionalProperties]` property covers. The type then gets `XLSG010` and
  the boxed path, which is correct.
- Related: the same types give warning CS0219 in generated code, see B8.

### U2. `new LuaEnv()` ends the process when the only `[CSharpCallLua]` type takes a function pointer

- Repro: `repro/csharpcalllua_function_pointer_crash.cs`.
- Severity: crash (unhandled `ArgumentNullException`, exit 134), .NET host.
- Observed: the generator reports info `XLSG004` (no bridge) and registers no
  bridge. `DelegateBridge.Gen_Flag` stays false (`Assets/XLua/Src/Binding.cs:756`),
  so `ObjectTranslator.initCSharpCallLua` (`Assets/XLua/Src/ObjectTranslator.cs:517`)
  scans and hands the delegate to `CodeEmit.defineImplementMethod`, which
  throws in the `LuaEnv` constructor. With any other bridge in the assembly
  the scan is skipped and nothing happens (seen in a larger fixture).
- Scope: verified on .NET 10 only. Not run on Mono, where reflection shows
  function pointers as `IntPtr`. Span, pointer and ref-return delegates do
  not crash.
- Smallest fix: in the CodeEmit scan, skip delegates whose `Invoke` has a
  function pointer type (`Type.IsFunctionPointer`, or a null `FullName`), as
  the generator does.

### U3 (runtime, not the generator). Emitted wrapper with a `T : U` constraint ends the process

- Repro: `repro/side/emit_generic_constraint_crash.cs` (mode `refl`; the same
  with the generator attached, because the class has no `[LuaCallCSharp]`).
- Observed: `Unhandled exception. System.BadImageFormatException ... at
  GMWrap1.E2(IntPtr L)`, exit 134, when Lua calls
  `E<T, U>(T a, U b) where T : U where U : Base`.
- The generated wrapper leaves this method out and is fine. The bug is in
  `Assets/XLua/Src/CodeEmit.cs`. Listed here because it kills the process.

## Reproduced bugs, by severity

### Breaks the build (error in generated code, or the generator stops)

| # | What | Repro | Observed | Cause | Smallest fix |
|---|---|---|---|---|---|
| B1 | An ordinary method named like an operator method (`op_Addition`) with fewer than two parameters | `repro/op_named_method_crash.cs` | `CS8785`, `IndexOutOfRangeException` in `Wrappers.Operator`. The assembly gets **no bindings**; the build passes with a warning | `Members.cs:701` picks operators by name only; `Wrappers.cs:2062-2063` reads `Parameters[1]` | In `Members.cs:701` also require `m.MethodKind == MethodKind.UserDefinedOperator` (or `BuiltinOperator`) and `m.IsStatic` |
| B2 | An ordinary static method named `op_Addition` with two parameters | `repro/op_named_method.cs` | `CS0019: Operator '+' cannot be applied to operands of type 'Vec' and 'Vec'` | Same as B1 | Same as B1 |
| B3 | C# 14 extension operator in a `[LuaCallCSharp]` static class | `repro/extension_operator.cs` | `CS0019` and `CS0718` in the wrapper of the static class | Same as B1: the implementation method in the static class is named `op_Addition` | Same as B1, plus skip operators whose containing type is static. LangVersion 14 only |
| B4 | A tuple type in `[assembly: LuaCallCSharp(typeof(ValueTuple<int, string>))]` | `repro/tuple_type.cs` | `CS8181: 'new' cannot be used with tuple type` | `Wrappers.cs:1492` and `:1502` write `new (int, string)(...)`; `Names.Cs` (`Names.cs:137-141`) prints tuple syntax | For the constructed type write the `System.ValueTuple<...>` form (a display format without tuple syntax), or build with a tuple literal |
| B5 | A method or constructor with `__arglist` | `repro/arglist.cs` | `CS7036: no argument given ... '__arglist'` | `IsVararg` is never checked (`Members.cs:522-527` `DeclaredMethods`, `MemberContext.CanCrossBridge` `:175-178`) | Treat `method.IsVararg` as "cannot cross the bridge" and report `XLSG004` |
| B6 | `typeof(System.UIntPtr)` in `LuaCallCSharp` on .NET 7 or later | `repro/uintptr_type.cs` | `CS0034: Operator '+' is ambiguous on operands of type 'nuint' and 'int'` | `UIntPtr.op_Addition(UIntPtr, int)` is written as `leftside + rightside`; with numeric `nuint` the built-in operators compete. `IsAmbiguousOperator` (`Members.cs:538-543`) does not cover it | Drop the operators of `System.IntPtr`/`System.UIntPtr` (or call `global::System.UIntPtr.Add`). Not seen on the Mono 4.5 API |
| B7 | `[Hotfix]` on a `ref struct` | `repro/hotfix_ref_struct.cs` | `CS9244` in `XLua.HotfixBridges.g.cs` (`BindingApi.PushStruct<T>` with a ref struct) | `HotfixBridges.cs:124` checks parameters and the return type, not the declaring type (`this`) | Skip the instance methods of a type with `IsRefLikeType`, with a diagnostic |
| B8 | A `[GCOptimize]` struct without public fields, in a project with warnings as errors | `repro/gcoptimize_fieldless_warnaserror.cs` (pass `-warnaserror`) | `CS0219: The variable '__xlua_set' is assigned but its value is never used` in `XLua.PackUnpack.g.cs`. Without `-warnaserror`: a warning in generated code | `Structs.cs:665` and `:811` declare the counter also when there is no field to count | Write the counter only when the type has fields; fixing U1 removes most cases |

### Wrong result at run time

| # | What | Repro | Observed | Cause | Smallest fix |
|---|---|---|---|---|---|
| R1 | Internal `[CSharpCallLua]` interface or delegate | `repro/csharpcalllua_internal.cs` | `InvalidCastException: This type must add to CSharpCallLua: IReloadInternal` (and `InternalDel`), plain and GCM. No diagnostic. Bindings.g.cs has only `b.Name(...)` for them | `Bridges.cs:124`: `if (!Names.IsPublic(named) ...) continue;` skips non-public types silently. The assembly's other bridge sets `DelegateBridge.Gen_Flag` (`Binding.cs:756`), which is process-wide and turns the run-time scan off (`ObjectTranslator.cs:517`), so `gen_interfaces` is empty and `CodeEmit.cs:534-537` throws; the delegate fails at `ObjectTranslator.cs:737-740` | Generate the bridge: the code is in the same assembly, the bridge classes are `internal`, and `Config.cs:294` already rejects types that are not accessible. So drop the `IsPublic` test at `Bridges.cs:124`. If the legacy rule must stay, report a warning there |
| R1 note | Same fixture with only internal types (no public bridge), .NET | (delete `IPublic` from the fixture) | `TypeLoadException` / `MethodAccessException` from CodeEmit, with and without the generator. CoreCLR checks access to the internal type from the emitted assembly; Mono does not, which is why it works there without the generator | | The generated bridge is the only way that works on CoreCLR |
| R2 | Extension methods are lost when their target type is listed again in an assembly that references its wrapper | `repro/ext_other_assembly.cs` (+ `.lib.cs`) | Only info `XLSG008`, then `attempt to call a nil value (method 'Thrice')`. Without the repeated `LuaCallCSharp(typeof(Lib.Shared))` line it prints 3 | `Wrappers.cs:659`: the method goes to the run-time extension map only if its target is not in `ctx.Wrapped`; a type wrapped by a reference is in `Wrapped` but gets no wrapper here | Leave types bound elsewhere out of that test, so their extension methods are registered with `b.ExtensionMethods` |
| R3 | `[Conditional("X")]` method, `X` not defined | `repro/conditional_method.cs` | Lua's call does nothing (prints 0); refl runs the method (1). No diagnostic | The wrapper's call is removed by the compiler; no check for `ConditionalAttribute` anywhere | Report `XLSG004` and leave the member to reflection, or accept and document. Owner question: C# callers skip it too |
| R4 | `[OverloadResolutionPriority]` (C# 13) | `repro/overload_priority.cs` | `Send('x')` prints `object`; refl prints `string`. The wrapper matched `Send(string)`, the compiler bound its call to `Send(object)` | The call is written without a cast that pins the overload (method body in `Wrappers.cs`, `MethodBody`) | Detect the attribute in the group and leave the lower overloads out with `XLSG004`, or document. LangVersion 13+ |
| R5 | `nuint` / `UIntPtr` members | `repro/nuint_members.cs` | One `const nuint` makes the whole class fail to load (`No support type System.UIntPtr` in `xlua.import_type`); a `nuint` parameter raises `NullReferenceException` in the wrapper (`(nuint)translator.GetObject(...)` unboxes null); a field, a result or a delegate raise `No support type`. No compile-time diagnostic | The runtime cannot push `UIntPtr`; the generator binds the members anyway (`MemberContext.IsUnsupported`, `Members.cs:166-171`, does not list it) | Either support `UIntPtr` as `IntPtr` in the runtime, or add it to `IsUnsupported` so the members are dropped with `XLSG004` and the class loads. refl has the same limits except the NRE |

### Bad or missing diagnostic, minor

| # | What | Repro | Observed | Note |
|---|---|---|---|---|
| D1 | `[Hotfix]` on a private or protected nested class | `repro/hotfix_private_nested.cs` | Error `XLSG002`, the build fails | `Config.cs:294-296` applies the accessibility rule to every kind. Upstream hotfixes non-public types (`HotfixFlag.IgnoreNotPublic` exists to opt out). Owner question: regression or intended? |
| D2 | `[assembly: BlackList(typeof(V), "op_Addition")]` or `"Pick"` for a method with parameters | `repro/blacklist_names.cs` | `XLSG003 ... matches no member of 'V'`; the members stay bound | `Config.cs:377-393`: a method matches only with its exact parameter types. The message should say so. A parameter of a generic type parameter cannot be written with `typeof`, so such a method of a type you do not own cannot be listed at all |
| D3 | Interface with a generic method that has a default body | `repro/interface_default_generic.cs` | `XLSG004 ... 'G' is a generic method`, no bridge for the whole interface | A member with a body needs no implementation; the bridge could inherit it |
| D4 | `XLSG010` "has a public field that is not a primitive, decimal or packable struct" | seen with several types | Does not name the field; the other `XLSG010` texts do | |

## Side findings outside the generator (reproduced)

- `repro/side/reflection_function_pointer_member.cs`: without bindings, a
  class with a function pointer field cannot be loaded
  (`ArgumentNullException` in `xlua.import_type`, .NET). With
  `[LuaCallCSharp]` the generated wrapper works.
- `repro/side/gcm_packastable_property.cs`: reading a property on the table
  of a `PackAsTable` struct gives 0 on the plain runtime (emitted wrapper)
  and `TargetException` on the `GEN_CODE_MINIMIZE` runtime (reflection).
- Reflection gives 0 for missing `nint`/`nuint` arguments with a default
  (`nint ni = 5`); generated code gives 5. Generated code is right.
- `[SpecialName]` ordinary methods (`get_Fake()`) are bound by generated code
  and not by emitted wrappers.

## Suspicions (not reproduced)

- U2 on Mono and in the Unity Editor: not run. It may not crash there.
- R1 for nested non-public types (`internal` nested in public, `protected`):
  only top-level `internal` was run. `Names.IsPublic` also rejects a public
  type nested in an internal one.
- A user type named `XLua.Utils`, `XLua.LuaDLL` or similar in the user's own
  assembly would capture the `global::XLua.*` names in generated code. Not
  tried; unlikely in practice.
- The 32-bit hash in `W_<name>_<hash>`: a collision of two types gives a
  duplicate hint name. Not tried.
- `Console.WriteLine(string, object, object, object, object, __arglist)` in
  the Mono API: the wrapper call probably binds to the `params` overload
  instead (B5 without a compile error). Not checked.
- By-name `BlackList("N.Gen`1", "Q")` did not hide `Q` on the closed
  `Gen<int>`, and I saw no warning (possibly info level). Seen once inside a
  large fixture, not isolated.

## Looked at and found sound

Compiled and compared with refl and GCM, no difference beyond the documented
ones:

- Keyword, contextual keyword and Unicode identifiers for types, members,
  parameters and enum values; members named like the wrapper's own locals
  (`L`, `translator`, `gen_ret`, `__Register`, `_m_Add`).
- Optional parameters with 46 kinds of default (NaN, infinities, `-0.0`,
  decimal extremes, enum and nullable enum, `default(struct)`, odd strings
  and chars, lone surrogates); constants of the same kinds.
- Numeric edges for every integer width, enums over `byte` to `ulong`, with
  and without `-checked+` (no change).
- Span, ref struct, pointer, function pointer, `TypedReference`, inline
  array, `scoped`, ref returns, `ref readonly`, `in`, `out`, C# 13 `params`
  collections: all compile; unsupported members are dropped.
- Records, record structs, `required`, `init`, primary constructors, partial
  properties, indexers and constructors, `field`, readonly structs, abstract
  and static classes, `new`-hidden members, accessibility mixes, explicit
  interface implementations, default and static abstract interface members.
- Operators including checked ones, `>>>`, `true`/`false`, conversions, C# 14
  compound assignment operators (dropped).
- 40 generic method constraint shapes; closed and nested generics; duplicate
  listings that differ only in tuple names or `dynamic`.
- About 60 `[CSharpCallLua]` delegates and interfaces: ref/out/in mixes,
  params, nullable, tuples, keyword and colliding member names
  (`luaEnv`, `L`, `Dispose`, `ToString`), diamond inheritance, obsolete
  members. Delegates that differ only by ref kind or `params` get their own
  bridges.
- GCOptimize with public fields: nested, explicit layout, packed, enum
  fields, `PackAsTable`, classes, arrays.
- 130 types of the .NET 10 class library as `LuaCallCSharp`, 43 interfaces as
  `CSharpCallLua`, 25 structs as `GCOptimize`, LangVersion 9 and latest,
  plain and GCM: only B6.
- Hotfix bridges for a class with exotic signatures (apart from B7).
- Types named `System.Int32`, `XLua.LuaEnv`, `global`, `Bindings` in user
  namespaces, names that differ by case or by `.` versus `_`, the global
  namespace, internal types, assembly names with spaces, digits, keywords
  and non-ASCII letters.
- Two assemblies: a library with bindings and an application that lists the
  same types (`XLSG008`, `XLSG009`), shared GCOptimize structs and delegates.
- Generated code is free of warnings at `-warn:9` in these fixtures, except
  B8, `CS0252` in the wrapper of `System.MulticastDelegate` and `CS9216` in
  the wrapper of `System.Threading.Lock`.

## Not run

- Unity, IL2CPP, Mono, Windows, macOS. Roslyn 4.3.1 (Unity 2021.3): only the
  SDK's compiler ran.
- Lua 5.3, 5.4, LuaJIT; the `minimal` preset, `XLUA_NO_REFLECTION`,
  `XLUA_JUST_EXCLUDE_ERROR`, `THREAD_SAFE`.
- Hotfix injection itself: only that the hotfix bridges compile.
- LinkXml, Obfuz rules, manifest and LuaCATS output: not inspected.
- Incremental behaviour (edits, caching) and generator speed.
- The project's own test suites (`run_managed.py`, the generator unit tests).
- LangVersion `preview` and below 9.
