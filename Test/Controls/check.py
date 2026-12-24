"""Plant known faults in a scratch copy of the repository and fail when a test does not notice one.

    python3 Test/Controls/check.py                 every fault in Test/Controls/faults
    python3 Test/Controls/check.py sandbox limit   those whose file name contains one of the words
    python3 Test/Controls/check.py --keep          leave the scratch copy and print where it is

Each fault is a patch file with a few header lines before the diff (see README.md):

    Fault: what is broken, and what that lets happen
    Test: native core_state
    Test: core TestInstructionLimit

The script copies the working tree, builds the native libraries on Lua 5.5.1 and the managed programs, and checks that
every named test passes there. Then it plants one fault at a time, builds what it touches, and runs the tests that the
fault names: each has to fail. A run that ends the process or takes longer than --timeout counts as noticed. The script
fails (exit 1) when a fault is not noticed, when a patch no longer applies, when a fault does not compile, or when a
named test does not exist or fails without a fault.
"""
import argparse
import os
from pathlib import Path
import re
import shutil
import signal
import subprocess
import sys
import tempfile
import time

REPO = Path(__file__).resolve().parents[2]
FAULTS = Path(__file__).resolve().parent / "faults"
# What a test runs on: the bridge library with LuaScript, the core preset's, the managed programs.
BRIDGE, CORE = "build/controls-bridge", "build/controls-core"
KINDS = {"native": "a check of native_regression.py on the bridge library",
         "sandbox": "core_smoke.c, the sandbox cases on the core library (the name is part of the message)",
         "core": "a Test* method of Test/Core on .NET", "managed": "a case of Test/UnitTest on Mono, Class.Case"}


def run(command, cwd, timeout, env=None):
    """(exit code, output); the exit code is None after a timeout, when the whole process group is killed."""
    process = subprocess.Popen([str(c) for c in command], cwd=cwd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
                               errors="backslashreplace", start_new_session=True, env=dict(os.environ, **(env or {})))
    try:
        output, _ = process.communicate(timeout=timeout)
        return process.returncode, output
    except subprocess.TimeoutExpired:
        os.killpg(process.pid, signal.SIGKILL)
        output, _ = process.communicate()
        return None, output


class Fault:
    def __init__(self, path):
        self.path = path
        text = path.read_text(encoding="utf-8")
        header = text.split("\ndiff --git ", 1)[0]
        self.what = " ".join(re.findall(r"^Fault: (.+)$", header, re.M))
        self.tests = [tuple(t.split(" ", 1)) for t in re.findall(r"^Test: (.+)$", header, re.M)]
        self.files = re.findall(r"^\+\+\+ b/(\S+)", text, re.M)
        if not self.what or not self.tests or not self.files or any(len(t) != 2 or t[0] not in KINDS for t in self.tests):
            sys.exit("%s: needs 'Fault:', 'Test: KIND NAME' with one of %s, and a diff" % (path, ", ".join(KINDS)))


class Tree:
    def __init__(self, root, timeout):
        self.root, self.timeout, self.kinds = root, timeout, set()

    def must(self, command, cwd, timeout=600):
        code, output = run(command, cwd, timeout)
        if code != 0:
            raise BuildError("%s\n%s" % (" ".join(str(c) for c in command[:4]), output[-3000:]))

    def library(self, build):
        found = sorted((self.root / build).glob("libxlua.*"))
        return found[0] if found else self.root / build / "libxlua.so"

    def configure(self):
        for build, option in ((BRIDGE, "-DXLUA_LUASCRIPT=ON"), (CORE, "-DXLUA_PRESET=core")):
            self.must(["cmake", "-S", "build", "-B", build, "-DLUA_VERSION=5.5.1", option], self.root)

    def build(self, native=True, managed=True):
        """What the tests of self.kinds run on. A managed test needs its C# compiled only when that changed."""
        if native:
            for build in [BRIDGE] * bool(self.kinds - {"sandbox"}) + [CORE] * ("sandbox" in self.kinds):
                self.must(["cmake", "--build", build], self.root)
        if native and "sandbox" in self.kinds:
            self.must(["cc", "-std=c17", "Test/Native/core_smoke.c", "-L" + CORE, "-lxlua", "-lm", "-lpthread", "-o", CORE + "/core_smoke"],
                      self.root)

    def test(self, kind, name):
        """'pass', 'fail', 'hang', 'crash' or 'missing'."""
        scratch = self.root / "controls-output"
        if kind == "native":
            code, output = run([sys.executable, "Test/Native/native_regression.py", self.library(BRIDGE), name], self.root,
                               self.timeout, {"XLUA_EXPECT_LUASCRIPT": "ON"})
            if code is not None and "KeyError" in output and name in output.splitlines()[-1]:
                return "missing"
            return verdict(code, code == 0)
        if kind == "sandbox":
            code, output = run([self.root / CORE / "core_smoke", "Test/Native/core_sandbox_cases.txt"], self.root, self.timeout,
                               {"LD_LIBRARY_PATH": str(self.root / CORE), "DYLD_LIBRARY_PATH": str(self.root / CORE)})
            if code is not None and code > 0 and name not in output:
                return "missing"
            return verdict(code, code == 0)
        if kind == "core":
            code, output = run([sys.executable, "Test/Native/run_core.py", "--bridge", "--runtime", "dotnet", "--timeout",
                                self.timeout, "--plugin", self.library(BRIDGE), "--output", scratch / "core", name],
                               self.root, self.timeout + 60)
            if "does not compile" in output:
                raise BuildError(output[-2000:])
            if "TIMEOUT" in output:
                return "hang"
            if re.search(r"^FAIL +%s$" % re.escape(name), output, re.M):
                return "fail"
            return verdict(code, True) if code != 0 or re.search(r"^ok +%s$" % re.escape(name), output, re.M) else "missing"
        code, output = run([sys.executable, "Test/Native/run_managed.py", "--mono-version", "any", "--timeout", self.timeout,
                            "--plugin", self.library(BRIDGE), "--output", scratch / "managed"], self.root, self.timeout + 120)
        result = re.search(r"%s \.\.\. (\w+)" % re.escape(name), output)
        if "error CS" in output:
            raise BuildError(output[-2000:])
        if code == 0:
            return "pass" if result else "missing"
        if "TIMEOUT" in output or "timed out" in output or code is None:
            return "hang"
        return "crash" if not result else "pass" if result.group(1) == "Ok" else "fail"


