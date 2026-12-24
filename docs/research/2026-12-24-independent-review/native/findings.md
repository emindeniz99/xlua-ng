# Native bug hunt, 2026-12-24

Scope: the native C code under `build/` (`xlua.c`, `xlua_core*.c`, `i64lib.c`,
`xlua_libs.c`, `memory_leak_checker.c`, `xlua_luahooks.h`, the Lua patches).
Nothing in the repository was changed.

No crash and no memory corruption was found. Nothing here is URGENT.
Bugs 1 to 5 are in the LuaScript sandbox (`build/xlua_core_sandbox.c`). Bugs 1,
3 and 4 need a memory limit (or a real out-of-memory) to show. Bug 6 is in the
memory snapshot.

Builds used (all out of tree, legacy preset, Linux x86_64 unless noted):

| Name | Options |
|---|---|
| san55 | Lua 5.5.1, `-DXLUA_SANITIZE=address,undefined -DXLUA_APICHECK=ON -DXLUA_LUASCRIPT=ON -DXLUA_BUFFER=ON`, RelWithDebInfo |
| san54 | the same with Lua 5.4.9 |
| san55-32 | the same as san55, compiled with `-m32` |
| rel55 | Lua 5.5.1, `-DXLUA_LUASCRIPT=ON`, release |
| plain55 | Lua 5.5.1, default options, release |
| san53 | Lua 5.3.6, sanitizers and API checks, no LuaScript |

Each repro file has its build and run command in its header comment.

## Bugs (reproduced)

### 1. Result handles leak when a call fails with a memory error while its results are converted

Severity: leak (permanent until the state is closed).

How to see it: `result_handle_leak.c`. A Lua function returns 3000 tables. The
memory limit is set a little above the current use. The script then drops its
own references and two full collections run.

    rel55:  delta 71680: call failed with status 4 (nresults 0), and 2 tables are still referenced ...
            delta 73728: call failed with status 4 (nresults 0), and 63 tables are still referenced ...
            delta 75776: call failed with status 4 (nresults 0), and 255 tables are still referenced ...
    san54:  delta 96256: call failed with status 4 (nresults 0), and 7 tables are still referenced ...

Higher deltas leave up to 2047 tables. The caller gets `nresults == 0`, so it
has no handle numbers to release.

Cause: `build/xlua_core_sandbox.c:1221-1231` (`call_body`) converts the results
one by one. `to_value` (lines 416-421) calls `luaL_ref` for each table,
function, buffer and thread. `luaL_ref` grows the registry and can raise a
memory error. The handles made before the error stay. `xlua_core_call`
releases result handles only on the "stopped" path (lines 1304-1316).

Smallest fix: count the results already converted (for example in
`c->nresults` as the loop runs). When `call_body` fails, release the handles of
those results in `xlua_core_call`, as the stopped path does, then set
`nresults` to 0.

Affected: Lua 5.5.1 and 5.4.9 (both run). Every preset with LuaScript.

### 2. A failed coroutine that is closed looks suspended, and a resume then calls the error value

Severity: wrong value. A script can use it to make the host run a function it
did not ask to run.

How to see it: `coroutine_closed_status.c` (same output on rel55, san54 and
san55-32).

    start: status 2 flags 12
    native status after the error: 2 (0 suspended, 1 finished, 2 failed)
    close: status 2 flags 12
    native status after the close: 0 (expected 1 or 2)
    coroutine.status(co) in the script: suspended (expected dead)
    resume after close: status 0 nresults 1 result 'the error value ran' err -

The coroutine raised a function as its error value. After
`XLUA_CALL_CLOSE` the host and the script both see "suspended". The next
`XLUA_CALL_RESUME` (or `coroutine.resume` in the script) calls the error value
as if it were the coroutine's body.

Cause: `build/xlua_core_sandbox.c:1085-1089` (`co_body`). After any error the
error object is copied back onto the coroutine's stack. That is needed after a
failed resume. After a close it is wrong: `lua_closethread` has reset the
coroutine to `LUA_OK` with no frame, and one value on its stack is exactly how
a not yet started coroutine looks. `co_status` (lines 357-374) and Lua's own
`auxstatus` read it as suspended.

Smallest fix: when the call was `XLUA_CALL_CLOSE`, do not copy the error back
(`lua_settop(co, 0)` instead), as `luaB_close` in `lcorolib.c` does.

Affected: Lua 5.5.1 and 5.4.9 (both run), 64-bit and 32-bit.

### 3. A `require` that fails with a memory error blocks the module for good

Severity: wrong value (a false error, permanent for the state).

How to see it: `require_loop_after_oom.c` (same output on rel55 and san54).

    first require under the memory limit: call status 0, pcall ok 0, error 'not enough memory'
    second require without a limit: pcall ok 0, error 'loop requiring module 'mod''

