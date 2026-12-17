#!/usr/bin/env python3
"""Windows Forms' own facts captured for its designer of stand-ins (src/Passenger.FormStandIns/Facts/), on Windows alone.

Builds Passenger's Windows Forms designer and runs its --capture on each major .NET named (each the newest Windows Desktop
runtime of that major the dotnet on the PATH has, or the dotnet a MAJOR=DOTNET argument names), writing
WinForms.<major>.json.gz, and on the newest major named measures how GDI lays out text (--capture-text), the system's and
the same for every major, writing Text.json.gz. The stand-ins take the newest capture at or below a project's major, else
the oldest.

Usage: just winforms-data MAJOR[=DOTNET]...   (for example: just winforms-data 8=C:/Users/me/dotnet8/dotnet.exe 10 11)
"""
import gzip
import json
import os
import subprocess
import sys
import tempfile

sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PROJECT = os.path.join(ROOT, "src", "Passenger.WinFormsDesigner", "Passenger.WinFormsDesigner.csproj")
DESIGNER = os.path.join(ROOT, "artifacts", "bin", "Passenger.WinFormsDesigner", "debug", "Passenger.WinFormsDesigner.dll")
FACTS = os.path.join(ROOT, "src", "Passenger.FormStandIns", "Facts")


def newest(dotnet, major):
    """The newest Windows Desktop runtime of a major the dotnet has, as `dotnet --list-runtimes` names it."""
    listed = subprocess.run([dotnet, "--list-runtimes"], capture_output=True, text=True, check=True).stdout.splitlines()
    versions = [line.split()[1] for line in listed if line.startswith("Microsoft.WindowsDesktop.App ") and line.split()[1].split(".")[0] == major]
    if not versions:
        sys.exit(f"{dotnet} has no Windows Desktop runtime of .NET {major}")
    return max(versions, key=lambda v: [int(p) if p.isdigit() else -1 for p in v.replace("-", ".").split(".")])


def captured(dotnet, major, mode):
    """The designer's capture (its standard output) run on that major's runtimes."""
    version = newest(dotnet, major)
    with tempfile.TemporaryDirectory() as folder:
        config = os.path.join(folder, "capture.runtimeconfig.json")
        with open(config, "w", encoding="utf-8") as written:
            json.dump({"runtimeOptions": {"tfm": f"net{major}.0", "rollForward": "Disable", "frameworks": [
                {"name": "Microsoft.NETCore.App", "version": version}, {"name": "Microsoft.WindowsDesktop.App", "version": version}]}}, written)
        environment = dict(os.environ, DOTNET_ROOT=os.path.dirname(os.path.abspath(dotnet)) if os.path.isabs(dotnet) else os.environ.get("DOTNET_ROOT", ""))
        run = subprocess.run([dotnet, "exec", "--runtimeconfig", config, DESIGNER, mode], capture_output=True, env=environment)
    if run.returncode != 0 or not run.stdout.strip():
        sys.exit(f"The designer's {mode} on .NET {version} failed ({run.returncode}):\n{run.stderr.decode('utf-8', 'replace')}")
    print(f"{mode} on .NET {version}: {len(run.stdout)} bytes")
    return run.stdout.strip()


def write(name, data):
    """A capture written gzipped, with no time in its header, so the same capture writes the same bytes."""
    with open(os.path.join(FACTS, name), "wb") as file:
        file.write(gzip.compress(data, compresslevel=9, mtime=0))


def main():
    if os.name != "nt":
        sys.exit("Windows Forms' facts are captured on Windows, where it runs")
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    subprocess.run(["dotnet", "build", PROJECT, "-v", "quiet", "-nologo"], check=True)
    os.makedirs(FACTS, exist_ok=True)
    named = [argument.partition("=") for argument in sys.argv[1:]]
    for major, _, dotnet in named:
        write(f"WinForms.{major}.json.gz", captured(dotnet or "dotnet", major, "--capture"))
    major, _, dotnet = max(named, key=lambda n: int(n[0]))
    write("Text.json.gz", captured(dotnet or "dotnet", major, "--capture-text"))


main()
