#!/usr/bin/env python3
"""The site in every language Passenger carries. Each English page, site/<page>.html, and the share card,
tools/social-card.html, hold their words; each language's are tools/site-words/site.<lang>.xlf (XLIFF 1.2 as the app's), a
unit for each text keyed by its English, with the words no page holds (tools/site-words/words.json). From them come
site/<lang>/<page>.html, each page's switch and alternates, an English page's offers, sitemap.xml and each language's card.
    just site-words                 # each translation in step with its English; every page and the sitemap written
    just site-words --check         # nothing written: fails naming each page or unit untranslated and each file out of step
    just site-words todo LANG       # the units LANG has left to translate, numbered, one English a line
    just site-words put LANG FILE   # FILE's NUMBER<TAB>translation lines (or "NUMBER| "), as todo numbered them, written
    just site-words fonts           # the scripts' fonts subset to what the pages say (fontTools and brotli, in a venv)
    just site-words cards           # each language's share card, English's too, drawn by Chrome (macOS), and the pages naming it"""
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import unicodedata
import urllib.request
import zipfile
from dataclasses import dataclass, field
from html import escape, unescape
import xml.etree.ElementTree as ElementTree

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SITE = os.path.join(ROOT, "site")
WORDS = os.path.join(ROOT, "tools", "site-words")
ORIGIN = "https://passenger-ide.net"
CARD = os.path.join(ROOT, "tools", "social-card.html")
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
    Language("zh-Hans", "zh-Hans", "zh-Hans", "zh_CN", "简体中文"),
    Language("hi", "hi", "hi", "hi_IN", "हिन्दी"),
    Language("pa", "pa", "pa", "pa_IN", "ਪੰਜਾਬੀ"),
]
BY_TAG = {language.tag: language for language in LANGUAGES}

VOID = {"area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr"}
RAW = {"script", "style"}
INLINE = {"a", "abbr", "b", "br", "cite", "code", "em", "i", "img", "kbd", "mark", "q", "s", "small", "span", "strong",
          "sub", "sup", "time", "u", "wbr", "svg", "path"}
# What holds words read whole, its inline markup with them, where nothing in it is a block.
HOLDERS = {"title", "h1", "h2", "h3", "h4", "h5", "h6", "p", "li", "dt", "dd", "td", "th", "figcaption", "summary",
           "caption", "label", "button", "a", "span", "small", "strong", "em", "b", "i"}
# What is never words to translate: code, keys, a command, a drawing.
KEPT = {"code", "pre", "kbd", "svg"}
SAID = ("alt", "title", "aria-label", "placeholder")
META = {"description", "og:title", "og:description", "og:image:alt", "twitter:title", "twitter:description",
        "twitter:image:alt"}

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
    """What this tool writes into a page, read again from no page: the switch, the alternates, site.js's words and an
    English page's offers."""
    return ((element.tag == "details" and "languages" in classes(element))
            or (element.tag == "link" and element.attributes.get("rel") == "alternate" and "hreflang" in element.attributes)
            or (element.tag == "script" and element.attributes.get("id") in ("site-words", "site-languages"))
            or (element.tag == "p" and "machine-made" in classes(element)))


def lettered(text):
    return any(unicodedata.category(character).startswith("L") for character in unescape(text))


# Names said as written in every language, which a text of nothing else leaves as it is.
NAMES = sorted(["Passenger", "GitHub", "X (@Zaneris)", "Godot", "Linux", "macOS", "Windows", "NuGet", "Git", "GDScript",
                "XAML", "WinUI", "OpenCode", "Claude Code", "Codex", "Cursor", "VS Code", "Zed", "Copilot", "Aspire", "MAUI",
                "Avalonia", "WPF", "Blazor", "Docker", "Podman", "Reqnroll", "SpecFlow", "Apple Silicon", "Intel", "Arm64",
                "x64", ".NET", "C#", "Vim", "JetBrains", "Rider", "Visual Studio"], key=len, reverse=True)


def named(text):
    """Whether a text says nothing but names, digits and signs: kept as written in every language."""
    plain = unescape(re.sub(r"<[^>]*>", " ", text))
    for name in NAMES:
        plain = plain.replace(name, " ")
    return not lettered(plain)


def collapsed(text):
    return re.sub(r"\s+", " ", text).strip()


