#!/usr/bin/env python3
"""Every pin of the repository read where it lives (a supported program's in tools/supported-versions.json), against the
newest release on the channel it follows, asked of its maker's own data: nuget.org, npm, crates.io and Unity's registry,
GitHub for actions, Vim, Docker and Godot, .NET's, Node.js's and Unity's release indexes, each image's registry, Google's
Android repository and Rust's channel. A pre-release pin has left its channel once its line is released. tools/versions.json
says each hold (why, the day last reasoned, taken for 60 days, and the version held below, the line followed, the pin gone
with or the release of Passenger's waited for) and each upstream fix waited on, said as it ships; each ecosystem's
advisories are asked of every pinned version, which --check fails on through any hold (#3002).
    just versions            # the table: each pin, where it lives, its newest, and whether it is held and why
    just versions --check    # fails on a newer release no hold covers, an expired hold, a known vulnerability
    just versions --pins     # the pins alone, where each lives, asking nothing (ToolsRulesTests reads them)"""
import datetime
import gzip
import importlib.util
import json
import os
import re
import subprocess
import sys
import threading
import time
import urllib.error
import xml.etree.ElementTree as ElementTree
from concurrent.futures import ThreadPoolExecutor

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
_spec = importlib.util.spec_from_file_location("fetched", os.path.join(os.path.dirname(os.path.abspath(__file__)), "fetched.py"))
fetched = importlib.util.module_from_spec(_spec)
sys.modules[_spec.name] = fetched
_spec.loader.exec_module(fetched)

ROOT = fetched.ROOT
HOLDS = os.path.join(ROOT, "tools", "versions.json")
HOLD_DAYS = 60
AGENT = {"User-Agent": "passenger-versions"}
# The Roslyn server and Aspire packages are one per system; the one asked stands for them all.
RID = "osx-arm64"


class Pin:
    """A version the repository names: its name (source:id), the version, where it lives, and how it is asked. kind is pin
    (held to its newest), minimum (said, never failed: the least a feature needs) or unchecked (no maker's data to ask)."""

    def __init__(self, name, pinned, place, ask, kind="pin", note=""):
        self.name, self.pinned, self.place, self.ask, self.kind, self.note = name, pinned, place, ask, kind, note
        self.line = None


def read(*path):
    with open(os.path.join(ROOT, *path), encoding="utf-8") as f:
        return f.read()


def line_of(text, at):
    return text.count("\n", 0, at) + 1


def tracked(*patterns):
    """The repository's files git tracks of the patterns given, by their paths from its root."""
    listed = subprocess.run(["git", "ls-files", "-z", "--", *patterns], cwd=ROOT, capture_output=True, check=True).stdout
    return sorted(p for p in listed.decode("utf-8").split("\0") if p)


# ---- Reading the pins, each from where it lives.

def nuget_pins():
    """Directory.Packages.props' packages and its version properties, each property by every package a project
    file gives it to (a system's package standing for each system's, an item's each), and dotnet-tools.json's tools."""
    path = "Directory.Packages.props"
    text = read(path)
    named = {}
    for project in tracked("*.csproj", "*.props", "*.targets", "*.proj"):
        written = read(project)
        for match in re.finditer(r'Include="([^"]+)"[^>]*?Version(?:Override)?="([^"]*\$\([^"]+)"', written):
            for prop in re.findall(r"\$\((\w+)\)", match.group(2)):
                known = named.setdefault(prop, [])
                known += [package for package in packages_named(match.group(1), written) if package not in known]
    pins = []
    for match in re.finditer(r"<(\w+Version)>([^<]+)</\1>", text):
        prop, version = match.groups()
        place = f"{path}:{line_of(text, match.start())}"
        if ";" in version or "$(" in version:
            pins.append(Pin(f"nuget:{prop}", version, place, None, "unchecked", "a list of versions carried on purpose"))
        elif prop in named:
            pins += [Pin(f"nuget:{package} ({prop})", version, place, ("nuget", package)) for package in named[prop]]
        else:
            pins.append(Pin(f"nuget:{prop}", version, place, None, "unchecked", "names no package Passenger reads"))
    for match in re.finditer(r'<PackageVersion Include="([^"]+)" Version="([^"$]+)"', text):
        pins.append(Pin(f"nuget:{match.group(1)}", match.group(2), f"{path}:{line_of(text, match.start())}", ("nuget", match.group(1))))
    tools = json.loads(read("dotnet-tools.json"))["tools"]
    for tool, entry in tools.items():
        pins.append(Pin(f"nuget:{tool}", entry["version"], "dotnet-tools.json", ("nuget", tool)))
    return pins


