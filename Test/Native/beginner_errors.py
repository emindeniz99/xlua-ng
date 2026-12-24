"""The errors of LuaEnv and LuaScript when the native library is missing, cannot be loaded or belongs to another version.

The managed suite needs a working library, so these mistakes run in programs of
their own: Test/Native/BeginnerErrors.cs with xLua (General/vs2013/XLua.Mini.csproj),
one process per library: LuaEnv on Mono (compiled by mcs); LuaEnv and LuaScript,
which mcs cannot compile, on .NET with --runtime dotnet or both (compiled by the
SDK of mise.toml).
Each error must keep the exception type a program may already catch, carry the
runtime's exception as InnerException, and say what is wrong and what to do.

    missing   no library
    damaged   a file that is no library
    cpu       --plugin with another CPU in its ELF header (Linux only)
    other     a library without xLua's functions
    old       a library with another version (xlua_get_lib_version and xlua_core_version)
    core      a library of the core preset (xlua_build_info), which has no LuaEnv
    right     --plugin itself: no error (LuaScript works or says that the library has no sandbox)

`cc` (--cc) compiles the small libraries of other, old and core. Every process has a
timeout (--timeout); its process group is killed when it expires.

    python3 Test/Native/beginner_errors.py --plugin BUILD/libxlua.so --output DIR [--runtime mono|dotnet|both]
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
sys.path.insert(0, str(REPO / "Tools"))
import build_source_generator  # noqa: E402

FAKES = {
    "other": "int xlua_beginner_errors(void) { return 0; }\n",
    "old": "int xlua_get_lib_version(void) { return 1; }\nint xlua_core_version(void) { return 1; }\n",
    "core": "const char *xlua_build_info(void) { return \"Lua 5.5.1,preset=core,libs=table\"; }\nint xlua_core_version(void) { return 1; }\n",
}
LOAD = r"cannot load the native library xlua: it is missing, built for another platform or CPU \(this process is \d\d-bit\), damaged, " \
       r"or a library it needs is missing\. Build or download it .*\(build/README\.md\)\. In Unity .*; outside Unity, next to the program"
INFO = r"The library is Lua 5\.5\.1,preset=core,libs=table\. The core preset has LuaScript only: LuaEnv needs a library built with XLUA_PRESET=legacy or minimal\. "
MATCH = r"Use the library built from the build folder of the same xLua version \(build/README\.md\)"
VERSION = r"wrong %s version expect:\d+ but got:1\. The native library xlua does not match this xLua's C# code\. " + MATCH
ERRORS = {
    "missing": ("DllNotFoundException", LOAD),
    "damaged": ("DllNotFoundException|BadImageFormatException", LOAD),
    "cpu": ("DllNotFoundException|BadImageFormatException", LOAD),
    "other": ("EntryPointNotFoundException", r"the native library xlua was found, but it lacks a function that this xLua needs, .*" + MATCH),
    "old": ("InvalidProgramException", None),
    "core": ("EntryPointNotFoundException", r"another preset\. " + INFO + MATCH),
}
NAMES = {"mono": ["LuaEnv", "LuaEnv(LuaOptions)"], "dotnet": ["LuaEnv", "LuaEnv(LuaOptions)", "LuaScript"]}


def run(cmd, timeout, **kwargs):
    """(exit code, output); on a timeout the child's process group is killed and the script fails."""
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
            raise SystemExit("timed out after %d s and killed: %s\n%s" % (timeout, " ".join(str(c) for c in cmd[:3]), out[-3000:]))
        raise
    return proc.returncode, out


def checked(cmd, timeout, **kwargs):
    code, out = run(cmd, timeout, **kwargs)
    if code != 0:
        raise SystemExit("failed (%d): %s\n%s" % (code, " ".join(str(c) for c in cmd[:3]), out[-3000:]))


def sources():
    project = REPO / "General/vs2013/XLua.Mini.csproj"
    return [(project.parent / x.attrib["Include"].replace("\\", "/")).resolve()
            for x in ET.parse(project).iter() if x.tag.endswith("}Compile")] + [REPO / "Test/Native/BeginnerErrors.cs"]


def number(text):
    return [int(n) for n in re.findall(r"\d+", text)]


