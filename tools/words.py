#!/usr/bin/env python3
"""Keeps every translation of Passenger's words in step with its English, and holds a release to them. Each neutral .resx
under src/ (and the unit tests' own) is the English; each xlf/Name.<culture>.xlf beside it, XLIFF 1.2 as Arcade's
XliffTasks writes it, one language's translation, written again from its English (stood); each language's unfinished
units are counted, and the desktop's words (DesktopWords.resx) written into tools/linux and tools/mac. Passenger carries
each language of a translation file under src/, as its build does (WordsResources' CarriedLanguages).

A release's notes (docs/release-notes/X.Y.Z.md) are translated in each language carried, docs/release-notes/<tag>/X.Y.Z.md,
which What's New shows in that language, each naming the English it was translated from; a release is held to them apart
from the words (--notes), as notes are written at its end. A preview's (X.Y.Z-preview.N) are in English alone. Its command
line is main's.
"""
import functools
import hashlib
import importlib.util
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ElementTree

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SOURCE = os.path.join(ROOT, "src")
# The build step of the package for Windows Forms, which says something to the person an app is given to.
STEP = os.path.join(ROOT, "tools", "Passenger.WindowsForms.Build")
FOLDERS = [SOURCE, STEP, os.path.join(ROOT, "tests", "Passenger.UnitTests")]
XLIFF = "urn:oasis:names:tc:xliff:document:1.2"
X = "{" + XLIFF + "}"
REVIEW = "needs-review-translation"
# Why a unit is unfinished, as stood says it, and why one marked a person's review is refused (check).
UNTRANSLATED = "untranslated"
OLDER = "older than its English"
MADE_BY_AGENT = "marked a person's review by a commit an agent made: an agent's translation is a machine's (leveraged-mt)"
# A translation made by machine, which a person has not read yet; one with no qualifier is a person's, unless a commit an
# agent made marked it so or changed it since (AGENT).
MACHINE = "leveraged-mt"
# A commit an agent made: its author a bot, or a trailer of its message naming an agent (Claude's, Copilot's, Codex's).
AGENT = re.compile(r"^(?:co-authored-by:.*(?:claude|anthropic\.com|copilot|codex|openai\.com|\[bot\])|claude-session:)", re.I | re.M)
# How a unit marked a person's came to be so, as its target's lines' commits tell (marked_by), or that no history tells it (no repository or git).
BY_AGENT, BY_PERSON, UNTOLD, NO_HISTORY = "agent", "person", None, "no history"
# The commit git blame names for a line no commit has yet.
NOT_COMMITTED = "0" * 40
# The words the desktop shows of Passenger outside its window, and the files each system reads them from: the desktop
# entry's keys and the shared MIME info's comments by file type (Linux), and each language's InfoPlist.strings, keyed by
# the bundle's document kinds in English (macOS, package-mac.sh's Info.plist naming each kind so).
DESKTOP = os.path.join(SOURCE, "Passenger.App", "DesktopWords.resx")
ENTRY = os.path.join(ROOT, "tools", "linux", "io.github.zaneris.passenger.desktop")
TYPES = os.path.join(ROOT, "tools", "linux", "io.github.zaneris.passenger.xml")
BUNDLE = os.path.join(ROOT, "tools", "mac")
ENTRY_KEYS = {"GenericName": "GenericName", "Comment": "Comment"}
TYPE_KEYS = {"application/x-ms-sln": "SolutionType", "application/x-ms-slnx": "XmlSolutionType",
             "application/x-ms-slnf": "SolutionFilterType", "application/x-ms-csproj": "ProjectType",
             "application/x-ms-vbproj": "VisualBasicProjectType", "application/x-ms-fsproj": "FSharpProjectType",
             "application/x-ms-sqlproj": "DatabaseProjectType"}
KIND_KEYS = ("SolutionKind", "ProjectKind", "VisualBasicProjectKind", "FSharpProjectKind",
             "DatabaseProjectKind", "FolderKind")
# The descriptions of the themes Passenger carries (Theme/BuiltIn, its index naming each file), each by its name with no
# spaces (High Contrast's HighContrast), and each theme file's descriptions member written from their translations.
THEME_WORDS = os.path.join(SOURCE, "Passenger.App", "Theme", "ThemeDescriptions.resx")
THEMES = os.path.join(SOURCE, "Passenger.App", "Theme", "BuiltIn")
# The release notes, the English's file a version, each language's translation in a folder of its tag; the line that makes
# notes a stand-in, which a release refuses; and the line that marks a language's notes made by machine (MACHINE's, as a
# unit's qualifier), which a person who speaks the language takes out once they have read them, or written them anew.
NOTES = os.path.join(ROOT, "docs", "release-notes")
STAND_IN = "<!-- Stand-in"
NOTES_MACHINE = f"<!-- {MACHINE}:"
MADE_NOTES_BY_AGENT = f"marked a person's review by a commit an agent made: an agent's translation is a machine's ({NOTES_MACHINE} … -->)"
# The line by which a language's notes name the English they were translated from, its file's SHA-256 (english_named): a
# line of its own, so it stays when a person takes the machine's out, and a release refuses notes whose English changed since.
NOTES_FROM = "<!-- translated-from:"
NOTES_FROM_LINE = (NOTES_FROM + " sha256 {} of the English notes; this line stays through a person's review, and is written again "
                   "once the notes follow a changed English (docs/translating/README.md). -->")
