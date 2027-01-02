#!/usr/bin/env python3
"""webview2-face.py [Microsoft.Web.WebView2.Core.dll]: writes what of WebView2's public types nobody answers off Windows.

By itself it takes the package's as restored, at the version Directory.Packages.props pins. Only the public types and
members are read, from the assembly's own metadata (ECMA-335). A member written by hand in src/Passenger.WebView2 is left
out of Face.g.cs there; every other names itself as a program calls it, and stands in Lacking.txt for the build. All of
them, one a line, go to tests/Passenger.UnitTests/Forms/webview2-members.txt, which WebView2FaceTests holds the assembly to.
"""
import os
import re
import struct
import sys
from pathlib import Path

# Piped on Windows, each is the ANSI code page otherwise, which has no character for many a word, path or name.
sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.stderr.reconfigure(encoding="utf-8", errors="backslashreplace")

HOME = Path(__file__).resolve().parent.parent
SPACE = "Microsoft.Web.WebView2.Core"
PLAIN = {1: "void", 2: "bool", 3: "char", 4: "sbyte", 5: "byte", 6: "short", 7: "ushort", 8: "int", 9: "uint", 10: "long", 11: "ulong", 12: "float", 13: "double",
         14: "string", 0x18: "nint", 0x19: "nuint", 0x1C: "object"}
TYPE_REF, TYPE, FIELD, METHOD, PARAM, INTERFACE, MEMBER_REF, CONSTANT, ATTRIBUTE, EVENT_MAP, EVENT, PROPERTY_MAP, PROPERTY, SEMANTICS = 1, 2, 4, 6, 8, 9, 10, 11, 12, 18, 20, 21, 23, 24


def number(data, at):
    first = data[at]
    if first < 0x80:
        return first, at + 1
    if first < 0xC0:
        return (first & 0x3F) << 8 | data[at + 1], at + 2
    return (first & 0x1F) << 24 | data[at + 1] << 16 | data[at + 2] << 8 | data[at + 3], at + 4


