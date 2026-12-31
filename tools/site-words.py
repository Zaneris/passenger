#!/usr/bin/env python3
"""The site's words in every language Passenger carries. Each English page, as just site builds it into site/<page>.html,
and the share card, tools/social-card.html, hold their words; each language's are tools/site-words/site.<lang>.xlf (XLIFF
1.2 as the app's), a unit for each text keyed by its English, with the words no page holds (tools/site-words/words.json).
How a page's words are read is tools/site-words/reading.json's, which the site's build reads too as it makes each
language's pages from these units, each translation with its English's markup, as --check and put hold it.
    just site-words                 # each translation in step with its English
    just site-words --check         # nothing written: fails naming each page or unit untranslated, each file out of step
    just site-words todo LANG       # the units LANG has left to translate, numbered, one English a line
    just site-words put LANG FILE   # FILE's NUMBER<TAB>translation lines (or "NUMBER| "), as todo numbered them, written
    just site-words cards           # each language's share card, English's too, drawn by Chrome (macOS)"""
import hashlib
import itertools
import json
import os
import re
import shutil
import subprocess
import sys
import unicodedata
from dataclasses import dataclass, field
from html import unescape
import xml.etree.ElementTree as ElementTree

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SITE = os.path.join(ROOT, "site")
WORDS = os.path.join(ROOT, "tools", "site-words")
CARD = os.path.join(ROOT, "tools", "social-card.html")
# The share cards by the name of their pictures: every page's, and that of a page with one of its own (social-<page>), in the same style.
CARD_PAGES = {name: path for name, path in {"social": CARD, "social-previews": os.path.join(ROOT, "tools", "social-card-previews.html")}.items()
              if os.path.exists(path)}
CARDS = os.path.join(ROOT, "artifacts", "social-card")
XLIFF = "urn:oasis:names:tc:xliff:document:1.2"
X = "{" + XLIFF + "}"
REVIEW = "needs-review-translation"
MACHINE = "leveraged-mt"


@dataclass(frozen=True)
class Language:
    """A language of the site: its tag (its folder, as the app's translations name it), its pages' lang and hreflang,
    its Open Graph locale and its name in itself."""
    tag: str
    lang: str
    hreflang: str
    locale: str
    name: str


ENGLISH = Language("en", "en", "en", "en_US", "English")
LANGUAGES = [
    Language("de", "de", "de", "de_DE", "Deutsch"),
    Language("fr", "fr", "fr", "fr_FR", "Français"),
    Language("es", "es", "es", "es_ES", "Español"),
    Language("it", "it", "it", "it_IT", "Italiano"),
    Language("pt", "pt-BR", "pt", "pt_BR", "Português"),
    Language("tr", "tr", "tr", "tr_TR", "Türkçe"),
    Language("zh-Hans", "zh-Hans", "zh-Hans", "zh_CN", "简体中文"),
    Language("ja", "ja", "ja", "ja_JP", "日本語"),
    Language("hi", "hi", "hi", "hi_IN", "हिन्दी"),
    Language("pa", "pa", "pa", "pa_IN", "ਪੰਜਾਬੀ"),
]
BY_TAG = {language.tag: language for language in LANGUAGES}

with open(os.path.join(WORDS, "reading.json"), encoding="utf-8") as _file:
    READING = json.load(_file)
VOID = set(READING["void"])
RAW = set(READING["raw"])
INLINE = set(READING["inline"])
# What holds words read whole, its inline markup with them, where nothing in it is a block.
HOLDERS = set(READING["holders"])
# What is never words to translate: code, keys, a command, a drawing.
KEPT = set(READING["kept"])
SAID = tuple(READING["said"])
META = set(READING["meta"])

TAG = re.compile(r"<!--.*?-->|<!doctype[^>]*>|<(/?)([a-zA-Z][a-zA-Z0-9-]*)((?:\s+[^\s=>/]+(?:\s*=\s*(?:\"[^\"]*\"|'[^']*'|[^\s>\"']+))?)*)\s*(/?)>",
                 re.S | re.I)
ATTRIBUTE = re.compile(r"([^\s=>/]+)(?:\s*=\s*(?:\"([^\"]*)\"|'([^']*)'|([^\s>\"']+)))?")


@dataclass
class Text:
    start: int
    end: int


