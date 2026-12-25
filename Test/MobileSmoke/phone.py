#!/usr/bin/env python3
"""The phone test: doctor, then one command for each phone (PHONE.md).

    python3 Test/MobileSmoke/phone.py doctor
    python3 Test/MobileSmoke/phone.py ios
    python3 Test/MobileSmoke/phone.py android

doctor    looks for everything that the other commands need, the phones included,
          and says for each thing what to do. It builds and changes nothing; adb
          leaves its server running.
ios       builds xLua's native libraries (or takes them from --run ID, a run of
android   native-build.yml, or --artifacts DIR) and a Unity project in --work, then
          three apps with IL2CPP in release mode (APPS below; --app malloc, or
          pool on an iPhone, is a fourth, only when named). It installs each on
          the connected phone, starts it and waits for its result. All results are
          in one text file, which the last line names; it is written again after
          each step, so it is there whatever ends the command. The same command
          goes on from where it stopped; --again does everything again.
prepare   only the libraries and the project, for one or both platforms.

Everything that can be missing ends the command with one line that says what to
do. --dry-run prints each command without running it and needs nothing.
"""
import argparse
import collections
import errno
import hashlib
import json
import math
import os
from pathlib import Path
import re
import shlex
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import urllib.parse

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
RESULT = "xlua-phone-result.txt"
LIBRARY = {"ios": "Plugins/iOS/libxlua.a", "android": "Plugins/Android/libs/arm64-v8a/libxlua.so"}
# What differs between the apps. A free Apple ID may have three of its apps on a phone.
App = collections.namedtuple("App", "name engine incremental stripping title")
APPS = [App("on", "lua55", True, "High", "Lua 5.5, incremental collector on, High stripping (Unity's defaults)"),
        App("off", "lua55", False, "Medium", "Lua 5.5, incremental collector off, Medium stripping"),
        App("luajit", "luajit", True, "High", "LuaJIT, incremental collector on, High stripping"),
        # Only when named: "on" with the other allocator for Lua's small blocks. Android has the pool, iOS does not yet.
        App("pool", "lua55-pool", True, "High", "Lua 5.5 with XLUA_SMALL_BLOCKS=ON, incremental collector on, High stripping"),
        App("malloc", "lua55-malloc", True, "High", "Lua 5.5 with XLUA_SMALL_BLOCKS=OFF, incremental collector on, High stripping")]
OTHER_ALLOCATOR = {"ios": "pool", "android": "malloc"}
MODULES = {"ios": ("iOSSupport", "iOS Build Support"), "android": ("AndroidPlayer", "Android Build Support, with its SDK, NDK and OpenJDK")}


class Problem(Exception):
    """What is missing and what to do, for the owner."""
    log = None   # the file with the messages of the command that failed


def say(text):
    print(text, flush=True)


class Unsure(Exception):
    """What doctor cannot tell for certain, and what to look at."""


def brew(package):
    """How to install a program on a Mac that may be new."""
    return ("" if shutil.which("brew") else "install Homebrew (https://brew.sh), then ") + "brew install " + package


