// A page in a language: its words translated from the language's units (an untranslated one left in English and marked
// so), and the links and pictures its words name the language's where it has them. What the build writes for the
// language itself, the switch and the alternates, names each language's page already and is left as it is.
import fs from "node:fs";
import path from "node:path";
import { ENGLISH, ORIGIN, address } from "./languages.js";
import { parsed, segments, valued } from "./reading.js";
import { SITE, said, unescape } from "./words.js";

function picturedIn(language, name) {
    return ["dark", "light"].every(theme => fs.existsSync(path.join(SITE, "images", language.tag, `${name}-${theme}.webp`)));
}

function localizedLinks(text, language, have) {
    const stems = new Set([...have.get(ENGLISH.tag)].filter(page => page !== "404"));
    const ours = have.get(language.tag);
    text = text.replace(/(href=")\/([a-z0-9-]+)?(#[^"]*)?"/g, (whole, start, stem = "index", hash = "") => {
        if (!stems.has(stem)) {
            return whole;
        }
        return `${start}${ours.has(stem) ? address(stem, language) : address(stem)}${hash}"`;
    });
    const absolute = new RegExp(`${ORIGIN.replace(/[.]/g, "\\.")}/([a-z0-9-]+)?(?=["#<])`, "g");
    text = text.replace(absolute, (whole, stem = "index") => stems.has(stem) && ours.has(stem) ? ORIGIN + address(stem, language) : whole);
    return text.replace(/\/images\/([a-z0-9-]+)-(dark|light)\.webp/g,
        (whole, name, theme) => picturedIn(language, name) ? `/images/${language.tag}/${name}-${theme}.webp` : whole);
}

// The spans of what names each language's page itself: the switch and the alternates.
function ownSpans(source, page) {
    const spans = [];
    const visit = element => {
        for (const child of element.children) {
            if (child.text) {
                continue;
            }
            const switchList = child.tag === "details" && (child.attributes.class ?? "").split(/\s+/).includes("languages");
            const alternate = child.tag === "link" && child.attributes.rel === "alternate" && "hreflang" in child.attributes;
            if (switchList || alternate) {
                spans.push([child.start, child.end]);
            } else {
                visit(child);
            }
        }
    };
    visit(parsed(source, page));
    return spans;
}

export function translated(page, language, source, have) {
    const edits = [];
    const json = new Map();
    for (const segment of segments(page, source, parsed(source, page))) {
        const text = said(language, segment.english);
        if (segment.kind === "json") {
            if (text !== null) {
                const key = `${segment.start}:${segment.end}`;
                json.set(key, [...(json.get(key) ?? []), [segment.path, unescape(text)]]);
            }
            continue;
        }
        if (text === null) {
            if (segment.kind === "inner" && !("lang" in segment.element.attributes)) {
                const tagEnd = segment.element.openEnd - (source[segment.element.openEnd - 2] === "/" ? 2 : 1);
                edits.push([tagEnd, tagEnd, " lang=\"en\""]);
            }
            continue;
        }
        edits.push([segment.start, segment.end, segment.kind === "inner" ? valued(text, source.slice(segment.start, segment.end)) : text]);
    }
    for (const [key, changes] of json) {
        const [start, end] = key.split(":").map(Number);
        const data = JSON.parse(source.slice(start, end));
        for (const [steps, text] of changes) {
            let target = data;
            for (const step of steps.slice(0, -1)) {
                target = target[step];
            }
            target[steps.at(-1)] = text;
        }
        edits.push([start, end, `\n${JSON.stringify(data, null, 4)}\n    `]);
    }
    let text = source;
    for (const [start, end, replacement] of edits.sort((a, b) => b[0] - a[0])) {
        text = text.slice(0, start) + replacement + text.slice(end);
    }
    let localized = "";
    let at = 0;
    for (const [start, end] of ownSpans(text, page)) {
        localized += localizedLinks(text.slice(at, start), language, have) + text.slice(start, end);
        at = end;
    }
    return localized + localizedLinks(text.slice(at), language, have);
}
