#!/usr/bin/env python3
"""Run the general Lua suite, or a program of yours, as IL2CPP code on Linux x64 without a Unity editor.

    python3 Test/UnityMatrix/il2cpp_linux.py --unity-data DATA --unity-version 6000.0.85f1 \\
        --plugin build/libxlua.so --output DIR [--stripping High] [--define XLUA_PRESET_MINIMAL]

The UPM package (Tools/make_upm_package.py) is compiled by its asmdefs with the
editor's own Roslyn and engine assemblies, stripped with its UnityLinker and
the link.xml that xLua's editor code gives the build, converted by its il2cpp,
compiled with clang and run with a real libxlua.so. No licence is used, and
nothing of Unity is copied into the repository. What this does not have is
the engine: Il2cppLinux/Icalls.c answers the few engine calls that xLua makes.
So it says nothing about players, phones, scenes or the editor's own steps.

DATA is Editor/Data of an unpacked editor image with il2cpp, MonoBleedingEdge
and PlaybackEngines/LinuxStandaloneSupport.

--csc and --tools replace the editor's compiler and its il2cpp/build/deploy
folder (then run with `dotnet`). The 2021.3 images need both: their tools want
OpenSSL 1.1, and the Linux compiler of 2021.3 is Roslyn 3.9, which cannot load
the source generator (docs/design/release.md); a newer editor's csc.dll is
what the macOS editor of 2021.3 has.

--no-source-gen builds the package without the generator, --main FILE compiles
FILE, which has `static class Game { public static void Run() }`, instead of
the suite; repeat it for more files. Il2cppLinux/Stripped.cs checks at Medium and High what xLua keeps
for a game that marks nothing. --link-only stops after stripping; the assemblies are in
DIR/linked. The first C++ build takes about half an hour with two jobs.

--ninja compiles with clang and ninja, and ccache where it is installed, in place
of Unity's driver (il2cpp_compile.py). 2021.3 needs it: its driver does not end.
"""
import argparse
import os
from pathlib import Path
import re
import shlex
import shutil
import subprocess
import sys

here = Path(__file__).resolve().parent
repo = here.parents[1]
sys.path.insert(0, str(here))
sys.path.insert(0, str(repo / "Tools"))
import il2cpp_compile  # noqa: E402
import il2cpp_suite  # noqa: E402
import presets  # noqa: E402

RULE_SETS = {"Minimal": "Minimal", "Low": "Conservative", "Medium": "Aggressive", "High": "Experimental"}

p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--unity-data", type=Path, required=True)
p.add_argument("--unity-version", required=True)
p.add_argument("--plugin", type=Path, required=True, help="libxlua.so for Linux x64")
p.add_argument("--output", type=Path, required=True)
p.add_argument("--stripping", choices=RULE_SETS, default="Minimal")
p.add_argument("--define", action="append", default=[])
p.add_argument("--no-source-gen", action="store_true")
p.add_argument("--main", type=Path, action="append")
p.add_argument("--link-only", action="store_true")
p.add_argument("--csc", type=Path)
p.add_argument("--tools", type=Path)
p.add_argument("--keep-game", action="store_true", help="with --main: keep every member of its files")
p.add_argument("--ninja", action="store_true")
p.add_argument("--gc-check", action="store_true", help="look for missing write barriers while the program runs; Il2cppLinux/GcCheck.cpp says how")
p.add_argument("--jobs", type=int, default=2)
p.add_argument("--incremental", type=int, metavar="MS", help="the time slice of Unity's incremental collector, which its projects turn on; without it a collection is done at once")
p.add_argument("--timeout", type=int, default=1800, help="seconds the program may run")
a = p.parse_args()

data, out = a.unity_data.resolve(), a.output.resolve()
out.mkdir(parents=True, exist_ok=True)
managed = data / "PlaybackEngines/LinuxStandaloneSupport/Variations/il2cpp/Managed"
aot = data / "MonoBleedingEdge/lib/mono/unityaot-linux"
csc = a.csc or data / "DotNetSdkRoslyn/csc.dll"


