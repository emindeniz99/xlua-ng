#!/usr/bin/env python3
"""Check the links between the repository's Markdown pages.

    python3 Tools/check_doc_links.py

Three checks, over every .md file that git tracks (vendored ones left out):

1. A relative link names a file or folder of the repository, and so does a
   link to this repository's own main branch on GitHub.
2. The part after "#" is a heading of that page, spelled as GitHub spells it.
   A page of the docs that another file names (a .cs, .py, .sh, .yml ... with
   "SomePage.md#heading") is checked the same way.
3. Somebody who starts at README.md reaches every page by clicking.

`node docs/source/sync.mjs --check` checks the files behind the links of the
website's pages, not their headings; `check-links.mjs` needs a built site.
Exit status 1 on any finding.
"""
from pathlib import Path
import re
import subprocess
import sys
import urllib.parse

repo = Path(__file__).resolve().parents[1]
OWN = re.compile(r"https://github\.com/emindeniz99/xlua-ng/(?:blob|tree)/main/(.*)")
VENDORED = re.compile(r"^build/(lua-5|luajit|luasocket|lpeg|lua-)|/node_modules/")
# Pages that GitHub or an agent reads by its place, so nothing needs to link to them.
BY_PLACE = ("CLAUDE.md",)
SOURCES = (".cs", ".py", ".sh", ".mjs", ".yml", ".json", ".toml", ".c", ".h", ".cpp", ".txt", ".bat", ".cmake", ".lua")


def tracked(*patterns):
    out = subprocess.run(["git", "-C", str(repo), "ls-files", "-z", "-co", "--exclude-standard", *patterns],
                         check=True, stdout=subprocess.PIPE).stdout.decode()
    return [name for name in out.split("\0") if name and not VENDORED.search(name) and (repo / name).is_file()]


def lines_outside_code(text):
    fence = None
    for number, line in enumerate(text.split("\n"), 1):
        mark = re.match(r"\s*(?:>\s*)*(`{3,}|~{3,})", line)
        if mark and (fence is None or mark.group(1)[0] == fence[0] and len(mark.group(1)) >= len(fence)):
            fence = mark.group(1) if fence is None else None
        elif fence is None:
            yield number, line


def slug(heading):
    text = re.sub(r"\[([^\]]*)\]\([^)]*\)", r"\1", heading.strip().rstrip("#").strip())
    text = re.sub(r"(?<!\w)([*_]{1,3})(\S.*?)\1(?!\w)", r"\2", text)
    text = re.sub(r"[^\w\- ]", "", text.lower())
    return text.replace(" ", "-")


def headings(path, cache={}):
    if path not in cache:
        found, seen = set(), {}
        for _, line in lines_outside_code(path.read_text(encoding="utf-8")):
            match = re.match(r" {0,3}#{1,6}\s+(.*)", line)
            if match:
                name = slug(match.group(1))
                count = seen.get(name, 0)
                seen[name] = count + 1
                found.add(name if count == 0 else "%s-%d" % (name, count))
            found.update(re.findall(r"<a (?:id|name)=\"([^\"]+)\"", line))
        cache[path] = found
    return cache[path]


def main():
    problems, links, pages = [], {}, tracked("*.md")
    for page in pages:
        path = repo / page
        targets = links.setdefault(page, set())
        for number, line in lines_outside_code(path.read_text(encoding="utf-8")):
            line = re.sub(r"(`+)(?!`).*?(?<!`)\1(?!`)", lambda m: "" if "](" in m.group(0) else m.group(0), line)
            for target in re.findall(r"\]\(<?([^\s)>]+)", line) + re.findall(r"^\s*\[[^\]]+\]:\s+([^\s`]+)$", line):
                own = OWN.match(target)
                if own is None and re.match(r"[a-z][a-z\d+.-]*:|//", target, re.I):
                    continue
                name, _, anchor = (own.group(1) if own else target).partition("#")
                name = urllib.parse.unquote(name.partition("?")[0])
                file = path if not name else ((repo if own else path.parent) / name).resolve()
                if not file.exists():
                    problems.append("%s:%d: no such file: %s" % (page, number, target))
                    continue
                if file.is_dir() and (file / "README.md").is_file():
                    targets.add((file / "README.md").relative_to(repo).as_posix())
                if file.is_relative_to(repo):
                    targets.add(file.relative_to(repo).as_posix())
                if anchor and file.suffix == ".md" and urllib.parse.unquote(anchor) not in headings(file):
                    problems.append("%s:%d: no such heading: %s" % (page, number, target))
    # Pages named in code, by the end of their path: "Configure_EN.md#presets".
    for source in tracked():
        if not source.endswith(SOURCES):
            continue
        text = (repo / source).read_text(encoding="utf-8", errors="replace")
        for match in re.finditer(r"([\w./-]*\w\.md)#([a-z\d_-]+)", text):
            name = match.group(1).split("/")[-1]
            same = [page for page in pages if page.split("/")[-1] == name]
            if same and not any(match.group(2) in headings(repo / page) for page in same):
                problems.append("%s:%d: no such heading: %s" % (source, text.count("\n", 0, match.start()) + 1, match.group(0)))
    reached, queue = {"README.md"}, ["README.md"]
    while queue:
        for target in links.get(queue.pop(), ()):
            # A link to a folder without a README shows the folder, and with it every page in it.
            inside = [page for page in pages if page.startswith(target + "/") and "/" not in page[len(target) + 1:]]
            for page in inside + [target]:
                if page in links and page not in reached:
                    reached.add(page)
                    queue.append(page)
    problems += ["%s: no way here from README.md" % page for page in pages if page not in reached | set(BY_PLACE)]
    for problem in problems:
        print(problem, file=sys.stderr)
    if not problems:
        print("OK: %d pages, every link and heading found, all reached from README.md" % len(pages))
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
