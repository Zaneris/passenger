#!/usr/bin/env python3
"""The site's pictures, site/images/[LANGUAGE/]<scene>-<dark|light>.webp, retaken after just build on macOS with libwebp:
every headless scene when none is named, a page's main scene in English and each language the site has, the rest in
English, or the languages named alone. A scene is one window (SCENES), set up once over a copy of its sample
(samples.py) and pictured in each theme and language in turn; several windows run at once, each picture encoded as it
is taken and put in the site only where it shows another thing than the committed one, which the end lists.
--compare-starts takes none for the site: it lists what a window changed to each theme, look and language draws
otherwise than one started in it. godot-game (on the screen, game.py), html-preview and winforms (the Windows VM,
vm-shots.sh) and first-start (just first-start-shots) are taken only when named."""
import argparse
import atexit
import concurrent.futures
import dataclasses
import fcntl
import glob
import hashlib
import importlib.util
import json
import os
import re
import shlex
import shutil
import signal
import subprocess
import sys
import tempfile
import threading
import time

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("samples", os.path.join(HERE, "samples.py"))
samples = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = samples
_spec.loader.exec_module(samples)
_spec = importlib.util.spec_from_file_location("pictures", os.path.join(HERE, "pictures.py"))
pictures = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = pictures
_spec.loader.exec_module(pictures)
ROOT = os.path.realpath(os.path.join(HERE, "..", ".."))
_spec = importlib.util.spec_from_file_location("test_run", os.path.join(ROOT, "tools", "test-run.py"))
test_run = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = test_run
_spec.loader.exec_module(test_run)
BUILD = os.path.join(ROOT, "artifacts", "bin", "Passenger.App", "debug")
WORK = os.path.join(ROOT, "artifacts", "site-shots")
IMAGES = os.path.join(ROOT, "site", "images")
# The site's languages beside English, as tools/site-words holds a translation of its pages for each.
TRANSLATED = sorted(os.path.basename(path)[len("site."):-len(".xlf")] for path in glob.glob(os.path.join(ROOT, "tools", "site-words", "site.*.xlf")))
THEMES = ("dark", "light")
# Every look, in the picker's order (passenger-themes' as tests/Passenger.Tests/Themes lists them); those with no light look.
LOOKS = ("Passenger", "Cubicle", "Harbour", "Sorbet", "Nocturne", "Saffron", "Bonbon", "Ledger", "Slate", "Orbit", "Nightjar", "Moss", "Phosphor")
DARK_ONLY = ("Nocturne", "Slate", "Nightjar")
# Seen by someone, so taken only when named: on the screen (game.py) or in the Windows VM (vm-shots.sh).
WINDOWED = ("godot-game", "html-preview", "winforms")


@dataclasses.dataclass(frozen=True)
class Scene:
    """One of the site's pictures: the steps that set its window up, each waiting for what it brings; what the picture must show,
    held just before it is taken (--wait-for's words); the sample and what of it Passenger opens; the steps after each change of
    theme or language; main, a page's first picture, in every language; apart, a window a language, as words its steps leave stay
    in the one they were said in; seconds, about how long its first picture takes, the longest first; port, added to its web servers';
    never, what no picture shows; moving, where a running program's figures stand (X,Y,WIDTH,HEIGHT), alone no new picture."""
    steps: str
    shows: str
    sample: str = "greenhouse"
    opens: str = "Greenhouse/Greenhouse.slnx"
    after: str = "--wait-for still"
    main: bool = False
    apart: bool = False
    seconds: int = 20
    port: int = 0
    never: str = "'no EmptyState' 'no Banner'"
    moving: str = ""


def services(steps, shows, **more):
    return Scene(steps, shows, sample="services", opens="GreenhouseServices/GreenhouseServices.slnx", **more)


def game(steps, shows, sample="game", **more):
    return Scene(steps, shows, sample=sample, opens="GreenhouseGame", **more)