class Metadata:
    def __init__(self, path):
        data = self.data = Path(path).read_bytes()
        word = lambda at: struct.unpack_from("<H", data, at)[0]
        double = lambda at: struct.unpack_from("<I", data, at)[0]
        start = double(0x3C) + 24
        sections = [struct.unpack_from("<8sIIII", data, start + word(start - 4) + 40 * i) for i in range(word(start - 18))]
        place = lambda at: next(at - begins + there for _, size, begins, held, there in sections if begins <= at < begins + max(size, held))
        root = place(double(place(double(start + (96 if word(start) == 0x10B else 112) + 14 * 8)) + 8))
        at = root + 16 + double(root + 12)
        count, at, self.streams = word(at + 2), at + 4, {}
        for _ in range(count):
            end = data.index(b"\0", at + 8)
            self.streams[data[at + 8:end].decode()] = root + double(at)
            at = at + 8 + ((end - at - 8) // 4 + 1) * 4
        self.tables = self.read(self.streams["#~"], double)

    def read(self, start, double):
        data, sizes, at = self.data, data_sizes(self.data[start + 6]), start + 24
        valid, rows = struct.unpack_from("<Q", data, start + 8)[0], [0] * 64
        for i in range(64):
            if valid >> i & 1:
                rows[i], at = double(at), at + 4
        text, guid, blob = sizes
        to = lambda *tables: 4 if max(rows[i] for i in tables) >= 1 << 16 else 2
        coded = lambda bits, *tables: 4 if max(rows[i] for i in tables) >= 1 << 16 - bits else 2
        type_, parent, owner = coded(2, 2, 1, 27), coded(3, 2, 1, 26, 6, 27), coded(5, 6, 4, 1, 2, 8, 9, 10, 0, 14, 23, 20, 17, 26, 27, 32, 35, 38, 39, 40, 42, 44, 43)
        shapes = {0: [2, text, guid, guid, guid], 1: [coded(2, 0, 26, 35, 1), text, text], 2: [4, text, text, type_, to(4), to(6)], 3: [to(4)], 4: [2, text, blob], 5: [to(6)],
                  6: [4, 2, 2, text, blob, to(8)], 7: [to(8)], 8: [2, 2, text], 9: [to(2), type_], 10: [parent, text, blob], 11: [2, coded(2, 4, 8, 23), blob],
                  12: [owner, coded(3, 6, 10), blob], 13: [coded(1, 4, 8), blob], 14: [2, coded(2, 2, 6, 32), blob], 15: [2, 4, to(2)], 16: [4, to(4)], 17: [blob],
                  18: [to(2), to(20)], 19: [to(20)], 20: [2, text, type_], 21: [to(2), to(23)], 22: [to(23)], 23: [2, text, blob], 24: [2, to(6), coded(1, 20, 23)]}
        tables = {}
        for i, shape in shapes.items():
            tables[i] = []
            for _ in range(rows[i]):
                row = []
                for size in shape:
                    row.append(int.from_bytes(data[at:at + size], "little"))
                    at += size
                tables[i].append(row)
        return tables

    def text(self, at):
        at += self.streams["#Strings"]
        return self.data[at:self.data.index(b"\0", at)].decode()

    def blob(self, at):
        size, at = number(self.data, self.streams["#Blob"] + at)
        return self.data[at:at + size]

    def name(self, coded):
        row = self.tables[TYPE_REF if coded & 3 else TYPE][(coded >> 2) - 1]
        return f"{self.text(row[2])}.{self.text(row[1])}"

    def type(self, blob, at):
        kind, at = blob[at], at + 1
        if kind in PLAIN:
            return PLAIN[kind], at
        if kind in (0x1F, 0x20):
            return self.type(blob, number(blob, at)[1])
        if kind in (0x10, 0x1D):
            of, at = self.type(blob, at)
            return f"ref {of}" if kind == 0x10 else f"{of}[]", at
        if kind in (0x11, 0x12):
            coded, at = number(blob, at)
            return self.name(coded), at
        if kind != 0x15:
            raise ValueError(f"a type of kind {kind:#x} is none this reads")
        of, at = self.type(blob, at)
        count, at = number(blob, at)
        held = []
        for _ in range(count):
            each, at = self.type(blob, at)
            held.append(each)
        return f"{held[0]}?" if of == "System.Nullable`1" else f"{of.split('`')[0]}<{', '.join(held)}>", at

    def signature(self, at):
        blob, held = self.blob(at), []
        gives, at = self.type(blob, 2)
        for _ in range(blob[1]):
            each, at = self.type(blob, at)
            held.append(each)
        return gives, held

    def span(self, table, column, row, of):
        rows = self.tables[table]
        return range(rows[row][column] - 1, rows[row + 1][column] - 1 if row + 1 < len(rows) else len(self.tables[of]))


def data_sizes(heaps):
    return [4 if heaps >> i & 1 else 2 for i in range(3)]


def is_public(flags):
    return flags & 7 == 6


def types(read):
    tables, text = read.tables, read.text
    constants = {row[1]: read.blob(row[2]) for row in tables[CONSTANT]}
    properties, events = ({row[0] - 1: i for i, row in enumerate(tables[which])} for which in (PROPERTY_MAP, EVENT_MAP))
    parts = {}
    for kind, method, of in tables[SEMANTICS]:
        parts.setdefault(of, {})[kind] = method - 1
    flags = set()
    for owner, how, _ in tables[ATTRIBUTE]:
        if owner & 31 == 3 and how & 7 == 3 and tables[MEMBER_REF][(how >> 3) - 1][0] & 7 == 1:
            if read.name(tables[MEMBER_REF][(how >> 3) - 1][0] >> 3 << 2 | 1) == "System.FlagsAttribute":
                flags.add((owner >> 5) - 1)
    for i, row in enumerate(tables[TYPE]):
        if text(row[2]) != SPACE or row[0] & 7 != 1:
            continue
        made = {"name": text(row[1]), "base": read.name(row[3]), "faces": [read.name(face) for of, face in tables[INTERFACE] if of == i + 1], "flags": i in flags, "fields": [], "members": []}
        for at in read.span(TYPE, 4, i, FIELD):
            field = tables[FIELD][at]
            if is_public(field[0]):
                made["fields"].append((text(field[1]), read.type(read.blob(field[2]), 1)[0], constants.get(at + 1 << 2)))
        used = set()
        for at in read.span(PROPERTY_MAP, 1, properties[i], PROPERTY) if i in properties else ():
            its = parts.get(at + 1 << 1 | 1, {})
            used |= set(its.values())
            seen = {kind: tables[METHOD][method] for kind, method in its.items() if is_public(tables[METHOD][method][2])}
            if seen:
                gives = read.signature(seen[2][4])[0] if 2 in seen else read.signature(seen[1][4])[1][-1]
                made["members"].append(("property", text(tables[PROPERTY][at][1]), gives, 2 in seen, 1 in seen, bool(next(iter(seen.values()))[2] & 0x10)))
        for at in read.span(EVENT_MAP, 1, events[i], EVENT) if i in events else ():
            its = parts[at + 1 << 1]
            used |= set(its.values())
            if is_public(tables[METHOD][its[8]][2]):
                made["members"].append(("event", text(tables[EVENT][at][1]), read.signature(tables[METHOD][its[8]][4])[1][0]))
        for at in read.span(TYPE, 5, i, METHOD):
            method = tables[METHOD][at]
            if not is_public(method[2]) or at in used:
                continue
            gives, takes = read.signature(method[4])
            names, given = [""] * len(takes), [None] * len(takes)
            for its in read.span(METHOD, 5, at, PARAM):
                flag, order, name = tables[PARAM][its]
                if order:
                    names[order - 1], given[order - 1] = text(name), constants.get(its + 1 << 2 | 1)
                    takes[order - 1] = takes[order - 1].replace("ref ", "out ") if flag & 2 else takes[order - 1]
            made["members"].append(("method", text(method[3]), gives, bool(method[2] & 0x10), list(zip(takes, names, given))))
        yield made


def short(type_):
    return type_.replace(f"{SPACE}.", "")


def written(member, of):
    """A member as C# declares it, naming itself."""
    kind, name, gives = member[0], member[1], short(member[2])
    said = f'"{of}.{name}"'
    if kind == "event":
        return f"    public event {gives} {name} {{ add => Lacking.Say({said}); remove {{ }} }}"
    static = "static " if member[3 if kind == "method" else 5] else ""
    if kind == "property":
        parts = (f" get => Lacking.Given<{gives}>({said});" if member[3] else "") + (f" set => Lacking.Say({said});" if member[4] else "")
        return f"    public {static}{gives} {name} {{{parts} }}"
    takes = []
    for type_, called, constant in member[4]:
        takes.append(f"{short(type_)} @{called}" + ("" if constant is None else " = default" if not any(constant) else f" = ({short(type_)}){int.from_bytes(constant, 'little')}"))
    if name == ".ctor":
        return f"    public {of}({', '.join(takes)}) => Lacking.Say({said});"
    body = f"Lacking.Say({said})" if gives == "void" else f"Lacking.Given<{gives}>({said})"
    return f"    public {static}{gives} {name}({', '.join(takes)}) => {body};"


def line(member, of):
    """A member as the test reads it back: what it is, by its names alone."""
    kind, name = member[0], member[1]
    if kind == "method":
        return f"{of}.{name}({', '.join(short(each[0]) for each in member[4])}): {short(member[2])}"
    return f"{of}.{name}: {short(member[2])}" + (f"{' get' if member[3] else ''}{' set' if member[4] else ''}" if kind == "property" else " event")


def by_hand(folder):
    """The types written whole by hand, and the members of the others that are, each with how many arguments it takes."""
    whole, members = set(), set()
    for path in sorted(folder.glob("*.cs")):
        if path.name.endswith(".g.cs"):
            continue
        of = None
        for text in path.read_text(encoding="utf-8").splitlines():
            if begins := re.match(r"public (?:sealed |static |abstract )*(partial )?(?:class|struct|enum|record struct) (\w+)", text):
                of = begins[2]
                if not begins[1]:
                    whole.add(of)
            elif of and re.match(rf"    internal {of}\(", text):
                members.add((of, "internal"))
            elif of and (has := re.match(r"    public (?:static |async |event |override |unsafe )*(?:[\w.<>?,\[\] ]+? )?(\w+)\s*(\((.*?)\))?(?: =>| \{|;|$| :)", text)):
                members.add((of, ".ctor" if has[1] == of else has[1], None if has[2] is None else len(re.findall(r"\w[\w.?\[\]]*(?:<[^()]*?>)?\?? @?\w+(?= =|,|$)", has[3]))))
    return whole, members


def restored():
    version = re.search(r'Include="Microsoft\.Web\.WebView2" Version="([^"]+)"', (HOME / "Directory.Packages.props").read_text(encoding="utf-8"))[1]
    packages = Path(os.environ.get("NUGET_PACKAGES") or Path.home() / ".nuget" / "packages")
    return packages / "microsoft.web.webview2" / version / "lib_manual" / "netcoreapp3.0" / f"{SPACE}.dll"


def main():
    read, folder = Metadata(sys.argv[1] if len(sys.argv) > 1 else restored()), HOME / "src" / "Passenger.WebView2"
    whole, hand = by_hand(folder)
    out, lines = ["// <auto-generated>What of WebView2's types nobody answers off Windows, by tools/webview2-face.py: each member names itself.</auto-generated>", "#nullable disable",
                  "using System;", "", f"namespace {SPACE};"], []
    for each in types(read):
        name = each["name"]
        if each["base"] == "System.Enum":
            under = each["fields"][0][1] if each["fields"][0][0] == "value__" else "int"
            fields = [(field, int.from_bytes(value, "little", signed=under == "int")) for field, _, value in each["fields"] if value is not None]
            lines += [f"{name}.{field} = {value}" for field, value in fields]
            if name not in whole:
                out += ["", *(["[Flags]"] if each["flags"] else []), f"public enum {name}{'' if under == 'int' else f' : {under}'}", "{", *(f"    {field} = {value}," for field, value in fields), "}"]
            continue
        lines += [line(member, name) for member in each["members"]] + [f"{name}.{field}: {short(type_)}" for field, type_, _ in each["fields"]]
        if name in whole:
            continue
        kept = [member for member in each["members"] if (name, member[1], len(member[4]) if member[0] == "method" else None) not in hand]
        base = short(each["base"])
        out += ["", f"public partial {'struct' if base == 'System.ValueType' else 'class'} {name}{'' if base in ('System.Object', 'System.ValueType') else f' : {base}'}", "{"]
        out += [f"    public {short(type_)} {field};" for field, type_, _ in each["fields"]]
        if base != "System.ValueType" and not any(member[1] == ".ctor" for member in each["members"]) and (name, "internal") not in hand:
            out += [f"    internal {name}() {{ }}"]
        out += [written(member, name) for member in kept] + ["}"]
    (folder / "Face.g.cs").write_text("\n".join(out) + "\n", encoding="utf-8")
    (HOME / "tests" / "Passenger.UnitTests" / "Forms" / "webview2-members.txt").write_text("\n".join(sorted(lines)) + "\n", encoding="utf-8")
    lacks = sorted({said for text in out for said in re.findall(r'"(\w+\.\w+)"', text)} - {f"{each[0]}.{each[1]}" for each in hand})
    (folder / "Lacking.txt").write_text("\n".join(["# WebView2's members nobody answers off Windows, by tools/webview2-face.py: Passenger.WindowsForms.Analyzers tells of each where a program asks it.", *lacks]) + "\n", encoding="utf-8")
    print(f"{len(lines)} members, {sum(line.count('Lacking.') for line in out)} parts of them name themselves")


if __name__ == "__main__":
    main()
