#!/usr/bin/env python3
"""passenger-ide.net built into site/ (site-src: Astro, its components Svelte), each language's words kept in step.
The build's packages are the ones site-src/package-lock.json pins, restored with npm ci on the machine's Node.js; the
pages, the sitemap and the site's one script are made in artifacts/site/built and taken into site/, beside what is written
there by hand (style.css, the pictures, the icons, _headers, robots.txt).
    just site            # the pages built into site/, each language's units brought in step with the English first
    just site --check    # nothing written: fails naming each file of site/ the build makes otherwise, each unit or card
                         # out of step or untranslated, a script not the site's own, a link to nowhere, a page too wide
    just site --widths [WIDTH...]  # site/ as it stands, each page drawn by Chrome (macOS) 320, 360 and 390 wide or as
                                   # given: fails naming each that scrolls sideways and what passes its edge
A page too wide is one wider than a phone's screen at those three widths, which --check measures as --widths does."""
import hashlib
import http.server
import importlib.util
import json
import mimetypes
import os
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import time
from html import unescape

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SOURCE = os.path.join(ROOT, "site-src")
SITE = os.path.join(ROOT, "site")
BUILT = os.path.join(ROOT, "artifacts", "site", "built")
ORIGIN = "https://passenger-ide.net"
# What the build makes in site/; everything else there is written by hand.
MADE = re.compile(r"(?:[a-zA-Z-]+/)?[a-z0-9-]+\.html|sitemap\.xml|_astro/[^/]+")
# The one script a page runs: the site's own, by its hashed name.
OWN_SCRIPT = re.compile(r'<script src="/_astro/site\.[A-Za-z0-9_-]+\.js"></script>')
# The phones every page is drawn as wide as: the narrowest still sold, and the two commonest widths.
PHONES = (320, 360, 390)
CHROME = "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
# The page Chrome measures with (widths), and how long a page at a width may take, three minutes at least in all, before
# the measure is given up.
PROBE = os.path.join(ROOT, "tools", "site-widths.html")
MEASURED_WITHIN = 0.5


def site_words():
    spec = importlib.util.spec_from_file_location("site_words", os.path.join(ROOT, "tools", "site-words.py"))
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


def environment():
    return {**os.environ, "ASTRO_TELEMETRY_DISABLED": "1", "npm_config_update_notifier": "false", "npm_config_fund": "false",
            "npm_config_audit": "false"}


def restored():
    """The build's packages as the lock file pins them, restored again only once it changed."""
    lock = os.path.join(SOURCE, "package-lock.json")
    with open(lock, "rb") as file:
        digest = hashlib.sha256(file.read()).hexdigest()
    mark = os.path.join(SOURCE, "node_modules", ".restored-from")
    if os.path.exists(mark) and open(mark, encoding="utf-8").read() == digest:
        return
    npm = shutil.which("npm")
    if npm is None:
        sys.exit("site: npm is not on the PATH; the site builds on Node.js 22.23.4 or later")
    subprocess.run([npm, "ci", "--ignore-scripts"], cwd=SOURCE, env=environment(), check=True)
    with open(mark, "w", encoding="utf-8") as file:
        file.write(digest)


def build():
    """The site built into artifacts/site/built: fails on Astro's or Svelte's first warning or error, naming it."""
    shutil.rmtree(BUILT, ignore_errors=True)
    result = subprocess.run(["node", os.path.join("node_modules", "astro", "bin", "astro.mjs"), "build"], cwd=SOURCE,
                            env=environment(), capture_output=True, text=True, encoding="utf-8")
    said = result.stdout + result.stderr
    warned = [line for line in said.splitlines() if re.search(r"\bwarn(ing)?\b|\berror\b|\[WARN\]|\[ERROR\]", line, re.I)]
    if result.returncode != 0 or warned:
        sys.exit(f"site: the build {'failed' if result.returncode else 'warned'}:\n{said}")


def made():
    """What the build makes for site/, by path under it: every page, the sitemap, and each file of its own a page loads;
    what no page loads (Astro's renderer for the browser, which no page takes up) is left out, and a page's words naming
    a file the build did not make take none in."""
    files, others = {}, set()
    for folder, _, names in os.walk(BUILT):
        for name in names:
            path = os.path.relpath(os.path.join(folder, name), BUILT).replace(os.sep, "/")
            if path.endswith(".html") or path == "sitemap.xml":
                with open(os.path.join(BUILT, path), "rb") as file:
                    files[path] = file.read()
            else:
                others.add(path)
    loaded = {target.lstrip("/") for text in files.values() for target in re.findall(r'src="(/_astro/[^"]+)"', text.decode("utf-8"))}
    for path in sorted(loaded & others):
        with open(os.path.join(BUILT, path), "rb") as file:
            files[path] = file.read()
    return files


