# compare.py --build LABEL,COMMIT,FOLDER --build LABEL,COMMIT,FOLDER --repo NAME,COMMIT,FOLDER,SOLUTION,TYPEIN,SCROLL,LIBRARY --into FOLDER
#            [--do window,build] [--runs N] [--minutes M] [--meter Meter.dll] [--note WORDS]
# Two published Passengers compared on one Linux machine, taken in turns (A B, then B A, …), each on its own copy of a repository and with a state
# folder of its own: never the person's. Every single value is a row of rows.csv; nothing is left out, a run that failed is a row that says so.
#   window: in a real window on a display of its own (Xvfb), a repository never opened (not restored, not built), then the same opened again:
#           what Meter.cs measures inside the app, and the memory the app and its language server hold once quiet.
#   build:  the solution built through Passenger and by dotnet build in a shell, unchanged and with a line added to a library, the first build of each
#           (no MSBuild node there yet) apart from those after it.
import argparse, csv, glob, json, os, platform, re, shutil, signal, subprocess, sys, time

read = argparse.ArgumentParser()
read.add_argument("--build", action="append", required=True)
read.add_argument("--repo", required=True)
read.add_argument("--into", required=True)
read.add_argument("--do", default="window,build")
read.add_argument("--runs", type=int, default=2)
read.add_argument("--minutes", type=float, default=48)
read.add_argument("--meter")
read.add_argument("--note", default="")
given = read.parse_args()
began = time.time()
into = os.path.abspath(given.into)
os.makedirs(into, exist_ok=True)
builds = [dict(zip(("label", "commit", "folder"), b.split(","))) for b in given.build]
repo = dict(zip(("name", "commit", "folder", "solution", "typein", "scroll", "library"), given.repo.split(",")))
if len(builds) != 2 or platform.system() != "Linux":
    sys.exit("two builds are compared, on Linux (the memory is read from /proc, the window drawn on Xvfb)")
TICK = os.sysconf("SC_CLK_TCK")
CPU = re.search(r"model name\s*:\s*(.*)", open("/proc/cpuinfo").read())
MACHINE = f"{CPU.group(1).strip() if CPU else platform.machine()}, {os.cpu_count()} processors, {os.sysconf('SC_PAGE_SIZE') * os.sysconf('SC_PHYS_PAGES') // 2**30} GB"
SYSTEM = next((l.split("=", 1)[1].strip().strip('"') for l in open("/etc/os-release") if l.startswith("PRETTY_NAME=")), platform.platform())
FIELDS = ["time", "what", "value", "unit", "version", "commit", "repository", "repository commit", "run", "order", "machine", "system", "load", "note"]
new = not os.path.exists(os.path.join(into, "rows.csv"))
table = open(os.path.join(into, "rows.csv"), "a", newline="", buffering=1)
rows = csv.DictWriter(table, FIELDS)
if new:
    rows.writeheader()
log = open(os.path.join(into, "log.txt"), "a", buffering=1)


def say(*words):
    line = f"{time.time() - began:7.1f} s  " + " ".join(str(w) for w in words)
    log.write(line + "\n")
    print(line, flush=True)


def row(build, run, order, what, value, unit, note=""):
    rows.writerow({"time": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()), "what": what, "value": value, "unit": unit, "version": build["label"], "commit": build["commit"],
                   "repository": repo["name"], "repository commit": repo["commit"], "run": run, "order": order, "machine": MACHINE, "system": SYSTEM,
                   "load": f"{os.getloadavg()[0]:.2f}", "note": "; ".join(n for n in (given.note, note) if n)})
    say(build["label"], f"run {run}", what, value, unit, note)


def left():
    return given.minutes * 60 - (time.time() - began)


