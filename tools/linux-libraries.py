#!/usr/bin/env python3
"""Holds a Linux package to its list of the libraries Passenger takes from the system (tools/linux/libraries, which the
archive carries as passenger/libraries): linux-libraries.py PASSENGER [FOLDER...], PASSENGER an unpacked archive's
passenger/ folder and each FOLDER more of what a release ships apart (DuckDB's engine). It fails, naming each, where an
ELF file links a library (its NEEDED entries) that the package does not carry, glibc does not give and the list leaves
out; where the list says a library is linked that no file links; and where the file the list says loads a library by
name is not in the package or never names it. read() gives the list to the other tools reading it."""
import collections
import importlib.util
import os
import struct
import sys

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")

_spec = importlib.util.spec_from_file_location("unlinked", os.path.join(os.path.dirname(os.path.abspath(__file__)), "unlinked.py"))
unlinked = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = unlinked
_spec.loader.exec_module(unlinked)

TOOL = "linux-libraries.py"
LIST = "libraries"
LINKED = "linked"
NEVER = "-"
# What glibc gives every Linux Passenger runs on, its loader included.
GLIBC = {"libc.so.6", "libm.so.6", "libmvec.so.1", "libdl.so.2", "libpthread.so.0", "librt.so.1", "libutil.so.1",
         "libresolv.so.2", "libanl.so.1", "ld-linux-x86-64.so.2", "ld-linux-aarch64.so.1"}
# Loaded on an Android device by the app debugged there, never on this system.
ELSEWHERE = "app/debugger/relay/"

Library = collections.namedtuple("Library", "name package how reason line")


def read(path):
    """The list's libraries in its order, each with its nixpkgs package (NEVER for one Passenger never loads), how it is
    loaded (LINKED, or the package's file loading it by name, its path below passenger/) and the reason a NEVER gives."""
    libraries = []
    with open(path, encoding="utf-8") as file:
        for number, line in enumerate(file, 1):
            fields = line.split("#", 1)[0].split(None, 3)
            if not fields:
                continue
            if len(fields) < 3 or (fields[1] == NEVER and len(fields) < 4):
                sys.exit(f"{TOOL}: {path}:{number} gives no library, package and how it is loaded"
                         + (", nor why it is never loaded" if len(fields) == 3 else ""))
            libraries.append(Library(fields[0], fields[1], fields[2], fields[3] if len(fields) > 3 else "", number))
    return libraries


def needed(path):
    """The libraries an ELF file links, its NEEDED entries in order; None for a file that is no ELF file."""
    with open(path, "rb") as file:
        if file.read(4) != b"\x7fELF":
            return None
        data = b"\x7fELF" + file.read()
    wide = data[4] == 2
    order = "<" if data[5] == 1 else ">"
    phoff, = struct.unpack_from(order + ("Q" if wide else "I"), data, 32 if wide else 28)
    size, count = struct.unpack_from(order + "HH", data, 54 if wide else 42)
    loads, dynamic = [], None
    for at in range(phoff, phoff + size * count, size):
        if wide:
            kind, _, offset, address, _, length, _, _ = struct.unpack_from(order + "IIQQQQQQ", data, at)
        else:
            kind, offset, address, _, length, _, _, _ = struct.unpack_from(order + "IIIIIIII", data, at)
        if kind == 1:
            loads.append((address, offset, length))
        elif kind == 2:
            dynamic = (offset, length)
    if dynamic is None:
        return []
    entry = order + ("qQ" if wide else "iI")
    tags = []
    for at in range(dynamic[0], dynamic[0] + dynamic[1], struct.calcsize(entry)):
        tag, value = struct.unpack_from(entry, data, at)
        if tag == 0:
            break
        tags.append((tag, value))
    strings = next(value for tag, value in tags if tag == 5)
    base = next(offset + strings - address for address, offset, length in loads if address <= strings < address + length)
    names = []
    for tag, value in tags:
        if tag == 1:
            start = base + value
            names.append(data[start:data.index(b"\0", start)].decode("utf-8"))
    return names


def names(path, library):
    """Whether a file names a library, in UTF-8 as a native file or an assembly's references do, or in UTF-16 as an
    assembly's own strings do."""
    with open(path, "rb") as file:
        data = file.read()
    return library.encode("utf-8") in data or library.encode("utf-16-le") in data


def main(passenger, *more):
    given = unlinked.place(TOOL, passenger, LIST)
    if not os.path.isfile(given):
        sys.exit(f"{TOOL}: {passenger} carries no {LIST}, the list install.sh reads on NixOS")
    listed = {}
    for library in read(given):
        listed.setdefault(library.name, library)
    shipped = {}
    for folder in (passenger, *more):
        for path in unlinked.files(TOOL, folder):
            shipped[os.path.relpath(path, folder).replace(os.sep, "/") if folder == passenger else path] = path
    carried = {os.path.basename(path) for path in shipped.values()}
    found, linked, elves = [], set(), 0
    for part, path in shipped.items():
        if part.startswith(ELSEWHERE) or (links := needed(path)) is None:
            continue
        elves += 1
        for name in links:
            if name in GLIBC or name in carried:
                continue
            linked.add(name)
            library = listed.get(name)
            if library is None:
                found.append(f"{part} links {name}, which the package does not carry and {LIST} does not list")
            elif library.how != LINKED:
                found.append(f"{part} links {name}, which {LIST}:{library.line} says {library.how} loads by name")
    for library in listed.values():
        if library.how == LINKED:
            if library.name not in linked:
                found.append(f"{LIST}:{library.line} says {library.name} is linked, and no file of the package links it")
        elif library.how not in shipped:
            found.append(f"{LIST}:{library.line} says {library.how} loads {library.name}, and the package has no {library.how}")
        elif not names(shipped[library.how], library.name):
            found.append(f"{LIST}:{library.line} says {library.how} loads {library.name}, which it never names")
    if elves == 0:
        found.append(f"{passenger} holds no ELF file, so nothing was checked")
    if found:
        sys.exit(f"{TOOL}: the package and its list of the system's libraries ({LIST}) differ:\n" + "\n".join(found))
    print(f"{TOOL}: the {elves} ELF files link only what the package carries, glibc gives or {LIST} lists, and each of its "
          f"{len(listed)} libraries is linked or named as it says")


if __name__ == "__main__":
    if len(sys.argv) < 2:
        sys.exit(f"{TOOL}: give an unpacked archive's passenger folder, and any folder more the release ships apart")
    main(*sys.argv[1:])