@dataclass
class Element:
    tag: str
    start: int
    open_end: int
    attributes: dict = field(default_factory=dict)
    spans: dict = field(default_factory=dict)
    children: list = field(default_factory=list)
    close_start: int = 0
    end: int = 0
    parent: "Element | None" = None


def parsed(source, path):
    """A page's elements as a tree of source spans; fails naming the place where the markup does not close."""
    root = Element("#root", 0, 0)
    stack = [root]
    position = 0
    while True:
        match = TAG.search(source, position)
        if match is None:
            break
        if match.start() > position:
            stack[-1].children.append(Text(position, match.start()))
        position = match.end()
        if match.group(2) is None:
            continue
        closing, tag = match.group(1), match.group(2).lower()
        if closing:
            if stack[-1].tag != tag:
                sys.exit(f"{shown(path)}: </{tag}> at {line_of(source, match.start())} closes <{stack[-1].tag}>")
            element = stack.pop()
            element.close_start, element.end = match.start(), match.end()
            continue
        element = Element(tag, match.start(), match.end(), parent=stack[-1])
        offset = match.start(3)
        for attribute in ATTRIBUTE.finditer(match.group(3)):
            group = next((g for g in (2, 3, 4) if attribute.group(g) is not None), None)
            name = attribute.group(1).lower()
            element.attributes[name] = unescape(attribute.group(group)) if group else ""
            if group:
                element.spans[name] = (offset + attribute.start(group), offset + attribute.end(group))
        stack[-1].children.append(element)
        if tag in VOID or match.group(4):
            element.close_start = element.end = match.end()
        elif tag in RAW:
            close = re.compile(rf"</{tag}\s*>", re.I).search(source, position)
            element.children.append(Text(position, close.start()))
            element.close_start, element.end = close.start(), close.end()
            position = close.end()
        else:
            stack.append(element)
    if len(stack) > 1:
        sys.exit(f"{shown(path)}: <{stack[-1].tag}> at {line_of(source, stack[-1].start)} never closes")
    if position < len(source):
        root.children.append(Text(position, len(source)))
    return root


def line_of(source, offset):
    return f"line {source.count(chr(10), 0, offset) + 1}"


def elements(node):
    for child in node.children:
        if isinstance(child, Element):
            yield child
            yield from elements(child)


def classes(element):
    return element.attributes.get("class", "").split()


def generated(element):
    """What the site's build writes into a page for its language, read again from no page."""
    return any(rule["tag"] == element.tag
               and ("class" not in rule or rule["class"] in classes(element))
               and ("rel" not in rule or element.attributes.get("rel") == rule["rel"])
               and ("id" not in rule or element.attributes.get("id") == rule["id"])
               and ("has" not in rule or rule["has"] in element.attributes)
               for rule in READING["generated"])


def lettered(text):
    return any(unicodedata.category(character).startswith("L") for character in unescape(text))


# Names said as written in every language, which a text of nothing else leaves as it is.
NAMES = sorted(READING["names"], key=len, reverse=True)


def named(text):
    """Whether a text says nothing but names, digits and signs: kept as written in every language."""
    plain = unescape(re.sub(r"<[^>]*>", " ", text))
    for name in NAMES:
        plain = plain.replace(name, " ")
    return not lettered(plain)


def collapsed(text):
    return re.sub(r"\s+", " ", text).strip()


VALUE = re.compile(r'(<data value="[^"]*">)[^<]*(</data>)')


def valueless(text):
    """A text without the versions it holds in data elements (the site's Version.svelte), the page's own in every
    language, which the build writes in again from the English page."""
    return VALUE.sub(r"\1\2", text)


@dataclass
class Segment:
    """A text of a page to translate: an element's inner markup, an attribute's value, or a string of its JSON-LD."""
    kind: str
    english: str
    start: int
    end: int
    place: str
    element: "Element | None" = None
    path: tuple = ()


