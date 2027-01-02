#!/usr/bin/env python3
"""An installed Passenger updating itself from one test build to the next by a patch, on the system this runs on, and by the
whole download where the patch can't be had (#4345): try-update.py SYSTEM OLDER OLD NEWER NEW PATCHES INTO. OLD and NEW are
the two versions' package folders (artifacts/package), PATCHES the built tools/Passenger.ReleasePatches. Each case installs
the older version as a person does, serves the newer release from this machine, starts Passenger with a window and a state
folder of its own, closes it as a person does, and judges what is installed by this script's own reading, not Passenger's.
For a machine nobody works on: it replaces a Passenger installed there. Its verdict is INTO/verdict.md, and it ends with 0
whatever it is but where it could not try at all.
"""
import hashlib
import http.server
import json
import os
import pathlib
import shutil
import subprocess
import sys
import tarfile
import threading
import time
import traceback
import zipfile

sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
ROOT = pathlib.Path(__file__).resolve().parent.parent
MAC, WINDOWS = sys.platform == "darwin", sys.platform == "win32"
RELEASES = "/Zaneris/passenger/releases"
# Velopack's own files in a package, which an install has elsewhere or not at all.
NOT_INSTALLED = ("Squirrel.exe", "sq.version")


def run(*command, **options):
    print("+", *command, flush=True)
    return subprocess.run([str(c) for c in command], check=True, **options)


def sha256(path):
    with open(path, "rb") as file:
        return hashlib.sha256(file.read()).hexdigest()


