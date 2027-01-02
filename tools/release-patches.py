#!/usr/bin/env python3
"""A release's list of files and its patches from earlier releases, for one system (docs/updates.md): release-patches.py
SYSTEM VERSION ASSETS INTO TOOL [FROM...]. ASSETS holds the release's own package, INTO gets Passenger-files-SYSTEM.json and a
Passenger-patch-SYSTEM-from-X for each earlier release chosen (earlier()), TOOL is the built tools/Passenger.ReleasePatches,
and FROM names more versions, for a dry run to measure. Each earlier package comes from the release page, held to that
release's SHA256SUMS and list; each patch is proved by making the release of it before it is kept. One that can't be made or
is past half the whole is left out and said, in the run's summary too, and only a release that can't be listed ends this
with 1: Passenger downloads the whole where there is no patch. A Mac's are made on a Mac, whose signatures lie in attributes.
"""
import concurrent.futures
import hashlib
import importlib.util
import os
import pathlib
import shutil
import subprocess
import sys
import tarfile
import tempfile
import time
import zipfile

sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
_spec = importlib.util.spec_from_file_location("release_file", os.path.join(os.path.dirname(os.path.abspath(__file__)), "release-file.py"))
release_file = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = release_file
_spec.loader.exec_module(release_file)
REPOSITORY = "Zaneris/passenger"
# The first release whose Passenger takes a patch: one from before it would only ever download the whole.
FIRST = "1.0.0-preview.4"
# How many earlier stable releases a stable one has patches from, and how many previews any has.
STABLE, PREVIEWS = 5, 2
AT_ONCE = 2


def package_of(system, version):
    """The name of a system's package, which an update downloads whole."""
    kind, processor = system.split("-")
    return {"osx": f"Passenger-macos-{processor}.dmg", "win": f"PassengerIDE-{version}-{system}-full.nupkg", "linux": f"Passenger-{system}.tar.gz"}[kind]


def earlier(version, published):
    """The releases a version gets a patch from, of those published: a stable one the last five stable ones, a preview the
    last stable one, and each the last two previews since the newest stable one, to which those before it were updated."""
    order = release_file.order
    below = sorted((v for v in published if release_file.VERSION.match(v) and order(FIRST) <= order(v) < order(version)), key=order, reverse=True)
    stable = [v for v in below if "-" not in v]
    previews = [v for v in below if "-" in v and (not stable or order(v) > order(stable[0]))]
    return stable[:1 if "-" in version else STABLE] + previews[:PREVIEWS]


def run(*command, **options):
    return subprocess.run([str(c) for c in command], check=True, text=True, **options)


def unpacked(package, to):
    """A package unpacked in the new folder to, as an install has it and a patch is made between two: the app, the passenger
    folder, or the whole of Velopack's package."""
    if package.suffix == ".dmg":
        mount = pathlib.Path(tempfile.mkdtemp(prefix="passenger-image-"))
        run("hdiutil", "attach", "-quiet", "-nobrowse", "-readonly", "-mountpoint", mount, package)
        try:
            run("ditto", mount / "Passenger.app", to / "Passenger.app")
        finally:
            # A scanner may hold the image a moment.
            for left in range(9, -1, -1):
                if subprocess.run(["hdiutil", "detach", "-quiet", str(mount)] + ([] if left else ["-force"])).returncode == 0:
                    mount.rmdir()
                    break
                time.sleep(2)
        return to / "Passenger.app"
    if package.suffix == ".nupkg":
        with zipfile.ZipFile(package) as entries:
            entries.extractall(to)
        return to
    with tarfile.open(package) as archive:
        archive.extractall(to, filter="tar")
    return to / "passenger"


def sha256(path):
    with open(path, "rb") as file:
        return hashlib.sha256(file.read()).hexdigest()


