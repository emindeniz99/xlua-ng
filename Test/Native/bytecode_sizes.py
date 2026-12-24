#!/usr/bin/env python3
"""bytecode_sizes.py --output DIR [--cc gcc] FILE.lua...: Lua 5.5.1 makes the same bytecode with 32 and 64 bits.

Assets/XLua/Doc/Bytecode.md promises that one file serves both. Builds the vendored Lua twice (-m32 needs
gcc-multilib), compiles every file with both, compares the bytes, with and without debug information, and loads each
one's files with the other. The last file named also runs in both, from the other's bytecode.
"""
import argparse
from pathlib import Path
import subprocess
import sys

SRC = Path(__file__).resolve().parents[2] / "build/lua-5.5.1/src"
C = r"""
#include <stdio.h>
#include <string.h>
#include "lua.h"
#include "lauxlib.h"
#include "lualib.h"
static int write(lua_State *L, const void *p, size_t n, void *f) { (void)L; return n && fwrite(p, 1, n, (FILE *)f) != n; }
int main(int argc, char **argv) {  /* dump FILE OUT STRIP | load FILE | run FILE */
	lua_State *L = luaL_newstate();
	luaL_openlibs(L);
	if (luaL_loadfile(L, argv[2]) != LUA_OK) { puts(lua_tostring(L, -1)); return 1; }
	if (!strcmp(argv[1], "dump")) {
		FILE *f = fopen(argv[3], "wb");
		int failed = f == NULL || lua_dump(L, write, f, argv[4][0] == '1');
		return fclose(f) || failed;
	}
	if (!strcmp(argv[1], "run") && lua_pcall(L, 0, 0, 0) != LUA_OK) { puts(lua_tostring(L, -1)); return 1; }
	return (void)argc, 0;
}
"""
p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--output", type=Path, required=True)
p.add_argument("--cc", default="gcc")
p.add_argument("files", nargs="+", type=Path)
a = p.parse_args()
a.output.mkdir(parents=True, exist_ok=True)
a.output = a.output.resolve()  # it runs programs from there
(a.output / "main.c").write_text(C)


def run(*cmd):
    done = subprocess.run([str(c) for c in cmd], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=300)
    if done.returncode:
        sys.exit("%s\n%s" % (" ".join(str(c) for c in cmd[:3]), done.stdout[-2000:]))
    return done.stdout


sources = [f for f in SRC.glob("*.c") if f.name not in ("lua.c", "luac.c", "onelua.c")]
lua = {}
for bits in 32, 64:
    lua[bits] = a.output / ("lua%d" % bits)
    run(a.cc, "-m%d" % bits, "-O1", "-w", "-I", SRC, "-o", lua[bits], a.output / "main.c", *sources, "-lm")
size = 0
for file in a.files:
    for strip in "0", "1":
        out = {bits: a.output / ("%d.luac" % bits) for bits in lua}
        for bits in lua:
            run(lua[bits], "dump", file, out[bits], strip)
        if out[32].read_bytes() != out[64].read_bytes():
            sys.exit("%s: other bytes with 32 bits than with 64" % file)
        size += out[64].stat().st_size
        for bits in lua:
            run(lua[bits], "run" if file == a.files[-1] else "load", out[96 - bits])
print("XLUA_BYTECODE_SIZES_PASS: %d files, %d bytes of bytecode, the same with 32 and 64 bits" % (len(a.files), size))