def run(cmd, log=None, **kwargs):
    cmd = [str(c) for c in cmd]
    if log is None:
        return subprocess.run(cmd, check=True, **kwargs)
    with open(log, "w") as f:
        done = subprocess.run(cmd, stdout=f, stderr=subprocess.STDOUT, **kwargs)
    if done.returncode:
        text = Path(log).read_text(errors="replace")
        errors = [x for x in text.splitlines() if "error" in x.lower()][:20]
        sys.exit("%s failed; see %s\n%s" % (Path(cmd[0]).name, log, "\n".join(errors) or text[-2000:]))
    return done


def tool(name):
    return ["dotnet", a.tools / (name + ".dll")] if a.tools else [data / "il2cpp/build/deploy" / name]


def fresh(name):
    shutil.rmtree(out / name, ignore_errors=True)
    (out / name).mkdir()
    return out / name


# ---- the package
package = out / "package"
shutil.rmtree(package, ignore_errors=True)
run([sys.executable, repo / "Tools/make_upm_package.py", "--output", package, "--no-samples", "--no-webgl",
     "--plugin", "x86_64/libxlua.so=%s" % a.plugin.resolve()]
    + ([] if a.no_source_gen else ["--source-gen", out / "source-generator"]), log=out / "package.log")
analyzer = package / "Runtime/Analyzers/XLua.SourceGenerator.dll"

# ---- compile as Unity does for an IL2CPP player
dlls = fresh("in")
major, minor = (int(x) for x in re.match(r"(\d+)\.(\d+)", a.unity_version).groups())
versions = ["UNITY_%d_%d_OR_NEWER" % v for v in
            [(5, 3), (2017, 1), (2018, 1), (2019, 1), (2020, 1), (2021, 1), (2021, 2), (2021, 3), (2022, 1), (2022, 2),
             (2022, 3), (2023, 1), (2023, 2), (6000, 0), (6000, 1), (6000, 2), (6000, 3)] if v <= (major, minor)]
defines = versions + ["UNITY_64", "UNITY_STANDALONE", "UNITY_STANDALONE_LINUX", "ENABLE_IL2CPP", "NET_STANDARD_2_1",
                      "NET_STANDARD", "NETSTANDARD", "NETSTANDARD2_1", "CSHARP_7_3_OR_NEWER"] + a.define
netstandard = [data / "NetStandard/ref/2.1.0/netstandard.dll"] + sorted((data / "NetStandard/compat/2.1.0/shims").rglob("*.dll"))
engine = sorted(managed.glob("UnityEngine*.dll"))


def compile_assembly(name, sources, refs=(), target="library", analyze=True):
    generated = fresh("generated-" + name)
    dest = dlls / (name + (".exe" if target == "exe" else ".dll"))
    lines = ["-nologo", "-noconfig", "-nostdlib", "-unsafe", "-langversion:9.0", "-optimize+", "-debug:portable",
             "-target:" + target, "-out:%s" % dest, "-define:" + ";".join(defines), "-generatedfilesout:%s" % generated]
    lines += ["-r:%s" % r for r in netstandard + engine + [dlls / (r + ".dll") for r in refs]]
    if analyze and analyzer.is_file():
        lines.append("-analyzer:%s" % analyzer)
    lines += [str(s) for s in sources]
    rsp = out / (name + ".rsp")
    rsp.write_text("\n".join('"%s"' % x for x in lines) + "\n")
    run(["dotnet", csc, "@%s" % rsp], log=out / (name + ".csc.log"))
    if re.search(r"warning (CS8032|CS8784|CS8785|CS9057)|error", (out / (name + ".csc.log")).read_text()):
        sys.exit("the source generator did not run for %s; see %s.csc.log (--csc)" % (name, name))
    return generated


def cs(folder, skip="Editor"):
    return sorted(f for f in folder.rglob("*.cs") if skip not in f.relative_to(folder).parts)


compile_assembly("XLua.Core", cs(package / "Core"), analyze=False)
generated = [compile_assembly("XLua", cs(package / "Runtime"), ["XLua.Core"])]
if a.main:
    sources = [f.resolve() for f in a.main]