def packages_named(include, written):
    """The packages an Include names in a project file's text: an item's (@(RoslynVisualBasic)) each one its declaration
    there lists, else the first of a list, a system's package standing for each system's."""
    item = re.fullmatch(r"@\((\w+)\)", include)
    if item:
        declared = re.search(rf'<{item.group(1)} Include="([^"]+)"', written)
        return declared.group(1).split(";") if declared else [include]
    return [include.split(";")[0].replace("$(RoslynServerRid)", RID).replace("$(NETCoreSdkRuntimeIdentifier)", RID)]


def dotnet_pins():
    """global.json's SDK, its channel's newest; the workload set every workload install takes; and New Project's
    template packages, each a package's or, for a workload's, its manifest's in the newest workload set of the band."""
    sdk = json.loads(read("global.json"))["sdk"]["version"]
    band = re.sub(r"\d\d$", "00", sdk)
    pins = [Pin("dotnet:sdk", sdk, "global.json", ("dotnet-sdk", ".".join(sdk.split(".")[:2])))]
    action = ".github/actions/dotnet/action.yml"
    match = re.search(r"WORKLOAD_SET: ([\d.]+)", read(action))
    pins.append(Pin("dotnet:workload-set", match.group(1), action, ("workload-set", band)))
    path = "src/Passenger.App/Templates/TemplatePacks.cs"
    text = read(path)
    manifests = {"maui": "Microsoft.NET.Sdk.Maui", "android": "Microsoft.NET.Sdk.Android", "ios": "Microsoft.NET.Sdk.iOS",
                 "maccatalyst": "Microsoft.NET.Sdk.MacCatalyst"}
    for match in re.finditer(r'TemplatePack\((?:apple \? )?"([\w.]+)"(?: : "[\w-]+")?, TemplateWords\.Offer\w+,\s*"([^"]+)"', text):
        pack, version = match.groups()
        place = f"{path}:{line_of(text, match.start())}"
        if pack in manifests:
            pins.append(Pin(f"workload:{pack} templates", version, place, ("workload-manifest", band, manifests[pack])))
        else:
            pins.append(Pin(f"nuget:{pack} (New Project)", version, place, ("nuget", pack)))
    for match in re.finditer(r'new\("([\w.]+)", TemplateWords\.Offer\w+, "([^"]+)"', text):
        pins.append(Pin(f"nuget:{match.group(1)} (New Project)", match.group(2), f"{path}:{line_of(text, match.start())}", ("nuget", match.group(1))))
    return pins


def conversion_pins():
    """What the conversion to modern .NET was read from (tools/framework-types.py), at whose versions it adds a package
    where no feed answers: each release's reference assemblies, with which most are released, and each package apart."""
    path = "tools/framework-types.py"
    text = read(path)
    pins = []
    for match in re.finditer(r'"(\d+)": "(\d+\.\d+\.\d+)"', text):
        pin = Pin(f"nuget:Microsoft.NETCore.App.Ref (conversion, .NET {match.group(1)})", match.group(2), f"{path}:{line_of(text, match.start())}", ("nuget", "Microsoft.NETCore.App.Ref"))
        pin.line = f"{match.group(1)}.0"
        pins.append(pin)
    shared = dict(re.findall(r'^(\w+) = "([\d.]+)"', text, re.M))
    for match in re.finditer(r'\("([\w.]+)", (?:"([\d.]+)"|(\w+))\)', text):
        package, version, named = match.groups()
        if version or named in shared:
            pins.append(Pin(f"nuget:{package} (conversion)", version or shared[named], f"{path}:{line_of(text, match.start())}", ("nuget", package)))
    return pins


def npm_pins():
    """Each package.json's dependencies (an alias's package by its own name), Unity's package by Unity's registry."""
    pins = []
    for path in tracked("package.json", "*/package.json"):
        manifest = json.loads(read(path))
        unity = "unity" in manifest
        for group in ("dependencies", "devDependencies"):
            for name, spec in manifest.get(group, {}).items() if isinstance(manifest.get(group), dict) else []:
                if spec.startswith("file:"):
                    continue
                package, version = (spec[4:].rsplit("@", 1) if spec.startswith("npm:") else (name, spec))
                source = "unity-package" if unity else "npm"
                pins.append(Pin(f"{source}:{package}" + (f" ({name})" if package != name else "") + f" [{path}]", version, path, (source, package)))
        if unity:
            pins.append(Pin(f"unity:editor least [{path}]", manifest["unity"], path, ("unity-editor", manifest["unity"].split(".")[0]), "minimum"))
    return pins


