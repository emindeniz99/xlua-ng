# Upgrading a project from Tencent/xLua

What an existing project meets, most common first. It comes from an old project
that ran on Tencent's last version (November 2025, Lua 5.3.5) and then on this one
([how](research/2026-12-24-upgrade-from-tencent.md)). Every change, with its reason,
is in [MIGRATING.md](MIGRATING.md).

**Do it in two steps.** First change xLua and keep Lua 5.3, with the
[layout in Assets](../README.md#in-assets-instead-of-a-package): the README has the
commands for the files and for the 5.3.6 libraries. When the game runs, copy
the 5.5.1 libraries over them. The scripts then meet the second table only.

Leave `XLUA_STRICT_ARGUMENTS` out at first: without it a wrong or missing argument is
still 0, false or null, as before.

## Once, before the first start

1. **Close Unity.** Replace `Assets/XLua` and the xLua libraries in `Assets/Plugins`;
   do not copy over the old folder, or its removed files stay: an old
   `Assets/XLua/Resources`, for example, is used before the new built-in modules.
2. **Delete the output of Generate Code**, `Assets/XLua/Gen` (keep
   `Gen/Resources` if it has hotfix id maps). There is no such menu any more.
3. **[Install the source generator](../README.md#install-the-source-generator)**,
   one command with the .NET SDK. It writes the code at each compilation.
   Unity 2021.3 can run it only on a Mac; on Windows and Linux use 2022.3 or later.
4. **XLua > Migrate Configuration to Attributes** once, then delete the
   old lists ([more](../Assets/XLua/Doc/Migrating_Configuration.md)).
5. **Hotfix only:** build the injector again,
   [step 0 of the hotfix guide](../Assets/XLua/Doc/Hotfix_EN.md#usage). Tencent's does not fit.
6. **[XLua > Validate Setup](../Assets/XLua/Doc/Configure_EN.md#validate-setup)**, and then
   test in a player, not only in the Editor.

## xLua itself

| What you see | Who meets it | What to do |
|---|---|---|
| Hundreds of compile errors in `Assets/XLua/Gen`, such as `'ObjectTranslator' does not contain a definition for 'DelayWrapLoader'` | Everybody who used Generate Code | Delete the folder (step 2) |
| `these configuration lists are not converted`: a warning in the Editor, and an error that stops an IL2CPP build. In a player that got through: `This type must add to CSharpCallLua: T` | Configuration in lists: `[CSharpCallLua] static List<Type>`. The source generator does not read them, and the Editor hides it: there xLua still reads the list and makes the delegates itself | Step 4 |
| No error, but a label shows `110.00000000000001` in place of `110.0` | Every script that shows a computed float, as soon as you use Lua 5.5 | [Second table](#lua-55-in-place-of-53) |
| `can not find delegate for Game.Shop.Buy`, or `xlua.access, no field __Hotfix0_Buy` | Hotfix types in a list, for the same reason | Step 4, then inject again |
| `module 'rapidjson' not found`, `EntryPointNotFoundException: luaopen_rapidjson` (also `pb`, `lpeg`) | Your old library had extra C modules in it; this one does not | [Build them in](../Assets/XLua/Doc/Add_Remove_Lua_Lib.md) |
| `bad argument #1 to 'Hit' (number has no integer representation)`; for a property `#2 to '?'`; in C# `Get<int>` says it | Scripts that give a fraction to an `int`: `hero.Hp = hero.Hp / 2`. It silently became **0** with Lua 5.3, or was cut off with LuaJIT | `hero.Hp // 2`, or `math.floor(x)`. A whole number such as `10 / 2` is fine |
| No error, another method runs | Overloads with `int` and `float` or `double`: `Over(1.5)` called `Over(int)`, now it calls `Over(double)`. So does `4 / 2` in Lua 5.3 and later, a float | Usually what was meant; for the `int` one pass `4 // 2` |
| `error CS0117: 'Lua' does not contain a definition for 'lua_tonumber'` | C# with `using LuaAPI = XLua.LuaDLL.Lua;` | `using LuaAPI = XLua.LuaDLL.Bridge;` |
| `error CS0103: The name 'LUADLL' does not exist` in your `partial class Lua`; `'LuaEnv' does not contain a definition for 'L'` or `'rawL'` | C# that added to xLua's classes or used their internals. xLua now is an assembly of its own | Your own class with `[DllImport("xlua")]` (`"__Internal"` on iOS and WebGL); or **XLua > Project Layout > Use Assembly-CSharp** |
| `error CS0246: ... 'XLua' could not be found` | Your code is in an assembly definition | Add `XLua` and `XLua.Core` to its references |
| `table sets none of the fields of UnityEngine.Vector3 (x, y, z)` | `{X = 1}` where `x` was meant; it gave a zero vector | Correct the name |
| `module 'perf.memory' not found`, `module 'tdr.tdr' not found` | Both are removed; the first only raised an error, the second never had its library | `collectgarbage('count')`; [lua-protobuf](ECOSYSTEM.md#lua-protobuf) |
| `No such type`, `cannot set X`, `invalid arguments` with more text | Code that compares xLua's messages | Look for the beginning of the message only |

Not affected, in the same project: custom loaders, `require`, events and delegates,
`Get` into classes, lists, interfaces and tables, `LuaTable`, `LuaFunction`,
extension methods, coroutines with `cs_generator`, `xlua.private_accessible`, hotfixes
with `hotfix_ex`, and Tencent's examples and tutorial, which compile unchanged
(all but the command-line build, which was not tried).
A C# object that a script calls with `.` in place of `:` still fails; the message now
says so.

## Lua 5.5 in place of 5.3

| What you see | Who meets it | What to do |
|---|---|---|
| No error, but a label shows `110.00000000000001` in place of `110.0` | Every script that shows a computed float with `..` or `tostring`. Lua 5.5 writes all digits | `string.format('%.1f', x)`, or `'%.14g'` for the old digits (`110`, without `.0`) |
| `attempt to assign to const variable 'i'`, and the whole file does not load | `for i = 1, n do i = i + 1 end` | `local j = i`, and change that; to skip steps use `while` |
| `bad argument #1 to 'collectgarbage' (invalid option 'setpause')`, or `'setstepmul'` | Collector settings at the start of the game | From C#, `luaEnv.GcPause` and `luaEnv.GcStepmul`; or leave them out |
| `bad binary format (version mismatch)` | Scripts shipped as bytecode of `luac` 5.3 | [Compile them again](../Assets/XLua/Doc/Bytecode.md) |
| `bad argument #1 to 'randomseed' (number has no integer representation)` | `math.randomseed(os.clock() * 1000)` | `math.randomseed(os.time())` |
| `attempt to perform bitwise operation on a string value` | `'10' \| 1` | `tonumber('10') \| 1` |
| No error, `#t` is another number | Tables with `nil` between the elements. Lua never promised one | Count them yourself (`table.pack(...).n`) |
| `utf8.len` gives nil | Text with broken characters, half an emoji for example | `utf8.len(s, 1, -1, true)` |

Lua 5.4.9 is between the two: the float text, the loop variable and
`setpause` are as in 5.3; bytecode, `randomseed` and `'10' | 1` are as in 5.5.

**From LuaJIT** you can stay on LuaJIT 2.1. When you leave it, whole
floats print as `5.0`, C#'s `long` becomes a number, and `unpack`, `math.pow` and
`setfenv` are gone.

## Not sure?

Start the old and the new version with the same save game and compare the logs. The
rows without an error are the ones to look for: the overloads, the float text and `#t`.
