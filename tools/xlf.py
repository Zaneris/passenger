#!/usr/bin/env python3
"""Helps translate Passenger's words the same way in every language (docs/translating/README.md):
    just xlf status LANG                          # each area's units: untranslated, older, by machine, reviewed
    just xlf export LANG [--file NAME | --area AREA] [--all] > todo.json   # what is still to translate
    just xlf import LANG done.json [--reviewed]   # each record's "target" written into its xlf file
    just xlf check LANG [--file NAME | --area AREA] [--notes]   # what the build refuses, and what reads wrong

export writes records {resx, id, source, note, target, state}: fill in each "target" and give them to import, which writes each
by machine (leveraged-mt), or as a person's review with --reviewed, refusing what check errs on, a review an agent's commit marked too.
Given a record that is not as export wrote it (its resx none of the .resx export writes from), import names it and writes nothing.
"""
import argparse
import importlib.util
import json
import os
import re
import sys
import unicodedata

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
sys.dont_write_bytecode = True
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
REVIEW = "needs-review-translation"
MT = "leveraged-mt"
# Where a count's words differ for a million (fr "1 000 000 de fichiers"), the case "many" says it.
MANY_HINT = {"fr": "de", "es": "de", "it": "di", "pt": "de"}
# Titles a menu, a tab or a stripe shows: the bound of the pseudo-locale's 40% is a warning there, a note elsewhere.
TITLES = ("ActionTitles", "MenuTitles", "ToolWindowTitles", "ActionGroups", "EditorActionTitles", "SharedWords")
# Names written as they are in every language (docs/translating/README.md, "What stays as written"); a target keeps each
# its English has.
KEPT = ["Passenger", ".NET", "C#", "F#", "NuGet", "MSBuild", "Roslyn", "Git", "GitHub", "Godot", "GDScript", "Aspire",
        "AppHost", "Docker", "Podman", "Avalonia", "WPF", "WinUI", "MAUI", "Blazor", "Razor", "EF Core", "Reqnroll",
        "SpecFlow", "Gherkin", "xUnit", "NUnit", "MSTest", "VSTest", "Vim", "VS Code", "Visual Studio", "Xcode",
        "Android", "iOS", "macOS", "Linux", "WSL", "SQLite", "PostgreSQL", "SQL Server", "MySQL", "OpenAPI", "JSON",
        "YAML", "XAML", "XML", "HTML", "CSS", "TypeScript", "JavaScript", "Node.js", "npm", "ESLint", "Prettier",
        "Chrome", "Chromium", "MCP", "SDK", "Dockerfile", "dotnet", "Mac Catalyst", "Windows Forms", "Open VSX"]
# The owner's names: DB Deck in each language, and words step back debugging is never called.
DB_DECK = {"de": "DB-Deck", "fr": "Pont BDD", "es": "Cubierta BD", "it": "Ponte DB", "pt": "Convés BD",
           "zh-Hans": "数据库工作台", "hi": "DB डेक", "pa": "DB ਡੈੱਕ", "ja": "DB デッキ", "tr": "DB Güvertesi", "ru": "Панель БД"}
NEVER = {"de": ["verlaufsbezogenes Debuggen", "Verlaufsdebugging", "historisches Debugging"], "fr": ["débogage historique"],
         "es": ["depuración histórica", "depuración del historial"], "it": ["debug cronologico", "debug storico"],
         "pt": ["depuração histórica", "depuração de histórico"], "zh-Hans": ["历史调试", "历史记录调试"],
         "hi": ["ऐतिहासिक डीबगिंग"], "pa": ["ਇਤਿਹਾਸਕ ਡੀਬੱਗਿੰਗ"], "ja": ["履歴デバッグ", "ヒストリカル デバッグ"],
         "tr": ["geçmiş hata ayıklama", "geçmişe dönük hata ayıklama", "tarihsel hata ayıklama"],
         "ru": ["историческая отладка"]}
CJK = re.compile(r"[㐀-鿿豈-﫿]")
# Japanese words: kana (the long vowel mark among them) and the Han characters CJK reads.
JAPANESE = re.compile(r"[\u3041-\u309f\u30a0-\u30ff㐀-鿿豈-﫿]")
# Each language written in such characters, by its tag: what reads as its words, its name and its full-width marks, for
# the checks of its punctuation and spacing; Japanese takes Visual Studio's half-width : ? ! ( ) beside its words instead.
WIDE = {"zh-Hans": (CJK, "Chinese", "，；：！？（）"), "ja": (JAPANESE, "Japanese", None)}


