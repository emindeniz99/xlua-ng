"""Run xLua the way a CoreCLR editor does across code reloads, on plain .NET.

Unity 7's editor and desktop players run on CoreCLR. A code reload there
unloads a collectible AssemblyLoadContext instead of an AppDomain, static
fields are not reset when play mode starts, a delegate that only native code
points at is collected, and an exception that leaves a native callback ends
the process. This script checks those points without Unity:

  XLua.Mini.dll               the runtime, from the source list of
                              General/vs2013/XLua.Mini.csproj (XLUA_GENERAL)
  CoreClrReloadPayload.dll    Test/Native/CoreClrReload/Payload.cs
  CoreClrReloadHost.dll       Test/Native/CoreClrReload/Host.cs

The host loads the first two from bytes into a collectible context, runs one
mode of the payload, unloads the context and fails unless the garbage
collector frees it; then it loads them again, several rounds in one process.
libxlua stays loaded for the whole process, as a native plugin does in Unity.

Modes: idle and state (the harness: no xLua code, and one empty LuaEnv),
bridge (scripts, reflection, Reflection.Emit bridges, delegates), access
(emitted bridges for an internal interface and internal and private delegate
types, which CoreCLR checks and Mono does not), linger (older code still
loaded while the new code runs), throw (an exception from every kind of C# callback), twice (two runs without
a reload), forgotten (an env that is never disposed, the statics of a play
mode that did not clean up; its context is expected to stay alive only until
the env is finalized), threads (an env on each of four threads) and, with a
plugin built with XLUA_LUASCRIPT=ON (--luascript), luascript (the dispatcher,
the resolver and the watchdog thread).

With --source-gen the payload is compiled with the xLua source generator:
its bridges are then generated code, as in a Unity project, and the first
LuaEnv of each context registers them.

Everything is compiled with the .NET SDK at --langversion (default 14, the
version Unity 7 compiles with) and without the SDK's own defines
(NET5_0_OR_GREATER, NET10_0 and so on): Unity passes its own set, and which
of them Unity 7 defines is not known, so the runtime must not need any. Each process runs in its own process group
under --timeout seconds.
"""
import argparse
import html
import os
from pathlib import Path
import shutil
import signal
import subprocess
import sys
import xml.etree.ElementTree as ET

repo = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(repo / "Tools"))
from build_source_generator import dotnet_environment  # noqa: E402

p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--plugin", type=Path, required=True, help="libxlua for this host")
p.add_argument("--output", type=Path, required=True, help="build and log folder")
p.add_argument("--dotnet", help="the dotnet executable (default: mise.toml's, else PATH)")
p.add_argument("--framework", help="target framework (default: the SDK's own, e.g. net10.0)")
p.add_argument("--langversion", default="14", help="C# language version of all three assemblies")
p.add_argument("--luascript", action="store_true", help="the plugin has XLUA_LUASCRIPT=ON: also run the luascript mode")
p.add_argument("--source-gen", type=Path, help="XLua.SourceGenerator.dll (Tools/build_source_generator.py): compile "
               "the payload with the source generator, so that its bridges are generated code and not emitted")
p.add_argument("--define", action="append", default=[], help="another scripting define for the runtime and the payload")
p.add_argument("--mode", action="append", help="run only this mode (repeatable)")
p.add_argument("--keep", action="store_true", help="control: a context that is not collectible and never unloads")
p.add_argument("--rounds", type=int, default=3, help="reloads per mode")
p.add_argument("--timeout", type=int, default=600, help="seconds for each process")
a = p.parse_args()

out = a.output.resolve()
plugin = a.plugin.resolve()
env = dotnet_environment()
env.update({"DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1", "MSBUILDDISABLENODEREUSE": "1",
            "DOTNET_CLI_HOME": str(out / "dotnet-home"),
            "NUGET_PACKAGES": os.environ.get("NUGET_PACKAGES", str(out / "nuget"))})


def find_dotnet():
    if a.dotnet:
        return a.dotnet
    mise = shutil.which("mise")
    if mise:
        found = subprocess.run([mise, "which", "dotnet"], cwd=repo, stdout=subprocess.PIPE,
                               stderr=subprocess.DEVNULL, text=True).stdout.strip()
        if found and Path(found).is_file():
            env["DOTNET_ROOT"] = str(Path(found).parent)
            return found
    found = shutil.which("dotnet")
    if not found:
        raise SystemExit("no .NET SDK: run `mise install dotnet`, put dotnet on PATH, or pass --dotnet")
    return found


def run(cmd, log, check=True):
    """Runs cmd in its own process group; a timeout kills the whole group."""
    cmd = [str(c) for c in cmd]
    print("+", " ".join(cmd), flush=True)
    with open(log, "w") as stdout:
        process = subprocess.Popen(cmd, cwd=out, env=env, stdout=stdout, stderr=subprocess.STDOUT,
                                   start_new_session=True)
        try:
            code = process.wait(timeout=a.timeout)
        except subprocess.TimeoutExpired:
            os.killpg(process.pid, signal.SIGKILL)
            process.wait()
            print(Path(log).read_text(errors="replace")[-3000:])
            raise SystemExit("timeout after %d s: %s" % (a.timeout, " ".join(cmd)))
    text = Path(log).read_text(errors="replace")
    if check and code:
        print(text[-6000:])
        raise SystemExit("exit code %d: %s" % (code, " ".join(cmd)))
    return code, text


