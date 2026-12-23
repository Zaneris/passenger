"""The projects the site's pictures show, made by shots.py: each copied out of the folders beside this file, outside any
repository as MSBuild asks, given a history of fixed dates and built once, then kept under TMPDIR until what it is made
of changes. A picture never works in one: it takes a copy (take), a clone of its files in a folder whose name is as long,
which stands in place of the sample's own wherever a built file names it, so the copy is as built as the sample; one
whose built files' content is checked as they are run (FIXED) is built where its one copy at a time stands."""
import concurrent.futures
import ctypes
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
HERE = os.path.dirname(os.path.abspath(__file__))
GROWER = {"GIT_AUTHOR_NAME": "Rosa Field", "GIT_AUTHOR_EMAIL": "rosa@greenhouse.example",
          "GIT_COMMITTER_NAME": "Rosa Field", "GIT_COMMITTER_EMAIL": "rosa@greenhouse.example"}
# GUT 9.6.1 (MIT), and godot-demo-projects (MIT, its art too).
GUT = "cf45f668709d988346e766afee916d4169a9283b"
CREEPS = "b761b4cd5718a7118f2c95eb55f181d0a5f004f1"
# The samples whose files name their folder and are checked by a hash as they are run: a browser refuses a WebAssembly app's changed one.
FIXED = ("web",)


class Failed(Exception):
    """A step that did not do what a picture needs, in words that say which."""


def run(command, env, cwd=None, given=None):
    """A command run to its end, its output kept; one that fails says it."""
    done = subprocess.run(command, env=env, cwd=cwd, input=given, capture_output=True, text=True, encoding="utf-8", errors="replace")
    if done.returncode != 0:
        raise Failed(f"{' '.join(command[:4])} … ended with {done.returncode}:\n{(done.stdout + done.stderr).strip()[-4000:]}")
    return done.stdout