# Why a unit read as its English is refused, and English's function words, which no name or term holds: beside another
# word, what tells a sentence left untranslated (as_english), as no language Passenger carries writes one as English does.
AS_ENGLISH = "left as its English, words a person reads in their own language"
FUNCTION_WORDS = {"a", "an", "the", "of", "in", "on", "at", "to", "from", "by", "for", "with", "without", "into", "onto", "about",
                  "after", "before", "over", "under", "between", "through", "and", "or", "but", "nor", "not", "no", "is", "are",
                  "was", "were", "be", "been", "being", "has", "have", "had", "do", "does", "did", "can", "cannot", "could", "will",
                  "would", "should", "may", "might", "must", "it", "its", "this", "that", "these", "those", "there", "here",
                  "which", "who", "whom", "whose", "what", "when", "where", "while", "why", "how", "than", "then", "as", "if",
                  "so", "yet", "still", "already", "some", "any", "each", "every", "all", "none", "more", "most", "less", "only",
                  "also", "very", "you", "your", "we", "our", "they", "their", "he", "she", "his", "her"}
# A unit whose English reads as a sentence's words but is code, read as written in every language (docs/translating/
# README.md, "What stays as written"), by its .resx and key, with why.
KEPT_AS_CODE = {("DatabaseWords", "ColumnNotNull"): "SQL's NOT NULL, written as the schema's own code"}
# A language Passenger carries by its script, as Linux's locales name the regions writing it: zh-Hans is Simplified
# Chinese, which zh_TW never reads, as .NET's fallback never crosses a script.
LOCALES = {"zh-Hans": ["zh_CN", "zh_SG"], "zh-Hant": ["zh_TW", "zh_HK"]}


def walked(folder):
    for path, folders, names in os.walk(folder):
        folders[:] = [name for name in folders if name not in ("bin", "obj", "node_modules")]
        for name in sorted(names):
            yield os.path.join(path, name)


def neutral_files():
    for folder in FOLDERS:
        for path in walked(folder):
            name = os.path.basename(path)
            if name.endswith(".resx") and name.count(".") == 1:
                yield path


def passengers(resx):
    """Whether a .resx is Passenger's own words, which its build carries: under src/ or the package's step, where the unit tests' are not."""
    return resx.startswith((SOURCE + os.sep, STEP + os.sep))


def carried():
    """The languages Passenger carries: each of a translation file under src/, as the build's CarriedLanguages names them."""
    return {os.path.basename(path).split(".")[-2] for path in walked(SOURCE)
            if path.endswith(".xlf") and os.path.basename(os.path.dirname(path)) == "xlf" and os.path.basename(path).count(".") >= 2}


def translations(folder, stem):
    """The languages a .resx's xlf folder holds a translation of it in."""
    names = os.listdir(folder) if os.path.isdir(folder) else []
    return {name[len(stem) + 1:-len(".xlf")] for name in names if name.startswith(stem + ".") and name.endswith(".xlf")}


def read_resx(path):
    """The English's keys in order, each with its value and comment."""
    entries = []
    for data in ElementTree.parse(path).getroot().iter("data"):
        if data.get("type") is None and data.get("mimetype") is None:
            entries.append((data.get("name"), data.findtext("value") or "", data.findtext("comment") or ""))
    return entries


def read_xliff(path):
    """A translation's units by key: its source, target, the target's state and qualifier."""
    units = {}
    for unit in ElementTree.parse(path).getroot().iter(X + "trans-unit"):
        target = unit.find(X + "target")
        units[unit.get("id")] = (unit.findtext(X + "source") or "", None if target is None else (target.text or ""),
                                 None if target is None else target.get("state"), None if target is None else target.get("state-qualifier"))
    return units


def stood(english, unit):
    """A key's translation (its unit, None for a key gained) in step with its English: (target, state, qualifier) as
    written, and why it is unfinished, None where it is not. With no words of its own it is untranslated, written "new"
    as its English; made from an English since changed, or not yet reviewed, it is older, written for review (shown
    until reviewed, while its arguments match)."""
    source, target, state, qualifier = unit or (english, None, None, None)
    if target is None or state == "new" or not target.strip():
        return (english, "new", None), UNTRANSLATED
    if source != english or state == REVIEW:
        return (target, REVIEW, qualifier), OLDER
    return (target, state, qualifier), None


def escaped(text):
    return text.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