# A step's point is half the picture's pixels.
SCENES = {
    # Completion after a dot, parameters' names before the literals, and the change bars of uncommitted lines.
    "editor": Scene("--file src/Greenhouse.Cli/Program.cs --caret 14:2 --key enter --key enter --type plan --type . --wait-for CompletionPopup/ListBoxItem --wait-for still",
                    "CompletionPopup/ListBoxItem[5]"),
    # At a breakpoint in the library called from the command line's program, resumed twice to day 3's round.
    "debugger": Scene("--file src/Greenhouse.Core/WateringPlan.cs --caret 27:9 --key F9 --click-name DebugButton --wait-for paused "
                      "--key F5 --wait-for paused --key F5 --wait-for paused --hover 180,400 --wait-for still",
                      "'\"rounded: 4.5\"'", moving="600,348,560,36 1056,588,104,60"),
    # The Commit window, then the Git window's log widened past its dates, a commit on the merged branch chosen.
    "git": Scene("--file src/Greenhouse.Core/WateringPlan.cs --caret 26:9 --click 20,95 --key meta+9 --drag 808,600,975,600 "
                 "--click 414,602 --hover 600,700 --wait-for still",
                 "'CommitView/\"dashboard.css\"' 'GitLogView/\"Rosa Field\"'"),
    # The popup's matches across the solution and the first one's preview.
    "find-in-files": Scene("--file src/Greenhouse.Cli/Program.cs --key meta+shift+F --type Litres --wait-for FindInFilesPopup/ListBoxItem[5] --wait-for still",
                           "FindInFilesPopup/ListBoxItem[5]"),
    # The command-line program profiled to its end (about 2 s): its timeline and call tree.
    "profiler": Scene("--file src/Greenhouse.Core/Forecast.cs --click-name app.showProfiler --drag 700,444,700,400 --click-name ProfileButton --wait-for ProfilerView/ListBoxItem[5] --wait-for still",
                      "ProfilerView/ListBoxItem[5]", seconds=25),
    # XAML Preview, then completion from its x:DataType, with nothing typed so the preview stays live.
    "xaml": Scene("--file src/Greenhouse.App/MainWindow.axaml --caret 16:40 --key meta+shift+F12 --click-name app.editor.xamlPreview "
                  "--wait-for XamlPreviewPane/Image --wait-for still --key control+SPACE --wait-for CompletionPopup/ListBoxItem --wait-for still",
                  "XamlPreviewPane/Image CompletionPopup/ListBoxItem", main=True),
    # The hover card of a property used in Directory.Packages.props: its value and where it is set.
    "project-files": Scene("--file Directory.Packages.props --hover 832,214 --wait-for InfoCard --wait-for still",
                           "InfoCard"),
    # TypeScript's completion of a type from another file.
    "web": Scene("--file web/src/dashboard.ts --caret 12:20 --key enter --type plant --type . --wait-for CompletionPopup/ListBoxItem --wait-for still",
                 "CompletionPopup/ListBoxItem[3]"),
    # The app debugged, its summary's TextBlock chosen in the Live Visual Tree and Properties, values inline.
    "live-tree": Scene("--file src/Greenhouse.App/MainWindow.axaml --caret 16:1 --debug Greenhouse.App --wait-for DebugView "
                       "--key meta+shift+F12 --click-name app.showLiveTree --wait-for LiveTreeView/ListBoxItem[10] --click 994,363 "
                       "--click-name app.showProperties --wait-for 'LiveDetailsView/\"FontFamily\"' --hover 600,600 --wait-for still",
                       "LiveTreeView/ListBoxItem[10] 'LiveDetailsView/\"FontFamily\"' '\"Command: \"'", seconds=30),
    # agent.py in the Agent tab debugs the app and clicks its button (the tab saying it ended); the Live tree shows it.
    "agent": Scene(f"--file src/Greenhouse.App/MainWindow.axaml --caret 16:1 --agent 'python3 -I \"{HERE}/agent.py\"' --key meta+shift+F12 "
                   "--click-name app.showLiveTree --wait-for LiveTreeView/ListBoxItem[10] --key meta+control+1 --drag 700,444,700,404 --click-name app.showProperties "
                   "--click 1020,121 " + "--key down " * 11 + "--wait-for 'LiveDetailsView/\"ActualThemeVariant\"' --hover 600,300 --wait-for still",
                   "LiveTreeView/ListBoxItem[3] 'LiveDetailsView/\"ActualThemeVariant\"'", main=True, apart=True, seconds=30),
    # The AppHost debugged, stopped in the API's handler while the sensors run on, beside the Aspire window: each a row and a log.
    "aspire": services("--file src/Greenhouse.Api/Program.cs --caret 32:9 --key F9 --click 16,50 --drag 20,362,900,640 --click-name DebugButton "
                       "--wait-for paused --wait-for AspireView/ListBoxItem[2] --drag 600,600,585,600 --drag 815,640,778,640 --click 921,531 "
                       "--drag 700,444,700,372 --hover 900,120 --wait-for still",
                       "'AspireView/\"sensors\"[2]' '\"thirsty: Count = 0\"'", main=True, seconds=60),
    # The AppHost run, the sensors asking the API each second: the Requests window, thirsty-plants marked N+1.
    "requests": services("--file src/Greenhouse.Api/Program.cs --caret 31:9 --click 16,50 --click-name RunButton --wait-for AspireView/ListBoxItem[2] "
                         "--click-name app.showRequests --click 578,463 --drag 700,444,700,290 --wait-for RequestsView/ListBoxItem[12] --hover 900,120",
                         "'RequestsView/\"N+1\"'", after="", seconds=60, port=10),
    # The game's C# beside its scene alone, whose tree Structure shows with each node's script.
    "godot-scene": game("--file Greenhouse.cs --caret 25:5 --click-name app.editor.splitRight --click-name app.goToFile --type main.tscn --wait-for still "
                        "--key enter --click-name app.showStructure --wait-for StructureView/ListBoxItem[5] --middle-click 830,59 --drag 751,400,880,400 --wait-for still",
                        "StructureView/ListBoxItem[5] '\"[gd_scene\"'"),
    # The game run: its scripts' values at their lines as it plays, from its fifth day on.
    "godot-values": game("--file Greenhouse.cs --caret 8:5 --click-name RunButton --wait-for '\"TankLitres: \"' --key meta+shift+F12 --wait-for '\"Day: 5\"' --hover 1000,560",
                         "'\"Day: \"' '\"TankLitres: \"'", after="", main=True, seconds=30, moving="510,298,180,24 478,466,100,24 535,528,190,24 322,592,120,24"),
    # The game run: its scene's nodes as they are in the Live tree, a plant chosen, its values in Properties.
    "godot-live-tree": game("--file plant.gd --caret 6:1 --click-name RunButton --wait-for LiveTreeView/ListBoxItem --key meta+shift+F12 --click-name app.showLiveTree "
                            "--wait-for LiveTreeView/ListBoxItem[2] --wait-for LiveTreeView/Button.link --drag 859,400,740,400 --click 900,168 --key right --wait-for LiveTreeView/ListBoxItem[4] --key down --key down --key right "
                            "--wait-for LiveTreeView/ListBoxItem[8] --key down --key down --click-name app.showProperties --wait-for 'LiveDetailsView/\"Members/moisture\"' --hover 600,640",
                            "'LiveDetailsView/\"Members/moisture\"' '\"moisture: \"'", after=""),
    # Profiled past its start: C#'s hot path open to Forecast, then GDScript's root, its heaviest opened at its line.
    "godot-profile": game("--file Greenhouse.cs --caret 1:1 --key meta+shift+F12 --click-name ProfileButton --wait-for '#ProfilerGetSnapshot' --wait 15000 "
                          "--click-name ProfilerGetSnapshot --wait-for ProfilerView/ListBoxItem[5] --click-name app.window.hideSides --drag 700,444,700,160 "
                          "--drag 525,316,1147,316 --wait-for still --click 600,470 --key end --key up --key right --key down --key down --key down --key up --key up "
                          "--key enter --hover 600,100 --wait-for still",
                          "ProfilerView/ListBoxItem[10]", after="", seconds=45),
    # The Blazor Web App debugged, its WebAssembly page stopped in the browser, its fields shown, the Timeline saying it records no browser.
    "blazor-wasm": Scene("--file Greenhouse.Web.Client/Pages/Benches.razor --caret 24:9 --key F9 --click-name DebugButton --wait-for paused "
                         "--click 311,589 --hover 200,420 --wait-for still",
                         "'DebugView/\"tankLitres\"'", sample="web", opens="GreenhouseWeb", never="'no Banner'", seconds=50, moving="768,312,392,24"),
    # Show Usages of the plant's watering interval, every use in the solution in a popup at the caret.
    "usages": Scene("--file src/Greenhouse.Core/Plant.cs --caret 7:20 --click-name app.code.showUsages --wait-for UsagesPopup/ListBoxItem --wait-for still",
                    "UsagesPopup/ListBoxItem[4]"),
    # The app's strings as a table of keys, values and comments.
    "resx": Scene("--file src/Greenhouse.App/Resources/Strings.resx --wait-for still",
                  "CellGrid{RowCount>=9}"),
    # Passenger's own reading of a GDScript, no Godot running: a member's completion, Godot's warning in Problems.
    "gdscript": game("--file rain_gauge.gd --caret 21:27 --click 319,59 --key meta+6 --drag 700,444,700,630 --key meta+6 --key escape "
                     "--key control+SPACE --wait-for CompletionPopup/ListBoxItem --wait-for still",
                     "CompletionPopup/ListBoxItem[5] ProblemsView/ListBoxItem", sample="more"),
    # A shader checked as Godot's compiler checks it, no Godot running: its error in Problems, TIME explained.
    "godot-shader": game("--file leaf.gdshader --caret 8:2 --click 319,59 --key meta+6 --drag 700,444,700,606 --key meta+6 --hover 280,235 "
                         "--wait-for InfoCard --wait-for still",
                         "InfoCard ProblemsView/ListBoxItem", sample="more"),
    # GUT's tests of the plants run in the Unit Tests window, the failed one chosen beside its code and its line.
    "godot-tests": game("--file test/test_plant.gd --caret 1:1 --click 319,59 --click-name app.showTests --wait-for 'TestsView/\"test_plant\"' --click-name app.tests.runAll "
                        "--wait-for 'TestsView/\"3\"' --wait-for still --double-click 300,645 --wait-for still",
                        "'TestsView/\"3\"' 'TestsView/\"test_a_wet_pot_grows_six_leaves\"'", sample="more", seconds=35),
    # The AppHost run, the sensors asking the API each second: the Aspire window's Stats charting the API's metrics, one reading a second.
    "aspire-metrics": services("--file src/Greenhouse.Api/Program.cs --caret 31:9 --click 16,50 --click-name RunButton --wait-for AspireView/ListBoxItem[2] "
                               "--drag 700,444,700,200 --drag 489,500,330,500 --click 82,281 --click 415,285 "
                               "--wait-for AspireView/Sparkline{Count>=50} --hover 200,600",
                               "AspireView/Sparkline{Count>=50}", after="", seconds=100, port=20),
    # A MAUI page beside XAML Preview, built for no platform as a person's Build for XAML Preview builds it.
    "maui": Scene("--file MainPage.xaml --caret 1:1 --key meta+shift+F12 " + "--key down " * 15 + "--key end --click-name app.editor.xamlPreview "
                  "--drag 600,500,740,500 --click-name app.editor.buildForPreview --wait-for XamlPreviewPane/Image --wait-for still",
                  "XamlPreviewPane/Image", sample="mobile", opens="GreenhouseMobile"),
    # Stopped in the sprinkler's first call: the code its values say won't run grayed, the values ahead shown.
    "debug-ahead": Scene("--file src/Greenhouse.Core/Sprinkler.cs --caret 8:9 --key F9 --click-name DebugButton --wait-for paused "
                         "--drag 700,444,700,560 --hover 150,480 --wait-for still",
                         "'\"raining: false\"'", main=True, seconds=30, moving="588,298,572,24"),
    # Recorded, a check typed into the sprinkler throws for the third plant: its card, frames, values and Timeline calls.
    "step-back": Scene("--file src/Greenhouse.Core/Sprinkler.cs --caret 13:9 --key end --key enter --type 'if (minutes > 20)' --key enter --type { --key enter "
                       "--type 'throw new InvalidOperationException($\"{plant.Name} needs {minutes} minutes, more than one run gives\");' "
                       "--click 16,50 --click-name DebugButton --wait-for paused --hover 600,100 --wait-for still",
                       "ExceptionCard '\"minutes: 24\"'", main=True, seconds=35),
    # DB Deck over the API's SQLite database, found in its appsettings.json: the Plants table's rows.
    "db-deck": services("--file src/Greenhouse.Api/appsettings.json --click-name app.showDatabase --wait-for '\"Greenhouse\"' --click 16,50 "
                        "--click 990,123 --key right --wait-for DatabaseExplorer/ListBoxItem[2] --click 1020,147 --key right --wait-for '\"Plants\"' --double-click 1040,171 "
                        "--wait-for '#DatabaseTabResults' --hover 600,700 --wait-for still",
                        "'CellGrid#DatabaseTabResults{RowCount>=6}'", main=True),
}
# The scene of the page on languages is debug-ahead's in German, as Settings' Language puts it.
GERMAN = ("languages", "debug-ahead", "de")


