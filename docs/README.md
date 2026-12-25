# xLua-NG documentation

xLua-NG is an independent community fork of [Tencent/xLua](https://github.com/Tencent/xLua).
New here? Start with the [quick start](../README.md#quick-start). Coming from Tencent's xLua? Start with
[Upgrading a project](UPGRADING.md).

## Guides

| Topic | English guide |
| --- | --- |
| Getting started | [Repository README](../README.md) |
| Upgrading from Tencent/xLua | [What hits most projects, and what to do](UPGRADING.md) |
| Every change against xLua | [Behaviour changes](MIGRATING.md) |
| 中文 | [快速入门与迁移 (quick start and migration)](QUICKSTART_ZH.md) |
| Tutorial | [Tutorial](../Assets/XLua/Doc/XLua_Tutorial_EN.md) |
| Examples | [Unity examples](EXAMPLES.md) |
| Configuration | [Configuration](../Assets/XLua/Doc/Configure_EN.md) |
| Converting upstream configuration lists | [Converting configuration lists](../Assets/XLua/Doc/Migrating_Configuration.md) |
| API | [API reference](../Assets/XLua/Doc/XLua_API_EN.md) |
| Loading Lua | [Loading Lua sources](../Assets/XLua/Doc/Lua_Loaders.md) |
| A faster start | [Shipping Lua as bytecode](../Assets/XLua/Doc/Bytecode.md) |
| Untrusted scripts | [LuaScript](../Assets/XLua/Doc/LuaScript.md) |
| Troubleshooting | [FAQ](../Assets/XLua/Doc/Faq_EN.md) |
| Hotfixing | [Hotfix guide](../Assets/XLua/Doc/Hotfix_EN.md) |
| Custom generation (removed) and the generator's output | [Custom code generation](../Assets/XLua/Doc/Custom_Generate_EN.md) |
| Native extensions | [Lua libraries](../Assets/XLua/Doc/Add_Remove_Lua_Lib.md) |
| Structs without garbage | [GC optimization](../Assets/XLua/Doc/GC_Optimization.md) |
| Profiling, garbage and memory | [Performance analysis](../Assets/XLua/Doc/Performance_Analysis.md) |
| Completion for `CS.*` in your Lua editor | [LuaCATS definitions](../Assets/XLua/Doc/LuaCATS.md) |
| .NET and Mono programs without Unity | [General C# applications](../General/README.md) |
| Script signatures | [Signatures](../Assets/XLua/Doc/signature.md) |
| Custom bytecode | [Compatible bytecode](../Assets/XLua/Doc/compatible_bytecode.md) |
| Security | [Security and sandboxing](../Assets/XLua/Doc/Security.md) |
| Features | [Features](../Assets/XLua/Doc/features.md) |
| Ecosystem | [Tools and libraries that work with xLua-NG](ECOSYSTEM.md) |

What has been tested on which platform is in the [README](../README.md#supported-versions-and-platforms), and in
[Test/README.md](../Test/README.md) in full.

## Design and research

Design decisions, each with what of it is implemented, live in [design](design/),
for example [presets, size flags and the core preset](design/presets.md),
[source-generated bindings](design/source-generator.md),
[the core preset's `LuaScript` API](design/core-luascript.md), and every
action item from the research in [the backlog](design/backlog.md). The
research behind them is in [research](research/README.md): binding
generation, platform levels and TDR. Size measurements are in
[SIZE.md](../build/SIZE.md) and [UNITY_SPIKE.md](../build/UNITY_SPIKE.md).

## Language and sources

- English is the only maintained language of the documentation. The one exception is the short
  [Chinese quick start and migration page](QUICKSTART_ZH.md): it says only what the English pages say and links to
  them for everything else. The rules for translations and for Chinese text in the code are in
  [CONTRIBUTING.md](../CONTRIBUTING.md#documentation).
- The guides hold what was useful in upstream's Chinese and English pages. The originals:
  [Tencent's documentation](https://github.com/Tencent/xLua/tree/master/Assets/XLua/Doc), and
  [the Chinese sources before the cleanup](https://github.com/emindeniz99/xlua-ng/tree/b14ab72dd6bd34293f50c92472e0919dd0b4d677/docs/zh-CN)
  with their pictures.

## Website

The [Astro Starlight site](source/README.md) is built from these English guides.
Edit the canonical guides; the site's Markdown and HTML are generated and not committed.
