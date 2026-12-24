"""Prepare a disposable Unity project for the real-editor xLua smoke test."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tarfile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--output", required=True, type=Path)
parser.add_argument("--plugin", type=Path,
                    help="the rebuilt Lua 5.5.1 plugin of the platform (x86_64/libxlua.so or arm64/libxlua.dylib); "
                         "not with --package-tarball, whose plugins come with the package")
parser.add_argument("--unity-version", required=True)
parser.add_argument("--test-framework", default="1.4.6")
parser.add_argument("--platform", choices=["linux", "macos"], default="linux")
parser.add_argument("--editor-tools", action="store_true",
                    help="also copy the xLua editor tools and the editor suite (run it with editor_tests.py), "
                         "and write the suite's mode into XluaEditorTestMode.txt: sourcegen with --source-gen, "
                         "reflection without it (the Editor then emits wrappers and bridges at run time)")
parser.add_argument("--csharp12", action="store_true",
                    help="with --editor-tools: compile with -langversion:12 and add the C# 12 "
                         "ref readonly fixture and tests (needs a Roslyn that knows C# 12, "
                         "such as Unity 6000.6's)")
parser.add_argument("--roslyn-sdk", type=Path,
                    help="with --editor-tools: a .NET SDK whose Roslyn knows C# 12 (Unity 6000.6's "
                         "Contents/Resources/Scripting/DotNetSdk) that compiles XluaRefReadonlyLib.cs "
                         "into a precompiled DLL, and adds the tests for it; without it they are left out")
parser.add_argument("--no-asmdef", action="store_true",
                    help="the layout without asmdefs (XLua > Project Layout > Use Assembly-CSharp): xLua compiles "
                         "into Assembly-CSharp and Assembly-CSharp-Editor, from the historical Assets/XLua/*.cs; "
                         "without it xLua goes to Assets/XLua/Core and Assets/XLua/Src with their asmdefs, as in "
                         "the repository (the default since 2026-10-18)")
parser.add_argument("--asmdef", action="store_true",
                    help="the asmdef layout, the default; accepted for older command lines")
parser.add_argument("--package", nargs="?", const="tarball", choices=["tarball", "folder"],
                    help="install xLua as the UPM package of Tools/make_upm_package.py (Runtime with "
                         "XLua.asmdef, Editor with XLua.Editor.asmdef, the plugin in Plugins) through "
                         "Packages/manifest.json instead of copying it into Assets: 'tarball' (the default) "
                         "is a file: .tgz, read-only like a registry install; 'folder' a file: folder. The "
                         "package goes to LocalPackages/ in the project folder, outside Assets")
parser.add_argument("--package-tarball", type=Path, metavar="FILE.tgz",
                    help="install this UPM tarball (a release asset, or make_upm_package.py --tarball) instead of "
                         "building one: implies --package tarball, takes no --plugin, and with --source-gen the "
                         "tarball must hold the generator (Runtime/Analyzers), which is then not built")
parser.add_argument("--samples", action="store_true",
                    help="with --package: import the package's samples as Package Manager does, into "
                         "Assets/Samples/<displayName>/<version>/<sample>, and add XluaSampleTests.cs, which "
                         "runs the SignatureLoader example from there")
parser.add_argument("--source-gen", type=Path, metavar="BUILD_DIR",
                    help="with --editor-tools: build the xLua source generator into BUILD_DIR "
                         "(Tools/build_source_generator.py), install it in Assets/XLua/Src/Analyzers (with --package: "
                         "the package's Runtime/Analyzers; with --no-asmdef: Assets/XLua/Analyzers, where Unity runs "
                         "it in every assembly) and add the fixture in Test/UnityMatrix/SourceGen (Assembly-CSharp "
                         "and an asmdef SgGame; with --no-asmdef SgGame's code goes to Assembly-CSharp too) and its "
                         "tests; editor_tests.py then runs the suite in mode sourcegen. Without it the suite runs "
                         "in mode reflection: the generated bindings come only from the source generator since M11")
parser.add_argument("--hotfix", action="store_true",
                    help="compile the project with HOTFIX_ENABLE, so the editor's hotfix code is built too")
parser.add_argument("--no-streaming-assets-loader", action="store_true",
                    help="compile the project with XLUA_NO_STREAMING_ASSETS_LOADER, which leaves out "
                         "the StreamingAssets searcher")
parser.add_argument("--define", action="append", default=[],
                    help="add a scripting define to Assets/csc.rsp, such as XLUA_NO_UTIL or "
                         "XLUA_NO_SIGNATURE_LOADER (repeatable); XluaSmokeTests.FeatureDefinesInTheEditor "
                         "checks the C# feature defines")
parser.add_argument("--minimal-plugin", type=Path,
                    help="the minimal preset's plugin for the same platform (XLUA_PRESET=minimal), copied as the "
                         "plugin variant Plugins/<cpu>/xlua-variants/minimal/ next to --plugin with the import "
                         "settings XLua/Plugin Variants/Copy Import Settings gives it (Editor off), and "
                         "XluaPluginVariantTests; SmokeBuild.BuildMac with XLUA_SMOKE_DEFINES=XLUA_PRESET_MINIMAL "
                         "builds a macOS player that must load it (XLUA_SMOKE_MINIMAL_PLUGIN)")
parser.add_argument("--fast-enter-play-mode", action="store_true",
                    help="with --editor-tools: add PlayModeHost and the tests that enter and exit "
                         "play mode with Enter Play Mode Options (domain reload disabled, with and "
                         "without scene reload), with the default domain reload and across a "
                         "script recompile")
parser.add_argument("--langversion",
                    help="with --editor-tools: compile scripts with -langversion:VALUE (such as latest, "
                         "or 10 for Roslyn 4.3) so generated code is checked under newer language rules; "
                         "with --csharp12 it replaces 12 and must allow C# 12")
args = parser.parse_args()
if args.package_tarball:
    if args.package == "folder":
        parser.error("--package-tarball installs a tarball; it takes no --package folder")
    args.package = "tarball"
    if args.plugin:
        parser.error("--package-tarball brings its plugins; it takes no --plugin")
    if not args.package_tarball.is_file():
        parser.error("no such tarball: " + str(args.package_tarball))
elif not args.plugin:
    parser.error("--plugin is required (or --package-tarball)")
if args.samples and not args.package:
    parser.error("--samples imports the package's samples; it needs --package or --package-tarball")
if args.fast_enter_play_mode and not args.editor_tools:
    parser.error("--fast-enter-play-mode needs --editor-tools")
if args.csharp12 and not args.editor_tools:
    parser.error("--csharp12 needs --editor-tools")
if args.roslyn_sdk and not args.editor_tools:
    parser.error("--roslyn-sdk needs --editor-tools")
if args.asmdef and args.no_asmdef:
    parser.error("--asmdef and --no-asmdef are two layouts; pass one")
if args.package and args.no_asmdef:
    parser.error("--package has the asmdefs; it takes no --no-asmdef")
# The asmdef layout, unless the package (which has the asmdefs) or --no-asmdef.
args.asmdef = not args.package and not args.no_asmdef
if args.source_gen and not args.editor_tools:
    parser.error("--source-gen needs --editor-tools")
if args.langversion is not None:
    if not args.editor_tools:
        parser.error("--langversion needs --editor-tools")
    if args.csharp12 and not (args.langversion in ("latest", "preview")
                              or args.langversion.replace(".", "", 1).isdigit() and float(args.langversion) >= 12):
        parser.error("--csharp12 needs a --langversion of 12 or later")


def build_ref_readonly_lib(sdk, out_dll):
    """Compile XluaRefReadonlyLib.cs at C# 12 against .NET Standard 2.1."""
    dotnet = sdk / "dotnet"
    cscs = sorted(sdk.glob("sdk/*/Roslyn/bincore/csc.dll"))
    netstandard = sdk / "packs/NETStandard.Library.Ref/2.1.0/ref/netstandard2.1/netstandard.dll"
    if not dotnet.is_file() or not cscs or not netstandard.is_file():
        parser.error("--roslyn-sdk needs dotnet, sdk/*/Roslyn/bincore/csc.dll and the "
                     "NETStandard.Library.Ref 2.1.0 pack in " + str(sdk))
    out_dll.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run([str(dotnet), str(cscs[-1]), "-nologo", "-noconfig", "-nostdlib", "-langversion:12",
                    "-target:library", "-r:" + str(netstandard), "-out:" + str(out_dll),
                    str(repo / "Test/UnityMatrix/XluaRefReadonlyLib.cs")], check=True)

