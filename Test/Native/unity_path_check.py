"""Run xLua compiled as Unity compiles it, on CoreCLR and Mono, without Unity.

    python3 Test/Native/unity_path_check.py --plugin BUILD/libxlua.so --output DIR [--runtime dotnet|mono|both]

The managed suite defines XLUA_GENERAL, which leaves Unity's code out of xLua,
and the editor suite runs on Unity's Mono only. This check compiles
Assets/XLua/Core and Assets/XLua/Src without XLUA_GENERAL against the
UnityEngine stubs of Test/Native/DocSamples, as a player and as the Editor
(UNITY_EDITOR), and a test assembly (DocSamples/UnityPath.cs) with the source
generator and without it, and runs each on the .NET runtime and on Mono. A
player without generated bindings cannot make [CSharpCallLua] delegates, so
that combination is left out. The minimal preset, which has no reflection
fallback, runs DocSamples/UnityPathMinimal.cs: a player with the bindings that
the FAQ gives for the members of Type objects.

It does not replace a Unity editor: no engine, no asmdefs, no IL2CPP, and .NET
instead of Unity's own CoreCLR.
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

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "Tools"))
import build_source_generator  # noqa: E402

p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--plugin", type=Path, required=True)
p.add_argument("--output", type=Path, required=True)
p.add_argument("--runtime", choices=["dotnet", "mono", "both"], default="both")
p.add_argument("--mono", default="mono")
p.add_argument("--timeout", type=int, default=120, help="seconds for each compiler run and each run of the test")
a = p.parse_args()
out = a.output.resolve()
out.mkdir(parents=True, exist_ok=True)
analyzer = build_source_generator.build(out / "source-gen-build")
dotnet = build_source_generator.dotnet_path()
environment = build_source_generator.dotnet_environment()
sdk = Path(dotnet).resolve().parent
csc = sorted(sdk.glob("sdk/*/Roslyn/bincore/csc.dll"))[-1]
VERSIONS = ["UNITY_5_3_OR_NEWER", "UNITY_2017_1_OR_NEWER", "UNITY_2019_1_OR_NEWER", "UNITY_2021_3_OR_NEWER"]
# (name, defines, with the source generator, the test)
BUILDS = [("player", ["UNITY_STANDALONE"], True, "UnityPath.cs"),
          ("editor", ["UNITY_EDITOR", "UNITY_STANDALONE"], True, "UnityPath.cs"),
          ("editor-reflection", ["UNITY_EDITOR", "UNITY_STANDALONE"], False, "UnityPath.cs"),
          ("player-minimal", ["UNITY_STANDALONE", "XLUA_PRESET_MINIMAL"], True, "UnityPathMinimal.cs")]


def run(cmd, env, cwd=REPO):
    proc = subprocess.Popen([str(c) for c in cmd], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=env,
                            cwd=cwd, errors="backslashreplace", start_new_session=True)
    try:
        output, _ = proc.communicate(timeout=a.timeout)
    except subprocess.TimeoutExpired:
        os.killpg(proc.pid, signal.SIGKILL)
        output, _ = proc.communicate()
        sys.exit("%s\ntimed out after %d s: %s" % (output[-4000:], a.timeout, cmd[-1]))
    return proc.returncode, output


def compile_cs(dest, files, refs, defines, generate=True, library=True):
    lines = ["-nologo", "-nostdlib", "-unsafe", "-langversion:9", "-optimize", "-target:" + ("library" if library else "exe"),
             "-define:" + ";".join(defines), "-nowarn:0067,0108,0162,0168,0169,0219,0414,0618,0649,1591", "-out:" + str(dest)] \
        + (["-analyzer:" + str(analyzer)] if generate else []) + ["-r:" + str(r) for r in refs] + [str(f) for f in files]
    rsp = dest.with_suffix(".rsp")
    rsp.write_text("\n".join('"%s"' % l if " " in l else l for l in lines) + "\n", encoding="utf-8")
    code, output = run([dotnet, csc, "-noconfig", "@" + str(rsp)], environment)
    if code != 0 or re.search(r"warning (CS8032|CS8784|CS8785|CS9057)|(error|warning) XLSG", output):
        sys.exit(output + "\n%s does not compile" % dest)


def sources(folder):
    folder = REPO / folder
    return [f for f in sorted(folder.rglob("*.cs")) if "Editor" not in f.relative_to(folder).parts]


runtimes = {}
if a.runtime in ("dotnet", "both"):
    pack = sorted(sdk.glob("packs/Microsoft.NETCore.App.Ref/*/ref/net*"))[-1]
    runtimes["dotnet"] = sorted(pack.glob("*.dll"))
if a.runtime in ("mono", "both"):
    api = Path(shutil.which(a.mono)).resolve().parents[1] / "lib/mono/4.5"
    runtimes["mono"] = [api / n for n in ["mscorlib.dll", "System.dll", "System.Core.dll", "Facades/netstandard.dll"]]
failed = []
for runtime, framework in runtimes.items():
    for name, defines, generate, test_source in BUILDS:
        work = out / (runtime + "-" + name)
        shutil.rmtree(work, ignore_errors=True)
        work.mkdir()
        # CodeEmit asks for this symbol, which every .NET SDK build has, before it uses .NET's Reflection.Emit API.
        defines = VERSIONS + defines + (["NET5_0_OR_GREATER"] if runtime == "dotnet" else [])
        stubs, core, bridge, test = [work / n for n in ["UnityEngine.dll", "XLua.Core.dll", "XLua.dll", "Assembly-CSharp.exe"]]
        here = REPO / "Test/Native/DocSamples"
        compile_cs(stubs, [here / "UnityStubs.cs"], framework, defines, False)
        compile_cs(core, sources("Assets/XLua/Core"), framework + [stubs], defines, generate)
        compile_cs(bridge, sources("Assets/XLua/Src"), framework + [stubs, core], defines, generate)
        compile_cs(test, [here / test_source], framework + [stubs, core, bridge], defines, generate, False)
        shutil.copy2(a.plugin, work / a.plugin.name)
        env = dict(environment)
        for key in ["LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH"]:
            env[key] = str(work) + os.pathsep + env.get(key, "")
        if runtime == "dotnet":
            versions = [d.name for d in sdk.glob("shared/Microsoft.NETCore.App/*")]
            version = max(versions, key=lambda v: [int(n) for n in re.findall(r"\d+", v)])  # 10.0 is newer than 8.0
            test.with_suffix(".runtimeconfig.json").write_text(json.dumps({"runtimeOptions": {
                "tfm": framework[0].parent.name, "framework": {"name": "Microsoft.NETCore.App", "version": version}}}))
            cmd = [dotnet, "exec", test]
        else:
            cmd = [a.mono, "--debug", test]
        code, output = run(cmd, env, work)
        # Play mode of an IL2CPP project names the first type without generated bindings once; this player is no development build.
        hints = output.count("has no generated bindings")
        ok = code == 0 and "XLUA_UNITY_PATH_OK" in output and output.count("LUA: from Lua") >= 1 and hints == (1 if "UNITY_EDITOR" in defines else 0)
        print("%s %s: %s\n%s" % (runtime, name, "ok" if ok else "FAILED", output.splitlines()[0] if ok else output), flush=True)
        if not ok:
            failed.append(work.name)
if failed:
    sys.exit("xLua's Unity code path fails: " + ", ".join(failed))
print("XLUA_UNITY_PATH_PASS: %d builds on %s" % (len(BUILDS) * len(runtimes), " and ".join(runtimes)))