def segments(page, source, root):
    """Every text the page says, in its order, each with where it stands; fails naming words the tool cannot read."""
    found, counts = [], {}

    def placed(what):
        counts[what] = counts.get(what, 0) + 1
        return f"{page}: {what} {counts[what]}"

    def blocked(element):
        return any(e.tag not in INLINE for e in elements(element))

    def own_text(element):
        return "".join(source[c.start:c.end] for c in element.children if isinstance(c, Text))

    def walk(element):
        if generated(element):
            return
        if element.tag == "script":
            if element.attributes.get("type") == "application/ld+json":
                body = element.children[0]
                data = json.loads(source[body.start:body.end])
                for key, value in json_strings(data):
                    found.append(Segment("json", value, body.start, body.end, placed(f"JSON-LD {key[0]}"), element, key))
            return
        if element.tag == "style":
            return
        if element.tag == "meta" and (element.attributes.get("name") in META or element.attributes.get("property") in META):
            what = element.attributes.get("name") or element.attributes.get("property")
            start, end = element.spans["content"]
            found.append(Segment("attribute", source[start:end], start, end, placed(f"meta {what}")))
            return
        for name in SAID:
            if name in element.spans and lettered(element.attributes[name]) and not named(element.attributes[name]):
                start, end = element.spans[name]
                found.append(Segment("attribute", source[start:end], start, end, placed(f"{element.tag} {name}")))
        if element.tag in KEPT:
            return
        if element.tag in HOLDERS and not blocked(element) and lettered(own_text(element)):
            text = collapsed(source[element.open_end:element.close_start])
            if "lang" in element.attributes or named(text):
                return
            found.append(Segment("inner", valueless(collapsed(source[element.open_end:element.close_start])), element.open_end,
                                 element.close_start, placed(element.tag), element))
            return
        for child in element.children:
            if isinstance(child, Text):
                if lettered(source[child.start:child.end]) and element.tag != "#root":
                    sys.exit(f"{page}.html: words in <{element.tag}> at {line_of(source, child.start)} stand in no element "
                             "this tool reads (a paragraph, a heading, a list's item, a link, a span)")
            else:
                walk(child)

    walk(root)
    return found


def json_strings(data):
    """The JSON-LD strings a person reads: its description and its features."""
    if isinstance(data.get("description"), str):
        yield ("description",), data["description"]
    for index, feature in enumerate(data.get("featureList", [])):
        yield ("featureList", index), feature


def unit_id(english):
    return hashlib.sha256(english.encode("utf-8")).hexdigest()[:12]


def shown(path):
    return os.path.relpath(path, ROOT).replace(os.sep, "/")


def read(path):
    with open(path, encoding="utf-8") as file:
        return file.read()


def pages():
    """The English pages, the home page first."""
    names = sorted(name[:-len(".html")] for name in os.listdir(SITE) if name.endswith(".html"))
    return sorted(names, key=lambda name: (name != "index", name == "404", name))


@dataclass
class Unit:
    english: str
    target: str
    state: str
    qualifier: "str | None"
    place: str


def read_xliff(path):
    units = {}
    if not os.path.exists(path):
        return units
    for element in ElementTree.parse(path).getroot().iter(X + "trans-unit"):
        target = element.find(X + "target")
        units[element.get("id")] = Unit(element.findtext(X + "source") or "", "" if target is None else (target.text or ""),
                                        "new" if target is None else target.get("state", "new"),
                                        None if target is None else target.get("state-qualifier"),
                                        element.findtext(X + "note") or "")
    return units


def script_words():
    """The words no page holds, by key: the language switch's, the footer's and the site's script's, each with where it
    shows; those marked "script" are the script's in the page's language, those marked "offer" its bar's in each language
    an English page is in."""
    with open(os.path.join(WORDS, "words.json"), encoding="utf-8") as file:
        return json.load(file)


def wanted():
    """Every unit the pages, the share card and the shared words want, in order, by id: its English and where it first
    stands (with how many more pages say it); each page's segments; and each card's, by its name."""
    order, by_page, places = {}, {}, {}
    for page in pages():
        path = os.path.join(SITE, f"{page}.html")
        source = read(path)
        found = segments(page, source, parsed(source, path))
        by_page[page] = (source, found)
        for segment in found:
            key = unit_id(segment.english)
            if key not in order:
                order[key] = (segment.english, segment.place)
            places.setdefault(key, set()).add(page)
    card = {}
    for name, path in CARD_PAGES.items():
        source = read(path)
        card[name] = (source, segments(os.path.basename(path)[:-len(".html")], source, parsed(source, path)))
        for segment in card[name][1]:
            order.setdefault(unit_id(segment.english), (segment.english, segment.place))
    for key, word in script_words().items():
        order[f"script.{key}"] = (word["en"], f"words.json: {word['note']}")
    for key, (english, place) in order.items():
        more = len(places.get(key, ())) - 1
        if more > 0:
            order[key] = (english, f"{place} (and {more} more {'page' if more == 1 else 'pages'})")
    return order, by_page, card