The second call has plenty of memory. There is no loop.

Cause: `build/xlua_core_sandbox.c:463-466` (`core_require`) stores the
"loading" marker in the loaded table. Lines 468-481 then build the chunk name
(`luaL_pushresult`) and the module's environment (`push_env`) outside any
protected call. A memory error there leaves the function with the marker still
set. Only the paths that go through `lua_pcall` on line 485 clear it.

Smallest fix: build the chunk name and load the chunk before the marker is
set, and run `push_env` inside the protected call (or clear the marker on every
error path).

Affected: Lua 5.5.1 and 5.4.9 (both run).

### 4. A library registration that failed once never reaches existing environments

Severity: wrong value.

How to see it: `register_retry_after_oom.c`.

    rel55: delta 128: first register status 4, retry status 0, then the default environment sees game as 'nil'
    san54: delta 144: first register status 4, retry status 0, then the default environment sees game as 'nil'

The host registers `game.seven`, gets a memory error, and tries again. The
retry reports success, but scripts in the default environment cannot see
`game`.

Cause: `build/xlua_core_sandbox.c:815-831` (`register_body`). The new library
table is stored in the library list and in `package.loaded` first. The copies
for the existing environments are made later (`update_envs`, about line 767),
and only when `created` is set. If the memory error comes in between, the
retry finds the library, leaves `created` at 0 and skips the environments.

Smallest fix: do not use `created`. In `update_envs`, add the library to every
environment that does not have it yet. Or roll the two table entries back when
the body fails.

Affected: Lua 5.5.1 and 5.4.9 (both run).

### 5. `load` with a C function as reader is not stopped by the instruction or time limit

Severity: minor (denial of service; a memory limit bounds it).

How to see it: `load_function_reader_limit.c`. The script is
`return load(math.random)`. Limits: 0.1 s, one million instructions, 256 MB.

    rel55: status 11 after 6.41 s (time limit 0.1 s, instruction limit 1e6): instructions 10000, peak memory 224 MB, error time limit exceeded
    san54: status 11 after 12.14 s (...): peak memory 255 MB, error time limit exceeded

With a 512 MB limit the same call took 15.7 s. The loop ends only when the
memory limit refuses the growing buffer. A state without a memory limit would
run until the process has no memory. `Interrupt` from another thread cannot
stop it either, for the same reason.

Cause: `build/xlua_core_sandbox.c:175-186` (`core_reader`). The reader is
called with `lua_call` for every piece. A C function runs no VM instructions,
so the count hook never fires, and the reader does not charge the C budget
(`xlua_core_budget`) that the string and table patches use.