class Commands:
    """Runs the outside programs; with dry it only prints them."""

    def __init__(self, dry):
        self.dry = dry

    def show(self, cmd):
        say("+ " + " ".join(shlex.quote(str(c)) for c in cmd))

    def run(self, cmd, log, timeout, env=None, cwd=REPO):
        """The exit code; the output goes to log."""
        if self.dry:
            for key in sorted(env or {}):
                say("  %s=%s" % (key, shlex.quote(env[key])))
            self.show(cmd)
            return 0
        say("  (output in %s)" % log)
        log.parent.mkdir(parents=True, exist_ok=True)
        with open(log, "wb") as out:
            proc = subprocess.Popen([str(c) for c in cmd], stdout=out, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                                    env=dict(os.environ, **(env or {})), cwd=cwd, start_new_session=True)
            try:
                return proc.wait(timeout=timeout)
            except subprocess.TimeoutExpired:
                raise Problem("%s took longer than %d minutes. See %s" % (cmd[0], timeout // 60, log))
            finally:
                if proc.poll() is None:
                    os.killpg(proc.pid, signal.SIGKILL)
                    proc.wait()

    def read(self, cmd, timeout=60, dry_value="", cwd=None):
        """(exit code, output) of a short command."""
        if self.dry:
            self.show(cmd)
            return 0, dry_value
        try:
            r = subprocess.run([str(c) for c in cmd], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                               timeout=timeout, text=True, errors="replace", cwd=cwd)
        except subprocess.TimeoutExpired:
            return 1, "%s did not answer in %d seconds" % (Path(str(cmd[0])).name, timeout)
        except OSError as e:
            return 1, str(e)
        return r.returncode, r.stdout


def tail(log, lines=15):
    if not log.is_file():
        return ""
    return "\n".join(log.read_text(encoding="utf-8", errors="replace").splitlines()[-lines:])


def explain(log, known, what):
    """The Problem for a failed command: the first known message in its log, or its last lines."""
    text = log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""
    advice = next((advice for pattern, advice in known if re.search(pattern, text)), None)
    problem = Problem("%s failed: %s\nLog: %s" % (what, advice, log) if advice
                      else "%s failed. Its messages:\n%s\nLog: %s" % (what, "\n".join(errors_in(text)[:8]) or tail(log), log))
    problem.log = log
    return problem


def write_state(file, state):
    """Whole or not at all: after a full disk the same command must still find what was there."""
    new = file.with_suffix(".new")
    new.write_text(json.dumps(state, indent=1), encoding="utf-8")
    os.replace(new, file)


def errors_in(text):
    return [l for l in text.splitlines() if re.search(r"\berror\b|XLUA_NG_.*FAIL|Exception:", l, re.I)]


# ---------------------------------------------------------------- Unity

def version_key(name):
    return [int(n) for n in re.findall(r"\d+", name)[:4]]


def editors(folders):
    """{version: folder of the editor}, as Unity Hub installs them."""
    found = {}
    for folder in folders:
        for app in sorted(folder.glob("*/Unity.app")) + sorted(folder.glob("*/Editor/Unity")):
            home = app.parent if app.name == "Unity.app" else app.parent.parent
            if re.match(r"\d+\.\d+\.\d+", home.name):
                found[home.name] = home
    return found


def editor_home(engines):
    return engines.parents[2] if engines.parent.name == "Data" else engines.parent


def unity(a, platforms):
    """(version, executable, playback engines folder) of the editor to use."""
    if a.dry_run and not a.unity:
        home = Path("/Applications/Unity/Hub/Editor/6000.3.27f2")
        return home.name, home / "Unity.app/Contents/MacOS/Unity", home / "PlaybackEngines"
    if a.unity:
        home = a.unity.resolve()
        found = {home.name: home}
        if not (home / "Unity.app").exists() and not (home / "Editor/Unity").exists():
            raise Problem("No Unity editor in %s. Give the folder that holds Unity.app, such as "
                          "/Applications/Unity/Hub/Editor/6000.3.27f2" % home)
    else:
        found = editors([a.applications / "Unity/Hub/Editor", Path.home() / "Unity/Hub/Editor"])
        if not found:
            raise Problem("No Unity editor found in /Applications/Unity/Hub/Editor. Install Unity Hub (https://unity.com/download), and in it "
                          "Unity 6000.3 with iOS Build Support and Android Build Support, SDK, NDK and OpenJDK included. "
                          "An editor in another folder: --unity FOLDER.")
    good = {v: h for v, h in found.items() if version_key(v)[:2] >= [2021, 3]}
    if not good:
        raise Problem("xLua needs Unity 2021.3 or newer; found " + ", ".join(sorted(found)))

    def engines(home):
        inside = home / "Editor/Data/PlaybackEngines"
        return inside if inside.is_dir() else home / "PlaybackEngines"
    # The newest that has the modules, 6000.3 first: the version xLua is tested with most.
    order = sorted(good, key=lambda v: (version_key(v)[:2] == [6000, 3], version_key(v)), reverse=True)
    for version in order:
        if all((engines(good[version]) / MODULES[p][0]).is_dir() for p in platforms):
            home = good[version]
            exe = home / "Unity.app/Contents/MacOS/Unity"
            # The folder's name may say more than the version, which goes into the project.
            version = re.match(r"[\d.]+([a-z]+\d+)?", version).group()
            return version, exe if exe.exists() else home / "Editor/Unity", engines(home)
    names = [MODULES[p][1] for p in platforms if not (engines(good[order[0]]) / MODULES[p][0]).is_dir()]
    raise Problem("Unity %s has no %s. In Unity Hub: Installs, the gear of this version, Add modules.%s"
                  % (order[0], " and no ".join(names),
                     "\nTo test one platform only: phone.py ios (or android)" if len(platforms) > 1 else ""))


UNITY_ERRORS = [
    (r"No valid Unity Editor license|com\.unity\.editor\.headless|License is not active|Access token is unavailable",
     "Unity has no active licence. Open Unity Hub, sign in, and check Settings, Licenses."),
    (r"another Unity instance is running with this project", "the project is open in another Unity. Close it."),
    (r"Android SDK not found|Unable to locate Android SDK|Android NDK not found|JDK not found|Unable to list target platforms",
     "Unity has no Android SDK, NDK or JDK. In Unity Hub: Installs, the gear of this version, Add modules, "
     "Android SDK & NDK Tools and OpenJDK."),
    (r"No space left on device", "the disk is full."),
]


# ---------------------------------------------------------------- prepare

def dotnet(c):
    """The .NET SDK's program: the one that mise.toml pins, else the one on the PATH."""
    if os.environ.get("XLUA_DOTNET"):
        return os.environ["XLUA_DOTNET"]
    path = ""
    if shutil.which("mise"):
        code, text = c.read(["mise", "which", "dotnet"], cwd=REPO)
        path = text.strip() if code == 0 else ""
    path = path or shutil.which("dotnet")
    if not path:
        first = "" if shutil.which("mise") else brew("mise") + ", then "
        raise Problem("The .NET SDK is missing: %sin this folder: mise trust && mise install dotnet" % first)
    if c.read([path, "--version"], cwd=REPO)[0]:
        raise Problem("%s has no .NET SDK, only a runtime. In this folder: mise trust && mise install dotnet" % path)
    return path


def cmake(c):
    if not shutil.which("cmake"):
        raise Problem("cmake is missing: %s. Without it, use the libraries of a GitHub Actions run: phone.py ios --run ID (or android)" % brew("cmake"))
    found = re.search(r"version (\d+)\.(\d+)[\d.]*", c.read(["cmake", "--version"])[1])
    if found and (int(found.group(1)), int(found.group(2))) < (3, 22):
        raise Problem("cmake %s is too old, it needs 3.22: brew upgrade cmake" % found.group()[8:])
    return found.group() if found else "found"


def gh(c):
    if not shutil.which("gh"):
        raise Problem("--run needs GitHub's gh program: %s, then gh auth login. "
                      "Or download the artifacts in the browser, unpack them and use --artifacts DIR." % brew("gh"))
    return "found"


def own_ndk():
    return any(os.environ.get(k) for k in ["ANDROID_NDK", "ANDROID_NDK_HOME", "ANDROID_NDK_ROOT"])


def ndk(engines):
    folder = engines / "AndroidPlayer/NDK"
    if not own_ndk() and not (folder / "build/cmake/android.toolchain.cmake").is_file():
        raise Problem("No Android NDK. In Unity Hub: Installs, the gear of this version, Add modules, Android SDK & NDK Tools. "
                      "Or set ANDROID_NDK to an NDK folder.")
    return "from the environment" if own_ndk() else folder


def prepare_needs(a, c, platforms, engines):
    """[(name, check)] of what prepare needs besides Unity."""
    needs = []
    if a.run:
        needs.append(("gh", lambda: gh(c)))
    elif not a.artifacts:
        needs.append(("cmake", lambda: cmake(c)))
        if "android" in platforms and engines:
            needs.append(("Android NDK", lambda: ndk(engines)))
    return needs + [(".NET SDK", lambda: dotnet(c))]


def has_luascript(library):
    """Whether the library's build information (xlua_build_info) says that LuaScript is in it."""
    data = library.read_bytes()
    if b"preset=" not in data:
        raise Problem("%s has no build information: it was built before 2026-12-24. Take a newer one." % library)
    return b"luascript=on" in data


def wants_luajit(a):
    return any(app.engine == "luajit" for app in a.apps)


def wants_other_allocator(a, platform):
    return any(app.name == OTHER_ALLOCATOR[platform] for app in a.apps)


def libraries(a, c, platform, engines):
    """{engine: library file}, built here or taken from an artifact. LuaJIT may be missing: its app is then left out."""
    if a.run or a.artifacts:
        folder = a.artifacts
        name = "xlua-lua-5.5.1-" + platform
        if a.run:
            folder = a.work / "artifacts" / a.run
            say("Downloading " + name)
            log = a.work / "logs" / ("download-%s.log" % platform)
            if not (folder / name).is_dir() and c.run(["gh", "run", "download", a.run, "--name", name, "--dir", folder / name], log, 900):
                shutil.rmtree(folder / name, ignore_errors=True)
                raise explain(log, [(r"no (valid )?artifacts? (found|match)", "run %s has no artifact %s. It must be a run of "
                                     "native-build.yml that is not older than its artifacts are kept." % (a.run, name)),
                                    (r"gh auth login|401|403", "gh is not signed in: gh auth login")], "The download of " + name)
        files = [f for f in sorted(folder.rglob(Path(LIBRARY[platform]).name)) if f.as_posix().endswith(LIBRARY[platform])] if not c.dry \
            else [folder / LIBRARY[platform]]
        if not files:
            raise Problem("No %s below %s. Unpack the artifact %s there." % (LIBRARY[platform], folder, name))
        say("NOTE: the runs of native-build.yml have no LuaJIT for phones, so its app is left out. A local build has it.")
        return {"lua55": files[0]}
    env = {"XLUA_BUILD_ROOT": str(a.work / "native")}
    if platform == "android":
        env["ANDROID_ABIS"] = "arm64-v8a"
        if not own_ndk():
            env["ANDROID_NDK"] = str(engines / "AndroidPlayer/NDK")
    say("Building xLua's native library for " + platform)
    log = a.work / "logs" / ("native-%s.log" % platform)
    if c.run([REPO / "build" / ("make_%s_lua55.sh" % platform)], log, 1800, dict(env, XLUA_LUASCRIPT="ON")):
        raise explain(log, [(r"requires Xcode|No CMAKE_C_COMPILER|xcodebuild.*requires", "Xcode is not selected: "
                             "sudo xcode-select -s /Applications/Xcode.app"),
                            (r"CMake [\d.]+ or higher is required", "cmake is too old: brew upgrade cmake")], "The native build for " + platform)
    found = {"lua55": a.work / "native/plugin_lua55" / LIBRARY[platform]}
    if wants_other_allocator(a, platform):
        other, small_blocks = OTHER_ALLOCATOR[platform], "ON" if platform == "ios" else "OFF"
        say("Building the same with" + ("" if platform == "ios" else "out") + " the pool for small blocks")
        log = a.work / "logs" / ("native-%s-%s.log" % (platform, other))
        if c.run([REPO / "build" / ("make_%s_lua55.sh" % platform)], log, 1800,
                 dict(env, XLUA_BUILD_ROOT=str(a.work / ("native-" + other)), XLUA_LUASCRIPT="ON", XLUA_SMALL_BLOCKS=small_blocks)):
            raise explain(log, [], "The native build with XLUA_SMALL_BLOCKS=%s for %s" % (small_blocks, platform))
        found["lua55-" + other] = a.work / ("native-" + other) / "plugin_lua55" / LIBRARY[platform]
    if wants_luajit(a):
        say("Building the same with LuaJIT")
        log = a.work / "logs" / ("native-%s-luajit.log" % platform)
        if c.run([REPO / "build" / ("make_%s_luajit.sh" % platform)], log, 1800, env):
            say("NOTE: LuaJIT could not be built, so its app is left out. The report has its messages. Log: %s" % log)
        else:
            # The script for iOS writes into the repository, where git ignores it.
            found["luajit"] = (REPO / "build" if platform == "ios" else a.work / "native") / "plugin_luajit" / LIBRARY[platform]
    return found


def source():
    """The commit, and a mark for changes that are not committed: what a project was made from."""
    def git(*args):
        try:
            r = subprocess.run(["git", *args], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, cwd=REPO)
        except OSError:
            return b""   # a copy of the repository without git
        return r.stdout if r.returncode == 0 else b""
    commit = git("rev-parse", "HEAD").decode().strip()[:12] or "unknown commit"
    changes = git("diff", "HEAD")
    return commit + (" with changes " + hashlib.sha256(changes).hexdigest()[:8] if changes else "")


def prepare(a, c, platforms):
    version, _, engines = unity(a, platforms)
    say("Unity " + version)
    if not c.dry:
        # All of it before the first build, so that nothing is missing after minutes of work.
        for _, check in prepare_needs(a, c, platforms, engines):
            check()
        if "ios" in platforms and not a.run and not a.artifacts:
            xcode(a, c)
        a.work.mkdir(parents=True, exist_ok=True)
    for p in platforms:
        project = a.work / p
        # Beside the project while it is being made: what a stopped run left is ours to replace.
        unfinished = a.work / ("%s.unfinished" % p)
        if project.exists() and not c.dry and not (project / "phone.json").is_file() and not unfinished.is_file():
            raise Problem("%s exists and is not a project of phone.py. Move it away, or use --work DIR." % project)
        found = libraries(a, c, p, engines)
        if not c.dry:
            script = {engine: has_luascript(file) for engine, file in found.items()}
            for engine, file in found.items():
                kept = a.work / "libraries" / p / engine / file.name
                kept.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(file, kept)
            unfinished.write_text("phone.py is making the project %s, or was stopped while it did.\n" % project, encoding="utf-8")
            if project.exists():
                shutil.rmtree(project)
        log = a.work / "logs" / ("prepare-%s.log" % p)
        say("Preparing the Unity project for " + p)
        if c.run([sys.executable, HERE / "prepare.py", "--phone", "--output", project, "--unity-version", version, "--%s-plugin" % p, found["lua55"],
                  "--source-gen", a.work / "source-gen"], log, 1800):
            raise explain(log, [(r"no \.NET SDK|dotnet.*not found|No such file or directory: 'dotnet'|needs the \.NET SDK",
                                 "the .NET SDK is missing. brew install mise, then in this folder: mise trust && mise install dotnet")],
                          "prepare.py for " + p)
        if not c.dry:
            write_state(project / "phone.json", {"unity": version, "editor": str(engines), "luascript": script, "source": source(),
                                                 "libraries": libraries_from(a), "luajit_tried": bool(a.run or a.artifacts or wants_luajit(a)),
                                                 "luajit_failed": wants_luajit(a) and not (a.run or a.artifacts) and "luajit" not in found})
            unfinished.unlink()
            if not script["lua55"]:
                say("NOTE: this library has no LuaScript, so its 4 checks will say NOT RUN. A local build (without --run) has it.")
    say("PREPARED: %s" % a.work)


def libraries_from(a):
    return "run " + a.run if a.run else "folder " + str(a.artifacts) if a.artifacts else "built here"


def prepared(a, platform):
    """What phone.json says, or None when there is no project of this source with these libraries.
    One made without LuaJIT will do when it could not be had, not when that run did not ask for it (--app on)."""
    file = a.work / platform / "phone.json"
    state = json.loads(file.read_text()) if file.is_file() else {}
    return state if state.get("source") == source() and state.get("libraries") == libraries_from(a) \
        and (state.get("luajit_tried") or not wants_luajit(a)) \
        and ("lua55-" + OTHER_ALLOCATOR[platform] in state["luascript"] or not wants_other_allocator(a, platform) or a.run or a.artifacts) else None


# ---------------------------------------------------------------- iPhone

LICENCE = "Xcode's licence is not accepted: sudo xcodebuild -license accept"


def xcode(a, c):
    """Xcode's version."""
    if c.dry:
        return ""
    missing = Problem("Xcode is missing. iOS needs a Mac with Xcode 15 or newer from the App Store. Open it once after the installation.")
    if not shutil.which("xcrun") or not shutil.which("xcodebuild"):
        raise missing
    code, text = c.read(["xcodebuild", "-version"])
    if code:
        if "license" in text:
            raise Problem(LICENCE)
        # Every Mac has a program xcodebuild, which says "requires Xcode" also where there is no Xcode.
        installed = sorted(a.applications.glob("Xcode*.app"))
        if not installed:
            raise missing
        raise Problem("Xcode is not selected: sudo xcode-select -s %s\n%s" % (shlex.quote(str(installed[0])), text.strip()))
    found = re.search(r"Xcode (\d+)[\d.]*", text)
    if found and int(found.group(1)) < 15:
        raise Problem("%s is too old: xcrun devicectl needs Xcode 15 or newer." % found.group())
    return found.group() if found else text.strip()


def team(a, c):
    if a.team:
        a.private.append(a.team)
        return a.team
    if c.dry:
        c.show(["security", "find-certificate", "-a", "-c", "Apple Development", "-p"])
        return "TEAMID0000"
    code, pems = c.read(["security", "find-certificate", "-a", "-c", "Apple Development", "-p"])
    teams = {}
    for pem in re.findall(r"-----BEGIN CERTIFICATE-----.*?-----END CERTIFICATE-----", pems if code == 0 else "", re.S):
        r = subprocess.run(["openssl", "x509", "-noout", "-subject", "-checkend", "0"], input=pem, stdout=subprocess.PIPE,
                           stderr=subprocess.DEVNULL, text=True)
        found = re.search(r"OU ?= ?([A-Z0-9]{10})", r.stdout)
        if found and r.returncode == 0:
            name = re.search(r"\bO ?= ?([^,/]+)", r.stdout)
            teams[found.group(1)] = name.group(1).strip() if name else ""
    a.private += [*teams, *teams.values()]
    if not teams:
        raise Problem("No signing team found. In Xcode: Settings, Accounts, add your Apple ID (a free one works), then Manage Certificates, "
                      "+, Apple Development. Or give the team: --team ABCDE12345")
    if len(teams) > 1:
        raise Problem("More than one signing team. Choose one with --team:\n" + "\n".join("  --team %s   %s" % t for t in sorted(teams.items())))
    return next(iter(teams))


def choose(devices, wanted, what):
    """One of [(id, name)]."""
    if wanted:
        devices = [d for d in devices if wanted in d]
        if not devices:
            raise Problem("No connected %s with the id or name %s" % (what, wanted))
    if len(devices) > 1:
        raise Problem("More than one %s is connected. Choose one with --device:\n%s" % (what, "\n".join("  --device %s   %s" % d for d in devices)))
    return devices[0]


def devicectl(c, args):
    with tempfile.TemporaryDirectory() as folder:
        file = Path(folder) / "out.json"
        code, text = c.read(["xcrun", "devicectl", *args, "--json-output", file], 120)
        if not file.is_file():
            raise Problem(LICENCE if "license" in text else "xcrun devicectl %s failed:\n%s" % (" ".join(args[:2]), text.strip()))
        return json.loads(file.read_text(encoding="utf-8"))


def iphone(a, c):
    """(id, name) of the connected iPhone."""
    ready, problems = [], []
    for d in devicectl(c, ["list", "devices"]).get("result", {}).get("devices", []):
        hardware, connection, properties = d.get("hardwareProperties", {}), d.get("connectionProperties", {}), d.get("deviceProperties", {})
        if hardware.get("platform") != "iOS" or hardware.get("reality", "physical") != "physical":
            continue
        label = properties.get("name", "") or hardware.get("marketingName", "")
        udid = hardware.get("udid") or d["identifier"]
        a.private += [udid, label]
        system = properties.get("osVersionNumber", "")
        if a.device and a.device not in (udid, label):
            continue
        if re.match(r"\d+", system) and int(re.match(r"\d+", system).group()) < 17:
            problems.append("%s has iOS %s; Xcode's devicectl needs iOS 17 or newer on it." % (label, system))
        elif connection.get("pairingState") != "paired":
            problems.append("%s does not trust this Mac. Unlock it, connect it by cable and tap Trust." % label)
        elif connection.get("tunnelState") == "unavailable":
            problems.append("%s is known but not connected. Connect it by cable and unlock it." % label)
        elif properties.get("developerModeStatus") == "disabled":
            problems.append("%s has Developer Mode off. On the phone: Settings, Privacy & Security, Developer Mode, on; it restarts. "
                            "If the switch is not there, open Xcode with the phone connected, then open Settings again." % label)
        else:
            ready.append((udid, label))
    if not ready:
        raise Problem("\n".join(problems) or "No iPhone found. Connect it by cable, unlock it and tap Trust. It needs iOS 17 or newer.")
    return choose(ready, a.device, "iPhone")


class Iphone:
    pages = "16 KB pages: every iPhone has them"

    def __init__(self, a, c):
        self.c, self.a = c, a
        xcode(a, c)
        self.team = team(a, c)
        if c.dry:
            c.show(["xcrun", "devicectl", "list", "devices", "--json-output", "FILE"])
            self.id, self.label = "DEVICE-ID", ""
            return
        self.id, self.label = iphone(a, c)
        say("iPhone: " + self.label)

    def app_id(self, name):
        # An identifier belongs to the first team that registers it, so the team is a part of it.
        return "%s.%s" % (self.a.app_id or "org.xluang.phone." + self.team.lower(), name)

    method, target, built = "SmokeBuild.BuildIos", "iOS", "unity-ios-smoke"

    def install(self, app, out):
        derived, log = out / "DerivedData", self.a.work / "logs" / ("xcodebuild-%s.log" % app)
        say("Compiling and signing with Xcode. If the Mac asks for a password for codesign, type the one of your Mac account and choose Always Allow.")
        if self.c.run(["xcodebuild", "-project", out / self.built / "Unity-iPhone.xcodeproj", "-scheme", "Unity-iPhone", "-configuration", "Release",
                       "-destination", "id=" + self.id, "-derivedDataPath", derived, "-allowProvisioningUpdates", "CODE_SIGN_STYLE=Automatic",
                       "DEVELOPMENT_TEAM=" + self.team, "build"], log, 3600):
            raise explain(log, [
                (r"No Account for Team|No Accounts?:|Unable to log in|session has expired", "Xcode is not signed in for team %s. In Xcode: Settings, "
                 "Accounts, add your Apple ID or sign in again." % self.team),
                (r"maximum (number of )?App IDs?|maximum number of apps", "a free Apple ID may make 10 app identifiers in 7 days. Use "
                 "--app on, or the identifier of an app you already have with --app-id."),
                (r"cannot be registered to your development team|identifier .* is not available", "the app identifier %s belongs to another team. "
                 "Choose your own prefix: --app-id com.yourname.xlua" % self.app_id(app)),
                (r"device is not registered|doesn't include the currently selected device", "the phone is not in the team's device list. A paid "
                 "team's admin must add it, or use your own Apple ID with --team."),
                (r"No profiles for|requires a provisioning profile", "Xcode has no provisioning profile. Open %s once in Xcode and choose your team "
                 "in Signing & Capabilities." % (out / self.built / "Unity-iPhone.xcodeproj")),
                (r"errSecInternalComponent|User interaction is not allowed", "the keychain is locked. Run: security unlock-keychain, then again "
                 "phone.py ios"),
                (r"is not installed\. (To use with Xcode|Please download)|iOS [\d.]+ Platform Not Installed", "Xcode has no iOS platform: "
                 "xcodebuild -downloadPlatform iOS"),
                (r"Unable to find a destination|device is locked|is busy: ", "Xcode cannot use the phone now. Unlock it, wait until Xcode's "
                 "Window, Devices and Simulators shows it as ready, and run this again."),
            ], "xcodebuild")
        apps = sorted((derived / "Build/Products/Release-iphoneos").glob("*.app")) if not self.c.dry else [derived / "Build/Products/Release-iphoneos/xLua.app"]
        if not apps:
            raise Problem("xcodebuild made no app. Log: %s" % log)
        self.bundle = apps[0].name
        code, text = self.c.read(["xcrun", "devicectl", "device", "install", "app", "--device", self.id, apps[0]], 600)
        if code:
            if re.search(r"maximum number of (installed )?apps|MaximumNumberOfFreeAppsReached|0xe8008021", text, re.I):
                raise Problem("a free Apple ID may have 3 of its apps on the phone. Delete one and run this again.")
            raise Problem("The app could not be installed. Unlock the phone and run this again.\n" + text.strip()[-1500:])

    def start(self, app):
        """None, or what the owner must do before it can start."""
        code, text = self.c.read(["xcrun", "devicectl", "device", "process", "launch", "--terminate-existing", "--device", self.id, app], 120)
        if code == 0:
            return None
        if re.search(r"explicitly trusted|invalid code signature|Security", text):
            return "On the phone: Settings, General, VPN & Device Management, your Apple ID, Trust. The phone needs the internet for it."
        if re.search(r"[Ll]ocked", text):
            return "Unlock the phone."
        return "The app does not start. Unlock the phone, or open the app by hand. devicectl says: " + text.strip()[-600:]

    def alive(self, app):
        """Whether the app's process exists, or None when devicectl does not say."""
        try:
            running = devicectl(self.c, ["device", "info", "processes", "--device", self.id])["result"]["runningProcesses"]
        except (Problem, KeyError, ValueError):
            return None
        return any("/%s/" % self.bundle in urllib.parse.unquote(p.get("executable", "")) for p in running)

    def fetch(self, app):
        with tempfile.TemporaryDirectory() as folder:
            file = Path(folder) / RESULT
            self.c.read(["xcrun", "devicectl", "device", "copy", "from", "--device", self.id, "--domain-type", "appDataContainer",
                         "--domain-identifier", app, "--source", "Documents/" + RESULT, "--destination", file], 60)
            return file.read_text(encoding="utf-8", errors="replace") if file.is_file() else ""


# ---------------------------------------------------------------- Android

def find_adb(c, engines):
    adb = engines / "AndroidPlayer/SDK/platform-tools/adb"
    home = os.environ.get("ANDROID_HOME") or os.environ.get("ANDROID_SDK_ROOT")
    choices = [adb] + ([Path(home) / "platform-tools/adb"] if home else []) + ([Path(shutil.which("adb"))] if shutil.which("adb") else [])
    found = adb if c.dry else next((f for f in choices if f.is_file()), None)
    if found is None:
        raise Problem("No adb. In Unity Hub: Installs, the gear of this version, Add modules, Android SDK & NDK Tools. "
                      "Or: " + brew("--cask android-platform-tools"))
    return found


def android_phone(a, c, adb):
    """(id, model, API level) of the connected Android phone."""
    code, text = c.read([adb, "devices", "-l"])
    if c.dry:
        return "SERIAL", "", ""
    ready, problems = [], []
    for line in text.splitlines():
        m = re.match(r"(\S+)\s+(device|unauthorized|offline|no permissions)\b(.*)", line)
        if not m or a.device and a.device != m.group(1):
            continue
        a.private.append(m.group(1))
        model = re.search(r"model:(\S+)", m.group(3))
        if m.group(2) == "device":
            ready.append((m.group(1), model.group(1) if model else ""))
        elif m.group(2) == "unauthorized":
            problems.append("%s does not trust this Mac. Unlock it and tap Allow for USB debugging." % m.group(1))
        else:
            problems.append("%s is %s. Disconnect the cable and connect it again." % (m.group(1), m.group(2)))
    if not ready:
        raise Problem("\n".join(problems) or "No Android phone found. On the phone: Settings, About phone, tap Build number 7 times; then "
                      "Developer options, USB debugging, on. Connect it by cable and tap Allow. A cable that only charges does not work."
                      + ("" if code == 0 else "\nadb says: " + text.strip()))
    serial, model = choose(ready, a.device, "Android phone")
    abis, sdk = (c.read([adb, "-s", serial, "shell", "getprop", p])[1].strip() for p in ["ro.product.cpu.abilist", "ro.build.version.sdk"])
    if "arm64-v8a" not in abis:
        raise Problem("%s has no arm64-v8a processor mode (it has %s)." % (model, abis))
    if sdk.isdigit() and int(sdk) < 26:
        raise Problem("%s has Android API %s; this app needs 26 (Android 8) or newer." % (model, sdk))
    return serial, model, sdk


class Android:
    pages = ""

    def __init__(self, a, c, engines):
        self.c, self.a = c, a
        self.adb = find_adb(c, engines)
        self.id, model, sdk = android_phone(a, c, self.adb)
        self.label = ""
        if not c.dry:
            say("Android phone: %s, API %s" % (model, sdk))

    def shell(self, *args, timeout=60):
        return self.c.read([self.adb, "-s", self.id, "shell", *args], timeout)[1]

    def app_id(self, name):
        return "%s.%s" % (self.a.app_id or "org.xluang.phone", name)

    method, target, built = "SmokeBuild.BuildAndroid", "Android", "unity-android-smoke.apk"

    def install(self, app, out):
        apk = out / self.built
        code, text = self.c.read([sys.executable, HERE / "check_apk_16k.py", "--unity-libs-ok", apk])
        self.pages = "16 KB pages: " + ("PASS, the APK's libraries are aligned" if code == 0 else "FAIL\n" + text.strip())
        if not self.c.dry:
            say(self.pages)
        install = [self.adb, "-s", self.id, "install", "-r", apk]
        code, text = self.c.read(install, 600)
        if "INSTALL_FAILED_UPDATE_INCOMPATIBLE" in text or "INSTALL_FAILED_VERSION_DOWNGRADE" in text:
            # An app of the same test, built on another machine.
            self.c.read([self.adb, "-s", self.id, "uninstall", self.app_id(app)], 120)
            code, text = self.c.read(install, 600)
        if code:
            if "USER_RESTRICTED" in text:
                raise Problem("The phone refused the app. Turn on Install via USB in Developer options, and tap Install when the phone asks.")
            if "INSUFFICIENT_STORAGE" in text:
                raise Problem("The phone's storage is full.")
            raise Problem("The app could not be installed:\n" + text.strip()[-1500:])

    def start(self, app):
        self.shell("input", "keyevent", "KEYCODE_WAKEUP")
        self.shell("am", "force-stop", app)
        code, text = self.c.read([self.adb, "-s", self.id, "shell", "monkey", "-p", app, "-c", "android.intent.category.LAUNCHER", "1"])
        return None if code == 0 and "No activities found" not in text else "The app does not start: " + text.strip()[-600:]

    def alive(self, app):
        return bool(self.shell("pidof", app).strip())

    def fetch(self, app):
        code, text = self.c.read([self.adb, "-s", self.id, "shell", "cat", "/sdcard/Android/data/%s/files/%s" % (app, RESULT)])
        return text if code == 0 else ""


# ---------------------------------------------------------------- build and run

def follow(phone, app, build, a):
    """The text of the finished result file. Starts an app that ended in a check again: it then leaves that check out."""
    started, told, crashes = False, None, 0
    deadline = time.monotonic() + a.wait * 60
    text, changed = "", time.monotonic()
    # The same build may have ended in a FAIL before. The app deletes that file when it starts, but not at once.
    before = phone.fetch(app).replace("\r", "")
    if not re.search(r"^XLUA_PHONE_RESULT (?!PASS)", before, re.M):
        before = None
    while time.monotonic() < deadline:
        if not started:
            todo = phone.start(app)
            if todo and todo != told:
                say("ACTION NEEDED: %s\n  (trying again until it works)" % todo)
                told = todo
            if todo is None:
                started, changed = True, time.monotonic()
                say("The app runs. Leave the phone unlocked; it takes about a minute and a half.")
            else:
                time.sleep(a.poll)
                continue
        now = phone.fetch(app).replace("\r", "")
        # A file of an older build is not this run's.
        if "XLUA_PHONE_BUILD " + build not in now.splitlines()[:1] or now == before:
            now = ""
        if now:
            before = None   # this start's own file: from here on, also the same text as before is new
        if now != text:
            text, changed = now, time.monotonic()
        if re.search(r"^XLUA_PHONE_RESULT ", text, re.M):
            return text
        if time.monotonic() - changed > a.stall:
            changed = time.monotonic()
            last = ([l[8:] for l in text.splitlines() if l.startswith("RUNNING ")] or ["the start"])[-1]
            if phone.alive(app) is False:
                if crashes == 5:
                    break
                crashes += 1
                say("The app ended during: %s. Starting it again; it then leaves this check out." % last)
                started = False
            else:
                say("ACTION NEEDED: nothing new since \"%s\". Unlock the phone and bring the app to the front; if it is closed, open it." % last)
        time.sleep(a.poll)
    raise Problem("No finished result; the app ended %d times. Last lines:\n%s\nPhotograph the phone's screen."
                  % (crashes, "\n".join(text.splitlines()[-5:]) or "(none)"))


class Report:
    """The one file to send: every app of a platform, also when the command could not finish."""

    def __init__(self, a, platform):
        self.a, self.platform = a, platform
        self.file = a.work / ("xlua-ng-phone-%s.txt" % platform)
        self.problems, self.unity, self.results = [], "", {}

    def problem(self, e):
        text = str(e)
        log = getattr(e, "log", None)
        if log and log.is_file():
            lines = log.read_text(encoding="utf-8", errors="replace").splitlines()
            errors = list(dict.fromkeys(l.strip() for l in errors_in("\n".join(lines))))[:20]
            text += "\nErrors in the log:\n%s\nThe log's last 40 lines:\n%s" % ("\n".join(errors) or "(none)", "\n".join(lines[-40:]))
        self.problems.append(text)

    def write(self):
        if self.a.dry_run:
            return
        done = [(app, self.results[app.name]) for app in APPS if app.name in self.results and self.results[app.name].get("text")]
        lines = ["XLUA-NG PHONE TEST, " + {"ios": "iOS", "android": "Android"}[self.platform], "",
                 "Source: %s. Unity %s." % (source(), self.unity or "not found")]
        device = next((l[18:].split(" | ") for _, r in done for l in r["text"].splitlines() if l.startswith("XLUA_PHONE_DEVICE ")), None)
        lines += ["Phone: " + (", ".join(device[:3]) if device else "no app has run"), ""]
        for app in APPS:
            r = self.results.get(app.name, {})
            if app.name in OTHER_ALLOCATOR.values() and app not in self.a.apps and not r.get("text"):
                continue
            last = next((l for l in r.get("text", "").splitlines() if l.startswith("XLUA_PHONE_RESULT ")), None)
            lines += [app.title + ":", "  %s" % (last[18:] if last else "no result"),
                      "  %d seconds on the phone. %s" % (r["seconds"], r["pages"]) if last else ""]
        for text in self.problems:
            lines += ["", "PROBLEM: " + text]
        lines += ["", "SPEED. Less is better."] + speed([(app, r["text"]) for app, r in done])
        for app, r in done:
            lines += ["", "=" * 20 + " " + app.title, r["text"].strip()]
        self.a.work.mkdir(parents=True, exist_ok=True)
        self.file.write_text(scrub("\n".join(lines) + "\n", self.a.private), encoding="utf-8")


def speed(texts):
    """The BENCH, FRAMES and MEMORY lines of the apps side by side; the ratio is to the first app."""
    if not texts:
        return ["(no app has run)"]
    times, names = [], []
    for _, text in texts:
        found = {}
        for l in text.splitlines():
            m = re.match(r"BENCH [^:]+: (.+?) ([\d.]+) ns \(", l)
            if m:
                found[m.group(1)] = float(m.group(2))
        names += [n for n in found if n not in names]
        times.append(found)
    games = [n for n in names if n.startswith("game_")]
    mean = "mean of the game_ programs"
    for found in times:
        have = [found[n] for n in games if found.get(n)]
        if games and len(have) == len(games):
            found[mean] = math.exp(sum(math.log(v) for v in have) / len(have))
    heads = {"on": "collector on", "off": "collector off", "luajit": "LuaJIT", "pool": "pool", "malloc": "no pool"}
    head = "%-30s %14s" % ("nanoseconds", heads[texts[0][0].name]) + "".join(" %14s %6s" % (heads[app.name], "ratio") for app, _ in texts[1:])
    rows = [head]
    for name in ([mean] if games else []) + names:
        first = times[0].get(name)
        row = "%-30s %14s" % (name, "%.1f" % first if first else "-")
        for found in times[1:]:
            value = found.get(name)
            row += " %14s %6s" % ("%.1f" % value if value else "-", "%.2f" % (value / first) if value and first else "-")
        rows.append(row)
    for app, text in texts:
        rows += ["%s: %s" % (heads[app.name], l) for l in text.splitlines() if l.startswith(("FRAMES ", "MEMORY "))]
    return rows


def scrub(text, private):
    """Without what belongs to the owner: the home folder, the phone's name and id, the signing team, mail addresses."""
    text = text.replace(str(Path.home()), "~")
    text = re.sub(r"/(?:Users|home)/[^/\s\"':]+", "~", text)
    for word in sorted({w for w in private if w and len(w) > 3 and w.lower() not in ("iphone", "phone", "android")}, key=len, reverse=True):
        text = re.sub(re.escape(word), "(left out)", text, flags=re.I)
    return re.sub(r"[\w.+-]+@[\w-]+(\.[\w-]+)+", "(mail address)", text)


def build_and_run(a, c, platform):
    """Runs the apps, and writes the report whatever happens."""
    report = Report(a, platform)
    try:
        code = run_apps(a, c, platform, report)
    except (Problem, OSError) as e:
        problem = no_room(e) if isinstance(e, OSError) else str(e)
        report.problem(e)
        say("\nPROBLEM: %s\nThen run the same command again; it goes on from here." % problem)
        code = 2
    except KeyboardInterrupt:
        report.problem("stopped with Ctrl-C")
        say("\nStopped. The same command goes on from here.")
        code = 130
    if not c.dry:
        try:
            report.write()
        except OSError as e:
            say("The report could not be written: " + no_room(e))
            return 2
        say("\nSEND THIS FILE: %s" % report.file)
    return code


def no_room(e):
    return "%s. %s" % (e, "Make room on the disk." if e.errno == errno.ENOSPC else "Send this line.")


def run_apps(a, c, platform, report):
    state = {"unity": "", "luascript": {"lua55": True}}
    folder = a.work / "results"
    if not c.dry:
        if a.again:
            for app in a.apps:
                (folder / ("%s-%s.json" % (platform, app.name))).unlink(missing_ok=True)
        if prepared(a, platform) is None:
            prepare(a, c, [platform])
        state = prepared(a, platform)
    else:
        prepare(a, c, [platform])
        state["luascript"].update({"luajit": False, "lua55-" + OTHER_ALLOCATOR[platform]: True})
    if a.unity is None and state.get("editor"):
        a.unity = editor_home(Path(state["editor"]))
    version, exe, engines = unity(a, [platform])
    report.unity = version
    if state["unity"] and version != state["unity"]:
        prepare(a, c, [platform])
        state = prepared(a, platform)
    project, key = a.work / platform, "%s, Unity %s, libraries %s" % (state.get("source"), version, libraries_from(a))
    saved = {}
    for app in APPS:
        file = folder / ("%s-%s.json" % (platform, app.name))
        old = json.loads(file.read_text()) if file.is_file() and not c.dry else {}
        saved[app.name] = old if old.get("key") == key else {"key": key}
    report.results = saved
    report.write()
    # The phone first: a missing one shows before the long build.
    phone = Iphone(a, c) if platform == "ios" else Android(a, c, engines)
    for r in saved.values():
        # What another phone said is no result of this one. The build is the same.
        if r.get("phone") != phone.id:
            for name in ["text", "seconds", "pages"]:
                r.pop(name, None)
            r["phone"] = phone.id
    failed = False
    for app in a.apps:
        r = saved[app.name]
        if app.engine not in state["luascript"]:
            say("\nLeft out: %s (no library)" % app.title)
            if app.engine == "luajit" and state.get("luajit_failed"):
                report.problem(explain(a.work / "logs" / ("native-%s-luajit.log" % platform), [], "The LuaJIT build for " + platform))
                report.write()
            failed = failed or bool(a.app)   # asked for by name
            continue
        if re.search(r"^XLUA_PHONE_RESULT PASS", r.get("text", ""), re.M):
            say("\nAlready done: %s (--again repeats it)" % app.title)
            failed = failed or "FAIL" in r["pages"]
            continue
        say("\n" + app.title)
        out = a.work / "builds" / platform / app.name
        if not (r.get("built") and out.is_dir()):
            r["build"] = "%s-%s-%s" % (platform, app.name, time.strftime("%Y%m%d-%H%M%S"))
            build_app(a, c, app, r["build"], project, out, exe, phone, version, state["luascript"][app.engine])
            r["built"] = True
            save(c, folder, platform, app, r)
        else:
            say("Built already.")
        say("The phone is needed now: connected and unlocked.")
        phone.install(app.name, out)
        r["pages"] = phone.pages
        name = phone.app_id(app.name)
        if c.dry:
            phone.start(name)
            phone.fetch(name)
            continue
        started = time.monotonic()
        r["text"] = follow(phone, name, r["build"], a)
        r["seconds"] = round(time.monotonic() - started)
        save(c, folder, platform, app, r)
        report.write()
        shown = [l for l in r["text"].splitlines() if l.strip() and not l.startswith(("RUNNING ", "XLUA_PHONE_BUILD", "XLUA_PHONE_START"))]
        say("\n".join(shown))
        say(phone.pages)
        failed = failed or not shown[-1].startswith("XLUA_PHONE_RESULT PASS") or "FAIL" in phone.pages
    return 1 if failed else 0


def save(c, folder, platform, app, r):
    if not c.dry:
        folder.mkdir(parents=True, exist_ok=True)
        write_state(folder / ("%s-%s.json" % (platform, app.name)), r)


def build_app(a, c, app, build, project, out, exe, phone, version, luascript):
    say("Building it in Unity %s (the longest step)" % version)
    if not c.dry:
        shutil.rmtree(out, ignore_errors=True)
        out.mkdir(parents=True)
        resources = project / "Assets/Resources"
        resources.mkdir(exist_ok=True)
        (resources / "xlua-phone-build.txt").write_text("%s\n%s\n%s\n" % (build, app.stripping, "on" if app.incremental else "off"))
        platform = "ios" if phone.target == "iOS" else "android"
        name = Path(LIBRARY[platform]).name
        used = [f for f in (project / "Assets").rglob(name) if "Plugins" in f.parts]
        if len(used) != 1:
            raise Problem("%d files %s in %s. Move the folder away and run this again." % (len(used), name, project))
        shutil.copy2(a.work / "libraries" / platform / app.engine / name, used[0])
    env = {"XLUA_SMOKE_OUTPUT_ROOT": str(out), "XLUA_SMOKE_STRIPPING": app.stripping, "XLUA_SMOKE_RELEASE": "1",
           "XLUA_SMOKE_INCREMENTAL_GC": "1" if app.incremental else "0", "XLUA_SMOKE_APP_ID": phone.app_id(app.name),
           "XLUA_SMOKE_PRODUCT": "xLua " + app.name, "XLUA_SMOKE_DEFINES": "XLUA_LUASCRIPT" if luascript else ""}
    log = a.work / "logs" / ("unity-%s-%s.log" % (phone.target.lower(), app.name))
    cmd = [exe, "-batchmode", "-quit", "-projectPath", project, "-buildTarget", phone.target, "-executeMethod", phone.method, "-logFile", "-"]
    code = c.run(cmd, log, 5400, env)
    if code or not c.dry and "XLUA_NG_BUILD_PASS" not in log.read_text(encoding="utf-8", errors="replace"):
        raise explain(log, UNITY_ERRORS, "The Unity build")


# ---------------------------------------------------------------- doctor

def licence():
    # Where Unity's manual says that its licence files are; a floating licence of a company may be elsewhere.
    files = sorted((Path.home() / "Library/Unity/licenses").glob("*.xml")) + [Path("/Library/Application Support/Unity/Unity_lic.ulf")]
    found = next((f for f in files if f.is_file()), None)
    if not found:
        raise Unsure("no licence file found. Open Unity Hub, sign in, and look at Settings, Licenses; a free Personal licence works.")
    return "%s (whether it is still valid shows in the first build)" % found


def first_launch(c):
    if c.read(["xcodebuild", "-checkFirstLaunchStatus"])[0]:
        raise Unsure("Xcode may not have finished its first start. Open Xcode once and let it install what it asks for, or: "
                     "sudo xcodebuild -runFirstLaunch")
    return "done"


def ios_sdk(c):
    code, text = c.read(["xcodebuild", "-showsdks"])
    found = re.search(r"-sdk iphoneos([\d.]+)", text)
    if not found:
        raise Problem("Xcode has no iOS platform: xcodebuild -downloadPlatform iOS")
    return "iOS " + found.group(1)


def android_tools(engines):
    missing = [n for n in ["SDK", "NDK", "OpenJDK"] if not (engines / "AndroidPlayer" / n).is_dir()]
    if missing:
        raise Problem("Unity's folder has no %s. In Unity Hub: Installs, the gear of this version, Add modules, Android SDK & NDK Tools and OpenJDK. "
                      "Only if Unity's Settings, External Tools name others, go on without." % " and no ".join(missing))
    return "SDK, NDK and OpenJDK"


def disk(a):
    folder = next(f for f in [a.work, *a.work.parents] if f.is_dir())
    free = shutil.disk_usage(folder).free / 1e9
    if free < 20:
        raise Unsure("%.0f GB free at %s. Two Unity projects and six builds may need more than that (nobody has measured it)." % (free, folder))
    return "%.0f GB free" % free


def doctor(a, c):
    """One line per thing that the other commands need, in the order in which they would miss it."""
    platforms = [a.only] if a.only else ["ios", "android"]
    count = {"OK": 0, "LOOK": 0, "FIX": 0}

    def check(name, look):
        try:
            state, value, text = "OK", look(), None
        except Unsure as e:
            state, value, text = "LOOK", None, str(e)
        except Problem as e:
            state, value, text = "FIX", None, str(e)
        count[state] += 1
        shown = value[0] if isinstance(value, tuple) else value
        say("%-5s %s: %s" % (state, name, " ".join((text or str(shown)).split())))
        return value

    editor = check("Unity", lambda: unity(a, platforms))
    engines = editor[2] if editor else None
    check("Unity licence", licence)
    for name, look in prepare_needs(a, c, platforms, engines):
        check(name, look)
    if "ios" in platforms:
        if check("Xcode", lambda: xcode(a, c)):
            check("Xcode's first start", lambda: first_launch(c))
            check("Xcode's iOS platform", lambda: ios_sdk(c))
            check("Signing team", lambda: team(a, c))
            check("iPhone", lambda: iphone(a, c)[1])
        else:
            say("      Signing team, iPhone: not looked at, they need Xcode")
    if "android" in platforms:
        if engines:
            check("Unity's Android tools", lambda: android_tools(engines))
        # Without Unity, an adb on the PATH can still look for the phone.
        adb = check("adb", lambda: find_adb(c, engines or a.applications))
        if adb:
            check("Android phone", lambda: "%s, API %s" % android_phone(a, c, adb)[1:])
        else:
            say("      Android phone: not looked at, it needs adb")
    check("Disk", lambda: disk(a))
    if count["FIX"]:
        say("\nDOCTOR: %d to fix, from the top. Then run phone.py doctor again." % count["FIX"])
        return 2
    say("\nNext: phone.py " + ", then phone.py ".join(platforms))
    say("DOCTOR: nothing to fix" + (", %d to look at" % count["LOOK"] if count["LOOK"] else ""))
    return 0


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("command", choices=["doctor", "ios", "android", "prepare"])
    p.add_argument("--work", type=Path, default=Path.home() / "xlua-ng-phone", help="the working folder (default: ~/xlua-ng-phone)")
    p.add_argument("--unity", type=Path, help="the editor's folder (default: the newest in Unity Hub's folder, 6000.3 first)")
    p.add_argument("--only", choices=["ios", "android"], help="doctor and prepare: one platform")
    p.add_argument("--run", help="the id of a run of native-build.yml whose libraries to use")
    p.add_argument("--artifacts", type=Path, help="a folder with the unpacked artifacts of such a run")
    p.add_argument("--team", help="ios: the signing team's id (default: the one in the keychain)")
    p.add_argument("--app-id", help="the start of the app identifiers; the app's name is added")
    p.add_argument("--device", help="the phone's id, when several are connected")
    p.add_argument("--app", choices=[app.name for app in APPS], action="append", help="one app only: the collector on or off, LuaJIT, on an iPhone with the pool for small blocks, on Android without it (default: the first three)")
    p.add_argument("--again", action="store_true", help="ios and android: forget the results so far")
    p.add_argument("--wait", type=float, default=15, help="minutes to wait for one app's result")
    p.add_argument("--stall", type=float, default=45, help=argparse.SUPPRESS)
    p.add_argument("--poll", type=float, default=3, help=argparse.SUPPRESS)
    p.add_argument("--applications", type=Path, default=Path("/Applications"), help=argparse.SUPPRESS)
    p.add_argument("--dry-run", action="store_true", help="print each command, run nothing")
    a = p.parse_args()
    if a.command == "doctor" and a.dry_run:
        p.error("doctor builds, installs and changes nothing; it has no --dry-run")
    a.work = a.work.resolve()
    a.apps = [app for app in APPS if (app.name in a.app if a.app else app.name not in OTHER_ALLOCATOR.values())]
    if a.command == "android" and "pool" in (a.app or []):
        p.error("on Android xLua has the pool, so --app on is the app with it; --app malloc is the one without")
    if a.command == "ios" and "malloc" in (a.app or []):
        p.error("on an iPhone xLua has no pool, so --app on is the app without it; --app pool is the one with it")
    a.private = []   # what the report leaves out: added where it is read, since the next line may already fail and name it
    c = Commands(a.dry_run)
    try:
        if a.command == "doctor":
            return doctor(a, c)
        if a.command == "prepare":
            prepare(a, c, [a.only] if a.only else ["ios", "android"])
            return 0
        return build_and_run(a, c, a.command)
    except Problem as e:
        say("\nPROBLEM: " + str(e))
        return 2
    except OSError as e:
        say("\nPROBLEM: " + no_room(e))
        return 2


if __name__ == "__main__":
    sys.exit(main())
