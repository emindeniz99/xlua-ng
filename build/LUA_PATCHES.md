# Lua vendor patch audit

This audit covers the retained PUC Lua 5.3.6, 5.4.9 and 5.5.1 vendor patches
and LuaJIT's four patches: the stack level clamp (2026-10-28), userdata without
a finalizer, the check of the C stack and the number of results of a C function
(all three 2026-12-24).
It does not audit every bundled third-party library. For LuaJIT see also
[LuaJIT test suite](#luajit-test-suite).
Commit IDs below refer to the retained Tencent/xLua Git history.

`python3 Tools/check_lua_patches.py` downloads the pinned releases and compares
the vendored trees with them and with this list. `lua_patches.json` names the
changes that belong to each row of the two tables. A difference that no row
explains fails the check, and so does a row whose patch is not in the tree, for
example after an update of Lua.

| Patch | Evidence and purpose | Current decision |
| --- | --- | --- |
| UWP process/environment guards | `4025950` (2017-08-02) explicitly says Windows Phone cannot use `getenv`, `_popen`, `_pclose`, or `system`. `1100b18` and `0fc1102` also disable the DLL loader on UWP. | Retain. Selected branches have host checks; real Windows SDK/UWP build and runtime remain unverified. |
| Android decimal point | `1100b18` (2017-09-08), titled platform compatibility changes, forces `lua_getlocaledecpoint()` to `'.'` on Android. | Retain existing parsing behavior. The commit does not identify a specific failing Android version or device. Native compilation does not prove behavior under every device locale. |
| `os.execute` removal | `62ea5f5` (2017-09-29), titled iOS 11 compatibility, removes the implementation and registration. | Retain. The original reason was iOS compatibility; its unconditional application also removes the API on desktop. Do not describe it as a complete security sandbox. |
| Configuration template | `f7a3f72` (2017-09-07) introduces `luaconf.h.in` and configurable `LUA_IDSIZE`; current CMake defaults to 120 rather than upstream 60. | Retain to preserve generated configuration and the source-description buffer size. |
| Plain `luaconf.h` in Lua 5.5.1 | `luaconf.h.in` was renamed to `luaconf.h`, with `LUA_IDSIZE` defaulting to 120 and `-DLUA_IDSIZE` as an override (CMake passes its `LUA_IDSIZE` option that way). A CMake-generated header cannot be found by the Unity WebGL build, which compiles the sources without CMake or include paths. The configured value is unchanged. | Retain for 5.5.1. Lua 5.3.6 and 5.4.9 keep the template. |
| Optional Lua 5.3 bytecode format | `3836179` (2018-09-14) introduces `LUAC_COMPATIBLE_FORMAT`. `Assets/XLua/Doc/compatible_bytecode.md` explicitly describes sharing bytecode between 32-bit and 64-bit runtimes. The patch uses a fixed 32-bit string length and removes the `size_t` header check. | Retain as opt-in for 5.3. Compiler and runtime must both enable it. It is not a promise of compatibility across Lua versions, all byte orders, or every architecture. |
| `LUA_API` with default visibility (5.3.6, 5.4.9, 5.5.1) | Added 2026-10-17. With GCC or Clang on ELF and Mach-O targets, `luaconf.h` (`luaconf.h.in` for 5.3 and 5.4) defines `LUA_API` as `__attribute__((visibility("default"))) extern`, as LuaJIT's `luaconf.h` does. Lua's own `luaconf.h` invites this change ("CHANGE them if you need to define those functions in some special way"). `-DXLUA_EXPORTS=managed` compiles with `-fvisibility=hidden`, which would otherwise hide the Lua API from the version script. Builds without `-fvisibility=hidden` are unchanged: default visibility is the default. `LUAI_FUNC` and `LUA_BUILD_AS_DLL` are untouched. | Retain while `XLUA_EXPORTS=managed` uses hidden visibility. |
| Lua 5.4 `luaconf.h.in` and 5.5 `luaconf.h` hook include | Added 2026-10-18 for `LuaOptions.HashSeed` (owner decision 11 in [core-luascript.md](../docs/design/core-luascript.md#decisions-owner-2026-10-17)) and the C budget below. Lua 5.4's `lua_newstate` takes no seed; it calls the `luai_makeseed(L)` macro, which `lstate.c` defines only when the build has not (`lstate.c:58-80` in 5.4.9). The "Local configuration" space of `luaconf.h.in` (5.4) and `luaconf.h` (5.5) includes `build/xlua_luahooks.h` when `XLUA_LUA_HOOKS` is defined; 5.5 includes it by the relative path `../../xlua_luahooks.h`, because the Unity WebGL build has no include paths. The header defines `luai_budget(L,n)` as `xlua_core_budget` for both versions, and, where 5.4's `luaconf.h.in` sets `XLUA_HOOK_MAKESEED` first, `luai_makeseed(L)` as `xlua_core_makeseed(L)` (`build/xlua_core.c`): the configured seed of a core state, otherwise upstream's mix of time and addresses (5.5's `lua_newstate` takes the seed, and its `lauxlib.c` uses a `luai_makeseed()` without arguments). CMake defines `XLUA_LUA_HOOKS` for libxlua only and `Assets/Plugins/WebGL/xlua_webgl.cpp` defines it too, so the stand-alone test interpreter and any build without it keep upstream's code. 5.3 has neither. | Retain while `HashSeed` and the C budget are supported. |
| C budget in `lstrlib.c` and `ltablib.c` (5.4.9, 5.5.1) | Added 2026-10-18 for the instruction and time limits (core-luascript.md, section 3.11). The count hook cannot stop a long C function: a backtracking pattern (`("a"):rep(1e5):find(".-.-.-.-b")`), a worst-case plain `find`, or `table.move` over a huge range of nils run for minutes. Both files define `luai_budget(L,n)` as a no-op unless the hooks header defined it, and `BUDGET_TICK` 4096. `MatchState` gets a `tick` field that `prepstate` clears; `match()` counts a step at its `init:` label and charges `BUDGET_TICK` every 4,096 steps, which is safe because `match()` already raises "pattern too complex" there; `lmemfind` takes `L` and charges the bytes it compares, 4,096 at a time; `tmove` charges every 4,096 moved elements in both loops. Since a second pass on 2026-10-18 (core-luascript.md, section 8.12), a `budget_step` macro does the same in the loops of `tinsert`, `tremove` and `tconcat` and in `partition`'s loops for `sort` (a counter that `sort` passes down `auxsort`): their length comes from `luaL_len`, which honours a script's `__len`, so `table.remove(setmetatable({}, {__len = ...}), 1)` looped up to 2^63 times over nils that allocate nothing. About 20 lines per file and version, and about 25 more in `ltablib.c` for the second pass, each marked `xlua-ng`. Results do not change: the official 5.4.9 and 5.5.1 suites (`pm.lua`, `strings.lua`, `sort.lua` included) pass on the patched trees, where the macro does nothing, and `sort.lua`, `nextvar.lua`, `pm.lua` and `strings.lua` also pass inside libxlua with an instruction limit that keeps the budget active. | Retain while the limits are supported. |
| `string.rep` of two empty strings (5.4.9) | Added 2026-10-18 (core-luascript.md, section 8.12). Upstream 5.4.9's `str_rep` checks only the result size, so `string.rep("", math.maxinteger)` makes 2^63 - 1 empty copies in C, which no limit stops. Lua 5.5.1 returns `""` when both the string and the separator are empty (`lstrlib.c:152`); 5.4.9's `str_rep` gets the same test, one changed line marked `xlua-ng`. The result is the same `""`. Applies to every 5.4.9 build, not only libxlua. | Retain until a 5.4 release has the check. |
| Library part guards in `loslib.c`, `loadlib.c` and `lbaselib.c` (5.3.6, 5.4.9, 5.5.1) | Added 2026-10-18 for the `minimal` preset ([presets.md](../docs/design/presets.md)), which keeps only `os.time`, `clock`, `date` and `difftime` and has no `package.loadlib`, C searchers, `dofile` or `loadfile`. Removing fields at run time would keep their code and `dlopen` in the library, so each file gets `#if` guards, marked `xlua-ng`, around the functions and their `luaL_Reg` entries: `XLUA_OS_TIME_ONLY` (`os_remove`, `os_rename`, `os_tmpname`, `os_getenv`, `os_setlocale`, `os_exit`), `XLUA_NO_LOADLIB` (`lookforfunc`, `ll_loadlib`, `loadfunc`, `searcher_C`, `searcher_Croot`, the `loadlib` entry and the two searchers; it also undefines `LUA_USE_DLOPEN` and `LUA_DL_DLL` after the includes, so the file's own stub branch replaces `dlopen` and `LoadLibrary`) and `XLUA_NO_DOFILE` (`luaB_loadfile`, `dofilecont`, `luaB_dofile` and their entries). About 12 to 17 lines per file and version. CMake defines the macros for libxlua only when `XLUA_OS_FULL`, `XLUA_LOADLIB` or `XLUA_DOFILE` is off ([README.md](README.md#parts-of-os-package-and-the-base-library)); without them the preprocessed code is unchanged, and the stripped Android legacy libraries are equal to main's byte for byte once the build ID is removed. LuaJIT is not patched: `xlua_libs.c` removes the same fields at run time there. | Retain while the minimal preset has these options. |
| Metatable of an all-weak table (5.3.6) | Added 2026-10-28, found by `Test/Fuzz/fuzz_bridge.c` (docs/research/crash-inventory.md, item 27). Upstream bug "New metatable in an all-weak table can fool the GC" (lua.org/bugs.html, reported 2025-06-12, present since 5.3.0): `traversetable` put a table with `__mode = "kv"` met during propagation into `allweak`, which the atomic phase only clears, and left it gray; a metatable set after that got no barrier, was never marked and was freed while in use (heap use after free, from `setmetatable` and `collectgarbage` alone). Lua 5.4's fix, which 5.4.9 and 5.5.1 contain, is copied into 5.3.6's `lgc.c`: during propagation the table goes to `grayagain` and is visited again in the atomic phase. Five lines, marked `xlua-ng`. | Retain; 5.3.6 is the last 5.3 release. Kept by owner decision of 2026-10-28 (Q39). |
| `luaL_traceback` level clamp (5.3.6, 5.4.9, 5.5.1) | Added 2026-10-28 (owner decision Q38), found by `Test/Fuzz/fuzz_bridge.c` (docs/research/crash-inventory.md, item 24). `debug.traceback(msg, level)` with a level near `INT_MIN` or `INT_MAX` overflowed an `int` in `luaL_traceback`: `last - level` for the limit of shown levels and `level++` in the loop (`lauxlib.c:130` and `:135` in 5.3.6, `:137` and `:144` in 5.4.9, `:132` and `:139` in 5.5.1, before the patch). Signed overflow is undefined behaviour; UBSan reports it, and no wrong result or crash was seen. `lua_getstack` shows no frame for a level below 0 or above the last one, so the patch moves such a level to -1 or to the last level + 1 right after `lastlevel`; the text is unchanged for every level. Six lines per version, marked `xlua-ng`. LuaJIT has other code, patched separately since the owner's decision Q57 (next row). Reporting it to lua-l is left for later. Test: `native_regression.py traceback_levels`, under UBSan in `sanitize.sh`. | Retain until an upstream release clamps the level. |
| Stack level clamp in `lj_debug.c` (LuaJIT) | Added 2026-10-28 (owner decision Q57; docs/research/crash-inventory.md, item 24). LuaJIT's `luaL_traceback` has no `last - level`, but `lj_debug_frame` counts the level down per frame (`level--`) and up for each dummy and vararg frame (`level++`), and `luaL_traceback` adds 1 per shown level, so a level near `INT_MIN` or `INT_MAX` overflowed an `int`: UBSan reported "signed integer overflow: -2147483648 - 1" at `lj_debug.c:32` for `debug.traceback("m", -2147483648)`. Any script with `debug.traceback`, `debug.getinfo`, `debug.getlocal`, `getfenv`, `setfenv` or `error(msg, level)` reaches it; no wrong result or crash was seen. LuaJIT's `luaL_traceback` has no last level to clamp to, as the PUC patch has, so `lj_debug_frame`, `lua_getstack` (whose not-found result is `level - size`) and `luaL_traceback` move a level beyond ±2^30 to ±2^30: a stack holds at most `LJ_STACK_MAXEX` slots and a frame takes at least one, so no level finds another frame than before, and `lua_getstack`'s results are the same. A macro and three lines, marked `xlua-ng`. Test: `native_regression.py traceback_levels` (with `getinfo`, `getlocal`, `error` and `getfenv` at those levels); `sanitize.sh` now compiles LuaJIT's C files with `-fsanitize=signed-integer-overflow`, under which the check failed before the patch. | Retain until LuaJIT clamps the level. |
| Check of the C stack in `lj_api.c` and `lib_base.c` (LuaJIT) | Added 2026-12-24. LuaJIT does not count nested C calls, as `LUAI_MAXCCALLS` does in PUC Lua. A replacement function of `string.gsub` that calls `gsub` again, or coroutines that start coroutines, ran until the C stack overflowed (SIGSEGV); on a stack of 1 MB also `table.sort`, `load`, `tostring` and `string.format`. xLua's part is `cstack_check` in `build/xlua_core.c`. LuaJIT gets a function pointer `xlua_cstack_check` (declared in `lj_state.h`, defined as NULL in `lj_api.c`), a macro in `lj_api.c` that calls it before every `lj_vm_call` of that file, and a call in `coroutine.create`, which `coroutine.wrap` uses. All marked `xlua-ng`. Cost: about 5 ns for each call from C to Lua (`lua_pushvalue` and `lua_call` of an empty function: 144 instructions and 9.4 ns before, 195 and 14.3 ns after; x86-64, gcc, interpreter). Calls that stay in Lua and compiled code do not pay, nor does `lua_pcall`, which C# uses. A `libluajit.a` without the patch does not link into xLua. Tests: `native_regression.py nested_c_calls` and `foreign_stack`. | Retain until LuaJIT limits nested C calls. |
| Userdata without a finalizer in `lj_udata.c` and `lj_api.c` (LuaJIT) | Added 2026-12-24. The atomic step of LuaJIT's collector, which cannot be split, walks the list of all userdata for finalizers (`lj_gc_separateudata`), dead ones too. xLua gives Lua a userdata for each struct, so a game that reads many positions stopped for 7 to 8 ms in each cycle; Lua 5.x has a list of its own for objects with `__gc`. `xlua_newuserdata_plain` puts a new userdata into the list of all other objects (`g->gc.root`) and marks it in a byte of `GCudata` that was unused; xLua uses it for structs only (`new_struct` in `build/xlua.c`). When `lua_setmetatable` (also `debug.setmetatable`) gives a marked one a metatable with `__gc`, it moves back to the userdata list, as `luaC_checkfinalizer` does in PUC Lua, and the sweep pointer moves with it. As in PUC Lua, a `__gc` added to a metatable that such an object already has does not count for it. Longest frame of the game in [the note](../docs/research/README.md) (2026-12-24, garbage of a frame): 8.6 to 2.1 ms. All marked `xlua-ng`. A `libluajit.a` without the patch does not link into xLua. Test: `native_regression.py struct_finalizer`, the same on every runtime. | Retain while LuaJIT keeps one list for all userdata. |
| Number of results of a C function in `vm_x64.dasc` (LuaJIT) | Added 2026-12-24. A `lua_CFunction` returns `int`, and the ABI of x64 leaves the upper half of `rax` undefined. LuaJIT's interpreter used all 64 bits for the address of the results (`BC_FUNCC`), so a C function that left something there ended the process with an access violation. Python 3.12's ctypes does that on Windows, where `native_regression.py struct_finalizer` crashed in each run; compilers do it rarely, because a small constant fills the whole register. C# functions never did it: they return through xLua's own C wrappers, which clear it (checked in the Windows DLL). It concerns C modules and hosts that push function pointers of their own. One `mov eax, eax` clears the upper half. ARM64 reads the lower 32 bits only. The line is the same in upstream's `v2.1` on 2026-12-24. Test: `native_regression.py c_function_result`, which fails on Linux too without the patch. | Retain until upstream clears the register. |
| Static C runtime build script (LuaJIT) | `src/msvcbuild_mt.bat` is a copy of upstream's `msvcbuild.bat` that compiles with the static C runtime (`/MT`), which `xlua.dll` uses too; the Windows scripts call it with `mixed` to get `lua51.lib`. It is a new file; no file of LuaJIT changes. Listed since 2026-12-24, when `Tools/check_lua_patches.py` found it missing here. | Retain while the Windows LuaJIT builds use it. |
| Chains of `__call` metamethods (5.4.9) | Added 2026-10-28, found by `Test/Fuzz/fuzz_bridge.c` (docs/research/crash-inventory.md, item 30). Lua 5.4 lets `__call` be any callable value and follows the chain in `luaD_precall` and `luaD_pretailcall` (`ldo.c`): each step, `tryfuncTM`, moves the arguments up one slot to put the metamethod below them, and no hook runs between steps. A cycle (`t` with `getmetatable(t).__call = t`) so looped in C until the stack reached `LUAI_MAXSTACK` (one million slots, about 5·10^11 slot moves), minutes that no count hook, time limit or `Interrupt` stops; any script reaches it, without the `debug` library. Lua 5.5 counts the steps and raises "'__call' chain too long" after 15 (`MAX_CCMT`, `ldo.c:535` in 5.5.1). 5.4.9's `tryfuncTM` gets a counter from its two callers and raises the same error after 2000 steps, the limit of `__index` and `__newindex` chains (`MAXTAGLOOP`); 15 would break chains that 5.4 accepts and its own suite tests (`calls.lua` builds chains of 20 and 100). About 10 lines, marked `xlua-ng`. lua.org's bug list has no entry for it (checked 2026-10-28). Applies to every 5.4.9 build. **Owner decision of 2026-10-28 (Q53): the limit stays 2000.** | Retain until a 5.4 release limits the chain. |
| `x >> math.mininteger` (5.3.6) | Added 2026-10-28 (owner decision Q52), found by `Test/Fuzz/fuzz_bridge.c` (legacy 5.3.6; docs/research/crash-inventory.md, "Found later"). Lua 5.3.6 shifts right by shifting left by the negated count, `luaV_shiftl(x, -y)`, in `OP_SHR` (`lvm.c:986`) and in `luaO_arith` (`lobject.c:95`), which folds constants and serves `lua_arith`; negating `math.mininteger` is signed overflow: UBSan reported "negation of -9223372036854775808 cannot be represented" at `lobject.c:95` for `1 >> -0x7fffffffffffffff - 1`. Any script reaches it with a shift; no wrong result or crash was seen. Lua 5.4's `luaV_shiftr` negates in unsigned arithmetic (`intop(-, 0, y)`, `lvm.h:116` in 5.4.9), and both places now do the same; the result is unchanged (0). Two lines, marked `xlua-ng`. Lua 5.4.9 and 5.5.1 use `luaV_shiftr` in both places, and LuaJIT has no integer shift operators (`bit.rshift` uses the count modulo the operand width), so they are not affected. Test: `native_regression.py shift_overflow`, under UBSan in `sanitize.sh`; the fuzz reproducer, reduced, is in `Test/Fuzz/corpus/bridge` (`shr-mininteger`). | Retain; 5.3.6 is the last 5.3 release. |
| Errors in `__gc` reported, not raised (5.3.6) | Added 2026-10-28, owner decision on [crash-inventory.md](../docs/research/crash-inventory.md), item 8. Upstream 5.3's `GCTM` raised a finalizer's error again from the collection step that ran it (`LUA_ERRGCMM`, "error in __gc metamethod (...)"). That step can be any allocation, also inside an unprotected API call: `LuaEnv.FullGc` and the start of `LuaEnv.Dispose` call `lua_gc` unprotected, and `lua_pushstring` or `lua_createtable` from C# can step the collector, so a script's `setmetatable({}, {__gc = function() error("x") end})` ended in the panic handler; inside a protected call it became the error of an unrelated call. Lua 5.4 reports the error as a warning and goes on (`luaE_warnerror` in its `GCTM`). The patch does the same in 5.3.6's `GCTM`: the error object is popped and the collection continues, so every pending finalizer runs. 5.3 has no warning system, so the message goes to `stderr` in the text of 5.4's and 5.5's default warning function, `Lua warning: error in __gc (<message>)` (`error object is not a string` for another value). That is what Lua 5.5 prints under xLua (its `luaL_newstate` turns warnings on) and close to LuaJIT's `ERROR in finalizer: ...`; Lua 5.4's `luaL_newstate` leaves warnings off, so 5.4 drops the error silently unless a script calls `warn("@on")`. About 15 lines in `lgc.c` and an `#include <stdio.h>`, marked `xlua-ng`. The suite's expectations of the old behaviour are changed in the runner (below). | Retain; 5.3.6 is the last 5.3 release. |
| Collection from a finalizer while the state closes (5.3.6) | Added 2026-12-23, found by random sequences of `LuaEnv` calls ([lifetime hunt](../docs/research/2026-12-23-lifetime-hunt.md)). `luaC_freeallobjects` moves every object with a finalizer to the pending list, but left `gcfinnum` at 0 from the last finished cycle. When the state closed in the middle of a cycle, a `__gc` that called `collectgarbage()`, or C# that called `LuaEnv.FullGc`, looped for ever: `runafewfinalizers` called no finalizer and `GCScallfin` waited for the list to become empty. | Set `gcfinnum` to 1 there, as `atomic` does after the same step. Lua 5.4 and 5.5 refuse a collection while the state closes, and LuaJIT returns. Check: `native_regression.py` `gc_while_closing`, which hangs on unpatched 5.3.6. |
| Message of a refused `lua_resume` (5.3.6, 5.4.9, 5.5.1) | Added 2026-12-24, found by `Test/Fuzz/fuzz_fast.c`. When a coroutine cannot be resumed (it is running, dead, or the C stack is too deep), `resume_error` (`ldo.c`) made the message with `luaS_new` on that coroutine, outside every protected call of it. A memory error there jumped to the refused coroutine's own handler, or to the main thread's when it had none, over the C frames of the coroutines in between. Those still counted as running and kept a jump buffer in a dead frame, and the next such error jumped there. A script under a memory limit can cause both, in `LuaScript` too. The message is now made under `luaD_rawrunprotected`, and is Lua's own "not enough memory" when that fails; `coroutine.resume` returns false with it. Tests: `native_regression.py resume_error_oom` and the case "a memory error of coroutine.resume itself" of `core_sandbox_cases.txt`; both fail on the unpatched versions. LuaJIT's `lua_resume` has a similar line, which only C code reaches. | Retain until a release of Lua has a fix. Not reported upstream yet. |
| Lua 5.3 signature check spelling | `lundump.c` spells the skipped first signature byte as `&LUA_SIGNATURE[1]`, as Lua 5.4 and 5.5 do, instead of `LUA_SIGNATURE + 1`. The pointer is identical; the old form triggers clang `-Wstring-plus-int`. Reported upstream in 2019 (lua-l, 2019-04 msg 186); 5.3.6 is the final 5.3 release. | Retain. Behavior-neutral warning fix. |
| Lua 5.3 `log2` optimization removal | The 5.3.5 import `225dfc5` already lacks upstream's base-2 fast path. The initial 5.3.3 import `4eb59f8` also uses generic logarithms. No commit explaining the deliberate omission was found. | Retain existing behavior for now; avoiding a `log2` dependency is a plausible effect, not a verified historical motive. `math.log(8, 2)` is covered by the native regression check. |

## Fixes from Lua's development branch

Lua 5.5.1 and 5.4.9 are the newest releases and 5.3.6 is the last 5.3, but
Lua's repository (github.com/lua/lua, branch `master`) has fixes made after
5.5.1. On 2026-12-23 the fixes below were ported to every vendored version
that has the defect; the branches `v5.4` and `v5.3` have no commits after
their last release. Each patch is the smallest change, marked `xlua-ng` with
the upstream commit. Bytecode formats and exported symbols are unchanged.
Drop a patch when its version moves to a release that contains the commit.

The checks are in `Test/Native/native_regression.py`.

| Upstream commit | Patched | Defect and patch | Check and proof |
| --- | --- | --- | --- |
| `e8533201` (numeric `for` with NaN) | 5.5.1, 5.4.9, 5.3.6 | `forlimit` took a NaN limit for "less than `math.mininteger`" and `forprep` skipped a float loop only when the limit was already passed, which NaN never is. `for i = 1, 0/0, -1` ran 2^63 times or until a `break`. The tests in `lvm.c` are inverted, so NaN skips the loop. | `numeric_for_nan`: fails on the three unpatched versions |
| `b35736b9` (`-0.0 - 0`) | 5.5.1, 5.4.9 | `finishbinexpneg` (`lcode.c`) compiled `x - 0` as `x + (-0)`, that is `x + 0`, which is `0.0` for `-0.0`. A zero constant now keeps the subtraction. The bytecode format is unchanged; chunks compiled before keep the old result. 5.3.6 has no immediate operands. | `minus_zero_constant`: fails on unpatched 5.5.1 and 5.4.9 |
| `80f3ecc4` (`debug.getlocal`, `INT_MIN`) | 5.5.1, 5.4.9, 5.3.6 | `luaF_getlocalname` (`lfunc.c`) counts its argument down, and `debug.getlocal(f, -2^31)` starts at `INT_MIN`: signed overflow. The parameter is `unsigned int`. No wrong result was seen. | `getlocal_overflow`: under UBSan the three unpatched versions stop with "signed integer overflow: -2147483648 - 1" |
| `8ce98dd5` (missing `__close`) | 5.5.1, 5.4.9 | `callclosemethod` (`lfunc.c`) pushed the metatable's "absent key" value (`LUA_VEMPTY`) when `__close` was gone at the end of the block. Scripts saw a nil that is not equal to nil. It pushes a real nil. 5.3.6 has no to-be-closed variables. | `close_without_metamethod`: fails on unpatched 5.5.1 and 5.4.9 |
| `edb82e92` (`extraargs` of tail calls) | 5.5.1 | `luaD_pretailcall` (`ldo.c`) did not store the count of `__call` arguments of the new call, so `debug.getinfo(f, "t").extraargs` showed the caller's. New field in 5.5. | `call_extraargs`: fails on unpatched 5.5.1 |
| `0accc329` (varargs after a stack overflow) | 5.5.1, 5.4.9 | A vararg call set `nextraargs` before `luaD_checkstack` (`ltm.c`). In a stack overflow there, the message handler's `debug.getlocal(2, -1)` read outside the stack. It is 0 until the arguments are in place. 5.3.6 checks the stack before it makes the frame. | `vararg_overflow`: SIGSEGV on unpatched 5.5.1 and 5.4.9 |
| `7e5df65b` (type error, `__name`) | 5.5.1, 5.4.9, 5.3.6 | `luaG_runerror` (`ldebug.c`) stepped the collector before it formatted the message; a finalizer could free the `__name` string the message uses. The step moved behind the formatting. | `type_error_name`: ASan reports a heap use after free on the three unpatched versions, and their release builds lose the name |
| `564aab76` (file closed while it is read) | 5.5.1, 5.4.9, 5.3.6 | The functions that read a file (`liolib.c`) kept the `FILE *` across allocations; a finalizer that closed the file left them with a freed one. They check the stream again after each allocation and raise "attempt to use a closed file". | `read_closed_file`: ASan reports a heap use after free on the three unpatched versions |
| `8bbc4863` (debug functions on another coroutine) | 5.5.1, 5.4.9, 5.3.6 | `debug.getinfo(co)` and `debug.traceback(co)` copy names and sources out of `co` while they allocate; a finalizer could resume or close `co` and free them. `getthread` (`ldblib.c`) stops a running collector and a to-be-closed table in the thread's argument slot restarts it. 5.3.6 has no to-be-closed values: `withoutGC` runs the copying part of `db_getinfo` and `db_traceback` in a `lua_pcall` with the collector stopped (xLua's own code; upstream did not patch 5.3). | `inspect_thread`: ASan reports a heap use after free on the three unpatched versions; it also checks that the collector runs again after a result, an error and with a stopped collector |
| `65c3845d` (resize of a weak table) | 5.5.1 | `luaH_resize` (`ltable.c`) filled the new hash part before it allocated the new array. An emergency collection in that allocation did not see the hash part and freed values a weak table kept. Both parts are now allocated first. The patch is the smallest reordering, not upstream's rewrite, so `9c85631`, `1ef81bd` and `4510575`, which fix the rewrite, do not apply (5.5.1's `setnodevector` accepts size 0 and checks its limits). 5.4.9 and 5.3.6 shrink the array in place with `realloc`; neither of xLua's allocators refuses a shrink. | `weak_resize`: SIGSEGV on unpatched 5.5.1, ASan reports a heap use after free |
| `3fb64007` (hook table) | 5.5.1, 5.4.9, 5.3.6 | `db_sethook` (`ldblib.c`) registered its table before it set `__mode`. A memory error in between left a table that kept every hooked coroutine. It is registered when complete. | `hook_table_oom`: fails on the three unpatched versions |
| `cd5e9cb4` (memory error in `lua_pushvfstring`) | 5.5.1 | `clearbuff` (`lobject.c`) took the top of the stack for the error message, but nothing had pushed one. It pushes "not enough memory". 5.4.9 and 5.3.6 raise the memory error directly. | `error_message_oom`: fails on unpatched 5.5.1 |
| `e92ec2dc` (`va_start` without `va_end`) | 5.5.1, 5.4.9, 5.3.6 | `luaL_error` (`lauxlib.c`) called `luaL_where`, which can raise a memory error, after `va_start`. The two lines are swapped. | None: undefined behaviour in C without an effect on the ABIs xLua builds for |
| `4f620271`, `15b2a781` (a coroutine that closes itself) | 5.5.1 | `lua_closethread` jumped to the base level of the coroutine, over finalizers, C functions and C# frames. A finalizer that did so left the collector stopped. It raises "cannot close self when non-yieldable" there, and otherwise ends the coroutine as before (`lstate.c`; `luaD_throwbaselevel`, an internal function, is gone). 5.4.9 and 5.3.6 refuse to close the running coroutine. | `close_running_coroutine`: fails on unpatched 5.5.1 |
| `0b29f408` (generational mode, negative count) | 5.5.1 | `checkmajorminor` (`lgc.c`) passed a negative byte count to `luaO_applyparam`, which shifts it left. The limit is 0 then. New code in 5.5. | `generational_shrink`: UBSan stops unpatched 5.5.1 with "left shift of negative value" |
| `745b96db` (string size in a binary chunk) | 5.5.1, 5.3.6 | The loader (`lundump.c`) added the string header to a size read from the chunk without room for it: a heap overflow in 5.3.6, and in 5.5.1 where `size_t` has 32 bits (Android armv7, WebGL; found by reading, no 32-bit build ran). The limit leaves room for the header, and 5.5.1's limit check is exact. 5.3.6's check is xLua's own, in upstream's spirit, for both chunk formats. 5.4.9's coarser limit leaves 128 bytes of room, more than the header. Untrusted bytecode stays unsafe to load. | `undump_string_size`: ASan reports a heap buffer overflow on unpatched 5.3.6; unpatched 5.5.1 tries the allocation instead of refusing the size |
| `84f4a376`, `750892d8`, `c7a98059` (hexadecimal float exponents) | 5.5.1, 5.4.9, 5.3.6 | `lua_strx2number` (`lobject.c`) summed the exponent in an `int`, which overflowed; `0x1p4294967296` was `1.0`. Only builds with `LUA_USE_C89` use this function, which `luaconf.h` sets on Windows. The exponent saturates. Upstream's limit of 1024 characters per numeral is not taken: it refuses numerals that work today, and the overflow it still prevents (four times the number of digits) needs a numeral of about 512 MB. | `hex_float_exponent`: runs the changed code on Windows only. On Linux, stand-alone C89 builds with UBSan of the three unpatched versions stop at `lobject.c`, and plain ones fail the check's script; the patched ones pass |

Fixes that were left out, each after reading the commit:

- `4c32b2d`: `os.time` raises for the one second whose result is -1. The
  wrong error is not a memory problem, and callers can depend on the check.
- `bd1578b`: `io.lines` reports an error when it closes its file. A change of
  behaviour, not a crash.
- `5dc2a1f` and the numeral length of `84f4a376`: limits on the length of
  numerals. They refuse numerals that work today.
- `6fed017`: string buffers use Lua's allocator (`lua_Alloc`) directly. A
  redesign, not a fix.
- `4848b76`: the limit of line differences, which matters only where `int` has
  16 bits.
- `9c85631`, `1ef81bd`, `4510575`: fixes of the rewritten table resize (see
  `65c3845d` above).
- Refactoring, the test library (`ltests.c`), the suite and the manual.

## LuaSocket patches

The vendored LuaSocket C core (`build/luasocket`) had no patch list before
this one. Its other differences from upstream are not audited here.

| Patch | Evidence and purpose | Current decision |
| --- | --- | --- |
| Typed I/O adapters in `tcp.c` | Added 2026-12-18. `io.h` declares `p_send`, `p_recv` and `p_error` with a `void *ctx` first parameter, and `tcp.c` passed `socket_send`, `socket_recv` and `socket_ioerror`, which take a `p_socket`, to `io_init` through casts in three places (`meth_accept`, `tcp_create` and `global_connect`). `buffer.c` then calls them through the `void *` types. Calling a function through a pointer of another type is undefined behaviour in C; Clang's `-fsanitize=function` stopped `CC=clang Test/Native/sanitize.sh` at `buffer.c:176` ("call to function socket_send through pointer to incorrect function type"), and control-flow integrity or WebAssembly reject such calls. `tcp.c` now has three static adapters, `io_socket_send`, `io_socket_recv` and `io_socket_ioerror`, with the exact `io.h` types; they convert the context to `p_socket` and call the socket function, and `io_init` takes them without a cast. `tcp.c` is shared by `usocket.c` (POSIX) and `wsocket.c` (Windows), so both get the change. `udp.c` does not use `io_init`, and no other LuaSocket file casts a function pointer. About 20 lines, marked `xlua-ng`. Upstream (lunarmodules/luasocket) was not checked. | Retain until upstream calls the socket functions through matching types. |

## Upgrade-specific checks and changes

Lua 5.3.6 changed `io.popen` mode validation and bytecode loading GC
barriers/rooting. Restored xLua patches preserve both upstream changes.
Standard and custom-format loading pass long-string/nested-prototype tests
that force GC from the incremental reader. Both host suite modes pass the
managed suite; this does not replace cross-architecture bytecode execution.

The fixed-signature `xlua_gc` bridge addresses the separately reproduced
managed-to-variadic C ABI mismatch on Apple ARM64. It is exercised by
managed regression tests and iPhone IL2CPP smoke tests with Lua 5.4.9 and
5.3.6. It is a bridge fix rather than a Lua vendor patch.

Moving the default from 5.3.6 to 5.4.9 (it is now 5.5.1) exposed two
configuration dependencies:

- Lua 5.3 and legacy UWP build scripts must explicitly select 5.3.6.
- `LUAC_COMPATIBLE_FORMAT=ON` must not silently do nothing with 5.4.
  CMake now rejects this combination. The separate `build/luac` project
  builds standard `lua`/`luac` for any bundled runtime (default 5.5.1) and
  accepts `LUAC_COMPATIBLE_FORMAT` only with 5.3.6.

Lua 5.4 uses a different bytecode encoding. Do not copy the Lua 5.3 format
patch into it merely because both runtimes have a dump/undump subsystem.
Any future format extension requires its own design and tests.

Remaining validation gaps include actual UWP execution, Lua 5.3.6 Android
player execution, legacy iOS targets, and 32-bit/64-bit custom-bytecode interchange.
No claim that the entire xLua dependency tree is defect-free follows from
this audit.

## Lua test suites

On 2026-10-17 the patched trees passed lua.org's official test suites (5.3.4
for 5.3.6, 5.4.9, 5.5.1) in the basic, complete and internal (`ltests`)
modes on Linux and macOS, also under ASan and UBSan on Linux, and 5.3.6 also
with `LUAC_COMPATIBLE_FORMAT`. `Test/Native/lua_tests.py` builds the
interpreter from the libxlua core sources and options; see
[Test/README.md](../Test/README.md#luas-official-test-suites).

Five patches change what the suites see. Each is an intended difference,
and the runner adjusts the suite for it instead of changing Lua:

- `os.execute` removal: `main.lua` and `files.lua` need `os.execute` in the
  complete mode. The runner asserts that it is nil, then supplies an
  `io.popen` equivalent for the run.
- `LUA_IDSIZE` 120: `errors.lua` hard-codes upstream's 60 for the length of
  truncated source names. The runner moves the limit and border cases to 120.
- `LUAC_COMPATIBLE_FORMAT`: `calls.lua` expects format 0 and a
  `sizeof(size_t)` header byte. The custom format writes 1 and drops that
  byte, as designed. With the header expectation changed, the rest of the
  suite, which `all.lua` runs through `string.dump` and `load`, passes.
- Errors in `__gc` reported, not raised (5.3.6, since 2026-10-28): `gc.lua`
  expects `collectgarbage()` to fail when a finalizer raises (three places),
  and `api.lua` (internal mode) counts ten such failures. The runner expects
  `collectgarbage()` to succeed and every finalizer to have run, and no
  failure in `api.lua`. An assertion inside a finalizer (the finalization
  order in `gc.lua`) would now only print a warning; the checks after the
  collection, which the runner extends to every finalizer, still fail the run.
- A coroutine that closes itself (5.5.1, since 2026-12-23): `coroutine.lua`
  closes a coroutine where it cannot yield. The runner makes upstream's
  changes to that file from `4f620271` and `15b2a781`.

On 2026-12-23, with the fixes from Lua's development branch, the three trees
passed the suites again in the three modes on Linux.

The suites found no defect in the patches. They do not exercise the UWP
guards or the Android decimal-point patch, which need those platforms.

## LuaJIT test suite

`build/luajit-2.1` is upstream LuaJIT v2.1 at b82d612f (2026-11-28) since
2026-12-23; before that it was 2a8e017e (2026-10-14). It differs from that
commit in the three LuaJIT rows of the table above: the added
`src/msvcbuild_mt.bat`, the stack level clamp and the check of the C stack.
`git archive`
also writes `.relver`, the commit time that LuaJIT's version number ends with.
Our other differences are build options, which
`Test/Native/luajit_tests.py` reproduces as modes. On 2026-10-18 it ran
LuaJIT-test-cleanup (commit 014708bc) against 2a8e017e; see
[Test/README.md](../Test/README.md#luajits-test-suite) for the method, the
skips and the per-test lists.

| Platform | default | assert | nojit (iOS VM options) | nx (Switch flags) |
| --- | --- | --- | --- | --- |
| macOS 27 arm64, Apple clang 21 | pass, 2 known | pass, 2 known | pass, 2 known | pass |
| Linux arm64 container, GCC 15.2 | pass, 1 known | pass, 1 known | pass, 1 known | not available on Linux arm64 |
| Linux x86_64 under qemu-user | pass | pass | pass | not valid under emulation |
| Linux x86_64, GitHub runner (CI, 2026-10-18) | pass | pass | pass | pass |

On 2026-12-23 every mode also passed on Linux x86_64 (GCC 13.3) with b82d612f,
with the same result for every test as 2a8e017e on the same machine. The other
rows were not repeated for b82d612f.

A `nogc64` mode (`LUAJIT_DISABLE_GC64`) also passed on the GitHub runner; it
was removed on 2026-10-28 with xLua's support for a 64-bit LuaJIT without
GC64 ([README.md](README.md#luajit-gc64)).

"Pass" means all 510 runner tests (388 without the JIT, 306 without the
JIT and FFI) and the standalone files pass. No failure comes from our build
options, so nothing was fixed:

- Known failure on macOS arm64: an upstream FFI defect. Callbacks read
  stack-passed arguments narrower than 8 bytes from 8-byte slots
  (`lj_ccallback.c`), although Apple's ABI packs them.
- Known failure on ARM64: `unportable/ffi_arith_int64.lua`, whose checksums
  assume single-number mode (ARM64 LuaJIT uses dual numbers).
- Five tests check behaviour that LuaJIT changed after the suite's last
  commit (2016). The runner updates their expectations as tarantool/luajit's
  copy does.
- One environment difference: glibc 2.34 and later has no unversioned
  `libpthread.so`.

Not run: x86_64 on real hardware (the `luajit-tests` CI job, manual, not run
yet), Windows, 32-bit, the iOS, Android and Switch targets themselves, and
sanitizers.

### The update to b82d612f (2026-12-23)

31 commits, of which 26 are not merges, change 27 files. No build file changed
(`Makefile`, `src/Makefile`, `src/msvcbuild.bat`), and neither did
`src/lj_arch.h`, `src/lj_obj.h` or the bytecode format, so the options and the
hardening flags of our scripts and existing GC64 bytecode stay valid. What
scripts or platforms notice:

| Upstream commit | Effect | Checked here |
| --- | --- | --- |
| 39207ed ([#1542](https://github.com/LuaJIT/LuaJIT/issues/1542)) | Nested ternary operators count as syntax levels. `load` of 200,000 nested ones crashed the process (SIGSEGV); now "chunk has too many syntax levels" | yes |
| 0c28742 ([#1545](https://github.com/LuaJIT/LuaJIT/issues/1545)) | After the JIT compiler gave up on a `table.foreach` loop, `table.foreach` raised "attempt to call a nil value" for the rest of the state | yes |
| a2e0182 | `%f` of a value far below its precision: `string.format("%.10f", 1e-160)` gave 22772133350372314.4531250000, now 0.0000000000 | yes |
| 5419e82, c4b1e2f ([#1541](https://github.com/LuaJIT/LuaJIT/issues/1541)) | FFI: compiled code sign-extends a negative 32-bit integer cast to a pointer, as the interpreter does | yes |
| c41d727 | Line number directive, `# <line> ["<name>"]`; the first line of a chunk is skipped only when it starts with `#!` ([MIGRATING.md](../docs/MIGRATING.md)) | yes |
| 716f74a ([#1520](https://github.com/LuaJIT/LuaJIT/issues/1520)) | macOS: JIT code goes to a random address range away from the xzone allocator's | no, needs macOS |
| e7e9a32 ([#1533](https://github.com/LuaJIT/LuaJIT/issues/1533)) | iOS: `os.tmpname` always raises "unable to generate a unique filename"; it no longer tries `/tmp`, which an app cannot write | no, needs iOS |
| b310887, 3a658ca ([#1485](https://github.com/LuaJIT/LuaJIT/issues/1485)) | x64 GC64: compiled stores write one 64-bit value (speed) | suites only, no benchmark |

`native_regression.py luajit_upstream_fixes` checks the ternary limit, `%f`,
`table.foreach` and the first line; it fails on 2a8e017e. The two known
failures stay: `lj_ccallback.c` changed only the ARM64e signing of callback
pointers, not the stack arguments, and `unportable/ffi_arith_int64.lua`
depends on the number mode. Neither can fail on x86_64, so this is from reading
the source.

Checked on 2026-12-23 on Linux x86_64 (GCC 13.3, Mono 6.8), old and new tree:
- `make_linux64_luajit.sh`, plain and with `XLUA_HARDEN=ON`:
  `check_exports.py`, `native_regression.py` and the managed suite (532 tests
  in each of its two modes); on the plain library also `--source-gen
  --source-gen-minimize --source-gen-fallback` and `luacats_check.py --luajit`
  without lua-language-server. The plain library grew from 804,496 to 804,576
  bytes, and both hardened ones carry IBT and SHSTK.
- `sanitize.sh`: `luajit` and `luajit-uint` (legacy) and `luajit` (minimal).
- `LUA_VERSION=luajit` replays of `Test/Fuzz/run.sh` and `run_bridge.sh` with
  Clang 18, and on the new tree 60 seconds of `run_bridge.sh`.

Every one of these passed on both trees.
Not checked with b82d612f: macOS, iOS, Android, Windows, Switch, Linux arm64
and every 32-bit target.

Lua 5.5-specific bridge adaptation and device results are recorded in
[Lua 5.5 integration](LUA55.md). The Lua 5.3 bytecode extension remains
limited to that runtime family.
