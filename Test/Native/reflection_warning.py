#!/usr/bin/env python3
"""The line that development builds and the Editor write for the first type without generated bindings.

    python3 Test/Native/reflection_warning.py --plugin BUILD/libxlua.so --output DIR

Compiles Test/Native/ReflectionWarning.cs and xLua (General/vs2013/XLua.Mini.csproj) with mcs and the define
XLUA_TEST_REFLECTION_WARNING, which stands for an IL2CPP development build, and once without it. This cannot
show Unity's part: the scripting backend that the Editor reads, and the Console.
"""
import argparse
import os
from pathlib import Path
import shutil

from beginner_errors import REPO, checked, run, sources

QUIET = ["MeantByAssembly", "Meant", "Outer.Inner", "Kind"]
LINE = "Warning: xLua: %s has no generated bindings. "

p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--plugin", type=Path, required=True)
p.add_argument("--output", type=Path, required=True)
p.add_argument("--compiler", default="mcs")
p.add_argument("--mono", default="mono")
p.add_argument("--timeout", type=int, default=300)
a = p.parse_args()
a.output.mkdir(parents=True, exist_ok=True)
shutil.copy(a.plugin, a.output)


def program(name, defines):
    files = [s for s in sources() if s.name != "BeginnerErrors.cs"] + [REPO / "Test/Native/ReflectionWarning.cs"]
    exe = a.output.resolve() / name
    checked([a.compiler, "-unsafe", "-define:" + ";".join(["XLUA_GENERAL"] + defines), "-out:" + str(exe)] + files, a.timeout)
    return exe


def warnings(exe, names):
    """(the type being used, the line) for each line about reflection."""
    code, out = run([a.mono, exe] + names, a.timeout, cwd=str(a.output), env=dict(os.environ, LD_LIBRARY_PATH=str(a.output.resolve())))
    if code or not out.rstrip().endswith("DONE"):
        raise SystemExit("failed (%d)\n%s" % (code, out[-3000:]))
    found, name = [], None
    for line in out.splitlines():
        if line.startswith("USE "):
            name = line[4:]
        elif line.startswith("Warning: xLua: "):
            found.append((name, line))
    return found


test, plain = program("warning.exe", ["XLUA_TEST_REFLECTION_WARNING"]), program("plain.exe", [])
found = warnings(test, QUIET + ["Plain", "Second"])
assert len(found) == 1 and found[0][0] == "Plain" and found[0][1].startswith(LINE % "Plain") and "Add [LuaCallCSharp] to it" in found[0][1], found
found = warnings(test, ["Marked"])
assert len(found) == 1 and found[0][1].startswith(LINE % "Marked") and "source generator did not run" in found[0][1], found
assert warnings(plain, QUIET + ["Plain", "Marked"]) == []
print("REFLECTION_WARNING_PASS")
