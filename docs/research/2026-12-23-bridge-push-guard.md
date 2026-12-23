# What a try/catch around the argument pushes costs

Date: 2026-12-23. Base: `main` at 6ab5113 for the code, the older native
library of the same week for the numbers. A call from C# to Lua whose argument
cannot be pushed left values on the Lua stack, and a game that caught the
exception about 50 times crashed. The owner accepted the fix if normal calls
get no slower.

## Answer

On Mono the difference stays inside the noise. Nobody measured IL2CPP or WebGL.

| Mode | Rounds | Fixed against old, per case | Second copy of the old build |
|---|---|---|---|
| generated | 24 | -4.1% to +0.7% | -1.5% to +1.8% |
| `GEN_CODE_MINIMIZE` | 18 | -0.6% to +1.4% | -1.2% to +0.8% |
| emitted | 18 | -1.8% to +0.7% | -1.5% to +0.6% |
| reflection | 18 | -0.7% to +2.6% | -0.9% to +1.1% |

The +2.6% was `delegate_struct_gcopt`. That case and two others ran again with
30 rounds and twice the iterations: -0.4% to +0.7%.

A try block can cost more on WebGL than on Mono. Calls that return a value had
one before; `Action` calls and `SetInPath` have one since this change. Bridges
that take only numbers, bools and strings get none, because those pushes cannot
throw.

## How to repeat it

[build.py](https://github.com/emindeniz99/xlua-ng/blob/main/docs/research/bridge-push-guard/build.py)
builds `Test/Native/benchmark.py`'s program from a checkout or a commit, with
eight more cases.
[compare.py](https://github.com/emindeniz99/xlua-ng/blob/main/docs/research/bridge-push-guard/compare.py)
runs the builds in alternating order and prints the median, the minimum and the
median of the paired ratios.