def stood(key, english, place, units, orphans):
    """A unit in step with its English: kept as it is, untranslated where it is new, or, where an English since changed
    stood in its place, that one's translation, for review."""
    unit = units.get(key)
    if unit is not None and unit.english == english and unit.state != "new" and unit.target.strip():
        return Unit(english, unit.target, unit.state, unit.qualifier, place)
    if unit is not None and unit.state != "new" and unit.target.strip():
        return Unit(english, unit.target, REVIEW, unit.qualifier, place)
    first = place.split(" (and ")[0]
    if first in orphans:
        old = orphans.pop(first)
        return Unit(english, old.target, REVIEW, old.qualifier, place)
    return Unit(english, english, "new", None, place)


def in_step(language, order):
    """The language's units brought in step with what the pages want, in order."""
    units = read_xliff(xliff_path(language))
    orphans = {}
    for key, unit in units.items():
        if key not in order and unit.state != "new" and unit.target.strip():
            orphans.setdefault(unit.place.split(" (and ")[0], unit)
    return {key: stood(key, english, place, units, orphans) for key, (english, place) in order.items()}


def xliff_path(language):
    return os.path.join(WORDS, f"site.{language.tag}.xlf")


def xml_escaped(text):
    return text.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


def xliff_text(language, units):
    lines = [
        '<?xml version="1.0" encoding="utf-8"?>',
        f'<xliff xmlns="{XLIFF}" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" version="1.2" '
        f'xsi:schemaLocation="{XLIFF} xliff-core-1.2-transitional.xsd">',
        f'  <file datatype="html" source-language="en" target-language="{language.tag}" original="../../site">',
        "    <body>",
    ]
    for key, unit in units.items():
        qualified = f' state-qualifier="{unit.qualifier}"' if unit.qualifier else ""
        lines += [
            f'      <trans-unit id="{key}">',
            f"        <source>{xml_escaped(unit.english)}</source>",
            f'        <target state="{unit.state}"{qualified}>{xml_escaped(unit.target)}</target>',
            f"        <note>{xml_escaped(unit.place)}</note>",
            "      </trans-unit>",
        ]
    lines += ["    </body>", "  </file>", "</xliff>"]
    return "\n".join(lines) + "\n"


def said(units, english):
    """A text's words in the language, None where it is untranslated."""
    unit = units.get(unit_id(english))
    return None if unit is None or unit.state == "new" else unit.target


def translated_pages(all_units, by_page):
    """For each language, the pages it has: each with a text no other page says translated, so a page added in English
    is missing from a language, its switch saying so, until its own words are translated."""
    said_on = {}
    for page, (_, found) in by_page.items():
        for segment in found:
            said_on.setdefault(segment.english, set()).add(page)
    have = {ENGLISH.tag: set(by_page)}
    for language in LANGUAGES:
        units = all_units[language.tag]
        have[language.tag] = {page for page, (_, found) in by_page.items()
                              if any(said_on[segment.english] == {page} and said(units, segment.english) is not None
                                     for segment in found)}
    return have


def everything():
    """Each language's units in step with the English pages, by path, with its text; what is left untranslated, by
    language; each language's share card; and where each unit stands."""
    order, by_page, card = wanted()
    all_units = {language.tag: in_step(language, order) for language in LANGUAGES}
    have = translated_pages(all_units, by_page)
    files = {xliff_path(language): xliff_text(language, all_units[language.tag]) for language in LANGUAGES}
    untranslated = {}
    for language in LANGUAGES:
        units = all_units[language.tag]
        left = [(key, unit) for key, unit in units.items() if unit.state == "new"]
        review = [(key, unit) for key, unit in units.items() if unit.state == REVIEW]
        untranslated[language.tag] = (left, review, sorted(set(by_page) - have[language.tag]))
    all_units[ENGLISH.tag] = {}
    cards = {card_key(name, language): card_page(language, all_units[language.tag], one)
             for name, one in card.items() for language in [ENGLISH, *LANGUAGES]}
    return files, untranslated, all_units, by_page, cards, standings(by_page, card)


