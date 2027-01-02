#!/usr/bin/env python3
"""Windows Forms' own unit tests (dotnet/winforms, MIT) run over Passenger's layer, or over Windows itself on Windows:
`just forms-own-tests [--forms 11|10] [--processes N] [--pages | --screen] [--write | --count] [CLASS...]`, by hand alone (ToolsRulesTests).

Their sources are fetched at the commit of each of our two versions of Windows Forms and never edited, nor is a build file of theirs
read. They run several processes at once, in a home of the run's own with no window system, printer or sound, on Windows in the
session it is started in (--screen); a test that ends its process is named, and the rest run again without it. What failed is held to the base of today,
Differs-VERSION.txt over the layer and Windows-VERSION.txt on Windows, a test a line with why: what got worse or better fails the run, as
do fewer tests than the base counts. --write makes the run the base, keeping each reason; --count writes only how many failed on this
system. The tests of web pages are run by --pages alone, on an X server; each other class left out is in FormsOwnTests.csproj, with why.
"""
import argparse
import concurrent.futures
import json
import os
import platform
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import time
import xml.etree.ElementTree as ET
from collections import defaultdict

sys.dont_write_bytecode = True
# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(ROOT, "artifacts", "forms-own-tests")
ORIGIN = "https://github.com/dotnet/winforms.git"
# The versions of Windows Forms that Passenger runs, by where each is pinned, and the commit each tag is of.
PINS = {"11": "WindowsDesktopRefVersion", "10": "WindowsForms10Version"}
COMMITS = {"11.0.1": "008c8c10f615685e942271cf5fb021baa4f0313b", "10.0.16": "cd6dfa6fab2a68a693d03da5b717a277a56568a5"}
PARTS = ["/LICENSE.TXT", "/src/test/unit/System.Windows.Forms/", "/src/test/util/", "/src/Common/tests/",
         "/src/System.Windows.Forms.Primitives/tests/", "/src/System.Private.Windows.Core/tests/",
         "/src/test/integration/System.Windows.Forms.IntegrationTests.Common/"]
# Left out as Microsoft's own build leaves them, by the trait ActiveIssue gives.
FAILING = ["-trait-", "category=failing"]
# The classes that ask what is in a page: on Windows they run with all others.
PAGES = ["Html", "WebBrowser"]
# The base's first line, which says how many tests there were.
COUNTED = "# tests: "
# The lines after it, one a system: how many of how many failed in its last whole run.
FAILED = "# failed on "
SYSTEM = {"darwin": "macOS", "win32": "Windows"}.get(sys.platform, "Linux")
# How many classes share a process, which takes longer to begin than most take to run.
TOGETHER = 10
# A process that takes longer, or says nothing for so long, has a test that waits for what never comes: each test says that it begins. One that an exception ended may stay so as well.
LONGEST = 900
SILENT = 90
# How many may fall silent one after another before the run is stopped.
IN_A_ROW = 3
ENDED = 5
# What is said of a test the assembly has and no process gave a result of.
LOST = "it gave no result, and no process says why"
# How many tests of one process's classes may end it before they are given up.
CRASHES = 60
WINDOWS = os.name == "nt"


def told(command, **more):
    return subprocess.run(command, check=True, **more)


def pinned(forms):
    """The version pinned, and its commit."""
    with open(os.path.join(ROOT, "Directory.Packages.props"), encoding="utf-8") as read:
        version = re.search(f"<{PINS[forms]}>([^<]+)<", read.read()).group(1)
    if version not in COMMITS:
        sys.exit(f"forms-own-tests: Windows Forms is {version} now: put the commit of its tag v{version} beside the others, once its sources were looked through")
    return version, COMMITS[version]


def fetch(version, commit):
    folder = os.path.join(OUT, "sources", version)
    if not os.path.isdir(os.path.join(folder, ".git")):
        os.makedirs(folder, exist_ok=True)
        told(["git", "init", "-q", folder])
        told(["git", "-C", folder, "sparse-checkout", "set", "--no-cone", *PARTS])
    at = subprocess.run(["git", "-C", folder, "rev-parse", "-q", "--verify", "HEAD"], capture_output=True, text=True).stdout.strip()
    if at != commit:
        told(["git", "-C", folder, "fetch", "-q", "--depth", "1", "--filter=blob:none", ORIGIN, commit])
        told(["git", "-C", folder, "-c", "advice.detachedHead=false", "checkout", "-q", "--force", commit])
    changed = subprocess.run(["git", "-C", folder, "status", "--porcelain"], capture_output=True, text=True, check=True).stdout
    if changed:
        sys.exit(f"forms-own-tests: the sources in {folder} were edited, which they never are:\n{changed}")