Smallest fix: charge the budget in `core_reader` for each piece (one unit plus
the piece's length). Do the same in `generic_reader` of the patched
`lbaselib.c` for bridge states.

Affected: Lua 5.5.1 and 5.4.9 (both run in the sandbox). A bridge state with a
time limit shows the same with a scratch host program (3.65 s under a 0.1 s
limit and a 64 MB memory limit, san55); that program is not among the repro
files.

Related measurement, not a bug by itself: `load(('a=1 '):rep(25000000))` took
1.71 s under the 0.1 s limit on rel55. The lexer and parser are not charged.
It is linear in the source size, so a memory limit bounds it.

### 6. A memory snapshot restarts the instruction-limit slice

Severity: minor (the host must take snapshots from a function that scripts
can call often).

How to see it: `snapshot_resets_limit.c` (bridge state, instruction limit
100000; same output on san55, san54 and a plain release 5.5.1 library).

    no snapshot: status 2 (instruction limit exceeded), instructions counted 100000, stop reason 10
    snapshot every 100 iterations: status 0 (the loop of 2,000,000 iterations finished), instructions counted 2, stop reason 0

Cause: `build/memory_leak_checker.c:1195-1198` removes the hook for the walk
and line 1225 puts it back with `lua_sethook(L, hook, hook_mask, hook_count)`.
`lua_sethook` resets the running count to a full slice. The instructions run
in the cut slice are never counted, and the count hook does not fire while
snapshots come more often than once per slice (1000 instructions here).

Smallest fix: the file already includes Lua's internals on 5.3 and later.
Save `L->hookcount` before the walk and store it back after the second
`lua_sethook`. Or leave the hook installed and let the core's hook return at
once while a walk is running.

Affected: Lua 5.5.1 and 5.4.9 (both run), builds with the memory snapshot and
limits.

## Suspicions (not reproduced)

- `call_error` (`build/xlua_core_sandbox.c:1032-1036`) sets
  `XLUA_CALLF_ERROR_TABLE`/`FUNC` before `luaL_ref`. A memory error in
  `luaL_ref` could leave the flag with `error_ref == 0`. Handle 0 is the
  default environment. The memory sweep below did not hit it.
- `core_hook` disarms a thread that runs Lua while the state is not marked
  running (`build/xlua_core_limits.c`, about lines 303-304). C# code that calls
  into Lua on the main thread from a coroutine's callback, without a protected
  entry, might run without limits. This needs the C# side to check.
- `xlua_tostruct` (`build/xlua.c`, about 1432-1445) and `lua_isinteger64`
  (`build/i64lib.c`) trust the metatable tag and do not check the block size.
  A script needs `debug.setmetatable` or a C# object's metatable to abuse it.
  This looks like the known "debug library is trusted" class.
- `xlua_pushstruct` adds 8 to the size. On 32-bit a size near 2^32 would wrap.
  Only C# calls it.
- LuaJIT int64 `__mod` uses C remainder (`-7 % 3 == -1`), Lua uses floor
  modulo (`2`). Not run, and not checked against `docs/MIGRATING.md`.
- `describe_error` runs a script's `__tostring` with the 16 KB error reserve
  available. A script could use the reserve to go slightly over the memory
  limit. Not measured.
- The iterator handle of `XLUA_H_NEXT` could leak if the first step raised.
  I found no way to make it raise.

## Looked at and found sound

Run:

- Memory-limit sweep (`sweep` scratch program, limit = current use + 0..40000
  bytes in steps of 24) over: chunks with many result kinds, deep error
  tracebacks, stack overflow, host functions that return, fail, yield, raise
  argument errors and call back into Lua, `require` (good, failing, missing
  modules), the buffer library, `load`, patterns, `string.format`, error
  values with a raising `__tostring`, `table.concat`/`unpack`; coroutine
  start, resume and close with a raising `__close`; the handle operations
  (new table, set, next, key, new environment, new buffer); registration;
  instruction limit together with a tight memory limit. After every step the
  stack top was 0 and a sanity chunk ran. No sanitizer or API-check report on
  san55 and san55-32. (The sweep checks for crashes and stack balance; bugs
  1, 3 and 4 came from separate, targeted checks.)
- The repository's `Test/Native/core_smoke.c` on san55-32:
  `XLUA_CORE_SMOKE_PASS: 147 cases, 13 modules`.
- Bridge state with an instruction limit (scratch host): a loop inside a
  coroutine inside `pcall` is stopped; a C# style callback on the main thread
  from a coroutine; the `xlua.sethook` profiler with coroutines and with a
  profiler that raises. san55, san55-32; without limits on san53.
- `xlua_gc` with negative, huge and invalid arguments: no UBSan report
  (san55, san53, san55-32).
- `xlua_memory_snapshot` called 50,000 times from inside a running script:
  no sanitizer report and the collector state comes back (but see bug 6).
- `debug.sethook()` in a bridge state removes the limits. This is documented
  as by design (`docs/research/crash-inventory.md`, about line 1185), so it is
  not reported. `xlua.sethook` set and cleared in a loop keeps the limit.

By reading only:

- Struct pack/unpack and the field accessors in `xlua.c`: offsets and sizes
  are checked before each access.
- The buffer library: bounds, overlapping copy, 32-bit size conversions (the
  two `-Wconversion` warnings at `xlua_core_buffer.c:130,141` are after range
  checks).
- `i64lib.c`: arithmetic wraps through unsigned, shifts are range-checked,
  division by zero and `INT64_MIN / -1` are handled.
- The limit accounting (`core_hook`, arming, giving back unused slices,
  `xlua_core_switch`), the trampoline's stack use, the table and pattern
  budget patches.
- `memory_leak_checker.c` (snapshot walk): stack use is balanced, the walk is
  protected, and allocation failures set a flag instead of raising.

## Not run

- LuaJIT: a sanitized library was built, but no test was run against it.
- Lua 5.3.6: only the bridge scripts above. Limits are not available there
  (by design), so the limit checks do not apply.
- The `minimal` and `core` presets, `XLUA_BYTECODE_ONLY`,
  `XLUA_TRUSTED_BYTECODE`, `XLUA_HARDEN`.
- The managed suites (`run_managed.py`), `sanitize.sh`,
  `native_regression.py`, `core_regression.py`, `check_exports.py`, and the
  fuzzers under `Test/Fuzz`.
- Windows, macOS, ARM, Android, WebGL. 32-bit was x86 on Linux only.
- `xlua_chunkc.c` was not reviewed. The other research notes listed in the
  task were only skimmed (`crash-inventory.md` summary, `32-bit-targets.md`,
  parts of `MIGRATING.md` and `core-luascript.md`), so an overlap with an
  already known item is possible, though a search of `docs/` for the six
  bugs found nothing.
- Bugs 1, 3, 4, 5 and 6 were not run on 32-bit (bug 2 was).
