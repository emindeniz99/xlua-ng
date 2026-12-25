# What Lua gets when the linker removed the right member

2026-12-25, batch 17 (13e5988b). A member that no C# calls is gone from an IL2CPP player, and Lua reads
nil: that is [documented](../../Assets/XLua/Doc/Faq_EN.md). Here is the worse case: another member
answers in its place, and the script goes on with a different value. `KeyedCollection` was the
first one found (its indexer is kept since then).

**In short.** For a type without `[LuaCallCSharp]` or `[ReflectionUse]`:

- At **Minimal**, the lowest level that an IL2CPP player can have, .NET and engine types are affected: `Mathf.Abs(-3)` is 3.0 and not 3, and
  `Math.Max(9007199254740993, 1)` is **1**.
- At **Medium and High** the game's own types too. Of the 21 shapes below, 18 give another value
  without an error, and three give nil.
- An overload of a type with one of the two attributes is right at every level. For `[LuaCallCSharp]` that holds
  for the overloads of its base class too.

## Method

[Shapes.cs](stripped-results/Shapes.cs) has a class for each shape. Its C# calls only the member that Lua
does not ask for. [compare.py](stripped-results/compare.py) runs it as IL2CPP code of Unity 6000.0.85f1 on Linux x64 at
three levels, and the same assemblies, not stripped, on Mono. All of it [C].

## The game's own types

At Minimal all are right. Medium and High give the same.

| Lua asks for | C# uses | Not stripped | Medium, High |
|---|---|---|---|
| **Another overload** | | | |
| `M(5)` of `M(int)`, `M(double)` | `M(double)` | `M(int)` | `M(double)` |
| `Half(5)` of `int Half(int)`, `float Half(float)` | `Half(float)` | 2 | 2.5 |
| `M('a')` of `M(string)`, `M(object)` | `M(object)` | `M(string)` | `M(object)` |
| `M(Kind.B)` of `M(Kind)`, `M(int)` | `M(int)` | `M(Kind)` | `M(int)` |
| `M(5)` of `M(int)`, `M(params int[])` | `M(params int[])` | `M(int)` | `M(params int[])` |
| `M(5)` of `M(int)`, `M(int, int b = 7)` | `M(int, int)` | `M(int)` | `M(int, 7)` |
| `S.M(5)`, static, of `M(int)`, `M(long)` | `M(long)` | `M(int)` | `M(long)` |
| `C(5)` of the constructors `C(int)`, `C(double)` | `C(double)` | `C(int)` | `C(double)` |
| `M(4294967301)` of `M(int)`, `M(long)`, `M(double)` | `M(int)` | `M(long)`: 4294967301 | `M(int)`: **5** |
| `M(5)`, `M(int)` in the class and `M(double)` in its base | the base's | the class's | the base's |
| **A `new` member** | | | |
| `d:Name()`, `d.Prop`, `D.Static()`, `d[1]` (4 shapes) | the base's | the class's | the base's |
| `d.Set = x` | the base's setter | the class's setter | the base's setter |
| **Equality** | | | |
| `a == b`, a class with an operator `==` that its `Equals` does not use | no `==` | true | **false** |
| `a == b`, a struct like that | no `==` | true | **false** |
| **Another kind of member** | | | |
| `o:Say()`, a method and a generated extension method | the extension | the method | the extension |
| `o[5]` of `this[int]`, `this[string]` | `this[string]` | the value | nil |
| `D.Text`, a `new const` | | the value | nil |
| `o.Alone`, for comparison | | the method | nil |

An error, so not silent: `M(2.5)` where only `M(int)` is left, `a + 1` where only `+` of two objects is left,
a public `Name()` beside an explicit interface member.

**Right at every level:** overrides, `ToString` too; `new` fields; default arguments (`int`, `decimal`, an enum,
`[DefaultParameterValue]`); `params`; `[Flags]` as text; an operator `==` that `Equals` uses. xLua uses no implicit
conversion of arguments, stripped or not.

## .NET and the engine, at every level

| Lua | Not stripped | In the player |
|---|---|---|
| `Math.Max(9007199254740993, 1)` | 9007199254740993 | **1** |
| `Mathf.Abs(-3)`, `Mathf.Clamp(5, 1, 3)` | 3 | 3.0 |
| `Mathf.Max(1, 2, 3)`, `Math.Round(2.345, 2)`, `Convert.ToString(5)`, `String.Concat(1, 2)`, `Version(1, 2)` | the value | invalid arguments |
| `2 * Vector3`, `Color * 0.5`, `Vector2 * Vector2` | the value | an error |
| `BitConverter.GetBytes(1)` | 4 bytes | a nil value |

What is left depends on what the game, Unity and .NET call, so another game has another list. The 1 comes
from `Max(int, int)`: xLua cuts a number to 32 bits for an `int`, and the overload for `long` is gone.
With `XLUA_STRICT_INT_RANGE` `M(4294967301)` raises an error where
only `M(int)` is left; with `XLUA_STRICT_ARGUMENTS` it stays 5, but an enum for an `int` raises [C]. 3.0 for 3 shows when a script writes the number into a text.

## Can xLua say it?

