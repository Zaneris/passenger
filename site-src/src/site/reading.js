// A page's words as tools/site-words.py reads them (reading.json): its elements as a tree of source spans, and every
// text it says, in its order, each with where it stands: an element's inner markup, an attribute's value, or a string of
// its JSON-LD.
import { reading, unescape } from "./words.js";

const VOID = new Set(reading.void);
const RAW = new Set(reading.raw);
const INLINE = new Set(reading.inline);
const HOLDERS = new Set(reading.holders);
const KEPT = new Set(reading.kept);
const NAMES = [...reading.names].sort((a, b) => b.length - a.length);

const TAG = /<!--.*?-->|<!doctype[^>]*>|<(\/?)([a-zA-Z][a-zA-Z0-9-]*)((?:\s+[^\s=>/]+(?:\s*=\s*(?:"[^"]*"|'[^']*'|[^\s>"']+))?)*)\s*(\/?)>/dgsi;
const ATTRIBUTE = /([^\s=>/]+)(?:\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s>"']+)))?/dg;

function lineOf(source, offset) {
    return `line ${source.slice(0, offset).split("\n").length}`;
}

export function parsed(source, where) {
    const root = { tag: "#root", start: 0, openEnd: 0, attributes: {}, spans: {}, children: [], closeStart: 0, end: 0, parent: null };
    const stack = [root];
    let position = 0;
    TAG.lastIndex = 0;
    for (let match; (match = TAG.exec(source)) !== null;) {
        if (match.index > position) {
            stack.at(-1).children.push({ text: true, start: position, end: match.index });
        }
        position = TAG.lastIndex;
        if (match[2] === undefined) {
            continue;
        }
        const [, closing, name, attributes, selfClosing] = match;
        const tag = name.toLowerCase();
        if (closing) {
            if (stack.at(-1).tag !== tag) {
                throw new Error(`${where}: </${tag}> at ${lineOf(source, match.index)} closes <${stack.at(-1).tag}>`);
            }
            const element = stack.pop();
            element.closeStart = match.index;
            element.end = TAG.lastIndex;
            continue;
        }
        const element = { tag, start: match.index, openEnd: TAG.lastIndex, attributes: {}, spans: {}, children: [], closeStart: 0, end: 0, parent: stack.at(-1) };
        const offset = match.indices[3][0];
        ATTRIBUTE.lastIndex = 0;
        for (let attribute; (attribute = ATTRIBUTE.exec(attributes)) !== null;) {
            const group = [2, 3, 4].find(g => attribute[g] !== undefined);
            const key = attribute[1].toLowerCase();
            element.attributes[key] = group ? unescape(attribute[group]) : "";
            if (group) {
                element.spans[key] = attribute.indices[group].map(at => offset + at);
            }
        }
        stack.at(-1).children.push(element);
        if (VOID.has(tag) || selfClosing) {
            element.closeStart = element.end = TAG.lastIndex;
        } else if (RAW.has(tag)) {
            const close = new RegExp(`</${tag}\\s*>`, "gi");
            close.lastIndex = position;
            const found = close.exec(source);
            element.children.push({ text: true, start: position, end: found.index });
            element.closeStart = found.index;
            element.end = close.lastIndex;
            position = close.lastIndex;
            TAG.lastIndex = position;
        } else {
            stack.push(element);
        }
    }
    if (stack.length > 1) {
        throw new Error(`${where}: <${stack.at(-1).tag}> at ${lineOf(source, stack.at(-1).start)} never closes`);
    }
    if (position < source.length) {
        root.children.push({ text: true, start: position, end: source.length });
    }
    return root;
}

function* elements(node) {
    for (const child of node.children) {
        if (!child.text) {
            yield child;
            yield* elements(child);
        }
    }
}

function classes(element) {
    return (element.attributes.class ?? "").split(/\s+/).filter(Boolean);
}

// What the build writes into a page for its language, read again from no page.
function generated(element) {
    return reading.generated.some(rule => rule.tag === element.tag
        && (rule.class === undefined || classes(element).includes(rule.class))
        && (rule.rel === undefined || element.attributes.rel === rule.rel)
        && (rule.id === undefined || element.attributes.id === rule.id)
        && (rule.has === undefined || rule.has in element.attributes));
}

function lettered(text) {
    return /\p{L}/u.test(unescape(text));
}

// Whether a text says nothing but names, digits and signs: kept as written in every language.
function named(text) {
    let plain = unescape(text.replace(/<[^>]*>/g, " "));
    for (const name of NAMES) {
        plain = plain.replaceAll(name, " ");
    }
    return !lettered(plain);
}

function collapsed(text) {
    return text.replace(/\s+/g, " ").trim();
}

// A supported program's version stands in a data element (Version.svelte), the page's own in every language: a text's
// words are read without it, and the build writes it in again from the English page.
export function valueless(text) {
    return text.replace(/(<data value="[^"]*">)[^<]*(<\/data>)/g, "$1$2");
}

// A translation's data elements filled with what its English's hold.
export function valued(text, english) {
    const values = new Map([...english.matchAll(/<data value="([^"]*)">([^<]*)<\/data>/g)].map(match => [match[1], match[2]]));
    return text.replace(/<data value="([^"]*)"><\/data>/g, (whole, key) => values.has(key) ? `<data value="${key}">${values.get(key)}</data>` : whole);
}

// The JSON-LD strings a person reads: its description and its features.
function* jsonStrings(data) {
    if (typeof data.description === "string") {
        yield [["description"], data.description];
    }
    for (const [index, feature] of (data.featureList ?? []).entries()) {
        yield [["featureList", index], feature];
    }
}

export function segments(page, source, root) {
    const found = [];
    const counts = new Map();
    const placed = what => {
        counts.set(what, (counts.get(what) ?? 0) + 1);
        return `${page}: ${what} ${counts.get(what)}`;
    };
    const blocked = element => [...elements(element)].some(e => !INLINE.has(e.tag));
    const ownText = element => element.children.filter(c => c.text).map(c => source.slice(c.start, c.end)).join("");

    function walk(element) {
        if (generated(element)) {
            return;
        }
        if (element.tag === "script") {
            if (element.attributes.type === "application/ld+json") {
                const body = element.children[0];
                const data = JSON.parse(source.slice(body.start, body.end));
                for (const [key, value] of jsonStrings(data)) {
                    found.push({ kind: "json", english: value, start: body.start, end: body.end, place: placed(`JSON-LD ${key[0]}`), element, path: key });
                }
            }
            return;
        }
        if (element.tag === "style") {
            return;
        }
        const what = element.attributes.name ?? element.attributes.property;
        if (element.tag === "meta" && reading.meta.includes(what)) {
            const [start, end] = element.spans.content;
            found.push({ kind: "attribute", english: source.slice(start, end), start, end, place: placed(`meta ${what}`) });
            return;
        }
        for (const name of reading.said) {
            if (name in element.spans && lettered(element.attributes[name]) && !named(element.attributes[name])) {
                const [start, end] = element.spans[name];
                found.push({ kind: "attribute", english: source.slice(start, end), start, end, place: placed(`${element.tag} ${name}`) });
            }
        }
        if (KEPT.has(element.tag)) {
            return;
        }
        if (HOLDERS.has(element.tag) && !blocked(element) && lettered(ownText(element))) {
            const text = collapsed(source.slice(element.openEnd, element.closeStart));
            if ("lang" in element.attributes || named(text)) {
                return;
            }
            found.push({ kind: "inner", english: valueless(text), start: element.openEnd, end: element.closeStart, place: placed(element.tag), element });
            return;
        }
        for (const child of element.children) {
            if (child.text) {
                if (lettered(source.slice(child.start, child.end)) && element.tag !== "#root") {
                    throw new Error(`${page}: words in <${element.tag}> at ${lineOf(source, child.start)} stand in no element the site's `
                        + "words are read from (a paragraph, a heading, a list's item, a link, a span)");
                }
            } else {
                walk(child);
            }
        }
    }

    walk(root);
    return found;
}