else:
    project = fresh("project")
    shutil.copytree(repo / "Test/UnitTest/xLuaTest", project / "Assets/xLuaTest")
    il2cpp_suite.unity_fixtures(project, a.unity_version)
    sources = cs(project / "Assets/xLuaTest") + [here / "Il2cppLinux/Suite.cs"]
    if not a.no_source_gen:
        sources += [repo / "Test/Native/XLuaUnitTest.XLuaConfig.cs", here / "Il2cppSuite/XluaSuitePreserve.cs"]
game = compile_assembly("Assembly-CSharp", sources + [here / "Il2cppLinux/AssemblyInfo.cs"], ["XLua.Core", "XLua"])
generated.append(game)
compile_assembly("Host", [here / "Il2cppLinux/Host.cs"], ["XLua.Core", "XLua", "Assembly-CSharp"], "exe", analyze=False)
for f in list(managed.glob("*.dll")) + list(aot.glob("*.dll")) + list((aot / "Facades").glob("*.dll")):
    shutil.copy2(f, dlls)

# ---- strip as the editor does. xLua's editor code merges the fragments that the generator wrote into one link.xml
# (SourceGenChecks.cs, MergedLinkXml); here each is a file.
xmls = [out / "host.xml"]
# The suite reaches most of its fixtures through reflection, which a game keeps with [ReflectionUse].
xmls[0].write_text('<linker><assembly fullname="Host" preserve="all"/><assembly fullname="Assembly-CSharp" %s</assembly></linker>\n'
                   % ('><type fullname="Game" preserve="all"/>' if a.main and not a.keep_game else 'preserve="all">'))
for folder in generated:
    for f in folder.rglob("*LinkXml*.cs"):
        xml = re.search(r'const string Xml = @"(.*)";', f.read_text(encoding="utf-8"), re.S).group(1).replace('""', '"')
        xmls.append(out / ("link%d.xml" % len(xmls)))
        xmls[-1].write_text(xml, encoding="utf-8")
# What xLua keeps in every game (KeyIndexerXml and ValueTypesXml there).
kept = ["KeyIndexerXml"]
if "XLUA_NO_KEPT_VALUE_TYPES" not in a.define and "XLUA_NO_REFLECTION" not in a.define and \
        ("XLUA_PRESET_MINIMAL" not in a.define or "XLUA_REFLECTION" in a.define):
    kept.append("ValueTypesXml")
for name in kept:
    xmls.append(out / (name + ".xml"))
    xmls[-1].write_text(re.search(r'const string %s = @"(.*?)";' % name, (repo / "Assets/XLua/Src/Editor/SourceGenChecks.cs").read_text(encoding="utf-8"), re.S)
                        .group(1).replace('""', '"'), encoding="utf-8")
linked = fresh("linked")
args = ["--out=%s" % linked, "--search-directory=%s" % dlls, "--include-directory=%s" % dlls, "--dotnetruntime=il2cpp",
        "--dotnetprofile=unityaot-linux", "--use-editor-options", "--rule-set=" + RULE_SETS[a.stripping],
        "--platform=Linux", "--architecture=x64"]
args += ["--include-link-xml=%s" % x for x in xmls]
args += ["--include-unity-root-assembly=%s" % (dlls / n) for n in ("Host.exe", "Assembly-CSharp.dll", "XLua.dll", "XLua.Core.dll")]
if "--allowed-assembly" in subprocess.run([str(x) for x in tool("UnityLinker")] + ["--help"], stdout=subprocess.PIPE,
                                          stderr=subprocess.STDOUT, text=True).stdout:
    args += ["--allowed-assembly=%s" % f for f in sorted(dlls.iterdir()) if f.suffix in (".dll", ".exe")]
run(tool("UnityLinker") + args, log=out / "link.log")
print("XLUA_IL2CPP_LINUX_LINKED: %s, %d link.xml, %s" % (a.stripping, len(xmls), ", ".join(
    "%s %d bytes" % (n, (linked / n).stat().st_size) for n in ("Assembly-CSharp.dll", "XLua.dll", "XLua.Core.dll") if (linked / n).is_file())), flush=True)
if a.link_only:
    sys.exit(0)