repo = Path(__file__).resolve().parents[2]
output = args.output.resolve()
if output.exists() and any(output.iterdir()):
    parser.error("Output must be empty; existing projects are never overwritten")
if args.plugin and not args.plugin.is_file():
    parser.error("Missing rebuilt plugin: " + str(args.plugin))
if args.minimal_plugin and not args.minimal_plugin.is_file():
    parser.error("Missing rebuilt plugin: " + str(args.minimal_plugin))
if args.minimal_plugin and args.package:
    # The variant tests (XluaPluginVariantTests.cs) check the Assets layout; the package also takes
    # variants (make_upm_package.py), but this harness does not test them there.
    parser.error("--minimal-plugin tests the Assets layout; it does not combine with --package")

# The Assets layout keeps the historical Assets/XLua/*.cs. The asmdef layout
# has xLua in Assets/XLua/Src and Core, as in the repository (an XLua.asmdef in
# Assets/XLua took Generate Code's Assets/XLua/Gen, whose code could not see the
# project types it wrapped: CS0246 in 2021.3.45f2, 2026-10-18).
xlua_dir = output / ("Assets/XLua/Src" if args.asmdef else "Assets/XLua")
for folder in ["Assets/Editor", "Assets/Tests/Editor", "Packages", "ProjectSettings"]:
    (output / folder).mkdir(parents=True, exist_ok=True)
