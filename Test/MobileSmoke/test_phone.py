#!/usr/bin/env python3
"""Tests of phone.py on any machine: its commands against stand-ins for Unity,
Xcode, devicectl and adb (class Fakes), which behave as these programs do in the
cases below. The real programs' texts and options are not tested here.

    python3 Test/MobileSmoke/test_phone.py
"""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

HERE = Path(__file__).resolve().parent
BUILD_INFO = b"\0Lua 5.5.1,preset=legacy,luascript=%s,buffer=off\0"

# One program under many names. FAKE is a folder with set.json (what is wrong) and the "phone".
FAKE = r'''#!%s -I
import json, os, sys, time
from pathlib import Path
name, args, fake = Path(sys.argv[0]).name, sys.argv[1:], Path(os.environ["FAKE"])
bad = json.loads((fake / "set.json").read_text())
with open(fake / "calls.txt", "a") as f:
    f.write(json.dumps([name] + args) + "\n")
def end(text="", code=0):
    print(text)
    sys.exit(code)
def value(option):
    return args[args.index(option) + 1]
def start():
    # The app: a build's first start ends in bad["crash"], when set, as PhoneTest.cs leaves the file.
    build = (fake / "installed").read_text()
    n = int((fake / "starts").read_text()) + 1 if (fake / "starts").exists() else 1
    (fake / "starts").write_text(str(n))
    lines = ["XLUA_PHONE_BUILD " + build, "XLUA_PHONE_DEVICE Fake1,1", "RUNNING Lua starts", "PASS Lua starts (Lua 5.5)", "RUNNING Structs"]
    crashed = bad.get("crash") and n == 1
    if not crashed:
        failed = 1 if bad.get("crash") or bad.get("fail") else 0
        lines += ["FAIL Structs: x" if failed else "PASS Structs", "XLUA_PHONE_RESULT %%s: 1 passed, %%d failed" %% ("FAIL" if failed else "PASS", failed)]
    (fake / "alive").write_text("" if crashed else "1")
    (fake / "result.txt").write_text("\n".join(lines) + "\n")
if name == "Unity":
    if "unity" in bad:
        end(bad["unity"], 1)
    out, project = Path(os.environ["XLUA_SMOKE_OUTPUT_ROOT"]), Path(value("-projectPath"))
    build = (project / "Assets/Resources/xlua-phone-build.txt").read_text().split("\n")
    assert build[1] == os.environ["XLUA_SMOKE_STRIPPING"], build
    if value("-buildTarget") == "iOS":
        (out / "unity-ios-smoke").mkdir()
        (out / "unity-ios-smoke/build").write_text(build[0])
    else:
        import zipfile
        with zipfile.ZipFile(out / "unity-android-smoke.apk", "w", zipfile.ZIP_DEFLATED) as z:
            z.writestr("assets/build", build[0])
            z.writestr("lib/arm64-v8a/libxlua.so", bytes.fromhex(bad.get("elf", "")) or (fake / "elf").read_bytes())
    end("XLUA_NG_BUILD_PASS: " + value("-buildTarget"))
if name == "xcodebuild":
    if args == ["-version"]:
        end(bad.get("xcode", "Xcode 27.1\nBuild version 27B1"), 1 if "xcode_code" in bad else 0)
    if "xcodebuild" in bad:
        end(bad["xcodebuild"], 65)
    app = Path(value("-derivedDataPath")) / "Build/Products/Release-iphoneos/xLua High.app"
    app.mkdir(parents=True)
    (app / "build").write_text((Path(value("-project")).parent / "build").read_text())
    end("** BUILD SUCCEEDED **")
if name == "security":
    end((fake / "certificates.pem").read_text())
if name == "xcrun":
    assert args[0] == "devicectl", args
    if args[1:3] == ["list", "devices"]:
        Path(value("--json-output")).write_text(json.dumps({"result": {"devices": bad.get("devices", [json.loads((fake / "iphone.json").read_text())])}}))
    elif args[1:4] == ["device", "install", "app"]:
        if "install" in bad:
            end(bad["install"], 1)
        (fake / "installed").write_text((Path(args[-1]) / "build").read_text())
        (fake / "starts").unlink(missing_ok=True)
    elif args[1:4] == ["device", "process", "launch"]:
        tries = fake / "launches"
        n = len(tries.read_text()) if tries.exists() else 0
        tries.write_text("x" * (n + 1))
        if n < bad.get("untrusted", 0):
            end("invalid code signature, inadequate entitlements or its profile has not been explicitly trusted by the user", 1)
        start()
    elif args[1:4] == ["device", "info", "processes"]:
        running = [{"executable": "file:///private/var/containers/Bundle/Application/A/xLua%%20High.app/xLua%%20High"}] if (fake / "alive").read_text() else []
        Path(value("--json-output")).write_text(json.dumps({"result": {"runningProcesses": running}}))
    elif args[1:4] == ["device", "copy", "from"]:
        if not (fake / "result.txt").exists():
            end("no such file", 1)
        Path(value("--destination")).write_text((fake / "result.txt").read_text())
    else:
        end("unknown: " + " ".join(args), 64)
    end()
if name == "adb":
    if args[0] == "devices":
        end("List of devices attached\n" + bad.get("adb", "SERIAL1  device usb:1-1 product:x model:Pixel_9 device:x"))
    assert args[:2] == ["-s", "SERIAL1"], args
    args = args[2:]
    if args[0] == "install":
        if "install" in bad:
            end(bad["install"], 1)
        import zipfile
        (fake / "installed").write_text(zipfile.ZipFile(args[-1]).read("assets/build").decode())
        (fake / "starts").unlink(missing_ok=True)
        end("Success")
    if args[0] == "shell":
        if args[1] == "getprop":
            end({"ro.product.cpu.abilist": bad.get("abi", "arm64-v8a,armeabi-v7a"), "ro.build.version.sdk": bad.get("sdk", "36")}[args[2]])
        if args[1] == "monkey":
            start()
            end("Events injected: 1")
        if args[1] == "pidof":
            end((fake / "alive").read_text())
        if args[1] == "cat":
            end((fake / "result.txt").read_text() if (fake / "result.txt").exists() else "No such file", 0 if (fake / "result.txt").exists() else 1)
        if args[1] in ("input", "am"):
            end()
    end("unknown: " + " ".join(args), 64)
end("unknown program " + name, 64)
'''

