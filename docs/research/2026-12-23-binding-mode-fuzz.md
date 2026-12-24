# Random types in the four binding modes

Date: 2026-12-23. Base: `main` at f39e2c4. It follows
[binding-mode-parity.md](binding-mode-parity.md), which compared one written
class. This time a program wrote the classes. Setup: Linux x64, Mono
6.8.0.105, .NET SDK 10.0.402, Lua 5.5.1.

## What ran

[run.py](https://github.com/emindeniz99/xlua-ng/blob/main/docs/research/binding-mode-fuzz/run.py)
makes one C# and one Lua program per seed, runs them with generated wrappers,
`GEN_CODE_MINIMIZE`, emitted wrappers and reflection, and compares every
result, error and logged side effect.

| Program | What it holds | Seeds | Calls per mode |
|---|---|---|---|
| `shapes` | classes, structs, `[GCOptimize]` structs: constructors, fields, overloads with `ref`, `out`, `in`, `params` and defaults, indexers, operators, events, extension methods | 67 | 78,218 |
| `families` | three levels of classes with a generic base, `override`, `new`, generic methods, explicit interface members, nested types, `[BlackList]`, `[Obsolete]`, keyword names; C#'s own binder picks the overload too | 59 | 41,546 |
| `delegates` | delegates and interfaces that C# calls and Lua implements | 53 | 23,055 |

Six written programs with 4,754 more calls cover what the random ones do not:
wrong `self`, arrays, lists and dictionaries of every type, tables for classes.

A second check only compiles. It ran the generator on 459 more random
programs, 116 written shapes, and every public type of the class library as
`LuaCallCSharp`, `CSharpCallLua` or `GCOptimize`, with Roslyn 4.3.1 (Unity
2021.3, C# 9) and with the SDK's compiler.

| Class library | `LuaCallCSharp` | `CSharpCallLua` | `GCOptimize` |
|---|---|---|---|
| Mono 4.5 API, Roslyn 4.3.1, C# 9 | 3,265 types: 0 errors | 455: 0 | 652: 0 |
| .NET 10, current Roslyn | 3,661: 97 errors, all `[Experimental]` members (0 since 2026-12-24) | 412: 0 | 989: 0 |

## Found and fixed

Silent wrong results first. "gen" is generated code, plain and minimized.

| Mode | What happened |
|---|---|
| gen | A constructor read the arguments after an `out` parameter one place too far |
| gen | `long` and `ulong` enum values were cut to 32 bits |
| gen | C# resolved the wrapper's call to another overload than the matched one |
| gen | A property named `Item` was missing |
| gen | A table for a `[GCOptimize]` class lost the base class's fields |
| gen | A `ValueType` result was a C# object instead of the number, and an enum passed to Lua as `System.Enum` could not come back ("unpack fail") |
| gen | nil as the `self` of a struct ran the method on a zero struct |
| emitted, reflection | `[Out]` on an array was taken for `out`, so the arguments moved |
| emitted | `params byte[]` got null, or one string |
| reflection | An indexer stored 0 for a value of the wrong type |
| reflection | A table with the name of a static field as a key set that field |
| reflection | A generic method Lua cannot call hid the base class's method |
| reflection | `S()` skipped a constructor with only optional parameters |

Two shapes stopped the generator, so the assembly had no bindings: an extension
method with a type parameter that has no class constraint, and a C# 13 `params`
collection. About twenty shapes gave code that did not compile.
[MIGRATING.md](../MIGRATING.md#source-generator-preview) lists them.

The later rounds found less: the `System.Enum` push, and two calls with
optional parameters that C# resolved to a generic method. The last 48 runs
(seeds 116 to 135, three programs each) showed only differences of the kinds
listed below, and one program that did not compile. That is fixed, and 200 new
programs compile.

On 2026-12-24 the exemptions of `run.py` were made narrow: only the cases below
count as known, and a different result of the same overload never does. Seeds
301 to 310 of `shapes` and `families` (18,213 calls) then showed two kinds that
the wide rules had hidden, the missing `decimal` and Mono's `Array.SetValue`,
now listed below. Six calls are still printed: overloads of equal cost where
the one that generated code tries first raises before it logs its name.
The same seeds of `delegates` (5,232 calls) showed nothing.

One exemption was still wide: any assignment of an enum. It now needs the
number of the enum in reflection and 0 in the other modes. Seeds 311 to 330 of
`shapes` and `families` (38,435 calls) showed that it had hidden nothing else.
Ten calls are printed: two are overloads of equal cost as above, and in eight a
C# object of another class is an element of a `params` array, which reflection
refuses. The others take null, or for an `IntPtr` the address of the userdata.

One seed each ran on Lua 5.3.6 and on Lua 5.4.9 with the minimal preset, and two
on LuaJIT. Not run: IL2CPP, Unity's own compiler, Windows and macOS.

## Differences that stay

- **Errors.** The modes word the same mistake differently, and they read a
  bridge's `out` values and result in another order, so the first error can
  differ.
- **A C# object of another class for a number, bool or string**
  (`o.speed = enemy`): generated and emitted code store 0, true or null,
  reflection raises. An enum value for a `float`, `double` or `decimal` is its
  number in reflection and 0 in the others. The same holds for an element of a
  `params` array.
- **Overloads of equal cost** are tried in another order in generated code
  (accepted on 2026-10-18).
- **`[Obsolete("...", true)]` on a virtual member** whose override is not
  marked: generated code leaves the override out, the others bind it.
- **`[DoNotGen]` methods** go through reflection, which also finds the base
  class's overloads of the name. The other wrappers have only the class's own
  (item 1 below).
- **A missing `decimal` argument** is 0 in reflection, as a missing `int` is in
  every mode. Emitted wrappers raise `invalid lua value for decimal`;
  generated ones raise too, except for a method of a base class that has no
  wrapper, which they call through reflection.
- **Constructors of a type with `required` members** (C# 11) work in generated
  code only. The compiler marks them `[Obsolete("...", true)]`, which the other
  modes leave out.
- **Mono** does not write a `ref T?` result back when reflection calls a
  constructor, and its `Array.SetValue` refuses a `string[]` for an element of a
  `params object[][]`. Emitted and generated code are right.

## For the owner

1. **A derived class hides the base class's overloads of a name**, in every
   mode and upstream. `class B : A { override void M(byte[] b) }` with
   `A.M()`: `b:M()` calls `M(null)`. C# calls `A.M()`. A fix changes which
   method existing scripts call.
2. `CS.Ext.M(obj)`, the static form of an extension method, is nil in generated
   code and works in emitted code and reflection. Upstream is the same.
3. A number or string for a `[GCOptimize]` class parameter raises in generated
   code and passes null in the others.
4. `[Experimental]` members (C# 12) did not compile in a wrapper. Fixed on
   2026-12-24: each generated file turns off the diagnostic ids it names.
