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
sys.path.insert(0, str(HERE))
import phone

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
        lines[1] = "XLUA_PHONE_DEVICE Fake1,1 | Fake OS 9 | 16 KB pages | seen from " + os.environ["HOME"]
        times = {"on": 10, "off": 20, "luajit": 5, "pool": 8, "malloc": 12}[build.split("-")[1]]
        lines += ["BENCH Lua: static %%.1f ns (1.0 to 99.0)" %% times, "BENCH Lua: C# calls Lua with 2 numbers 50.0 ns (1.0 to 99.0)",
                  "BENCH Lua: game_a %%.1f ns (1.0 to 99.0)" %% times, "BENCH Lua: game_b %%.1f ns (1.0 to 99.0)" %% (4 * times),
                  "FRAMES Lua, as usual: garbage 1.2 KB in a frame", "MEMORY Lua, at the start 1.0 MB"]
        lines += ["FAIL Structs: x" if failed else "PASS Structs", "XLUA_PHONE_RESULT %%s: 1 passed, %%d failed" %% ("FAIL" if failed else "PASS", failed)]
    if "clock" in bad:
        import time
        lines.insert(2, "XLUA_PHONE_START %%d" %% time.time_ns())
    (fake / "alive").write_text("" if crashed else "1")
    # bad["slow"]: the app takes that many looks at the file until it has replaced the old one.
    if bad.get("slow") and (fake / "result.txt").exists():
        (fake / "slow").write_text(str(bad["slow"]))
        (fake / "result.next").write_text("\n".join(lines) + "\n")
    else:
        (fake / "result.txt").write_text("\n".join(lines) + "\n")
def look():
    if (fake / "slow").exists():
        n = int((fake / "slow").read_text())
        (fake / "slow").write_text(str(n - 1))
        # bad["progress"]: one look sees the new file while the app still writes it.
        if n == 1 and bad.get("progress"):
            (fake / "result.txt").write_text("".join((fake / "result.next").read_text().splitlines(True)[:3]))
        if n == 0:
            (fake / "slow").unlink()
            (fake / "result.next").rename(fake / "result.txt")
if name == "Unity":
    if "unity" in bad:
        end(bad["unity"], 1)
    out, project = Path(os.environ["XLUA_SMOKE_OUTPUT_ROOT"]), Path(value("-projectPath"))
    build = (project / "Assets/Resources/xlua-phone-build.txt").read_text().split("\n")
    assert build[1] == os.environ["XLUA_SMOKE_STRIPPING"], build
    assert build[2] == {"1": "on", "0": "off"}[os.environ["XLUA_SMOKE_INCREMENTAL_GC"]], build
    library = next((project / "Assets/Plugins").rglob("libxlua.*")).read_text()
    assert library == {"luajit": "luajit", "pool": "lua55-pool", "malloc": "lua55-malloc"}.get(build[0].split("-")[1], "lua55"), library
    assert os.environ["XLUA_SMOKE_DEFINES"] == ("" if library == "luajit" else "XLUA_LUASCRIPT")
    if value("-buildTarget") == "iOS":
        (out / "unity-ios-smoke").mkdir()
        (out / "unity-ios-smoke/build").write_text(build[0])
    else:
        import zipfile
        with zipfile.ZipFile(out / "unity-android-smoke.apk", "w", zipfile.ZIP_DEFLATED) as z:
            z.writestr("assets/build", build[0])
            z.writestr("lib/arm64-v8a/libxlua.so", bytes.fromhex(bad.get("elf", "")) or (fake / "elf").read_bytes())
    end("XLUA_NG_BUILD_PASS: " + value("-buildTarget"))
if name in ("cmake", "dotnet"):
    end(bad.get(name, name + " version 10.0.401"), 1 if name in bad else 0)
