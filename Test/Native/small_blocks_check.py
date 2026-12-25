#!/usr/bin/env python3
"""Tests build/xlua_small_blocks.c (CMake XLUA_SMALL_BLOCKS, docs/design/small-blocks.md).

    python3 Test/Native/small_blocks_check.py [--cc CC] [--sanitize LIST]
    python3 Test/Native/small_blocks_check.py --cc clang --coverage
    python3 Test/Native/small_blocks_check.py --soak 10 --plugin BUILD/libxlua.so

Compiles small_blocks.c with Lua 5.5.1 and 5.4.9 and runs it: random blocks beside a list of what each
holds, every request for memory refused in turn, nothing left after lua_close, 1,000 states open at once, and four threads with
states of their own. With --sanitize address (or thread) the states must use malloc. --coverage
fails unless every branch of xlua_small_blocks.c ran (llvm-profdata, llvm-cov). Linux.

--soak runs the nine programs of Test/MobileSmoke/games.lua for that many minutes in one state
that stays and, over and over, in one that is opened and closed. It prints what the process holds
and fails when that grew by more than 2 MB after the first tenth. Any PUC Lua library will do.
"""
import argparse
import ctypes as C
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parents[2]
p = argparse.ArgumentParser()
p.add_argument("--cc", default=os.environ.get("CC", "cc"))
p.add_argument("--sanitize", default="undefined", help="for -fsanitize=, or none")
p.add_argument("--coverage", action="store_true")
p.add_argument("--soak", type=float, metavar="MINUTES")
p.add_argument("--plugin", type=Path)
a = p.parse_args()


def resident():
    return int(Path("/proc/self/statm").read_text().split()[1]) * os.sysconf("SC_PAGESIZE") / 1048576


def soak(minutes):
    lib = C.CDLL(str(a.plugin.resolve()))
    P = C.c_void_p
    lib.luaL_newstate.restype = P
    lib.lua_tolstring.restype = C.c_char_p
    lib.lua_tolstring.argtypes = [P, C.c_int, P]
    lib.luaL_loadstring.argtypes = [P, C.c_char_p]
    lib.lua_pcallk.argtypes = [P, C.c_int, C.c_int, C.c_int, C.c_ssize_t, P]
    lib.lua_settop.argtypes = [P, C.c_int]
    for f in (lib.luaL_openlibs, lib.luaopen_xlua, lib.lua_close):
        f.argtypes = [P]

    def run(state, code):
        if lib.luaL_loadstring(state, code) or lib.lua_pcallk(state, 0, 1, 0, 0, None):
            sys.exit("SOAK_FAIL: %s" % lib.lua_tolstring(state, -1, None).decode())
        text = lib.lua_tolstring(state, -1, None)
        lib.lua_settop(state, 0)
        return text

    def opened():
        state = lib.luaL_newstate()
        lib.luaL_openlibs(state)
        lib.luaopen_xlua(state)
        run(state, b"games = (function() " + (ROOT / "Test/MobileSmoke/games.lua").read_bytes() + b"\nend)()")
        return state

    # The counts of games.lua, with a peak of 20,000 tables every time.
    programs = b"""for name, n in pairs{game_entities = 40, game_vectors = 500, game_particles = 30, game_path = 2, game_events = 300,
        game_inventory = 30, game_results = 500, game_behaviour = 200, game_parse = 100} do games[name](n) end
        local peak = {} for i = 1, 20000 do peak[i] = {x = i, name = 'n' .. i} end"""
    pool = b"""collectgarbage() collectgarbage() local held, live if xlua.small_blocks then held, live = xlua.small_blocks() end
        return held and string.format('the pool of the state that stays holds %.2f MB for %.2f', held / 1048576, live / 1048576) or 'malloc'"""
    stays, start, states, samples, printed = opened(), time.monotonic(), 0, [], -1
    while time.monotonic() - start < minutes * 60:
        run(stays, programs)
        other = opened()
        run(other, programs)
        lib.lua_close(other)
        states += 1
        tenth = int((time.monotonic() - start) / (minutes * 6))
        if tenth > printed:
            printed = tenth
            text = run(stays, pool).decode()
            samples.append(resident())
            print("%5.1f min, %6d states: %.1f MB, %s" % ((time.monotonic() - start) / 60, states, samples[-1], text), flush=True)
    lib.lua_close(stays)
    end = resident()
    print("%d states in %.1f min: %.1f MB at the start, %.1f at the end, %.1f with every state closed" % (states, minutes, samples[0], samples[-1], end))
    return samples[-1] > samples[min(1, len(samples) - 1)] + 2


if a.soak:
    if not a.plugin:
        p.error("--soak needs --plugin")
    grew = soak(a.soak)
    print("SMALL_BLOCKS_SOAK_GROWS" if grew else "SMALL_BLOCKS_SOAK_FLAT")
    sys.exit(grew)
if a.coverage:
    a.sanitize = "none"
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
        if a.coverage:
            # Atomic: the threads of the test count at the same time, and a lost count made a branch look taken or not.
            flags = ["-fprofile-instr-generate", "-fcoverage-mapping", "-fprofile-update=atomic"]
        subprocess.run([a.cc, "-std=gnu17", "-O2", "-g", "-Wall", "-Wextra", "-DLUA_USE_POSIX", *flags, "-I%s" % conf, "-I%s" % src,
                        ROOT / "Test/Native/small_blocks.c", *[f for f in sorted(src.glob("*.c")) if f.name not in ("lua.c", "luac.c", "onelua.c", "ltests.c")],
                        "-o", program, "-lm", "-lpthread"], check=True, timeout=300)
        r = subprocess.run([program], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=600,
                           env=dict(os.environ, LLVM_PROFILE_FILE=str(conf / "raw")))
        ok = r.returncode == 0 and r.stdout.endswith("ok\n") and ("plain malloc" in r.stdout) == any(s in a.sanitize for s in ("address", "thread"))
        failed = failed or not ok
        print(version, a.sanitize, "exit", r.returncode, r.stdout.strip()[-2000:])
        if a.coverage and ok:
            subprocess.run([os.environ.get("LLVM_PROFDATA", "llvm-profdata"), "merge", conf / "raw", "-o", conf / "data"], check=True)
            with open(conf / "summary.json", "w") as f:
                subprocess.run([os.environ.get("LLVM_COV", "llvm-cov"), "export", "-summary-only", program, "-instr-profile=%s" % (conf / "data"),
                                ROOT / "build/xlua_small_blocks.c"], check=True, stdout=f)
            failed |= subprocess.run([sys.executable, ROOT / "Test/Native/coverage_gate.py", conf / "summary.json", version, "xlua_small_blocks.c=100"]).returncode != 0
print("SMALL_BLOCKS_FAIL" if failed else "SMALL_BLOCKS_PASS")
sys.exit(failed)
