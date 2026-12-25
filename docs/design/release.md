# Releasing xLua-NG

Status: prepared 2026-10-19; the dry run (step 1) passed on 2026-12-22 (run
51135058714, `main` at `4ed74cc`); every step checked against the code on
2026-12-23 (`main` at `f39e2c4`). Nothing has been released, tagged or
pushed to a `upm` branch. The owner starts every release by hand; agents
prepare it and never run `publish.yml` with `release` or `upm_branch`
([AGENTS.md](../../AGENTS.md#git)).

A release is one run of `.github/workflows/publish.yml` on `main`. It builds
every native plugin, assembles the UPM package `com.xlua-ng.xlua` from them,
checks both, and then, only when its inputs ask for it, creates the GitHub
release and pushes the package to the `upm` branch.

## What a release contains

| Release file | What it is | Who uses it |
| --- | --- | --- |
| `com.xlua-ng.xlua-<version>.tgz` | The UPM package: C#, the source generator, the hotfix injector (`Tools~/`, 256 KB of the download), the Lua 5.5.1 plugins of Android (4 ABIs; `minimal` and `core` variants), iOS (device and simulator; `minimal` and `core` variants of both), macOS (universal bundle and arm64 dylib), Windows (x64, x86, ARM64), Linux (x64), the WebGL sources, the guides and two samples | Package Manager: "Add package from tarball", or a `file:` entry. Unity 6.7 blocks it by default, as every tarball that is not signed by Unity or by the user's own organization ([manual](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/upm-signature-lp/upm-pkg-sec-settings)): there extract its `package` folder to `Packages/com.xlua-ng.xlua`, or use the git URL |
| `lua55_<tag>.tgz`, `lua54_<tag>.tgz`, `lua53_<tag>.tgz`, `luajit_<tag>.tgz` | `Plugins/` of each runtime, for the Assets layout, OpenHarmony included; LuaJIT without Windows in the first release (Q42, below) | Projects that copy `Assets/` or swap the runtime |
| `android-symbols_<tag>.tgz` | The linked Android libraries with symbols, every runtime and variant | `ndk-stack`, the Play Console, Unity's symbol upload |
| `xlua-tools_<tag>.tgz` | `Tools/XLuaHotfixInject.exe` with Mono.Cecil, and the other tools of `Tools/build_tools.py` | Projects that use hotfix with the sources in `Assets/`: extract it into the project folder. The package has the injector in `Tools~/` |
| `sbom.cdx.json` | The CycloneDX SBOM of the repository | Dependency audits |
| `SHA256SUMS.txt` | SHA-256 of every file above | Checking a download |

Every `.tgz` carries its licences: the package in `LICENSE.md` and
`Third Party Notices.md`, the other archives in `xLua-NG-LICENSE.txt` at their
root (the repository's `LICENSE.TXT`, which has the notices of Lua, LuaJIT,
LuaSocket, lua-snapshot and Mono.Cecil; since 2026-12-23, so the archives of
the dry run lack it).

The git URL install takes the same package from the `upm` branch
(`https://github.com/emindeniz99/xlua-ng.git#upm`, the newest version) or
from the tag `upm/v<version>` (`...xlua-ng.git#upm/v0.1.0`, pinned).

## Inputs of `publish.yml`

| Input | Default | What it does |
| --- | --- | --- |
| `release` | off | Create the GitHub release `v<VERSION>` with the files above. Off: build and check everything, and leave the files as the run's artifacts `release-files` and `upm-package` (90 days, GitHub's default) |
| `prerelease` | on | Mark the release as a prerelease |
| `draft` | on | Create the release as a draft. A draft is visible only to people with write access and has no git tag yet; GitHub creates `v<VERSION>` when you publish it |
| `upm_branch` | off | Push the package to the branch `upm` (one commit per version, on top of the previous one, no force push) and the tag `upm/v<VERSION>`. Public as soon as it runs, also when the release is a draft |

The version is the content of `VERSION` at the repository root; there is no
version input. With `release` or `upm_branch` the first job stops the run
before any build when:

- `VERSION` contains `-dev`;
- `CHANGELOG.md` has no section `## <VERSION>`;
- the run is not on `main`;
- with `release`, the tag `v<VERSION>` or a published release of that name
  exists;
- with `upm_branch`, the tag `upm/v<VERSION>` exists, or, without `release`,
  there is no published release `v<VERSION>`.

A **draft** `v<VERSION>` stops the run only in its last job: GitHub shows
drafts only to a token with write access, which the first job does not have.
Delete an old draft before you start a second release run.

Permissions: the workflow reads the repository; only the `release` job
(creating the release) and the `upm-branch` job (pushing `upm` and its tag)
get `contents: write`. The rulesets protect `main` and `v*` tags from
deletion, force pushes and updates. They do not cover `upm` or `upm/v*`, so
the job can push them; but once you publish a release, its `v*` tag can never
be moved or deleted, so a wrong release needs a new version.

## Steps the owner runs

The version, the package name and Unity 2021.3 are settled
([Owner's decisions](#owners-decisions)).

1. **Dry run.** Open the
   [publish workflow](https://github.com/emindeniz99/xlua-ng/actions/workflows/publish.yml),
   press "Run workflow" on `main` with the inputs at their defaults
   (`release` off), or
   `gh workflow run publish.yml -R emindeniz99/xlua-ng --ref main`.
   Every job must pass except possibly the two reproducibility jobs (below).
   Download the package,
   `gh run download RUN_ID -R emindeniz99/xlua-ng -n upm-package -D DIR`, and
   check it in a Unity project (step 5).
   **Done 2026-12-22, and needed again:** run 51135058714 took 18 minutes and
   all 15 build and check jobs passed; `release` and `upm-branch` were
   skipped, as they should be. `SHA256SUMS.txt` matched the downloaded files.
   Since then pull requests #13 to #42 changed the three Lua trees (fixes
   from Lua's development branch), LuaJIT (now `b82d612f`), LuaSocket's
   `tcp.c`, `xlua.c`, `xlua_core.c`, the runtime C# and the source generator,
   so every plugin and the package differ from that run's.
   **Not done:** opening a package with the real Windows and Linux plugins in
   Unity (step 5).
   **By hand, with Unity's files,** which may not go to GitHub, once for 2021.3
   and once for the newest Unity:
   `Test/UnityMatrix/gc_check.sh <Editor/Data> <version> libxlua.so /tmp/gc`
   ([what it proves](../research/2026-12-24-incremental-collector.md)). It runs
   the suite, `LuaScript` and the soak as IL2CPP code and ends with 0.
2. **Bump the version** in one commit on `main` (example: `0.1.0`):
   - `VERSION`: `0.1.0`.
   - `CHANGELOG.md`: rename `## 0.0.1-dev (unreleased)` to
     `## 0.1.0 (<date>)`. That section is the text of the GitHub release;
     read it once more and delete what is no longer true, above all under
     "Not tested yet".
   - `README.md`: "with no release of its own yet" in the second paragraph, the
     "Work in progress" note, "No version has been released yet" under "As a UPM
     package", and step 1 of the quick start, which then needs no git, Python or
     .NET:

     ```sh
     curl -fLO https://github.com/emindeniz99/xlua-ng/releases/download/v0.1.0/com.xlua-ng.xlua-0.1.0.tgz
     rm -rf MyGame/Packages/com.xlua-ng.xlua
     mkdir -p MyGame/Packages/com.xlua-ng.xlua
     tar -xzf com.xlua-ng.xlua-0.1.0.tgz -C MyGame/Packages/com.xlua-ng.xlua --strip-components=1
     ```

     The strict-arguments block of step 1 stays. Two later lines belong to the old step: "run `git -C xlua-ng fetch`" in the
     paragraph on updating (now: download and extract again) and "`--plugins` then names" under the native libraries.
   - `docs/QUICKSTART_ZH.md`, line 11, says that nothing is released, and so does
     `Assets/XLua/Doc/Faq_EN.md` under "How do I install xLua?".
   - `SECURITY.md` (first line), `Assets/XLua/Doc/Security.md` ("Supported
     versions") and `Assets/XLua/Doc/LuaScript.md` ("The API can still change
     before the first release").
   - `git grep -nE "no release|nothing is published|been released|first release" -- '*.md'`
     finds what is left.
   Check it with
   `python3 Tools/make_upm_package.py --output DIR --no-samples`, which prints
   the version, and `(cd docs/source && node sync.mjs --check)`.
3. **Release run:** Run workflow on `main` with `release` on (keep
   `draft` and `prerelease` on for the first one):
   `gh workflow run publish.yml -R emindeniz99/xlua-ng --ref main -f release=true`.
4. **Check the draft** on the
   [releases page](https://github.com/emindeniz99/xlua-ng/releases) (step 5),
   then Edit > Publish release, or
   `gh release edit v<VERSION> -R emindeniz99/xlua-ng --draft=false`. That
   creates the tag `v<VERSION>` on the release commit, and the tag can never
   be moved or deleted.
5. **Verify** the files of the dry run
   (`gh run download RUN_ID -R emindeniz99/xlua-ng -n release-files -D DIR`) or
   of the draft (`gh release download v<VERSION> -R emindeniz99/xlua-ng -D DIR`),
   from a clone of the release commit. `TGZ` is `com.xlua-ng.xlua-<version>.tgz`; the
   output folders must be empty and outside the clone.
   - `(cd DIR && sha256sum -c SHA256SUMS.txt)` (on macOS
     `(cd DIR && shasum -a 256 -c SHA256SUMS.txt)`).
   - The package in a fresh project of the oldest and the newest editor
     (2021.3.45f2 and 6000.6.7f1, on macOS; Unity 6.7 LTS, 6000.7.0f1, is
     newer since 2026-12-09 and has not been tried yet):

     ```sh
     python3 Test/UnityMatrix/prepare.py --output PROJECT --unity-version 2021.3.45f2 \
         --platform macos --editor-tools --source-gen GENERATOR_BUILD --fast-enter-play-mode \
         --package-tarball TGZ --samples
     python3 Test/UnityMatrix/editor_tests.py run --unity UNITY_EXECUTABLE \
         --project PROJECT --out LOGS --download-luals
     ```

     The run must end with every test passed (Test/README.md, "UPM package
     layout"). `prepare.py` accepted a tarball of 2026-12-23 with every
     plugin; the editor launch has not run with one.
   - The same on Windows: no script covers it. Add the tarball to a new
     Unity 2022.3 or Unity 6 project by hand, import the Examples sample, run
     `01_Helloworld`, run XLua > Validate Setup, and build an IL2CPP player
     with a `[CSharpCallLua]` delegate. No Unity process has loaded the
     Windows or Linux plugin yet.
   - An IL2CPP Android player:
     `python3 Test/MobileSmoke/prepare.py --output PROJECT --package-tarball TGZ
     --source-gen GENERATOR_BUILD`, then `SmokeBuild.BuildAndroid`, and run it
     on a device or the emulator (Test/MobileSmoke/README.md).
   - The run's summary: the package's SHA-256, `SHA256SUMS.txt`, and the
     tables of the reproducibility jobs.
6. **Git URL install (optional):** after the release is published and before
   step 7, run the workflow again with `upm_branch` on and `release` off:
   `gh workflow run publish.yml -R emindeniz99/xlua-ng --ref main -f upm_branch=true`.
   It builds everything again as a check, but pushes the package of the
   published release, after comparing it with the release's `SHA256SUMS.txt`.
   Then install `https://github.com/emindeniz99/xlua-ng.git#upm/v<VERSION>` in
   a fresh project ("Add package from git URL").
7. **After the release:** add an empty `## <next>-dev (unreleased)` section
   at the top of `CHANGELOG.md`, set `VERSION` to it (a `-dev` version stops
   any release run), and update ROADMAP.md.

## Reproducibility

What the workflow checks and what was measured (2026-10-19, Lua 5.5.1, NDK
r30, Xcode 27.1, on a Mac):

- **Packaging:** the `upm` job assembles the package twice, the second time
  with a fresh build of the source generator, and requires the same bytes;
  the release archives are packed twice and compared, as before. Locally,
  two tarballs from the same plugins with two generator builds had the same
  SHA-256 (`b1ce00af...`).
- **Native plugins:** the jobs `reproducibility-linux` (Android with its
  variants, Linux) and `reproducibility-apple` (macOS, iOS with its
  variants) build Lua 5.5.1 again on another runner, in the same checkout
  path, and compare every file with the release build. A difference is a
  warning in the summary and fails only that job (`continue-on-error`); the
  release goes on. Both passed on hosted runners on 2026-12-22 (run
  51135058714): Android, Linux, macOS and iOS came out with the same bytes.
  - Android: a rebuild in the same build directory gave the same bytes for
    all four ABIs. In another directory only the 20-byte GNU build ID
    differed: it hashes the linked library, whose DWARF held the absolute
    paths. Since 2026-10-28 `-ffile-prefix-map` maps them, and two
    checkouts at different paths give the same bytes for the plugins, their
    `symbols/` and the minimal and core variants
    ([build/README.md](../../build/README.md#reproducible-builds),
    `Test/Native/repro_check.py`). The same checkout path is no longer
    needed, but the jobs keep it.
  - macOS (bundle, dylib) and iOS (device, simulator): the same bytes from
    two build directories, and on 2026-10-28 from two checkouts.
  - Linux (`make_linux_lua55.sh`): the same bytes from two checkouts
    (2026-10-28, arm64 container).
  - Windows: not checked. `build/CMakeLists.txt` passes `/Brepro` to the
    compiler and the linker, and `/pathmap`, where they take them; MSVC
    writes a timestamp into every DLL without `/Brepro`.
  - `xlua-tools`: not reproducible; `mcs` gives every assembly a new MVID.
    So the package, which has the injector of this file, comes out the same
    only with the same file. A build of the injector with the .NET SDK's
    compiler would be the same each time; not done.

## Symbols and stripping

- Android: the plugins are stripped (`llvm-strip --strip-unneeded`) and the
  linked libraries go to `android-symbols_<tag>.tgz` (since 2026-10-18).
- iOS: static libraries keep their symbols; Xcode strips the player when it
  links it.
- Windows: the Release DLLs carry no debug information and no PDB is
  shipped.
- macOS: not stripped. `strip -x` would save 29 KB of the 414 KB arm64
  dylib and 62 KB of the 823 KB universal bundle (7%), but it breaks the
  ad-hoc code signature, so the plugins would need `codesign -s -` again
  and a check in a player. Left for a decision.
- Linux: not stripped and not measured.

## Not in the release, and why

- **UWP (`Plugins/WSA`):** `make_uwp*.bat` ask for the Visual Studio 2019
  generator, which `windows-2022` does not have; the scripts go on after the
  failure and the run of 2026-10-18 (`build.yml` 39168098003) had no WSA
  DLLs. The package leaves UWP out until the scripts use Visual Studio 2022.
- **OpenHarmony in the package:** `Assets/Plugins` has no import settings
  for it; the plugins are in the `lua5*_<tag>.tgz` archives.
- **Lua 5.4, 5.3 and LuaJIT in the package:** the package has Lua 5.5.1
  only. Another runtime means copying the package into `Packages/` (an
  embedded package) and replacing its plugins with an archive above.
- **`LuaScript` in the Editor from the package:** the default plugins are
  the legacy preset's, built without `XLUA_LUASCRIPT`, and the Editor loads
  the default plugin. A project with `XLUA_CORE_ONLY` therefore gets
  `LuaScript` in Android and iOS players (the `core` variant) but not in the
  Editor or desktop players, and a project with `XLUA_LUASCRIPT` next to the
  bridge gets it nowhere. This follows open question 16 of
  [core-luascript.md](core-luascript.md) (`XLUA_LUASCRIPT=ON` by default,
  about 7 KB native).

## Owner's decisions

- **The version is `0.1.0`**, released with `prerelease` on (owner,
  2026-12-23). A 0.x version says that the API may still change, which the
  README says too, and leaves 0.1.1 and 0.2.0 for what the first users find; a
  published tag cannot be reused, so a mistake costs a number.
- **The package name is `com.xlua-ng.xlua`** (owner, 2026-12-23). Unity stores
  it in every project's `manifest.json`, so changing it after the release
  breaks those projects.
- **Unity 2021.3 stays supported, with its limit written down** (owner,
  2026-12-23). The source generator does not load in 2021.3 on Windows and
  Linux: Unity 2021.3.45f2's compiler is Roslyn 3.9.0 on those systems and
  4.3.1 on macOS ([SOURCEGEN_SPIKE.md](../../build/SOURCEGEN_SPIKE.md#notes)).
  A project gets no generated bindings there, and IL2CPP builds with
  `[CSharpCallLua]` configuration fail with xLua's own error. The README, the
  changelog and the configuration guide say so. Not chosen: a minimum of
  2022.3, and a second generator built against Roslyn 3.8, which has neither
  incremental generators nor `ForAttributeWithMetadataName`. Left: the 2021.3
  legs of `unity-matrix.yml` that use the generator will fail on their Linux
  image, so change them before that workflow is turned on.
- **Windows LuaJIT stays out of the first release** (owner, Q42, 2026-10-28).
  The UPM package holds Lua 5.5.1 only and never had LuaJIT. The jobs
  `windows`, `windows-luajit-32` and `windows-arm64` still build the x64, x86
  and ARM64 DLLs, so a publish run keeps checking that they build. `assemble`
  deletes them and fails if any `.dll` is left, so `luajit_<tag>.tgz` holds
  Android, iOS, macOS and Linux x64. The dry run of 2026-12-22 did exactly
  that. Shipping them later means removing that step; no Unity player or
  Editor has loaded them.

## Decisions taken here

- **The source generator is required in a release package**
  (`make_upm_package.py --release` refuses a package without it). A package
  without it binds everything through reflection and fails `[CSharpCallLua]`
  delegates in IL2CPP players; tests still build such packages on purpose.
- **One version file**, `VERSION`, read by `make_upm_package.py` (its default
  `--version`) and by `publish.yml` (the tag `v<VERSION>`); the workflow has
  no tag input any more.
- **`CHANGELOG.md`** at the repository root is the changelog; the package
  carries it as its `CHANGELOG.md`, the release notes are its section for the
  version, and the website shows it ("Changelog").
- **The package's plugin set** is `RELEASE_PLUGINS` in
  `Tools/make_upm_package.py`: the variants the plugin selector takes on the
  platforms whose build scripts build variants (Android, iOS). Desktop
  minimal projects use the default plugin, which runs the minimal C# too.
- **Plugin `.meta` files stay on PluginImporter `serializedVersion: 2`**
  (coordinator's decision under the owner's "do what is best", 2026-10-29).
  Version 2 is the only format that Unity 2021.3, the oldest supported
  editor, and Unity 6000.6 both read the same way and without a warning.
  Version 1 makes 6000.6 warn. Version 3, which 6000.6 writes when it
  re-saves a plugin `.meta`, makes 2021.3 read wrong settings without a
  warning. The files are 2021.3's re-save. Two `Linux64` CPU values that
  2021.3 rewrote (`x86_64` to `AnyCPU`) were put back, so the files keep the
  values they had. `Tools/check_meta.py` requires version 2, and
  `make_upm_package.py` copies the files unchanged. Evidence:
  [Test/README.md](../../Test/README.md#unity-meta-files), "PluginImporter
  version 2".