def cargo_pins():
    """Each Cargo.toml's crates, by crates.io, and a toolchain file's Rust; the toolchain unpinned is said from its channel."""
    pins = []
    for path in tracked("Cargo.toml", "*/Cargo.toml"):
        section = None
        for number, line in enumerate(read(path).splitlines(), 1):
            heading = re.match(r"\s*\[([^\]]+)\]", line)
            if heading:
                section = heading.group(1)
                continue
            crate = re.match(r'\s*([\w-]+)\s*=\s*(?:"([^"]+)"|\{[^}]*version\s*=\s*"([^"]+)")', line)
            if crate and section and section.endswith("dependencies"):
                version = crate.group(2) or crate.group(3)
                pins.append(Pin(f"crate:{crate.group(1)} [{path}]", version.lstrip("=^~"), f"{path}:{number}", ("crate", crate.group(1))))
    toolchains = tracked("rust-toolchain", "rust-toolchain.toml", "*/rust-toolchain.toml")
    for path in toolchains:
        match = re.search(r'channel\s*=\s*"([\d.]+)"', read(path))
        if match:
            pins.append(Pin("rust:toolchain", match.group(1), path, ("rust",)))
    if not toolchains:
        pins.append(Pin("rust:toolchain", "unpinned", "src/Cargo.targets", ("rust",), "minimum", "each machine's rustup stable"))
    return pins


def action_pins():
    """Each workflow's and action's uses: a release's commit, its tag in the comment beside it."""
    pins = []
    for path in tracked(".github/*.yml"):
        text = read(path)
        for match in re.finditer(r"uses: ([\w-]+/[\w.-]+)(?:/[\w./-]+)?@([0-9a-f]{40})(?: # (v[\w.]+))?", text):
            repository, commit, tag = match.groups()
            pins.append(Pin(f"action:{repository} [{path}]", tag or commit, f"{path}:{line_of(text, match.start())}", ("github-release", repository)))
    return pins


SUPPORTED = "tools/supported-versions.json"

# How each program's channel is followed: the source asked, given the program's file entry.
CHANNELS = {
    ("godot", "stable"): lambda entry: ("godot",),
    ("unity", "beta"): lambda entry: ("unity-editor", entry["tested"].split(".")[0]),
    ("vim", "tag"): lambda entry: ("github-tag", "vim/vim", r"v(\d+\.\d+\.\d+)"),
    ("node", "lts"): lambda entry: ("node",),
}


def program_pins():
    """The programs Passenger supports or its tests run, from tools/supported-versions.json, where each is written once
    (#3003), each on the channel the file says it follows (a channel the tool does not know is said unread); and a README
    or site sentence naming .NET's pre-release."""
    text = read(SUPPORTED)
    data = json.loads(text)

    def place(*keys):
        at = 0
        for key in keys:
            at = text.index(f'"{key}"', at)
        return f"{SUPPORTED}:{line_of(text, at)}"

    def follow(program):
        entry = data[program]
        asks = CHANNELS.get((program, entry.get("channel")))
        return asks(entry) if asks else ("channel", program, entry.get("channel"))

    godot = data["godot"]
    pins = [Pin("godot:CI's Godot", godot["ci"]["release"], place("godot", "ci", "release"), follow("godot")),
            Pin("godot:newest line tested", max(godot["tested"], key=version_key), place("godot", "tested"), ("godot-line",)),
            Pin("unity:tests' editor", data["unity"]["tested"], place("unity", "tested"), follow("unity")),
            Pin("vim:VimTests' Vim", data["vim"]["tested"], place("vim", "tested"), follow("vim")),
            Pin("android:platform", data["android"]["platform"], place("android", "platform"), ("android",)),
            Pin("xcode:CI's image", data["xcode"]["ci"], place("xcode", "ci"), None, "unchecked",
                "Apple publishes no release data a program can read; the runner image's label names its Xcode")]
    node = data["node"]["least"]
    pins.append(Pin("node:YAML preload least", node["yaml"][0], place("node", "least", "yaml"), follow("node"), "minimum"))
    pins.append(Pin("node:TypeScript least", node["typescript"], place("node", "least", "typescript"), follow("node"), "minimum"))
    pins.append(Pin("nuget:Microsoft.Maui.Controls least", data["maui"]["least"], place("maui", "least"),
                    ("nuget", "Microsoft.Maui.Controls"), "minimum"))
    pins.append(Pin("compose:least", data["compose"]["least"], place("compose", "least"), ("github-release", "docker/compose"), "minimum"))
    pins.append(Pin("unity:New Project least", data["unity"]["least"], place("unity", "least"), follow("unity"), "minimum"))
    pins.append(Pin("godot:port's commit", fetched.GODOT_COMMIT, "tools/fetched.py", ("godot-commit",)))
    for path in ["README.md"] + tracked("site-src/src/pages-written/*.svelte"):
        text = read(path)
        for match in re.finditer(r"\.NET (\d+)(?:'s)? (previews?|release candidates?)", text):
            pins.append(Pin(f"dotnet:wording [{path}]", f"{match.group(1)}.0-{match.group(2)}", f"{path}:{line_of(text, match.start())}", ("dotnet-sdk", match.group(1) + ".0")))
    return pins


