#!/usr/bin/env python3
"""Writes the names each of Windows' own libraries gives, from the libraries of the Windows it runs on, as the lists the package's import
libraries are made of: a program linked by them asks Windows for what it calls by its name.

    exports.py OUT [--but NEWER OLDER]

OUT gets one .def a library. --but leaves out what the lists in NEWER have beyond those in OLDER: what an older Windows doesn't know.
"""
import argparse
import os
import struct
import sys

sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")

# What .NET's own libraries call, then what the native code an app brings commonly does.
LIBRARIES = """kernel32 advapi32 bcrypt crypt32 iphlpapi mswsock ncrypt normaliz ntdll ole32 oleaut32 secur32 user32 version ws2_32 ucrtbase
avrt cfgmgr32 comctl32 comdlg32 credui d2d1 d3d11 d3d12 d3d9 d3dcompiler_47 dbghelp dcomp dinput8 dnsapi dsound dwmapi dwrite dxgi gdi32 gdiplus
hid imm32 magnification mf mfplat mfreadwrite mpr msimg32 netapi32 opengl32 pdh powrprof propsys psapi rpcrt4 setupapi
shell32 shlwapi urlmon userenv usp10 uxtheme wevtapi windowscodecs winhttp wininet winmm winspool.drv wintrust winusb wlanapi wtsapi32
xinput1_4""".split()

# Named by the library of Windows' tools, and in a set of DLLs that stands for whichever holds it.
SETS = {"Synchronization": ("api-ms-win-core-synch-l1-2-0.dll", ["WaitOnAddress", "WakeByAddressAll", "WakeByAddressSingle"])}


# The C runtime is asked for by the sets of DLLs that Microsoft's own library names it by, which any Windows that runs a program of Microsoft's
# linker has. The set called private is no promise to anybody.
RUNTIME = "api-ms-win-crt-"

# In the start-up code (src/lib.rs), as in Microsoft's C++ runtime: no Windows promises them, and Nano Server's kernel32 has no __chkstk.
OURS = {"__chkstk", "_fltused", "_purecall"}

# The handlers of exceptions that Windows' own code has, which kernel32 and the C runtime only hand on, and not on every Windows.
HANDLERS = {"__C_specific_handler", "__misaligned_access", "_local_unwind"}

# The handler of C++'s exceptions that Windows 1809 lacks: named, a program would link and not start there.
TOO_NEW = {"__CxxFrameHandler4"}


def settled(lists):
    """Each library's names, those that several of them have left to the one that promises them."""
    sets = {name for library, names in lists.items() if library.startswith(RUNTIME) for name in names}
    runtime = sets | lists.get("ucrtbase", set())
    without = {"ntdll": runtime - HANDLERS, "kernel32": runtime | HANDLERS, "ucrtbase": sets | HANDLERS | TOO_NEW}
    return {library: set(names) - OURS - without.get(library, set()) for library, names in lists.items()}


def exported(path):
    with open(path, "rb") as read:
        held = read.read()
    header = struct.unpack_from("<I", held, 0x3C)[0]
    sections, optional = struct.unpack_from("<H", held, header + 6)[0], struct.unpack_from("<H", held, header + 20)[0]
    table = [struct.unpack_from("<IIII", held, header + 24 + optional + 40 * i + 8) for i in range(sections)]

    def at(place):
        return next(place - start + raw for size, start, length, raw in table if start <= place < start + max(size, length))

    directory = struct.unpack_from("<I", held, header + 24 + 112)[0]
    if directory == 0:
        return []
    count, names = struct.unpack_from("<I", held, at(directory) + 24)[0], at(struct.unpack_from("<I", held, at(directory) + 32)[0])
    found = []
    for i in range(count):
        start = at(struct.unpack_from("<I", held, names + 4 * i)[0])
        found.append(held[start:held.index(b"\0", start)].decode("ascii", "replace"))
    return found


def listed(folder):
    return {file: set(open(os.path.join(folder, file), encoding="ascii").read().split("EXPORTS\n", 1)[1].split()) for file in os.listdir(folder) if file.endswith(".def")}


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("out")
    parser.add_argument("--but", nargs=2, metavar=("NEWER", "OLDER"))
    asked = parser.parse_args()
    if sys.platform != "win32":
        sys.exit("Windows' own libraries are read on Windows")
    newer, older = (listed(folder) for folder in asked.but) if asked.but else ({}, {})
    os.makedirs(asked.out, exist_ok=True)
    system, total = os.path.join(os.environ["SystemRoot"], "System32"), 0
    of = {}
    for library in dict.fromkeys(LIBRARIES):
        dll = library if "." in library else library + ".dll"
        if os.path.exists(os.path.join(system, dll)):
            of[library.split(".")[0]] = (dll, exported(os.path.join(system, dll)))
        else:
            print(f"{dll} is not in this Windows")
    for file in sorted(os.listdir(os.path.join(system, "downlevel"))):
        if file.startswith(RUNTIME) and "-private-" not in file:
            of[file.removesuffix(".dll")] = (file, exported(os.path.join(system, "downlevel", file)))
    of.update(SETS)
    for name, names in settled({name: set(names) for name, (_, names) in of.items()}).items():
        file, dll = name + ".def", of[name][0]
        # C++'s own names, which no import library of Microsoft's has, go with what an older Windows lacks.
        kept = sorted(n for n in names - (newer.get(file, set()) - older.get(file, set())) if not n.startswith("?") and " " not in n)
        if kept:
            with open(os.path.join(asked.out, file), "w", encoding="ascii", newline="\n") as write:
                write.write(f"LIBRARY {dll}\nEXPORTS\n" + "".join(n + "\n" for n in kept))
            total += len(kept)
    print(f"{total} names of {len(of)} libraries")


if __name__ == "__main__":
    main()
