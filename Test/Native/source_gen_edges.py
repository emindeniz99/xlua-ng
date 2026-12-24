"""Members and types at the edge of what the source generator binds, compiled and run.

    python3 Test/Native/source_gen_edges.py --plugin BUILD/libxlua.so --output DIR

Compiles Test/Native/SourceGenEdges (C# 14: extension operators, nuint,
[OverloadResolutionPriority], __arglist, ref structs, tuples, internal
bridges, [GCOptimize] structs with fields that are not public, an assembly
loaded after the first LuaEnv) against the
runtime of General/vs2013/XLua.Mini.csproj, with the source generator, also with
GEN_CODE_MINIMIZE and the minimal preset, and without it, and runs each. Lua gets the value that
C# has, or the generator says why not: the script also checks the diagnostics.
Generated code compiles with warnings as errors. The unit tests of the
generator (Tools/build_source_generator.py --test) cover the same rules with
C# 9 and the compiler of Unity 2021.3.

Each build also runs the cases of Test/Native/BridgeRegression that depend on
the wrappers (BRIDGE_CASES), which bridge_regression.py runs without the
generator: the overloads a class inherits, and exceptions whose text throws.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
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

HERE = REPO / "Test/Native/SourceGenEdges"
FIELD = "in a field that is not public, which packing would lose"
UINTPTR = "it uses nuint (System.UIntPtr), which xLua does not convert"
# (id, start of the message), each reported once by both generated builds.
EXPECTED = [
    ("XLSG004", "'Edges.Limits': Field: " + UINTPTR),
    ("XLSG004", "'Edges.Limits': Overloaded: " + UINTPTR),
    ("XLSG004", "'Edges.Limits': Page: " + UINTPTR),
    ("XLSG004", "'Edges.Limits': Property: " + UINTPTR),
    ("XLSG004", "'Edges.Limits': Send: the overload (System.String), because [OverloadResolutionPriority] makes C# call (System.Object)"),
    ("XLSG004", "'Edges.Limits': Size: " + UINTPTR),
    ("XLSG004", "'Edges.Limits': Trace: a [Conditional] method, and EDGES_NOT_DEFINED is not defined in this build"),
    ("XLSG004", "'Edges.Limits': Write: it takes __arglist"),
    ("XLSG004", "'Edges.Cursor': a ref struct, which cannot be passed to Lua: no hotfix bridge"),
    ("XLSG004", "'Edges.TakesFunctionPointer': no bridge is generated"),
    ("XLSG004", "'Edges.TakesUIntPtr': no bridge is generated"),
    ("XLSG004", "'Edges.TargetOperators': op_Addition: an extension operator"),
    ("XLSG004", "'System.UIntPtr': xLua does not convert nuint"),
    ("XLSG008", "'Lib.Shared' is already wrapped by the referenced assembly 'Lib'"),
    ("XLSG010", "GCOptimize type 'Edges.Auto' keeps the property 'X' " + FIELD),
    ("XLSG010", "GCOptimize type 'Edges.Half' has the field 'secret', which is not public"),
    ("XLSG010", "GCOptimize type 'Edges.Opt' has the public field 'Level' of type System.Nullable`1[System.Int32]"),
    ("XLSG010", "GCOptimize type 'Edges.Pos' keeps the property 'X' " + FIELD),
    ("XLSG010", "GCOptimize type 'Edges.Sized' has the field 'hidden', which is not public"),
    ("XLSG010", "GCOptimize type 'Edges.Tabled' keeps the property 'P' " + FIELD),
    ("XLSG010", "GCOptimize type 'System.DateTime' keeps its value in fields that are not public"),
    ("XLSG010", "GCOptimize type 'System.TimeSpan' keeps its value in fields that are not public"),
]
BRIDGE_CASES = {"OverrideKeepsBaseOverloads": "OverrideKeepsBaseOverloads", "ExceptionTextThrows": "ExceptionTextThrows",
                "InheritedOverloadsAreScored": None}  # the last is in SourceGenEdges/BridgeCases.cs
# (name, defines, with the source generator)
BUILDS = [("wrappers", [], True), ("minimize", ["GEN_CODE_MINIMIZE"], True), ("minimal", ["XLUA_PRESET_MINIMAL"], True), ("no-generator", ["EDGES_REFLECTION"], False)]

p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--plugin", type=Path, required=True)
p.add_argument("--output", type=Path, required=True)
p.add_argument("--timeout", type=int, default=180, help="seconds for each compiler run and each run of the test")
a = p.parse_args()
out = a.output.resolve()
out.mkdir(parents=True, exist_ok=True)
analyzer = build_source_generator.build(out / "source-gen-build")
dotnet = build_source_generator.dotnet_path()
environment = build_source_generator.dotnet_environment()
sdk = Path(dotnet).resolve().parent
csc = sorted(sdk.glob("sdk/*/Roslyn/bincore/csc.dll"))[-1]
pack = sorted(sdk.glob("packs/Microsoft.NETCore.App.Ref/*/ref/net*"))[-1]
framework = sorted(pack.glob("*.dll"))
project = REPO / "General/vs2013/XLua.Mini.csproj"
RUNTIME = [(project.parent / c.get("Include").replace("\\", "/")).resolve()
           for c in ET.parse(project).iter("{http://schemas.microsoft.com/developer/msbuild/2003}Compile")]


def run(cmd, cwd=REPO, env=environment):
    proc = subprocess.Popen([str(c) for c in cmd], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=env,
                            cwd=cwd, errors="backslashreplace", start_new_session=True)
    try:
        output, _ = proc.communicate(timeout=a.timeout)
    except subprocess.TimeoutExpired:
        os.killpg(proc.pid, signal.SIGKILL)
        output, _ = proc.communicate()
        raise RuntimeError("%s\ntimed out after %d s: %s" % (output[-4000:], a.timeout, cmd[-1]))
    return proc.returncode, output


def compile_cs(dest, files, refs, defines, extra):
    """The compiler's output; diagnostics of severity info are in dest's .sarif."""
    lines = ["-nologo", "-nostdlib", "-unsafe", "-langversion:14", "-define:" + ";".join(["XLUA_GENERAL", "NET5_0_OR_GREATER", *defines]),
             "-errorlog:" + str(dest.with_suffix(".sarif")) + ",version=2.1", "-out:" + str(dest), *extra] \
        + ["-r:" + str(r) for r in framework + refs] + [str(f) for f in files]
    rsp = dest.with_suffix(".rsp")
    rsp.write_text("\n".join('"%s"' % l if " " in l else l for l in lines) + "\n", encoding="utf-8")
    code, output = run([dotnet, csc, "-noconfig", "@" + str(rsp)])
    if code != 0:
        raise RuntimeError("%s does not compile:\n%s" % (dest.name, output[-6000:]))
    return output


def diagnostics(dest):
    log = json.loads(dest.with_suffix(".sarif").read_text(encoding="utf-8-sig"))
    return [(r["ruleId"], r["message"]["text"]) for r in log["runs"][0]["results"] if r["ruleId"].startswith(("XLSG", "CS87", "CS80"))]


def check(build):
    name, defines, generate = build
    work = out / name
    shutil.rmtree(work, ignore_errors=True)
    work.mkdir()
    runtime, lib, late, test, bridge = work / "XLua.Mini.dll", work / "Lib.dll", work / "Late.dll", work / "Edges.dll", work / "Bridge.dll"
    bridge_sources = [REPO / "Test/Native/BridgeRegression/Program.cs", HERE / "BridgeCases.cs"] \
        + [REPO / "Test/Native/BridgeRegression" / (f + ".cs") for f in BRIDGE_CASES.values() if f]
    use = ["-analyzer:" + str(analyzer)] if generate else []
    # Warnings in the generated code are errors in a project that asks for it.
    # XLSG014: the minimal preset wants [LuaCallCSharp] on the structs, too.
    # XLSG015: the fixtures cover boxed structs, too.
    strict = ["-warnaserror+", "-warnaserror-:XLSG010,XLSG014,XLSG015", "-nowarn:0067,0169,0414,0649,8981"]
    try:
        compile_cs(runtime, RUNTIME, [], defines, ["-target:library", "-warn:0"])
        compile_cs(lib, [HERE / "Lib.cs"], [runtime], defines, ["-target:library"] + use + strict)
        compile_cs(late, [HERE / "Late.cs"], [runtime, lib], defines, ["-target:library"] + use + strict)
        compile_cs(test, [HERE / "Edges.cs"], [runtime, lib], ["EDGES_DEFINED", *defines], ["-target:exe"] + use + strict)
        compile_cs(bridge, bridge_sources, [runtime], defines, ["-target:exe"] + use + strict)
    except RuntimeError as e:
        return name, str(e)
    problems = []
    found = diagnostics(test)
    for expected in EXPECTED if generate else []:
        n = sum(1 for i, text in found if i == expected[0] and text.startswith(expected[1]))
        if n != 1:
            problems.append("%s %s: reported %d times" % (*expected, n))
    problems += ["not expected: %s %s" % f for f in found
                 if f[0] not in ("XLSG014", "XLSG015") and not any(f[0] == i and f[1].startswith(t) for i, t in EXPECTED)]
    shutil.copy2(a.plugin, work / a.plugin.name)
    env = dict(environment)
    for key in ["LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH"]:
        env[key] = str(work) + os.pathsep + env.get(key, "")
    versions = [d.name for d in sdk.glob("shared/Microsoft.NETCore.App/*")]
    version = max(versions, key=lambda v: [int(n) for n in re.findall(r"\d+", v)])
    for program in [test, bridge]:
        program.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
            "tfm": pack.name, "framework": {"name": "Microsoft.NETCore.App", "version": version}}}))
    for args in [[], ["early"]] if generate else [[]]:
        code, output = run([dotnet, "exec", test, *args], work, env)
        if code != 0 or "EDGES_PASS" not in output:
            problems.append("%s exit code %d\n%s" % (" ".join(args), code, output[-6000:]))
    for case in BRIDGE_CASES:
        code, output = run([dotnet, "exec", bridge, case], work, env)
        fails = [l for l in output.splitlines() if l.startswith("FAIL ")]
        # Encoding.UTF8 is a UTF8EncodingSealed, a class that no wrapper can name: the minimal preset says so.
        if name == "minimal" and code == 1 and fails and all("UTF8EncodingSealed is not public, so it has no generated bindings" in l for l in fails):
            continue
        if code != 0 or "XLUA_BRIDGE_CASE_PASS " + case not in output:
            problems.append("%s: exit code %d\n%s" % (case, code, "\n".join(l for l in output.splitlines() if not l.startswith("ok "))[-3000:]))
    return name, "\n".join(problems)


failed = []
with ThreadPoolExecutor(len(BUILDS)) as pool:
    for name, problem in pool.map(check, BUILDS):
        print("%s: %s" % (name, "FAILED\n" + problem if problem else "ok"), flush=True)
        if problem:
            failed.append(name)
if failed:
    sys.exit("source generator edge cases fail: " + ", ".join(failed))
print("XLUA_SOURCEGEN_EDGES_PASS: %d builds" % len(BUILDS))
