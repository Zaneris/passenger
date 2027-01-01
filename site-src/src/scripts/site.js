// The words this script says, in the page's language, each a span of the page's template of them: its markup, or its
// text alone where it is said as text.
const siteWords = (() => {
    "use strict";
    const words = document.getElementById("site-words")?.content;
    const fill = (text, values) => text.replace(/\{(\w+)\}/g, (_, name) => values[name] ?? "");
    const of = key => words?.querySelector(`[data-word="${key}"]`) ?? null;
    return {
        markup: (key, values = {}) => fill(of(key)?.innerHTML ?? key, values),
        text: (key, values = {}) => fill(of(key)?.textContent ?? key, values),
    };
})();

// An English page's offer of itself in the languages it is in, its bar written into the page hidden (a translation has
// none), and what the visitor chose: a language picked, English too, kept in local storage as its code alone, and the
// offer closed for the visit. A browser refusing storage keeps neither, and nothing fails.
const siteLanguages = (() => {
    "use strict";
    const bar = document.querySelector("aside.offer");
    const carried = bar?.dataset.languages.split(" ") ?? [];

    function kept(storage, key) {
        try {
            return window[storage].getItem(key);
        } catch {
            return null;
        }
    }

    function keep(storage, key, value) {
        try {
            if (value === null) {
                window[storage].removeItem(key);
            } else {
                window[storage].setItem(key, value);
            }
        } catch {
            // Refused: the choice holds for this page alone.
        }
    }

    // A kept code the site does not carry (a language since dropped) is forgotten where the page lists the languages.
    function picked() {
        const tag = kept("localStorage", "language");
        if (tag !== null && bar && tag !== "en" && !carried.includes(tag)) {
            keep("localStorage", "language", null);
            return null;
        }
        return tag;
    }

    return {
        bar,
        offerOf: tag => (tag !== null && bar?.querySelector(`a[hreflang="${CSS.escape(tag)}"]`)) || null,
        picked,
        pick: tag => keep("localStorage", "language", tag),
        closed: () => kept("sessionStorage", "language-offer") !== null,
        close: () => keep("sessionStorage", "language-offer", "closed"),
    };
})();

// An English page the visitor has picked another language for goes to its translation at once, run where its bar is,
// before the page draws; one not yet in that language stays. Back and Forward stay too, so the page left can be gone back
// to.
const leaving = (() => {
    "use strict";
    const offer = siteLanguages.offerOf(siteLanguages.picked());
    if (offer === null || performance.getEntriesByType("navigation")[0]?.type === "back_forward") {
        return false;
    }
    location.replace(offer.getAttribute("href") + location.search + location.hash);
    return true;
})();

// A part that works on the page's elements, run once they are parsed, and never on a page leaving for its translation.
function whenParsed(part) {
    if (leaving) {
        return;
    }
    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", part, { once: true });
    } else {
        part();
    }
}

// An English page's offer of itself in the language the browser asks for first, none once one is picked or it is closed.
whenParsed(() => {
    "use strict";
    const bar = siteLanguages.bar;
    if (!bar || siteLanguages.picked() !== null || siteLanguages.closed()) {
        return;
    }
    const offers = [...bar.querySelectorAll("a[hreflang]")].filter(link => link.textContent.trim() !== "");

    // By language and script, so Traditional Chinese or Shahmukhi Punjabi is not offered Simplified or Gurmukhi.
    function asked() {
        const wanted = navigator.languages?.length ? navigator.languages : [navigator.language];
        for (const tag of wanted) {
            try {
                const locale = new Intl.Locale(tag).maximize();
                if (locale.language === "en") {
                    return null;
                }
                const found = offers.find(link => {
                    const theirs = new Intl.Locale(link.lang).maximize();
                    return theirs.language === locale.language && theirs.script === locale.script;
                });
                if (found) {
                    return found;
                }
            } catch {
                // A tag this browser's Intl cannot read: passed over.
            }
        }
        return null;
    }

    const link = asked();
    if (link === null) {
        return;
    }
    const close = bar.querySelector("button.close");
    bar.lang = link.lang;
    bar.setAttribute("aria-label", link.dataset.name);
    close.title = link.dataset.close;
    close.setAttribute("aria-label", link.dataset.close);
    close.lang = link.lang;
    link.addEventListener("click", () => {
        link.hash = location.hash;
        siteLanguages.pick(link.hreflang);
    });
    close.addEventListener("click", () => {
        const byKeys = close.matches(":focus-visible");
        siteLanguages.close();
        bar.remove();
        if (byKeys) {
            document.querySelector(".top .brand")?.focus();
        }
    });
    link.hidden = false;
    bar.hidden = false;
    // Gone back to from the translation its link led to, the page no longer offers what was just picked.
    addEventListener("pageshow", event => {
        if (event.persisted && siteLanguages.picked() !== null) {
            bar.remove();
        }
    });
});

