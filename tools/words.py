#!/usr/bin/env python3
"""Keeps every translation of Passenger's words in step with its English, and holds a release to them. Each neutral .resx
under src/ (and the unit tests' own) is the English; each xlf/Name.<culture>.xlf beside it, XLIFF 1.2 as Arcade's
XliffTasks writes it, one language's translation, written again from its English (stood); then each language's
unfinished units of Passenger's words are counted. Passenger carries each language of a translation file under src/, as
its build does (WordsResources' CarriedLanguages); a .resx there is begun in each, a new language beside every one.

    just words              # every file brought in step, a .resx under src/ begun in each language carried
    just words --add de     # and a file begun for a new language beside every .resx under src/
    just words --check      # nothing written: fails naming each unfinished unit and missing file of Passenger's words
"""
import os
import re
import sys
import xml.etree.ElementTree as ElementTree

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SOURCE = os.path.join(ROOT, "src")
FOLDERS = [SOURCE, os.path.join(ROOT, "tests", "Passenger.UnitTests")]
XLIFF = "urn:oasis:names:tc:xliff:document:1.2"
X = "{" + XLIFF + "}"
REVIEW = "needs-review-translation"
# Why a unit is unfinished, as stood says it.
UNTRANSLATED = "untranslated"
OLDER = "older than its English"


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
    """Whether a .resx is Passenger's own words, which its build carries: under src/, where the unit tests' are not."""
    return resx.startswith(SOURCE + os.sep)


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
    English's comment; and each entry's key, English, translation and why it is unfinished."""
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
        stands.append((key, english, target, why))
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


def counted(count, thing):
    return f"{count} {thing}" + ("" if count == 1 else "s")


def shown(path):
    return os.path.relpath(path, ROOT).replace(os.sep, "/")


def check():
    """Fails naming each language's file a .resx of Passenger's words lacks and each unit unfinished in one, writing
    nothing; tells first, never failing for them, the units translated as their English, as a name may be."""
    languages = sorted(carried())
    refused, same = [], {}
    missing = 0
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
            _, stands = written(culture, f"../{name}", entries, read_xliff(path))
            for key, english, target, why in stands:
                if why:
                    refused.append((culture, f"{shown(path)}: {key} is {why}"))
                elif target == english:
                    same.setdefault((shown(resx), key, english), []).append(culture)
    print(f"words: {counted(len(same), 'unit')} read as the English in some language, as a name may (never refused):")
    for (resx, key, english), cultures in sorted(same.items()):
        print(f"  {resx}: {key} in {', '.join(cultures)}: {english}".replace("\n", "\\n"))
    if refused:
        print(f"words: {counted(len(refused) - missing, 'unit')} unfinished and {counted(missing, 'file')} missing in the languages "
              f"Passenger carries ({', '.join(languages)}), which a release refuses until each is translated (just words begins "
              "a missing file):")
        for culture, line in sorted(refused, key=lambda refusal: refusal[0]):
            print(f"  {culture}: {line}")
        return 1
    print(f"words: every word of Passenger's is translated in each language it carries ({', '.join(languages)})")
    return 0


def main():
    arguments = sys.argv[1:]
    if arguments == ["--check"]:
        sys.exit(check())
    if arguments and (len(arguments) != 2 or arguments[0] != "--add"):
        sys.exit("just words [--add LANGUAGE | --check]")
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
                total = totals.setdefault(culture, {None: 0, UNTRANSLATED: 0, OLDER: 0})
                for _, _, _, why in stands:
                    total[why] += 1
    for culture, total in sorted(totals.items()):
        print(f"{culture}: {total[None]} of {sum(total.values())} translated, {total[UNTRANSLATED]} untranslated, "
              f"{total[OLDER]} older than their English")


if __name__ == "__main__":
    main()