def write_all():
    files, untranslated, _, _, _, _ = everything()
    written = 0
    for path, text in files.items():
        before = read(path) if os.path.exists(path) else None
        if text != before:
            with open(path, "w", encoding="utf-8", newline="\n") as out:
                out.write(text)
            written += 1
            print(f"wrote {shown(path)}")
    for tag, (left, review, absent) in untranslated.items():
        print(f"{tag}: {len(left)} units untranslated, {len(review)} older than their English"
              + (f"; no page yet of {', '.join(absent)}" if absent else ""))
    if written:
        print("site-words: just site makes the pages in each language from them")
    return 0


def check():
    files, untranslated, all_units, _, cards, places = everything()
    problems = []
    for path, text in files.items():
        if not os.path.exists(path) or read(path) != text:
            problems.append(f"{shown(path)} is out of step with the English pages (just site-words writes it)")
    for tag, (left, review, absent) in untranslated.items():
        for page in absent:
            problems.append(f"{tag}: site/{page}.html is not translated at all, so the site has no {tag} page of it")
        for _, unit in left:
            problems.append(f"{tag}: untranslated at {unit.place}: {unit.english[:120]}")
    checked = 0
    for language in LANGUAGES:
        for key, unit in all_units[language.tag].items():
            if unit.state != "new":
                checked += 1
                differs = markup_differs(unit.english, unit.target, places[key])
                if differs:
                    problems.append(f"{language.tag}: at {unit.place}, {differs}: {unit.target[:120]}")
    problems += cards_out_of_step(cards)
    for tag, (_, review, _) in untranslated.items():
        if review:
            print(f"site-words: {tag} has {len(review)} units older than their English, shown until a person reviews them")
    if problems:
        print(f"site-words: {len(problems)} problems:")
        for problem in problems:
            print(f"  {problem}")
        return 1
    print(f"site-words: every page in step and translated in {', '.join(language.tag for language in LANGUAGES)}, "
          f"each of the {checked} translated units with its English's markup")
    return 0


def todo(tag, page=None):
    _, _, all_units, by_page, _, _ = everything()
    units = all_units[tag]
    wanted_keys = None
    if page:
        wanted_keys = {unit_id(segment.english) for segment in by_page[page][1]}
    number = 0
    for key, unit in units.items():
        number += 1
        if unit.state in ("new", REVIEW) and (wanted_keys is None or key in wanted_keys):
            print(f"{number}\t{unit.english}")


# What a browser's tokenizer takes for white space inside a tag, the letters it lowers in a name, and a comment's end.
SPACE = "\t\n\f\r "
LOWERED = str.maketrans("ABCDEFGHIJKLMNOPQRSTUVWXYZ", "abcdefghijklmnopqrstuvwxyz")
COMMENT_END = re.compile(r"-->|--!>")


def tag_at(text, at, closing):
    """The tag whose name begins at text[at], as a browser's tokenizer reads it, and where it ends: its name and its
    attributes in order, each value as written but a said attribute's, None; None where the text ends inside it."""
    end = len(text)
    start = at
    while at < end and text[at] not in SPACE + "/>":
        at += 1
    name, attributes = text[start:at].translate(LOWERED), []
    while True:
        while at < end and text[at] in SPACE:
            at += 1
        if at == end:
            return None
        if text[at] == ">":
            return ("</" if closing else "<", name, tuple(attributes)), at + 1
        if text[at] == "/":
            at += 1
            if at < end and text[at] == ">":
                return ("</" if closing else "<", name, tuple(attributes)), at + 1
            continue
        start, at = at, at + 1
        while at < end and text[at] not in SPACE + "/>=":
            at += 1
        attribute, value = text[start:at].translate(LOWERED), ""
        while at < end and text[at] in SPACE:
            at += 1
        if at < end and text[at] == "=":
            at += 1
            while at < end and text[at] in SPACE:
                at += 1
            if at == end:
                return None
            if text[at] in "\"'":
                close = text.find(text[at], at + 1)
                if close < 0:
                    return None
                value, at = text[at + 1:close], close + 1
            else:
                start = at
                while at < end and text[at] not in SPACE + ">":
                    at += 1
                value = text[start:at]
        attributes.append((attribute, None if attribute in SAID else value))