@dataclasses.dataclass(frozen=True)
class Shot:
    """One capture: a scene in a theme and a language, or the themes scene (first-start's too) in a look."""
    scene: str
    theme: str
    language: str = "en"
    look: str = "Passenger"

    def png(self, kind="png"):
        """Where it is captured: png, for the site; changed and started, the two sides of --compare-starts."""
        named = self.look.lower().replace(" ", "-") if self.scene in LOOKED else self.scene
        path = os.path.join(WORK, kind, self.scene if self.scene in LOOKED else self.language, f"{named}-{self.theme}.png")
        os.makedirs(os.path.dirname(path), exist_ok=True)
        return path


# The scenes taken in each look, whose pictures are named by it.
LOOKED = ("themes", "first-start")


@dataclasses.dataclass
class Window:
    """One Passenger to run: the sample whose copy it works in and what of it it opens, the steps that set it up and those after
    each change, the shots it is changed to in turn, started in the first of them, and what each must show; about how many
    seconds it takes, and what its services' ports are moved by."""
    name: str
    sample: str
    opens: str
    steps: str
    after: str
    shots: list
    shows: str
    kind: str = "png"
    size: str = "1200x750"
    scale: str = "2"
    seconds: int = 20
    port: int = 0

    def command(self, passenger, folder):
        first = self.shots[0]
        command = [passenger, os.path.join(folder, self.opens), "--theme", first.theme, "--look", first.look.lower(), "--language", first.language,
                   "--size", self.size, "--scale", self.scale, *(FLAGS if first.scene != "first-start" else []), *shlex.split(self.steps)]
        for at, shot in enumerate(self.shots):
            before = self.shots[at - 1] if at > 0 else shot
            command += ["--set-language", shot.language] if shot.language != before.language else []
            command += ["--set-look", shot.look.lower()] if shot.look != before.look else []
            command += ["--set-theme", shot.theme] if shot.theme != before.theme else []
            command += shlex.split(self.after) if at > 0 else []
            for shown in shlex.split(self.shows):
                command += ["--wait-for", shown]
            command += ["--picture" if at < len(self.shots) - 1 else "--screenshot", shot.png(self.kind)]
        return command


