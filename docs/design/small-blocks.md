# A pool for Lua's small blocks

Status: a proposal, not decided. The numbers are in
[research/2026-12-25-small-blocks.md](../research/2026-12-25-small-blocks.md): with
Android's allocator on x64 a new vector or table takes a half to a quarter of the time,
and the mixed line 244 ns in place of 577. A phone has to confirm it first.

## What it is

Each Lua state (5.3 to 5.5) gets an arena: chunks of 1 MB of address space, in pages of
16 KB, each page for one size of 16 to 128 bytes. A block finds its page by its address. One
thread uses a state at a time, so there is no lock. Larger blocks go to `realloc` as now.
LuaJIT has an allocator of its own and stays as it is.

- **Where:** `luaL_newstate` stays Lua's. The bridge gets `xlua_newstate`, which calls
  `lua_newstate` with the arena, and `LuaEnv` uses it. So no patch in the vendored Lua.
  The bridge version goes up.
- **The end:** Lua frees the state itself last, and that block is a large one. When the
  count of large blocks reaches zero, the arena gives its chunks back.

## After a peak

Empty pages wait, as many as are in use and 16 more, and serve any size. The others go back
to the system at once (`madvise`, on Windows `VirtualFree` with `MEM_DECOMMIT`), and only
their addresses stay, 1 MB for each chunk, until the state closes. 32-bit players have
fewer addresses, so there a chunk should be 256 KB. A page with one living block stays
whole, as with every allocator.

## MemoryLimit and the statistics

Nothing changes in what they count. `xlua_core_alloc` counts the bytes that Lua asks for,
before it asks for the block, and the arena takes only the place of its `realloc` and `free`.
Refusals, the overdraft and `MemoryPeak` stay. As today, the count is not what the
process holds. One number would be new and useful: the memory of the arena's pages
(`MemoryReserved`).

## What LuaScript needs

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
- WebGL and consoles: chunks from `malloc`, never given back; or no arena there.
- Sanitizer and fuzz builds must go without it, or they no longer see a use after free.
- A CMake option, `XLUA_SMALL_BLOCKS`. Who needs it off: whoever hunts a memory fault, and
  a platform without the calls above.

## Before a decision

1. Measure on an Android phone and an iPhone, malloc against the arena.
2. The owner decides on the default, and on `LuaScript`.
3. Then the code: about 200 lines of C with its tests: every size, a refused chunk, close,
   two states on two threads, the soak test, coverage at 100%.