@dataclass
class Segment:
    """A text of a page to translate: an element's inner markup, an attribute's value, or a string of its JSON-LD."""
    kind: str
    english: str
    start: int
    end: int
    place: str
    element: Element | None = None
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
            found.append(Segment("inner", collapsed(source[element.open_end:element.close_start]), element.open_end,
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


def address(page, language=ENGLISH):
    """A page's address: the home page its folder's, 404 none."""
    prefix = "" if language is ENGLISH else f"/{language.tag}"
    return f"{prefix}/" if page == "index" else f"{prefix}/{page}"


@dataclass
class Unit:
    english: str
    target: str
    state: str
    qualifier: str | None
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
    """The words no page holds, by key: the language switch's and site.js's, each with where it shows; those marked
    "script" are site.js's in the page's language, those marked "offer" its bar's in each language an English page is in."""
    with open(os.path.join(WORDS, "words.json"), encoding="utf-8") as file:
        return json.load(file)


def wanted():
    """Every unit the pages, the share card and the shared words want, in order, by id: its English and where it first
    stands (with how many more pages say it); each page's segments; and the card's."""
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
    card_source = read(CARD)
    card = (card_source, segments("social-card", card_source, parsed(card_source, CARD)))
    for segment in card[1]:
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


def word(units, key, language):
    unit = units.get(f"script.{key}")
    if language is ENGLISH or unit is None or unit.state == "new":
        return script_words()[key]["en"]
    return unit.target


def offers(page, all_units, have):
    """An English page's offer of itself in every language the site carries, for site.js: each language's name, and
    where the page is in it, its address there and the bar's words in it where they are translated (a bar in English
    would offer nothing)."""
    if page == "404":
        return ""
    found = {}
    for language in LANGUAGES:
        offer = {"lang": language.lang, "name": language.name}
        if page in have[language.tag]:
            offer["href"] = address(page, language)
            units = all_units[language.tag]
            words = {key: units.get(f"script.{key}") for key, entry in script_words().items() if entry.get("offer")}
            if all(unit is not None and unit.state != "new" for unit in words.values()):
                offer.update({key: unit.target for key, unit in words.items()})
        found[language.tag] = offer
    text = json.dumps(found, ensure_ascii=False).replace("</", "<\\/")
    return f'    <script type="application/json" id="site-languages">{text}</script>\n'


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


def written_page(page, language, source, found, units, have, offered=""):
    """A page in a language: its words translated (an untranslated one in English, marked so), its links and pictures
    the language's, with the generated parts every page has, and an English page's offers."""
    edits = []
    json_edits = {}
    for segment in found:
        text = said(units, segment.english) if language is not ENGLISH else None
        if segment.kind == "json":
            if text is not None:
                json_edits.setdefault((segment.start, segment.end), []).append((segment.path, unescape(text)))
            continue
        if text is None:
            if language is not ENGLISH and segment.kind == "inner" and "lang" not in segment.element.attributes:
                tag_end = segment.element.open_end - (2 if source[segment.element.open_end - 2] == "/" else 1)
                edits.append((tag_end, tag_end, ' lang="en"'))
            continue
        edits.append((segment.start, segment.end, text))
    for (start, end), changes in json_edits.items():
        data = json.loads(source[start:end])
        for path, text in changes:
            target = data
            for step in path[:-1]:
                target = target[step]
            target[path[-1]] = text
        data["url"] = ORIGIN + address(page, language)
        data["inLanguage"] = language.lang
        edits.append((start, end, "\n" + json.dumps(data, ensure_ascii=False, indent=4) + "\n    "))
    text = source
    for start, end, replacement in sorted(edits, key=lambda edit: edit[0], reverse=True):
        text = text[:start] + replacement + text[end:]
    if language is not ENGLISH:
        text = localized_links(text, language, have)
        text = re.sub(r'<html lang="[^"]*">', f'<html lang="{language.lang}">', text, count=1)
        text = re.sub(r'(<meta property="og:locale" content=")[^"]*(")', rf"\g<1>{language.locale}\g<2>", text, count=1)
    card = card_of(language)
    if card:
        text = re.sub(re.escape(ORIGIN) + r"/images/social-[0-9a-f]+\.png", ORIGIN + card, text)
    return with_generated(page, language, text, units, have, offered)


def localized_links(text, language, have):
    """A page's links to the site's pages and its pictures, the language's where it has them."""
    stems = {page for page in have[ENGLISH.tag] if page != "404"}

    def page_link(match):
        stem = match.group(2) or "index"
        if stem not in stems:
            return match.group(0)
        target = address(stem, language) if stem in have[language.tag] else address(stem)
        return f"{match.group(1)}{target}{match.group(3) or ''}\""

    text = re.sub(r'(href=")/([a-z0-9-]+)?(#[^"]*)?"', page_link, text)

    def absolute(match):
        stem = match.group(1) or "index"
        return ORIGIN + address(stem, language) if stem in stems and stem in have[language.tag] else match.group(0)

    text = re.sub(re.escape(ORIGIN) + r"/([a-z0-9-]+)?(?=[\"#<])", absolute, text)

    def picture(match):
        name = match.group(1)
        if all(os.path.exists(os.path.join(SITE, "images", language.tag, f"{name}-{theme}.webp")) for theme in ("dark", "light")):
            return f"/images/{language.tag}/{name}-{match.group(2)}.webp"
        return match.group(0)

    return re.sub(r"/images/([a-z0-9-]+)-(dark|light)\.webp", picture, text)


GLOBE = ('<svg viewBox="0 0 16 16" width="16" height="16" aria-hidden="true" focusable="false"><path fill="none" '
         'stroke="currentColor" stroke-width="1.3" d="M8 1.5a6.5 6.5 0 1 0 0 13 6.5 6.5 0 0 0 0-13Zm-6.5 6.5h13M8 '
         '1.5c1.8 1.9 2.7 4.1 2.7 6.5S9.8 12.6 8 14.5M8 1.5C6.2 3.4 5.3 5.6 5.3 8s.9 4.6 2.7 6.5"/></svg>')


def switch(page, language, units, have):
    """The language switch: each language named in itself, a link to this page in it, or said untranslated."""
    items = []
    for other in [ENGLISH, *LANGUAGES]:
        if page in have[other.tag]:
            current = ' aria-current="true"' if other is language else ""
            target = address("index" if page == "404" else page, other)
            items.append(f'<li><a href="{target}" hreflang="{other.hreflang}" lang="{other.lang}"{current}>'
                         f"{other.name}</a></li>")
        else:
            items.append(f'<li><span class="missing"><span lang="{other.lang}">{other.name}</span> '
                         f"<small>{word(units, 'untranslated', language)}</small></span></li>")
    lines = [
        '        <details class="languages">',
        f'            <summary>{GLOBE}<span class="label">{word(units, "language", language)}: </span>'
        f'<span class="name">{language.name}</span></summary>',
        "            <ul>",
        *(f"                {item}" for item in items),
        "            </ul>",
        "        </details>",
    ]
    return "\n".join(lines)


def alternates(page, have):
    if page == "404":
        return ""
    lines = [f'    <link rel="alternate" hreflang="{other.hreflang}" href="{ORIGIN}{address(page, other)}">'
             for other in [ENGLISH, *LANGUAGES] if page in have[other.tag]]
    lines.append(f'    <link rel="alternate" hreflang="x-default" href="{ORIGIN}{address(page)}">')
    return "\n".join(lines) + "\n"


def script_block(language, units, have):
    words = {key: word(units, key, language) for key, entry in script_words().items() if entry.get("script")}
    if language is not ENGLISH:
        words = {key: localized_links(value, language, have) for key, value in words.items()}
    text = json.dumps(words, ensure_ascii=False).replace("</", "<\\/")
    return f'    <script type="application/json" id="site-words">{text}</script>\n'


def with_generated(page, language, text, units, have, offered=""):
    """A page with what every page has from this tool, written again where it stands: the hreflang alternates after
    its canonical link, the other languages' Open Graph locales after its own, the switch in its header, site.js's words
    and an English page's offers before site.js, and a translated page's note."""
    text = re.sub(r'    <link rel="alternate" hreflang="[^"]*" href="[^"]*">\n', "", text)
    text = re.sub(r'    <meta property="og:locale:alternate" content="[^"]*">\n', "", text)
    locale = re.search(r'    <meta property="og:locale" content="[^"]*">\n', text)
    if locale:
        others = "".join(f'    <meta property="og:locale:alternate" content="{other.locale}">\n'
                         for other in [ENGLISH, *LANGUAGES] if other is not language and page in have[other.tag])
        text = text[:locale.end()] + others + text[locale.end():]
    text = re.sub(r'    <script type="application/json" id="site-(?:words|languages)">.*?</script>\n', "", text)
    text = re.sub(r"\n        <details class=\"languages\">.*?</details>", "", text, flags=re.S)
    text = re.sub(r'\n        <p class="machine-made">.*?</p>', "", text, flags=re.S)
    canonical = re.search(r'    <link rel="canonical" href="[^"]*">\n', text)
    if canonical:
        text = text[:canonical.end()] + alternates(page, have) + text[canonical.end():]
    script = text.find('    <script src="/site.js"></script>\n')
    if script >= 0:
        text = text[:script] + script_block(language, units, have) + offered + text[script:]
    header = re.search(r'<header class="top">\n    <div class="wrap">\n(.*?)\n    </div>\n</header>', text, re.S)
    if header:
        text = text[:header.end(1)] + "\n" + switch(page, language, units, have) + text[header.end(1):]
    if language is not ENGLISH:
        footer = re.search(r"<footer>\n    <div class=\"wrap\">\n        <p>.*?</p>", text, re.S)
        if footer:
            note = localized_links(word(units, "machineMade", language), language, have)
            text = text[:footer.end()] + f'\n        <p class="machine-made">{note}</p>' + text[footer.end():]
    return text


def sitemap(have):
    """Every page's entry in each language it has, each naming the others, its date the English entry's."""
    path = os.path.join(SITE, "sitemap.xml")
    dates = dict(re.findall(r"<loc>" + re.escape(ORIGIN) + r"(/[a-z0-9-]*)</loc>\s*<lastmod>([0-9-]+)</lastmod>", read(path)))
    lines = ['<?xml version="1.0" encoding="UTF-8"?>',
             '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" xmlns:xhtml="http://www.w3.org/1999/xhtml">']
    missing = []
    for language in [ENGLISH, *LANGUAGES]:
        for page in pages():
            if page == "404" or page not in have[language.tag]:
                continue
            if address(page) not in dates:
                missing.append(page)
                continue
            lines.append("    <url>")
            lines.append(f"        <loc>{ORIGIN}{address(page, language)}</loc>")
            lines.append(f"        <lastmod>{dates[address(page)]}</lastmod>")
            for other in [ENGLISH, *LANGUAGES]:
                if page in have[other.tag]:
                    lines.append(f'        <xhtml:link rel="alternate" hreflang="{other.hreflang}" href="{ORIGIN}{address(page, other)}"/>')
            lines.append(f'        <xhtml:link rel="alternate" hreflang="x-default" href="{ORIGIN}{address(page)}"/>')
            lines.append("    </url>")
    lines.append("</urlset>")
    return "\n".join(lines) + "\n", sorted(set(missing))


def everything():
    """Every file this tool writes, by path, with its text; and what is left untranslated, by language."""
    order, by_page, card = wanted()
    all_units = {language.tag: in_step(language, order) for language in LANGUAGES}
    all_units[ENGLISH.tag] = {}
    have = translated_pages(all_units, by_page)
    files = {}
    for language in LANGUAGES:
        files[xliff_path(language)] = xliff_text(language, all_units[language.tag])
    untranslated = {}
    for language in [ENGLISH, *LANGUAGES]:
        units = all_units[language.tag]
        for page, (source, found) in by_page.items():
            if page not in have[language.tag]:
                continue
            folder = SITE if language is ENGLISH else os.path.join(SITE, language.tag)
            offered = offers(page, all_units, have) if language is ENGLISH else ""
            files[os.path.join(folder, f"{page}.html")] = written_page(page, language, source, found, units, have, offered)
        if language is not ENGLISH:
            left = [(key, unit) for key, unit in units.items() if unit.state == "new"]
            review = [(key, unit) for key, unit in units.items() if unit.state == REVIEW]
            untranslated[language.tag] = (left, review, sorted(set(by_page) - have[language.tag]))
    files[os.path.join(SITE, "sitemap.xml")], missing = sitemap(have)
    cards = {language.tag: card_page(language, all_units[language.tag], card) for language in [ENGLISH, *LANGUAGES]}
    return files, untranslated, missing, all_units, by_page, cards


def stale_pages():
    """Language pages whose English page is gone, which no file of this tool's writes."""
    found = []
    for language in LANGUAGES:
        folder = os.path.join(SITE, language.tag)
        if os.path.isdir(folder):
            found += [os.path.join(folder, name) for name in os.listdir(folder)
                      if name.endswith(".html") and not os.path.exists(os.path.join(SITE, name))]
    return found


def write_all():
    files, untranslated, missing, _, _, _ = everything()
    for path, text in files.items():
        before = read(path) if os.path.exists(path) else None
        if text != before:
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, "w", encoding="utf-8", newline="\n") as out:
                out.write(text)
            print(f"wrote {shown(path)}")
    for path in stale_pages():
        os.remove(path)
        print(f"removed {shown(path)}, whose English page is gone")
    for page in missing:
        print(f"site-words: site/{page}.html has no entry in site/sitemap.xml: add its English one, with its date")
    for tag, (left, review, absent) in untranslated.items():
        print(f"{tag}: {len(left)} units untranslated, {len(review)} older than their English"
              + (f"; no page yet of {', '.join(absent)}" if absent else ""))
    return 1 if missing else 0


def check():
    files, untranslated, missing, _, by_page, cards = everything()
    problems = []
    for path, text in files.items():
        if not os.path.exists(path) or read(path) != text:
            problems.append(f"{shown(path)} is out of step with the English pages and their translations (just site-words writes it)")
    problems += [f"{shown(path)} has no English page" for path in stale_pages()]
    problems += [f"site/{page}.html has no entry in site/sitemap.xml" for page in missing]
    for tag, (left, review, absent) in untranslated.items():
        for page in absent:
            problems.append(f"{tag}: site/{page}.html is not translated at all, so the site has no {tag} page of it")
        for _, unit in left:
            problems.append(f"{tag}: untranslated at {unit.place}: {unit.english[:120]}")
    problems += fonts_uncovered({**files, **drawn_cards(cards)})
    problems += cards_out_of_step(cards)
    problems += outside_links(files)
    for tag, (_, review, _) in untranslated.items():
        if review:
            print(f"site-words: {tag} has {len(review)} units older than their English, shown until a person reviews them")
    if problems:
        print(f"site-words: {len(problems)} problems:")
        for problem in problems:
            print(f"  {problem}")
        return 1
    print(f"site-words: every page in step and translated in {', '.join(language.tag for language in LANGUAGES)}")
    return 0


def outside_links(files):
    """A page's link to a page or file of the site that is not there, and anything it loads from another site."""
    problems = []
    for path, text in files.items():
        if not path.endswith(".html"):
            continue
        for kind, target in re.findall(r'\b(href|src|srcset)="([^"]*)"', text):
            if target.startswith(("http://", "https://", "mailto:", "#")):
                if kind != "href" and not target.startswith(ORIGIN):
                    problems.append(f"{shown(path)} loads {target} from another site")
                continue
            local = target.split("#")[0].split("?")[0]
            if not local:
                continue
            candidates = [local, local.rstrip("/") + "/index.html", local + ".html"]
            if not any(os.path.isfile(os.path.join(SITE, c.lstrip("/"))) or os.path.join(SITE, c.lstrip("/")) in files
                       for c in candidates):
                problems.append(f"{shown(path)} links to {target}, which is not there")
    return problems


def todo(tag, page=None):
    language = BY_TAG[tag]
    files, _, _, all_units, by_page, _ = everything()
    units = all_units[tag]
    wanted_keys = None
    if page:
        wanted_keys = {unit_id(segment.english) for segment in by_page[page][1]}
    number = 0
    for key, unit in units.items():
        number += 1
        if unit.state in ("new", REVIEW) and (wanted_keys is None or key in wanted_keys):
            print(f"{number}\t{unit.english}")


def markup(text):
    """A text's markup, its translatable attributes aside: what a translation keeps."""
    found = []
    for match in TAG.finditer(text):
        if match.group(2) is None:
            continue
        attributes = sorted((a.group(1), next((a.group(g) for g in (2, 3, 4) if a.group(g) is not None), ""))
                            for a in ATTRIBUTE.finditer(match.group(3)) if a.group(1) not in SAID)
        found.append((match.group(1), match.group(2).lower(), tuple(attributes)))
    return sorted(found)


def put(tag, path):
    language = BY_TAG[tag]
    order, _, _ = wanted()
    units = in_step(language, order)
    keys = list(units)
    refused = 0
    for line in read(path).splitlines():
        if not line.strip():
            continue
        match = re.match(r"(\d+)(?:\t|\| )(.*)", line)
        if match is None:
            sys.exit(f"{path}: \"{line[:60]}\" is no NUMBER<TAB>translation line")
        number, text = match.groups()
        key = keys[int(number) - 1]
        unit = units[key]
        text = text.strip()
        problem = None
        if markup(text) != markup(unit.english):
            problem = "its markup is not its English's"
        elif "\"" in text and re.match(r"[^:]+: (meta |\w+ (alt|title|aria-label|placeholder) \d+$)", unit.place.split(" (and ")[0]):
            problem = "a quotation mark ends the attribute"
        elif re.search(r"&(?![a-zA-Z]+;|#[0-9]+;)", text):
            problem = "an ampersand is no entity"
        elif key.startswith("script.") and set(re.findall(r"\{[a-z]+\}", text)) != set(re.findall(r"\{[a-z]+\}", unit.english)):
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


# Each script's font: its family as the style sheet names it, its source faces by weight as its release's archive holds
# them, and the characters it draws.
FONTS = {
    "noto-sans-devanagari": ("hi", {"400": "NotoSansDevanagari/hinted/ttf/NotoSansDevanagari-Regular.ttf",
                                    "700": "NotoSansDevanagari/hinted/ttf/NotoSansDevanagari-Bold.ttf"},
                             [(0x0900, 0x097F), (0x1CD0, 0x1CFF), (0xA8E0, 0xA8FF), (0x200C, 0x200D), (0x25CC, 0x25CC)]),
    "noto-sans-gurmukhi": ("pa", {"400": "NotoSansGurmukhi/hinted/ttf/NotoSansGurmukhi-Regular.ttf",
                                  "700": "NotoSansGurmukhi/hinted/ttf/NotoSansGurmukhi-Bold.ttf"},
                           [(0x0A00, 0x0A7F), (0x0964, 0x0965), (0x200C, 0x200D), (0x25CC, 0x25CC)]),
    "noto-sans-sc": ("zh-Hans", {"400": "NotoSansSC-Regular.otf", "700": "NotoSansSC-Bold.otf"},
                     [(0x3000, 0x303F), (0x3400, 0x4DBF), (0x4E00, 0x9FFF), (0xF900, 0xFAFF), (0xFF00, 0xFFEF)]),
}
# Each font's release archive, checked by its SHA-256.
ARCHIVES = {
    "noto-sans-devanagari": ("https://github.com/notofonts/devanagari/releases/download/NotoSansDevanagari-v2.007/NotoSansDevanagari-v2.007.zip",
                             "820c7da45b1e63562cb41c0a8cac5d9a4202312043a3a040ed1325857ef469b1"),
    "noto-sans-gurmukhi": ("https://github.com/notofonts/gurmukhi/releases/download/NotoSansGurmukhi-v2.004/NotoSansGurmukhi-v2.004.zip",
                           "a55ee5ee831ce3a4bb73bdc46bd0a02db6eb9445c370a0afbc529379ed8cea52"),
    "noto-sans-sc": ("https://github.com/notofonts/noto-cjk/releases/download/Sans2.004/18_NotoSansSC.zip",
                     "4d107c09ada479d3e48b6e78c83835773cbd9214bf6e12cdb7b60f8e068292ec"),
}


def drawn(files, ranges):
    characters = set()
    for path, text in files.items():
        if path.endswith(".html"):
            characters |= {c for c in text if any(low <= ord(c) <= high for low, high in ranges)}
    return characters


def fonts_uncovered(files):
    covered = json.loads(read(os.path.join(WORDS, "fonts.json")))
    problems = []
    for name, (_, _, ranges) in FONTS.items():
        left = drawn(files, ranges) - set(covered.get(name, ""))
        if left:
            problems.append(f"site/fonts/{name}-*.woff2 draw none of {''.join(sorted(left))[:40]} (just site-words fonts)")
    return problems


def fonts():
    try:
        from fontTools import subset
    except ImportError:
        sys.exit("site-words fonts needs fontTools and brotli: python3 -m venv V && V/bin/pip install fonttools brotli, "
                 "then V/bin/python tools/site-words.py fonts")
    files, _, _, _, _, cards = everything()
    files = {**files, **drawn_cards(cards)}
    cache = os.path.join(ROOT, "artifacts", "site-fonts")
    os.makedirs(cache, exist_ok=True)
    for name, (address, digest) in ARCHIVES.items():
        faces = FONTS[name][1].values()
        if all(os.path.exists(os.path.join(cache, face)) for face in faces):
            continue
        archive = os.path.join(cache, os.path.basename(address))
        urllib.request.urlretrieve(address, archive)
        found = hashlib.sha256(open(archive, "rb").read()).hexdigest()
        if found != digest:
            sys.exit(f"{archive}'s SHA-256 is {found}, not {digest}")
        with zipfile.ZipFile(archive) as zipped:
            for face in faces:
                zipped.extract(face, cache)
        os.remove(archive)
    covered = {}
    for name, (_, faces, ranges) in FONTS.items():
        characters = drawn(files, ranges)
        covered[name] = "".join(sorted(characters))
        for weight, face in faces.items():
            source = os.path.join(cache, face)
            out = os.path.join(SITE, "fonts", f"{name}-{weight}.woff2")
            os.makedirs(os.path.dirname(out), exist_ok=True)
            subset.main([source, f"--text={covered[name]}", f"--output-file={out}", "--flavor=woff2", "--layout-features=*",
                         "--no-hinting", "--desubroutinize", "--name-IDs=*", "--name-languages=*", "--notdef-outline"])
            print(f"wrote {shown(out)}: {os.path.getsize(out)} bytes, {len(characters)} characters")
    with open(os.path.join(WORDS, "fonts.json"), "w", encoding="utf-8", newline="\n") as out:
        json.dump(covered, out, ensure_ascii=False, indent=1)
        out.write("\n")


# What each language's drawn card was drawn from, by its digest, so a card whose words or picture changed is redrawn.
CARDS_DRAWN = os.path.join(WORDS, "cards.json")


# A script's lines on the card as the site sets them (style.css): marks above and below a line, painted through its text.
CARD_SCRIPT_STYLE = {
    "noto-sans-devanagari": "    h1 { line-height: 1.32; letter-spacing: 0; } p { line-height: 1.55; } .brand { margin-bottom: 44px; }\n",
    "noto-sans-gurmukhi": "    h1 { line-height: 1.32; letter-spacing: 0; } p { line-height: 1.55; } .brand { margin-bottom: 44px; }\n",
    "noto-sans-sc": "    h1 { line-height: 1.24; letter-spacing: 0; }\n",
}


def card_page(language, units, card):
    """The share card's page in a language, as Chrome draws it from artifacts/social-card/: its words, the window's
    picture in the language where the site has it, and its script's font from the site's own."""
    source, found = card
    text = source
    for segment in sorted(found, key=lambda segment: segment.start, reverse=True):
        words = said(units, segment.english)
        if words is not None:
            text = text[:segment.start] + words + text[segment.end:]
    text = re.sub(r'<html lang="[^"]*">', f'<html lang="{language.lang}">', text, count=1)

    def picture(match):
        name, theme = match.group(1), match.group(2)
        if all(os.path.exists(os.path.join(SITE, "images", language.tag, f"{name}-{both}.webp")) for both in ("dark", "light")):
            return f"../site/images/{language.tag}/{name}-{theme}.webp"
        return match.group(0)

    text = re.sub(r"\.\./site/images/([a-z0-9-]+)-(dark|light)\.webp", picture, text)
    for name, (tag, faces, _) in FONTS.items():
        if tag != language.tag:
            continue
        rules = "".join(f'    @font-face {{ font-family: "{name}"; font-weight: {weight}; '
                        f'src: url("../site/fonts/{name}-{weight}.woff2") format("woff2"); }}\n' for weight in faces)
        text = text.replace("<style>\n", "<style>\n" + rules, 1)
        text = text.replace("</style>", CARD_SCRIPT_STYLE[name] + "</style>", 1)
        text = text.replace("font-family: -apple-system,", f'font-family: "{name}", -apple-system,', 1)
    return text.replace('="../', '="../../').replace('url("../', 'url("../../')


def drawn_cards(cards):
    return {os.path.join(CARDS, f"{tag}.html"): text for tag, text in cards.items()}


def card_folder(language):
    """Where a language's share card lies under site/images: English's at its top, each other's in its own folder."""
    return "images" if language is ENGLISH else f"images/{language.tag}"


def card_of(language):
    """A language's drawn share card's address on the site, or None."""
    folder = os.path.join(SITE, card_folder(language))
    found = sorted(name for name in os.listdir(folder) if re.fullmatch(r"social-[0-9a-f]{8}\.png", name)) \
        if os.path.isdir(folder) else []
    return f"/{card_folder(language)}/{found[-1]}" if found else None


def card_digest(text):
    """What a card is drawn from: its page and the pictures it names (a font's subset grows with the pages' words, and
    whether it draws the card's is the fonts' check)."""
    digest = hashlib.sha256(text.encode("utf-8"))
    for named_file in re.findall(r'src="\.\./\.\./([^"]+)"', text):
        with open(os.path.join(ROOT, named_file), "rb") as file:
            digest.update(file.read())
    return digest.hexdigest()[:16]


def cards_out_of_step(cards):
    kept = json.loads(read(CARDS_DRAWN)) if os.path.exists(CARDS_DRAWN) else {}
    problems = []
    for language in [ENGLISH, *LANGUAGES]:
        if card_of(language) is None:
            problems.append(f"{language.tag}: no share card in site/{card_folder(language)}/ (just site-words cards)")
        elif kept.get(language.tag) != card_digest(cards[language.tag]):
            problems.append(f"{language.tag}: the share card was drawn from other words, picture or font (just site-words cards)")
    return problems


def cards():
    """Each language's share card drawn by Chrome at twice its size, halved, named by its content as the English one is
    (an embed keeps an image by its address), the one before taken out; then every page written again naming it."""
    chrome = "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
    if not os.path.exists(chrome):
        sys.exit(f"site-words cards draws with Chrome, which is not at {chrome}")
    _, _, _, _, _, made = everything()
    os.makedirs(CARDS, exist_ok=True)
    kept = {}
    for language in [ENGLISH, *LANGUAGES]:
        page = os.path.join(CARDS, f"{language.tag}.html")
        with open(page, "w", encoding="utf-8", newline="\n") as out:
            out.write(made[language.tag])
        large, card = os.path.join(CARDS, f"{language.tag}-2x.png"), os.path.join(CARDS, f"{language.tag}.png")
        subprocess.run([chrome, "--headless=new", "--hide-scrollbars", "--no-first-run", "--no-default-browser-check",
                        "--disable-updater-scheduler", "--use-mock-keychain", "--allow-file-access-from-files",
                        f"--user-data-dir={os.path.join(ROOT, 'artifacts', 'social-card-chrome')}",
                        "--window-size=1200,630", "--force-device-scale-factor=2", "--virtual-time-budget=5000",
                        f"--screenshot={large}", "file://" + page], check=True, capture_output=True, timeout=120)
        subprocess.run(["sips", "-z", "630", "1200", large, "--out", card], check=True, capture_output=True, timeout=60)
        with open(card, "rb") as file:
            name = f"social-{hashlib.sha256(file.read()).hexdigest()[:8]}.png"
        folder = os.path.join(SITE, card_folder(language))
        os.makedirs(folder, exist_ok=True)
        for old in os.listdir(folder):
            if re.fullmatch(r"social-[0-9a-f]{8}\.png", old) and old != name:
                os.remove(os.path.join(folder, old))
        shutil.move(card, os.path.join(folder, name))
        kept[language.tag] = card_digest(made[language.tag])
        print(f"drew site/{card_folder(language)}/{name}")
    with open(CARDS_DRAWN, "w", encoding="utf-8", newline="\n") as out:
        json.dump(kept, out, indent=1)
        out.write("\n")
    return write_all()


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
    if arguments == ["fonts"]:
        sys.exit(fonts())
    if arguments == ["cards"]:
        sys.exit(cards())
    sys.exit("just site-words [--check | todo LANGUAGE [PAGE] | put LANGUAGE FILE | fonts | cards]")


if __name__ == "__main__":
    main()
