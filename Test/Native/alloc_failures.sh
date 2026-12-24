#!/bin/bash
# Builds Test/Native/alloc_failures.c with xLua's C files and one Lua runtime after
# another, with AddressSanitizer, UndefinedBehaviorSanitizer, Lua's API checks and its
# internal assertions, and runs it: a program that uses each fast path of xlua.c once,
# with every allocation failing in turn.
#
# Linux, GCC or Clang (CC, default cc). Usage: Test/Native/alloc_failures.sh <output dir>
# VERSIONS selects runtimes (default: 5.3.6 5.4.9 5.5.1 luajit). STRIDE=n fails only
# every n-th allocation (default 1: all, about 10 seconds for each runtime).
# LuaJIT is built with its API checks only: after a closure whose upvalue could not be
# allocated, its internal accounting is 8 bytes off, and its assertion says so at the
# end. Its own allocator does not use that number.
set -euo pipefail
repo="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
out="$(mkdir -p "${1:?usage: alloc_failures.sh <output dir>}" && cd "$1" && pwd)"
cc="${CC:-cc}"
export ASAN_OPTIONS="abort_on_error=1" UBSAN_OPTIONS="print_stacktrace=1:halt_on_error=1"
for version in ${VERSIONS:-5.3.6 5.4.9 5.5.1 luajit}; do
    obj="$out/$version"
    mkdir -p "$obj"
    flags=(-std=gnu17 -g -O1 -fno-omit-frame-pointer -fsanitize=address,undefined -fno-sanitize-recover=all
           -DLUA_USE_APICHECK -I"$obj")
    sources=("$repo"/build/{xlua,xlua_core,xlua_core_limits,i64lib}.c)
    libs=(-lm)
    if [[ "$version" == luajit ]]; then
        # Built in a copy to keep the source tree clean.
        if [[ ! -f "$obj/luajit/src/libluajit.a" ]]; then
            cp -a "$repo/build/luajit-2.1" "$obj/luajit"
            make -C "$obj/luajit" clean >/dev/null
            make -C "$obj/luajit" -j4 BUILDMODE=static XCFLAGS="-fPIC -DLUA_USE_APICHECK" >"$obj/luajit-make.log" 2>&1
        fi
        flags+=(-DUSING_LUAJIT -I"$obj/luajit/src")
        libs=("$obj/luajit/src/libluajit.a" -lm -ldl)
    else
        lua="$repo/build/lua-$version/src"
        test -d "$lua" || { echo "unknown Lua version $version" >&2; exit 2; }
        if [[ -f "$lua/luaconf.h.in" ]]; then
            sed 's/^#cmakedefine LUA_IDSIZE.*/#define LUA_IDSIZE 120/' "$lua/luaconf.h.in" >"$obj/luaconf.h"
        fi
        flags+=(-I"$lua")
        if [[ "$version" == 5.3.* ]]; then flags+=(-include assert.h "-Dlua_assert=assert"); else flags+=(-DLUAI_ASSERT); fi
        for file in "$lua"/*.c; do
            case "$(basename "$file")" in lua.c|luac.c) ;; *) sources+=("$file") ;; esac
        done
    fi
    rm -f "$obj"/*.o
    printf '%s\0' "${sources[@]}" | (cd "$obj" && xargs -0 -n 1 -P 4 "$cc" "${flags[@]}" -I"$repo/build" -c)
    "$cc" "${flags[@]}" -Wall -Wextra "$repo/Test/Native/alloc_failures.c" "$obj"/*.o "${libs[@]}" -o "$obj/alloc_failures"
    echo "Lua $version:"
    timeout 300 "$obj/alloc_failures" "${STRIDE:-1}"
done