plugin_rel = "x86_64/libxlua.so" if args.platform == "linux" else "arm64/libxlua.dylib"
package_dependency = {}
if args.package_tarball:
    # A finished package: copy it, check what the options expect of it, and install it as it is.
    local = output / "LocalPackages"
    local.mkdir(parents=True)
    tgz = local / args.package_tarball.name
    shutil.copy2(args.package_tarball, tgz)
    with tarfile.open(tgz) as tar:
        names = set(tar.getnames())
        manifest = json.loads(tar.extractfile("package/package.json").read().decode("utf-8"))
    needed = ["package/Plugins/" + plugin_rel]
    if args.source_gen:
        needed.append("package/Runtime/Analyzers/XLua.SourceGenerator.dll")
    missing = [n for n in needed if n not in names]
    if missing:
        parser.error("%s lacks %s" % (args.package_tarball, ", ".join(missing)))
    package_dependency[manifest["name"]] = "file:../LocalPackages/" + tgz.name
elif args.package:
    # xLua, its Editor code, the plugin and (with --source-gen) the generator come from the package.
    sys.path.insert(0, str(repo / "Tools"))
    import make_upm_package  # noqa: E402
    local = output / "LocalPackages"
    folder = local / make_upm_package.DEFAULT_NAME
    tgz = local / ("%s-%s.tgz" % (make_upm_package.DEFAULT_NAME, make_upm_package.DEFAULT_VERSION))
    cmd = [sys.executable, str(repo / "Tools/make_upm_package.py"), "--output", str(folder),
           "--plugin", plugin_rel + "=" + str(args.plugin.resolve())]
    if args.source_gen:
        cmd += ["--source-gen", str(args.source_gen.resolve())]
    if args.package == "tarball":
        cmd += ["--tarball", str(tgz)]
    subprocess.run(cmd, check=True)
    if args.package == "tarball":
        shutil.rmtree(folder)
    package_dependency[make_upm_package.DEFAULT_NAME] = "file:../LocalPackages/" + (
        tgz.name if args.package == "tarball" else folder.name)