def words_module(root):
    spec = importlib.util.spec_from_file_location("passenger_words", os.path.join(root, "tools", "words.py"))
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module


def categories(root, lang):
    """The plural categories CLDR gives a language, as src/Passenger.Core/PluralRules.Cldr.cs (just cldr) holds them."""
    text = open(os.path.join(root, "src", "Passenger.Core", "PluralRules.Cldr.cs"), encoding="utf-8").read()
    language = lang.split("-")[0]
    for line in text.split("\n"):
        named = re.fullmatch(r'\s*((?:"[\w-]+"(?: or )?)+) => (Set\d+)\(o\),', line)
        if named and f'"{language}"' in named.group(1).split(" or "):
            body = text[text.index(f"private static string {named.group(2)}("):]
            body = body[:body.index("\n    }")]
            return set(re.findall(r'return "(\w+)";', body)) | {"other"}
    return {"other"}


# A port of src/Passenger.Core/MessagePattern.cs: the same message is read the same way, or refused for the same reason.
class Wrong(Exception):
    pass


class Pattern:
    def __init__(self, text):
        self.text, self.at = text, 0
        self.parts = self.message(False, False)
        self.arguments = {}
        self.collect(self.parts)

    def collect(self, parts):
        for part in parts:
            if part[0] != "arg":
                continue
            _, name, kind, style, cases = part
            known = self.arguments.get(name)
            if known is None:
                self.arguments[name] = kind
            elif known != kind and kind != "plain":
                counted = {"number", "plural"}
                if known != "plain" and not (known in counted and kind in counted):
                    raise Wrong(f"{{{name}}} is written both as {known} and as {kind}")
                self.arguments[name] = "plural" if known in counted else kind
            for _, case_parts in cases:
                self.collect(case_parts)

    def wrong(self, why):
        return Wrong(f"{why} (at {self.at + 1})")

    def message(self, in_plural, nested):
        parts, words = [], []

        def flush():
            if words:
                parts.append(("text", "".join(words)))
                words.clear()
        t = self.text
        while self.at < len(t):
            c = t[self.at]
            if c == "'":
                self.quoted(words, in_plural)
            elif c == "{":
                flush()
                parts.append(self.argument())
            elif c == "}":
                if not nested:
                    raise self.wrong("a } closes nothing")
                flush()
                return parts
            elif c == "#" and in_plural:
                flush()
                parts.append(("count",))
                self.at += 1
            else:
                words.append(c)
                self.at += 1
        if nested:
            raise self.wrong("a case's { is never closed")
        flush()
        return parts

    def quoted(self, words, in_plural):
        t = self.text
        if self.at + 1 < len(t) and t[self.at + 1] == "'":
            words.append("'")
            self.at += 2
            return
        if self.at + 1 >= len(t) or not (t[self.at + 1] in "{}" or (in_plural and t[self.at + 1] == "#")):
            words.append("'")
            self.at += 1
            return
        self.at += 1
        while self.at < len(t):
            if t[self.at] == "'":
                if self.at + 1 < len(t) and t[self.at + 1] == "'":
                    words.append("'")
                    self.at += 2
                    continue
                self.at += 1
                return
            words.append(t[self.at])
            self.at += 1

    def argument(self):
        self.at += 1
        self.blanks()
        name = self.name("an argument's name")
        self.blanks()
        if self.take("}"):
            return ("arg", name, "plain", "", [])
        self.expect(",")
        self.blanks()
        kind = self.name("an argument's kind")
        self.blanks()
        if kind not in ("number", "plural", "select", "date", "time"):
            raise self.wrong(f"{{{name}, {kind}}} is no kind of argument: number, plural, select, date or time")
        if kind in ("plural", "select"):
            self.expect(",")
            return ("arg", name, kind, "", self.cases(name, kind))
        style = ""
        if self.take(","):
            self.blanks()
            style = self.name("an argument's style")
            self.blanks()
            if not (style == "integer" if kind == "number" else style in ("short", "medium", "long", "full")):
                raise self.wrong(f"{{{name}, {kind}, {style}}} is no style of {kind}")
        self.expect("}")
        return ("arg", name, kind, style, [])

    def cases(self, name, kind):
        cases = []
        while True:
            self.blanks()
            if self.take("}"):
                break
            key = "=" + self.digits() if self.take("=") else self.name("a case's key")
            if kind == "plural" and not key.startswith("=") and key not in ("zero", "one", "two", "few", "many", "other"):
                raise self.wrong(f"{{{name}}}'s case {key} is no plural category: zero, one, two, few, many, other or =N")
            if any(k == key for k, _ in cases):
                raise self.wrong(f"{{{name}}} has two cases {key}")
            self.blanks()
            self.expect("{")
            cases.append((key, self.message(kind == "plural", True)))
            self.at += 1
        if not any(k == "other" for k, _ in cases):
            raise self.wrong(f"{{{name}}} has no case other")
        return cases

    def name(self, what):
        start = self.at
        t = self.text
        while self.at < len(t) and (t[self.at].isascii() and (t[self.at].isalnum() or t[self.at] == "_")):
            self.at += 1
        if self.at == start or t[start].isdigit():
            raise self.wrong(f"{what} is missing")
        return t[start:self.at]

    def digits(self):
        start = self.at
        while self.at < len(self.text) and self.text[self.at] in "0123456789":
            self.at += 1
        if self.at == start:
            raise self.wrong("an = takes a number")
        return self.text[start:self.at]

    def blanks(self):
        while self.at < len(self.text) and self.text[self.at].isspace():
            self.at += 1

    def take(self, c):
        if self.at < len(self.text) and self.text[self.at] == c:
            self.at += 1
            return True
        return False

    def expect(self, c):
        if not self.take(c):
            raise self.wrong(f"{c} was expected" + (f" where {self.text[self.at]} is" if self.at < len(self.text) else " at its end"))


