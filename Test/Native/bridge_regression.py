"""Regression cases of the C# bridge that need a process of their own.

Each file of Test/Native/BridgeRegression (except Program.cs) is one case: a
class with a static Run() that the program runs alone, because the bug it
keeps fixed ended the process, damaged the Lua state, or needs a fresh LuaEnv.
The managed suite (run_managed.py) shares one process and one LuaEnv and
could not hold them. xLua (General/vs2013/XLua.Mini.csproj) and the cases are
compiled together for XLUA_GENERAL: by mcs for Mono, and with --runtime dotnet
or both by the .NET SDK of mise.toml for .NET, where the runtime checks emitted
code more strictly and an exception that leaves a callback ends the process.
--define adds a C# symbol (FORCE_REFLECTION runs the cases without emitted
wrappers).

Every process has a timeout (--timeout); its process group is killed when it
expires, and the case fails.

    python3 Test/Native/bridge_regression.py --plugin BUILD/libxlua.so --output DIR [--runtime mono|dotnet|both] [case ...]
"""
import argparse
import json
import os
from pathlib import Path
import re
import shutil
import signal
import subprocess
import sys
import xml.etree.ElementTree as ET

REPO = Path(__file__).resolve().parents[2]
CASES = REPO / "Test/Native/BridgeRegression"
sys.path.insert(0, str(REPO / "Tools"))
import build_source_generator  # noqa: E402


def run(cmd, timeout, **kwargs):
    """(exit code or "TIMEOUT", output); on a timeout the child's process group is killed."""
    proc = subprocess.Popen([str(c) for c in cmd], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
                            errors="backslashreplace", start_new_session=True, **kwargs)
    try:
        out, _ = proc.communicate(timeout=timeout)
    except BaseException as e:
        try:
            os.killpg(proc.pid, signal.SIGKILL)
        except ProcessLookupError:
            pass
        out, _ = proc.communicate()
        if isinstance(e, subprocess.TimeoutExpired):
            return "TIMEOUT", out
        raise
    return proc.returncode, out


def checked(cmd, timeout, **kwargs):
    code, out = run(cmd, timeout, **kwargs)
    if code != 0:
        raise SystemExit("failed (%s): %s\n%s" % (code, " ".join(str(c) for c in cmd[:3]), out[-4000:]))


def sources(program=None):
    project = REPO / "General/vs2013/XLua.Mini.csproj"
    return [(project.parent / x.attrib["Include"].replace("\\", "/")).resolve()
            for x in ET.parse(project).iter() if x.tag.endswith("}Compile")] + (program or sorted(CASES.glob("*.cs")))


def number(text):
    return [int(n) for n in re.findall(r"\d+", text)]


def build(a, runtime, folder, files=None, name="BridgeRegression"):
    """Compiles xLua and the cases, or files (Test/Soak), into one program; returns the command that runs it."""
    defines = ["XLUA_GENERAL"] + a.define
    if runtime == "mono":
        program = folder / (name + ".exe")
        checked([a.compiler, "-unsafe", "-nowarn:108,649", "-define:" + ";".join(defines), "-out:" + str(program)] + sources(files),
                a.timeout)
        return [a.mono, "--debug", program]
    dotnet = Path(build_source_generator.dotnet_path()).resolve()
    cscs = sorted(dotnet.parent.glob("sdk/*/Roslyn/bincore/csc.dll"), key=lambda f: number(f.parents[2].name))
    packs = sorted((dotnet.parent / "packs/Microsoft.NETCore.App.Ref").glob("*/ref/net*"), key=lambda f: number(f.parents[1].name))
    if not cscs or not packs:
        raise SystemExit("--runtime dotnet needs the csc.dll and the reference pack of the .NET SDK in " + str(dotnet.parent))
    program = folder / (name + ".dll")
    version = max((d.name for d in (dotnet.parent / "shared/Microsoft.NETCore.App").iterdir()), key=number)
    (folder / (name + ".runtimeconfig.json")).write_text(json.dumps({"runtimeOptions": {
        "tfm": packs[-1].name, "framework": {"name": "Microsoft.NETCore.App", "version": version}}}))
    rsp = folder / "csc.rsp"
    lines = ["-nologo", "-nostdlib", "-unsafe", "-langversion:9", "-target:exe", "-nowarn:108,649",
             "-define:" + ";".join(defines + ["XLUA_BRIDGE_REGRESSION_DOTNET"]), "-out:" + str(program)] \
        + ["-r:" + str(r) for r in sorted(packs[-1].glob("*.dll"))] + [str(s) for s in sources(files)]
    rsp.write_text("\n".join('"%s"' % line for line in lines) + "\n")
    checked([dotnet, cscs[-1], "-noconfig", "@" + str(rsp)], a.timeout)
    return [dotnet, program]


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--plugin", type=Path, required=True)
    p.add_argument("--output", type=Path, required=True)
    p.add_argument("--runtime", choices=["mono", "dotnet", "both"], default="mono")
    p.add_argument("--mono", default="mono")
    p.add_argument("--compiler", default="mcs", help="the C# compiler for Mono")
    p.add_argument("--define", action="append", default=[], help="extra C# symbol (repeatable)")
    p.add_argument("--timeout", type=int, default=300, help="seconds per process (default %(default)s)")
    p.add_argument("cases", nargs="*", help="default: every case of Test/Native/BridgeRegression")
    a = p.parse_args()
    out = a.output.resolve()
    out.mkdir(parents=True, exist_ok=True)
    cases = a.cases or sorted(f.stem for f in CASES.glob("*.cs") if f.stem != "Program")
    failed = []
    for runtime in ["mono", "dotnet"] if a.runtime == "both" else [a.runtime]:
        folder = out / runtime
        shutil.rmtree(folder, ignore_errors=True)
        folder.mkdir()
        command = build(a, runtime, folder)
        shutil.copy2(a.plugin, folder / a.plugin.name)
        env = dict(os.environ)
        for key in ["LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH"]:
            env[key] = os.pathsep.join([str(folder), env.get(key, "")])
        for case in cases:
            code, output = run(command + [case], a.timeout, cwd=folder, env=env)
            ok = code == 0 and ("XLUA_BRIDGE_CASE_PASS " + case) in output
            print("== %s, %s: %s (exit %s)\n%s" % (runtime, case, "ok" if ok else "FAIL", code, output[-6000:]), flush=True)
            if not ok:
                failed.append("%s on %s" % (case, runtime))
    if failed:
        raise SystemExit("XLUA_BRIDGE_REGRESSION_FAIL: " + ", ".join(failed))
    print("XLUA_BRIDGE_REGRESSION_PASS: %d cases (%s)" % (len(cases), a.runtime))


if __name__ == "__main__":
    main()
