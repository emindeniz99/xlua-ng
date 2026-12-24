# A new user's first game

Date: 2026-12-24. A small game (a tower, two waves, a shop), written only from
the README, the guides and docs/EXAMPLES.md, to see where they make a newcomer
guess: [Game.cs](2026-12-24-first-game/Game.cs) (C#),
[main.lua.txt](2026-12-24-first-game/main.lua.txt) and
[shop.lua.txt](2026-12-24-first-game/shop.lua.txt). It has vectors, an event, a
callback, a coroutine that waits, a module loaded again in mid-game and a hotfix
of one method. Then 65 mistakes were made in it, one at a time.

Marks: [C] confirmed by a run here, [S] secondary, [U] unconfirmed.

## How it ran

No Unity editor was at hand. The C# was compiled with Roslyn and the source
generator, once with the defines of the Editor and once with those of a player,
against the UnityEngine stand-ins of
[DocSamples](../../Test/Native/DocSamples/UnityStubs.cs), and run on Mono with Lua
5.5.1 and `XLUA_STRICT_ARGUMENTS`. The hotfix was injected with
`XLuaHotfixInject`. The game without the hotfix also ran as IL2CPP code on Linux
with High stripping and Unity's own `Vector3`; a small class took the place of
`MonoBehaviour`. All of them end in "game won" [C].

Not tried [U]: the Editor's menus and its import of a changed script, a phone, and
installing the package.

## Where time went

The minutes are my estimate of what a person new to xLua would lose; nobody was
timed.

| | Minutes | What happened | Repaired |
|---|---|---|---|
| 1 | 60 | A method of a base class works in the Editor, and a stripped IL2CPP player says `attempt to call a nil value`: `[LuaCallCSharp]` on the game's class does not cover its base class | The generator lists the inherited members for `link.xml` ([below](#the-first-one-corrected-and-repaired)) |
| 2 | 45 | `enemy.Position.x = 1` does nothing and says nothing: the property gives a copy | Tutorial, FAQ |
| 3 | 40 | No page said how a script waits. `util.cs_generator` stood only in the hotfix guide and in example 6; the configuration of `IEnumerator` only in the examples' configuration file. `coroutine.yield(2)` waits one frame, not two seconds, and `StartCoroutine(function() ... end)` passes null | New section in the tutorial |
| 4 | 40 | No page said how to load a script again. The obvious way leaves the old functions in C#'s delegates, in event handlers and in each `local shop`, and nothing says so | New section in Loading Lua sources |
| 5 | 20 | `OnDestroy` calls a last Lua function, sets the delegates to null and calls `Dispose`, which refuses: the delegate is still on the stack. The error says it, the FAQ had no example | FAQ, with an example |
| 6 | 15 | `finish - enemy.Positon`: `invalid arguments to right hand of - operator, need UnityEngine.Vector3!` did not say that it got nil | The message now ends in `got nil`; FAQ |
| 7 | 15 | A hotfix in the Editor: the error asked for "the injection step of the build", which play mode does not have | The message names **XLua > Hotfix Inject In Editor**; FAQ |
| 8 | 10 | `game.Leak(enemy)` with a dot: `bad argument #2 to 'Leak' (value expected, got no value)`, while a call with a number names the `:` | The message now does so, too |
| 9 | 10 | A module without `return shop`: `attempt to index a boolean value (upvalue 'shop')` | FAQ |
| 10 | 5 | `bad argument #2 to '?'` for a wrong value set to a property: no name. The traceback has the line | FAQ |

Left as it is: after an error in `Start`, `Update` throws a
`NullReferenceException` in each frame, and the first error scrolls away. That is
the game's own code, as in any Unity project.

## The first one, corrected and repaired

The game met this with `StartCoroutine` of the class that stood in for
`MonoBehaviour`. With Unity's real one (6000.0.85f1) `StartCoroutine`, `Invoke` and
`GetInstanceID` survive every stripping level that was tried, but `GetComponent`,
`CompareTag` and `SendMessage`, which belong to `Component`, are nil at Minimal, Low
and High [C]: a class with `[LuaCallCSharp]` that derives from `MonoBehaviour`, and
no C# that calls them.

The source generator now lists the public members that a configured class inherits
from classes without configuration. Measured with IL2CPP on Linux x64, Low
stripping, seven engine types and two behaviours configured:

| `link.xml` keeps | Code (text) | Metadata | `GetComponent` in Lua |
|---|---|---|---|
| nothing of the base classes | 18,543,141 | 3,069,292 | nil |
| their public members, without generic methods (chosen) | +42,340 | +15,036 | works |
| the same with generic methods | +76,332 | not noted | works |
| the base classes whole | +78,644 | +20,160 | works |

The cost comes once for a project, not for each behaviour. Sizes are not
compressed. No warning at compile time: every `MonoBehaviour` would have one, and
Unity does not show an analyzer's infos.

## What was already good

- Of the 65 mistakes, 52 raise an error [C], and all but three of those name the
  thing or the line. The three are a plain `NullReferenceException`: a Lua function
  or coroutine given to `StartCoroutine`, and a `local` function that C# asks for.
- Seven are no mistake here: a type without `[LuaCallCSharp]` works by reflection,
  and a callback type can take a bridge with the same parameters.
- Six are silent [C]: the copy of a vector, a number for `coroutine.yield`, loading
  `main` again, `require` without clearing `package.loaded`, a Lua function that
  returns nothing where C# wants a `bool` (false), and arguments too many.
- A delegate without `[CSharpCallLua]` raises in the Editor already when the source
  generator runs, with the line to add.
- A misspelt field that is set, a missing argument, a wrong type, a wrong
  namespace, a syntax error, a missing library and one of another version: each
  message says what to do.
- `Dispose` with a handler left on an event names the function's file and line.

## What Validate Setup says about them

It sees the project, not what a script does, so it can speak about few of the 65
mistakes, four faults of the setup and the
[upgrade's rows](../UPGRADING.md). Its real code ran against stand-ins for Unity
([config_lists_check.py](../../Test/Native/config_lists_check.py)) [C]:

| Fault | Before | Now |
|---|---|---|
| `shop.lua` in Resources; the error is `no such resource 'shop.lua'` | Nothing | Names the files and says `.lua.txt` |
| Lists not converted | Names them | The same, with the types that lack an attribute |
| Lists whose types all have the attribute too, or with nothing to convert | Named as a fault, with the advice to delete them | Nothing |
| A list whose code throws | Stopped with that exception, no other fault was named | Names the list and the error |
| No native library | `DllNotFoundException: xlua assembly:<unknown assembly> ...`, "build the plugin" | The text of `new LuaEnv()`: missing, wrong CPU, import settings |
| A library of another version | "Rebuild the plugin" | Also that the Editor keeps the old one until it restarts |
| Generator missing or not run, output of Generate Code, asmdef references, old modules in Resources | Named | Unchanged |

Left alone, since the error in the game already names the remedy: `[Hotfix]`
without `HOTFIX_ENABLE`, and a delegate without `[CSharpCallLua]`. Two limits
remained. Unity does not run new Editor code while scripts have compile errors, so in
an upgrade the menu cannot help with `Assets/XLua/Gen` before the project
compiles [U]. And it looked at the Editor's library only. Since the same day it also
reads Unity's list of plugins for the active build target, and warns when no plugin
with `xlua` in its file name is enabled for it, when the player has ARM64 or ARMv7
and no library is set to that CPU, and when a 64-bit Android library is not
aligned to 16 KB. The build itself does not check this. **No Unity Editor has run
any of the checks in this section** [U]: Unity's calls were stand-ins.

## Found on the way

The check of the guides' samples failed on the example "Lua implementations":
since the vector maths of the same day, a type whose metatable a script replaced
got its results with the old one. Repaired on a branch of its own
(`fix(native): give results of vector maths the type's present metatable`).
