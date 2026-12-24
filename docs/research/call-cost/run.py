"""Shows where the time of a call between C# and Lua goes, on Mono with generated code.

    python3 run.py CHECKOUT GENERATOR.dll libxlua.so WORK [CALLS]

Builds xLua and Calls.cs with the .NET SDK's csc as a release player has them
(XLUA_NO_BRIDGE_CHECKS, optimized), runs each call CALLS times (default 5,000,000)
under sampler.c, and prints for every call its time and the functions the samples
fell in. It does so twice: as Mono runs by default, and with
MONO_THREADS_SUSPEND=preemptive, where a P/Invoke does not tell the garbage collector
that it leaves C#. Needs mono, gcc, nm and DOTNET_ROOT. GENERATOR.dll comes from
Tools/build_source_generator.py.
"""
import bisect, os, re, subprocess, sys
import xml.etree.ElementTree as ET
from collections import Counter, defaultdict
from pathlib import Path

HERE = Path(__file__).resolve().parent
API = Path("/usr/lib/mono/4.5")


def csc(out, target, sources, references, extra):
    root = Path(os.environ["DOTNET_ROOT"])
    compiler = sorted(root.glob("sdk/*/Roslyn/bincore/csc.dll"))[-1]
    refs = [API / f for f in ("mscorlib.dll", "System.dll", "System.Core.dll", "Facades/netstandard.dll")] + references
    r = subprocess.run([str(root / "dotnet"), str(compiler), "-nologo", "-noconfig", "-nostdlib", "-unsafe", "-optimize+", "-warn:0", "-langversion:9",
                        "-define:XLUA_GENERAL;XLUA_NO_BRIDGE_CHECKS", "-target:" + target, "-out:" + str(out)] + ["-r:" + str(x) for x in refs] + extra + sources,
                       capture_output=True, text=True)
    if r.returncode:
        sys.exit(r.stdout)


def symbols(library):
    """(offset, name) of every function of the library, static ones too."""
    lines = subprocess.run(["nm", "--defined-only", str(library)], capture_output=True, text=True).stdout.splitlines()
    found = sorted((int(a, 16), name) for a, kind, name in (x.split(None, 2) for x in lines) if kind in "tTwW")
    return [a for a, _ in found], [name for _, name in found]


def main():
    checkout, generator, plugin, work = (Path(a).resolve() for a in sys.argv[1:5])
    calls = sys.argv[5] if len(sys.argv) > 5 else "5000000"
    work.mkdir(parents=True, exist_ok=True)
    project = checkout / "General/vs2013/XLua.Mini.csproj"
    csc(work / "XLua.Mini.dll", "library", [str((project.parent / x.attrib["Include"].replace("\\", "/")).resolve())
                                            for x in ET.parse(project).iter() if x.tag.endswith("}Compile")], [], [])
    csc(work / "Calls.exe", "exe", [str(HERE / "Calls.cs")], [work / "XLua.Mini.dll"], ["-analyzer:" + str(generator)])
    subprocess.run(["gcc", "-O2", "-shared", "-fPIC", "-o", str(work / "libsampler.so"), str(HERE / "sampler.c"), "-ldl"], check=True)
    (work / "libxlua.so").unlink(missing_ok=True)
    (work / "libxlua.so").symlink_to(plugin)
    for suspend in ("hybrid", "preemptive"):
        out = subprocess.run(["mono", str(work / "Calls.exe"), calls], capture_output=True, text=True, errors="replace",
                             env=dict(os.environ, LD_LIBRARY_PATH=str(work), MONO_THREADS_SUSPEND=suspend))
        if out.returncode:
            sys.exit(out.stdout[-2000:] + out.stderr)
        print("\n======== MONO_THREADS_SUSPEND=" + suspend)
        report(out.stdout, *symbols(plugin))


def method(name):
    """mono_pmip's text without the arguments and the address."""
    if name.lstrip().startswith("("):
        kind, _, name = name.lstrip()[1:].partition(") ")
        return "<" + kind.replace("wrapper ", "") + "> " + method(name)
    return re.sub(r"\s*(\[|\+ 0x|\().*", "", name).strip()


def caller(name, xlua):
    """The method, and what of xLua called it when it is not xLua's own."""
    name, xlua = method(name), method(xlua)
    return name if "XLua." in name or not xlua else name + " for " + xlua


def report(output, starts, names):
    time, hits = {}, defaultdict(Counter)
    area = defaultdict(Counter)
    for line in output.splitlines():
        kind, _, rest = line.partition("\t")
        part = rest.split("\t")
        if kind == "T":
            time[part[0]] = float(part[1])
        elif kind == "S":
            where = part[1]
            if where == "C#":
                name = "C#      " + caller(part[2], part[3])
                kind = "Mono" if name.startswith("C#      <") else "C#"
            elif "libxlua" in where:
                kind = "Lua"
                name = "libxlua " + names[bisect.bisect_right(starts, int(part[2], 16)) - 1]
            elif where == "?":
                kind = name = "?"
            else:
                kind = "libc" if "libc" in where and part[3] != "__pthread_getspecific" else "Mono"
                name = Path(where).name.split(".so")[0].split("-")[0].ljust(7) + " %s in %s" % (part[3], caller(part[4], part[5]))
            hits[part[0]][name] += 1
            area[part[0]][kind] += 1
    empty = time["Lua: empty loop"]
    for label, ns in time.items():
        total = sum(hits[label].values())
        print("\n%s: %.1f ns%s, %d samples" % (label, ns, " (%.1f without the loop)" % (ns - empty) if label.startswith("Lua: ") else "", total))
        for name, n in hits[label].most_common(16):
            print("  %5.1f ns %5.1f%%  %s" % (ns * n / total, 100 * n / total, name))
        print("  by area: " + ", ".join("%s %.0f ns" % (k, ns * n / total) for k, n in area[label].most_common()))


if __name__ == "__main__":
    main()