else:
    xlua_dir.mkdir(parents=True, exist_ok=True)
    for source in (repo / "Assets/XLua/Src").glob("*.cs"):
        shutil.copy2(source, xlua_dir / source.name)
    shutil.copytree(repo / "Assets/XLua/Src/TemplateEngine", xlua_dir / "TemplateEngine")
    # XLua.Core (Assets/XLua/Core): next to the bridge in the Assets layout, in
    # Assets/XLua/Core with its asmdef in the asmdef layout.
    core_dir = output / "Assets/XLua/Core" if args.asmdef else xlua_dir
    core_dir.mkdir(parents=True, exist_ok=True)
    for source in (repo / "Assets/XLua/Core").glob("*.cs"):
        shutil.copy2(source, core_dir / source.name)
# The asmdefs, with their GUIDs; the folder .meta files keep the GUIDs that
# XLua > Project Layout (ProjectLayout.cs) finds the folders by.
asmdefs = repo / "Assets/XLua/Src"
if args.asmdef:
    for name in ["XLua.asmdef", "XLua.asmdef.meta"]:
        shutil.copy2(asmdefs / name, xlua_dir / name)
    for name in ["XLua.Core.asmdef", "XLua.Core.asmdef.meta"]:
        shutil.copy2(repo / "Assets/XLua/Core" / name, output / "Assets/XLua/Core" / name)
    for folder in ["Src", "Core"]:
        shutil.copy2(repo / "Assets/XLua" / (folder + ".meta"), output / "Assets/XLua" / (folder + ".meta"))

if not args.package:
    plugin = output / "Assets/Plugins" / plugin_rel
    plugin.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(args.plugin, plugin)
    shutil.copy2(repo / "Assets/Plugins" / (plugin_rel + ".meta"), str(plugin) + ".meta")

if args.minimal_plugin:
    # What Copy Import Settings writes: the default plugin's settings with the Editor off,
    # so the Editor never sees two libraries of the same name.
    cpu, name = plugin_rel.split("/")
    variant = output / "Assets/Plugins" / cpu / "xlua-variants/minimal" / name
    variant.parent.mkdir(parents=True)
    shutil.copy2(args.minimal_plugin, variant)
    meta = (repo / "Assets/Plugins" / (plugin_rel + ".meta")).read_text()
    guid = re.search(r"^guid: (\w+)$", meta, re.M).group(1)
    meta = meta.replace("guid: " + guid, "guid: " + hashlib.md5(b"xlua-variants/minimal/" + plugin_rel.encode()).hexdigest())
    editor = re.search(r"(  - first:\n      Editor: Editor\n    second:\n      enabled: )1", meta)
    if editor:
        meta = meta[:editor.start()] + editor.group(1) + "0" + meta[editor.end():]
    if "Editor: Editor\n    second:\n      enabled: 0" not in meta:
        parser.error("cannot turn the Editor off in " + plugin_rel + ".meta")
    Path(str(variant) + ".meta").write_text(meta)
    shutil.copy2(repo / "Test/UnityMatrix/XluaPluginVariantTests.cs", output / "Assets/Tests/Editor/XluaPluginVariantTests.cs")
    if not args.editor_tools:
        # The selector is in Core/Editor (XLua.Core.Editor in the asmdef layout).
        core_editor = (output / "Assets/XLua/Core" if args.asmdef else xlua_dir) / "Editor"
        core_editor.mkdir(parents=True, exist_ok=True)
        names = ["PluginVariants.cs", "PluginVariants.cs.meta"]
        if args.asmdef:
            names += ["XLua.Core.Editor.asmdef", "XLua.Core.Editor.asmdef.meta"]
        for name in names:
            shutil.copy2(repo / "Assets/XLua/Core/Editor" / name, core_editor / name)
shutil.copy2(repo / "Test/MobileSmoke/XluaSmoke.cs", output / "Assets/XluaSmoke.cs")
shutil.copy2(repo / "Test/MobileSmoke/SmokeBuild.cs", output / "Assets/Editor/SmokeBuild.cs")
shutil.copy2(repo / "Test/UnityMatrix/XluaSmokeTests.cs",
            output / "Assets/Tests/Editor/XluaSmokeTests.cs")
