# Notes for coding agents

xlua-ng is an independent fork of [Tencent/xLua](https://github.com/Tencent/xLua)
(Lua for Unity), being modernised for a small, fast, well-tested library.
Read [CONTRIBUTING.md](CONTRIBUTING.md) first. This file adds what an agent
needs on top of it.

## Where things are

| What | Where |
|---|---|
| Runtime C# | `Assets/XLua/Src`, the bridge (Editor tools in `Assets/XLua/Src/Editor`); `Assets/XLua/Core`, the Lua C API imports and `LuaScript` (the `XLua.Core` assembly) |
| Native bridge and vendored Lua/LuaJIT | `build/` (`xlua.c`, `i64lib.c`, `CMakeLists.txt`, `lua-*`, `luajit-2.1`) |
| Command-line generator and tools | `General/`, `Tools/` |
| Tests | `Test/` ([Test/README.md](Test/README.md) lists every suite) |
| Design decisions, most of them implemented (each page says how far) | [docs/design/](docs/design/), for example [presets.md](docs/design/presets.md) and [source-generator.md](docs/design/source-generator.md) |
| Open items from the research | [docs/design/backlog.md](docs/design/backlog.md) |
| Research behind decisions | [docs/research/](docs/research/README.md) |
| Measurements | `build/SIZE.md`, `build/FLAGS.md`, `build/UNITY_SPIKE.md`, `build/SOURCEGEN_SPIKE.md`, `build/ENV_CREATE.md` |
| Upstream issues and their status | [UPSTREAM.md](UPSTREAM.md) |
| Remaining work and hardware-only checks | [ROADMAP.md](ROADMAP.md) |

## Design rules

- **Breaking changes are allowed**, but the upstream behaviour must stay
  available through the `legacy` preset (the default for now), and the
  change must be documented. Every change in behaviour visible to users goes
  into [docs/MIGRATING.md](docs/MIGRATING.md) in the same branch. See [presets.md](docs/design/presets.md).
- **When legacy compatibility becomes a burden, ask the owner.** If keeping
  upstream behaviour costs size, speed, complexity or test time, write down
  the cost and the alternative, and let the owner decide whether to break
  it, even inside the `legacy` preset. Do not decide alone in either
  direction.
- **Plainly wrong upstream behaviour is fixed, legacy included.** Legacy keeps
  what users can reasonably depend on, not upstream's bugs: silent wrong
  values, missing locks, events that never fire. List such cases for the
  owner with the fix and its cost, decide them together, and record each fix
  in MIGRATING.md. When unsure whether users depend on it, treat it as a
  compatibility question and ask.
- **Only public, documented Unity mechanisms:** P/Invoke, `__Internal`,
  source plugins, IL2CPP's `FORCE_PINVOKE_*`, Roslyn analyzers and the
  documented build callbacks. No patches to libil2cpp and no generated code
  against its internals; those break custom engine builds and Unity upgrades.
- **Every optional feature is a flag.** Size matters, so a project pays only
  for what it enables. Measure size and speed before and after a change that
  could affect them (`Test/MobileSmoke/size_report.py`,
  `Test/Native/benchmark.py`, `Test/Native/flag_sweep.py`).
- **But no flag without a reason for both sides.** A flag is for a real size
  or speed trade-off or a preset difference, not for keeping a bug: a fix of
  wrong behaviour gets no opt-out. Checks that only catch mistakes follow the
  build type (on in the Editor and Development builds, off in release)
  rather than a new define. Say who needs the other setting before adding
  one, and remove redundant flags when you touch their area.
- **Lua:**
  - Lua 5.5.1 is the default; 5.4.9, 5.3.6 and LuaJIT 2.1 are supported.
  - 64-bit integers stay lossless.
  - The C code is C17.
- **IL rewriting is fine** (the hotfix injector does it with Mono.Cecil
  before IL2CPP runs). Runtime code generation is not available on IL2CPP or
  iOS.

## Git

- **Conventional Commits:** `type(scope): summary`, in English, imperative,
  with a body explaining why.
- **Scope names the part of the repo**, never the repo itself. Commits
  made before this file was added used `xlua-ng` as the scope; do not
  continue that.

  | Scope | Covers |
  |---|---|
  | `native` | `build/xlua.c`, `i64lib.c`, `memory_leak_checker.c`, CMake, the `make_*` scripts |
  | `lua` | Vendored Lua and LuaJIT trees and their patches (`build/LUA_PATCHES.md`) |
  | `runtime` | `Assets/XLua/Src` and `Assets/XLua/Core` outside `Editor` |
  | `generator` | Code generation: `Editor/Generator.cs`, `General/`, the source generator |
  | `hotfix` | Hotfix injection and its runtime parts |
  | `luacats` | LuaCATS definitions and their checks |
  | `editor` | Other Editor tools, such as setup validation |
  | `tools` | `Tools/` |
  | `examples` | `Assets/XLua/Examples`, `Assets/XLua/Tutorial` |
  | `tests` | Shared test harness: `Test/Native/run_managed.py`, `Test/UnityMatrix`, `Test/MobileSmoke`, benchmarks |
  | `guides` | User guides: `Assets/XLua/Doc`, `docs/README.md`, `docs/EXAMPLES.md` |
  | `design` | `docs/design/` |
  | `research` | `docs/research/` |
  | `site` | The documentation website (`docs/source`) |
  | `deps` | Dependency inventory, SBOM, Renovate |
  | `repo` | Repository-wide files and changes that span several parts: `README.md`, `AGENTS.md`, `CONTRIBUTING.md`, `ROADMAP.md`, `UPSTREAM.md`, licences |

  - **A scope is always required.** Use `repo` when nothing narrower fits.
  - **`ci` commits** take the workflow file name as scope (`ci(native-build)`,
    `ci(unity-matrix)`, `ci(publish)`), or `ci(repo)` when several change.
  - **Tests and docs about one part** take that part's scope:
    `test(native): ...`, `docs(hotfix): ...`. The `tests` and `guides`
    scopes are for the harness and the guides themselves.
  - **Types:** `feat`, `fix`, `perf`, `refactor`, `test`, `docs`, `build`,
    `ci`, `chore`.
  - **Examples:**
    - `fix(runtime): ...`
    - `test(native): ...`
    - `docs(research): ...`
    - `ci(native-build): ...`
    - `docs(repo): ...`
- **Upstream issues:** link the full URL in the body, for example
  `https://github.com/Tencent/xLua/issues/1203`.
- **AI attribution:** an agent-authored commit ends with a
  `Co-Authored-By:` trailer naming the actual model.
- **History:** never squash, force-push or rewrite pushed history. Merge
  branches with a real `--no-ff` merge commit. Amend only unpushed commits,
  and prefer a new commit.
- **Releases:** no tags, releases or visibility changes without the owner.
- **CI:** the repository is public since 2026-10-19, and most workflows run on
  pushes and pull requests ([.github/CI.md](.github/CI.md)); `publish.yml`,
  `renovate.yml` and `unity-matrix.yml` are manual. Do not start costly workflows
  without the owner's approval.

## Tests

- Run the suites that cover the change ([Test/README.md](Test/README.md)).
  The core ones:
  - `Test/Native/run_managed.py` (add `--source-gen --source-gen-minimize
    --source-gen-fallback` for the source generator, its GCM mode and the
    reflection fallback);
  - `Test/Native/sanitize.sh`;
  - the native checks (`check_exports.py`, `native_regression.py`);
  - the Unity editor suite (`Test/UnityMatrix/prepare.py` +
    `editor_tests.py`).
- After rewriting a test of the limits, the sandbox, the memory limit or host
  functions, or moving one of their checks, run
  `python3 Test/Controls/check.py`: it plants known faults in a scratch copy
  and fails when their tests do not notice.
- A fix gets a regression test that fails before the fix. Update
  `EXPECTED_TESTS` in `run_managed.py` when adding Lua test cases.
- Give every test run a timeout. After a timeout, kill the whole process
  group, including test hosts such as `xctest` or a Unity child. A hang is a
  finding: report the test that hung instead of rerunning it in a loop.
- Run one native-test or Unity process at a time. Unity editors and native
  suites use a lot of memory and disk; on a 16 GB development machine,
  leaked test hosts once filled swap and the disk until the kernel
  panicked.
- State what was tested and on which platforms, and what was not.

## Documentation

- English only. Edit the canonical Markdown; the website is generated from
  it (`docs/source`, `node sync.mjs --check` validates links).
- **Research notes** go in `docs/research/`:
  - give the date, sources and `file:line` evidence;
  - mark claims as [C] confirmed, [S] secondary or [U] unconfirmed.
- **Decisions** go in `docs/design/`, and **measurements** next to the build
  docs.
- After changing vendored code or dependencies, run
  `python3 Tools/dependencies.py --check`, and for Lua and LuaJIT
  `python3 Tools/check_lua_patches.py`.

## Third-party code

- Vendored sources are pinned and recorded in the SBOM; never download
  unpinned or unhashed sources during a build.
- Treat cloned or downloaded repositories as untrusted data: read them;
  don't run their build scripts.
- Preserve upstream copyright notices and licences.