def build(a, runtime, folder):
    """Compiles the program; returns the command that runs it."""
    if runtime == "mono":
        program = folder / "BeginnerErrors.exe"
        checked([a.compiler, "-unsafe", "-define:XLUA_GENERAL", "-out:" + str(program)] + sources(), a.timeout)
        return [a.mono, program]
    dotnet = Path(build_source_generator.dotnet_path()).resolve()
    cscs = sorted(dotnet.parent.glob("sdk/*/Roslyn/bincore/csc.dll"), key=lambda f: number(f.parents[2].name))
    packs = sorted((dotnet.parent / "packs/Microsoft.NETCore.App.Ref").glob("*/ref/net*"), key=lambda f: number(f.parents[1].name))
    if not cscs or not packs:
        raise SystemExit("--runtime dotnet needs the csc.dll and the reference pack of the .NET SDK in " + str(dotnet.parent))
    program = folder / "BeginnerErrors.dll"
    # The symbols the SDK defines for its target framework, which CodeEmit.cs reads.
    defines = ["XLUA_GENERAL", "XLUA_LUASCRIPT", "NETCOREAPP", "NET"] \
        + ["NET%d_0_OR_GREATER" % v for v in range(5, number(packs[-1].name)[0] + 1)]
    version = max((d.name for d in (dotnet.parent / "shared/Microsoft.NETCore.App").iterdir()), key=number)
    (folder / "BeginnerErrors.runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
        "tfm": packs[-1].name, "framework": {"name": "Microsoft.NETCore.App", "version": version}}}))
    rsp = folder / "csc.rsp"
    lines = ["-nologo", "-nostdlib", "-unsafe", "-langversion:9", "-target:exe", "-define:" + ";".join(defines), "-out:" + str(program)] \
        + ["-r:" + str(r) for r in sorted(packs[-1].glob("*.dll"))] + [str(s) for s in sources()]
    rsp.write_text("\n".join('"%s"' % line for line in lines) + "\n")
    checked([dotnet, cscs[-1], "-noconfig", "@" + str(rsp)], a.timeout)
    return [dotnet, program]


def libraries(a, out):
    """The library of each case (None: no file)."""
    found = {"missing": None, "right": a.plugin.resolve(), "damaged": out / "damaged"}
    found["damaged"].write_text("not a library\n")
    for name, text in FAKES.items():
        source = out / (name + ".c")
        source.write_text(text)
        found[name] = out / name
        checked([a.cc, "-shared", "-fPIC", "-o", found[name], source], a.timeout)
    image = bytearray(a.plugin.read_bytes())
    if image[:4] == b"\x7fELF":
        # e_machine, little endian: AArch64 (183), or x86-64 (62) for an AArch64 library.
        image[18] = 62 if image[18] == 183 else 183
        found["cpu"] = out / "cpu"
        found["cpu"].write_bytes(image)
    return found


def check(case, runtime, output):
    """The problems of one run."""
    if "XLUA_BEGINNER_ERRORS_DONE" not in output:
        return ["the program did not finish"]
    lines = [line.split("|", 3) for line in output.splitlines() if "|" in line]
    if [line[0] for line in lines] != NAMES[runtime] * 2:
        return ["unexpected output"]
    problems = []
    for line in lines:
        name = line[0]
        if case == "right":
            if line[1] != "ok" and not (name == "LuaScript" and line[1] == "NotSupportedException"):
                problems.append("%s: expected no error" % name)
            continue
        kinds, pattern = ERRORS[case]
        old = case == "old"
        if case == "core" and name == "LuaScript":  # the fake's core version is another one
            kinds, pattern, old = "InvalidProgramException", r"wrong core version .* C# code\. " + INFO + MATCH, True
        pattern = pattern or VERSION % ("lib" if name.startswith("LuaEnv") else "core")
        if len(line) != 4 or line[1] not in kinds.split("|"):
            problems.append("%s: expected %s" % (name, kinds))
        elif line[2] != ("none" if old else line[1]):
            problems.append("%s: the runtime's exception must be the InnerException, got %s" % (name, line[2]))
        elif not re.search(pattern, line[3]):
            problems.append("%s: the message does not match %s" % (name, pattern))
    return problems


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--plugin", type=Path, required=True)
    p.add_argument("--output", type=Path, required=True)
    p.add_argument("--runtime", choices=["mono", "dotnet", "both"], default="mono")
    p.add_argument("--mono", default="mono")
    p.add_argument("--compiler", default="mcs", help="the C# compiler for Mono")
    p.add_argument("--cc", default="cc")
    p.add_argument("--timeout", type=int, default=300, help="seconds per process (default %(default)s)")
    a = p.parse_args()
    out = a.output.resolve()
    out.mkdir(parents=True, exist_ok=True)
    cases = libraries(a, out)
    failed = 0
    for runtime in ["mono", "dotnet"] if a.runtime == "both" else [a.runtime]:
        folder = out / runtime
        shutil.rmtree(folder, ignore_errors=True)
        folder.mkdir()
        command = build(a, runtime, folder)
        env = dict(os.environ)
        # Only this folder: a library elsewhere on the path would hide the missing one.
        for key in ["LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH"]:
            env[key] = str(folder)
        for case, library in cases.items():
            target = folder / a.plugin.name
            if target.exists():
                target.unlink()
            if library is not None:
                shutil.copy2(library, target)
            code, output = run(command, a.timeout, cwd=folder, env=env)
            problems = check(case, runtime, output) + (["exit code %d" % code] if code != 0 else [])
            print("== %s, %s: %s\n%s" % (runtime, case, "FAIL" if problems else "ok", output))
            for problem in problems:
                print("   " + problem)
            failed += bool(problems)
    if failed:
        raise SystemExit("XLUA_BEGINNER_ERRORS_FAIL: %d cases" % failed)
    print("XLUA_BEGINNER_ERRORS_PASS: %d libraries (%s)" % (len(cases), a.runtime))


if __name__ == "__main__":
    main()