def arguments_with_cases(parts, into=None):
    """Each plural's and select's case keys by argument, through every nesting."""
    into = {} if into is None else into
    for part in parts:
        if part[0] == "arg" and part[2] in ("plural", "select"):
            into.setdefault((part[1], part[2]), set()).update(k for k, _ in part[4])
            for _, case_parts in part[4]:
                arguments_with_cases(case_parts, into)
    return into


def text_of(parts):
    """The words a message says, every case's, its arguments left out: what a reader reads, for its width."""
    out = []
    for part in parts:
        if part[0] == "text":
            out.append(part[1])
        elif part[0] == "arg":
            out.append("\x00")
            for _, case_parts in part[4]:
                out.append(text_of(case_parts))
    return "".join(out)


def readings(parts, limit=64):
    """Each way a message reads, a case of each plural or select chosen in turn (at most limit), an argument as NUL: what
    stands beside what, for the checks of what sits next to a word, never one case's end against the next case's start."""
    out = [""]
    for part in parts:
        if part[0] == "text":
            given = [part[1]]
        elif part[0] == "arg":
            given = [r for _, case_parts in part[4] for r in readings(case_parts, limit)] if part[4] else ["\x00"]
        else:
            given = [""]
        out = [o + g for o in out for g in given][:limit]
    return out


def longest(parts):
    """The columns of a message's longest reading: its words, and the widest case of each plural or select."""
    total = 0
    for part in parts:
        if part[0] == "text":
            total += width(part[1])
        elif part[0] == "arg" and part[4]:
            total += max(longest(case_parts) for _, case_parts in part[4])
    return total


def width(text):
    """Columns the words take: a wide (CJK) character two, a mark joined to the one before none."""
    total = 0
    for c in text:
        if c == "\x00":
            continue
        if unicodedata.category(c) in ("Mn", "Me", "Cf"):
            continue
        total += 2 if unicodedata.east_asian_width(c) in ("W", "F") else 1
    return total