def written(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        f.write(text)


def read(path):
    with open(path, encoding="utf-8") as f:
        return f.read()


def changed_json(path, change):
    """A JSON file as change leaves what it holds."""
    value = json.loads(read(path))
    change(value)
    written(path, json.dumps(value, indent=2) + "\n")


def copied(source, folder):
    shutil.copytree(os.path.join(HERE, source), folder, dirs_exist_ok=True)


class Samples:
    """The samples of one checkout: env, what every program that makes one runs with; root, where they and their copies
    stand; work, where what is fetched for them is kept."""

    def __init__(self, env, root, work):
        self.env, self.root, self.work = env, root, work
        self.godot = None

    def git(self, folder, *arguments, when=None, **env):
        dates = {"GIT_AUTHOR_DATE": when, "GIT_COMMITTER_DATE": when} if when else {}
        return run(["git", "-C", folder, *arguments], {**self.env, **GROWER, **dates, **env})

    def commit(self, folder, when, message, *paths):
        self.git(folder, "add", "--", *paths)
        self.git(folder, "commit", "-q", "-m", message, when=when)

    def built(self, project, **env):
        run(["dotnet", "build", project, "-nologo", "-v:q", "-clp:ErrorsOnly", "-nodeReuse:false"], {**self.env, **env})

    def found_godot(self):
        """The Godot .NET build the Godot scenes run on."""
        if self.godot is None:
            places = [os.environ.get("GODOT"), "/Applications/Godot_mono.app/Contents/MacOS/Godot",
                      os.path.expanduser("~/Applications/Godot_mono.app/Contents/MacOS/Godot")]
            self.godot = next((place for place in places if place and os.access(place, os.X_OK)), None)
            if self.godot is None:
                raise Failed("no Godot .NET build found (GODOT, or Godot_mono.app in Applications)")
        return self.godot

    def godot_version(self, home):
        said = run([self.found_godot(), "--version"], {**self.env, "HOME": home})
        return re.match(r"\d+\.\d+(\.\d+)?", said.strip().splitlines()[-1]).group(0)

    def godot_packages(self):
        return os.path.realpath(os.path.join(os.path.dirname(self.found_godot()), "..", "Resources", "GodotSharp", "Tools", "nupkgs"))

    # Each sample's making, into the folder it is given.

    def greenhouse(self, top):
        """The solution, a history with a branch merged back, two files changed since the last commit (their committed text
        under before/) and one never added; built, so XAML Preview has the app's build and Debug and Profile start at once."""
        folder = os.path.join(top, "Greenhouse")
        copied("sample", folder)
        self.git(folder, "init", "-q", "-b", "main")
        added = os.path.join(folder, "web", "styles", "dashboard.css")
        kept = {added: read(added)}
        os.remove(added)
        for changed in ("src/Greenhouse.Cli/Program.cs", "src/Greenhouse.Core/WateringPlan.cs"):
            path = os.path.join(folder, changed)
            kept[path] = read(path)
            shutil.copyfile(os.path.join(HERE, "before", changed), path)
        self.commit(folder, "2026-10-05T09:12:00+00:00", "A greenhouse of plants and when each needs water", ".gitignore", ".editorconfig",
                    "nuget.config", "Directory.Build.props", "Directory.Packages.props", "Greenhouse.slnx", "src/Greenhouse.Core/Plant.cs",
                    "src/Greenhouse.Core/WateringPlan.cs", "src/Greenhouse.Core/Sprinkler.cs", "src/Greenhouse.Core/Greenhouse.Core.csproj")
        self.commit(folder, "2026-10-05T15:40:00+00:00", "Tests for the watering plan", "tests")
        self.git(folder, "checkout", "-q", "-b", "forecast")
        self.commit(folder, "2026-10-06T10:05:00+00:00", "How long the rain tank lasts", "src/Greenhouse.Core/Forecast.cs")
        self.commit(folder, "2026-10-06T11:30:00+00:00", "The forecast on the command line", "src/Greenhouse.Cli")
        self.git(folder, "checkout", "-q", "main")
        self.commit(folder, "2026-10-07T09:20:00+00:00", "The greenhouse in a window", "src/Greenhouse.App")
        self.git(folder, "merge", "-q", "--no-ff", "-m", "Merge the tank forecast", "forecast", when="2026-10-07T14:02:00+00:00")
        self.commit(folder, "2026-10-08T16:45:00+00:00", "The greenhouse's page", "web")
        for path, text in kept.items():
            written(path, text)
        self.built(os.path.join(folder, "Greenhouse.slnx"))

    def services(self, top):
        """An Aspire AppHost over a web API on EF Core and SQLite and a worker that calls it each second, its home beside it,
        so the CLI's bundle its build unpacks never goes into the person's ~/.aspire; the AppHost asks the window nothing,
        where a dialog would say no development certificate is trusted there."""
        folder, home = os.path.join(top, "GreenhouseServices"), os.path.join(top, "home")
        copied("services", folder)
        os.makedirs(home)
        changed_json(os.path.join(folder, "src/Greenhouse.AppHost/Properties/launchSettings.json"), lambda launch: launch["profiles"]["http"]
                     ["environmentVariables"].update(HOME=home, ASPIRE_INTERACTIVITY_ENABLED="false"))
        # The API's database as DB Deck finds it before any run: the file its connection string names, as EF Core makes it.
        run(["sqlite3", os.path.join(folder, "src/Greenhouse.Api/greenhouse.db")], self.env, given=read(os.path.join(HERE, "greenhouse.sql")))
        self.git(folder, "init", "-q", "-b", "main")
        self.commit(folder, "2026-10-12T09:30:00+00:00", "The greenhouse's API and the sensors that ask it", ".", ":!src/Greenhouse.AppHost")
        self.commit(folder, "2026-10-13T10:15:00+00:00", "Both run by an Aspire AppHost", "src/Greenhouse.AppHost")
        self.built(os.path.join(folder, "GreenhouseServices.slnx"), HOME=home, ASPIRE_HOME=os.path.join(home, ".aspire"))

    def game(self, top, more=False):
        """The Greenhouse as a Godot game in C# and GDScript, on the Godot found."""
        folder, home = os.path.join(top, "GreenhouseGame"), os.path.join(top, "home")
        os.makedirs(home)
        copied("godot", folder)
        if more:
            copied("godot-more", folder)
            shutil.copytree(os.path.join(self.gut(), "addons", "gut"), os.path.join(folder, "addons", "gut"))
        version = self.godot_version(home)
        for name, mark, said in (("project.godot", "@FEATURES@", version.rsplit(".", 1)[0] if version.count(".") > 1 else version), ("Greenhouse.csproj", "@VERSION@", version)):
            template = os.path.join(folder, name + ".in")
            written(os.path.join(folder, name), read(template).replace(mark, said))
            os.remove(template)
        written(os.path.join(folder, "nuget.config"), '<?xml version="1.0" encoding="utf-8"?>\n<configuration>\n  <packageSources>\n    <clear />\n'
                f'    <add key="godot" value="{self.godot_packages()}" />\n  </packageSources>\n</configuration>\n')
        self.git(folder, "init", "-q", "-b", "main")
        self.commit(folder, "2026-10-20T09:00:00+00:00", "The greenhouse as a game: its benches, sprinkler and rain tank", ".")
        self.built(os.path.join(folder, "Greenhouse.csproj"))

    def more(self, top):
        """The game given godot-more/ (a script, a shader and GUT tests) and GUT's addon, apart from the game's own sample, whose
        scenes' Explorer lists none of them."""
        self.game(top, more=True)

    def gut(self):
        """GUT at its commit, fetched once; only its addon goes into the game."""
        clone = os.path.join(self.work, "gut", GUT)
        if not os.path.isfile(os.path.join(clone, "addons", "gut", "plugin.cfg")):
            shutil.rmtree(clone, ignore_errors=True)
            run(["git", "init", "-q", clone], self.env)
            self.git(clone, "fetch", "-q", "--depth", "1", "https://github.com/bitwes/Gut", GUT)
            self.git(clone, "checkout", "-q", "FETCH_HEAD", "--", "addons/gut")
        return clone

    def web(self, top):
        """A WebAssembly Blazor Web App given blazor/'s page, debugged in a headless Chromium."""
        folder = os.path.join(top, "GreenhouseWeb")
        os.makedirs(folder)
        shutil.copyfile(os.path.join(HERE, "blazor", "nuget.config"), os.path.join(folder, "nuget.config"))
        run(["dotnet", "new", "blazor", "-n", "Greenhouse.Web", "-o", folder, "--interactivity", "WebAssembly", "--no-https"], self.env)
        shutil.copyfile(os.path.join(HERE, "blazor", "Benches.razor"), os.path.join(folder, "Greenhouse.Web.Client", "Pages", "Benches.razor"))
        changed_json(os.path.join(folder, "Greenhouse.Web/Properties/launchSettings.json"), lambda launch: launch["profiles"]["http"]
                     .update(applicationUrl="http://localhost:5173", launchUrl="benches", launchBrowser=False))
        run(["dotnet", "new", "gitignore", "-o", folder], self.env)
        self.git(folder, "init", "-q", "-b", "main")
        self.commit(folder, "2026-10-22T09:00:00+00:00", "The greenhouse's benches on the web", ".")
        self.built(os.path.join(folder, "Greenhouse.Web", "Greenhouse.Web.csproj"))

    def mobile(self, top):
        """.NET MAUI's template given maui/'s page, for iOS and Mac Catalyst alone, since its Android head would need a JDK, whose
        lack a banner would say over the picture where none is installed; restored and left unbuilt, as the scene's Build for
        XAML Preview builds it for no platform."""
        folder = os.path.join(top, "GreenhouseMobile")
        os.makedirs(folder)
        shutil.copyfile(os.path.join(HERE, "maui", "nuget.config"), os.path.join(folder, "nuget.config"))
        run(["dotnet", "new", "maui", "-n", "Greenhouse.Mobile", "-o", folder, "--no-restore"], self.env)
        project = os.path.join(folder, "Greenhouse.Mobile.csproj")
        text = re.sub(r"<TargetFrameworks>(net[0-9.]*)-android</TargetFrameworks>", r"<TargetFrameworks>\1-ios;\1-maccatalyst</TargetFrameworks>", read(project))
        text = "".join(line for line in text.splitlines(True) if "IsOSPlatform('linux')" not in line)
        if "-android" in text:
            raise Failed(f"the MAUI template's frameworks are no longer as the maui scene expects them: {project}")
        written(project, text)
        run(["dotnet", "restore", project, "-nologo", "-v:q"], self.env)
        for name in os.listdir(os.path.join(HERE, "maui")):
            if name.endswith((".xaml", ".cs")):
                shutil.copyfile(os.path.join(HERE, "maui", name), os.path.join(folder, name))
        self.git(folder, "init", "-q", "-b", "main")
        self.commit(folder, "2026-11-02T09:00:00+00:00", "The greenhouse's plants on a phone", ".")

    def creeps(self, top):
        """The godot-game scene's game, Squash the Creeps (3D) with C#, copied out of its clone, on the Godot found's GodotSharp and
        nuget.org's reference packs, built and imported once."""
        clone, home = os.path.join(self.work, "clones", "godot-demo-projects"), os.path.join(top, "home")
        folder = os.path.join(top, "SquashTheCreeps")
        os.makedirs(home)
        if not os.path.isfile(os.path.join(clone, "mono/squash_the_creeps/project.godot")) or self.git(clone, "rev-parse", "HEAD").strip() != CREEPS:
            shutil.rmtree(clone, ignore_errors=True)
            run(["git", "init", "-q", clone], self.env)
            self.git(clone, "sparse-checkout", "set", "--no-cone", "/mono/squash_the_creeps/")
            self.git(clone, "fetch", "-q", "--depth", "1", "--filter=blob:none", "https://github.com/godotengine/godot-demo-projects", CREEPS)
            self.git(clone, "checkout", "-q", "FETCH_HEAD")
        shutil.copytree(os.path.join(clone, "mono", "squash_the_creeps"), folder)
        project = os.path.join(folder, "Squash the Creeps (3D).csproj")
        written(project, re.sub(r'Godot\.NET\.Sdk/[0-9.]*"', f'Godot.NET.Sdk/{self.godot_version(home)}"', read(project)))
        written(os.path.join(folder, "nuget.config"), f"""<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="godot" value="{self.godot_packages()}" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="godot">
      <package pattern="Godot*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
""")
        self.git(folder, "init", "-q", "-b", "main")
        written(os.path.join(folder, ".git", "info", "exclude"), ".godot/\nbin/\nobj/\n*.user\nnuget.config\n")
        self.git(folder, "add", "--", ".")
        self.git(folder, "commit", "-q", "-m", f"Squash the Creeps (3D) with C#, godot-demo-projects at {CREEPS[:9]}", when="2026-10-25T09:00:00+00:00",
                 GIT_AUTHOR_NAME="Godot Engine contributors", GIT_AUTHOR_EMAIL="demos@godotengine.example",
                 GIT_COMMITTER_NAME="Godot Engine contributors", GIT_COMMITTER_EMAIL="demos@godotengine.example")
        self.built(project)
        run([self.found_godot(), "--headless", "--path", folder, "--import"], {**self.env, **godot_home(home), "SDL_JOYSTICK_HIDAPI": "0"})

    # What a sample is kept by: what it is made of, and the files its making left.

    SOURCES = {"greenhouse": ("sample", "before"), "services": ("services",), "game": ("godot",), "more": ("godot", "godot-more"),
               "web": ("blazor",), "mobile": ("maui",), "creeps": ()}

    def key(self, name):
        """What the sample is made of, by its content: its folders beside this file, this file, the SDK and the Godot."""
        made = hashlib.sha256()
        places = [os.path.abspath(__file__), os.path.join(HERE, "greenhouse.sql")]
        for source in self.SOURCES[name]:
            for at, folders, names in os.walk(os.path.join(HERE, source)):
                folders.sort()
                places += [os.path.join(at, file) for file in sorted(names)]
        for place in places:
            with open(place, "rb") as f:
                made.update(os.path.relpath(place, HERE).encode() + b"\0" + hashlib.sha256(f.read()).digest())
        made.update(run(["dotnet", "--version"], self.env, cwd=HERE).encode())
        if name in ("game", "more", "creeps"):
            made.update(f"{self.found_godot()} {os.path.getmtime(self.found_godot())}".encode())
        return made.hexdigest()

    def files(self, top):
        """Every file under a sample's folder but its git's, by its path there, with its size."""
        return {os.path.relpath(os.path.join(at, name), top): os.lstat(os.path.join(at, name)).st_size
                for at, _, names in os.walk(top) for name in names}

    def folder(self, name, number):
        return os.path.join(self.root, f"{name}-{number:03}")

    def ready(self, name):
        """The sample's folder, made where it is not there as its sources now make it, whole."""
        kept, record = self.folder(name, 0), os.path.join(self.root, f"{name}.json")
        key = self.key(name)
        if os.path.isfile(record):
            held = json.loads(read(record))
            if held["key"] == key and os.path.isdir(self.env["NUGET_PACKAGES"]) and self.files(kept) == held["files"]:
                return kept
            os.remove(record)
        made = self.folder(name, 1 if name in FIXED else 0)
        for folder in {kept, made}:
            shutil.rmtree(folder, ignore_errors=True)
        os.makedirs(made)
        getattr(self, name)(made)
        if made != kept:
            cloned(made, kept)
        files = self.files(kept)
        naming = [] if name in FIXED else [path for path in files if names(os.path.join(kept, path), os.path.basename(kept).encode())]
        written(record, json.dumps({"key": key, "files": files, "naming": naming}))
        return kept

    def take(self, name, number):
        """A copy of the sample for one picture's window, everything in it naming the copy's own folder."""
        kept, top = self.folder(name, 0), self.folder(name, 1 if name in FIXED else number)
        shutil.rmtree(top, ignore_errors=True)
        cloned(kept, top)
        for path in json.loads(read(os.path.join(self.root, f"{name}.json")))["naming"]:
            whole = os.path.join(top, path)
            stood = os.stat(whole)
            with open(whole, "rb") as f:
                held = f.read()
            with open(whole, "wb") as f:
                f.write(held.replace(os.path.basename(kept).encode(), os.path.basename(top).encode()))
            os.utime(whole, ns=(stood.st_atime_ns, stood.st_mtime_ns))
        return top


def names(path, folder):
    """Whether a file's bytes name a folder."""
    if os.path.islink(path):
        return False
    with open(path, "rb") as f:
        return folder in f.read()


def godot_home(home):
    """The variables under which a Godot keeps everything it writes for a person in home."""
    return {"HOME": home, "XDG_CONFIG_HOME": os.path.join(home, ".config"), "XDG_DATA_HOME": os.path.join(home, ".local/share"),
            "XDG_CACHE_HOME": os.path.join(home, ".cache")}


def cloned(source, folder):
    """A folder copied whole in one call, its files' blocks shared until either is written (APFS), their times kept."""
    libc = ctypes.CDLL(None, use_errno=True)
    if libc.clonefile(os.fsencode(source), os.fsencode(folder), 0) != 0:
        subprocess.run(["cp", "-cRp", source, folder], check=True)


def all_ready(samples, names, at_once=3):
    """Each sample's folder by its name, in the background: a future each."""
    pool = concurrent.futures.ThreadPoolExecutor(max_workers=at_once)
    made = {name: pool.submit(samples.ready, name) for name in names}
    pool.shutdown(wait=False)
    return made