class BuildError(Exception):
    pass


def verdict(code, passed):
    return "hang" if code is None else "pass" if code == 0 and passed else "crash" if code < 0 else "fail"


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("words", nargs="*", help="only the faults whose file name contains one of these")
    p.add_argument("--timeout", type=int, default=60, help="seconds for one test (default %(default)s)")
    p.add_argument("--keep", action="store_true", help="keep the scratch copy")
    a = p.parse_args()

    faults = [Fault(f) for f in sorted(FAULTS.glob("*.patch")) if not a.words or any(w in f.name for w in a.words)]
    if not faults:
        sys.exit("no fault to plant")

    start = time.time()
    root = Path(tempfile.mkdtemp(prefix="xlua-controls-"))
    tree = Tree(root, a.timeout)
    tree.kinds = {kind for f in faults for kind, _ in f.tests}
    problems = []
    try:
        # The files that git knows and new ones, as they are now, without .git.
        files = subprocess.run(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"], cwd=REPO,
                               stdout=subprocess.PIPE, check=True).stdout.decode().split("\0")
        for f in files:
            if f and (REPO / f).is_file():
                (root / f).parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(REPO / f, root / f)
        try:
            tree.configure()
            tree.build()
            for test in sorted({t for f in faults for t in f.tests}):
                result = tree.test(*test)
                if result != "pass":
                    problems.append("without a fault, %s: %s" % (" ".join(test), result))
        except BuildError as e:
            sys.exit("the copy does not build: %s" % e)
        print("built, and the tests pass without a fault: %.0f s" % (time.time() - start), flush=True)

        for fault in faults if not problems else []:
            began = time.time()
            saved = {f: (root / f).read_bytes() for f in fault.files if (root / f).exists()}
            # git apply ignores a patch for files outside the repository it finds, so it must find none.
            code, output = run(["git", "-c", "core.autocrlf=false", "apply", "--whitespace=nowarn", fault.path], root, 60)
            if code != 0:
                problems.append("%s no longer applies:\n%s" % (fault.path.name, output))
                print("STALE       " + fault.path.name, flush=True)
                continue
            native, verdicts = any(f.startswith("build/") for f in fault.files), []
            try:
                tree.build(native=native)
                for test in fault.tests:
                    result = tree.test(*test)
                    verdicts.append(result)
                    if result in ("pass", "missing"):
                        problems.append("%s is NOT noticed by %s: %s" % (fault.path.name, " ".join(test), fault.what))
            except BuildError as e:
                verdicts.append("does not compile")
                problems.append("%s does not compile: %s" % (fault.path.name, e))
            missed = {"pass", "missing", "does not compile"} & set(verdicts)
            print("%s %s (%s, %.0f s)" % ("NOT NOTICED" if missed else "noticed    ", fault.path.name, ", ".join(verdicts),
                                          time.time() - began), flush=True)
            for f, data in saved.items():
                (root / f).write_bytes(data)
                os.utime(root / f)  # newer than the build of the fault
            if native:
                tree.build()

        for problem in problems:
            print("ERROR: " + problem, file=sys.stderr)
        if not problems:
            print("%d faults planted, all noticed, %.0f s" % (len(faults), time.time() - start))
        return 1 if problems else 0
    finally:
        if a.keep:
            print("scratch copy: %s" % root)
        else:
            shutil.rmtree(root, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
