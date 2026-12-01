// The words this script says, in the page's language, as tools/site-words.py writes them into each page.
const siteWords = (() => {
    "use strict";
    const words = JSON.parse(document.getElementById("site-words")?.textContent ?? "{}");
    return (key, values = {}) => (words[key] ?? key).replace(/\{(\w+)\}/g, (_, name) => values[name] ?? "");
})();

// The download for the visitor's system and whether the release has it; the links work without this script.
(() => {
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

        if (release?.none) {
            if (status) {
                say(status, siteWords("noRelease"), siteWords("howToBuild"), `https://github.com/${repository}#building`);
            }
            if (linuxStatus) {
                linuxStatus.textContent = siteWords("linuxNoRelease");
            }
            document.querySelectorAll("a[data-asset]").forEach(link => unavailable(link, siteWords("notReleased")));
            if (primary && note) {
                primary.href = "#download";
                note.textContent = siteWords("primaryNoRelease");
            }
            return;
        }

        if (release) {
            const date = new Date(release.date).toLocaleDateString(document.documentElement.lang, { year: "numeric", month: "long", day: "numeric" });
            if (status) {
                say(status, siteWords("released", { tag: release.tag, date }), siteWords("releaseNotes"), `${releases}/tag/${encodeURIComponent(release.tag)}`);
            }
            document.querySelectorAll("a[data-asset]").forEach(link => {
                if (!release.assets.has(link.dataset.asset)) {
                    unavailable(link, siteWords("notIn", { tag: release.tag }));
                }
            });
            if (linuxStatus && !release.assets.has(builds["linux-x64"].asset) && !release.assets.has(builds["linux-arm64"].asset)) {
                linuxStatus.textContent = siteWords("linuxNotIn", { tag: release.tag });
            }
        }

        const out = b => !release || release.assets.has(b.asset);
        if (primary && note && build && out(build)) {
            primary.href = `${releases}/latest/download/${build.asset}`;
            primary.innerHTML = siteWords("downloadFor", { label: build.label });
            note.innerHTML = siteWords(found.build.startsWith("linux") ? "linuxNext" : "otherSystems");
            // A Windows processor not told: the Arm64 installer beside the x64 one, and which suits an Arm PC.
            const arm = builds["windows-arm64"];
            if (!found.told && out(arm)) {
                const second = document.createElement("a");
                second.className = "button";
                second.href = `${releases}/latest/download/${arm.asset}`;
                second.innerHTML = siteWords("downloadFor", { label: arm.label });
                primary.after(second);
                note.innerHTML = siteWords("armOrX64");
            }
        }
    }

    main();
})();

// A Copy button on each of the agents page's setup commands and paths, so a setup line is taken whole and exact.
(() => {
    "use strict";

    function copy(text, button) {
        const done = () => {
            button.textContent = siteWords("copied");
            setTimeout(() => { button.textContent = siteWords("copy"); }, 1500);
        };
        if (navigator.clipboard?.writeText) {
            navigator.clipboard.writeText(text).then(done, () => { button.textContent = siteWords("selectAndCopy"); });
        } else {
            button.textContent = siteWords("selectAndCopy");
        }
    }

    function button(label, text) {
        const b = document.createElement("button");
        b.type = "button";
        b.className = "copy";
        b.textContent = siteWords("copy");
        b.setAttribute("aria-label", label);
        b.addEventListener("click", () => copy(text(), b));
        return b;
    }

    document.querySelectorAll(".setup pre").forEach(pre => {
        const box = document.createElement("div");
        box.className = "copyable";
        pre.replaceWith(box);
        box.append(pre, button(siteWords("copyCommand"), () => pre.textContent.trim()));
    });
    document.querySelectorAll(".setup .paths li").forEach(item => {
        const code = item.querySelector("code");
        if (code) {
            item.append(button(siteWords("copyPath", { label: item.querySelector("span")?.textContent ?? "" }), () => code.textContent.trim()));
        }
    });
})();

// The language switch closes on Escape, its summary keeping the keys, and on a press outside it.
(() => {
    "use strict";
    const languages = document.querySelector("details.languages");
    if (!languages) {
        return;
    }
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
})();
