#!/bin/bash
# The same random program on two builds of the plugin, logs compared.
#   FAST=<libxlua.so of the branch> API=<libxlua.so that takes the Lua API path> OUT=<scratch dir> \
#     part-3/run.sh <first seed> <last seed> <steps>
# FAST may be a sanitizer build (Test/Native/sanitize.sh leaves one per version): its ASan runtime
# is preloaded when ASAN=1. Linux, python3. Every run has a timeout.
here=$(cd "$(dirname "$0")" && pwd)
out=${OUT:?set OUT to a scratch directory}; mkdir -p "$out"
pre=""; [ -n "${ASAN:-}" ] && pre=$(cc -print-file-name=libasan.so)
export ASAN_OPTIONS="detect_leaks=0:abort_on_error=1" UBSAN_OPTIONS="print_stacktrace=1:halt_on_error=1"
bad=0
for s in $(seq "$1" "$2"); do
  LD_PRELOAD=$pre timeout 120 python3 "$here/drive.py" "${FAST:?}" "$here/${PROGRAM:-fuzz.lua}" "$s" "$3" "$out/fast-$s.txt" > /dev/null 2> "$out/fast-$s.err" \
    || { echo "seed $s, FAST: exit $?"; tail -3 "$out/fast-$s.err"; bad=$((bad + 1)); continue; }
  timeout 120 python3 "$here/drive.py" "${API:?}" "$here/${PROGRAM:-fuzz.lua}" "$s" "$3" "$out/api-$s.txt" > /dev/null 2> "$out/api-$s.err" \
    || { echo "seed $s, API: exit $?"; tail -3 "$out/api-$s.err"; bad=$((bad + 1)); continue; }
  if cmp -s "$out/fast-$s.txt" "$out/api-$s.txt"; then rm -f "$out/fast-$s.txt" "$out/api-$s.txt" "$out/fast-$s.err" "$out/api-$s.err"
  else echo "seed $s DIFFERS"; diff "$out/fast-$s.txt" "$out/api-$s.txt" | head -6; bad=$((bad + 1)); fi
done
echo "seeds $1..$2, $3 steps: $bad bad"
[ "$bad" = 0 ]
