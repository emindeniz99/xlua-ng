"""Compares the four binding modes on random C# types.

    python3 run.py CHECKOUT GENERATOR.dll libxlua.so WORK shapes|families|delegates SEED...

Every seed gives one program: C# types with random members, and Lua that calls
them with fitting, borderline and wrong arguments (shapes.py, families.py), or
Lua functions and tables that C# calls (delegates.py). It runs with generated
wrappers, GEN_CODE_MINIMIZE, emitted wrappers and reflection; a label whose
result, error or side effect differs is printed. families.py also asks C#'s own
binder (dynamic) for the overload. known() leaves out the differences the note
2026-12-23-binding-mode-fuzz.md lists. Needs mono, mcs and DOTNET_ROOT (the
.NET SDK's csc). GENERATOR.dll comes from Tools/build_source_generator.py.
"""
import importlib, os, re, subprocess, sys
import xml.etree.ElementTree as ET
from pathlib import Path

HERE = Path(__file__).resolve().parent
API = Path("/usr/lib/mono/4.5")
MODES = [("gen", [], []), ("gcm", ["GEN_CODE_MINIMIZE"], []), ("emit", [], ["XLUA_SG_SKIP_REGISTER"]),
         ("refl", ["FORCE_REFLECTION"], ["XLUA_SG_SKIP_REGISTER"])]


def build_runtime(checkout, work, plugin):
    project = checkout / "General/vs2013/XLua.Mini.csproj"
    sources = [str((project.parent / x.attrib["Include"].replace("\\", "/")).resolve())
               for x in ET.parse(project).iter() if x.tag.endswith("}Compile")]
    for name, defines, _ in MODES:
        out = work / "runtime" / name
        out.mkdir(parents=True, exist_ok=True)
        subprocess.run(["mcs", "-target:library", "-unsafe", "-nowarn:0108,0219,0414,0649"] + ["-define:" + d for d in ["XLUA_GENERAL"] + defines]
                       + ["-out:" + str(out / "XLua.Mini.dll")] + sources, check=True)
        (out / "libxlua.so").unlink(missing_ok=True)
        (out / "libxlua.so").symlink_to(plugin)


def run_mode(mode, generator, work, folder):
    name, defines, extra = mode
    root = Path(os.environ["DOTNET_ROOT"])
    csc = sorted(root.glob("sdk/*/Roslyn/bincore/csc.dll"))[-1]
    out = folder / name
    out.mkdir(parents=True, exist_ok=True)
    for f in ("XLua.Mini.dll", "libxlua.so"):
        if not (out / f).exists():
            (out / f).symlink_to(work / "runtime" / name / f)
    refs = [API / f for f in ("mscorlib.dll", "System.dll", "System.Core.dll", "Microsoft.CSharp.dll", "Facades/netstandard.dll")]
    r = subprocess.run([str(root / "dotnet"), str(csc), "-nologo", "-noconfig", "-nostdlib", "-unsafe", "-target:exe", "-langversion:latest", "-warn:0",
                        "-define:" + ";".join(["XLUA_GENERAL"] + defines + extra), "-analyzer:" + str(generator), "-out:" + str(out / "t.exe")]
                       + ["-r:" + str(x) for x in refs + [out / "XLua.Mini.dll"]] + [str(folder / "t.cs"), str(HERE / "host.cs")],
                       capture_output=True, text=True)
    if r.returncode:
        return None, "does not compile:\n" + "\n".join(l for l in r.stdout.splitlines() if "error" in l or "CS8785" in l)[:3000]
    r = subprocess.run(["mono", "--debug", str(out / "t.exe"), str(HERE / "prelude.lua"), str(folder / "t.lua")], capture_output=True,
                       text=True, errors="backslashreplace", env=dict(os.environ, LD_LIBRARY_PATH=str(out)))
    table = {}
    for line in r.stdout.splitlines():
        label, tab, value = line.partition("\t")
        if tab:
            table[label] = value
    return table, "exit code %d: %s" % (r.returncode, r.stderr[-1500:]) if r.returncode else ""


def normal(label, value):
    """The result with its error reduced to a kind: the modes word some errors differently."""
    result, _, log = value.partition("\t")
    result, log = (re.sub(r"IntPtr \d{6,}", "IntPtr P", x) for x in (result.replace("+", "."), log))
    log = re.sub(r"THROW \w+", "THROW", log)
    if result.startswith("ERR"):
        if re.search(r"InvalidCastException|cannot be converted to type|invalid (lua value|userdata) for|NullReferenceException"
                     r"|invalid value for enum|not found\.", result) or (":Ev" in label and "invalid arguments" in result):
            result = "ERR cast"
        elif re.search(r"can not update|try to update a data", result):
            result = "ERR update"
    return result + "\t" + log


