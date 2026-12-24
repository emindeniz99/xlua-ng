#!/usr/bin/env python3
"""The samples that decide whether xlua.c or C# calculates Unity's vectors.

    python3 Test/Native/struct_maths_samples.py --plugin PATH/libxlua.so --output DIR

At the first use of an operation xlua.c compares its result for a few samples with
C#'s, and leaves the operation to C# when a bit differs. A C# compiled with fused
multiplications and additions (-ffp-contract=fast) differs rarely, so the samples were
searched for. StructMaths/samples.c puts C functions in the place of C#'s:

- Unity's formulas compiled without fusing: xlua.c must take every operation;
- the same compiled with -ffp-contract=fast, by each compiler that is here: it must
  refuse every operation whose result differs for any of a million numbers;
- a model in which every set of products is fused in turn: it must refuse each.

On Linux and macOS. On x64 the second needs a CPU with FMA; without one it is an error,
unless --no-fma says so.
"""
import argparse
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys

HERE = Path(__file__).resolve().parent / "StructMaths"
p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--plugin", type=Path, required=True)
p.add_argument("--output", type=Path, required=True)
p.add_argument("--compiler", action="append", help="default: gcc and clang, those that are here")
p.add_argument("--no-fma", action="store_true", help="this CPU has no FMA: only the plain formulas and the model")
a = p.parse_args()
a.output.mkdir(parents=True, exist_ok=True)
plugin = a.plugin.resolve()
compilers = a.compiler or [c for c in ("gcc", "clang") if shutil.which(c)]
if not compilers:
    sys.exit("no C compiler")
fast = ["-ffp-contract=fast"] + (["-mfma"] if platform.machine() in ("x86_64", "AMD64") else [])
runs = 0
for compiler in compilers:
    for kind, flags in [("plain", ["-ffp-contract=off"])] + ([] if a.no_fma else [("fused", fast)]):
        # GCC fuses nothing at -O1. Without vectors both compilers fuse in all 19 operations; with them, those they choose.
        for level, vectors in [("-O2", True)] if kind == "plain" else [("-O2", False), ("-O2", True), ("-O3", True)]:
            name = a.output.resolve() / ("samples-%s-%s%s%s" % (Path(compiler).name, kind, level, "" if vectors else "-novectors"))
            base = [compiler, "-std=c11", "-D_GNU_SOURCE", "-Wall", "-Wextra"]
            subprocess.run(base + [level] + ([] if vectors else ["-fno-tree-vectorize", "-fno-tree-slp-vectorize"]) + flags + ["-c", str(HERE / "formulas.c"), "-o", str(name) + ".o"], check=True, timeout=120)
            subprocess.run(base + ["-O2", "-ffp-contract=off", str(HERE / "samples.c"), str(name) + ".o", str(plugin), "-Wl,-rpath," + str(plugin.parent),
                                   "-o", str(name), "-lm", "-ldl"], check=True, timeout=120)
            print("+ " + name.name, flush=True)
            r = subprocess.run([str(name), kind] + ([] if vectors and kind == "fused" else ["0" if kind == "plain" else "19"]), timeout=300, env=dict(os.environ, LD_LIBRARY_PATH=str(plugin.parent)))
            if r.returncode:
                sys.exit("STRUCT_MATHS_SAMPLES_FAIL: %s, exit code %d" % (name.name, r.returncode))
            runs += 1
print("STRUCT_MATHS_SAMPLES_PASS: %d programs" % runs)
