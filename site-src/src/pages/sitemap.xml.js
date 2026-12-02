// The sitemap: every page in each language it is in, each naming the others, its date the one its page gives.
import { ENGLISH, LANGUAGES, ORIGIN, address } from "../site/languages.js";
import { NAMES, PAGES, has, languagesOf } from "../site/pages.js";

export function GET() {
    const lines = ["<?xml version=\"1.0\" encoding=\"UTF-8\"?>",
        "<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\" xmlns:xhtml=\"http://www.w3.org/1999/xhtml\">"];
    for (const language of LANGUAGES) {
        for (const page of NAMES.filter(page => page !== "404" && has(language, page))) {
            const modified = PAGES[page].modified;
            if (!/^\d{4}-\d{2}-\d{2}$/.test(modified ?? "")) {
                throw new Error(`src/pages-written/${page}.svelte gives no date it was changed (export const modified = "YYYY-MM-DD")`);
            }
            lines.push("    <url>", `        <loc>${ORIGIN}${address(page, language)}</loc>`, `        <lastmod>${modified}</lastmod>`);
            for (const other of languagesOf(page)) {
                lines.push(`        <xhtml:link rel="alternate" hreflang="${other.hreflang}" href="${ORIGIN}${address(page, other)}"/>`);
            }
            lines.push(`        <xhtml:link rel="alternate" hreflang="x-default" href="${ORIGIN}${address(page, ENGLISH)}"/>`, "    </url>");
        }
    }
    lines.push("</urlset>");
    return new Response(`${lines.join("\n")}\n`, { headers: { "Content-Type": "application/xml" } });
}
