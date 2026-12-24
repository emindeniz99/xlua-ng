#!/bin/sh
# The injector exits with code 0 when it fails.
#
# From the repository root, after `python3 Tools/build_tools.py --output <scratch>/tools`:
#   sh docs/research/2026-12-24-independent-review/hotfix/injector_exit_code.sh <scratch>/tools
# Observed: "Exception in hotfix inject: System.IO.FileNotFoundException ..." and "exit code 0".
# The same holds for "Error:can not find delegate ..." and "Error:... inject Exception!"
# (UnsupportedSignatureAborts.cs, InitAccessor.cs).
# Expected: a non-zero exit code, so that a build script or the Editor can stop the build.
mono "$1/XLuaHotfixInject.exe" no_such_assembly.dll no_such_assembly.dll hotfix_id_map.lua | head -2
echo "exit code $?"
mono "$1/XLuaHotfixInject.exe" no_such_assembly.dll no_such_assembly.dll hotfix_id_map.lua > /dev/null
echo "exit code (without the pipe) $?"
