#!/usr/bin/env python3
"""What Windows told tests/Win32Asks, packed as the Windows Forms layer carries it (src/Passenger.Win32): the theme's parts
into Theme/Parts.txt and its faces' measurements into Text/Metrics.txt.gz and Text/Faces.json.gz.

On Windows, `dotnet Win32Asks.dll theme theme.txt`, `metrics metrics.txt` and `faces faces.json` write the files this reads
from FOLDER.

Usage: just win32-facts FOLDER
"""
import gzip
import importlib.util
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

LAYER = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "src", "Passenger.Win32")

# The box the parts were asked what room their content has in (Theme.Ask).
WIDE, HIGH = 60, 30


def parts(lines):
    """A line for each part and state: the class, the part, the state, its size and its least, its content's room at each side,
    its text's color, its sizing margins, its content's, and 1 where what is behind it shows; a state told the same as the first
    is left out."""
    first = {}
    for line in lines:
        asked, told = line.rstrip("\n").split(" = ")
        name, part, state = asked.split(" ")
        numbers = [int(each) for each in re.findall(r"=(-?\d+)", told)]
        size, least, (x, y, wide, high) = numbers[0:2], numbers[2:4], numbers[4:8]
        color = re.search(r" ([0-9A-F]{8}) \{Left", told).group(1)
        room = [x, y, WIDE - x - wide, HIGH - y - high]
        facts = " ".join(map(str, [*size, *least, *room, color, *numbers[12:16], *numbers[16:20], int("True" in told)]))
        if first.setdefault((name, part), facts) != facts or state == "1":
            yield f"{name.upper()} {part} {state} {facts}\n"


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    told, measured, drawn = (unlinked.place("win32-facts.py", sys.argv[1], name) for name in ("theme.txt", "metrics.txt", "faces.json"))
    with open(told, encoding="utf-8") as theme, open(os.path.join(LAYER, "Theme", "Parts.txt"), "w", encoding="utf-8", newline="\n") as written:
        written.writelines(parts(theme))
    with open(measured, encoding="utf-8") as metrics, open(os.path.join(LAYER, "Text", "Metrics.txt.gz"), "wb") as written:
        written.write(gzip.compress(metrics.read().replace(" = ", "|").encode(), compresslevel=9, mtime=0))
    with open(drawn, encoding="utf-8") as faces, open(os.path.join(LAYER, "Text", "Faces.json.gz"), "wb") as written:
        written.write(gzip.compress(faces.read().encode(), compresslevel=9, mtime=0))


if __name__ == "__main__":
    main()
