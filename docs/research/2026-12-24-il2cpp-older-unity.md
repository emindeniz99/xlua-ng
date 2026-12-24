# IL2CPP of Unity 2021.3 and 2022.3

2026-12-24, branch `test/il2cpp-2021`, based on `batch/2026-12-24-g` at
3a2cc872. The runs without an editor had used the tools of Unity 6000.0 only
([il2cpp-package.md](il2cpp-package.md)). Here the linker, il2cpp, libil2cpp
and the class libraries are those of 2021.3.45f2 and 2022.3.62f3, the newest
public patches. Linux x64, Lua 5.5.1, no engine, no licence:
`Test/UnityMatrix/il2cpp_linux.py --ninja`. Marks: [C] confirmed here by a
run or by reading the code, [U] unconfirmed.

## Result

[C] With the fixes below:

| Unity | Stripping | General suite, both modes | Five examples | A game that marks nothing | Every `LuaScript` type | Soak, 300,000 frames |
|---|---|---|---|---|---|---|
| 2021.3.45f2 | Low | 577 of 577 | pass | | 27 of 27 | flat |
| 2021.3.45f2 | High | 577 of 577 | pass | 15 of 15 | 27 of 27 | flat |
| 2022.3.62f3 | Low | 577 of 577 | pass | | | flat |
| 2022.3.62f3 | High | 577 of 577 | pass | 15 of 15 | 27 of 27 | flat |
| 6000.0.85f1 | Low | 577 of 577 | | | | |

An empty cell was not run. The examples are those that need no engine object:
01, 04, 05, 11 and 12 (`Il2cppLinux/Examples.cs`). The [soak](2026-12-24-soak.md)
has all its parts, `LuaScript` included.

After the merge of the batch at 751297d5, 579 of 579 pass at Low and High on
2021.3 and 2022.3; the types and the soak passed again on 2021.3 at High.

The Linux compiler of 2021.3 cannot load the source generator, so its package
was compiled with the C# compiler of 2022.3. That is what the macOS editor of
2021.3 has too, and what no Windows or Linux editor of 2021.3 does.

## What was ours, and is fixed

**`LuaScript` did not build with 2021.3.** Its il2cpp stops at
`LuaScript.ReadInto`: "Unable to handle instruction refanyval". Results and
host arguments go through a `TypedReference` (`__makeref`, `__refvalue`;
[core-luascript.md](../design/core-luascript.md), section 8.15 and question
78), which 2022.3 and later translate. 2021.3 had only compiled that code,
never converted it. IL2CPP before 2022.1 now uses
`Core/LuaConversions2021.cs`: the same switches, with the value in a static
field per type and thread. No call allocates. Every other runtime keeps its
code. A game that uses `LuaEnv` only was not affected. CI runs the core tests
with that code on .NET (`run_core.py --define XLUA_NO_TYPED_REFERENCE`).

**A random number for the default of a Nullable enum**, 2021.3 and 2022.3. A
method such as `Kind(Color? c = Color.Red)` without generated bindings got a
number such as -1236488272 when Lua left the argument out:
`Parameter::GetDefaultParameterValueObject` in libil2cpp boxes a buffer that
nothing wrote. Unity 6 repaired it. The value cannot be read, so the call now
raises "invalid arguments"; Lua has to pass the argument, or the type needs
generated bindings.

**In the tests:** a fixture called `GC.GetAllocatedBytesForCurrentThread`,
which libil2cpp declares without code. The call ran into the next function and
came back with luck.

## What il2cpp cannot convert

One instruction that il2cpp does not know stops the build of the whole game. To find them, 40 small programs, each with one unusual IL
instruction, went through the linker and il2cpp of both versions, and those that converted were compiled and run [C]:

| Instruction | In C# | 2021.3.45f2 | 2022.3.62f3 |
|---|---|---|---|
| `refanyval` | `__refvalue` | no | yes |
| `arglist` | `__arglist` | no | no |
| `jmp` | none | no | no |
| `ckfinite` | none | no | no |
| `calli` to an instance method | none; function pointers are static | no | no |

The rest converts and gives the right value on both, among them `mkrefany`, `refanytype`, static and unmanaged `calli`, `cpblk`, `initblk`, `localloc`,
`tail.`, `volatile.`, `unaligned.`, exception filters and fault blocks. Not tried: instructions together with generic sharing, and what a library
itself lacks, such as `System.Reflection.Emit`.

`phone_check.py` compiles xLua with the defines of an IL2CPP player of 2021.3
and searches it for these five (`Test/Native/Il2cppInstructions.cs`). CI runs
it; it needs nothing of Unity's. With the 2021.3 path of `LuaScript` switched
off, it fails.

## In libil2cpp

What libil2cpp does not implement ends in `__builtin_unreachable`, and clang
makes functions of zero bytes of some. Such a function shares the address of
the next one and can hide its unwind entry; an exception through that one then
ends the process. Seen in a build of the MoonSharp suite [C], not here.
`il2cpp_compile.py` compiles with `-mllvm -trap-unreachable`, so every
function has a size and a call of a missing one stops where it happens.
Whether Unity's own builds have this is not known [U].

## The soak on IL2CPP

`malloc` rose by 0.3 bytes per frame in each run of 300,000 frames. That is
memory that fills once: the two parts with most of it, alone for 8,000,000
frames, show 0.00. An env could sometimes not be closed in the frame that
used it, because the collector took an old address on the stack for a delegate
that nobody had any more. The soak closes such an env later, as a game has to.

## Not run

The engine, the editor's own steps, phones, ARM64, Minimal and Medium
stripping, hotfix, WebGL, and the examples that need engine objects.