def markup(text):
    """A text's markup as a browser reads it among a page's words: each tag in order with its name and its attributes in
    order (a said attribute's words aside, as a translation says them), each comment, and markup the text leaves open,
    which would take in what the page has after it. Two texts whose markup is the same differ only in their words."""
    found = []
    at = text.find("<")
    while at >= 0:
        rest = text[at + 1:at + 3]
        if rest[:1].isascii() and rest[:1].isalpha() or rest[:1] == "/" and rest[1:2].isascii() and rest[1:2].isalpha():
            closing = rest[:1] == "/"
            tag = tag_at(text, at + (2 if closing else 1), closing)
            if tag is None:
                return found + [("open", text[at:at + 40])]
            found.append(tag[0])
            at = tag[1]
        elif text.startswith("<!--", at):
            close = COMMENT_END.search(text, at + 4)
            if text.startswith((">", "->"), at + 4):
                found.append(("<!--",))
                at = text.index(">", at + 4) + 1
            elif close is None:
                return found + [("open", text[at:at + 40])]
            else:
                found.append(("<!--",))
                at = close.end()
        elif rest[:1] in ("!", "?", "/") and rest != "/>":
            close = text.find(">", at)
            if close < 0:
                return found + [("open", text[at:at + 40])]
            found.append(("<!",))
            at = close + 1
        else:
            at += 1
        at = text.find("<", at)
    return found


def placed_markup(text, standing):
    """A unit's markup where a page or the share card places it: among an element's words ("inner"), in a JSON-LD string
    as the site's build writes it, its references read first ("json"), or as an attribute's value between the quote given
    ("" where unquoted), where a value that ends inside the text, and whatever its element reads after it, is markup."""
    if standing == "inner":
        return markup(text)
    if standing == "json":
        return markup(unescape(text))
    begun = f"<x v={standing}"
    (holder, *rest) = markup(f"{begun}{text}{standing}>")
    if holder[0] == "open":
        return [("open", holder[1][len(begun):])]
    if holder[2] == (("v", text),) and not rest:
        return []
    return [("ended", holder[2][1:]), *rest]


def standings(by_page, card):
    """Where each unit stands, by id, as placed_markup reads it: the words no page holds stand among an element's."""
    found = {f"script.{key}": {"inner"} for key in script_words()}
    for source, placed in [*by_page.values(), *card.values()]:
        for segment in placed:
            quote = source[segment.start - 1] if source[segment.start - 1] in "\"'" else ""
            found.setdefault(unit_id(segment.english), set()).add(quote if segment.kind == "attribute" else segment.kind)
    return found


def shown_markup(token):
    """A piece of markup as placed_markup reads it, written as markup, a said attribute's words left out."""
    if token is None:
        return "nothing"
    if token[0] == "open":
        return f"markup left open ({token[1]})"
    if token[0] in ("<!--", "<!"):
        return "a comment"
    attributes = "".join(f" {name}" if value == "" else f" {name}=\"{'…' if value is None else value}\"" for name, value in token[-1])
    if token[0] == "ended":
        return "the end of the attribute's value" + (f", then{attributes}" if attributes else "")
    return f"{token[0]}{token[1]}{attributes}>"


def markup_differs(english, words, places):
    """How a translation's markup differs from its English's where the unit stands, None where it carries it."""
    for standing in sorted(places):
        theirs, ours = placed_markup(english, standing), placed_markup(words, standing)
        for index in range(max(len(theirs), len(ours))):
            english_token = theirs[index] if index < len(theirs) else None
            token = ours[index] if index < len(ours) else None
            if english_token != token:
                return f"its markup is not its English's: {shown_markup(token)} where its English has {shown_markup(english_token)}"
    return None