def problems(lang, resx_name, key, source, target, note=""):
    """(level, what) for a target against its English: error (the build or the words refuse it), warn, note."""
    found = []
    try:
        english = Pattern(source)
    except Wrong as e:
        return [("error", f"its English is no message: {e}")]
    try:
        translated = Pattern(target)
    except Wrong as e:
        hint = "; an apostrophe right before { or } quotes what follows, so write '' there" if re.search(r"(?<!')'[{}]", target) else ""
        return [("error", f"is no message: {e}{hint}")]
    if set(english.arguments) != set(translated.arguments):
        hint = "; an apostrophe right before { or } quotes what follows, so write '' there" if re.search(r"(?<!')'[{}]", target) else ""
        found.append(("error", "names {" + "}, {".join(sorted(translated.arguments)) + "} where its English names {"
                      + "}, {".join(sorted(english.arguments)) + "}" + hint))
    for name, kind in english.arguments.items():
        theirs = translated.arguments.get(name)
        if theirs is None or theirs == kind:
            continue
        if {kind, theirs} <= {"number", "plural"}:
            continue
        found.append(("error", f"{{{name}}} is a {kind} in English and a {theirs} here: an argument keeps its kind"))
    ours = arguments_with_cases(english.parts)
    theirs = arguments_with_cases(translated.parts)
    allowed = categories(ROOT, lang)
    for (name, kind), keys in theirs.items():
        if kind == "plural":
            for k in sorted(keys - allowed):
                if not k.startswith("="):
                    found.append(("warn", f"{{{name}}}'s case {k} is no category of {lang} (it takes {', '.join(sorted(allowed))})"))
            wanted = ours.get((name, "plural"), set())
            for k in sorted(k for k in wanted if k.startswith("=")):
                if k not in keys:
                    found.append(("warn", f"{{{name}}} lacks its English's exact case {k}"))
            if "one" in allowed and "one" not in keys and ("one" in wanted or "=1" in wanted):
                found.append(("warn", f"{{{name}}} lacks the case one, which {lang} says 1 (and more) by"))
            if lang in MANY_HINT and "many" not in keys and any("count" == p[0] for p in walk_counts(translated.parts, name)):
                found.append(("note", f"{{{name}}} has no case many: {lang} says a million with '{MANY_HINT[lang]}' before its noun"))
            if any(others_say_count(english.parts, name)) and not any(others_say_count(translated.parts, name)) and not names(translated.parts, name):
                found.append(("warn", f"{{{name}}}'s case other drops the count its English's other says (#), so several are said without their number"))
        else:
            missing = ours.get((name, kind), set()) - keys
            if missing:
                found.append(("warn", f"{{{name}}}'s select lacks the English's case(s) {', '.join(sorted(missing))}, so they read as its other"))
    if source.endswith("…") and not target.endswith("…"):
        found.append(("warn", "its English ends in … (it asks more): end the translation in the one character … too"))
    if "..." in target and "..." not in source:
        found.append(("warn", "writes ... where the one character … stands"))
    if (source[:1].isspace(), source[-1:].isspace()) != (target[:1].isspace(), target[-1:].isspace()) or \
            len(source) - len(source.lstrip()) != len(target) - len(target.lstrip()) or \
            len(source) - len(source.rstrip()) != len(target) - len(target.rstrip()):
        found.append(("warn", "its spaces at the start or end differ from its English's: they join it to what stands beside it"))
    if source.count("\n") != target.count("\n"):
        found.append(("warn", f"has {target.count(chr(10))} line breaks where its English has {source.count(chr(10))}"))
    for name in KEPT:
        if re.search(r"(?<![\w.])" + re.escape(name) + r"(?![\w])", source) and name not in target:
            found.append(("warn", f"leaves out {name}, a name written as it is in every language"))
    if "DB Deck" in source and DB_DECK.get(lang, "DB Deck") not in target:
        found.append(("warn", f"names DB Deck otherwise than {DB_DECK.get(lang)}"))
    for never in NEVER.get(lang, []):
        if never.lower() in target.lower():
            found.append(("warn", f"says {never}: the feature is step back debugging, never historical debugging"))
    english_width, target_width = longest(english.parts), longest(translated.parts)
    bound = english_width + -(-english_width * 2 // 5) + 2
    if english_width >= 3 and target_width > bound:
        level = "warn" if resx_name in TITLES else "note"
        found.append((level, f"takes {target_width} columns where the pseudo-locale's 140% of its English, bracketed, takes {bound}: check where it shows"))
    if target == source and re.search(r"[A-Za-z]{3}", text_of(english.parts)):
        found.append(("note", "reads as its English: right for a name, else translate it"))
    if lang == "de" and re.search(r"\b(?:Sie|Ihr|Ihre|Ihren|Ihrem|Ihrer|Ihres|Ihnen)\b", text_of(translated.parts)):
        found.append(("warn", "a capital Sie or Ihr reads as the formal you, where German says du: name what it stands for, or rephrase so it is lower case"))
    if lang == "tr" and re.search(r"(?:\}|(?<![CF])#)['’][a-zçğıöşü]", target):
        found.append(("warn", "a Turkish ending joins an argument or a count, whose last sound Passenger cannot see: let a noun after it take the ending"))
    if lang == "tr" and re.search(r"[A-Za-zÇĞİÖŞÜçğıöşü]'[a-zçğıöşü]", text_of(translated.parts)):
        found.append(("note", "Turkish writes the typographic apostrophe ’ before an ending (Passenger’ın), as the glossary says"))
    if lang == "fr" and re.search(r"( |[^\s\u00a0\u202f\d/])[:;?!](\s|$)", text_of(translated.parts)):
        found.append(("note", "French puts a no-break space (U+00A0) before : ; ? and !"))
    if lang in WIDE:
        script, name, marks = WIDE[lang]
        if marks and any(re.search(r"(?:" + script.pattern + r")[,;:!?()]|[,;:!?(](?:" + script.pattern + r")", r) for r in readings(translated.parts)):
            found.append(("note", f"{name} punctuation is full-width beside {name} words ({marks})"))
        if not marks and any(re.search(r"[：？！（）]", r) for r in readings(translated.parts)):
            found.append(("note", f"{name} punctuation is Visual Studio's: half-width : ? ! and parentheses, full-width 、 and 。"))
        if any(re.search(r"(?:" + script.pattern + r")[A-Za-z0-9\x00]|[A-Za-z0-9\x00](?:" + script.pattern + r")", r) for r in readings(translated.parts)):
            found.append(("note", f"a half-width space stands between {name} words and Latin letters, digits or an {{argument}}"))
    return found


def others_say_count(parts, name):
    """For each plural of {name}, through every nesting, whether its case other says the count: by its own #, or by {name}
    anywhere inside it. A message says its count where any of its plurals does: the rest agree with it (goes, go)."""
    for part in parts:
        if part[0] != "arg":
            continue
        if part[1] == name and part[2] == "plural":
            other = next(case_parts for key, case_parts in part[4] if key == "other")
            yield any(p == ("count",) for p in other) or names(other, name)
        for _, case_parts in part[4]:
            yield from others_say_count(case_parts, name)


def names(parts, name):
    """Whether {name} stands anywhere in parts as an argument of its own, a number or plain, not a plural."""
    return any(part[0] == "arg" and ((part[1] == name and part[2] != "plural") or any(names(c, name) for _, c in part[4])) for part in parts)


def walk_counts(parts, name):
    for part in parts:
        if part[0] == "arg" and part[1] == name and part[2] == "plural":
            for _, case_parts in part[4]:
                yield from (p for p in case_parts if p[0] == "count")
        elif part[0] == "arg":
            for _, case_parts in part[4]:
                yield from walk_counts(case_parts, name)


def neutral_files(words, root):
    return sorted(os.path.relpath(p, root) for p in words.neutral_files() if os.path.relpath(p, root).startswith(("src" + os.sep, "tools" + os.sep)))


def xlf_of(root, resx, lang):
    folder, name = os.path.split(os.path.join(root, resx))
    return os.path.join(folder, "xlf", f"{name[:-len('.resx')]}.{lang}.xlf")


def area(resx):
    """A .resx's area: its project and the folder in it (Passenger.App/Debugging), where the words of one feature are."""
    return "/".join(resx.replace(os.sep, "/").split("/")[1:-1])


def chosen(root, words, args):
    if getattr(args, "file", None):
        hits = [p for p in neutral_files(words, root) if os.path.basename(p)[:-len(".resx")] == args.file]
        if not hits:
            sys.exit(f"no .resx under src is named {args.file}.resx")
        return hits
    if getattr(args, "area", None):
        hits = [p for p in neutral_files(words, root) if area(p) == args.area.strip("/")]
        if not hits:
            sys.exit(f"no .resx under src is in {args.area}: just xlf status LANG lists the areas")
        return hits
    return neutral_files(words, root)


def units_of(words, root, resx, lang):
    path = xlf_of(root, resx, lang)
    if not os.path.exists(path):
        sys.exit(f"{os.path.relpath(path, root)} is missing: run just words --add {lang} first")
    return path, words.read_resx(os.path.join(root, resx)), words.read_xliff(path)


def command_status(root, words, args):
    totals = {}
    for resx in neutral_files(words, root):
        counts = totals.setdefault(area(resx), {"new": 0, REVIEW: 0, "mt": 0, "reviewed": 0})
        path, entries, units = units_of(words, root, resx, args.lang)
        by_agent = {key for key, by in words.marked_by(path, words.persons_marks(path, units)).items() if by == words.BY_AGENT}
        for key, english, _ in entries:
            source, target, state, qualifier = units.get(key, (english, None, "new", None))
            if state == "new" or target is None:
                counts["new"] += 1
            elif state == REVIEW or source != english:
                counts[REVIEW] += 1
            elif qualifier == MT or key in by_agent:
                counts["mt"] += 1
            else:
                counts["reviewed"] += 1
    for name, counts in sorted(totals.items()):
        print(f"{name}: {counts['new']} untranslated, {counts[REVIEW]} older than their English, {counts['mt']} by machine, "
              f"{counts['reviewed']} reviewed by a person")


def command_export(root, words, args):
    out = []
    for resx in chosen(root, words, args):
        _, entries, units = units_of(words, root, resx, args.lang)
        for key, english, comment in entries:
            source, target, state, qualifier = units.get(key, (english, None, "new", None))
            if state == "new" or target is None or state == REVIEW or source != english or args.all:
                out.append({"resx": resx, "id": key, "source": english, "note": comment,
                            "target": "" if state == "new" or target is None else target,
                            "state": state if source == english else REVIEW})
    json.dump(out, sys.stdout, ensure_ascii=False, indent=1)
    sys.stdout.write("\n")
    print(f"{len(out)} units", file=sys.stderr)


def records_of(path):
    """The records of a file given to import; exits saying why where it can't be read or holds no list of them."""
    try:
        with open(path, encoding="utf-8-sig") as f:
            records = json.load(f)
    except OSError as e:
        sys.exit(f"{path} can't be read: {e.strerror or e}")
    except (ValueError, RecursionError) as e:
        sys.exit(f"{path} is no JSON, as just xlf export writes its records: {e}")
    if not isinstance(records, list):
        sys.exit(f"{path} holds no list of records, as just xlf export writes one")
    return records


def said(value):
    """A value of a record as a refusal names it: as JSON writes it, on one line, cut short where it runs long."""
    text = json.dumps(value, ensure_ascii=False)
    return text if len(text) <= 200 else text[:199] + "…"


def not_exported(record, files):
    """Why a record is none export wrote, None where it is one: an object naming one of files, the .resx export writes
    from, as export spells it ("resx"), with a key ("id") and, where it is translated, its words ("target")."""
    if not isinstance(record, dict):
        return f"is {said(record)}, no record of a \"resx\", an \"id\" and a \"target\""
    for member in ("resx", "id"):
        if member not in record:
            return f"has no \"{member}\""
        if not isinstance(record[member], str):
            return f"has {said(record[member])} as its \"{member}\", which is no text"
    if record["resx"] not in files:
        return f"names {said(record['resx'])} as its \"resx\", which is no .resx of Passenger's words under src"
    if not isinstance(record.get("target"), (str, type(None))):
        return f"has {said(record['target'])} as its \"target\", which is no text"
    return None


def command_import(root, words, args):
    records = records_of(args.records)
    files = set(neutral_files(words, root))
    unknown = [f"{args.records}: record {number} {why}" for number, why in
               ((number, not_exported(record, files)) for number, record in enumerate(records, 1)) if why]
    if unknown:
        sys.exit("\n".join(unknown) + f"\nnothing was written: {len(unknown)} of the {len(records)} records in {args.records} "
                 f"{'is' if len(unknown) == 1 else 'are'} not as just xlf export wrote them; fill in each record's \"target\" "
                 "and leave the rest as it is")
    by_file = {}
    for r in records:
        if r.get("target"):
            by_file.setdefault(r["resx"], []).append(r)
    refused = written_count = 0
    texts = {}
    for resx, rs in by_file.items():
        path, entries, units = units_of(words, root, resx, args.lang)
        english = {k: v for k, v, _ in entries}
        name = os.path.basename(resx)[:-len(".resx")]
        for r in rs:
            if r["id"] not in english:
                print(f"{resx} {r['id']}: no such key now; skipped")
                refused += 1
                continue
            errors = [w for level, w in problems(args.lang, name, r["id"], english[r["id"]], r["target"]) if level == "error"]
            if errors:
                print(f"{resx} {r['id']}: refused, its translation {'; '.join(errors)}")
                refused += 1
                continue
            units[r["id"]] = (english[r["id"]], r["target"], "translated", None if args.reviewed else MT)
            written_count += 1
        texts[path], _ = words.written(args.lang, f"../{os.path.basename(resx)}", entries, units)
    for path, text in texts.items():
        with open(path, "w", encoding="utf-8", newline="\n") as out:
            out.write(text)
    print(f"wrote {written_count} translations, refused {refused}")
    if refused:
        sys.exit(1)


def command_check(root, words, args):
    totals = {"error": 0, "warn": 0, "note": 0}
    for resx in chosen(root, words, args):
        path, entries, units = units_of(words, root, resx, args.lang)
        name = os.path.basename(resx)[:-len(".resx")]
        by_agent = {key for key, by in words.marked_by(path, words.persons_marks(path, units)).items() if by == words.BY_AGENT}
        for key, english, comment in entries:
            source, target, state, qualifier = units.get(key, (english, None, "new", None))
            if target is None:
                continue
            if key in by_agent:
                print(f"error {name} {key}: is {words.MADE_BY_AGENT}: write it state-qualifier=\"{MT}\" until a person reviews it")
                totals["error"] += 1
            if state == "new":
                if target != english:
                    print(f"warn  {name} {key}: its target is written but its state is new, so the build passes it over")
                    totals["warn"] += 1
                continue
            for level, what in problems(args.lang, name, key, english, target, comment):
                totals[level] += 1
                if level != "note" or args.notes:
                    print(f"{level:5} {name} {key}: {what}")
    print(f"{totals['error']} errors, {totals['warn']} warnings, {totals['note']} notes" + ("" if args.notes else " (--notes lists them)"))
    if totals["error"]:
        sys.exit(1)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--root", default=ROOT, help="the repository's root (default: this script's)")
    sub = parser.add_subparsers(dest="command", required=True)
    s = sub.add_parser("status")
    s.add_argument("lang")
    e = sub.add_parser("export")
    e.add_argument("lang")
    e.add_argument("--file", help="one .resx by its name (Refusals)")
    e.add_argument("--area", help="every .resx of an area, as status names it (Passenger.App/Debugging)")
    e.add_argument("--all", action="store_true", help="every unit, translated ones too")
    i = sub.add_parser("import")
    i.add_argument("lang")
    i.add_argument("records")
    i.add_argument("--reviewed", action="store_true", help="a person's reviewed translation: no machine-made qualifier")
    c = sub.add_parser("check")
    c.add_argument("lang")
    c.add_argument("--file", help="one .resx by its name (Refusals)")
    c.add_argument("--area", help="every .resx of an area, as status names it (Passenger.App/Debugging)")
    c.add_argument("--notes", action="store_true", help="list the notes too")
    args = parser.parse_args()
    root = os.path.abspath(args.root)
    if not os.path.exists(os.path.join(root, "tools", "words.py")):
        sys.exit(f"{root} has no tools/words.py: give the repository's root as --root")
    if not re.fullmatch(r"[a-z]{2,3}(-[A-Za-z0-9]{2,8})*", args.lang):
        sys.exit(f"{args.lang} is no language tag")
    words = words_module(root)
    words.ROOT = root
    words.FOLDERS = [os.path.join(root, "src"), os.path.join(root, "tools", "Passenger.WindowsForms.Build"), os.path.join(root, "tests", "Passenger.UnitTests")]
    {"status": command_status, "export": command_export, "import": command_import, "check": command_check}[args.command](root, words, args)


if __name__ == "__main__":
    main()