def downloaded(version, names, folder):
    """Files of an earlier release from its page, those of the names it has, each held to its SHA256SUMS."""
    patterns = [part for name in ("SHA256SUMS", *names) for part in ("--pattern", name)]
    for left in (2, 1, 0):
        try:
            run("gh", "release", "download", f"v{version}", "--repo", REPOSITORY, *patterns, "--dir", folder, "--clobber", capture_output=True)
            break
        except subprocess.CalledProcessError:
            if not left:
                raise
            time.sleep(20)
    lines = [line.split(maxsplit=1) for line in (folder / "SHA256SUMS").read_text("utf-8").splitlines() if line.strip()]
    sums = {name.lstrip("*"): given for given, name in lines}
    for name in names:
        if name in sums and sums[name] != sha256(folder / name):
            raise ValueError(f"v{version}'s {name} is not what its SHA256SUMS says")
    return [folder / name if name in sums else None for name in names]


def made(system, version, listed, newer, whole, into, tool, work):
    """The patch from one earlier version, as a row of the summary, and what to warn of where there is none."""
    began = time.monotonic()
    patch, folder = into / f"Passenger-patch-{system}-from-{version}", work / version
    try:
        folder.mkdir()
        package, was = downloaded(version, [package_of(system, version), f"Passenger-files-{system}.json"], folder)
        if package is None:
            raise ValueError(f"v{version} carries no {package_of(system, version)}")
        older = unpacked(package, folder / "release")
        package.unlink()
        if was is not None:
            run("dotnet", tool, "check", system, was, older, capture_output=True)
        start = time.monotonic()
        run("dotnet", tool, "make", system, version, older, listed, newer, patch, AT_ONCE, capture_output=True)
        making = time.monotonic() - start
        run("dotnet", tool, "prove", system, version, older, listed, patch, folder / "proved", capture_output=True)
        size = patch.stat().st_size
        if size * 2 > whole:
            raise ValueError(f"it is {size / 1e6:.1f} MB, more than half the whole")
        return f"| {version} | {size / 1e6:.1f} MB | {making:.0f} s, {time.monotonic() - began:.0f} s with its download and proof |", None
    except Exception as error:  # Said in the summary: the release goes out without this patch.
        why = (getattr(error, "stderr", None) or str(error)).strip().replace("\n", " ").replace("|", "/")[:400]
        patch.unlink(missing_ok=True)
        return f"| {version} | none | {why} |", f"No {system} patch from {version}: {why}"
    finally:
        shutil.rmtree(folder, ignore_errors=True)


def main():
    if len(sys.argv) < 6:
        sys.exit(__doc__)
    system, version = sys.argv[1:3]
    assets, into, tool = (pathlib.Path(a).resolve() for a in sys.argv[3:6])
    if any(not release_file.VERSION.match(v) for v in [version, *sys.argv[6:]]):
        sys.exit(f"release-patches.py: {' '.join([version, *sys.argv[6:]])}: not each a release's version")
    into.mkdir(parents=True, exist_ok=True)
    work = pathlib.Path(tempfile.mkdtemp(prefix="passenger-patches-"))
    try:
        package = assets / package_of(system, version)
        whole = package.stat().st_size
        newer = unpacked(package, work / "newer")
        listed = into / f"Passenger-files-{system}.json"
        run("dotnet", tool, "list", system, version, newer, listed)
        tags = run("gh", "api", "--paginate", f"repos/{REPOSITORY}/releases", "--jq", ".[] | select(.draft | not) | .tag_name", capture_output=True).stdout.split()
        chosen = list(dict.fromkeys(earlier(version, [t[1:] for t in tags if t.startswith("v")]) + sys.argv[6:]))
        with concurrent.futures.ThreadPoolExecutor(AT_ONCE) as pool:
            rows = list(pool.map(lambda v: made(system, v, listed, newer, whole, into, tool, work), chosen))
    finally:
        shutil.rmtree(work, ignore_errors=True)
    lacking = [warning for _, warning in rows if warning]
    summary = [f"### {system}: {len(rows) - len(lacking)} of {len(rows)} patches made" if rows else f"### {system}: its files listed; no earlier release takes a patch", "",
               f"The whole is {whole / 1e6:.1f} MB.", ""]
    summary += ["| From | Patch | Made in, or why there is none |", "|---|---|---|", *(row for row, _ in rows), ""] if rows else []
    print("\n".join(summary), flush=True)
    for warning in lacking:
        print(f"::warning title=A patch left out::{warning}", flush=True)
    if os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as file:
            file.write("\n".join(summary) + "\n")


if __name__ == "__main__":
    main()
