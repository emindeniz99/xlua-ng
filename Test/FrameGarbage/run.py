#!/usr/bin/env python3
"""Runs the program of README.md, one process after another, and prints a table.

    run.py --build NAME=IL2CPP_OUTPUT [--build ...] [--lib NAME=libxlua.so ...] --ballast game.lua COMMAND [COMMAND ...]
           [--rounds 1] [--cpu N] [--dir FOLDER_OF_SCRIPTS]

A COMMAND is one FRAME_ARGS, quoted, such as "times normal default 10000 1 0". In each round every command runs once for
each build and library, and the round starts with another one, because the machine changes its speed. Each number is the
median of the rounds; behind the time columns stand the smallest and the largest.
"""
import argparse, collections, os, statistics, subprocess
from pathlib import Path

here = Path(__file__).resolve().parent
p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--build", action="append", required=True, metavar="NAME=DIR")
p.add_argument("--lib", action="append", default=[], metavar="NAME=FILE", help="a libxlua.so to run with instead of the one of the build; more libraries, such as jemalloc, after a colon")
p.add_argument("--ballast", type=Path)
p.add_argument("--dir", type=Path, default=here)
p.add_argument("--rounds", type=int, default=1)
p.add_argument("--cpu")
p.add_argument("command", nargs="+")
a = p.parse_args()


def run(build, lib, command):
    folder = Path(build).resolve() / "build"
    env = dict(os.environ, FRAME_DIR=str(a.dir), FRAME_ARGS=command, LD_LIBRARY_PATH=str(folder))
    # glibc merges all small freed blocks at once now and then: 7 to 13 ms after a collection of Lua. Phones have other allocators.
    env.setdefault("GLIBC_TUNABLES", "glibc.malloc.mxfast=0")
    if a.ballast:
        env["FRAME_BALLAST"] = str(a.ballast.resolve())
    if lib:
        env["LD_PRELOAD"] = ":".join(str(Path(x).resolve()) for x in lib.split(":"))
    out = subprocess.run((["taskset", "-c", a.cpu] if a.cpu else []) + ["./app", str(here.parent / "UnitTest/StreamingAssets"), "/tmp"],
                         cwd=folder, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=600).stdout
    if "XLUA_HOST_DONE" not in out:
        raise SystemExit("%s %s: %s\n%s" % (build, lib, command, out[-3000:]))
    return [line.split("\t")[1:] for line in out.splitlines() if line.startswith("ROW\t")]


def number(x):
    try:
        return float(x)
    except ValueError:
        return None


jobs = [(b, l, c) for c in a.command for b in a.build for l in (a.lib or [""])]
rows = collections.defaultdict(list)
for i in range(a.rounds):
    k = i * max(1, len(jobs) // a.rounds) % len(jobs)
    for b, l, c in jobs[k:] + jobs[:k]:
        for n, row in enumerate(run(b.split("=", 1)[1], l.split("=", 1)[-1], c)):
            rows[jobs.index((b, l, c)), n].append(row)
for (j, n), got in sorted(rows.items()):
    b, l, c = jobs[j]
    cells = []
    for column in zip(*got):
        v = [number(x) for x in column]
        if None in v or len(set(v)) == 1:
            cells.append(column[0])
        else:
            cells.append("%g (%g-%g)" % (statistics.median(v), min(v), max(v)))
    print("\t".join(x for x in [b.split("=")[0], l.split("=")[0]] if x), *cells, sep="\t")
