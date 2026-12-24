#!/bin/bash
# Compile one fixture with the xLua source generator and run it.
#
#   XLUA_REPO=<checkout> XLUA_PLUGIN=<path to libxlua.so> XLUA_WORK=<scratch dir> \
#     repro/run.sh <mode> <langversion> <fixture.cs> [extra csc arguments]
#
#   mode         plain   generator attached
#                gcm     generator attached, GEN_CODE_MINIMIZE (runtime and fixture)
#                refl    no generator (emitted or reflection wrappers; the comparison)
#   langversion  9, 12, 13, latest, preview ...
#
# Needs the .NET SDK of mise.toml (`mise which dotnet` in the checkout, else dotnet on PATH)
# and python3. The runtime is compiled from General/vs2013/XLua.Mini.csproj's source list with
# XLUA_GENERAL for net10.0, the generator is built with Tools/build_source_generator.py.
# If <fixture>.lib.cs exists it is compiled first as a library (with the generator, same mode)
# and referenced. Nothing is written into the checkout. COMPILE_ONLY=1 skips the run.
set -u
mode=$1; lv=$2; fixture=$3; shift 3
here=$(cd "$(dirname "$0")" && pwd)
repo=$(cd "${XLUA_REPO:?set XLUA_REPO to the checkout}" && pwd)
work=${XLUA_WORK:?set XLUA_WORK to a scratch directory}; mkdir -p "$work"; work=$(cd "$work" && pwd)
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dn=$(cd "$repo" && mise which dotnet 2>/dev/null || command -v dotnet)
export DOTNET_ROOT=$(dirname "$dn")
csc=$(ls "$DOTNET_ROOT"/sdk/*/Roslyn/bincore/csc.dll | tail -1)
refs=$(for f in "$DOTNET_ROOT"/packs/Microsoft.NETCore.App.Ref/*/ref/net*/*.dll; do printf -- '-r:%s\n' "$f"; done)
an="$work/sg/bin/XLua.SourceGenerator/XLua.SourceGenerator.dll"
[ -f "$an" ] || (cd "$repo" && timeout 900 python3 Tools/build_source_generator.py --output "$work/sg" >/dev/null) || exit 2
lib=plain; def=""; [ "$mode" = gcm ] && lib=gcm && def=";GEN_CODE_MINIMIZE"
rt="$work/$lib"; mkdir -p "$rt"
if [ ! -f "$rt/XLua.Mini.dll" ]; then
  srcs=$(cd "$repo/General/vs2013" && python3 -c "
import re,os
for m in re.findall(r'Compile Include=\"([^\"]+)\"', open('XLua.Mini.csproj').read()):
    print(os.path.normpath(os.path.join(os.getcwd(), m.replace(chr(92),'/'))))")
  timeout 600 "$dn" "$csc" -nologo -noconfig -unsafe -target:library -langversion:latest -nowarn:0108,0114,0162,0168,0169,0219,0414,0618,0649,0659,0660,0661,0672,1717,8981,SYSLIB0050,SYSLIB0051 \
    -define:"XLUA_GENERAL;NET5_0_OR_GREATER;NETCOREAPP;NET$def" -out:"$rt/XLua.Mini.dll" $refs $srcs | grep -v warning
  cp "${XLUA_PLUGIN:?set XLUA_PLUGIN to libxlua.so}" "$rt/"
fi
name=$(basename "$fixture" .cs); out="$rt/$name-$mode-$lv"
use=""; [ "$mode" != refl ] && use="-analyzer:$an"
common="-nologo -noconfig -unsafe -langversion:$lv -nowarn:0108,0114,0162,0168,0169,0414,0618,0649,0067,8981,8632,1701,1702"
libref=""
if [ -f "${fixture%.cs}.lib.cs" ]; then
  timeout 300 "$dn" "$csc" $common -target:library -define:"XLUA_GENERAL$def" $use -out:"$rt/$name.lib.dll" $refs -r:"$rt/XLua.Mini.dll" "${fixture%.cs}.lib.cs" 2>&1 | sed "s#$work/##g; s#$repo/##g" || exit 1
  libref="-r:$rt/$name.lib.dll"
fi
rm -rf "$out.gen"; mkdir -p "$out.gen"; [ -n "$use" ] && use="$use -generatedfilesout:$out.gen"
timeout 300 "$dn" "$csc" $common -define:"XLUA_GENERAL$def" $use -out:"$out.dll" $refs -r:"$rt/XLua.Mini.dll" $libref "$@" "$here/host.cs" "$fixture" 2>&1 | sed "s#$work/##g; s#$repo/##g; s#$here/##g" | cut -c1-600
[ "${PIPESTATUS[0]}" != 0 ] && echo "COMPILE FAILED" && exit 1
[ -n "${COMPILE_ONLY:-}" ] && echo "COMPILED" && exit 0
echo '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"},"configProperties":{"System.Globalization.Invariant":true}}}' > "$out.runtimeconfig.json"
cd "$rt" && timeout -s KILL 60 "$dn" "$out.dll" 2>&1 | head -60 | cut -c1-400
echo "exit=${PIPESTATUS[0]}"
