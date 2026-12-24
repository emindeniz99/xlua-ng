# Unity's incremental collector: no missing write barrier

2026-12-24, branch `test/incremental-gc`, from `batch/2026-12-24-h`. Unity
2021.3.45f2, 2022.3.62f3 and 6000.0.85f1, their own linker, il2cpp and
libil2cpp, Linux x64, Lua 5.5.1, no engine. Marks: [C] a run here or read in
the code, [U] not confirmed.

## How a missing barrier is found

Unity's projects have "Use incremental GC" on. The collector then marks in small steps while the program runs, and most collections look only at what
was written since the last one. il2cpp puts a call after each store of a reference, the write barrier. Where one is missing, the collector can free an
object that is in use: a crash or a wrong value, much later, and rarely.

`Test/UnityMatrix/Il2cppLinux/GcCheck.cpp` is linked into the program and gets its barriers and allocations:

- It starts the collector and moves it on at random allocations, with a time limit of 0, so that nearly every collection is split.
- At the end of every mark phase, with all threads stopped, it searches the heap: what a live object refers to must be marked, and each reference
  must be one that a barrier has seen in this place. The second check needs no luck. The collector only knows pages, so a barrier next to
  the missing one hides the fault from it, and from a test that waits for a crash.
- `IL2CPP_ENABLE_STRICT_WRITE_BARRIERS`, a switch of libil2cpp, gives each reference in a copied struct a barrier of its own. libil2cpp has a check of its
  own too (`IL2CPP_ENABLE_WRITE_BARRIER_VALIDATION`), which never frees memory and searches once at the end: too much memory for a whole suite [C].

## Running it

One command runs the suite, every `LuaScript` type and the soak, and ends with 0
when all is well. It needs Unity's files, so CI cannot run it. Run it after a
change to how the runtime stores references, and before a release:

```sh
Test/UnityMatrix/gc_check.sh <Editor/Data> 6000.0.85f1 build/libxlua.so /tmp/gc
```

**It proves** that no reference that it inspected lacked its barrier, and that the
collector lost nothing that the programs still used. **It cannot show** a store
that is overwritten before the next search, code that the programs do not run,
and what is under "Not covered".

## Result

No missing barrier among the references it inspected [C]. Low stripping, except where it says High:

| Program | Unity | Passed | Collections, of them split | Barriers, of them while marking | References searched |
|---|---|---|---|---|---|
| General suite, both modes | 2021.3 | 579 of 579 | 2,921, 1,755 | 9,817,504, 1,796,047 | 285,143,622 |
| General suite, both modes | 2022.3 | 579 of 579 | 3,035, 1,867 | 9,772,149, 1,669,555 | 268,331,230 |
| General suite, both modes | 6000.0 | 579 of 579 | 3,019, 1,853 | 9,942,343, 1,297,692 | 269,170,388 |
| Every `LuaScript` type, High | 6000.0 | 27 of 27 | 8, 8 | 10,395, 3,657 | 5,528 |
| Five examples, High | 2022.3 | 5 of 5 | 20, 12 | 49,194, 18,887 | 101,625 |
| Five examples, High | 6000.0 | 5 of 5 | 24, 16 | 50,385, 10,062 | 117,539 |
| Soak with `LuaScript`, 100,000 frames | 2021.3 | flat | 2,245, 1,605 | 50,058,163, 10,609,171 | 96,810,523 |
| Soak with `LuaScript`, 100,000 frames | 6000.0 | flat | 2,247, 1,607 | 49,841,803, 10,317,076 | 75,237,287 |

Without generated bindings 508 of 579 tests pass, since IL2CPP cannot make
delegate types at run time; there is no missing barrier there either.

**Control:** 3 of 9.8 million barriers left out at random gave one finding, in
an array of delegates [C]. A slot that is overwritten before the next search
cannot show it. MoonSharp's note, from the same checker, has a control with one
store that never has its barrier.

## Where C# and pointers meet

[C] Read in `Core` and `Src`: `fixed`, `Marshal.Copy` and `Buffer.MemoryCopy`
only move bytes, characters and `xlua_value`, which hold no C# references. A
`TypedReference` in `LuaScript` always points at a local variable. Lua keeps
C# objects by number in an array of the translator, or by `GCHandle`. The
collector does not move objects, so an address that `fixed` gave stays right.

## A test that was too strict

`CaseBridgeAfterDisposeThrows` failed once in 2022.3. It makes a delegate that
only a finalizer keeps, and expects `Dispose` to accept that. An old address on
a stack can keep the delegate's entry, and then `Dispose` is right to refuse. The
test makes another delegate then, ten times at most.

## Not covered

- ARM64. There the order of a store and its barrier matters between threads;
  x64 cannot show it.
- The engine: its own calls of the collector, and the references that it holds.
- Unity's Mono, whose incremental mode has barriers of its own [U].
- Hotfix, and the examples that need engine objects.