def build(version):
    quiet = ["-v", "quiet", "-nologo", "-clp:NoSummary"]
    told(["dotnet", "build", os.path.join(HERE, "FormsOwnTests.csproj"), "-c", "Release", f"-p:FormsVersion={version}", *quiet])
    if not WINDOWS:
        for project in ("Passenger.FormsHost", "Passenger.FormsWindows"):
            told(["dotnet", "build", os.path.join(ROOT, "src", project), *quiet])


def command(version, pages=False):
    """What runs the tests here: the program itself on Windows, elsewhere the host with the layer below it."""
    program = os.path.join(OUT, "build", version, "bin", "FormsOwnTests", "release", "System.Windows.Forms.Tests")
    if WINDOWS:
        return [program + ".exe"]
    host = os.path.join(ROOT, "artifacts", "bin", "Passenger.FormsHost", "debug", "passenger-forms.dll")
    # By exec alone: the command line's own first start would make a certificate in the person's keychain.
    shown = ["--windows", os.path.join(ROOT, "artifacts", "bin", "Passenger.FormsWindows", "debug", "Passenger.FormsWindows.dll")] if pages else []
    return [shutil.which("dotnet"), "exec", *carried(host, version), host, *shown, program + ".dll"]


def carried(host, version):
    """BinaryFormatter's package, which the tests bring as an app does that needs it, in the place of the runtime's assembly of its name: .NET takes the newer of the two where an app runs by
    itself, and a host that loads the tests has to name it for that."""
    packages = os.environ.get("NUGET_PACKAGES") or os.path.join(os.path.expanduser("~"), ".nuget", "packages")
    at = f"system.runtime.serialization.formatters/{version}"
    # By number, as net9.0 stands after net11.0 by its letters.
    built = max((each for each in os.listdir(os.path.join(packages, at, "lib")) if re.fullmatch(r"net\d+\.\d+", each)), key=lambda each: [int(part) for part in each[3:].split(".")])
    (name, full) = ("System.Runtime.Serialization.Formatters", ".".join(version.split("-")[0].split(".")[:1] + ["0", "0", "0"]))
    with open(os.path.splitext(host)[0] + ".deps.json", encoding="utf-8") as read:
        deps = json.load(read)
    for target in deps["targets"].values():
        target[f"{name}/{version}"] = {"runtime": {f"lib/{built}/{name}.dll": {"assemblyVersion": full, "fileVersion": "9999.0.0.0"}}}
    deps["libraries"][f"{name}/{version}"] = {"type": "package", "serviceable": False, "sha512": "", "path": at}
    # Beside the host, whose own files .NET looks for where this stands.
    path = os.path.join(os.path.dirname(host), "forms-own-tests.deps.json")
    with open(path, "w", encoding="utf-8") as to:
        json.dump(deps, to, indent=1)
    return ["--depsfile", path, "--additionalprobingpath", packages]


def surroundings(run, home, pages=False):
    """A home of the run's own, and no printer: nothing here is a person's."""
    env = {**os.environ, "FORMS_OWN_TESTS_COMMAND": json.dumps(run), "DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1", "DOTNET_GENERATE_ASPNET_CERTIFICATE": "false"}
    # Some of them write a date as an American does, which the machine they are written on does too.
    env["LANG"] = env["LC_ALL"] = "en_US.UTF-8"
    if not WINDOWS:
        env.update(HOME=home, CFFIXED_USER_HOME=home, XDG_DATA_HOME=os.path.join(home, "data"), XDG_CONFIG_HOME=os.path.join(home, "config"),
                   PASSENGER_FORMS_DATABASES=os.path.join(home, "databases"), CUPS_SERVER=os.path.join(home, "no-printers"))
        if sys.platform == "linux":
            # Skia's library lies beside an app's windows there, and the host alone, which these tests run in, has none.
            machine = {"aarch64": "arm64", "x86_64": "x64"}.get(platform.machine(), platform.machine())
            env["LD_LIBRARY_PATH"] = os.path.join(ROOT, "artifacts", "bin", "Passenger.FormsWindows", "debug", "runtimes", f"linux-{machine}", "native")
        env.pop("WAYLAND_DISPLAY", None)
        if not pages:
            env.pop("DISPLAY", None)
    return env