def put(tag, path):
    language = BY_TAG[tag]
    order, by_page, card = wanted()
    units, places = in_step(language, order), standings(by_page, card)
    keys = list(units)
    refused = 0
    for line in read(path).splitlines():
        if not line.strip():
            continue
        match = re.match(r"(\d+)(?:\t|\| )(.*)", line)
        if match is None:
            sys.exit(f"{path}: \"{line[:60]}\" is no NUMBER<TAB>translation line")
        number, text = match.groups()
        if len(number) > 9 or not 1 <= int(number) <= len(keys):
            sys.exit(f"{path}: {number} numbers no unit of {tag}'s {len(keys)}, as just site-words todo {tag} numbers them")
        key = keys[int(number) - 1]
        unit = units[key]
        text = text.strip()
        problem = markup_differs(unit.english, text, places[key])
        if problem is None and re.search(r"&(?![a-zA-Z]+;|#[0-9]+;)", text):
            problem = "an ampersand is no entity"
        elif problem is None and key.startswith("script.") and set(re.findall(r"\{[a-z]+\}", text)) != set(re.findall(r"\{[a-z]+\}", unit.english)):
            problem = "its {arguments} are not its English's"
        if problem:
            refused += 1
            print(f"refused {number} ({unit.place}): {problem}: {text}")
            continue
        units[key] = Unit(unit.english, text, "translated", MACHINE, unit.place)
    with open(xliff_path(language), "w", encoding="utf-8", newline="\n") as out:
        out.write(xliff_text(language, units))
    print(f"{tag}: refused {refused}")
    return 1 if refused else 0


# What each language's drawn card was drawn from, by its digest, so a card whose words or picture changed is redrawn.
CARDS_DRAWN = os.path.join(WORDS, "cards.json")


# A script's lines on the card as the site sets them (style.css): marks above and below a line, painted through its text.
CARD_SCRIPT_STYLE = {
    "hi": "    h1 { line-height: 1.32; letter-spacing: 0; } p { line-height: 1.55; } .brand { margin-bottom: 44px; }\n",
    "pa": "    h1 { line-height: 1.32; letter-spacing: 0; } p { line-height: 1.55; } .brand { margin-bottom: 44px; }\n",
    "zh-Hans": "    h1 { line-height: 1.24; letter-spacing: 0; }\n",
    "ja": "    h1 { line-height: 1.24; letter-spacing: 0; }\n",
}


def card_page(language, units, card):
    """The share card's page in a language, as Chrome draws it from artifacts/social-card/: its words, the window's
    picture in the language where the site has it, and its script's lines set as the site sets them, in the system's own
    face for that script."""
    source, found = card
    text = source
    for segment in sorted(found, key=lambda segment: segment.start, reverse=True):
        words = said(units, segment.english)
        if words is not None:
            text = text[:segment.start] + words + text[segment.end:]
    if "<style>" not in text:
        text = text.replace("</head>", re.search(r"<style>.*?</style>\n", read(CARD), re.DOTALL).group(0) + "</head>", 1)
    text = re.sub(r'<html lang="[^"]*">', f'<html lang="{language.lang}">', text, count=1)

    def picture(match):
        name, theme = match.group(1), match.group(2)
        if all(os.path.exists(os.path.join(SITE, "images", language.tag, f"{name}-{both}.webp")) for both in ("dark", "light")):
            return f"../site/images/{language.tag}/{name}-{theme}.webp"
        return match.group(0)

    text = re.sub(r"\.\./site/images/([a-z0-9-]+)-(dark|light)\.webp", picture, text)
    text = text.replace("</style>", CARD_SCRIPT_STYLE.get(language.tag, "") + "</style>", 1)
    return text.replace('="../', '="../../')


def card_folder(language):
    """Where a language's share card lies under site/images: English's at its top, each other's in its own folder."""
    return "images" if language is ENGLISH else f"images/{language.tag}"


def card_key(name, language):
    """What a card in a language is kept by, among those made and in cards.json."""
    return language.tag if name == "social" else f"{name}/{language.tag}"


def card_of(language, name="social"):
    """A language's drawn share card's address on the site, or None."""
    folder = os.path.join(SITE, card_folder(language))
    found = sorted(file for file in os.listdir(folder) if re.fullmatch(name + r"-[0-9a-f]{8}\.png", file)) \
        if os.path.isdir(folder) else []
    return f"/{card_folder(language)}/{found[-1]}" if found else None