def written(culture, original, entries, units):
    """The XLIFF file's text for the English's entries, each unit as stood writes it, a key lost gone and each note the
    English's comment; and each entry's key, English, translation, why it is unfinished and whether a machine made it."""
    lines = [
        '<?xml version="1.0" encoding="utf-8"?>',
        f'<xliff xmlns="{XLIFF}" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" version="1.2" '
        f'xsi:schemaLocation="{XLIFF} xliff-core-1.2-transitional.xsd">',
        f'  <file datatype="xml" source-language="en" target-language="{culture}" original="{original}">',
        "    <body>",
    ]
    stands = []
    for key, english, comment in entries:
        (target, state, qualifier), why = stood(english, units.get(key))
        stands.append((key, english, target, why, qualifier == MACHINE))
        qualified = f' state-qualifier="{qualifier}"' if qualifier else ""
        lines += [
            f'      <trans-unit id="{key}">',
            f"        <source>{escaped(english)}</source>",
            f'        <target state="{state}"{qualified}>{escaped(target)}</target>',
            f"        <note>{escaped(comment)}</note>" if comment else "        <note />",
            "      </trans-unit>",
        ]
    lines += ["    </body>", "  </file>", "</xliff>"]
    return "\n".join(lines) + "\n", stands


def target_lines(text):
    """Each unit's target in an XLIFF file's text, by key: the numbers of its first and last lines (from 1)."""
    spans, key, first = {}, None, None
    for number, line in enumerate(text.split("\n"), 1):
        opened = re.search(r'<trans-unit id="([^"]+)"', line)
        if opened:
            key, first = opened.group(1), None
        if key is not None and first is None and "<target" in line:
            first = number
        if key is not None and first is not None and ("</target>" in line or re.search(r"<target[^>]*/>", line)):
            spans[key], key = (first, number), None
    return spans


def worded_lines(text, span):
    """The numbers of a target's lines (its span, as target_lines gives it) that hold more than white space: an empty line
    between its paragraphs stays blamed on whichever commit first wrote it, which says nothing of who wrote the words; all
    of them where none does."""
    rows = text.split("\n")
    every = range(span[0], span[1] + 1)
    return [number for number in every if rows[number - 1].strip()] or list(every)


def blamed(path):
    """What last wrote each line of a file (by its number, from 1) as git blame tells it: its commit, NOT_COMMITTED for a
    line not committed yet, None for one at a shallow history's edge (a root commit is one only there); and each commit's
    own path of the file. None for both where git cannot tell (no repository, no git)."""
    folder = os.path.dirname(path)
    try:
        shallow = subprocess.run(["git", "-C", folder, "rev-parse", "--is-shallow-repository"], capture_output=True, text=True)
        run = subprocess.run(["git", "-C", folder, "blame", "--porcelain", *([] if shallow.stdout.strip() == "true" else ["--root"]),
                              "--", os.path.basename(path)], capture_output=True, text=True, encoding="utf-8", errors="replace")
    except OSError:
        return None, None
    if run.returncode != 0:
        return None, None
    lines, names, edge, commit = {}, {}, set(), None
    for line in run.stdout.split("\n"):
        header = re.match(r"([0-9a-f]{40}) \d+ (\d+)", line)
        if header:
            commit = header.group(1)
            lines[int(header.group(2))] = commit
        elif line == "boundary":
            edge.add(commit)
        elif line.startswith("filename "):
            names[commit] = line[len("filename "):]
    return {number: None if commit in edge else commit for number, commit in lines.items()}, names


@functools.lru_cache(maxsize=None)
def parents():
    """Each commit of the history checked out, with its parents."""
    run = subprocess.run(["git", "-C", ROOT, "rev-list", "--parents", "HEAD"], capture_output=True, text=True)
    return {commit: before for commit, *before in map(str.split, run.stdout.splitlines())}


@functools.lru_cache(maxsize=32)
def ancestors(commit):
    """The commits a commit was made on, however many merges between: its date says nothing of it, as a commit picked onto
    another branch keeps its author's date and a branch merged later holds earlier ones."""
    found, left = set(), [commit]
    while left:
        for before in parents().get(left.pop(), ()):
            if before not in found:
                found.add(before)
                left.append(before)
    return found


@functools.lru_cache(maxsize=32)
def targets_at(commit, name):
    """Each unit's target in an XLIFF file as a commit left it, by key: its lines. Empty where the commit has no such file."""
    run = subprocess.run(["git", "-C", ROOT, "show", f"{commit}:{name}"], capture_output=True, text=True, encoding="utf-8", errors="replace")
    rows = run.stdout.split("\n")
    return {key: rows[first - 1:last] for key, (first, last) in target_lines(run.stdout).items()} if run.returncode == 0 else {}


def agents(commits):
    """Those of the commits an agent made (AGENT), as git tells each's author and message."""
    if not commits:
        return set()
    run = subprocess.run(["git", "-C", ROOT, "show", "-s", "--format=%H%x00%an%x00%B%x1e", *sorted(commits)],
                         capture_output=True, text=True, encoding="utf-8", errors="replace")
    found = set()
    for record in run.stdout.split("\x1e"):
        parts = record.strip("\n").split("\x00")
        if len(parts) == 3 and (parts[1].endswith("[bot]") or AGENT.search(parts[2])):
            found.add(parts[0])
    return found