def results(path):
    """Each test of a results file, by its method: how many of its rows passed, failed or were skipped, and what the first that failed said."""
    found = defaultdict(lambda: {"passed": 0, "failed": 0, "skipped": 0, "why": None})
    for test in ET.parse(path).iter("test"):
        at = found[f"{test.get('type')}.{test.get('method')}"]
        ended = {"Pass": "passed", "Fail": "failed"}.get(test.get("result"), "skipped")
        at[ended] += 1
        if ended == "failed" and at["why"] is None:
            said = test.find("failure/message")
            at["why"] = ((said.text if said is not None else None) or "").strip()
            stack = test.find("failure/stack-trace")
            at["at"] = ((stack.text if stack is not None else None) or "").strip()
    return found


def tail(path):
    """The end of a file, in which a program says what ended it."""
    with open(path, "rb") as read:
        read.seek(max(0, os.path.getsize(path) - 20000))
        return read.read().decode("utf-8", errors="replace")


class Silence:
    """Processes that fell silent one after another, with none between that gave results: what each waits for is then no test's own, and every next one would cost as long. Three end the run."""

    def __init__(self):
        (self.row, self.why, self.lock) = ([], None, threading.Lock())

    def heard(self):
        with self.lock:
            self.row = []

    def fell(self, test):
        with self.lock:
            self.row.append(test or "before any test")
            if len(self.row) >= IN_A_ROW:
                self.why = f"{IN_A_ROW} processes in a row said nothing for {SILENT} s, so the run was stopped: at {', '.join(self.row)}"


def run_classes(number, names, run, env, logs, silence):
    """Some classes in one process, and once more without each test that ended it or never ended. Where each test that began has ended and the process gives no results all the same, one of the
    classes left something behind that it waits for: they are run in halves, down to that one."""
    (log, kept) = (os.path.join(logs, f"{number}.log"), os.path.join(logs, f"{number}.xml"))
    chosen = [word for name in names for word in ("-class", name)]
    gone = {}
    while True:
        if os.path.exists(kept):
            os.remove(kept)
        without = [word for method in gone for word in ("-method-", method)]
        (late, quiet) = (False, False)
        if silence.why:
            sys.exit(f"forms-own-tests: {silence.why}")
        with open(log, "wb") as to:
            program = subprocess.Popen([*run, *chosen, *without, "-parallel", "none", "-noColor", "-verbose", *FAILING, "-xml", kept], env=env, stdout=to, stderr=subprocess.STDOUT,
                                       stdin=subprocess.DEVNULL)
            (begun, said, size) = (time.monotonic(), time.monotonic(), 0)
            while True:
                try:
                    code = program.wait(1)
                    break
                except subprocess.TimeoutExpired:
                    if silence.why:
                        program.kill()
                        program.wait()
                        sys.exit(f"forms-own-tests: {silence.why}")
                    (now, length) = (time.monotonic(), os.path.getsize(log))
                    (said, size) = (now, length) if length != size else (said, size)
                    quiet = now - said > SILENT
                    if quiet or now - begun > LONGEST or (now - said > ENDED and "[FATAL ERROR]" in tail(log)):
                        program.kill()
                        (code, late) = (program.wait(), True)
                        break
        if os.path.exists(kept) and os.path.getsize(kept) > 0:
            try:
                found = results(kept)
                silence.heard()
                break
            except ET.ParseError:
                pass
        with open(log, encoding="utf-8", errors="replace") as read:
            words = read.read()
        started = [line.split("[STARTING]")[0].strip() for line in words.splitlines() if "[STARTING]" in line]
        method = re.sub(r"\(.*", "", started[-1], flags=re.S) if started else None
        if late and quiet:
            silence.fell(method)
        if method is not None and any(line.strip().startswith(started[-1]) and "[FINISHED]" in line for line in words.splitlines()[-40:]):
            if len(names) > 1:
                half = len(names) // 2
                found = {**run_classes(f"{number}a", names[:half], run, env, logs, silence), **run_classes(f"{number}b", names[half:], run, env, logs, silence)}
            else:
                found = {f"{names[0]}.": {"passed": 0, "failed": 1, "skipped": 0, "why": "its tests end and its process doesn't", "at": words[-3000:]}}
            break
        if method is None or method in gone or len(gone) >= CRASHES:
            found = {f"{name}.": {"passed": 0, "failed": 1, "skipped": 0, "why": f"its process ended ({code}) before any test" if method is None else f"{len(gone)} tests ended its process", "at": words[-3000:]} for name in names}
            break
        gone[method] = ("ended its process" if not late or "[FATAL ERROR]" in words else "waits for what never comes") + "\n" + words[-3000:]
    for method, why in gone.items():
        found[method] = {"passed": 0, "failed": 1, "skipped": 0, "why": why.split("\n")[0], "at": why}
    return dict(found)


