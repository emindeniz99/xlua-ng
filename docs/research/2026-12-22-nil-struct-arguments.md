# nil where C# expects a struct

Date: 2026-12-22. Base: `main` at 4ed74cc. The owner asked for a comparison
before deciding what nil does where C# expects a struct (`Vector3`, a user
struct, an enum, `Nullable<T>`, a missing last argument). No behaviour was
changed. [C] is confirmed by a run or by the source at the named commit, [S]
is secondary, [U] is unconfirmed.

**Decided on 2026-12-22 (owner): raise in every binding mode, no flag, no
preset switch.** The code follows the recommendation below, for an element
write and for a table with a hole, in both directions (`CaseParityStructArrays`,
[binding-mode-parity.md](binding-mode-parity.md#owner-questions)). The tables
below show the behaviour before the change.

## Answer

**The question was decided on 2026-10-28 and the decision is on `main`.** An
argument raises; a value C# reads back is the zero struct. The backlog row that
still said "Owner to decide" was out of date. The record is in
[binding-mode-parity.md](binding-mode-parity.md#owner-questions) (Q22, Q34 to
Q36, Q55, Q56, Q59, Q60, Q62, Q63) and
[MIGRATING.md](../MIGRATING.md).

**Recommendation: keep that rule, and extend it to the one place it missed:
writing nil into an element of a C# struct array.** `boxes[0] = nil` stores the
zero struct without an error, in every binding mode, for any struct that is
not `[GCOptimize]`. The same line on a packed struct array raises in generated
code and stores zeros in the Editor. This is a fix, with no flag and no preset
switch. The owner has not decided it; it is the only open question here.

## How it was measured

One C# host class with a member for each path, once with `[LuaCallCSharp]` and
once without, and a Lua script that calls each member with nil under `pcall`.
90 cases per host, on Mono 6.8, Linux x64. Structs: `Vec` (two floats,
`[GCOptimize]`, packed), `Box` (an int and a string, boxed), `Outer` (holds a
`Vec`) and the enum `En`. The scratch project was not kept: `CaseParityStructArgs`
and its neighbours (`luaCallCsCoverage.lua:1222-1473`) already test the decided
paths.

| Run | Wrappers | Lua |
|---|---|---|
| xlua-ng | emitted; source generator; source generator with `GEN_CODE_MINIMIZE`; reflection | 5.5.1, and again on 5.4.9 |
| Tencent xLua 59bf426 (2025-11-21) | emitted; its own generator; reflection | 5.3.5 |
| MoonSharp fork, `next` at c8c6bcd | reflection, preoptimized, lazy | its own |
| NLua 1.7.9 | reflection | 5.4.8 |

tolua, SLua and PuerTS were read, not run. Unity, IL2CPP and LuaJIT were not
run. LuaJIT's FFI was not looked at.

## Cases

"All" means the same result in every binding mode that was run. "Zero" is the
zero struct with no error. `NRE` is a bare `NullReferenceException`.

### Lua passes nil to C#

| Case | xlua-ng today | Upstream xLua |
|---|---|---|
| `M(Vec)`, `M(Box)`, static or instance, one overload | All: `InvalidCastException: Vec expected, got nil` | Emitted and reflection: zero. Generated: `NRE` |
| Last argument missing, `M(1)` for `M(int, Vec)` | All: `Vec expected, got no value` | As above |
| Enum, also a mistyped `CS.En.Name` | All: `En expected, got nil` | `invalid value for enum En` |
| `Vec?`, `En?`, `int?` | All: null | Same |
| Optional `Vec v = default`, left out | All: default | Same |
| Optional `Vec v = default`, explicit nil | All: `invalid arguments to Host.Opt!` | Same |
| Overloads `Vec` and `string` | All: picks `string` | Same |
| Overloads `Vec` and `int`, or `Box` and `Vec` | All: `invalid arguments` | Same |
| Constructor | All: `invalid arguments to ... constructor!` | Same |
| Field, static field, property | All: `Vec expected, got nil` | Emitted: zero. Generated: `NRE`. Reflection: zero for a property, an error for a field |
| Struct field of a struct (`outer.pos = nil`) | All: `Vec expected, got nil` | Emitted: zero. Generated: `NRE` |
| Operator (`v + nil`) | All: `invalid arguments to right hand of + operator` | Emitted: zero. Generated: error |
| `ref Vec` | All: `Vec expected, got nil` | An error, a different one in each mode |
| `out Vec` | Takes no input | Same |
| `params Vec[]` with a nil element | All: `Vec expected, got nil` | Generated and emitted: `NRE`. Reflection: zero |
| C# delegate called from Lua | All: `Vec expected, got nil` | Zero |
| `list:Add(nil)`, `dict:Add(k, nil)` | All: `Vec expected, got nil` | Zero is added |
| `list[0] = nil` | All: an error; emitted says `cannot set 0, no such field` | An error |
| **`boxes[0] = nil`** (boxed struct array) | **All: zero** | Zero |
| **`vecs[0] = nil`** (packed struct array) | **Emitted: zero.** Generated: `Vec expected, got nil` | Emitted: zero. Generated: `NRE` text |
| `ens[0] = nil` (enum array) | All: an error | An error |
| **Table with a hole to `Box[]`** | **All: zero in the hole**, on 5.4.9 | Zero |
| **Table with a hole to `Vec[]`** | **Emitted: zero.** Generated: `Vec expected, got nil`, on 5.4.9 | Emitted: zero. Generated: `NRE` |
| Table with a hole to `List<Vec>`, `List<Box>` | All: the element is left out and the rest move up, on 5.4.9 | Same |
| Table `{x = 1}` for `Vec` | All: `y` is 0 | Same |
| Table `{}` for `Vec` | All: `table sets none of the fields` (Tencent/xLua#751) | Zero |
| `int`, `bool`, `IntPtr` | All: 0, false, zero | Same |
| `decimal` | All: `invalid lua value for decimal` | Same |

A hole depends on Lua's `#` as well. `#` of `{a, b, nil, d}` is 4 on 5.3.5 and
5.4.9 and was 2 on 5.5.1, where the array came out with two elements and no
error. Lua allows either answer for a table with a hole, so no rule of the
bridge covers this case.

### C# reads nil back from Lua

| Case | xlua-ng today | Upstream xLua |
|---|---|---|
| Delegate or interface result, interface property, `out`, `ref` | All: zero | Emitted: zero. Generated: `NRE` |
| `LuaFunction.Func<T, Vec>` | All: zero | `NRE` |
| The same for an enum | All: `invalid value for enum En` | Same |
| The same for `int` | All: 0 | Same |
| `LuaFunction.Call(args, types)` | All: null in the `object[]` | Same |
| `LuaTable.Get<T>`, `GetInPath<T>`, key missing | All: `can not assign nil to T`, also for `int` and `Vec?` | Same |

### Where the code decides

- Reflection arguments: `ObjectCasters.GetArgCaster` (`ObjectCasters.cs:797-815`);
  the types that raise: `IsStrictStruct` (`:823`) and `IsStrictArg` (`:834`).
- A missing argument: `MethodWarpsCache.cs:416-422`.
- Emitted: `CodeEmit.cs:455-463`. Generated: `Structs.cs:540-641` and
  `Wrappers.cs:797-823` in `General/SourceGenerator/XLua.SourceGenerator`.
- Results: `ObjectTranslator.GetStructResult` (`ObjectTranslator.cs:1412`).
  `LuaTable.Get<T>`: `LuaTable.cs:57`, `:152`.
- Array element: `StaticLuaCallbacks.cs:570-586`. A generated setter raises
  (`Structs.cs:440` calls the reader without `result`). Only `[GCOptimize]`
  structs and configured enums have one. Everything else falls to
  `translator.GetObject` and `array.SetValue(null, i)`, and .NET's `SetValue`
  writes the zero struct for null.
- Table to array: `ObjectCasters.cs:1325-1346`, the same two branches.
  Table to `List<T>`: `ObjectCasters.cs:1376-1395`, an element that does not
  convert is skipped.
- Upstream: `ObjectTranslator.cs:912-923` unboxes null in generated code;
  `LuaWrapPusher.tpl.txt:128` does the same for packed structs.

The 2026-10-28 record says array elements were meant to raise ("arguments,
`self` and array elements do not" take the default,
[binding-mode-parity.md](binding-mode-parity.md)). That holds for the generated
setters only.

## Other bridges

| Bridge | nil for a struct argument | Evidence |
|---|---|---|
| MoonSharp | Error in every case, `int`, fields and array elements included: `cannot convert a nil to a clr type Vec`. `Vec?` takes nil. A nil for an optional parameter uses the default. A script result of nil is the same error | [C] run; `ScriptToClrConversions.cs:123-140` |
| tolua 729e306 (2021-05-08) | Error: `Vector3 expected, got nil`. nil never matches a struct overload | [C] read; `Core/TypeTraits.cs:95-109`, `:302-330`, `Core/ToLua.cs:1171-1184` |
| SLua 445d285 (2020-07-27) | Error: `Invalid vector3 argument at 1` for Unity's structs, `NRE` for a user struct | [C] read; `LuaObject_overload.cs:43-50`, `LuaObject_basetype.cs:498-502` |
| PuerTS 54f7c32 (2026-12-22) | **Zero** with one overload, on Mono and IL2CPP. With several overloads: `invalid arguments` | [C] read; `ExpressionsWrap.cs:313-319`, `:332-336`, `il2cpp_snippets.mjs:342-345` |
| NLua 1.7.9 | Changes with history: the first `One(nil)` is an error, but after one good `One(v)` the cached method gives **zero**. Fields, properties and array elements give zero | [C] run; `LuaMethodWrapper.cs:189`, `:218-225` |

Three of the five raise. The two that give zero do it on some paths only: both
raise once an overload check runs.

## Who depends on it

- **Upstream issues.** No row in [UPSTREAM.md](../../UPSTREAM.md) asks for
  nil to become a zero struct. The nearest ones ask for the opposite or
  something else: #751 (a wrong table became zeros), #918 (a table became a new
  `GameObject`), #991 and #1105 (default values). GitHub's issue search was not
  available in this session, so nothing beyond `UPSTREAM.md` was searched.
- **Code that worked in upstream's Editor** and passed nil for zero now raises.
  The same code already failed in an upstream player with generated wrappers.
  [MIGRATING.md](../MIGRATING.md) describes this.
- **A script that clears an array slot with `arr[i] = nil`** would raise after
  the recommended fix. For a packed struct it already raises in a player built
  with generated code. The replacement is `arr[i] = CS.Box()`.

## Cost of the recommended fix

- **Wrapper size:** none. The change is in the shared runtime, in
  `ArrayNewIndexer` and in the table to array caster.
- **Speed:** one check of the element type on the path without a generated
  setter, which boxes the value already. Not measured.
- **Preset or build type:** neither. The other argument rules have no switch,
  and this one stops a wrong value from being stored, so it is not a check that
  only a development build needs.
- **One detail to settle in the fix:** the table to array caster also serves
  values C# reads back (`LuaTable.Get<Box[]>`). Generated code already raises
  for a hole in a `Vec[]` there [U, from the code, not run], so raising in both
  directions is the simpler rule.

## Left alone

- `int`, `bool` and `IntPtr` arguments given nil stay 0. Every mode and
  upstream agree, and much more code can depend on it.
- `List<T>` skips an element that does not convert, for every element type.
  This is a different question from nil and structs.
- `list[0] = nil` in emitted wrappers and an indexer with nil raise the
  misleading `cannot set 0, no such field`. Only the text is wrong.
