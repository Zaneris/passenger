#!/usr/bin/env python3
"""Fails, naming each one, when a file a package carries for programs of other processors than its own is built for one
they cannot load it in: processors.py APP [HOST...], APP being a publish's folder and each HOST a debugger's host for
another processor the package took out of there, its folder's name ending in that processor's (else those in
APP/debugger, x86 and x64, that there are). The debug adapter runs in those hosts too, for a program of their processor,
and Passenger's hooks, inspectors, previewer and designer load into the person's own programs. Each of their managed
files is to be code for any processor; a native one of theirs is the package's own system's, and is passed over. The
WinUI inspector has a folder for each processor, and a host is its processor's throughout."""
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

# What each folder's managed files are loaded by, on every system and on Windows alone.
LOADED_BY = {
    "inspector": "the app inspected",
    "updatehandlers": "the program run with Hot Reload",
    "testframes": "the test program",
    "testhits": "the test program",
    "coverage/collector": "the test host",
}
ON_WINDOWS = {
    "debugger": "the debugger's host for another processor",
    "sampler": "the profiler of a 32-bit .NET Framework program",
    "wpfpreview": "the previewer of a 32-bit WPF build",
    "wpfpreview/netframework": "the previewer of a .NET Framework page",
    "inspector/netframework": "an app on .NET Framework",
    "netframework": "a 32-bit .NET Framework",
    "winformsdesigner": "the designer of a 32-bit Windows Forms build",
}
# Folders within those whose files are for one processor each.
FOR_ONE = {"debugger/x86": "x86", "debugger/x64": "x64", "netframework/x86": "x86", "inspector/winui/x64": "x64", "inspector/winui/arm64": "arm64", "inspector/winui/x86": "x86"}

MACHINES = {0x14C: "x86", 0x8664: "x64", 0xAA64: "arm64"}
ANY = "any"


def processor(path):
    """Whether a Windows program or library is managed, and the processor it is for (ANY, or its machine's); None for a
    file that is neither. Managed code for any processor is a PE for x86 whose CLR header says it is IL alone and needs
    no 32-bit process; ReadyToRun code is its machine's."""
    with open(path, "rb") as file:
        read = file.read()
    if read[:2] != b"MZ":
        return None
    pe = struct.unpack_from("<I", read, 0x3C)[0]
    if read[pe:pe + 4] != b"PE\0\0":
        return None
    machine, sections = struct.unpack_from("<HH", read, pe + 4)
    named = MACHINES.get(machine, f"machine {machine:#x}")
    size = struct.unpack_from("<H", read, pe + 20)[0]
    optional = pe + 24
    directories = optional + (96 if struct.unpack_from("<H", read, optional)[0] == 0x10B else 112)
    count = struct.unpack_from("<I", read, directories - 4)[0]
    clr = struct.unpack_from("<I", read, directories + 14 * 8)[0] if count > 14 else 0
    if clr == 0:
        return False, named
    for section in range(optional + size, optional + size + sections * 40, 40):
        length, address, raw, at = struct.unpack_from("<IIII", read, section + 8)
        if address <= clr < address + max(length, raw):
            flags = struct.unpack_from("<I", read, at + clr - address + 16)[0]
            return True, ANY if machine == 0x14C and flags & 1 and not flags & 2 else named
    return True, named


def check(folder, wanted, loader, found, outside=()):
    """Adds to found what each file under folder is wrongly built for, those under outside left out, where its managed
    files are to be for wanted (ANY, or a processor whose native files are checked too); answers how many it checked."""
    checked = 0
    for path in unlinked.files("processors.py", folder):
        if any(path.startswith(other + os.sep) for other in outside) or (built := processor(path)) is None:
            continue
        managed, named = built
        if not managed and wanted == ANY:
            continue
        checked += 1
        if named != wanted and not (managed and named == ANY):
            found.append(f"{path} is built for {named} alone, and {loader} loads it")
    return checked


def main(app, *hosts):
    below = {name: os.path.join(app, *name.split("/")) for name in (*LOADED_BY, *ON_WINDOWS, *FOR_ONE)}
    hosts = hosts or [below[name] for name in FOR_ONE if name.startswith("debugger/") and os.path.isdir(below[name])]
    found = []
    wanted = [(below[name], ANY, loader) for name, loader in (LOADED_BY | (ON_WINDOWS if hosts else {})).items()]
    if hosts:
        wanted += [(host, host[-3:], f"the debugger's {host[-3:]} host") for host in hosts]
        wanted += [(below[name], one, f"a WinUI app for {one}") for name, one in FOR_ONE.items() if name.startswith("inspector/")]
        wanted.append((below["netframework/x86"], "x86", "a 32-bit ASP.NET app"))
    checked = 0
    for folder, one, loader in wanted:
        outside = [path for name, path in below.items() if name in FOR_ONE] if one == ANY else []
        some = check(folder, one, loader, found, outside)
        if some == 0:
            found.append(f"{folder} holds no file {loader} loads, so nothing of it was checked")
        checked += some
    if found:
        sys.exit("processors: the package carries a file a program of another processor cannot load:\n" + "\n".join(found))
    print(f"processors: the {checked} files programs of other processors load are each built for them")


if __name__ == "__main__":
    if len(sys.argv) < 2 or any(host[-3:] not in ("x86", "x64") for host in sys.argv[2:]):
        sys.exit("processors: give a publish's folder, and those of the debugger's hosts taken out of there, each named for its processor (debugger-x86)")
    main(*sys.argv[1:])