def environment():
    """What every program of a run starts with: everything the samples' tools write goes under artifacts/site-shots, git reads an
    empty configuration, and what a picture shows is the same wherever it is taken."""
    for folder in ("home", "nuget", "npm", "png", "webp", "logs"):
        os.makedirs(os.path.join(WORK, folder), exist_ok=True)
    for file in ("gitconfig", "npm/npmrc"):
        samples.written(os.path.join(WORK, file), "")
    return {**os.environ,
            "DOTNET_CLI_HOME": os.path.join(WORK, "home"),
            "NUGET_PACKAGES": os.path.join(WORK, "nuget", "packages"),
            "NUGET_HTTP_CACHE_PATH": os.path.join(WORK, "nuget", "http-cache"),
            "NUGET_PLUGINS_CACHE_PATH": os.path.join(WORK, "nuget", "plugins-cache"),
            "npm_config_cache": os.path.join(WORK, "npm", "cache"),
            "npm_config_userconfig": os.path.join(WORK, "npm", "npmrc"),
            "GIT_CONFIG_GLOBAL": os.path.join(WORK, "gitconfig"),
            "GIT_CONFIG_NOSYSTEM": "1",
            "DOTNET_CLI_TELEMETRY_OPTOUT": "1",
            "DOTNET_NOLOGO": "1",
            # A home the SDK has not run in has it write every installed workload pack's record again.
            "DOTNET_SKIP_WORKLOAD_INTEGRITY_CHECK": "true",
            "AVALONIA_TELEMETRY_OPTOUT": "1",
            "ASPIRE_CLI_TELEMETRY_OPTOUT": "1",
            # The sample's Avalonia app draws its window off-screen (its Program.cs), so nothing shows while a picture is taken.
            "GREENHOUSE_HEADLESS": "1",
            # The log shows its fixed times as they are wherever the pictures are taken.
            "TZ": "UTC",
            # A caret stands shown, as a system with no caret blink asks, so no picture catches it between blinks.
            "PASSENGER_SYSTEM_MOTION": "full,blink=none"}