if name == "xcodebuild":
    if args == ["-checkFirstLaunchStatus"]:
        end("", 69 if "first" in bad else 0)
    if args == ["-showsdks"]:
        end(bad.get("sdks", "iOS SDKs:\n\tiOS 27.1                      \t-sdk iphoneos27.1"))
    if args == ["-version"]:
        end(bad.get("xcode", "Xcode 27.1\nBuild version 27B1"), 1 if "xcode_code" in bad else 0)
    if "xcodebuild" in bad:
        end(bad["xcodebuild"], 65)
    app = Path(value("-derivedDataPath")) / "Build/Products/Release-iphoneos/xLua High.app"
    app.mkdir(parents=True, exist_ok=True)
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
        look()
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
            look()
            end((fake / "result.txt").read_text() if (fake / "result.txt").exists() else "No such file", 0 if (fake / "result.txt").exists() else 1)
        if args[1] in ("input", "am"):
            end()
    end("unknown: " + " ".join(args), 64)
end("unknown program " + name, 64)
'''

IPHONE = {"identifier": "ID-1", "hardwareProperties": {"platform": "iOS", "reality": "physical", "udid": "UDID-1", "marketingName": "iPhone 17"},
          "connectionProperties": {"pairingState": "paired", "tunnelState": "connected"},
          "deviceProperties": {"name": "Test phone", "developerModeStatus": "enabled", "osVersionNumber": "26.1"}}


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
        (self.bin / "git").symlink_to(shutil.which("git"))
        shutil.copy2(program, self.editor / "Unity.app/Contents/MacOS/Unity")
        shutil.copy2(program, self.editor / "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb")
        (self.fake / "iphone.json").write_text(json.dumps(IPHONE))
        (self.fake / "elf").write_bytes(elf(0x4000))
        self.certificates([("Me", "ABCDE12345")])
        for p in ["ios", "android"]:
            self.project(p)

    def project(self, p, **changes):
        """As prepare leaves it."""
        library = self.work / p / "Assets" / phone.LIBRARY[p]
        library.parent.mkdir(parents=True, exist_ok=True)
        library.write_text("lua55")
        for engine in ["lua55", "luajit", "lua55-pool", "lua55-malloc"]:
            kept = self.work / "libraries" / p / engine / library.name
            kept.parent.mkdir(parents=True, exist_ok=True)
            kept.write_text(engine)
        (self.work / p / "phone.json").write_text(json.dumps(dict({
            "unity": "6000.3.27f2", "editor": str(self.editor / "PlaybackEngines"), "luascript": {"lua55": True, "luajit": False},
            "source": phone.source(), "libraries": "built here", "luajit_tried": True}, **changes)))

    def report(self, platform):
        return (self.work / ("xlua-ng-phone-%s.txt" % platform)).read_text()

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
                            "--wait", "0.3", "--applications", str(self.root / "Applications")], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=env, timeout=600)
        self.assertEqual(code, r.returncode, r.stdout)
        self.assertNotIn('phone.py", line', r.stdout)   # a traceback of its own; a log can have one of prepare.py
        return r.stdout

    def problem(self, expected, *args, **bad):
        text = self.phone(*args, code=2, **bad)
        self.assertIn(expected, text)
        self.assertEqual(1, text.count("PROBLEM: "), text)

    def not_in_the_report(self, platform, there, *private):
        text = self.report(platform)
        self.assertIn(there, text)
        for word in private:
            self.assertNotIn(word, text)

    def test_ios_builds_installs_and_reports_each_app(self):
        text = self.phone("ios")
        self.assertEqual(3, text.count("XLUA_PHONE_RESULT PASS: 1 passed, 0 failed"), text)
        self.assertTrue(text.endswith("\nSEND THIS FILE: %s\n" % (self.work / "xlua-ng-phone-ios.txt")), text)
        calls = (self.fake / "calls.txt").read_text()
        self.assertIn("DEVELOPMENT_TEAM=ABCDE12345", calls)
        for name in ["on", "off", "luajit"]:
            self.assertIn("org.xluang.phone.abcde12345." + name, calls)

    def test_android_builds_installs_and_reports_each_app(self):
        text = self.phone("android")
        self.assertEqual(3, text.count("XLUA_PHONE_RESULT PASS: 1 passed, 0 failed"), text)
        self.assertIn("16 KB pages: PASS", text)
        self.assertIn("Android phone: Pixel_9, API 36", text)

    def test_the_report(self):
        self.phone("ios")
        text = self.report("ios")
        self.assertIn("Source: %s. Unity 6000.3.27f2." % phone.source(), text)
        self.assertIn("Phone: Fake1,1, Fake OS 9, 16 KB pages\n", text)
        table = text[text.index("SPEED."):].splitlines()
        self.assertEqual("nanoseconds collector on collector off ratio LuaJIT ratio".split(), table[1].split())
        self.assertEqual("mean of the game_ programs 20.0 40.0 2.00 10.0 0.50".split(), table[2].split())
        self.assertEqual("static 10.0 20.0 2.00 5.0 0.50".split(), table[3].split())
        self.assertIn("C# calls Lua with 2 numbers", table[4])
        self.assertIn("collector off: FRAMES Lua, as usual: garbage 1.2 KB in a frame", text)
        self.assertEqual(3, text.count("RUNNING Lua starts"), "the full text of each app")
        self.assertIn("seen from ~", text)
        for private in [str(self.root), "Test phone", "UDID-1", "ABCDE12345"]:
            self.assertNotIn(private.lower(), text.lower())
        self.assertEqual("~/a (left out) (mail address)", phone.scrub("/Users/someone/a Eve's phone eve@example.com", ["Eve's Phone"]))

    def test_it_goes_on_where_it_stopped(self):
        text = self.phone("android", code=2, unity="x.cs(1,1): error CS1002: ; expected at %s/x eve@example.com" % self.root)
        self.assertIn("The Unity build failed", text)
        self.assertIn("SEND THIS FILE", text)
        report = self.report("android")
        self.assertIn("PROBLEM: The Unity build failed", report)
        self.assertIn("The log's last 40 lines:", report)
        self.assertIn("error CS1002: ; expected at ~/x (mail address)", report)
        self.assertIn("(no app has run)", report)
        # Built, and then the phone refuses it: the second start builds only what is missing.
        def builds():
            return sum(json.loads(l)[0] == "Unity" for l in (self.fake / "calls.txt").read_text().splitlines())
        before = builds()
        self.problem("refused the app", "android", install="INSTALL_FAILED_USER_RESTRICTED")
        self.assertEqual(before + 1, builds())
        self.assertIn("Built already.", self.phone("android"))
        self.assertEqual(before + 3, builds())
        self.assertNotIn("PROBLEM", self.report("android"))
        # All done: nothing is built or started again, unless asked.
        self.assertEqual(3, self.phone("android").count("Already done"))
        self.assertEqual(before + 3, builds())
        self.assertEqual(3, self.report("android").count("RUNNING Lua starts"))
        self.phone("android", "--again", "--app", "off")
        self.assertEqual(before + 4, builds())

    def test_other_sources_prepare_again(self):
        self.project("android", source="older")
        self.problem("cmake is missing", "android", "--unity", str(self.editor), path=str(self.bin))

    def test_without_luajit_the_others_run(self):
        self.project("android", luascript={"lua55": True})
        text = self.phone("android")
        self.assertIn("Left out: LuaJIT", text)
        self.assertEqual(2, text.count("XLUA_PHONE_RESULT PASS"), text)
        # Asked for by name, it is no success that nothing ran.
        self.assertIn("Left out: LuaJIT", self.phone("android", "--app", "luajit", code=1))

    def test_luajit_after_a_run_that_did_not_build_it(self):
        """--app on builds no LuaJIT, so a later run that wants it prepares again."""
        self.project("android", luascript={"lua55": True}, luajit_tried=False)
        self.assertIn("XLUA_PHONE_RESULT PASS", self.phone("android", "--app", "on"))
        self.problem("cmake is missing", "android", "--app", "luajit", "--unity", str(self.editor), path=str(self.bin))

    def test_the_other_allocator_only_when_named(self):
        """Without the pool on Android, with it on an iPhone."""
        self.assertNotIn("XLUA_SMALL_BLOCKS", self.phone("android") + self.report("android"))
        # The first project has no library without the pool; the results of the others stay beside the new one.
        self.problem("cmake is missing", "android", "--app", "malloc", "--unity", str(self.editor), path=str(self.bin))
        self.project("android", luascript={"lua55": True, "luajit": False, "lua55-malloc": True})
        self.assertEqual(1, self.phone("android", "--app", "malloc").count("XLUA_PHONE_RESULT PASS"))
        text = self.report("android")
        table = text[text.index("SPEED."):].splitlines()
        self.assertEqual("nanoseconds collector on collector off ratio LuaJIT ratio no pool ratio".split(), table[1].split())
        self.assertEqual("static 10.0 20.0 2.00 5.0 0.50 12.0 1.20".split(), table[3].split())
        self.assertIn("no pool: MEMORY Lua, at the start 1.0 MB", text)
        self.project("ios", luascript={"lua55": True, "luajit": False, "lua55-pool": True})
        self.assertEqual(1, self.phone("ios", "--app", "pool").count("XLUA_PHONE_RESULT PASS"))
        self.assertIn("pool: MEMORY Lua", self.report("ios"))
        self.assertIn("--app malloc is the one without", self.phone("android", "--app", "pool", code=2))
        self.assertIn("--app pool is the one with it", self.phone("ios", "--app", "malloc", code=2))

    def test_another_phone_runs_the_apps_again(self):
        self.phone("ios", "--app", "on")
        self.assertIn("Already done", self.phone("ios", "--app", "on"))
        text = self.phone("ios", "--app", "on", devices=[iphone(udid="UDID-2", name="Second phone")])
        self.assertIn("Built already.", text)
        self.assertIn("XLUA_PHONE_RESULT PASS", text)
        # What the first phone said is not in the second one's file, also when its app does not start.
        self.problem("3 of its apps", "ios", "--app", "on", install="0xe8008021")
        self.assertIn("(no app has run)", self.report("ios"))

    def test_a_full_disk_keeps_the_saved_state(self):
        import resource
        folder, app = self.root / "results", phone.APPS[0]
        phone.save(phone.Commands(False), folder, "ios", app, {"key": "old"})
        limit = resource.getrlimit(resource.RLIMIT_FSIZE)
        resource.setrlimit(resource.RLIMIT_FSIZE, (12, limit[1]))
        try:
            with self.assertRaises(OSError):
                phone.save(phone.Commands(False), folder, "ios", app, {"key": "a longer new one"})
        finally:
            resource.setrlimit(resource.RLIMIT_FSIZE, limit)
        self.assertEqual({"key": "old"}, json.loads((folder / "ios-on.json").read_text()))

    def test_a_failed_check_ends_with_1(self):
        self.assertIn("FAIL Structs", self.phone("android", code=1, fail=True))

    def test_an_old_fail_is_not_the_new_result(self):
        """The same build runs again after a FAIL, whose file is still there when the app starts."""
        for platform in ["ios", "android"]:
            (self.fake / "result.txt").unlink(missing_ok=True)
            self.phone(platform, "--app", "on", code=1, fail=True)
            text = self.phone(platform, "--app", "on", slow=2)
            self.assertIn("Built already.", text)
            self.assertIn("XLUA_PHONE_RESULT PASS", text)
            self.assertNotIn("RESULT FAIL", text + self.report(platform))

    def test_the_same_fail_twice(self):
        """The second FAIL has the first one's words: it counts once the new file was seen, or by its start."""
        for platform in ["ios", "android"]:
            for bad in [{"progress": True}, {"clock": True}]:
                (self.fake / "result.txt").unlink(missing_ok=True)
                self.phone(platform, "--app", "on", "--again", code=1, fail=True, **bad)
                text = self.phone(platform, "--app", "on", code=1, fail=True, slow=2, **bad)
                self.assertIn("XLUA_PHONE_RESULT FAIL", text)
                self.assertNotIn("No finished result", text)
                self.assertNotIn("XLUA_PHONE_START", text)

    def test_the_report_says_why_luajit_is_missing(self):
        self.project("android", luascript={"lua55": True}, luajit_failed=True)
        log = self.work / "logs/native-android-luajit.log"
        log.parent.mkdir()
        log.write_text("lj_asm.c:1:1: error: no such register\nmake: stopped\n")
        for _ in range(2):   # also when it goes on later
            self.assertIn("Left out: LuaJIT", self.phone("android"))
            report = self.report("android")
            self.assertIn("PROBLEM: The LuaJIT build for android failed", report)
            self.assertIn("lj_asm.c:1:1: error: no such register", report)
            self.assertIn("make: stopped", report)

    def test_4k_aligned_library_fails(self):
        self.assertIn("16 KB pages: FAIL", self.phone("android", "--app", "on", code=1, elf=elf(0x1000).hex()))
        self.assertIn("16 KB pages: FAIL", self.report("android"))

    def test_a_crash_starts_the_app_again(self):
        for platform in ["ios", "android"]:
            (self.fake / "starts").unlink(missing_ok=True)
            text = self.phone(platform, "--app", "on", code=1, crash=True)
            self.assertIn("The app ended during: Structs. Starting it again", text)
            self.assertIn("XLUA_PHONE_RESULT FAIL", text)

    def test_untrusted_developer_is_told_once_and_waits(self):
        text = self.phone("ios", "--app", "on", untrusted=4)
        self.assertEqual(1, text.count("VPN & Device Management"), text)
        self.assertIn("XLUA_PHONE_RESULT PASS", text)

    def test_iphone_problems(self):
        self.problem("No iPhone found", "ios", devices=[])
        self.problem("tap Trust", "ios", devices=[iphone(pairingState="unpaired")])
        self.problem("not connected", "ios", devices=[iphone(tunnelState="unavailable")])
        self.problem("Developer Mode off", "ios", devices=[iphone(developerModeStatus="disabled")])
        self.problem("has iOS 16.7.10", "ios", devices=[iphone(osVersionNumber="16.7.10", tunnelState="unavailable")])
        self.problem("More than one iPhone", "ios", devices=[IPHONE, iphone(udid="UDID-2")])
        self.not_in_the_report("ios", "More than one iPhone", "UDID-1", "UDID-2", "Test phone")
        self.problem("3 of its apps", "ios", install="error: 0xe8008021 The maximum number of installed apps using a free developer profile has been reached")

    def test_signing_problems(self):
        self.problem("not signed in for team ABCDE12345", "ios", xcodebuild="error: No Account for Team \"ABCDE12345\".")
        self.problem("belongs to another team", "ios", xcodebuild="error: The app identifier \"x\" cannot be registered to your development team")
        self.problem("downloadPlatform", "ios", xcodebuild="iOS 27.1 is not installed. Please download and install the platform")
        self.problem("error: something new", "ios", xcodebuild="note\nerror: something new\n")
        self.certificates([("Me", "ABCDE12345"), ("Firm", "FGHIJ67890")])
        self.problem("--team FGHIJ67890   Firm", "ios")
        self.not_in_the_report("ios", "More than one signing team", "ABCDE12345", "FGHIJ67890", "Firm")
        self.phone("ios", "--team", "FGHIJ67890", "--app", "on")
        (self.fake / "certificates.pem").write_text("")
        self.problem("No signing team found", "ios")

    def test_xcode_problems(self):
        self.problem("too old", "ios", xcode="Xcode 14.3")
        self.problem("licence is not accepted", "ios", xcode="You have not agreed to the Xcode license agreements", xcode_code=1)
        # The command line tools alone have an xcodebuild too, which cannot be selected away.
        tools = "xcode-select: error: tool 'xcodebuild' requires Xcode, but active developer directory is a command line tools instance"
        self.problem("Xcode is missing", "ios", xcode=tools, xcode_code=1)
        (self.root / "Applications/Xcode-27.app").mkdir(parents=True)
        self.problem("sudo xcode-select -s %s/Applications/Xcode-27.app" % self.root, "ios", xcode=tools, xcode_code=1)
        empty = self.root / "empty"
        empty.mkdir()
        (empty / "git").symlink_to(shutil.which("git"))
        self.problem("Xcode is missing", "ios", path=str(empty))

    def test_android_problems(self):
        self.problem("USB debugging, on", "android", adb="")
        self.problem("tap Allow", "android", adb="SERIAL1 unauthorized usb:1")
        self.problem("offline", "android", adb="SERIAL1 offline usb:1")
        self.not_in_the_report("android", "is offline", "SERIAL1")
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
        # Nothing prepared, and no phone.json that names the editor.
        self.problem("No Unity editor found", "ios", "--work", str(self.root / "other"))
        (self.work / "blocked").write_text("")
        self.problem("Not a directory", "prepare", "--unity", str(self.editor), "--work", str(self.work / "blocked/x"), "--only", "ios", "--artifacts", str(self.fake))
        shutil.rmtree(self.editor / "Unity.app")
        self.problem("No Unity editor in", "ios")

    def test_prepare_problems(self):
        self.problem("No Unity editor found", "prepare")
        hub = ["--unity", str(self.editor)]
        self.problem("No Plugins/iOS/libxlua.a below", "prepare", *hub, "--artifacts", str(self.fake))
        for tool, option in [("cmake", []), ("gh program", ["--run", "1"])]:
            self.problem(tool, "prepare", *hub, *option, path=str(self.bin))
        # Before the first native build, not after it.
        (self.editor / "PlaybackEngines/AndroidPlayer/NDK/build/cmake").mkdir(parents=True)
        (self.editor / "PlaybackEngines/AndroidPlayer/NDK/build/cmake/android.toolchain.cmake").write_text("")
        self.problem(".NET SDK is missing", "prepare", *hub, path=self.tools("cmake"))
        self.assertFalse((self.work / "logs").exists())
        shutil.rmtree(self.editor / "PlaybackEngines/iOSSupport")
        self.problem("no iOS Build Support", "prepare", *hub)
        self.problem("one platform only: phone.py ios (or android)", "prepare", *hub)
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
        # A run that stops halfway: this dotnet builds nothing. The next one goes on.
        (self.work / "ios/phone.json").unlink()
        self.problem("is not a project of phone.py", "prepare", *self.artifacts(b"off"))
        self.project("ios", source="older")
        self.problem("prepare.py for ios failed", "prepare", *self.artifacts(b"off"), path=self.tools("cmake", "dotnet"))
        self.assertTrue((self.work / "ios.unfinished").is_file())
        (self.work / "ios").mkdir(exist_ok=True)
        (self.work / "ios/half").write_text("")
        text = self.phone("prepare", *self.artifacts(b"off"))
        self.assertIn("PREPARED", text)
        self.assertEqual(2, text.count("has no LuaScript"), text)
        self.assertEqual(2, text.count("have no LuaJIT"), text)
        for p in ["ios", "android"]:
            assets = self.work / p / "Assets"
            for name in ["PhoneTest.cs", "PhoneChecks.cs", "PhoneApi.cs", "PhoneBench.cs", "PhoneFrames.cs", "PhoneMaths.cs", "World.cs",
                         "Resources/phone-normal.txt", "Resources/phone-careful.txt", "Resources/phone-games.txt", "Editor/SmokeBuild.cs",
                         "XLua/Src/Analyzers/XLua.SourceGenerator.dll", "XLua/Core/LuaScript.cs"]:
                self.assertTrue((assets / name).is_file(), name)
            self.assertIn("XLUA_SMOKE_PHONE", (assets / "csc.rsp").read_text())
            self.assertIn("-define:XLUA_STRICT_ARGUMENTS\n", (assets / "csc.rsp").read_text())
            self.assertFalse((assets / "XluaSmoke.cs").exists())
            self.assertFalse(json.loads((self.work / p / "phone.json").read_text())["luascript"]["lua55"])
            self.assertIn("com.unity.modules.imgui", (self.work / p / "Packages/manifest.json").read_text())
        self.assertTrue((self.work / "ios/Assets/Plugins/iOS/PhoneThermal.mm").is_file())
        self.assertFalse((self.work / "ios.unfinished").exists())
        self.assertFalse((self.work / "ios/half").exists())
        # Prepared again, and never over a folder that is not its own.
        (self.work / "ios/phone.json").unlink()
        self.problem("is not a project of phone.py", "prepare", *self.artifacts(b"on"))

    def doctor(self, *args, code=0, path=None, **bad):
        """{name: (state, text)} of doctor's lines, in their order, and its last line."""
        text = self.phone("doctor", *args, code=code, path=path, **bad)
        self.assertNotIn("PROBLEM", text)
        found = {}
        for l in text.splitlines():
            if l.startswith(("OK ", "LOOK ", "FIX ")):
                name, _, rest = l[6:].partition(": ")
                found[name] = (l[:6].strip(), rest)
        return found, text.strip().splitlines()[-1]

    def tools(self, *names):
        """A PATH with these fake programs, and openssl and git, which every Mac with this repository has."""
        folder = self.root / "tools"
        folder.mkdir(exist_ok=True)
        for name in ["openssl", "git"]:
            if not (folder / name).exists():
                (folder / name).symlink_to(shutil.which(name))
        for name in names:
            shutil.copy2(self.root / "program", folder / name)
        return str(folder)

    PROGRAMS = ["cmake", "dotnet"]

    def test_doctor_on_a_new_mac(self):
        """From nothing to ready: each step does what the first FIX line says, and that line goes away."""
        editor, work = self.root / "Applications/Unity/Hub/Editor/6000.3.27f2", ["--work", str(self.root / "new/work")]
        path = self.tools()

        def step(name, expected, **bad):
            found, last = self.doctor(*work, code=2, path=path, **bad)
            first = next(n for n, (state, _) in found.items() if state == "FIX")
            self.assertEqual(name, first, found)
            self.assertIn(expected, found[name][1])
            self.assertIn("%d to fix" % sum(state == "FIX" for state, _ in found.values()), last)
            return found
        step("Unity", "Install Unity Hub")
        (editor / "Unity.app/Contents/MacOS").mkdir(parents=True)
        step("Unity", "no iOS Build Support and no Android Build Support")
        for module in ["iOSSupport", "AndroidPlayer"]:
            (editor / "PlaybackEngines" / module).mkdir(parents=True)
        step("cmake", "install Homebrew (https://brew.sh), then brew install cmake")
        self.tools("brew")
        step("cmake", "cmake is missing: brew install cmake")
        self.tools("cmake")
        step("Android NDK", "No Android NDK")
        (editor / "PlaybackEngines/AndroidPlayer/NDK/build/cmake").mkdir(parents=True)
        (editor / "PlaybackEngines/AndroidPlayer/NDK/build/cmake/android.toolchain.cmake").write_text("")
        step(".NET SDK", "brew install mise, then in this folder: mise trust && mise install dotnet")
        self.tools("dotnet")
        step(".NET SDK", "only a runtime", dotnet="No .NET SDKs were found.")
        step("Xcode", "Xcode is missing")
        self.tools("xcodebuild", "xcrun", "security")
        none = "xcode-select: error: tool 'xcodebuild' requires Xcode"
        step("Xcode", "from the App Store", xcode=none, xcode_code=1)
        step("Xcode", "too old", xcode="Xcode 14.3")
        step("Xcode's iOS platform", "-downloadPlatform iOS", sdks="macOS SDKs:")
        certificates = (self.fake / "certificates.pem").read_text()
        (self.fake / "certificates.pem").write_text("")
        step("Signing team", "Manage Certificates")
        (self.fake / "certificates.pem").write_text(certificates)
        step("iPhone", "No iPhone found", devices=[])
        step("iPhone", "tap Trust", devices=[iphone(pairingState="unpaired")])
        step("Unity's Android tools", "no SDK and no NDK and no OpenJDK" if not (editor / "PlaybackEngines/AndroidPlayer/NDK").exists() else "no SDK and no OpenJDK")
        for name in ["SDK/platform-tools", "NDK", "OpenJDK"]:
            (editor / "PlaybackEngines/AndroidPlayer" / name).mkdir(parents=True, exist_ok=True)
        step("adb", "No adb")
        shutil.copy2(self.root / "program", editor / "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb")
        step("Android phone", "USB debugging, on", adb="")
        found, last = self.doctor(*work, path=path)
        self.assertEqual({"Unity licence"}, {n for n, (state, _) in found.items() if state == "LOOK"} - {"Disk"}, found)
        self.assertTrue(last.startswith("DOCTOR: nothing to fix"), last)
        licence = self.root / "Library/Unity/licenses/UnityEntitlementLicense.xml"
        licence.parent.mkdir(parents=True)
        licence.write_text("")
        self.assertEqual("OK", self.doctor(*work, path=path)[0]["Unity licence"][0])
        self.assertEqual("LOOK", self.doctor(*work, path=path, first=True)[0]["Xcode's first start"][0])
        self.assertFalse((self.root / "new").exists())

    def test_doctor_starts_no_build(self):
        path = self.tools("xcodebuild", "xcrun", "security", *self.PROGRAMS)
        for name in ["NDK/build/cmake", "OpenJDK"]:
            (self.editor / "PlaybackEngines/AndroidPlayer" / name).mkdir(parents=True)
        (self.editor / "PlaybackEngines/AndroidPlayer/NDK/build/cmake/android.toolchain.cmake").write_text("")
        before = sorted(self.work.rglob("*"))
        found, last = self.doctor("--unity", str(self.editor), path=path)
        self.assertEqual(("OK", "Test phone"), found["iPhone"])
        self.assertEqual(("OK", "Pixel_9, API 36"), found["Android phone"])
        self.assertTrue(last.startswith("DOCTOR: nothing to fix"), last)
        self.assertEqual(before, sorted(self.work.rglob("*")))
        calls = {" ".join(json.loads(l)[:4]).split(" --json-output")[0] for l in (self.fake / "calls.txt").read_text().splitlines()}
        self.assertEqual({"xcodebuild -version", "xcodebuild -checkFirstLaunchStatus", "xcodebuild -showsdks", "xcrun devicectl list devices",
                          "security find-certificate -a -c", "adb devices -l", "adb -s SERIAL1 shell"} | {"cmake --version", "dotnet --version"}, calls)
        found, last = self.doctor("--unity", str(self.editor), "--only", "android", path=path)
        self.assertNotIn("Xcode", found)

    def test_dry_run_needs_nothing(self):
        for command, line in [("prepare", "make_ios_lua55.sh"), ("ios", "devicectl device install app"), ("android", "make_android_luajit.sh"), ("android", "monkey -p org.xluang.phone.luajit"),
                              ("android --app malloc", "monkey -p org.xluang.phone.malloc"), ("ios --app pool", "XLUA_SMALL_BLOCKS=ON")]:
            self.assertIn(line, self.phone(*command.split(), "--dry-run", path=str(self.root / "nowhere")))


if __name__ == "__main__":
    unittest.main(verbosity=1)