def scripts(files):
    """Each page's script that is not the site's own file, and any code or style written into a page, its tags read as a
    browser reads them (tools/site-words.py's markup)."""
    markup = site_words().markup
    problems = []
    for path, data in files.items():
        if not path.endswith(".html"):
            continue
        text = data.decode("utf-8")
        own = OWN_SCRIPT.findall(text)
        if len(own) != 1:
            problems.append(f"{path} loads the site's script {len(own)} times, where every page loads it once")
        for kind, name, attributes in (tag for tag in markup(text) if tag[0] == "<"):
            written = "<" + name + "".join(f' {attribute}="{value}"' for attribute, value in attributes) + ">"
            if name == "script" and not OWN_SCRIPT.match(written + "</script>") and attributes != (("type", "application/ld+json"),):
                problems.append(f"{path} has a script that is not the site's own file: {written}")
            for attribute in (attribute for attribute, _ in attributes if attribute.startswith("on") or attribute == "style"):
                problems.append(f"{path} writes {attribute}= into an element, which the site's CSP refuses")
            if name == "style":
                problems.append(f"{path} writes code or style into the page")
        if "javascript:" in text:
            problems.append(f"{path} writes code or style into the page")
    return problems


def hydrated():
    """Each component the source has a browser take up (a client: directive): none may, so no page runs Svelte."""
    found = []
    for folder, _, names in os.walk(os.path.join(SOURCE, "src")):
        for name in names:
            if name.endswith((".astro", ".svelte")):
                path = os.path.join(folder, name)
                with open(path, encoding="utf-8") as file:
                    if re.search(r"\sclient:[a-z]+", file.read()):
                        found.append(f"{os.path.relpath(path, ROOT)} has a browser take a component up (client:)")
    return found


def links(files):
    """Each link, source and anchor of a page that leads nowhere, and anything a page loads from another site; the
    script's words, which it says only where they lead somewhere, are passed over."""
    ids = {path: set(re.findall(r'\bid="([^"]+)"', data.decode("utf-8"))) for path, data in files.items() if path.endswith(".html")}

    def found(local):
        for candidate in (local, local.rstrip("/") + "/index.html" if local.rstrip("/") else "index.html", local + ".html"):
            candidate = candidate.lstrip("/")
            if candidate in files or os.path.isfile(os.path.join(SITE, candidate)):
                return candidate
        return None

    problems = []
    for path, data in files.items():
        if not path.endswith(".html"):
            continue
        text = re.sub(r'<template id="site-words">.*?</template>', "", data.decode("utf-8"), flags=re.S)
        for kind, value in re.findall(r'\b(href|src|srcset)="([^"]*)"', text):
            for target in ([part.strip().split(" ")[0] for part in unescape(value).split(",")] if kind == "srcset" else [unescape(value)]):
                if target.startswith(("http://", "https://", "mailto:")):
                    if kind != "href" and not target.startswith(ORIGIN):
                        problems.append(f"{path} loads {target} from another site")
                    continue
                local, _, anchor = target.partition("#")
                place = found(local.split("?")[0]) if local else path
                if place is None:
                    problems.append(f"{path}: {kind} {target} leads nowhere")
                elif anchor and place.endswith(".html") and anchor not in ids.get(place, set()):
                    problems.append(f"{path}: {target} names no id of {place}")
    return problems