class Run:
    """A run of the script: its samples, the windows it runs at once, and what became of each picture."""

    def __init__(self, at_once):
        self.env = environment()
        # The samples' copies stand apart from another checkout's, under a canonical path, as MSBuild and Roslyn report one.
        root = os.path.join(os.path.realpath(tempfile.gettempdir()), "passenger-site-shots", hashlib.sha256(ROOT.encode()).hexdigest()[:12])
        self.samples = samples.Samples(self.env, root, WORK)
        # What the run alone writes (each window's state and services' home), short as macOS's socket paths ask, gone at its end.
        self.own = tempfile.mkdtemp(prefix="pss.", dir="/private/tmp")
        atexit.register(shutil.rmtree, self.own, ignore_errors=True)
        # Run from a clone of the build, so building Passenger meanwhile changes no file under a window.
        samples.cloned(BUILD, os.path.join(self.own, "app"))
        self.passenger = os.path.join(self.own, "app", "Passenger")
        self.at_once = at_once
        self.passengers = set()
        signal.signal(signal.SIGTERM, self.stopped)
        self.encoders = concurrent.futures.ThreadPoolExecutor(max_workers=4)
        self.encodes = []
        self.lock = threading.Lock()
        self.number = 0
        self.failures = []
        self.changed = []
        self.kept = 0
        self.began = time.monotonic()

    def say(self, words):
        with self.lock:
            print(f"site-shots: {words}", flush=True)

    def seconds(self):
        return time.monotonic() - self.began

    def stopped(self, *_):
        """Asked to end, the run ends its windows first, each with the programs it started."""
        for passenger in list(self.passengers):
            passenger.terminate()
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline and any(passenger.poll() is None for passenger in list(self.passengers)):
            time.sleep(0.2)
        shutil.rmtree(self.own, ignore_errors=True)
        os._exit(143)

    # The windows.

    def windows(self, windows, captured):
        """Runs windows, as many at once as asked, the longest first of those whose sample is ready; captured is told each shot as it
        is taken."""
        left = sorted(windows, key=lambda window: -window.seconds)
        self.say(f"{len(left)} windows, {self.at_once} at once")
        ready = samples.all_ready(self.samples, dict.fromkeys(window.sample for window in left))
        for name, made in ready.items():
            made.add_done_callback(lambda _, name=name: self.say(f"{name}'s sample stands after {self.seconds():.0f} s"))
        # A kept sample stands at once, so the longest window of them all goes first, not of the first one looked at.
        concurrent.futures.wait(ready.values(), timeout=1)
        pool = concurrent.futures.ThreadPoolExecutor(max_workers=self.at_once)
        running = {}
        while left or running:
            while len(running) < self.at_once and (window := self.next(left, ready, [w.sample for w in running.values()])):
                left.remove(window)
                if (error := ready[window.sample].exception()) is not None:
                    self.fail(window.name, error)
                    continue
                running[pool.submit(self.window, window, captured)] = window
            waited = [*running, *(ready[window.sample] for window in left if not ready[window.sample].done())]
            done, _ = concurrent.futures.wait(waited, return_when=concurrent.futures.FIRST_COMPLETED)
            for ended in done:
                if (window := running.pop(ended, None)) and (error := ended.exception()) is not None:
                    self.fail(window.name, error)
        pool.shutdown()

    def next(self, left, ready, worked_in):
        """The longest window left whose sample is ready, and not worked in where it stands in one place."""
        return next((window for window in left if ready[window.sample].done() and not (window.sample in samples.FIXED and window.sample in worked_in)), None)

    def fail(self, name, error):
        self.failures.append(name)
        self.say(f"{name} failed: {error}")

    def window(self, window, captured):
        """One Passenger over a copy of its sample and a fresh state (layout, breakpoints, logs) of its own, to its end."""
        began = time.monotonic()
        with self.lock:
            self.number += 1
            number = self.number
        own = os.path.join(self.own, f"{number:03}")
        # A profile's snapshot is named by its state's folder, so every one is named for the sample.
        state = os.path.join(own, "Greenhouse")
        # A Terminal a theme's layout opens reads this prompt, its folder alone, in place of the system's, which names the person.
        samples.written(os.path.join(state, "zsh", ".zshrc"), "PROMPT='%1~ %# '\n")
        top = self.samples.take(window.sample, number)
        log = os.path.join(WORK, "logs", f"{window.name}.log")
        command, opened = window.command(self.passenger, top), os.path.join(top, window.opens)
        # The themes scene opens a copy of the solution file named after its look, so its title bar and Solution view name it.
        if not os.path.exists(opened):
            shutil.copyfile(os.path.join(top, SCENES["editor"].opens), opened)
        left, taken = {shot.png(window.kind): shot for shot in window.shots}, []
        try:
            with open(log, "w", encoding="utf-8") as errors:
                errors.write(shlex.join(command) + "\n")
                errors.flush()
                passenger = subprocess.Popen(command, env={**self.env, **self.homes(window, top, own), "PASSENGER_SETTINGS": state},
                                             stdout=subprocess.PIPE, stderr=errors, text=True, encoding="utf-8", errors="replace")
                self.passengers.add(passenger)
                for line in passenger.stdout:
                    if (told := re.match(r"screenshot: (.*\.png) after ", line)) and (shot := left.pop(told.group(1), None)):
                        taken.append(time.monotonic() - began)
                        captured(shot)
                passenger.wait()
                self.passengers.discard(passenger)
            if passenger.returncode != 0 or left:
                raise samples.Failed(f"Passenger ended with {passenger.returncode}, {len(left)} of its {len(window.shots)} pictures not taken: "
                                     + samples.read(log).split("\n", 1)[1].strip()[-1500:])
            more = f", {len(taken) - 1} more {(taken[-1] - taken[0]) / (len(taken) - 1):.1f} s apart" if len(taken) > 1 else ""
            self.say(f"{window.name}: {time.monotonic() - began:.0f} s, the first picture after {taken[0]:.0f} s{more}, done at {self.seconds():.0f} s")
        finally:
            shutil.rmtree(top, ignore_errors=True)

    def homes(self, window, top, own):
        """The homes a sample's programs keep to, never the person's: an AppHost's, whose sockets ask for a short path, and a
        Godot's; each web server's port moved apart from another window's, neither a change the Commit window counts."""
        kept, home = os.path.join(top, "home"), os.path.join(own, "home")
        if window.sample in ("services", "web"):
            folder = os.path.join(top, os.path.dirname(window.opens) or window.opens)
            settings = glob.glob(os.path.join(folder, "**", "Properties", "launchSettings.json"), recursive=True)
            for path in settings:
                moved = re.sub(r"(?<=localhost:)\d+", lambda port: str(int(port.group()) + window.port), samples.read(path))
                samples.written(path, moved.replace(kept, home))
            self.samples.git(folder, "update-index", "--assume-unchanged", "--", *settings)
        if window.sample == "services":
            samples.cloned(kept, home)
            return {"HOME": home, "ASPIRE_HOME": os.path.join(home, ".aspire")}
        return {"PASSENGER_GODOT_HOME": kept, "GODOT": self.samples.found_godot()} if window.sample in ("game", "more") else {}

    # The pictures.

    def put(self, name, make, moving=()):
        """A picture of the site's, by its path in site/images, made in the background by make into the file it is given: put in the
        site where it shows another thing outside its moving boxes than the committed one, which stays where it does not."""
        def putting():
            made, there = os.path.join(WORK, "webp", name), os.path.join(IMAGES, name)
            os.makedirs(os.path.dirname(made), exist_ok=True)
            os.makedirs(os.path.dirname(there), exist_ok=True)
            make(made)
            committed = subprocess.run(["git", "-C", ROOT, "show", f"HEAD:site/images/{name}"], capture_output=True)
            before = made + ".committed"
            apart = 1.0, None
            if committed.returncode == 0:
                with open(before, "wb") as f:
                    f.write(committed.stdout)
                apart = pictures.shown_apart(made, before, moving)
            shutil.copyfile(made if apart else before, there)
            with self.lock:
                if apart:
                    self.changed.append((name, *apart))
                else:
                    self.kept += 1
        self.encodes.append(self.encoders.submit(putting))

    def ended(self):
        """What the run came to, said once its last picture is encoded; whether every picture was taken."""
        for encode in self.encodes:
            if (error := encode.exception()) is not None:
                self.fail("an encode", error)
        for name, share, box in sorted(self.changed):
            self.say(f"{name} is another picture than the committed one, if there is one" if box is None else f"{name} differs from the committed one in {share:.1%} of it, within {box[2]}x{box[3]} at {box[0]},{box[1]}")
        counted = f"{len(self.changed)} pictures changed and {self.kept} as committed, " if self.changed or self.kept else ""
        self.say(f"{counted}in {int(self.seconds() // 60)} min {self.seconds() % 60:.0f} s" + (f"; NOT TAKEN: {', '.join(self.failures)}" if self.failures else ""))
        return not self.failures


