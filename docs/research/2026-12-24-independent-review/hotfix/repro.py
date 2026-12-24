"""Compile one hotfix fixture, inject it and run it. Used by every reproduction in this folder.

Run from the repository root:

    python3 <this folder>/repro.py --plugin <path to host libxlua.so> --out <scratch dir> <Fixture.cs> [options]

Steps (the layout is the "asmdef" one of Test/Native/hotfix_check.py, step 5):
 1. Tools/build_tools.py builds XLuaHotfixInject.exe into <out>/tools (once).
 2. mcs builds XLua.dll from the sources in General/vs2013/XLua.Mini.csproj with
    XLUA_GENERAL;HOTFIX_ENABLE (once).
 3. The .NET SDK's csc compiles the fixture against XLua.dll with the xLua source
    generator (Test/Native/source_gen_build.py), so [Hotfix] types get HotfixBridges.
 4. XLuaHotfixInject.exe injects the fixture; its output and exit code are printed.
 5. The fixture runs under `mono --debug` (and with --dotnet also on .NET through
    `dotnet exec`, where CoreCLR checks the IL it compiles more strictly than Mono).

Options:
  --langversion N   C# language version for the fixture (default 9)
  --define SYM      extra C# symbol for the fixture (repeatable)
  --csc-arg=ARG     extra csc argument for the fixture, e.g. --csc-arg=-optimize+ (repeatable)
  --no-inject       skip step 4 (baseline run)
  --dotnet          also run on the .NET runtime
  --no-run          stop after injection
  --args ...        arguments for the fixture
  --timeout S       per process (default 120)
"""
import argparse
import json
import os
from pathlib import Path
import shutil
import signal
import subprocess
import sys
import xml.etree.ElementTree as ET

p = argparse.ArgumentParser()
p.add_argument("fixture", type=Path)
p.add_argument("--repo", type=Path, default=Path("."))
p.add_argument("--plugin", type=Path, required=True)
p.add_argument("--out", type=Path, required=True)
p.add_argument("--langversion", default="9")
p.add_argument("--define", action="append", default=[], help="extra C# symbol for the fixture")
p.add_argument("--csc-arg", action="append", default=[], help="extra csc argument, e.g. --csc-arg=-optimize+")
p.add_argument("--no-inject", action="store_true")
p.add_argument("--no-run", action="store_true")
p.add_argument("--dotnet", action="store_true")
p.add_argument("--timeout", type=int, default=120)
p.add_argument("--args", nargs="*", default=[])
a = p.parse_args()
repo = a.repo.resolve()
out = a.out.resolve()
tools = out / "tools"
out.mkdir(parents=True, exist_ok=True)
DEFINES = ["XLUA_GENERAL", "HOTFIX_ENABLE"]


def run(cmd, cwd=None, check=False):
    print("+", " ".join(str(c) for c in cmd), flush=True)
    # Its own process group, killed as a whole on a timeout: subprocess.run would kill only the
    # direct child and leave, for example, the compiler that Tools/build_tools.py started.
    proc = subprocess.Popen([str(c) for c in cmd], cwd=cwd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
                            start_new_session=True)
    try:
        stdout, _ = proc.communicate(timeout=a.timeout)
    except BaseException:
        try:
            os.killpg(proc.pid, signal.SIGKILL)
        except ProcessLookupError:
            pass
        proc.communicate()
        raise
    print(stdout.rstrip(), flush=True)
    print("exit code:", proc.returncode, flush=True)
    if check and proc.returncode != 0:
        raise SystemExit("failed: " + str(cmd[0]))
    return subprocess.CompletedProcess(cmd, proc.returncode, stdout)


if not (tools / "XLuaHotfixInject.exe").is_file():
    run([sys.executable, repo / "Tools/build_tools.py", "--output", tools], check=True)


def build_xlua(dest, defines):
    if dest.is_file():
        return dest
    dest.parent.mkdir(parents=True, exist_ok=True)
    project = repo / "General/vs2013/XLua.Mini.csproj"
    sources = [str((project.parent / x.attrib["Include"].replace("\\", "/")).resolve())
               for x in ET.parse(project).iter() if x.tag.endswith("}Compile")]
    rsp = dest.parent / "XLua.rsp"
    rsp.write_text("\n".join(["-target:library", "-unsafe", "-nowarn:108,414,649", "-define:" + ";".join(defines),
                              "-out:" + str(dest)] + sources))
    run(["mcs", "@" + str(rsp)], check=True)
    return dest


xlua = build_xlua(out / "xlua/XLua.dll", DEFINES)

sys.path.insert(0, str(repo / "Test/Native"))
import source_gen_build  # noqa: E402
builder = source_gen_build.Builder(out / "source-gen-build")
work = out / a.fixture.stem
shutil.rmtree(work, ignore_errors=True)
work.mkdir(parents=True)
shutil.copy2(xlua, work / "XLua.dll")
shutil.copy2(a.plugin, work / a.plugin.name)
exe = work / (a.fixture.stem + ".exe")
try:
    print(builder.compile(exe, [a.fixture.resolve()], refs=[work / "XLua.dll"], defines=DEFINES + a.define,
                          langversion=a.langversion, allow_warnings=True, extra=a.csc_arg, timeout=a.timeout))
except subprocess.TimeoutExpired:
    raise SystemExit("TIMEOUT (hang) in the compiler with the source generator")
if not a.no_inject:
    run(["mono", tools / "XLuaHotfixInject.exe", exe, work / "XLua.dll", work / "hotfix_id_map.lua", work], cwd=work)
if a.no_run:
    raise SystemExit(0)
env_note = "LD_LIBRARY_PATH=" + str(work)
os.environ["LD_LIBRARY_PATH"] = str(work) + os.pathsep + os.environ.get("LD_LIBRARY_PATH", "")
try:
    run(["mono", "--debug", exe] + a.args, cwd=work)
except subprocess.TimeoutExpired:
    print("TIMEOUT (hang) on mono")
if a.dotnet:
    dotnet = builder.dotnet
    version = subprocess.run([dotnet, "--list-runtimes"], stdout=subprocess.PIPE, text=True).stdout
    runtime = [l.split()[1] for l in version.splitlines() if l.startswith("Microsoft.NETCore.App ")][-1]
    (work / "rc.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": "net" + ".".join(runtime.split(".")[:2]),
        "framework": {"name": "Microsoft.NETCore.App", "version": runtime}}}))
    # .NET has no AppDomain.DefineDynamicAssembly: the same xLua without CodeEmit (NET_STANDARD_2_0 turns
    # XLUA_CODE_EMIT off; the hotfix code is the same), swapped in for this run only.
    shutil.copy2(build_xlua(out / "xlua-dotnet/XLua.dll", DEFINES + ["NET_STANDARD_2_0"]), work / "XLua.dll")
    try:
        run([dotnet, "exec", "--runtimeconfig", work / "rc.json", exe] + a.args, cwd=work)
    except subprocess.TimeoutExpired:
        print("TIMEOUT (hang) on .NET")