Three proposals. The first is built for `Math`, `Mathf` and the vectors: with the native code the whole list below cost 148 KB
of a player, and these seven 99 KB ([SIZE.md](../../build/SIZE.md#math-mathf-and-the-vectors-kept-whole-2026-12-25)). The tables above
are from before it.

1. **Keep the types that nearly every script uses**, in `link.xml` with `required="0"` as for `KeyedCollection`.
   This repairs most of what happens at Minimal. The size of all linked
   assemblies of the program above (4,020 KB at Minimal, 3,148 KB at High) grows by:

   | Kept whole | Minimal | High |
   |---|---:|---:|
   | `Math`, `Mathf` | 10 KB | 10 KB |
   | and `Vector2`, `3`, `4`, `Vector2Int`, `3Int`, `Quaternion`, `Color`, `Color32`, `Random`, `Rect`, `Bounds` | 41 KB | 39 KB |
   | and `Convert`, `BitConverter`, `TimeSpan`, `DateTime`, `String`, `Version`, `Guid`, `StringBuilder` | 95 KB | 121 KB |

   A game that has generated bindings for `Vector3` pays less.

2. **A message at the first use, in development builds.** A stripped player cannot know what is missing, but the
   Editor can tell it. Before a development build, xLua's editor code writes a list of the names that more than
   one member can answer: overloads, `new` members, operators `==`, for the types without the two
   attributes. For each name it has a hash and the number of members, in a file that the build takes along
   (`BuildPlayerProcessor`, a documented callback since Unity 2021.2). When Lua uses such a name for the first
   time, reflection counts the members. If some are missing:

   > xLua: UnityEngine.Mathf.Abs has 1 of its 2 overloads in this player, as the linker removed what no C# calls.
   > Lua may get another result than in the Editor. Keep the type: [assembly: ReflectionUse(typeof(UnityEngine.Mathf))]

   The same list tells a stripped name from a misspelt one, which xLua cannot do today: nil could say so
   too. A release build has neither the list nor the code. What the two open questions gave is
   [below](#before-the-message-is-built).

3. **In the Editor**, without a player: xLua knows each type that Lua reached through reflection in Play Mode. A menu
   item could write `ReflectionUse` for them. It costs a player nothing beyond the members it keeps, but sees only what was played.

Advice: 1 with the first two rows of the table, for every game; then 2, which also covers a game's own types.

## Before the message is built

**How large is the list?** Names that more than one public member of a type can answer (overloads, a member that hides one
of its base, `op_Equality`), counted by reflection in the assemblies before stripping [C]:

| | Types | Names | In the list |
|---|---:|---:|---:|
| `mscorlib` | 1,660 | 15,809 | 1,946 |
| all `UnityEngine` modules | 2,765 | 30,438 | 2,281 |
| the test suite's game assembly | 433 | 2,753 | 138 |
| every `System*.dll` | 8,522 | 96,278 | 9,515 |

At five bytes for each, a hash and a count, `mscorlib`, the engine and a game of 200 types like those of the suite are about 21 KB. With
every `System*.dll` it is about 69 KB. That is for a development build only.

**How often would it speak?** A temporary trace wrote each method that Lua called through reflection, with the number of its
overloads, in players of Unity 6000.0.85f1 [C]:

| | Methods called by reflection | With fewer overloads than before stripping |
|---|---:|---:|
| the five examples that need no engine, Minimal | 3 | 0 (read in the source: each has one overload) |
| the phone checks, High | 9 | 0 |
| the suite of 587 tests, Minimal, .NET and engine types only | 43 | at most 13 |

The 13 count overloads that xLua may not offer to Lua in any build, such as those that take a `Span`; the list has to leave out what xLua leaves out,
or it reports them. Properties, fields and operators were not traced.

So neither answer spoke against it: the list is small, and ordinary scripts would see no line. The samples are thin, though: the
examples and the phone checks hardly use types without bindings.

## The message, as built

`Assets/XLua/Src/OverloadCounts.cs`, development players only; `XLUA_NO_STRIPPED_WARNING` turns it off.

- **The source generator writes the list, not the Editor before the build.** The Editor's assemblies have members that no player has, and
  each would have been a false message. The compiler of the player's scripts sees the right ones, before the linker. A project
  without the generator gets no message.
- **What it covers:** methods, constructors and operators with more than one overload, and one that hides a base's. Not: properties, fields, `==`,
  and a hiding method when the first call is for an object of the base class.
- **Size:** 3,902 names of .NET, the engine and a small game, 8 bytes each: 31 KB. It has 59 bits of hash, as 27 gave 4 false messages
  in 91,312 names. The compilation of `XLua.dll` takes 0.4 s longer (1.5 to 1.9 s), and the player 0.6 ms at its start. [C]
- **False messages:** none for 86,994 names of 5,707 types, asked in the assemblies before stripping, on Mono. [C]
- **The suite** at Minimal passes and brings three messages, all true: `Dictionary..ctor` 6 of 8, `Delegate.CreateDelegate` 8 of 10,
  `Type.GetMethod` 6 of 10. [C]
- Not run: a player that Unity itself built, a phone.

Not covered [U]: Low, which was not run; Unity 2021.3 and 2022.3; events; generic methods; fields that C# fills from a
Lua table.