# macOS's window buttons drawn in, which a capture has none of.
FLAGS = shlex.split(os.environ.get("SITE_SHOTS_FLAGS", "--window-buttons"))


# About how many seconds a window takes for each picture after its first, most of them the C# server's start in another language.
EACH = 3


def scene_windows(name, languages, themes):
    """The windows a scene is pictured in: one changed to each language in turn, each in every theme, or one a language."""
    scene, windows = SCENES[name], []
    for taken in [[language] for language in languages] if scene.apart else [languages]:
        shots, turned = [], list(themes)
        for language in taken:
            shots += [Shot(name, theme, language) for theme in turned]
            turned.reverse()
        windows.append(Window("-".join([name, *taken[:scene.apart]]), scene.sample, scene.opens, scene.steps, scene.after, shots, f"{scene.shows} {scene.never}",
                              seconds=scene.seconds + EACH * len(shots), port=scene.port))
    return windows


def look_windows(scene, looks, themes, named=False, **more):
    """The sample's window in each look, pictured in each theme it has: the class's doc comment, keywords, types, a lambda and
    numbers in the editor, the Explorer beside it. Where named, each opens a solution file named after its look."""
    shots = [[Shot(scene, theme, look=look) for theme in themes if theme == "dark" or look not in DARK_ONLY] for look in looks]
    return [Window(f"{scene}-{taken[0].look}", "greenhouse", f"Greenhouse/{taken[0].look if named else 'Greenhouse'}.slnx",
                   "--file src/Greenhouse.Core/WateringPlan.cs --caret 4:21 --wait-for still", "--wait-for still", taken, "'\"WateringPlan\"' 'no Banner'", **more) for taken in shots if taken]


# The themes scene at a size its words still read at, scaled down to a page's width.
THEMES_SIZE = {"size": "960x546"}