def card_digest(text):
    """What a card is drawn from: its page and the pictures it names, each a file of the repository's."""
    digest = hashlib.sha256(text.encode("utf-8"))
    for named_file in re.findall(r'src="\.\./\.\./([^"]+)"', text):
        picture = os.path.realpath(os.path.join(ROOT, named_file))
        if not picture.startswith(os.path.realpath(ROOT) + os.sep) or not os.path.isfile(picture):
            sys.exit(f"site-words: a share card names the picture {named_file}, which is no file of the repository's")
        with open(picture, "rb") as file:
            digest.update(file.read())
    return digest.hexdigest()[:16]


def cards_out_of_step(cards):
    kept = json.loads(read(CARDS_DRAWN)) if os.path.exists(CARDS_DRAWN) else {}
    problems = []
    for name, language in itertools.product(CARD_PAGES, [ENGLISH, *LANGUAGES]):
        key = card_key(name, language)
        if card_of(language, name) is None:
            problems.append(f"{key}: no share card in site/{card_folder(language)}/ (just site-words cards)")
        elif kept.get(key) != card_digest(cards[key]):
            problems.append(f"{key}: the share card was drawn from other words, picture or font (just site-words cards)")
    return problems


def cards():
    """Each language's share cards whose words or picture changed, drawn by Chrome at twice their size, halved, named by
    their content (an embed keeps an image by its address), the one before taken out; just site then writes every page
    naming them."""
    chrome = "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
    if not os.path.exists(chrome):
        sys.exit(f"site-words cards draws with Chrome, which is not at {chrome}")
    _, _, _, _, made, _ = everything()
    os.makedirs(CARDS, exist_ok=True)
    kept = json.loads(read(CARDS_DRAWN)) if os.path.exists(CARDS_DRAWN) else {}
    for name, language in itertools.product(CARD_PAGES, [ENGLISH, *LANGUAGES]):
        key, drawn = card_key(name, language), f"{name}-{language.tag}"
        if card_of(language, name) is not None and kept.get(key) == card_digest(made[key]):
            continue
        page = os.path.join(CARDS, f"{drawn}.html")
        with open(page, "w", encoding="utf-8", newline="\n") as out:
            out.write(made[key])
        large, card = os.path.join(CARDS, f"{drawn}-2x.png"), os.path.join(CARDS, f"{drawn}.png")
        subprocess.run([chrome, "--headless=new", "--hide-scrollbars", "--no-first-run", "--no-default-browser-check",
                        "--disable-updater-scheduler", "--use-mock-keychain",
                        f"--user-data-dir={os.path.join(ROOT, 'artifacts', 'social-card-chrome')}",
                        "--window-size=1200,630", "--force-device-scale-factor=2", "--virtual-time-budget=5000",
                        f"--screenshot={large}", "file://" + page], check=True, capture_output=True, timeout=120)
        subprocess.run(["sips", "-z", "630", "1200", large, "--out", card], check=True, capture_output=True, timeout=60)
        with open(card, "rb") as file:
            picture = f"{name}-{hashlib.sha256(file.read()).hexdigest()[:8]}.png"
        folder = os.path.join(SITE, card_folder(language))
        os.makedirs(folder, exist_ok=True)
        for old in os.listdir(folder):
            if re.fullmatch(name + r"-[0-9a-f]{8}\.png", old) and old != picture:
                os.remove(os.path.join(folder, old))
        shutil.move(card, os.path.join(folder, picture))
        kept[key] = card_digest(made[key])
        print(f"drew site/{card_folder(language)}/{picture}")
    with open(CARDS_DRAWN, "w", encoding="utf-8", newline="\n") as out:
        json.dump(kept, out, indent=1)
        out.write("\n")
    print("site-words: just site writes the pages naming the cards")
    return 0


def main():
    arguments = sys.argv[1:]
    if not arguments:
        sys.exit(write_all())
    if arguments == ["--check"]:
        sys.exit(check())
    if arguments[0] == "todo" and len(arguments) in (2, 3) and arguments[1] in BY_TAG:
        sys.exit(todo(*arguments[1:]))
    if arguments[0] == "put" and len(arguments) == 3 and arguments[1] in BY_TAG:
        sys.exit(put(arguments[1], arguments[2]))
    if arguments == ["cards"]:
        sys.exit(cards())
    sys.exit("just site-words [--check | todo LANGUAGE [PAGE] | put LANGUAGE FILE | cards]")


if __name__ == "__main__":
    main()
