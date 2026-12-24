# Independent review, part 3: member lookups without the Lua API

Date: 2026-12-24. Reviewed: `perf/call-steps` at 5b3faba against
`batch/2026-12-24-c` (0b9b1fb), above all 4812a59 (the four indexers, the
check for a collected object and the trampoline of a C# function read Lua's
structures directly on PUC Lua) and 7d79971 (`xlua_toself` and
`xlua_to_values` give the state by which C# finds the environment). Linux
x64, GCC, Lua 5.5.1, 5.4.9 and 5.3.6, Mono 6.8 and .NET 10. Marks: [C]
confirmed by a run here, [U] not confirmed.

Nothing was found in the change. Three older faults came up on the way; all
need `debug.setupvalue` on one of xLua's own C closures.

## Findings, all older than the branch

| # | Finding | Program | Status |
|---|---|---|---|
| 1 | `debug.setupvalue(f, 1, f)` on any C# function ends the process: the trampoline takes upvalue 1 with `lua_tocfunction`, which also answers for a C closure, here the trampoline itself, and calls it until the C stack ends (`build/xlua_core.c`, `trampoline_function`). Any other C closure put there runs with the trampoline's two upvalues. Smallest fix: take a light C function only, and raise "upvalue 1 is not a C function" for the rest. | `selfcall.lua` | [C] 5.4.9, 5.5.1 |
| 2 | A class's `__index` closure reads its upvalue 2 with `lua_rawget` (`build/xlua.c`, `cls_indexer`; `find_base_func` does the same with the base type and the index functions): after `debug.setupvalue(ci, 2, 7)` the number is read as a table and the process ends; with Lua's API checks it aborts in `lapi.c`. Smallest fix: `lua_istable` before each `lua_rawget` on an upvalue. | `rawget.lua` | [C] 5.3.6, 5.4.9, 5.5.1 |
| 3 | A C function that raises, put into upvalue 1 of a C# function (`debug.setupvalue(f, 1, rawlen)`), leaves the trampoline by `longjmp` between `managed_enter` and `managed_leave`: called in a coroutine, the main thread keeps the coroutine's C call count, and by reading `xc->unprotected` stays raised. With `lua_assert` on, Lua 5.3.6 aborts in `lua_resume` (`ldo.c:681`). The branch's test in `native_regression.py` expects the error of such a call and does not look at the count. Fix 1 does not cover it; a protected call there would cost every call. | `fuzz.lua` with a build that has `lua_assert` | [C] 5.3.6 |

A script that has `debug.setupvalue` can end the process in stock Lua too
(`stock.lua`: the iterator of `string.gmatch` with a number in its upvalues,
[C] 5.4.9 and 5.5.1), so these are not holes in a sandbox; they are listed because the tests of the
branch call the trampoline safe against other values in its upvalues.

What followed the same day: 1 and 2 are fixed as proposed. `find_base_func`
needed no change, because it reads its upvalues with `lua_gettable` and
`lua_getfield`, which raise an error for a number; `native_regression.py` now
tests that. 3 stays: `XLua_API_EN.md` says that `debug.setupvalue` on a C#
function is not supported.

## Clean [C]

- `Test/Native/sanitize.sh` with ASan, UBSan and Lua's API checks on 5.5.1,
  5.4.9 and 5.3.6: the export check, `native_regression.py`, the profiler
  test and the managed suite with generated bindings and with
  `GEN_CODE_MINIMIZE` (574 tests in each of two modes) pass.
- `fuzz.lua` (`run.sh`): a random program over the four indexers and the
  trampoline, run on the branch's sanitizer build and on a build of the same
  commit that always takes the Lua API (`api-path.patch`), logs compared. 250
  seeds of 3000 steps on each of the three Lua versions: no difference, no
  sanitizer report. On builds with `lua_assert` on, 61 more seeds on 5.5.1
  and on 5.4.9, and 31 on 5.3.6 with the raising function of finding 3 left
  out: no assertion. The comparison does notice a broken lookup: with the test for a
  metatable taken out of `push_member`, 4 of 4 seeds differ.
  It covers: short names of up to 40 bytes, long strings, integers, floats
  with and without an integer value, booleans, nil and no key at all;
  member tables with `__index` functions and tables, with an empty metatable
  and with one that raises; tables changed in place (new and dead keys,
  rehash, another metatable); any value in the upvalues the lookup reads;
  userdata of 0 to 64 bytes, collected ones, tables, numbers and nil as the
  object; getters that raise, try to yield, collect, recurse deep enough to
  move the Lua stack and call other indexers; calls through `pcall`, in a
  coroutine, with up to 300 extra arguments, under a count hook that collects
  and calls an indexer, as a metamethod of the VM and through a C# function
  that calls back; C# functions that grow the stack by 60,000 slots, collect,
  record an error or call back; `xlua_toself` against `xlua_tocsobj_fast`,
  `xlua_tocsobj_safe` and `xlua_gl`.
- `env_self.cs` (a fixture of [`../generator/repro/run.sh`](../generator/repro/run.sh)):
  instance methods, properties, an event and a struct with generated
  bindings, with `GEN_CODE_MINIMIZE` and through reflection give the same 26
  lines: in nested coroutines, in three environments in turn, one object in
  two environments, a call from one environment into another and back, four
  threads with an environment each (200,000 calls each), calls from `__gc`
  while an environment closes, and six new environments after disposed ones.
- By reading: nothing between taking a pointer into the stack or the closure
  and its use can allocate, move the stack or collect; the closures that use
  the new macros are only created with enough upvalues (7, 6, 5, 4 and at
  least 2); `FindByState` finds what `Find` found.

## How to run

    FAST=<libxlua.so of the branch> API=<libxlua.so with api-path.patch> OUT=<scratch> \
      docs/research/2026-12-24-independent-review/part-3/run.sh 1 250 3000

`ASAN=1` preloads the ASan runtime for a sanitizer build in `FAST`.
`selfcall.lua` and `rawget.lua` run alone:
`python3 drive.py <libxlua.so> selfcall.lua 0 0 x`.

## Not run

LuaJIT (it takes the API path), 32-bit targets, Clang, Windows, macOS,
Android, iOS, IL2CPP and Unity; a Lua built with other `luaconf.h` options
than the repository's, apart from the API checks and `lua_assert`.