IMAGE = re.compile(r'"((?:[a-z0-9.-]+\.[a-z]+/)?[a-z0-9._/-]+)(?::([\w.-]+)|@(sha256:[0-9a-f]{64}))"')


def image_pins():
    """The images the tests run, from tools/supported-versions.json, and the ones Passenger writes for a service, each by
    its registry; an image pinned by its digest is said unchecked."""
    pins = []

    def add(image, place):
        repository, tag, digest = IMAGE.fullmatch(f'"{image}"').groups()
        name = f"image:{repository}:{tag or 'digest'}"
        if digest:
            pins.append(Pin(name, digest[:19], place, None, "unchecked", "pinned by its digest"))
        elif not any(p.name == name for p in pins):
            pins.append(Pin(name, tag, place, ("image", repository)))

    text = read(SUPPORTED)
    for group in json.loads(text)["images"].values():
        for key, image in group.items() if isinstance(group, dict) else []:
            if not key.startswith("$"):
                add(image, f"{SUPPORTED}:{line_of(text, text.index(f'\"{key}\": \"{image}\"'))}")
    places = {
        "src/Passenger.Workspace/BackingServices.cs": r'new\("\w+", ',
        "src/Passenger.App/Containers/ContainerTelemetry.cs": r"public const string Image = ",
    }
    for path, before in places.items():
        text = read(path)
        for match in re.finditer(before + r'("[^"]+"(?:, "[^"]+")*)', text):
            for image in IMAGE.finditer(match.group(1)):
                add(image.group(0)[1:-1], f"{path}:{line_of(text, match.start())}")
    return pins


def pins():
    return nuget_pins() + dotnet_pins() + conversion_pins() + npm_pins() + cargo_pins() + action_pins() + program_pins() + image_pins()


# ---- Versions and their order.

def version_key(version):
    """A version's order: its numbers, then a release above its pre-releases, these by their parts."""
    version = version.lstrip("v").split("+")[0]
    main, _, pre = version.partition("-")
    numbers = [int(n) for n in re.findall(r"\d+", main)][:5]
    numbers += [0] * (5 - len(numbers))
    parts = tuple((0, int(p), "") if p.isdigit() else (1, 0, p) for p in re.split(r"[.-]", pre)) if pre else ()
    return (tuple(numbers), pre == "", parts)


def unity_key(version):
    match = re.match(r"(\d+)\.(\d+)\.(\d+)([abfp])(\d+)", version)
    return tuple(int(n) for n in match.group(1, 2, 3)) + ("abfp".index(match.group(4)), int(match.group(5))) if match else (0,)


def order_of(pin):
    """The order pin's source releases its versions in: Unity's editor by its own (an alpha, a beta, the release), the rest
    as versions."""
    return unity_key if pin.ask and pin.ask[0] == "unity-editor" else version_key


def prerelease(version):
    return "-" in version.lstrip("v").split("+")[0]


def newest(versions, pinned):
    """The newest of versions on pinned's channel: a release's newest release, a pre-release's newest of all."""
    chosen = [v for v in versions if prerelease(pinned) or not prerelease(v)]
    return max(chosen, key=version_key) if chosen else None


# ---- Asking each source.

def json_of(url, headers=None, body=None):
    """url's answer as JSON, asked again after the wait a registry gives where it says too many requests (Docker Hub's)."""
    for attempt in range(4):
        try:
            data = fetched.answer(url, {**AGENT, **(headers or {})}, body)
            return json.loads(gzip.decompress(data) if data[:2] == b"\x1f\x8b" else data)
        except urllib.error.HTTPError as refused:
            if refused.code != 429 or attempt == 3:
                raise
            time.sleep(min(60, int(refused.headers.get("Retry-After") or 15)))
    raise AssertionError("unreachable")


def github_token():
    token = os.environ.get("GITHUB_TOKEN") or os.environ.get("GH_TOKEN")
    if token:
        return token
    try:
        return subprocess.run(["gh", "auth", "token"], capture_output=True, text=True, timeout=30).stdout.strip() or None
    except OSError:
        return None


TOKEN = None


def github(path):
    headers = {"Accept": "application/vnd.github+json"}
    if TOKEN:
        headers["Authorization"] = f"Bearer {TOKEN}"
    return json_of(f"https://api.github.com/{path}", headers)


def nuget_versions(package):
    return json_of(f"https://api.nuget.org/v3-flatcontainer/{package.lower()}/index.json")["versions"]


