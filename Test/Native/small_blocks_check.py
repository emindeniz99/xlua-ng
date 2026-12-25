#!/usr/bin/env python3
"""Tests build/xlua_small_blocks.c (CMake XLUA_SMALL_BLOCKS, docs/design/small-blocks.md).

    python3 Test/Native/small_blocks_check.py [--cc CC] [--sanitize LIST]

Compiles small_blocks.c with Lua 5.5.1 and 5.4.9 and runs it: random blocks beside a list of what each
holds, every request for memory refused in turn, nothing left after lua_close, 1,000 states open at once, and four threads with
states of their own. With --sanitize address (or thread) the states must use malloc. Linux.
"""
import argparse
import os
from pathlib import Path
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
p = argparse.ArgumentParser()
p.add_argument("--cc", default=os.environ.get("CC", "cc"))
p.add_argument("--sanitize", default="undefined", help="for -fsanitize=, or none")
a = p.parse_args()
failed = False
with tempfile.TemporaryDirectory() as tmp:
    for version in ["5.5.1", "5.4.9"]:
        src = ROOT / ("build/lua-%s/src" % version)
        conf = Path(tmp) / version
        conf.mkdir()
        if not (src / "luaconf.h").exists():  # 5.4's comes from a template, as CMake configures it
            (conf / "luaconf.h").write_text((src / "luaconf.h.in").read_text().replace("#cmakedefine LUA_IDSIZE\t@LUA_IDSIZE@", "#define LUA_IDSIZE 120"))
        program = conf / "test"
        flags = [] if a.sanitize == "none" else ["-fsanitize=" + a.sanitize, "-fno-sanitize-recover=all", "-Wno-unused-function"]  # with address, the pool's tests are left out
        subprocess.run([a.cc, "-std=gnu17", "-O2", "-g", "-Wall", "-Wextra", "-DLUA_USE_POSIX", *flags, "-I%s" % conf, "-I%s" % src,
                        ROOT / "Test/Native/small_blocks.c", *[f for f in sorted(src.glob("*.c")) if f.name not in ("lua.c", "luac.c", "onelua.c", "ltests.c")],
                        "-o", program, "-lm", "-lpthread"], check=True, timeout=300)
        r = subprocess.run([program], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=600)
        ok = r.returncode == 0 and r.stdout.endswith("ok\n") and ("plain malloc" in r.stdout) == any(s in a.sanitize for s in ("address", "thread"))
        failed = failed or not ok
        print(version, a.sanitize, "exit", r.returncode, r.stdout.strip()[-2000:])
print("SMALL_BLOCKS_FAIL" if failed else "SMALL_BLOCKS_PASS")
sys.exit(failed)