# ---- C++, and the program. il2cpp looks for baselib in its own folder; the player folder has it, in Unity 6 as
# LLVM bitcode.
baselib = data / "il2cpp/build/baselib/release_linux64/baselib.a"
if not baselib.is_file():
    objects = fresh("baselib")
    run(["ar", "x", data / "PlaybackEngines/LinuxStandaloneSupport/Variations/linux64_player_nondevelopment_il2cpp/baselib.a"], cwd=objects)
    for o in sorted(objects.glob("*.o")):
        if o.read_bytes()[:2] == b"BC":
            run(["clang", "-Wno-override-module", "-x", "ir", "-c", "-O2", "-fPIC", o, "-o", str(o) + ".elf"])
        else:
            shutil.copy2(o, str(o) + ".elf")
    baselib.parent.mkdir(parents=True, exist_ok=True)
    run(["ar", "rcs", baselib] + sorted(objects.glob("*.elf")))
fresh("cpp")
build = out / "build"
if a.gc_check and not (a.ninja and a.incremental):
    sys.exit("--gc-check needs --ninja and --incremental")
run(tool("il2cpp") + ["--convert-to-cpp", "--directory=%s" % linked, "--generatedcppdir=%s" % (out / "cpp"),
                      "--data-folder=%s" % (build / "Data"), "--dotnetprofile=unityaot-linux", "--platform=Linux",
                      "--architecture=x64", "--emit-null-checks", "--enable-array-bounds-check"]
    + ([] if a.ninja else ["--compile-cpp", "--libil2cpp-static", "--outputpath=%s" % (build / "app"), "--configuration=Release",
                           "--cachedirectory=%s" % (out / "cache"), "--jobs=%d" % a.jobs])
    + (["--incremental-g-c-time-slice=%d" % a.incremental] if a.incremental and not a.ninja else []), log=out / "il2cpp.log")
if a.ninja and il2cpp_compile.compile_program(data / "il2cpp", out / "cpp", build, a.jobs, out / "il2cpp.log", a.incremental, a.gc_check):
    sys.exit("the C++ did not compile; see %s" % (out / "il2cpp.log"))
shutil.copy2(a.plugin, build / "libxlua.so")
run(["cc", "-O1", "-shared", "-fPIC", here / "Il2cppLinux/Icalls.c", "-o", build / "libxlua_host.so", "-ldl"])
(out / "data").mkdir(exist_ok=True)
env = dict(os.environ, LD_LIBRARY_PATH=str(build))
for preset in presets.NATIVE:
    if presets.define(preset) in a.define:
        env.update({k: v or "," for k, v in presets.expect_env(preset).items()})
program = [build / "app", repo / "Test/UnitTest/StreamingAssets", out / "data"]
print("+ LD_LIBRARY_PATH=%s %s" % (build, shlex.join(str(x) for x in program)), flush=True)
with open(out / "run.log", "w") as f:
    status = subprocess.run([str(x) for x in program], stdout=f, stderr=subprocess.STDOUT, env=env, cwd=build, timeout=a.timeout).returncode
text = (out / "run.log").read_text(errors="replace")
if not a.main:
    print("\n".join(l for l in text.splitlines() if l.startswith("GC_CHECK")))
if a.main:
    print(text)
    sys.exit(status)
counts = {m: (int(n), int(ok)) for m, n, ok, *_ in il2cpp_suite.SUMMARY.findall(text)}
for mode, (ran, ok) in counts.items():
    print("%s: %d of %d passed" % (mode, ok, ran))
print("\n".join(sorted({x.strip() for x in text.splitlines() if (m := il2cpp_suite.CASE.match(x)) and m.group(2) not in ("Ok", "ok")})))
expected = il2cpp_suite.expected_tests()
if status or counts != {"normal": (expected, expected), "coroutine": (expected, expected)}:
    sys.exit("XLUA_IL2CPP_LINUX_FAIL: exit status %d, %r, expected %d; see %s" % (status, counts, expected, out / "run.log"))
print("XLUA_IL2CPP_LINUX_PASS: %d tests in each of two modes, Unity %s, %s stripping" % (expected, a.unity_version, a.stripping))