if args.editor_tools:
    # With --no-asmdef the editor tools compile into Assembly-CSharp-Editor, as upstream.
    if not args.package:
        shutil.copytree(repo / "Assets/XLua/Src/Editor", xlua_dir / "Editor",
                        ignore=None if args.asmdef else shutil.ignore_patterns("*.asmdef", "*.asmdef.meta"))
        core_editor = (output / "Assets/XLua/Core" if args.asmdef else xlua_dir) / "Editor"
        core_editor.mkdir(parents=True, exist_ok=True)
        for source in (repo / "Assets/XLua/Core/Editor").glob("*.cs"):
            shutil.copy2(source, core_editor / source.name)
    if args.asmdef:
        for name in ["XLua.Core.Editor.asmdef", "XLua.Core.Editor.asmdef.meta"]:
            shutil.copy2(repo / "Assets/XLua/Core/Editor" / name, output / "Assets/XLua/Core/Editor" / name)
        for folder in ["Src/Editor", "Core/Editor"]:
            shutil.copy2(repo / "Assets/XLua" / (folder + ".meta"), output / "Assets/XLua" / (folder + ".meta"))
    for name in ["XluaEditorToolsTests.cs", "XluaGeneratedCodeTests.cs", "XluaStringTests.cs"]:
        shutil.copy2(repo / "Test/UnityMatrix" / name, output / "Assets/Tests/Editor" / name)
    # The suite's mode and steps, and the types (with their configuration attributes) it binds.
    shutil.copy2(repo / "Test/UnityMatrix/XluaEditorTestSteps.cs",
                 output / "Assets/Editor/XluaEditorTestSteps.cs")
    shutil.copy2(repo / "Test/UnityMatrix/XluaEditorTestTarget.cs",
                 output / "Assets/XluaEditorTestTarget.cs")
if args.samples:
    # What Package Manager's Import button does: copy Samples~/<path> with its .meta files to
    # Assets/Samples/<displayName>/<version>/<sample displayName>.
    if args.package_tarball:
        source = tarfile.open(output / "LocalPackages" / args.package_tarball.name)
        manifest = json.loads(source.extractfile("package/package.json").read().decode("utf-8"))
    else:
        source = tarfile.open(tgz) if args.package == "tarball" else None
        manifest = json.loads((folder / "package.json").read_text() if source is None else
                              source.extractfile("package/package.json").read().decode("utf-8"))
    if not manifest.get("samples"):
        parser.error("the package has no samples")
    for sample in manifest["samples"]:
        dest = output / "Assets/Samples" / manifest["displayName"] / manifest["version"] / sample["displayName"]
        if source is None:
            shutil.copytree(folder / sample["path"], dest)
            continue
        prefix = "package/" + sample["path"].rstrip("/") + "/"
        for member in source.getmembers():
            if member.isfile() and member.name.startswith(prefix):
                target = dest / member.name[len(prefix):]
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(source.extractfile(member).read())
    if source is not None:
        source.close()
    # The modules and packages the samples use, which a project from the Unity Hub templates has
    # (uGUI is 2.0.0 from Unity 6 on).
    package_dependency.update({"com.unity.ugui": "2.0.0" if int(args.unity_version.split(".")[0]) >= 6000 else "1.0.0",
                               "com.unity.modules.ui": "1.0.0", "com.unity.modules.imgui": "1.0.0",
                               "com.unity.modules.animation": "1.0.0", "com.unity.modules.assetbundle": "1.0.0",
                               "com.unity.modules.particlesystem": "1.0.0", "com.unity.modules.physics": "1.0.0",
                               "com.unity.modules.unitywebrequest": "1.0.0",
                               "com.unity.modules.unitywebrequestwww": "1.0.0"})
    # editor_tests.py requires the sample tests when this file is present.
    shutil.copy2(repo / "Test/UnityMatrix/XluaSampleTests.cs", output / "Assets/Tests/Editor/XluaSampleTests.cs")
if args.fast_enter_play_mode:
    # editor_tests.py requires the play mode tests when the host is present.
    shutil.copy2(repo / "Test/UnityMatrix/XluaPlayModeHost.cs", output / "Assets/XluaPlayModeHost.cs")
    shutil.copy2(repo / "Test/UnityMatrix/XluaPlayModeTests.cs",
                 output / "Assets/Tests/Editor/XluaPlayModeTests.cs")