def marked_by(path, keys):
    """How each of the keys' units in an XLIFF file came to be marked a person's review (translated, no qualifier), its
    review the commit that wrote its <target> tag's line, where the mark stands: BY_AGENT where an agent made it, or wrote
    a line the review did not keep (kept_by_review); BY_PERSON where none did; UNTOLD where history cannot tell yet (the
    review or a line not committed, a shallow history's edge); NO_HISTORY where there is none (no repository, no git)."""
    lines, names = blamed(path) if keys else (None, None)
    if lines is None:
        return {key: NO_HISTORY for key in keys}
    text = open(path, encoding="utf-8").read()
    rows, spans = text.split("\n"), target_lines(text)
    written = {key: [(lines.get(number), rows[number - 1]) for number in worded_lines(text, spans[key])] if key in spans else [(None, "")]
               for key in keys}
    made = agents({commit for target in written.values() for commit, _ in target if commit not in (None, NOT_COMMITTED)})

    def by(key):
        review = written[key][0][0]
        if review == NOT_COMMITTED:
            return UNTOLD
        if any(commit in made and not kept_by_review(key, commit, row, review, names.get(review)) for commit, row in written[key]):
            return BY_AGENT
        return UNTOLD if any(commit in (None, NOT_COMMITTED) for commit, _ in written[key]) else BY_PERSON

    return {key: by(key) for key in keys}


def kept_by_review(key, commit, row, review, name):
    """Whether a line of a unit's target was there for its review to read and keep: written by a commit the review was made
    on, and in the target as the review left it, which a merge resolved by hand can undo with a line older than the
    review. Never where history cannot tell."""
    return review is not None and commit in ancestors(review) and row in targets_at(review, name).get(key, ())


def persons_marks(path, units):
    """The keys of an XLIFF file's units (as read_xliff reads them) marked a person's review: translated, no qualifier."""
    return [key for key, (_, target, state, qualifier) in units.items()
            if state == "translated" and not qualifier and target and target.strip()]


def counted(count, thing):
    return f"{count} {thing}" + ("" if count == 1 else "s")


def shown(path):
    return os.path.relpath(path, ROOT).replace(os.sep, "/")



def desktop_words():
    """The desktop's words in each language, as translated reads them; None where there is no such .resx."""
    return translated(DESKTOP)


def locales(culture):
    """The locales a desktop entry and shared MIME info name a language by: a language as itself, a region's with an
    underscore (pt_BR), a script's as the regions writing it (LOCALES)."""
    if culture in LOCALES:
        return LOCALES[culture]
    parts = culture.split("-")
    if len(parts) == 1:
        return [culture]
    if len(parts) == 2 and re.fullmatch(r"[A-Z]{2}|[0-9]{3}", parts[1]):
        return [f"{parts[0]}_{parts[1]}"]
    sys.exit(f"words: no Linux locale is known for {culture}: name the regions that write it in LOCALES (tools/words.py)")


def entry_value(text):
    """A desktop entry's value as its specification escapes one: a backslash, a line break, a tab, a leading space."""
    text = text.replace("\\", "\\\\").replace("\n", "\\n").replace("\t", "\\t").replace("\r", "\\r")
    return "\\s" + text[1:] if text.startswith(" ") else text


def entry_text(text, shown):
    """The desktop entry with each of ENTRY_KEYS in English and in each language that translates it, below it."""
    lines = []
    for line in text.split("\n"):
        key = line.split("=", 1)[0]
        if re.fullmatch(r"(?:" + "|".join(ENTRY_KEYS) + r")\[[^\]]*\]", key):
            continue
        if key not in ENTRY_KEYS or "=" not in line:
            lines.append(line)
            continue
        name = ENTRY_KEYS[key]
        lines.append(f"{key}={entry_value(shown['en'][name])}")
        for culture, words in shown.items():
            if culture != "en" and name in words:
                lines += [f"{key}[{locale}]={entry_value(words[name])}" for locale in locales(culture)]
    return "\n".join(lines)


def types_text(text, shown):
    """The shared MIME info with each type of TYPE_KEYS commented on in English and in each language that translates it."""
    lines = []
    within = None
    for line in text.split("\n"):
        opened = re.match(r'(\s*)<mime-type type="([^"]+)">', line)
        if opened and opened.group(2) in TYPE_KEYS:
            within = TYPE_KEYS[opened.group(2)]
            lines.append(line)
            indent = opened.group(1) + "    "
            lines.append(f"{indent}<comment>{escaped(shown['en'][within])}</comment>")
            for culture, words in shown.items():
                if culture != "en" and within in words:
                    lines += [f'{indent}<comment xml:lang="{locale}">{escaped(words[within])}</comment>' for locale in locales(culture)]
            continue
        if "</mime-type>" in line:
            within = None
        if within is not None and re.match(r"\s*<comment[ >]", line):
            continue
        lines.append(line)
    return "\n".join(lines)


def strings_value(text):
    return '"' + text.replace("\\", "\\\\").replace('"', '\\"').replace("\n", "\\n") + '"'


def bundle_files(shown):
    """Each language's InfoPlist.strings (English's and each carried language's, by its tag), naming the bundle's document
    kinds, keyed by their English, as Launch Services looks each up: the folders that declare the bundle's languages."""
    files = {}
    for culture, words in shown.items():
        lines = [f"/* The bundle's document kinds in {culture}: written by just words (tools/words.py) from "
                 "src/Passenger.App/DesktopWords.resx. */"]
        lines += [f"{strings_value(shown['en'][key])} = {strings_value(words[key])};" for key in KIND_KEYS if key in words]
        files[os.path.join(BUNDLE, f"{culture}.lproj", "InfoPlist.strings")] = "\n".join(lines) + "\n"
    return files