class Trial:
    """The two versions' packages, what a release carries of the newer, and the installed copy."""

    def __init__(self, system, older, old, newer, new, patches, into):
        self.system, self.older, self.newer = system, older, newer
        self.old, self.new = pathlib.Path(old).resolve(), pathlib.Path(new).resolve()
        self.patches, self.into = pathlib.Path(patches).resolve(), pathlib.Path(into).resolve()
        self.work = self.into / "work"
        self.work.mkdir(parents=True, exist_ok=True)
        self.rows, self.asked, self.served = [], [], {}
        if MAC:
            self.package = f"Passenger-macos-{system[4:]}.dmg"
            self.installed = pathlib.Path.home() / "Applications" / "Passenger.app"
            self.program = self.installed / "Contents" / "MacOS" / "Passenger"
        elif WINDOWS:
            self.package = f"PassengerIDE-{newer}-{system}-full.nupkg"
            self.installed = pathlib.Path(os.environ["LOCALAPPDATA"]) / "PassengerIDE" / "current"
            self.program = self.installed / "Passenger.exe"
        else:
            self.package = f"Passenger-{system}.tar.gz"
            self.installed = pathlib.Path.home() / ".local" / "opt" / "passenger"
            self.program = self.installed / "passenger"

    # The release, as the workflow would put it together.

    def unpacked(self, folder, version):
        """A version's package unpacked, as a patch is made between two: the app, the passenger folder, the package."""
        to = self.work / f"release-{version}"
        if MAC:
            mount = self.work / f"image-{version}"
            mount.mkdir()
            run("hdiutil", "attach", "-nobrowse", "-readonly", "-mountpoint", mount, folder / self.package)
            try:
                run("ditto", mount / "Passenger.app", to / "Passenger.app")
            finally:
                run("hdiutil", "detach", mount)
            return to / "Passenger.app"
        if WINDOWS:
            with zipfile.ZipFile(folder / self.system / "velopack" / f"PassengerIDE-{version}-{self.system}-full.nupkg") as package:
                package.extractall(to)
            return to
        with tarfile.open(folder / self.package) as archive:
            archive.extractall(to, filter="tar")
        return to / "passenger"

    def tool(self, *arguments):
        return run("dotnet", self.patches, *arguments)

    def release(self):
        """The newer release's files, its list and its patch among them, in a folder of their own."""
        older, newer = self.unpacked(self.old, self.older), self.unpacked(self.new, self.newer)
        assets = self.work / "assets"
        assets.mkdir()
        if WINDOWS:
            for name in (self.package, f"releases.{self.system}.json"):
                shutil.copy(self.new / self.system / "velopack" / name, assets)
        else:
            shutil.copy(self.new / self.package, assets)
        listed, patch = assets / f"Passenger-files-{self.system}.json", assets / f"Passenger-patch-{self.system}-from-{self.older}"
        self.tool("list", self.system, self.newer, newer, listed)
        began = time.monotonic()
        self.tool("make", self.system, self.older, older, listed, newer, patch, "4")
        made = time.monotonic() - began
        began = time.monotonic()
        self.tool("prove", self.system, self.older, older, listed, patch, self.work / "proved")
        proved = time.monotonic() - began
        self.list = {f["path"]: f for f in json.loads(listed.read_text("utf-8"))["files"]}
        self.assets, self.patch = assets, patch
        self.sizes = (f"The patch is {patch.stat().st_size / 1e6:.1f} MB, the whole package {(assets / self.package).stat().st_size / 1e6:.1f} MB. "
                      f"Made in {made:.0f} s, proved in {proved:.0f} s.")

    def serve(self, patch=None):
        """The newer release served as GitHub serves one: its own file under the latest, each file under its tag."""
        folder = self.work / "served"
        shutil.rmtree(folder, ignore_errors=True)
        shutil.copytree(self.assets, folder)
        if patch is not None:
            (folder / self.patch.name).write_bytes(patch)
        names = sorted(p.name for p in folder.iterdir())
        (folder / "SHA256SUMS").write_text("".join(f"{sha256(folder / n)}  {n}\n" for n in names), "utf-8", newline="\n")
        run(sys.executable, "-I", ROOT / "tools" / "release-file.py", self.newer, folder)
        self.served = {f"{RELEASES}/download/v{self.newer}/{p.name}": p for p in folder.iterdir()}
        self.served[f"{RELEASES}/latest/download/Passenger-release.json"] = folder / "Passenger-release.json"
        self.asked.clear()

    def listen(self):
        trial = self

        class Answer(http.server.BaseHTTPRequestHandler):
            def do_GET(self):
                trial.asked.append(self.path.rsplit("/", 1)[-1])
                file = trial.served.get(self.path)
                if file is None:
                    self.send_error(404)
                    return
                self.send_response(200)
                self.send_header("Content-Length", str(file.stat().st_size))
                self.end_headers()
                try:
                    with open(file, "rb") as body:
                        shutil.copyfileobj(body, self.wfile)
                except ConnectionError:
                    pass

            def log_message(self, *_):
                pass

        server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Answer)
        threading.Thread(target=server.serve_forever, daemon=True).start()
        self.feed = f"http://127.0.0.1:{server.server_port}/repos/Zaneris/passenger/releases"

    # The installed copy, as a person has it.

    def install(self):
        if MAC:
            shutil.rmtree(self.installed, ignore_errors=True)
            self.installed.parent.mkdir(exist_ok=True)
            run("ditto", self.work / f"release-{self.older}" / "Passenger.app", self.installed)
        elif WINDOWS:
            shutil.rmtree(self.installed.parent, ignore_errors=True)
            run(self.old / f"Passenger-windows-{self.system[4:]}.exe", "--silent")
            self.until("the installer to end", lambda: self.program.exists() and not self.running(), 120)
        else:
            # A release made ready beside the install by the case before would be taken as it is.
            for folder in (self.installed, *self.installed.parent.glob(".passenger.*")):
                shutil.rmtree(folder, ignore_errors=True)
            run("sh", self.work / f"release-{self.older}" / "passenger" / "install.sh")

    def start(self, state):
        environment = dict(os.environ, PASSENGER_SETTINGS=str(state), PASSENGER_RELEASES=self.feed)
        return subprocess.Popen([str(self.program)], env=environment, cwd=pathlib.Path.home(), stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)

    def running(self):
        """Every process running from the install."""
        if WINDOWS:
            said = subprocess.run(["powershell", "-NoProfile", "-Command", "Get-Process Passenger,Update -ErrorAction SilentlyContinue | ForEach-Object { \"$($_.Id) $($_.Path)\" }"],
                                  capture_output=True, text=True).stdout
            return [int(line.split(" ", 1)[0]) for line in said.splitlines() if str(self.installed.parent).lower() in line.lower()]
        said = subprocess.run(["ps", "-axo", "pid=,command="], capture_output=True, text=True).stdout
        return [int(line.split(None, 1)[0]) for line in said.splitlines() if str(self.installed) in line and "ps -axo" not in line]

    def close(self):
        """Passenger closed as a person closes it, by its window or its menu."""
        if MAC:
            # It ends with an error where Passenger is gone before it answered: whether it has ended is asked apart.
            subprocess.run(["osascript", "-e", 'tell application id "io.github.zaneris.passenger" to quit'])
        elif WINDOWS:
            run("powershell", "-NoProfile", "-Command", "Get-Process Passenger | Where-Object MainWindowHandle -ne 0 | ForEach-Object { [void]$_.CloseMainWindow() }")
        else:
            run("wmctrl", "-c", "Passenger")

    def log(self, state):
        file = state / "logs" / "passenger.log"
        return file.read_text("utf-8", "replace") if file.exists() else ""

    def until(self, what, met, limit):
        began = time.monotonic()
        while not met():
            if time.monotonic() - began > limit:
                raise TimeoutError(f"waited {limit} s for {what}")
            time.sleep(0.5)

    def differs(self):
        """How what is installed is other than the newer release, read by this script alone; None where it is it."""
        expected = self.list
        if WINDOWS:
            expected = {path[len("lib/app/"):]: f for path, f in expected.items() if path.startswith("lib/app/")
                        and not path.endswith("_ExecutionStub.exe") and path.rsplit("/", 1)[-1] not in NOT_INSTALLED}
        found = {p.relative_to(self.installed).as_posix(): p for p in self.installed.rglob("*") if p.is_symlink() or not p.is_dir()}
        for path in sorted(found.keys() - expected.keys()):
            if not (WINDOWS and path in NOT_INSTALLED):
                return f"{path} is none of the release's"
        for path, file in expected.items():
            if path not in found:
                return f"{path} is missing"
            if found[path].is_symlink() or sha256(found[path]) != file["sha256"]:
                return f"{path} is not the release's"
            if not WINDOWS and f"{found[path].stat().st_mode & 0o7777:o}" != file["mode"]:
                return f"{path} has another mode than the release's"
        if MAC and subprocess.run(["codesign", "--verify", "--deep", "--strict", self.installed]).returncode != 0:
            return "its signature does not hold"
        return None

    # The cases.

    def updates(self, name, patch=None, by_patch=True, change=None, interrupt=False):
        """One update from the older version installed to the newer: whether it came as it should, and what is installed then."""
        print(f"\n=== {name}", flush=True)
        state = self.work / f"state{len(self.rows)}"
        state.mkdir()
        (state / "settings.json").write_text("{}", "utf-8")
        said = []
        try:
            self.serve(patch)
            self.install()
            if change is not None:
                change()
            self.start(state)
            if interrupt:
                self.until("the patch to have come", lambda: self.patch.name in self.asked, 180)
                time.sleep(1)
                for process in self.running():
                    os.kill(process, 9)
                self.until("the Passenger killed to be gone", lambda: not self.running(), 30)
                said.append("killed while it made the release, and started again")
                self.start(state)
            whole_said = f"Passenger {self.newer} downloaded to "
            self.until("the update to be ready", lambda: "made ready at" in self.log(state) or whole_said in self.log(state), 420)
            time.sleep(3)
            log = self.log(state)
            whole = self.package in self.asked
            if by_patch == whole:
                raise AssertionError(f"the whole package was {'asked for' if whole else 'never asked for'}")
            if not by_patch and "is downloaded whole, as its patch" not in log:
                raise AssertionError("the log doesn't say why the whole package was downloaded")
            self.close()
            self.until("Passenger to have ended and installed it", lambda: not self.running() and self.differs() is None, 240)
            began = self.start(state)
            self.until("the next start to say the update was installed", lambda: f"Passenger {self.newer} was installed as the last session ended" in self.log(state), 120)
            self.close()
            self.until("the newer Passenger to end", lambda: not self.running(), 60)
            began.wait(30)
            left = [p.name for p in (state / "updates").rglob("*") if p.is_file()] if (state / "updates").exists() else []
            if left:
                raise AssertionError(f"the update left {', '.join(left[:5])}")
            said.append("by the patch alone" if by_patch else "by the whole download")
            self.rows.append((name, "held", "; ".join(said)))
        except Exception as error:
            traceback.print_exc()
            other = "nothing installed"
            try:
                other = self.differs() or "the newer release is installed all the same"
            except OSError as unread:
                other = str(unread)
            self.rows.append((name, "FAILED", f"{error}; of the install: {other}"))
            for process in self.running():
                try:
                    os.kill(process, 9)
                except OSError:
                    pass
        finally:
            (self.into / f"log{len(self.rows)}.txt").write_text(f"{name}\nasked for: {self.asked}\n\n{self.log(state)}", "utf-8")
            self.picture(len(self.rows))

    def picture(self, number):
        """What the screen shows, where the system has a way to say."""
        if MAC:
            subprocess.run(["screencapture", "-x", str(self.into / f"screen{number}.png")])

    def verdict(self):
        held = all(result == "held" for _, result, _ in self.rows) and bool(self.rows)
        lines = [f"## Updating {self.older} to {self.newer} on {self.system}: {'every case held' if held else 'NOT every case held'}", "", self.sizes, "",
                 "| Case | Result | What happened |", "|---|---|---|"]
        lines += [f"| {name} | {result} | {said.replace('|', '/')} |" for name, result, said in self.rows]
        (self.into / "verdict.md").write_text("\n".join(lines) + "\n", "utf-8")
        print("\n".join(lines), flush=True)


def main():
    if len(sys.argv) != 8:
        sys.exit(__doc__)
    trial = Trial(*sys.argv[1:])
    trial.release()
    trial.listen()
    bad = bytearray(trial.patch.read_bytes())
    bad[len(bad) * 2 // 3] ^= 1
    trial.updates("An update by its patch")
    trial.updates("A patch with one byte wrong", patch=bytes(bad), by_patch=False)
    trial.updates("A patch cut short", patch=bytes(bad[:len(bad) // 2]), by_patch=False)
    trial.updates("Passenger killed while it makes the release", interrupt=True)
    if not MAC:
        # On a Mac a changed file breaks the app's own signature, and the system refuses to start it.
        file = trial.installed / ("Passenger.Vcs.dll" if WINDOWS else "app/Passenger.Vcs.dll")
        trial.updates("An installed file that is not as released", by_patch=False, change=lambda: file.write_bytes(file.read_bytes() + b"\0"))
    trial.verdict()


if __name__ == "__main__":
    main()
