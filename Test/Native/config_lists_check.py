#!/usr/bin/env python3
"""What the Editor says about configuration lists that were not converted to attributes, and Validate Setup in the Editor.

    python3 Test/Native/config_lists_check.py --output DIR [--plugin PATH/libxlua.so]

Tencent's xLua read lists ([CSharpCallLua] static List<Type>), the source generator
reads attributes. The Editor hides the difference, and the first Lua callback fails in
the player. SourceGenChecks.cs therefore names such lists after each domain reload and
before a build, and stops an IL2CPP build for a [CSharpCallLua] list. This compiles it
with the files it uses as the Editor does, against the declarations in
ConfigListsCheck.cs, and runs it on Mono for small games that the source generator has
seen. It needs the .NET SDK and Mono; with --plugin it also runs XLua > Validate Setup
(luacats_check.py has its cases outside the Editor).
"""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(REPO / "Tools"))
import build_source_generator  # noqa: E402

p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
p.add_argument("--output", type=Path, required=True)
p.add_argument("--mono", default="mono")
p.add_argument("--plugin", type=Path, help="the native library, of any Lua version: also check Validate Setup")
a = p.parse_args()
out = a.output.resolve()
shutil.rmtree(out / "run", ignore_errors=True)
(out / "run").mkdir(parents=True)
analyzer = build_source_generator.build(out / "source-gen-build")
dotnet = build_source_generator.dotnet_path()
environment = build_source_generator.dotnet_environment()
csc = sorted(Path(dotnet).resolve().parent.glob("sdk/*/Roslyn/bincore/csc.dll"))[-1]
mono = Path(shutil.which(a.mono) or sys.exit("no Mono: " + a.mono)).resolve()
api = mono.parents[1] / "lib/mono/4.5"
framework = [api / n for n in ["mscorlib.dll", "System.dll", "System.Core.dll", "System.Xml.dll", "System.Xml.Linq.dll", "Facades/netstandard.dll"]]
DEFINES = ["UNITY_EDITOR", "UNITY_5_3_OR_NEWER", "UNITY_5_6_OR_NEWER", "UNITY_2019_1_OR_NEWER", "UNITY_2021_3_OR_NEWER"]


def compile_cs(dest, files, refs, defines, generate=False):
    command = [dotnet, csc, "-noconfig", "-nologo", "-nostdlib", "-unsafe", "-langversion:9", "-warn:0", "-target:" + ("exe" if dest.suffix == ".exe" else "library"),
               "-define:" + ";".join(defines), "-out:" + str(dest)] + (["-analyzer:" + str(analyzer)] if generate else [])
    r = subprocess.run([str(c) for c in command] + ["-r:%s" % x for x in framework + refs] + [str(f) for f in files],
                       stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=environment, timeout=300)
    if r.returncode:
        sys.exit(r.stdout[-6000:] + "\n%s does not compile" % dest)


def sources(folder):
    return [f for f in sorted((REPO / folder).rglob("*.cs")) if "Editor" not in f.relative_to(REPO / folder).parts]


# XLUA_GENERAL: the runtime without Unity; the Editor's files are compiled without it.
xlua = out / "run/XLua.dll"
compile_cs(xlua, sources("Assets/XLua/Core") + sources("Assets/XLua/Src"), [], ["XLUA_GENERAL"])
editor = out / "run/XLua.Editor.exe"
compile_cs(editor, [REPO / "Assets/XLua/Src/Editor" / n for n in ["SourceGenChecks.cs", "ConfigMigration.cs", "SetupValidator.cs", "TargetPluginCheck.cs", "Generator.cs", "LuaCATSGenerator.cs"]]
           + [REPO / "Test/Native/ConfigListsCheck.cs"], [xlua], DEFINES)