def translated(resx):
    """A .resx's words in each language, by key: English ("en") from the .resx, then each language Passenger carries in its
    order, holding the units its translation shows (every one not new); None where there is no such .resx."""
    if not os.path.exists(resx):
        return None
    shown = {"en": {key: english for key, english, _ in read_resx(resx)}}
    folder, name = os.path.split(resx)
    for culture in sorted(carried()):
        path = os.path.join(folder, "xlf", f"{name[:-len('.resx')]}.{culture}.xlf")
        units = read_xliff(path) if os.path.exists(path) else {}
        shown[culture] = {key: target for key, (_, target, state, _) in units.items()
                          if key in shown["en"] and target and target.strip() and state != "new"}
    return shown


def theme_files():
    """Each theme file Passenger carries with the text just words writes it with: its descriptions member holding its
    description in each language translating it, by its tag; and why each is refused, its description not its English
    in ThemeDescriptions.resx, no key there describing it, or its name in the index no file of the index's folder."""
    said = translated(THEME_WORDS)
    index = os.path.join(THEMES, "passenger-themes.json")
    if said is None or not os.path.exists(index):
        return {}, []
    files, refused = {}, []
    beside = set(os.listdir(THEMES))
    for listed in json.load(open(index, encoding="utf-8"))["themes"]:
        if not isinstance(listed, str) or listed not in beside or not os.path.isfile(os.path.join(THEMES, listed)):
            refused.append(f"{shown(index)}: it lists {json.dumps(listed, ensure_ascii=False)}, which is no file beside it")
            continue
        path = os.path.join(THEMES, listed)
        text = open(path, encoding="utf-8").read()
        theme = json.loads(text)
        key = re.sub(r"\W", "", theme["name"])
        if key not in said["en"]:
            refused.append(f"{shown(path)}: {shown(THEME_WORDS)} has no {key} describing {theme['name']}")
            continue
        if theme.get("description") != said["en"][key]:
            refused.append(f"{shown(path)}: its description is not {shown(THEME_WORDS)}'s {key}, its English")
        text = re.sub(r'\n  "descriptions": \{\n(?:    .*\n)*?  \},', "", text)
        given = [f"    {json.dumps(culture)}: {json.dumps(words[key], ensure_ascii=False)}"
                 for culture, words in said.items() if culture != "en" and key in words]
        if given:
            text = re.sub(r'(\n  "description": .*,)', lambda m: m.group(1) + '\n  "descriptions": {\n' + ",\n".join(given) + "\n  },", text, count=1)
        files[path] = text
    return files, refused


def desktop_files():
    """Each file of the desktop's words with the text just words writes it with; empty where there is no such .resx."""
    shown = desktop_words()
    if shown is None:
        return {}
    files = bundle_files(shown)
    for path, make in ((ENTRY, entry_text), (TYPES, types_text)):
        if os.path.exists(path):
            files[path] = make(open(path, encoding="utf-8").read(), shown)
    files.update(theme_files()[0])
    return files


def desktop_stale():
    """Each file of the desktop's words that is not as just words writes it, or is no language's: one carried no more."""
    files = desktop_files()
    stale = [path for path, text in files.items()
             if not os.path.exists(path) or open(path, encoding="utf-8").read() != text]
    if files and os.path.isdir(BUNDLE):
        stale += [os.path.join(BUNDLE, name) for name in sorted(os.listdir(BUNDLE))
                  if name.endswith(".lproj") and os.path.join(BUNDLE, name, "InfoPlist.strings") not in files]
    return stale


def write_desktop():
    """Each file of the desktop's words as desktop_files makes it, and a language's bundle folder taken out once it is
    carried no more."""
    files = desktop_files()
    for path, text in files.items():
        before = open(path, encoding="utf-8").read() if os.path.exists(path) else None
        if text != before:
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, "w", encoding="utf-8", newline="\n") as out:
                out.write(text)
            print(f"wrote {shown(path)}")
    for folder in desktop_stale():
        if folder.endswith(".lproj"):
            for name in os.listdir(folder):
                os.remove(os.path.join(folder, name))
            os.rmdir(folder)
            print(f"removed {shown(folder)}, a language Passenger carries no more")


def xlf_tool():
    """tools/xlf.py, beside this script: its reading of a message (Pattern) and the names written as they are (KEPT)."""
    spec = importlib.util.spec_from_file_location("passenger_xlf", os.path.join(os.path.dirname(os.path.abspath(__file__)), "xlf.py"))
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