dotnet = find_dotnet()
out.mkdir(parents=True, exist_ok=True)
sdk = subprocess.run([dotnet, "--version"], cwd=out, stdout=subprocess.PIPE, text=True, check=True,
                     env=env).stdout.strip()
framework = a.framework or "net%d.0" % int(sdk.split(".")[0])
print("XLUA_DOTNET_SDK:", sdk, framework, "C#", a.langversion, flush=True)
projects = out / "projects"
bin_dir = out / "bin"
for folder in (projects, bin_dir):
    shutil.rmtree(folder, ignore_errors=True)
    folder.mkdir()


def build(name, output_type, files, defines, references=(), analyzer=None):
    folder = projects / name
    folder.mkdir()
    (folder / (name + ".csproj")).write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>%s</TargetFramework>
    <OutputType>%s</OutputType>
    <AssemblyName>%s</AssemblyName>
    <LangVersion>%s</LangVersion>
    <EnableDefaultItems>false</EnableDefaultItems>
    <ImplicitUsings>disable</ImplicitUsings>
    <Nullable>disable</Nullable>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <DefineConstants>%s</DefineConstants>
    <DisableImplicitFrameworkDefines>true</DisableImplicitFrameworkDefines>
    <Optimize>true</Optimize>
    <DebugType>portable</DebugType>
    <GenerateAssemblyInfo>false</GenerateAssemblyInfo>
    <EnableNETAnalyzers>false</EnableNETAnalyzers>
    <NoWarn>$(NoWarn);CS0108;CS0114;CS0162;CS0168;CS0169;CS0219;CS0414;CS0618;CS0649;CS0659;CS0660;CS0661;CS0672;CS1717;CS8981;SYSLIB0050;SYSLIB0051</NoWarn>
    <SatelliteResourceLanguages>en</SatelliteResourceLanguages>
    <UseAppHost>false</UseAppHost>
    <OutputPath>%s/</OutputPath>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
  </PropertyGroup>
  <ItemGroup>
%s%s%s  </ItemGroup>
</Project>
""" % (framework, output_type, name, a.langversion, ";".join(defines), html.escape(str(bin_dir / name)),
       ('    <Analyzer Include="%s" />\n' % html.escape(str(analyzer.resolve()))) if analyzer else "",
       "".join('    <Compile Include="%s" />\n' % html.escape(str(f)) for f in files),
       "".join('    <Reference Include="%s"><Private>false</Private></Reference>\n' % html.escape(str(r))
               for r in references)))
    run([dotnet, "build", folder / (name + ".csproj"), "-nologo", "-v:q", "-clp:ErrorsOnly", "-nodeReuse:false"],
        out / ("build-%s.log" % name))
    return bin_dir / name / (name + ".dll")


project = repo / "General/vs2013/XLua.Mini.csproj"
runtime_sources = [(project.parent / x.attrib["Include"].replace("\\", "/")).resolve()
                   for x in ET.parse(project).iter() if x.tag.endswith("}Compile")]
defines = ["XLUA_GENERAL"] + (["XLUA_LUASCRIPT"] if a.luascript else []) + a.define
fixtures = repo / "Test/Native/CoreClrReload"
runtime = build("XLua.Mini", "Library", runtime_sources, defines)
payload = build("CoreClrReloadPayload", "Library", [fixtures / "Payload.cs"],
                defines + (["XLUA_RELOAD_SOURCE_GEN"] if a.source_gen else []), [runtime], a.source_gen)
host = build("CoreClrReloadHost", "Exe", [fixtures / "Host.cs"], [])
# The context loads both from one folder; the host does not reference them.
load = bin_dir / "load"
load.mkdir()
shutil.copy(runtime, load)
shutil.copy(payload, load)

modes = a.mode or ["idle", "state", "bridge", "access", "throw", "twice", "threads", "forgotten", "linger"] + (["luascript"] if a.luascript else [])
if a.source_gen and not a.mode:
    # `access` is about emitted bridges. With generated bindings an internal
    # [CSharpCallLua] interface has no bridge at all, on Mono too
    # (docs/research/2026-12-24-independent-review.md).
    modes.remove("access")
failed = []
for mode in modes:
    code, text = run([dotnet, host, load, plugin, mode, a.rounds] + (["keep"] if a.keep else []), out / ("reload-%s.log" % mode), check=False)
    print(text[-3000:], flush=True)
    if code != 0 or ("XLUA_CORECLR_RELOAD_PASS " + mode) not in text:
        failed.append("%s (exit code %d)" % (mode, code))
if failed:
    raise SystemExit("XLUA_CORECLR_RELOAD_FAILED: " + ", ".join(failed))
print("XLUA_CORECLR_RELOAD_PASS: %s, %d reloads each, %s, C# %s" % (", ".join(modes), a.rounds, framework, a.langversion))
