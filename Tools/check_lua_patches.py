#!/usr/bin/env python3
"""Compare the vendored Lua trees with their upstream releases and with the patch list.

build/LUA_PATCHES.md says what xLua changed in Lua and why, for people. build/lua_patches.json says it for this
script: the pinned releases, and for every row of the two patch tables the changes that belong to it. A change is a
run of removed and added lines in one file, named by a hash of these lines, so that it keeps its name when lines move.

    python3 Tools/check_lua_patches.py                    download the releases, check their SHA-256, compare
    python3 Tools/check_lua_patches.py --upstream DIR     take the archives from DIR (also where downloads are kept)
    python3 Tools/check_lua_patches.py --tree lua-5.4.9   one tree only (repeatable)

It fails (exit 1) when
  * a vendored file differs from the release and no patch explains the change,
  * a listed patch is not in the tree, or not all of it,
  * a row of LUA_PATCHES.md has no entry in lua_patches.json, or an entry has no row.
An archive that is not the pinned one stops it with exit 2.

To add a patch: write its row in LUA_PATCHES.md, run this script, and copy the lines it prints for the unexplained
changes into the patch's entry in lua_patches.json. To move to a new release: change its entry under "trees".
"""
import argparse
import difflib
import hashlib
import io
import json
import re
import subprocess
import sys
import tarfile
import tempfile
import urllib.request
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
LIST = REPO / "build/LUA_PATCHES.md"
DATA = REPO / "build/lua_patches.json"
# The tables of LUA_PATCHES.md whose rows are patches of the vendored Lua trees: by their first heading cells.
TABLES = (["Patch", "Evidence and purpose"], ["Upstream commit", "Patched"])
# The LuaSocket patches have the same heading; the script does not compare that tree.
SKIP_SECTION = "## LuaSocket patches"


def rows(text):
    """The first cell of every row of the patch tables."""
    names, section, inside = [], "", False
    for line in text.splitlines():
        if line.startswith("## "):
            section = line
        if not line.startswith("|"):
            inside = False
            continue
        cells = [c.strip() for c in line.strip("|").split(" | ")]
        if cells[:2] in TABLES:
            inside = section != SKIP_SECTION
        elif inside and not cells[0].startswith("---"):
            names.append(cells[0])
    return names


def archive(tree, folder):
    """The release's files, {path: bytes}, from an archive that has the pinned SHA-256."""
    path = folder / tree["archive"]
    if not path.is_file():
        print("Downloading", tree["url"])
        with urllib.request.urlopen(tree["url"], timeout=120) as response:
            path.write_bytes(response.read())
    data = path.read_bytes()
    found = hashlib.sha256(data).hexdigest()
    if found != tree["sha256"]:
        print(f"{path}: SHA-256 {found}, expected {tree['sha256']}", file=sys.stderr)
        sys.exit(2)
    files = {}
    with tarfile.open(fileobj=io.BytesIO(data)) as tar:
        for member in tar.getmembers():
            if member.isfile():
                # Without the archive's top folder.
                files[member.name.split("/", 1)[1]] = tar.extractfile(member).read()
    return files


def lines(data):
    # A checkout on Windows can have CRLF.
    return data.replace(b"\r\n", b"\n").decode("latin-1").split("\n")


def changes(old, new):
    """[(hash, first changed line, line number in the new file)] of two versions of a file."""
    a, b = lines(old), lines(new)
    result = []
    for op, a1, a2, b1, b2 in difflib.SequenceMatcher(None, a, b, autojunk=False).get_opcodes():
        if op == "equal":
            continue
        diff = ["-" + x for x in a[a1:a2]] + ["+" + x for x in b[b1:b2]]
        text = next((x for x in diff if x.startswith("+") and x[1:].strip()), diff[0])
        result.append((hashlib.sha256("\n".join(diff).encode("latin-1")).hexdigest()[:12], text[:100], b1 + 1))
    return result


