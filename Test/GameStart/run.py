#!/usr/bin/env python3
"""What a game pays before its first frame of Lua, as IL2CPP code on Linux x64 without the engine.

    python3 Test/GameStart/run.py --work DIR --build NAME=IL2CPP_OUTPUT [--build ...] [--rounds 9] [--cpu N]

README.md says how to build. Every step runs in a process of its own, the builds in turn, each round
beginning with another one. The first build is copied and runs as "copy" too, so the table shows the noise.
Prints medians: microseconds, KB allocated (from processes with the collector off), KB kept on the managed
heap, KB more that malloc holds (Lua included), KB more of Lua's own heap, and later runs in microseconds.
"""
import argparse
import collections
import os
from pathlib import Path
import re
import shutil
import statistics
import subprocess

REPO = Path(__file__).resolve().parents[2]
STEPS = ["env", "types Marked", "types Plain", "load source", "load bytecode", "load stripped", "calls"]

p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--work", type=Path, required=True, help="the folder that inputs.py wrote")
p.add_argument("--build", action="append", required=True, metavar="NAME=DIR", help="an --output of il2cpp_linux.py")
p.add_argument("--rounds", type=int, default=9)
p.add_argument("--cpu", help="run on this core only (taskset)")
a = p.parse_args()
builds = {name: Path(path).resolve() / "build" for name, path in (b.split("=", 1) for b in a.build)}
first = next(iter(builds))
copy = a.work.resolve() / "copy"
shutil.rmtree(copy, ignore_errors=True)
shutil.copytree(builds[first], copy)
builds["copy of " + first] = copy
(a.work / "data").mkdir(exist_ok=True)


def run(folder, step, count):
    env = dict(os.environ, GAMESTART_DIR=str(a.work.resolve()), GAMESTART_STEP=step, GAMESTART_BYTES="1" if count else "0",
               LD_LIBRARY_PATH=str(folder))
    out = subprocess.run((["taskset", "-c", a.cpu] if a.cpu else [])
                         + ["./app", str(REPO / "Test/UnitTest/StreamingAssets"), str(a.work.resolve() / "data")],
                         cwd=folder, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=300).stdout
    if "XLUA_HOST_DONE" not in out:
        raise SystemExit("%s: %s\n%s" % (folder, step, out[-2000:]))
    for unit, us in re.findall(r"^XLUA_HOST_INITIALIZE \S*Generated\.(\w+?)_\w{8}\.\S+ (\d+) us", out, re.M):
        yield "register " + unit, [float(us), 0, 0, 0, 0, None]
    for line in out.splitlines():
        if line.startswith("STEP\t"):
            f = line.split("\t")
            yield f[1], [None if x == "-" else float(x) for x in f[2:]]


times, counts = collections.OrderedDict(), collections.defaultdict(list)
for i in range(a.rounds):
    turn = list(builds.items())
    turn = turn[i % len(turn):] + turn[:i % len(turn)]
    for step in STEPS:
        for name, folder in turn:
            for key, row in run(folder, step, False):
                times.setdefault(key, {}).setdefault(name, []).append(row)
for step in STEPS:
    for name, folder in builds.items():
        for _ in range(3):
            for key, row in run(folder, step, True):
                counts[key, name].append(row[1])
print("%-34s %-14s %9s %9s %9s %9s %9s %9s" % ("step", "build", "us", "alloc KB", "kept KB", "native KB", "Lua KB", "later us"))
for key, by in times.items():
    for name in builds:
        rows = by[name]
        m = [statistics.median(c) if None not in c else None for c in zip(*rows)]
        m[1] = statistics.median(counts[key, name])
        print("%-34s %-14s" % (key, name), " ".join("%9s" % ("-" if x is None else "%.1f" % x) for x in m))