def widths(files, wanted=PHONES):
    """Each page that scrolls sideways at a width, with the widest of what passes its edge: every page drawn that wide by
    headless Chrome, from a server on this machine alone answering with these files and what site/ holds by hand."""
    if not os.path.exists(CHROME):
        sys.exit(f"site: the pages' widths are measured with Chrome, which is not at {CHROME}")
    pages = sorted(path for path in files if path.endswith(".html"))
    asked = json.dumps({"pages": [f"/{page}" for page in pages], "widths": list(wanted), "together": 4}).encode("utf-8")
    measured = []
    done = threading.Event()

    class Served(http.server.BaseHTTPRequestHandler):
        def answer(self, body, kind):
            self.send_response(200)
            self.send_header("Content-Type", kind)
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def handle(self):
            # A frame taken away as it loads, or Chrome ended, drops its requests half answered.
            try:
                super().handle()
            except ConnectionError:
                pass

        def do_GET(self):
            path = self.path.split("?")[0].lstrip("/")
            if path == "__asked":
                return self.answer(asked, "application/json")
            if path == "__widths.html":
                with open(PROBE, "rb") as file:
                    return self.answer(file.read(), "text/html; charset=utf-8")
            kind = mimetypes.guess_type(path)[0] or "application/octet-stream"
            if path in files:
                return self.answer(files[path], "text/html; charset=utf-8" if path.endswith(".html") else kind)
            by_hand = os.path.realpath(os.path.join(SITE, path))
            if by_hand.startswith(os.path.realpath(SITE) + os.sep) and os.path.isfile(by_hand):
                with open(by_hand, "rb") as file:
                    return self.answer(file.read(), kind)
            self.send_error(404)

        def do_POST(self):
            measured.extend(json.loads(self.rfile.read(int(self.headers["Content-Length"]))))
            self.send_response(204)
            self.end_headers()
            done.set()

        def log_message(self, *arguments):
            pass

    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Served)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    os.makedirs(os.path.dirname(BUILT), exist_ok=True)
    profile = tempfile.mkdtemp(prefix="chrome-", dir=os.path.dirname(BUILT))
    chrome = subprocess.Popen([CHROME, "--headless=new", "--hide-scrollbars", "--no-first-run", "--no-default-browser-check",
                               "--disable-updater-scheduler", "--use-mock-keychain", "--disable-background-networking",
                               "--disable-component-update", "--disable-sync", "--no-pings", f"--user-data-dir={profile}",
                               "--window-size=1600,900", f"http://127.0.0.1:{server.server_address[1]}/__widths.html"],
                              stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    limit = max(180, MEASURED_WITHIN * len(pages) * len(wanted))
    try:
        answered = done.wait(limit)
    finally:
        chrome.terminate()
        try:
            chrome.wait(10)
        except subprocess.TimeoutExpired:
            chrome.kill()
            chrome.wait()
        server.shutdown()
        server.server_close()
        shutil.rmtree(profile, ignore_errors=True)
    if not answered:
        sys.exit(f"site: Chrome measured no page in {limit:.0f} s")
    problems = []
    for found in sorted(measured, key=lambda found: (found["page"], found["width"])):
        where = f"site/{found['page'].lstrip('/')}, drawn {found['width']} wide,"
        if "failed" in found:
            problems.append(f"{where} could not be measured: {found['failed']}")
        elif found["frame"] != found["width"]:
            problems.append(f"{where} was laid out {found['frame']} wide")
        elif found["wide"] > found["frame"] or found["over"]:
            widest = sorted({(-over["right"], over["what"], over["words"]) for over in found["over"]})[:3]
            past = "; ".join(f"{what} reaches {-right}" + (f" (\"{words}\")" if words else "") for right, what, words in widest)
            problems.append(f"{where} scrolls sideways, {found['wide']} wide" + (f": {past}" if past else ""))
    if len(measured) != len(pages) * len(wanted):
        problems.append(f"Chrome measured {len(measured)} of {len(pages) * len(wanted)} pages and widths")
    return problems


def kept():
    """What site/ holds of the build's making, by path under it."""
    found = {}
    for folder, _, names in os.walk(SITE):
        for name in names:
            path = os.path.relpath(os.path.join(folder, name), SITE).replace(os.sep, "/")
            if MADE.fullmatch(path):
                with open(os.path.join(SITE, path), "rb") as file:
                    found[path] = file.read()
    return found


def built_and_checked():
    build()
    files = made()
    problems = hydrated() + scripts(files) + links(files)
    if problems:
        sys.exit("site: the build makes pages the site cannot serve:\n" + "\n".join(f"  {problem}" for problem in problems))
    return files


def install(files):
    before = kept()
    for path, data in files.items():
        if before.get(path) != data:
            os.makedirs(os.path.dirname(os.path.join(SITE, path)), exist_ok=True)
            with open(os.path.join(SITE, path), "wb") as file:
                file.write(data)
            print(f"wrote site/{path}")
    for path in sorted(set(before) - set(files)):
        os.remove(os.path.join(SITE, path))
        print(f"removed site/{path}, which the build no longer makes")


def write():
    restored()
    install(built_and_checked())
    words = site_words()
    if any(not os.path.exists(path) or words.read(path) != text for path, text in words.everything()[0].items()):
        words.write_all()
        install(built_and_checked())
    return 0


def check():
    restored()
    files = built_and_checked()
    before = kept()
    problems = [f"site/{path} is not what the build makes (just site)" for path in sorted(files) if before.get(path) != files[path]]
    problems += [f"site/{path} is no longer made by the build (just site)" for path in sorted(set(before) - set(files))]
    problems += widths(files)
    if problems:
        print(f"site: {len(problems)} problems:")
        for problem in problems:
            print(f"  {problem}")
    pages = sum(1 for path in files if path.endswith(".html"))
    words = site_words().check()
    if problems or words:
        return 1
    print(f"site: site/ holds the {pages} pages the build makes, each link leading somewhere, the site's script alone, "
          f"none wider than a phone's screen ({', '.join(map(str, PHONES))})")
    return 0


def measure(wanted):
    """site/'s pages as they stand, at each width: 1 naming each that scrolls sideways, else 0."""
    began = time.monotonic()
    files = kept()
    problems = widths(files, wanted)
    pages = sum(1 for path in files if path.endswith(".html"))
    if problems:
        print(f"site: {len(problems)} pages scroll sideways, each at the width named:")
        for problem in problems:
            print(f"  {problem}")
        return 1
    print(f"site: none of site/'s {pages} pages is wider than its screen at {', '.join(map(str, wanted))} "
          f"({time.monotonic() - began:.0f} s)")
    return 0


def main():
    arguments = sys.argv[1:]
    if not arguments:
        sys.exit(write())
    if arguments == ["--check"]:
        sys.exit(check())
    if arguments[0] == "--widths" and all(re.fullmatch(r"[1-9][0-9]{2,3}", width) for width in arguments[1:]):
        sys.exit(measure(tuple(int(width) for width in arguments[1:]) or PHONES))
    sys.exit("just site [--check | --widths [WIDTH...]]")


if __name__ == "__main__":
    main()
