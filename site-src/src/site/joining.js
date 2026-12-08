// A heading's no-break spaces as a phone's screen can keep them (reading.json's joined): one between two words stays
// only where the run it joins, from one breaking space to the next, is no longer than its heading keeps together, a
// wide character (Chinese's, Japanese's) counting two; a longer run's are written as plain spaces, so it wraps there
// and never inside a word. One beside a mark alone (French's before a colon) always stays.
import { parsed } from "./reading.js";
import { reading, unescape } from "./words.js";

const JOIN = /&nbsp;| /;
const RUN = /[^ \t\r\n\f]+/g;
const WIDE = /[⺀-鿿가-힣豈-﫿＀-｠]/g;
const WORD = /[\p{L}\p{N}]/u;

function length(text) {
    const plain = unescape(text);
    return [...plain].length + (plain.match(WIDE)?.length ?? 0);
}

function fittedRun(run, most) {
    if (!JOIN.test(run) || length(run) <= most) {
        return run;
    }
    const parts = run.split(JOIN);
    const joins = run.match(new RegExp(JOIN.source, "g"));
    const worded = parts.map(part => WORD.test(unescape(part)));
    return parts.reduce((written, part, index) => written + (worded[index - 1] && worded[index] ? " " : joins[index - 1]) + part);
}

function* texts(element) {
    for (const child of element.children) {
        if (child.text) {
            yield child;
        } else {
            yield* texts(child);
        }
    }
}

function* headings(element) {
    for (const child of element.children) {
        if (child.text) {
            continue;
        }
        if (child.tag in reading.joined) {
            yield child;
        } else {
            yield* headings(child);
        }
    }
}

export function fitted(source, where) {
    const edits = [];
    for (const heading of headings(parsed(source, where))) {
        for (const text of texts(heading)) {
            const written = source.slice(text.start, text.end);
            const held = written.replace(RUN, run => fittedRun(run, reading.joined[heading.tag]));
            if (held !== written) {
                edits.push([text.start, text.end, held]);
            }
        }
    }
    return edits.reverse().reduce((page, [start, end, held]) => page.slice(0, start) + held + page.slice(end), source);
}