# An assignment to a field, property or element: the assigned expression is the group.
ASSIGNMENT = r"^\d+ (?:local old = \S+ )?(?:o|CS\.\w+)(?:\.\w+|\[[^\]]*\]) ?= ?(.*?)(?: local r = | return |$)"
OBJECT = r"(?:V|CS|N)\.|typeof\("  # a C# object or enum in shapes.py's Lua
ENUMS = {"CS.E1.A": 0, "CS.E1.B": 1, "CS.E1.C": 7, "CS.E2.X": 1, "CS.E2.Y": 200, "CS.E3.A": 1, "CS.E3.Big": 1 << 40, "CS.E3.Neg": -5}


def known(label, values):
    """Whether the difference is one that the note lists under "Differences that stay"."""
    if not re.match(r"\d+ |O:", label) or "error({})" in label:
        return True  # what print writes, and the address of a table in an error
    v = {mode: normal(label, x) for mode, x in values.items()}
    if len(set(v.values())) == 1:
        return True
    if len(v) < 4 or v["gen"] != v["gcm"]:
        return False
    raised = {mode: x.startswith("ERR") for mode, x in v.items()}
    # A missing decimal argument raises, or is 0.
    if any(re.search("decimal, LuaType=LUA_TN(ONE|IL)", x) for x in values.values()) and all(raised[m] or "Decimal 0" in v[m] for m in v):
        return True
    # Overloads of equal cost: generated wrappers try them in another order. The
    # logs name the overload, so another result of the same one is a difference.
    called = {mode: re.findall(r"[\w.]+(?:#\d+\w*|\(\w+\))(?=\()", x) for mode, x in v.items()}
    if v["emit"] == v["refl"] and called["gen"] and called["emit"] and called["gen"] != called["emit"]:
        return True
    # Mono's ConstructorInfo.Invoke does not write a ref T? back.
    if re.match(r"\d+ CS\.T\d+\(", label) and len({x.partition("\t")[2] for x in v.values()}) == 1 and v["gen"] == v["emit"]:
        return True
    # An enum for a float, double or decimal: reflection stores its number, the others 0.
    for name in re.findall(r"CS\.E\d\.\w+", label):
        for zero in re.finditer(r"(?<=float |ouble |cimal )0\b", v["gen"]):
            if v["gen"] == v["emit"] and v["refl"] == v["gen"][:zero.start()] + str(ENUMS.get(name)) + v["gen"][zero.end():]:
                return True
    # A C# object of another class for a number, bool or string: some modes raise,
    # the others agree.
    cast = {mode: x.startswith("ERR cast") for mode, x in v.items()}
    agree = len({x for mode, x in v.items() if not cast[mode]}) == 1
    assigned = re.match(ASSIGNMENT, label)
    if assigned and re.match(OBJECT, assigned.group(1)):
        return agree
    # The same for an element of a params array. Mono's Array.SetValue also
    # refuses a string[] in an object[][].
    return (agree and cast["refl"] and v["gen"] == v["emit"] and re.search(r"[(, ](" + OBJECT + ")", label) is not None
            and re.search(r"(Boolean|Char|Byte|Int\d+|Single|Double|Decimal|String)\[\]\{|\[\]\[\]\{", v["gen"].partition("\t")[2]) is not None)


def method(value):
    m = re.search(r"\t(?:.*?;)?([\w.]+#\d+)\(", value)
    return m.group(1) if m else None


def main():
    checkout, generator, plugin, work = (Path(a).resolve() for a in sys.argv[1:5])
    generate = importlib.import_module(sys.argv[5]).build
    build_runtime(checkout, work, plugin)
    failed = 0
    for seed in map(int, sys.argv[6:]):
        folder = work / sys.argv[5] / str(seed)
        folder.mkdir(parents=True, exist_ok=True)
        cs, lua = generate(seed)
        (folder / "t.cs").write_text(cs)
        (folder / "t.lua").write_text(lua)
        tables = {}
        for mode in MODES:
            table, error = run_mode(mode, generator, work, folder)
            if error:
                failed += 1
                print("seed", seed, mode[0], error)
            if table is not None:
                tables[mode[0]] = table
        labels = dict.fromkeys(l for t in tables.values() for l in t)
        count = 0
        for label in labels:
            values = {m: t.get(label, "<missing>") for m, t in tables.items()}
            if len(set(values.values())) > 1 and not known(label, values):
                count += 1
                print("seed", seed, "DIFFERENT", label)
                for mode, value in values.items():
                    print("   %-5s %s" % (mode, value[:300]))
        for label, wanted in tables.get("emit", {}).items():
            if label.startswith("O:") and "#" in wanted and method(tables["emit"].get(label[2:], "")) not in (None, wanted.split("(")[0]):
                print("seed", seed, "C# CHOOSES", wanted[:150], "FOR", label[2:], "; Lua:", tables["emit"][label[2:]][:150])
        print("seed %d: %d calls, %d different" % (seed, sum(1 for l in labels if re.match(r"\d+ ", l)), count))
        failed += count
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