TAGS = {}
TAGS_LOCK = threading.Lock()


def docker_tags(repository):
    """An image's tags, asked once a run whatever pins name it."""
    with TAGS_LOCK:
        if repository not in TAGS:
            TAGS[repository] = registry_tags(repository)
        return TAGS[repository]


def registry_tags(repository):
    """An image's tags: Microsoft's registry's whole list, Docker Hub's most recently pushed five hundred."""
    if repository.startswith("mcr.microsoft.com/"):
        return json_of(f"https://mcr.microsoft.com/v2/{repository[len('mcr.microsoft.com/'):]}/tags/list")["tags"]
    path = repository if "/" in repository else f"library/{repository}"
    tags, url = [], f"https://hub.docker.com/v2/repositories/{path}/tags?page_size=100&ordering=last_updated"
    for _ in range(5):
        if not url:
            break
        page = json_of(url)
        tags += [t["name"] for t in page.get("results", [])]
        url = page.get("next")
    return tags


def same_shape(pinned):
    """A tag of the pinned one's shape: each run of digits any digits, the rest as written (19-alpine, 8.12.2-alpine)."""
    return re.compile("".join(r"\d+" if part.isdigit() else re.escape(part) for part in re.split(r"(\d+)", pinned)) + r"\Z")


ASKED = {}


def ask(pin):
    """pin's newest on its channel, and a word on where its channel stands (a pre-release's line released), each source
    asked once for every pin that names it alike."""
    key = (pin.ask, pin.pinned, pin.line)
    if key not in ASKED:
        ASKED[key] = asked(pin)
    return ASKED[key]


def asked(pin):
    source = pin.ask[0]
    if source == "nuget":
        return channel(nuget_versions(pin.ask[1]), pin)
    if source in ("npm", "unity-package"):
        registry = "https://registry.npmjs.org" if source == "npm" else "https://packages.unity.com"
        return channel(list(json_of(f"{registry}/{pin.ask[1].replace('/', '%2F')}")["versions"]), pin)
    if source == "crate":
        return channel([v["num"] for v in json_of(f"https://crates.io/api/v1/crates/{pin.ask[1]}/versions")["versions"] if not v["yanked"]], pin)
    if source == "github-release":
        releases = github(f"repos/{pin.ask[1]}/releases?per_page=100")
        found = [r["tag_name"] for r in releases if not r["draft"] and not r["prerelease"] and re.match(r"v?\d", r["tag_name"])]
        return (max(found, key=version_key) if found else None), ""
    if source == "github-tag":
        tags = [re.fullmatch(pin.ask[2], t["name"]) for t in github(f"repos/{pin.ask[1]}/tags?per_page=100")]
        return max((t.group(1) for t in tags if t), key=version_key), ""
    if source == "godot":
        return godot(pin.pinned)
    if source == "godot-line":
        return ".".join(godot("0-stable")[0].split("-")[0].split(".")[:2]), ""
    if source == "godot-commit":
        tag = godot("0-stable")[0]
        ref = github(f"repos/godotengine/godot/git/ref/tags/{tag}")["object"]
        commit = github(f"repos/godotengine/godot/git/tags/{ref['sha']}")["object"]["sha"] if ref["type"] == "tag" else ref["sha"]
        return commit, f"Godot {tag}'s"
    if source == "dotnet-sdk":
        index = json_of("https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json")["releases-index"]
        line = next((c for c in index if c["channel-version"] == pin.ask[1]), None)
        released = [c["channel-version"] for c in index if c["support-phase"] in ("active", "maintenance")]
        later = max(released, key=version_key)
        word = f".NET {later} is released" if version_key(later) > version_key(pin.ask[1]) else ""
        if prerelease(pin.pinned):
            return (line["latest-sdk"], "its line is released") if line and line["support-phase"] in ("active", "maintenance") else (pin.pinned, "")
        return line["latest-sdk"], word
    if source == "workload-set":
        version = max(nuget_versions(f"Microsoft.NET.Workloads.{pin.ask[1]}"), key=version_key)
        return workload_set_version(version), ""
    if source == "workload-manifest":
        version = max(nuget_versions(f"Microsoft.NET.Workloads.{pin.ask[1]}"), key=version_key)
        package = f"microsoft.net.workloads.{pin.ask[1]}"
        archive = fetched.answer(f"https://api.nuget.org/v3-flatcontainer/{package}/{version}/{package}.{version}.nupkg", AGENT)
        return workload_manifest(archive, pin.ask[2]), f"in workload set {workload_set_version(version)}"
    if source == "image":
        return channel([t for t in docker_tags(pin.ask[1]) if same_shape(pin.pinned).match(t)], pin)
    if source == "unity-editor":
        found = json_of("https://services.api.unity.com/unity/editor/release/v1/releases?limit=25&order=RELEASE_DATE_DESC"
                        + "".join(f"&stream={s}" for s in ("ALPHA", "BETA", "LTS", "TECH")))["results"]
        line = [r["version"] for r in found if r["version"].startswith(pin.ask[1] + ".")]
        best = max(line, key=unity_key) if line else None
        word = "its line is released" if best and re.search(r"\d+f\d+$", best) else ""
        return best, word
    if source == "node":
        index = json_of("https://nodejs.org/dist/index.json")
        lts = [r["version"].lstrip("v") for r in index if r["lts"]]
        return max(lts, key=version_key), "the newest long-term release"
    if source == "android":
        return android_platform(), ""
    if source == "channel":
        raise ValueError(f"{pin.ask[1]} follows the channel {pin.ask[2]}, which the tool does not know (versions.py's CHANNELS)")
    if source == "rust":
        channel_text = fetched.answer("https://static.rust-lang.org/dist/channel-rust-stable.toml", AGENT).decode("utf-8")
        return re.search(r'\[pkg\.rustc\]\nversion = "([\d.]+)', channel_text).group(1), ""
    raise ValueError(f"{pin.name} names no source the tool asks: {source}")


