#!/usr/bin/env python3
"""The .NET SDK the repository's global.json names, printed: the one place it is read for the SDK every workflow
installs exactly (.github/actions/dotnet), whatever newer one a servicing release brought. Given an installation's
folder, every SDK there newer than it is taken out, so that a folder with this global.json and one with none both build
with it on a runner whose image carries a newer one; a person's own machine rolls forward as global.json lets it.

python3 -I tools/dotnet-sdk.py [--newest FOLDER]
"""
import json
import os
import re
import shutil
import sys

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GLOBAL_JSON = os.path.join(ROOT, "global.json")
# A whole SDK version, a release's (11.0.101) or a preview's (11.0.100-rc.2.25502.107), as a folder under sdk/ is named.
VERSION = re.compile(r"^(\d+)\.(\d+)\.(\d{3,})(?:-([0-9A-Za-z.-]+))?$")


def named():
    """global.json's sdk.version, which must be whole: setup-dotnet installs it as written."""
    try:
        with open(GLOBAL_JSON, encoding="utf-8-sig") as file:
            sdk = json.load(file).get("sdk")
    except (OSError, ValueError) as unread:
        sys.exit(f"dotnet-sdk: {GLOBAL_JSON} could not be read: {unread}")
    version = sdk.get("version") if isinstance(sdk, dict) else None
    if not isinstance(version, str) or not VERSION.match(version):
        sys.exit(f"dotnet-sdk: {GLOBAL_JSON} names {version!r} as its SDK, not a whole version (11.0.101) a workflow can install")
    return version


def order(version):
    """A version's place among SDKs: by its numbers, a release after its previews, previews by their parts as SemVer."""
    major, minor, patch, preview = VERSION.match(version).groups()
    parts = () if preview is None else tuple((0, int(p), "") if p.isdigit() else (1, 0, p) for p in preview.split("."))
    return int(major), int(minor), int(patch), preview is None, parts


def newest(folder, version):
    """Takes out of the installation in `folder` every SDK newer than `version`, which it must hold, saying each."""
    sdks = os.path.join(folder, "sdk")
    if not os.path.isfile(os.path.join(sdks, version, "dotnet.dll")):
        sys.exit(f"dotnet-sdk: {folder} holds no SDK {version}, which global.json names")
    for name in sorted((n for n in os.listdir(sdks) if VERSION.match(n) and order(n) > order(version)), key=order):
        print(f"Taking out SDK {name}, newer than {version}, which global.json names")
        try:
            shutil.rmtree(os.path.join(sdks, name))
        except OSError as kept:
            sys.exit(f"dotnet-sdk: SDK {name} could not be taken out of {folder}: {kept}")


def main():
    arguments = sys.argv[1:]
    if arguments and not (len(arguments) == 2 and arguments[0] == "--newest"):
        sys.exit("usage: dotnet-sdk.py [--newest FOLDER]")
    version = named()
    if arguments:
        newest(arguments[1], version)
    else:
        print(version)


if __name__ == "__main__":
    main()
