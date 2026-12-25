# A pool for Lua's small blocks

Status: the CMake option `XLUA_SMALL_BLOCKS`. **On by default for Android with Lua 5.4 and
5.5** (`legacy` and `minimal`) since 2026-12-25, after a phone had measured it; off everywhere else.
`XLUA_SMALL_BLOCKS=OFF`, with `-D` or in the environment of the build scripts, turns it off. The
numbers are in [research/2026-12-25-small-blocks.md](../research/2026-12-25-small-blocks.md): on a
Moto G Play with Android 14 the nine game programs take 0.846 of the time, and the library grows
by 3 KB (2 KB on 32 bits).

## What it is

The state of a `LuaEnv` (Lua 5.4 and 5.5) gets an arena: chunks of 1 MB of address space, in pages of
16 KB, each page for one size of 16 to 128 bytes. A block finds its page by its address. One
thread uses a state at a time, so there is no lock. Larger blocks go to `realloc` as now.
LuaJIT has an allocator of its own and stays as it is.

- **Where:** `build/xlua_small_blocks.c`. With the option, `lauxlib.c` is compiled with
  `lua_newstate` renamed, so `luaL_newstate` gets the arena without a patch in Lua, a new
  export or a change in C#.
- **Not Lua 5.3:** it relies on shrinking a block never failing, and a block that shrinks to
  128 bytes needs a new place in the pool. CMake refuses the option there.
- **The end:** Lua frees the state itself last, and that block is a large one. When the
  count of large blocks reaches zero, the arena gives its chunks back.

## After a peak

Empty pages wait, as many as are in use and 16 more, and serve any size. The others go back
to the system at once (`madvise`, on Windows `MEM_RESET`), and only their addresses stay,
1 MB for each chunk, 256 KB on 32 bits, until the state closes. On Windows they still count
as committed. A page with one living block stays
whole, as with every allocator.

So each `LuaEnv` that once had a peak can keep up to 256 KB of empty pages, and on 32 bits the address space of
its peak. Android's own allocator keeps the addresses too, even after the state is closed; the pool gives them
back then ([measured](../research/2026-12-25-small-blocks.md#on-android)).

## MemoryLimit and the statistics

The option leaves them alone: a state with limits (`LuaEnv` with `LuaOptions`, `LuaScript`)
keeps `xlua_core_alloc` and malloc. If it gets the pool, nothing changes in what they
count. `xlua_core_alloc` counts the bytes that Lua asks for,
before it asks for the block, and the arena takes only the place of its `realloc` and `free`.
Refusals, the overdraft and `MemoryPeak` stay. As today, the count is not what the
process holds. What the pool holds has its own numbers, `xlua.small_blocks()` in Lua: the
bytes of its pages, and those of the blocks that live in them.

## What LuaScript would need

- Its states have the limits' record as the allocator's argument, so the arena goes into
  that record. Each state keeps its own, and one script cannot take another's pages.
- `xlua_core_free_frame` frees a call frame under the watchdog's lock, since the watchdog
  may be reading it. The arena writes into a freed block and may give its page back, so
  that free has to stay inside the lock, as `free` does now.
- **Security.** Scudo finds some double frees and overruns of a block, and memory tagging
  finds more. A pool hides Lua's small blocks from both. For scripts that a game does not
  trust, `LuaScript` should keep the system's allocator, unless the owner decides otherwise.

## Platforms and builds

- Android, iOS, macOS, Linux: `mmap` and `madvise`. Windows: `VirtualAlloc`.
- WebGL and consoles are refused by CMake until someone needs them.
- With the address, memory and thread sanitizers the option has no effect, or they would no
  longer see a use after free.
- Who needs it off: whoever hunts a memory fault with Scudo, GWP-ASan, memory tagging or a heap profiler,
  which see only the pool's pages and not the blocks in them, and a platform without the calls above.
- The Android source plugin, which Unity compiles, does not go through CMake and has no pool.

## Where it is off, and what is missing

1. **iOS**: an iPhone has to measure it ([PHONE.md](../../Test/MobileSmoke/PHONE.md), step 4).
2. **Windows**: its code has not run.
3. **macOS and Linux**: the Editor's libraries. Nobody needs it there.