def channel(versions, pin):
    """versions' newest on pin's channel, within the line a hold keeps it on, and, for a pre-release, whether its line
    has since been released."""
    pinned = pin.pinned
    if pin.line:
        versions = [v for v in versions if v == pin.line or v.startswith(pin.line + ".") or v.startswith(pin.line + "-")]
    best = newest(versions, pinned)
    if prerelease(pinned):
        base = version_key(pinned.split("-")[0])[0]
        released = [v for v in versions if not prerelease(v) and version_key(v)[0] >= base]
        if released:
            return max(released, key=version_key), "its line is released"
    return best, ""


def godot(pinned):
    """Godot's newest on pinned's channel: a release's of godotengine/godot, a pre-release's of godotengine/godot-builds,
    said left behind once its line is released (4.8-rc2 once 4.8-stable is out)."""
    stable = [r["tag_name"] for r in github("repos/godotengine/godot/releases?per_page=50") if r["tag_name"].endswith("-stable")]
    best = max(stable, key=lambda t: version_key(t.split("-")[0]))
    if pinned.endswith("-stable"):
        return best, ""
    line = version_key(pinned.split("-")[0])[0]
    if version_key(best.split("-")[0])[0] >= line:
        return best, "its line is released"
    builds = [r["tag_name"] for r in github("repos/godotengine/godot-builds/releases?per_page=50")]
    return max(builds, key=version_key), ""


def workload_set_version(package_version):
    """A workload set's version from its package's (11.101.1 is 11.0.101.1)."""
    major, minor, patch = package_version.split(".")[:3]
    return f"{major}.0.{minor}" + (f".{patch}" if patch != "0" else "")


def workload_manifest(archive, manifest):
    import io
    import zipfile
    with zipfile.ZipFile(io.BytesIO(archive)) as package:
        name = next(n for n in package.namelist() if n.endswith(".workloadset.json"))
        with package.open(name) as entry:
            return json.loads(entry.read(1 << 20))[manifest].split("/")[0]


def android_platform():
    """The newest stable platform's API level in Google's SDK repository (a preview names a codename and is passed over)."""
    root = ElementTree.fromstring(fetched.answer("https://dl.google.com/android/repository/repository2-3.xml", AGENT))
    levels = []
    for package in root.iter("remotePackage"):
        path = package.get("path", "")
        match = re.fullmatch(r"platforms;android-(\d+(?:\.\d+)?)", path)
        if match:
            levels.append(match.group(1))
    return max(levels, key=version_key)


# ---- Advisories: each ecosystem's own data about the pinned versions.