def site(options, scenes):
    """The site's pictures of the scenes named, each with the languages it is taken in."""
    run = Run(options.at_once)
    windows = []
    for name, languages in scenes.items():
        windows += look_windows(name, LOOKS, options.themes, named=True, **THEMES_SIZE) if name == "themes" else scene_windows(name, languages, options.themes)
    frames = [shot for window in windows for shot in window.shots if shot.scene == "themes"]
    taken = set()

    def captured(shot):
        if shot.scene != "themes":
            name, moving = f"{shot.scene}-{shot.theme}.webp", [[2 * int(side) for side in box.split(",")] for box in SCENES[shot.scene].moving.split()]
            run.put(name if shot.language == "en" else os.path.join(shot.language, name), lambda made: pictures.encoded(shot.png(), made), moving)
            if (shot.scene, shot.language) == GERMAN[1:]:
                run.put(f"{GERMAN[0]}-{shot.theme}.webp", lambda made: pictures.encoded(shot.png(), made), moving)
            return
        if shot.look == LOOKS[0]:
            # Passenger's own look still, for those who ask for less motion.
            run.put(f"themes-still-{shot.theme}.webp", lambda made: pictures.encoded(shot.png(), made))
        with run.lock:
            taken.add(shot)
            whole = [frame.png() for frame in frames if frame.theme == shot.theme] if all(frame in taken for frame in frames if frame.theme == shot.theme) else None
        if whole:
            run.put(f"themes-{shot.theme}.webp", lambda made: pictures.animated(whole, made))
    run.windows(windows, captured)
    return run.ended()


def why_not_mobile():
    """Why this Mac cannot take the maui scene, whose window would say so in a banner: the Xcode its iOS workload builds with, by
    the newest pack .NET holds, is not the one installed; None where it can."""
    host = os.path.realpath(shutil.which("dotnet"))
    packs = [tuple(map(int, found.group(1).split("."))) for name in os.listdir(os.path.join(os.path.dirname(host), "packs")) if (found := re.fullmatch(r"Microsoft\.iOS\.Sdk\.net[\d.]+_(\d+\.\d+)", name))]
    if not packs:
        return "the iOS workload is not installed (dotnet workload install maui)"
    wants, said = ".".join(map(str, max(packs))), subprocess.run(["xcodebuild", "-version"], capture_output=True, text=True).stdout
    holds = re.search(r"Xcode (\d+(?:\.\d+)?)", said)
    return None if holds and holds.group(1) == wants else f"the iOS workload builds with Xcode {wants}, and {holds.group(0) if holds else 'none'} is installed"


def compare_starts(options, scenes):
    """Each scene pictured in one window changed to every theme and language it is taken in, and the themes scene's in every look,
    then from a window started in each: what differs is what a person whose theme or language changes sees wrong. A running
    program's figures move by themselves, so what differs between two windows started alike is passed over."""
    run, windows, alike = Run(options.at_once), [], {}
    for kind in ("changed", "started"):
        shutil.rmtree(os.path.join(WORK, kind), ignore_errors=True)
    for name, languages in scenes.items():
        if name == "themes":
            worn = look_windows(name, LOOKS, options.themes, **THEMES_SIZE)
            changed = [dataclasses.replace(worn[0], shots=[shot for window in worn for shot in window.shots], seconds=90)]
        else:
            changed = scene_windows(name, languages, options.themes)
        for window in changed:
            first = alike.setdefault(name, window.shots[0])
            windows.append(dataclasses.replace(window, name=f"{window.name}-changed", kind="changed"))
            windows += [dataclasses.replace(window, name="-".join([name, shot.look, shot.language, shot.theme, "started"]), shots=[shot], kind="started",
                                            seconds=SCENES[name].seconds if name in SCENES else 20) for shot in window.shots if shot in (first, *window.shots[1:])]
    # Two windows asking for the same ports would never both run, so each has its own.
    windows = [dataclasses.replace(window, port=30 + 5 * at) for at, window in enumerate(windows)]
    run.windows(windows, lambda shot: None)
    taken = [shot for window in windows if window.kind == "changed" for shot in window.shots if os.path.isfile(shot.png("changed")) and os.path.isfile(shot.png("started"))]
    moving = {}
    for shot in (shot for shot in taken if shot in alike.values()):
        places = pictures.places_apart(shot.png("changed"), shot.png("started"))
        moving[shot.scene] = pictures.patches(places)
        if places:
            run.say(f"{shot.scene}: two windows started alike differ at {' '.join(pictures.grouped(places))}, in the steps' points")
    compared, apart = [shot for shot in taken if shot not in alike.values()], 0
    for shot in compared:
        if difference := pictures.differing(shot.png("changed"), shot.png("started"), moving.get(shot.scene, frozenset())):
            apart += 1
            count, box = difference
            run.say(f"{shot.png('changed')} differs from {shot.png('started')} in {count} pixels, within {box[2]}x{box[3]} at {box[0]},{box[1]}")
    run.say(f"{apart} of {len(compared)} pictures of a changed window differ from one of a window started in their theme, look and language")
    return run.ended()


