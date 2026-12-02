// The site's words as tools/site-words.py keeps them: each language's units in tools/site-words/site.<tag>.xlf, keyed by
// their English, the words no page holds (words.json), and how a page's words are read (reading.json). Read once a build.
import { createHash } from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import { ENGLISH, TRANSLATIONS } from "./languages.js";

export const SITE = path.join(__SITE_ROOT__, "site");
const WORDS = path.join(__SITE_ROOT__, "tools", "site-words");

function json(name) {
    return JSON.parse(fs.readFileSync(path.join(WORDS, name), "utf8"));
}

export const reading = json("reading.json");
export const shared = json("words.json");

export function unitId(english) {
    return createHash("sha256").update(english, "utf8").digest("hex").slice(0, 12);
}

const ENTITIES = { amp: "&", lt: "<", gt: ">", quot: "\"", apos: "'", nbsp: " ", rsaquo: "›", lsaquo: "‹",
    hellip: "…", ldquo: "“", rdquo: "”", lsquo: "‘", rsquo: "’", rarr: "→", larr: "←", mdash: "—", ndash: "–" };

// Text with its character references read, as a browser reads it; a name this table lacks fails the build.
export function unescape(text) {
    return text.replace(/&(#x[0-9a-fA-F]+|#[0-9]+|[a-zA-Z]+);/g, (whole, name) => {
        if (name.startsWith("#x")) {
            return String.fromCodePoint(parseInt(name.slice(2), 16));
        }
        if (name.startsWith("#")) {
            return String.fromCodePoint(parseInt(name.slice(1), 10));
        }
        if (!(name in ENTITIES)) {
            throw new Error(`the site's words name ${whole}, which the build does not read`);
        }
        return ENTITIES[name];
    });
}

const UNIT = /<trans-unit id="([^"]*)">\s*<source>([\s\S]*?)<\/source>\s*(?:<target state="([^"]*)"(?: state-qualifier="[^"]*")?>([\s\S]*?)<\/target>\s*)?<note>([\s\S]*?)<\/note>\s*<\/trans-unit>/g;

function xml(text) {
    return text.replace(/&lt;/g, "<").replace(/&gt;/g, ">").replace(/&amp;/g, "&");
}

// A language's units by id, as tools/site-words.py writes them: each one's English, words, state and first place.
function units(language) {
    const file = path.join(WORDS, `site.${language.tag}.xlf`);
    const found = new Map();
    if (!fs.existsSync(file)) {
        return found;
    }
    for (const [, id, source, state, target, note] of fs.readFileSync(file, "utf8").matchAll(UNIT)) {
        found.set(id, { english: xml(source), target: target === undefined ? "" : xml(target), state: state ?? "new", place: xml(note) });
    }
    return found;
}

const byLanguage = new Map(TRANSLATIONS.map(language => [language.tag, units(language)]));

// A text's words in the language, null where it is untranslated (English has no units).
export function said(language, english) {
    if (language === ENGLISH) {
        return null;
    }
    const unit = byLanguage.get(language.tag).get(unitId(english));
    return unit === undefined || unit.state === "new" ? null : unit.target;
}

// One of the words no page holds, in the language, its English where it is untranslated.
export function word(key, language) {
    const unit = language === ENGLISH ? undefined : byLanguage.get(language.tag).get(`script.${key}`);
    return unit === undefined || unit.state === "new" ? shared[key].en : unit.target;
}

// Whether the language has all of the words an English page's offer of itself says in it.
export function offered(language) {
    return Object.entries(shared).filter(([, entry]) => entry.offer)
        .every(([key]) => (byLanguage.get(language.tag).get(`script.${key}`)?.state ?? "new") !== "new");
}

// The pages a language has: each with a text only it says translated, as the units' places tell.
export function pagesIn(language, pages) {
    if (language === ENGLISH) {
        return new Set(pages);
    }
    const have = new Set();
    for (const unit of byLanguage.get(language.tag).values()) {
        const page = unit.place.split(": ")[0];
        if (unit.state !== "new" && !unit.place.includes(" (and ") && pages.includes(page)) {
            have.add(page);
        }
    }
    return have;
}
