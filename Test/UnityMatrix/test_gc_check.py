#!/usr/bin/env python3
"""gc_check.sh with a python3 that prints what il2cpp_linux.py would: it passes only when each program was searched."""
import os
import subprocess
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent


class GcCheckTests(unittest.TestCase):
    def run_check(self, program, *args):
        with tempfile.TemporaryDirectory() as folder:
            fake = Path(folder) / "python3"
            fake.write_text("#!/bin/bash\n" + program)
            fake.chmod(0o755)
            env = dict(os.environ, PATH=folder + os.pathsep + os.environ["PATH"])
            r = subprocess.run(["bash", str(HERE / "gc_check.sh"), "DATA", "6000.0.85f1", "PLUGIN", folder + "/out", *args],
                               stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=env, timeout=60)
            return r.returncode, r.stdout

    def test_each_program_was_searched(self):
        self.assertEqual((0, True), self.verdict("echo 'GC_CHECK PASS: 5 cycles'"))

    def test_nothing_was_searched(self):
        self.assertEqual((1, False), self.verdict("echo 'the assemblies are stripped'", "--link-only"))
        # One of the three is enough.
        self.assertEqual((1, False), self.verdict("case \"$*\" in *Soak.cs*) ;; *) echo 'GC_CHECK PASS: 5 cycles' ;; esac"))

    def test_a_finding(self):
        self.assertEqual((1, False), self.verdict("echo 'GC_CHECK FAIL: 5 cycles'; exit 97"))

    def verdict(self, program, *args):
        code, text = self.run_check(program, *args)
        return code, "XLUA_GC_CHECK_PASS" in text


if __name__ == "__main__":
    unittest.main()