def advisories(pinned):
    """The known vulnerabilities of the pinned versions: nuget.org's for packages, npm's for npm packages, OSV's (GitHub's
    advisories) for crates and actions; each pin's name to its advisories' words."""
    found = {}
    nuget = [p for p in pinned if p.ask and p.ask[0] == "nuget" and p.kind == "pin"]
    if nuget:
        index = json_of("https://api.nuget.org/v3/vulnerabilities/index.json")
        entries = {}
        for page in index:
            for package, items in json_of(page["@id"]).items():
                entries.setdefault(package.lower(), []).extend(items)
        for pin in nuget:
            for item in entries.get(pin.ask[1].lower(), []):
                if in_range(pin.pinned, item["versions"]):
                    found.setdefault(pin.name, []).append(item["url"])
    npm = [p for p in pinned if p.ask and p.ask[0] == "npm"]
    if npm:
        body = json.dumps({p.ask[1]: sorted({q.pinned for q in npm if q.ask[1] == p.ask[1]}) for p in npm}).encode("utf-8")
        said = json_of("https://registry.npmjs.org/-/npm/v1/security/advisories/bulk", {"Content-Type": "application/json"}, body)
        for pin in npm:
            for advisory in said.get(pin.ask[1], []):
                if any(in_npm_range(pin.pinned, part) for part in advisory.get("vulnerable_versions", "").split("||")):
                    found.setdefault(pin.name, []).append(advisory.get("url", advisory.get("title", "")))
    osv = [p for p in pinned if p.ask and p.ask[0] in ("crate", "github-release") and re.match(r"v?\d", p.pinned)]
    if osv:
        queries = [{"package": {"name": p.ask[1], "ecosystem": "crates.io" if p.ask[0] == "crate" else "GitHub Actions"},
                    "version": p.pinned.lstrip("v")} for p in osv]
        said = json_of("https://api.osv.dev/v1/querybatch", {"Content-Type": "application/json"}, json.dumps({"queries": queries}).encode("utf-8"))
        for pin, result in zip(osv, said["results"]):
            for vulnerability in result.get("vulns", []):
                found.setdefault(pin.name, []).append(vulnerability["id"])
    return found


def in_range(version, interval):
    """Whether version is in a NuGet interval ([1.0, 2.0), (, 1.5], 1.0)."""
    interval = interval.strip()
    if interval[0] not in "[(":
        return version_key(version) >= version_key(interval)
    low, _, high = interval[1:-1].partition(",")
    key = version_key(version)
    if low.strip() and (key < version_key(low.strip()) or (interval[0] == "(" and key == version_key(low.strip()))):
        return False
    if high.strip() and (key > version_key(high.strip()) or (interval[-1] == ")" and key == version_key(high.strip()))):
        return False
    return True


def in_npm_range(version, comparators):
    """Whether version meets each of a range's comparators (">=1.0.0 <1.2.3"); a bare version is equality."""
    key = version_key(version)
    for part in comparators.split():
        match = re.match(r"(<=|>=|<|>|=)?v?([\w.-]+)", part)
        if not match or not re.match(r"\d", match.group(2)):
            continue
        other = version_key(match.group(2))
        test = {"<": key < other, "<=": key <= other, ">": key > other, ">=": key >= other}.get(match.group(1) or "=", key == other)
        if not test:
            return False
    return True


# ---- Upstream fixes the repository waits on.

def upstream(entries):
    """Each upstream issue or pull request a workaround waits on, as it stands: open, or closed and when; a fix's merge
    commit checked against the commit the version Passenger takes was built from, where its package names one. One whose
    workaround is gone is said done, asking nothing."""
    said = []
    for entry in entries:
        if "done" in entry:
            said.append((entry, f"done {entry['done']}"))
            continue
        repository, number = entry["item"].split("#")
        try:
            issue = github(f"repos/{repository}/issues/{number}")
        except Exception as failure:  # a boundary: one item unread is said, the rest go on
            said.append((entry, f"unread: {failure}"))
            continue
        if issue["state"] == "open":
            said.append((entry, "open"))
            continue
        word = f"closed {issue.get('closed_at', '')[:10]}"
        pull = github(f"repos/{repository}/pulls/{number}") if "pull_request" in issue else None
        if pull and pull.get("merged_at") and entry.get("package") and entry.get("version"):
            built = package_commit(entry["package"], entry["version"])
            if built:
                compared = github(f"repos/{repository}/compare/{pull['merge_commit_sha']}...{built}")["status"]
                word += "; shipped in the version taken" if compared in ("ahead", "identical") else "; not yet in the version taken"
        said.append((entry, word))
    return said


def package_commit(package, version):
    """The commit a NuGet package names in its nuspec's repository element, or None."""
    lower = package.lower()
    nuspec = fetched.answer(f"https://api.nuget.org/v3-flatcontainer/{lower}/{version.lower()}/{lower}.nuspec", AGENT).decode("utf-8")
    match = re.search(r'<repository [^>]*commit="([0-9a-f]{40})"', nuspec)
    return match.group(1) if match else None


# ---- The table and the check.

def holds_on(pin, holds):
    """The holds that name pin, or, where none does, those on another package of its version property, as one version
    pins them all."""
    named = [hold for hold in holds if hold["pin"] == pin.name]
    prop = re.search(r" \(\w+Version\)$", pin.name)
    return named or [hold for hold in holds if prop and hold["pin"].endswith(prop.group())]


