#!/usr/bin/env python3
"""Looks into a finished Passenger.WindowsForms package before anybody has it, as nuget.org replaces none: fails, naming each,
where a file holds a path of the machine that packed it, a name or a mail address of who did, or a system's native entries, a .NET's
Windows Forms or the notices are missing. LICENSE's copyright line stands in the notices, and nowhere else.

    check-forms-package.py PACKAGE [--systems osx-arm64,osx-x64] [--working-build]

--working-build: packed of an everyday build, whose own assemblies and symbols say where they were compiled; all else is held.
"""
import argparse
import os
import re
import subprocess
import sys
import zipfile

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")

SYSTEMS = "osx-arm64,osx-x64,linux-x64,linux-arm64"

# Others' own files, which name the machines their makers built them on.
OTHERS = ("tools/runtimes/osx/", "tools/layer/Avalonia", "tools/layer/MicroCom", "tools/layer/SkiaSharp", "tools/layer/HarfBuzzSharp", "tools/layer/Tmds", "tools/sqlite/")


def own_paths():
    """What a path of this machine's begins with: the repository's folder and the account's home."""
    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    return {path for path in (root, os.path.realpath(root), os.path.expanduser("~"), "/private/tmp/", "/Users/", "/home/") if len(path) > 1}


def license_line():
    with open(os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "LICENSE"), encoding="utf-8") as text:
        return next(line.strip() for line in text if line.startswith("Copyright"))


def own_names():
    """The names of who packs: LICENSE's, git's and the account's, each as a whole word, and the family name of the last alone."""
    names = {re.sub(r"^Copyright \(c\) \d+ ", "", license_line())}
    for asked in ("user.name", "user.email"):
        told = subprocess.run(["git", "config", asked], capture_output=True, text=True, encoding="utf-8", cwd=os.path.dirname(os.path.abspath(__file__)))
        names.add(told.stdout.strip())
    try:
        import pwd
        names.add(pwd.getpwuid(os.getuid()).pw_gecos.split(",")[0].strip())
    except (ImportError, KeyError):
        pass
    names |= {name.split()[-1] for name in names if " " in name and len(name.split()[-1]) > 4}
    # Whose repository it is stands in its address, and is the package's author.
    return {name for name in names if len(name) > 2 and name.lower() not in ("zaneris", "root", "runner")}


def is_ours(name):
    """Whether a file is written here, where no mail address has a place; others' notices and libraries name their makers'."""
    return name != "THIRD-PARTY-NOTICES.txt" and (name.rsplit("/", 1)[-1].startswith(("Passenger.", "libpassenger")) or name.endswith((".nuspec", ".md", ".json", ".txt", ".psmdcp")))


def holds(pattern, held):
    """Whether bytes hold a pattern of ASCII, as UTF-8 or as UTF-16, which an assembly has its strings in."""
    return re.search(pattern, held) or any(re.search(pattern, held[start::2]) for start in (0, 1) if b"\0" in held)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("package")
    parser.add_argument("--systems", default=SYSTEMS)
    parser.add_argument("--working-build", action="store_true")
    given = parser.parse_args()
    who = [re.compile(rb"(?<![A-Za-z])" + re.escape(name.encode()) + rb"(?![A-Za-z])") for name in own_names()]
    mail = re.compile(rb"[A-Za-z0-9][A-Za-z0-9._%+-]*@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*\.(com|net|org|dev|io|ca|me)(?![A-Za-z0-9])")
    problems = []
    with zipfile.ZipFile(given.package) as package:
        names = package.namelist()
        for name in names:
            held = package.read(name)
            if name == "THIRD-PARTY-NOTICES.txt":
                if held.count(license_line().encode()) != 1:
                    problems.append("its notices have not LICENSE's copyright line, once")
                held = held.replace(license_line().encode(), b"", 1)
            if any(holds(each, held) for each in who):
                problems.append(f"{name} holds a name of who packed it")
            if is_ours(name) and holds(mail, held):
                problems.append(f"{name} holds a mail address")
            if given.working_build and name.rsplit("/", 1)[-1].startswith(("Passenger.", "System.")) and name.endswith((".dll", ".pdb")):
                continue
            for path in own_paths():
                theirs = path in ("/Users/", "/home/") and name.startswith(OTHERS)
                if not theirs and (path.encode() in held or path.encode("utf-16-le") in held):
                    problems.append(f"{name} holds {path}")
        for system in given.systems.split(","):
            library = "libpassenger_win32." + ("dylib" if system.startswith("osx") else "so")
            if f"tools/runtimes/{system}/native/{library}" not in names:
                problems.append(f"it has no entries for {system}")
        if not any(name.endswith("/winforms/System.Windows.Forms.dll") for name in names):
            problems.append("it has no Windows Forms")
        if "THIRD-PARTY-NOTICES.txt" not in names:
            problems.append("it has no notices")
    for problem in sorted(set(problems)):
        print(f"check-forms-package: {problem}", file=sys.stderr)
    if problems:
        sys.exit(1)
    print(f"{os.path.basename(given.package)}: {len(names)} files, none with a path of the machine that packed it, for {given.systems}")


if __name__ == "__main__":
    main()