IPHONE = {"identifier": "ID-1", "hardwareProperties": {"platform": "iOS", "reality": "physical", "udid": "UDID-1", "marketingName": "iPhone 17"},
          "connectionProperties": {"pairingState": "paired", "tunnelState": "connected"},
          "deviceProperties": {"name": "Test phone", "developerModeStatus": "enabled"}}


def iphone(**changes):
    d = json.loads(json.dumps(IPHONE))
    for group in d.values():
        if isinstance(group, dict):
            group.update({k: v for k, v in changes.items() if k in group})
    return d


def elf(align):
    """A 64-bit ELF file with one PT_LOAD segment."""
    import struct
    header = b"\x7fELF\x02\x01\x01" + bytes(9) + struct.pack("<HHIQQQIHHHHHH", 3, 183, 1, 0, 64, 0, 0, 64, 56, 1, 0, 0, 0)
    return header + struct.pack("<IIQQQQQQ", 1, 5, 0, 0, 0, 120, 120, align)


class PhoneTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name).resolve()
        self.fake, self.bin, self.work = self.root / "fake", self.root / "bin", self.root / "work"
        self.editor = self.root / "Hub/6000.3.27f2"
        for d in [self.fake, self.bin, self.editor / "Unity.app/Contents/MacOS", self.editor / "PlaybackEngines/iOSSupport",
                  self.editor / "PlaybackEngines/AndroidPlayer/SDK/platform-tools"]:
            d.mkdir(parents=True)
        program = self.root / "program"
        program.write_text(FAKE % sys.executable)
        program.chmod(0o755)
        for name in ["xcrun", "xcodebuild", "security"]:
            shutil.copy2(program, self.bin / name)
        shutil.copy2(program, self.editor / "Unity.app/Contents/MacOS/Unity")
        shutil.copy2(program, self.editor / "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb")
        (self.fake / "iphone.json").write_text(json.dumps(IPHONE))
        (self.fake / "elf").write_bytes(elf(0x4000))
        self.certificates([("Me", "ABCDE12345")])
        for p in ["ios", "android"]:
            (self.work / p / "Assets").mkdir(parents=True)
            (self.work / p / "phone.json").write_text(json.dumps({"unity": "6000.3.27f2", "editor": str(self.editor / "PlaybackEngines"), "luascript": True}))

    def certificates(self, owners):
        text = ""
        for name, unit in owners:
            subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "2", "-keyout", str(self.root / "key"), "-out",
                            str(self.root / "pem"), "-subj", "/CN=Apple Development: x (ZZZZZZZZZZ)/OU=%s/O=%s" % (unit, name)],
                           check=True, stderr=subprocess.DEVNULL)
            text += (self.root / "pem").read_text()
        (self.fake / "certificates.pem").write_text(text)

    def phone(self, *args, code=0, path=None, **bad):
        (self.fake / "set.json").write_text(json.dumps(bad))
        env = dict(os.environ, FAKE=str(self.fake), HOME=str(self.root), PATH=path or "%s:%s" % (self.bin, os.environ["PATH"]))
        for key in ["ANDROID_HOME", "ANDROID_SDK_ROOT", "ANDROID_NDK", "ANDROID_NDK_HOME", "ANDROID_NDK_ROOT"]:
            env.pop(key, None)
        r = subprocess.run([sys.executable, str(HERE / "phone.py"), "--work", str(self.work), *args, "--poll", "0.05", "--stall", "0.5",
                            "--wait", "0.3"], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=env, timeout=600)
        self.assertEqual(code, r.returncode, r.stdout)
        self.assertNotIn("Traceback", r.stdout)
        return r.stdout

    def problem(self, expected, *args, **bad):
        text = self.phone(*args, code=2, **bad)
        self.assertIn(expected, text)
        self.assertEqual(1, text.count("PROBLEM: "), text)

    def test_ios_builds_installs_and_reports_both_levels(self):
        text = self.phone("ios")
        self.assertEqual(4, text.count("XLUA_PHONE_RESULT PASS: 1 passed, 0 failed"), text)
        self.assertEqual(2, len(list((self.work / "results").glob("ios-*.txt"))))
        calls = (self.fake / "calls.txt").read_text()
        self.assertIn("DEVELOPMENT_TEAM=ABCDE12345", calls)
        self.assertIn("org.xluang.phone.abcde12345.high", calls)
        self.assertIn("org.xluang.phone.abcde12345.medium", calls)

    def test_android_builds_installs_and_reports_both_levels(self):
        text = self.phone("android")
        self.assertEqual(4, text.count("XLUA_PHONE_RESULT PASS: 1 passed, 0 failed"), text)
        self.assertIn("16 KB pages: PASS", text)
        self.assertIn("Android phone: Pixel_9, API 36", text)

    def test_a_failed_check_ends_with_1(self):
        self.assertIn("FAIL Structs", self.phone("android", code=1, fail=True))

    def test_4k_aligned_library_fails(self):
        self.assertIn("16 KB pages: FAIL", self.phone("android", "--stripping", "High", code=1, elf=elf(0x1000).hex()))

    def test_a_crash_starts_the_app_again(self):
        for platform in ["ios", "android"]:
            (self.fake / "starts").unlink(missing_ok=True)
            text = self.phone(platform, "--stripping", "High", code=1, crash=True)
            self.assertIn("The app ended during: Structs. Starting it again", text)
            self.assertIn("XLUA_PHONE_RESULT FAIL", text)

    def test_untrusted_developer_is_told_once_and_waits(self):
        text = self.phone("ios", "--stripping", "High", untrusted=4)
        self.assertEqual(1, text.count("VPN & Device Management"), text)
        self.assertIn("XLUA_PHONE_RESULT PASS", text)

    def test_iphone_problems(self):
        self.problem("No iPhone found", "ios", devices=[])
        self.problem("tap Trust", "ios", devices=[iphone(pairingState="unpaired")])
        self.problem("not connected", "ios", devices=[iphone(tunnelState="unavailable")])
        self.problem("Developer Mode off", "ios", devices=[iphone(developerModeStatus="disabled")])
        self.problem("More than one iPhone", "ios", devices=[IPHONE, iphone(udid="UDID-2")])
        self.problem("3 of its apps", "ios", install="error: 0xe8008021 The maximum number of installed apps using a free developer profile has been reached")

    def test_signing_problems(self):
        self.problem("not signed in for team ABCDE12345", "ios", xcodebuild="error: No Account for Team \"ABCDE12345\".")
        self.problem("belongs to another team", "ios", xcodebuild="error: The app identifier \"x\" cannot be registered to your development team")
        self.problem("downloadPlatform", "ios", xcodebuild="iOS 27.1 is not installed. Please download and install the platform")
        self.problem("error: something new", "ios", xcodebuild="note\nerror: something new\n")
        self.certificates([("Me", "ABCDE12345"), ("Firm", "FGHIJ67890")])
        self.problem("--team FGHIJ67890   Firm", "ios")
        self.phone("ios", "--team", "FGHIJ67890", "--stripping", "High")
        (self.fake / "certificates.pem").write_text("")
        self.problem("No signing team found", "ios")

    def test_xcode_problems(self):
        self.problem("too old", "ios", xcode="Xcode 14.3")
        self.problem("licence is not accepted", "ios", xcode="You have not agreed to the Xcode license agreements", xcode_code=1)
        empty = self.root / "empty"
        empty.mkdir()
        self.problem("Xcode is missing", "ios", path=str(empty))

    def test_android_problems(self):
        self.problem("USB debugging, on", "android", adb="")
        self.problem("tap Allow", "android", adb="SERIAL1 unauthorized usb:1")
        self.problem("offline", "android", adb="SERIAL1 offline usb:1")
        self.problem("More than one Android phone", "android", adb="SERIAL1 device model:A\nSERIAL2 device model:B")
        self.problem("no arm64-v8a", "android", abi="armeabi-v7a")
        self.problem("needs 26", "android", sdk="24")
        self.problem("Install via USB", "android", install="Failure [INSTALL_FAILED_USER_RESTRICTED: Install canceled by user]")
        (self.editor / "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb").unlink()
        if not shutil.which("adb"):
            self.problem("No adb", "android")

    def test_unity_problems(self):
        self.problem("no active licence", "android", unity="No valid Unity Editor license found. Please activate your license.")
        self.problem("error CS0103", "android", unity="Assets/X.cs(1,1): error CS0103: The name 'x' does not exist")
        self.problem("open in another Unity", "android", unity="It looks like another Unity instance is running with this project open.")
        shutil.rmtree(self.editor / "PlaybackEngines/AndroidPlayer")
        self.problem("no Android Build Support", "android")
        self.problem("Run first: phone.py prepare", "ios", "--work", str(self.root / "other"))
        shutil.rmtree(self.editor / "Unity.app")
        self.problem("No Unity editor in", "ios")

    def test_prepare_problems(self):
        self.problem("No Unity editor found", "prepare")
        hub = ["--unity", str(self.editor)]
        self.problem("No Plugins/iOS/libxlua.a below", "prepare", *hub, "--artifacts", str(self.fake))
        for tool, option in [("cmake", []), ("gh program", ["--run", "1"])]:
            self.problem(tool, "prepare", *hub, *option, path=str(self.bin))
        shutil.rmtree(self.editor / "PlaybackEngines/iOSSupport")
        self.problem("no iOS Build Support", "prepare", *hub)
        self.problem("--only ios (or android)", "prepare", *hub)
        old = self.root / "2020.3.1f1"
        (old / "Unity.app").mkdir(parents=True)
        self.problem("2021.3 or newer", "prepare", "--unity", str(old))

    def artifacts(self, luascript):
        for name in ["iOS/libxlua.a", "Android/libs/arm64-v8a/libxlua.so"]:
            file = self.root / "artifacts/Plugins" / name
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_bytes(BUILD_INFO % luascript)
        return ["--unity", str(self.editor), "--artifacts", str(self.root / "artifacts")]

    def test_prepare_makes_both_projects(self):
        """With the real prepare.py and source generator: needs the .NET SDK."""
        text = self.phone("prepare", *self.artifacts(b"off"))
        self.assertIn("PREPARED", text)
        self.assertEqual(2, text.count("has no LuaScript"), text)
        for p in ["ios", "android"]:
            assets = self.work / p / "Assets"
            for name in ["PhoneTest.cs", "PhoneChecks.cs", "PhoneApi.cs", "PhoneBench.cs", "Editor/SmokeBuild.cs",
                         "XLua/Src/Analyzers/XLua.SourceGenerator.dll", "XLua/Core/LuaScript.cs"]:
                self.assertTrue((assets / name).is_file(), name)
            self.assertIn("XLUA_SMOKE_PHONE", (assets / "csc.rsp").read_text())
            self.assertFalse((assets / "XluaSmoke.cs").exists())
            self.assertFalse(json.loads((self.work / p / "phone.json").read_text())["luascript"])
            self.assertIn("com.unity.modules.imgui", (self.work / p / "Packages/manifest.json").read_text())
        self.assertTrue((self.work / "ios/Assets/Plugins/iOS/PhoneThermal.mm").is_file())
        # Prepared again, and never over a folder that is not its own.
        (self.work / "ios/phone.json").unlink()
        self.problem("is not a project of phone.py", "prepare", *self.artifacts(b"on"))

    def test_dry_run_needs_nothing(self):
        for command, line in [("prepare", "make_ios_lua55.sh"), ("ios", "devicectl device install app"), ("android", "monkey -p org.xluang.phone.high")]:
            self.assertIn(line, self.phone(command, "--dry-run", path=str(self.root / "nowhere")))


if __name__ == "__main__":
    unittest.main(verbosity=1)