csc = "-unsafe\n-define:XLUA_STRICT_ARGUMENTS\n-define:XLUA_SMOKE_LUA55\n"   # strict as the quick start
if args.samples:
    # XluaSmoke.cs: the samples' generated int(int) bridge serves Func<int, int> by signature.
    csc += "-define:XLUA_SMOKE_SAMPLES\n"
if args.hotfix:
    csc += "-define:HOTFIX_ENABLE\n"
if args.no_streaming_assets_loader:
    csc += "-define:XLUA_NO_STREAMING_ASSETS_LOADER\n"
if args.minimal_plugin:
    csc += "-define:XLUA_SMOKE_MINIMAL_PLUGIN\n"
for define in args.define:
    csc += "-define:" + define + "\n"
if args.csharp12:
    # editor_tests.py requires the ref readonly tests when the fixture is present.
    shutil.copy2(repo / "Test/UnityMatrix/XluaRefReadonlyTarget.cs",
                 output / "Assets/XluaRefReadonlyTarget.cs")
    shutil.copy2(repo / "Test/UnityMatrix/XluaRefReadonlyTests.cs",
                 output / "Assets/Tests/Editor/XluaRefReadonlyTests.cs")
    if args.langversion is None:
        csc += "-langversion:12\n"
if args.langversion is not None:
    csc += "-langversion:" + args.langversion + "\n"
if args.roslyn_sdk:
    # editor_tests.py requires the tests for the DLL when it is present.
    build_ref_readonly_lib(args.roslyn_sdk.resolve(), output / "Assets/XluaRefReadonlyLib/XluaRefReadonlyLib.dll")
    shutil.copy2(repo / "Test/UnityMatrix/XluaRefReadonlyLibConfig.cs",
                 output / "Assets/XluaRefReadonlyLibConfig.cs")
    shutil.copy2(repo / "Test/UnityMatrix/XluaRefReadonlyLibTests.cs",
                 output / "Assets/Tests/Editor/XluaRefReadonlyLibTests.cs")
if args.source_gen:
    # editor_tests.py requires XluaSourceGenTests when XluaSourceGenLocal.cs is present.
    if not args.package:
        subprocess.run([sys.executable, str(repo / "Tools/build_source_generator.py"), "--output",
                        str(args.source_gen.resolve()), "--install", str(xlua_dir / "Analyzers")], check=True)
    fixture = repo / "Test/UnityMatrix/SourceGen"
    # Without asmdefs SgGame cannot reference xLua (in Assembly-CSharp), so its
    # code goes to Assembly-CSharp without SgGame.asmdef.
    shutil.copytree(fixture / "SgGame", output / "Assets/SgGame",
                    ignore=None if args.asmdef or args.package else shutil.ignore_patterns("*.asmdef"))
    shutil.copy2(fixture / "XluaSourceGenLocal.cs", output / "Assets/XluaSourceGenLocal.cs")
    shutil.copy2(fixture / "XluaSourceGenTests.cs", output / "Assets/Tests/Editor/XluaSourceGenTests.cs")
    if args.roslyn_sdk:
        shutil.copy2(fixture / "XluaSourceGenRefReadonlyTests.cs",
                     output / "Assets/Tests/Editor/XluaSourceGenRefReadonlyTests.cs")
(output / "Assets/csc.rsp").write_text(csc)
if args.editor_tools:
    # XluaEditorTestSteps.ReadMode; editor_tests.py verify checks it.
    (output / "XluaEditorTestMode.txt").write_text(("sourcegen" if args.source_gen else "reflection") + "\n")
(output / "ProjectSettings/ProjectVersion.txt").write_text(
    "m_EditorVersion: " + args.unity_version + "\n")
(output / "Packages/manifest.json").write_text(json.dumps({"dependencies": dict({
    "com.unity.test-framework": args.test_framework,
    "com.unity.modules.jsonserialize": "1.0.0"
}, **package_dependency)}, indent=2) + "\n")
print(output)