def environment(state):
    env = {k: v for k, v in os.environ.items() if not k.startswith(("PASSENGER_", "GIT_", "XDG_", "METER_", "MSBUILD", "VSTEST")) and k not in ("TMPDIR", "DOTNET_CLI_HOME", "DOTNET_STARTUP_HOOKS", "UseSharedCompilation", "RunAnalyzers", "DOTNET_CLI_USE_MSBUILD_SERVER")}
    env.update(PASSENGER_SETTINGS=state, AVALONIA_TELEMETRY_OPTOUT="1", DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    return env


def family(pid):
    """A process and every one below it, by /proc: id to (parent, processor seconds)."""
    all_ = {}
    for path in glob.glob("/proc/[0-9]*/stat"):
        try:
            text = open(path).read()
            parts = text.rsplit(")", 1)[1].split()
            all_[int(text.split(" ", 1)[0])] = (int(parts[1]), (int(parts[11]) + int(parts[12])) / TICK)
        except (OSError, IndexError):
            pass
    kept, grew = {pid} if pid in all_ else set(), True
    while grew:
        more = {p for p, (parent, _) in all_.items() if parent in kept and p not in kept}
        kept |= more
        grew = bool(more)
    return {p: all_[p] for p in kept}


def held(pid):
    """What a process holds (its share of what it shares, swapped out too) and the most it held at once, in MB."""
    try:
        text = open(f"/proc/{pid}/smaps_rollup").read()
        most = int(re.search(r"VmHWM:\s+(\d+)", open(f"/proc/{pid}/status").read()).group(1))
        return sum(int(v) for v in re.findall(r"^(?:Pss|SwapPss):\s+(\d+) kB", text, re.M)) / 1024, most / 1024
    except (OSError, AttributeError):
        return 0, 0


def quiet(pid, limit):
    """Waits until the family used under 5 % of one processor for 20 s on end; whether it did."""
    until, since, used = time.time() + limit, time.time(), None
    while time.time() < until:
        now = sum(t for _, t in family(pid).values())
        if used is None or now - used > 0.1:
            since = time.time()
        used = now
        if time.time() - since >= 20:
            return True
        time.sleep(2)
    return False


def end(process):
    """Ends what this script started, by its own ids."""
    mine = list(family(process.pid))
    process.terminate()
    try:
        process.wait(20)
    except subprocess.TimeoutExpired:
        pass
    for pid in mine:
        try:
            os.kill(pid, signal.SIGKILL)
        except OSError:
            pass
    process.wait()


def end_left():
    """Ends what outlived its starter, MSBuild's nodes and the compiler's server: those whose own environment names a state folder only this script gives."""
    for path in glob.glob("/proc/[0-9]*/environ"):
        try:
            if b"PASSENGER_SETTINGS=/tmp/compared/" in open(path, "rb").read():
                os.kill(int(path.split("/")[2]), signal.SIGKILL)
        except OSError:
            pass


def fresh(build):
    """A copy of the repository for one build: clean, as its commit has it, never restored or built."""
    folder = f"/tmp/compared/{build['label']}/{repo['name']}"
    shutil.rmtree(folder, ignore_errors=True)
    os.makedirs(os.path.dirname(folder), exist_ok=True)
    subprocess.run(["git", "clone", "-q", "--no-hardlinks", repo["folder"], folder], check=True)
    subprocess.run(["git", "-C", folder, "checkout", "-q", "--detach", repo["commit"]], check=True)
    return folder


def state(build, folder):
    """A state folder of its own, in which the copy is trusted, as a person answers once, and no update is looked for."""
    kept = f"/tmp/compared/{build['label']}/state"
    shutil.rmtree(kept, ignore_errors=True)
    os.makedirs(kept, mode=0o700)
    json.dump({"trusted": [folder]}, open(kept + "/trust.json", "w"))
    json.dump({"checkForUpdates": False}, open(kept + "/settings.json", "w"))
    return kept


def body(path):
    """The line of the first brace that opens a method's body, counted from 1."""
    lines = open(path, encoding="utf-8-sig").read().split("\n")
    for i, line in enumerate(lines[:-1]):
        if re.match(r"\s+(public|private|internal|protected)\b.*\)\s*$", line) and re.match(r"\s+\{\s*$", lines[i + 1]):
            return i + 2
    raise ValueError("no method in " + path)


def window(build, run, order, folder, kept, name, do):
    out = os.path.join(into, f"{build['label']}-{run}-{name}.jsonl")
    for old in (out, out + ".go"):
        if os.path.exists(old):
            os.remove(old)
    typein = os.path.join(folder, repo["typein"])
    line = body(typein)
    env = environment(kept)
    env.update(DISPLAY=":77", DOTNET_STARTUP_HOOKS=os.path.abspath(given.meter), METER_OUT=out, METER_DO=do, METER_SCROLL=os.path.join(folder, repo["scroll"]), METER_LINE=str(line))
    app = subprocess.Popen([os.path.join(build["folder"], "Passenger"), folder, "--file", typein, "--caret", f"{line}:1"], env=env, cwd="/tmp",
                           stdin=subprocess.DEVNULL, stdout=open(out + ".app.txt", "w"), stderr=subprocess.STDOUT)
    seen, rested, stop = 0, False, time.time() + min(20 * 60, max(60, left()))
    try:
        while time.time() < stop:
            lines = open(out).read().split("\n")[:-1] if os.path.exists(out) else []
            for text in lines[seen:]:
                got = json.loads(text)
                seen += 1
                if got["what"] == "done":
                    return
                if got["what"] == "rest":
                    rested = True
                    calm = quiet(app.pid, 480)
                    row(build, run, order, f"{name}, open: everything quiet", round((time.time() - started(app.pid)) * 1000 - 20000), "ms", "" if calm else "not quiet within 8 minutes")
                    memory(build, run, order, name, app.pid)
                    open(out + ".go", "w").close()
                    continue
                row(build, run, order, f"{name}, {got['what']}"[:300], got["value"], got["unit"])
                if got["what"].startswith("failed"):
                    return
            if app.poll() is not None:
                row(build, run, order, f"{name}, failed: Passenger ended by itself", app.returncode, "exit code")
                return
            time.sleep(0.25)
        row(build, run, order, f"{name}, failed: time was up" + ("" if rested else " before it was open"), 0, "")
    finally:
        end(app)
        end_left()


def started(pid):
    boot = float(re.search(r"^btime (\d+)", open("/proc/stat").read(), re.M).group(1))
    return boot + int(open(f"/proc/{pid}/stat").read().rsplit(")", 1)[1].split()[19]) / TICK


def memory(build, run, order, name, pid):
    total = 0
    for process in family(pid):
        try:
            line = open(f"/proc/{process}/cmdline", "rb").read().replace(b"\0", b" ").decode(errors="replace")
        except OSError:
            continue
        now, most = held(process)
        total += now
        which = "Passenger" if process == pid else "the C# language server" if "LanguageServer" in line and "roslyn" in line.lower() else None
        if which:
            row(build, run, order, f"{name}, memory once quiet: {which}", round(now, 1), "MB")
            row(build, run, order, f"{name}, most memory until quiet: {which}", round(most, 1), "MB")
    row(build, run, order, f"{name}, memory once quiet: everything it started and itself", round(total, 1), "MB")


class Agent:
    """Passenger with no window, asked to build as an agent asks it: the way its own Build command takes."""

    def __init__(self, build, folder, kept):
        self.n, self.app = 0, subprocess.Popen([os.path.join(build["folder"], "Passenger"), "--mcp", folder], env=environment(kept), cwd="/tmp", text=True,
                                               stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=open(os.path.join(into, build["label"] + "-agent.txt"), "a"))
        self.ask("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "compare", "version": "1"}})
        self.app.stdin.write('{"jsonrpc":"2.0","method":"notifications/initialized"}\n')
        self.app.stdin.flush()
        names = [t["name"] for t in self.ask("tools/list", {})["tools"]]
        self.build = "project_build" if "project_build" in names else "build"
        self.workspace = "ide_workspace" if "ide_workspace" in names else "workspace"

    def ask(self, method, params):
        self.n += 1
        self.app.stdin.write(json.dumps({"jsonrpc": "2.0", "id": self.n, "method": method, "params": params}) + "\n")
        self.app.stdin.flush()
        while True:
            answer = json.loads(self.app.stdout.readline() or '{"ended":1}')
            if "ended" in answer:
                raise EOFError("Passenger ended")
            if answer.get("id") == self.n:
                return answer.get("result") or answer

    def built(self):
        at = time.time()
        answer = self.ask("tools/call", {"name": self.build, "arguments": {}})
        text = "".join(c.get("text", "") for c in answer.get("content", []))
        return time.time() - at, not answer.get("isError") and '"succeeded":true' in text.replace(" ", ""), text[:300]


def built_by_shell(folder):
    at = time.time()
    done = subprocess.run(["dotnet", "build", repo["solution"], "-v", "quiet", "-nologo"], cwd=folder, env=environment("/tmp/compared/none"), capture_output=True, text=True)
    return time.time() - at, done.returncode == 0, done.stdout[-300:]


def edit(path, said):
    """Changes a file as little as a build takes for a change: a comment on its first line, in place of the last one put there. What it declares
    stays, so the projects using it need no compiling; at a file's end a repository's own style rules may refuse it."""
    bom, text = (b"\xef\xbb\xbf", open(path, "rb").read())
    had = text.startswith(bom)
    text = text[len(bom):] if had else text
    if text.startswith(b"// Measured "):
        text = text.split(b"\n", 1)[1]
    line = b"\r\n" if b"\r\n" in text else b"\n"
    open(path, "wb").write((bom if had else b"") + f"// Measured {said}.".encode() + line + text)


def building(build, run, order):
    """Passenger and a shell apart, each from nothing that runs: its first build, then those after it, which find MSBuild's nodes and the compiler there.
    The shell's are as anybody's dotnet build, MSBuild's server as the SDK has it; a version's column holds those made beside it, in its copy."""
    folder = fresh(build)
    kept = state(build, folder)
    agent = Agent(build, folder, kept)
    try:
        took, well, said = agent.built()
        row(build, run, order, "build in Passenger: the folder's very first, restoring", round(took, 2), "s", "" if well else "failed: " + said)
        quiet(agent.app.pid, 240)
    finally:
        end(agent.app)
        end_left()
    for session in range(2):
        for who in ("in Passenger", "in a shell") if (run + session) % 2 else ("in a shell", "in Passenger"):
            change = ("unchanged", "a library edited")[session]
            if left() < 120:
                return
            agent = Agent(build, folder, kept) if who == "in Passenger" else None
            try:
                if agent:
                    agent.ask("tools/call", {"name": agent.workspace, "arguments": {}})
                    quiet(agent.app.pid, 240)
                for times in range(5):
                    if left() < 60:
                        return
                    if session:
                        edit(os.path.join(folder, repo["library"]), f"{run}.{times}, {who}")
                        time.sleep(3)
                    took, well, said = agent.built() if agent else built_by_shell(folder)
                    which = "first since it started, no node there" if agent and not times else "first, no node there" if not times else "later, nodes there"
                    row(build, run, order, f"build {who}, {change}: {which}", round(took, 2), "s", "" if well else "failed: " + said)
            finally:
                if agent:
                    end(agent.app)
                end_left()


say("machine", MACHINE, "system", SYSTEM, "builds", json.dumps(builds), "repository", json.dumps(repo))
screen = None
do = given.do.split(",")
if "window" in do:
    screen = subprocess.Popen(["Xvfb", ":77", "-screen", "0", "1600x1000x24"], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    time.sleep(2)
try:
    for run in range(1, given.runs + 1):
        for order, build in enumerate(builds if run % 2 else builds[::-1], 1):
            for part in do:
                if left() < 120:
                    say("no time left for", build["label"], part, "run", run)
                    continue
                try:
                    if part == "window":
                        folder = fresh(build)
                        kept = state(build, folder)
                        window(build, run, order, folder, kept, "never opened before", "open,rest")
                        if left() > 120:
                            window(build, run, order, folder, kept, "opened before", "open,rest,work")
                    else:
                        building(build, run, order)
                except Exception as failed:
                    row(build, run, order, f"{part}, failed: {type(failed).__name__} {failed}"[:300], 0, "")
finally:
    if screen:
        screen.terminate()
say("ended")
