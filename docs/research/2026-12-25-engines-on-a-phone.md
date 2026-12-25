# xLua-NG, Tencent's xLua and three engines in C# on a phone

Measured on 2026-12-25 on one phone, a Moto G Play (2024, Snapdragon 680, Android 14), with apps from Unity 6000.3.27f2: ARM64 only, IL2CPP,
release, stripping level High, incremental collector on. xLua-NG is `main` at `b75ae0e1` with Lua 5.5.1. Tencent's xLua is the commit `59bf426`
that this repository started from, with Lua 5.3, its shipped library and its own generated code. An AI agent built and ran the apps; another
wrote this page from its report. The page of the sibling project has the versions, the method and every cell for the C# engines:
[engines on a phone](https://github.com/emindeniz99/moonsharp/blob/next/docs/research/2026-12-25-engines-on-a-phone.md).

## Speed

Nanoseconds for one operation, lower is faster: the nine programs of `Test/MobileSmoke/games.lua`, and two calls into C#. Every engine gave the right
results. A cell is the mean of the medians of two runs.

| | default | minimal preset | Tencent xLua |
|---|---:|---:|---:|
| `game_entities` | 11,214 | 10,336 | 40,487 |
| `game_vectors` | 2,279 | 2,211 | 5,705 |
| `game_particles` | 7,602 | 7,439 | 30,291 |
| `game_path` | 254,257 | 254,586 | 766,766 |
| `game_events` | 781 | 669 | 2,031 |
| `game_inventory` | 30,146 | 28,959 | 69,595 |
| `game_results` | 349 | 342 | 1,026 |
| `game_behaviour` | 678 | 651 | 2,385 |
| `game_parse` | 5,484 | 4,977 | 12,509 |
| **Geometric mean, default = 1** | **1** | **0.95** | **2.9** |
| Lua calls a C# method | 283 | 313 | 634 |
| Lua reads a C# property | 302 | 325 | 756 |

The agent found Tencent's shipped library built without optimization. We did not check that again; an optimized build of it would be closer. Against
the engines in C#, the default takes 0.42 of the time of our MoonSharp fork, 0.12 of Lua-CSharp 0.5.8 and 0.024 of MoonSharp 2.0.0.

With the [pool for small blocks](2026-12-25-small-blocks.md) the nine programs take 0.85 of the default's time on this phone. It was off for
the tables here and is on by default on Android since. With LuaJIT, whose compiler Android allows and iOS does not, they take about a tenth of the time of Lua 5.5.1.

## Size

Bytes added to an empty app, as an arm64 phone downloads it (bundletool, from the AAB), with Unity's two settings for the C++ code.

| | "Faster runtime", the default | "Faster (smaller) builds" |
|---|---:|---:|
| Empty app, the whole download | 11,193,645 | 10,877,335 |
| default | +800,405 | +665,729 |
| minimal preset | +595,812 | +525,135 |
| Tencent xLua | +1,277,801 | +1,182,106 |

The smaller build costs our programs 1 to 8% of speed.

## Not measured

An iPhone or iPad, a 32-bit phone, a second Android phone, and heat over a long time.