def listed(path):
    """The tests of a list, each with why."""
    if not os.path.exists(path):
        return {}
    with open(path, encoding="utf-8") as read:
        rows = [line.rstrip("\n").split(" | ") for line in read if line.strip() and not line.startswith("#")]
    wrong = [row for row in rows if len(row) != 2 or not all(part.strip() for part in row)]
    if wrong:
        sys.exit(f"forms-own-tests: {path} has a line that is no test and reason: {' | '.join(wrong[0])}")
    return dict(rows)


def counted(path):
    """How many tests there were as the base was written; none before there is one."""
    if not os.path.exists(path):
        return 0
    with open(path, encoding="utf-8") as read:
        return next((int(line[len(COUNTED):]) for line in read if line.startswith(COUNTED)), 0)


def by_system(path):
    """How many failed on each system as it was run whole there last, as the base says it."""
    if not os.path.exists(path):
        return {}
    with open(path, encoding="utf-8") as read:
        return dict(line[len(FAILED):].rstrip("\n").split(": ", 1) for line in read if line.startswith(FAILED))


def head(path):
    """What a base says before its counts, kept as it is there."""
    plain = ["# The tests that fail today, each with why: see run.py, which writes this with --write.\n"]
    if not os.path.exists(path):
        return plain
    with open(path, encoding="utf-8") as read:
        return [line for line in read if line.startswith("#") and not line.startswith((COUNTED, FAILED))] or plain


def first_line(why):
    """What a test said, as far as it goes on a line of the base, without this machine's own folders."""
    said = re.sub(r"(?:[A-Za-z]:|(?<![\w.]))(?:[\\/]+[\w.@~+ -]+){2,}[\\/]+", "…/", why or "said nothing")
    return " ".join(said.split())[:160].replace(" | ", " ")


def write_base(path, every, failed, base, whole, pages=False):
    """The base as this run was; a test that wasn't run keeps its line, and one that is new says what it said."""
    rows = {name: why for (name, why) in base.items() if name not in every}
    rows.update({name: base.get(name) or f"not looked into: {first_line(every[name]['why'])}" for name in failed})
    write_rows(path, rows, every, failed, whole, pages)


def write_rows(path, rows, every, failed, whole, pages=False):
    """The base with these lines, and the count of this system where all of its tests were run, or all of web pages, which are counted apart."""
    (count, systems, said) = (counted(path), by_system(path), head(path))
    if whole:
        (count, systems[f"{SYSTEM}, of web pages" if pages else SYSTEM]) = (count if pages else len(every), f"{len(failed)} of {len(every)}")
    with open(path, "w", encoding="utf-8", newline="\n") as to:
        to.writelines(said)
        to.write(f"{COUNTED}{count}\n")
        to.writelines(f"{FAILED}{system}: {systems[system]}\n" for system in sorted(systems))
        to.writelines(f"{name} | {rows[name]}\n" for name in sorted(rows))


