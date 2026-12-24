"""Run a made-up game for a long time and see whether memory grows (README.md).

    python3 Test/Soak/soak.py --plugin BUILD/libxlua.so --output DIR --runtime both                    1,000,000 frames
    python3 Test/Soak/soak.py --plugin BUILD/libxlua.so --output DIR --frames 100000 --every 5000 events    one part

The native library needs LuaScript: CMake -DXLUA_LUASCRIPT=ON. LuaScript itself runs on .NET only (mcs does not compile
it). Soak.cs is compiled with the whole runtime, by mcs for
Mono and by the .NET SDK for .NET, and prints a table. Exit code 1 when memory grew.
"""
import argparse
import os
from pathlib import Path
import shutil
import sys

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "Test/Native"))
import bridge_regression  # noqa: E402


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--plugin", type=Path, required=True)
    p.add_argument("--output", type=Path, required=True)
    p.add_argument("--runtime", choices=["mono", "dotnet", "both"], default="both")
    p.add_argument("--frames", type=int, default=1000000)
    p.add_argument("--every", type=int, default=50000, help="frames between two samples")
    p.add_argument("--mono", default="mono")
    p.add_argument("--compiler", default="mcs", help="the C# compiler for Mono")
    p.add_argument("--define", action="append", default=[], help="extra C# symbol, such as FORCE_REFLECTION (repeatable)")
    p.add_argument("--timeout", type=int, default=7200, help="seconds per run (default %(default)s)")
    p.add_argument("parts", nargs="*", help="default: every part")
    a = p.parse_args()
    defines = a.define
    grew = []
    for runtime in ["mono", "dotnet"] if a.runtime == "both" else [a.runtime]:
        folder = a.output.resolve() / runtime
        shutil.rmtree(folder, ignore_errors=True)
        folder.mkdir(parents=True)
        # mcs does not know the ref structs of LuaScript.
        a.define = defines + (["XLUA_LUASCRIPT"] if runtime == "dotnet" else [])
        command = bridge_regression.build(a, runtime, folder, [Path(__file__).with_name("Soak.cs")], "Soak")
        shutil.copy2(a.plugin, folder / a.plugin.name)
        # The tiered compiler allocates for minutes, which looks like a leak in the malloc column.
        env = dict(os.environ, DOTNET_gcConcurrent="0", DOTNET_TieredCompilation="0")
        for key in ["LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH"]:
            env[key] = os.pathsep.join([str(folder), env.get(key, "")])
        code, output = bridge_regression.run(command + [a.frames, a.every] + a.parts, a.timeout, cwd=folder, env=env)
        print(output, flush=True)
        if code != 0 or "SOAK_FLAT" not in output:
            grew.append("%s (exit %s)" % (runtime, code))
    if grew:
        sys.exit("SOAK_FAIL: " + ", ".join(grew))


if __name__ == "__main__":
    main()