def held(pin, best, holds, today, newest_of):
    """The hold on pin that covers best, or why none does: past HOLD_DAYS since it was reasoned, the version it holds
    below out, or the pin it goes with (while) moved past the newest it was held beside."""
    for hold in holds_on(pin, holds):
        age = (today - datetime.date.fromisoformat(hold["reasoned"])).days
        if age > HOLD_DAYS:
            return None, f"held, but last reasoned {hold['reasoned']}, {age} days ago: reason it again"
        if "below" in hold and order_of(pin)(best) >= order_of(pin)(hold["below"]):
            return None, f"held below {hold['below']}, which is out: {hold['why']}"
        if "while" in hold and newest_of.get(hold["while"]["pin"]) != hold["while"]["newest"]:
            return None, f"held while {hold['while']['pin']}'s newest is {hold['while']['newest']}, now {newest_of.get(hold['while']['pin'])}: {hold['why']}"
        return hold, hold["why"]
    return None, ""


def lifted(holds):
    """The holds kept until right after a release of Passenger's own (after) that is out: each is to be lifted and its pin
    moved, which a line it follows would otherwise call newest for ever."""
    waiting = [hold for hold in holds if "after" in hold]
    out = version_key(github("repos/Zaneris/passenger/releases/latest")["tag_name"].lstrip("v")) if waiting else None
    return [hold for hold in waiting if out >= version_key(hold["after"])]


def main(arguments):
    global TOKEN
    listed = pins()
    if "--pins" in arguments:
        for pin in listed:
            print(f"{pin.name}\t{pin.pinned}\t{pin.place}")
        return 0
    TOKEN = github_token()
    data = json.loads(read("tools", "versions.json"))
    holds, today = data["holds"], datetime.date.today()
    for pin in listed:
        for hold in holds_on(pin, holds):
            pin.line = hold.get("line", pin.line)
    asked = [p for p in listed if p.ask]

    def one(pin):
        try:
            return pin, ask(pin), None
        except Exception as failure:  # a boundary: a source that cannot be read is said for its pin, the rest go on
            return pin, (None, ""), failure

    with ThreadPoolExecutor(8) as pool:
        answers = list(pool.map(one, asked))
    try:
        vulnerable = advisories(listed)
    except Exception as failure:  # a boundary: the advisories unread fail the check, saying why
        vulnerable = {"advisories": [f"unread: {failure}"]}
    failing, rows = [], []
    newest_of = {pin.name: best for pin, (best, _), failure in answers if failure is None}
    for pin, (best, word), failure in answers:
        hold = None
        if failure is not None:
            state = f"unread: {failure}"
            failing.append(pin)
        elif best is None or best == pin.pinned or (order_of(pin)(best) <= order_of(pin)(pin.pinned) and not word.startswith("its line")):
            state = word or "newest"
        elif pin.kind == "minimum":
            state = f"the least a feature needs; {word or 'newest'} {best}"
        else:
            hold, why = held(pin, best, holds, today, newest_of)
            state = f"held: {why}" if hold else (why or word or "newer")
            if hold is None:
                failing.append(pin)
        if pin.name in vulnerable:
            state += f"; VULNERABLE: {', '.join(vulnerable[pin.name])}"
            failing.append(pin)
        rows.append((pin.name, pin.pinned, best or "", state, pin.place))
    for pin in listed:
        if not pin.ask:
            rows.append((pin.name, pin.pinned, "", pin.note, pin.place))
    if "advisories" in vulnerable:
        rows.append(("advisories", "", "", vulnerable["advisories"][0], ""))
        failing.append(None)
    ended = lifted(holds)
    for hold in holds:
        word = ("a hold on no pin the tool reads: take it out" if not any(p.name == hold["pin"] for p in listed)
                else f"a hold until right after {hold['after']}, which is out: move the pin and take it out" if hold in ended else None)
        if word:
            rows.append((hold["pin"], "", "", word, "tools/versions.json"))
            failing.append(None)
    widths = [max(len(r[i]) for r in rows) for i in range(3)]
    for row in sorted(rows):
        print(f"{row[0]:<{widths[0]}}  {row[1]:<{widths[1]}}  {row[2]:<{widths[2]}}  {row[3]}  ({row[4]})")
    if failing:
        print("to look at:")
        for row in sorted(r for r in rows if any(p is not None and p.name == r[0] for p in failing) or r[0] == "advisories"
                          or r[3].startswith("a hold ")):
            print(f"  {row[0]}: {row[1]} -> {row[2] or '?'}: {row[3]} ({row[4]})")
    for entry, word in upstream(data["upstream"]):
        print(f"upstream {entry['item']}: {word} ({entry['for']})")
    print(f"versions: {len(listed)} pins, {len(answers)} asked, {len(set(map(id, failing)))} to look at")
    return 1 if "--check" in arguments and failing else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
