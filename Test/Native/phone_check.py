"""The phone test of Test/MobileSmoke/PHONE.md without a phone, Unity or a Mac.

    python3 Test/Native/phone_check.py --plugin BUILD/libxlua.so --output DIR \\
        [--mono mono] [--unity-engine DIR]... [--netstandard DIR]

Compiles xLua as Unity does (its two assemblies, .NET Standard 2.1, C# 9, the
source generator) with Test/MobileSmoke/Phone on a stub of UnityEngine, and runs
the app on .NET and, with --mono, on Mono (without LuaScript): every check must pass, the summary, the
screen and the copied text must agree, and after a run that ended in the middle
of a check the next one must count it as failed and run the others. A step of the
bench or of the game that fails must be reported and leave no LuaEnv open. The plugin must have LuaScript
(-DXLUA_LUASCRIPT=ON), as the phone's has.

--unity-engine compiles the same files against real UnityEngine*.dll, with the
defines of an iOS and an Android player; give it once per Unity version.
--netstandard is the folder of the .NET Standard 2.1 reference assemblies, which
Mono and Unity need: NetStandard/ref/2.1.0 of an editor, or ref/netstandard2.1 of
the NuGet package NETStandard.Library.Ref 2.1.0.

It compiles the same files with the defines of an IL2CPP player of Unity 2021.3 too
and fails when the assemblies hold an IL instruction that its il2cpp cannot
convert (Il2cppInstructions.cs), since that stops the build of the whole game.

It also runs phone.py's own tests: its commands in --dry-run and its messages
for each thing that can be missing (Test/MobileSmoke/test_phone.py).

What this cannot show: IL2CPP, stripping, the phone's own stacks and signals.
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
p.add_argument("--mono", help="also run on this Mono executable")
p.add_argument("--unity-engine", type=Path, action="append", default=[], help="a folder with UnityEngine*.dll")
p.add_argument("--netstandard", type=Path, help="with --unity-engine and --mono: the folder of netstandard.dll")
p.add_argument("--timeout", type=int, default=300, help="seconds for each compiler run and each run of the app")
a = p.parse_args()
if (a.unity_engine or a.mono) and not (a.netstandard and (a.netstandard / "netstandard.dll").is_file()):
    p.error("--unity-engine and --mono need --netstandard, the folder of netstandard.dll")
standard = sorted(a.netstandard.glob("*.dll")) if a.netstandard else []
out = a.output.resolve()
out.mkdir(parents=True, exist_ok=True)
analyzer = build_source_generator.build(out / "source-gen-build")
dotnet = build_source_generator.dotnet_path()
environment = build_source_generator.dotnet_environment()
sdk = Path(dotnet).resolve().parent
csc = sorted(sdk.glob("sdk/*/Roslyn/bincore/csc.dll"))[-1]
net = sorted(sorted(sdk.glob("packs/Microsoft.NETCore.App.Ref/*/ref/net*"))[-1].glob("*.dll"))
UNITY = ["UNITY_5_3_OR_NEWER", "UNITY_2018_3_OR_NEWER", "UNITY_2019_1_OR_NEWER", "UNITY_2020_1_OR_NEWER", "UNITY_2021_1_OR_NEWER",
         "UNITY_2021_3_OR_NEWER", "NET_STANDARD", "NET_STANDARD_2_1"]
SCRIPT = ["XLUA_LUASCRIPT"]
STRICT = ["XLUA_STRICT_ARGUMENTS"]   # as MobileSmoke/prepare.py


def run(cmd, cwd=REPO, env=environment):
    proc = subprocess.Popen([str(c) for c in cmd], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=env,
                            cwd=cwd, errors="backslashreplace", start_new_session=True)
    try:
        output, _ = proc.communicate(timeout=a.timeout)
    except subprocess.TimeoutExpired:
        os.killpg(proc.pid, signal.SIGKILL)
        output, _ = proc.communicate()
        sys.exit("%s\ntimed out after %d s: %s" % (output[-4000:], a.timeout, cmd[-1]))
    return proc.returncode, output


def runtime_sources(folder):
    return [f for f in sorted((REPO / folder).rglob("*.cs")) if "Editor" not in f.relative_to(REPO / folder).parts]


def compile_cs(dest, files, refs, defines, extra):
    lines = ["-nologo", "-nostdlib", "-langversion:9.0", "-define:" + ";".join(UNITY + defines), "-out:" + str(dest),
             "-analyzer:" + str(analyzer), *extra] + ["-r:" + str(r) for r in refs] + [str(f) for f in files]
    rsp = dest.with_suffix(".rsp")
    rsp.write_text("\n".join('"%s"' % l if " " in l else l for l in lines) + "\n", encoding="utf-8")
    code, output = run([dotnet, csc, "-noconfig", "@" + str(rsp)])
    if code != 0:
        sys.exit("%s does not compile:\n%s" % (dest.name, output[-6000:]))
    return output


def compile_app(work, engine, defines, extra_sources, options):
    shutil.rmtree(work, ignore_errors=True)
    work.mkdir(parents=True)
    core, xlua, app = work / "XLua.Core.dll", work / "XLua.dll", work / "Assembly-CSharp.dll"
    compile_cs(core, runtime_sources("Assets/XLua/Core"), engine, defines, ["-target:library", "-unsafe", "-warn:0"])
    compile_cs(xlua, runtime_sources("Assets/XLua/Src"), engine + [core], defines + STRICT, ["-target:library", "-unsafe", "-warn:0"])
    # A warning in the phone test is an error, the generator's included.
    compile_cs(app, sorted((REPO / "Test/MobileSmoke/Phone").glob("*.cs")) + [REPO / "Test/FrameGarbage/World.cs"] + extra_sources, engine + [core, xlua], defines,
               options + ["-warnaserror+", "-nowarn:XLSG015,0067,0414"])   # the boxed structs and unused parts of World.cs
    return app


def lines_of(text, start):
    return [l for l in text.splitlines() if l.startswith(start)]


for engine in a.unity_engine:
    dlls = sorted(engine.glob("UnityEngine*.dll"))
    if not dlls:
        sys.exit("no UnityEngine*.dll in " + str(engine))
    for platform in ["UNITY_IOS", "UNITY_ANDROID"]:
        compile_app(out / "unity" / platform, dlls + standard, [platform, "ENABLE_IL2CPP"] + SCRIPT, [], ["-target:library"])
    print("compiles for iOS and Android against " + str(engine), flush=True)

versions = [d.name for d in sdk.glob("shared/Microsoft.NETCore.App/*")]
version = max(versions, key=lambda v: [int(n) for n in re.findall(r"\d+", v)])
runtime_config = json.dumps({"runtimeOptions": {
    "tfm": "net" + ".".join(version.split(".")[:2]), "framework": {"name": "Microsoft.NETCore.App", "version": version}}})
# A LuaJIT library has no LuaScript: its app leaves the define out, and those 4 checks say NOT RUN, as the 2 with limits do.
library = a.plugin.read_bytes()
luajit = b"LuaJIT 2.1,preset=" in library
hosts = [(".NET " + version, [dotnet, "exec"], net, SCRIPT if b"luascript=on" in library else [])]
if a.mono:
    mono = Path(shutil.which(a.mono) or sys.exit("no Mono executable: " + a.mono)).resolve()
    # Without LuaScript: mono-project.com's Mono lacks ReadOnlySpan<T>.GetPinnableReference() of .NET Standard 2.1.
    hosts.append(("Mono", [mono], standard, []))
phone = REPO / "Test/MobileSmoke/Phone"
expected = len(re.findall(r"new PhoneCheck\(", (phone / "PhoneChecks.cs").read_text(encoding="utf-8") + (phone / "PhoneTest.cs").read_text(encoding="utf-8")))
bench = (phone / "PhoneBench.cs").read_text(encoding="utf-8")
timed = len(re.findall(r"\{ \"[a-z ]+\", \"", bench)) + len(re.findall(r"\{ \"game_", bench)) + bench.count("        Add(\"")
for name, command, framework, defines in hosts:
    work = out / "host" / name.split()[0].strip(".")
    stubs = out / "stubs" / work.name / "UnityEngine.dll"
    stubs.parent.mkdir(parents=True, exist_ok=True)
    compile_cs(stubs, [REPO / "Test/Native/DocSamples/UnityStubs.cs", REPO / "Test/Native/PhoneCheck/PhoneStubs.cs"], framework, [],
               ["-target:library", "-unsafe", "-warn:0"])
    app = compile_app(work, framework + [stubs], defines, [REPO / "Test/Native/PhoneCheck/PhoneHost.cs"], ["-target:exe"])
    shutil.copy2(stubs, work)
    shutil.copy2(a.plugin, work / a.plugin.name)
    (work / "Resources").mkdir(exist_ok=True)
    for script in ["normal", "careful"]:
        shutil.copy2(REPO / ("Test/FrameGarbage/%s.lua" % script), work / ("Resources/phone-%s.txt" % script))
    shutil.copy2(REPO / "Test/MobileSmoke/games.lua", work / "Resources/phone-games.txt")
    app.with_suffix(".runtimeconfig.json").write_text(runtime_config)
    result = work / "persistent/xlua-phone-result.txt"
    env = dict(environment)
    for key in ["LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH"]:
        env[key] = str(work) + os.pathsep + env.get(key, "")
    starts = set()
    for crashed in [None, "Deep recursion"]:
        shutil.rmtree(result.parent, ignore_errors=True)
        if crashed:
            # As the app leaves the file when the process ends inside a check.
            result.parent.mkdir()
            result.write_text("XLUA_PHONE_BUILD x\nRUNNING Lua starts\nPASS Lua starts\nRUNNING %s\n" % crashed)
        code, output = run(command + [app], work, env)
        text = result.read_text(encoding="utf-8") if result.is_file() else ""
        passed = expected - bool(crashed)
        not_run = (0 if defines else 4) + (2 if luajit else 0)
        counts = "%d passed, %d failed" % (passed - not_run, bool(crashed))
        verdict = ("FAIL" if crashed else "PASS") + (", %d not run" % not_run if not_run else "")
        problems = []
        if code != 0 or not any(l.startswith("XLUA_PHONE_RESULT %s: %s, " % (verdict, counts)) for l in text.splitlines()):
            problems.append("exit code %d, or not %s: %s" % (code, verdict, counts))
        if len(lines_of(text, "PASS ")) + len(lines_of(text, "NOT RUN Lua")) != passed or len(lines_of(text, "BENCH ")) != timed \
                or len(lines_of(text, "FRAMES ")) != 2:
            problems.append("%d PASS, %d BENCH and %d FRAMES lines" % tuple(len(lines_of(text, k + " ")) for k in ["PASS", "BENCH", "FRAMES"]))
        starts.update(lines_of(text, "XLUA_PHONE_START "))
        if len(starts) != (2 if crashed else 1):
            problems.append("the start's own line: %s" % starts)
        for line in ["COPY equals the file", "SCREEN %s|%s|" % (verdict, counts),
                     "FIRST ROW FAIL %s: the app ended during this check" % crashed if crashed else "FIRST ROW PASS "]:
            if line not in output:
                problems.append("missing: " + line)
        if problems:
            sys.exit("%s: %s\n%s" % (name, "; ".join(problems), output[-6000:]))
        if not crashed:
            print("%s: %s" % (name, lines_of(text, "XLUA_PHONE_RESULT")[0]), flush=True)
            print("\n".join("  " + l for l in lines_of(text, "BENCH ") + lines_of(text, "FRAMES ") + lines_of(text, "MEMORY ") + [l for l in lines_of(text, "PASS ") if "(" in l]), flush=True)
    # A step that fails, in the bench and in the first game: its message is in the file, and its LuaEnv closes, which runs __gc.
    says = "\nlocal function gc() print('closed %s') end\nif newproxy then kept = newproxy(true) getmetatable(kept).__gc = gc " \
           "else kept = setmetatable({}, { __gc = gc }) end\n"
    planted = {"games": says % "the bench" + "function games.game_parse() error('planted') end\nreturn games",
               "normal": says % "the game" + "local n, step = 0, frame\nfunction frame(dt) n = n + 1 if n == 62 then error('planted') end step(dt) end\n"}
    for script, more in planted.items():
        resource = work / ("Resources/phone-%s.txt" % script)
        whole = resource.read_text(encoding="utf-8").rstrip()
        resource.write_text((whole[:-len("return games")] if script == "games" else whole) + more, encoding="utf-8")
    shutil.rmtree(result.parent)
    code, output = run(command + [app], work, env)
    text = result.read_text(encoding="utf-8")
    if code != 0 or [len(lines_of(text, k)) for k in ["FAIL bench: ", "FAIL frames as usual: ", "FRAMES "]] != [1, 1, 1] or text.count("planted") != 2 \
            or "closed the bench" not in output or "closed the game" not in output:
        sys.exit("%s: a step that fails is not reported, or leaves its LuaEnv open:\n%s" % (name, output[-6000:]))

player = compile_app(out / "il2cpp-2021", net + [out / "stubs/NET/UnityEngine.dll"], ["UNITY_IOS", "ENABLE_IL2CPP"] + SCRIPT, [],
                     ["-target:library"])
search = out / "Il2cppInstructions.dll"
compile_cs(search, [REPO / "Test/Native/Il2cppInstructions.cs"], net, [], ["-target:exe", "-warn:0"])
search.with_suffix(".runtimeconfig.json").write_text(runtime_config)
code, output = run([dotnet, "exec", search] + sorted(player.parent.glob("*.dll")))
print(output, end="", flush=True)
if code != 0:
    sys.exit("An IL2CPP player of Unity 2021.3 would not build.")

code, output = run([sys.executable, REPO / "Test/MobileSmoke/test_phone.py"])
if code != 0:
    sys.exit("test_phone.py:\n" + output[-6000:])
print("XLUA_PHONE_CHECK_PASS: %d checks%s, %s" % (expected, ", %d Unity versions" % len(a.unity_engine) if a.unity_engine else "",
                                                output.strip().splitlines()[-1]))
