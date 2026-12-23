#!/bin/bash
# Builds and runs the fuzzers of docs/research/2026-12-23-lifetime-hunt.md:
#   run.sh life LIBXLUA FROM TO [options]        Life.cs with Mono (mcs, mono)
#   run.sh luascript LIBXLUA FROM TO [options]   LuaScriptLife.cs with .NET (dotnet)
# FROM and TO are seeds. LIBXLUA may be an AddressSanitizer build (Test/Native/sanitize.sh);
# its runtime is then loaded first. For luascript the library needs XLUA_LUASCRIPT and
# XLUA_BUFFER. OUT is the build directory (default: a new temporary one).
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
repo=$(cd "$here/../../.." && pwd)
kind=$1 plugin=$(readlink -f "$2") from=$3 to=$4 options=${5:-}
out=${OUT:-$(mktemp -d)}
mkdir -p "$out"
if [ "$kind" = life ]; then
    grep -o 'Compile Include="[^"]*"' "$repo/General/vs2013/XLua.Mini.csproj" \
        | sed 's/^Compile Include="//; s/"$//; s|\\|/|g' | sed "s|^|$repo/General/vs2013/|" > "$out/sources"
    mcs -debug -unsafe -nowarn:67,108,162,219,414,649 -define:XLUA_GENERAL -define:XLUA_MEMORY_DIAGNOSTICS \
        -out:"$out/Life.exe" "$here/Life.cs" @"$out/sources"
    run=(mono --debug "$out/Life.exe" "$here/life.lua")
else
    sdk=$(dirname "$(readlink -f "$(command -v dotnet)")")
    refs=$(ls -d "$sdk"/packs/Microsoft.NETCore.App.Ref/*/ref/net* | sort -V | tail -1)
    tfm=$(basename "$refs")
    for r in "$refs"/*.dll; do echo "-r:$r"; done > "$out/refs"
    find "$repo/Assets/XLua/Core" -name '*.cs' -not -path '*/Editor/*' > "$out/sources"
    dotnet "$(ls "$sdk"/sdk/*/Roslyn/bincore/csc.dll | sort -V | tail -1)" -noconfig -nologo -nostdlib -unsafe \
        -langversion:9 -optimize -nowarn:162,1573,1574,1591,1998 "-define:XLUA_GENERAL;XLUA_LUASCRIPT;NET;NET6_0_OR_GREATER" \
        -out:"$out/LuaScriptLife.dll" @"$out/refs" @"$out/sources" "$here/LuaScriptLife.cs"
    printf '{"runtimeOptions":{"tfm":"%s","framework":{"name":"Microsoft.NETCore.App","version":"%s.0"}}}\n' \
        "$tfm" "${tfm#net}" > "$out/LuaScriptLife.runtimeconfig.json"
    run=(dotnet "$out/LuaScriptLife.dll")
fi
cp "$plugin" "$out/libxlua.so"
preload=
if [ "$(nm -D "$plugin" | grep -c __asan_init)" != 0 ]; then
    # The runtime of the compiler that built the library: only Clang's defines __asan_init's Clang names.
    if ldd "$plugin" | grep -q libasan; then
        preload=$(gcc -print-file-name=libasan.so)
    else
        preload=$(clang -print-file-name=libclang_rt.asan-x86_64.so)
    fi
    export ASAN_OPTIONS=detect_leaks=0:handle_segv=0:allow_user_segv_handler=1:abort_on_error=1:detect_stack_use_after_return=0
    export UBSAN_OPTIONS=print_stacktrace=1:halt_on_error=1
fi
LD_LIBRARY_PATH="$out" LD_PRELOAD="$preload" "${run[@]}" "$from" "$to" "$options"
