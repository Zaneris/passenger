// The site's pages, each one Svelte component under src/pages-written/ with what its head, header and footer say of it,
// and in which languages each is: every page in English, and in a language once a text only it says is translated.
import fs from "node:fs";
import path from "node:path";
import { ENGLISH, LANGUAGES, ORIGIN } from "./languages.js";
import { SITE, pagesIn } from "./words.js";

const written = import.meta.glob("../pages-written/*.svelte", { eager: true });

export const PAGES = Object.fromEntries(Object.entries(written)
    .map(([file, module]) => [path.basename(file, ".svelte"), module])
    .sort(([a], [b]) => (a !== "index") - (b !== "index") || (a === "404") - (b === "404") || (a < b ? -1 : a > b ? 1 : 0)));

export const NAMES = Object.keys(PAGES);

export const HAVE = new Map(LANGUAGES.map(language => [language.tag, pagesIn(language, NAMES)]));

export function has(language, page) {
    return HAVE.get(language.tag).has(page);
}

// Each language the page is in, the switch's and the alternates' order.
export function languagesOf(page) {
    return LANGUAGES.filter(language => has(language, page));
}

// A language's share card, the newest drawn by tools/site-words.py cards, by its address on the site.
export function cardOf(language) {
    const folder = language === ENGLISH ? "images" : `images/${language.tag}`;
    const drawn = fs.existsSync(path.join(SITE, folder))
        ? fs.readdirSync(path.join(SITE, folder)).filter(name => /^social-[0-9a-f]{8}\.png$/.test(name)).sort() : [];
    if (drawn.length === 0) {
        throw new Error(`site/${folder} has no share card (just site-words cards)`);
    }
    return `${ORIGIN}/${folder}/${drawn.at(-1)}`;
}

// Every page in every language it is in, as the routes make them.
export function everyPage() {
    return LANGUAGES.flatMap(language => NAMES.filter(page => has(language, page)).map(page => ({ language, page })));
}

export { ENGLISH };