TYPES = """using System; using System.Collections.Generic; using XLua;
namespace Old { public delegate int Sum(int a, int b); public interface IPanel { void Open(); } public class Hero { public int Hp; } public struct Pair { public int A; } public class Hidden { class Inner { } } }
"""
CALL_LUA = "[CSharpCallLua] public static List<Type> CallLua = new List<Type> { typeof(Old.Sum), typeof(Old.IPanel), typeof(Action<int>), typeof(Action<string>) };"
CALL_CS = "[LuaCallCSharp] static IEnumerable<Type> CallCs { get { yield return typeof(Old.Hero); yield return typeof(List<int>); } }"
GAMES = {
    "both": "public static class Cfg { %s %s }" % (CALL_LUA, CALL_CS),
    "wrap only": "public static class Cfg { %s }" % CALL_CS,
    # A package for both libraries: the lists, and attributes for the same types, on the type and at assembly level.
    "both forms": "[assembly: CSharpCallLua(typeof(Old.Sum), typeof(Old.IPanel))] [assembly: CSharpCallLua(typeof(Action<int>))] [assembly: CSharpCallLua(typeof(Action<string>))]"
                  "[assembly: LuaCallCSharp(typeof(List<int>), typeof(Old.Hero))] public static class Cfg { %s %s }" % (CALL_LUA, CALL_CS),
    "one missing": "[assembly: CSharpCallLua(typeof(Old.Sum), typeof(Old.IPanel), typeof(Action<int>))] public static class Cfg { %s }" % CALL_LUA,
    # The migration leaves these out, too: no bridge can be made for them.
    "nothing to convert": "public static class Cfg { [CSharpCallLua] static List<Type> L = new List<Type> { typeof(Action<>), typeof(Old.Hero), typeof(Delegate) }; [LuaCallCSharp] static List<Type> E = new List<Type>(); }",
    "attributes": "[assembly: CSharpCallLua(typeof(Action<int>))] public static class Cfg { public static List<Type> Mine = new List<Type> { typeof(Old.Hero) }; }",
    "other types": "public static class Cfg { [LuaCallCSharp] static Type One = typeof(Old.Hero); [CSharpCallLua] static readonly Type[] Array = { typeof(Old.Sum) }; [GCOptimize] static object Any = new[] { typeof(Old.Pair) };"
                   " static List<Type> Mine = new List<Type> { typeof(Old.Hidden) }; static string Name = \"a\"; static int Count { get { return 1; } } }",
    "throws": "public static class Cfg { [CSharpCallLua] static List<Type> L { get { throw new InvalidOperationException(\"no such assembly\"); } } }",
    "throws at LuaCallCSharp": "public static class Cfg { [LuaCallCSharp] static List<Type> L { get { throw new InvalidOperationException(\"no such assembly\"); } } }",
    "throws at DoNotGen": "public static class Cfg { [DoNotGen] static Dictionary<Type, List<string>> L { get { throw new InvalidOperationException(\"no such assembly\"); } } }",
    "throws at BlackList": "public static class Cfg { [BlackList] static List<List<string>> L { get { throw new InvalidOperationException(\"no such assembly\"); } } }",
}
NAMES = "Cfg.CallLua ([CSharpCallLua], 4 types: Old.Sum, Old.IPanel, System.Action`1[System.Int32], ...)"
WRAPS = "Cfg.CallCs ([LuaCallCSharp], 2 types: Old.Hero, System.Collections.Generic.List`1[System.Int32])"
# game, arguments, what the first line starts with ("" for silence), and what it has
CASES = [
    ("both", "reload", "WARNING: ", [NAMES, WRAPS, "XLua > Migrate Configuration to Attributes", "UPGRADING.md"]),
    ("both", "il2cpp", "BUILD FAILED: ", [NAMES, WRAPS, "XLua > Migrate Configuration to Attributes"]),
    ("both", "il2cpp nogenerator", "BUILD FAILED: ", [NAMES]),
    ("both", "mono", "WARNING: ", [NAMES, WRAPS]),
    ("both", "reload nogenerator", "", []),
    ("wrap only", "reload", "WARNING: ", [WRAPS]),
    ("wrap only", "il2cpp", "WARNING: ", [WRAPS]),
    ("both forms", "reload", "", []),
    ("both forms", "il2cpp", "", []),
    ("one missing", "il2cpp", "BUILD FAILED: ", ["Cfg.CallLua ([CSharpCallLua], 1 type: System.Action`1[System.String])"]),
    ("nothing to convert", "reload", "", []),
    ("nothing to convert", "il2cpp", "", []),
    ("attributes", "reload", "", []),
    ("attributes", "il2cpp", "", []),
    # An assembly without lists is not read again until it changes; one with lists always is.
    ("attributes", "reload twice", "REMEMBERED: True", []),
    ("both", "reload remembered", "", []),
    ("both", "reload twice", "WARNING: ", [NAMES]),
    # A list by any type that Generate Code took, and members that only look like one.
    ("other types", "reload", "WARNING: ", ["Cfg.One ([LuaCallCSharp], 1 type: Old.Hero)", "Cfg.Array ([CSharpCallLua], 1 type: Old.Sum)", "Cfg.Any ([GCOptimize], 1 type: Old.Pair)"]),
    ("throws", "reload", "WARNING: ", ["Cfg.L ([CSharpCallLua], cannot be read: InvalidOperationException: no such assembly)"]),
    ("throws", "il2cpp", "WARNING: ", ["cannot be read"]),
    # What the player's linker gets: an indexer that only Lua may call (SourceGenChecks.KeyIndexerXml).
    ("attributes", "linkxml", "LINKXML: <linker>", ['<assembly fullname="mscorlib">', '<type fullname="System.Collections.ObjectModel.KeyedCollection`2" required="0">',
                                                    '<property name="Item" />', '<type fullname="System.Math" preserve="all" required="0" />',
                                                    '<assembly fullname="UnityEngine.CoreModule">', '<type fullname="UnityEngine.Mathf" preserve="all" required="0" />',
                                                    '<type fullname="UnityEngine.Vector3Int" preserve="all" required="0" />']),
    ("attributes", "mergexml", "LINKXML: <linker>", ['<type fullname="T" preserve="all" />', '<type fullname="U" preserve="all" required="0" />', '<type fullname="W" preserve="all" />']),
]
for name, code in GAMES.items():
    folder = out / "run" / name.replace(" ", "-")
    folder.mkdir()
    # Assembly attributes come before the types.
    usings, types = TYPES.split("\n", 1)
    attributes, config = code[:code.index("public static class")], code[code.index("public static class"):]
    (folder / "Game.cs").write_text("\n".join([usings, attributes, types]), encoding="utf-8")
    (folder / "Cfg.cs").write_text(usings + "\n" + config, encoding="utf-8")
    compile_cs(folder / "Game.dll", [folder / "Game.cs", folder / "Cfg.cs"], [xlua], ["UNITY_EDITOR"], generate=True)
