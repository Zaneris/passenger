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

// A page's share card in a language, its own (social-<page>) or every page's, as just site-words cards last drew it.
export function cardOf(language, page) {
    const folder = language === ENGLISH ? "images" : `images/${language.tag}`;
    const files = fs.existsSync(path.join(SITE, folder)) ? fs.readdirSync(path.join(SITE, folder)).sort() : [];
    const drawn = [`social-${page}`, "social"].map(name => files.filter(file => file.startsWith(name) && /^-[0-9a-f]{8}\.png$/.test(file.slice(name.length)))).find(found => found.length > 0);
    if (drawn === undefined) {
        throw new Error(`site/${folder} has no share card (just site-words cards)`);
    }
    return `${ORIGIN}/${folder}/${drawn.at(-1)}`;
}

// Every page in every language it is in, as the routes make them.
export function everyPage() {
    return LANGUAGES.flatMap(language => NAMES.filter(page => has(language, page)).map(page => ({ language, page })));
}

export { ENGLISH };
