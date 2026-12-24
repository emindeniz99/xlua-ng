# An old project, with only the library changed

Date: 2026-12-24. The evidence behind [UPGRADING.md](../UPGRADING.md).

Marks: [C] confirmed by a run here, [S] secondary, [U] unconfirmed.

## Method

- **Old:** Tencent's last commit in this repository's history, `59bf4268`
  (2025-11-21), its library built from its `build` folder (Lua 5.3.5) and its own
  Generate Code and hotfix injector. One Assembly-CSharp, as in Unity.
- **The project:** [OldGame.cs](2026-12-24-upgrade-from-tencent/OldGame.cs) and
  [main.lua.txt](2026-12-24-upgrade-from-tencent/main.lua.txt), 122 steps with the
  habits of xLua's documentation: a custom loader, events, delegates,
  interfaces, tables, a hotfix. The configuration is in lists, some computed
  ([OldConfig.cs](2026-12-24-upgrade-from-tencent/OldConfig.cs)). Every step prints
  its result.
- Also Tencent's examples and tutorial, run on both sides, and small C# files
  that add a native module or use xLua's classes directly.
- **New:** this repository, in stages: files replaced; `Gen` deleted; lists
  converted with `XLuaGenerate --migrate`. With Lua 5.5.1 and with 5.3.6.
- On Mono, with stand-ins for UnityEngine, compiled as the Editor and as a player.
  The examples were also compiled against Unity 6000.0's own assemblies.

Not tried [U]: a real Unity project with its scenes and menus, an old project on
LuaJIT, an IL2CPP player of the old project, protobuf and other native modules.

## Result [C]

| Stage | What happens |
|---|---|
| Files replaced, `Gen` left | 1,398 compile errors |
| `Gen` deleted, lists left, as the Editor | Works, but for the hotfix and the differences below |
| The same as a player | Each delegate and interface that only a list names fails when it is first used |
| Lists converted: 44 attributes from 6 lists, nothing left over | C# works; the differences below remain |

Differences that a script can notice, lists converted:

| | Lua 5.3.6 | Lua 5.5.1 |
|---|---|---|
| A fraction to an `int` raises (it gave 0) | yes | yes |
| Overloads choose the best match | yes | yes |
| A table with only unknown fields raises | yes | yes |
| `perf.memory` and `tdr` are gone | yes | yes |
| Longer error texts | yes | yes |
| Float text, `for` variable, `setpause`, `randomseed`, bitwise on strings, `#t` with holes, `utf8.len`, bytecode | no | yes |

The examples print the same, but for float digits and one generic method, whose type
argument is now the class of the object in place of the constraint.

## Found for the code

- **Lists that were not converted were silent until the phone.** The Editor makes
  the delegates itself. The check after a reload and before a build looked for
  attributes without bindings, not for lists; the generator reports lists
  as infos (`XLSG011`), which Unity's console does not show. Only **Validate Setup**
  named them. Read in `SourceGenChecks.cs`. Repaired the same day: that check now
  names the lists after each reload and before a build, and an IL2CPP build fails
  for a `[CSharpCallLua]` list
  ([config_lists_check.py](../../Test/Native/config_lists_check.py) [C]; not tried in
  a Unity build [U]).
- **`collectgarbage('setpause')`** stops a game at its start with Lua 5.5. This is
  Lua's own change.