// The download for the visitor's system and whether the release has it; the links work without this script.
whenParsed(() => {
    "use strict";

    const repository = "Zaneris/passenger";
    const releases = `https://github.com/${repository}/releases`;
    const builds = {
        "mac-arm64": { asset: "Passenger-macos-arm64.dmg", label: "macOS, Apple Silicon" },
        "mac-x64": { asset: "Passenger-macos-x64.dmg", label: "macOS, Intel" },
        "windows-x64": { asset: "Passenger-windows-x64.exe", label: "Windows x64" },
        "windows-arm64": { asset: "Passenger-windows-arm64.exe", label: "Windows Arm64" },
        "linux-x64": { asset: "Passenger-linux-x64.tar.gz", label: "Linux x64" },
        "linux-arm64": { asset: "Passenger-linux-arm64.tar.gz", label: "Linux Arm64" },
    };

    // The visitor's build, and whether the browser told its processor: a Windows browser's user agent may say x64 on an Arm
    // PC, so there only arm64 in it or Chromium's hints tell.
    async function system() {
        const agent = navigator.userAgent;
        let os = /Windows/.test(agent) ? "windows"
            : /Macintosh|Mac OS X/.test(agent) ? "mac"
            : /Linux|X11/.test(agent) && !/Android/.test(agent) ? "linux"
            : null;
        // An iPad asks for the desktop site as a Mac; only it has a touch screen.
        if (os === "mac" && navigator.maxTouchPoints > 1) {
            os = null;
        }
        if (os === null) {
            return null;
        }
        // Every Mac browser's user agent says Intel, so a Mac is taken for Apple Silicon unless Chromium's hints say x86.
        let arch = os === "mac" || /aarch64|arm64/i.test(agent) ? "arm64" : "x64";
        let told = os !== "windows" || arch === "arm64";
        try {
            const hints = await navigator.userAgentData?.getHighEntropyValues(["architecture"]);
            if (hints?.architecture === "arm") {
                arch = "arm64";
                told = true;
            } else if (hints?.architecture === "x86") {
                arch = "x64";
                told = true;
            }
        } catch {
            // No hints: keep the guess from the user agent.
        }
        return { build: `${os}-${arch}`, told };
    }

    async function latest() {
        try {
            const response = await fetch(`https://api.github.com/repos/${repository}/releases/latest`, {
                headers: { Accept: "application/vnd.github+json" },
            });
            if (response.status === 404) {
                return { none: true };
            }
            if (!response.ok) {
                return null;
            }
            const release = await response.json();
            return { tag: release.tag_name, date: release.published_at, assets: new Set(release.assets.map(a => a.name)) };
        } catch {
            return null;
        }
    }

    // The newest preview, by its tag's numbers, of the latest releases of either kind: none where the stable release has its
    // number or a higher one, and null where GitHub can't be asked.
    async function newestPreview(stable) {
        const numbers = tag => /^v(\d+)\.(\d+)\.(\d+)(?:-preview\.(\d+))?$/.exec(tag)?.slice(1).map(n => Number(n ?? Infinity));
        const compare = (a, b) => a.map((n, i) => (n === b[i] ? 0 : n - b[i])).find(d => d !== 0) ?? 0;
        try {
            const response = await fetch(`https://api.github.com/repos/${repository}/releases?per_page=10`, {
                headers: { Accept: "application/vnd.github+json" },
            });
            if (!response.ok) {
                return null;
            }
            const out = (await response.json()).filter(r => !r.draft && numbers(r.tag_name))
                .sort((a, b) => compare(numbers(b.tag_name), numbers(a.tag_name)));
            const newest = out.find(r => r.prerelease);
            const released = stable ?? out.find(r => !r.prerelease)?.tag_name ?? null;
            if (newest === undefined || (released !== null && compare(numbers(released), numbers(newest.tag_name)) > 0)) {
                return released === null ? null : { none: true, stable: released };
            }
            return { tag: newest.tag_name, date: newest.published_at, assets: new Set(newest.assets.map(a => a.name)) };
        } catch {
            return null;
        }
    }

    // The previews page's downloads: the newest preview's own files, or, with none newer, the way to the stable release.
    async function previews(status, stable) {
        const preview = await newestPreview(stable);
        if (preview === null) {
            return;
        }
        if (preview.none) {
            document.querySelectorAll("[data-with-preview]").forEach(part => { part.hidden = true; });
            say(status, siteWords.text("noPreview", { tag: preview.stable }), siteWords.text("downloadStable"), "/#download");
            return;
        }
        const tag = encodeURIComponent(preview.tag);
        say(status, siteWords.text("previewReleased", { tag: preview.tag, date: written(preview.date) }), siteWords.text("releaseNotes"), `${releases}/tag/${tag}`);
        document.querySelectorAll("a[data-preview-asset]").forEach(link => {
            if (preview.assets.has(link.dataset.previewAsset)) {
                link.href = `${releases}/download/${tag}/${link.dataset.previewAsset}`;
            } else {
                unavailable(link, siteWords.text("notIn", { tag: preview.tag }));
            }
        });
    }

    // A release's date in the page's language.
    function written(date) {
        return new Date(date).toLocaleDateString(document.documentElement.lang, { year: "numeric", month: "long", day: "numeric" });
    }

    // Words, then a link, built as nodes so a release's tag is only ever text.
    function say(element, words, linkText, href) {
        const link = document.createElement("a");
        link.href = href;
        link.textContent = linkText;
        element.replaceChildren(`${words} `, link, ".");
    }

    function unavailable(link, why) {
        const span = document.createElement("span");
        span.setAttribute("aria-disabled", "true");
        span.title = why;
        span.append(...link.childNodes);
        link.replaceWith(span);
    }

    async function main() {
        const [found, release] = await Promise.all([system(), latest()]);
        const build = found ? builds[found.build] : null;
        const primary = document.getElementById("primary-download");
        const note = document.getElementById("primary-note");
        const status = document.getElementById("release-status");
        const linuxStatus = document.getElementById("linux-status");
        const previewStatus = document.getElementById("preview-status");

        if (previewStatus) {
            previews(previewStatus, release?.tag);
        }

        if (release?.none) {
            if (status) {
                say(status, siteWords.text("noRelease"), siteWords.text("howToBuild"), `https://github.com/${repository}#building`);
            }
            if (linuxStatus) {
                linuxStatus.textContent = siteWords.text("linuxNoRelease");
            }
            document.querySelectorAll("a[data-asset]").forEach(link => unavailable(link, siteWords.text("notReleased")));
            if (primary && note) {
                primary.href = "#download";
                note.textContent = siteWords.text("primaryNoRelease");
            }
            return;
        }

        if (release) {
            if (status) {
                say(status, siteWords.text("released", { tag: release.tag, date: written(release.date) }), siteWords.text("releaseNotes"), `${releases}/tag/${encodeURIComponent(release.tag)}`);
            }
            document.querySelectorAll("a[data-asset]").forEach(link => {
                if (!release.assets.has(link.dataset.asset)) {
                    unavailable(link, siteWords.text("notIn", { tag: release.tag }));
                }
            });
            if (linuxStatus && !release.assets.has(builds["linux-x64"].asset) && !release.assets.has(builds["linux-arm64"].asset)) {
                linuxStatus.textContent = siteWords.text("linuxNotIn", { tag: release.tag });
            }
        }

        const out = b => !release || release.assets.has(b.asset);
        if (primary && note && build && out(build)) {
            primary.href = `${releases}/latest/download/${build.asset}`;
            primary.innerHTML = siteWords.markup("downloadFor", { label: build.label });
            note.innerHTML = siteWords.markup(found.build.startsWith("linux") ? "linuxNext" : "otherSystems");
            // A Windows processor not told: the Arm64 installer beside the x64 one, and which suits an Arm PC.
            const arm = builds["windows-arm64"];
            if (!found.told && out(arm)) {
                const second = document.createElement("a");
                second.className = "button";
                second.href = `${releases}/latest/download/${arm.asset}`;
                second.innerHTML = siteWords.markup("downloadFor", { label: arm.label });
                primary.after(second);
                note.innerHTML = siteWords.markup("armOrX64");
            }
        }
    }

    main();
});

