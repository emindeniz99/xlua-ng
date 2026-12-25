"""Lua's small blocks from malloc and from two pools, with three allocators of the system.

    python3 docs/research/small-blocks/run.py DIR

Linux x64 with GCC, libjemalloc2 and Clang's runtime libraries (Scudo, the allocator of
Android 11 and later). Compiles bench.c with the repository's Lua 5.5.1 into DIR.
"""
import glob
import os
from pathlib import Path
import subprocess
import sys

here = Path(__file__).resolve().parent
lua = here.parents[2] / "build/lua-5.5.1/src"
program = Path(sys.argv[1]).resolve() / "bench"
sources = [f for f in sorted(lua.glob("*.c")) if f.name not in ("lua.c", "luac.c", "onelua.c", "ltests.c")]
subprocess.run(["gcc", "-O3", "-DNDEBUG", "-DLUA_USE_POSIX", "-I%s" % lua, here / "bench.c", *sources, "-o", program, "-lm", "-ldl"], check=True)
SYSTEM = {"glibc": "", "scudo": (sorted(glob.glob("/usr/lib/llvm-*/lib/clang/*/lib/linux/libclang_rt.scudo_standalone-x86_64.so")) or [None])[-1],
          "jemalloc": (glob.glob("/usr/lib/x86_64-linux-gnu/libjemalloc.so.2") or [None])[0]}
SYSTEM = {name: library for name, library in SYSTEM.items() if library is not None}
KINDS = ["malloc", "simple", "arena"]


def bench(library, *arguments, **settings):
    return subprocess.run([program, *arguments], env=dict(os.environ, LD_PRELOAD=library, **settings), check=True,
                          stdout=subprocess.PIPE, text=True, timeout=300).stdout


def table(unit, form, *arguments):
    times = {}
    for _ in range(5):
        for name, library in SYSTEM.items():
            for kind in KINDS:
                for line in bench(library, kind, *arguments).splitlines():
                    row, time = line.split("|")
                    times.setdefault(row, {}).setdefault((name, kind), []).append(float(time))
    print("%-24s" % unit + "".join("%27s" % name for name in SYSTEM) + "\n" + " " * 24 + "".join("%9s" % kind for kind in KINDS) * len(SYSTEM))
    for row, found in times.items():
        print("%-24s" % row + "".join(form % min(found[name, kind]) for name in SYSTEM for kind in KINDS))


table("us", "%9.2f", str(here.parents[2] / "Test/MobileSmoke/games.lua"))
if "--programs" in sys.argv:
    sys.exit()
table("ns", "%9.0f")
for what in ("all", "most"):
    for name, library in SYSTEM.items():
        for kind in KINDS:
            print("MB, %s go, %s, %s: %s" % (what, name, kind, bench(library, kind, what, MALLOC_CONF="dirty_decay_ms:0,muzzy_decay_ms:0").strip()))
