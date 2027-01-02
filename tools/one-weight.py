#!/usr/bin/env python3
"""one-weight.py FONT.ttf OUT.ttf: a variable TrueType font as its default weight alone.

What says how its outlines change with the weight goes (fvar, gvar, avar, cvar, HVAR, VVAR, MVAR, STAT), all else stays
byte for byte: Noto Emoji is half as large so, and Passenger.Win32 draws it at one weight.
"""
import struct
import sys

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")

VARIES = {b"fvar", b"gvar", b"avar", b"cvar", b"HVAR", b"VVAR", b"MVAR", b"STAT"}
WHOLE = 0xB1B0AFBA


def total(data):
    data += b"\0" * (-len(data) % 4)
    return sum(struct.unpack(">%dI" % (len(data) // 4), data)) & 0xFFFFFFFF


def one_weight(font):
    count = struct.unpack(">H", font[4:6])[0]
    entries = [struct.unpack(">4sIII", font[12 + 16 * i:28 + 16 * i]) for i in range(count)]
    tables = {tag: font[at:at + length] for tag, _, at, length in entries if tag not in VARIES}
    # The font's own sum is reckoned with this field empty.
    tables[b"head"] = tables[b"head"][:8] + bytes(4) + tables[b"head"][12:]
    power = len(tables).bit_length() - 1
    header = font[:4] + struct.pack(">HHHH", len(tables), 16 << power, power, 16 * len(tables) - (16 << power))
    at = 12 + 16 * len(tables)
    directory = body = b""
    for tag in sorted(tables):
        directory += struct.pack(">4sIII", tag, total(tables[tag]), at + len(body), len(tables[tag]))
        body += tables[tag] + b"\0" * (-len(tables[tag]) % 4)
    made = bytearray(header + directory + body)
    head = at + sum((len(tables[tag]) + 3) // 4 * 4 for tag in sorted(tables) if tag < b"head")
    made[head + 8:head + 12] = struct.pack(">I", (WHOLE - total(bytes(made))) & 0xFFFFFFFF)
    return bytes(made)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    with open(sys.argv[1], "rb") as font:
        made = one_weight(font.read())
    with open(sys.argv[2], "wb") as out:
        out.write(made)
    print(f"{sys.argv[2]}: {len(made)} bytes")