def as_english(xlf, english):
    """Whether a unit's English, translated as it is, is words left untranslated: once its arguments, the names written as
    they are in every language (xlf.py's KEPT) and its code (a word of other characters than letters, a capital after a
    small letter, or capitals throughout: .env, launchSettings.json) are left out, two words or more remain, one of them
    English's function words (FUNCTION_WORDS: of, in, by, the...). A name or term holds none (Caps Lock, Hot Reload), and a
    lone word may be the language's own too (Code, Build; in, in German's {name} in .env), so neither is refused."""
    try:
        text = xlf.text_of(xlf.Pattern(english).parts)
    except xlf.Wrong:
        text = english
    for name in sorted(xlf.KEPT, key=len, reverse=True):
        text = re.sub(r"(?<![\w.])" + re.escape(name) + r"(?!\w)", " ", text)
    plain = [word for word in (token.lstrip("([{\"“‘").rstrip(")]}\"”’:;,.!?…") for token in re.split(r"[\s\x00]+", text))
             if re.fullmatch(r"[A-Za-z]+(?:['’][a-z]+)?", word) and not re.search(r"[a-z][A-Z]", word) and not re.fullmatch(r"[A-Z]{2,}s?", word)]
    return len(plain) >= 2 and any(word in FUNCTION_WORDS for word in plain)


def check():
    """Fails naming each language's file a .resx of Passenger's words lacks, each unit unfinished in one, each translated
    as its English where that English is a sentence's words (as_english), and each marked a person's review by a commit an
    agent made, writing nothing; tells first, never failing for them, the other units translated as their English, as a
    name may be, and those marked a person's that history cannot tell of yet."""
    xlf = xlf_tool()
    languages = sorted(carried())
    refused, same, untold = [], {}, []
    missing = marked = unhistoried = 0
    for resx in filter(passengers, neutral_files()):
        folder, name = os.path.split(resx)
        stem = name[:-len(".resx")]
        entries = read_resx(resx)
        for culture in languages:
            path = os.path.join(folder, "xlf", f"{stem}.{culture}.xlf")
            if not os.path.exists(path):
                missing += 1
                refused.append((culture, f"{shown(path)} is missing, so {name} is {UNTRANSLATED}"))
                continue
            units = read_xliff(path)
            _, stands = written(culture, f"../{name}", entries, units)
            for key, english, target, why, _ in stands:
                if why:
                    refused.append((culture, f"{shown(path)}: {key} is {why}"))
                elif target == english and (stem, key) not in KEPT_AS_CODE and as_english(xlf, english):
                    refused.append((culture, f"{shown(path)}: {key} is {AS_ENGLISH}: {english}".replace("\n", "\\n")))
                elif target == english:
                    same.setdefault((shown(resx), key, english), []).append(culture)
            for key, by in marked_by(path, persons_marks(path, units)).items():
                if by == BY_AGENT:
                    marked += 1
                    refused.append((culture, f"{shown(path)}: {key} is {MADE_BY_AGENT}"))
                elif by == UNTOLD:
                    untold.append(f"{shown(path)}: {key}")
                elif by == NO_HISTORY:
                    unhistoried += 1
    print(f"words: {counted(len(same), 'unit')} read as the English in some language, as a name may (never refused):")
    for (resx, key, english), cultures in sorted(same.items()):
        print(f"  {resx}: {key} in {', '.join(cultures)}: {english}".replace("\n", "\\n"))
    if unhistoried:
        print(f"words: no git history here tells whose review a unit marked a person's is, so {counted(unhistoried, 'unit')} "
              "marked so are not judged (a release's check runs over the repository's whole history)")
    if untold:
        print(f"words: {counted(len(untold), 'unit')} marked a person's review that no commit tells of yet (not committed, or "
              "past a shallow history's edge), judged once committed:")
        for line in untold:
            print(f"  {line}")
    stale = desktop_stale()
    if stale:
        print(f"words: {counted(len(stale), 'file')} of the desktop's and the carried themes' words not as just words writes "
              f"them from {shown(DESKTOP)} and {shown(THEME_WORDS)} (run just words):")
        for path in stale:
            print(f"  {shown(path)}")
    themes_refused = theme_files()[1]
    if themes_refused:
        print(f"words: {counted(len(themes_refused), 'theme')} Passenger carries not described in {shown(THEME_WORDS)} as its file "
              "describes it, in English, or listed with no file of its own:")
        for line in themes_refused:
            print(f"  {line}")
    if refused:
        print(f"words: {counted(len(refused) - missing - marked, 'unit')} unfinished, {counted(marked, 'unit')} marked a person's "
              f"review by an agent and {counted(missing, 'file')} missing in the languages Passenger carries ({', '.join(languages)}), "
              "which a release refuses until each is translated and each machine's translation marked so (just words begins a "
              "missing file):")
        for culture, line in sorted(refused, key=lambda refusal: refusal[0]):
            print(f"  {culture}: {line}")
        return 1
    if stale or themes_refused:
        return 1
    print(f"words: every word of Passenger's is translated in each language it carries ({', '.join(languages)})")
    return 0


def notes_written_by(path):
    """How a language's notes with no machine's mark came to be so, as the commit that last changed their file tells:
    BY_AGENT where an agent made it, BY_PERSON where a person did, UNTOLD where history cannot tell yet (changed since,
    never committed, or a shallow history's edge), NO_HISTORY where there is none (no repository, no git)."""
    folder, name = os.path.split(path)
    try:
        changed = subprocess.run(["git", "-C", folder, "status", "--porcelain", "--", name], capture_output=True, text=True)
        last = subprocess.run(["git", "-C", folder, "log", "-1", "--format=%H %P", "--", name], capture_output=True, text=True)
        shallow = subprocess.run(["git", "-C", folder, "rev-parse", "--is-shallow-repository"], capture_output=True, text=True)
    except OSError:
        return NO_HISTORY
    if changed.returncode != 0 or last.returncode != 0:
        return NO_HISTORY
    commit = last.stdout.split()
    if changed.stdout.strip() or not commit or (len(commit) == 1 and shallow.stdout.strip() == "true"):
        return UNTOLD
    return BY_AGENT if agents({commit[0]}) else BY_PERSON