failed = 0


def report(name, ok, text):
    global failed
    print("%s %s" % ("ok  " if ok else "FAIL", name), flush=True)
    if not ok:
        failed += 1
        print(text[-3000:])


for game, arguments, start, parts in CASES:
    r = subprocess.run([str(mono), str(editor), str(out / "run" / game.replace(" ", "-") / "Game.dll")] + arguments.split(),
                       stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=120, cwd=out / "run")
    lines = r.stdout.splitlines()
    expected = 0 if not start else 3 if "twice" in arguments and parts else 1   # two warnings and what is remembered, or one line
    ok = r.returncode == 0 and lines[-1:] == ["DONE"] and len(lines) == expected + 1
    ok = ok and (not start or lines[0].startswith(start) and all(x in lines[0] for x in parts)) and (expected != 3 or lines[1:3] == [lines[0], "REMEMBERED: False"])
    report("%s, %s" % (game, arguments), ok, r.stdout)

# Without the kept value types: the project's define, and the minimal preset, in which Lua uses no reflection.
for defines, kept in [(["XLUA_NO_KEPT_VALUE_TYPES"], False), (["XLUA_PRESET_MINIMAL"], False), (["XLUA_PRESET_MINIMAL", "XLUA_REFLECTION"], True)]:
    other = out / "run/Other.exe"
    compile_cs(other, [REPO / "Assets/XLua/Src/Editor" / n for n in ["SourceGenChecks.cs", "ConfigMigration.cs", "SetupValidator.cs", "TargetPluginCheck.cs", "Generator.cs", "LuaCATSGenerator.cs"]]
               + [REPO / "Test/Native/ConfigListsCheck.cs"], [xlua], DEFINES + defines)
    r = subprocess.run([str(mono), str(other), str(out / "run/attributes/Game.dll"), "linkxml"], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=120, cwd=out / "run")
    report("linkxml, " + " ".join(defines), r.returncode == 0 and "KeyedCollection" in r.stdout and ("UnityEngine.Mathf" in r.stdout) == kept, r.stdout)

