#!/usr/bin/env python3
"""Writes src/Passenger.Terminal/CursiveJoining.cs from the Unicode Character Database's ArabicShaping.txt.

Each code point the file lists keeps its Joining_Type, as the file's own letter (R, L, D, C, U, T); one it leaves out is
Transparent or non-joining by its General_Category, which the reader asks of .NET, so VERSION is the Unicode version
.NET's CharUnicodeInfo knows, as tools/unicode-widths.py's is. Of the joining groups it keeps those a kashida's place is
decided by: Lam and Alef, which join as one ligature, Heh and Heh Goal, which end the name of God's, and Seen with Sad,
after which a kashida goes first. The file is fetched once into artifacts/unicode/<version>/. THIRD_PARTY_NOTICES.md
carries the Unicode licence.
"""
import importlib.util
import os
import sys

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
_spec = importlib.util.spec_from_file_location("unicode", os.path.join(os.path.dirname(os.path.abspath(__file__)), "unicode.py"))
unicode = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = unicode
_spec.loader.exec_module(unicode)

VERSION = "16.0.0"
FILES = {"ArabicShaping.txt": f"https://www.unicode.org/Public/{VERSION}/ucd/ArabicShaping.txt"}
GROUPS = {"Lams": {"LAM"}, "Alefs": {"ALEF"}, "Hehs": {"HEH", "HEH GOAL"}, "Seens": {"SEEN", "SAD"}}


def table(runs):
    """Rows of each run's first and last code point, twelve numbers a row."""
    numbers = [f"0x{point:X}" for run in runs for point in run[:2]]
    return [f"        {', '.join(numbers[i:i + 12])}," for i in range(0, len(numbers), 12)]


def main():
    types = {}
    groups = {name: {} for name in GROUPS}
    for fields in unicode.rows(unicode.fetch(FILES, "ArabicShaping.txt", unicode.cache(VERSION))):
        point = int(fields[0], 16)
        types[point] = fields[2]
        for name, members in GROUPS.items():
            if fields[3] in members:
                groups[name][point] = 1
    runs = unicode.ranges(types)
    letters = "".join(run[2] for run in runs)
    lines = [
        f"// Written by tools/unicode-joining.py from the Unicode Character Database {VERSION} (ArabicShaping.txt, under the",
        "// Unicode License v3; see THIRD_PARTY_NOTICES.md). Run it again rather than edit this.",
        "namespace Passenger.Terminal;",
        "",
        "/// <summary>How the letters of the cursive scripts join their neighbours (Joining_Type), and the joining groups a",
        "/// kashida's place is decided by.</summary>",
        "public static partial class CursiveJoining",
        "{",
        "    /// <summary>The first and last code point of each range the file lists, in order.</summary>",
        "    private static ReadOnlySpan<int> Ranges =>",
        "    [",
        *table(runs),
        "    ];",
        "",
        "    /// <summary>Each range's joining type, by the file's letter for it.</summary>",
        "    private static ReadOnlySpan<byte> Types =>",
        *[f"        {'+ ' if i else ''}\"{letters[i:i + 100]}\"u8{';' if i + 100 >= len(letters) else ''}" for i in range(0, len(letters), 100)],
    ]
    said = {"Lams": "the group Lam", "Alefs": "the group Alef", "Hehs": "the groups Heh and Heh Goal", "Seens": "the groups Seen and Sad"}
    for name in GROUPS:
        lines += [
            "",
            f"    /// <summary>The first and last code point of each range of {said[name]}, in order.</summary>",
            f"    private static ReadOnlySpan<int> {name} =>",
            "    [",
            *table(unicode.ranges(groups[name])),
            "    ];",
        ]
    lines.append("}")
    target = os.path.join(unicode.ROOT, "src", "Passenger.Terminal", "CursiveJoining.cs")
    with open(target, "w", encoding="utf-8", newline="\n") as out:
        out.write("\n".join(lines) + "\n")
    print(f"unicode-joining: {len(runs)} ranges written to {os.path.relpath(target, unicode.ROOT)}")


if __name__ == "__main__":
    main()
