"""What Lua gets in a stripped player and not without stripping (../2026-12-25-stripped-results.md).

    python3 docs/research/stripped-results/compare.py --unity-data DATA --unity-version 6000.0.85f1 --plugin libxlua.so --output DIR

DATA and the version are il2cpp_linux.py's. Runs Shapes.cs as IL2CPP code at each level, and the same assemblies
before stripping on Mono (mono and mcs on PATH). DIR must not exist.
"""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys

HERE = Path(__file__).resolve().parent
p = argparse.ArgumentParser()
for name in ["--unity-data", "--unity-version", "--plugin", "--output"]:
    p.add_argument(name, required=True)
p.add_argument("--levels", default="Minimal,Medium,High")
p.add_argument("--main", type=Path, default=HERE / "Shapes.cs")
a = p.parse_args()
out = Path(a.output).resolve()
out.mkdir(parents=True)


def rows(text):
    found = dict(line[4:].split("|", 1) for line in text.splitlines() if line.startswith("ROW "))
    return found or sys.exit(text[-3000:])


results = {}
for level in a.levels.split(","):
    log = out / (level + ".txt")
    with open(log, "w") as f:
        subprocess.run([sys.executable, HERE.parents[2] / "Test/UnityMatrix/il2cpp_linux.py", "--unity-data", a.unity_data, "--unity-version", a.unity_version, "--plugin", a.plugin,
                        "--output", out / level, "--stripping", level, "--ninja", "--main", a.main], stdout=f, stderr=subprocess.STDOUT, timeout=1500, check=True)
    results[level] = rows(log.read_text(errors="replace"))
mono = out / "mono"
mono.mkdir()
for f in (out / a.levels.split(",")[0] / "in").glob("*.dll"):
    if f.name.startswith(("UnityEngine", "XLua", "Assembly-CSharp")):
        shutil.copy2(f, mono)
shutil.copy2(a.plugin, mono / "libxlua.so")
subprocess.run(["mcs", "-out:%s" % (mono / "MonoHost.exe"), HERE / "MonoHost.cs"], check=True)
whole = rows(subprocess.run(["mono", "MonoHost.exe"], cwd=mono, env=dict(os.environ, LD_LIBRARY_PATH="."), stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=300, check=True).stdout)
print("| Lua asks for | Not stripped | %s |" % " | ".join(results))
print("|---|---|%s" % ("---|" * len(results)))
same = []
for row, value in whole.items():
    got = [r.get(row, "no row") for r in results.values()]
    if all(g == value for g in got):
        same.append(row)
    else:
        print("| %s | %s | %s |" % (row, value, " | ".join("same" if g == value else g for g in got)))
print("\n%d of %d the same at every level: %s" % (len(same), len(whole), "; ".join(same)))