def english_named(data):
    """The name a translation gives the English notes it was made from: the SHA-256 of their bytes, each line break read
    as LF, so a checkout's line endings never make a translation stale."""
    return hashlib.sha256(data.replace(b"\r\n", b"\n")).hexdigest()


def translated_from(lines):
    """The English a language's notes say they were translated from (english_named), empty where their line names none,
    None where they have no such line."""
    for line in lines:
        if line.strip().startswith(NOTES_FROM):
            named = re.search(r"\b[0-9a-f]{64}\b", line)
            return named.group(0) if named else ""
    return None


def english_when(english, named):
    """The newest commit whose English notes a translation names, by which git shows what changed since; None where no
    commit here holds them (written between commits, a shallow history, no repository or git)."""
    folder, name = os.path.split(english)
    try:
        log = subprocess.run(["git", "-C", folder, "log", "--format=%h", "--", name], capture_output=True, text=True)
        for commit in log.stdout.split() if log.returncode == 0 else []:
            then = subprocess.run(["git", "-C", folder, "show", f"{commit}:./{name}"], capture_output=True)
            if then.returncode == 0 and english_named(then.stdout) == named:
                return commit
    except OSError:
        pass
    return None


def notes_stamp(version, cultures):
    """Says each named language's notes of a version are translated from the English as it stands: writes the line naming
    it, in place of one naming an earlier English, else after the machine's line, else first. Nothing is written unless
    every language named is carried and has notes of the version that are no stand-in."""
    english = os.path.join(NOTES, f"{version}.md")
    if not os.path.exists(english):
        sys.exit(f"{shown(english)} is not written, so {version} has no notes to translate")
    paths = {culture: os.path.join(NOTES, culture, f"{version}.md") for culture in cultures}
    languages = carried()
    texts = {}
    for culture, path in paths.items():
        if culture not in languages:
            sys.exit(f"{culture} is no language Passenger carries ({', '.join(sorted(languages))})")
        if not os.path.exists(path):
            sys.exit(f"{shown(path)} is missing: translate {shown(english)} first")
        with open(path, encoding="utf-8", newline="") as file:
            texts[culture] = file.read()
        if any(line.startswith(STAND_IN) for line in texts[culture].splitlines()):
            sys.exit(f"{shown(path)} is still the stand-in: translate {shown(english)} first")
    line = NOTES_FROM_LINE.format(english_named(open(english, "rb").read()))
    for culture, path in paths.items():
        lines = texts[culture].splitlines(keepends=True)
        end = "\r\n" if lines and lines[0].endswith("\r\n") else "\n"
        named = [at for at, other in enumerate(lines) if other.strip().startswith(NOTES_FROM)]
        machine = [at for at, other in enumerate(lines) if other.strip().startswith(NOTES_MACHINE)]
        if named:
            lines[named[0]] = line + end
        else:
            lines.insert(machine[0] + 1 if machine else 0, line + end)
        text = "".join(lines)
        if text != texts[culture]:
            with open(path, "w", encoding="utf-8", newline="") as out:
                out.write(text)
            print(f"wrote {shown(path)}")
    return 0


def notes_check(version):
    """Fails naming each language Passenger carries whose notes of a version are missing, still the stand-in, name no
    English they were translated from or one the English has changed since, or have no machine's mark though a commit an
    agent made last wrote them, writing nothing; tells first, never failing for them, the languages whose notes a machine
    made alone and those no commit tells of yet. A version whose English notes are not written fails too, a preview's
    held to no more than that."""
    languages = sorted(carried())
    english = os.path.join(NOTES, f"{version}.md")
    if not os.path.exists(english):
        print(f"words: {shown(english)} is not written, so {version} has no notes, which a release refuses until it has")
        return 1
    if "-" in version:
        print(f"words: {version} is a preview, whose notes are in English alone")
        return 0
    refused, machine, untold = [], [], []
    unhistoried = 0
    stands = english_named(open(english, "rb").read())
    earlier = {}
    for culture in languages:
        path = os.path.join(NOTES, culture, f"{version}.md")
        if not os.path.exists(path):
            refused.append(f"  {culture}: {shown(path)} is missing")
            continue
        lines = open(path, encoding="utf-8").read().split("\n")
        named = translated_from(lines)
        if any(line.startswith(STAND_IN) for line in lines):
            refused.append(f"  {culture}: {shown(path)} is still the stand-in")
        elif not named:
            refused.append(f"  {culture}: {shown(path)} names no English it was translated from "
                           f"(just words --notes {version} --stamp {culture}, once it says what {shown(english)} says)")
        elif named != stands:
            if named not in earlier:
                earlier[named] = english_when(english, named)
            since = f": git diff {earlier[named]} -- {shown(english)} shows what changed since" if earlier[named] else ""
            refused.append(f"  {culture}: {shown(path)} was translated from an earlier {shown(english)}{since} "
                           f"(just words --notes {version} --stamp {culture}, once it says what the English now says)")
        elif any(line.strip().startswith(NOTES_MACHINE) for line in lines):
            machine.append(culture)
        else:
            by = notes_written_by(path)
            if by == BY_AGENT:
                refused.append(f"  {culture}: {shown(path)} is {MADE_NOTES_BY_AGENT}")
            elif by == UNTOLD:
                untold.append(f"  {culture}: {shown(path)}")
            elif by == NO_HISTORY:
                unhistoried += 1
    if machine:
        print(f"words: {version}'s notes are made by machine alone in {counted(len(machine), 'language')} ({', '.join(machine)}), "
              "for a person who speaks each to read (never refused)")
    if unhistoried:
        print(f"words: no git history here tells whose review {counted(unhistoried, 'language')}'s notes of {version} are, "
              "so they are not judged (a release's check runs over the repository's whole history)")
    if untold:
        print(f"words: {counted(len(untold), 'language')}'s notes of {version} marked a person's that no commit tells of yet "
              "(not committed, or past a shallow history's edge), judged once committed:")
        print("\n".join(untold))
    if refused:
        print(f"words: {version}'s notes are not finished in {counted(len(refused), 'language')} of those Passenger carries "
              f"({', '.join(languages)}), which a release refuses until each is translated from {shown(english)} as it stands, "
              "saying so, and each machine's translation marked so:")
        print("\n".join(refused))
        return 1
    print(f"words: {version}'s notes are in each language Passenger carries ({', '.join(languages)})")
    return 0