def first_start(options):
    """The first start's tiles (src/Passenger.App/Assets/FirstStart): the sample's window in Passenger's own theme and in each the
    app carries, as wide as a tile draws it at most (FirstStartPictures.Widest) at the largest scale it stays sharp at (Sharpest)
    and lossless, with no window buttons, since a tile is no window of any one system; and the version they are of, which the unit
    tests hold to the app's."""
    out, carried = (os.path.join(ROOT, "src", "Passenger.App", *names) for names in (("Assets", "FirstStart"), ("Theme", "BuiltIn")))
    looks = [LOOKS[0], *(json.loads(samples.read(os.path.join(carried, file)))["name"] for file in json.loads(samples.read(os.path.join(carried, "passenger-themes.json")))["themes"])]
    run = Run(options.at_once)
    run.windows(look_windows("first-start", looks, options.themes, size="960x600", scale="3"), lambda shot: run.encodes.append(
        run.encoders.submit(pictures.lossless, shot.png(), os.path.join(out, os.path.basename(shot.png())[:-len("png")] + "webp"))))
    version = re.search(r"<Version>(.*)</Version>", samples.read(os.path.join(ROOT, "Directory.Build.props"))).group(1)
    samples.written(os.path.join(out, "pictures.json"), json.dumps({"version": version}, indent=2) + "\n")
    return run.ended()


def windowed(name, options):
    """A scene in a window someone could see, each theme in one sitting."""
    env = {**environment(), "SITE_SHOTS_THEMES": " ".join(options.themes)}
    if name != "godot-game":
        subprocess.run([os.path.join(HERE, "vm-shots.sh"), IMAGES, name], env=env, check=True)
        return True
    # Squash the Creeps playing in the Game window; of each theme's pictures, the one SITE_SHOTS_FRAME names is the site's.
    run = Run(1)
    top = run.samples.ready("creeps")
    out, frame = os.path.join(WORK, "png", name), os.environ.get("SITE_SHOTS_FRAME", "6")
    env.update(PASSENGER_GODOT_HOME=os.path.join(top, "home"), GODOT=run.samples.found_godot())
    subprocess.run([sys.executable, "-I", os.path.join(HERE, "game.py"), run.passenger, os.path.join(top, "SquashTheCreeps"), os.path.join(run.own, "game"),
                    "Squash the Creeps (3D)", "Player.cs", "11:5", out, *options.themes], env=env, check=True)
    for theme in options.themes:
        # At the site's width: the window opens at its own size, which the accessibility API cannot change.
        subprocess.run(["sips", "--resampleWidth", "2400", f"{out}-{theme}-{frame}.png", "--out", f"{out}-{theme}.png"], check=True, stdout=subprocess.DEVNULL)
        run.put(f"{name}-{theme}.webp", lambda made, png=f"{out}-{theme}.png": pictures.encoded(png, made))
    return run.ended()


def main():
    known = [*SCENES, "themes", GERMAN[0], *WINDOWED, "first-start"]
    parser = argparse.ArgumentParser(prog="site-shots", description="Retakes passenger-ide.net's pictures.")
    parser.add_argument("scenes", nargs="*", metavar="SCENE", help=f"the scenes to take, every headless one when none is named: {', '.join(known)}")
    parser.add_argument("--language", dest="languages", action="append", choices=["en", *TRANSLATED], help="those languages' pictures alone")
    parser.add_argument("--theme", dest="themes", action="append", choices=THEMES, help="one theme's pictures alone")
    parser.add_argument("--at-once", type=int, help="how many windows run at once (by default as many as just test runs processes: half the processors, as the memory free allows)")
    parser.add_argument("--compare-starts", action="store_true", help="take no picture for the site: compare a window changed to each theme, look and language with one started in it")
    options = parser.parse_args()
    options.themes = options.themes or list(THEMES)
    options.at_once = options.at_once or test_run.default_processes()
    if unknown := [name for name in options.scenes if name not in known]:
        parser.error(f"no scene '{unknown[0]}'; the scenes are {', '.join(known)}")
    if not os.access(os.path.join(BUILD, "Passenger"), os.X_OK):
        parser.error(f"{BUILD} holds no Passenger; run just build first")
    if shutil.which("cwebp") is None:
        parser.error("cwebp is not on the PATH (brew install webp)")
    # Each headless scene with the languages it is taken in: every one for a page's main scene, else English alone.
    asked, taken = options.languages or ["en", *TRANSLATED], {}
    for name in options.scenes or [*SCENES, "themes"]:
        if name in (*SCENES, "themes", GERMAN[0]):
            scene, spoken = (GERMAN[1], [GERMAN[2]]) if name == GERMAN[0] else (name, [language for language in asked if language == "en" or name in SCENES and SCENES[name].main])
            taken[scene] = [*dict.fromkeys([*taken.get(scene, []), *spoken])]
    taken = {name: languages for name, languages in taken.items() if languages}
    apart = [name for name in options.scenes if name in (*WINDOWED, "first-start")]
    if not taken and not apart:
        parser.error(f"{', '.join(asked)} takes none of these scenes' pictures: a page's main scene is taken in each language, the rest in English")
    if "maui" in taken and (why := why_not_mobile()):
        print(f"site-shots: maui's pictures stay as they are: {why}", flush=True)
        del taken["maui"]
    os.makedirs(WORK, exist_ok=True)
    with open(os.path.join(WORK, "lock"), "w", encoding="utf-8") as lock:
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            print("site-shots: another run in this checkout works on the same samples and pictures; waiting for its end", flush=True)
            fcntl.flock(lock, fcntl.LOCK_EX)
        sys.exit(0 if all(retaken(options, taken, apart)) else 1)


def retaken(options, taken, apart):
    """Takes what was asked: the headless scenes, each with its languages, then those apart; whether each run took all of its own."""
    done = [(compare_starts if options.compare_starts else site)(options, taken)] if taken else []
    return done + [first_start(options) if name == "first-start" else windowed(name, options) for name in apart]


if __name__ == "__main__":
    main()