// A Copy button on each of the agents page's setup commands and paths, so a setup line is taken whole and exact.
whenParsed(() => {
    "use strict";

    function copy(text, button) {
        const done = () => {
            button.textContent = siteWords.text("copied");
            setTimeout(() => { button.textContent = siteWords.text("copy"); }, 1500);
        };
        if (navigator.clipboard?.writeText) {
            navigator.clipboard.writeText(text).then(done, () => { button.textContent = siteWords.text("selectAndCopy"); });
        } else {
            button.textContent = siteWords.text("selectAndCopy");
        }
    }

    function button(label, text) {
        const b = document.createElement("button");
        b.type = "button";
        b.className = "copy";
        b.textContent = siteWords.text("copy");
        b.setAttribute("aria-label", label);
        b.addEventListener("click", () => copy(text(), b));
        return b;
    }

    document.querySelectorAll(".setup pre").forEach(pre => {
        const box = document.createElement("div");
        box.className = "copyable";
        pre.replaceWith(box);
        box.append(pre, button(siteWords.text("copyCommand"), () => pre.textContent.trim()));
    });
    document.querySelectorAll(".setup .paths li").forEach(item => {
        const code = item.querySelector("code");
        if (code) {
            item.append(button(siteWords.text("copyPath", { label: item.querySelector("span")?.textContent ?? "" }), () => code.textContent.trim()));
        }
    });
});

// A link to a setup folded away under its agent's name opens it, on arriving and on a link within the page.
whenParsed(() => {
    "use strict";
    function open(hash) {
        const target = hash.length > 1 ? document.getElementById(decodeURIComponent(hash.slice(1))) : null;
        if (target instanceof HTMLDetailsElement) {
            target.open = true;
        }
    }
    open(location.hash);
    document.querySelectorAll('a[href^="#"]').forEach(link => link.addEventListener("click", () => open(link.hash)));
});

// The language switch closes on Escape, its summary keeping the keys, and on a press outside it; its pick is kept.
whenParsed(() => {
    "use strict";
    const languages = document.querySelector("details.languages");
    if (!languages) {
        return;
    }
    languages.querySelectorAll("a[hreflang]").forEach(link => {
        link.addEventListener("click", () => siteLanguages.pick(link.hreflang));
    });
    languages.addEventListener("keydown", event => {
        if (event.key === "Escape" && languages.open) {
            languages.open = false;
            languages.querySelector("summary").focus();
        }
    });
    document.addEventListener("click", event => {
        if (languages.open && !languages.contains(event.target)) {
            languages.open = false;
        }
    });
});