def main():
    """just words: every file brought in step, a .resx under src/ begun in each language carried; --add de: a file begun
    for a new language beside each too; --check: nothing written, fails naming each unfinished word, file missing or out of
    step, and review an agent marked; --notes 0.5.2: nothing written, fails naming its notes not written, or each language
    whose are missing, the stand-in, an agent's unmarked or of an earlier English; --notes 0.5.2 --stamp de fr: German's
    and French's notes of 0.5.2 say they are translated from the English as it stands."""
    arguments = sys.argv[1:]
    if arguments == ["--check"]:
        sys.exit(check())
    if len(arguments) >= 2 and arguments[0] == "--notes" and (len(arguments) == 2 or (len(arguments) > 3 and arguments[2] == "--stamp")):
        if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+(-preview\.[1-9][0-9]*)?", arguments[1]):
            sys.exit(f"{arguments[1]} is no version X.Y.Z in numbers, nor a preview's, X.Y.Z-preview.N")
        if "-" in arguments[1] and arguments[2:]:
            sys.exit(f"{arguments[1]} is a preview, whose notes are in English alone")
        sys.exit(notes_stamp(arguments[1], arguments[3:]) if arguments[2:] else notes_check(arguments[1]))
    if arguments and (len(arguments) != 2 or arguments[0] != "--add"):
        sys.exit("just words [--add LANGUAGE | --check | --notes X.Y.Z [--stamp LANGUAGE...]]")
    added = arguments[1:]
    if added and not re.fullmatch(r"[a-z]{2,3}(-[A-Za-z0-9]{2,8})*", added[0]):
        sys.exit(f"{added[0]} is no language tag")
    totals = {}
    languages = carried().union(added)
    for resx in neutral_files():
        folder, name = os.path.split(resx)
        stem = name[:-len(".resx")]
        xlf = os.path.join(folder, "xlf")
        cultures = sorted(translations(xlf, stem) | (languages if passengers(resx) else set()))
        entries = read_resx(resx)
        for culture in cultures:
            path = os.path.join(xlf, f"{stem}.{culture}.xlf")
            units = read_xliff(path) if os.path.exists(path) else {}
            text, stands = written(culture, f"../{name}", entries, units)
            os.makedirs(xlf, exist_ok=True)
            before = open(path, encoding="utf-8").read() if os.path.exists(path) else None
            if text != before:
                with open(path, "w", encoding="utf-8", newline="\n") as out:
                    out.write(text)
                print(f"wrote {shown(path)}")
            if passengers(resx):
                total = totals.setdefault(culture, {None: 0, UNTRANSLATED: 0, OLDER: 0, MACHINE: 0, BY_AGENT: 0})
                by_agent = {key for key, by in marked_by(path, persons_marks(path, read_xliff(path))).items() if by == BY_AGENT}
                for key, _, _, why, machine in stands:
                    total[why] += 1
                    total[MACHINE] += why is None and (machine or key in by_agent)
                total[BY_AGENT] += len(by_agent)
    write_desktop()
    for culture, total in sorted(totals.items()):
        units = total[None] + total[UNTRANSLATED] + total[OLDER]
        agent = f" ({total[BY_AGENT]} marked a person's by an agent's commit, which just words --check refuses)" if total[BY_AGENT] else ""
        print(f"{culture}: {total[None]} of {units} translated ({total[None] - total[MACHINE]} reviewed by a person, "
              f"{total[MACHINE]} by machine alone{agent}), {total[UNTRANSLATED]} untranslated, {total[OLDER]} older than their English")


if __name__ == "__main__":
    main()
