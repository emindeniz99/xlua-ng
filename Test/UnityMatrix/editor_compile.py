"""Compile XLua.Editor against a real Unity Editor's assemblies, without starting the Editor or a licence.

    python3 Test/UnityMatrix/editor_compile.py --unity-data DATA --unity-version 6000.0.85f1

DATA is Editor/Data of an Editor for Linux, as for il2cpp_linux.py. Unity's own C# compiler
compiles XLua.Core, XLua.Core.Editor, XLua and XLua.Editor from Assets/XLua, each with the files
that its asmdef covers, once with Android and once with iOS as the build target. A member of
UnityEditor that does not exist, or that this version of the compiler refuses, is an error here;
the checks with stand-ins (Test/Native/config_lists_check.py) cannot see that. Nothing runs.

Passes with "XLUA_EDITOR_COMPILE_PASS". `dotnet` is needed for Editors whose own runtime does not
start on this system (2021.3 asks for an old libssl).
"""
import argparse
from pathlib import Path
import os
import re
import subprocess
import sys
import tempfile

repo = Path(__file__).resolve().parents[2]
p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--unity-data", type=Path, required=True)
p.add_argument("--unity-version", required=True)
a = p.parse_args()
data = a.unity_data.resolve()

major, minor = map(int, re.match(r"(\d+)\.(\d+)", a.unity_version).groups())
versions = [(5, 3)] + [(y, m) for y in range(2017, 2024) for m in (1, 2, 3)] + [(6000, m) for m in range(0, 10)]
defines = ["UNITY_%d_%d_OR_NEWER" % v for v in versions if v <= (major, minor)] + [
    "UNITY_%d" % major, "UNITY_%d_%d" % (major, minor), "UNITY_EDITOR", "ENABLE_IL2CPP", "NET_STANDARD", "NET_STANDARD_2_1", "HOTFIX_ENABLE"]
references = [data / "NetStandard/ref/2.1.0/netstandard.dll", *(data / "NetStandard/compat/2.1.0/shims").glob("*/*.dll"),
              *(d for d in (data / "Managed/UnityEngine").glob("*.dll") if d.name not in ("UnityEngine.dll", "UnityEditor.dll"))]


def sources(folder):
    # An asmdef covers its folder without the folders that have one of their own.
    for d, dirs, files in os.walk(folder):
        if Path(d) != folder and any(f.endswith((".asmdef", ".asmref")) for f in files):
            dirs[:] = []
            continue
        dirs[:] = [x for x in dirs if not x.endswith("~") and not x.startswith(".")]
        yield from (Path(d) / f for f in files if f.endswith(".cs"))


def compiler(folder):
    own = [data / "NetCoreRuntime/dotnet", data / "DotNetSdkRoslyn/csc.dll"]
    (folder / "try.cs").write_text("class C { }")
    if own[0].exists() and subprocess.run([*own, "-nologo", "-noconfig", "-nostdlib", "-r:%s" % references[0], "-target:library",
                                           "-out:%s" % (folder / "try.dll"), folder / "try.cs"], capture_output=True).returncode == 0:
        return own
    return ["dotnet", "exec", "--roll-forward", "Major", own[1]]


failed = False
with tempfile.TemporaryDirectory() as t:
    csc = compiler(Path(t))
    for target in ("ANDROID", "IOS"):
        built = []
        for name, folder in (("XLua.Core", "Core"), ("XLua.Core.Editor", "Core/Editor"), ("XLua", "Src"), ("XLua.Editor", "Src/Editor")):
            files = sorted(sources(repo / "Assets/XLua" / folder))
            out = Path(t) / (name + ".dll")
            out.unlink(missing_ok=True)
            response = Path(t) / (name + ".rsp")
            response.write_text("\n".join(["-define:" + ";".join(defines + ["UNITY_" + target])] + ['-r:"%s"' % r for r in references + built]
                                          + ['"%s"' % f for f in files]))
            r = subprocess.run([*csc, "-noconfig", "-nologo", "-nostdlib", "-unsafe", "-langversion:9", "-target:library", "-warn:0",
                                "-out:%s" % out, "@%s" % response], capture_output=True, text=True)
            print("%s, %s: %d files, %s" % (name, target, len(files), "compiled" if r.returncode == 0 and out.exists() else "FAILED"), flush=True)
            if r.returncode or not out.exists():
                print("\n".join(sorted(set((r.stdout + r.stderr).replace(str(repo) + "/", "").splitlines()))[:30]))
                failed = True
                break
            built.append(out)
if failed:
    sys.exit("XLUA_EDITOR_COMPILE_FAIL")
print("XLUA_EDITOR_COMPILE_PASS: Unity %s" % a.unity_version)