# Validate Setup: the game, Lua files in the project, whether there is a native library, and the text of each problem.
LUA = ["Assets/Resources/shop.lua", "Assets/Resources/Lua/a.lua", "Assets/Game/Resources/b.lua", "Assets/Game/Resources/c.lua"]
FINE = ["Assets/Resources/main.lua.txt", "Assets/Lua/shop.lua", "Assets/Imported/Resources/shop.lua", "Assets/Skipped~/Resources/shop.lua"]
VALIDATE = [
    ("attributes", FINE, True, []),
    ("attributes", FINE + LUA[:1], True, ["require does not find Assets/Resources/shop.lua. Rename them to .lua.txt"]),
    ("attributes", LUA, True, ["require does not find Assets/Game/Resources/b.lua, Assets/Game/Resources/c.lua, Assets/Resources/Lua/a.lua and 1 more."]),
    ("both", [], True, ["Configuration list: " + NAMES + " is not read", "Configuration list: " + WRAPS + " is not read"]),
    ("both forms", [], True, []),
    ("nothing to convert", [], True, []),
    ("throws", [], True, ["cannot be read: InvalidOperationException: no such assembly). new LuaEnv() reads it too"]),
    ("throws at LuaCallCSharp", [], True, ["cannot be read: InvalidOperationException: no such assembly). The rest"]),
    ("throws at BlackList", [], True, ["Configuration list: Cfg.L ([BlackList]) is not read", "new LuaEnv() fails in this project (InvalidOperationException: no such assembly)"]),
    ("throws at DoNotGen", [], True, ["Configuration list: Cfg.L ([DoNotGen]) is not read", "reading the lists failed (InvalidOperationException: no such assembly)"]),
    ("attributes", LUA[:1], False, ["Native plugin: cannot load the native library xlua: it is missing", "Assets/Resources/shop.lua"]),
] if a.plugin else []
# The library of the build target: its plugins as path|targets|CPU, the arguments, and the text of each problem.
PHONE = "Assets/Plugins/Android/libs/%s/libxlua.so|Android|%s"
ARM64, ARMV7 = PHONE % ("arm64-v8a", "ARM64"), PHONE % ("armeabi-v7a", "ARMv7")
DESKTOP = "Assets/Plugins/x86_64/libxlua.so|StandaloneLinux64|x86_64"
NONE = "I found no xlua library among the plugins of %s, the active build target; a player without it throws DllNotFoundException. "
TARGETS = [
    ("desktop", [DESKTOP], "", []),
    ("Android, 16 KB", [DESKTOP, ARM64 + "|16384"], "target=Android", []),
    ("Android, both CPUs", [ARM64 + "|16384", ARMV7 + "|32-bit"], "target=Android armv7", []),
    ("Android, 4 KB", [ARM64 + "|4096"], "target=Android", ["16 KB, which Google Play asks for: Assets/Plugins/Android/libs/arm64-v8a/libxlua.so. Build it again with build/make_android_lua55.sh"]),
    ("Android, 4 KB in a package", ["Packages/com.x/libxlua.so|Android|ARM64|4096"], "target=Android", ["Google Play asks for: Packages/com.x/libxlua.so."]),
    ("Android, a damaged file", [ARM64], "target=Android", []),
    ("Android, desktop only", [DESKTOP, "Assets/Plugins/Android/libother.so|Android|ARM64"], "target=Android",
     [NONE % "Android" + "These are in the project, but their import settings leave out Android: Assets/Plugins/x86_64/libxlua.so. If one"]),
    ("Android, a managed DLL", ["Assets/XLua.Managed.dll|Any|"], "target=Android", [NONE % "Android" + "Otherwise build it with build/make_android_lua55.sh or take it"]),
    ("Android, no ARM64", [ARMV7], "target=Android", ["has ARM64, but no xlua library is set to that CPU: Assets/Plugins/Android/libs/armeabi-v7a/libxlua.so (ARMv7)."]),
    ("Android, no ARMv7", [ARM64], "target=Android armv7", ["has ARMv7, but no xlua library"]),
    ("Android, an .aar", ["Assets/Plugins/MyXLua.aar|Android|"], "target=Android armv7", []),
    ("Android, a preset's variant", ["Assets/Plugins/Android/xlua-variants/minimal/libs/arm64-v8a/libxlua.so|Android|ARM64"], "target=Android", []),
    ("iOS", ["Assets/Plugins/iOS/libxlua.a|iOS|"], "target=iOS", []),
    ("iOS, nothing", ["Assets/Plugins/iOS/HotfixFlags.cpp|iOS|"], "target=iOS", [NONE % "iOS" + "Otherwise build it with build/make_ios_lua55.sh"]),
    ("iOS, any platform", ["Assets/xLua.xcframework|Any|"], "target=iOS", []),
    ("iOS, any platform but iOS", ["Assets/libxlua.a|Any,-iOS|"], "target=iOS", ["leave out iOS: Assets/libxlua.a."]),
    ("WebGL", ["Assets/Plugins/WebGL/xlua_webgl.cpp|WebGL|"], "target=WebGL", []),
] if a.plugin else []
VALIDATE = [(game, files, native, wanted, None, "") for game, files, native, wanted in VALIDATE]
VALIDATE += [("attributes", [], True, wanted, (name, plugins), arguments) for name, plugins, arguments, wanted in TARGETS]
(out / "run/empty.c").write_text("int xlua_nothing;\n")
for number, (game, files, native, wanted, plugins, arguments) in enumerate(VALIDATE):
    project = out / "run" / ("project%d" % number)
    (project / "Assets").mkdir(parents=True)
    for f in files:
        (project / f).parent.mkdir(parents=True, exist_ok=True)
        (project / f).write_text("return {}\n")
    for f, targets, cpu, *page in [line.split("|") for line in (plugins[1] if plugins else [])]:
        file = project / f.replace("Packages/com.x/", "Library/PackageCache/com.x@1/")
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_bytes(b"\x7fELF\2\1 cut off")
        if page:   # a library of this machine; the check reads only its program headers
            subprocess.run([os.environ.get("CC", "cc"), "-shared", "-Wl,-z,max-page-size=" + page[0].replace("32-bit", "4096"), "-o", str(file), str(out / "run/empty.c")], check=True)
        if page == ["32-bit"]:
            file.write_bytes(b"\x7fELF\1" + file.read_bytes()[5:])
    if plugins:
        (project / "plugins.txt").write_text("".join("|".join(line.split("|")[:3]) + "\n" for line in plugins[1]))
    if native:
        shutil.copy2(a.plugin, project / a.plugin.name)
    r = subprocess.run([str(mono), str(editor), str(out / "run" / game.replace(" ", "-") / "Game.dll"), "validate"] + arguments.split(), stdout=subprocess.PIPE,
                       stderr=subprocess.STDOUT, text=True, timeout=120, cwd=project, env=dict(os.environ, LD_LIBRARY_PATH=str(project), DYLD_LIBRARY_PATH=str(project)))
    lines = r.stdout.splitlines()
    end = "LOG: xLua setup: " + ("%d problem(s) found." % len(wanted) if wanted else "no problems found.")
    ok = r.returncode == 0 and lines[-2:] == [end, "DONE"] and len(lines) == len(wanted) + 2 and all(any(w in line for line in lines) for w in wanted)
    report("Validate Setup: " + (plugins[0] if plugins else "%s, %s, %s" % (game, ", ".join(files) or "no Lua files", "library" if native else "no library")), ok, r.stdout)
total = len(CASES) + len(VALIDATE)
if failed:
    sys.exit("XLUA_CONFIG_LISTS_FAIL: %d of %d" % (failed, total))
print("XLUA_CONFIG_LISTS_PASS: %d cases" % total)
