#!/usr/bin/env python3
"""passenger-ide.net built into site/ (site-src: Astro, its components Svelte), each language's words kept in step.
The build's packages are the ones site-src/package-lock.json pins, restored with npm ci on the machine's Node.js; the
pages, the sitemap and the site's one script are made in artifacts/site/built and taken into site/, beside what is written
there by hand (style.css, the pictures, the icons, _headers, robots.txt).
    just site            # the pages built into site/, each language's units brought in step with the English first
    just site --check    # nothing written: fails naming each file of site/ the build makes otherwise, each unit or card
                         # out of step or untranslated, any script but the site's own, and each link that leads nowhere"""
import hashlib
import importlib.util
import os
import re
import shutil
import subprocess
import sys
from html import unescape

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SOURCE = os.path.join(ROOT, "site-src")
SITE = os.path.join(ROOT, "site")
BUILT = os.path.join(ROOT, "artifacts", "site", "built")
ORIGIN = "https://passenger-ide.net"
# What the build makes in site/; everything else there is written by hand.
MADE = re.compile(r"(?:[a-zA-Z-]+/)?[a-z0-9-]+\.html|sitemap\.xml|_astro/[^/]+")
# The one script a page runs: the site's own, by its hashed name.
OWN_SCRIPT = re.compile(r'<script src="/_astro/site\.[A-Za-z0-9_-]+\.js"></script>')


def site_words():
    spec = importlib.util.spec_from_file_location("site_words", os.path.join(ROOT, "tools", "site-words.py"))
    module = importlib.util.module_from_spec(spec)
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
    what no page loads (Astro's renderer for the browser, which no page takes up) is left out."""
    files = {}
    for folder, _, names in os.walk(BUILT):
        for name in names:
            path = os.path.relpath(os.path.join(folder, name), BUILT).replace(os.sep, "/")
            if path.endswith(".html") or path == "sitemap.xml":
                with open(os.path.join(BUILT, path), "rb") as file:
                    files[path] = file.read()
    loaded = {target.lstrip("/") for text in files.values() for target in re.findall(r'src="(/_astro/[^"]+)"', text.decode("utf-8"))}
    for path in sorted(loaded):
        with open(os.path.join(BUILT, path), "rb") as file:
            files[path] = file.read()
    return files


def scripts(files):
    """Each page's script that is not the site's own file, and any code or style written into a page."""
    problems = []
    for path, data in files.items():
        if not path.endswith(".html"):
            continue
        text = data.decode("utf-8")
        own = OWN_SCRIPT.findall(text)
        if len(own) != 1:
            problems.append(f"{path} loads the site's script {len(own)} times, where every page loads it once")
        for tag in re.findall(r"<script\b[^>]*>", text, re.I):
            if not OWN_SCRIPT.match(tag + "</script>") and tag != '<script type="application/ld+json">':
                problems.append(f"{path} has a script that is not the site's own file: {tag}")
        for found in re.findall(r"<[a-z][^>]*\s(on[a-z]+|style)=", text, re.I):
            problems.append(f"{path} writes {found}= into an element, which the site's CSP refuses")
        if re.search(r"<style\b", text, re.I) or "javascript:" in text:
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
    if problems:
        print(f"site: {len(problems)} problems:")
        for problem in problems:
            print(f"  {problem}")
    pages = sum(1 for path in files if path.endswith(".html"))
    words = site_words().check()
    if problems or words:
        return 1
    print(f"site: site/ holds the {pages} pages the build makes, each link leading somewhere, the site's script alone")
    return 0


def main():
    arguments = sys.argv[1:]
    if not arguments:
        sys.exit(write())
    if arguments == ["--check"]:
        sys.exit(check())
    sys.exit("just site [--check]")


if __name__ == "__main__":
    main()
