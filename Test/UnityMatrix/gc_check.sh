#!/usr/bin/env bash
# Runs the general suite, every LuaScript type and the soak with Unity's incremental collector and looks for references
# that were stored without a write barrier (Il2cppLinux/GcCheck.cpp). About 15 minutes with 4 jobs, the first
# time of a Unity version about 10 more.
#
# Usage: gc_check.sh UNITY_DATA_DIR UNITY_VERSION PLUGIN OUT [more arguments for il2cpp_linux.py]
#   PLUGIN: libxlua.so for Linux x64 with LuaScript (cmake -DXLUA_LUASCRIPT=ON). 2021.3 also needs --tools and --csc,
#   see il2cpp_linux.py --help. JOBS: compilers at once, default 4.
# Exit code 0: every test passes, and each of the three programs was searched and nothing was found.
set -uo pipefail
if [ $# -lt 4 ]; then
  awk 'NR > 1 && /^#/ { sub(/^# ?/, ""); print; next } NR > 1 { exit }' "$0"
  exit 2
fi
here="$(cd "$(dirname "$0")" && pwd)"
data="$1"; version="$2"; plugin="$3"; mkdir -p "$4"; out="$(cd "$4" && pwd)"; shift 4

failed=0
check() { # name, then more arguments
  local name="$1"; shift
  python3 "$here/il2cpp_linux.py" --unity-data "$data" --unity-version "$version" --plugin "$plugin" --output "$out/$name" \
    --stripping Low --ninja --jobs "${JOBS:-4}" --incremental 3 --gc-check "$@" > "$out/$name.log" 2>&1 || failed=1
  # A program that never ran (--link-only) or never searched has found nothing either.
  grep -aq '^GC_CHECK PASS' "$out/$name.log" || failed=1
  echo "$name: $(grep -a '^GC_CHECK \(PASS\|FAIL\)' "$out/$name.log" | sort -u | grep . || echo "no GC_CHECK line: nothing was searched")"
  grep -a '^XLUA_IL2CPP_LINUX\|^SOAK_\|^GC_CHECK .* times\|TYPE FAIL\|\.\.\. FAIL' "$out/$name.log" | sort -u
}
check suite "$@"
check types --define XLUA_LUASCRIPT --main "$here/Il2cppLinux/LuaScriptTypes.cs" "$@"
XLUA_SOAK="100000 5000 objects coroutines events errors values reload envs scripts" \
  check soak --define XLUA_LUASCRIPT --main "$here/Il2cppLinux/Soak.cs" --main "$here/../Soak/Soak.cs" "$@"
[ $failed = 0 ] && echo "XLUA_GC_CHECK_PASS" || echo "XLUA_GC_CHECK_FAIL: logs in $out"
exit $failed
