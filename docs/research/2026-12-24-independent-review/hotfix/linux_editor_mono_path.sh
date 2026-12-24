#!/bin/sh
# With HOTFIX_ENABLE, Assets/XLua/Src/Editor/Hotfix.cs does not compile in a Linux editor: `mono_path`
# is declared under UNITY_EDITOR_OSX and UNITY_EDITOR_WIN only and used without a condition.
# Shown by compiling the file's Unity part against stand-ins (LinuxEditorStubs.cs), not in a Unity editor.
#
# From the repository root (CSC = "dotnet <sdk>/Roslyn/bincore/csc.dll", MONO_API = Mono's lib/mono/4.5):
#   sh docs/research/2026-12-24-independent-review/hotfix/linux_editor_mono_path.sh "$CSC" "$MONO_API" docs/research/2026-12-24-independent-review/hotfix/LinuxEditorStubs.cs
# Observed (before "fix(hotfix): find the editor's Mono on Linux"; since then all three print 0 errors):
#   UNITY_EDITOR_LINUX: Assets/XLua/Src/Editor/Hotfix.cs(2124,55): error CS0103: The name 'mono_path' does not exist in the current context
#   UNITY_EDITOR_OSX:   0 errors
#   UNITY_EDITOR_WIN:   0 errors
# Test/Native/editor_compile_check.py has "editor-linux" (no HOTFIX_ENABLE) and "editor-osx-hotfix",
# but no Linux configuration with HOTFIX_ENABLE, so that check does not see it.
for host in UNITY_EDITOR_LINUX UNITY_EDITOR_OSX UNITY_EDITOR_WIN; do
  out=$($1 -nologo -noconfig -nostdlib -t:library -out:/dev/null -nowarn:0618,0649,0168,0219,0414 \
    "-define:HOTFIX_ENABLE;UNITY_EDITOR;$host;UNITY_2019_1_OR_NEWER;UNITY_2022_1_OR_NEWER;UNITY_5_6_OR_NEWER" \
    -r:"$2/mscorlib.dll" -r:"$2/System.dll" -r:"$2/System.Core.dll" \
    Assets/XLua/Src/Editor/Hotfix.cs "$3" 2>&1)
  status=$?
  errors=$(printf '%s\n' "$out" | grep "error")
  # "0 errors" only when the compiler ran and succeeded: one that cannot start prints no "error" either.
  if [ "$status" -eq 0 ] && [ -z "$errors" ]; then echo "$host: 0 errors"
  elif [ -n "$errors" ]; then echo "$host: $errors"
  else echo "$host: the compiler failed with exit code $status: $out"; fi
done
