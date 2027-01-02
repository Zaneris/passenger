# prepare.py ROOT INTO: one comparison on a runner (never to land). The two published packages, their digests checked, the repository run.json names and its
# packages are fetched before anything is timed, then compare.py runs. Whatever fails is in INTO/run.txt, and the run ends green.
import hashlib, json, os, subprocess, sys, tarfile, time, traceback, urllib.request, zipfile

root, into = (os.path.abspath(a) for a in sys.argv[1:3])
began, windows = time.time(), os.name == "nt"
here = os.path.dirname(os.path.abspath(__file__))
asked = json.load(open(os.path.join(here, "run.json")))
work = r"C:\compared" if windows else "/tmp/compared"
log = open(os.path.join(into, "run.txt"), "a", buffering=1)
PACKAGES = {
    "0.5.14": ("v0.5.14", "16acc42973", "c61732a2d1b174af938e3be4e03533a43f13e06679d5a85bb898c29be6ef0e94", "db372fb65ae7dc3e96affee36ec2603815456aab82c79993e4774c190ddfe816"),
    "1.0.0-preview.4": ("v1.0.0-preview.4", "0ed0c93775", "51a46e37168473b9fc35b3615b2c69e1e8a623dfc2b60270ce6b6dc6487568f0", "d338f771baf55b71c8d3401a85fa34a31eeae4f36712531f269414f0a8acd0ff"),
}
REPOSITORIES = {
    "jellyfin": ("https://github.com/jellyfin/jellyfin.git", "208076efc56bcabe0168e56a6fca7d0262cf08dd", "Jellyfin.slnx", "Emby.Server.Implementations/Library/LibraryManager.cs",
                 "Emby.Server.Implementations/Library/LibraryManager.cs", "MediaBrowser.Model/Extensions/StringHelper.cs"),
    "passenger": (root, "1df0c54c44e09f588e5d90bf179e88ce8cb59a4e", "Passenger.slnx", "src/Passenger.App/CSharp/CodeAssist.cs", "src/Passenger.App/Mcp/PassengerTools.cs",
                  "src/Passenger.Core/Sizes.cs"),
}


def say(*words):
    log.write(f"{time.time() - began:7.1f} s  " + " ".join(str(w) for w in words) + "\n")


def ran(*command, cwd=None, env=None):
    done = subprocess.run(command, cwd=cwd or work, env={**os.environ, **(env or {})}, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors="replace")
    say("$", " ".join(command), "->", done.returncode, "\n" + done.stdout[-3000:])
    return done.returncode


def package(label):
    tag, commit, linux, portable = PACKAGES[label]
    name, digest = ("Passenger-windows-x64-portable.zip", portable) if windows else ("Passenger-linux-x64.tar.gz", linux)
    path = os.path.join(work, label + "-" + name)
    urllib.request.urlretrieve(f"https://github.com/Zaneris/passenger/releases/download/{tag}/{name}", path)
    got = hashlib.sha256(open(path, "rb").read()).hexdigest()
    say(label, name, got)
    if got != digest:
        raise ValueError(f"{name} of {label} is not the one published: {got}")
    folder = os.path.join(work, "app", label)
    with (zipfile.ZipFile(path) if windows else tarfile.open(path)) as packed:
        packed.extractall(folder)
    os.remove(path)
    # The program itself, beside its own assemblies, not the small starter a portable package has above it.
    return commit, next(at for at, _, files in os.walk(folder) if "Avalonia.Base.dll" in files and ("Passenger.exe" if windows else "Passenger") in files)


try:
    for name in [n for n in os.environ if n.startswith(("NUGET_", "PASSENGER_")) or n in ("DOTNET_CLI_HOME", "TMPDIR")]:
        del os.environ[name]
    if not windows:
        os.environ.update(HOME="/home/runner", NUGET_PACKAGES="/home/runner/.nuget/packages")
    os.makedirs(work, exist_ok=True)
    builds = []
    for label in PACKAGES:
        commit, folder = package(label)
        builds += ["--build", f"{label},{commit},{folder}"]
    meter = os.path.join(work, "meter")
    still = {"MSBUILDDISABLENODEREUSE": "1", "UseSharedCompilation": "false"}
    import shutil
    shutil.copytree(os.path.join(here, "Meter"), os.path.join(work, "meter-source"))
    ran("dotnet", "build", os.path.join(work, "meter-source", "Meter.csproj"), "-c", "Release", "-v", "q", "-nologo", "-p:App=" + builds[1].split(",")[2], "-o", meter, env=still)
    url, commit, solution, typein, scroll, library = REPOSITORIES[asked["repository"]]
    source, warm = os.path.join(work, "source"), os.path.join(work, "warm")
    ran("git", "config", "--global", "core.longpaths", "true")
    ran("git", "clone", "-q", *([] if url.startswith("https") else ["--no-hardlinks"]), url, source)
    ran("git", "clone", "-q", "--no-hardlinks", source, warm)
    ran("git", "-C", warm, "checkout", "-q", "--detach", commit)
    ran("dotnet", "restore", solution, "-v", "q", cwd=warm, env=still)
    shutil.rmtree(warm, ignore_errors=True)
    minutes = asked.get("minutes", 49) - (time.time() - began) / 60
    ran(sys.executable, "-I", os.path.join(here, "compare.py"), *builds, "--repo", ",".join((asked["repository"], commit, source, solution, typein, scroll, library)),
        "--into", into, "--do", asked["do"], "--runs", str(asked["runs"]), "--minutes", f"{minutes:.1f}", "--meter", os.path.join(meter, "Meter.dll"), "--note", asked["name"], "--work", work)
except Exception:
    say(traceback.format_exc())
say("ended")