def main():
    asked = argparse.ArgumentParser(description="Windows Forms' own unit tests over Passenger's layer")
    asked.add_argument("--forms", choices=sorted(PINS), default="11")
    asked.add_argument("--processes", type=int, default=4)
    asked.add_argument("--no-build", action="store_true")
    asked.add_argument("--screen", action="store_true", help="on Windows, where nothing runs without it: the windows come up on this screen, and the clipboard, the sound and the printers are this session's")
    asked.add_argument("--pages", action="store_true", help="the tests of web pages alone, on the X server DISPLAY names")
    writes = asked.add_mutually_exclusive_group()
    writes.add_argument("--write", action="store_true", help="make what fails now the base")
    writes.add_argument("--count", action="store_true", help="write into the base how many failed on this system, after a whole run")
    asked.add_argument("classes", nargs="*", help="a class's name or a part of it; all of them where none is given")
    asked = asked.parse_args()
    if asked.pages and not (sys.platform == "linux" and os.environ.get("DISPLAY")):
        sys.exit("forms-own-tests: --pages needs an X server on Linux, as Xvfb is one: a web view is a window")
    if WINDOWS and not asked.screen:
        sys.exit("forms-own-tests: on Windows these tests show their windows on this screen and use its clipboard, sound and printers: give --screen where nobody is, as in a VM. Without a screen 234 fail for that alone")
    whole = not asked.classes
    if asked.count and not whole:
        sys.exit("forms-own-tests: --count is of a whole run, with no class named")
    (version, commit) = pinned(asked.forms)
    fetch(version, commit)
    if not asked.no_build:
        build(version)
    run = command(version, asked.pages)
    (kept, logs) = (os.path.join(OUT, "results", version), os.path.join(OUT, "results", version, "logs"))
    os.makedirs(logs, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="forms-own-tests-") as home:
        env = surroundings(run, os.path.realpath(home), asked.pages)
        named = subprocess.run([*run, "-list", "classes", *FAILING], env=env, capture_output=True, encoding="utf-8", errors="replace", timeout=LONGEST)
        classes = sorted({line.strip() for line in named.stdout.splitlines() if re.fullmatch(r"\s*[A-Za-z_][\w.+`]*\.[\w.+`]+\s*", line)})
        if named.returncode != 0 or not classes:
            sys.exit(f"forms-own-tests: the tests can't be listed ({named.returncode}): {named.stdout[-2000:]}{named.stderr[-2000:]}")
        declares = subprocess.run([*run, "--declared"], env=env, capture_output=True, encoding="utf-8", errors="replace", timeout=LONGEST)
        declared = {line.strip() for line in declares.stdout.splitlines() if re.fullmatch(r"[A-Za-z_][\w.+`]*\.\w+", line.strip())}
        if declares.returncode != 0 or not declared:
            sys.exit(f"forms-own-tests: the tests the assembly has can't be told ({declares.returncode}): {declares.stdout[-2000:]}{declares.stderr[-2000:]}")
        classes = sorted({*classes, *(test.rsplit(".", 1)[0] for test in declared)})
        classes = [each for each in classes if not asked.classes or any(part in each for part in asked.classes)]
        if not WINDOWS:
            of_pages = [each for each in classes if any(each.rsplit(".", 1)[-1].startswith(part) for part in PAGES)]
            classes = of_pages if asked.pages else [each for each in classes if each not in of_pages]
            if of_pages and not asked.pages:
                print(f"{len(of_pages)} classes of web pages are left out, as there is no web view: --pages runs them")
        (every, silence) = ({}, Silence())
        with concurrent.futures.ThreadPoolExecutor(asked.processes) as pool:
            count = (len(classes) + TOGETHER - 1) // TOGETHER
            # Every so manieth, so that the long ones, which stand together by their names, don't share a process.
            shares = [classes[each::count] for each in range(count)]
            begun = [pool.submit(run_classes, f"{each:03}", shares[each], run, env, logs, silence) for each in range(count)]
            for (done, each) in enumerate(concurrent.futures.as_completed(begun), 1):
                every.update(each.result())
                print(f"{done} of {count} processes", flush=True)
    for test in sorted(declared - every.keys()):
        if test.rsplit(".", 1)[0] in classes:
            every[test] = {"passed": 0, "failed": 1, "skipped": 0, "why": LOST, "at": ""}
    with open(os.path.join(kept, "results.json"), "w", encoding="utf-8") as to:
        json.dump(every, to, indent=1, sort_keys=True)
    counts = {each: sum(test[each] for test in every.values()) for each in ("passed", "failed", "skipped")}
    failed = {name for (name, test) in every.items() if test["failed"]}
    path = os.path.join(HERE, f"{'Windows' if WINDOWS else 'Differs'}-{asked.forms}.txt")
    base = listed(path)
    print(f"Windows Forms {version}: {len(every)} tests in {len(classes)} classes, {counts['passed']} cases passed, {counts['failed']} failed in {len(failed)} tests, {counts['skipped']} skipped ({kept})")
    if asked.write:
        write_base(path, every, failed, base, whole, asked.pages)
        print(f"{path} is what failed now")
        return
    worse = [f"{name} | {first_line(every[name]['why'])}" for name in sorted(failed - base.keys())]
    better = [name for name in sorted(base) if name in every and name not in failed]
    for (what, names) in (("WORSE, fails and isn't in the base", worse), ("BETTER, passes and is in the base", better)):
        for name in names:
            print(f"{what}: {name}")
    print(f"{len(worse)} worse, {len(better)} better than the base")
    if asked.count:
        write_rows(path, base, every, failed, whole, asked.pages)
    fewer = whole and not asked.pages and len(every) < counted(path)
    if fewer:
        print(f"only {len(every)} tests were there, where the base counts {counted(path)}")
    sys.exit(1 if worse or better or fewer else 0)


if __name__ == "__main__":
    main()
