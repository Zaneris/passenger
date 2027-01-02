#!/usr/bin/env python3
"""The release's own file, Passenger-release.json, written among the files the release carries: what every Passenger
reads to find the latest release, through the link GitHub keeps to the latest release's files, which its API's limit on
questions does not count. It names the release's tag, each file beside it by name and size, and the newest security
release up to it, with that release's English notes (docs/release-notes/X.Y.Z.md carrying "<!-- Security release -->"),
whose Security section Passenger reads as its update notice says it (ReleaseNotes.SecurityOf). A preview's (X.Y.Z-preview.N)
names previews' security releases too, a stable one's none, as no stable copy hears of them. A symbolic link in either folder
is refused, naming it (tools/unlinked.py).

python3 -I tools/release-file.py VERSION ASSETS [NOTES]
"""
import importlib.util
import json
import os
import re
import sys

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
_spec = importlib.util.spec_from_file_location("unlinked", os.path.join(os.path.dirname(os.path.abspath(__file__)), "unlinked.py"))
unlinked = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = unlinked
_spec.loader.exec_module(unlinked)
TOOL = "release-file.py"
NAME = "Passenger-release.json"
# The file's format, which Passenger reads one of (Releases.OwnFormat).
FORMAT = 1
NOTES = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "docs", "release-notes")
# A release's version, in numbers, or a preview's, as the release workflow takes a tag (tools/release-common.sh).
VERSION = re.compile(r"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(?:-preview\.([1-9][0-9]*))?$")
# The line that marks a security release's notes, as tools/release-notes.sh reads it.
MARKER = re.compile(r"^[ \t]*<!-- Security release -->[ \t]*$", re.M)


def order(version):
    """A version's place among releases: its numbers, then its previews in turn, then itself."""
    *numbers, preview = VERSION.match(version).groups()
    return (*map(int, numbers), preview is None, int(preview or 0))


def carried(assets):
    """Each file the release carries, by name and size, in order of name; the release's own file left out."""
    return [{"name": os.path.basename(path), "size": os.path.getsize(path)}
            for path in unlinked.files(TOOL, assets, skips=lambda _: True) if os.path.basename(path) != NAME]


def security(notes, version):
    """The newest security release up to version, by its English notes: its tag and the notes whole; None where none is."""
    marked = []
    for path in unlinked.files(TOOL, notes, skips=lambda _: True):
        stem, extension = os.path.splitext(os.path.basename(path))
        if extension == ".md" and VERSION.match(stem) and order(stem) <= order(version) and ("-" not in stem or "-" in version):
            with open(path, encoding="utf-8-sig") as file:
                text = file.read()
            if MARKER.search(text):
                marked.append((order(stem), stem, text))
    if not marked:
        return None
    _, newest, text = max(marked)
    return {"tag": f"v{newest}", "notes": text}


def main():
    arguments = sys.argv[1:]
    if len(arguments) not in (2, 3):
        sys.exit("usage: release-file.py VERSION ASSETS [NOTES]")
    version, assets = arguments[0], arguments[1]
    notes = arguments[2] if len(arguments) == 3 else NOTES
    if not VERSION.match(version):
        sys.exit(f"{TOOL}: {version!r} is not a release's version in numbers (1.2.3) nor a preview's (1.2.3-preview.1)")
    for folder in (assets, notes):
        if not os.path.isdir(folder) or unlinked.linked(folder):
            sys.exit(f"{TOOL}: {folder} is no folder")
    record = {"format": FORMAT, "tag": f"v{version}", "files": carried(assets), "security": security(notes, version)}
    path = unlinked.place(TOOL, assets, NAME)
    with open(path, "w", encoding="utf-8", newline="\n") as file:
        json.dump(record, file, ensure_ascii=False, indent=2)
        file.write("\n")
    newest = record["security"]["tag"] if record["security"] else "none"
    print(f"{TOOL}: wrote {path}: v{version}, {len(record['files'])} files, the newest security release up to it {newest}")


if __name__ == "__main__":
    main()