def build_outputs(root, files):
    """Those of the files that git ignores and does not track: a LuaJIT build leaves its objects in the tree."""
    result = subprocess.run(["git", "check-ignore", "--stdin", "-z"], input="\0".join(files), cwd=root,
                            stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, universal_newlines=True)
    return set(result.stdout.split("\0")) if result.returncode == 0 else set()


def compare(name, tree, upstream):
    """All changes of a vendored tree, {file: [(hash, text, line)]}. A file that is only in one of the two trees is
    one change, "added" or "removed"."""
    root = REPO / "build" / name
    renamed = tree.get("renamed", {})
    expected = {renamed.get(f, f): data for f, data in upstream.items()}
    found = {}
    present = {p.relative_to(root).as_posix(): p for p in root.rglob("*") if p.is_file()}
    for f in build_outputs(root, [f for f in present if f not in expected]):
        present.pop(f, None)
    for f in sorted(set(expected) | set(present)):
        if f not in present:
            found[f] = [("removed", "the file is missing", 0)]
        elif f not in expected:
            digest = hashlib.sha256("\n".join(lines(present[f].read_bytes())).encode("latin-1")).hexdigest()[:12]
            found[f] = [("added-" + digest, "the file is not in the release", 0)]
        else:
            diff = changes(expected[f], present[f].read_bytes())
            if diff:
                found[f] = diff
    return found


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--upstream", type=Path, help="folder with the release archives; missing ones are downloaded into it")
    p.add_argument("--tree", action="append", help="check this tree only, such as lua-5.5.1 (repeatable)")
    a = p.parse_args()
    data = json.loads(DATA.read_text(encoding="utf-8"))
    problems = []

    listed = rows(LIST.read_text(encoding="utf-8"))
    for name in listed:
        if name not in data["patches"]:
            problems.append(f"{LIST.name} lists a patch without an entry in {DATA.name}: {name}")
    for name, entry in data["patches"].items():
        if name not in listed:
            problems.append(f"{DATA.name} has an entry without a row in {LIST.name}: {name}")
        if not entry:
            problems.append(f"{DATA.name} names no change for: {name}")
    if len(set(listed)) != len(listed):
        problems.append(f"{LIST.name} has two rows with the same first cell")

    names = a.tree or list(data["trees"])
    unknown = [n for n in names if n not in data["trees"]]
    if unknown:
        p.error("no such tree: " + ", ".join(unknown) + "; known: " + ", ".join(data["trees"]))
    if not a.tree:
        for folder in sorted((REPO / "build").glob("lua-*")) + sorted((REPO / "build").glob("luajit-*")):
            if folder.is_dir() and folder.name not in data["trees"]:
                problems.append(f"build/{folder.name} has no entry under \"trees\"")

    with tempfile.TemporaryDirectory() as temporary:
        folder = a.upstream or Path(temporary)
        folder.mkdir(parents=True, exist_ok=True)
        for name in names:
            found = compare(name, data["trees"][name], archive(data["trees"][name], folder))
            # (file, hash) -> the patches that claim it, one entry per time it is listed
            claims = {}
            for patch, entry in data["patches"].items():
                for f, hashes in entry.items():
                    if f.startswith(name + "/"):
                        for h in hashes:
                            claims.setdefault((f[len(name) + 1:], h.split(" ", 1)[0]), []).append(patch)
            total = 0
            for f, diff in found.items():
                for h, text, line in diff:
                    total += 1
                    patches = claims.get((f, h))
                    if patches:
                        patches.pop()  # the same lines can be changed twice in a file, each with its own entry
                    else:
                        problems.append(f"build/{name}/{f}:{line}: no listed patch explains this change; its line for {DATA.name}:\n"
                                        f"    {json.dumps(h + ' ' + text)}")
            for (f, h), patches in claims.items():
                for patch in patches:
                    problems.append(f"build/{name}/{f}: change {h} of the patch \"{patch}\" is not there")
            print(f"{name}: {total} changes in {len(found)} files")

    for problem in problems:
        print("ERROR:", problem, file=sys.stderr)
    if problems:
        return 1
    print(f"LUA_PATCHES_PASS: {len(listed)} patches explain every difference")
    return 0


if __name__ == "__main__":
    sys.exit(main())
