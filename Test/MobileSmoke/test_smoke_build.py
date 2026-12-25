#!/usr/bin/env python3
"""Which scripting defines SmokeBuild.cs gives a build, on any machine with Mono (mcs, mono).

    python3 Test/MobileSmoke/test_smoke_build.py

phone.py builds its apps one after the other in one project, and passes an empty
XLUA_SMOKE_DEFINES for the LuaJIT ones. An empty value was taken for a missing one:
such an app kept XLUA_LUASCRIPT of the app before it, and did not link on iOS. This
compiles the real SmokeBuild.cs with UnityStandIns.cs. Unity itself is not tested here.
"""
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

HERE = Path(__file__).resolve().parent


class Defines(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.folder = tempfile.TemporaryDirectory()
        cls.exe = Path(cls.folder.name) / "smoke.exe"
        (Path(cls.folder.name) / "Assets").mkdir()
        subprocess.run(["mcs", "-nowarn:0649", "-define:UNITY_2022_1_OR_NEWER;UNITY_6000_0_OR_NEWER", "-out:%s" % cls.exe,
                        str(HERE / "SmokeBuild.cs"), str(HERE / "UnityStandIns.cs")], check=True, timeout=120)

    @classmethod
    def tearDownClass(cls):
        cls.folder.cleanup()

    def run_methods(self, value, *methods, before="XLUA_LUASCRIPT"):
        """The output of SmokeBuild's methods in a project with the defines before. value None: the variable is missing."""
        env = {k: v for k, v in os.environ.items() if not k.startswith("XLUA_SMOKE_")}
        env["XLUA_SMOKE_OUTPUT_ROOT"] = str(Path(self.folder.name) / "out")
        if value is not None:
            env["XLUA_SMOKE_DEFINES"] = value
        r = subprocess.run(["mono", str(self.exe), str(Path(self.folder.name) / "Assets"), before, *methods],
                           env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=60)
        self.assertEqual(r.returncode, 0, r.stdout)
        return r.stdout.splitlines()

    def check(self, value, defines, said, before="XLUA_LUASCRIPT"):
        for method, target in [("BuildIos", "iOS"), ("BuildAndroid", "Android")]:
            with self.subTest(method=method, value=value):
                lines = self.run_methods(value, method, before=before)
                self.assertIn("PLAYER [%s]" % defines, lines)
                self.assertIn("XLUA_NG_DEFINES: %s %s" % (target, said), lines)
        with self.subTest(method="ApplyDefines", value=value):
            # A build in the next launch, without the variable, has what this one left.
            lines = self.run_methods(value, "ApplyDefines", before=before)
            self.assertIn("XLUA_NG_DEFINES: iOS " + said, lines)

    def test_an_empty_value_means_no_defines(self):
        self.check("", "", "none")

    def test_a_value_replaces_the_defines(self):
        self.check("XLUA_PRESET_MINIMAL;XLUA_REFLECTION", "XLUA_PRESET_MINIMAL;XLUA_REFLECTION", "XLUA_PRESET_MINIMAL;XLUA_REFLECTION")

    def test_a_missing_variable_leaves_them(self):
        self.check(None, "XLUA_LUASCRIPT", "XLUA_LUASCRIPT (the project's: XLUA_SMOKE_DEFINES is not set)")
        self.check(None, "", "none (the project's: XLUA_SMOKE_DEFINES is not set)", before="")


if __name__ == "__main__":
    unittest.main()
